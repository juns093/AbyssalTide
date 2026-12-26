#ifndef ABYSSALTIDE_VFX_COMMON
#define ABYSSALTIDE_VFX_COMMON

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float Hash11(float n)
{
    return frac(sin(n * 127.1) * 43758.5453);
}

float Hash21(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

// Whole-number hash: neighbouring cells always agree, where the sine hash drifts apart as time grows
// and leaves straight seams in moving noise.
float HashCell(float2 cell)
{
    int2 c = int2(cell);
    uint n = uint(c.x) * 1597334673u ^ uint(c.y) * 3812015801u;
    n = (n ^ (n >> 15)) * 2246822519u;
    n ^= n >> 13;
    return float(n & 0xFFFFFFu) / 16777216.0;
}

float Noise2(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = HashCell(i);
    float b = HashCell(i + float2(1, 0));
    float c = HashCell(i + float2(0, 1));
    float d = HashCell(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float Fbm(float2 p)
{
    return Noise2(p) * 0.55 + Noise2(p * 2.1 + 17.3) * 0.3 + Noise2(p * 4.3 + 41.7) * 0.15;
}

// Effects thin out right in front of the camera so they never white out the view.
float NearFade(float4 positionCS)
{
    return smoothstep(1.5, 4.6, LinearEyeDepth(positionCS.z, _ZBufferParams));
}

#endif
