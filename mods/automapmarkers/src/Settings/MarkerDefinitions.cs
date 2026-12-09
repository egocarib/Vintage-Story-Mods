using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Egocarib.AutoMapMarkers.Settings
{
    /// <summary>
    /// The fixed set of marker categories. Each category maps to a GUI tab.
    /// JSON values are case-insensitive: "Flora", "Surface Ore", "Deep Ore", "Other".
    /// </summary>
    [JsonConverter(typeof(MarkerCategoryConverter))]
    public enum MarkerCategory
    {
        Flora,
        SurfaceOre,
        DeepOre,
        Other
    }

    /// <summary>
    /// Case-insensitive JSON converter for <see cref="MarkerCategory"/>.
    /// Accepts "Surface Ore" or "SurfaceOre" (and similar for DeepOre).
    /// </summary>
    public class MarkerCategoryConverter : JsonConverter<MarkerCategory>
    {
        private static readonly Dictionary<string, MarkerCategory> NameMap =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["Flora"] = MarkerCategory.Flora,
                ["Surface Ore"] = MarkerCategory.SurfaceOre,
                ["SurfaceOre"] = MarkerCategory.SurfaceOre,
                ["Deep Ore"] = MarkerCategory.DeepOre,
                ["DeepOre"] = MarkerCategory.DeepOre,
                ["Other"] = MarkerCategory.Other,
            };

        public override MarkerCategory ReadJson(JsonReader reader, Type objectType,
            MarkerCategory existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            string value = reader.Value?.ToString();
            if (value != null && NameMap.TryGetValue(value, out var result))
                return result;
            throw new JsonSerializationException(
                $"Unknown Category '{value}'. Valid values: Flora, Surface Ore, Deep Ore, Other");
        }

        public override void WriteJson(JsonWriter writer, MarkerCategory value, JsonSerializer serializer)
        {
            writer.WriteValue(value switch
            {
                MarkerCategory.SurfaceOre => "Surface Ore",
                MarkerCategory.DeepOre => "Deep Ore",
                MarkerCategory.Other => "Other",
                _ => value.ToString()
            });
        }
    }

    /// <summary>
    /// Determines which detection registry an entry is registered with — i.e., the trigger
    /// context in which the marker fires. <c>Default</c> entries are evaluated at block
    /// placement and entity interaction. <c>Mount</c> entries are evaluated at the moment
    /// the player mounts or dismounts a matching entity (boats, pack animals — anything
    /// mountable). JSON values are case-insensitive.
    /// </summary>
    [JsonConverter(typeof(MarkerTriggerTypeConverter))]
    public enum MarkerTriggerType
    {
        Default,
        Mount
    }

    /// <summary>Case-insensitive JSON converter for <see cref="MarkerTriggerType"/>.</summary>
    public class MarkerTriggerTypeConverter : JsonConverter<MarkerTriggerType>
    {
        private static readonly Dictionary<string, MarkerTriggerType> NameMap =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["Default"] = MarkerTriggerType.Default,
                ["Mount"] = MarkerTriggerType.Mount,
            };

        public override MarkerTriggerType ReadJson(JsonReader reader, Type objectType,
            MarkerTriggerType existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            string value = reader.Value?.ToString();
            if (value != null && NameMap.TryGetValue(value, out var result))
                return result;
            throw new JsonSerializationException(
                $"Unknown TriggerType '{value}'. Valid values: Default, Mount");
        }

        public override void WriteJson(JsonWriter writer, MarkerTriggerType value, JsonSerializer serializer)
        {
            writer.WriteValue(value.ToString());
        }
    }

    /// <summary>
    /// POCO classes for deserializing marker definition JSON files.
    /// These are never sent over the wire (no ProtoContract).
    /// </summary>
    public class MarkerCategoryDef
    {
        public MarkerCategory Category { get; set; }
        public List<MarkerEntryDef> Entries { get; set; } = new List<MarkerEntryDef>();
        public List<MarkerPatchDef> Patches { get; set; }
        /// <summary>Mod IDs that must all be loaded for this category's entries and patches to be used. Empty = no requirement.</summary>
        public List<string> RequiresAllMods { get; set; }
        /// <summary>Mod IDs of which at least one must be loaded for this category's entries and patches to be used. Empty = no requirement.</summary>
        public List<string> RequiresAnyMod { get; set; }
    }

    public class MarkerPatchDef
    {
        public string TargetLabel { get; set; }
        public List<string> AddAssetPaths { get; set; }
        public List<MarkerEntryDef> AddExpandableEntries { get; set; }
        /// <summary>Mod IDs that must all be loaded for this patch to be used. Empty = no requirement.</summary>
        public List<string> RequiresAllMods { get; set; }
        /// <summary>Mod IDs of which at least one must be loaded for this patch to be used. Empty = no requirement.</summary>
        public List<string> RequiresAnyMod { get; set; }
        /// <summary>
        /// Deprecated, undocumented: the key used by HanosThePlacid's fork of this mod, meaning the same
        /// as <see cref="RequiresAnyMod"/>. Read only so definition files written for the fork keep
        /// working; new files should use RequiresAllMods / RequiresAnyMod.
        /// </summary>
        public List<string> RequiredMods { get; set; }
    }

    public class MarkerEntryDef
    {
        public string Label { get; set; }
        public List<string> AssetPaths { get; set; } = new List<string>();
        public List<string> ExcludePaths { get; set; } = new List<string>();
        public bool DynamicTitle { get; set; } = false;
        /// <summary>
        /// Trigger context for this entry. <c>Default</c> entries fire on block placement /
        /// entity interaction; <c>Mount</c> entries fire on mount/dismount. Sub-entries inherit
        /// the parent's value when left at <c>Default</c>.
        /// </summary>
        public MarkerTriggerType TriggerType { get; set; } = MarkerTriggerType.Default;
        public MarkerDefaultsDef Defaults { get; set; } = new MarkerDefaultsDef();
        public List<MarkerEntryDef> ExpandableEntries { get; set; }
        public bool DefaultExpanded { get; set; } = false;
        /// <summary>Mod IDs that must all be loaded for this entry to be used. Empty = no requirement.</summary>
        public List<string> RequiresAllMods { get; set; }
        /// <summary>Mod IDs of which at least one must be loaded for this entry to be used. Empty = no requirement.</summary>
        public List<string> RequiresAnyMod { get; set; }
        /// <summary>
        /// Deprecated, undocumented: the key used by HanosThePlacid's fork of this mod, meaning the same
        /// as <see cref="RequiresAnyMod"/>. Read only so definition files written for the fork keep
        /// working; new files should use RequiresAllMods / RequiresAnyMod.
        /// </summary>
        public List<string> RequiredMods { get; set; }
        /// <summary>Whether this entry came from the protected _core.json file.</summary>
        internal bool IsCore { get; set; } = false;
        /// <summary>The source that provided this entry (e.g. "_core.json", a mod asset path, or a ModConfig filename).</summary>
        internal string Source { get; set; }
    }

    public class MarkerDefaultsDef
    {
        public bool Enabled { get; set; } = false;
        public string Title { get; set; }
        public string Icon { get; set; } = "circle";
        public string Color { get; set; } = "black";
        public bool Pinned { get; set; } = false;
        public int CoverageRadius { get; set; } = 1;
    }
}
