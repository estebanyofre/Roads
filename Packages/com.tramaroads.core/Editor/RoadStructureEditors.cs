using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadStructureSpan))]
    public sealed class RoadStructureSpanEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            if (DrawDefaultInspector()) RoadAutoRefresh.Request(target);
            EditorGUILayout.Space(8f);
            RoadStructureSpan span = (RoadStructureSpan)target;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(RoadText.T("structure.build"), GUILayout.Height(28f)))
                {
                    if (!RoadStructureBuildUtility.TryBuild(span, out string reason))
                        EditorUtility.DisplayDialog(RoadText.T("common.title"), reason ?? RoadText.T("structure.buildFailed"), RoadText.T("common.ok"));
                }
                using (new EditorGUI.DisabledScope(span.GeneratedRoot == null && span.ExcavationSnapshot == null))
                {
                    if (GUILayout.Button(RoadText.T("structure.restore"), GUILayout.Height(28f)))
                    {
                        if (!RoadStructureBuildUtility.TryRestore(span, out string reason))
                            EditorUtility.DisplayDialog(RoadText.T("common.title"), reason ?? RoadText.T("structure.restoreFailed"), RoadText.T("common.ok"));
                    }
                }
            }
            EditorGUILayout.HelpBox(RoadText.T("structure.help"), MessageType.Info);
            if (span.ExcavationSnapshot != null && span.ExcavationSnapshot.TerrainCount > 0)
            {
                string status = span.ExcavationSnapshot.IsRestored ? RoadText.T("structure.restored") :
                    RoadText.T("structure.snapshots", span.ExcavationSnapshot.TerrainCount);
                EditorGUILayout.LabelField(status, EditorStyles.miniLabel);
            }
        }

        private void OnSceneGUI()
        {
            var span = (RoadStructureSpan)target;
            RoadSection section = span != null ? span.EffectiveSection : null;
            if (section == null || !RoadDrawSettings.ShowSectionHandles || !section.TryValidateForRebuild(out _, out _))
                return;
            var color = new Color(0.3f, 0.9f, 1f);
            if (RoadSectionHandles.StationSlider(section, span.StartStation, color,
                    RoadText.T("handle.structureStart", span.StartStation), 0f, out float start))
                RoadSectionHandles.ApplyChange(span, "Move structure start",
                    () => span.StartStation = Mathf.Min(start, span.EndStation - 1f));
            if (RoadSectionHandles.StationSlider(section, span.EndStation, color,
                    RoadText.T("handle.structureEnd", span.EndStation), 0f, out float end))
                RoadSectionHandles.ApplyChange(span, "Move structure end",
                    () => span.EndStation = Mathf.Max(end, span.StartStation + 1f));
        }
    }

    [CustomEditor(typeof(RoadBridgeKit))]
    public sealed class RoadBridgeKitEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            if (DrawDefaultInspector()) RoadAutoRefresh.Request(target);
            RoadBridgeKit kit = (RoadBridgeKit)target;
            EditorGUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                RoadBridgeStyle style = (RoadBridgeStyle)EditorGUILayout.EnumPopup("Preset", kit.style);
                if (GUILayout.Button("Apply", GUILayout.Width(70f)))
                {
                    Undo.RecordObject(kit, "Apply bridge preset");
                    RoadStructurePresets.Apply(kit, style);
                    EditorUtility.SetDirty(kit);
                    RoadAutoRefresh.Request(kit);
                }
            }
        }
    }

    [CustomEditor(typeof(RoadTunnelKit))]
    public sealed class RoadTunnelKitEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            if (DrawDefaultInspector()) RoadAutoRefresh.Request(target);
            RoadTunnelKit kit = (RoadTunnelKit)target;
            EditorGUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                RoadTunnelStyle style = (RoadTunnelStyle)EditorGUILayout.EnumPopup("Preset", kit.style);
                if (GUILayout.Button("Apply", GUILayout.Width(70f)))
                {
                    Undo.RecordObject(kit, "Apply tunnel preset");
                    RoadStructurePresets.Apply(kit, style);
                    EditorUtility.SetDirty(kit);
                    RoadAutoRefresh.Request(kit);
                }
            }
        }
    }
}
