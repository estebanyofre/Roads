using System;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Draggable Scene view handles for section dimensions, vertical keys and feature stations.
    /// Every change records Undo and requests the debounced automatic refresh.
    /// </summary>
    public static class RoadSectionHandles
    {
        private static readonly Color DimensionColor = new Color(1f, 0.85f, 0.2f);
        private static readonly Color VerticalColor = new Color(0.4f, 1f, 0.5f);
        private static readonly Color FeatureColor = new Color(0.85f, 0.55f, 1f);

        public static void Draw(RoadSection section)
        {
            bool authored = section.GetComponent<RoadPathAuthoring>() != null;
            if (!authored)
            {
                if (section.shape == RoadSectionShape.Straight)
                    DrawStraightLength(section);
                else if (section.shape == RoadSectionShape.CircularCurve)
                    DrawCurve(section);
                DrawVerticalKeys(section);
            }
            DrawFeatures(section);
        }

        /// <summary>Slider along the centreline that edits a station. Returns true when moved.</summary>
        public static bool StationSlider(RoadSection section, float station, Color color, string label, float offset,
            out float result)
        {
            result = station;
            RoadPathSample sample = section.EvaluatePath(Mathf.Clamp(station, 0f, section.PathLength));
            Vector3 right = Vector3.Cross(sample.Normal, sample.Tangent).normalized;
            Vector3 position = sample.Position + right * offset + sample.Normal * 0.3f;
            float size = HandleUtility.GetHandleSize(position) * 0.07f;
            using (new Handles.DrawingScope(color))
            {
                Handles.Label(position + sample.Normal * size * 3f, label, EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(position, sample.Tangent, size, Handles.CubeHandleCap, 0f);
                if (!EditorGUI.EndChangeCheck())
                    return false;
                result = Mathf.Clamp(station + Vector3.Dot(moved - position, sample.Tangent), 0f, section.PathLength);
                return true;
            }
        }

        private static void DrawStraightLength(RoadSection section)
        {
            RoadPathSample end = section.EvaluatePath(section.PathLength);
            float size = HandleUtility.GetHandleSize(end.Position) * 0.09f;
            using (new Handles.DrawingScope(DimensionColor))
            {
                Vector3 at = end.Position + end.Normal * 0.4f;
                Handles.Label(at + end.Normal * size * 3f, RoadText.T("handle.length", section.length), EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(at, end.Tangent, size, Handles.ConeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                    Apply(section, "Change road length", () =>
                        section.length = Mathf.Max(1f, section.length + Vector3.Dot(moved - at, end.Tangent)));
            }
        }

        private static void DrawCurve(RoadSection section)
        {
            float length = section.PathLength;
            RoadPathSample end = section.EvaluatePath(length);
            float radius = section.EffectiveCurveRadius;
            float size = HandleUtility.GetHandleSize(end.Position) * 0.09f;
            using (new Handles.DrawingScope(DimensionColor))
            {
                Vector3 at = end.Position + end.Normal * 0.4f;
                Handles.Label(at + end.Normal * size * 3f, RoadText.T("handle.angle", section.curveAngleDegrees), EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(at, end.Tangent, size, Handles.ConeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float deltaDegrees = Vector3.Dot(moved - at, end.Tangent) / radius * Mathf.Rad2Deg;
                    Apply(section, "Change curve angle", () =>
                    {
                        float sign = Mathf.Sign(section.curveAngleDegrees == 0f ? 1f : section.curveAngleDegrees);
                        float magnitude = Mathf.Clamp(Mathf.Abs(section.curveAngleDegrees) + deltaDegrees, 1f, 170f);
                        section.curveAngleDegrees = sign * magnitude;
                    });
                }

                RoadPathSample middle = section.EvaluatePath(length * 0.5f);
                Vector3 right = Vector3.Cross(middle.Normal, middle.Tangent).normalized;
                Vector3 outward = section.curveAngleDegrees >= 0f ? -right : right;
                Vector3 radiusAt = middle.Position + middle.Normal * 0.4f;
                Handles.Label(radiusAt + outward * size * 4f, RoadText.T("handle.radius", section.curveRadius), EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                Vector3 pushed = Handles.Slider(radiusAt, outward, size, Handles.SphereHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float delta = Vector3.Dot(pushed - radiusAt, outward);
                    Apply(section, "Change curve radius", () => section.curveRadius = Mathf.Max(0.5f, section.curveRadius + delta));
                }
            }
        }

        private static void DrawVerticalKeys(RoadSection section)
        {
            if (section.verticalProfile == null || section.verticalProfile.keys == null)
                return;
            for (int i = 0; i < section.verticalProfile.keys.Count; i++)
            {
                RoadVerticalKey key = section.verticalProfile.keys[i];
                if (key == null || key.station < 0f || key.station > section.PathLength)
                    continue;
                RoadPathSample sample = section.EvaluatePath(key.station);
                float size = HandleUtility.GetHandleSize(sample.Position) * 0.07f;
                using (new Handles.DrawingScope(VerticalColor))
                {
                    Handles.Label(sample.Position + Vector3.up * size * 4f, RoadText.T("handle.elevation", key.elevation), EditorStyles.miniLabel);
                    EditorGUI.BeginChangeCheck();
                    Vector3 moved = Handles.Slider(sample.Position, Vector3.up, size, Handles.CubeHandleCap, 0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        float delta = moved.y - sample.Position.y;
                        RoadVerticalKey captured = key;
                        Apply(section, "Change road elevation", () => captured.elevation += delta);
                    }
                }
            }
        }

        private static void DrawFeatures(RoadSection section)
        {
            float halfRoad = section.RoadWidth * 0.5f;
            if (section.driveways != null)
                for (int i = 0; i < section.driveways.Count; i++)
                {
                    RoadDrivewayFeature item = section.driveways[i];
                    if (item == null) continue;
                    float offset = (item.side == RoadSectionSide.Right ? 1f : -1f) * (halfRoad + 0.5f);
                    if (StationSlider(section, item.station, FeatureColor, RoadText.T("handle.driveway", i), offset, out float station))
                        Apply(section, "Move driveway", () => item.station = station);
                }
            if (section.damagePatches != null)
                for (int i = 0; i < section.damagePatches.Count; i++)
                {
                    RoadDamagePatchFeature item = section.damagePatches[i];
                    if (item == null) continue;
                    if (StationSlider(section, item.station, FeatureColor, RoadText.T("handle.damage", i), item.lateralOffset, out float station))
                        Apply(section, "Move damage patch", () => item.station = station);
                }
            if (section.crosswalks != null)
                for (int i = 0; i < section.crosswalks.Count; i++)
                {
                    CrosswalkFeature item = section.crosswalks[i];
                    if (item == null) continue;
                    if (StationSlider(section, item.distance, FeatureColor, RoadText.T("handle.crosswalk", i), 0f, out float station))
                        Apply(section, "Move crosswalk", () => item.distance = station);
                }
            if (section.speedLimits != null)
                for (int i = 0; i < section.speedLimits.Count; i++)
                {
                    SpeedLimitFeature item = section.speedLimits[i];
                    if (item == null) continue;
                    float offset = (item.signSide == RoadSectionSide.Right ? 1f : -1f) * (halfRoad + 1f);
                    if (StationSlider(section, item.distance, FeatureColor, RoadText.T("handle.speed", item.kilometersPerHour), offset, out float station))
                        Apply(section, "Move speed limit", () => item.distance = station);
                }
        }

        private static void Apply(UnityEngine.Object target, string undoName, Action change)
        {
            Undo.RecordObject(target, undoName);
            change();
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            RoadAutoRefresh.Request(target);
        }

        // Shared by the structure, end cap and roundabout editors.
        internal static void ApplyChange(UnityEngine.Object target, string undoName, Action change) => Apply(target, undoName, change);
    }
}
