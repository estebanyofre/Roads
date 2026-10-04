using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadJunctionEditingEditModeTests
    {
        private sealed class TeeFixture
        {
            public RoadJunction Junction;
            public readonly Dictionary<RoadJunctionDirection, RoadSection> Roads =
                new Dictionary<RoadJunctionDirection, RoadSection>();
        }

        private readonly List<GameObject> createdObjects = new List<GameObject>();
        private Scene dirtyTestScene;
        private Scene previousActiveScene;
        private bool createdDirtyTestAsset;
        private const string DirtyTestScenePath = "Assets/__TramaRoadJunctionDirtyTest.unity";

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            foreach (GameObject item in createdObjects)
                if (item != null)
                    Object.DestroyImmediate(item);
            createdObjects.Clear();
            if (dirtyTestScene.IsValid() && dirtyTestScene.isLoaded)
            {
                if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
                    SceneManager.SetActiveScene(previousActiveScene);
                EditorSceneManager.CloseScene(dirtyTestScene, true);
            }
            if (createdDirtyTestAsset)
                AssetDatabase.DeleteAsset(DirtyTestScenePath);
            dirtyTestScene = default;
            previousActiveScene = default;
            createdDirtyTestAsset = false;
        }

        [Test]
        public void ApplyProfile_TwoToFourLanesRealignsMouthsAndUndoRedoRestoresWholeComponent()
        {
            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection widenedRoad = fixture.Roads[RoadJunctionDirection.East];
            RoadSection northRoad = fixture.Roads[RoadJunctionDirection.North];
            RoadSection southRoad = fixture.Roads[RoadJunctionDirection.South];
            Vector3 originalNorthFreeEnd = northRoad.StartConnector.Position;
            Vector3 originalSouthFreeEnd = southRoad.EndConnector.Position;
            Vector3[] originalRoadPositions = { widenedRoad.transform.position, northRoad.transform.position, southRoad.transform.position };
            float[] originalLengths = { widenedRoad.length, northRoad.length, southRoad.length };
            string junctionId = fixture.Junction.StableId;
            string[] accessIds = fixture.Junction.accesses.Select(access => access.StableId).ToArray();
            string[] sectionIds = fixture.Roads.Values.Select(section => section.StableId).ToArray();
            Mesh oldRoadMesh = GetAsphaltMesh(widenedRoad);
            Mesh oldJunctionMesh = GetAsphaltMesh(fixture.Junction);

            RoadNetwork network = NewObject("Road network").AddComponent<RoadNetwork>();
            network.SynchronizeFromLegacyConnections();
            string[] originalConnectionIds = network.Connections.Select(connection => connection.Id).ToArray();
            string[] originalNodeIds = network.Nodes.Select(node => node.Id).ToArray();
            Undo.ClearAll();

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [widenedRoad] = new RoadJunctionRoadProfile(4, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.True, reason);

            Assert.That(widenedRoad.laneCount, Is.EqualTo(4));
            Assert.That(northRoad.length, Is.EqualTo(17f).Within(0.001f));
            Assert.That(southRoad.length, Is.EqualTo(17f).Within(0.001f));
            Assert.That(Vector3.Distance(northRoad.StartConnector.Position, originalNorthFreeEnd), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(southRoad.EndConnector.Position, originalSouthFreeEnd), Is.LessThan(0.001f));
            Assert.That(GetAsphaltMesh(widenedRoad).bounds.size.x, Is.EqualTo(12f).Within(0.001f));
            Assert.That(GetAsphaltMesh(widenedRoad), Is.Not.SameAs(oldRoadMesh));
            Assert.That(GetAsphaltMesh(fixture.Junction), Is.Not.SameAs(oldJunctionMesh));
            Assert.That(fixture.Junction.TryBuildGeometry(out _, out string buildReason), Is.True, buildReason);
            Assert.That(fixture.Junction.StableId, Is.EqualTo(junctionId));
            Assert.That(fixture.Junction.accesses.Select(access => access.StableId), Is.EqualTo(accessIds));
            Assert.That(fixture.Roads.Values.Select(section => section.StableId), Is.EqualTo(sectionIds));
            Assert.That(network.Connections.Select(connection => connection.Id), Is.EqualTo(originalConnectionIds));
            Assert.That(network.Nodes.Select(node => node.Id), Is.EqualTo(originalNodeIds));

            Undo.PerformUndo();

            Assert.That(widenedRoad.laneCount, Is.EqualTo(2));
            Assert.That(northRoad.length, Is.EqualTo(originalLengths[1]).Within(0.001f));
            Assert.That(southRoad.length, Is.EqualTo(originalLengths[2]).Within(0.001f));
            Assert.That(Vector3.Distance(widenedRoad.transform.position, originalRoadPositions[0]), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(northRoad.transform.position, originalRoadPositions[1]), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(southRoad.transform.position, originalRoadPositions[2]), Is.LessThan(0.001f));
            Assert.That(GetAsphaltMesh(widenedRoad).bounds.size.x, Is.EqualTo(6f).Within(0.001f));
            Assert.That(fixture.Junction.StableId, Is.EqualTo(junctionId));
            Assert.That(fixture.Junction.accesses.Select(access => access.StableId), Is.EqualTo(accessIds));

            Undo.PerformRedo();

            Assert.That(widenedRoad.laneCount, Is.EqualTo(4));
            Assert.That(northRoad.length, Is.EqualTo(17f).Within(0.001f));
            Assert.That(southRoad.length, Is.EqualTo(17f).Within(0.001f));
            Assert.That(fixture.Junction.TryBuildGeometry(out _, out buildReason), Is.True, buildReason);
            Assert.That(fixture.Junction.StableId, Is.EqualTo(junctionId));
            Assert.That(fixture.Junction.accesses.Select(access => access.StableId), Is.EqualTo(accessIds));
            Assert.That(network.Connections.Select(connection => connection.Id), Is.EqualTo(originalConnectionIds));
        }

        [Test]
        public void ApplyProfile_OnRoadSharedByTwoJunctionsRebuildsBothEndsAsOneComponent()
        {
            RoadSection sharedRoad = CreateStraightRoad("Shared road", new Vector3(5f, 0f, 0f),
                Vector3.right, 10f);
            TeeFixture westTee = CreateTee(Vector3.zero, RoadJunctionDirection.East,
                sharedRoad, RoadConnectorEnd.Start);
            TeeFixture eastTee = CreateTee(new Vector3(20f, 0f, 0f), RoadJunctionDirection.West,
                sharedRoad, RoadConnectorEnd.End);
            BuildGeneratedGeometry(westTee.Junction);
            BuildGeneratedGeometry(eastTee.Junction);
            Mesh westBefore = GetAsphaltMesh(westTee.Junction);
            Mesh eastBefore = GetAsphaltMesh(eastTee.Junction);

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [sharedRoad] = new RoadJunctionRoadProfile(4, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(westTee.Junction,
                requested, out string reason), Is.True, reason);

            Assert.That(sharedRoad.laneCount, Is.EqualTo(4));
            Assert.That(sharedRoad.length, Is.EqualTo(10f).Within(0.001f));
            Assert.That(westTee.Junction.TryBuildGeometry(out _, out string westReason), Is.True, westReason);
            Assert.That(eastTee.Junction.TryBuildGeometry(out _, out string eastReason), Is.True, eastReason);
            Assert.That(GetAsphaltMesh(westTee.Junction), Is.Not.SameAs(westBefore));
            Assert.That(GetAsphaltMesh(eastTee.Junction), Is.Not.SameAs(eastBefore));
            Assert.That(westTee.Roads[RoadJunctionDirection.North].length, Is.EqualTo(17f).Within(0.001f));
            Assert.That(eastTee.Roads[RoadJunctionDirection.North].length, Is.EqualTo(17f).Within(0.001f));
        }

        [Test]
        public void ApplyProfile_RejectsLaneMovementInvalidationWithoutChangingMeshesOrProfiles()
        {
            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection road = fixture.Roads[RoadJunctionDirection.East];
            RoadJunctionAccess from = fixture.Junction.accesses.Single(access => access.section == road);
            RoadJunctionAccess to = fixture.Junction.accesses.Single(access => access.direction == RoadJunctionDirection.North);
            fixture.Junction.laneMovements.Add(new RoadLaneMovement
            {
                fromAccessId = from.StableId,
                fromLaneIndex = 1,
                toAccessId = to.StableId,
                toLaneIndex = 0
            });
            Mesh roadMesh = GetAsphaltMesh(road);
            Mesh junctionMesh = GetAsphaltMesh(fixture.Junction);
            Vector3 originalPosition = road.transform.position;
            float originalLength = road.length;

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [road] = new RoadJunctionRoadProfile(1, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.False);

            Assert.That(reason, Does.Contain("movimientos de carril"));
            Assert.That(road.laneCount, Is.EqualTo(2));
            Assert.That(road.length, Is.EqualTo(originalLength).Within(0.001f));
            Assert.That(Vector3.Distance(road.transform.position, originalPosition), Is.LessThan(0.001f));
            Assert.That(GetAsphaltMesh(road), Is.SameAs(roadMesh));
            Assert.That(GetAsphaltMesh(fixture.Junction), Is.SameAs(junctionMesh));
            Assert.That(fixture.Junction.laneMovements, Has.Count.EqualTo(1));
        }

        [Test]
        public void ApplyProfile_RejectsVerticalKeysBeforeChangingGeneratedGeometry()
        {
            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection road = fixture.Roads[RoadJunctionDirection.North];
            road.verticalProfile.keys.Add(new RoadVerticalKey { station = 0f, elevation = 0f });
            Mesh roadMesh = GetAsphaltMesh(road);
            Mesh junctionMesh = GetAsphaltMesh(fixture.Junction);

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [fixture.Roads[RoadJunctionDirection.East]] = new RoadJunctionRoadProfile(4, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.False);

            Assert.That(reason, Does.Contain("perfil vertical"));
            Assert.That(road.laneCount, Is.EqualTo(2));
            Assert.That(GetAsphaltMesh(road), Is.SameAs(roadMesh));
            Assert.That(GetAsphaltMesh(fixture.Junction), Is.SameAs(junctionMesh));
        }

        [Test]
        public void ApplyProfile_WithCurrentProfileRepairsMouthsAfterExternalRoadChange()
        {
            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection widenedRoad = fixture.Roads[RoadJunctionDirection.East];
            RoadSection northRoad = fixture.Roads[RoadJunctionDirection.North];
            Vector3 freeNorthEnd = northRoad.StartConnector.Position;
            widenedRoad.laneCount = 4; // Simulates editing the RoadSection inspector directly.
            Mesh oldRoadMesh = GetAsphaltMesh(widenedRoad);

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [widenedRoad] = RoadJunctionRoadProfile.From(widenedRoad)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.True, reason);

            Assert.That(widenedRoad.laneCount, Is.EqualTo(4));
            Assert.That(northRoad.length, Is.EqualTo(17f).Within(0.001f));
            Assert.That(Vector3.Distance(northRoad.StartConnector.Position, freeNorthEnd), Is.LessThan(0.001f));
            Assert.That(GetAsphaltMesh(widenedRoad), Is.Not.SameAs(oldRoadMesh));
            Assert.That(fixture.Junction.TryBuildGeometry(out _, out string buildReason), Is.True, buildReason);
        }

        [Test]
        public void ApplyProfile_RejectsRoadNetworkOrphanWithoutChangingGraphOrMeshes()
        {
            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection editedRoad = fixture.Roads[RoadJunctionDirection.East];
            RoadNetwork network = NewObject("Road network").AddComponent<RoadNetwork>();
            network.SynchronizeFromLegacyConnections();
            string[] originalNodeIds = network.Nodes.Select(node => node.Id).ToArray();
            string[] originalConnectionIds = network.Connections.Select(connection => connection.Id).ToArray();
            Mesh roadMesh = GetAsphaltMesh(editedRoad);
            Mesh junctionMesh = GetAsphaltMesh(fixture.Junction);
            float originalLength = editedRoad.length;

            SerializedObject roadSerialized = new SerializedObject(editedRoad);
            roadSerialized.FindProperty("stableId").stringValue = System.Guid.NewGuid().ToString("N");
            roadSerialized.ApplyModifiedPropertiesWithoutUndo();

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [editedRoad] = new RoadJunctionRoadProfile(4, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.False);

            Assert.That(reason, Does.Contain("nodo"));
            Assert.That(editedRoad.laneCount, Is.EqualTo(2));
            Assert.That(editedRoad.length, Is.EqualTo(originalLength).Within(0.001f));
            Assert.That(GetAsphaltMesh(editedRoad), Is.SameAs(roadMesh));
            Assert.That(GetAsphaltMesh(fixture.Junction), Is.SameAs(junctionMesh));
            Assert.That(network.Nodes.Select(node => node.Id), Is.EqualTo(originalNodeIds));
            Assert.That(network.Connections.Select(connection => connection.Id), Is.EqualTo(originalConnectionIds));
        }

        [Test]
        public void ApplyProfile_RejectsFeatureStationOutsideShortenedRoadWithoutMutation()
        {
            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection eastRoad = fixture.Roads[RoadJunctionDirection.East];
            RoadSection northRoad = fixture.Roads[RoadJunctionDirection.North];
            var speedLimit = new SpeedLimitFeature { enabled = true, distance = 14f, kilometersPerHour = 40 };
            northRoad.speedLimits.Add(speedLimit);
            Mesh eastMesh = GetAsphaltMesh(eastRoad);
            Mesh northMesh = GetAsphaltMesh(northRoad);
            Mesh junctionMesh = GetAsphaltMesh(fixture.Junction);
            Vector3 northPosition = northRoad.transform.position;
            float northLength = northRoad.length;

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [eastRoad] = new RoadJunctionRoadProfile(8, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.False);

            Assert.That(reason, Does.Contain("señal de velocidad activa"));
            Assert.That(eastRoad.laneCount, Is.EqualTo(2));
            Assert.That(northRoad.length, Is.EqualTo(northLength).Within(0.001f));
            Assert.That(Vector3.Distance(northRoad.transform.position, northPosition), Is.LessThan(0.001f));
            Assert.That(northRoad.speedLimits, Has.Count.EqualTo(1));
            Assert.That(northRoad.speedLimits[0], Is.SameAs(speedLimit));
            Assert.That(northRoad.speedLimits[0].distance, Is.EqualTo(14f));
            Assert.That(GetAsphaltMesh(eastRoad), Is.SameAs(eastMesh));
            Assert.That(GetAsphaltMesh(northRoad), Is.SameAs(northMesh));
            Assert.That(GetAsphaltMesh(fixture.Junction), Is.SameAs(junctionMesh));
        }

        [Test]
        public void ApplyProfile_PreflightFailureDoesNotDirtyPreviouslyCleanScene()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(DirtyTestScenePath), Is.Null,
                "The test-owned temporary scene path must be unused before the test starts.");
            string temporarySceneFile = System.IO.Path.Combine(Application.dataPath,
                "__TramaRoadJunctionDirtyTest.unity");
            Assert.That(System.IO.File.Exists(temporarySceneFile), Is.False);
            previousActiveScene = SceneManager.GetActiveScene();
            // Opening a named scene avoids creating a second unsaved Untitled scene.
            // An empty scene has no GameObjects; Unity supplies default scene settings.
            System.IO.File.WriteAllText(temporarySceneFile,
                "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n");
            createdDirtyTestAsset = true;
            AssetDatabase.ImportAsset(DirtyTestScenePath, ImportAssetOptions.ForceSynchronousImport);
            dirtyTestScene = EditorSceneManager.OpenScene(DirtyTestScenePath, OpenSceneMode.Additive);
            Assert.That(SceneManager.SetActiveScene(dirtyTestScene), Is.True);

            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection road = fixture.Roads[RoadJunctionDirection.East];
            RoadJunctionAccess from = fixture.Junction.accesses.Single(access => access.section == road);
            RoadJunctionAccess to = fixture.Junction.accesses.Single(access => access.direction == RoadJunctionDirection.North);
            fixture.Junction.laneMovements.Add(new RoadLaneMovement
            {
                fromAccessId = from.StableId,
                fromLaneIndex = 1,
                toAccessId = to.StableId,
                toLaneIndex = 0
            });
            Mesh roadMesh = GetAsphaltMesh(road);
            Mesh junctionMesh = GetAsphaltMesh(fixture.Junction);
            Vector3 originalPosition = road.transform.position;
            float originalLength = road.length;

            Assert.That(EditorSceneManager.SaveScene(dirtyTestScene, DirtyTestScenePath), Is.True);
            Assert.That(dirtyTestScene.isDirty, Is.False);
            Undo.ClearAll();

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [road] = new RoadJunctionRoadProfile(1, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.False);

            Assert.That(reason, Does.Contain("movimientos de carril"));
            Assert.That(dirtyTestScene.isDirty, Is.False,
                "A rejected preflight must not dirty a scene that was saved and clean before the action.");
            Assert.That(road.laneCount, Is.EqualTo(2));
            Assert.That(road.length, Is.EqualTo(originalLength).Within(0.001f));
            Assert.That(Vector3.Distance(road.transform.position, originalPosition), Is.LessThan(0.001f));
            Assert.That(GetAsphaltMesh(road), Is.SameAs(roadMesh));
            Assert.That(GetAsphaltMesh(fixture.Junction), Is.SameAs(junctionMesh));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ApplyProfile_RejectsUnsupportedDependenciesWithoutChangingGeneratedGeometry(int unsupportedKind)
        {
            TeeFixture fixture = CreateTee(Vector3.zero);
            BuildGeneratedGeometry(fixture.Junction);
            RoadSection eastRoad = fixture.Roads[RoadJunctionDirection.East];
            RoadSection northRoad = fixture.Roads[RoadJunctionDirection.North];
            Vector3[] positions = fixture.Roads.Values.Select(road => road.transform.position).ToArray();
            float[] lengths = fixture.Roads.Values.Select(road => road.length).ToArray();
            Mesh[] roadMeshes = fixture.Roads.Values.Select(road => GetAsphaltMesh(road)).ToArray();
            Mesh junctionMesh = GetAsphaltMesh(fixture.Junction);

            switch (unsupportedKind)
            {
                case 0:
                    northRoad.shape = RoadSectionShape.CircularCurve;
                    break;
                case 1:
                    RoadStructureSpan structure = NewObject("Bridge span").AddComponent<RoadStructureSpan>();
                    structure.Section = northRoad;
                    break;
                case 2:
                    RoadSection predecessor = CreateStraightRoad("Connected predecessor",
                        new Vector3(-20f, 0f, 0f), Vector3.right, 10f);
                    SerializedObject sectionSerialized = new SerializedObject(northRoad);
                    sectionSerialized.FindProperty("connectedFrom").objectReferenceValue = predecessor;
                    sectionSerialized.ApplyModifiedPropertiesWithoutUndo();
                    break;
            }

            var requested = new Dictionary<RoadSection, RoadJunctionRoadProfile>
            {
                [eastRoad] = new RoadJunctionRoadProfile(4, 3f, 0f, 0f)
            };
            Assert.That(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(fixture.Junction,
                requested, out string reason), Is.False);

            if (unsupportedKind == 0)
                Assert.That(reason, Does.Contain("no es recta"));
            else if (unsupportedKind == 1)
                Assert.That(reason, Does.Contain("estructuras asociadas"));
            else
                Assert.That(reason, Does.Contain("ConnectedFrom"));
            Assert.That(eastRoad.laneCount, Is.EqualTo(2));
            Assert.That(fixture.Roads.Values.Select(road => road.length), Is.EqualTo(lengths));
            Assert.That(fixture.Roads.Values.Select(road => road.transform.position), Is.EqualTo(positions));
            Assert.That(fixture.Roads.Values.Select(road => GetAsphaltMesh(road)), Is.EqualTo(roadMeshes));
            Assert.That(GetAsphaltMesh(fixture.Junction), Is.SameAs(junctionMesh));
        }

        private TeeFixture CreateTee(Vector3 center,
            RoadJunctionDirection? sharedDirection = null,
            RoadSection sharedRoad = null,
            RoadConnectorEnd sharedEnd = RoadConnectorEnd.End)
        {
            var fixture = new TeeFixture();
            GameObject junctionObject = NewObject("T junction");
            junctionObject.transform.position = center;
            fixture.Junction = junctionObject.AddComponent<RoadJunction>();
            fixture.Junction.shape = RoadJunctionShape.Tee;
            fixture.Junction.cornerRadius = 2f;
            fixture.Junction.sidewalkCornerRadius = -1f;
            RoadJunctionDirection[] directions =
            {
                RoadJunctionDirection.North,
                RoadJunctionDirection.East,
                RoadJunctionDirection.South
            };
            if (sharedDirection == RoadJunctionDirection.West)
                directions = new[] { RoadJunctionDirection.North, RoadJunctionDirection.South, RoadJunctionDirection.West };

            foreach (RoadJunctionDirection direction in directions)
            {
                RoadConnectorEnd end = sharedDirection == direction
                    ? sharedEnd
                    : direction == RoadJunctionDirection.North || direction == RoadJunctionDirection.East
                        ? RoadConnectorEnd.End : RoadConnectorEnd.Start;
                RoadSection road = sharedDirection == direction && sharedRoad != null
                    ? sharedRoad
                    : CreateApproach(center, direction, end);
                AddAccess(fixture.Junction, road, direction, end);
                fixture.Roads.Add(direction, road);
            }
            fixture.Junction.StableId.ToString();
            foreach (RoadSection road in fixture.Roads.Values.Distinct())
                road.StableId.ToString();
            return fixture;
        }

        private RoadSection CreateApproach(Vector3 center, RoadJunctionDirection direction,
            RoadConnectorEnd end)
        {
            Vector2 axis = RoadJunctionGeometry.DirectionVector(direction);
            Vector3 mouth = center + new Vector3(axis.x, 0f, axis.y) * 5f;
            Vector3 forward = end == RoadConnectorEnd.Start
                ? new Vector3(axis.x, 0f, axis.y)
                : new Vector3(-axis.x, 0f, -axis.y);
            Vector3 start = end == RoadConnectorEnd.Start ? mouth : mouth - forward * 20f;
            return CreateStraightRoad("Road " + direction, start, forward, 20f);
        }

        private RoadSection CreateStraightRoad(string name, Vector3 start, Vector3 forward, float length)
        {
            GameObject roadObject = NewObject(name);
            roadObject.transform.SetPositionAndRotation(start, Quaternion.LookRotation(forward, Vector3.up));
            RoadSection section = roadObject.AddComponent<RoadSection>();
            section.shape = RoadSectionShape.Straight;
            section.length = length;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 0f;
            section.rightSidewalkWidth = 0f;
            section.verticalProfile = new RoadVerticalProfile();
            section.referencePlaneNormal = Vector3.up;
            section.StableId.ToString();
            return section;
        }

        private static void AddAccess(RoadJunction junction, RoadSection section,
            RoadJunctionDirection direction, RoadConnectorEnd end)
        {
            var access = new RoadJunctionAccess
            {
                section = section,
                end = end,
                direction = direction,
                crosswalkEnabled = false,
                stopLineEnabled = false
            };
            access.StableId.ToString();
            junction.accesses.Add(access);
        }

        private void BuildGeneratedGeometry(RoadJunction junction)
        {
            foreach (RoadSection section in junction.accesses.Select(access => access.section).Distinct())
                Assert.That(section.TryRebuild(out string sectionReason), Is.True, sectionReason);
            Assert.That(junction.TryRebuild(out string junctionReason), Is.True, junctionReason);
        }

        private static Mesh GetAsphaltMesh(RoadSection section)
        {
            Transform root = section.transform.Find("__TramaGenerated");
            Assert.That(root, Is.Not.Null);
            MeshFilter filter = root.GetComponentsInChildren<MeshFilter>(true)
                .Single(candidate => candidate.gameObject.name == "Asphalt");
            return filter.sharedMesh;
        }

        private static Mesh GetAsphaltMesh(RoadJunction junction)
        {
            Transform root = junction.transform.Find("__TramaJunctionGenerated");
            Assert.That(root, Is.Not.Null);
            MeshFilter filter = root.GetComponentsInChildren<MeshFilter>(true)
                .Single(candidate => candidate.gameObject.name == "Asphalt");
            return filter.sharedMesh;
        }

        private GameObject NewObject(string name)
        {
            var gameObject = new GameObject(name);
            createdObjects.Add(gameObject);
            return gameObject;
        }
    }
}
