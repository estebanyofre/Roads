using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadColliderEditModeTests
    {
        private GameObject sectionObject;
        private RoadSection section;
        private RoadColliderSettings settings;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("Road collider edit mode test");
            section = sectionObject.AddComponent<RoadSection>();
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 2f;
            settings = sectionObject.AddComponent<RoadColliderSettings>();
        }

        [TearDown]
        public void TearDown()
        {
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);
        }

        [Test]
        public void Rebuild_GeneratesCollidersFromRoadSidewalkAndCurbMeshesOnly()
        {
            section.centerLine = CenterLineStyle.Dashed;
            section.crosswalks.Add(new CrosswalkFeature { distance = 8f });
            section.speedLimits.Add(new SpeedLimitFeature { distance = 16f });
            section.Rebuild();

            Assert.That(RoadColliderUtility.TryRebuild(settings, out int generatedCount, out string message), Is.True, message);
            Assert.That(generatedCount, Is.EqualTo(5));

            AssertColliderMatchesMesh("Asphalt");
            AssertColliderMatchesMesh("Left sidewalk");
            AssertColliderMatchesMesh("Right sidewalk");
            AssertColliderMatchesMesh("Left curb");
            AssertColliderMatchesMesh("Right curb");
            Assert.That(FindFilters("Center dash").All(filter => filter.GetComponent<MeshCollider>() == null), Is.True);
            Assert.That(FindFilters("Crosswalk 0").All(filter => filter.GetComponent<MeshCollider>() == null), Is.True);
            Assert.That(section.GetComponentsInChildren<MeshCollider>(true), Has.Length.EqualTo(5));
        }

        [Test]
        public void Rebuild_IsIdempotentAndSelectiveSettingsRemoveDisabledSurfaceColliders()
        {
            section.Rebuild();
            Assert.That(RoadColliderUtility.TryRebuild(settings, out int initialCount, out string initialMessage), Is.True, initialMessage);
            MeshCollider asphalt = FindFilter("Asphalt").GetComponent<MeshCollider>();
            Assert.That(asphalt, Is.Not.Null);

            Assert.That(RoadColliderUtility.TryRebuild(settings, out int repeatedCount, out string repeatedMessage), Is.True, repeatedMessage);
            Assert.That(repeatedCount, Is.EqualTo(initialCount));
            Assert.That(FindFilter("Asphalt").GetComponent<MeshCollider>(), Is.SameAs(asphalt));
            Assert.That(FindFilter("Asphalt").GetComponents<MeshCollider>(), Has.Length.EqualTo(1));

            settings.includeSidewalks = false;
            settings.includeCurbs = false;
            Assert.That(RoadColliderUtility.TryRebuild(settings, out int roadOnlyCount, out string roadOnlyMessage), Is.True, roadOnlyMessage);
            Assert.That(roadOnlyCount, Is.EqualTo(1));
            Assert.That(FindFilter("Asphalt").GetComponent<MeshCollider>(), Is.SameAs(asphalt));
            Assert.That(FindFilter("Left sidewalk").GetComponent<MeshCollider>(), Is.Null);
            Assert.That(FindFilter("Right sidewalk").GetComponent<MeshCollider>(), Is.Null);
            Assert.That(FindFilter("Left curb").GetComponent<MeshCollider>(), Is.Null);
            Assert.That(FindFilter("Right curb").GetComponent<MeshCollider>(), Is.Null);

            settings.includeRoadSurface = false;
            Assert.That(RoadColliderUtility.TryRebuild(settings, out int disabledCount, out string disabledMessage), Is.True, disabledMessage);
            Assert.That(disabledCount, Is.Zero);
            Assert.That(section.GetComponentsInChildren<RoadGeneratedColliderTag>(true), Is.Empty);
            Assert.That(section.GetComponentsInChildren<MeshCollider>(true), Is.Empty);
        }

        [Test]
        public void Clear_RemovesOnlyUtilityOwnedColliders()
        {
            section.Rebuild();
            Assert.That(RoadColliderUtility.TryRebuild(settings, out _, out string message), Is.True, message);
            GameObject asphaltObject = FindFilter("Asphalt").gameObject;
            MeshCollider generated = asphaltObject.GetComponent<MeshCollider>();
            RoadGeneratedColliderTag tag = asphaltObject.GetComponent<RoadGeneratedColliderTag>();
            Assert.That(generated, Is.Not.Null);
            Assert.That(tag, Is.Not.Null);

            int removed = RoadColliderUtility.Clear(settings);

            Assert.That(removed, Is.EqualTo(5));
            Assert.That(section.GetComponentsInChildren<MeshCollider>(true), Is.Empty);
            Assert.That(section.GetComponentsInChildren<RoadGeneratedColliderTag>(true), Is.Empty);
        }

        [Test]
        public void Rebuild_CurvedCurbColliderUsesTheGeneratedCurvedCurbMesh()
        {
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 20f;
            section.curveAngleDegrees = -55f;
            section.Rebuild();

            Assert.That(RoadColliderUtility.TryRebuild(settings, out int generatedCount, out string message), Is.True, message);
            Assert.That(generatedCount, Is.EqualTo(5));
            AssertColliderMatchesMesh("Asphalt");
            AssertColliderMatchesMesh("Left sidewalk");
            AssertColliderMatchesMesh("Left curb");
            Assert.That(FindFilter("Left curb").sharedMesh.vertexCount, Is.GreaterThan(8));
        }

        private MeshFilter FindFilter(string name)
        {
            return section.GetComponentsInChildren<MeshFilter>(true).Single(filter => filter.name == name);
        }

        private MeshFilter[] FindFilters(string name)
        {
            return section.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.name == name).ToArray();
        }

        private void AssertColliderMatchesMesh(string name)
        {
            MeshFilter filter = FindFilter(name);
            MeshCollider collider = filter.GetComponent<MeshCollider>();
            Assert.That(collider, Is.Not.Null, name + " collider is missing.");
            Assert.That(collider.sharedMesh, Is.SameAs(filter.sharedMesh), name + " collider must reuse its visual mesh.");
            Assert.That(collider.convex, Is.False, name + " collider is intended for static environment geometry.");
            Assert.That(collider.isTrigger, Is.False);
        }
    }
}
