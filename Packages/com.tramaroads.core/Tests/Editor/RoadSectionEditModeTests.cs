using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadSectionEditModeTests
    {
        private GameObject sectionObject;
        private RoadSection section;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("RoadSection EditMode test");
            section = sectionObject.AddComponent<RoadSection>();
            section.length = 30f;
            section.leftSidewalkWidth = 0f;
            section.rightSidewalkWidth = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);
        }

        [TestCase(1, 5f)]
        [TestCase(2, 5f)]
        [TestCase(3, 4f)]
        public void Rebuild_GeneratesRequestedFiveTenAndTwelveMeterRoadWidths(int lanes, float laneWidth)
        {
            section.laneCount = lanes;
            section.laneWidth = laneWidth;

            section.Rebuild();

            Assert.That(section.RoadWidth, Is.EqualTo(lanes * laneWidth).Within(0.001f));
            Mesh asphalt = FindMesh("Asphalt");
            Assert.That(asphalt, Is.Not.Null);
            Assert.That(asphalt.bounds.size.x, Is.EqualTo(lanes * laneWidth).Within(0.001f));
            Assert.That(asphalt.bounds.size.z, Is.EqualTo(section.length).Within(0.001f));
        }

        [Test]
        public void Rebuild_NormalizesInvalidSerializedProfileConsistently()
        {
            section.laneCount = 0;
            section.laneWidth = -3f;

            section.Rebuild();

            Assert.That(section.EffectiveLaneCount, Is.EqualTo(1));
            Assert.That(section.EffectiveLaneWidth, Is.EqualTo(2f));
            Assert.That(section.RoadWidth, Is.EqualTo(2f).Within(0.001f));
            Assert.That(FindMesh("Asphalt").bounds.size.x, Is.EqualTo(section.RoadWidth).Within(0.001f));
            Assert.That(CountNamedTransforms("Lane divider 1"), Is.Zero);
        }

        [Test]
        public void CircularCurve_SnapsToCompatibleEndAndRejectsProfileMismatchWithoutMoving()
        {
            GameObject previousObject = new GameObject("Previous road");
            try
            {
                RoadSection previous = previousObject.AddComponent<RoadSection>();
                previous.length = 17f;
                previous.laneCount = 2;
                previous.laneWidth = 3f;
                previous.leftSidewalkWidth = 0f;
                previous.rightSidewalkWidth = 0f;
                previousObject.transform.SetPositionAndRotation(new Vector3(3f, 0f, -2f), Quaternion.Euler(0f, 25f, 0f));

                section.shape = RoadSectionShape.CircularCurve;
                section.curveRadius = 18f;
                section.curveAngleDegrees = 55f;
                section.laneCount = 2;
                section.laneWidth = 3f;

                Assert.That(section.TryConnectStartTo(previous, out string reason), Is.True, reason);
                Assert.That(section.ConnectedFrom, Is.SameAs(previous));
                Assert.That(Vector3.Distance(section.StartConnector.Position, previous.EndConnector.Position), Is.LessThan(0.001f));
                Assert.That(Vector3.Dot(section.StartConnector.OutwardDirection, previous.EndConnector.OutwardDirection), Is.LessThan(-0.999f));
                Assert.That(section.PathLength, Is.EqualTo(18f * 55f * Mathf.Deg2Rad).Within(0.001f));

                section.Rebuild();
                Assert.That(FindMesh("Asphalt").vertexCount, Is.GreaterThan(4));

                Vector3 originalStart = section.StartConnector.Position;
                previous.length = 21f;
                previous.Rebuild();
                Assert.That(Vector3.Distance(section.StartConnector.Position, previous.EndConnector.Position), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(section.StartConnector.Position, originalStart), Is.GreaterThan(1f));
                Assert.That(previous.TryConnectStartTo(section, out string cycleReason), Is.False);
                Assert.That(cycleReason, Is.Not.Empty);

                Vector3 positionBeforeRejectedSnap = section.transform.position;
                Quaternion rotationBeforeRejectedSnap = section.transform.rotation;
                section.laneCount = 4;
                Assert.That(section.TrySnapStartTo(previous, out string mismatchReason), Is.False);
                Assert.That(mismatchReason, Is.Not.Empty);
                Assert.That(section.transform.position, Is.EqualTo(positionBeforeRejectedSnap));
                Assert.That(Quaternion.Angle(section.transform.rotation, rotationBeforeRejectedSnap), Is.LessThan(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(previousObject);
            }
        }

        [Test]
        public void SurfacePreview_CombinesWetnessAndDirtWithoutCreatingMaterialInstances()
        {
            section.wetness = 0f;
            section.dirtAmount = 0f;
            section.Rebuild();
            MeshRenderer asphalt = section.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Asphalt");
            Material originalSharedMaterial = asphalt.sharedMaterial;
            var properties = new MaterialPropertyBlock();
            asphalt.GetPropertyBlock(properties);
            float drySmoothness = properties.GetFloat("_Smoothness");
            Color dryColor = properties.GetColor("_BaseColor");

            section.wetness = 0.8f;
            section.dirtAmount = 0.25f;
            section.RefreshSurfacePreview();
            asphalt.GetPropertyBlock(properties);

            Assert.That(asphalt.sharedMaterial, Is.SameAs(originalSharedMaterial));
            Assert.That(properties.GetFloat("_Smoothness"), Is.GreaterThan(drySmoothness));
            Assert.That(properties.GetColor("_BaseColor").grayscale, Is.LessThan(dryColor.grayscale));
        }

        [Test]
        public void Rebuild_AllowsMultipleCrosswalksAndSpeedLimitsAndDisablesEachIndependently()
        {
            section.crosswalks.Add(new CrosswalkFeature { distance = 5f });
            section.crosswalks.Add(new CrosswalkFeature { distance = 20f });
            section.speedLimits.Add(new SpeedLimitFeature { kilometersPerHour = 40, distance = 10f });
            section.speedLimits.Add(new SpeedLimitFeature { kilometersPerHour = 60, distance = 25f });

            section.Rebuild();

            Assert.That(CountNamedTransforms("Crosswalk 0"), Is.GreaterThan(0));
            Assert.That(CountNamedTransforms("Crosswalk 1"), Is.GreaterThan(0));
            Assert.That(CountNamedTransforms("Speed limit 0 (km/h)"), Is.EqualTo(1));
            Assert.That(CountNamedTransforms("Speed limit 1 (km/h)"), Is.EqualTo(1));

            section.crosswalks[0].enabled = false;
            section.Rebuild();

            Assert.That(CountNamedTransforms("Crosswalk 0"), Is.Zero);
            Assert.That(CountNamedTransforms("Crosswalk 1"), Is.GreaterThan(0));
            Assert.That(CountNamedTransforms("Speed limit 0 (km/h)"), Is.EqualTo(1));
            Assert.That(CountNamedTransforms("Speed limit 1 (km/h)"), Is.EqualTo(1));

            section.speedLimits[0].enabled = false;
            section.Rebuild();

            Assert.That(CountNamedTransforms("Crosswalk 1"), Is.GreaterThan(0));
            Assert.That(CountNamedTransforms("Speed limit 0 (km/h)"), Is.Zero);
            Assert.That(CountNamedTransforms("Speed limit 1 (km/h)"), Is.EqualTo(1));
        }

        [Test]
        public void Rebuild_DestroysPreviousGeneratedMeshesAndReplacesGeneratedRoot()
        {
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.centerLine = CenterLineStyle.Dashed;
            section.Rebuild();

            Transform oldRoot = section.transform.Find("__TramaGenerated");
            Mesh[] oldMeshes = FindGeneratedMeshes();
            Assert.That(oldRoot, Is.Not.Null);
            Assert.That(oldMeshes.Length, Is.GreaterThan(0));

            section.length = 42f;
            section.Rebuild();

            Assert.That(oldRoot == null, Is.True, "The old generated hierarchy should be destroyed.");
            Assert.That(FindGeneratedMeshes().Length, Is.GreaterThan(0));
            Assert.That(oldMeshes.All(mesh => mesh == null), Is.True,
                "Meshes owned by the previous generated hierarchy should be destroyed on rebuild.");
        }

        [Test]
        public void EditorJsonRoundTrip_PreservesSerializableRoadAndFeatureSettings()
        {
            section.length = 47.5f;
            section.laneCount = 4;
            section.laneWidth = 3.25f;
            section.leftSidewalkWidth = 2.2f;
            section.rightSidewalkWidth = 3f;
            section.centerLine = CenterLineStyle.DoubleSolid;
            section.centerLineColor = RoadLineColor.White;
            section.laneDividerLines = false;
            section.crosswalks.Add(new CrosswalkFeature
            {
                enabled = false,
                distance = 12.5f,
                depth = 3f,
                stripeWidth = 0.6f,
                stripeGap = 0.4f
            });
            section.speedLimits.Add(new SpeedLimitFeature
            {
                enabled = true,
                kilometersPerHour = 60,
                distance = 31f
            });

            string json = EditorJsonUtility.ToJson(section);
            GameObject restoredObject = new GameObject("Restored RoadSection test");
            try
            {
                RoadSection restored = restoredObject.AddComponent<RoadSection>();
                EditorJsonUtility.FromJsonOverwrite(json, restored);

                Assert.That(restored.length, Is.EqualTo(47.5f).Within(0.001f));
                Assert.That(restored.laneCount, Is.EqualTo(4));
                Assert.That(restored.laneWidth, Is.EqualTo(3.25f).Within(0.001f));
                Assert.That(restored.leftSidewalkWidth, Is.EqualTo(2.2f).Within(0.001f));
                Assert.That(restored.rightSidewalkWidth, Is.EqualTo(3f).Within(0.001f));
                Assert.That(restored.centerLine, Is.EqualTo(CenterLineStyle.DoubleSolid));
                Assert.That(restored.centerLineColor, Is.EqualTo(RoadLineColor.White));
                Assert.That(restored.laneDividerLines, Is.False);

                Assert.That(restored.crosswalks, Has.Count.EqualTo(1));
                Assert.That(restored.crosswalks[0].enabled, Is.False);
                Assert.That(restored.crosswalks[0].distance, Is.EqualTo(12.5f).Within(0.001f));
                Assert.That(restored.crosswalks[0].depth, Is.EqualTo(3f).Within(0.001f));
                Assert.That(restored.crosswalks[0].stripeWidth, Is.EqualTo(0.6f).Within(0.001f));
                Assert.That(restored.crosswalks[0].stripeGap, Is.EqualTo(0.4f).Within(0.001f));

                Assert.That(restored.speedLimits, Has.Count.EqualTo(1));
                Assert.That(restored.speedLimits[0].enabled, Is.True);
                Assert.That(restored.speedLimits[0].kilometersPerHour, Is.EqualTo(60));
                Assert.That(restored.speedLimits[0].distance, Is.EqualTo(31f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(restoredObject);
            }
        }

        private Mesh FindMesh(string objectName)
        {
            return section.GetComponentsInChildren<MeshFilter>(true)
                .Single(filter => filter.name == objectName)
                .sharedMesh;
        }

        private Mesh[] FindGeneratedMeshes()
        {
            return section.GetComponentsInChildren<MeshFilter>(true)
                .Select(filter => filter.sharedMesh)
                .Where(mesh => mesh != null && mesh.name != "Cube" && !AssetDatabase.Contains(mesh))
                .Distinct()
                .ToArray();
        }

        private int CountNamedTransforms(string objectName)
        {
            return section.GetComponentsInChildren<Transform>(true)
                .Count(transform => transform.name == objectName);
        }
    }
}
