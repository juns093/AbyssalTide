#ifndef ABYSSALTIDE_PAINT_COMMON
#define ABYSSALTIDE_PAINT_COMMON

// Shared by characters and scenery, so both look painted by the same hand.
// Include after Lighting.hlsl.
#include "../../VFX/Shaders/VfxCommon.hlsl"

float2 Hash22(float2 p)
{
    return float2(HashCell(p), HashCell(p + 1031.0));
}

// One angular brush dab. xy: random per dab, z: distance to its edge, w: another random.
float4 Dab(float2 uv)
{
    float2 cell = floor(uv), inside = frac(uv);
    float nearest = 8.0, second = 8.0;
    float2 id = cell;
    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            float2 offset = float2(x, y);
            float2 toPoint = offset + Hash22(cell + offset) * 0.9 - inside;
            float d = dot(toPoint, toPoint);
            if (d < nearest) { second = nearest; nearest = d; id = cell + offset; }
            else if (d < second) { second = d; }
        }
    }
    return float4(Hash22(id + 77.0), sqrt(second) - sqrt(nearest), HashCell(id + 331.0));
}

struct PaintSurface
{
    float3 albedo;
    float3 normal;
    float occlusion;
    float gloss;
    float metal;
    float breakup;       // 0..1, ragged edge between light and shade
    float translucency;
    float rim;
    float softness;      // 0 hard painted edge, 1 gentle (faces)
};

float PaintRamp(float ndl, float breakup, float softness)
{
    float x = ndl * 0.5 + 0.5 + (breakup - 0.5) * 0.14;
    float wide = softness * 0.16;
    return smoothstep(0.50 - wide * 1.6, 0.57 + wide, x) * 0.62 + smoothstep(0.76 - wide, 0.85 + wide * 0.5, x) * 0.38;
}

float3 PaintLighting(PaintSurface s, float3 positionWS, float4 positionCS)
{
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalWS = s.normal;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);

    float3 view = GetWorldSpaceNormalizeViewDir(positionWS);
    float directAO = 1.0, indirectAO = s.occlusion;
    #if defined(_SCREEN_SPACE_OCCLUSION)
        AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
        directAO = ao.directAmbientOcclusion;
        indirectAO *= ao.indirectAmbientOcclusion;
    #endif

    Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS));
    float shadow = smoothstep(0.2, 0.8, sun.shadowAttenuation);
    float lit = PaintRamp(dot(s.normal, sun.direction), s.breakup, s.softness) * shadow * directAO;

    float3 light = SampleSH(s.normal) * indirectAO + sun.color * lit;
    light += sun.color * shadow * saturate(-dot(s.normal, sun.direction)) * s.translucency;

    // Highlights are a flat patch of paint, not a glossy falloff.
    float3 halfway = normalize(sun.direction + view);
    float shine = pow(saturate(dot(s.normal, halfway)), exp2(2.0 + s.gloss * 6.0));
    float3 specularColor = lerp(0.12, s.albedo * 1.6 + 0.04, s.metal);
    float3 color = s.albedo * light + sun.color * specularColor * smoothstep(0.35, 0.5, shine) * s.gloss * shadow;

    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
        uint pixelLightCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(pixelLightCount)
            Light extra = GetAdditionalLight(lightIndex, positionWS);
            float amount = PaintRamp(dot(s.normal, extra.direction), s.breakup, s.softness) * extra.distanceAttenuation * extra.shadowAttenuation;
            color += s.albedo * extra.color * amount;
        LIGHT_LOOP_END
    #endif

    // A dry-brush edge where the form turns away, stronger when the sun is behind it.
    float turn = 1.0 - saturate(dot(s.normal, view));
    float edge = smoothstep(0.60, 0.72, turn + (s.breakup - 0.5) * 0.16) * saturate(s.normal.y * 0.5 + 0.6);
    float behind = saturate(-dot(view, sun.direction) * 0.5 + 0.5);
    color += (s.albedo * 0.7 + 0.03) * sun.color * edge * s.rim * lerp(0.25, 1.0, behind);
    return color;
}

#endif
