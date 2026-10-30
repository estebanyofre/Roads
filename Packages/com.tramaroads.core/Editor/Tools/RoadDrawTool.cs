using System.Collections.Generic;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Scene view tool: click to place points, Enter to create a drawn road. Points close to a free
    /// road end snap to it so the new road continues that road with matching position, heading and grade.
    /// </summary>
    [EditorTool("Trama Roads/Draw Road")]
    public sealed class RoadDrawTool : EditorTool
    {
        private readonly List<Vector3> points = new List<Vector3>();
        private RoadDrawSnap startSnap;
        private RoadDrawSnap endSnap;
        private List<RoadDrawSnap> freeConnectors;
        private Vector3 hover;
        private bool hoverValid;
        private RoadDrawSnap hoverSnap;
        private RoadPathBuildResult preview;
        private string previewError;
        private bool previewDirty = true;
        private GUIContent icon;
        private bool connectorsDirty = true;

        public override GUIContent toolbarIcon =>
            icon ?? (icon = new GUIContent("Road", RoadText.T("draw.tooltip")));

        public static bool IsActive => ToolManager.activeToolType == typeof(RoadDrawTool);

        public static void Activate()
        {
            ToolManager.SetActiveTool<RoadDrawTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        [Shortcut("Trama Roads/Draw Road", KeyCode.R, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
        private static void ActivateShortcut() => Activate();

        public override void OnActivated()
        {
            ResetDrawing();
            RefreshConnectors();
            SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(RoadText.T("draw.hint")), 4f);
            EditorApplication.hierarchyChanged += MarkConnectorsDirty;
        }

        public override void OnWillBeDeactivated()
        {
            EditorApplication.hierarchyChanged -= MarkConnectorsDirty;
            ResetDrawing();
        }

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView view))
                return;
            Event current = Event.current;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (current.type == EventType.Layout)
                HandleUtility.AddDefaultControl(control);

            switch (current.type)
            {
                case EventType.MouseMove:
                case EventType.MouseDrag when current.button == 0 && !current.alt:
                    UpdateHover(current);
                    previewDirty = true;
                    view.Repaint();
                    break;
                case EventType.MouseDown when current.button == 0 && !current.alt:
                    UpdateHover(current);
                    if (hoverValid)
                    {
                        AddPoint();
                        current.Use();
                    }
                    break;
                case EventType.KeyDown:
                    HandleKey(current, view);
                    break;
                case EventType.Repaint:
                    if (previewDirty)
                        RebuildPreview();
                    Draw(view);
                    break;
            }
            DrawOverlay(view);
        }

        private void HandleKey(Event current, SceneView view)
        {
            if (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter)
            {
                Commit();
                current.Use();
            }
            else if (current.keyCode == KeyCode.Escape)
            {
                if (points.Count == 0)
                    ToolManager.RestorePreviousPersistentTool();
                ResetDrawing();
                current.Use();
            }
            else if (current.keyCode == KeyCode.Backspace && points.Count > 0)
            {
                points.RemoveAt(points.Count - 1);
                if (points.Count == 0) startSnap = null;
                endSnap = null;
                previewDirty = true;
                current.Use();
            }
            view.Repaint();
        }

        private void AddPoint()
        {
            Vector3 point = hoverSnap != null ? hoverSnap.Connector.Position : hover;
            if (points.Count == 0)
                startSnap = hoverSnap;
            else
                endSnap = hoverSnap;
            points.Add(point);
            previewDirty = true;
            // Snapping the last point to a road end completes the road immediately.
            if (points.Count > 1 && hoverSnap != null)
                Commit();
        }

        private void Commit()
        {
            if (points.Count < 2)
            {
                RoadEditorFeedback.Warning(RoadText.T("draw.needTwo"));
                return;
            }
            RoadTypePreset preset = RoadTypePresetLibrary.Active;
            bool ok = RoadPathUtility.TryCreateRoad(EditorSceneManager.GetActiveScene(), points, startSnap, endSnap,
                preset, RoadDrawSettings.CornerRadius, RoadDrawSettings.TransitionLength, RoadDrawSettings.FollowTerrain,
                RoadDrawSettings.DualCarriageway, RoadDrawSettings.MedianWidth, out _, out string message);
            if (ok)
                RoadEditorFeedback.Info(message);
            else
                RoadEditorFeedback.Warning(message);
            if (ok)
            {
                ResetDrawing();
                RefreshConnectors();
            }
        }

        private void UpdateHover(Event current)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);
            hoverValid = false;
            if (Physics.Raycast(ray, out RaycastHit hit, 100000f, ~0, QueryTriggerInteraction.Ignore))
            {
                hover = hit.point;
                hoverValid = true;
            }
            else
            {
                float height = points.Count > 0 ? points[0].y : 0f;
                var plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
                if (plane.Raycast(ray, out float distance))
                {
                    hover = ray.GetPoint(distance);
                    hoverValid = true;
                }
            }
            if (!hoverValid)
                return;
            if (!RoadDrawSettings.FollowTerrain && points.Count > 0)
                hover.y = points[0].y;

            if (current.control || current.command)
                hover = ApplyGridAndAngle(hover);
            if (connectorsDirty)
                RefreshConnectors();
            hoverSnap = RoadPathUtility.FindSnap(freeConnectors, hover, RoadDrawSettings.SnapRadius);
            if (hoverSnap != null && points.Count > 0 && hoverSnap == startSnap)
                hoverSnap = null;
        }

        private Vector3 ApplyGridAndAngle(Vector3 point)
        {
            float grid = RoadDrawSettings.GridSize;
            if (points.Count == 0)
                return new Vector3(Mathf.Round(point.x / grid) * grid, point.y, Mathf.Round(point.z / grid) * grid);
            Vector3 previous = points[points.Count - 1];
            Vector3 delta = point - previous;
            delta.y = 0f;
            float distance = Mathf.Max(grid, Mathf.Round(delta.magnitude / grid) * grid);
            float step = RoadDrawSettings.AngleSnap;
            float heading = Mathf.Round(Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg / step) * step * Mathf.Deg2Rad;
            return new Vector3(previous.x + Mathf.Sin(heading) * distance, point.y, previous.z + Mathf.Cos(heading) * distance);
        }

        private void RebuildPreview()
        {
            previewDirty = false;
            preview = null;
            previewError = null;
            var candidate = new List<Vector3>(points);
            RoadDrawSnap candidateEnd = endSnap;
            if (hoverValid && points.Count > 0)
            {
                candidate.Add(hoverSnap != null ? hoverSnap.Connector.Position : hover);
                candidateEnd = hoverSnap;
            }
            if (candidate.Count < 2)
                return;
            RoadTypePreset preset = RoadTypePresetLibrary.Active;
            RoadSection source = startSnap != null ? startSnap.Section : null;
            float minimum = source != null ? RoadPathUtility.MinimumRadius(source) : RoadPathUtility.MinimumRadius(preset);
            RoadDrawSnap orientedStart = startSnap != null && startSnap.IsUpstream ? startSnap : null;
            RoadDrawSnap orientedEnd = candidateEnd != null && !candidateEnd.IsUpstream ? candidateEnd : null;
            RoadPathBuildInput input = RoadPathUtility.CreateInput(candidate, orientedStart, orientedEnd, minimum,
                RoadDrawSettings.CornerRadius, RoadDrawSettings.TransitionLength, RoadDrawSettings.FollowTerrain);
            if (startSnap != null && !startSnap.IsUpstream)
            {
                // The road will be created reversed; preview the start heading in the drawing direction.
                input.Points[0] = startSnap.Connector.Position;
                input.StartHeading = startSnap.Connector.OutwardDirection;
            }
            if (!RoadPathBuilder.TryBuild(input, out preview, out previewError))
                preview = null;
            else if (preview.MaximumGradePercent > RoadVerticalProfile.TechnicalMaximumGradePercent)
                previewError = "Grade " + preview.MaximumGradePercent.ToString("0.#") + "% exceeds the " +
                               RoadVerticalProfile.TechnicalMaximumGradePercent.ToString("0") + "% technical maximum.";
        }

        private void Draw(SceneView view)
        {
            if (freeConnectors != null)
            {
                foreach (RoadDrawSnap snap in freeConnectors)
                {
                    if (snap.Section == null) continue;
                    bool active = snap == hoverSnap;
                    float size = HandleUtility.GetHandleSize(snap.Connector.Position) * (active ? 0.16f : 0.09f);
                    Handles.color = active ? new Color(0.2f, 1f, 0.4f) : new Color(0.3f, 0.85f, 1f, 0.8f);
                    Handles.SphereHandleCap(0, snap.Connector.Position, Quaternion.identity, size, EventType.Repaint);
                }
            }

            Handles.color = new Color(1f, 1f, 1f, 0.6f);
            for (int i = 0; i < points.Count; i++)
            {
                Handles.DotHandleCap(0, points[i], Quaternion.identity, HandleUtility.GetHandleSize(points[i]) * 0.05f, EventType.Repaint);
                if (i > 0) Handles.DrawDottedLine(points[i - 1], points[i], 4f);
            }
            if (hoverValid && points.Count > 0)
                Handles.DrawDottedLine(points[points.Count - 1], hoverSnap != null ? hoverSnap.Connector.Position : hover, 4f);
            if (hoverValid)
            {
                Handles.color = hoverSnap != null ? new Color(0.2f, 1f, 0.4f) : Color.white;
                Vector3 at = hoverSnap != null ? hoverSnap.Connector.Position : hover;
                Handles.DrawWireDisc(at, Vector3.up, HandleUtility.GetHandleSize(at) * 0.12f);
            }

            if (preview == null)
                return;
            RoadTypePreset preset = RoadTypePresetLibrary.Active;
            float half = startSnap != null ? startSnap.Connector.RoadWidth * 0.5f : preset.CarriagewayWidth * 0.5f;
            Color colour = string.IsNullOrEmpty(previewError) ? new Color(1f, 0.75f, 0.2f) : new Color(1f, 0.25f, 0.2f);
            int steps = Mathf.Clamp(Mathf.CeilToInt(preview.Length / 2f), 2, 2000);
            var centre = new Vector3[steps + 1];
            var left = new Vector3[steps + 1];
            var right = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float station = preview.Length * i / steps;
                Vector3 p = preview.Evaluate(station);
                Vector3 r = preview.EvaluateRight(station);
                centre[i] = p + Vector3.up * 0.05f;
                left[i] = centre[i] - r * half;
                right[i] = centre[i] + r * half;
            }
            Handles.color = colour;
            Handles.DrawAAPolyLine(4f, centre);
            Handles.color = new Color(colour.r, colour.g, colour.b, 0.6f);
            Handles.DrawAAPolyLine(2f, left);
            Handles.DrawAAPolyLine(2f, right);
        }

        private void DrawOverlay(SceneView view)
        {
            Handles.BeginGUI();
            var rect = new Rect(10f, view.position.height - 92f, 560f, 64f);
            GUI.Box(rect, GUIContent.none, EditorStyles.helpBox);
            GUILayout.BeginArea(new Rect(rect.x + 6f, rect.y + 4f, rect.width - 12f, rect.height - 8f));
            RoadTypePreset preset = RoadTypePresetLibrary.Active;
            GUILayout.Label(RoadText.T("draw.tooltip") + " — " + preset.displayName, EditorStyles.boldLabel);
            string status = RoadText.T("draw.hint");
            if (hoverSnap != null)
                status = RoadText.T("draw.snapped", hoverSnap.Section.name, RoadText.T(hoverSnap.End == RoadConnectorEnd.Start ? "common.start" : "common.end"));
            else if (!string.IsNullOrEmpty(previewError))
                status = previewError;
            else if (preview != null)
                status = preview.Length.ToString("0.#") + " m" +
                         (float.IsPositiveInfinity(preview.SmallestRadius) ? string.Empty : " · R min " + preview.SmallestRadius.ToString("0.#") + " m") +
                         (preview.MaximumGradePercent > 0.01f ? " · " + preview.MaximumGradePercent.ToString("0.#") + "%" : string.Empty);
            GUILayout.Label(status, EditorStyles.wordWrappedMiniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        private void MarkConnectorsDirty() => connectorsDirty = true;

        private void RefreshConnectors()
        {
            connectorsDirty = false;
            freeConnectors = RoadPathUtility.FindFreeConnectors(EditorSceneManager.GetActiveScene());
        }

        private void ResetDrawing()
        {
            points.Clear();
            startSnap = endSnap = hoverSnap = null;
            preview = null;
            previewError = null;
            previewDirty = true;
        }
    }
}
