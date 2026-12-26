// What the gunner's eye potion does to the view. While it works (_Focus) the edges close in a little, darker, and a
// faint warm flash opens it (_Flash). When it wears off (_Blind) the left eye gives out: the left edge is nearly black,
// fading towards the middle with a ragged brushy boundary, and the left part of the view is blurred, as a short-sighted
// eye sees. Drawn on a quad that covers the whole view, after the world and before the HUD.
Shader "AbyssalTide/EyeStrain"
{
    Properties
    {
        _Focus ("Sharp sight", Range(0, 1)) = 0
        _Flash ("Opening flash", Range(0, 1)) = 0
        _Blind ("Left eye gone", Range(0, 1)) = 0
        _Clock ("Time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha // premultiplied: only what it covers changes, effects elsewhere stay
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Focus;
                float _Flash;
                float _Blind;
                float _Clock;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = float4(v.positionOS.xy, UNITY_NEAR_CLIP_VALUE, 1);
                return o;
            }

            // A soft disc of taps round uv, for the short-sighted blur.
            float3 Blurred(float2 uv, float radius)
            {
                float3 sum = SampleSceneColor(uv);
                float aspect = _ScaledScreenParams.y / _ScaledScreenParams.x;
                [unroll] for (int i = 0; i < 12; i++)
                {
                    float a = i * 2.39996;               // golden angle
                    float r = sqrt((i + 0.5) / 12.0) * radius;
                    sum += SampleSceneColor(uv + float2(cos(a) * aspect, sin(a)) * r);
                }
                return sum / 13.0;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float2 p = uv - 0.5;
                p.x *= _ScaledScreenParams.x / _ScaledScreenParams.y;
                float3 cover = 0;   // what is laid over the picture, premultiplied
                float alpha = 0;

                // ---- After: the left eye ----
                if (_Blind > 0.001)
                {
                    // A ragged boundary that drifts slowly, so it reads as a failing eye, not a cut screen.
                    float rag = (Fbm(float2(uv.y * 5.0, _Clock * 0.15)) - 0.5) * 0.12;
                    float x = uv.x + rag;
                    float blurAmount = saturate((0.62 - x) / 0.42) * _Blind;
                    float dark = smoothstep(0.52, 0.14, x) * _Blind;
                    float w = max(saturate(blurAmount * 1.4), dark);
                    if (w > 0.001)
                    {
                        float3 seen = Blurred(uv, 0.03 * blurAmount + 0.004);
                        // Washed out and greyer where it blurs, then black at the very edge.
                        float grey = dot(seen, float3(0.3, 0.59, 0.11));
                        seen = lerp(seen, grey.xxx * 0.8, blurAmount * 0.45);
                        seen *= 1.0 - dark * (0.35 + 0.65 * dark) * 0.98;
                        cover = seen * w;
                        alpha = w;
                    }
                }

                // ---- While it works: the edges close in, a warm flash as it opens ----
                if (_Focus > 0.001 || _Flash > 0.001)
                {
                    float edge = saturate(length(p) * 1.35 - 0.25);
                    float shade = edge * edge * 0.45 * _Focus;
                    cover *= 1.0 - shade;
                    alpha = 1.0 - (1.0 - alpha) * (1.0 - shade);
                    cover += float3(1.0, 0.85, 0.6) * _Flash * _Flash * 0.35 * (1.0 - edge * 0.6);
                }
                return half4(max(cover, 0), saturate(alpha));
            }
            ENDHLSL
        }
    }
}
