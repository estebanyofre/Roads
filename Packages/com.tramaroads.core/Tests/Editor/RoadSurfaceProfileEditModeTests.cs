using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadSurfaceProfileEditModeTests
    {
        private RoadSurfaceProfile profile;
        private GameObject rendererObject;
        private Material sharedMaterial;
        private Texture2D baseColorMap;
        private Texture2D normalMap;
        private Texture2D maskMap;
        private Texture2D puddleMask;

        [SetUp]
        public void SetUp()
        {
            profile = ScriptableObject.CreateInstance<RoadSurfaceProfile>();
        }

        [TearDown]
        public void TearDown()
        {
            if (rendererObject != null)
                Object.DestroyImmediate(rendererObject);
            if (sharedMaterial != null)
                Object.DestroyImmediate(sharedMaterial);
            if (baseColorMap != null)
                Object.DestroyImmediate(baseColorMap);
            if (normalMap != null)
                Object.DestroyImmediate(normalMap);
            if (maskMap != null)
                Object.DestroyImmediate(maskMap);
            if (puddleMask != null)
                Object.DestroyImmediate(puddleMask);
            if (profile != null)
                Object.DestroyImmediate(profile);
        }

        [Test]
        public void TryValidate_DefaultProfileIsValid()
        {
            Assert.That(profile.TryValidate(out string error), Is.True, error);
            Assert.That(error, Is.Empty);
        }

        [Test]
        public void TryValidate_RejectsNonPositivePhysicalTileSize()
        {
            SetSerializedVector2("tileSizeMeters", new Vector2(0f, 3f));

            Assert.That(profile.TryValidate(out string error), Is.False);
            Assert.That(error, Does.Contain("repeat size"));
        }

        [Test]
        public void TryValidate_RejectsOutOfRangeWetAndDirtParameters()
        {
            SetSerializedFloat("wetEffectStrength", 1.01f);

            Assert.That(profile.TryValidate(out string error), Is.False);
            Assert.That(error, Does.Contain("wet/dirt response"));
        }

        [Test]
        public void Evaluate_ClampsStateAndCombinesWetnessWithDirt()
        {
            var dryState = new RoadSurfaceState(-2f, float.NaN);
            Assert.That(dryState.Wetness, Is.Zero);
            Assert.That(dryState.DirtAmount, Is.Zero);

            profile.Evaluate(dryState, out Color dryColor, out float drySmoothness, out float dryNormalStrength);
            Assert.That(dryColor, Is.EqualTo(profile.DryColor));
            Assert.That(drySmoothness, Is.EqualTo(profile.DrySmoothness).Within(0.0001f));
            Assert.That(dryNormalStrength, Is.EqualTo(profile.NormalStrength).Within(0.0001f));

            var wetAndDirtyState = new RoadSurfaceState(1f, 1f);
            profile.Evaluate(wetAndDirtyState, out Color combinedColor, out float combinedSmoothness,
                out float combinedNormalStrength);

            const float dirtNormalTargetMultiplier = 0.8f;
            const float wetNormalMultiplier = 0.65f;
            Color defaultDirtColor = new Color(0.40f, 0.30f, 0.19f, 1f);
            Color expectedColor = Color.Lerp(profile.WetColor, defaultDirtColor, profile.DirtEffectStrength);
            float expectedSmoothness = Mathf.Lerp(profile.WetSmoothness, profile.DirtSmoothness,
                profile.DirtEffectStrength);

            Assert.That(combinedColor, Is.EqualTo(expectedColor));
            Assert.That(combinedSmoothness, Is.EqualTo(expectedSmoothness).Within(0.0001f));
            float evaluatedDirtNormalMultiplier = Mathf.Lerp(1f, dirtNormalTargetMultiplier,
                profile.DirtEffectStrength);
            Assert.That(combinedNormalStrength, Is.EqualTo(profile.NormalStrength * wetNormalMultiplier *
                evaluatedDirtNormalMultiplier).Within(0.0001f));
        }

        [Test]
        public void TryApply_UrpLitUsesPropertyBlockAndLeavesSharedMaterialUnchanged()
        {
            // Preserve this historical test ID while exercising the active pipeline's aliases.
            bool hdrp = IsHdrp;
            Shader shader = Shader.Find(hdrp ? "HDRP/Lit" : "Universal Render Pipeline/Lit");
            Assert.That(shader, Is.Not.Null, "The test project must include the active pipeline's Lit shader.");
            string baseProperty = hdrp ? "_BaseColorMap" : "_BaseMap";
            string normalProperty = hdrp ? "_NormalMap" : "_BumpMap";
            string maskProperty = hdrp ? "_MaskMap" : "_MetallicGlossMap";
            string aoProperty = hdrp ? "_MaskMap" : "_OcclusionMap";

            sharedMaterial = new Material(shader);
            Assert.That(sharedMaterial.HasProperty("_BaseColor"), Is.True);
            Assert.That(sharedMaterial.HasProperty(baseProperty), Is.True);
            Assert.That(sharedMaterial.HasProperty(normalProperty), Is.True);
            Assert.That(sharedMaterial.HasProperty(maskProperty), Is.True);
            Assert.That(sharedMaterial.HasProperty(aoProperty), Is.True);
            Assert.That(sharedMaterial.HasProperty("_Smoothness"), Is.True);

            Color originalMaterialColor = new Color(0.12f, 0.24f, 0.36f, 1f);
            const float originalSmoothness = 0.11f;
            sharedMaterial.SetColor("_BaseColor", originalMaterialColor);
            sharedMaterial.SetFloat("_Smoothness", originalSmoothness);

            rendererObject = new GameObject("Road surface profile test renderer");
            MeshRenderer renderer = rendererObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sharedMaterial;

            baseColorMap = CreateTestTexture("Base color test texture");
            normalMap = CreateTestTexture("Normal test texture");
            maskMap = CreateTestTexture("Mask test texture");
            Color expectedProfileColor = new Color(0.22f, 0.33f, 0.44f, 1f);
            const float expectedProfileSmoothness = 0.37f;
            SetSerializedTexture("baseColorMap", baseColorMap);
            SetSerializedTexture("normalMap", normalMap);
            SetSerializedTexture("maskMap", maskMap);
            SetSerializedVector2("tileSizeMeters", new Vector2(4f, 2f));
            SetSerializedColor("dryColor", expectedProfileColor);
            SetSerializedFloat("drySmoothness", expectedProfileSmoothness);

            var block = new MaterialPropertyBlock();
            bool applied = profile.TryApply(renderer, new RoadSurfaceState(0f, 0f),
                new Vector2(0.5f, 0.25f), block,
                RoadSurfacePropertyBlockMode.ReplaceExisting, out string error);

            Assert.That(applied, Is.True, error);
            Assert.That(renderer.sharedMaterial, Is.SameAs(sharedMaterial));
            Assert.That(Vector4.Distance(sharedMaterial.GetColor("_BaseColor"), originalMaterialColor),
                Is.LessThan(0.0001f));
            Assert.That(sharedMaterial.GetFloat("_Smoothness"), Is.EqualTo(originalSmoothness).Within(0.0001f));

            var appliedBlock = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(appliedBlock);
            Assert.That(appliedBlock.GetTexture(Shader.PropertyToID(baseProperty)), Is.SameAs(baseColorMap));
            Assert.That(appliedBlock.GetTexture(Shader.PropertyToID(normalProperty)), Is.SameAs(normalMap));
            Assert.That(appliedBlock.GetTexture(Shader.PropertyToID(maskProperty)), Is.SameAs(maskMap));
            Assert.That(appliedBlock.GetTexture(Shader.PropertyToID(aoProperty)), Is.SameAs(maskMap));
            Assert.That(Vector4.Distance(appliedBlock.GetColor(Shader.PropertyToID("_BaseColor")),
                expectedProfileColor), Is.LessThan(0.0001f));
            Assert.That(appliedBlock.GetFloat(Shader.PropertyToID("_Smoothness")),
                Is.EqualTo(expectedProfileSmoothness).Within(0.0001f));

            Vector4 baseMapScale = appliedBlock.GetVector(Shader.PropertyToID(baseProperty + "_ST"));
            Assert.That(baseMapScale.x, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(baseMapScale.y, Is.EqualTo(2f).Within(0.0001f));
        }

        [Test]
        public void RoadSection_RebuildAppliesSharedProfileWithoutCloningMaterial()
        {
            Shader shader = SurfaceShader;
            Assert.That(shader, Is.Not.Null, "The test project must include the active Trama Roads surface shader.");

            sharedMaterial = new Material(shader);
            Color materialColor = new Color(0.18f, 0.19f, 0.2f, 1f);
            sharedMaterial.SetColor("_BaseColor", materialColor);
            rendererObject = new GameObject("Road section surface profile integration test");
            RoadSection section = rendererObject.AddComponent<RoadSection>();
            section.asphaltMaterial = sharedMaterial;
            section.surfaceProfile = profile;
            section.wetness = 0.8f;
            section.dirtAmount = 0.25f;
            section.puddleCoverage = 0.75f;
            puddleMask = CreateTestTexture("Puddle mask test texture");
            SetSerializedTexture("puddleMask", puddleMask);

            section.Rebuild();

            MeshRenderer asphalt = section.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Asphalt");
            Assert.That(asphalt.sharedMaterial, Is.SameAs(sharedMaterial));
            Assert.That(asphalt.HasPropertyBlock(), Is.True);

            profile.Evaluate(new RoadSurfaceState(section.wetness, section.dirtAmount),
                out Color expectedColor, out float expectedSmoothness, out _);
            var appliedBlock = new MaterialPropertyBlock();
            asphalt.GetPropertyBlock(appliedBlock);
            Assert.That(Vector4.Distance(appliedBlock.GetColor(Shader.PropertyToID("_BaseColor")), expectedColor),
                Is.LessThan(0.0001f));
            Assert.That(appliedBlock.GetFloat(Shader.PropertyToID("_Smoothness")),
                Is.EqualTo(expectedSmoothness).Within(0.0001f));
            Assert.That(appliedBlock.GetTexture(Shader.PropertyToID("_TramaPuddleMask")),
                Is.SameAs(puddleMask));
            Assert.That(appliedBlock.GetFloat(Shader.PropertyToID("_TramaPuddleCoverage")),
                Is.EqualTo(0.6f).Within(0.0001f),
                "Puddle coverage must be scaled by wetness so a dry road cannot retain puddles.");
            Assert.That(Vector4.Distance(
                    appliedBlock.GetColor(Shader.PropertyToID("_TramaPuddleReflectionTint")),
                    profile.PuddleReflectionTint), Is.LessThan(0.0001f));
            Assert.That(appliedBlock.GetFloat(Shader.PropertyToID("_TramaPuddleReflectionStrength")),
                Is.EqualTo(profile.PuddleReflectionStrength).Within(0.0001f));
            Assert.That(Vector4.Distance(sharedMaterial.GetColor("_BaseColor"), materialColor),
                Is.LessThan(0.0001f));
        }

        [Test]
        public void RoadSurfaceState_ClampsPuddlesAndDrynessSuppressesEffectiveCoverage()
        {
            var clamped = new RoadSurfaceState(2f, 0f, float.PositiveInfinity);
            Assert.That(clamped.Wetness, Is.EqualTo(1f));
            Assert.That(clamped.PuddleCoverage, Is.Zero);

            Shader shader = SurfaceShader;
            Assert.That(shader, Is.Not.Null);
            sharedMaterial = new Material(shader);
            rendererObject = new GameObject("Puddle state test renderer");
            MeshRenderer renderer = rendererObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sharedMaterial;
            puddleMask = CreateTestTexture("Puddle state mask");
            SetSerializedTexture("puddleMask", puddleMask);

            var block = new MaterialPropertyBlock();
            Assert.That(profile.TryApply(renderer, new RoadSurfaceState(0f, 0f, 1f),
                new Vector2(1f / 3f, 1f / 3f), block,
                RoadSurfacePropertyBlockMode.ReplaceExisting, out string error), Is.True, error);
            var appliedBlock = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(appliedBlock);
            Assert.That(appliedBlock.GetFloat(Shader.PropertyToID("_TramaPuddleCoverage")), Is.Zero);
        }

        private void SetSerializedFloat(string propertyName, float value)
        {
            SerializedObject serializedProfile = new SerializedObject(profile);
            SerializedProperty property = serializedProfile.FindProperty(propertyName);
            Assert.That(property, Is.Not.Null, "Missing serialized profile field: " + propertyName);
            property.floatValue = value;
            serializedProfile.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetSerializedVector2(string propertyName, Vector2 value)
        {
            SerializedObject serializedProfile = new SerializedObject(profile);
            SerializedProperty property = serializedProfile.FindProperty(propertyName);
            Assert.That(property, Is.Not.Null, "Missing serialized profile field: " + propertyName);
            property.vector2Value = value;
            serializedProfile.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetSerializedColor(string propertyName, Color value)
        {
            SerializedObject serializedProfile = new SerializedObject(profile);
            SerializedProperty property = serializedProfile.FindProperty(propertyName);
            Assert.That(property, Is.Not.Null, "Missing serialized profile field: " + propertyName);
            property.colorValue = value;
            serializedProfile.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetSerializedTexture(string propertyName, Texture2D value)
        {
            SerializedObject serializedProfile = new SerializedObject(profile);
            SerializedProperty property = serializedProfile.FindProperty(propertyName);
            Assert.That(property, Is.Not.Null, "Missing serialized profile field: " + propertyName);
            property.objectReferenceValue = value;
            serializedProfile.ApplyModifiedPropertiesWithoutUndo();
        }

        private static bool IsHdrp => (QualitySettings.renderPipeline ?? UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline)
            ?.GetType().Name.Contains("HDRenderPipeline") == true;
        private static Shader SurfaceShader => Shader.Find("Trama Roads/" + (IsHdrp ? "HDRP" : "URP") + "/Road Surface");

        private static Texture2D CreateTestTexture(string name)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true)
            {
                name = name
            };
            return texture;
        }
    }
}
