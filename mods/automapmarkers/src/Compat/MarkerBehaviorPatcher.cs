using Egocarib.AutoMapMarkers.BlockBehavior;
using Egocarib.AutoMapMarkers.EntityBehavior;
using Egocarib.AutoMapMarkers.Utilities;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Egocarib.AutoMapMarkers.Compat
{
    /// <summary>
    /// Adds the mod's marker behaviors to blocks and traders on the client when the server didn't
    /// (a server without the mod never applies <c>assets/automapmarkers/patches/*.json</c>).
    /// Where the server did, the behaviors are already present and nothing is added.
    /// </summary>
    public static class MarkerBehaviorPatcher
    {
        private const string GameDomain = "game";
        private const string TraderPathPrefix = "trader-";

        private static ICoreClientAPI capi;

        /// <summary>Hooks world-load and entity events.</summary>
        public static void Register(ICoreClientAPI api)
        {
            capi = api;
            api.Event.LevelFinalize += OnLevelFinalize;
            api.Event.OnEntitySpawn += AttachToTrader;
            api.Event.OnEntityLoaded += AttachToTrader;
        }

        /// <summary>Unhooks the events registered by <see cref="Register"/>.</summary>
        public static void Unregister(ICoreClientAPI api)
        {
            api.Event.LevelFinalize -= OnLevelFinalize;
            api.Event.OnEntitySpawn -= AttachToTrader;
            api.Event.OnEntityLoaded -= AttachToTrader;
            capi = null;
        }

        /// <summary>
        /// Which of the mod's behaviors a vanilla block should have, or null.
        /// Must match <c>assets/automapmarkers/patches/*.json</c> (fruitingbush.json,
        /// log-withresin.json, looseores.json); <see cref="VerifyAgainstServerPatches"/> logs any mismatch.
        /// </summary>
        internal static Type BehaviorTypeFor(string blockPath)
        {
            if (blockPath == null)
                return null;
            if (blockPath.StartsWith("fruitingbush-", StringComparison.Ordinal)
                || blockPath.StartsWith("log-resin", StringComparison.Ordinal))
                return typeof(HarvestMarkerBehavior);
            if (blockPath.StartsWith("looseores-", StringComparison.Ordinal))
                return typeof(LooseOresMarkerBehavior);
            return null;
        }

        private static void OnLevelFinalize()
        {
            if (capi == null)
                return;

            List<Block> vanillaBlocks = capi.World.Blocks
                .Where(block => block?.Code != null && block.Code.Domain == GameDomain)
                .ToList();

            VerifyAgainstServerPatches(vanillaBlocks);

            int attached = 0;
            foreach (Block block in vanillaBlocks)
            {
                Type behaviorType = BehaviorTypeFor(block.Code.Path);
                if (behaviorType == null || block.HasBehavior(behaviorType))
                    continue;

                var behavior = (Vintagestory.API.Common.BlockBehavior)Activator.CreateInstance(behaviorType, block);
                behavior.Initialize(new JsonObject(new JObject()));
                block.BlockBehaviors = block.BlockBehaviors.Append(behavior).ToArray();
                block.CollectibleBehaviors = block.CollectibleBehaviors.Append(behavior).ToArray();
                attached++;
            }

            if (attached > 0)
                MessageUtil.Log($"Added marker behaviors to {attached} blocks client-side.");
        }

        /// <summary>
        /// Logs an error when a block already carries one of the mod's behaviors (from the server's
        /// patches) but <see cref="BehaviorTypeFor"/> disagrees, i.e. the table and patch files drifted.
        /// Logged once per behavior type.
        /// </summary>
        private static void VerifyAgainstServerPatches(List<Block> vanillaBlocks)
        {
            var reportedTypes = new HashSet<Type>();
            foreach (Block block in vanillaBlocks)
            {
                foreach (Type ourType in new[] { typeof(HarvestMarkerBehavior), typeof(LooseOresMarkerBehavior) })
                {
                    if (!block.HasBehavior(ourType) || BehaviorTypeFor(block.Code.Path) == ourType)
                        continue;
                    if (reportedTypes.Add(ourType))
                        MessageUtil.LogError($"Block {block.Code} has {ourType.Name} from the server's patches, but MarkerBehaviorPatcher maps it to "
                            + $"{BehaviorTypeFor(block.Code.Path)?.Name ?? "nothing"}. The patch files and MarkerBehaviorPatcher disagree.");
                }
            }
        }

        /// <summary>Adds the trader marker behavior to a vanilla trader if it's missing.</summary>
        private static void AttachToTrader(Entity entity)
        {
            if (entity?.Code == null || entity.Code.Domain != GameDomain
                || !entity.Code.Path.StartsWith(TraderPathPrefix, StringComparison.Ordinal))
                return;
            if (entity.HasBehavior<TraderMarkerBehavior>())
                return;

            entity.AddBehavior(new TraderMarkerBehavior(entity));
        }
    }
}
