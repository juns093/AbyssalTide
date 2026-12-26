// Translucent lilac shell that swells and tears apart. Used on a sphere mesh.
Shader "AbyssalTide/EnergyDome"
{
    Properties
    {
        [HDR] _RimColor ("Rim colour", Color) = (2.2, 1.3, 3.6, 1)
        [HDR] _FillColor ("Fill colour", Color) = (0.25, 0.1, 0.6, 1)
        _RimPower ("Rim power", Range(0.5, 8)) = 2.6
        _Seed ("Seed", Float) = 0
        _Progress ("Progress", Range(0, 1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _RimColor;
                float4 _FillColor;
                float _RimPower;
                float _Seed;
                float _Progress;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                output.positionOS = input.positionOS.xyz * 2.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float facing = abs(dot(normalize(input.normalWS), normalize(input.viewWS)));
                float rim = pow(saturate(1.0 - facing), _RimPower);

                float3 q = input.positionOS;
                float wisps = Fbm(float2(atan2(q.x, q.z) * 2.0 + _Seed, q.y * 5.0 - _Progress * 3.0));
                float bands = smoothstep(0.55, 0.8, Fbm(float2(q.y * 9.0 + q.x * 3.0 + _Seed, q.z * 2.0 + _Progress * 2.0)));

                // Holes open up as it dies, so it tears instead of simply fading.
                float tear = smoothstep(_Progress * 1.15 - 0.35, _Progress * 1.15 - 0.1, wisps + 0.1);
                float fade = (1.0 - smoothstep(0.5, 1.0, _Progress)) * smoothstep(0.0, 0.08, _Progress);
                float3 light = _RimColor.rgb * rim * (0.6 + wisps) + _FillColor.rgb * (0.25 + bands);
                return half4(light * tear * fade * NearFade(input.positionCS), 1);
            }
            ENDHLSL
        }
    }
}
