// A small four-pointed glint, drawn on a quad that always faces the camera: a hot core, two long thin rays and two
// short diagonal ones. Added on top of what is behind it, so it only ever brightens. _Amount fades it in and out.
Shader "AbyssalTide/BladeGlint"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.96, 0.88, 1)
        _Amount ("Amount", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Amount;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float2 p : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position.xyz);
                output.p = input.uv * 2.0 - 1.0;
                return output;
            }

            // A thin ray along x, fading to nothing at the given length.
            float Ray(float2 p, float length, float thin)
            {
                float along = saturate(1.0 - abs(p.x) / length);
                return exp(-abs(p.y) * thin) * along * along;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.p;
                float core = exp(-dot(p, p) * 70.0);
                float rays = Ray(p, 1.0, 110.0) + Ray(p.yx, 0.8, 110.0);
                float2 q = float2(p.x + p.y, p.x - p.y) * 0.7071;
                float diagonal = (Ray(q, 0.38, 150.0) + Ray(q.yx, 0.38, 150.0)) * 0.6;
                float glint = core * 1.6 + rays + diagonal;
                return half4(_Color.rgb * glint * _Amount, 0);
            }
            ENDHLSL
        }
    }
}
