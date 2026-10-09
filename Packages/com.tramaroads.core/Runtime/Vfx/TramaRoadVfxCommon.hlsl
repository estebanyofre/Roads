#ifndef TRAMA_ROAD_VFX_INCLUDED
#define TRAMA_ROAD_VFX_INCLUDED
CBUFFER_START(UnityPerMaterial)
    float _Effect;
    float _Intensity;
    float _DepthFadeDistance;
    float _TramaVfxPuddleMaskEnabled;
    float4 _TramaVfxTileMeters;
    float _TramaPuddleCoverage;
    float _TramaPuddleEdgeSoftness;
CBUFFER_END
TEXTURE2D(_TramaPuddleMask); SAMPLER(sampler_TramaPuddleMask);
struct TramaVfxAttributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; float2 surfaceMeters : TEXCOORD1; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct TramaVfxVaryings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float eyeDepth : TEXCOORD1; float2 surfaceUv : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
TramaVfxVaryings TramaVfxVertex(TramaVfxAttributes input)
{
    TramaVfxVaryings output;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    float3 worldPosition = TransformObjectToWorld(input.positionOS);
    output.positionCS = TransformWorldToHClip(worldPosition);
    output.eyeDepth = -TransformWorldToView(worldPosition).z;
    output.uv = input.uv;
    output.surfaceUv = input.surfaceMeters / max(_TramaVfxTileMeters.xy, 0.01);
    output.color = input.color;
    return output;
}
float TramaVfxHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float TramaVfxNoise(float2 p)
{
    float2 cell = floor(p), blend = frac(p);
    blend = blend * blend * (3 - 2 * blend);
    return lerp(lerp(TramaVfxHash(cell), TramaVfxHash(cell + float2(1, 0)), blend.x),
        lerp(TramaVfxHash(cell + float2(0, 1)), TramaVfxHash(cell + 1), blend.x), blend.y);
}
float4 TramaVfxFragment(TramaVfxVaryings input) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    float radius = length(input.uv - 0.5);
    float opacity;
    if (_Effect < 0.5)
    {
        float ring = abs(radius - 0.38);
        opacity = 1 - smoothstep(0.012, 0.038, ring);
        if (_TramaVfxPuddleMaskEnabled > 0.5)
        {
            float source = SAMPLE_TEXTURE2D(_TramaPuddleMask, sampler_TramaPuddleMask, input.surfaceUv).r;
            float threshold = 1 - saturate(_TramaPuddleCoverage);
            // Same threshold as the road surface, with a conservative edge to avoid dry-road rings.
            opacity *= step(0.0001, _TramaPuddleCoverage) * smoothstep(threshold,
                threshold + max(_TramaPuddleEdgeSoftness, 0.001), source);
        }
    }
    else
    {
        float noise = TramaVfxNoise(input.uv * 8) * 0.65 + TramaVfxNoise(input.uv * 17) * 0.35;
        opacity = (1 - smoothstep(0.12, 0.48, radius)) * saturate(noise * 1.7 - 0.2);
        if (_Effect < 1.5) opacity *= saturate(1 - abs(input.uv.x - 0.5) * 1.8);
        float sceneDepth = LinearEyeDepth(TRAMA_VFX_DEPTH(input.positionCS), _ZBufferParams);
        opacity *= saturate((sceneDepth - input.eyeDepth) / max(_DepthFadeDistance, 0.001));
    }
    return float4(input.color.rgb, saturate(opacity * input.color.a * _Intensity));
}
#endif
