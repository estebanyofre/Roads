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
    public sealed class RoadSidewalkMaterialEditModeTests
    {
        private Scene testScene;
        private SceneSetup[] previousSceneSetup;
        private bool previousAutoRefresh;
        private Material[] materials;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            previousAutoRefresh = RoadAutoRefresh.Enabled;
            RoadAutoRefresh.Enabled = false;
            previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
            testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Shader shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null, "The built-in sprite shader is needed to create test materials.");
            materials = Enumerable.Range(0, 3)
                .Select(index => new Material(shader) { name = "Sidewalk material test " + index })
                .ToArray();
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (previousSceneSetup != null && previousSceneSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousSceneSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            if (materials != null)
            {
                foreach (Material material in materials)
                    if (material != null)
                        Object.DestroyImmediate(material);
            }
            RoadAutoRefresh.Enabled = previousAutoRefresh;
        }

        [Test]
        public void GetSidewalkMaterial_UsesEachOverrideAndFallsBackToLegacyMaterial()
        {
            RoadSection section = CreateSection("Sidewalk material fallback");
            section.sidewalkMaterial = materials[0];

            Assert.That(section.leftSidewalkMaterial, Is.Null);
            Assert.That(section.rightSidewalkMaterial, Is.Null);
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Left), Is.SameAs(materials[0]));
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Right), Is.SameAs(materials[0]));

            section.leftSidewalkMaterial = materials[1];
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Left), Is.SameAs(materials[1]));
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Right), Is.SameAs(materials[0]));

            section.rightSidewalkMaterial = materials[2];
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Right), Is.SameAs(materials[2]));
        }

        [Test]
        public void Rebuild_CurvedSidewalksAndDrivewaysUseSeparateMaterialsAndKeepSidewalkColliders()
        {
            RoadSection section = CreateSection("Curved split sidewalk materials");
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 25f;
            section.curveAngleDegrees = 60f;
            section.sidewalkMaterial = materials[0];
            section.leftSidewalkMaterial = materials[1];
            section.rightSidewalkMaterial = materials[2];
            section.driveways.Add(new RoadDrivewayFeature
            {
                side = RoadSectionSide.Left,
                station = 8f,
                width = 2f,
                transitionLength = 1f
            });
            section.driveways.Add(new RoadDrivewayFeature
            {
                side = RoadSectionSide.Right,
                station = 20f,
                width = 3f,
                transitionLength = 1.5f
            });
            RoadColliderSettings colliders = section.gameObject.AddComponent<RoadColliderSettings>();

            Assert.That(section.TryRebuild(out string error), Is.True, error);

            MeshRenderer[] sidewalkBatches = section.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.name.StartsWith("__TramaBatch Sidewalk "))
                .ToArray();
            Assert.That(sidewalkBatches, Has.Length.EqualTo(2));
            Assert.That(sidewalkBatches.Select(renderer => renderer.sharedMaterial),
                Is.EquivalentTo(new[] { materials[1], materials[2] }));

            foreach (RoadSectionSide side in new[] { RoadSectionSide.Left, RoadSectionSide.Right })
            {
                string sideName = side == RoadSectionSide.Left ? "Left sidewalk" : "Right sidewalk";
                MeshFilter[] sideFilters = section.GetComponentsInChildren<MeshFilter>(true)
                    .Where(filter => filter.name == sideName)
                    .ToArray();
                Assert.That(sideFilters.Length, Is.GreaterThan(2),
                    "Each curved driveway should split its sidewalk around a ramp.");
                foreach (MeshFilter filter in sideFilters)
                {
                    RoadGeneratedColliderTag tag = filter.GetComponent<RoadGeneratedColliderTag>();
                    Assert.That(tag, Is.Not.Null, filter.name + " needs a generated sidewalk collider.");
                    Assert.That(tag.GeneratedCollider.sharedMesh, Is.SameAs(filter.sharedMesh));
                }
            }

            Assert.That(colliders.includeSidewalks, Is.True);
            Assert.That(section.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.name == "Left sidewalk" || filter.name == "Right sidewalk")
                .All(filter => filter.GetComponent<RoadGeneratedColliderTag>() != null), Is.True);
        }

        [Test]
        public void Rebuild_LegacySharedMaterialStillRendersBothSidesWhenOverridesAreEmpty()
        {
            RoadSection section = CreateSection("Legacy shared sidewalk material");
            section.sidewalkMaterial = materials[0];

            Assert.That(section.TryRebuild(out string error), Is.True, error);

            MeshRenderer batch = section.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name.StartsWith("__TramaBatch Sidewalk "));
            Assert.That(batch.sharedMaterial, Is.SameAs(materials[0]));
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Left), Is.SameAs(materials[0]));
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Right), Is.SameAs(materials[0]));
        }

        [TestCase(RoadConnectorEnd.Start)]
        [TestCase(RoadConnectorEnd.End)]
        public void ConnectionCreation_InheritsSideMaterialsAndKeepsTheirPhysicalSidesThroughUndoRedo(
            RoadConnectorEnd end)
        {
            RoadSection source = CreateSection("Source with split sidewalk materials");
            source.length = 24f;
            source.leftSidewalkWidth = 1f;
            source.rightSidewalkWidth = 2.5f;
            source.centerLine = CenterLineStyle.None;
            source.laneDividerLines = false;
            source.sidewalkMaterial = materials[0];
            source.leftSidewalkMaterial = materials[1];
            source.rightSidewalkMaterial = materials[2];
            source.transform.SetPositionAndRotation(new Vector3(11f, 2f, -7f), Quaternion.Euler(0f, 37f, 0f));
            RoadConnector selected = source.GetConnector(end);

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, end,
                RoadConnectionCreationType.Straight, out GameObject created, out string reason), Is.True, reason);

            RoadSection added = created.GetComponent<RoadSection>();
            AssertInheritedSideMaterials(added);
            RoadConnector joined = end == RoadConnectorEnd.Start ? added.EndConnector : added.StartConnector;
            Assert.That(Vector3.Distance(joined.Position, selected.Position), Is.LessThan(0.001f));
            Assert.That(Vector3.Angle(joined.Tangent, selected.Tangent), Is.LessThan(0.5f));
            AssertSideBatchOnPhysicalSide(added, materials[1], RoadSectionSide.Left);
            AssertSideBatchOnPhysicalSide(added, materials[2], RoadSectionSide.Right);

            Undo.PerformUndo();
            Assert.That(created == null, Is.True, "Undo should remove the created road and its generated meshes.");
            Undo.PerformRedo();

            RoadSection restored = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Single(section => section != source);
            AssertInheritedSideMaterials(restored);
            AssertSideBatchOnPhysicalSide(restored, materials[1], RoadSectionSide.Left);
            AssertSideBatchOnPhysicalSide(restored, materials[2], RoadSectionSide.Right);
        }

        [Test]
        public void EndCap_UsesTheCorrespondingSideMaterialForEachClosure()
        {
            RoadSection section = CreateSection("Split-material end-cap section");
            section.sidewalkMaterial = materials[0];
            section.leftSidewalkMaterial = materials[1];
            section.rightSidewalkMaterial = materials[2];
            RoadEndCap cap = section.gameObject.AddComponent<RoadEndCap>();
            cap.Section = section;
            cap.End = RoadConnectorEnd.End;

            Assert.That(cap.TryRebuild(out string error), Is.True, error);

            MeshRenderer left = cap.GeneratedRoot.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Left sidewalk end");
            MeshRenderer right = cap.GeneratedRoot.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Right sidewalk end");
            Assert.That(left.sharedMaterial, Is.SameAs(materials[1]));
            Assert.That(right.sharedMaterial, Is.SameAs(materials[2]));
            Assert.That(left.GetComponent<MeshCollider>().sharedMesh,
                Is.SameAs(left.GetComponent<MeshFilter>().sharedMesh));
            Assert.That(right.GetComponent<MeshCollider>().sharedMesh,
                Is.SameAs(right.GetComponent<MeshFilter>().sharedMesh));
        }

        private RoadSection CreateSection(string name)
        {
            var gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, testScene);
            return gameObject.AddComponent<RoadSection>();
        }

        private void AssertInheritedSideMaterials(RoadSection section)
        {
            Assert.That(section.sidewalkMaterial, Is.SameAs(materials[0]));
            Assert.That(section.leftSidewalkMaterial, Is.SameAs(materials[1]));
            Assert.That(section.rightSidewalkMaterial, Is.SameAs(materials[2]));
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Left), Is.SameAs(materials[1]));
            Assert.That(section.GetSidewalkMaterial(RoadSectionSide.Right), Is.SameAs(materials[2]));
        }

        private static void AssertSideBatchOnPhysicalSide(RoadSection section, Material material,
            RoadSectionSide expectedSide)
        {
            MeshRenderer renderer = section.GetComponentsInChildren<MeshRenderer>(true)
                .Single(item => item.sharedMaterial == material &&
                    (item.name == "Left sidewalk" || item.name == "Right sidewalk" ||
                     item.name.StartsWith("__TramaBatch Sidewalk ")));
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Vector3[] vertices = filter.sharedMesh.vertices;
            Vector3 centroid = Vector3.zero;
            foreach (Vector3 vertex in vertices)
                centroid += filter.transform.TransformPoint(vertex);
            centroid /= vertices.Length;

            RoadPathSample middle = section.EvaluatePath(section.PathLength * 0.5f);
            Vector3 leftAxis = Vector3.Cross(middle.Tangent, middle.Normal).normalized;
            float sideOffset = Vector3.Dot(centroid - middle.Position, leftAxis);
            Assert.That(expectedSide == RoadSectionSide.Left ? sideOffset : -sideOffset,
                Is.GreaterThan(0f), "The material should remain on the same physical side of increasing station.");
        }
    }
}
