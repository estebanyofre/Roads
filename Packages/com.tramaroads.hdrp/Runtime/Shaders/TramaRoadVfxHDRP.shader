Shader "Trama Roads/HDRP/Road VFX"
{
    Properties
    {
        [Enum(Ripple,0,Spray,1,Dust,2)] _Effect("Effect", Float) = 0
        _Intensity("Intensity", Range(0,2)) = 1
        _DepthFadeDistance("Soft depth distance", Range(0.02,2)) = 0.2
        [HideInInspector] _TramaPuddleMask("Puddle mask", 2D) = "white" {}
        [HideInInspector] _TramaVfxPuddleMaskEnabled("Puddle mask enabled", Float) = 0
        [HideInInspector] _TramaVfxTileMeters("Tile metres", Vector) = (3,3,0,0)
        [HideInInspector] _TramaPuddleCoverage("Coverage", Float) = 1
        [HideInInspector] _TramaPuddleEdgeSoftness("Edge softness", Float) = 0.2
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "RoadVfx" Tags { "LightMode"="ForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TramaVfxVertex
            #pragma fragment TramaVfxFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"
            #define TRAMA_VFX_DEPTH(p) LoadCameraDepth(uint2(p.xy))
            #include "Packages/com.tramaroads.core/Runtime/Vfx/TramaRoadVfxCommon.hlsl"
            ENDHLSL
        }
    }
    Fallback Off
}
