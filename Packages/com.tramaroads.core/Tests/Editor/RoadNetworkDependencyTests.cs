using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadNetworkDependencyTests
    {
        private GameObject networkObject, roadObject;
        private RoadNetwork network;
        private RoadSection road;
        private RoadStructureSpan span;
        private RoadBridgeKit kit;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            networkObject = new GameObject("Network dependency fixture");
            network = networkObject.AddComponent<RoadNetwork>();
            roadObject = new GameObject("Road with bridge dependency");
            road = roadObject.AddComponent<RoadSection>();
            road.transform.position = Vector3.up * 8;
            road.leftSidewalkWidth = road.rightSidewalkWidth = 0;
            road.centerLine = CenterLineStyle.None;
            road.laneDividerLines = false;
            road.Rebuild();
            kit = ScriptableObject.CreateInstance<RoadBridgeKit>().ApplyPreset(RoadBridgeStyle.Slab);
            span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Bridge;
            span.StartStation = 5;
            span.EndStation = 20;
            span.BridgeKit = kit;
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string error), Is.True, error);
            network.SynchronizeFromLegacyConnections();
            Undo.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (roadObject != null) Object.DestroyImmediate(roadObject);
            if (networkObject != null) Object.DestroyImmediate(networkObject);
            if (kit != null) Object.DestroyImmediate(kit);
        }

        [Test]
        public void EditorRebuildUpdatesStructureDependencyAndUndoRestoresBoth()
        {
            float originalDeckY = StructureDeckY();
            road.verticalProfile.keys = new System.Collections.Generic.List<RoadVerticalKey>
            {
                new RoadVerticalKey { station = 0, elevation = 2, tangentMode = RoadVerticalTangentMode.Manual },
                new RoadVerticalKey { station = road.PathLength, elevation = 2, tangentMode = RoadVerticalTangentMode.Manual }
            };

            RoadNetworkEditor.RebuildWithUndo(network);

            Assert.That(StructureDeckY(), Is.EqualTo(originalDeckY + 2).Within(0.01f));
            Assert.That(network.Structures, Does.Contain(span));
            Undo.PerformUndo();
            Assert.That(span.GeneratedRoot, Is.Not.Null,
                "Undo must restore the structure root reference together with its hierarchy.");
            Assert.That(StructureDeckY(), Is.EqualTo(originalDeckY).Within(0.01f));
            Assert.That(road.verticalProfile.keys[0].elevation, Is.EqualTo(2).Within(0.001f),
                "The rebuild transaction must preserve the user's edited profile.");
            Undo.PerformRedo();
            Assert.That(span.GeneratedRoot, Is.Not.Null,
                "Redo must restore the rebuilt root reference after recreating its hierarchy.");
            Assert.That(StructureDeckY(), Is.EqualTo(originalDeckY + 2).Within(0.01f));
        }

        [Test]
        public void AFailedStructureRestoresRoadGeometryFromTheSameNetworkTransaction()
        {
            float originalRoadLength = Asphalt().bounds.size.z;
            float originalDeckY = StructureDeckY();
            road.length = 42;
            span.BridgeKit = null;
            LogAssert.Expect(LogType.Warning, new Regex(
                "Trama Roads restored the previous network after rebuild failed: Structure .+: Assign a RoadBridgeKit"));

            RoadNetworkEditor.RebuildWithUndo(network);

            Assert.That(Asphalt().bounds.size.z, Is.EqualTo(originalRoadLength).Within(0.001f));
            Assert.That(StructureDeckY(), Is.EqualTo(originalDeckY).Within(0.01f));
            Assert.That(road.length, Is.EqualTo(42), "Keep the invalid edit available for correction.");
            Assert.That(span.BridgeKit, Is.Null);
        }

        private Mesh Asphalt() => road.GetComponentsInChildren<MeshFilter>(true)
            .Single(filter => filter.name == "Asphalt").sharedMesh;

        private float StructureDeckY() => span.GeneratedRoot.GetComponentsInChildren<MeshRenderer>(true)
            .First(renderer => renderer.name.Contains("Deck") || renderer.name.Contains("deck")).bounds.center.y;
    }
}
