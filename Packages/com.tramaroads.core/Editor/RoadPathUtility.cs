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
    /// <summary>A free road end that drawing can attach to.</summary>
    public sealed class RoadDrawSnap
    {
        public RoadSection Section;
        public RoadConnectorEnd End;
        public RoadConnector Connector;
        /// <summary>True when a new road must start here (the section's End is free).</summary>
        public bool IsUpstream => End == RoadConnectorEnd.End;
    }

    /// <summary>Creates and edits drawn roads (composite sections with <see cref="RoadPathAuthoring"/>).</summary>
    public static class RoadPathUtility
    {
        private const string UndoName = "Draw road";
        private const float ConnectionTolerance = 0.02f;

        public static List<RoadDrawSnap> FindFreeConnectors(Scene scene)
        {
            var result = new List<RoadDrawSnap>();
            foreach (RoadSection section in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Exclude))
            {
                if (section == null || section.gameObject.scene != scene || !section.TryValidateForRebuild(out _, out _))
                    continue;
                foreach (RoadConnectorEnd end in new[] { RoadConnectorEnd.Start, RoadConnectorEnd.End })
                    if (RoadConnectionCreationUtility.TryValidateSource(section, end, out _))
                        result.Add(new RoadDrawSnap { Section = section, End = end, Connector = section.GetConnector(end) });
            }
            return result;
        }

        public static RoadDrawSnap FindSnap(IReadOnlyList<RoadDrawSnap> candidates, Vector3 point, float radius)
        {
            RoadDrawSnap best = null;
            float bestDistance = radius;
            if (candidates == null)
                return null;
            foreach (RoadDrawSnap candidate in candidates)
            {
                if (candidate.Section == null)
                    continue;
                Vector3 delta = candidate.Connector.Position - point;
                delta.y = 0f;
                if (delta.magnitude > bestDistance)
                    continue;
                bestDistance = delta.magnitude;
                best = candidate;
            }
            return best;
        }

        public static float MinimumRadius(RoadSection section) => RoadPathBuilder.MinimumRadiusFor(
            section.EffectiveLaneCount, section.EffectiveLaneWidth, section.EffectiveLeftSidewalkWidth, section.EffectiveRightSidewalkWidth);

        public static float MinimumRadius(RoadTypePreset preset) => RoadPathBuilder.MinimumRadiusFor(
            preset.laneCount, preset.laneWidth, preset.leftSidewalkWidth, preset.rightSidewalkWidth);

        /// <summary>Builds the preview/creation input, applying snaps and the height rule.</summary>
        public static RoadPathBuildInput CreateInput(IList<Vector3> points, RoadDrawSnap startSnap, RoadDrawSnap endSnap,
            float minimumRadius, float cornerRadius, float transitionLength, bool useHeights)
        {
            var input = new RoadPathBuildInput
            {
                CornerRadius = cornerRadius,
                TransitionLength = transitionLength,
                MinimumRadius = minimumRadius,
                UseHeights = true
            };
            input.Points.AddRange(points);
            if (input.Points.Count == 0)
                return input;
            if (!useHeights)
            {
                float level = startSnap != null ? startSnap.Connector.Position.y : input.Points[0].y;
                for (int i = 0; i < input.Points.Count; i++)
                    input.Points[i] = new Vector3(input.Points[i].x, level, input.Points[i].z);
            }
            if (startSnap != null)
            {
                input.Points[0] = startSnap.Connector.Position;
                input.StartHeading = startSnap.IsUpstream ? startSnap.Connector.Tangent : -startSnap.Connector.Tangent;
                input.StartGradePercent = startSnap.IsUpstream ? startSnap.Connector.GradePercent : -startSnap.Connector.GradePercent;
            }
            if (endSnap != null && input.Points.Count > 1)
            {
                input.Points[input.Points.Count - 1] = endSnap.Connector.Position;
                input.EndHeading = endSnap.IsUpstream ? -endSnap.Connector.Tangent : endSnap.Connector.Tangent;
                input.EndGradePercent = endSnap.IsUpstream ? -endSnap.Connector.GradePercent : endSnap.Connector.GradePercent;
            }
            return input;
        }

        /// <summary>
        /// Creates one drawn road (two with <paramref name="dualCarriageway"/>) as a single Undo step.
        /// Snapped ends are connected when the profiles and orientation allow a chain link.
        /// </summary>
        public static bool TryCreateRoad(Scene scene, IList<Vector3> userPoints, RoadDrawSnap startSnap, RoadDrawSnap endSnap,
            RoadTypePreset preset, float cornerRadius, float transitionLength, bool useHeights,
            bool dualCarriageway, float medianWidth, out List<RoadSection> created, out string message)
        {
            created = new List<RoadSection>();
            message = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                message = "Roads can only be drawn in Edit mode.";
                return false;
            }
            if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene))
            {
                message = "Open a normal scene before drawing roads.";
                return false;
            }
            if (userPoints == null || userPoints.Count < 2)
            {
                message = RoadText.T("draw.needTwo");
                return false;
            }
            if (preset == null)
                preset = RoadTypePresetLibrary.GetBuiltIn(RoadTypePresetLibrary.DefaultId);
            RoadNetwork[] networks = SceneNetworks(scene);
            if (networks.Length > 1)
            {
                message = "The scene has several road networks; keep one network per scene to draw roads.";
                return false;
            }

            var points = new List<Vector3>(userPoints);
            string warning = null;
            OrientSnaps(points, ref startSnap, ref endSnap, ref warning);
            if (dualCarriageway && (startSnap != null || endSnap != null))
            {
                warning = Append(warning, "Dual carriageways are drawn unconnected; snapped ends were ignored.");
                startSnap = endSnap = null;
            }
            RoadSection profileSource = startSnap != null ? startSnap.Section : endSnap != null ? endSnap.Section : null;
            if (profileSource != null && Vector3.Angle(profileSource.referencePlaneNormal, Vector3.up) > 0.01f)
            {
                message = "The road being connected uses an inclined reference plane. Drawing supports level reference planes only.";
                return false;
            }

            Material[] materials = null;
            RoadSurfaceProfile surfaceProfile = null;
            if (profileSource == null && !RoadPackageStarter.TryResolveDefaultMaterials(scene, out materials, out surfaceProfile, out message))
                return false;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(RoadText.T("draw.undo"));
            try
            {
                if (startSnap != null)
                    Undo.RegisterCompleteObjectUndo(new Object[] { startSnap.Section, startSnap.Section.transform }, UndoName);
                if (endSnap != null)
                    Undo.RegisterCompleteObjectUndo(new Object[] { endSnap.Section, endSnap.Section.transform }, UndoName);
                RoadNetwork network = networks.FirstOrDefault();
                if (network == null)
                    network = RoadHierarchyUtility.FindOrCreateNetwork(scene, UndoName);
                else
                    Undo.RegisterCompleteObjectUndo(network, UndoName);
                // A road drawn from a snapped end joins that road's parent; otherwise its folder.
                Transform parent = RoadHierarchyUtility.ResolveParent(scene,
                    dualCarriageway ? RoadHierarchyKind.Highways : RoadHierarchyKind.Roads, profileSource, UndoName);

                string name = dualCarriageway ? "Carriageway A" : "Drawn Road";
                RoadSection main = CreateSection(scene, name, points, startSnap, endSnap, preset, profileSource,
                    materials, surfaceProfile, cornerRadius, transitionLength, useHeights,
                    RoadLaneDirection.IncreasingStation, null, parent);
                created.Add(main);

                if (startSnap != null && !main.TryConnectStartTo(startSnap.Section, out string startError))
                    warning = Append(warning, "Start not connected: " + startError);
                if (endSnap != null)
                {
                    float gap = Vector3.Distance(main.EndConnector.Position, endSnap.Connector.Position);
                    if (gap > ConnectionTolerance)
                        warning = Append(warning, "End not connected: the drawn end misses the road end by " + gap.ToString("0.###") + " m.");
                    else if (!endSnap.Section.TryConnectStartTo(main, out string endError))
                        warning = Append(warning, "End not connected: " + endError);
                }

                if (dualCarriageway)
                {
                    float offset = preset.CarriagewayWidth + Mathf.Max(0.5f, medianWidth);
                    List<Vector3> offsetPoints = RoadPathBuilder.OffsetPoints(points, offset, out float[] delta);
                    offsetPoints.Reverse();
                    Array.Reverse(delta);
                    var radii = new float[delta.Length];
                    for (int i = 0; i < radii.Length; i++)
                        radii[i] = Mathf.Max(1f, cornerRadius + delta[i]);
                    created.Add(CreateSection(scene, "Carriageway B", offsetPoints, null, null, preset, null,
                        materials, surfaceProfile, cornerRadius, transitionLength, useHeights,
                        RoadLaneDirection.IncreasingStation, radii, parent));
                }

                var rebuild = new List<RoadSection>(created);
                if (endSnap != null && endSnap.Section.ConnectedFrom == main)
                    rebuild.Add(endSnap.Section);
                if (!RoadSectionEditor.TryRebuildWithUndo(out string rebuildError, rebuild.ToArray()))
                    throw new InvalidOperationException(rebuildError);

                Undo.RegisterCompleteObjectUndo(network, UndoName);
                network.SynchronizeFromLegacyConnections();
                if (!network.TryRebuildLaneGraph(out string graphError))
                    throw new InvalidOperationException(graphError);
                EditorUtility.SetDirty(network);
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.objects = created.Select(section => (Object)section.gameObject).ToArray();
                message = Append(RoadText.T("draw.created", created.Sum(section => section.PathLength)), warning);
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                created.Clear();
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        /// <summary>Regenerates the section's alignment and vertical profile from its authoring points.</summary>
        public static bool TryApplyAuthoring(RoadPathAuthoring authoring, out string error)
        {
            error = null;
            RoadSection section = authoring != null ? authoring.Section : null;
            if (section == null)
            {
                error = "The path has no road section.";
                return false;
            }
            List<Vector3> points = authoring.GetWorldPoints();
            if (points.Count < 2)
            {
                error = RoadText.T("draw.needTwo");
                return false;
            }
            var input = new RoadPathBuildInput
            {
                CornerRadius = authoring.cornerRadius,
                TransitionLength = authoring.transitionLength,
                MinimumRadius = MinimumRadius(section),
                UseHeights = authoring.useHeights
            };
            input.Points.AddRange(points);
            RoadSection upstream = section.ConnectedFrom;
            if (upstream != null)
            {
                RoadConnector connector = upstream.EndConnector;
                input.Points[0] = connector.Position;
                input.StartHeading = connector.Tangent;
                input.StartGradePercent = connector.GradePercent;
            }
            else if (authoring.startHeading.sqrMagnitude > 0.0001f)
            {
                input.StartHeading = authoring.startHeading;
                input.StartGradePercent = authoring.startGradePercent;
            }
            if (authoring.endHeading.sqrMagnitude > 0.0001f)
            {
                input.EndHeading = authoring.endHeading;
                input.EndGradePercent = authoring.endGradePercent;
            }
            if (!RoadPathBuilder.TryBuild(input, out RoadPathBuildResult result, out error))
                return false;

            Undo.RecordObjects(new Object[] { section, section.transform, authoring }, "Edit road path");
            List<Vector3> world = authoring.GetWorldPoints();
            if (upstream != null)
                world[0] = input.Points[0];
            section.transform.SetPositionAndRotation(result.Origin, result.Rotation);
            ApplyResult(section, result);
            authoring.SetWorldPoints(world);
            if (!section.TryValidateForRebuild(out error, out _))
                return false;
            EditorUtility.SetDirty(section);
            EditorUtility.SetDirty(authoring);
            PrefabUtility.RecordPrefabInstancePropertyModifications(section);
            PrefabUtility.RecordPrefabInstancePropertyModifications(section.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(authoring);
            return true;
        }

        private static RoadSection CreateSection(Scene scene, string name, List<Vector3> points,
            RoadDrawSnap startSnap, RoadDrawSnap endSnap, RoadTypePreset preset, RoadSection profileSource,
            Material[] materials, RoadSurfaceProfile surfaceProfile, float cornerRadius, float transitionLength,
            bool useHeights, RoadLaneDirection oneWayDirection, float[] radii, Transform parent)
        {
            var go = new GameObject(UniqueName(scene, name));
            SceneManager.MoveGameObjectToScene(go, scene);
            RoadHierarchyUtility.Place(go, parent);
            RoadSection section = go.AddComponent<RoadSection>();
            if (profileSource != null)
            {
                RoadConnectionCreationUtility.CopyRoadProfile(profileSource, section,
                    startSnap != null ? startSnap.End : endSnap.End);
            }
            else
            {
                RoadPackageStarter.ApplyMaterials(section, materials, surfaceProfile);
                preset.ApplyTo(section);
                section.crossSection.directions = preset.BuildDirections(section.EffectiveLaneCount, oneWayDirection);
                if (preset.generateColliders)
                    go.AddComponent<RoadColliderSettings>();
                RoadSurfaceInspector.ApplyNewPieceDefaults(section);
            }
            section.crosswalks = new List<CrosswalkFeature>();
            section.speedLimits = new List<SpeedLimitFeature>();
            section.referencePlaneNormal = Vector3.up;

            RoadPathBuildInput input = CreateInput(points, startSnap, endSnap, MinimumRadius(section),
                cornerRadius, transitionLength, useHeights);
            input.PointRadii = radii;
            if (!RoadPathBuilder.TryBuild(input, out RoadPathBuildResult result, out string error))
            {
                Object.DestroyImmediate(go);
                throw new InvalidOperationException(error);
            }
            go.transform.SetPositionAndRotation(result.Origin, result.Rotation);
            ApplyResult(section, result);

            RoadPathAuthoring authoring = go.AddComponent<RoadPathAuthoring>();
            authoring.cornerRadius = cornerRadius;
            authoring.transitionLength = transitionLength;
            authoring.useHeights = true;
            authoring.SetWorldPoints(input.Points);
            if (input.StartHeading.HasValue && startSnap == null)
            {
                authoring.startHeading = input.StartHeading.Value;
                authoring.startGradePercent = input.StartGradePercent ?? 0f;
            }
            if (input.EndHeading.HasValue)
            {
                authoring.endHeading = input.EndHeading.Value;
                authoring.endGradePercent = input.EndGradePercent ?? 0f;
            }

            if (!section.TryValidateForRebuild(out error, out _))
            {
                Object.DestroyImmediate(go);
                throw new InvalidOperationException(error);
            }
            Undo.RegisterCreatedObjectUndo(go, UndoName);
            return section;
        }

        /// <summary>Single straight paths become Straight sections so junction tools can use them.</summary>
        private static void ApplyResult(RoadSection section, RoadPathBuildResult result)
        {
            section.verticalProfile = result.VerticalProfile;
            List<RoadAlignmentElement> elements = result.Alignment.elements;
            bool straight = elements.All(element => Mathf.Abs(element.startCurvature) < 1e-6f && Mathf.Abs(element.endCurvature) < 1e-6f);
            if (straight && result.Length >= 1f)
            {
                section.shape = RoadSectionShape.Straight;
                section.length = result.Length;
                section.alignment = result.Alignment;
                return;
            }
            section.shape = RoadSectionShape.Composite;
            section.alignment = result.Alignment;
        }

        private static void OrientSnaps(List<Vector3> points, ref RoadDrawSnap startSnap, ref RoadDrawSnap endSnap, ref string warning)
        {
            bool keep = (startSnap == null || startSnap.IsUpstream) && (endSnap == null || !endSnap.IsUpstream);
            bool reverse = (endSnap == null || endSnap.IsUpstream) && (startSnap == null || !startSnap.IsUpstream);
            if (keep)
                return;
            if (reverse)
            {
                points.Reverse();
                RoadDrawSnap swap = startSnap;
                startSnap = endSnap;
                endSnap = swap;
                return;
            }
            // Both snaps want the same orientation: keep the first and leave the other end free.
            warning = Append(warning, "Only the first snapped end can be chained; the other end touches its road without a link.");
            if (startSnap.IsUpstream)
                endSnap = null;
            else
            {
                points.Reverse();
                endSnap = startSnap;
                startSnap = null;
            }
        }

        private static RoadNetwork[] SceneNetworks(Scene scene) =>
            Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network != null && network.gameObject.scene == scene).ToArray();

        private static string UniqueName(Scene scene, string baseName)
        {
            var names = new HashSet<string>(scene.GetRootGameObjects().Select(root => root.name));
            if (!names.Contains(baseName))
                return baseName;
            for (int i = 2; ; i++)
                if (!names.Contains(baseName + " " + i))
                    return baseName + " " + i;
        }

        private static string Append(string first, string second) =>
            string.IsNullOrEmpty(first) ? second : string.IsNullOrEmpty(second) ? first : first + " " + second;
    }
}
