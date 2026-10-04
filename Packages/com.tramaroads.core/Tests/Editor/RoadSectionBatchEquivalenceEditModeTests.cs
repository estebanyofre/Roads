using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadSectionBatchEquivalenceEditModeTests
    {
        private GameObject sectionObject;
        private RoadSection section;
        private Material[] materials;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("RoadSection batch equivalence test");
            section = sectionObject.AddComponent<RoadSection>();

            Shader shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null, "The built-in sprite shader is needed to create test materials.");
            materials = Enumerable.Range(0, 7)
                .Select(index => new Material(shader) { name = "Batch equivalence test material " + index })
                .ToArray();

            section.asphaltMaterial = materials[0];
            section.sidewalkMaterial = materials[1];
            section.curbMaterial = materials[2];
            section.whiteMarkingMaterial = materials[3];
            section.yellowMarkingMaterial = materials[4];
            section.signBorderMaterial = materials[5];
            section.signTextMaterial = materials[6];
        }

        [TearDown]
        public void TearDown()
        {
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);

            if (materials == null)
                return;

            foreach (Material material in materials)
            {
                if (material != null)
                    Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void Rebuild_CurvedMarkingBatchesPreserveBoundsAndGeometryForBothTurnDirections()
        {
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 24f;
            section.laneCount = 2;
            section.leftSidewalkWidth = 0f;
            section.rightSidewalkWidth = 0f;
            section.centerLine = CenterLineStyle.Dashed;
            section.laneDividerLines = false;

            foreach (float angle in new[] { 52f, -52f })
            {
                section.curveAngleDegrees = angle;
                section.Rebuild();

                MeshFilter[] sourceFilters = section.GetComponentsInChildren<MeshFilter>(true)
                    .Where(filter => filter.name == "Center dash")
                    .ToArray();
                Assert.That(sourceFilters.Length, Is.GreaterThan(1),
                    "Each curve direction should produce several source dash meshes.");

                MeshFilter batchFilter = FindBatchFilter("Marking", materials[4]);
                Assert.That(batchFilter.sharedMesh, Is.Not.Null);
                Assert.That(batchFilter.sharedMesh.vertexCount, Is.GreaterThan(0));
                Assert.That(batchFilter.sharedMesh.triangles.Length, Is.GreaterThan(0));
                Assert.That(batchFilter.sharedMesh.bounds.size.sqrMagnitude, Is.GreaterThan(0f));

                AssertEquivalentGeometry(batchFilter, sourceFilters,
                    section.transform.Find("__TramaGenerated"));

                Vector3[] normals = batchFilter.sharedMesh.normals;
                Assert.That(normals, Is.Not.Empty);
                foreach (Vector3 normal in normals)
                    Assert.That(normal.y, Is.GreaterThan(0.99f),
                        "Curved road markings must keep their upward-facing winding.");
            }
        }

        [Test]
        public void Rebuild_SignageBatchAppliesNestedSignAndPrimitiveTransforms()
        {
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 25f;
            section.curveAngleDegrees = 58f;
            section.leftSidewalkWidth = 0f;
            section.rightSidewalkWidth = 0f;
            section.speedLimits.Add(new SpeedLimitFeature
            {
                kilometersPerHour = 88,
                distance = 15f
            });

            section.Rebuild();

            Transform sign = section.GetComponentsInChildren<Transform>(true)
                .Single(item => item.name == "Speed limit 0 (km/h)");
            Assert.That(sign.localPosition.sqrMagnitude, Is.GreaterThan(1f));
            Assert.That(Quaternion.Angle(sign.localRotation, Quaternion.identity), Is.GreaterThan(1f));

            MeshFilter[] sourceFilters = sign.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.name.StartsWith("Digit ", StringComparison.Ordinal))
                .ToArray();
            Assert.That(sourceFilters.Length, Is.GreaterThan(1),
                "The two-digit sign should provide multiple nested text meshes to combine.");

            MeshFilter batchFilter = FindBatchFilter("Signage", materials[6]);
            Assert.That(batchFilter.sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(batchFilter.sharedMesh.triangles.Length, Is.GreaterThan(0));
            Assert.That(batchFilter.sharedMesh.bounds.size.sqrMagnitude, Is.GreaterThan(0f));

            AssertEquivalentGeometry(batchFilter, sourceFilters,
                section.transform.Find("__TramaGenerated"));
        }

        [Test]
        public void Rebuild_LeavesAsphaltWithItsPropertyBlockOutsideTheVisualBatches()
        {
            section.wetness = 0.75f;
            section.dirtAmount = 0.2f;
            section.centerLine = CenterLineStyle.Dashed;
            section.Rebuild();

            MeshRenderer asphalt = section.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Asphalt");
            Assert.That(asphalt.sharedMaterial, Is.SameAs(materials[0]));
            Assert.That(asphalt.HasPropertyBlock(), Is.True,
                "The asphalt surface preview should keep its per-renderer surface overrides.");

            MeshRenderer[] batchRenderers = section.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.name.StartsWith("__TramaBatch ", StringComparison.Ordinal))
                .ToArray();
            Assert.That(batchRenderers.Any(renderer => renderer.sharedMaterial == materials[0]), Is.False,
                "The asphalt renderer and its property block should remain separate from visual batches.");
        }

        private MeshFilter FindBatchFilter(string category, Material material)
        {
            return section.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.sharedMaterial == material)
                .Where(renderer => renderer.name.StartsWith("__TramaBatch " + category + " ", StringComparison.Ordinal))
                .Select(renderer => renderer.GetComponent<MeshFilter>())
                .Single();
        }

        private static void AssertEquivalentGeometry(MeshFilter batchFilter,
            IReadOnlyList<MeshFilter> sourceFilters, Transform generatedRoot)
        {
            Assert.That(generatedRoot, Is.Not.Null);
            var expectedVertices = new List<Vector3>();
            int expectedIndexCount = 0;
            Matrix4x4 worldToRoot = generatedRoot.worldToLocalMatrix;

            foreach (MeshFilter sourceFilter in sourceFilters)
            {
                Mesh sourceMesh = sourceFilter.sharedMesh;
                Assert.That(sourceMesh, Is.Not.Null);
                Matrix4x4 sourceToRoot = worldToRoot * sourceFilter.transform.localToWorldMatrix;
                foreach (Vector3 vertex in sourceMesh.vertices)
                    expectedVertices.Add(sourceToRoot.MultiplyPoint3x4(vertex));
                expectedIndexCount += sourceMesh.triangles.Length;
            }

            Mesh batchMesh = batchFilter.sharedMesh;
            Matrix4x4 batchToRoot = worldToRoot * batchFilter.transform.localToWorldMatrix;
            Vector3[] actualVertices = batchMesh.vertices
                .Select(batchToRoot.MultiplyPoint3x4)
                .ToArray();
            Assert.That(actualVertices.Length, Is.EqualTo(expectedVertices.Count),
                "Combining must retain every source vertex.");
            Assert.That(batchMesh.triangles.Length, Is.EqualTo(expectedIndexCount),
                "Combining must retain every source triangle index.");

            var unmatched = new List<Vector3>(actualVertices);
            foreach (Vector3 expected in expectedVertices)
            {
                int match = unmatched.FindIndex(actual => Vector3.Distance(actual, expected) <= 0.002f);
                Assert.That(match, Is.GreaterThanOrEqualTo(0),
                    "The combined mesh must contain every source vertex after its nested transform.");
                unmatched.RemoveAt(match);
            }
            Assert.That(unmatched, Is.Empty, "The combined mesh must not add unexpected vertices.");

            Bounds expectedBounds = new Bounds(expectedVertices[0], Vector3.zero);
            foreach (Vector3 vertex in expectedVertices)
                expectedBounds.Encapsulate(vertex);

            Bounds actualBounds = batchMesh.bounds;
            Assert.That(Vector3.Distance(actualBounds.center, expectedBounds.center), Is.LessThan(0.002f));
            Assert.That(Vector3.Distance(actualBounds.size, expectedBounds.size), Is.LessThan(0.002f));
        }
    }
}
