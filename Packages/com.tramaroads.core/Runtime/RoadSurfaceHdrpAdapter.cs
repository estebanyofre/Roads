using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    /// <summary>
    /// Applies a RoadSurfaceProfile to a compatible HDRP Lit material without referencing HDRP assemblies.
    /// Use this adapter when the profile's smoothness should be absolute, independent of MaskMap alpha.
    /// </summary>
    public static class RoadSurfaceHdrpAdapter
    {
        private const string HdrpRenderPipelineTag = "HDRenderPipeline";

        private static readonly int SmoothnessRemapMinId = Shader.PropertyToID("_SmoothnessRemapMin");
        private static readonly int SmoothnessRemapMaxId = Shader.PropertyToID("_SmoothnessRemapMax");

        /// <summary>Returns true when a material exposes the HDRP Lit property contract used here.</summary>
        public static bool Supports(Material material)
        {
            if (material == null || material.shader == null)
                return false;

            if (!HasHdrpSubShader(material.shader) &&
                !material.shader.name.StartsWith("HDRP/", StringComparison.Ordinal))
                return false;

            return material.HasProperty("_BaseColorMap") &&
                   material.HasProperty("_NormalMap") &&
                   material.HasProperty("_MaskMap") &&
                   material.HasProperty("_BaseColor") &&
                   material.HasProperty("_NormalScale") &&
                   material.HasProperty("_Smoothness") &&
                   material.HasProperty(SmoothnessRemapMinId) &&
                   material.HasProperty(SmoothnessRemapMaxId);
        }

        private static bool HasHdrpSubShader(Shader shader)
        {
            if (shader == null)
                return false;

            ShaderTagId renderPipelineTag = (ShaderTagId)"RenderPipeline";
            for (int i = 0; i < shader.subshaderCount; i++)
            {
                if (shader.FindSubshaderTagValue(i, renderPipelineTag).name == HdrpRenderPipelineTag)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Applies the shared surface profile, then pins HDRP's MaskMap smoothness remap to the profile's
        /// evaluated smoothness. This preserves the profile's absolute smoothness even when MaskMap A varies.
        /// The supplied property block is reused and follows the same merge/replace ownership rules as the profile.
        /// </summary>
        public static bool TryApply(RoadSurfaceProfile profile, Renderer target, RoadSurfaceState state,
            Vector2 uvUnitsPerMeter, MaterialPropertyBlock reusableBlock,
            RoadSurfacePropertyBlockMode blockMode, out string error)
        {
            if (profile == null)
            {
                error = "A road surface profile is required.";
                return false;
            }

            if (target == null)
            {
                error = "A renderer is required.";
                return false;
            }

            if (!Supports(target.sharedMaterial))
            {
                error = "The renderer must use a shader tagged for HDRP that exposes the HDRP Lit road surface properties.";
                return false;
            }

            Material sharedMaterial = target.sharedMaterial;
            if (profile.NormalMap != null && !sharedMaterial.IsKeywordEnabled("_NORMALMAP"))
            {
                error = "Enable the HDRP _NORMALMAP shader feature on the shared material before applying a profile normal map.";
                return false;
            }

            if (profile.MaskMap != null && !sharedMaterial.IsKeywordEnabled("_MASKMAP"))
            {
                error = "Enable the HDRP _MASKMAP shader feature on the shared material before applying a profile mask map.";
                return false;
            }

            if (!profile.TryApply(target, state, uvUnitsPerMeter, reusableBlock, blockMode, out error))
                return false;

            profile.Evaluate(state, out _, out float smoothness, out _);
            reusableBlock.SetFloat(SmoothnessRemapMinId, smoothness);
            reusableBlock.SetFloat(SmoothnessRemapMaxId, smoothness);
            target.SetPropertyBlock(reusableBlock);
            return true;
        }
    }
}
