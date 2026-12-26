// Health as two painted arms that rise from the bottom and close around the orb at the top.
// One unit is the outer radius of the frame; the quad is 2.4 units wide.
Shader "AbyssalTide/UI/HealthRing"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Fill ("Fill", Range(0, 1)) = 0.7
        _Trail ("Trail", Range(0, 1)) = 0.8
        _Tint ("Tint", Color) = (0.84, 0.1, 0.16, 1)
        _Empty ("Empty", Color) = (0.09, 0.06, 0.07, 1)
        _TrailColor ("Trail colour", Color) = (0.93, 0.82, 0.66, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest [unity_GUIZTestMode]
            Cull Off

            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UiPaint.hlsl"

            float _Fill, _Trail;
            float4 _Tint, _Empty, _TrailColor;

            fixed4 Frag(Varyings input) : SV_Target
            {
                float2 p = (input.uv - 0.5) * 2.4;
                float r = length(p);
                float band = Cut(0.675, r) * (1.0 - Cut(0.865, r));
                float across = saturate((r - 0.69) / 0.16);
                float along = atan2(abs(p.x), -p.y) / UNITY_PI; // 0 at the bottom, 1 at the top.
                // The end is torn like the end of a brush stroke.
                float at = along + (Noise(float2(r * 46.0, p.x > 0 ? 3.0 : 9.0)) - 0.5) * 0.035;

                float stroke = Noise(float2(along * 13.0 + (p.x > 0 ? 0.0 : 31.0), r * 34.0)) * 0.65 + Noise(float2(along * 40.0, r * 60.0)) * 0.35;
                float shade = 0.62 + 0.24 * Cut(0.38, stroke) + 0.2 * Cut(0.64, stroke);
                shade *= lerp(0.74, 1.0, Cut(0.2, across)) * lerp(1.0, 0.72, Cut(0.84, across));
                float low = (1.0 - smoothstep(0.2, 0.32, _Fill)) * (0.5 + 0.5 * sin(_Time.y * 7.0));
                float3 full = _Tint.rgb * shade * 0.82 * (1.0 + low * 0.7);
                full = lerp(full, full * 1.35 + 0.04, smoothstep(_Fill - 0.05, _Fill, at) * step(_Fill, 0.995));

                float3 color = _Empty.rgb * (0.7 + 0.6 * Cut(0.5, stroke));
                color = lerp(color, _TrailColor.rgb, (1.0 - Cut(_Trail, at)) * step(_Fill + 0.002, _Trail));
                color = lerp(color, full, _Fill >= 0.995 ? 1.0 : (1.0 - Cut(_Fill, at)) * step(0.001, _Fill));
                return float4(color, 1) * band * input.color.a;
            }
            ENDCG
        }
    }
}
