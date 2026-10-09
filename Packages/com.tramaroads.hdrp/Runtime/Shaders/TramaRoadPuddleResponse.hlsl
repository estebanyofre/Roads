#ifndef TRAMA_ROAD_PUDDLE_RESPONSE_INCLUDED
#define TRAMA_ROAD_PUDDLE_RESPONSE_INCLUDED

// Shared by the forward color pass and depth/motion normal passes so SSR sees
// the same puddle smoothness, flattened normal, and clear-coat mask as lighting.
void TramaApplyLocalizedPuddleResponse(FragInputs input, inout SurfaceData surfaceData)
{
    float coverage = saturate(_TramaPuddleCoverage);
    float edge = max(_TramaPuddleEdgeSoftness, 0.001);
    float2 puddleUv = input.texCoord0.xy * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    if (_TramaPbrMaskEnabled > 0.5)
    {
        float smoothness = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, puddleUv).a;
        surfaceData.perceptualSmoothness = saturate(_Smoothness + smoothness - _TramaPbrSmoothnessCenter);
    }
    float puddleSource = SAMPLE_TEXTURE2D(_TramaPuddleMask, sampler_TramaPuddleMask, puddleUv).r;
    float threshold = 1.0 - coverage;
    float puddle = step(0.0001, coverage) * smoothstep(threshold, threshold + edge, puddleSource);

    surfaceData.baseColor *= lerp(1.0, 1.0 - saturate(_TramaPuddleDarkening), puddle);
    surfaceData.perceptualSmoothness = lerp(surfaceData.perceptualSmoothness,
        saturate(_TramaPuddleSmoothness), puddle);

    float3 geometricNormalWS = normalize(input.tangentToWorld[2].xyz);
    surfaceData.normalWS = normalize(lerp(surfaceData.normalWS, geometricNormalWS, puddle * 0.88));
    surfaceData.coatMask = puddle;

    // HDRP's clear-coat BRDF and its SSR/probe system provide actual reflections.
    // HDRP Lit does not expose a tinted clear-coat lobe, so this profile tint is a
    // restrained, HDRP-lit water albedo tint rather than an emissive reflection fake.
    float waterTint = puddle * saturate(_TramaPuddleReflectionStrength) * 0.08;
    surfaceData.baseColor *= lerp(1.0, max(_TramaPuddleReflectionTint.rgb, 0.0), waterTint);
}

#endif
