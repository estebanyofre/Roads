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
    /// Keeps every road piece under one parent. A piece grown from an existing road goes to that
    /// road's parent; a piece without a source goes to the folder of its kind under the scene's
    /// single road network ("Trama Roads Network/Roads", "/Junctions", ...).
    /// </summary>
    public static class RoadHierarchyUtility
    {
        public const string NetworkName = "Trama Roads Network";
        private const float ScaleTolerance = 0.001f;

        public static RoadNetwork[] SceneNetworks(Scene scene) =>
            Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network != null && network.gameObject.scene == scene).ToArray();

        /// <summary>The scene's only network, or a new one registered with Undo right away.</summary>
        public static RoadNetwork FindOrCreateNetwork(Scene scene, string undoName)
        {
            RoadNetwork[] networks = SceneNetworks(scene);
            if (networks.Length > 1)
                throw new InvalidOperationException("The scene has several road networks; keep one network per scene.");
            if (networks.Length == 1)
                return networks[0];
            var host = new GameObject(NetworkName);
            SceneManager.MoveGameObjectToScene(host, scene);
            RoadNetwork network = host.AddComponent<RoadNetwork>();
            Undo.RegisterCreatedObjectUndo(host, undoName);
            return network;
        }

        /// <summary>
        /// Folder of <paramref name="kind"/> under the network, created when missing. Returns null
        /// (scene root) when the network does not have unit world scale, which road pieces require.
        /// </summary>
        public static Transform GetGroup(Scene scene, RoadHierarchyKind kind, string undoName)
        {
            RoadNetwork network = FindOrCreateNetwork(scene, undoName);
            if (!HasUnitScale(network.transform))
            {
                RoadEditorFeedback.Warning(RoadText.T("hierarchy.scaleWarning"), network);
                return null;
            }
            foreach (Transform child in network.transform)
                if (child.TryGetComponent(out RoadHierarchyGroup existing) && existing.kind == kind)
                    return child;
            var folder = new GameObject(GroupName(kind));
            folder.transform.SetParent(network.transform, false);
            folder.AddComponent<RoadHierarchyGroup>().kind = kind;
            Undo.RegisterCreatedObjectUndo(folder, undoName);
            return folder.transform;
        }

        /// <summary>
        /// Parent for a new piece. With a <paramref name="source"/> (the road it grows from) this is
        /// the source's parent. A source at the scene root is first moved into the folder of its own
        /// kind when <paramref name="adoptRootSource"/> is set, so both end up together.
        /// Without <paramref name="allowCreateNetwork"/> (end caps add no topology) a root source in a
        /// scene without a network keeps the piece at the root. Call before registering the piece with Undo.
        /// </summary>
        public static Transform ResolveParent(Scene scene, RoadHierarchyKind kind, Component source, string undoName,
            bool adoptRootSource = true, bool allowCreateNetwork = true)
        {
            if (!allowCreateNetwork && (source == null || source.transform.parent == null) && SceneNetworks(scene).Length != 1)
                return null;
            if (source == null)
                return GetGroup(scene, kind, undoName);
            Transform parent = source.transform.parent;
            if (parent != null)
                return UnitScaleAncestor(parent);
            bool canAdopt = adoptRootSource && source.GetComponent<RoadNetwork>() == null &&
                            !PrefabUtility.IsPartOfPrefabAsset(source.gameObject);
            // Highway pieces gather their carriageway in the Highways folder; others use the source's kind.
            RoadHierarchyKind adoptKind = kind == RoadHierarchyKind.Highways ? kind : KindOf(source);
            Transform group = GetGroup(scene, canAdopt ? adoptKind : kind, undoName);
            if (group != null && canAdopt)
                Undo.SetTransformParent(source.transform, group, true, undoName);
            return group;
        }

        /// <summary>Parents a freshly created object (not yet registered with Undo), keeping its world pose.</summary>
        public static void Place(GameObject created, Transform parent)
        {
            if (created != null && parent != null && created.transform.parent != parent)
                created.transform.SetParent(parent, true);
        }

        /// <summary>
        /// Moves road objects sitting at the scene root into the network folders as one Undo step.
        /// Objects the user already placed under another parent are left alone.
        /// </summary>
        public static int OrganizeScene(Scene scene, out string message)
        {
            message = null;
            const string undoName = "Organize road hierarchy";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            try
            {
                var highway = new HashSet<RoadSection>();
                var roundabout = new HashSet<RoadSection>();
                foreach (RoadRamp ramp in Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include))
                {
                    if (ramp.source != null) highway.Add(ramp.source);
                    if (ramp.branchSection != null) highway.Add(ramp.branchSection);
                }
                foreach (RoadRoundabout circle in Object.FindObjectsByType<RoadRoundabout>(FindObjectsInactive.Include))
                    foreach (RoadSection approach in RoadRoundaboutCreationUtility.GetApproaches(circle))
                        roundabout.Add(approach);

                int moved = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.GetComponent<RoadNetwork>() != null || !IsRoadObject(root))
                        continue;
                    RoadSection section = root.GetComponent<RoadSection>();
                    RoadHierarchyKind kind = section != null && highway.Contains(section) ? RoadHierarchyKind.Highways
                        : section != null && roundabout.Contains(section) ? RoadHierarchyKind.Roundabouts
                        : KindOf(root);
                    Transform folder = GetGroup(scene, kind, undoName);
                    if (folder == null)
                        break;
                    Undo.SetTransformParent(root.transform, folder, true, undoName);
                    moved++;
                }
                if (moved > 0)
                    EditorSceneManager.MarkSceneDirty(scene);
                message = RoadText.T("hierarchy.organized", moved);
                return moved;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                message = exception.Message;
                return -1;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        public static RoadHierarchyKind KindOf(Component component) => component != null ? KindOf(component.gameObject) : RoadHierarchyKind.Roads;

        public static RoadHierarchyKind KindOf(GameObject target)
        {
            if (target == null || target.GetComponent<RoadSection>() != null) return RoadHierarchyKind.Roads;
            if (target.GetComponent<RoadJunction>() != null) return RoadHierarchyKind.Junctions;
            if (target.GetComponent<RoadRamp>() != null) return RoadHierarchyKind.Highways;
            if (target.GetComponent<RoadRoundabout>() != null) return RoadHierarchyKind.Roundabouts;
            if (target.GetComponent<RoadEndCap>() != null) return RoadHierarchyKind.EndCaps;
            return RoadHierarchyKind.Roads;
        }

        public static string GroupName(RoadHierarchyKind kind) => RoadText.T("hierarchy." + kind);

        private static bool IsRoadObject(GameObject target) =>
            target.GetComponent<RoadSection>() != null || target.GetComponent<RoadJunction>() != null ||
            target.GetComponent<RoadNetworkPiece>() != null || target.GetComponent<RoadEndCap>() != null;

        private static Transform UnitScaleAncestor(Transform parent)
        {
            Transform candidate = parent;
            while (candidate != null && !HasUnitScale(candidate))
                candidate = candidate.parent;
            if (candidate != parent)
                RoadEditorFeedback.Warning(RoadText.T("hierarchy.scaleWarning"), parent);
            return candidate;
        }

        private static bool HasUnitScale(Transform target)
        {
            Vector3 scale = target.lossyScale;
            return Mathf.Abs(scale.x - 1f) <= ScaleTolerance && Mathf.Abs(scale.y - 1f) <= ScaleTolerance &&
                   Mathf.Abs(scale.z - 1f) <= ScaleTolerance;
        }
    }
}
