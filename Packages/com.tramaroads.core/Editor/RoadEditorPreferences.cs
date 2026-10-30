using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>Per-user editor settings for drawing and snapping, stored in EditorPrefs.</summary>
    public static class RoadDrawSettings
    {
        private const string Prefix = "TramaRoads.Draw.";

        public static float SnapRadius
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "SnapRadius", 4f), 0.1f, 50f);
            set => EditorPrefs.SetFloat(Prefix + "SnapRadius", Mathf.Clamp(value, 0.1f, 50f));
        }

        public static float GridSize
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "GridSize", 5f), 0.1f, 500f);
            set => EditorPrefs.SetFloat(Prefix + "GridSize", Mathf.Clamp(value, 0.1f, 500f));
        }

        public static float AngleSnap
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "AngleSnap", 15f), 1f, 90f);
            set => EditorPrefs.SetFloat(Prefix + "AngleSnap", Mathf.Clamp(value, 1f, 90f));
        }

        public static bool FollowTerrain
        {
            get => EditorPrefs.GetBool(Prefix + "FollowTerrain", true);
            set => EditorPrefs.SetBool(Prefix + "FollowTerrain", value);
        }

        public static float CornerRadius
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "CornerRadius", 40f), 1f, 5000f);
            set => EditorPrefs.SetFloat(Prefix + "CornerRadius", Mathf.Clamp(value, 1f, 5000f));
        }

        public static float TransitionLength
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "Transition", 0f), 0f, 500f);
            set => EditorPrefs.SetFloat(Prefix + "Transition", Mathf.Clamp(value, 0f, 500f));
        }

        public static bool DualCarriageway
        {
            get => EditorPrefs.GetBool(Prefix + "Dual", false);
            set => EditorPrefs.SetBool(Prefix + "Dual", value);
        }

        public static float MedianWidth
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "Median", 4f), 0.5f, 200f);
            set => EditorPrefs.SetFloat(Prefix + "Median", Mathf.Clamp(value, 0.5f, 200f));
        }

        /// <summary>Asset GUID of a saved preset, or a built-in preset id prefixed with "builtin:".</summary>
        public static string PresetId
        {
            get => EditorPrefs.GetString(Prefix + "Preset", "builtin:" + RoadTypePresetLibrary.DefaultId);
            set => EditorPrefs.SetString(Prefix + "Preset", value ?? string.Empty);
        }

        public static bool ShowSectionHandles
        {
            get => EditorPrefs.GetBool(Prefix + "SectionHandles", true);
            set => EditorPrefs.SetBool(Prefix + "SectionHandles", value);
        }
    }

    internal static class RoadEditorPreferencesProvider
    {
        [SettingsProvider]
        private static SettingsProvider Create()
        {
            return new SettingsProvider("Preferences/Trama Roads", SettingsScope.User)
            {
                label = "Trama Roads",
                guiHandler = _ => Draw(),
                keywords = new HashSet<string>(new[] { "Trama", "Roads", "road", "calle", "language", "idioma", "snap" })
            };
        }

        private static void Draw()
        {
            EditorGUIUtility.labelWidth = 240f;
            RoadEditorLanguage language = (RoadEditorLanguage)EditorGUILayout.EnumPopup(
                RoadText.C("prefs.language", "prefs.language.tip"), RoadText.Language);
            if (language != RoadText.Language)
            {
                RoadText.Language = language;
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }

            bool autoRefresh = EditorGUILayout.Toggle(RoadText.C("common.autoRefresh", "prefs.autoRefresh.tip"), RoadAutoRefresh.Enabled);
            if (autoRefresh != RoadAutoRefresh.Enabled)
                RoadAutoRefresh.Enabled = autoRefresh;

            EditorGUILayout.Space();
            RoadDrawSettings.SnapRadius = EditorGUILayout.FloatField(RoadText.C("prefs.snapRadius", "prefs.snapRadius.tip"), RoadDrawSettings.SnapRadius);
            RoadDrawSettings.GridSize = EditorGUILayout.FloatField(RoadText.C("prefs.gridSnap", "prefs.gridSnap.tip"), RoadDrawSettings.GridSize);
            RoadDrawSettings.AngleSnap = EditorGUILayout.FloatField(RoadText.C("prefs.angleSnap", "prefs.angleSnap.tip"), RoadDrawSettings.AngleSnap);
            RoadDrawSettings.FollowTerrain = EditorGUILayout.Toggle(RoadText.C("prefs.followTerrain", "prefs.followTerrain.tip"), RoadDrawSettings.FollowTerrain);
            RoadDrawSettings.ShowSectionHandles = EditorGUILayout.Toggle(RoadText.C("section.handles", "section.handles.tip"), RoadDrawSettings.ShowSectionHandles);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(RoadText.T("prefs.creation"), EditorStyles.boldLabel);
            if (RoadCreationSettings.Active.DrawGui())
                RoadCreationSettings.SaveActive();
            if (GUILayout.Button(RoadText.T("prefs.resetCreation"), GUILayout.Width(200f)))
                RoadCreationSettings.ResetActive();
            EditorGUIUtility.labelWidth = 0f;
        }
    }
}
