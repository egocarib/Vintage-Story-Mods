using Egocarib.AutoMapMarkers.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using EnumChatType = Vintagestory.API.Common.EnumChatType;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using AutoMapMarkerSetting = Egocarib.AutoMapMarkers.Settings.MapMarkerConfig.Settings.AutoMapMarkerSetting;

namespace Egocarib.AutoMapMarkers.Waypoints
{
    /// <summary>
    /// Client transport for servers without the mod: turns add/delete requests into the vanilla
    /// /waypoint chat commands and sends them one at a time, every <see cref="SendIntervalMs"/>.
    /// </summary>
    public sealed class WaypointCommandSender
    {
        /// <summary>Delay between sent commands.</summary>
        public const int SendIntervalMs = 150;

        /// <summary>Max queued commands; further requests are dropped.</summary>
        public const int CommandQueueCapacity = 50;

        private sealed class QueuedCommand
        {
            public string AddCommand;
            public Waypoint AddedWaypoint;
            public Waypoint DeleteTarget;
            public bool DeleteTargetUnconfirmed;
            public bool NotifyPlayer;
        }

        private readonly ClientWaypointLedger ledger;
        private readonly Action<string> sendChat;
        private readonly Func<Vec3d> playerPosition;
        private readonly Func<BlockPos> coordinateOrigin;
        private readonly Func<long> nowMs;
        private readonly PendingReplyTracker replyTracker;
        private readonly Queue<QueuedCommand> commandQueue = new Queue<QueuedCommand>();
        private bool queueFullLogged;

        /// <param name="ledger">Confirmed waypoints and requests in flight.</param>
        /// <param name="sendChat">Sends a chat line (command) to the server.</param>
        /// <param name="playerPosition">The player's current position (default delete target).</param>
        /// <param name="coordinateOrigin">Origin for coordinates appended to titles (the world's default spawn).</param>
        /// <param name="replyMatcher">Recognises the server's replies to our commands.</param>
        /// <param name="nowMs">Current time in milliseconds.</param>
        public WaypointCommandSender(ClientWaypointLedger ledger, Action<string> sendChat, Func<Vec3d> playerPosition,
            Func<BlockPos> coordinateOrigin, WaypointReplyMatcher replyMatcher, Func<long> nowMs)
        {
            this.ledger = ledger;
            this.sendChat = sendChat;
            this.playerPosition = playerPosition;
            this.coordinateOrigin = coordinateOrigin;
            this.nowMs = nowMs;
            replyTracker = new PendingReplyTracker(replyMatcher);
        }

        /// <summary>
        /// Called for each chat line from the server. Matches replies to the commands we sent; returns
        /// true if the line should be hidden (the command was silent). A reply to a remove also means the
        /// server has applied it and re-synced, so it stops shifting later indexes.
        /// </summary>
        public bool HandleCommandReply(string message, EnumChatType type)
        {
            PendingReply reply = replyTracker.TryConsumeReply(message, type, nowMs());
            if (reply == null)
                return false;
            if (reply.DeleteTarget != null)
                ledger.ClearDeleteSent(reply.DeleteTarget);
            return reply.Hide;
        }

        /// <summary>
        /// Queues an add command, unless an existing or already requested marker covers the spot.
        /// </summary>
        public void RequestAddWaypoint(Vec3d position, AutoMapMarkerSetting settings, bool notifyPlayer,
            string dynamicTitleComponent, bool includeCoordinates)
        {
            if (position == null || settings == null)
            {
                MessageUtil.LogError("Unable to create map marker - missing position or settings data.");
                return;
            }
            if (!settings.Enabled)
                return;

            string title = AsServerWillStoreIt(WaypointRules.BuildTitle(settings.MarkerTitle, dynamicTitleComponent, position,
                includeCoordinates ? coordinateOrigin() : null));
            int? rgb = settings.MarkerColorIntegerNoAlpha;
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(settings.MarkerIcon) || rgb == null)
            {
                MessageUtil.LogError("Unable to create map marker - missing title or icon, or invalid color.");
                return;
            }

            if (WaypointRules.IsCovered(ledger.ExpectedWaypoints(), position, title, settings.MarkerIcon,
                settings.MarkerColorInteger, settings.MarkerCoverageRadius))
                return;

            var requested = new Waypoint
            {
                Position = position.Clone(),
                Title = title,
                Icon = settings.MarkerIcon,
                Color = settings.MarkerColorInteger.Value,
                Pinned = settings.MarkerPinned
            };
            if (!Enqueue(new QueuedCommand
            {
                AddCommand = FormatWaypointAddCommand(position, settings.MarkerIcon, settings.MarkerPinned, rgb.Value, title),
                AddedWaypoint = requested,
                NotifyPlayer = notifyPlayer
            }))
                return;

            ledger.MarkAddRequested(requested);
        }

