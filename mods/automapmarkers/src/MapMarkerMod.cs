using Egocarib.AutoMapMarkers.BlockBehavior;
using Egocarib.AutoMapMarkers.Compat;
using Egocarib.AutoMapMarkers.EntityBehavior;
using Egocarib.AutoMapMarkers.Events;
using Egocarib.AutoMapMarkers.Network;
using Egocarib.AutoMapMarkers.Patches;
using Egocarib.AutoMapMarkers.Settings;
using Egocarib.AutoMapMarkers.Waypoints;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace Egocarib.AutoMapMarkers
{
    public class MapMarkerMod : ModSystem
    {
        public static ICoreAPI CoreAPI;
        public static ICoreServerAPI CoreServerAPI;
        public static ICoreClientAPI CoreClientAPI;
        public static MapMarkerNetwork Network;
        private EnumAppSide InstanceSide;

        /// <summary>
        /// Server/client shared initialization
        /// </summary>
        public override void Start(ICoreAPI api)
        {
            InstanceSide = api.Side;
            CoreAPI = api;
            CoreAPI.RegisterEntityBehaviorClass("egocarib_TraderMarkerBehavior", typeof(TraderMarkerBehavior));
            CoreAPI.RegisterBlockBehaviorClass("egocarib_HarvestMarkerBehavior", typeof(HarvestMarkerBehavior));
            CoreAPI.RegisterBlockBehaviorClass("egocarib_LooseOreMarkerBehavior", typeof(LooseOresMarkerBehavior));
            HarmonyAgent.Harmonize();
        }

        /// <summary>
        /// Server-specific intialization
        /// </summary>
        public override void StartServerSide(ICoreServerAPI api)
        {
            CoreServerAPI = api;
            MapMarkerConfig.EnsureServerSettingsExist(api);
            Network = new MapMarkerNetwork(CoreServerAPI);
        }

        /// <summary>
        /// Client-specific initialization
        /// </summary>
        public override void StartClientSide(ICoreClientAPI api)
        {
            CoreClientAPI = api;
            MapMarkerConfig.InitializeDefinitions(api);
            api.Event.BlockTexturesLoaded += () => MapMarkerConfig.RunDeferredConflictCheck(api);
            Network = new MapMarkerNetwork(CoreClientAPI);
            CoreClientAPI.Input.InWorldAction += DetectionHandler.HandlePlayerSneak;

            HarmonyAgent.HarmonizeClient();
            MarkerBehaviorPatcher.Register(api);
            WaypointCommandSetup.Register(api);
        }

        /// <summary>
        /// Unapplies Harmony patches and disposes of all static variables in the ModSystem.
        /// </summary>
        public override void Dispose()
        {
            HarmonyAgent.Deharmonize();
            // In single player the server and client instances share these statics and may be disposed
            // on different threads at the same time; only the client instance tears down client state.
            if (InstanceSide == EnumAppSide.Client)
            {
                if (CoreClientAPI != null)
                {
                    if (CoreClientAPI.Input != null)
                        CoreClientAPI.Input.InWorldAction -= DetectionHandler.HandlePlayerSneak;
                    WaypointCommandSetup.Unregister(CoreClientAPI);
                    MarkerBehaviorPatcher.Unregister(CoreClientAPI);
                    CoreClientAPI = null;
                }
            }
            // CoreAPI holds whichever side started last; only that side clears it.
            if (CoreAPI?.Side == InstanceSide)
                CoreAPI = null;
            if (InstanceSide == EnumAppSide.Server)
                CoreServerAPI = null;
            if (Network?.Side == InstanceSide)
            {
                Network.Dispose();
                Network = null;
            }
        }
    }
}
