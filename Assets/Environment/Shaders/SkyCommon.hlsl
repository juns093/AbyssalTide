#ifndef ABYSSALTIDE_SKY_COMMON
#define ABYSSALTIDE_SKY_COMMON

#include "../../VFX/Shaders/VfxCommon.hlsl"

// Shared by the skybox and the sea, so reflections always match what is overhead.
float3 SkyGradient(float3 direction, float3 sunDirection, float3 zenith, float3 horizon, float3 sunGlow)
{
    float height = saturate(direction.y);
    float3 color = lerp(horizon, zenith, pow(height, 0.45));
    float toSun = saturate(dot(direction, sunDirection));
    float low = 1.0 - saturate(direction.y * 1.6);
    color += sunGlow * (pow(toSun, 5.0) * 0.35 * low + pow(toSun, 60.0) * 0.6);
    return color;
}

#endif
