using Egocarib.AutoMapMarkers.Settings;
using Egocarib.AutoMapMarkers.Utilities;
using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace Egocarib.AutoMapMarkers.GUI
{
    /// <summary>
    /// Mod system for our mod's settings GUI. Loaded only on the client side.
    /// </summary>
    public class MapMarkerGUISystem : ModSystem
    {
        private GuiDialog mapMarkerDialog;
        public ICoreClientAPI ClientAPI;
        public const string HotkeyCustom1 = "egocarib_hkCustomMarker1";
        public const string HotkeyCustom2 = "egocarib_hkCustomMarker2";
        public const string HotkeyCustom3 = "egocarib_hkCustomMarker3";
        public const string HotkeyDeleteMarker = "egocarib_hkDeleteNearestMarker";
        public const string HotkeyDetectMarker = "egocarib_hkDetectMarker";
        private bool RegisteredCustomHotkeys = false;
        private bool RegisteredDeleteHotkey = false;
        private bool RegisteredDetectHotkey = false;

        public override bool ShouldLoad(EnumAppSide forSide)
        {
            return forSide == EnumAppSide.Client;
        }

        public override void StartClientSide(ICoreClientAPI clientAPI)
        {
            ClientAPI = clientAPI;
            mapMarkerDialog = new MapMarkerGUI(ClientAPI, RegisterCustomHotkeys, RegisterDeleteHotkey, RegisterDetectHotkey);
            ClientAPI.Event.BlockTexturesLoaded += RegisterHotkeys;
            ClientAPI.Event.LevelFinalize += ShowDisabledReminder;
        }

        /// <summary>
        /// A few seconds after joining a world, tells the player how to enable the mod if it's disabled.
        /// Shown on a limited number of joins in total; the remaining count is saved in the settings.
        /// </summary>
        private void ShowDisabledReminder()
        {
            ClientAPI.Event.RegisterCallback(_ =>
            {
                MapMarkerConfig.Settings settings = MapMarkerConfig.GetSettings(ClientAPI, false, false);
                if (settings == null || !settings.DisableAllModFeatures || settings.DisabledRemindersLeft <= 0)
                    return;

                // Count it only once a settings file exists: on a new install, writing the file now would
                // stop the server's default settings from being downloaded.
                settings.DisabledRemindersLeft--;
                if (MapMarkerConfig.CheckIfSettingsExist(ClientAPI))
                    MapMarkerConfig.SaveSettings(ClientAPI, settings);
                string hotkey = ClientAPI.Input.GetHotKeyByCode(MapMarkerGUI.HotkeyCode)?.CurrentMapping?.ToString();
                ClientAPI.ShowChatMessage(Lang.Get("egocarib-mapmarkers:disabled-reminder", hotkey, settings.DisabledRemindersLeft));
            }, 3000);
        }

        private void RegisterHotkeys()
        {
            ClientAPI.Input.RegisterHotKey(
                hotkeyCode: MapMarkerGUI.HotkeyCode,
                name: Lang.Get("egocarib-mapmarkers:config-keybind-name"),
                key: GlKeys.M,
                type: HotkeyType.GUIOrOtherControls,
                altPressed: false, ctrlPressed: true, shiftPressed: true);

            ClientAPI.Input.SetHotKeyHandler(hotkeyCode: MapMarkerGUI.HotkeyCode, handler: ToggleGUI);

            MapMarkerConfig.Settings settings = MapMarkerConfig.GetSettings(ClientAPI, false, false);
            if (settings != null)
            {
                if (settings.EnableDetectHotkey)
                {
                    RegisterDetectHotkey();
                }
                if (settings.EnableCustomHotkeys)
                {
                    RegisterCustomHotkeys();
                }
                if (settings.EnableWaypointDeletionHotkey)
                {
                    RegisterDeleteHotkey();
                }
            }
        }

        private void RegisterCustomHotkeys()
        {
            if (!RegisteredCustomHotkeys)
            {
                RegisteredCustomHotkeys = true;
                string prefix = Lang.Get("egocarib-mapmarkers:modname") + ": ";

                ClientAPI.Input.RegisterHotKey(
                    hotkeyCode: HotkeyCustom1,
                    name: prefix + Lang.Get("egocarib-mapmarkers:config-keybind-custom1"),
                    key: GlKeys.Keypad1,
                    type: HotkeyType.GUIOrOtherControls,
                    altPressed: true, ctrlPressed: true, shiftPressed: false);
                ClientAPI.Input.RegisterHotKey(
                    hotkeyCode: HotkeyCustom2,
                    name: prefix + Lang.Get("egocarib-mapmarkers:config-keybind-custom2"),
                    key: GlKeys.Keypad2,
                    type: HotkeyType.GUIOrOtherControls,
                    altPressed: true, ctrlPressed: true, shiftPressed: false);
                ClientAPI.Input.RegisterHotKey(
                    hotkeyCode: HotkeyCustom3,
                    name: prefix + Lang.Get("egocarib-mapmarkers:config-keybind-custom3"),
                    key: GlKeys.Keypad3,
                    type: HotkeyType.GUIOrOtherControls,
                    altPressed: true, ctrlPressed: true, shiftPressed: false);

                ClientAPI.Input.SetHotKeyHandler(hotkeyCode: HotkeyCustom1, handler: AddCustomMapMarker1);
                ClientAPI.Input.SetHotKeyHandler(hotkeyCode: HotkeyCustom2, handler: AddCustomMapMarker2);
                ClientAPI.Input.SetHotKeyHandler(hotkeyCode: HotkeyCustom3, handler: AddCustomMapMarker3);
            }
        }

        private void RegisterDeleteHotkey()
        {
            if (!RegisteredDeleteHotkey)
            {
                RegisteredDeleteHotkey = true;
                string prefix = Lang.Get("egocarib-mapmarkers:modname") + ": ";

                ClientAPI.Input.RegisterHotKey(
                    hotkeyCode: HotkeyDeleteMarker,
                    name: prefix + Lang.Get("egocarib-mapmarkers:config-keybind-delete-nearest"),
                    key: GlKeys.Keypad0,
                    type: HotkeyType.GUIOrOtherControls,
                    altPressed: true, ctrlPressed: true, shiftPressed: false);

                ClientAPI.Input.SetHotKeyHandler(hotkeyCode: HotkeyDeleteMarker, handler: DeleteNearestMapMarker);
            }
        }

        private void RegisterDetectHotkey()
        {
            if (!RegisteredDetectHotkey)
            {
                RegisteredDetectHotkey = true;
                string prefix = Lang.Get("egocarib-mapmarkers:modname") + ": ";

                ClientAPI.Input.RegisterHotKey(
                    hotkeyCode: HotkeyDetectMarker,
                    name: prefix + Lang.Get("egocarib-mapmarkers:config-keybind-detect"),
                    key: GlKeys.M,
                    type: HotkeyType.GUIOrOtherControls,
                    altPressed: true, ctrlPressed: false, shiftPressed: false);

                ClientAPI.Input.SetHotKeyHandler(hotkeyCode: HotkeyDetectMarker, handler: DetectAndMarkLookedAtTarget);
            }
        }

        public bool DetectAndMarkLookedAtTarget(KeyCombination keyCombo)
        {
            var settings = MapMarkerConfig.GetSettings(ClientAPI);
            if (settings?.EnableDetectHotkey == true)
            {
                Events.DetectionHandler.IdentifyAndMarkTarget(settings);
            }
            return true;
        }

        /// <summary>
        /// Opens or closes the Map Marker GUI when the hotkey is pressed.
        /// </summary>
        private bool ToggleGUI(KeyCombination keyCombo)
        {
            if (mapMarkerDialog.IsOpened())
            {
                mapMarkerDialog.TryClose();
            }
            else
            {
                mapMarkerDialog.TryOpen();
            }
            return true;
        }

        public bool AddCustomMapMarker1(KeyCombination keyCombo) => AddCustomMapMarker(1);
        public bool AddCustomMapMarker2(KeyCombination keyCombo) => AddCustomMapMarker(2);
        public bool AddCustomMapMarker3(KeyCombination keyCombo) => AddCustomMapMarker(3);

        /// <summary>
        /// Event raised when the player presses a custom map marker hotkey.
        /// Validates settings and then kicks off the creation request
        /// </summary>
        public bool AddCustomMapMarker(int index)
        {
            try
            {
                var settings = MapMarkerConfig.GetSettings(ClientAPI);
                if (settings.EnableCustomHotkeys)
                {
                    var customMarkerSettings = settings.AutoMapMarkers.Custom.SettingByIndex(index);
                    if (customMarkerSettings.Enabled)
                    {
                        EntityPos pos = ClientAPI.World.Player.Entity.Pos;
                        if (pos != null)
                        {
                            MapMarkerMod.Network.RequestAddWaypoint(
                                position: pos.XYZ,
                                settings: customMarkerSettings,
                                sendChatMessage: settings.ChatNotifyOnWaypointCreation);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                MessageUtil.LogError($"Exception attempting to add custom map marker #{index} - {e.Message}");
            }
            return true;
        }

        /// <summary>
        /// Event raised when the player presses the hotkey to delete nearest waypoint.
        /// Validates settings and then kicks off the deletion request.
        /// </summary>
        public bool DeleteNearestMapMarker(KeyCombination keyCombo)
        {
            var settings = MapMarkerConfig.GetSettings(ClientAPI);
            if (settings.EnableWaypointDeletionHotkey)
            {
                bool chatNotify = settings.ChatNotifyOnWaypointDeletion;
                MapMarkerMod.Network.RequestDeleteNearestWaypoint(chatNotify);
            }
            else
            {
                MessageUtil.Chat("Auto Map Markers: You pressed the delete map marker hotkey, but deleting map markers is not"
                    + " enabled in the mod settings.");
            }
            return true;
        }
    }
}
