using Egocarib.AutoMapMarkers.Utilities;
using Egocarib.AutoMapMarkers.Waypoints;
using HarmonyLib;
using System;
using Vintagestory.API.Common;

namespace Egocarib.AutoMapMarkers.Patches
{
    /// <summary>
    /// Hides the server's replies to the /waypoint commands the mod sends on the player's behalf
    /// (used when the server doesn't have the mod). Only replies to our own silent commands are hidden.
    /// Client-only category: applied by <see cref="HarmonyAgent.HarmonizeClient"/>.
    /// </summary>
    [HarmonyPatchCategory(HarmonyAgent.ClientOnlyCategory)]
    [HarmonyPatch(typeof(Vintagestory.Client.NoObf.HudDialogChat), "OnNewServerToClientChatLine")]
    public static class ChatHud
    {
        public static bool Prefix(string message, EnumChatType chattype)
        {
            try
            {
                var sender = WaypointCommandSetup.Sender;
                return sender == null || !sender.HandleCommandReply(message, chattype);
            }
            catch (Exception e)
            {
                MessageUtil.LogError($"Chat reply check failed: {e}");
                return true;
            }
        }
    }
}
