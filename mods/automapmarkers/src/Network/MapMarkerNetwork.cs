using Egocarib.AutoMapMarkers.Settings;
using Egocarib.AutoMapMarkers.Utilities;
using Egocarib.AutoMapMarkers.Waypoints;
using ProtoBuf;
using System;
using System.IO;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using static Egocarib.AutoMapMarkers.Settings.MapMarkerConfig.Settings;

namespace Egocarib.AutoMapMarkers.Network
{
    /// <summary>
    /// Data required for handling client waypoint creation requests.
    /// </summary>
    [ProtoContract]
    public class ClientWaypointRequest
    {
        [ProtoMember(1)]
        public Vec3d waypointPosition;
        [ProtoMember(2)]
        public AutoMapMarkerSetting waypointSettings;
        [ProtoMember(3)]
        public bool sendChatMessageToPlayer;
        [ProtoMember(4)]
        public string dynamicTitleComponent;
        [ProtoMember(5)]
        public bool includeCoordinates;
    }

    [ProtoContract]
    public class ClientDefaultSettingsRequest
    {
        //Stub class used only for making an identifiable request to the server
    }

    [ProtoContract]
    public class ServerSettingsResponse
    {
        [ProtoMember(1)]
        public string SettingsJson { get; set; }
    }

    [ProtoContract]
    public class ClientWaypointDeleteRequest
    {
        [ProtoMember(1)]
        public bool sendChatMessageToPlayer;
        [ProtoMember(2)]
        public Vec3d targetPosition;
        [ProtoMember(3)]
        public string titlePattern;
        [ProtoMember(4)]
        public double maxRadius;
    }

    /// <summary>
    /// Network handler for Auto Map Markers mod. Facilitates communication between the
    /// client, which may request that a waypoint be created, and the server, which creates 
    /// the waypoints and syncs them back to the client. When the server doesn't have the mod,
    /// client requests go through <see cref="WaypointCommandSetup.Sender"/> (vanilla /waypoint commands) instead.
    /// </summary>
    public class MapMarkerNetwork
    {
        public EnumAppSide Side;
        public ICoreAPI CoreAPI;
        public IServerNetworkChannel ServerNetworkChannel;
        public IClientNetworkChannel ClientNetworkChannel;
        public const string ChannelID = "Egocarib.AutoMapMarkers.Network.MapMarkerChannel";
        private const int HandshakeIntervalMs = 1000;
        private const int MaxConnectionAttempts = 9;
        private long HandshakeCallbackId;
        private int ConnectionCheckAttempts = 0;

        /// <summary>
        /// Test switch: always use the /waypoint command transport, even when the server has the mod
        /// (e.g. in single player). Set with the AMM_TEST_NO_SERVER_MOD environment variable.
        /// </summary>
        private static readonly bool ForceCommandTransport =
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AMM_TEST_NO_SERVER_MOD"));

        /// <summary>True when the server has the mod, so requests use the mod's network channel.</summary>
        private bool ServerHasMod => !ForceCommandTransport && ClientNetworkChannel?.Connected == true;

        /// <summary>
        /// False when the server would refuse /waypoint commands: maps are disallowed in the world
        /// config, or the player lacks the chat privilege the command requires.
        /// </summary>
        private bool CanUseWaypointCommands
        {
            get
            {
                var clientAPI = CoreAPI as ICoreClientAPI;
                IClientPlayer player = clientAPI?.World?.Player;
                if (player == null)
                    return false;
                return clientAPI.World.Config.GetBool("allowMap", true)
                    && Array.IndexOf(player.Privileges, Privilege.chat) >= 0;
            }
        }
        private bool WaypointCommandsUnavailableLogged;

        public MapMarkerNetwork(ICoreAPI api)
        {
            Side = api.Side;
            CoreAPI = api;
            if (Side == EnumAppSide.Server)
            {
                ConfigureServer(api as ICoreServerAPI);
            }
            else
            {
                ConfigureClient(api as ICoreClientAPI);
                InitiateHandshakeWithServer();
            }
        }

