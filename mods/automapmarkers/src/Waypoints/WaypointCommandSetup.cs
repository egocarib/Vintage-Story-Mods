using Egocarib.AutoMapMarkers.Utilities;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace Egocarib.AutoMapMarkers.Waypoints
{
    /// <summary>
    /// Sets up the /waypoint command transport on the client (used when the server doesn't have the mod):
    /// creates the <see cref="WaypointCommandSender"/> and sends its queued commands on a game tick.
    /// </summary>
    public static class WaypointCommandSetup
    {
        /// <summary>The client's command sender; null when not registered.</summary>
        public static WaypointCommandSender Sender { get; private set; }

        private static ICoreClientAPI capi;
        private static long SendListenerId;

        /// <summary>Creates the sender and starts sending once the world has loaded.</summary>
        public static void Register(ICoreClientAPI api)
        {
            capi = api;
            Sender = CreateSender(api);
            api.Event.LevelFinalize += StartSending;
        }

        /// <summary>Stops sending and drops the sender and anything still queued.</summary>
        public static void Unregister(ICoreClientAPI api)
        {
            api.Event.LevelFinalize -= StartSending;
            if (SendListenerId != 0)
                api.Event.UnregisterGameTickListener(SendListenerId);
            SendListenerId = 0;
            Sender?.ClearCommandQueue();
            Sender = null;
            capi = null;
        }

        /// <summary>
        /// Builds the sender. Its view of the player's waypoints is the client's synced copy, limited to
        /// waypoints the player owns (the list /waypoint remove indexes into).
        /// </summary>
        private static WaypointCommandSender CreateSender(ICoreClientAPI api)
        {
            WaypointMapLayer waypointLayer = null;
            IReadOnlyList<Waypoint> OwnWaypoints()
            {
                waypointLayer ??= api.ModLoader.GetModSystem<WorldMapManager>()?.MapLayers
                    .OfType<WaypointMapLayer>().FirstOrDefault();
                string playerUid = api.World.Player?.PlayerUID;
                if (waypointLayer == null || playerUid == null)
                    return null;
                return waypointLayer.ownWaypoints.Where(wp => wp.OwningPlayerUid == playerUid).ToList();
            }

            // The server replies in its own language (English by default), not the player's, so match
            // the English templates as well as the player's language.
            Lang.AvailableLanguages.TryGetValue("en", out ITranslationService english);
            var replyMatcher = new WaypointReplyMatcher(
                new[] { "Ok, waypoint nr. {0} added", "command-waypoint-notext" }
                    .SelectMany(key => new[] { Lang.GetUnformatted(key), english?.GetUnformatted(key) }).Distinct(),
                new[] { "Ok, deleted waypoint.", "You have no waypoints to delete", "Invalid waypoint number, valid ones are 0..{0}" }
                    .SelectMany(key => new[] { Lang.GetUnformatted(key), english?.GetUnformatted(key) }).Distinct());

            var ledger = new ClientWaypointLedger(() => api.World.ElapsedMilliseconds, OwnWaypoints);
            return new WaypointCommandSender(
                ledger,
                command => api.SendChatMessage(command, GlobalConstants.GeneralChatGroup, null),
                () => api.World.Player.Entity.Pos.XYZ,
                () => api.World.DefaultSpawnPosition.AsBlockPos,
                replyMatcher,
                () => api.World.ElapsedMilliseconds);
        }

        private static void StartSending()
        {
            if (capi == null || Sender == null)
                return;
            RequestWaypointSync(capi);
            SendListenerId = capi.Event.RegisterGameTickListener(
                _ => Sender?.SendNextCommand(), WaypointCommandSender.SendIntervalMs);
        }

        /// <summary>
        /// The server only sends the player's waypoints when the map or minimap reports a view change
        /// (or after a waypoint command). With the minimap hidden, the client's copy would stay empty, so
        /// send one view-change for the player's chunk to get the current list right away.
        /// </summary>
        private static void RequestWaypointSync(ICoreClientAPI api)
        {
            var mapChannel = api.Network.GetChannel("worldmap") as IClientNetworkChannel;
            var playerPos = api.World.Player?.Entity?.Pos;
            if (mapChannel == null || !mapChannel.Connected || playerPos == null)
                return;

            int chunkX = (int)playerPos.X / GlobalConstants.ChunkSize;
            int chunkZ = (int)playerPos.Z / GlobalConstants.ChunkSize;
            mapChannel.SendPacket(new OnViewChangedPacket { X1 = chunkX, Z1 = chunkZ, X2 = chunkX, Z2 = chunkZ });
        }
    }
}
