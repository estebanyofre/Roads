using System;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Dimensions used when a piece is added from a free connector. <see cref="Default"/> keeps
    /// the original fixed values; <see cref="Active"/> holds the user's editor preferences.
    /// </summary>
    [Serializable]
    public sealed class RoadCreationSettings
    {
        private const string PreferenceKey = "TramaRoads.CreationSettings";

        [Min(1f)] public float straightLength = 30f;
        [Range(1f, 170f)] public float curveAngleDegrees = 35f;
        [Tooltip("Zero selects the automatic radius: max(35 m, road width + 10 m).")]
        [Min(0f)] public float curveRadius;
        [Min(0f)] public float junctionCornerRadius = 3f;
        [Min(1f)] public float junctionBranchLength = 30f;
        [Min(1f)] public float gradeRampLength = 60f;
        [Min(0.1f)] public float gradeRampHeight = 3f;
        public RoadBridgeStyle bridgeStyle = RoadBridgeStyle.Slab;
        public RoadTunnelStyle tunnelStyle = RoadTunnelStyle.Box;
        public RoadEndCapKind capKind = RoadEndCapKind.CurbBar;
        [Min(20f)] public float highwayLength = 400f;
        [Range(2, 3)] public int highwayLanes = 2;
        [Range(1, 2)] public int rampLanes = 1;
        [Min(10f)] public float collectorLength = 150f;

        private static RoadCreationSettings active;

        /// <summary>Original values. Programmatic overloads without settings use this instance.</summary>
        public static RoadCreationSettings Default => new RoadCreationSettings();

        /// <summary>User preferences stored in EditorPrefs. Used by menus, the palette and handles.</summary>
        public static RoadCreationSettings Active
        {
            get
            {
                if (active != null)
                    return active;
                active = new RoadCreationSettings();
                string json = EditorPrefs.GetString(PreferenceKey, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    try { EditorJsonUtility.FromJsonOverwrite(json, active); }
                    catch (ArgumentException) { active = new RoadCreationSettings(); }
                }
                active.Sanitize();
                return active;
            }
        }

        public static void SaveActive()
        {
            Active.Sanitize();
            EditorPrefs.SetString(PreferenceKey, EditorJsonUtility.ToJson(Active));
        }

        public static void ResetActive()
        {
            active = new RoadCreationSettings();
            EditorPrefs.DeleteKey(PreferenceKey);
        }

        public float ResolveCurveRadius(float roadWidth) =>
            curveRadius > 0.01f ? curveRadius : Mathf.Max(35f, roadWidth + 10f);

        public void Sanitize()
        {
            straightLength = Finite(straightLength, 30f, 1f, 10000f);
            curveAngleDegrees = Finite(curveAngleDegrees, 35f, 1f, 170f);
            curveRadius = Finite(curveRadius, 0f, 0f, 100000f);
            junctionCornerRadius = Finite(junctionCornerRadius, 3f, 0f, 50f);
            junctionBranchLength = Finite(junctionBranchLength, 30f, 1f, 10000f);
            gradeRampLength = Finite(gradeRampLength, 60f, 1f, 10000f);
            gradeRampHeight = Finite(gradeRampHeight, 3f, 0.1f, 100f);
            if (!Enum.IsDefined(typeof(RoadBridgeStyle), bridgeStyle)) bridgeStyle = RoadBridgeStyle.Slab;
            if (!Enum.IsDefined(typeof(RoadTunnelStyle), tunnelStyle)) tunnelStyle = RoadTunnelStyle.Box;
            if (!Enum.IsDefined(typeof(RoadEndCapKind), capKind)) capKind = RoadEndCapKind.CurbBar;
            highwayLength = Finite(highwayLength, 400f, 20f, 10000f);
            highwayLanes = Mathf.Clamp(highwayLanes, 2, 3);
            rampLanes = Mathf.Clamp(rampLanes, 1, 2);
            collectorLength = Finite(collectorLength, 150f, 10f, 10000f);
        }

        public RoadCreationSettings Clone() => (RoadCreationSettings)MemberwiseClone();

        /// <summary>Draws the editable fields with localized labels. Returns true when a value changed.</summary>
        public bool DrawGui()
        {
            EditorGUI.BeginChangeCheck();
            straightLength = EditorGUILayout.FloatField(RoadText.C("create.straightLength", "create.straightLength.tip"), straightLength);
            curveAngleDegrees = EditorGUILayout.Slider(RoadText.C("create.curveAngle", "create.curveAngle.tip"), curveAngleDegrees, 1f, 170f);
            curveRadius = EditorGUILayout.FloatField(RoadText.C("create.curveRadius", "create.curveRadius.tip"), curveRadius);
            junctionCornerRadius = EditorGUILayout.FloatField(RoadText.C("create.cornerRadius", "create.cornerRadius.tip"), junctionCornerRadius);
            junctionBranchLength = EditorGUILayout.FloatField(RoadText.C("create.branchLength", "create.branchLength.tip"), junctionBranchLength);
            gradeRampLength = EditorGUILayout.FloatField(RoadText.C("create.rampLength", "create.rampLength.tip"), gradeRampLength);
            gradeRampHeight = EditorGUILayout.FloatField(RoadText.C("create.rampHeight", "create.rampHeight.tip"), gradeRampHeight);
            bridgeStyle = (RoadBridgeStyle)EditorGUILayout.EnumPopup(RoadText.C("create.bridgeStyle"), bridgeStyle);
            tunnelStyle = (RoadTunnelStyle)EditorGUILayout.EnumPopup(RoadText.C("create.tunnelStyle"), tunnelStyle);
            capKind = (RoadEndCapKind)EditorGUILayout.EnumPopup(RoadText.C("create.capKind"), capKind);
            if (!EditorGUI.EndChangeCheck())
                return false;
            Sanitize();
            return true;
        }

        private static float Finite(float value, float fallback, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return fallback;
            return Mathf.Clamp(value, min, max);
        }
    }
}
