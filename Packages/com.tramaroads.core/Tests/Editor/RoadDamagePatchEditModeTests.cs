using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads.Tests
{
    public sealed class RoadDamagePatchEditModeTests
    {
        private RoadSection section;
        private Scene scene;
        private SceneSetup[] previousSetup;
        private string assetFolder;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            previousSetup = EditorSceneManager.GetSceneManagerSetup();
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            assetFolder = "Assets/__TramaDamageTests_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", assetFolder.Substring("Assets/".Length));
            section = new GameObject("Damage test road").AddComponent<RoadSection>();
            section.length = 30f;
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (previousSetup != null && previousSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousSetup);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(assetFolder);
        }

        [Test]
        public void PatchFitsItsBoundsAndHasDepressionRaisedRimAndFiniteGeometry()
        {
            RoadDamagePatchFeature patch = AddPatch();
            AssertRebuild();
            Mesh mesh = Find("Damage patch 0").sharedMesh;
            Assert.That(mesh.bounds.min.x, Is.EqualTo(-patch.width * 0.5f).Within(0.0001f));
            Assert.That(mesh.bounds.max.x, Is.EqualTo(patch.width * 0.5f).Within(0.0001f));
            Assert.That(mesh.bounds.min.z, Is.EqualTo(patch.station - patch.length * 0.5f).Within(0.0001f));
            Assert.That(mesh.bounds.max.z, Is.EqualTo(patch.station + patch.length * 0.5f).Within(0.0001f));
            Assert.That(mesh.bounds.min.y, Is.LessThan(-0.025f));
            Assert.That(mesh.bounds.max.y, Is.GreaterThan(0.02f));
            Assert.That(FindPrefix("Damage crack ").Length, Is.InRange(2, 4));
            foreach (MeshFilter filter in FindPrefix("Damage ")) AssertValidMesh(filter.sharedMesh);
            Assert.That(FindPrefix("Damage ").All(filter => filter.GetComponent<Collider>() == null), Is.True);
        }

        [Test]
        public void SevereCraterIsDeeperWithWallsAndDepthNeverExceedsMaximum()
        {
            RoadDamagePatchFeature patch = AddPatch();
            AssertRebuild();
            float normalMinimum = Find("Damage patch 0").sharedMesh.bounds.min.y;
            patch.severe = true;
            AssertRebuild();
            Bounds severe = Find("Damage patch 0").sharedMesh.bounds;
            Assert.That(severe.min.y, Is.LessThan(normalMinimum - 0.05f));
            Assert.That(severe.max.y, Is.GreaterThan(0.04f));
            patch.depth = 0.35f;
            AssertRebuild();
            Assert.That(Find("Damage patch 0").sharedMesh.bounds.min.y, Is.GreaterThanOrEqualTo(-0.3301f));
        }

        [Test]
        public void PhysicalBlockAddsOnlyNonconvexPatchAndRubbleColliders()
        {
            RoadDamagePatchFeature patch = AddPatch();
            patch.severe = true;
            patch.blockTraffic = true;
            AssertRebuild();
            MeshFilter[] physical = FindPrefix("Damage patch ").Concat(FindPrefix("Damage rubble ")).ToArray();
            Assert.That(physical.Length, Is.GreaterThan(1));
            foreach (MeshFilter filter in physical)
            {
                MeshCollider collider = filter.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null);
                Assert.That(collider.convex, Is.False);
                Assert.That(collider.isTrigger, Is.False);
                Assert.That(collider.sharedMesh, Is.SameAs(filter.sharedMesh));
            }
            Assert.That(FindPrefix("Damage crack ").All(filter => filter.GetComponent<Collider>() == null), Is.True);
            patch.blockTraffic = false;
            AssertRebuild();
            Assert.That(FindPrefix("Damage ").All(filter => filter.GetComponent<Collider>() == null), Is.True);
        }

        [Test]
        public void VisualCraterCutsRenderedAsphaltWhileKeepingOriginalCollisionSurface()
        {
            RoadDamagePatchFeature patch = AddPatch();
            section.gameObject.AddComponent<RoadColliderSettings>();
            AssertRebuild();
            MeshFilter source = Find("Asphalt");
            Assert.That(source.GetComponent<MeshRenderer>().enabled, Is.False);
            Assert.That(source.GetComponent<MeshCollider>().sharedMesh, Is.SameAs(source.sharedMesh));
            MeshFilter visible = Find("Asphalt with damage");
            Assert.That(visible.GetComponent<MeshRenderer>().enabled, Is.True);
            Assert.That(visible.GetComponent<Collider>(), Is.Null);
            Mesh mesh = visible.sharedMesh;
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 centre = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3f;
                bool inside = Mathf.Abs(centre.x - patch.lateralOffset) < patch.width * 0.5f - 0.0001f &&
                              Mathf.Abs(centre.z - patch.station) < patch.length * 0.5f - 0.0001f;
                Assert.That(inside, Is.False, "Original asphalt must not hide the sunken crater.");
            }
        }

        [TestCase("station")]
        [TestCase("width")]
        [TestCase("depth")]
        [TestCase("finite")]
        [TestCase("overlap")]
        public void InvalidPatchPreservesTheLastValidHierarchyAndMeshes(string invalid)
        {
            RoadDamagePatchFeature patch = AddPatch();
            AssertRebuild();
            Transform root = section.transform.Find("__TramaGenerated");
            Mesh oldMesh = Find("Damage patch 0").sharedMesh;
            if (invalid == "station") patch.station = 0f;
            if (invalid == "width") patch.lateralOffset = section.RoadWidth;
            if (invalid == "depth") patch.depth = 0f;
            if (invalid == "finite") patch.depth = float.NaN;
            if (invalid == "overlap") section.damagePatches.Add(new RoadDamagePatchFeature { station = patch.station + 0.1f });
            Assert.That(section.TryRebuild(out string error), Is.False);
            Assert.That(error, Does.Contain("Damage"));
            Assert.That(section.transform.Find("__TramaGenerated"), Is.SameAs(root));
            Assert.That(Find("Damage patch 0").sharedMesh, Is.SameAs(oldMesh));
        }

        [Test]
        public void DisabledOverlapsAreIgnoredAndIndependentLateralPatchesCanCoexist()
        {
            RoadDamagePatchFeature patch = AddPatch();
            patch.width = 1.5f;
            patch.lateralOffset = -1.4f;
            section.damagePatches.Add(new RoadDamagePatchFeature { station = patch.station, width = 1.5f, lateralOffset = 1.4f });
            section.damagePatches.Add(new RoadDamagePatchFeature { station = patch.station, enabled = false });
            AssertRebuild();
            Assert.That(FindPrefix("Damage patch "), Has.Length.EqualTo(2));
        }

        [Test]
        public void RebuildIsDeterministicAndDoesNotUseGlobalRandomState()
        {
            AddPatch();
            UnityEngine.Random.State original = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(5791);
                UnityEngine.Random.State expectedRandom = UnityEngine.Random.state;
                AssertRebuild();
                Vector3[][] expected = FindPrefix("Damage ").Select(filter => filter.sharedMesh.vertices).ToArray();
                AssertRebuild();
                MeshFilter[] rebuilt = FindPrefix("Damage ");
                Assert.That(rebuilt.Length, Is.EqualTo(expected.Length));
                for (int i = 0; i < rebuilt.Length; i++)
                    Assert.That(rebuilt[i].sharedMesh.vertices, Is.EqualTo(expected[i]));
                Assert.That(UnityEngine.Random.state, Is.EqualTo(expectedRandom));
            }
            finally { UnityEngine.Random.state = original; }
        }

        [Test]
        public void CurvedAndInclinedPatchUsesTheThreeDimensionalRoadFrame()
        {
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 25f;
            section.curveAngleDegrees = 50f;
            section.referencePlaneNormal = new Vector3(0.03f, 1f, -0.04f).normalized;
            section.verticalProfile = new RoadVerticalProfile
            {
                keys = new List<RoadVerticalKey>
                {
                    new RoadVerticalKey { station = 0f, elevation = 0f },
                    new RoadVerticalKey { station = section.PathLength, elevation = 0.35f }
                }
            };
            RoadDamagePatchFeature patch = AddPatch();
            patch.station = section.PathLength * 0.5f;
            patch.lateralOffset = 0.5f;
            AssertRebuild();
            Vector3[] vertices = Find("Damage patch 0").sharedMesh.vertices;
            RoadPathSampler sampler = section.CreatePathSampler();
            for (int row = 0; row <= 12; row++)
            {
                float station = patch.station - patch.length * 0.5f + row / 12f * patch.length;
                RoadPathSample sample = sampler.EvaluateLocal(station);
                Vector3 left = vertices[row * 9];
                Assert.That(Vector3.Dot(left - sample.Position, sample.Lateral),
                    Is.EqualTo(patch.lateralOffset - patch.width * 0.5f).Within(0.0001f));
                Assert.That(Vector3.Dot(left - sample.Position, sample.Normal), Is.EqualTo(0.02f).Within(0.0001f));
            }
        }

        [Test]
        public void DamageCoexistsWithOtherFeaturesAndKeepsTheOriginalSurfaceSources()
        {
            AssertRebuild();
            Vector3[] sidewalk = Find("Left sidewalk").sharedMesh.vertices;
            Vector3[] curb = Find("Right curb").sharedMesh.vertices;
            Vector3[] asphalt = Find("Asphalt").sharedMesh.vertices;
            AddPatch();
            section.crosswalks.Add(new CrosswalkFeature { distance = 22f });
            section.speedLimits.Add(new SpeedLimitFeature { distance = 25f });
            section.driveways.Add(new RoadDrivewayFeature { station = 22f });
            AssertRebuild();
            Assert.That(Find("Asphalt").sharedMesh.vertices, Is.EqualTo(asphalt));
            Assert.That(Find("Left sidewalk").sharedMesh.vertices, Is.EqualTo(sidewalk));
            Assert.That(FindPrefix("Right curb").Length, Is.GreaterThan(0));
            Assert.That(curb.Length, Is.GreaterThan(0));
            Assert.That(FindPrefix("Crosswalk "), Is.Not.Empty);
            Assert.That(FindPrefix("Damage patch "), Has.Length.EqualTo(1));
        }

        [Test]
        public void UndoAndRedoRestoreTheGeneratedDamageGeometry()
        {
            RoadDamagePatchFeature patch = AddPatch();
            AssertRebuild();
            float original = Find("Damage patch 0").sharedMesh.bounds.min.y;
            Undo.ClearAll();
            patch.severe = true;
            Assert.That(RoadSectionEditor.TryRebuildWithUndo(out string error, section), Is.True, error);
            float changed = Find("Damage patch 0").sharedMesh.bounds.min.y;
            Assert.That(changed, Is.LessThan(original));
            Undo.PerformUndo();
            Assert.That(Find("Damage patch 0").sharedMesh.bounds.min.y, Is.EqualTo(original).Within(0.0001f));
            Undo.PerformRedo();
            Assert.That(Find("Damage patch 0").sharedMesh.bounds.min.y, Is.EqualTo(changed).Within(0.0001f));
        }

        [Test]
        public void SaveAndReloadPreservesFeatureSettingsAndRebuiltGeometry()
        {
            RoadDamagePatchFeature patch = AddPatch();
            patch.severe = true;
            patch.blockTraffic = true;
            patch.lateralOffset = 0.25f;
            AssertRebuild();
            Vector3[] expected = Find("Damage patch 0").sharedMesh.vertices;
            string path = assetFolder + "/DamagePersistence.unity";
            Assert.That(EditorSceneManager.SaveScene(scene, path), Is.True);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            section = scene.GetRootGameObjects().Select(root => root.GetComponent<RoadSection>()).Single(item => item != null);
            Assert.That(section.damagePatches, Has.Count.EqualTo(1));
            RoadDamagePatchFeature restored = section.damagePatches[0];
            Assert.That(restored.severe, Is.True);
            Assert.That(restored.blockTraffic, Is.True);
            Assert.That(restored.station, Is.EqualTo(10f));
            Assert.That(restored.lateralOffset, Is.EqualTo(0.25f));
            Assert.That(section.transform.Find("__TramaGenerated/Damage patch 0"), Is.Not.Null);
            Assert.That(Find("Damage patch 0").sharedMesh, Is.Not.Null);
            Assert.That(Find("Damage patch 0").sharedMesh.vertices, Is.EqualTo(expected));
            AssertRebuild();
            Assert.That(Find("Damage patch 0").sharedMesh.vertices, Is.EqualTo(expected));
            Assert.That(Find("Damage patch 0").GetComponent<MeshCollider>(), Is.Not.Null);
        }

        [Test]
        public void PureBuilderRejectsInvalidDimensionsAndSampler()
        {
            var patch = new RoadDamagePatchFeature { length = 0f };
            Assert.Throws<ArgumentException>(() => RoadDamageMeshBuilder.BuildPatch("Invalid", patch, 1u, section.CreatePathSampler().EvaluateLocal));
            patch.length = 3f;
            Assert.Throws<ArgumentException>(() => RoadDamageMeshBuilder.BuildPatch("Invalid", patch, 1u, null));
            Assert.Throws<ArgumentException>(() => RoadDamageMeshBuilder.BuildPatch("Invalid", patch, 1u, _ => default));
        }

        private RoadDamagePatchFeature AddPatch()
        {
            var patch = new RoadDamagePatchFeature();
            section.damagePatches.Add(patch);
            return patch;
        }

        private void AssertRebuild() => Assert.That(section.TryRebuild(out string error), Is.True, error);
        private MeshFilter Find(string name) => section.GetComponentsInChildren<MeshFilter>(true).Single(filter => filter.name == name);
        private MeshFilter[] FindPrefix(string prefix) => section.GetComponentsInChildren<MeshFilter>(true)
            .Where(filter => filter.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

        private static void AssertValidMesh(Mesh mesh)
        {
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            foreach (Vector3 vertex in mesh.vertices)
                Assert.That(float.IsNaN(vertex.x) || float.IsNaN(vertex.y) || float.IsNaN(vertex.z) ||
                            float.IsInfinity(vertex.x) || float.IsInfinity(vertex.y) || float.IsInfinity(vertex.z), Is.False);
            foreach (Vector2 uv in mesh.uv)
                Assert.That(float.IsNaN(uv.x) || float.IsNaN(uv.y), Is.False);
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
                Assert.That(Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]],
                    vertices[triangles[i + 2]] - vertices[triangles[i]]).sqrMagnitude, Is.GreaterThan(1e-12f));
        }
    }
}
