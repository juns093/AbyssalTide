// The great cut of the blood moon, seen in the picture itself: the view tears along the line of the cut and a ripple runs
// out from it, and the world goes dark round the slashes. Drawn on a quad that always covers the whole view.
// Two materials use it: the warp, drawn before the sea and anything see-through (it can only bend what is solid), and
// the dark, drawn just before the effects, so the sea darkens with the rest while the slashes stay bright.
Shader "AbyssalTide/CutWarp"
{
    Properties
    {
        _Progress ("Progress", Range(0, 1)) = 0
        _Strength ("Warp strength", Range(0, 2)) = 1
        _Dark ("Darkness", Range(0, 1)) = 0
        _Angle ("Angle of the cut on screen (radians)", Float) = -0.33
        _Flow ("Flow time", Float) = 0
        [Toggle] _DarkPass ("Darkens only", Float) = 0
        [HideInInspector] _SrcBlend ("Src", Float) = 1
        [HideInInspector] _DstBlend ("Dst", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-60" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "VfxCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _Strength;
                float _Dark;
                float _Angle;
                float _Flow;
                float _DarkPass;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                // The quad's corners are -1..1: straight onto the whole screen, wherever the quad is.
                o.positionCS = float4(v.positionOS.xy, UNITY_NEAR_CLIP_VALUE, 1);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float2 p = uv - 0.5;
                p.x *= _ScaledScreenParams.x / _ScaledScreenParams.y;
                // Darker towards the edges, so the middle where the cut is stays readable.
                float edge = saturate(length(p) * 1.3);
                float darkness = _Dark * (0.6 + 0.4 * edge);
                if (_DarkPass > 0.5) return half4((1.0 - darkness).xxx, 1);

                float2 along = float2(cos(_Angle), sin(_Angle));
                float2 across = float2(-along.y, along.x);
                float d = dot(p, across);
                float side = d >= 0 ? 1.0 : -1.0;
                float ad = abs(d);

                // The tear: the picture pulled apart along the cut, closing as it goes on.
                float tear = exp(-ad * ad / 0.0012) * (1.0 - _Progress);
                // The ripple: a ring of bent light running outwards from the cut.
                float front = _Progress * 0.85;
                float x = (ad - front) / 0.06;
                float ring = exp(-x * x) * (1.0 - _Progress * 0.7);
                float wave = sin((ad - front) * 70.0) * ring;
                float2 wobble = float2(Noise2(p * 9.0 + _Flow), Noise2(p * 9.0 + 31.7 - _Flow)) - 0.5;

                float2 offset = across * side * (tear * 0.045 + wave * 0.022) + wobble * (tear + ring) * 0.02;
                offset *= _Strength;
                // A little colour split where it bends most, the way a hard blow blurs the eye.
                float split = (tear + ring) * 0.0025 * _Strength;
                float3 colour;
                colour.r = SampleSceneColor(uv + offset + across * split).r;
                colour.g = SampleSceneColor(uv + offset).g;
                colour.b = SampleSceneColor(uv + offset - across * split).b;
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
