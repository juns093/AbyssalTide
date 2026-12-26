// Stylised fire with a white-hot heart and a red glow. A trace of dry brush frays the tails.
Shader "AbyssalTide/VfxFire"
{
    Properties
    {
        [KeywordEnum(Comet, Petals, Swirl)] _Form ("Form", Float) = 0
        [HDR] _Core ("Core", Color) = (5, 4.4, 3.2, 1)
        [HDR] _Hot ("Hot", Color) = (4, 2.1, 0.45, 1)
        [HDR] _Mid ("Middle", Color) = (2.8, 0.75, 0.08, 1)
        [HDR] _Edge ("Edge and glow", Color) = (1.5, 0.16, 0.05, 1)
        _Seed ("Seed", Float) = 0
        _Progress ("Progress", Range(0, 1)) = 0.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+15" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _FORM_COMET _FORM_PETALS _FORM_SWIRL
            #include "VfxCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Core, _Hot, _Mid, _Edge;
                float _Form, _Seed, _Progress;
            CBUFFER_END

            // Petals are particles and bring their age and a random number along in uv.zw.
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.color = 1;
                output.uv = float4(input.uv.xy, _Progress, _Seed);
            #if defined(_FORM_COMET)
                // The comet lies along its own Z, nose forward, and turns its flat side to the camera.
                float3 start = TransformObjectToWorld(float3(0, 0, 0));
                float3 along = TransformObjectToWorld(float3(0, 0, 1)) - start;
                float width = length(TransformObjectToWorld(float3(1, 0, 0)) - start);
                float3 centre = start + along * input.uv.x;
                float3 side = normalize(cross(along, GetCameraPositionWS() - centre) + float3(0, 1e-4, 0));
                output.positionCS = TransformWorldToHClip(centre + side * ((input.uv.y - 0.5) * width));
            #else
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                #if defined(_FORM_PETALS)
                output.color = input.color;
                output.uv = input.uv;
                #endif
            #endif
                return output;
            }

            float3 Ramp(float heat)
            {
                float3 colour = lerp(_Edge.rgb, _Mid.rgb, smoothstep(0.05, 0.35, heat));
                colour = lerp(colour, _Hot.rgb, smoothstep(0.38, 0.72, heat));
                return lerp(colour, _Core.rgb, smoothstep(0.78, 1.0, heat));
            }

            // Leaf between two ends: bulges early, runs out in a point.
            float Leaf(float along, float across, float thickness)
            {
                float t = saturate(along);
                float half_ = thickness * pow(t, 0.5) * (1.0 - t) * 2.4;
                return (1.0 - abs(across) / max(half_, 1e-4)) * step(0.001, along) * step(along, 0.999);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv.xy;
                float age = input.uv.z, seed = input.uv.w;
                float shape, heat, halo, fade = 1.0;

            #if defined(_FORM_COMET)
                float back = 1.0 - uv.x, y = uv.y * 2.0 - 1.0, a = abs(y);
                float flow = Fbm(float2(back * 5.0 - age * 9.0 + seed * 5.0, y * 4.0 + seed * 11.0));

                float body = sqrt(saturate(back / 0.13)) * lerp(0.36, 0.07, smoothstep(0.1, 0.95, back));
                shape = 1.0 - abs(y + (flow - 0.5) * 0.35 * back) / max(body, 1e-3);
                shape -= max(0.0, flow - 0.35) * 3.2 * smoothstep(0.25, 1.0, back);
                // Leaves swept back from the nose, three on each side.
                for (int i = 0; i < 3; i++)
                {
                    float chance = Hash11(seed * 3.1 + i * 7.0 + step(0.0, y) * 13.0);
                    float from = 0.03 + i * 0.07, reach = lerp(0.24, 0.4, chance);
                    float t = (back - from) / reach;
                    float line_ = lerp(0.95, 0.5, i * 0.5) * lerp(0.7, 1.0, chance) * pow(saturate(t), 0.6);
                    shape = max(shape, Leaf(t, a - line_, 0.17) * 0.85);
                }
                shape -= smoothstep(0.6, 0.95, Noise2(float2(back * 3.0 + seed, y * 22.0))) * 0.3 * smoothstep(0.15, 0.7, back);
                shape -= smoothstep(0.3, 1.0, age) * (0.5 + back);
                heat = shape * lerp(1.6, 0.25, smoothstep(0.0, 0.55, back));
                halo = exp(-a * 3.2) * smoothstep(1.0, 0.5, back) * smoothstep(0.0, 0.12, back) * (1.0 - a * a) * 0.35;
                fade = smoothstep(1.0, 0.7, age);
            #elif defined(_FORM_PETALS)
                float2 p = uv * 2.0 - 1.0;
                float r = length(p), count = 19.0;
                float turn = (atan2(p.y, p.x) / TWO_PI + 0.5 + r * 0.05) * count;
                shape = 0.0;
                for (int i = -1; i <= 1; i++)
                {
                    float id = fmod(floor(turn) + i + count, count);
                    float chance = Hash11(id + seed * 17.0);
                    float across = (turn - floor(turn) - 0.5 - i - (chance - 0.5) * 0.95) / count * TWO_PI * max(r, 0.04);
                    float reach = lerp(0.22, 0.97, chance * chance) * lerp(0.75, 1.0, sqrt(age));
                    shape = max(shape, Leaf((r - 0.04 - age * 0.35) / reach, across, lerp(0.022, 0.05, frac(chance * 7.3)) * (1.0 - age * 0.6)));
                }
                // The ball in the middle is a boiling lump, not a disc.
                float boil = Fbm(p * 5.0 + seed * 9.0 - age * 2.0);
                float middle = 1.0 - (r + (boil - 0.5) * 0.28) / max(0.36 * (1.0 - age * 1.2), 1e-3);
                shape = max(shape, middle * step(age, 0.75));
                heat = shape * 0.55 + (1.0 - r) * 0.5 - age * 0.35;
                halo = pow(saturate(1.0 - r), 2.5) * 0.7 * (1.0 - age);
                fade = smoothstep(1.0, 0.6, age);
            #else
                // Loose strands whirling outwards.
                float2 p = uv * 2.0 - 1.0;
                float r = length(p), angle = atan2(p.y, p.x);
                float radius = (1.0 - pow(1.0 - age, 3.0)) * 0.86;
                shape = 0.0;
                halo = exp(-abs(r - radius * 0.9) * 11.0) * 0.4;
                for (int i = 0; i < 4; i++)
                {
                    float wave = sin(angle * (2.0 + i) + seed * 5.0 + i * 2.1 + age * 6.0) * 0.07;
                    float run = frac(angle / TWO_PI + Hash11(seed + i * 5.0) - age * 0.7);
                    float stroke = smoothstep(0.0, 0.3, run) * smoothstep(1.0, 0.92, run);
                    float width = lerp(0.055, 0.02, age) * stroke * lerp(0.7, 1.0, Noise2(float2(run * 30.0, i + seed)));
                    shape = max(shape, 1.0 - abs(r - radius * (1.0 - i * 0.1) - wave) / max(width, 1e-4));
                }
                heat = shape * lerp(0.95, 0.4, age);
                fade = smoothstep(1.0, 0.5, age) * step(r, 0.99);
                halo *= smoothstep(1.0, 0.85, r);
            #endif

                fade *= input.color.a * lerp(0.15, 1.0, smoothstep(1.0, 3.2, LinearEyeDepth(input.positionCS.z, _ZBufferParams)));
                float solid = smoothstep(0.0, 0.14, shape);
                float3 colour = Ramp(heat) * solid + _Edge.rgb * halo * (1.0 - solid);
                return half4(colour * input.color.rgb * fade, solid * fade * 0.75);
            }
            ENDHLSL
        }
    }
}
