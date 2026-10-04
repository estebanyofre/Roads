using System.Linq;
using NUnit.Framework;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadSectionUndoEditModeTests
    {
        private GameObject[] roadObjects;
        private RoadSection[] roads;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            roadObjects = new GameObject[3];
            roads = new RoadSection[3];
            for (int i = 0; i < roads.Length; i++)
            {
                roadObjects[i] = new GameObject("Undo road " + i);
                roads[i] = roadObjects[i].AddComponent<RoadSection>();
                roads[i].length = 12f - i * 2f;
                roads[i].laneCount = 2;
                roads[i].laneWidth = 3f;
                roads[i].leftSidewalkWidth = 0f;
                roads[i].rightSidewalkWidth = 0f;
            }

            roads[0].transform.SetPositionAndRotation(new Vector3(4f, 0f, -7f), Quaternion.Euler(0f, 32f, 0f));
            Assert.That(roads[1].TryConnectStartTo(roads[0], out string middleReason), Is.True, middleReason);
            Assert.That(roads[2].TryConnectStartTo(roads[1], out string tailReason), Is.True, tailReason);
            roads[0].Rebuild();

            Undo.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (roadObjects == null)
                return;
            foreach (GameObject roadObject in roadObjects)
            {
                if (roadObject != null)
                    Object.DestroyImmediate(roadObject);
            }
        }

        [Test]
        public void RebuildWithUndo_UndoAndRedoRestoreParametersConnectionsTransformsAndGeneratedHierarchy()
        {
            Vector3[] originalPositions = roads.Select(road => road.transform.position).ToArray();
            roads[0].length = 24f;

            RoadSectionEditor.RebuildWithUndo(roads[0]);

            AssertLinksArePreserved();
            AssertChainIsAligned();
            Assert.That(Vector3.Distance(roads[1].transform.position, originalPositions[1]), Is.GreaterThan(1f));
            Assert.That(Vector3.Distance(roads[2].transform.position, originalPositions[2]), Is.GreaterThan(1f));
            AssertGeneratedLengths(24f, 10f, 8f);
            Vector3[] rebuiltPositions = roads.Select(road => road.transform.position).ToArray();

            Undo.PerformUndo();

            Assert.That(roads[0].length, Is.EqualTo(24f).Within(0.001f), "Rebuild must not roll back the already edited parameter.");
            AssertLinksArePreserved();
            for (int i = 0; i < roads.Length; i++)
                Assert.That(Vector3.Distance(roads[i].transform.position, originalPositions[i]), Is.LessThan(0.001f));
            AssertGeneratedLengths(12f, 10f, 8f);

            Undo.PerformRedo();

            Assert.That(roads[0].length, Is.EqualTo(24f).Within(0.001f));
            AssertLinksArePreserved();
            AssertChainIsAligned();
            for (int i = 0; i < roads.Length; i++)
                Assert.That(Vector3.Distance(roads[i].transform.position, rebuiltPositions[i]), Is.LessThan(0.001f));
            AssertGeneratedLengths(24f, 10f, 8f);
        }

        private void AssertLinksArePreserved()
        {
            Assert.That(roads[1].ConnectedFrom, Is.SameAs(roads[0]));
            Assert.That(roads[2].ConnectedFrom, Is.SameAs(roads[1]));
        }

        private void AssertChainIsAligned()
        {
            Assert.That(Vector3.Distance(roads[1].StartConnector.Position, roads[0].EndConnector.Position), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(roads[2].StartConnector.Position, roads[1].EndConnector.Position), Is.LessThan(0.001f));
        }

        private void AssertGeneratedLengths(params float[] expectedLengths)
        {
            Assert.That(expectedLengths, Has.Length.EqualTo(roads.Length));
            for (int i = 0; i < roads.Length; i++)
            {
                Assert.That(CountGeneratedRoots(roads[i]), Is.EqualTo(1), "Unexpected generated hierarchy on section " + i);
                Mesh asphalt = roads[i].GetComponentsInChildren<MeshFilter>(true)
                    .Single(filter => filter.name == "Asphalt")
                    .sharedMesh;
                Assert.That(asphalt.bounds.size.z, Is.EqualTo(expectedLengths[i]).Within(0.001f),
                    "Generated geometry does not match section " + i + " after Undo/Redo.");
            }
        }

        private static int CountGeneratedRoots(RoadSection road)
        {
            return road.GetComponentsInChildren<Transform>(true).Count(item => item.name == "__TramaGenerated");
        }
    }
}
