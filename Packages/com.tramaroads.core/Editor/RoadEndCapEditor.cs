using TramaRoads;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadEndCap))]
    public sealed class RoadEndCapEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            if (DrawDefaultInspector())
                foreach (Object item in targets)
                    RoadAutoRefresh.Request(item);
            EditorGUILayout.Space();

            RoadEndCap cap = (RoadEndCap)target;
            bool valid = cap.TryValidate(out string reason);
            EditorGUILayout.HelpBox(valid
                ? "This creates a low straight dead-end cap at the selected open connector. It does not create a turnaround or edit the Terrain."
                : reason, valid ? MessageType.Info : MessageType.Error);

            using (new EditorGUI.DisabledScope(!valid))
            {
                if (GUILayout.Button("Build / update end cap"))
                {
                    if (!cap.TryRebuildWithUndo(out string buildError))
                        Debug.LogWarning("Trama Roads could not rebuild the end cap: " + buildError, cap);
                }
            }

            using (new EditorGUI.DisabledScope(cap.GeneratedRoot == null &&
                                                cap.GetGeneratedMeshesSnapshot().Length == 0))
            {
                if (GUILayout.Button("Clear generated end cap"))
                    cap.ClearGeneratedWithUndo();
            }
        }
    }
}
