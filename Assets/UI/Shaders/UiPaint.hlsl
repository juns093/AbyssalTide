#ifndef ABYSSALTIDE_UI_PAINT
#define ABYSSALTIDE_UI_PAINT

#include "UnityCG.cginc"

struct Attributes { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
struct Varyings { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

Varyings Vert(Attributes input)
{
    Varyings output;
    output.vertex = UnityObjectToClipPos(input.vertex);
    output.color = input.color;
    output.uv = input.uv;
    return output;
}

float Hash(float2 cell)
{
    int2 c = int2(cell);
    uint n = uint(c.x) * 1597334673u ^ uint(c.y) * 3812015801u;
    n = (n ^ (n >> 15)) * 2246822519u;
    n ^= n >> 13;
    return float(n & 0xFFFFFFu) / 16777216.0;
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
}

float Fbm(float2 p)
{
    return Noise(p) * 0.58 + Noise(p * 2.1 + 17.3) * 0.28 + Noise(p * 4.3 + 41.7) * 0.14;
}

// A step with an edge about one pixel soft, for flat painted patches.
float Cut(float limit, float value)
{
    float soft = max(fwidth(value), 1e-4) * 0.8;
    return smoothstep(limit - soft, limit + soft, value);
}

#endif
