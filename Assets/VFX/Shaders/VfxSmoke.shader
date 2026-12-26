// Billowing smoke of a blast: thick lumps lit from above, glowing from within for the first moment, then thinning out.
Shader "AbyssalTide/VfxSmoke"
{
    Properties
    {
        _Light ("Lit side", Color) = (0.36, 0.31, 0.31, 1)
        _Shade ("Shaded side", Color) = (0.05, 0.035, 0.04, 1)
        [HDR] _Glow ("Glow inside", Color) = (0.3, 0.015, 0.012, 1)
        _Density ("Density", Range(0, 1)) = 0.92
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Light, _Shade, _Glow;
                float _Density;
            CBUFFER_END

            // Particles: uv.zw is the age and a random number.
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            // How far the cloud bulges out at a point: round lumps on a ball.
            float Bulge(float2 p, float age, float seed)
            {
                float2 q = p * 1.7 + seed * 23.0;
                q += (Noise2(q * 1.3 + age * 0.8) - 0.5) * 0.7;
                float lumps = 1.0 - abs(Noise2(q * 1.5) * 2.0 - 1.0);
                lumps = lumps * 0.6 + (1.0 - abs(Noise2(q * 3.2 + 7.0) * 2.0 - 1.0)) * 0.28 + Noise2(q * 7.0 - age * 1.5) * 0.12;
                return 1.0 - length(p) * 1.15 + (lumps - 0.45) * 0.75;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv.xy * 2.0 - 1.0;
                float age = input.uv.z, seed = input.uv.w;

                float bulge = Bulge(p, age, seed);
                // Light from above, in screen space: the sprites do not turn, so up stays up.
                float lit = saturate(0.45 + (bulge - Bulge(p + float2(0.05, 0.12), age, seed)) * 2.2 + p.y * 0.25);

                float thin = smoothstep(0.35, 1.0, age);
                float alpha = smoothstep(0.02 + thin * 0.55, 0.2 + thin * 0.75, bulge) * (1.0 - smoothstep(0.7, 1.0, age));
                alpha *= smoothstep(1.0, 0.85, length(p)) * _Density * input.color.a;
                float depth = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                alpha *= smoothstep(1.2, 4.0, depth);
                // Melts into the ground instead of being cut off by it.
                float behind = LinearEyeDepth(SampleSceneDepth(input.positionCS.xy / _ScaledScreenParams.xy), _ZBufferParams);
                alpha *= saturate((behind - depth) / 1.2);

                float3 colour = lerp(_Shade.rgb, _Light.rgb, smoothstep(0.2, 0.85, lit)) * input.color.rgb;
                float ember = (1.0 - smoothstep(0.0, 0.3, age)) * smoothstep(0.75, 0.15, lit);
                return half4((colour + _Glow.rgb * ember) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
