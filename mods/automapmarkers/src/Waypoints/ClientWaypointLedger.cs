using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Egocarib.AutoMapMarkers.Waypoints
{
    /// <summary>
    /// Client-side bookkeeping for the chat-command transport: the player's waypoints as the server
    /// last confirmed them, plus the add and delete requests we have made that the server hasn't
    /// reflected yet. Used so duplicate checks and delete indexes account for commands in flight.
    /// </summary>
    public sealed class ClientWaypointLedger
    {
        /// <summary>How long to wait for the server to confirm a request before forgetting it.</summary>
        public const long UnconfirmedTimeoutMs = 30000;

        private readonly Func<long> nowMs;
        private readonly Func<IReadOnlyList<Waypoint>> confirmedSource;

        private readonly List<(Waypoint Waypoint, long ExpiresAt)> requestedAdds = new List<(Waypoint, long)>();
        private readonly Dictionary<string, long> requestedDeletes = new Dictionary<string, long>();
        private readonly Dictionary<string, long> sentDeletes = new Dictionary<string, long>();

        /// <param name="nowMs">Current time in milliseconds.</param>
        /// <param name="confirmedSource">The player's own waypoints as last synced from the server.</param>
        public ClientWaypointLedger(Func<long> nowMs, Func<IReadOnlyList<Waypoint>> confirmedSource)
        {
            this.nowMs = nowMs;
            this.confirmedSource = confirmedSource;
        }

        /// <summary>The player's own waypoints as last synced from the server.</summary>
        public IReadOnlyList<Waypoint> ConfirmedWaypoints() => confirmedSource() ?? Array.Empty<Waypoint>();

        /// <summary>Remembers a marker we asked the server to add.</summary>
        public void MarkAddRequested(Waypoint requested)
        {
            requestedAdds.Add((requested, nowMs() + UnconfirmedTimeoutMs));
        }

        /// <summary>
        /// Requested markers the server hasn't confirmed yet. Drops entries that expired or that now
        /// appear in the confirmed list.
        /// </summary>
        public IReadOnlyList<Waypoint> UnconfirmedWaypoints()
        {
            long now = nowMs();
            IReadOnlyList<Waypoint> confirmed = ConfirmedWaypoints();
            requestedAdds.RemoveAll(entry => entry.ExpiresAt < now || IsConfirmed(entry.Waypoint, confirmed));
            return requestedAdds.Select(entry => entry.Waypoint).ToList();
        }

        /// <summary>
        /// The server's copy of a marker we asked it to add, or null if it hasn't appeared in the sync yet.
        /// </summary>
        public Waypoint FindConfirmedWaypoint(Waypoint requested)
        {
            return ConfirmedWaypoints().FirstOrDefault(wp => IsSameMarker(wp, requested));
        }

        /// <summary>
        /// Confirmed waypoints minus those queued for deletion, followed by unconfirmed adds:
        /// what the server's list should look like once our commands are applied.
        /// </summary>
        public IEnumerable<Waypoint> ExpectedWaypoints()
        {
            return ConfirmedWaypoints().Where(wp => !IsDeleteRequested(wp)).Concat(UnconfirmedWaypoints());
        }

        /// <summary>
        /// Marks a waypoint as queued for deletion. Also forgets unconfirmed adds at the same spot,
        /// so a marker requested and then removed doesn't block a new one there.
        /// </summary>
        public void MarkDeleteRequested(Waypoint target)
        {
            requestedDeletes[IdentityOf(target)] = nowMs() + UnconfirmedTimeoutMs;
            requestedAdds.RemoveAll(entry => entry.Waypoint.Position != null && target.Position != null
                && entry.Waypoint.Position.HorizontalSquareDistanceTo(target.Position) < 1.0);
        }

        /// <summary>True if a delete is queued for this waypoint (sent or not).</summary>
        public bool IsDeleteRequested(Waypoint wp) => IsLive(requestedDeletes, wp);

        /// <summary>Marks that the remove command for this waypoint has actually been sent.</summary>
        public void MarkDeleteSent(Waypoint target)
        {
            sentDeletes[IdentityOf(target)] = nowMs() + UnconfirmedTimeoutMs;
        }

        /// <summary>
        /// Forgets that a remove is in flight: the server has answered it, so its re-sync has already
        /// arrived and the remove no longer shifts later indexes.
        /// </summary>
        public void ClearDeleteSent(Waypoint target)
        {
            sentDeletes.Remove(IdentityOf(target));
        }

        /// <summary>True if the remove command was sent but the server hasn't re-synced yet.</summary>
        public bool IsDeleteSent(Waypoint wp) => IsLive(sentDeletes, wp);

        /// <summary>
        /// Stable key for a waypoint: its Guid, or position + title for waypoints without one
        /// (older saves).
        /// </summary>
        public static string IdentityOf(Waypoint wp)
        {
            if (!string.IsNullOrEmpty(wp.Guid))
                return wp.Guid;
            return string.Format(CultureInfo.InvariantCulture, "{0}/{1}/{2}/{3}",
                wp.Position?.X, wp.Position?.Y, wp.Position?.Z, wp.Title);
        }

        /// <summary>Forgets all requests (e.g. when leaving a world).</summary>
        public void Clear()
        {
            requestedAdds.Clear();
            requestedDeletes.Clear();
            sentDeletes.Clear();
        }

        private bool IsLive(Dictionary<string, long> marks, Waypoint wp)
        {
            string key = IdentityOf(wp);
            if (!marks.TryGetValue(key, out long expiresAt))
                return false;
            if (expiresAt >= nowMs())
                return true;
            marks.Remove(key);
            return false;
        }

        private static bool IsConfirmed(Waypoint requested, IReadOnlyList<Waypoint> confirmed)
        {
            return confirmed.Any(wp => IsSameMarker(wp, requested));
        }

        private static bool IsSameMarker(Waypoint confirmed, Waypoint requested)
        {
            return confirmed?.Position != null && requested.Position != null
                && confirmed.Position.SquareDistanceTo(requested.Position) < 1.0
                && WaypointRules.MatchingWaypointTitle(confirmed.Title, requested.Title)
                && confirmed.Icon == requested.Icon
                && confirmed.Color == requested.Color;
        }
    }
}
