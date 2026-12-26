// Lumps of an explosion: white-hot at first, then charred black with glowing cracks, then crumbling away.
Shader "AbyssalTide/VfxEmber"
{
    Properties
    {
        [HDR] _Core ("Core", Color) = (5, 4.4, 3.2, 1)
        [HDR] _Hot ("Hot", Color) = (4, 2.1, 0.45, 1)
        [HDR] _Mid ("Middle", Color) = (2.8, 0.75, 0.08, 1)
        [HDR] _Edge ("Edge and glow", Color) = (1.5, 0.16, 0.05, 1)
        _Char ("Char", Color) = (0.03, 0.02, 0.025, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Core, _Hot, _Mid, _Edge, _Char;
            CBUFFER_END

            // Mesh particles: uv.zw is the age and a random number.
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float2 life : TEXCOORD2; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 normal = TransformObjectToWorldNormal(input.normalOS);
                float3 position = TransformObjectToWorld(input.positionOS.xyz);
                float lump = Noise2(normal.xy * 2.6 + input.uv.w * 31.0) + Noise2(normal.zy * 2.6 - input.uv.w * 17.0) - 1.0;
                position += normal * lump * 0.14;
                output.positionCS = TransformWorldToHClip(position);
                output.normalWS = normal;
                output.viewWS = GetCameraPositionWS() - position;
                output.life = input.uv.zw;
                return output;
            }

            float Around(float3 n, float scale, float seed)
            {
                float3 w = n * n;
                return Fbm(n.yz * scale + seed) * w.x + Fbm(n.zx * scale + seed * 1.7) * w.y + Fbm(n.xy * scale - seed) * w.z;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float age = input.life.x, seed = input.life.y * 40.0;

                float hole = Around(n, 3.2, seed + 9.0) + 0.12 - smoothstep(0.45, 1.0, age) * 1.0;
                // Crumbles away right in front of the camera, so it never fills the view.
                hole -= (1.0 - smoothstep(1.5, 4.0, LinearEyeDepth(input.positionCS.z, _ZBufferParams))) * 0.9;
                clip(hole);

                float warp = Around(n, 2.0, seed + 3.0);
                float crack = 1.0 - abs(Around(n, 3.0, seed + warp * 1.6) * 2.0 - 1.0);
                float heat = smoothstep(0.84, 1.0, crack) * lerp(1.0, 0.5, age);
                // Everything glows for the first moment, then cools down to the cracks.
                heat = max(heat, (1.0 - smoothstep(0.0, 0.2, age - (crack - 0.6) * 0.25)) * 0.85);
                heat = max(heat, smoothstep(0.09, 0.0, hole) * 0.75);

                float rim = pow(1.0 - saturate(dot(n, normalize(input.viewWS))), 3.0);
                float3 colour = _Char.rgb * (0.6 + 0.8 * saturate(n.y)) + _Edge.rgb * rim * 1.1 * (1.0 - age);
                colour = lerp(colour, _Edge.rgb, smoothstep(0.02, 0.15, heat));
                colour = lerp(colour, _Mid.rgb, smoothstep(0.12, 0.35, heat));
                colour = lerp(colour, _Hot.rgb, smoothstep(0.35, 0.65, heat));
                colour = lerp(colour, _Core.rgb, smoothstep(0.65, 1.0, heat));
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
