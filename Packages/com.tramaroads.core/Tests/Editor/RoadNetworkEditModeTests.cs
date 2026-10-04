using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using TramaRoads;
using TramaRoads.Editor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadNetworkEditModeTests
    {
        private GameObject networkObject;
        private GameObject previousObject;
        private GameObject nextObject;
        private RoadNetwork network;
        private RoadSection previous;
        private RoadSection next;

        [SetUp]
        public void SetUp()
        {
            networkObject = new GameObject("Road network graph test");
            network = networkObject.AddComponent<RoadNetwork>();
            previousObject = new GameObject("Legacy upstream road");
            nextObject = new GameObject("Legacy downstream road");
            previous = previousObject.AddComponent<RoadSection>();
            next = nextObject.AddComponent<RoadSection>();
            previous.leftSidewalkWidth = 0f;
            previous.rightSidewalkWidth = 0f;
            next.leftSidewalkWidth = 0f;
            next.rightSidewalkWidth = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (networkObject != null) Object.DestroyImmediate(networkObject);
            if (previousObject != null) Object.DestroyImmediate(previousObject);
            if (nextObject != null) Object.DestroyImmediate(nextObject);
        }

        [Test]
        public void SynchronizeFromLegacyConnections_IsIdempotentAndKeepsStableSectionPorts()
        {
            Assert.That(next.TryConnectStartTo(previous, out string reason), Is.True, reason);
            var serializedNetwork = new SerializedObject(network);
            serializedNetwork.FindProperty("schemaVersion").intValue = 0;
            serializedNetwork.FindProperty("nodes").ClearArray();
            serializedNetwork.FindProperty("connections").ClearArray();
            serializedNetwork.ApplyModifiedPropertiesWithoutUndo();
            string previousId = previous.StableId;
            string previousEndPortId = previous.EndConnector.Id;
            string nextStartPortId = next.StartConnector.Id;

            network.SynchronizeFromLegacyConnections();
            RoadNetwork.Connection firstConnection = network.Connections.Single();
            RoadNode previousNode = network.Nodes.Single(node => node.Section == previous);
            RoadNode nextNode = network.Nodes.Single(node => node.Section == next);
            RoadNodePort previousEndPort = previousNode.Ports.Single(port => port.Id == previousEndPortId);
            RoadNodePort nextStartPort = nextNode.Ports.Single(port => port.Id == nextStartPortId);

            network.SynchronizeFromLegacyConnections();

            Assert.That(network.Nodes.Count, Is.EqualTo(2));
            Assert.That(network.Connections.Count, Is.EqualTo(1));
            Assert.That(network.SchemaVersion, Is.EqualTo(RoadNetwork.CurrentSchemaVersion));
            Assert.That(network.Connections.Single(), Is.SameAs(firstConnection));
            Assert.That(previous.StableId, Is.EqualTo(previousId));
            Assert.That(previousNode.Id, Is.EqualTo(previousId));
            Assert.That(previousNode.EndPortId, Is.EqualTo(previousEndPortId));
            Assert.That(nextNode.StartPortId, Is.EqualTo(nextStartPortId));
            Assert.That(firstConnection.FromNodeId, Is.EqualTo(previous.StableId));
            Assert.That(firstConnection.FromPortId, Is.EqualTo(previousEndPortId));
            Assert.That(firstConnection.ToNodeId, Is.EqualTo(next.StableId));
            Assert.That(firstConnection.ToPortId, Is.EqualTo(nextStartPortId));
            Assert.That(previousEndPort.ConnectedPortId, Is.EqualTo(nextStartPortId));
            Assert.That(nextStartPort.ConnectedPortId, Is.EqualTo(previousEndPortId));
            Assert.That(previousEndPort.Connector.Value.ConnectedPortId, Is.EqualTo(nextStartPortId));
            Assert.That(nextStartPort.Connector.Value.ConnectedPortId, Is.EqualTo(previousEndPortId));

            string persistedGraph = EditorJsonUtility.ToJson(network);
            EditorJsonUtility.FromJsonOverwrite(persistedGraph, network);
            Assert.That(network.SchemaVersion, Is.EqualTo(RoadNetwork.CurrentSchemaVersion));
            Assert.That(network.FindNode(previousId).EndPortId, Is.EqualTo(previousEndPortId));
            Assert.That(network.FindConnection(firstConnection.Id).ToPortId, Is.EqualTo(nextStartPortId));
            Assert.That(network.FindPort(previousEndPortId).ConnectedPortId, Is.EqualTo(nextStartPortId));
        }

        [Test]
        public void MigrateLegacyConnectionsIfNeeded_IsAutomaticIdempotentAndDoesNotRebuildGeometry()
        {
            Assert.That(next.TryConnectStartTo(previous, out string reason), Is.True, reason);
            GameObject legacyGeneratedRoot = new GameObject("__TramaGenerated");
            legacyGeneratedRoot.transform.SetParent(previous.transform, false);
            legacyGeneratedRoot.transform.localPosition = new Vector3(0f, 2f, 3f);
            string previousId = previous.StableId;
            string nextId = next.StableId;

            var serializedNetwork = new SerializedObject(network);
            serializedNetwork.FindProperty("schemaVersion").intValue = 0;
            serializedNetwork.FindProperty("nodes").ClearArray();
            serializedNetwork.FindProperty("connections").ClearArray();
            serializedNetwork.FindProperty("structures").ClearArray();
            serializedNetwork.ApplyModifiedPropertiesWithoutUndo();
            network.enabled = false;
            network.enabled = true;

            Assert.That(network.SchemaVersion, Is.EqualTo(RoadNetwork.CurrentSchemaVersion));
            Assert.That(network.Nodes.Count, Is.EqualTo(2));
            Assert.That(network.Connections.Count, Is.EqualTo(1));
            Assert.That(network.FindNode(previousId), Is.Not.Null);
            Assert.That(network.FindNode(nextId), Is.Not.Null);
            Assert.That(previous.transform.Find("__TramaGenerated"), Is.SameAs(legacyGeneratedRoot.transform));
            Assert.That(legacyGeneratedRoot.transform.localPosition, Is.EqualTo(new Vector3(0f, 2f, 3f)));
            Assert.That(network.MigrateLegacyConnectionsIfNeeded(), Is.False,
                "A second load or explicit migration pass must be a no-op after schema upgrade.");
        }

        [Test]
        public void SynchronizeFromLegacyConnections_ImportsOwnedStructureSpansWithStableIds()
        {
            RoadStructureSpan span = previousObject.AddComponent<RoadStructureSpan>();
            network.SynchronizeFromLegacyConnections();
            string structureId = span.StableId;

            Assert.That(network.Structures.Count, Is.EqualTo(1));
            Assert.That(network.Structures[0], Is.SameAs(span));

            network.SynchronizeFromLegacyConnections();

            Assert.That(network.Structures.Count, Is.EqualTo(1));
            Assert.That(network.Structures[0], Is.SameAs(span));
            Assert.That(span.StableId, Is.EqualTo(structureId));
        }

        [UnityTest]
        public IEnumerator OpeningSavedLegacyScene_AddsNetworkOnceWithoutChangingTerrainOrGeneratedChildren()
        {
            string testId = System.Guid.NewGuid().ToString("N");
            string scenePath = "Assets/__TramaRoadNetworkMigrationTest_" + testId + ".unity";
            string terrainPath = "Assets/__TramaRoadNetworkMigrationTerrain_" + testId + ".asset";
            SceneSetup[] previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
            Scene buildScene = default;
            Scene reopened = default;
            TerrainData terrainData = null;
            try
            {
                buildScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Assert.That(buildScene.IsValid() && buildScene.isLoaded, Is.True);
                var upstreamObject = new GameObject("Legacy scene upstream road");
                var downstreamObject = new GameObject("Legacy scene downstream road");
                RoadSection upstream = upstreamObject.AddComponent<RoadSection>();
                RoadSection downstream = downstreamObject.AddComponent<RoadSection>();
                upstream.leftSidewalkWidth = upstream.rightSidewalkWidth = 0f;
                downstream.leftSidewalkWidth = downstream.rightSidewalkWidth = 0f;
                Assert.That(downstream.TryConnectStartTo(upstream, out string connectionReason), Is.True,
                    connectionReason);
                string upstreamId = upstream.StableId;
                string downstreamId = downstream.StableId;
                var existingGenerated = new GameObject("__TramaGenerated");
                existingGenerated.transform.SetParent(upstream.transform, false);
                existingGenerated.transform.localPosition = new Vector3(0f, 1.5f, 4f);

                terrainData = new TerrainData
                {
                    heightmapResolution = 33,
                    size = new Vector3(20f, 10f, 20f)
                };
                AssetDatabase.CreateAsset(terrainData, terrainPath);
                var heights = new float[33, 33];
                heights[7, 9] = 0.37f;
                terrainData.SetHeights(0, 0, heights);
                EditorUtility.SetDirty(terrainData);
                AssetDatabase.SaveAssets();
                GameObject terrainObject = Terrain.CreateTerrainGameObject(terrainData);
                SceneManager.MoveGameObjectToScene(terrainObject, buildScene);
                Assert.That(EditorSceneManager.SaveScene(buildScene, scenePath), Is.True);

                reopened = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                yield return null;
                yield return null;
                RoadNetwork migrated = FindInScene<RoadNetwork>(reopened).SingleOrDefault();
                Assert.That(migrated, Is.Not.Null,
                    "Opening a saved scene with legacy road sections and no network should create the graph host.");
                Assert.That(migrated.SchemaVersion, Is.EqualTo(RoadNetwork.CurrentSchemaVersion));
                Assert.That(migrated.Nodes.Count, Is.EqualTo(2));
                Assert.That(migrated.Connections.Count, Is.EqualTo(1));
                Assert.That(migrated.FindNode(upstreamId), Is.Not.Null);
                Assert.That(migrated.FindNode(downstreamId), Is.Not.Null);
                RoadSection loadedUpstream = FindInScene<RoadSection>(reopened)
                    .Single(section => section.StableId == upstreamId);
                Assert.That(loadedUpstream.transform.Find("__TramaGenerated").localPosition,
                    Is.EqualTo(new Vector3(0f, 1.5f, 4f)));
                Terrain loadedTerrain = FindInScene<Terrain>(reopened).Single();
                Assert.That(loadedTerrain.terrainData.GetHeights(9, 7, 1, 1)[0, 0], Is.EqualTo(0.37f).Within(0.001f));

                string connectionId = migrated.Connections.Single().Id;
                Assert.That(EditorSceneManager.SaveScene(reopened), Is.True,
                    "The migrated graph should persist with the scene when the user saves it.");
                reopened = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                yield return null;
                yield return null;
                RoadNetwork reopenedNetwork = FindInScene<RoadNetwork>(reopened).Single();
                Assert.That(reopenedNetwork.Nodes.Count, Is.EqualTo(2));
                Assert.That(reopenedNetwork.Connections.Single().Id, Is.EqualTo(connectionId));
                Assert.That(reopenedNetwork.FindNode(upstreamId), Is.Not.Null);
                Assert.That(FindInScene<Terrain>(reopened).Single().terrainData
                    .GetHeights(9, 7, 1, 1)[0, 0], Is.EqualTo(0.37f).Within(0.001f));
            }
            finally
            {
                if (previousSceneSetup != null && previousSceneSetup.Length > 0)
                    EditorSceneManager.RestoreSceneManagerSetup(previousSceneSetup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(scenePath);
                AssetDatabase.DeleteAsset(terrainPath);
                if (terrainData != null && !AssetDatabase.Contains(terrainData))
                    Object.DestroyImmediate(terrainData);
            }
        }

        [Test]
        public void EditorRebuildWithUndo_UndoAndRedoPreserveTheNetworkGraph()
        {
            Undo.ClearAll();
            Assert.That(next.TryConnectStartTo(previous, out string reason), Is.True, reason);
            previous.Rebuild();
            network.SynchronizeFromLegacyConnections();
            string previousId = previous.StableId;
            string endPortId = previous.EndConnector.Id;
            string nextStartPortId = next.StartConnector.Id;

            previous.length = 42f;
            RoadNetworkEditor.RebuildWithUndo(network);

            Assert.That(previous.length, Is.EqualTo(42f).Within(0.001f));
            Assert.That(FindAsphalt(previous).bounds.size.z, Is.EqualTo(42f).Within(0.002f));
            Assert.That(next.ConnectedFrom, Is.SameAs(previous));
            Assert.That(network.FindNode(previousId).EndPortId, Is.EqualTo(endPortId));
            Assert.That(network.FindPort(endPortId).ConnectedPortId, Is.EqualTo(nextStartPortId));

            Undo.PerformUndo();

            Assert.That(previous.length, Is.EqualTo(42f).Within(0.001f),
                "Undo of a network rebuild must preserve the edited section parameter.");
            Assert.That(FindAsphalt(previous).bounds.size.z, Is.EqualTo(30f).Within(0.002f));
            Assert.That(network.FindPort(endPortId).ConnectedPortId, Is.EqualTo(nextStartPortId));

            Undo.PerformRedo();

            Assert.That(FindAsphalt(previous).bounds.size.z, Is.EqualTo(42f).Within(0.002f));
            Assert.That(network.FindPort(endPortId).ConnectedPortId, Is.EqualTo(nextStartPortId));
            Undo.ClearAll();
        }

        private static Mesh FindAsphalt(RoadSection road)
        {
            return road.GetComponentsInChildren<MeshFilter>(true)
                .Single(filter => filter.name == "Asphalt")
                .sharedMesh;
        }

        private static T[] FindInScene<T>(Scene scene) where T : Component
        {
            return Object.FindObjectsByType<T>(FindObjectsInactive.Include)
                .Where(component => component != null && component.gameObject.scene == scene)
                .ToArray();
        }

        [Test]
        public void TryValidateTopology_RejectsMultipleConnectionsOnOneSectionPort()
        {
            GameObject branchObject = new GameObject("Second road using the same port");
            try
            {
                RoadSection branch = branchObject.AddComponent<RoadSection>();
                branch.leftSidewalkWidth = 0f;
                branch.rightSidewalkWidth = 0f;
                Assert.That(next.TryConnectStartTo(previous, out string firstReason), Is.True, firstReason);
                Assert.That(branch.TryConnectStartTo(previous, out string secondReason), Is.True, secondReason);

                Assert.That(network.TryValidateTopology(out string reason), Is.False);
                Assert.That(reason, Does.Contain(previous.EndConnector.Id));
                Assert.That(reason, Does.Contain("multiple connections"));
            }
            finally
            {
                Object.DestroyImmediate(branchObject);
            }
        }

        [Test]
        public void Rebuild_ReportsLegacyCycleBeforeChangingGeneratedHierarchy()
        {
            Assert.That(next.TryConnectStartTo(previous, out string reason), Is.True, reason);
            var serializedPrevious = new SerializedObject(previous);
            serializedPrevious.FindProperty("connectedFrom").objectReferenceValue = next;
            serializedPrevious.ApplyModifiedPropertiesWithoutUndo();
            GameObject generatedRoot = new GameObject("__TramaGenerated");
            generatedRoot.transform.SetParent(previous.transform, false);

            Assert.That(network.TryValidateTopology(out string topologyError), Is.False);
            Assert.That(topologyError, Does.Contain("cycle"));
            LogAssert.Expect(LogType.Warning, new Regex(
                "Trama Roads did not (?:rebuild this network|start the network rebuild) because topology validation failed: " +
                "Legacy ConnectedFrom links contain a cycle through road section .+\\."));

            network.Rebuild();

            Assert.That(previous.transform.Find("__TramaGenerated"), Is.SameAs(generatedRoot.transform));
        }

        [TestCase(RoadJunctionShape.Tee, 3)]
        [TestCase(RoadJunctionShape.Cross, 4)]
        public void SynchronizeFromLegacyConnections_ImportsStableThreeAndFourPortJunctions(
            RoadJunctionShape shape, int accessCount)
        {
            var roadObjects = new List<GameObject> { previousObject, nextObject };
            var sections = new List<RoadSection> { previous, next };
            while (sections.Count < accessCount)
            {
                var roadObject = new GameObject("Junction approach " + sections.Count);
                roadObjects.Add(roadObject);
                RoadSection road = roadObject.AddComponent<RoadSection>();
                road.leftSidewalkWidth = 0f;
                road.rightSidewalkWidth = 0f;
                sections.Add(road);
            }

            GameObject junctionObject = new GameObject("Multi-port junction graph test");
            try
            {
                RoadJunction junction = junctionObject.AddComponent<RoadJunction>();
                junction.shape = shape;
                RoadJunctionDirection[] teeDirections =
                {
                    RoadJunctionDirection.North,
                    RoadJunctionDirection.East,
                    RoadJunctionDirection.West
                };
                RoadJunctionDirection[] crossDirections =
                {
                    RoadJunctionDirection.North,
                    RoadJunctionDirection.East,
                    RoadJunctionDirection.South,
                    RoadJunctionDirection.West
                };
                RoadJunctionDirection[] directions = shape == RoadJunctionShape.Tee
                    ? teeDirections
                    : crossDirections;
                for (int i = 0; i < accessCount; i++)
                {
                    RoadConnectorEnd end = i == 0 ? RoadConnectorEnd.Start : RoadConnectorEnd.End;
                    junction.accesses.Add(new RoadJunctionAccess
                    {
                        section = sections[i],
                        end = end,
                        direction = directions[i]
                    });
                }

                Assert.That(next.TryConnectStartTo(previous, out string reason), Is.True, reason);
                network.SynchronizeFromLegacyConnections();
                RoadNode junctionNode = network.Nodes.Single(node => node.Junction == junction);
                string[] portIds = junctionNode.Ports.Select(port => port.Id).ToArray();
                RoadNetwork.Connection[] edges = network.Connections
                    .Where(connection => connection.ToNodeId == junction.StableId)
                    .ToArray();

                network.SynchronizeFromLegacyConnections();

                RoadNode refreshedNode = network.FindNode(junction.StableId);
                Assert.That(refreshedNode, Is.SameAs(junctionNode));
                Assert.That(refreshedNode.Kind, Is.EqualTo(RoadNodeKind.Junction));
                Assert.That(refreshedNode.Ports.Count, Is.EqualTo(accessCount));
                Assert.That(refreshedNode.Ports.Select(port => port.Id), Is.EquivalentTo(portIds));
                Assert.That(network.Connections.Count, Is.EqualTo(accessCount + 1));
                Assert.That(network.Connections.Count(connection => connection.ToNodeId == junction.StableId),
                    Is.EqualTo(accessCount));
                foreach (RoadNodePort junctionPort in refreshedNode.Ports)
                {
                    RoadJunctionAccess access = junctionPort.Access;
                    string attachedSectionPortId = access.section.GetConnector(access.end).Id;
                    Assert.That(junctionPort.ConnectedPortId, Is.EqualTo(attachedSectionPortId));
                    Assert.That(junctionPort.Connector.Value.ConnectedPortId, Is.EqualTo(attachedSectionPortId));
                    Assert.That(network.FindPort(attachedSectionPortId).ConnectedPortId, Is.EqualTo(junctionPort.Id));
                }
                foreach (RoadNetwork.Connection edge in edges)
                    Assert.That(network.FindConnection(edge.Id), Is.SameAs(edge));
            }
            finally
            {
                Object.DestroyImmediate(junctionObject);
                foreach (GameObject roadObject in roadObjects.Skip(2))
                {
                    if (roadObject != null)
                        Object.DestroyImmediate(roadObject);
                }
            }
        }
    }
}
