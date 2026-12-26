// Additive procedural sprite for particles and quads, so no texture files are needed.
Shader "AbyssalTide/VfxShape"
{
    Properties
    {
        [KeywordEnum(Glow, Star, Ring, Streak, Burst)] _Shape ("Shape", Float) = 0
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Seed ("Seed", Float) = 0
        _Progress ("Progress (ring size, streak fade)", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _SHAPE_GLOW _SHAPE_STAR _SHAPE_RING _SHAPE_STREAK _SHAPE_BURST
            #include "VfxCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Shape;
                float _Seed;
                float _Progress;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float r = length(uv);
                float value = 0.0;

            #if defined(_SHAPE_STAR)
                float2 a = abs(uv);
                float2 tip = saturate(1.0 - a);
                value = exp(-a.y * 38.0 / max(tip.x, 0.05)) * pow(tip.x, 2.0)
                      + exp(-a.x * 38.0 / max(tip.y, 0.05)) * pow(tip.y, 2.0)
                      + exp(-r * 9.0) * 0.8;
            #elif defined(_SHAPE_RING)
                float radius = (1.0 - pow(1.0 - _Progress, 3.0)) * 0.92;
                float width = lerp(0.16, 0.02, _Progress);
                float ragged = Noise2(float2(atan2(uv.y, uv.x) * 6.0 + _Seed, 3.0)) * 0.05;
                value = exp(-abs(r - radius + ragged) / width) * (1.0 - _Progress);
                value *= step(r, 1.0);
            #elif defined(_SHAPE_STREAK)
                float along = saturate(1.0 - abs(uv.x));
                value = exp(-abs(uv.y) * 7.0 / max(along, 0.04)) * pow(along, 0.6);
                value *= 1.0 - smoothstep(0.4, 1.0, _Progress);
            #elif defined(_SHAPE_BURST)
                // Uneven spikes, the look of a blade biting in.
                float angle = atan2(uv.y, uv.x) / TWO_PI + 0.5;
                float spikes = 14.0;
                float id = floor(angle * spikes);
                float local = abs(frac(angle * spikes) - 0.5) * 2.0;
                float reach = lerp(0.25, 1.0, Hash11(id + _Seed * 3.7 + input.color.g));
                value = saturate(1.0 - r / reach) * saturate(1.0 - local * (0.4 + r * 1.6)) * 2.2 + exp(-r * 7.0) * 1.4;
            #else
                value = pow(saturate(1.0 - r), 2.2);
            #endif

                return half4(_Color.rgb * input.color.rgb * (value * input.color.a * _Color.a), 1);
            }
            ENDHLSL
        }
    }
}
