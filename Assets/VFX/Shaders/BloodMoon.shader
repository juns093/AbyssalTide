// The red moon of the swordsman's second awakening. Used on a sphere mesh: a dark crimson body that burns at the
// edge, with veins that slowly crawl over it and split open, glowing, as _Crack rises before it bursts.
Shader "AbyssalTide/BloodMoon"
{
    Properties
    {
        [HDR] _RimColor ("Rim colour", Color) = (6, 0.35, 0.25, 1)
        _BodyColor ("Body colour", Color) = (0.42, 0.02, 0.03, 1)
        [HDR] _VeinColor ("Vein colour", Color) = (6, 0.22, 0.14, 1)
        _RimPower ("Rim power", Range(0.5, 8)) = 2.2
        _Crack ("Crack", Range(0, 1)) = 0
        _Alpha ("Alpha", Range(0, 1)) = 1
        _Flow ("Flow time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+4" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _RimColor;
                float4 _BodyColor;
                float4 _VeinColor;
                float _RimPower;
                float _Crack;
                float _Alpha;
                float _Flow;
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
                output.positionOS = normalize(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float facing = saturate(dot(normalize(input.normalWS), normalize(input.viewWS)));
                float rim = pow(1.0 - facing, _RimPower);

                float3 q = input.positionOS;
                float2 uv = float2(atan2(q.x, q.z) * 1.6, q.y * 3.2);
                // Dark seas and lighter lands, like a real moon, turning slowly.
                float land = Fbm(uv * 1.3 + float2(_Flow * 0.05, 0.0));
                // Ridged noise: thin lines where the noise crosses its middle.
                float n = Fbm(uv * 2.4 + float2(_Flow * 0.12, 7.0));
                float vein = 1.0 - saturate(abs(n - 0.5) * lerp(16.0, 6.0, _Crack));
                vein = pow(vein, 3.0);
                float open = smoothstep(0.0, 1.0, _Crack);

                float3 colour = _BodyColor.rgb * (0.55 + land * 0.9);
                colour += _RimColor.rgb * rim;
                colour += _VeinColor.rgb * vein * lerp(0.08, 1.0, open);
                // Close to bursting the whole face heats up.
                colour += _VeinColor.rgb * 0.35 * smoothstep(0.75, 1.0, _Crack);
                return half4(colour, _Alpha);
            }
            ENDHLSL
        }
    }
}
