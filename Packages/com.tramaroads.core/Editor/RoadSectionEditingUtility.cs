using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Topology edits on existing sections: split at a station, join with the next section and
    /// insert a T/X junction in the middle of a straight road. Each operation is one Undo step,
    /// keeps the original section's identity and moves features to the part that contains them.
    /// </summary>
    public static class RoadSectionEditingUtility
    {
        private const float MinimumPartLength = 1f;

        public static bool TrySplit(RoadSection section, float station, out RoadSection second, out string message)
        {
            second = null;
            message = null;
            if (!TryValidateEditable(section, out message))
                return false;
            float length = section.PathLength;
            if (station < MinimumPartLength || station > length - MinimumPartLength)
            {
                message = "Split station must leave at least " + MinimumPartLength + " m on each side (0–" + length.ToString("0.#") + " m).";
                return false;
            }
            if (section.shape == RoadSectionShape.CircularCurve)
            {
                float firstAngle = section.curveAngleDegrees * station / length;
                if (Mathf.Abs(firstAngle) < 0.1f || Mathf.Abs(section.curveAngleDegrees - firstAngle) < 0.1f)
                {
                    message = "Each part of a split curve needs at least 0.1° of turn.";
                    return false;
                }
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            const string undoName = "Split road section";
            Undo.SetCurrentGroupName(undoName);
            try
            {
                EndAttachments attachments = CollectEndAttachments(section);
                RecordForUndo(section, attachments, undoName);
                RemoveAuthoring(section);

                second = CreateCopy(section, section.name + " (2)", undoName);
                Undo.RegisterCompleteObjectUndo(new Object[] { section, section.transform }, undoName);
                attachments.RecordAgain(undoName);
                var dropped = new List<string>();
                SplitGeometry(section, second, station, length);
                FeatureSet far = PartitionFeatures(section, station, station, dropped);
                far.AssignTo(second);

                if (!second.TryConnectStartTo(section, out string error))
                    throw new InvalidOperationException(error);
                attachments.MoveTo(second);
                CopyVfx(section, second, undoName);
                Finish(section, undoName);
                message = RoadText.T("feedback.splitDone", station);
                if (dropped.Count > 0)
                    message += " " + RoadText.T("feedback.dropped", string.Join(", ", dropped));
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                second = null;
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        public static RoadSection FindNext(RoadSection section)
        {
            if (section == null)
                return null;
            RoadSection[] next = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(item => item != null && item.ConnectedFrom == section && item.gameObject.scene == section.gameObject.scene)
                .ToArray();
            return next.Length == 1 ? next[0] : null;
        }

        public static bool TryJoinWithNext(RoadSection first, out string message)
        {
            message = null;
            RoadSection second = FindNext(first);
            if (second == null)
            {
                message = "The section has no single downstream section to join.";
                return false;
            }
            if (!TryValidateEditable(first, out message) || !TryValidateEditable(second, out message))
                return false;
            if (Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include).Any(ramp =>
                    (ramp.branchSection == first && ramp.branchEnd == RoadConnectorEnd.End) ||
                    (ramp.branchSection == second && ramp.branchEnd == RoadConnectorEnd.Start)))
            {
                message = "A highway ramp is attached between these sections; they cannot be joined.";
                return false;
            }
            if (!TryBuildJoinedShape(first, second, out RoadSectionShape shape, out float joinedLength,
                    out float joinedAngle, out RoadAlignment joinedAlignment, out message))
                return false;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            const string undoName = "Join road sections";
            Undo.SetCurrentGroupName(undoName);
            try
            {
                EndAttachments attachments = CollectEndAttachments(second);
                RecordForUndo(first, attachments, undoName);
                Undo.RegisterCompleteObjectUndo(new Object[] { second, second.transform }, undoName);
                RemoveAuthoring(first);

                float firstLength = first.PathLength;
                first.verticalProfile = JoinVertical(first, second, firstLength);
                first.crossSection = JoinCrossSection(first, second, firstLength);
                ShiftFeaturesInto(second, first, firstLength);
                first.shape = shape;
                first.length = joinedLength;
                first.curveAngleDegrees = joinedAngle;
                if (joinedAlignment != null)
                    first.alignment = joinedAlignment;

                attachments.MoveTo(first);
                Mesh[] meshes = second.GetGeneratedMeshesSnapshot();
                second.ClearGeneratedMeshOwnershipForEditorTransaction();
                foreach (Mesh mesh in meshes)
                    if (mesh != null) Undo.DestroyObjectImmediate(mesh);
                Undo.DestroyObjectImmediate(second.gameObject);

                if (!first.TryValidateForRebuild(out string error, out _))
                    throw new InvalidOperationException(error);
                Finish(first, undoName);
                message = RoadText.T("feedback.joinDone");
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        /// <summary>
        /// Cuts a straight, level section around <paramref name="station"/> and inserts a T or X
        /// junction there. The far part becomes the junction's opposite branch; any downstream
        /// section or end cap is re-attached to it.
        /// </summary>
        public static bool TryInsertJunction(RoadSection section, float station, RoadConnectionCreationType type,
            RoadCreationSettings settings, out RoadJunction junction, out string message)
        {
            junction = null;
            message = null;
            if (type != RoadConnectionCreationType.TeeLeft && type != RoadConnectionCreationType.TeeRight &&
                type != RoadConnectionCreationType.Cross)
            {
                message = "Choose a T (left/right) or X junction.";
                return false;
            }
            if (!TryValidateEditable(section, out message))
                return false;
            if (section.shape != RoadSectionShape.Straight || (section.verticalProfile != null && !section.verticalProfile.IsFlat) ||
                (section.crossSection != null && section.crossSection.HasKeys) ||
                Vector3.Angle(section.referencePlaneNormal, Vector3.up) > 0.01f)
            {
                message = "Junctions can be inserted in straight, level sections without cross-section keys. Split the section or draw a straight stretch first.";
                return false;
            }
            settings = settings != null ? settings.Clone() : RoadCreationSettings.Active.Clone();
            settings.Sanitize();
            float length = section.PathLength;
            float mouth = section.RoadWidth * 0.5f + settings.junctionCornerRadius;
            if (station - mouth < MinimumPartLength || length - station - mouth < MinimumPartLength)
            {
                message = "The junction needs " + (mouth + MinimumPartLength).ToString("0.#") +
                          " m of road on each side of the station (section length " + length.ToString("0.#") + " m).";
                return false;
            }

            EndAttachments attachments = CollectEndAttachments(section);
            if (attachments.HasJunctionOrPiece)
            {
                message = "The section end belongs to a junction or roundabout. Split the section and insert the junction on the free part.";
                return false;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            const string undoName = "Insert road junction";
            Undo.SetCurrentGroupName(undoName);
            try
            {
                RecordForUndo(section, attachments, undoName);
                RemoveAuthoring(section);
                attachments.Detach();
                foreach (RoadNetwork network in SceneNetworks(section.gameObject.scene))
                    network.SynchronizeFromLegacyConnections();

                // Keep the near part on the original section; the far features move to the new branch.
                var dropped = new List<string>();
                FeatureSet far = PartitionFeatures(section, station - mouth, station + mouth, dropped);
                section.length = station - mouth;

                if (!RoadConnectionCreationUtility.TryCreate(section, RoadConnectorEnd.End, type, out GameObject created,
                        out string reason, RoadBridgeStyle.Slab, RoadTunnelStyle.Box, RoadConnectionVerticalPreset.Level,
                        false, RoadEndCapKind.CurbBar, settings))
                    throw new InvalidOperationException(reason);
                junction = created.GetComponent<RoadJunction>();
                RoadJunctionAccess opposite = junction.accesses.FirstOrDefault(access => access.direction == RoadJunctionDirection.North);
                if (opposite == null || opposite.section == null)
                    throw new InvalidOperationException("The junction has no opposite branch.");
                RoadSection branch = opposite.section;
                Undo.RegisterCompleteObjectUndo(new Object[] { branch, branch.transform }, undoName);
                branch.length = length - station - mouth;
                far.AssignTo(branch);

                attachments.RecordAgain(undoName);
                attachments.MoveTo(branch);
                CopyVfx(section, branch, undoName);
                CopyVfx(section, junction, undoName);
                Finish(section, undoName);
                message = RoadText.T("feedback.junctionDone");
                if (dropped.Count > 0)
                    message += " " + RoadText.T("feedback.dropped", string.Join(", ", dropped));
                Selection.activeGameObject = created;
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                junction = null;
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        private static bool TryValidateEditable(RoadSection section, out string message)
        {
            message = null;
            if (section == null)
            {
                message = RoadText.T("builder.noSelection");
                return false;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                message = "Topology edits are only available in Edit mode.";
                return false;
            }
            Scene scene = section.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene) ||
                PrefabUtility.IsPartOfPrefabAsset(section.gameObject) || PrefabStageUtility.GetPrefabStage(section.gameObject) != null)
            {
                message = "Select a section in a normal loaded scene (not a Prefab stage).";
                return false;
            }
            if (!section.TryValidateForRebuild(out string error, out _))
            {
                message = section.name + " is invalid: " + error;
                return false;
            }
            if (Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include).Any(span => span.EffectiveSection == section))
            {
                message = "Sections with a bridge or tunnel cannot be split or joined. Remove the structure first.";
                return false;
            }
            if (Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include).Any(ramp => ramp.source == section))
            {
                message = "Sections that carry a highway ramp cannot be split or joined.";
                return false;
            }
            return true;
        }

        private sealed class EndAttachments
        {
            public RoadSection Downstream;
            public readonly List<RoadEndCap> Caps = new List<RoadEndCap>();
            public readonly List<RoadJunctionAccess> JunctionAccesses = new List<RoadJunctionAccess>();
            public readonly List<RoadJunction> Junctions = new List<RoadJunction>();
            public readonly List<RoadRoundaboutAccess> RoundaboutAccesses = new List<RoadRoundaboutAccess>();
            public readonly List<RoadRoundabout> Roundabouts = new List<RoadRoundabout>();
            /// <summary>Ramps whose free end holds this section's End (for example a collector's entrance).</summary>
            public readonly List<RoadRamp> Ramps = new List<RoadRamp>();
            public bool HasJunctionOrPiece => JunctionAccesses.Count > 0 || RoundaboutAccesses.Count > 0;

            public void RecordAgain(string undoName)
            {
                if (Downstream != null) Undo.RegisterCompleteObjectUndo(new Object[] { Downstream, Downstream.transform }, undoName);
                foreach (RoadEndCap cap in Caps) Undo.RegisterCompleteObjectUndo(cap, undoName);
                foreach (RoadJunction junction in Junctions) Undo.RegisterCompleteObjectUndo(junction, undoName);
                foreach (RoadRoundabout roundabout in Roundabouts) Undo.RegisterCompleteObjectUndo(roundabout, undoName);
                foreach (RoadRamp ramp in Ramps) Undo.RegisterCompleteObjectUndo(ramp, undoName);
            }

            public void Detach()
            {
                Downstream?.DisconnectStart();
                foreach (RoadEndCap cap in Caps) cap.Section = null;
                foreach (RoadRamp ramp in Ramps) ramp.branchSection = null;
            }

            public void MoveTo(RoadSection target)
            {
                if (Downstream != null)
                {
                    Downstream.DisconnectStart();
                    if (!Downstream.TryConnectStartTo(target, out string error))
                        throw new InvalidOperationException(Downstream.name + ": " + error);
                    EditorUtility.SetDirty(Downstream);
                }
                foreach (RoadEndCap cap in Caps) { cap.Section = target; cap.End = RoadConnectorEnd.End; EditorUtility.SetDirty(cap); }
                foreach (RoadJunctionAccess access in JunctionAccesses) access.section = target;
                foreach (RoadRoundaboutAccess access in RoundaboutAccesses) access.section = target;
                foreach (RoadJunction junction in Junctions) EditorUtility.SetDirty(junction);
                foreach (RoadRoundabout roundabout in Roundabouts) EditorUtility.SetDirty(roundabout);
                foreach (RoadRamp ramp in Ramps) { ramp.branchSection = target; ramp.branchEnd = RoadConnectorEnd.End; EditorUtility.SetDirty(ramp); }
            }
        }

        private static EndAttachments CollectEndAttachments(RoadSection section)
        {
            var result = new EndAttachments { Downstream = FindNext(section) };
            foreach (RoadEndCap cap in Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include))
                if (cap != null && cap.Section == section && cap.End == RoadConnectorEnd.End)
                    result.Caps.Add(cap);
            foreach (RoadJunction junction in Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
            {
                if (junction == null || junction.accesses == null) continue;
                foreach (RoadJunctionAccess access in junction.accesses)
                    if (access != null && access.section == section && access.end == RoadConnectorEnd.End)
                    {
                        result.JunctionAccesses.Add(access);
                        if (!result.Junctions.Contains(junction)) result.Junctions.Add(junction);
                    }
            }
            foreach (RoadRamp ramp in Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include))
                if (ramp != null && ramp.branchSection == section && ramp.branchEnd == RoadConnectorEnd.End)
                    result.Ramps.Add(ramp);
            foreach (RoadRoundabout roundabout in Object.FindObjectsByType<RoadRoundabout>(FindObjectsInactive.Include))
            {
                if (roundabout == null || roundabout.accesses == null) continue;
                foreach (RoadRoundaboutAccess access in roundabout.accesses)
                    if (access != null && access.section == section && access.end == RoadConnectorEnd.End)
                    {
                        result.RoundaboutAccesses.Add(access);
                        if (!result.Roundabouts.Contains(roundabout)) result.Roundabouts.Add(roundabout);
                    }
            }
            return result;
        }

        private static void RecordForUndo(RoadSection section, EndAttachments attachments, string undoName)
        {
            Undo.RegisterCompleteObjectUndo(new Object[] { section, section.transform }, undoName);
            attachments.RecordAgain(undoName);
            foreach (RoadNetwork network in SceneNetworks(section.gameObject.scene))
                Undo.RegisterCompleteObjectUndo(network, undoName);
        }

        private static void RemoveAuthoring(RoadSection section)
        {
            RoadPathAuthoring authoring = section.GetComponent<RoadPathAuthoring>();
            if (authoring != null)
                Undo.DestroyObjectImmediate(authoring);
        }

        private static RoadSection CreateCopy(RoadSection source, string name, string undoName)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, source.gameObject.scene);
            go.transform.SetParent(source.transform.parent, false);
            go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            RoadSection copy = go.AddComponent<RoadSection>();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(source), copy);
            copy.ClearGeneratedMeshOwnershipForEditorTransaction();
            copy.DisconnectStart();
            using (var serialized = new SerializedObject(copy))
            {
                serialized.FindProperty("stableId").stringValue = Guid.NewGuid().ToString("N");
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            copy.driveways = new List<RoadDrivewayFeature>();
            copy.damagePatches = new List<RoadDamagePatchFeature>();
            copy.crosswalks = new List<CrosswalkFeature>();
            copy.speedLimits = new List<SpeedLimitFeature>();
            RoadColliderSettings colliders = source.GetComponent<RoadColliderSettings>();
            if (colliders != null)
            {
                RoadColliderSettings copied = go.AddComponent<RoadColliderSettings>();
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(colliders), copied);
            }
            Undo.RegisterCreatedObjectUndo(go, undoName);
            return copy;
        }

        /// <summary>Gives <paramref name="target"/> the same rain/dust controller as <paramref name="source"/>.</summary>
        private static void CopyVfx(RoadSection source, Component target, string undoName)
        {
            RoadVfxController original = source.GetComponent<RoadVfxController>();
            if (original == null || target == null || target.GetComponent<RoadVfxController>() != null)
                return;
            RoadVfxController copy = Undo.AddComponent<RoadVfxController>(target.gameObject);
            copy.section = target as RoadSection;
            copy.surfaceHost = target is RoadSection ? null : target as MonoBehaviour;
            copy.profile = original.profile;
            copy.rainfall = original.rainfall;
            copy.viewCamera = original.viewCamera;
            copy.randomSeed = original.randomSeed;
            EditorUtility.SetDirty(copy);
        }

        private static void SplitGeometry(RoadSection first, RoadSection second, float station, float length)
        {
            switch (first.shape)
            {
                case RoadSectionShape.Straight:
                    first.length = station;
                    second.length = length - station;
                    break;
                case RoadSectionShape.CircularCurve:
                    float total = first.curveAngleDegrees;
                    first.curveAngleDegrees = total * station / length;
                    second.curveAngleDegrees = total - first.curveAngleDegrees;
                    second.curveRadius = first.curveRadius;
                    break;
                case RoadSectionShape.Composite:
                    SplitAlignment(first.alignment, station, out RoadAlignment near, out RoadAlignment far);
                    first.alignment = near;
                    second.alignment = far;
                    break;
            }

            List<RoadVerticalKey> keys = ManualKeys(first);
            if (keys.Count > 0)
            {
                first.verticalProfile.Evaluate(station, length, out float elevation, out float grade);
                var near = new RoadVerticalProfile();
                var far = new RoadVerticalProfile();
                near.keys.AddRange(keys.Where(key => key.station < station - 0.01f));
                near.keys.Add(Manual(station, elevation, grade));
                far.keys.Add(Manual(0f, 0f, grade));
                far.keys.AddRange(keys.Where(key => key.station > station + 0.01f)
                    .Select(key => Manual(key.station - station, key.elevation - elevation, key.gradePercent)));
                first.verticalProfile = near;
                second.verticalProfile = far;
            }
            else
            {
                second.verticalProfile = new RoadVerticalProfile();
            }

            if (first.crossSection != null && first.crossSection.HasKeys)
            {
                RoadCrossSectionSample sample = first.EvaluateCrossSection(station);
                List<RoadCrossSectionKey> source = first.crossSection.keys;
                var near = source.Where(key => key.station < station - 0.01f).Select(Clone).ToList();
                near.Add(Key(station, sample));
                var far = new List<RoadCrossSectionKey> { Key(0f, sample) };
                far.AddRange(source.Where(key => key.station > station + 0.01f).Select(key =>
                {
                    RoadCrossSectionKey shifted = Clone(key);
                    shifted.station -= station;
                    return shifted;
                }));
                first.crossSection.keys = near;
                second.crossSection.keys = far;
            }
        }

        private static void SplitAlignment(RoadAlignment alignment, float station, out RoadAlignment near, out RoadAlignment far)
        {
            near = new RoadAlignment();
            far = new RoadAlignment();
            float start = 0f;
            foreach (RoadAlignmentElement element in alignment.elements)
            {
                float end = start + element.length;
                if (end <= station + 0.005f)
                    near.elements.Add(Clone(element));
                else if (start >= station - 0.005f)
                    far.elements.Add(Clone(element));
                else
                {
                    float t = station - start;
                    float curvature = Mathf.Lerp(element.startCurvature, element.endCurvature, t / element.length);
                    near.elements.Add(new RoadAlignmentElement { length = t, startCurvature = element.startCurvature, endCurvature = curvature });
                    far.elements.Add(new RoadAlignmentElement { length = element.length - t, startCurvature = curvature, endCurvature = element.endCurvature });
                }
                start = end;
            }
        }

        private static bool TryBuildJoinedShape(RoadSection first, RoadSection second, out RoadSectionShape shape,
            out float length, out float angle, out RoadAlignment alignment, out string message)
        {
            shape = first.shape;
            length = first.length;
            angle = first.curveAngleDegrees;
            alignment = null;
            message = null;
            if (first.shape == RoadSectionShape.Straight && second.shape == RoadSectionShape.Straight)
            {
                length = first.PathLength + second.PathLength;
                return true;
            }
            if (first.shape == RoadSectionShape.CircularCurve && second.shape == RoadSectionShape.CircularCurve &&
                Mathf.Abs(first.EffectiveCurveRadius - second.EffectiveCurveRadius) < 0.001f &&
                Mathf.Sign(first.curveAngleDegrees) == Mathf.Sign(second.curveAngleDegrees) &&
                Mathf.Abs(first.curveAngleDegrees + second.curveAngleDegrees) <= 170f)
            {
                angle = first.curveAngleDegrees + second.curveAngleDegrees;
                return true;
            }
            alignment = new RoadAlignment();
            alignment.elements.AddRange(ToElements(first));
            alignment.elements.AddRange(ToElements(second));
            if (!alignment.TryValidate(out string error))
            {
                message = "These sections cannot be joined: their curvature differs at the joint (" + error + ")";
                return false;
            }
            shape = RoadSectionShape.Composite;
            return true;
        }

        private static IEnumerable<RoadAlignmentElement> ToElements(RoadSection section)
        {
            switch (section.shape)
            {
                case RoadSectionShape.Composite:
                    return section.alignment.elements.Select(Clone);
                case RoadSectionShape.CircularCurve when Mathf.Abs(section.curveAngleDegrees) >= 0.1f:
                    float k = Mathf.Sign(section.curveAngleDegrees) / section.EffectiveCurveRadius;
                    return new[] { new RoadAlignmentElement { length = section.PathLength, startCurvature = k, endCurvature = k } };
                default:
                    return new[] { new RoadAlignmentElement { length = section.PathLength } };
            }
        }

        private static RoadVerticalProfile JoinVertical(RoadSection first, RoadSection second, float firstLength)
        {
            List<RoadVerticalKey> near = ManualKeys(first);
            List<RoadVerticalKey> far = ManualKeys(second);
            var result = new RoadVerticalProfile();
            if (near.Count == 0 && far.Count == 0)
                return result;
            float endElevation = 0f, endGrade = 0f;
            if (near.Count > 0)
                first.verticalProfile.Evaluate(firstLength, firstLength, out endElevation, out endGrade);
            else
                near.Add(Manual(0f, 0f, 0f));
            result.keys.AddRange(near.Where(key => key.station < firstLength - 0.01f));
            result.keys.Add(Manual(firstLength, endElevation, endGrade));
            float farBase = 0f;
            if (far.Count > 0)
                second.verticalProfile.Evaluate(0f, second.PathLength, out farBase, out _);
            if (far.Count == 0)
                far.Add(Manual(second.PathLength, 0f, 0f));
            result.keys.AddRange(far.Where(key => key.station > 0.01f)
                .Select(key => Manual(key.station + firstLength, key.elevation - farBase + endElevation, key.gradePercent)));
            return result;
        }

        private static RoadCrossSectionProfile JoinCrossSection(RoadSection first, RoadSection second, float firstLength)
        {
            RoadCrossSectionProfile result = first.crossSection ?? new RoadCrossSectionProfile();
            bool keys = first.crossSection != null && first.crossSection.HasKeys ||
                        second.crossSection != null && second.crossSection.HasKeys;
            if (!keys)
                return result;
            var joined = new List<RoadCrossSectionKey>();
            if (first.crossSection != null && first.crossSection.HasKeys)
                joined.AddRange(first.crossSection.keys.Select(Clone));
            else
                joined.Add(Key(0f, first.EvaluateCrossSection(0f)));
            if (joined[joined.Count - 1].station < firstLength - 0.01f)
                joined.Add(Key(firstLength, first.EvaluateCrossSection(firstLength)));
            IEnumerable<RoadCrossSectionKey> far = second.crossSection != null && second.crossSection.HasKeys
                ? second.crossSection.keys.Select(Clone)
                : new[] { Key(second.PathLength, second.EvaluateCrossSection(second.PathLength)) };
            foreach (RoadCrossSectionKey key in far)
            {
                if (key.station <= 0.01f) continue;
                key.station += firstLength;
                joined.Add(key);
            }
            result.keys = joined;
            return result;
        }

        private sealed class FeatureSet
        {
            public readonly List<RoadDrivewayFeature> driveways = new List<RoadDrivewayFeature>();
            public readonly List<RoadDamagePatchFeature> damagePatches = new List<RoadDamagePatchFeature>();
            public readonly List<CrosswalkFeature> crosswalks = new List<CrosswalkFeature>();
            public readonly List<SpeedLimitFeature> speedLimits = new List<SpeedLimitFeature>();

            public void AssignTo(RoadSection section)
            {
                section.driveways = new List<RoadDrivewayFeature>(driveways);
                section.damagePatches = new List<RoadDamagePatchFeature>(damagePatches);
                section.crosswalks = new List<CrosswalkFeature>(crosswalks);
                section.speedLimits = new List<SpeedLimitFeature>(speedLimits);
            }
        }

        /// <summary>Keeps features before <paramref name="cutStart"/>, returns those after <paramref name="cutEnd"/> shifted to start at zero.</summary>
        private static FeatureSet PartitionFeatures(RoadSection near, float cutStart, float cutEnd, List<string> dropped)
        {
            var far = new FeatureSet();
            float shift = cutEnd;
            var keepDriveways = new List<RoadDrivewayFeature>();
            foreach (RoadDrivewayFeature item in near.driveways ?? new List<RoadDrivewayFeature>())
            {
                float half = item.width * 0.5f + item.transitionLength;
                Place(item, item.station - half, item.station + half, cutStart, cutEnd, keepDriveways, far.driveways,
                    moved => moved.station -= shift, "driveway", dropped);
            }
            near.driveways = keepDriveways;

            var keepDamage = new List<RoadDamagePatchFeature>();
            foreach (RoadDamagePatchFeature item in near.damagePatches ?? new List<RoadDamagePatchFeature>())
                Place(item, item.station - item.length * 0.5f, item.station + item.length * 0.5f, cutStart, cutEnd,
                    keepDamage, far.damagePatches, moved => moved.station -= shift, "damage", dropped);
            near.damagePatches = keepDamage;

            var keepCrossings = new List<CrosswalkFeature>();
            foreach (CrosswalkFeature item in near.crosswalks ?? new List<CrosswalkFeature>())
                Place(item, item.distance, item.distance + item.depth, cutStart, cutEnd, keepCrossings, far.crosswalks,
                    moved => moved.distance -= shift, "crosswalk", dropped);
            near.crosswalks = keepCrossings;

            var keepSpeed = new List<SpeedLimitFeature>();
            foreach (SpeedLimitFeature item in near.speedLimits ?? new List<SpeedLimitFeature>())
            {
                float radius = item.roadMarkingEnabled ? item.markingDiameter * 0.5f + 0.1f : 0.1f;
                Place(item, item.distance - radius, item.distance + radius, cutStart, cutEnd, keepSpeed, far.speedLimits,
                    moved => moved.distance -= shift, item.kilometersPerHour + " km/h", dropped);
            }
            near.speedLimits = keepSpeed;
            return far;
        }

        private static void Place<T>(T item, float from, float to, float cutStart, float cutEnd, List<T> near, List<T> far,
            Action<T> shift, string label, List<string> dropped)
        {
            if (to <= cutStart + 0.001f)
                near.Add(item);
            else if (from >= cutEnd - 0.001f)
            {
                shift(item);
                far.Add(item);
            }
            else
                dropped.Add(label);
        }

        private static void ShiftFeaturesInto(RoadSection from, RoadSection into, float offset)
        {
            foreach (RoadDrivewayFeature item in from.driveways) { item.station += offset; into.driveways.Add(item); }
            foreach (RoadDamagePatchFeature item in from.damagePatches) { item.station += offset; into.damagePatches.Add(item); }
            foreach (CrosswalkFeature item in from.crosswalks) { item.distance += offset; into.crosswalks.Add(item); }
            foreach (SpeedLimitFeature item in from.speedLimits) { item.distance += offset; into.speedLimits.Add(item); }
        }

        private static void Finish(RoadSection section, string undoName)
        {
            Scene scene = section.gameObject.scene;
            RoadNetwork[] networks = SceneNetworks(scene);
            if (networks.Length == 1)
            {
                if (!RoadNetworkEditor.TryRebuildWithUndo(networks[0], false, out string reason))
                    throw new InvalidOperationException(reason);
            }
            else if (!RoadSectionEditor.TryRebuildWithUndo(out string error, section))
            {
                throw new InvalidOperationException(error);
            }
            EditorUtility.SetDirty(section);
            EditorSceneManager.MarkSceneDirty(scene);
            SceneView.RepaintAll();
        }

        private static List<RoadVerticalKey> ManualKeys(RoadSection section)
        {
            var result = new List<RoadVerticalKey>();
            RoadVerticalProfile profile = section.verticalProfile;
            if (profile == null || profile.keys == null || profile.keys.Count == 0)
                return result;
            float length = section.PathLength;
            foreach (RoadVerticalKey key in profile.keys.Where(key => key != null).OrderBy(key => key.station))
            {
                profile.Evaluate(key.station, length, out float elevation, out float grade);
                result.Add(Manual(key.station, elevation, grade));
            }
            return result;
        }

        private static RoadVerticalKey Manual(float station, float elevation, float grade) => new RoadVerticalKey
        {
            station = Mathf.Max(0f, station),
            elevation = elevation,
            tangentMode = RoadVerticalTangentMode.Manual,
            gradePercent = grade
        };

        private static RoadCrossSectionKey Key(float station, RoadCrossSectionSample sample) => new RoadCrossSectionKey
        {
            station = station,
            laneWidth = sample.LaneWidth,
            leftShoulder = sample.LeftShoulder,
            rightShoulder = sample.RightShoulder,
            bankDegrees = sample.BankDegrees
        };

        private static RoadCrossSectionKey Clone(RoadCrossSectionKey key) => new RoadCrossSectionKey
        {
            station = key.station,
            laneWidth = key.laneWidth,
            leftShoulder = key.leftShoulder,
            rightShoulder = key.rightShoulder,
            bankDegrees = key.bankDegrees
        };

        private static RoadAlignmentElement Clone(RoadAlignmentElement element) => new RoadAlignmentElement
        {
            length = element.length,
            startCurvature = element.startCurvature,
            endCurvature = element.endCurvature
        };

        private static RoadNetwork[] SceneNetworks(Scene scene) =>
            Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network != null && network.gameObject.scene == scene).ToArray();
    }
}
