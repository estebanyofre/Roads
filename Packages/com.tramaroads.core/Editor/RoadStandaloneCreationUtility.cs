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
    /// <summary>Pieces that do not grow from an existing connector: a straight road and complete T/X junctions.</summary>
    public static class RoadStandaloneCreationUtility
    {
        /// <summary>Position on the ground under the Scene view pivot, or the pivot itself.</summary>
        public static Vector3 GetPlacementPoint(out float yawDegrees)
        {
            SceneView view = SceneView.lastActiveSceneView;
            yawDegrees = 0f;
            if (view == null)
                return Vector3.zero;
            Vector3 forward = view.rotation * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.0001f)
                yawDegrees = Mathf.Round(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg / 15f) * 15f;
            Vector3 pivot = view.pivot;
            if (Physics.Raycast(pivot + Vector3.up * 500f, Vector3.down, out RaycastHit hit, 2000f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;
            return pivot;
        }

        public static bool TryCreateStraight(Scene scene, Vector3 start, float yawDegrees, float length, RoadTypePreset preset,
            out RoadSection section, out string message)
        {
            section = null;
            message = null;
            if (!TryValidateScene(scene, out message))
                return false;
            if (!RoadPackageStarter.TryResolveDefaultMaterials(scene, out Material[] materials, out RoadSurfaceProfile surface, out message))
                return false;
            const string undoName = "Create road";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            try
            {
                RoadNetwork network = RoadAdvancedEditingUtility.FindOrCreateNetwork(scene);
                Undo.RegisterCompleteObjectUndo(network, undoName);
                RoadHierarchyKind kind = preset != null && preset.trafficLayout == RoadTrafficLayout.OneWay
                    ? RoadHierarchyKind.Highways : RoadHierarchyKind.Roads;
                Transform parent = RoadHierarchyUtility.ResolveParent(scene, kind, null, undoName);
                section = CreateStraight(scene, "Road", start, yawDegrees, length, preset, materials, surface, parent, undoName);
                if (!RoadSectionEditor.TryRebuildWithUndo(out string error, section))
                    throw new InvalidOperationException(error);
                network.SynchronizeFromLegacyConnections();
                if (!network.TryRebuildLaneGraph(out error))
                    throw new InvalidOperationException(error);
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject = section.gameObject;
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                section = null;
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        /// <summary>Creates a T or X junction centred on <paramref name="centre"/> with a road on every access.</summary>
        public static bool TryCreateJunction(Scene scene, Vector3 centre, float yawDegrees, RoadConnectionCreationType type,
            RoadTypePreset preset, RoadCreationSettings settings, out RoadJunction junction, out string message)
        {
            junction = null;
            message = null;
            if (type != RoadConnectionCreationType.TeeLeft && type != RoadConnectionCreationType.TeeRight &&
                type != RoadConnectionCreationType.Cross)
            {
                message = "Choose a T or X junction.";
                return false;
            }
            if (!TryValidateScene(scene, out message))
                return false;
            if (!RoadPackageStarter.TryResolveDefaultMaterials(scene, out Material[] materials, out RoadSurfaceProfile surface, out message))
                return false;
            if (preset == null)
                preset = RoadTypePresetLibrary.GetBuiltIn(RoadTypePresetLibrary.DefaultId);
            settings = settings != null ? settings.Clone() : RoadCreationSettings.Active.Clone();
            settings.Sanitize();
            const string undoName = "Create road junction";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            try
            {
                Quaternion rotation = Quaternion.Euler(0f, yawDegrees, 0f);
                Vector3 forward = rotation * Vector3.forward;
                float mouth = preset.CarriagewayWidth * 0.5f + settings.junctionCornerRadius;
                float length = settings.junctionBranchLength;
                Vector3 start = centre - forward * (mouth + length);
                // The junction and its branches follow the approach into the Junctions folder.
                Transform parent = RoadHierarchyUtility.ResolveParent(scene, RoadHierarchyKind.Junctions, null, undoName);
                RoadSection approach = CreateStraight(scene, "Road Section — South", start, yawDegrees, length,
                    preset, materials, surface, parent, undoName);
                if (!RoadSectionEditor.TryRebuildWithUndo(out string error, approach))
                    throw new InvalidOperationException(error);
                if (!RoadConnectionCreationUtility.TryCreate(approach, RoadConnectorEnd.End, type, out GameObject created,
                        out error, RoadBridgeStyle.Slab, RoadTunnelStyle.Box, RoadConnectionVerticalPreset.Level,
                        false, RoadEndCapKind.CurbBar, settings))
                    throw new InvalidOperationException(error);
                junction = created.GetComponent<RoadJunction>();
                EditorSceneManager.MarkSceneDirty(scene);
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

        private static RoadSection CreateStraight(Scene scene, string name, Vector3 start, float yawDegrees, float length,
            RoadTypePreset preset, Material[] materials, RoadSurfaceProfile surface, Transform parent, string undoName)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            RoadHierarchyUtility.Place(go, parent);
            go.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, yawDegrees, 0f));
            RoadSection section = go.AddComponent<RoadSection>();
            RoadPackageStarter.ApplyMaterials(section, materials, surface);
            (preset != null ? preset : RoadTypePresetLibrary.GetBuiltIn(RoadTypePresetLibrary.DefaultId)).ApplyTo(section);
            section.shape = RoadSectionShape.Straight;
            section.length = Mathf.Max(1f, length);
            section.crosswalks = new List<CrosswalkFeature>();
            section.speedLimits = new List<SpeedLimitFeature>();
            if (preset == null || preset.generateColliders)
                go.AddComponent<RoadColliderSettings>();
            RoadSurfaceInspector.ApplyNewPieceDefaults(section);
            Undo.RegisterCreatedObjectUndo(go, undoName);
            return section;
        }

        private static bool TryValidateScene(Scene scene, out string message)
        {
            message = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid() || !scene.isLoaded ||
                EditorSceneManager.IsPreviewScene(scene) || PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                message = "Open a normal scene in Edit mode (not a Prefab stage) to create roads.";
                return false;
            }
            if (Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include).Count(network => network.gameObject.scene == scene) > 1)
            {
                message = "The scene has several road networks; keep one network per scene.";
                return false;
            }
            return true;
        }
    }
}
