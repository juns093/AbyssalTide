// Cuts scorched into the ground: thin dark lines with a glowing rim. Drawn on a flat quad.
Shader "AbyssalTide/GroundSlash"
{
    Properties
    {
        [HDR] _GlowColor ("Glow colour", Color) = (1.6, 0.35, 3.2, 1)
        _CutColor ("Cut colour", Color) = (0.03, 0.0, 0.06, 1)
        [IntRange] _Lines ("Lines", Range(1, 12)) = 7
        _AngleSpread ("Angle spread", Range(0, 3.1416)) = 3.1416
        _OffsetSpread ("Offset spread", Range(0, 1)) = 0.35
        _LineWidth ("Line width", Range(0.002, 0.2)) = 0.022
        _Seed ("Seed", Float) = 0
        _Reveal ("Reveal", Range(0, 1)) = 1
        _Fade ("Fade", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _GlowColor;
                float4 _CutColor;
                float _Lines;
                float _AngleSpread;
                float _OffsetSpread;
                float _LineWidth;
                float _Seed;
                float _Reveal;
                float _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float cut = 0.0;
                float glow = 0.0;

                [loop]
                for (int i = 0; i < (int)_Lines; i++)
                {
                    float id = i + _Seed * 7.31;
                    float angle = (Hash11(id + 1.7) - 0.5) * _AngleSpread;
                    float offset = (Hash11(id + 5.3) - 0.5) * 2.0 * _OffsetSpread;
                    float halfLength = lerp(0.6, 0.97, Hash11(id + 9.1));

                    float s, c;
                    sincos(angle, s, c);
                    float along = dot(input.uv, float2(s, c));
                    float across = dot(input.uv, float2(c, -s)) - offset;

                    // Each line is drawn from one end to the other, one after the next.
                    float start = i / _Lines * 0.6;
                    float drawn = saturate((_Reveal - start) / 0.4);
                    float visible = 1.0 - smoothstep(drawn * 2.2 - 1.1, drawn * 2.2 - 1.0, along / halfLength);

                    float taper = saturate(1.0 - pow(abs(along) / halfLength, 2.0));
                    float width = _LineWidth * taper;
                    float d = abs(across);
                    cut = max(cut, (1.0 - smoothstep(width * 0.55, width + 0.0005, d)) * visible * step(0.001, taper));
                    glow += exp(-d / (width * 1.6 + 0.0005)) * taper * visible;
                }

                float pulse = 0.8 + 0.2 * sin(_Time.y * 7.0 + _Seed);
                float edgeFade = 1.0 - smoothstep(0.85, 1.0, max(abs(input.uv.x), abs(input.uv.y)));
                float3 light = _GlowColor.rgb * saturate(glow) * (1.0 - cut) * pulse;
                float alpha = saturate(cut * 0.95 + saturate(glow) * 0.35);
                float visibility = _Fade * edgeFade;
                return half4((light + _CutColor.rgb * cut) * visibility, alpha * visibility);
            }
            ENDHLSL
        }
    }
}
