// A laid hemp rope: three strands twisted round each other, each a little rounded so the grooves between them sit in
// shadow, with fibres running along the twist. uv.x goes once round the rope, uv.y is metres along it.
Shader "AbyssalTide/Rope"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.62, 0.5, 0.33, 1)
        _ShadeColor ("Shade Color", Color) = (0.2, 0.14, 0.09, 1)
        _Lay ("Metres per turn of a strand", Float) = 0.09
        _Groove ("Groove depth", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadeColor;
            float _Lay;
            half _Groove;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position.xyz);
                output.position = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.position.z);
                return output;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            half4 frag(Varyings input) : SV_Target
            {
                // Three strands winding along: where one meets the next is a dark groove.
                float twist = input.uv.x * 3.0 + input.uv.y / _Lay;
                float across = frac(twist);
                float round = sin(across * PI);                    // 0 in a groove, 1 on a strand's crown
                float groove = 1.0 - smoothstep(0.0, 0.45, round);
                // Fibres: fine streaks laid along each strand's own twist.
                float fibre = Hash(float2(floor(across * 9.0), floor(twist - across) + floor(input.uv.y * 40.0) * 0.01));
                float3 n = normalize(input.normal);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.world));
                half lit = saturate(dot(n, sun.direction) * 0.6 + 0.4) * lerp(0.35, 1.0, sun.shadowAttenuation);
                lit *= 1.0 - groove * _Groove;
                half3 base = _BaseColor.rgb * (0.88 + fibre * 0.22) * (0.85 + round * 0.15);
                // The sun's tint only, not its strength, so the rope keeps its own colour in bright light.
                half3 tint = sun.color / max(max(sun.color.r, sun.color.g), max(sun.color.b, 0.001));
                half3 colour = lerp(_ShadeColor.rgb, base, lit) * lerp(half3(1, 1, 1), tint, 0.3);
                colour += SampleSH(n) * base * 0.12;
                colour = MixFog(colour, input.fog);
                return half4(colour, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
            float4 vert(Attributes input) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(input.position.xyz);
                float3 normal = TransformObjectToWorldNormal(input.normal);
                float4 clip = TransformWorldToHClip(ApplyShadowBias(world, normal, _LightDirection));
                #if UNITY_REVERSED_Z
                    clip.z = min(clip.z, clip.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    clip.z = max(clip.z, clip.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return clip;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
