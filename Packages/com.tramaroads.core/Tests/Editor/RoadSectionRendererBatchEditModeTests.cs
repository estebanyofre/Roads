using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadSectionRendererBatchEditModeTests
    {
        private GameObject sectionObject;
        private RoadSection section;
        private Material[] materials;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("RoadSection renderer batching test");
            section = sectionObject.AddComponent<RoadSection>();
            Shader shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null, "The built-in sprite shader is needed to create test materials.");

            materials = Enumerable.Range(0, 7)
                .Select(index => new Material(shader) { name = "Renderer batching test material " + index })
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
        public void Rebuild_BatchesDetailedGeometryAndRetainsSemanticSourceMeshes()
        {
            section.laneCount = 4;
            section.centerLine = CenterLineStyle.Dashed;
            section.crosswalks.Add(new CrosswalkFeature { distance = 6f });
            section.crosswalks.Add(new CrosswalkFeature { distance = 19f });
            section.speedLimits.Add(new SpeedLimitFeature { kilometersPerHour = 40, distance = 12f });

            section.Rebuild();

            MeshRenderer[] renderers = section.GetComponentsInChildren<MeshRenderer>(true);
            MeshFilter[] filters = section.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(renderers.Length, Is.LessThanOrEqualTo(9),
                "The generated section should draw one batch per surface/marking/sign material group.");
            Assert.That(renderers.Length, Is.LessThan(filters.Length),
                "Detailed source meshes should share fewer renderers than there are source filters.");
            Assert.That(renderers.Single(renderer => renderer.name == "Asphalt").sharedMaterial,
                Is.SameAs(materials[0]), "The asphalt surface remains separate for its wetness property block.");
            Assert.That(filters.All(filter => filter.sharedMesh != null), Is.True,
                "Source filters remain available for semantic checks and collider generation.");
            Assert.That(filters.Any(filter => filter.name == "Center dash"), Is.True);
            Assert.That(filters.Where(filter => filter.name == "Center dash")
                .All(filter => filter.GetComponent<MeshRenderer>() == null), Is.True,
                "The clipped source meshes remain, while their individual renderers are replaced by a batch.");
            Assert.That(section.GetComponentsInChildren<Transform>(true).Count(item => item.name == "Crosswalk 0"),
                Is.GreaterThan(0));
            Assert.That(section.GetComponentsInChildren<Transform>(true).Count(item => item.name == "Crosswalk 1"),
                Is.GreaterThan(0));
            Assert.That(section.GetComponentsInChildren<Transform>(true)
                .Count(item => item.name == "Speed limit 0 (km/h)"), Is.EqualTo(1));
        }
    }
}
