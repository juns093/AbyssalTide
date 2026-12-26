// Skybox: gradient, sun and drifting clouds lit from the sun's side.
Shader "AbyssalTide/StylizedSky"
{
    Properties
    {
        [HDR] _Zenith("Zenith", Color) = (0.05, 0.13, 0.24, 1)
        [HDR] _Horizon("Horizon", Color) = (0.5, 0.42, 0.36, 1)
        [HDR] _SunGlow("Sun Glow", Color) = (1.6, 0.8, 0.35, 1)
        [HDR] _CloudLit("Cloud Lit", Color) = (0.95, 0.68, 0.48, 1)
        [HDR] _CloudShade("Cloud Shade", Color) = (0.14, 0.17, 0.25, 1)
        _Coverage("Cloud Coverage", Range(0, 1)) = 0.52
        _CloudSpeed("Cloud Speed", Float) = 0.006
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SkyCommon.hlsl"
            #include "../../Rendering/Painted/PaintCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Zenith, _Horizon, _SunGlow, _CloudLit, _CloudShade;
                float _Coverage, _CloudSpeed;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.direction = positionOS.xyz;
                return output;
            }

            float Clouds(float2 uv)
            {
                float shape = Fbm(uv) * 0.7 + Fbm(uv * 3.7 + 11.0) * 0.3;
                return shape;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float3 sun = _MainLightPosition.xyz;
                float3 color = SkyGradient(d, sun, _Zenith.rgb, _Horizon.rgb, _SunGlow.rgb);

                float disc = smoothstep(0.9991, 0.9996, dot(d, sun));
                color += disc * _SunGlow.rgb * 9.0;

                // Stretched towards the horizon like a real cloud layer.
                float2 uv = d.xz / (max(d.y, 0.0) + 0.16) * 1.5 + _Time.y * _CloudSpeed * float2(1.0, 0.4);
                // Pushed into angular patches, like strokes of a flat brush.
                uv += (Dab(uv * 5.0).xy - 0.5) * 0.16 + (Dab(uv * 13.0 + 4.0).xy - 0.5) * 0.05;
                float shape = Clouds(uv);
                float threshold = 1.0 - _Coverage;
                float density = (smoothstep(threshold + 0.02, threshold + 0.05, shape) * 0.6 + smoothstep(threshold + 0.10, threshold + 0.13, shape) * 0.4);
                float towardsSun = Clouds(uv + sun.xz * 0.16);
                float lit = saturate(0.5 + (shape - towardsSun) * 4.0);
                lit = smoothstep(0.35, 0.42, lit) * 0.5 + smoothstep(0.62, 0.70, lit) * 0.5;
                float nearSun = pow(saturate(dot(d, sun)), 6.0);
                float3 cloud = lerp(_CloudShade.rgb, _CloudLit.rgb, lit) + _SunGlow.rgb * nearSun * (1.0 - density) * 0.8;
                color = lerp(color, cloud, density * smoothstep(0.015, 0.16, d.y) * 0.92);

                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
