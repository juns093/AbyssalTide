// The view from under the sea: what is solid bends with a slow swaying of the water, light ripples over it from the
// surface, and it all sinks into blue-green, darker the deeper the eye is and towards the edges.
// Drawn on a quad that always covers the whole view, before the sea itself (it can only bend what is solid), so the
// underside of the waves is drawn over it unbent.
Shader "AbyssalTide/Underwater"
{
    Properties
    {
        _Tint ("Water colour", Color) = (0.05, 0.3, 0.33, 1)
        _Deep ("Deep colour", Color) = (0.01, 0.06, 0.09, 1)
        _Depth ("Eye depth below the surface (m)", Float) = 1
        _Flow ("Flow time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-60" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One Zero
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float4 _Deep;
                float _Depth;
                float _Flow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = float4(v.positionOS.xy, UNITY_NEAR_CLIP_VALUE, 1);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float2 p = uv - 0.5;
                p.x *= _ScaledScreenParams.x / _ScaledScreenParams.y;

                // Slow sway of the whole picture.
                float2 sway = float2(Noise2(p * 3.0 + float2(_Flow * 0.35, 0)), Noise2(p * 3.0 + float2(17.3, _Flow * 0.3))) - 0.5;
                float2 bent = uv + sway * 0.012;
                float3 seen = SampleSceneColor(bent);
                // Where nothing was drawn the sky would show through, which fog never covers: open water instead,
                // light above and black below.
                float raw = SampleSceneDepth(bent);
                #if UNITY_REVERSED_Z
                    bool open = raw < 0.00001;
                #else
                    bool open = raw > 0.99999;
                #endif
                if (open) seen = lerp(_Deep.rgb * 0.5, _Tint.rgb * 0.9, saturate(uv.y * 1.3 - 0.1));

                // Light from the surface, rippling: strongest near the top of the view and when shallow.
                float2 c = p * 5.0 + float2(_Flow * 0.4, _Flow * 0.25);
                float caustic = abs(Noise2(c) - Noise2(c * 1.7 + 9.1));
                caustic = pow(saturate(1.0 - caustic * 3.0), 4.0);
                float shallow = exp(-_Depth / 6.0);
                float top = saturate(uv.y * 1.2);

                float3 water = lerp(_Deep.rgb, _Tint.rgb, shallow);
                float3 colour = seen * lerp(float3(1, 1, 1), float3(0.55, 0.9, 0.95), 0.7);
                colour = lerp(colour, water, 0.28 + 0.3 * (1.0 - shallow));
                colour += _Tint.rgb * caustic * 0.5 * shallow * top;

                float edge = saturate(length(p) * 1.25);
                colour *= 1.0 - edge * edge * 0.55;
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
