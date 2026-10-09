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
                if (GUILayout.Button("Build Structure", GUILayout.Height(28f)))
                {
                    if (!RoadStructureBuildUtility.TryBuild(span, out string reason))
                        EditorUtility.DisplayDialog("Trama Roads", reason ?? "Structure could not be built.", "OK");
                }
                using (new EditorGUI.DisabledScope(span.GeneratedRoot == null && span.ExcavationSnapshot == null))
                {
                    if (GUILayout.Button("Restore / Remove", GUILayout.Height(28f)))
                    {
                        if (!RoadStructureBuildUtility.TryRestore(span, out string reason))
                            EditorUtility.DisplayDialog("Trama Roads", reason ?? "Structure could not be restored.", "OK");
                    }
                }
            }
            EditorGUILayout.HelpBox(
                "Build is an explicit editor action. Terrain edits are opt-in, captured before mutation, and restored only when the affected terrain still matches the saved post-build state.",
                MessageType.Info);
            if (span.ExcavationSnapshot != null && span.ExcavationSnapshot.TerrainCount > 0)
            {
                string status = span.ExcavationSnapshot.IsRestored ? "Terrain snapshot has been restored." :
                    span.ExcavationSnapshot.TerrainCount + " terrain snapshot(s) can be restored.";
                EditorGUILayout.LabelField(status, EditorStyles.miniLabel);
            }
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
