using System.Linq;
using NUnit.Framework;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadEndCapEditModeTests
    {
        private GameObject sectionObject;
        private GameObject networkObject;
        private RoadSection section;
        private RoadEndCap cap;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            sectionObject = new GameObject("Road end cap test section");
            section = sectionObject.AddComponent<RoadSection>();
            section.length = 20f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 1.5f;
            Assert.That(section.TryRebuild(out string rebuildError), Is.True, rebuildError);

            cap = sectionObject.AddComponent<RoadEndCap>();
            cap.Section = section;
            cap.End = RoadConnectorEnd.End;
            Undo.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (cap != null)
                cap.ClearGenerated();
            if (networkObject != null)
                Object.DestroyImmediate(networkObject);
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);
        }

        [TestCase(RoadConnectorEnd.Start)]
        [TestCase(RoadConnectorEnd.End)]
        public void Rebuild_ClosesOpenConnectorInItsThreeDimensionalFrameWithoutAddingTopology(
            RoadConnectorEnd end)
        {
            section.transform.SetPositionAndRotation(new Vector3(12f, 4f, -8f),
                Quaternion.Euler(0f, 31f, 0f));
            section.verticalProfile.keys.Add(new RoadVerticalKey
            {
                station = 0f,
                elevation = 0f,
                tangentMode = RoadVerticalTangentMode.Manual,
                gradePercent = 5f
            });
            Assert.That(section.TryRebuild(out string sectionError), Is.True, sectionError);
            cap.End = end;
            RoadPathSample sample = section.EvaluatePath(end == RoadConnectorEnd.Start ? 0f : section.PathLength);
            RoadConnector connectorBefore = section.GetConnector(end);
            int networksBefore = FindNetworksInSectionScene().Length;
            int junctionsBefore = FindJunctionsInSectionScene().Length;

            Assert.That(cap.TryRebuild(out string reason), Is.True, reason);

            MeshFilter curb = FindCapFilter("Road end curb");
            Vector3[] worldVertices = curb.sharedMesh.vertices
                .Select(curb.transform.TransformPoint)
                .ToArray();
            float[] stationOffsets = worldVertices
                .Select(vertex => Vector3.Dot(vertex - sample.Position, sample.Tangent))
                .ToArray();
            float[] normalOffsets = worldVertices
                .Select(vertex => Vector3.Dot(vertex - sample.Position, sample.Normal))
                .ToArray();

            float expectedMinStation = end == RoadConnectorEnd.Start ? -0.08f : 0f;
            float expectedMaxStation = end == RoadConnectorEnd.Start ? 0f : 0.08f;
            Assert.That(stationOffsets.Min(), Is.EqualTo(expectedMinStation).Within(0.001f));
            Assert.That(stationOffsets.Max(), Is.EqualTo(expectedMaxStation).Within(0.001f));
            Assert.That(normalOffsets.Min(), Is.EqualTo(0f).Within(0.001f));
            Assert.That(normalOffsets.Max(), Is.EqualTo(0.121f).Within(0.001f));
            Assert.That(Vector3.Distance(section.GetConnector(end).Position, connectorBefore.Position),
                Is.LessThan(0.001f));
            Assert.That(section.ConnectedFrom, Is.Null);
            Assert.That(FindNetworksInSectionScene(), Has.Length.EqualTo(networksBefore));
            Assert.That(FindJunctionsInSectionScene(), Has.Length.EqualTo(junctionsBefore));
        }

        [Test]
        public void Rebuild_CreatesDedicatedNonConvexCollidersAndClearPreservesOtherHierarchy()
        {
            var userChild = new GameObject("User-owned object");
            userChild.transform.SetParent(sectionObject.transform, false);

            Assert.That(cap.TryRebuild(out string reason), Is.True, reason);

            MeshFilter[] capFilters = cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>(true);
            MeshCollider[] capColliders = cap.GeneratedRoot.GetComponentsInChildren<MeshCollider>(true);
            Assert.That(capFilters.Select(filter => filter.name), Is.EquivalentTo(new[]
            {
                "Road end curb", "Left sidewalk end", "Right sidewalk end"
            }));
            Assert.That(capColliders, Has.Length.EqualTo(capFilters.Length));
            foreach (MeshFilter filter in capFilters)
            {
                MeshCollider collider = filter.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null, filter.name + " needs its own MeshCollider.");
                Assert.That(collider.convex, Is.False);
                Assert.That(collider.isTrigger, Is.False);
                Assert.That(collider.sharedMesh, Is.SameAs(filter.sharedMesh));
            }

            GameObject generatedRoot = cap.GeneratedRoot;
            cap.ClearGenerated();

            Assert.That(cap.GeneratedRoot, Is.Null);
            Assert.That(generatedRoot == null, Is.True);
            Assert.That(userChild != null, Is.True);
            Assert.That(sectionObject.transform.Find("__TramaGenerated"), Is.Not.Null,
                "Clearing a cap must leave the road section's generated hierarchy intact.");
        }

        [Test]
        public void Rebuild_CurbAndSidewalkClosuresMeetAtBandEdgesWithoutOverlapping()
        {
            Assert.That(cap.TryRebuild(out string reason), Is.True, reason);

            RoadPathSample sample = section.EvaluatePath(section.PathLength);
            float halfRoad = section.RoadWidth * 0.5f;
            float leftCurbWidth = Mathf.Min(0.16f, section.EffectiveLeftSidewalkWidth);
            float rightCurbWidth = Mathf.Min(0.16f, section.EffectiveRightSidewalkWidth);

            (float min, float max) curb = GetLateralRange(FindCapFilter("Road end curb"), sample);
            Assert.That(curb.min, Is.EqualTo(-halfRoad - leftCurbWidth).Within(0.001f));
            Assert.That(curb.max, Is.EqualTo(halfRoad + rightCurbWidth).Within(0.001f));

            (float min, float max) leftSidewalk = GetLateralRange(FindCapFilter("Left sidewalk end"), sample);
            (float min, float max) rightSidewalk = GetLateralRange(FindCapFilter("Right sidewalk end"), sample);
            Assert.That(leftSidewalk.max, Is.EqualTo(curb.min).Within(0.001f));
            Assert.That(rightSidewalk.min, Is.EqualTo(curb.max).Within(0.001f));
            Assert.That(leftSidewalk.max, Is.LessThanOrEqualTo(curb.min + 0.001f));
            Assert.That(rightSidewalk.min, Is.GreaterThanOrEqualTo(curb.max - 0.001f));
        }

        [Test]
        public void Rebuild_RejectsSecondCapForTheSameSectionEndWithoutReplacingFirst()
        {
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            GameObject secondCapObject = new GameObject("Duplicate road end cap");
            try
            {
                RoadEndCap duplicate = secondCapObject.AddComponent<RoadEndCap>();
                duplicate.Section = section;
                duplicate.End = RoadConnectorEnd.End;
                GameObject originalRoot = cap.GeneratedRoot;
                Mesh[] originalMeshes = cap.GetGeneratedMeshesSnapshot();

                Assert.That(duplicate.TryRebuild(out string reason), Is.False);
                Assert.That(reason, Does.Contain("Another road end cap"));
                Assert.That(cap.GeneratedRoot, Is.SameAs(originalRoot));
                Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(originalMeshes));
                Assert.That(duplicate.GeneratedRoot, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(secondCapObject);
            }
        }

        [TestCase(RoadConnectorEnd.Start)]
        [TestCase(RoadConnectorEnd.End)]
        public void Rebuild_RejectsAConnectorAlreadyUsedByASectionChain(RoadConnectorEnd end)
        {
            cap.End = end;
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            GameObject linkedRoadObject = new GameObject("Linked road section");
            try
            {
                RoadSection linkedRoad = linkedRoadObject.AddComponent<RoadSection>();
                linkedRoad.length = 12f;
                linkedRoad.laneCount = section.laneCount;
                linkedRoad.laneWidth = section.laneWidth;
                linkedRoad.leftSidewalkWidth = section.leftSidewalkWidth;
                linkedRoad.rightSidewalkWidth = section.rightSidewalkWidth;
                string connectReason;
                bool connected = end == RoadConnectorEnd.End
                    ? linkedRoad.TryConnectStartTo(section, out connectReason)
                    : section.TryConnectStartTo(linkedRoad, out connectReason);
                Assert.That(connected, Is.True, connectReason);

                GameObject oldRoot = cap.GeneratedRoot;
                Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();
                Assert.That(cap.TryRebuild(out string reason), Is.False);
                Assert.That(reason, Does.Contain("already connected"));
                Assert.That(cap.GeneratedRoot, Is.SameAs(oldRoot));
                Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
            }
            finally
            {
                Object.DestroyImmediate(linkedRoadObject);
            }
        }

        [Test]
        public void Rebuild_RejectsJunctionAccessWithoutReplacingTheLastValidCap()
        {
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            GameObject junctionObject = new GameObject("Junction access");
            try
            {
                RoadJunction junction = junctionObject.AddComponent<RoadJunction>();
                junction.accesses.Add(new RoadJunctionAccess
                {
                    section = section,
                    end = RoadConnectorEnd.End
                });
                GameObject oldRoot = cap.GeneratedRoot;
                Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();

                Assert.That(cap.TryRebuild(out string reason), Is.False);
                Assert.That(reason, Does.Contain("junction"));
                Assert.That(cap.GeneratedRoot, Is.SameAs(oldRoot));
                Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
            }
            finally
            {
                Object.DestroyImmediate(junctionObject);
            }
        }

        [Test]
        public void Rebuild_InvalidRoadDataKeepsTheLastValidHierarchyAndMeshReferences()
        {
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            GameObject oldRoot = cap.GeneratedRoot;
            Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();
            int childCount = sectionObject.transform.childCount;
            section.length = float.NaN;

            Assert.That(cap.TryRebuild(out string reason), Is.False);

            Assert.That(reason, Does.Contain("finite"));
            Assert.That(cap.GeneratedRoot, Is.SameAs(oldRoot));
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
            Assert.That(sectionObject.transform.childCount, Is.EqualTo(childCount));
        }

        [Test]
        public void RebuildWithUndo_UndoAndRedoRestoreGeneratedRootAndMeshReferences()
        {
            Assert.That(cap.GeneratedRoot, Is.Null);
            Assert.That(cap.TryRebuildWithUndo(out string reason), Is.True, reason);
            GameObject createdRoot = cap.GeneratedRoot;
            Mesh[] createdMeshes = cap.GetGeneratedMeshesSnapshot();
            Assert.That(createdRoot, Is.Not.Null);
            Assert.That(createdMeshes, Is.Not.Empty);

            Undo.PerformUndo();

            Assert.That(cap.GeneratedRoot, Is.Null);
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.Empty);

            Undo.PerformRedo();

            AssertRestoredCapHierarchy(createdMeshes);
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(createdMeshes));
            foreach (Mesh mesh in createdMeshes)
                Assert.That(mesh, Is.Not.Null);
        }

        [Test]
        public void SectionRebuild_RefreshesOnlyActiveEndCapsInTheSameUndoTransaction()
        {
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            GameObject oldRoot = cap.GeneratedRoot;
            Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();
            Mesh[] oldRoadMeshes = section.GetGeneratedMeshesSnapshot();
            section.length = 25f;

            Assert.That(RoadSectionEditor.TryRebuildWithUndo(out string reason, section), Is.True, reason);

            GameObject rebuiltRoot = cap.GeneratedRoot;
            Mesh[] rebuiltMeshes = cap.GetGeneratedMeshesSnapshot();
            Mesh[] rebuiltRoadMeshes = section.GetGeneratedMeshesSnapshot();
            Assert.That(rebuiltRoot, Is.Not.SameAs(oldRoot));
            Assert.That(rebuiltMeshes, Is.Not.EqualTo(oldMeshes));
            Assert.That(rebuiltRoadMeshes, Is.Not.EqualTo(oldRoadMeshes));
            Assert.That(oldRoot == null, Is.True);
            Assert.That(rebuiltRoot, Is.Not.Null);

            Undo.PerformUndo();
            Assert.That(cap.GeneratedRoot == oldRoot, Is.True);
            AssertRestoredCapHierarchy(oldMeshes);
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
            Assert.That(section.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldRoadMeshes));

            Undo.PerformRedo();
            AssertRestoredCapHierarchy(rebuiltMeshes);
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(rebuiltMeshes));
            Assert.That(section.GetGeneratedMeshesSnapshot(), Is.EqualTo(rebuiltRoadMeshes));
        }

        [Test]
        public void SectionRebuild_DoesNotRecreateAClearedEndCap()
        {
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            cap.ClearGenerated();
            Assert.That(cap.GeneratedRoot, Is.Null);
            section.length = 25f;

            Assert.That(RoadSectionEditor.TryRebuildWithUndo(out string reason, section), Is.True, reason);

            Assert.That(cap.GeneratedRoot, Is.Null);
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.Empty);
        }

        [Test]
        public void SectionRebuild_InvalidActiveEndCapLeavesItsLastValidHierarchyIntact()
        {
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            GameObject oldRoot = cap.GeneratedRoot;
            Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();
            section.length = float.NaN;

            Assert.That(RoadSectionEditor.TryRebuildWithUndo(out string reason, section), Is.False);

            Assert.That(reason, Does.Contain("finite"));
            Assert.That(cap.GeneratedRoot, Is.SameAs(oldRoot));
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
        }

        [Test]
        public void NetworkRebuild_RefreshesActiveEndCapWithinTheNetworkUndoTransaction()
        {
            Assert.That(cap.TryRebuild(out string initialReason), Is.True, initialReason);
            GameObject oldRoot = cap.GeneratedRoot;
            Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();
            Mesh[] oldRoadMeshes = section.GetGeneratedMeshesSnapshot();
            networkObject = new GameObject("Road end cap test network");
            RoadNetwork network = networkObject.AddComponent<RoadNetwork>();
            network.SynchronizeFromLegacyConnections();
            Undo.ClearAll();
            section.length = 25f;

            Assert.That(RoadNetworkEditor.TryRebuildWithUndo(network, true, out string reason), Is.True, reason);

            GameObject rebuiltRoot = cap.GeneratedRoot;
            Mesh[] rebuiltMeshes = cap.GetGeneratedMeshesSnapshot();
            Mesh[] rebuiltRoadMeshes = section.GetGeneratedMeshesSnapshot();
            Assert.That(rebuiltRoot, Is.Not.SameAs(oldRoot));
            Assert.That(rebuiltMeshes, Is.Not.EqualTo(oldMeshes));
            Assert.That(rebuiltRoadMeshes, Is.Not.EqualTo(oldRoadMeshes));
            Assert.That(oldRoot == null, Is.True);

            Undo.PerformUndo();
            Assert.That(cap.GeneratedRoot == oldRoot, Is.True);
            AssertRestoredCapHierarchy(oldMeshes);
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
            Assert.That(section.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldRoadMeshes));

            Undo.PerformRedo();
            AssertRestoredCapHierarchy(rebuiltMeshes);
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(rebuiltMeshes));
            Assert.That(section.GetGeneratedMeshesSnapshot(), Is.EqualTo(rebuiltRoadMeshes));
        }

        private void AssertRestoredCapHierarchy(Mesh[] expectedMeshes)
        {
            GameObject restoredRoot = cap.GeneratedRoot;
            Assert.That(restoredRoot, Is.Not.Null);
            Assert.That(restoredRoot.name, Is.EqualTo("__TramaRoadEndCapGenerated"));
            Assert.That(cap.transform.Find("__TramaRoadEndCapGenerated") == restoredRoot.transform, Is.True,
                "The component must point to the generated root restored beneath its own transform.");

            MeshFilter[] filters = restoredRoot.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(filters, Has.Length.EqualTo(expectedMeshes.Length));
            Assert.That(filters.Select(filter => filter.sharedMesh).ToArray(), Is.EqualTo(expectedMeshes));
            foreach (MeshFilter filter in filters)
            {
                MeshCollider collider = filter.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null);
                Assert.That(collider.sharedMesh == filter.sharedMesh, Is.True);
            }
        }

        private MeshFilter FindCapFilter(string name)
        {
            return cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>(true)
                .Single(filter => filter.name == name);
        }

        private static (float min, float max) GetLateralRange(MeshFilter filter, RoadPathSample sample)
        {
            float[] offsets = filter.sharedMesh.vertices
                .Select(vertex => Vector3.Dot(filter.transform.TransformPoint(vertex) - sample.Position,
                    sample.Lateral))
                .ToArray();
            return (offsets.Min(), offsets.Max());
        }

        private RoadNetwork[] FindNetworksInSectionScene()
        {
            return Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(item => item.gameObject.scene == sectionObject.scene)
                .ToArray();
        }

        private RoadJunction[] FindJunctionsInSectionScene()
        {
            return Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(item => item.gameObject.scene == sectionObject.scene)
                .ToArray();
        }
    }
}