        /// <summary>
        /// Configures the client side of the network channel.
        /// </summary>
        /// <remarks>
        /// Side: client only
        /// </remarks>
        private void ConfigureClient(ICoreClientAPI clientAPI)
        {
            ClientNetworkChannel = clientAPI.Network
                .RegisterChannel(ChannelID)
                .RegisterMessageType(typeof(ClientDefaultSettingsRequest))
                .RegisterMessageType(typeof(ServerSettingsResponse))
                .RegisterMessageType(typeof(ClientWaypointRequest))
                .RegisterMessageType(typeof(ClientWaypointDeleteRequest))
                .SetMessageHandler<ServerSettingsResponse>(OnReceiveDefaultSettingsFromServer);
        }

        /// <summary>
        /// Configures the server side of the network channel.
        /// </summary>
        /// <remarks>
        /// Side: server only
        /// </remarks>
        private void ConfigureServer(ICoreServerAPI serverAPI)
        {
            ServerNetworkChannel = serverAPI.Network
                .RegisterChannel(ChannelID)
                .RegisterMessageType(typeof(ClientDefaultSettingsRequest))
                .RegisterMessageType(typeof(ServerSettingsResponse))
                .RegisterMessageType(typeof(ClientWaypointRequest))
                .RegisterMessageType(typeof(ClientWaypointDeleteRequest))
                .SetMessageHandler<ClientDefaultSettingsRequest>(OnClientDefaultSettingsRequest)
                .SetMessageHandler<ClientWaypointDeleteRequest>(OnClientWaypointDeleteRequest)
                .SetMessageHandler<ClientWaypointRequest>(OnClientWaypointRequest);
        }

        /// <summary>
        /// Server-side handler - receives a waypoint creation request arriving from a client.
        /// </summary>
        /// <remarks>
        /// Side: server only
        /// </remarks>
        private void OnClientWaypointRequest(IPlayer fromPlayer, ClientWaypointRequest request)
        {
            IServerPlayer serverPlayer = fromPlayer as IServerPlayer;
            if (serverPlayer == null)
            {
                MessageUtil.LogError("Couldn't fulfill map marker creation request - unable to resolve ServerPlayer associated with request.");
                return;
            }
            WaypointUtil waypointUtil = new WaypointUtil(serverPlayer);
            waypointUtil.AddWaypoint(request.waypointPosition, request.waypointSettings, request.sendChatMessageToPlayer, request.dynamicTitleComponent, request.includeCoordinates);
        }

        /// <summary>
        /// Server-side handler - receives a waypoint deletion request arriving from a client.
        /// </summary>
        /// <remarks>
        /// Side: server only
        /// </remarks>
        private void OnClientWaypointDeleteRequest(IPlayer fromPlayer, ClientWaypointDeleteRequest request)
        {
            IServerPlayer serverPlayer = fromPlayer as IServerPlayer;
            if (serverPlayer == null)
            {
                MessageUtil.LogError("Couldn't fulfill map marker deletion request - unable to resolve ServerPlayer associated with request.");
                return;
            }
            WaypointUtil waypointUtil = new WaypointUtil(serverPlayer);
            waypointUtil.DeleteNearestWaypoint(request.sendChatMessageToPlayer,
                request.targetPosition, request.titlePattern,
                request.maxRadius > 0 ? request.maxRadius : double.MaxValue);
        }

