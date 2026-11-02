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
    /// <summary>Creates roundabouts together with approach roads aligned to every access.</summary>
    public static class RoadRoundaboutCreationUtility
    {
        private const string UndoName = "Create roundabout";

        public static bool TryCreate(Scene scene, Vector3 position, int accessCount, int ringLanes, float islandRadius,
            float approachLength, RoadTypePreset approachPreset, out RoadRoundabout roundabout, out string message)
        {
            roundabout = null;
            message = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid() || !scene.isLoaded ||
                EditorSceneManager.IsPreviewScene(scene))
            {
                message = "Open a normal scene in Edit mode to create a roundabout.";
                return false;
            }
            accessCount = Mathf.Clamp(accessCount, 3, 8);
            ringLanes = Mathf.Clamp(ringLanes, 1, 4);
            if (approachPreset == null)
                approachPreset = RoadTypePresetLibrary.GetBuiltIn(RoadTypePresetLibrary.DefaultId);
            if (!RoadPackageStarter.TryResolveDefaultMaterials(scene, out Material[] materials, out RoadSurfaceProfile surface, out message))
                return false;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            try
            {
                RoadNetwork network = RoadAdvancedEditingUtility.FindOrCreateNetwork(scene);
                Undo.RegisterCompleteObjectUndo(network, UndoName);
                var go = new GameObject("Roundabout");
                SceneManager.MoveGameObjectToScene(go, scene);
                RoadHierarchyUtility.Place(go, RoadHierarchyUtility.ResolveParent(scene, RoadHierarchyKind.Roundabouts, null, UndoName));
                go.transform.position = position;
                roundabout = go.AddComponent<RoadRoundabout>();
                roundabout.laneCount = ringLanes;
                roundabout.laneWidth = Mathf.Max(3.2f, approachPreset.laneWidth);
                roundabout.islandRadius = Mathf.Max(3f, islandRadius);
                roundabout.asphaltMaterial = materials[0];
                roundabout.markingMaterial = materials[3];
                roundabout.curbMaterial = materials[2];
                roundabout.islandMaterial = materials[1];
                roundabout.surfaceProfile = surface;
                RoadSurfaceInspector.ApplyNewPieceDefaults(roundabout);
                roundabout.accesses = new List<RoadRoundaboutAccess>();
                for (int i = 0; i < accessCount; i++)
                    roundabout.accesses.Add(new RoadRoundaboutAccess { angleDegrees = 360f * i / accessCount });
                Undo.RegisterCreatedObjectUndo(go, UndoName);

                int created = CreateApproaches(roundabout, approachLength, approachPreset, materials, surface);
                if (!RoadNetworkEditor.TryRebuildWithUndo(network, false, out string error))
                    throw new InvalidOperationException(error);
                Selection.activeGameObject = go;
                message = RoadText.T("feedback.roundaboutDone", created);
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                roundabout = null;
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        /// <summary>Adds an approach road to every access that has none, then rebuilds the network.</summary>
        public static bool TryAddMissingApproaches(RoadRoundabout roundabout, float approachLength, out string message)
        {
            message = null;
            if (roundabout == null)
                return false;
            Scene scene = roundabout.gameObject.scene;
            if (!RoadPackageStarter.TryResolveDefaultMaterials(scene, out Material[] materials, out RoadSurfaceProfile surface, out message))
                return false;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create roundabout approaches");
            try
            {
                Undo.RegisterCompleteObjectUndo(roundabout, UndoName);
                RoadNetwork network = RoadAdvancedEditingUtility.FindOrCreateNetwork(scene);
                Undo.RegisterCompleteObjectUndo(network, UndoName);
                int created = CreateApproaches(roundabout, approachLength, RoadTypePresetLibrary.Active, materials, surface);
                if (!RoadNetworkEditor.TryRebuildWithUndo(network, false, out string error))
                    throw new InvalidOperationException(error);
                message = RoadText.T("feedback.roundaboutDone", created);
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

        private static int CreateApproaches(RoadRoundabout roundabout, float approachLength, RoadTypePreset preset,
            Material[] materials, RoadSurfaceProfile surface)
        {
            int created = 0;
            Undo.RegisterCompleteObjectUndo(roundabout, UndoName);
            foreach (RoadRoundaboutAccess access in roundabout.accesses)
            {
                if (access == null || access.section != null)
                    continue;
                var go = new GameObject("Roundabout approach " + Mathf.RoundToInt(access.angleDegrees) + "°");
                SceneManager.MoveGameObjectToScene(go, roundabout.gameObject.scene);
                RoadHierarchyUtility.Place(go, RoadHierarchyUtility.ResolveParent(roundabout.gameObject.scene,
                    RoadHierarchyKind.Roundabouts, roundabout, UndoName));
                RoadSection approach = go.AddComponent<RoadSection>();
                RoadPackageStarter.ApplyMaterials(approach, materials, surface);
                preset.ApplyTo(approach);
                approach.shape = RoadSectionShape.Straight;
                approach.length = Mathf.Max(5f, approachLength);
                approach.laneCount = access.entryLanes + access.exitLanes;
                approach.laneWidth = roundabout.laneWidth;
                approach.centerLine = CenterLineStyle.Solid;
                approach.crosswalks = new List<CrosswalkFeature>();
                approach.speedLimits = new List<SpeedLimitFeature>();
                // At a Start port the left lanes enter the ring and the right lanes leave it.
                approach.crossSection.directions = new List<RoadLaneDirection>();
                for (int lane = 0; lane < access.entryLanes; lane++)
                    approach.crossSection.directions.Add(RoadLaneDirection.DecreasingStation);
                for (int lane = 0; lane < access.exitLanes; lane++)
                    approach.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
                approach.crossSection.keys = new List<RoadCrossSectionKey>();
                // Approaches look exactly like their roundabout.
                approach.wetness = roundabout.wetness;
                approach.dirtAmount = roundabout.dirtAmount;
                approach.puddleCoverage = roundabout.puddleCoverage;
                if (roundabout.surfaceProfile != null) approach.surfaceProfile = roundabout.surfaceProfile;
                if (preset.generateColliders)
                    go.AddComponent<RoadColliderSettings>();
                Undo.RegisterCreatedObjectUndo(go, UndoName);
                RoadAdvancedEditingUtility.AlignRoadPort(approach, RoadConnectorEnd.Start,
                    roundabout.GetPortConnector(roundabout.AccessPortId(access)));
                access.section = approach;
                access.end = RoadConnectorEnd.Start;
                created++;
            }
            EditorUtility.SetDirty(roundabout);
            return created;
        }

        /// <summary>Free connectors of the approach roads, used to connect drawn roads.</summary>
        public static IEnumerable<RoadSection> GetApproaches(RoadRoundabout roundabout) =>
            roundabout.accesses.Where(access => access?.section != null).Select(access => access.section);
    }
}
