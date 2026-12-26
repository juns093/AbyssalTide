// Hand-painted look for textured scenery: buildings, props and plants. Both sides are drawn.
Shader "AbyssalTide/PaintedProp"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _ShadeColor("Dark Dabs", Color) = (0.6, 0.5, 0.55, 1)
        _Saturation("Saturation", Range(0, 1.5)) = 0.8
        [NoScaleOffset][Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 2)) = 0.7
        [Toggle] _VertexTint("Tint By Vertex Colour", Float) = 0
        _Gloss("Highlight", Range(0, 1)) = 0.1
        _Metallic("Metal", Range(0, 1)) = 0
        [Header(Paint)]
        _DabScale("Dabs Per Metre", Float) = 2.2
        _DabTone("Dab Tone", Range(0, 1)) = 0.45
        _DabTilt("Dab Tilt", Range(0, 1)) = 0.35
        _Translucency("Light From Behind", Range(0, 1)) = 0
        _Rim("Edge Light", Range(0, 2)) = 0.35
        [HDR] _EmissionColor("Glow", Color) = (0, 0, 0, 1)
        [Header(Plants)]
        _Cutoff("Cut Out Below Alpha", Range(0, 1)) = 0
        _Sway("Wind Sway (metres at 5 m height)", Range(0, 1)) = 0
        _Round("Shade As One Volume", Range(0, 1)) = 0
        [Toggle] _Follow("Brushwork Moves With The Object", Float) = 0
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST, _BaseColor, _ShadeColor, _EmissionColor;
        float _Saturation, _BumpScale, _VertexTint, _Gloss, _Metallic;
        float _DabScale, _DabTone, _DabTilt, _Translucency, _Rim;
        float _Cutoff, _Sway, _Round, _Follow;
    CBUFFER_END

    TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

    float3 SwayedWorld(float3 positionOS)
    {
        float3 world = TransformObjectToWorld(positionOS);
        float3 root = TransformObjectToWorld(float3(0, 0, 0));
        float height = max(world.y - root.y, 0.0);
        float bend = _Sway * min(height * height / 25.0, height * 0.3);
        // The whole plant bends together with the gust where it stands, so it sways instead of warping.
        float gust = sin(_Time.y * 1.1 + root.x * 0.25 + root.z * 0.18) + 0.4 * sin(_Time.y * 2.7 + root.x * 0.9 + root.z * 0.4);
        world.xz += float2(0.8, 0.35) * gust * bend;
        return world;
    }

    void CutOut(float2 uv)
    {
        clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a - _Cutoff);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Cull Off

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
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "PaintCommon.hlsl"

            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float4 uvFog : TEXCOORD3;
                float3 tint : TEXCOORD4;
                float3 roundNormal : TEXCOORD5;
                float3 patternPosition : TEXCOORD6;
                float3 patternNormal : TEXCOORD7;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionWS = SwayedWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
                output.uvFog = float4(TRANSFORM_TEX(input.uv, _BaseMap), ComputeFogFactor(output.positionCS.z), 0);
                output.tint = lerp(float3(1, 1, 1), input.color.rgb, _VertexTint);
                float3 root = TransformObjectToWorld(float3(0, 0, 0));
                output.roundNormal = output.positionWS - root;
                output.roundNormal.y = abs(output.roundNormal.y) * 0.35 + 0.2;
                // On something that sails, the brushwork is fixed to it, in metres, instead of sliding over it.
                float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
                // Swaying plants keep their brushwork where it is painted, so it does not shimmer as they bend.
                output.patternPosition = _Follow > 0.5 ? input.positionOS.xyz * scale : TransformObjectToWorld(input.positionOS.xyz);
                output.patternNormal = _Follow > 0.5 ? input.normalOS : output.normalWS;
                return output;
            }

            half4 Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float2 uv = input.uvFog.xy;
                float4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                clip(base.a - _Cutoff);
                float3 albedo = base.rgb * input.tint;
                albedo = max(lerp(dot(albedo, float3(0.299, 0.587, 0.114)).xxx, albedo, _Saturation), 0.0) * _BaseColor.rgb;

                // Brushwork runs across pieces, so a wall made of parts reads as one painted wall.
                float3 w = abs(normalize(input.patternNormal)), p = input.patternPosition * _DabScale;
                float2 flat2 = w.y > w.x && w.y > w.z ? p.xz : (w.x > w.z ? p.zy : p.xy);
                float4 dab = Dab(flat2 * float2(1.0, 1.5));
                float4 mass = Dab(flat2 * 0.23 + 11.0);
                float away = saturate(1.0 - distance(_WorldSpaceCameraPos, input.positionWS) / 160.0);
                float tone = saturate(0.55 + ((dab.w - 0.5) * 0.8 * away + (mass.w - 0.5) * 0.6));
                albedo *= lerp(float3(1, 1, 1), lerp(_ShadeColor.rgb, float3(1.12, 1.1, 1.06), tone), _DabTone);

                float3 normal = normalize(input.normalWS) * (front ? 1.0 : -1.0);
                float3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                bump.xy += (dab.xy - 0.5) * _DabTilt * away;
                float3 tangent = normalize(input.tangentWS.xyz);
                float3 bitangent = cross(normalize(input.normalWS), tangent) * input.tangentWS.w;
                normal = normalize(bump.x * tangent + bump.y * bitangent + bump.z * normal);
                normal = normalize(lerp(normal, normalize(input.roundNormal) + float3(dab.x - 0.5, 0, dab.y - 0.5) * 0.6, _Round));

                PaintSurface surface;
                surface.albedo = albedo;
                surface.normal = normal;
                surface.occlusion = lerp(1.0, 0.7 + tone * 0.4, _DabTone);
                surface.gloss = _Gloss;
                surface.metal = _Metallic;
                surface.breakup = dab.y;
                surface.translucency = _Translucency;
                surface.rim = _Rim * (1.0 - _Round);
                surface.softness = 0.0;

                float3 color = PaintLighting(surface, input.positionWS, input.positionCS) + _EmissionColor.rgb * (0.6 + tone * 0.6);
                return half4(MixFog(color, input.uvFog.z), 1);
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection, _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 world = SwayedWorld(input.positionOS.xyz);
                float3 normal = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 toLight = normalize(_LightPosition - world);
                #else
                    float3 toLight = _LightDirection;
                #endif
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world, normal, toLight)));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { UNITY_SETUP_INSTANCE_ID(input); CutOut(input.uv); return 0; }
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

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformWorldToHClip(SwayedWorld(input.positionOS.xyz));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { UNITY_SETUP_INSTANCE_ID(input); CutOut(input.uv); return input.positionCS.z; }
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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformWorldToHClip(SwayedWorld(input.positionOS.xyz));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                CutOut(input.uv);
                return half4(normalize(input.normalWS) * (front ? 1.0 : -1.0), 0);
            }
            ENDHLSL
        }
    }
}
