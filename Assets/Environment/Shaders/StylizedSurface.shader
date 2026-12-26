// Painted surface for models that come without textures: broad angular brush dabs instead of fine noise.
Shader "AbyssalTide/StylizedSurface"
{
    Properties
    {
        [KeywordEnum(Wood, Cloth, Sand, Stone, Plain)] _Pattern("Pattern", Float) = 0
        _BaseColor("Base Color", Color) = (0.4, 0.26, 0.16, 1)
        _ShadeColor("Shade Color", Color) = (0.16, 0.09, 0.06, 1)
        _Scale("Pattern Scale", Float) = 1
        _Contrast("Pattern Contrast", Range(0, 1)) = 0.6
        _Bump("Dab Tilt", Range(0, 2)) = 0.6
        _Smoothness("Highlight", Range(0, 1)) = 0.2
        _Metallic("Metallic", Range(0, 1)) = 0
        _Translucency("Light From Behind", Range(0, 1)) = 0
        _Rim("Edge Light", Range(0, 2)) = 0.35
        _Breakup("Ragged Light Edge", Range(0, 1)) = 1
        _Soft("Soft Light Edge", Range(0, 1)) = 0
        [Toggle] _ModelSpace("Pattern Follows Model (Z-up)", Float) = 0
        [Toggle] _Upright("Grain Runs Upwards", Float) = 0
        [Toggle] _Follow("Pattern Moves With The Object (Y-up, metres)", Float) = 0
        [Header(Painted stripe on the sides)]
        _PaintColor("Paint", Color) = (0.1, 0.2, 0.2, 1)
        _PaintMin("Paint From Height", Float) = 0
        _PaintMax("Paint To Height", Float) = 0
        _WetLine("Dark Below Height", Float) = -100
        [Header(Planks baked into vertex colour)]
        [Toggle] _Boards("Each Plank Its Own Colour", Float) = 0
        _BandColor("Dark Band Tint", Color) = (0.3, 0.24, 0.22, 1)
        [Enum(Off, 0, Back, 2)] _Cull("Cull", Float) = 2
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor, _ShadeColor, _PaintColor, _BandColor;
        float _Scale, _Contrast, _Bump, _Smoothness, _Metallic, _Translucency;
        float _ModelSpace, _Upright, _PaintMin, _PaintMax, _WetLine, _Rim, _Boards, _Follow, _Breakup, _Soft;
    CBUFFER_END
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Cull [_Cull]

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local_fragment _PATTERN_WOOD _PATTERN_CLOTH _PATTERN_SAND _PATTERN_STONE _PATTERN_PLAIN
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Rendering/Painted/PaintCommon.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 patternPosition : TEXCOORD2;
                float3 patternNormal : TEXCOORD3;
                float fog : TEXCOORD4;
                float3 board : TEXCOORD5; // x: this plank's own shade, y: how far it sits in the dark band, z: which way it runs
                float height : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.patternPosition = _ModelSpace > 0.5 ? input.positionOS.xzy : output.positionWS;
                output.patternNormal = _ModelSpace > 0.5 ? input.normalOS.xzy : output.normalWS;
                output.height = output.patternPosition.y;
                // On something that sails, the pattern is fixed to it, in metres, instead of sliding over it.
                if (_Follow > 0.5 && _ModelSpace < 0.5)
                {
                    float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
                    output.patternPosition = input.positionOS.xyz * scale;
                    output.patternNormal = input.normalOS;
                }
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.board = _Boards > 0.5 ? input.color.rgb : float3(0.5, 0.0, 0.0);
                return output;
            }

            // tone: 0 shade to 1 base. dab: the brush mark this pixel belongs to.
            void Pattern(float3 p, float3 n, float3 plank, out float tone, out float4 dab)
            {
                float3 w = abs(n);
                float2 uv = w.y > w.x && w.y > w.z ? p.xz : (w.x > w.z ? p.zy : p.xy);
                #if defined(_PATTERN_CLOTH)
                    uv = w.z > w.x ? p.xy : p.zy;
                    dab = Dab(uv * float2(1.5, 0.8) + Fbm(uv * 0.5) * 0.8);
                    float seam = smoothstep(0.035, 0.015, abs(frac(uv.x / 1.4) - 0.5));
                    tone = 0.35 + Fbm(uv * 0.45 + 3.0) * 0.4 + dab.w * 0.35 - seam * 0.25;
                #elif defined(_PATTERN_SAND)
                    float2 bent = uv + (Fbm(uv * 0.25) - 0.5) * 3.0;
                    dab = Dab(bent * float2(0.7, 1.7));
                    float4 small = Dab(bent * float2(1.9, 4.2) + 9.0);
                    tone = Fbm(uv * 0.12) * 0.9 - 0.05 + dab.w * 0.2 + small.w * 0.12;
                #elif defined(_PATTERN_STONE)
                    float2 bent = uv + (Fbm(uv * 0.7) - 0.5) * 0.5;
                    float4 block = Dab(bent * float2(0.45, 0.62));
                    float4 mass = Dab(bent * float2(0.11, 0.17));
                    dab = Dab(bent * float2(1.3, 1.9) + block.xy * 20.0);
                    float crack = smoothstep(0.05, 0.015, block.z) * step(0.35, block.w);
                    tone = 0.05 + mass.w * 0.3 + block.w * 0.35 + dab.w * 0.35 - crack * 0.5;
                    dab.xy = lerp(dab.xy, block.xy, 0.6);
                #elif defined(_PATTERN_PLAIN)
                    dab = Dab(uv * float2(2.2, 3.4));
                    tone = 0.45 + dab.w * 0.55;
                #else
                    // Boards with their own colour, then long strokes pulled along the grain.
                    float along = _Upright > 0.5 ? p.y : p.z;
                    float across = w.y > w.x && _Upright < 0.5 ? p.x : (_Upright > 0.5 ? (w.x > w.z ? p.z : p.x) : p.y);
                    // Faces looking along the grain (a ship's bow and stern) take their boards across, not stretched to streaks.
                    if (_Upright < 0.5 && w.z > w.x && w.z > w.y) along = p.x;
                    float row = floor(across * 3.6), inside = frac(across * 3.6);
                    float board = floor(along * 0.3 + Hash11(row + 2.0) * 7.0);
                    float tint = Hash21(float2(row, board));
                    float gap = smoothstep(0.09, 0.03, min(inside, 1.0 - inside)) * (1.0 - _Upright);
                    // A model with real planks: they bring their own shade and edges, so no painted rows.
                    // The grain follows each piece's own length, so a slanted spar or a plank round the bow is not striped.
                    if (_Boards > 0.5)
                    {
                        float3 axis = plank.z < 0.33 ? float3(1, 0, 0) : (plank.z < 0.66 ? float3(0, 1, 0) : float3(0, 0, 1));
                        float3 rest = (1.0 - axis) * (1.0 - w);
                        along = dot(p, axis);
                        across = rest.x >= rest.y && rest.x >= rest.z ? p.x : (rest.y >= rest.z ? p.y : p.z);
                        tint = plank.x;
                        gap = 0.0;
                    }
                    dab = Dab(float2(along * 0.9 + tint * 13.0, across * 9.0));
                    tone = 0.3 + (tint - 0.5) * 0.55 + dab.w * 0.55 - gap * 0.45;
                #endif
                tone = saturate(tone);
            }

            half4 Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 normal = normalize(input.normalWS) * (front ? 1.0 : -1.0);
                float3 p = input.patternPosition * _Scale;
                float3 pn = normalize(input.patternNormal);
                float tone;
                float4 dab;
                Pattern(p, pn, input.board, tone, dab);

                // Dabs smaller than a pixel would shimmer, so they settle into one colour far away.
                float away = saturate(1.0 - distance(_WorldSpaceCameraPos, input.positionWS) / 260.0);
                tone = lerp(0.6, tone, away * 0.8 + 0.2);

                float3 albedo = lerp(_ShadeColor.rgb, _BaseColor.rgb, lerp(1.0, tone, _Contrast));
                albedo *= lerp(1.0, float3(1.06, 0.97, 0.98), (dab.x - 0.5) * 2.0);
                albedo *= lerp(1.0, _BandColor.rgb, input.board.y);

                float height = input.height;
                float side = smoothstep(0.75, 0.5, abs(pn.y));
                float chips = (tone - 0.5) * 0.16;
                float paint = smoothstep(_PaintMin - 0.02, _PaintMin + 0.02, height + chips) * (1.0 - smoothstep(_PaintMax - 0.02, _PaintMax + 0.02, height + chips)) * side;
                albedo = lerp(albedo, _PaintColor.rgb * (0.55 + tone * 0.7), paint * smoothstep(0.08, 0.2, tone));

                float wet = 1.0 - smoothstep(_WetLine - 0.1, _WetLine + 0.25, height + chips * 2.0);
                albedo *= lerp(1.0, 0.4, wet);

                float3 tilt = float3(dab.x, dab.w, dab.y) - 0.5;
                tilt -= normal * dot(tilt, normal);
                normal = normalize(normal + tilt * _Bump * 0.45 * away);

                PaintSurface surface;
                surface.albedo = albedo;
                surface.normal = normal;
                surface.occlusion = lerp(1.0, saturate(0.65 + tone * 0.5), _Contrast);
                surface.gloss = _Smoothness * lerp(0.4, 1.0, tone);
                surface.metal = _Metallic;
                // Flat ground in a low sun sits right at a step of the light: ragged there it reads as pits.
                surface.breakup = lerp(0.5, dab.y, _Breakup);
                surface.translucency = _Translucency;
                surface.rim = _Rim;
                surface.softness = _Soft;

                float3 color = PaintLighting(surface, input.positionWS, input.positionCS);
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float3 normal = TransformObjectToWorldNormal(input.normalOS);
                float4 clip = TransformWorldToHClip(ApplyShadowBias(world, normal, _LightDirection));
                return ApplyShadowClamping(clip);
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half4 Frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                return half4(normalize(input.normalWS) * (front ? 1.0 : -1.0), 0);
            }
            ENDHLSL
        }
    }
}
