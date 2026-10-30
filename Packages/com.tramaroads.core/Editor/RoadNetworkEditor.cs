using System.Collections.Generic;
using System.Linq;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TramaRoads.Editor
{
    [InitializeOnLoad]
    [CustomEditor(typeof(RoadNetwork))]
    public sealed class RoadNetworkEditor : UnityEditor.Editor
    {
        static RoadNetworkEditor()
        {
            RoadNetwork.EditorRebuildHandler = RebuildWithUndo;
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            if (GUILayout.Button(RoadText.T("network.rebuild")))
                RebuildWithUndo((RoadNetwork)target);
            if (GUILayout.Button(RoadText.T("network.validate")))
            {
                var network = (RoadNetwork)target;
                var issues = RoadBuilderActions.ValidateScene(network.gameObject.scene);
                if (issues.Count == 0)
                    RoadEditorFeedback.Info(RoadText.T("builder.noIssues"), network);
                foreach (RoadNetworkIssue issue in issues)
                    Debug.LogWarning("Trama Roads: " + (issue.Context != null ? issue.Context.name + ": " : string.Empty) + issue.Message, issue.Context);
                if (issues.Count > 0)
                    RoadEditorFeedback.Warning(issues.Count + " " + RoadText.T("builder.issues").ToLowerInvariant() + ": " + issues[0].Message, network);
            }
            if (GUILayout.Button(RoadText.T("builder.title")))
                RoadBuilderWindow.Open();
        }

        /// <summary>Rebuilds a complete scene network as one undoable editor operation.</summary>
        public static void RebuildWithUndo(RoadNetwork network)
        {
            if (TryRebuildWithUndo(network, true, out string reason) || network == null)
                return;
            Debug.LogWarning(FormatFailureWarning(reason), network);
        }

        private static string FormatFailureWarning(string reason)
        {
            const string topologyPrefix = "Topology validation failed: ";
            if (reason != null && reason.StartsWith(topologyPrefix, System.StringComparison.Ordinal))
                return "Trama Roads did not start the network rebuild because topology validation failed: " +
                       reason.Substring(topologyPrefix.Length);

            if (reason != null && reason.StartsWith("Junction ", System.StringComparison.Ordinal) &&
                reason.Contains(" is invalid: "))
                return "Trama Roads did not start the network rebuild because junction " +
                       reason.Substring("Junction ".Length);

            if (reason != null && reason.Contains(" is invalid: ") &&
                !reason.StartsWith("An active road end cap", System.StringComparison.Ordinal))
                return "Trama Roads did not start the network rebuild because " + reason;

            return "Trama Roads restored the previous network after rebuild failed: " + reason;
        }

        /// <summary>Automatic previews disallow any Terrain mutation, including restoration.</summary>
        public static bool TryRebuildWithUndo(RoadNetwork network, bool allowTerrainChanges, out string reason)
        {
            reason = null;
            if (network == null)
            {
                reason = "Select a road network.";
                return false;
            }

            RoadSection[] sections = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == network.gameObject.scene)
                .ToArray();
            RoadJunction[] junctions = Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(junction => junction != null && junction.gameObject.scene == network.gameObject.scene)
                .ToArray();
            RoadStructureSpan[] structures = Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Where(span => span != null && span.gameObject.scene == network.gameObject.scene &&
                    sections.Contains(span.EffectiveSection)).ToArray();
            RoadNetworkPiece[] pieces = Object.FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include)
                .Where(piece=>piece.gameObject.scene==network.gameObject.scene).ToArray();

            if (!allowTerrainChanges && structures.Any(RoadAutoRefresh.RequiresExplicitTerrainBuild))
            {
                reason = "La red tiene excavación activa o un respaldo de Terrain. Use Build/Update explícitamente.";
                return false;
            }

            if (!network.TryValidateTopology(out string topologyError))
            {
                reason = "Topology validation failed: " + topologyError;
                return false;
            }

            foreach (RoadSection section in sections)
            {
                if (section.TryValidateForRebuild(out string error, out _))
                    continue;
                reason = section.name + " is invalid: " + error;
                return false;
            }
            foreach (RoadJunction junction in junctions)
            {
                if (junction.TryBuildGeometry(out _, out string error))
                    continue;
                reason = junction.name + " is invalid: " + error;
                return false;
            }
            if (!RoadSectionEditor.TryValidateActiveEndCaps(sections, out string endCapError))
            {
                reason = "An active road end cap is invalid: " + endCapError;
                return false;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Rebuild road network");
            try
            {
                Object[] modifiedObjects = sections.Cast<Object>()
                    .Concat(junctions.Cast<Object>())
                    .Concat(pieces.Cast<Object>())
                    .Append(network)
                    .ToArray();
                Undo.RegisterCompleteObjectUndo(modifiedObjects, "Rebuild road network");
                if (!RoadSectionEditor.TryRebuildWithUndo(out string roadError, false, sections))
                    throw new System.InvalidOperationException(roadError);

                var staged = new List<StagedJunction>(junctions.Length);
                foreach (RoadJunction junction in junctions)
                {
                    if (!junction.TryBuildGeometry(out RoadJunctionGeometryData data, out string junctionReason))
                    {
                        throw new System.InvalidOperationException("Junction " + junction.name + ": " + junctionReason);
                    }
                    if (!junction.TryCreateStagedHierarchy(data, out GameObject root, out Mesh[] meshes, out junctionReason))
                    {
                        throw new System.InvalidOperationException("Junction staging " + junction.name + ": " + junctionReason);
                    }
                    Undo.RegisterCreatedObjectUndo(root, "Rebuild road network");
                    foreach (Mesh mesh in meshes)
                        if (mesh != null) Undo.RegisterCreatedObjectUndo(mesh, "Rebuild road network");
                    staged.Add(new StagedJunction(junction, root, meshes));
                }

                foreach (StagedJunction replacement in staged)
                    CommitJunction(replacement);

                foreach(var piece in pieces)
                {
                    if(!piece.TryCreateStagedHierarchy(out GameObject pieceRoot,out Mesh[] pieceMeshes,out string pieceReason))
                        throw new System.InvalidOperationException(piece.name+": "+pieceReason);
                    RoadAdvancedEditingUtility.CommitPiece(piece,pieceRoot,pieceMeshes);
                }

                // Structures depend on the finalized section path; terrain changes share the undo group.
                foreach (RoadStructureSpan span in structures)
                {
                    if (!RoadStructureBuildUtility.TryBuild(span, out string structureReason))
                        throw new System.InvalidOperationException("Structure " + span.name + ": " + structureReason);
                }

                network.SynchronizeFromLegacyConnections();
                if(!network.TryRebuildLaneGraph(out string laneError))throw new System.InvalidOperationException(laneError);
                if (!RoadSectionEditor.TryRebuildActiveEndCapsWithUndo(out string endCapBuildError, sections))
                    throw new System.InvalidOperationException("End cap rebuild failed: " + endCapBuildError);
                EditorUtility.SetDirty(network);
                PrefabUtility.RecordPrefabInstancePropertyModifications(network);
                EditorSceneManager.MarkSceneDirty(network.gameObject.scene);
                SceneView.RepaintAll();
                return true;
            }
            catch (System.Exception exception)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                reason = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        private static void CommitJunction(StagedJunction replacement)
        {
            RoadJunction junction = replacement.Junction;
            Undo.RegisterCompleteObjectUndo(junction, "Rebuild road network");
            Mesh[] oldMeshes = junction.GetGeneratedMeshesSnapshot();
            Transform oldRoot = junction.transform.Find("__TramaJunctionGenerated");
            junction.ClearGeneratedMeshOwnershipForEditorTransaction();
            if (oldRoot != null)
                Undo.DestroyObjectImmediate(oldRoot.gameObject);
            foreach (Mesh mesh in oldMeshes)
            {
                if (mesh != null)
                    Undo.DestroyObjectImmediate(mesh);
            }

            junction.CommitStagedHierarchy(replacement.Root, replacement.Meshes);
            PrefabUtility.RecordPrefabInstancePropertyModifications(junction);
            EditorUtility.SetDirty(junction);
        }

        private readonly struct StagedJunction
        {
            public readonly RoadJunction Junction;
            public readonly GameObject Root;
            public readonly Mesh[] Meshes;

            public StagedJunction(RoadJunction junction, GameObject root, Mesh[] meshes)
            {
                Junction = junction;
                Root = root;
                Meshes = meshes;
            }
        }
    }
}
