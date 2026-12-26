// The compass in the health orb while inside a dungeon: the rooms and halls seen so far, in ink on the same paper,
// turned with the camera like the sea map is. What has not been seen stays dark paper.
Shader "AbyssalTide/UI/DungeonMini"
{
    Properties
    {
        [PerRendererData] _MainTex ("Paper", 2D) = "white" {}
        _Grid ("Dungeon map: r floor seen, g wall, b way out, a master's hall", 2D) = "black" {}
        _GridArea ("World x, z at the map's corner, and metres across it in x and z", Vector) = (0, 0, 100, 100)
        _Centre ("World x, z at the middle of the circle", Vector) = (0, 0, 0, 0)
        _Spin ("Turn: cos, sin", Vector) = (1, 0, 0, 0)
        _Across ("Metres across the circle", Float) = 110
        _Patch ("The part of the paper the circle shows (uv corner, size)", Vector) = (0, 0, 1, 1)
        _Dark ("Unseen", Color) = (0.16, 0.13, 0.12, 1)
        _Ink ("Walls", Color) = (0.1, 0.06, 0.05, 1)
        _Floor ("Floor", Color) = (0.78, 0.7, 0.56, 1)
        _Master ("Master's hall", Color) = (0.62, 0.26, 0.2, 1)
        _Exit ("Way out", Color) = (0.42, 0.6, 0.78, 1)

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest [unity_GUIZTestMode]
            Cull Off
            ColorMask [_ColorMask]

            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UiPaint.hlsl"

            sampler2D _MainTex, _Grid;
            float4 _GridArea, _Centre, _Spin, _Patch, _Dark, _Ink, _Floor, _Master, _Exit;
            float _Across;

            fixed4 Frag(Varyings input) : SV_Target
            {
                float3 paper = tex2D(_MainTex, input.uv).rgb;
                float paperLight = dot(paper, float3(0.3, 0.55, 0.15)) / 0.64;
                float2 q = (input.uv - _Patch.xy) / _Patch.zw - 0.5;
                float2 m = q * _Across;
                m = float2(m.x * _Spin.x + m.y * _Spin.y, -m.x * _Spin.y + m.y * _Spin.x);
                float2 world = _Centre.xy + m;
                // A dry brush edge: the lines wander a little, never much.
                float2 jitter = (float2(Noise(world * 0.9), Noise(world * 0.9 + 7.1)) - 0.5) * 0.45;
                float2 g = (world + jitter - _GridArea.xy) / _GridArea.zw;
                float4 map = all(g > 0.0) && all(g < 1.0) ? tex2D(_Grid, g) : 0;

                float seen = Cut(0.5, map.r);
                float wall = Cut(0.45, map.g) * seen;
                float3 floorTone = lerp(_Floor.rgb, _Master.rgb, Cut(0.5, map.a)) * lerp(0.9, 1.06, Fbm(world * 0.35));
                float3 color = lerp(_Dark.rgb, floorTone, seen);
                color = lerp(color, _Ink.rgb, wall);
                color = lerp(color, _Exit.rgb, Cut(0.4, map.b));
                color *= lerp(1.0, paperLight, 0.5);

                float alpha = input.color.a;
                float edge = length(q);
                alpha *= 1.0 - smoothstep(0.5 - fwidth(edge) * 1.5, 0.5, edge);
                return float4(color * alpha, alpha);
            }
            ENDCG
        }
    }
}
