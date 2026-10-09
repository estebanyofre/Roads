using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadVfxEditModeTests
    {
        private GameObject roadObject, cameraObject;
        private RoadSection road;
        private RoadVfxController controller;
        private RoadVfxProfile profile;
        private Material material;
        private Camera camera;

        [SetUp]
        public void SetUp()
        {
            roadObject = new GameObject("VFX road");
            road = roadObject.AddComponent<RoadSection>();
            controller = roadObject.AddComponent<RoadVfxController>();
            profile = ScriptableObject.CreateInstance<RoadVfxProfile>();
            material = new Material(Shader.Find("Hidden/Internal-Colored"));
            profile.rippleMaterial = profile.sprayMaterial = profile.dustMaterial = material;
            profile.maximumParticles = 16;
            profile.rainImpactsPerSecond = 1000;
            controller.section = road;
            controller.profile = profile;
            controller.rainfall = 1f;
            cameraObject = new GameObject("VFX camera");
            camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = new Vector3(0, 5, 10);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(roadObject); Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(profile); Object.DestroyImmediate(material);
        }

        [Test]
        public void RainDensityExplainsSparseDefaults_AndHigherRateProducesMoreSimultaneousRipples()
        {
            profile.maximumParticles = 128;
            profile.rainImpactsPerSecond = 12f;
            profile.rippleLifetime = .8f;
            controller.rainfall = road.wetness = road.puddleCoverage = .5f;
            Assert.That(controller.EffectiveRainImpactsPerSecond, Is.EqualTo(1.5f).Within(.0001f));
            Assert.That(controller.EstimatedSteadyStateRainParticles, Is.EqualTo(1.2f).Within(.0001f));
            for (int i = 0; i < 180; i++) controller.Simulate(1f / 60f, camera);
            Assert.That(controller.ActiveRainParticleCount, Is.InRange(1, 2));

            controller.ClearEffects();
            Assert.That(controller.ActiveRainParticleCount, Is.Zero);
            profile.rainImpactsPerSecond = 200f;
            controller.rainfall = 1f; road.wetness = .8f; road.puddleCoverage = .6f;
            Assert.That(controller.EffectiveRainImpactsPerSecond, Is.EqualTo(96f).Within(.0001f));
            Assert.That(controller.EstimatedSteadyStateRainParticles, Is.EqualTo(76.8f).Within(.0001f));
            for (int i = 0; i < 180; i++) controller.Simulate(1f / 60f, camera);
            Assert.That(controller.ActiveRainParticleCount, Is.InRange(73, 78));
            Assert.That(controller.ActiveParticleCount, Is.EqualTo(controller.ActiveRainParticleCount));
        }

        [Test]
        public void RainDensityEstimateHonorsSharedBudgetAndDisabledRain_AndNonFiniteSurfaceValuesDoNotEmit()
        {
            road.wetness = road.puddleCoverage = 1f;
            Assert.That(controller.EstimatedSteadyStateRainParticles, Is.EqualTo(16f));
            profile.rainRipples = false;
            Assert.That(controller.EffectiveRainImpactsPerSecond, Is.Zero);
            Assert.That(controller.EstimatedSteadyStateRainParticles, Is.Zero);
            profile.rainRipples = true;
            road.wetness = float.NaN;
            Assert.That(controller.EffectiveRainImpactsPerSecond, Is.Zero);
            controller.Simulate(.1f, camera);
            Assert.That(controller.ActiveRainParticleCount, Is.Zero);
        }

        [Test]
        public void RainRequiresBothWetnessAndPuddleCoverage_AndRespectsPoolBudget()
        {
            controller.Simulate(0.1f, camera);
            Assert.That(controller.ActiveParticleCount, Is.Zero);
            road.wetness = 1f;
            controller.Simulate(0.1f, camera);
            Assert.That(controller.ActiveParticleCount, Is.Zero);
            road.puddleCoverage = 1f;
            for (int i = 0; i < 30; i++) controller.Simulate(0.1f, camera);
            Assert.That(controller.ActiveParticleCount, Is.GreaterThan(0).And.LessThanOrEqualTo(16));
            Assert.That(controller.GetComponentsInChildren<MeshRenderer>().Length, Is.EqualTo(1));
            Assert.That(controller.GetComponentsInChildren<Collider>().Length, Is.Zero);
        }

        [Test]
        public void RoofColliderSuppressesRainWithoutEditingTheRoadOrTerrain()
        {
            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                roof.transform.position = new Vector3(0f, 3f, road.PathLength * 0.5f);
                roof.transform.localScale = new Vector3(road.RoadWidth + 2f, 0.5f, road.PathLength + 2f);
                Physics.SyncTransforms();
                road.wetness = road.puddleCoverage = 1f;
                controller.Simulate(0.1f, camera);
                Assert.That(controller.ActiveParticleCount, Is.Zero);
                profile.checkRainOcclusion = false;
                controller.Simulate(0.1f, camera);
                Assert.That(controller.ActiveParticleCount, Is.GreaterThan(0));
            }
            finally { Object.DestroyImmediate(roof); }
        }

        [Test]
        public void FarCameraStopsRainAndExistingEffectsExpire()
        {
            road.wetness = road.puddleCoverage = 1f;
            controller.Simulate(0.1f, camera);
            Assert.That(controller.ActiveParticleCount, Is.GreaterThan(0));
            camera.transform.position = new Vector3(1000, 1000, 1000);
            for (int i = 0; i < 30; i++) controller.Simulate(0.1f, camera);
            Assert.That(controller.ActiveParticleCount, Is.Zero);
            Assert.That(controller.GetComponentInChildren<MeshRenderer>().enabled, Is.False);
        }

        [Test]
        public void WheelContactsRequireValidRoadStationSpeedAndSurface_AndThrottlePerWheel()
        {
            Assert.That(controller.EmitWheelContact(1, 10f, 1f, Vector3.forward * 10f), Is.False);
            road.wetness = 1f;
            Assert.That(controller.EmitWheelContact(1, float.NaN, 1f, Vector3.forward * 10f), Is.False);
            Assert.That(controller.EmitWheelContact(1, 10f, 100f, Vector3.forward * 10f), Is.False);
            Assert.That(controller.EmitWheelContact(1, 10f, 1f, Vector3.zero), Is.False);
            Assert.That(controller.EmitWheelContact(1, 10f, 1f, Vector3.forward * 10f), Is.True);
            Assert.That(controller.EmitWheelContact(1, 10f, 1f, Vector3.forward * 10f), Is.False);
            controller.Simulate(0.1f, camera);
            Assert.That(controller.EmitWheelContact(1, 10f, 1f, Vector3.forward * 10f), Is.True);
        }

        [Test]
        public void SaturatedWheelMapReleasesExpiredIds_AndDryDirtProducesDust()
        {
            road.dirtAmount = 1f;
            profile.maximumParticles = 512;
            for (int i = 0; i < 256; i++)
                Assert.That(controller.EmitWheelContact(i, 10f, 0f, Vector3.forward * 8f), Is.True);
            Assert.That(controller.EmitWheelContact(300, 10f, 0f, Vector3.forward * 8f), Is.False);
            controller.Simulate(0.1f, camera);
            Assert.That(controller.EmitWheelContact(300, 10f, 0f, Vector3.forward * 8f), Is.True);
            Assert.That(controller.ActiveParticleCount, Is.LessThanOrEqualTo(512));
        }

        [Test]
        public void InvalidProfileDoesNotCreateEffectObjects_AndClearEmptiesThePool()
        {
            profile.rippleMaterial = null;
            Assert.That(controller.TryInitialize(out string reason), Is.False);
            Assert.That(reason, Does.Contain("materials"));
            Assert.That(road.transform.Find("__TramaRoadVfx"), Is.Null);
            profile.rippleMaterial = material;
            road.wetness = road.puddleCoverage = 1f;
            controller.Simulate(0.1f, camera);
            controller.ClearEffects();
            Assert.That(controller.ActiveParticleCount, Is.Zero);
            Assert.That(controller.GetComponentInChildren<MeshRenderer>().enabled, Is.False);
        }

        [Test]
        public void RipplesShareNonReadablePuddleMaskAndPhysicalTilingOnCurvedElevatedRoad()
        {
            RoadSurfaceProfile surface = ScriptableObject.CreateInstance<RoadSurfaceProfile>();
            Texture2D mask = new Texture2D(4, 4);
            mask.Apply(false, true);
            try
            {
                var serialized = new UnityEditor.SerializedObject(surface);
                serialized.FindProperty("puddleMask").objectReferenceValue = mask;
                serialized.FindProperty("tileSizeMeters").vector2Value = new Vector2(2, 4);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                road.surfaceProfile = surface;
                road.shape = RoadSectionShape.CircularCurve;
                road.curveRadius = 35f;
                road.curveAngleDegrees = 45f;
                road.transform.rotation = Quaternion.Euler(0, 28, 0);
                road.verticalProfile.keys.Add(new RoadVerticalKey { station = 0, elevation = 0 });
                road.verticalProfile.keys.Add(new RoadVerticalKey { station = road.PathLength, elevation = 1 });
                road.wetness = .8f; road.puddleCoverage = .7f;
                Assert.That(controller.TryInitialize(out string reason), Is.True, reason);
                controller.Simulate(.1f, camera);
                var renderer = controller.GetComponentInChildren<MeshRenderer>();
                var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block);
                Assert.That(block.GetTexture("_TramaPuddleMask"), Is.SameAs(mask));
                Assert.That(block.GetVector("_TramaVfxTileMeters"), Is.EqualTo(new Vector4(2, 4, 0, 0)));
                Assert.That(block.GetFloat("_TramaPuddleCoverage"), Is.EqualTo(.56f).Within(.0001f));
                Mesh mesh = controller.GetComponentInChildren<MeshFilter>().sharedMesh;
                Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount).And.GreaterThan(0));
                foreach (Vector2 value in mesh.uv2)
                    Assert.That(float.IsNaN(value.x) || float.IsNaN(value.y) || float.IsInfinity(value.x) ||
                        float.IsInfinity(value.y), Is.False);
            }
            finally { Object.DestroyImmediate(surface); Object.DestroyImmediate(mask); }
        }

        [Test]
        public void InvalidStepDoesNotAllocate_AndDisablingReleasesPreviewResources()
        {
            controller.Simulate(float.NaN, camera);
            Assert.That(road.transform.Find("__TramaRoadVfx"), Is.Null);
            controller.Simulate(0.1f, camera);
            Assert.That(road.transform.Find("__TramaRoadVfx"), Is.Not.Null);
            controller.enabled = false;
            Assert.That(road.transform.Find("__TramaRoadVfx"), Is.Null);
        }
    }
}
