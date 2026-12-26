// Crescent left by a swing. UV x runs along the swing, y from the inner to the outer edge.
Shader "AbyssalTide/SlashArc"
{
    Properties
    {
        [HDR] _CoreColor ("Edge colour", Color) = (3, 2.4, 4, 1)
        [HDR] _EdgeColor ("Body colour", Color) = (0.9, 0.2, 2.2, 1)
        _Dark ("Dark ink inside", Range(0, 1)) = 0.5
        _Width ("Width", Range(0.1, 1)) = 0.8
        _Seed ("Seed", Float) = 0
        _Progress ("Progress", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            // Premultiplied: colour adds light while alpha darkens what is behind.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _EdgeColor;
                float _Dark;
                float _Width;
                float _Seed;
                float _Progress;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float x = input.uv.x;
                float p = _Progress;

                // The head races ahead, the tail catches up and eats the trail.
                float head = (1.0 - pow(1.0 - p, 5.0)) * 1.1;
                float tail = pow(saturate((p - 0.2) / 0.8), 1.4) * 1.2 - 0.15;
                float trail = (1.0 - smoothstep(head - 0.05, head, x)) * smoothstep(tail, tail + 0.3, x);

                float taper = pow(saturate(sin(PI * saturate(x))), 0.55);
                float inner = 1.0 - taper * _Width;
                float band = saturate((input.uv.y - inner) / max(1.0 - inner, 0.001));

                // Glossy like molten light: a white-hot rim, the colour behind it, and a tail torn into tongues.
                // The fine scratches are the only trace of the brush.
                float back = saturate((head - x) / max(head - max(tail, 0.0), 0.15));
                float flow = Fbm(float2(input.uv.y * 11.0 + _Seed * 13.0, x * 2.6 - p * 3.0 + _Seed));
                float scratch = Noise2(float2(input.uv.y * 60.0 + _Seed * 7.0, x * 4.0));

                float outside = 1.0 - smoothstep(0.95, 1.0, band);
                float shape = band - back * 0.3 - (flow - 0.3) * (0.35 + back * 0.95) - smoothstep(0.7, 1.0, scratch) * 0.1;
                float solid = smoothstep(0.0, 0.09, shape) * outside;
                float heat = smoothstep(0.35, 1.0, band) * lerp(1.15, 0.45, back) + (flow - 0.5) * 0.5;

                float fade = trail * (1.0 - smoothstep(0.6, 1.0, p)) * step(0.001, band)
                    * lerp(0.12, 1.0, NearFade(input.positionCS));
                float strongest = max(_CoreColor.r, max(_CoreColor.g, _CoreColor.b));
                float3 colour = lerp(_EdgeColor.rgb * 1.3, _CoreColor.rgb, smoothstep(0.3, 0.7, heat));
                colour = lerp(colour, _CoreColor.rgb * 1.5 + strongest * 0.12, smoothstep(0.72, 0.98, heat));
                float3 light = colour * solid + _EdgeColor.rgb * (pow(band, 1.5) * outside * 0.5 * (1.0 - solid));
                float ink = _Dark * solid * (1.0 - smoothstep(0.3, 0.7, heat) * 0.5);
                return half4(light * fade, saturate(ink * fade));
            }
            ENDHLSL
        }
    }
}
