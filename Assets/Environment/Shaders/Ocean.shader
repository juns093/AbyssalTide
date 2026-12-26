// Rolling sea: swell in the mesh, ripples in the pixels, see-through shallows and foam where it meets things.
Shader "AbyssalTide/Ocean"
{
    Properties
    {
        _Shallow("Shallow", Color) = (0.05, 0.42, 0.40, 1)
        _Deep("Deep", Color) = (0.008, 0.055, 0.085, 1)
        [HDR] _Crest("Light Through Crests", Color) = (0.04, 0.42, 0.36, 1)
        _Foam("Foam", Color) = (0.78, 0.86, 0.86, 1)
        _Clarity("Clarity (metres)", Float) = 2.2
        _Swell("Swell Height In The Harbour", Range(0, 3)) = 0.55
        _OpenSwell("Swell Height Out At Sea", Range(0, 3)) = 1.6
        _Harbour("Harbour Middle (xz) And Calm Radius, Open Sea Radius (zw)", Vector) = (0, 10, 90, 260)
        _Ripple("Ripple Strength", Range(0, 2)) = 0.8
        _FoamWidth("Shore Foam Width", Float) = 0.9
        [HDR] _Zenith("Sky Zenith", Color) = (0.05, 0.13, 0.24, 1)
        [HDR] _Horizon("Sky Horizon", Color) = (0.5, 0.42, 0.36, 1)
        [HDR] _SunGlow("Sun Glow", Color) = (1.6, 0.8, 0.35, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-50" "RenderType" = "Transparent" }

        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            // Both sides: from under the sea its underside is the ceiling of the water.
            Cull Off ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "SkyCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Shallow, _Deep, _Crest, _Foam;
                float4 _Zenith, _Horizon, _SunGlow;
                float _Clarity, _Swell, _OpenSwell, _Ripple, _FoamWidth;
                float4 _Harbour;
            CBUFFER_END

            // Ship holds lie below the waterline; ShipHold.cs says where they are, and the water is left out of them.
            float4x4 _HoldToLocal[4];
            float4 _HoldBox[4];      // aft, fore, bottom, top in the hold's own space
            float4 _HoldWidthA[4], _HoldWidthB[4], _HoldHighA[4], _HoldHighB[4]; // half-widths at eight steps from aft to fore
            float _HoldCount;

            bool InsideHold(float3 world)
            {
                [unroll] for (int i = 0; i < 4; i++)
                {
                    if (i >= (int)_HoldCount) break;
                    float3 q = mul(_HoldToLocal[i], float4(world, 1.0)).xyz;
                    float4 box = _HoldBox[i];
                    if (q.z < box.x || q.z > box.y || q.y < box.z || q.y > box.w) continue;
                    float t = saturate((q.z - box.x) / max(box.y - box.x, 0.01)) * 7.0;
                    float k = min(floor(t), 6.0), f = t - k;
                    float up = saturate(q.y - box.z); // widths are known at the floor and a metre above it
                    float4 a = lerp(_HoldWidthA[i], _HoldHighA[i], up), b = lerp(_HoldWidthB[i], _HoldHighB[i], up);
                    float w0 = k < 1 ? a.x : k < 2 ? a.y : k < 3 ? a.z : k < 4 ? a.w : k < 5 ? b.x : k < 6 ? b.y : b.z;
                    float w1 = k < 1 ? a.y : k < 2 ? a.z : k < 3 ? a.w : k < 4 ? b.x : k < 5 ? b.y : k < 6 ? b.z : b.w;
                    if (abs(q.x) < lerp(w0, w1, f)) return true;
                }
                return false;
            }

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 restXZ : TEXCOORD2;
                float crest : TEXCOORD3;
                float fog : TEXCOORD4;
            };

            void AddWave(float2 direction, float wavelength, float height, float speed, float2 p,
                inout float3 offset, inout float2 slope)
            {
                float k = 6.2832 / wavelength;
                float phase = k * (dot(direction, p) - speed * _Time.y);
                float s, c;
                sincos(phase, s, c);
                offset.y += height * s;
                offset.xz += direction * (height * 0.8 * c);
                slope += direction * (k * height * c);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float3 offset = 0;
                float2 slope = 0;
                // Calm in the harbour, rough out at sea. OceanWaves.cs repeats these waves on the CPU; change both together.
                float swell = lerp(_Swell, _OpenSwell, smoothstep(_Harbour.z, _Harbour.w, distance(world.xz, _Harbour.xy)));
                AddWave(normalize(float2(0.6, 0.8)), 58.0, 0.42 * swell, 6.4, world.xz, offset, slope);
                AddWave(normalize(float2(0.8, 0.6)), 31.0, 0.34 * swell, 4.6, world.xz, offset, slope);
                AddWave(normalize(float2(-0.35, 0.94)), 19.0, 0.22 * swell, 3.8, world.xz, offset, slope);
                AddWave(normalize(float2(0.97, -0.25)), 11.0, 0.13 * swell, 2.9, world.xz, offset, slope);
                AddWave(normalize(float2(0.3, 0.95)), 7.0, 0.07 * swell, 2.3, world.xz, offset, slope);

                output.restXZ = world.xz;
                world += offset;
                output.positionWS = world;
                output.normalWS = normalize(float3(-slope.x, 1.0, -slope.y));
                output.crest = offset.y / max(1.18 * swell, 0.001);
                output.positionCS = TransformWorldToHClip(world);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float RippleHeight(float2 p)
            {
                float2 drift = _Time.y * float2(0.55, 0.35);
                return Noise2(p * 0.9 + drift) + Noise2(p * 1.9 - drift * 1.3 + 7.0) * 0.5 + Noise2(p * 4.3 + drift * 2.1 + 19.0) * 0.22;
            }

            half4 Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                if (InsideHold(input.positionWS)) discard;
                if (!front)
                {
                    // Seen from below: straight up, the sky shows through a bright round window; further out the
                    // surface mirrors the dark water back down.
                    float3 up = normalize(input.positionWS - _WorldSpaceCameraPos);
                    float2 q = input.restXZ;
                    float wobble = (Noise2(q * 0.8 + _Time.y * 0.3) - 0.5) * 0.18;
                    float window = smoothstep(0.55, 0.85, up.y + wobble);
                    Light light = GetMainLight();
                    float3 sky = SkyGradient(normalize(float3(up.x, up.y * 1.6, up.z)), light.direction, _Zenith.rgb, _Horizon.rgb, _SunGlow.rgb * 0.6);
                    float3 below = _Deep.rgb * 1.8 + _Shallow.rgb * 0.12;
                    float3 lit = lerp(below, sky * 0.8 + _Shallow.rgb * 0.25, window);
                    lit += light.color * pow(saturate(dot(up, light.direction)), 24.0) * 1.4 * window;
                    return half4(MixFog(lit, input.fog), 1);
                }
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float distanceToCamera = distance(_WorldSpaceCameraPos, input.positionWS);
                float2 p = input.restXZ;

                // Ripples shrink below a pixel far away, so they fade into a steady sheen instead of sparkling.
                const float gap = 0.12;
                float h = RippleHeight(p);
                float2 ripple = float2(RippleHeight(p + float2(gap, 0)) - h, RippleHeight(p + float2(0, gap)) - h) / gap;
                ripple *= _Ripple * 0.22 * lerp(1.0, 0.06, saturate(distanceToCamera / 110.0));
                float3 normal = normalize(input.normalWS + float3(-ripple.x, 0, -ripple.y));

                // What is under the surface, bent by the ripples.
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float surfaceEye = input.positionCS.w;
                float straight = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams) - surfaceEye;
                float2 bentUV = uv + normal.xz * 0.05 * saturate(straight) / max(1.0, surfaceEye * 0.15);
                float bent = LinearEyeDepth(SampleSceneDepth(bentUV), _ZBufferParams) - surfaceEye;
                if (bent < 0.0) { bentUV = uv; bent = straight; }
                float3 under = SampleSceneColor(bentUV);

                float murk = 1.0 - exp(-bent / _Clarity);
                float3 body = lerp(_Shallow.rgb, _Deep.rgb, saturate(murk * 1.15));

                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float shade = lerp(0.45, 1.0, sun.shadowAttenuation);
                body *= (0.35 + 0.65 * saturate(sun.direction.y * 1.5)) * (0.55 + 0.45 * sun.color) * shade;
                float3 color = lerp(under * lerp(1.0, _Shallow.rgb * 2.2, saturate(bent * 0.6)), body, murk);

                // Low sun shining through the top of a swell.
                float through = pow(saturate(dot(view, -normalize(sun.direction + normal * 0.4))), 3.0);
                color += _Crest.rgb * (through * 1.2 + 0.18) * saturate(input.crest * 0.7 + 0.25) * shade;

                // Reflections: the same sky the skybox draws.
                float fresnel = 0.02 + 0.98 * pow(1.0 - saturate(dot(normal, view)), 5.0);
                float3 mirrored = reflect(-view, normal);
                mirrored.y = abs(mirrored.y);
                color = lerp(color, SkyGradient(mirrored, sun.direction, _Zenith.rgb, _Horizon.rgb, _SunGlow.rgb * 0.6), saturate(fresnel) * 0.8);

                float3 halfway = normalize(sun.direction + view);
                float glint = pow(saturate(dot(normal, halfway)), 420.0) * 9.0 + pow(saturate(dot(normal, halfway)), 60.0) * 0.22;
                color += sun.color * glint * sun.shadowAttenuation;

                // Foam: bands rolling in against solid things, and streaks on the crests.
                float bubbles = Noise2(p * 2.6 + _Time.y * 0.35) * 0.6 + Noise2(p * 7.0 - _Time.y * 0.5) * 0.4;
                float shore = saturate(1.0 - straight / _FoamWidth);
                float band = smoothstep(0.35, 0.75, shore + (bubbles - 0.5) * 0.9 + 0.12 * sin(shore * 9.0 - _Time.y * 1.6));
                float cap = smoothstep(0.82, 1.15, input.crest * 0.75 + bubbles * 0.6) * 0.55;
                float foam = saturate(band + cap);
                color = lerp(color, _Foam.rgb * (0.3 + 0.7 * sun.color * shade) * 0.75, foam * 0.85);

                color = MixFog(color, input.fog);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
