using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>Built-in road types plus every <see cref="RoadTypePreset"/> asset in the project.</summary>
    public static class RoadTypePresetLibrary
    {
        public const string DefaultId = "local";
        private const string BuiltInPrefix = "builtin:";
        private static Dictionary<string, RoadTypePreset> builtIns;

        public readonly struct Entry
        {
            public readonly string Id;
            public readonly RoadTypePreset Preset;
            public readonly bool IsBuiltIn;
            public Entry(string id, RoadTypePreset preset, bool builtIn) { Id = id; Preset = preset; IsBuiltIn = builtIn; }
            public string Label => (IsBuiltIn ? string.Empty : "★ ") + Preset.displayName;
        }

        /// <summary>Built-in ids: local, avenue, oneway, rural, dirt, highway2, highway3.</summary>
        public static RoadTypePreset GetBuiltIn(string id)
        {
            EnsureBuiltIns();
            return builtIns.TryGetValue(id, out RoadTypePreset preset) ? preset : builtIns[DefaultId];
        }

        public static IReadOnlyList<Entry> GetAll()
        {
            EnsureBuiltIns();
            var entries = builtIns.Select(pair => new Entry(BuiltInPrefix + pair.Key, pair.Value, true)).ToList();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(RoadTypePreset)))
            {
                var asset = AssetDatabase.LoadAssetAtPath<RoadTypePreset>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null)
                    entries.Add(new Entry(guid, asset, false));
            }
            return entries;
        }

        public static RoadTypePreset Resolve(string id)
        {
            if (string.IsNullOrEmpty(id))
                return GetBuiltIn(DefaultId);
            if (id.StartsWith(BuiltInPrefix, System.StringComparison.Ordinal))
                return GetBuiltIn(id.Substring(BuiltInPrefix.Length));
            var asset = AssetDatabase.LoadAssetAtPath<RoadTypePreset>(AssetDatabase.GUIDToAssetPath(id));
            return asset != null ? asset : GetBuiltIn(DefaultId);
        }

        public static RoadTypePreset Active => Resolve(RoadDrawSettings.PresetId);

        /// <summary>Saves a copy of <paramref name="source"/> as a project asset and returns it.</summary>
        public static RoadTypePreset SaveCopy(RoadTypePreset source, string path)
        {
            var copy = ScriptableObject.CreateInstance<RoadTypePreset>();
            copy.CopyFrom(source);
            copy.name = System.IO.Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssets();
            return copy;
        }

        private static void EnsureBuiltIns()
        {
            if (builtIns != null && builtIns.Values.All(preset => preset != null))
                return;
            builtIns = new Dictionary<string, RoadTypePreset>
            {
                ["local"] = Create("Local street (2 lanes)", 2, 3.2f, 2f, CenterLineStyle.Dashed, RoadLineColor.Yellow, false),
                ["avenue"] = Create("Avenue (4 lanes)", 4, 3.3f, 3f, CenterLineStyle.DoubleSolid, RoadLineColor.Yellow, false),
                ["oneway"] = Create("One-way street (2 lanes)", 2, 3.2f, 2f, CenterLineStyle.None, RoadLineColor.White, false, RoadTrafficLayout.OneWay),
                ["rural"] = Create("Rural road (no sidewalks)", 2, 3.5f, 0f, CenterLineStyle.Dashed, RoadLineColor.White, true),
                ["dirt"] = Create("Dirt road", 2, 3f, 0f, CenterLineStyle.None, RoadLineColor.White, false, dirt: 0.85f, dividers: false),
                ["highway2"] = Create("Highway carriageway (2 lanes)", 2, 3.5f, 0f, CenterLineStyle.None, RoadLineColor.White, true, RoadTrafficLayout.OneWay),
                ["highway3"] = Create("Highway carriageway (3 lanes)", 3, 3.5f, 0f, CenterLineStyle.None, RoadLineColor.White, true, RoadTrafficLayout.OneWay),
            };
        }

        private static RoadTypePreset Create(string name, int lanes, float width, float sidewalk,
            CenterLineStyle centre, RoadLineColor color, bool edges,
            RoadTrafficLayout layout = RoadTrafficLayout.TwoWayUnspecified, float dirt = 0f, bool dividers = true)
        {
            var preset = ScriptableObject.CreateInstance<RoadTypePreset>();
            preset.hideFlags = HideFlags.HideAndDontSave;
            preset.name = name;
            preset.displayName = name;
            preset.laneCount = lanes;
            preset.laneWidth = width;
            preset.leftSidewalkWidth = sidewalk;
            preset.rightSidewalkWidth = sidewalk;
            preset.centerLine = centre;
            preset.centerLineColor = color;
            preset.edgeLines = edges;
            preset.trafficLayout = layout;
            preset.dirtAmount = dirt;
            preset.laneDividerLines = dividers;
            return preset;
        }
    }
}
