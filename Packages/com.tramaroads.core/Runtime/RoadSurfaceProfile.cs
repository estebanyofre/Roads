using System;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>Controls how a surface profile composes with a renderer's existing property block.</summary>
    public enum RoadSurfacePropertyBlockMode
    {
        /// <summary>Read and preserve properties already assigned to the renderer.</summary>
        MergeWithExisting = 0,
        /// <summary>Clear the supplied block before applying this profile. Use only when this profile owns the block.</summary>
        ReplaceExisting = 1
    }

    /// <summary>Per-section environmental inputs. Values are clamped to the 0..1 range when read.</summary>
    [Serializable]
    public struct RoadSurfaceState
    {
        [SerializeField, Range(0f, 1f)] private float wetness;
        [SerializeField, Range(0f, 1f)] private float dirtAmount;
        [SerializeField, Range(0f, 1f)] private float puddleCoverage;

        public float Wetness => RoadSurfaceProfile.Clamp01Finite(wetness);
        public float DirtAmount => RoadSurfaceProfile.Clamp01Finite(dirtAmount);
        public float PuddleCoverage => RoadSurfaceProfile.Clamp01Finite(puddleCoverage);

        public RoadSurfaceState(float wetness, float dirtAmount)
            : this(wetness, dirtAmount, 0f)
        {
        }

        public RoadSurfaceState(float wetness, float dirtAmount, float puddleCoverage)
        {
            this.wetness = RoadSurfaceProfile.Clamp01Finite(wetness);
            this.dirtAmount = RoadSurfaceProfile.Clamp01Finite(dirtAmount);
            this.puddleCoverage = RoadSurfaceProfile.Clamp01Finite(puddleCoverage);
        }
    }

    /// <summary>
    /// Pipeline-neutral surface data for Unity's built-in Lit property aliases used by URP and HDRP.
    /// Apply it to a renderer with a reusable MaterialPropertyBlock; this asset never creates or accesses
    /// an instanced Material. See README.SurfaceProfiles.md for the mask-channel contract and integration point.
    /// </summary>
    [CreateAssetMenu(menuName = "Trama Roads/Surfaces/Road Surface Profile", fileName = "RoadSurfaceProfile")]
    public sealed class RoadSurfaceProfile : ScriptableObject
    {
        private void OnValidate() => RoadEditorChangeNotifications.Notify(this);
        private const float MinimumTileSizeMeters = 0.01f;
        private const float MaximumTileSizeMeters = 10000f;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorMapId = Shader.PropertyToID("_BaseColorMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColorMapStId = Shader.PropertyToID("_BaseColorMap_ST");
        private static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");

        private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        private static readonly int NormalMapId = Shader.PropertyToID("_NormalMap");
        private static readonly int BumpMapStId = Shader.PropertyToID("_BumpMap_ST");
        private static readonly int NormalMapStId = Shader.PropertyToID("_NormalMap_ST");

        private static readonly int MaskMapId = Shader.PropertyToID("_MaskMap");
        private static readonly int MetallicGlossMapId = Shader.PropertyToID("_MetallicGlossMap");
        private static readonly int OcclusionMapId = Shader.PropertyToID("_OcclusionMap");
        private static readonly int MaskMapStId = Shader.PropertyToID("_MaskMap_ST");
        private static readonly int MetallicGlossMapStId = Shader.PropertyToID("_MetallicGlossMap_ST");
        private static readonly int OcclusionMapStId = Shader.PropertyToID("_OcclusionMap_ST");

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
        private static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
        private static readonly int NormalScaleId = Shader.PropertyToID("_NormalScale");
        private static readonly int PuddleMaskId = Shader.PropertyToID("_TramaPuddleMask");
        private static readonly int PuddleCoverageId = Shader.PropertyToID("_TramaPuddleCoverage");
        private static readonly int PuddleSmoothnessId = Shader.PropertyToID("_TramaPuddleSmoothness");
        private static readonly int PuddleDarkeningId = Shader.PropertyToID("_TramaPuddleDarkening");
        private static readonly int PuddleEdgeSoftnessId = Shader.PropertyToID("_TramaPuddleEdgeSoftness");
        private static readonly int PuddleReflectionTintId = Shader.PropertyToID("_TramaPuddleReflectionTint");
        private static readonly int PuddleReflectionStrengthId = Shader.PropertyToID("_TramaPuddleReflectionStrength");

        [Header("Texture maps")]
        [SerializeField] private Texture2D baseColorMap;
        [SerializeField] private Texture2D normalMap;
        [Tooltip("Packed channels: R metallic, G ambient occlusion, B detail mask/reserved, A smoothness.")]
        [SerializeField] private Texture2D maskMap;

        [Header("Physical tiling")]
        [Tooltip("World-space metres represented by one texture repeat on each axis.")]
        [SerializeField] private Vector2 tileSizeMeters = new Vector2(3f, 3f);

        [Header("Dry surface")]
        [SerializeField] private Color dryColor = Color.white;
        [SerializeField, Range(0f, 1f)] private float drySmoothness = 0.18f;
        [SerializeField, Range(0f, 2f)] private float normalStrength = 1f;

        [Header("Wet surface")]
        [SerializeField] private Color wetColor = new Color(0.58f, 0.61f, 0.66f, 1f);
        [SerializeField, Range(0f, 1f)] private float wetSmoothness = 0.82f;
        [SerializeField, Range(0f, 1f)] private float wetEffectStrength = 1f;
        [SerializeField, Range(0f, 1f)] private float wetNormalStrengthMultiplier = 0.65f;

        [Header("Dirt surface")]
        [SerializeField] private Color dirtColor = new Color(0.40f, 0.30f, 0.19f, 1f);
        [SerializeField, Range(0f, 1f)] private float dirtSmoothness = 0.08f;
        [SerializeField, Range(0f, 1f)] private float dirtEffectStrength = 0.7f;
        [SerializeField, Range(0f, 1f)] private float dirtNormalStrengthMultiplier = 0.8f;

        [Header("Puddles")]
        [Tooltip("Optional grayscale mask interpreted only by shaders that expose the Trama puddle properties.")]
        [SerializeField] private Texture2D puddleMask;
        [SerializeField, Range(0f, 1f)] private float puddleSmoothness = 0.95f;
        [SerializeField, Range(0f, 1f)] private float puddleDarkening = 0.35f;
        [SerializeField, Range(0f, 1f)] private float puddleEdgeSoftness = 0.2f;
        [Tooltip("Soft tint of the illuminated puddle albedo. Serialized reflection name retained for compatibility; actual reflections use pipeline lighting and probes.")]
        [SerializeField, InspectorName("Puddle Albedo Tint")] private Color puddleReflectionTint = new Color(0.18f, 0.26f, 0.38f, 1f);
        [Tooltip("Weight of the illuminated albedo tint, not a reflection or emission intensity.")]
        [SerializeField, Range(0f, 1f), InspectorName("Puddle Albedo Tint Weight")] private float puddleReflectionStrength = 0.35f;

        public Texture2D BaseColorMap => baseColorMap;
        public Texture2D NormalMap => normalMap;
        public Texture2D MaskMap => maskMap;
        public Vector2 TileSizeMeters => tileSizeMeters;
        public Color DryColor => dryColor;
        public float DrySmoothness => drySmoothness;
        public float NormalStrength => normalStrength;
        public Color WetColor => wetColor;
        public float WetSmoothness => wetSmoothness;
        public float WetEffectStrength => wetEffectStrength;
        public Color DirtColor => dirtColor;
        public float DirtSmoothness => dirtSmoothness;
        public float DirtEffectStrength => dirtEffectStrength;
        public Texture2D PuddleMask => puddleMask;
        public float PuddleSmoothness => puddleSmoothness;
        public float PuddleDarkening => puddleDarkening;
        public float PuddleEdgeSoftness => puddleEdgeSoftness;
        public Color PuddleReflectionTint => puddleReflectionTint;
        public float PuddleReflectionStrength => puddleReflectionStrength;

        /// <summary>Validates authored values without silently changing the profile.</summary>
        public bool TryValidate(out string error)
        {
            if (!IsValidTileSize(tileSizeMeters.x) || !IsValidTileSize(tileSizeMeters.y))
            {
                error = "Texture repeat size must be finite and between 0.01 and 10000 metres on both axes.";
                return false;
            }

            if (!IsValidColor(dryColor) || !IsValidColor(wetColor) || !IsValidColor(dirtColor))
            {
                error = "Dry, wet, and dirt colors must have finite RGBA values between 0 and 1.";
                return false;
            }

            if (!IsInRange(drySmoothness, 0f, 1f) || !IsInRange(wetSmoothness, 0f, 1f) ||
                !IsInRange(dirtSmoothness, 0f, 1f) || !IsInRange(wetEffectStrength, 0f, 1f) ||
                !IsInRange(dirtEffectStrength, 0f, 1f) ||
                !IsInRange(wetNormalStrengthMultiplier, 0f, 1f) ||
                !IsInRange(dirtNormalStrengthMultiplier, 0f, 1f))
            {
                error = "Smoothness and wet/dirt response values must be finite and between 0 and 1.";
                return false;
            }

            if (!IsInRange(normalStrength, 0f, 2f))
            {
                error = "Normal strength must be finite and between 0 and 2.";
                return false;
            }

            if (!IsInRange(puddleSmoothness, 0f, 1f) || !IsInRange(puddleDarkening, 0f, 1f) ||
                !IsInRange(puddleEdgeSoftness, 0f, 1f) ||
                !IsInRange(puddleReflectionStrength, 0f, 1f) || !IsValidColor(puddleReflectionTint))
            {
                error = "Puddle smoothness, darkening, edge softness, reflection tint, and reflection strength must be finite and between 0 and 1.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        /// <summary>Evaluates the profile's color, smoothness, and normal response for a section state.</summary>
        public void Evaluate(RoadSurfaceState state, out Color color, out float smoothness, out float evaluatedNormalStrength)
        {
            float wet = Mathf.Clamp01(state.Wetness * Clamp01Finite(wetEffectStrength));
            float dirt = Mathf.Clamp01(state.DirtAmount * Clamp01Finite(dirtEffectStrength));

            color = Color.Lerp(dryColor, wetColor, wet);
            color = Color.Lerp(color, dirtColor, dirt);

            smoothness = Mathf.Lerp(drySmoothness, wetSmoothness, wet);
            smoothness = Mathf.Lerp(smoothness, dirtSmoothness, dirt);

            float wetNormal = Mathf.Lerp(1f, wetNormalStrengthMultiplier, wet);
            float dirtNormal = Mathf.Lerp(1f, dirtNormalStrengthMultiplier, dirt);
            evaluatedNormalStrength = normalStrength * wetNormal * dirtNormal;
        }

        /// <summary>
        /// Applies this profile to a renderer's shared shader properties. uvUnitsPerMeter describes the
        /// renderer's current UV density; for UVs generated as world position / 3, pass (1/3, 1/3).
        /// Reuse the caller-owned block. MergeWithExisting preserves other systems' overrides;
        /// ReplaceExisting clears the block and is suitable only when this profile owns it.
        /// </summary>
        public bool TryApply(Renderer target, RoadSurfaceState state, Vector2 uvUnitsPerMeter,
            MaterialPropertyBlock reusableBlock, RoadSurfacePropertyBlockMode blockMode, out string error)
        {
            if (target == null)
            {
                error = "A renderer is required.";
                return false;
            }

            if (reusableBlock == null)
            {
                error = "A reusable MaterialPropertyBlock is required.";
                return false;
            }

            if (blockMode != RoadSurfacePropertyBlockMode.MergeWithExisting &&
                blockMode != RoadSurfacePropertyBlockMode.ReplaceExisting)
            {
                error = "The property block mode is not supported.";
                return false;
            }

            if (!TryValidate(out error))
                return false;

            if (!IsValidUvDensity(uvUnitsPerMeter.x) || !IsValidUvDensity(uvUnitsPerMeter.y))
            {
                error = "UV density must be finite and greater than zero on both axes.";
                return false;
            }

            Material sharedMaterial = target.sharedMaterial;
            if (sharedMaterial == null)
            {
                error = "The renderer has no shared material.";
                return false;
            }

            if (!HasSupportedProperties(sharedMaterial))
            {
                error = "The shared shader does not expose a recognized URP, HDRP, or legacy Lit property.";
                return false;
            }

            if (blockMode == RoadSurfacePropertyBlockMode.ReplaceExisting)
                reusableBlock.Clear();
            else
                target.GetPropertyBlock(reusableBlock);

            Vector2 textureScale = new Vector2(
                1f / (tileSizeMeters.x * uvUnitsPerMeter.x),
                1f / (tileSizeMeters.y * uvUnitsPerMeter.y));
            Vector4 textureScaleAndOffset = new Vector4(textureScale.x, textureScale.y, 0f, 0f);

            ApplyTexture(sharedMaterial, reusableBlock, baseColorMap, BaseMapId, BaseMapStId, textureScaleAndOffset);
            ApplyTexture(sharedMaterial, reusableBlock, baseColorMap, BaseColorMapId, BaseColorMapStId, textureScaleAndOffset);
            ApplyTexture(sharedMaterial, reusableBlock, baseColorMap, MainTexId, MainTexStId, textureScaleAndOffset);
            ApplyTexture(sharedMaterial, reusableBlock, normalMap, BumpMapId, BumpMapStId, textureScaleAndOffset);
            ApplyTexture(sharedMaterial, reusableBlock, normalMap, NormalMapId, NormalMapStId, textureScaleAndOffset);
            ApplyTexture(sharedMaterial, reusableBlock, maskMap, MaskMapId, MaskMapStId, textureScaleAndOffset);
            ApplyTexture(sharedMaterial, reusableBlock, maskMap, MetallicGlossMapId, MetallicGlossMapStId, textureScaleAndOffset);
            ApplyTexture(sharedMaterial, reusableBlock, maskMap, OcclusionMapId, OcclusionMapStId, textureScaleAndOffset);

            Evaluate(state, out Color surfaceColor, out float surfaceSmoothness, out float surfaceNormalStrength);
            SetColorIfSupported(sharedMaterial, reusableBlock, BaseColorId, surfaceColor);
            SetColorIfSupported(sharedMaterial, reusableBlock, ColorId, surfaceColor);
            SetFloatIfSupported(sharedMaterial, reusableBlock, SmoothnessId, surfaceSmoothness);
            SetFloatIfSupported(sharedMaterial, reusableBlock, GlossinessId, surfaceSmoothness);
            SetFloatIfSupported(sharedMaterial, reusableBlock, Shader.PropertyToID("_TramaPbrMaskEnabled"), maskMap != null ? 1f : 0f);
            SetFloatIfSupported(sharedMaterial, reusableBlock, Shader.PropertyToID("_TramaPbrSmoothnessCenter"), drySmoothness);
            SetFloatIfSupported(sharedMaterial, reusableBlock, BumpScaleId, surfaceNormalStrength);
            SetFloatIfSupported(sharedMaterial, reusableBlock, NormalScaleId, surfaceNormalStrength);

            if (puddleMask != null && sharedMaterial.HasProperty(PuddleMaskId))
                reusableBlock.SetTexture(PuddleMaskId, puddleMask);
            SetFloatIfSupported(sharedMaterial, reusableBlock, PuddleCoverageId,
                Mathf.Clamp01(state.Wetness * state.PuddleCoverage));
            SetFloatIfSupported(sharedMaterial, reusableBlock, PuddleSmoothnessId, puddleSmoothness);
            SetFloatIfSupported(sharedMaterial, reusableBlock, PuddleDarkeningId, puddleDarkening);
            SetFloatIfSupported(sharedMaterial, reusableBlock, PuddleEdgeSoftnessId, puddleEdgeSoftness);
            SetColorIfSupported(sharedMaterial, reusableBlock, PuddleReflectionTintId, puddleReflectionTint);
            SetFloatIfSupported(sharedMaterial, reusableBlock, PuddleReflectionStrengthId, puddleReflectionStrength);

            target.SetPropertyBlock(reusableBlock);
            error = string.Empty;
            return true;
        }

        internal static float Clamp01Finite(float value)
        {
            return IsFinite(value) ? Mathf.Clamp01(value) : 0f;
        }

        private static bool HasSupportedProperties(Material material)
        {
            return material.HasProperty(BaseMapId) || material.HasProperty(BaseColorMapId) ||
                   material.HasProperty(MainTexId) || material.HasProperty(BumpMapId) ||
                   material.HasProperty(NormalMapId) || material.HasProperty(MaskMapId) ||
                   material.HasProperty(MetallicGlossMapId) || material.HasProperty(OcclusionMapId) ||
                   material.HasProperty(BaseColorId) || material.HasProperty(ColorId) ||
                   material.HasProperty(SmoothnessId) || material.HasProperty(GlossinessId);
        }

        private static void ApplyTexture(Material material, MaterialPropertyBlock block, Texture texture,
            int texturePropertyId, int scalePropertyId, Vector4 textureScaleAndOffset)
        {
            if (!material.HasProperty(texturePropertyId))
                return;

            // A null profile slot leaves the material's texture in place. In ReplaceExisting mode this
            // also clears any older block override, so the material default is inherited again.
            if (texture != null)
                block.SetTexture(texturePropertyId, texture);
            block.SetVector(scalePropertyId, textureScaleAndOffset);
        }

        private static void SetColorIfSupported(Material material, MaterialPropertyBlock block, int propertyId, Color value)
        {
            if (material.HasProperty(propertyId))
                block.SetColor(propertyId, value);
        }

        private static void SetFloatIfSupported(Material material, MaterialPropertyBlock block, int propertyId, float value)
        {
            if (material.HasProperty(propertyId))
                block.SetFloat(propertyId, value);
        }

        private static bool IsValidTileSize(float value)
        {
            return IsInRange(value, MinimumTileSizeMeters, MaximumTileSizeMeters);
        }

        private static bool IsValidUvDensity(float value)
        {
            return IsFinite(value) && value > 0f && value <= 10000f;
        }

        private static bool IsValidColor(Color value)
        {
            return IsInRange(value.r, 0f, 1f) && IsInRange(value.g, 0f, 1f) &&
                   IsInRange(value.b, 0f, 1f) && IsInRange(value.a, 0f, 1f);
        }

        private static bool IsInRange(float value, float minimum, float maximum)
        {
            return IsFinite(value) && value >= minimum && value <= maximum;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
