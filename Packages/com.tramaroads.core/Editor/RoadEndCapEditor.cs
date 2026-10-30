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
            EditorGUILayout.HelpBox(valid ? RoadText.T("cap.help") : reason, valid ? MessageType.Info : MessageType.Error);

            using (new EditorGUI.DisabledScope(!valid))
            {
                if (GUILayout.Button(RoadText.T("cap.build")))
                {
                    if (!cap.TryRebuildWithUndo(out string buildError))
                        RoadEditorFeedback.Warning(buildError, cap);
                }
            }

            using (new EditorGUI.DisabledScope(cap.GeneratedRoot == null &&
                                                cap.GetGeneratedMeshesSnapshot().Length == 0))
            {
                if (GUILayout.Button(RoadText.T("cap.clear")))
                    cap.ClearGeneratedWithUndo();
            }
        }

        private void OnSceneGUI()
        {
            var cap = (RoadEndCap)target;
            if (cap == null || cap.CapKind != RoadEndCapKind.CulDeSac || cap.Section == null ||
                !RoadDrawSettings.ShowSectionHandles ||
                !RoadConnectionCreationUtility.TryGetHandleFrame(cap.Section, cap.End, out Vector3 mouth, out Quaternion rotation))
                return;
            // The turnaround circle meets the road edges at the open connector.
            float halfRoad = cap.Section.RoadWidth * 0.5f;
            float outer = cap.CulDeSacOuterRadius;
            Vector3 centre = mouth + rotation * Vector3.forward * Mathf.Sqrt(Mathf.Max(0f, outer * outer - halfRoad * halfRoad));
            using (new Handles.DrawingScope(new Color(1f, 0.85f, 0.2f)))
            {
                EditorGUI.BeginChangeCheck();
                float radius = Handles.RadiusHandle(rotation, centre, cap.CulDeSacOuterRadius);
                Handles.Label(centre + rotation * Vector3.up * 1.5f, RoadText.T("handle.culDeSac", cap.CulDeSacOuterRadius), EditorStyles.miniBoldLabel);
                if (EditorGUI.EndChangeCheck())
                    RoadSectionHandles.ApplyChange(cap, "Change turnaround radius",
                        () => cap.CulDeSacOuterRadius = Mathf.Max(5f, radius));
            }
        }
    }
}
