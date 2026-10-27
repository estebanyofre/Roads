using System;
using System.Linq;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadCulDeSacEditModeTests
    {
        private SceneSetup[] previousScenes;
        private Scene scene;
        private string folder;
        private RoadSection road;
        private RoadEndCap cap;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            previousScenes = EditorSceneManager.GetSceneManagerSetup();
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            folder = "Assets/TramaRoadsCulDeSacTests_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            road = new GameObject("Cul-de-sac road").AddComponent<RoadSection>();
            road.length = 24f; road.laneCount = 2; road.laneWidth = 3f;
            road.leftSidewalkWidth = road.rightSidewalkWidth = 2f;
            road.transform.SetPositionAndRotation(new Vector3(12, 4, -8), Quaternion.Euler(0, 31, 0));
            cap = new GameObject("Cul-de-sac cap").AddComponent<RoadEndCap>();
            cap.Section = road; cap.CapKind = RoadEndCapKind.CulDeSac;
            // Deliberately do not align the cap's own transform with the connector.
            cap.transform.SetPositionAndRotation(new Vector3(-5, 2, 9), Quaternion.Euler(12, -23, 3));
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (previousScenes != null && previousScenes.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousScenes);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(folder);
        }

        [TestCase(RoadConnectorEnd.Start, false)]
        [TestCase(RoadConnectorEnd.End, false)]
        [TestCase(RoadConnectorEnd.Start, true)]
        [TestCase(RoadConnectorEnd.End, true)]
        public void Turnaround_MeetsWholeConnectorAndHasDriveableRingAndSolidIsland(
            RoadConnectorEnd end, bool curveAndSlope)
        {
            cap.End = end;
            if (curveAndSlope)
            {
                road.shape = RoadSectionShape.CircularCurve;
                road.curveRadius = 40f; road.curveAngleDegrees = 35f;
                road.verticalProfile.keys.Add(new RoadVerticalKey { station = 0,
                    tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 5f });
            }
            Assert.That(road.TryRebuild(out string error), Is.True, error);
            Assert.That(cap.TryRebuild(out error), Is.True, error);
            RoadPathSample frame = road.EvaluatePath(end == RoadConnectorEnd.End ? road.PathLength : 0f);
            float sign = end == RoadConnectorEnd.End ? 1f : -1f;
            MeshFilter ring = Filter("Cul-de-sac ring");
            Vector3[] vertices = ring.sharedMesh.vertices.Select(ring.transform.TransformPoint).ToArray();
            Assert.That(vertices.All(v => Mathf.Abs(Vector3.Dot(v - frame.Position, frame.Normal)) < 0.001f), Is.True);
            Assert.That(vertices.Min(v => Vector3.Dot(v - frame.Position, frame.Tangent) * sign),
                Is.GreaterThanOrEqualTo(-0.001f));
            Physics.SyncTransforms();
            // Raycasts across the mouth verify a complete seam, including between mesh vertices.
            for (int i = 0; i <= 12; i++)
            {
                Vector3 mouth = frame.Position + frame.Lateral * Mathf.Lerp(-2.999f, 2.999f, i / 12f) +
                    frame.Tangent * (sign * 0.0005f);
                Assert.That(ring.GetComponent<MeshCollider>().Raycast(new Ray(mouth + frame.Normal,
                    -frame.Normal), out RaycastHit hit, 2f), Is.True, "Gap at connector sample " + i);
                Assert.That(Vector3.Distance(hit.point, mouth), Is.LessThan(0.001f));
            }
            foreach (string name in new[] { "Cul-de-sac ring", "Cul-de-sac island",
                "Cul-de-sac island curb", "Cul-de-sac outer curb", "Cul-de-sac outer sidewalk" })
            {
                MeshCollider collider = Filter(name).GetComponent<MeshCollider>();
                Assert.That(collider.sharedMesh, Is.Not.Null);
                Assert.That(collider.convex, Is.False);
            }
            MeshFilter sidewalk = Filter("Cul-de-sac outer sidewalk");
            MeshFilter outerCurb = Filter("Cul-de-sac outer curb");
            foreach (MeshFilter band in new[] { sidewalk, outerCurb })
                Assert.That(band.sharedMesh.vertices.Select(band.transform.TransformPoint)
                    .Min(v => Vector3.Dot(v - frame.Position, frame.Tangent) * sign), Is.GreaterThanOrEqualTo(-0.001f),
                    "Outer surfaces must not overlap the existing street behind its connector.");
            foreach (float lateral in new[] { -4f, 4f })
            {
                Vector3 mouth = frame.Position + frame.Lateral * lateral + frame.Tangent * (sign * 0.0005f);
                Assert.That(sidewalk.GetComponent<MeshCollider>().Raycast(
                    new Ray(mouth + frame.Normal, -frame.Normal), out RaycastHit sidewalkHit, 2f), Is.True,
                    "Sidewalk transition must meet the existing sidewalk.");
                Assert.That(Vector3.Dot(sidewalkHit.point - mouth, frame.Normal), Is.EqualTo(0.12f).Within(0.001f));
            }
            Vector3 center = frame.Position + frame.Tangent * (sign * Mathf.Sqrt(81f - 9f));
            MeshCollider island = Filter("Cul-de-sac island").GetComponent<MeshCollider>();
            Assert.That(island.Raycast(new Ray(center + frame.Normal, -frame.Normal), out RaycastHit islandHit, 2f), Is.True);
            Assert.That(Vector3.Dot(islandHit.point - center, frame.Normal), Is.EqualTo(0.12f).Within(0.001f));
            Assert.That(road.ConnectedFrom, Is.Null);
            Assert.That(Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include), Is.Empty);
            Assert.That(Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include), Is.Empty);
        }

        [TestCase(float.NaN, 3.5f)]
        [TestCase(9f, float.PositiveInfinity)]
        [TestCase(9f, 9f)]
        [TestCase(9f, 5f)]
        [TestCase(4f, 1f)]
        public void InvalidRadii_PreservePreviousGeometry(float outer, float island)
        {
            Assert.That(cap.TryRebuild(out string error), Is.True, error);
            GameObject previous = cap.GeneratedRoot;
            Mesh[] meshes = cap.GetGeneratedMeshesSnapshot();
            cap.CulDeSacOuterRadius = outer; cap.CulDeSacIslandRadius = island;
            Assert.That(cap.TryRebuild(out error), Is.False);
            Assert.That(error, Does.Contain("radii"));
            Assert.That(cap.GeneratedRoot, Is.SameAs(previous));
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(meshes));
        }

        [Test]
        public void MenuCreation_IsOneUndoAndRejectsOccupiedPort()
        {
            Object.DestroyImmediate(cap.gameObject);
            Assert.That(RoadConnectionCreationUtility.TryCreate(road, RoadConnectorEnd.End,
                RoadConnectionCreationType.EndCap, out GameObject created, out string error,
                RoadEndCapKind.CulDeSac), Is.True, error);
            Assert.That(created.GetComponent<RoadEndCap>().CapKind, Is.EqualTo(RoadEndCapKind.CulDeSac));
            Assert.That(RoadConnectionCreationUtility.TryCreate(road, RoadConnectorEnd.End,
                RoadConnectionCreationType.EndCap, out _, out error, RoadEndCapKind.CulDeSac), Is.False);
            Undo.PerformUndo();
            Assert.That(created == null, Is.True);
            Undo.PerformRedo();
            cap = Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include).Single();
            Assert.That(Filter("Cul-de-sac ring"), Is.Not.Null);
        }

        [Test]
        public void Rebuild_IsDeterministicAndSurvivesSceneReload()
        {
            cap.CulDeSacOuterRadius = 10f; cap.CulDeSacIslandRadius = 4f;
            Assert.That(cap.TryRebuild(out string error), Is.True, error);
            Vector3[] before = Filter("Cul-de-sac ring").sharedMesh.vertices;
            Assert.That(cap.TryRebuild(out error), Is.True, error);
            CollectionAssert.AreEqual(before, Filter("Cul-de-sac ring").sharedMesh.vertices);
            string path = folder + "/CulDeSac.unity";
            Assert.That(EditorSceneManager.SaveScene(scene, path), Is.True);
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            cap = Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include).Single();
            Assert.That(cap.CapKind, Is.EqualTo(RoadEndCapKind.CulDeSac));
            Assert.That(cap.CulDeSacOuterRadius, Is.EqualTo(10f));
            Assert.That(cap.CulDeSacIslandRadius, Is.EqualTo(4f));
            CollectionAssert.AreEqual(before, Filter("Cul-de-sac ring").sharedMesh.vertices);
        }

        private MeshFilter Filter(string name) => cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>()
            .Single(filter => filter.name == name);

        [Test]
        public void TileSize_MatchesTheRoadOnOuterSidewalkAndIsland()
        {
            Assert.That(road.TryRebuild(out string error), Is.True, error);
            Assert.That(cap.TryRebuild(out error), Is.True, error);
            MeshFilter source = road.GetComponentsInChildren<MeshFilter>()
                .Single(filter => filter.name == "Left sidewalk");
            float roadMetersPerRepeat = Vector3.Distance(source.sharedMesh.vertices[0], source.sharedMesh.vertices[1]) /
                Vector2.Distance(source.sharedMesh.uv[0], source.sharedMesh.uv[1]);
            foreach (string name in new[] { "Cul-de-sac outer sidewalk", "Cul-de-sac island", "Cul-de-sac ring" })
            {
                Mesh mesh = Filter(name).sharedMesh;
                float metersPerRepeat = Vector3.Distance(mesh.vertices[0], mesh.vertices[1]) /
                    Vector2.Distance(mesh.uv[0], mesh.uv[1]);
                Assert.That(metersPerRepeat, Is.EqualTo(roadMetersPerRepeat).Within(0.0001f),
                    name + " must use the street's physical tile scale.");
            }
        }

        [TestCase(RoadConnectorEnd.Start, false)]
        [TestCase(RoadConnectorEnd.End, false)]
        [TestCase(RoadConnectorEnd.Start, true)]
        [TestCase(RoadConnectorEnd.End, true)]
        public void TileUvs_MeetBothRoadSidewalksWithoutASeam(RoadConnectorEnd end, bool curveAndSlope)
        {
            road.length = 26f; // A non-integral texture repeat detects a missing longitudinal origin.
            cap.End = end;
            if (curveAndSlope)
            {
                road.shape = RoadSectionShape.CircularCurve;
                road.curveRadius = 40f; road.curveAngleDegrees = 35f;
                road.verticalProfile.keys.Add(new RoadVerticalKey { station = 0,
                    tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 5f });
            }
            Assert.That(road.TryRebuild(out string error), Is.True, error);
            Assert.That(cap.TryRebuild(out error), Is.True, error);
            float station = end == RoadConnectorEnd.End ? road.PathLength : 0f;
            RoadPathSample frame = road.EvaluatePath(station);
            MeshFilter destination = Filter("Cul-de-sac outer sidewalk");
            Vector3[] capVertices = destination.sharedMesh.vertices.Select(destination.transform.TransformPoint).ToArray();
            Vector2[] capUvs = destination.sharedMesh.uv;
            foreach (string side in new[] { "Left sidewalk", "Right sidewalk" })
            {
                MeshFilter source = road.GetComponentsInChildren<MeshFilter>().Single(filter => filter.name == side);
                Vector3[] vertices = source.sharedMesh.vertices.Select(source.transform.TransformPoint).ToArray();
                Vector2[] uvs = source.sharedMesh.uv;
                int matched = 0;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (Mathf.Abs(Vector3.Dot(vertices[i] - frame.Position, frame.Tangent)) > 0.0001f) continue;
                    int nearest = Enumerable.Range(0, capVertices.Length)
                        .OrderBy(index => (capVertices[index] - vertices[i]).sqrMagnitude).First();
                    Assert.That(Vector3.Distance(capVertices[nearest], vertices[i]), Is.LessThan(0.001f));
                    Assert.That(Vector2.Distance(capUvs[nearest], uvs[i]), Is.LessThan(0.0001f),
                        "The tile grid must continue at " + side + " / " + end);
                    matched++;
                }
                Assert.That(matched, Is.EqualTo(2), "Both sidewalk edges at the connector must be checked.");
            }
        }
    }
}