        /// <summary>
        /// Server-side handler - If the client does not already have Auto Map Marker settings saved, they will
        /// make this request to the server to download the server's default settings for Auto Map Marker mod.
        /// </summary>
        /// <remarks>
        /// Side: server only
        /// </remarks>
        private void OnClientDefaultSettingsRequest(IPlayer fromPlayer, ClientDefaultSettingsRequest request)
        {
            string settingsPath = Path.Combine(
                MapMarkerConfig.GetModConfigPath(CoreAPI),
                MarkerSettingsPersistence.SettingsFolder,
                MarkerSettingsPersistence.SettingsFileName);

            string json = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
            ServerNetworkChannel.SendPacket(
                new ServerSettingsResponse { SettingsJson = json },
                new[] { fromPlayer as IServerPlayer });
        }

        /// <summary>
        /// Client-side handler - Accepts default Auto Map Marker settings from the server.
        /// </summary>
        /// <remarks>
        /// Side: client only
        /// </remarks>
        private void OnReceiveDefaultSettingsFromServer(ServerSettingsResponse response)
        {
            if (!string.IsNullOrEmpty(response.SettingsJson))
            {
                string settingsDir = Path.Combine(
                    MapMarkerConfig.GetModConfigPath(CoreAPI),
                    MarkerSettingsPersistence.SettingsFolder);
                if (!Directory.Exists(settingsDir))
                    Directory.CreateDirectory(settingsDir);

                string settingsPath = Path.Combine(settingsDir, MarkerSettingsPersistence.SettingsFileName);
                File.WriteAllText(settingsPath, response.SettingsJson);
                MessageUtil.Log("Received and saved default settings from server.");
            }
            MapMarkerConfig.ClearCachedClientSettings();
        }

        /// <summary>
        /// Validates that a client request can proceed: correct side, mod enabled.
        /// Returns the current mod settings if valid, or null if the request should be aborted.
        /// </summary>
        private MapMarkerConfig.Settings ValidateClientRequest(string operationName)
        {
            if (Side != EnumAppSide.Client)
            {
                MessageUtil.LogError($"{operationName} unexpectedly requested from server-side thread.");
                return null;
            }
            var modSettings = MapMarkerConfig.GetSettings(MapMarkerMod.CoreAPI);
            if (modSettings == null || modSettings.DisableAllModFeatures)
            {
                MessageUtil.Log($"Suppressed {operationName} - mod features are currently disabled.");
                return null;
            }
            if (!ServerHasMod && !CanUseWaypointCommands)
            {
                if (!WaypointCommandsUnavailableLogged)
                {
                    WaypointCommandsUnavailableLogged = true;
                    MessageUtil.Log("Mod not installed on server, and the server doesn't allow /waypoint commands for this player (maps disabled or no chat privilege) - map markers are unavailable.");
                }
                return null;
            }
            return modSettings;
        }

        /// <summary>
        /// Method called by a client to request that the server create a waypoint on behalf of the client.
        /// </summary>
        /// <remarks>
        /// Side: client only
        /// </remarks>
        public void RequestAddWaypoint(Vec3d position, AutoMapMarkerSetting settings, bool sendChatMessage, string dynamicTitleComponent = null)
        {
            // Disabled markers would be ignored anyway; don't send a request (e.g. one per mined block)
            if (settings != null && !settings.Enabled) return;

            var modSettings = ValidateClientRequest("map marker creation");
            if (modSettings == null) return;

            if (!ServerHasMod)
            {
                WaypointCommandSetup.Sender?.RequestAddWaypoint(position, settings, sendChatMessage, dynamicTitleComponent, modSettings.LabelCoordinates);
                return;
            }

            var waypointRequest = new ClientWaypointRequest
            {
                waypointPosition = position,
                waypointSettings = settings,
                sendChatMessageToPlayer = sendChatMessage,
                dynamicTitleComponent = dynamicTitleComponent,
                includeCoordinates = modSettings.LabelCoordinates
            };
            ClientNetworkChannel.SendPacket(waypointRequest);
        }

