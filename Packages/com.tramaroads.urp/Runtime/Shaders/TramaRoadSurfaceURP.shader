Shader "Trama Roads/URP/Road Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0,2)) = 1
        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0,1)) = 1
        _Metallic("Metallic", Range(0,1)) = 0
        _MetallicGlossMap("Trama Mask (R metal, G AO, B detail, A smoothness)", 2D) = "white" {}
        _TramaPbrMaskEnabled("Use Trama PBR mask", Range(0,1)) = 0
        _TramaPbrSmoothnessCenter("Authored dry smoothness center", Range(0,1)) = 0.18
        _Smoothness("Smoothness", Range(0,1)) = 0.18
        [NoScaleOffset] _TramaPuddleMask("Trama Puddle Mask", 2D) = "black" {}
        _TramaPuddleCoverage("Trama Puddle Coverage", Range(0,1)) = 0
        _TramaPuddleSmoothness("Trama Puddle Smoothness", Range(0,1)) = 0.95
        _TramaPuddleDarkening("Trama Puddle Darkening", Range(0,1)) = 0.35
        _TramaPuddleEdgeSoftness("Trama Puddle Edge Softness", Range(0.001,1)) = 0.2
        [HDR] _TramaPuddleReflectionTint("Puddle Lit Tint", Color) = (0.18,0.26,0.38,1)
        _TramaPuddleReflectionStrength("Puddle Tint Strength", Range(0,1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex TramaVertex
            #pragma fragment TramaFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            // URP 17.6 uses clustered light lists for Forward+; this variant enables the
            // additional-light loop in Lighting.hlsl for that renderer mode.
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            // This shader always supplies a localized coat mask for water. Enabling the
            // URP clear-coat path gives puddles a dielectric top layer under direct lights.
            #define _CLEARCOAT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);
            TEXTURE2D(_TramaPuddleMask); SAMPLER(sampler_TramaPuddleMask);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BumpMap_ST;
                float4 _OcclusionMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                half _OcclusionStrength;
                half _Metallic;
                half _Smoothness;
                half _TramaPbrMaskEnabled;
                half _TramaPbrSmoothnessCenter;
                half _TramaPuddleCoverage;
                half _TramaPuddleSmoothness;
                half _TramaPuddleDarkening;
                half _TramaPuddleEdgeSoftness;
                half4 _TramaPuddleReflectionTint;
                half _TramaPuddleReflectionStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 baseUv : TEXCOORD3;
                float2 normalUv : TEXCOORD4;
                float2 occlusionUv : TEXCOORD5;
                half fogFactor : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings TramaVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.tangentWS = half4(normalInputs.tangentWS,
                    input.tangentOS.w * GetOddNegativeScale());
                output.baseUv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalUv = TRANSFORM_TEX(input.uv, _BumpMap);
                output.occlusionUv = TRANSFORM_TEX(input.uv, _OcclusionMap);
                output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);
                return output;
            }

            half4 TramaFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.baseUv);
                half3 normalTS = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.normalUv), _BumpScale);
                half aoSample = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.occlusionUv).g;
                half4 pbrMask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.baseUv);
                half coverage = saturate(_TramaPuddleCoverage);
                half edge = max(_TramaPuddleEdgeSoftness, 0.001h);
                half puddleSource = SAMPLE_TEXTURE2D(_TramaPuddleMask,
                    sampler_TramaPuddleMask, input.baseUv).r;
                // Coverage selects how much of the authored mask becomes water. Selected
                // areas must still reach the full water response; multiplying by coverage
                // here would make every puddle progressively duller as it gets smaller.
                half puddleThreshold = 1.0h - coverage;
                half puddle = step(0.0001h, coverage) * smoothstep(puddleThreshold,
                    min(1.0h, puddleThreshold + edge), puddleSource);

                // Standing water suppresses the asphalt's high-frequency normal response.
                // Keeping a small amount of substrate relief prevents a perfectly synthetic mirror.
                normalTS = SafeNormalize(lerp(normalTS, half3(0.0h, 0.0h, 1.0h), puddle * 0.88h));

                half3 tangentWS = SafeNormalize(input.tangentWS.xyz);
                half3 geometricNormalWS = SafeNormalize(input.normalWS);
                half3 bitangentWS = cross(geometricNormalWS, tangentWS) * input.tangentWS.w;
                half3x3 tangentToWorld = half3x3(tangentWS, bitangentWS, geometricNormalWS);
                half3 normalWS = NormalizeNormalPerPixel(
                    TransformTangentToWorld(normalTS, tangentToWorld));

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = baseSample.rgb * _BaseColor.rgb *
                    lerp(1.0h, 1.0h - _TramaPuddleDarkening, puddle);
                surfaceData.alpha = baseSample.a * _BaseColor.a;
                surfaceData.normalTS = normalTS;
                surfaceData.metallic = _Metallic * lerp(1.0h, pbrMask.r, _TramaPbrMaskEnabled);
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                half authoredSmoothness = saturate(_Smoothness +
                    (pbrMask.a - _TramaPbrSmoothnessCenter) * _TramaPbrMaskEnabled);
                surfaceData.smoothness = lerp(authoredSmoothness, _TramaPuddleSmoothness, puddle);
                surfaceData.occlusion = lerp(1.0h, aoSample, _OcclusionStrength);
                half3 viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                // The clear-coat BRDF and URP's indirect-specular path provide reflections
                // from real lights and reflection probes/environment. Keep profile tint as a
                // small lit-albedo modulation; it must not add unlit sky-colored emission.
                half puddleTintWeight = puddle * saturate(_TramaPuddleReflectionStrength) * 0.08h;
                surfaceData.albedo *= lerp(half3(1.0h, 1.0h, 1.0h),
                    max(_TramaPuddleReflectionTint.rgb, half3(0.0h, 0.0h, 0.0h)), puddleTintWeight);
                surfaceData.clearCoatMask = puddle;
                surfaceData.clearCoatSmoothness = _TramaPuddleSmoothness;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDirectionWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.vertexLighting = VertexLighting(input.positionWS, normalWS);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);
                inputData.tangentToWorld = tangentToWorld;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                color.a = 1.0h;
                return color;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/Meta"
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
