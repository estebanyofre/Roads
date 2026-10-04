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
            if (GUILayout.Button("Rebuild road network"))
                RebuildWithUndo((RoadNetwork)target);
        }

        /// <summary>Rebuilds a complete scene network as one undoable editor operation.</summary>
        public static void RebuildWithUndo(RoadNetwork network)
        {
            if (network == null)
                return;

            RoadSection[] sections = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == network.gameObject.scene)
                .ToArray();
            RoadJunction[] junctions = Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(junction => junction != null && junction.gameObject.scene == network.gameObject.scene)
                .ToArray();
            RoadStructureSpan[] structures = Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Where(span => span != null && span.gameObject.scene == network.gameObject.scene &&
                    sections.Contains(span.EffectiveSection)).ToArray();

            if (!network.TryValidateTopology(out string topologyError))
            {
                Debug.LogWarning("Trama Roads did not start the network rebuild because topology validation failed: " +
                                 topologyError, network);
                return;
            }

            foreach (RoadSection section in sections)
            {
                if (section.TryValidateForRebuild(out string error, out _))
                    continue;
                Debug.LogWarning("Trama Roads did not start the network rebuild because " + section.name +
                                 " is invalid: " + error, section);
                return;
            }
            foreach (RoadJunction junction in junctions)
            {
                if (junction.TryBuildGeometry(out _, out string error))
                    continue;
                Debug.LogWarning("Trama Roads did not start the network rebuild because junction " +
                                 junction.name + " is invalid: " + error, junction);
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Rebuild road network");
            try
            {
                Object[] modifiedObjects = sections.Cast<Object>()
                    .Concat(junctions.Cast<Object>())
                    .Append(network)
                    .ToArray();
                Undo.RegisterCompleteObjectUndo(modifiedObjects, "Rebuild road network");
                if (!RoadSectionEditor.TryRebuildWithUndo(out string roadError, sections))
                    throw new System.InvalidOperationException(roadError);

                var staged = new List<StagedJunction>(junctions.Length);
                foreach (RoadJunction junction in junctions)
                {
                    if (!junction.TryBuildGeometry(out RoadJunctionGeometryData data, out string reason))
                    {
                        throw new System.InvalidOperationException("Junction " + junction.name + ": " + reason);
                    }
                    if (!junction.TryCreateStagedHierarchy(data, out GameObject root, out Mesh[] meshes, out reason))
                    {
                        throw new System.InvalidOperationException("Junction staging " + junction.name + ": " + reason);
                    }
                    Undo.RegisterCreatedObjectUndo(root, "Rebuild road network");
                    foreach (Mesh mesh in meshes)
                        if (mesh != null) Undo.RegisterCreatedObjectUndo(mesh, "Rebuild road network");
                    staged.Add(new StagedJunction(junction, root, meshes));
                }

                foreach (StagedJunction replacement in staged)
                    CommitJunction(replacement);

                // Structures depend on the finalized section path; terrain changes share the undo group.
                foreach (RoadStructureSpan span in structures)
                {
                    if (!RoadStructureBuildUtility.TryBuild(span, out string reason))
                        throw new System.InvalidOperationException("Structure " + span.name + ": " + reason);
                }

                network.SynchronizeFromLegacyConnections();
                EditorUtility.SetDirty(network);
                PrefabUtility.RecordPrefabInstancePropertyModifications(network);
                EditorSceneManager.MarkSceneDirty(network.gameObject.scene);
                SceneView.RepaintAll();
            }
            catch (System.Exception exception)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                Debug.LogWarning("Trama Roads restored the previous network after rebuild failed: " + exception.Message, network);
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