        /// <summary>
        /// Method called by a client to request that the server delete a waypoint on behalf of the client.
        /// </summary>
        /// <remarks>
        /// Side: client only
        /// </remarks>
        public void RequestDeleteNearestWaypoint(bool sendChatMessage)
        {
            if (ValidateClientRequest("map marker deletion") == null) return;

            if (!ServerHasMod)
            {
                WaypointCommandSetup.Sender?.RequestDeleteNearestWaypoint(sendChatMessage);
                return;
            }

            var waypointRequest = new ClientWaypointDeleteRequest
            {
                sendChatMessageToPlayer = sendChatMessage
            };
            ClientNetworkChannel.SendPacket(waypointRequest);
        }

        /// <summary>
        /// Method called by a client to request that the server delete a waypoint at a specific position
        /// matching a title pattern, within a given radius.
        /// </summary>
        /// <remarks>
        /// Side: client only
        /// </remarks>
        public void RequestDeleteWaypointAt(Vec3d position, bool sendChatMessage, string titlePattern, double maxRadius)
        {
            if (ValidateClientRequest("map marker deletion") == null) return;

            if (!ServerHasMod)
            {
                WaypointCommandSetup.Sender?.RequestDeleteNearestWaypoint(sendChatMessage, position, titlePattern,
                    maxRadius > 0 ? maxRadius : double.MaxValue);
                return;
            }

            var waypointRequest = new ClientWaypointDeleteRequest
            {
                sendChatMessageToPlayer = sendChatMessage,
                targetPosition = position,
                titlePattern = titlePattern,
                maxRadius = maxRadius
            };
            ClientNetworkChannel.SendPacket(waypointRequest);
        }

        /// <summary>
        /// Checks once per <see cref="HandshakeIntervalMs"/> (on the main thread) whether the server has the mod.
        /// </summary>
        /// <remarks>
        /// Side: client only
        /// </remarks>
        public void InitiateHandshakeWithServer()
        {
            if (Side != EnumAppSide.Client)
            {
                MessageUtil.LogError("Tried to initiate handshake from server-side thread.");
                return;
            }
            HandshakeCallbackId = CoreAPI.Event.RegisterCallback(_ => ClientConnectivityCheck(), HandshakeIntervalMs);
        }

        /// <summary>
        /// Runs until the server acknowledges the handshake, or until <see cref="MaxConnectionAttempts"/>
        /// checks have passed, after which requests use the /waypoint command transport.
        /// </summary>
        /// <remarks>
        /// Side: client only
        /// </remarks>
        private void ClientConnectivityCheck()
        {
            HandshakeCallbackId = 0;
            if (ClientNetworkChannel.Connected)
            {
                if (ForceCommandTransport)
                    MessageUtil.Log("Test override AMM_TEST_NO_SERVER_MOD is set - using /waypoint chat commands even though the server has the mod.");
                else
                    MessageUtil.Log("Successfully established connection with the server.");
                if (!MapMarkerConfig.CheckIfSettingsExist(CoreAPI))
                {
                    MessageUtil.Log("No existing config file detected for Auto Map Marker mod. Downloading the server's default settings for Auto Map Markers.");
                    ClientNetworkChannel.SendPacket(new ClientDefaultSettingsRequest());
                }
            }
            else if (++ConnectionCheckAttempts > MaxConnectionAttempts)
            {
                MessageUtil.Log("Mod not installed on server - using /waypoint chat commands.");
                MapMarkerConfig.GetSettings(CoreAPI); //Ensure that a config file is generated
            }
            else
            {
                HandshakeCallbackId = CoreAPI.Event.RegisterCallback(_ => ClientConnectivityCheck(), HandshakeIntervalMs);
            }
        }

        /// <summary>
        /// Clean up static variables.
        /// </summary>
        /// <remarks>
        /// Side: client and server
        /// </remarks>
        public void Dispose()
        {
            if (HandshakeCallbackId != 0)
            {
                CoreAPI.Event.UnregisterCallback(HandshakeCallbackId);
                HandshakeCallbackId = 0;
            }
        }
    }
}
