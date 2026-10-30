using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadPathAuthoring))]
    public sealed class RoadPathAuthoringEditor : UnityEditor.Editor
    {
        private string diagnostic;

        public override void OnInspectorGUI()
        {
            var authoring = (RoadPathAuthoring)target;
            EditorGUILayout.HelpBox(RoadText.T("path.help"), MessageType.None);
            if (authoring.Section != null && authoring.Section.ConnectedFrom != null)
                EditorGUILayout.HelpBox(RoadText.T("path.connectedStart"), MessageType.Info);
            if (DrawDefaultInspector())
                Apply(authoring);
            if (GUILayout.Button(RoadText.T("path.regenerate")))
                Apply(authoring);
            if (!string.IsNullOrEmpty(diagnostic))
                EditorGUILayout.HelpBox(diagnostic, MessageType.Warning);
        }

        private void OnSceneGUI()
        {
            var authoring = (RoadPathAuthoring)target;
            if (authoring == null || authoring.localPoints == null || authoring.Section == null)
                return;
            Event current = Event.current;
            bool lockedStart = authoring.Section.ConnectedFrom != null;

            for (int i = 0; i < authoring.localPoints.Count; i++)
            {
                Vector3 world = authoring.GetWorldPoint(i);
                float size = HandleUtility.GetHandleSize(world) * 0.08f;
                if (i > 0)
                {
                    Handles.color = new Color(1f, 1f, 1f, 0.5f);
                    Handles.DrawDottedLine(authoring.GetWorldPoint(i - 1), world, 4f);
                }
                if (i == 0 && lockedStart)
                {
                    Handles.color = Color.gray;
                    Handles.DotHandleCap(0, world, Quaternion.identity, size, EventType.Repaint);
                    continue;
                }

                if ((current.control || current.command) && authoring.localPoints.Count > 2)
                {
                    Handles.color = new Color(1f, 0.3f, 0.3f);
                    if (Handles.Button(world, Quaternion.identity, size, size * 1.3f, Handles.DotHandleCap))
                    {
                        Undo.RecordObject(authoring, "Remove road path point");
                        authoring.localPoints.RemoveAt(i);
                        Apply(authoring);
                        GUIUtility.ExitGUI();
                    }
                    continue;
                }

                Handles.color = new Color(1f, 0.8f, 0.2f);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.FreeMoveHandle(world, size * 1.4f, Vector3.zero, Handles.SphereHandleCap);
                if (EditorGUI.EndChangeCheck())
                {
                    moved = ProjectToSurface(moved, world);
                    Undo.RecordObject(authoring, "Move road path point");
                    authoring.localPoints[i] = authoring.transform.InverseTransformPoint(moved);
                    Apply(authoring);
                }
            }

            if (current.shift && current.type == EventType.MouseDown && current.button == 0 && !current.alt)
            {
                if (TryFindInsertion(authoring, current.mousePosition, out int index, out Vector3 point))
                {
                    Undo.RecordObject(authoring, "Add road path point");
                    authoring.localPoints.Insert(index, authoring.transform.InverseTransformPoint(point));
                    Apply(authoring);
                    current.Use();
                }
            }
        }

        private void Apply(RoadPathAuthoring authoring)
        {
            if (RoadPathUtility.TryApplyAuthoring(authoring, out diagnostic))
            {
                diagnostic = null;
                RoadAutoRefresh.Request(authoring.Section);
                if (!RoadAutoRefresh.Enabled)
                    RoadSectionEditor.TryRebuildWithUndo(out diagnostic, authoring.Section);
            }
            SceneView.RepaintAll();
            Repaint();
        }

        private static Vector3 ProjectToSurface(Vector3 moved, Vector3 previous)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(Event.current.mousePosition);
            if (RoadDrawSettings.FollowTerrain && Physics.Raycast(ray, out RaycastHit hit, 100000f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;
            var plane = new Plane(Vector3.up, previous);
            return plane.Raycast(ray, out float distance) ? ray.GetPoint(distance) : moved;
        }

        private static bool TryFindInsertion(RoadPathAuthoring authoring, Vector2 mouse, out int index, out Vector3 point)
        {
            index = -1;
            point = Vector3.zero;
            float best = 25f;
            for (int i = 1; i < authoring.localPoints.Count; i++)
            {
                Vector3 a = authoring.GetWorldPoint(i - 1), b = authoring.GetWorldPoint(i);
                float distance = HandleUtility.DistanceToLine(a, b);
                if (distance >= best)
                    continue;
                best = distance;
                index = i;
                Vector2 ga = HandleUtility.WorldToGUIPoint(a), gb = HandleUtility.WorldToGUIPoint(b);
                float t = Mathf.Clamp01(Vector2.Dot(mouse - ga, gb - ga) / Mathf.Max(1f, (gb - ga).sqrMagnitude));
                point = Vector3.Lerp(a, b, t);
            }
            return index > 0;
        }
    }
}
