using Egocarib.AutoMapMarkers.Utilities;
using HarmonyLib;
using System.Reflection;

namespace Egocarib.AutoMapMarkers.Patches
{
    public static class HarmonyAgent
    {
        public static Harmony harmonyInstance;
        public const string harmonyID = "Egocarib.AutoMapMarkers.Patches";

        /// <summary>
        /// Patch category for patches on client-only game types (e.g. the chat HUD). Loading those
        /// types can require client libraries a dedicated server may not ship, so they are applied
        /// only on the client.
        /// </summary>
        public const string ClientOnlyCategory = "ClientOnly";
        private static bool clientPatchesApplied;

        /// <summary>
        /// Applies the mod's Harmony patches.
        /// </summary>
        public static void Harmonize()
        {
            if (harmonyInstance == null)
            {
                harmonyInstance = new Harmony(harmonyID);
                harmonyInstance.PatchAllUncategorized(Assembly.GetAssembly(typeof(HarmonyAgent)));
                LogPatchedMethods();
            }
        }

        /// <summary>
        /// Applies the client-only patches. Call from StartClientSide, after <see cref="Harmonize"/>.
        /// </summary>
        public static void HarmonizeClient()
        {
            if (harmonyInstance != null && !clientPatchesApplied)
            {
                clientPatchesApplied = true;
                harmonyInstance.PatchCategory(Assembly.GetAssembly(typeof(HarmonyAgent)), ClientOnlyCategory);
                LogPatchedMethods();
            }
        }

        private static void LogPatchedMethods()
        {
            string patchedMethods = "";
            foreach (var method in harmonyInstance.GetPatchedMethods())
            {
                patchedMethods += string.IsNullOrEmpty(patchedMethods) ? "" : ", ";
                patchedMethods += method.Name;
            }
            MessageUtil.Log("Patched methods: " + patchedMethods);
        }

        /// <summary>
        /// Removes the mod's Harmony patches and disposes of the Harmony instance.
        /// </summary>
        public static void Deharmonize()
        {
            harmonyInstance?.UnpatchAll(harmonyID);
            harmonyInstance = null;
            clientPatchesApplied = false;
        }
    }
}
