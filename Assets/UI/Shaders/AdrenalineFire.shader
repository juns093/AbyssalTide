// Blue fire, painted in flat patches, that belongs behind a frame. Inside an orb it licks along the bottom while low
// and fills it when high; blazing, it also climbs up around the frame from behind. With the orb's inside taken by
// something else, the fire burns out of the frame all round instead, taller the higher it is.
// One unit is the outer radius of the frame. The quad is 3.2 units wide, with the frame 0.4 below its middle.
Shader "AbyssalTide/UI/AdrenalineFire"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        [Toggle] _Square ("Square frame, no orb inside", Float) = 0
        _Level ("Level, below zero for no fire", Range(-1, 1)) = 0.5
        _Blaze ("Blaze", Range(0, 1)) = 0
        _FlameTime ("Time", Float) = 0
        _OwnSpeed ("Runs by itself at this speed", Float) = 0
        _InsideFire ("Fire inside the orb (0: around the frame by level instead)", Range(0, 1)) = 1
        _Deep ("Deep", Color) = (0.02, 0.13, 0.5, 1)
        _Mid ("Middle", Color) = (0.06, 0.4, 0.88, 1)
        _Bright ("Bright", Color) = (0.36, 0.8, 1, 1)
        _Core ("Core", Color) = (0.88, 0.98, 1, 1)
        _Back ("Behind the fire", Color) = (0.05, 0.06, 0.1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest [unity_GUIZTestMode]
            Cull Off

            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UiPaint.hlsl"

            #define INNER 0.69 // Hidden under the frame's inner band.

            float _Square, _Level, _Blaze, _FlameTime, _OwnSpeed, _InsideFire;
            float4 _Deep, _Mid, _Bright, _Core, _Back;

            // Premultiplied colour of a flame that is this hot.
            float4 Flame(float heat, float dim)
            {
                float4 color = float4(_Deep.rgb, 1) * Cut(0.30, heat);
                color.rgb = lerp(color.rgb, _Mid.rgb, Cut(0.44, heat));
                color.rgb = lerp(color.rgb, _Bright.rgb, Cut(0.62, heat));
                color.rgb = lerp(color.rgb, _Core.rgb, Cut(0.84, heat));
                color.rgb *= dim;
                return color;
            }

            float Tongues(float2 p, float time)
            {
                float2 q = float2(p.x * 3.4, p.y * 2.0 - time * 1.7);
                float bend = Fbm(q * 0.55 + float2(3.7, time * 0.2)) - 0.5;
                return Fbm(q + float2(bend * 1.9, 0));
            }

            float4 InOrb(float2 p, float r, float time)
            {
                float level = saturate(_Level);
                float lit = step(0, _Level);
                float patches = floor(Fbm(p * 3.1 + 5.0) * 3.0) / 3.0;
                float3 back = _Back.rgb * (0.55 + patches * 0.7) * (1.0 - 0.45 * smoothstep(0.35, INNER, r));
                back += _Deep.rgb * 0.5 * lit * level * (1.0 - smoothstep(0.0, 0.7, length(p - float2(0, -0.25))));

                float bed = -sqrt(max(0.0, INNER * INNER - p.x * p.x));
                float y = (p.y - bed) / (lerp(0.42, 1.5, level) + _Blaze * 0.35);
                float heat = Tongues(p, time) * 1.15 + (1.0 - y) * 0.85 - 0.72 + level * 0.06 + _Blaze * 0.1;
                heat -= p.x * p.x * (1.0 - level) * 0.6;
                float4 fire = Flame(heat, lerp(0.6, 1.0, level)) * lit * _InsideFire;
                return float4(lerp(back, fire.rgb, fire.a), 1) * (1.0 - Cut(INNER, r));
            }

            // Rises all around the outline and is longest at the top, so no edge of it ever shows past the frame.
            float4 AroundFrame(float2 p, float r, float time)
            {
                // How hard it burns: only when blazing, unless the orb's own fire has moved out onto the frame.
                float rim = (1.0 - _InsideFire) * (1.0 - _Square) * step(0.0, _Level);
                float burn = max(_Blaze, saturate(_Level * 25.0) * lerp(0.5, 0.92, saturate(_Level)) * rim);

                float2 side = abs(p) - 0.84;
                float square = length(max(side, 0.0)) + min(max(side.x, side.y), 0.0) + 0.02;
                // Burning out of the frame, the fire starts at its stone edge, not hidden behind it.
                float outside = lerp(r - lerp(0.93, 1.08, rim), square, _Square);
                float up = saturate(p.y / max(r, 0.01) * 0.6 + 0.4); // 0 below, 1 straight up.
                float tall = lerp(0.8, lerp(0.26, 0.8, _Blaze), rim);
                float reach = lerp(lerp(0.07, 0.11, rim), tall, up * up * up) * lerp(0.45, 1.0, burn) * lerp(1.0, 0.7, _Square);
                // Thin tips, wide feet.
                float lick = Tongues(p * float2(1.15, 0.85) + float2(0, 0.6), time);
                float heat = lick * 1.5 + (1.0 - max(outside, 0.0) / reach) * 0.85 - 0.95 - (1.0 - burn) * 1.1;
                heat -= max(0.0, abs(p.x) - 0.95) * 1.6;
                heat -= _Square * saturate(-p.y) * 2.0; // Nothing peeks out at the lower corners.
                float4 fire = Flame(heat, 1.0) * saturate(burn * 2.0);
                fire *= lerp(1.0, Cut(-0.07, outside), _Square); // A slot's own picture stays clear.

                float glow = max(_Blaze, burn * 0.6) * exp(-max(0.0, outside) * 6.0) * lerp(0.3, 0.3 * Cut(-0.07, outside), _Square) * (1.0 - smoothstep(0.2, 0.45, outside));
                fire.rgb += _Mid.rgb * glow * (1.0 - fire.a);
                return fire;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                // The vertex colour's red shifts the flames, so neighbours do not burn alike.
                float time = _FlameTime + _Time.y * _OwnSpeed + input.color.r * 37.0;
                float2 p = input.uv * 3.2 - float2(1.6, 1.2);
                float r = length(p);
                float4 color = AroundFrame(p, r, time);
                float4 orb = InOrb(p, r, time) * (1.0 - _Square);
                color = orb + color * (1.0 - orb.a);
                return color * input.color.a;
            }
            ENDCG
        }
    }
}