        /// <summary>
        /// Picks the nearest matching waypoint (to <paramref name="target"/>, or the player when null)
        /// and queues its removal. Markers we requested but the server hasn't confirmed count too, so the
        /// marker the player just made is found rather than an older one further away: a still-queued add
        /// is simply cancelled, and an add already sent is removed once the server confirms it.
        /// </summary>
        public void RequestDeleteNearestWaypoint(bool notifyPlayer, Vec3d target = null, string titlePattern = null,
            double maxRadius = double.MaxValue)
        {
            List<Waypoint> confirmedCandidates = ledger.ConfirmedWaypoints().Where(wp => !ledger.IsDeleteRequested(wp)).ToList();
            List<Waypoint> candidates = confirmedCandidates
                .Concat(ledger.UnconfirmedWaypoints().Where(wp => !commandQueue.Any(c => c.DeleteTarget == wp)))
                .ToList();
            // Titles sent as commands are stored with whitespace collapsed, so collapse the pattern too.
            titlePattern = AsServerWillStoreIt(titlePattern);
            int index = WaypointRules.FindNearestIndex(candidates, target ?? playerPosition(), titlePattern, maxRadius);
            if (index < 0)
            {
                if (titlePattern == null && maxRadius == double.MaxValue)
                    MessageUtil.Log("Tried to delete the nearest waypoint, but no waypoints owned by the player were found.");
                return;
            }

            Waypoint toDelete = candidates[index];
            if (index < confirmedCandidates.Count)
            {
                if (Enqueue(new QueuedCommand { DeleteTarget = toDelete, NotifyPlayer = notifyPlayer }))
                    ledger.MarkDeleteRequested(toDelete);
                return;
            }

            QueuedCommand queuedAdd = commandQueue.FirstOrDefault(c => c.AddedWaypoint == toDelete);
            if (queuedAdd != null)
            {
                RemoveFromQueue(queuedAdd);
                ledger.MarkDeleteRequested(toDelete);
                return;
            }

            Enqueue(new QueuedCommand { DeleteTarget = toDelete, DeleteTargetUnconfirmed = true, NotifyPlayer = notifyPlayer });
        }

        /// <summary>
        /// Sends the next queued command. A delete's index is worked out now, against the latest
        /// synced list; a delete whose waypoint is already gone is dropped. A delete of a marker the
        /// server hasn't confirmed yet waits (goes to the back of the queue) until it is confirmed,
        /// or is dropped once the marker is no longer expected.
        /// </summary>
        public void SendNextCommand()
        {
            for (int remaining = commandQueue.Count; remaining > 0; remaining--)
            {
                QueuedCommand next = commandQueue.Dequeue();
                string command = next.AddCommand;
                Waypoint deleteTarget = next.DeleteTarget;
                if (deleteTarget != null)
                {
                    if (next.DeleteTargetUnconfirmed)
                    {
                        Waypoint confirmedCopy = ledger.FindConfirmedWaypoint(deleteTarget);
                        if (confirmedCopy == null)
                        {
                            if (ledger.UnconfirmedWaypoints().Contains(deleteTarget))
                                commandQueue.Enqueue(next);
                            continue;
                        }
                        if (ledger.IsDeleteRequested(confirmedCopy))
                            continue;
                        deleteTarget = confirmedCopy;
                        ledger.MarkDeleteRequested(deleteTarget);
                    }

                    int index = GetWaypointIndexToRemove(ledger.ConfirmedWaypoints(), deleteTarget, ledger.IsDeleteSent);
                    if (index < 0)
                        continue;
                    command = "/waypoint remove " + index.ToString(CultureInfo.InvariantCulture);
                }

                replyTracker.ExpectReply(deleteTarget != null ? WaypointCommandKind.Remove : WaypointCommandKind.Add,
                    !next.NotifyPlayer, deleteTarget, nowMs());
                sendChat(command);
                if (deleteTarget != null)
                    ledger.MarkDeleteSent(deleteTarget);
                break;
            }

            if (commandQueue.Count == 0)
                queueFullLogged = false;
        }

        /// <summary>Empties the queue.</summary>
        public void ClearCommandQueue()
        {
            commandQueue.Clear();
            queueFullLogged = false;
        }

        /// <summary>
        /// The server splits command text on whitespace and re-joins the title with single spaces,
        /// so a title is stored trimmed with every whitespace run collapsed to one space.
        /// </summary>
        internal static string AsServerWillStoreIt(string title)
        {
            return title == null ? null : Regex.Replace(title.Trim(), @"\s+", " ");
        }

        /// <summary>
        /// Builds the exact /waypoint addati command text: absolute coordinates, invariant culture,
        /// color as #RRGGBB, title on one line.
        /// </summary>
        internal static string FormatWaypointAddCommand(Vec3d pos, string icon, bool pinned, int rgb, string title)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "/waypoint addati {0} ={1:0.##} ={2:0.##} ={3:0.##} {4} #{5:X6} {6}",
                icon, pos.X, pos.Y, pos.Z, pinned ? "True" : "False", rgb & 0xFFFFFF, AsServerWillStoreIt(title));
        }

        /// <summary>
        /// The N for "/waypoint remove N": the target's position in the confirmed list, minus earlier
        /// entries whose remove was already sent (the server applies those first). -1 if the target
        /// is no longer in the list.
        /// </summary>
        internal static int GetWaypointIndexToRemove(IReadOnlyList<Waypoint> confirmed, Waypoint target, Func<Waypoint, bool> isDeleteSent)
        {
            string targetIdentity = ClientWaypointLedger.IdentityOf(target);
            int alreadyRemovedBefore = 0;
            for (int i = 0; i < confirmed.Count; i++)
            {
                if (ClientWaypointLedger.IdentityOf(confirmed[i]) == targetIdentity)
                    return i - alreadyRemovedBefore;
                if (isDeleteSent(confirmed[i]))
                    alreadyRemovedBefore++;
            }
            return -1;
        }

        private void RemoveFromQueue(QueuedCommand command)
        {
            List<QueuedCommand> kept = commandQueue.Where(c => c != command).ToList();
            commandQueue.Clear();
            foreach (QueuedCommand c in kept)
                commandQueue.Enqueue(c);
        }

        private bool Enqueue(QueuedCommand command)
        {
            if (commandQueue.Count >= CommandQueueCapacity)
            {
                if (!queueFullLogged)
                {
                    queueFullLogged = true;
                    MessageUtil.LogError($"Waypoint command queue is full ({CommandQueueCapacity}); dropping further requests until it drains.");
                }
                return false;
            }
            commandQueue.Enqueue(command);
            return true;
        }
    }
}
