// A slim beam of light that marks a place. Strongest at the ground, gone at the top, with streaks running upwards.
Shader "AbyssalTide/WaypointBeam"
{
    Properties
    {
        [HDR] _Color("Core", Color) = (1.0, 0.42, 0.16, 1)
        [HDR] _Edge("Edge", Color) = (0.75, 0.05, 0.06, 1)
        _Strength("Strength", Range(0, 1)) = 0.7
        _Near("Fades Closer Than (metres)", Float) = 6
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _Edge;
                float _Strength, _Near;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 along : TEXCOORD2; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.along = float2(atan2(input.positionOS.x, input.positionOS.z), input.positionOS.y * 0.5 + 0.5);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 view = _WorldSpaceCameraPos - input.positionWS;
                // Round in plan only, so looking up at it does not thin it out.
                float facing = saturate(dot(normalize(input.normalWS.xz), normalize(view.xz)));
                float body = facing * facing;
                float up = saturate(input.along.y);
                float streak = sin(input.along.x * 5.0 + up * 9.0 - _Time.y * 2.2) * sin(input.along.x * 3.0 - up * 5.0 - _Time.y * 1.3);
                streak = lerp(0.72, 1.0, smoothstep(-0.1, 0.1, streak));
                float fade = pow(1.0 - up, 1.6) * smoothstep(0.0, 0.01, up);
                fade *= saturate((length(view.xz) - 1.5) / _Near);
                float3 color = lerp(_Edge.rgb, _Color.rgb, smoothstep(0.35, 0.95, body));
                return half4(color * (body * streak * fade * _Strength), 0);
            }
            ENDHLSL
        }
    }
}
