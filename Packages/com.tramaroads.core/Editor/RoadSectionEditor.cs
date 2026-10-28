using TramaRoads;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadSection))]
    [CanEditMultipleObjects]
    public sealed class RoadSectionEditor : UnityEditor.Editor
    {
        private RoadSection loopTarget;
        private RoadLoopParameters observedLoop;
        private float loopRadius,loopDegrees,loopTransition;
        private string loopDiagnostic;
        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            bool changed;
            if(targets.All(item=>((RoadSection)item).shape==RoadSectionShape.Composite))
            {
                serializedObject.Update();EditorGUI.BeginChangeCheck();
                DrawPropertiesExcluding(serializedObject,"m_Script","length","curveRadius","curveAngleDegrees");
                changed=EditorGUI.EndChangeCheck();serializedObject.ApplyModifiedProperties();
            }
            else changed=DrawDefaultInspector();
            if (changed)
                foreach (Object item in targets) RoadAutoRefresh.Request(item);
            if(targets.Length==1)DrawLoopControls((RoadSection)target);
            EditorGUILayout.Space();
            if (GUILayout.Button("Rebuild section"))
            {
                RebuildWithUndo(targets.Cast<RoadSection>().ToArray());
            }

            if (targets.Length == 1)
                DrawConnectionActions((RoadSection)target);
        }

        private void DrawLoopControls(RoadSection section)
        {
            if(!RoadLoopEditingUtility.TryRead(section,out var current))return;
            if(loopTarget!=section||current.Radius!=observedLoop.Radius||current.Degrees!=observedLoop.Degrees||current.TransitionLength!=observedLoop.TransitionLength)
            {loopTarget=section;observedLoop=current;loopRadius=current.Radius;loopDegrees=current.Degrees;loopTransition=current.TransitionLength;loopDiagnostic=null;}
            EditorGUILayout.Space();EditorGUILayout.LabelField("Medidas del rulo",EditorStyles.boldLabel);
            loopRadius=EditorGUILayout.FloatField("Radio (m)",loopRadius);
            loopDegrees=EditorGUILayout.FloatField("Ángulo (°; + derecha)",loopDegrees);
            loopTransition=EditorGUILayout.FloatField("Transición por extremo (m)",loopTransition);
            if(GUILayout.Button("Aplicar medidas del rulo"))
            {
                RoadLoopEditingUtility.TryApply(section,loopRadius,loopDegrees,loopTransition,out loopDiagnostic);
                serializedObject.Update();SceneView.RepaintAll();
            }
            if(!string.IsNullOrEmpty(loopDiagnostic))EditorGUILayout.HelpBox(loopDiagnostic,MessageType.Warning);
        }

        private static void DrawConnectionActions(RoadSection section)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Agregar desde una conexión libre", EditorStyles.boldLabel);
            bool startAvailable = RoadConnectionCreationUtility.TryValidateSource(
                section, RoadConnectorEnd.Start, out string startReason);
            bool endAvailable = RoadConnectionCreationUtility.TryValidateSource(
                section, RoadConnectorEnd.End, out string endReason);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!startAvailable))
                {
                    if (GUILayout.Button("Agregar desde inicio", GUILayout.Height(26f)))
                        RoadConnectionCreationUtility.ShowCreationMenu(section, RoadConnectorEnd.Start);
                }
                using (new EditorGUI.DisabledScope(!endAvailable))
                {
                    if (GUILayout.Button("Agregar desde final", GUILayout.Height(26f)))
                        RoadConnectionCreationUtility.ShowCreationMenu(section, RoadConnectorEnd.End);
                }
            }
            if (!startAvailable || !endAvailable)
            {
                string status = !startAvailable && !endAvailable
                    ? "Inicio: " + startReason + "\nFinal: " + endReason
                    : !startAvailable ? "Inicio: " + startReason : "Final: " + endReason;
                EditorGUILayout.HelpBox(status, MessageType.Info);
            }
        }

        private void OnSceneGUI()
        {
            RoadSection section = target as RoadSection;
            if (section == null || section.gameObject.scene.IsValid() == false)
                return;
            if (!section.TryValidateForRebuild(out _, out _))
                return;
            DrawConnectorMenuHandle(section, RoadConnectorEnd.Start, new Color(0.3f, 0.85f, 1f));
            DrawConnectorMenuHandle(section, RoadConnectorEnd.End, new Color(1f, 0.68f, 0.25f));
        }

        private static void DrawConnectorMenuHandle(RoadSection section, RoadConnectorEnd end, Color color)
        {
            if (!RoadConnectionCreationUtility.TryGetHandleFrame(section, end,
                    out Vector3 connectorPosition, out Quaternion connectorRotation))
                return;
            bool available = RoadConnectionCreationUtility.TryValidateSource(section, end, out string reason);
            float handleSize = HandleUtility.GetHandleSize(connectorPosition) * 0.11f;
            Vector3 labelPosition = connectorPosition + connectorRotation * Vector3.up * handleSize * 1.7f;
            using (new Handles.DrawingScope(available ? color : new Color(0.58f, 0.58f, 0.58f)))
            {
                Handles.Label(labelPosition, available
                    ? (end == RoadConnectorEnd.Start ? "Agregar desde inicio" : "Agregar desde final")
                    : (end == RoadConnectorEnd.Start ? "Inicio" : "Final") + " — " + reason,
                    EditorStyles.miniBoldLabel);
                if (!available)
                {
                    Handles.DotHandleCap(0, connectorPosition, Quaternion.identity,
                        handleSize * 0.7f, EventType.Repaint);
                    return;
                }

                if (!Handles.Button(connectorPosition, Quaternion.identity, handleSize,
                        handleSize * 1.4f, Handles.DotHandleCap))
                    return;
                Vector2 guiPosition = HandleUtility.WorldToGUIPoint(connectorPosition);
                RoadConnectionCreationUtility.ShowCreationMenu(section, end,
                    new Rect(guiPosition.x, guiPosition.y, 1f, 1f));
            }
        }

        /// <summary>
        /// Rebuilds selected sections as one undoable operation. Rebuild stages each replacement
        /// before swapping it in, and every affected transform is recorded before the first snap.
        /// </summary>
        public static void RebuildWithUndo(params RoadSection[] requestedSections)
        {
            if (!TryRebuildWithUndo(out string error, requestedSections) && !string.IsNullOrEmpty(error))
                Debug.LogWarning("Trama Roads restored the previous roads after rebuild failed: " + error);
        }

        public static bool TryRebuildWithUndo(out string error, params RoadSection[] requestedSections)
        {
            return TryRebuildWithUndo(out error, true, requestedSections);
        }

        /// <summary>
        /// Rebuilds selected sections and their active end caps as one undoable operation.
        /// Network rebuilds defer the cap pass until junctions and graph data are also current.
        /// </summary>
        public static bool TryRebuildWithUndo(out string error, bool rebuildActiveEndCaps,
            params RoadSection[] requestedSections)
        {
            error = null;
            if (requestedSections == null || requestedSections.Length == 0)
                return true;

            RoadSection[] roots = requestedSections
                .Where(section => section != null)
                .Distinct()
                .ToArray();
            if (roots.Length == 0)
                return true;

            HashSet<RoadSection> affected = CollectDownstreamSections(roots);
            HashSet<RoadSection> selected = new HashSet<RoadSection>(roots);
            RoadSection[] rebuildRoots = roots
                .Where(section => !HasSelectedAncestor(section, selected))
                .ToArray();

            foreach (RoadSection section in affected)
            {
                if (section.TryValidateForRebuild(out string validationError, out _))
                    continue;
                error = section.name + " is invalid: " + validationError;
                return false;
            }

            RoadEndCap[] activeEndCaps = CollectActiveEndCaps(affected);
            if (rebuildActiveEndCaps && !TryValidateActiveEndCaps(activeEndCaps, out error))
                return false;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Rebuild road sections");
            try
            {
                foreach (RoadSection section in affected)
                    Undo.RegisterCompleteObjectUndo(new Object[] { section, section.transform }, "Rebuild road sections");

                foreach (RoadSection root in rebuildRoots)
                    if (!root.TryRebuildWithUndo(out string rebuildError))
                        throw new System.InvalidOperationException(root.name + ": " + rebuildError);

                if (rebuildActiveEndCaps && !TryRebuildActiveEndCapsWithUndo(activeEndCaps, out string capError))
                    throw new System.InvalidOperationException(capError);

                foreach (RoadSection section in affected)
                {
                    EditorUtility.SetDirty(section);
                }
                return true;
            }
            catch (System.Exception exception)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                error = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        /// <summary>Validates generated end caps associated with the supplied section set.</summary>
        public static bool TryValidateActiveEndCaps(IEnumerable<RoadSection> sections, out string error)
        {
            return TryValidateActiveEndCaps(CollectActiveEndCaps(sections), out error);
        }

        /// <summary>
        /// Rebuilds only end caps that already own generated content. Cleared or never-built caps
        /// remain inactive; a failed replacement is rolled back as one nested Undo transaction.
        /// </summary>
        public static bool TryRebuildActiveEndCapsWithUndo(out string error,
            IEnumerable<RoadSection> sections)
        {
            return TryRebuildActiveEndCapsWithUndo(CollectActiveEndCaps(sections), out error);
        }

        private static bool TryValidateActiveEndCaps(RoadEndCap[] caps, out string error)
        {
            error = null;
            foreach (RoadEndCap cap in caps)
            {
                if (cap == null)
                    continue;
                if (!cap.TryValidate(out string capError))
                {
                    error = cap.name + " is invalid: " + capError;
                    return false;
                }
            }
            return true;
        }

        private static bool TryRebuildActiveEndCapsWithUndo(RoadEndCap[] caps, out string error)
        {
            error = null;
            if (caps.Length == 0)
                return true;
            if (!TryValidateActiveEndCaps(caps, out error))
                return false;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Rebuild road end caps");
            try
            {
                foreach (RoadEndCap cap in caps)
                {
                    if (cap == null || cap.GeneratedRoot == null)
                        continue;
                    if (!cap.TryRefreshActiveWithUndo(out string capError))
                        throw new System.InvalidOperationException(cap.name + ": " + capError);
                }
                return true;
            }
            catch (System.Exception exception)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                error = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        private static RoadEndCap[] CollectActiveEndCaps(IEnumerable<RoadSection> sections)
        {
            var sectionSet = new HashSet<RoadSection>((sections ?? System.Array.Empty<RoadSection>())
                .Where(section => section != null));
            if (sectionSet.Count == 0)
                return System.Array.Empty<RoadEndCap>();

            return Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include)
                .Where(cap => cap != null && cap.GeneratedRoot != null && sectionSet.Contains(cap.Section))
                .OrderBy(cap => cap.Section.StableId, System.StringComparer.Ordinal)
                .ThenBy(cap => cap.End)
                .ToArray();
        }

        private static HashSet<RoadSection> CollectDownstreamSections(IEnumerable<RoadSection> roots)
        {
            RoadSection[] sceneSections = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            var affected = new HashSet<RoadSection>();
            var pending = new Queue<RoadSection>(roots);

            while (pending.Count > 0)
            {
                RoadSection current = pending.Dequeue();
                if (current == null || !affected.Add(current))
                    continue;

                foreach (RoadSection candidate in sceneSections)
                {
                    if (candidate != null && candidate.ConnectedFrom == current)
                        pending.Enqueue(candidate);
                }
            }

            return affected;
        }

        private static bool HasSelectedAncestor(RoadSection section, HashSet<RoadSection> selected)
        {
            var visited = new HashSet<RoadSection>();
            RoadSection upstream = section.ConnectedFrom;
            while (upstream != null && visited.Add(upstream))
            {
                if (selected.Contains(upstream))
                    return true;
                upstream = upstream.ConnectedFrom;
            }
            return false;
        }
    }
}
