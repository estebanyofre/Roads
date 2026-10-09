Shader "Trama Roads/HDRP/Road Surface"
{
    Properties
    {
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        [MainTexture] _BaseColorMap("Base Color Map", 2D) = "white" {}
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.18
        _TramaPbrMaskEnabled("Use Trama PBR mask", Range(0,1)) = 0
        _TramaPbrSmoothnessCenter("Authored dry smoothness center", Range(0,1)) = 0.18
        _MaskMap("Mask Map", 2D) = "white" {}
        _MetallicRemapMin("Metallic Remap Min", Float) = 0
        _MetallicRemapMax("Metallic Remap Max", Float) = 1
        _SmoothnessRemapMin("Smoothness Remap Min", Float) = 0.18
        _SmoothnessRemapMax("Smoothness Remap Max", Float) = 0.18
        _AORemapMin("AO Remap Min", Float) = 0
        _AORemapMax("AO Remap Max", Float) = 1

        [Normal] _NormalMap("Normal Map", 2D) = "bump" {}
        _NormalScale("Normal Scale", Range(0,8)) = 1
        [Enum(TangentSpace, 0, ObjectSpace, 1)] _NormalMapSpace("Normal Map Space", Float) = 0
        _CoatMask("Coat Mask", Range(0,1)) = 0
        _CoatMaskMap("Coat Mask Map", 2D) = "white" {}

        // Minimal stock Lit mapping defaults consumed by LitData.ComputeLayerTexCoord.
        // Keeping these explicit preserves UV0 material mapping without copying HDRP/Lit's property block.
        [Enum(UV0, 0, UV1, 1, UV2, 2, UV3, 3, Planar, 4, Triplanar, 5)] _UVBase("UV Set for base", Float) = 0
        [Enum(WorldSpace, 0, ObjectSpace, 1)] _ObjectSpaceUVMapping("Mapping space", Float) = 0
        _TexWorldScale("Scale to apply on world coordinate", Float) = 1
        [HideInInspector] _UVMappingMask("_UVMappingMask", Color) = (1, 0, 0, 0)
        [Enum(UV0, 0, UV1, 1, UV2, 2, UV3, 3)] _UVDetail("UV Set for detail", Float) = 0
        [HideInInspector] _UVDetailsMappingMask("_UVDetailsMappingMask", Color) = (1, 0, 0, 0)
        [ToggleUI] _LinkDetailsWithBase("LinkDetailsWithBase", Float) = 1

        [NoScaleOffset] _TramaPuddleMask("Trama Puddle Mask", 2D) = "black" {}
        _TramaPuddleCoverage("Trama Puddle Coverage", Range(0,1)) = 0
        _TramaPuddleSmoothness("Trama Puddle Smoothness", Range(0,1)) = 0.95
        _TramaPuddleDarkening("Trama Puddle Darkening", Range(0,1)) = 0.35
        _TramaPuddleEdgeSoftness("Trama Puddle Edge Softness", Range(0.001,1)) = 0.2
        [HDR] _TramaPuddleReflectionTint("Trama Puddle Reflection Tint", Color) = (0.18,0.26,0.38,1)
        _TramaPuddleReflectionStrength("Trama Puddle Reflection Strength", Range(0,1)) = 0.35

        [HideInInspector] _EmissionColor("Emission Color", Color) = (1,1,1,1)
        [HideInInspector] _EmissiveColor("Emissive Color", Color) = (0,0,0,1)
        [HideInInspector] _AlphaCutoff("Alpha Cutoff", Range(0,1)) = 0.5
        [HideInInspector] _AlphaCutoffEnable("Alpha Cutoff Enable", Float) = 0
        [HideInInspector] _AlphaToMask("Alpha To Mask", Float) = 0
        [HideInInspector] _SurfaceType("Surface Type", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _ZTestDepthEqualForOpaque("Z Test", Int) = 4
        [HideInInspector] _ZTestGBuffer("GBuffer Z Test", Int) = 4
        [HideInInspector] _CullMode("Cull Mode", Float) = 2
        [HideInInspector] _CullModeForward("Forward Cull Mode", Float) = 2
        [HideInInspector] _StencilRef("Stencil Ref", Int) = 0
        [HideInInspector] _StencilWriteMask("Stencil Write Mask", Int) = 3
        [HideInInspector] _StencilRefGBuffer("GBuffer Stencil Ref", Int) = 2
        [HideInInspector] _StencilWriteMaskGBuffer("GBuffer Stencil Write Mask", Int) = 3
        [HideInInspector] _StencilRefDepth("Depth Stencil Ref", Int) = 0
        [HideInInspector] _StencilWriteMaskDepth("Depth Stencil Write Mask", Int) = 8
        [HideInInspector] _StencilRefMV("Motion Vectors Stencil Ref", Int) = 32
        [HideInInspector] _StencilWriteMaskMV("Motion Vectors Stencil Write Mask", Int) = 32
        [HideInInspector] _DoubleSidedEnable("Double Sided Enable", Float) = 0
        [HideInInspector] _DoubleSidedConstants("Double Sided Constants", Vector) = (1,1,-1,0)
        [HideInInspector] _SrcBlend("Source Blend", Float) = 1
        [HideInInspector] _DstBlend("Destination Blend", Float) = 0
        [HideInInspector] _AlphaSrcBlend("Alpha Source Blend", Float) = 1
        [HideInInspector] _AlphaDstBlend("Alpha Destination Blend", Float) = 0
    }

    HLSLINCLUDE
    #pragma target 4.5

    // HDRP 17.6 supplies the Lit surface and lighting implementation through these public package includes.
    // The localized puddle response below wraps the official Lit surface-data function; no package source is copied.
    #define PREFER_HALF 0
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/FragInputs.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPass.cs.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitProperties.hlsl"

    TEXTURE2D(_TramaPuddleMask);
    SAMPLER(sampler_TramaPuddleMask);
    float _TramaPuddleCoverage;
    float _TramaPbrMaskEnabled;
    float _TramaPbrSmoothnessCenter;
    float _TramaPuddleSmoothness;
    float _TramaPuddleDarkening;
    float _TramaPuddleEdgeSoftness;
    float4 _TramaPuddleReflectionTint;
    float _TramaPuddleReflectionStrength;

    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="HDLitShader" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode"="ForwardOnly" }
            Cull [_CullMode]
            ZWrite [_ZWrite]
            ZTest [_ZTestDepthEqualForOpaque]
            Blend [_SrcBlend] [_DstBlend], [_AlphaSrcBlend] [_AlphaDstBlend]
            Stencil
            {
                WriteMask [_StencilWriteMask]
                Ref [_StencilRef]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile_fragment _ SHADOWS_SHADOWMASK
            #pragma multi_compile_fragment _ PROBE_VOLUMES_L1 PROBE_VOLUMES_L2
            #pragma multi_compile_fragment SCREEN_SPACE_SHADOWS_OFF SCREEN_SPACE_SHADOWS_ON
            #pragma multi_compile_fragment _ CONTACT_SHADOWS_OFF
            #pragma multi_compile_fragment DECALS_OFF DECALS_3RT DECALS_4RT
            #pragma multi_compile_fragment _ DECAL_SURFACE_GRADIENT
            #pragma multi_compile_fragment _ RENDERING_LAYERS
            #pragma multi_compile_fragment PUNCTUAL_SHADOW_LOW PUNCTUAL_SHADOW_MEDIUM PUNCTUAL_SHADOW_HIGH
            #pragma multi_compile_fragment DIRECTIONAL_SHADOW_LOW DIRECTIONAL_SHADOW_MEDIUM DIRECTIONAL_SHADOW_HIGH
            #pragma multi_compile_fragment AREA_SHADOW_MEDIUM AREA_SHADOW_HIGH
            #pragma multi_compile_fragment USE_FPTL_LIGHTLIST USE_CLUSTERED_LIGHTLIST

            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _NORMALMAP_TANGENT_SPACE
            #pragma shader_feature_local_fragment _MATERIAL_FEATURE_CLEAR_COAT
            #pragma shader_feature_local_fragment _ENABLE_GEOMETRIC_SPECULAR_AA
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _DISABLE_DECALS
            #pragma shader_feature_local_fragment _DISABLE_SSR
            #pragma multi_compile _ _SURFACE_TYPE_TRANSPARENT

            #define SHADERPASS SHADERPASS_FORWARD
            #define _DEFERRED_CAPABLE_MATERIAL
            #define HAS_LIGHTLOOP
            #ifndef SHADER_STAGE_FRAGMENT
            #define SHADOW_LOW
            #ifndef USE_FPTL_LIGHTLIST
            #define USE_FPTL_LIGHTLIST
            #endif
            #endif
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Material.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/LightLoop/LightLoopDef.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/Lit.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/LightLoop/LightLoop.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/ShaderPass/LitSharePass.hlsl"

            #define GetSurfaceAndBuiltinData TramaGetLitSurfaceAndBuiltinData
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
            #undef GetSurfaceAndBuiltinData
            #include "Packages/com.tramaroads.hdrp/Runtime/Shaders/TramaRoadPuddleResponse.hlsl"

            void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput,
                out SurfaceData surfaceData, out BuiltinData builtinData RAY_TRACING_OPTIONAL_PARAMETERS)
            {
                TramaGetLitSurfaceAndBuiltinData(input, V, posInput, surfaceData, builtinData);
                TramaApplyLocalizedPuddleResponse(input, surfaceData);
            }

            #include_with_pragmas "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPassForward.hlsl"

            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        Pass
        {
            Name "DepthForwardOnly"
            Tags { "LightMode"="DepthForwardOnly" }
            Cull [_CullMode]
            AlphaToMask [_AlphaCutoffEnable]
            ZWrite On
            Stencil
            {
                WriteMask [_StencilWriteMaskDepth]
                Ref [_StencilRefDepth]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch switch2
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #define WRITE_NORMAL_BUFFER
            #pragma multi_compile_fragment _ WRITE_MSAA_DEPTH
            #pragma multi_compile _ WRITE_DECAL_BUFFER WRITE_RENDERING_LAYER

            #pragma shader_feature_local_fragment _MATERIAL_FEATURE_CLEAR_COAT
            #pragma shader_feature_local _DISABLE_DECALS
            #pragma shader_feature_local_fragment _ENABLE_GEOMETRIC_SPECULAR_AA
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _NORMALMAP_TANGENT_SPACE
            #pragma shader_feature_local _ALPHATEST_ON

            #define SHADERPASS SHADERPASS_DEPTH_ONLY
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Material.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/Lit.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/ShaderPass/LitSharePass.hlsl"

            #define GetSurfaceAndBuiltinData TramaGetLitSurfaceAndBuiltinData
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
            #undef GetSurfaceAndBuiltinData
            #include "Packages/com.tramaroads.hdrp/Runtime/Shaders/TramaRoadPuddleResponse.hlsl"

            void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput,
                out SurfaceData surfaceData, out BuiltinData builtinData RAY_TRACING_OPTIONAL_PARAMETERS)
            {
                TramaGetLitSurfaceAndBuiltinData(input, V, posInput, surfaceData, builtinData);
                TramaApplyLocalizedPuddleResponse(input, surfaceData);
            }

            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPassDepthOnly.hlsl"

            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode"="MotionVectors" }
            Stencil
            {
                WriteMask [_StencilWriteMaskMV]
                Ref [_StencilRefMV]
                Comp Always
                Pass Replace
            }
            Cull [_CullMode]
            AlphaToMask [_AlphaCutoffEnable]
            ZWrite On

            HLSLPROGRAM
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch switch2
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #define WRITE_NORMAL_BUFFER
            #pragma multi_compile_fragment _ WRITE_MSAA_DEPTH
            #pragma multi_compile _ WRITE_DECAL_BUFFER_AND_RENDERING_LAYER

            #pragma shader_feature_local _DISABLE_DECALS
            #pragma shader_feature_local_fragment _DISABLE_SSR
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _NORMALMAP_TANGENT_SPACE
            #pragma shader_feature_local_fragment _MATERIAL_FEATURE_CLEAR_COAT
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _ADD_PRECOMPUTED_VELOCITY

            #ifdef WRITE_DECAL_BUFFER_AND_RENDERING_LAYER
            #define WRITE_DECAL_BUFFER
            #endif

            #define SHADERPASS SHADERPASS_MOTION_VECTORS
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Material.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/Lit.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/ShaderPass/LitSharePass.hlsl"

            #define GetSurfaceAndBuiltinData TramaGetLitSurfaceAndBuiltinData
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
            #undef GetSurfaceAndBuiltinData
            #include "Packages/com.tramaroads.hdrp/Runtime/Shaders/TramaRoadPuddleResponse.hlsl"

            void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput,
                out SurfaceData surfaceData, out BuiltinData builtinData RAY_TRACING_OPTIONAL_PARAMETERS)
            {
                TramaGetLitSurfaceAndBuiltinData(input, V, posInput, surfaceData, builtinData);
                TramaApplyLocalizedPuddleResponse(input, surfaceData);
            }

            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPassMotionVectors.hlsl"

            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        // HDRP's stock shadow-caster and light-transport passes preserve the corresponding Lit behavior.
        UsePass "HDRP/Lit/ShadowCaster"
        UsePass "HDRP/Lit/META"
    }

    Fallback "HDRP/Lit"
}
