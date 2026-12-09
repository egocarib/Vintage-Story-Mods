using Egocarib.AutoMapMarkers.Waypoints;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace Egocarib.AutoMapMarkers.Utilities
{
    /// <summary>One sent /waypoint command still awaiting its reply.</summary>
    public sealed class PendingReply
    {
        public WaypointCommandKind Kind;

        /// <summary>True if the reply should be hidden from chat (the player didn't ask to be notified).</summary>
        public bool Hide;

        /// <summary>For a remove: the waypoint it targeted.</summary>
        public Waypoint DeleteTarget;

        internal long Deadline;
    }

    /// <summary>
    /// Tracks the /waypoint commands we sent that the server hasn't answered yet. The server answers
    /// commands in the order they were sent, so each reply is matched to the oldest pending command of
    /// the same kind. Entries are dropped after <see cref="ReplyTimeoutMs"/> (e.g. when the server
    /// replies in another language and nothing matches), so later lines are never hidden by mistake.
    /// </summary>
    public sealed class PendingReplyTracker
    {
        /// <summary>How long we wait for a reply before we stop expecting it.</summary>
        public const long ReplyTimeoutMs = 5000;

        private readonly WaypointReplyMatcher matcher;
        private readonly List<PendingReply> pending = new List<PendingReply>();

        public PendingReplyTracker(WaypointReplyMatcher matcher)
        {
            this.matcher = matcher;
        }

        /// <summary>Records a command that was just sent.</summary>
        public void ExpectReply(WaypointCommandKind kind, bool hide, Waypoint deleteTarget, long nowMs)
        {
            pending.Add(new PendingReply { Kind = kind, Hide = hide, DeleteTarget = deleteTarget, Deadline = nowMs + ReplyTimeoutMs });
        }

        /// <summary>
        /// The pending command this chat line answers (removing it from the list), or null if the line
        /// isn't a reply to one of our commands.
        /// </summary>
        public PendingReply TryConsumeReply(string message, EnumChatType type, long nowMs)
        {
            pending.RemoveAll(reply => reply.Deadline < nowMs);
            if (type != EnumChatType.CommandSuccess && type != EnumChatType.CommandError)
                return null;

            PendingReply answered = pending.Find(reply => matcher.IsReplyTo(reply.Kind, message));
            if (answered != null)
                pending.Remove(answered);
            return answered;
        }
    }
}
