// Hand-painted look for characters and their gear: flat planes of colour, ragged light edge, no plastic shine.
Shader "AbyssalTide/PaintedCharacter"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        [NoScaleOffset][Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 1)) = 0.35
        [NoScaleOffset] _MetallicGlossMap("Metallic (R)", 2D) = "white" {}
        _Metallic("Metal", Range(0, 1)) = 1
        _Gloss("Highlight", Range(0, 1)) = 0.35
        [Header(Paint)]
        _Lift("Open Up Darks", Range(0, 1)) = 0.3
        _PaleTint("Hair Tint", Color) = (0.78, 0.83, 0.76, 1)
        _Warmth("Warmth", Range(-1, 1)) = 0.2
        _DabScale("Dabs Across Texture", Float) = 70
        _DabTone("Dab Tone", Range(0, 1)) = 0.3
        _DabTilt("Dab Tilt", Range(0, 1)) = 0.3
        _Facet("Faceted Planes", Range(0, 1)) = 0.4
        _Rim("Edge Light", Range(0, 2)) = 0.8
        [HDR] _EmissionColor("Emission", Color) = (0, 0, 0, 1)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST, _BaseColor, _EmissionColor, _PaleTint;
        float _BumpScale, _Metallic, _Gloss, _Lift, _Warmth;
        float _DabScale, _DabTone, _DabTilt, _Facet, _Rim;
    CBUFFER_END
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }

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

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float fog : TEXCOORD4;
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
                output.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                float metal = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv).r * _Metallic;

                // Near-black leather still needs to show its planes.
                float light = dot(albedo, float3(0.299, 0.587, 0.114));
                albedo = lerp(pow(max(albedo, 0.0001), 1.0 - _Lift * 0.5), albedo, smoothstep(0.04, 0.2, light));

                // Hair is the pale part with little colour in it; skin is pale but pinker.
                float strongest = max(albedo.r, max(albedo.g, albedo.b));
                float colourful = (strongest - min(albedo.r, min(albedo.g, albedo.b))) / max(strongest, 0.001);
                float hair = smoothstep(0.48, 0.34, colourful) * smoothstep(0.22, 0.4, light);
                float skin = smoothstep(0.38, 0.5, colourful) * smoothstep(0.28, 0.45, light);
                albedo *= lerp(float3(1, 1, 1), _PaleTint.rgb, hair);
                albedo *= lerp(float3(1, 1, 1), float3(1.10, 1.0, 0.86), _Warmth);

                // Skin and hair stay calm, cloth and leather carry the brushwork.
                float busy = lerp(1.0, 0.3, smoothstep(0.2, 0.45, light)) * (1.0 - skin * 0.8);
                float4 dab = Dab(input.uv * _DabScale);
                float4 fine = Dab(input.uv * _DabScale * float2(2.7, 1.9) + 5.0);
                float tone = (dab.w - 0.5) * 0.7 + (fine.w - 0.5) * 0.3;
                albedo *= 1.0 + tone * _DabTone * busy * 1.6;
                albedo = lerp(albedo, albedo * float3(1.08, 0.95, 1.0), dab.x * busy * 0.6);

                float3 smoothNormal = normalize(input.normalWS);
                float3 plane = normalize(cross(ddy(input.positionWS), ddx(input.positionWS)));
                plane *= dot(plane, smoothNormal) < 0.0 ? -1.0 : 1.0;

                float3 tangentNormal = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                tangentNormal.xy += (dab.xy - 0.5) * _DabTilt * busy;
                float3 tangent = normalize(input.tangentWS.xyz);
                float3 bitangent = cross(smoothNormal, tangent) * input.tangentWS.w;
                float3 normal = normalize(lerp(smoothNormal, plane, _Facet * lerp(0.6, 1.0, busy) * (1.0 - skin * 0.85)));
                normal = normalize(tangentNormal.x * tangent + tangentNormal.y * bitangent + tangentNormal.z * normal);

                PaintSurface surface;
                surface.albedo = albedo;
                surface.normal = normal;
                surface.occlusion = 1.0;
                surface.gloss = _Gloss * lerp(0.25, 1.0, metal);
                surface.metal = metal;
                surface.breakup = lerp(0.5, dab.y * 0.6 + fine.y * 0.4, lerp(0.4, 1.0, busy));
                surface.translucency = 0.0;
                surface.rim = _Rim;
                surface.softness = skin;

                float3 color = PaintLighting(surface, input.positionWS, input.positionCS) + _EmissionColor.rgb;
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection, _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float3 normal = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 toLight = normalize(_LightPosition - world);
                #else
                    float3 toLight = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world, normal, toLight)));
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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { return half4(normalize(input.normalWS), 0); }
            ENDHLSL
        }
    }
}
