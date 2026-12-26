// The paper map: blank parchment where the player has not been, the drawing of the ground where they have,
// slow painted clouds that drift and change shape over all of it, and thin ink strokes of wind blowing over it all. The paper stays put; the drawing slides
// under it when the map is dragged, and grows or shrinks when it is zoomed. Past the drawing of the harbour the
// map goes on as open sea.
Shader "AbyssalTide/UI/MapPaper"
{
    Properties
    {
        [PerRendererData] _MainTex ("Paper", 2D) = "white" {}
        _TerrainTex ("Drawing of the ground", 2D) = "white" {}
        _SeaTex ("Open sea, tiling", 2D) = "white" {}
        _SeaTile ("Metres one sea tile covers", Float) = 65
        [NoScaleOffset] _Islands ("Drawings of the islands out at sea", 2DArray) = "" {}
        _FogTex ("Explored (red)", 2D) = "black" {}
        _FogArea ("World x, z at the explored mask's corner, and metres across it", Vector) = (-1024, -1024, 2048, 0)
        _Zoom ("Zoom, 1 at the usual scale", Float) = 1
        _Spin ("Turned about a point: cos, sin, and the point in drawing uv", Vector) = (1, 0, 0, 0)
        _Patch ("Round window: the part of the paper it shows (uv corner, size)", Vector) = (0, 0, 1, 1)
        _Round ("Round window, 1 to cut the paper to a circle", Float) = 0
        _View ("Drawing uv at the paper's corner (xy) and across it (zw)", Vector) = (0, 0, 1, 1)
        _Ground ("World x, z at the drawing's corner, and metres across it", Vector) = (-130, -115, 260, 0)
        _Clock ("Seconds, unscaled", Float) = 0
        _Mist ("Unexplored mist", Color) = (0.6, 0.59, 0.56, 1)
        _Cloud ("Cloud", Color) = (0.95, 0.92, 0.86, 1)
        _CloudAmount ("Cloud amount", Range(0, 1)) = 0.8
        _WindNow ("Wind: way it blows (xy), strength (z)", Vector) = (0.95, 0.3, 0.85, 0)
        _WindDrift ("How far the clouds have been blown", Vector) = (0, 0, 0, 0)
        _WindInk ("Wind ink", Color) = (0.2, 0.15, 0.11, 1)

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
            #pragma vertex MapVert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UiPaint.hlsl"
            #include "UnityUI.cginc"

            sampler2D _MainTex, _TerrainTex, _SeaTex, _FogTex;
            float4 _View, _Ground, _FogArea, _Mist, _Cloud, _WindNow, _WindDrift, _WindInk, _ClipRect;
            float _Clock, _CloudAmount, _SeaTile, _Zoom, _Round;
            float4 _Spin, _Patch;
            Texture2DArray _Islands; SamplerState sampler_Islands;
            float4 _IslandRect[32];   // world x, z of the lower left corner, metres across
            float _IslandCount;

            // The drawing of whichever island lies here, if any, with its own transparency.
            float4 Island(float2 world)
            {
                float2 dx = ddx(world), dy = ddy(world);
                float4 found = 0;
                for (int k = 0; k < 32; k++)
                {
                    if (k >= (int)_IslandCount) break;
                    float4 r = _IslandRect[k];
                    float2 q = (world - r.xy) / r.z;
                    if (any(q < 0.0) || any(q > 1.0)) continue;
                    float4 c = _Islands.SampleGrad(sampler_Islands, float3(q, k), dx / r.z, dy / r.z);
                    found = lerp(found, c, c.a);
                }
                return found;
            }

            struct MapVaryings { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float4 local : TEXCOORD1; };

            MapVaryings MapVert(Attributes input)
            {
                MapVaryings output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.uv = input.uv;
                output.local = input.vertex;
                return output;
            }

            // How cloudy a place is, 0 to 1. The shapes slide with the wind and slowly fold into new ones.
            // look: the place scaled by the zoom, so clouds keep their size on the paper.
            float Cloudiness(float2 look, float time)
            {
                float2 p = (look - _WindDrift.xy) * 0.042;
                float2 warp = float2(Noise(p * 0.7 + float2(time * 0.021, 3.1)), Noise(p * 0.7 + float2(7.4, -time * 0.017)));
                float c = Fbm(p + warp * 1.6);
                return c + (Noise(p * 3.1 - time * 0.04) - 0.5) * 0.08;
            }

            // Wind: here and there a stroke of ink appears, blows downwind and fades. Each is a long swoosh,
            // thickest in the middle, with a slight wave; about half end in a curl, like the wind on old charts.
            #define WIND_CELL 17.0
            #define WIND_LIFE 4.5
            #define WIND_LENGTH 11.0
            #define WIND_CURL 0.85
            float WindInk(float2 look, float time)
            {
                float2 way = normalize(_WindNow.xy + float2(1e-4, 0.0));
                float2 side = float2(-way.y, way.x);
                float strength = _WindNow.z;
                float2 home = floor(look / WIND_CELL);
                float pixel = max(fwidth(look.x), 1e-3);
                float ink = 0.0;
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    float2 cell = home + float2(i, j);
                    float cycle = time / WIND_LIFE + Hash(cell + 17.3);
                    float born = floor(cycle);
                    float age = cycle - born;
                    float2 seed = cell + born * float2(3.71, 5.13);
                    // Stronger wind, more strokes.
                    if (Hash(seed + 41.0) > lerp(0.25, 0.55, strength)) continue;
                    float2 start = (cell + float2(Hash(seed), Hash(seed + 9.2))) * WIND_CELL;
                    float2 centre = start + way * (age - 0.5) * WIND_LIFE * 2.4 * strength;
                    float2 d = look - centre;
                    float along = dot(d, way);
                    float u = along / (WIND_LENGTH * 0.5);   // -1 tail .. 1 head
                    float shown = smoothstep(0.0, 0.25, age) * (1.0 - smoothstep(0.65, 1.0, age));
                    float turn = Hash(seed + 3.3) > 0.5 ? 1.0 : -1.0;
                    float2 bendSide = side * turn;

                    // The swoosh.
                    if (abs(u) <= 1.0)
                    {
                        float bend = 0.5 * sin((u + 1.0) * 3.1416) * (1.0 - u * u * 0.3);
                        float v = dot(d, bendSide) - bend;
                        float width = 0.05 + 0.27 * sqrt(saturate(1.0 - u * u));
                        ink = max(ink, (1.0 - smoothstep(width, width + pixel * 1.2, abs(v))) * shown);
                    }
                    // The curl at the head, turning off to one side and back on itself.
                    if (Hash(seed + 7.7) < 0.55)
                    {
                        float2 head = way * (WIND_LENGTH * 0.5);
                        float2 c = d - (head + bendSide * WIND_CURL);
                        float r = length(c);
                        float2 n = c / max(r, 1e-4);
                        // Angle round the curl from where the swoosh joins it: 0 there, 1 a full turn.
                        float a = frac(atan2(dot(n, way), -dot(n, bendSide)) / 6.2832 + 1.0);
                        if (a < 0.72)
                        {
                            float width = lerp(0.07, 0.03, a / 0.72);
                            float ring = 1.0 - smoothstep(width, width + pixel * 1.2, abs(r - WIND_CURL * lerp(1.0, 0.7, a)));
                            ink = max(ink, ring * shown);
                        }
                    }
                }
                return ink;
            }

            fixed4 Frag(MapVaryings input) : SV_Target
            {
                fixed4 paper = tex2D(_MainTex, input.uv);
                float2 t = _View.xy + input.uv * _View.zw;
                // Turned so that a compass can keep the way one faces at the top.
                float2 d = t - _Spin.zw;
                t = _Spin.zw + float2(d.x * _Spin.x + d.y * _Spin.y, -d.x * _Spin.y + d.y * _Spin.x);
                float2 world = _Ground.xy + t * _Ground.z;
                // Brush marks, mist and clouds are laid out in this, so they keep their size when zoomed out.
                float2 look = world * _Zoom;
                float time = _Clock;

                // Where the player has been. The edge is broken up like a dry brush.
                float2 f = (world - _FogArea.xy) / _FogArea.z;
                float2 jitter = (float2(Noise(look * 0.11), Noise(look * 0.11 + 13.7)) - 0.5) * (4.0 / _Zoom / _FogArea.z);
                float seen = tex2D(_FogTex, f + jitter).r;
                seen += (Fbm(look * 0.32) - 0.5) * 0.22;
                float inside = all(f > 0.0) && all(f < 1.0) ? 1.0 : 0.0;
                float rim = Cut(0.3, seen) * inside;
                float full = Cut(0.52, seen) * inside;

                // The harbour drawing, fading at its edges into open sea that goes on for ever. The sea is read
                // twice at different sizes and mixed in big patches, so its tiles do not line up into a grid.
                float2 s = world / _SeaTile;
                float3 sea = lerp(tex2D(_SeaTex, s).rgb, tex2D(_SeaTex, float2(-s.y, s.x) * 0.63 + 0.37).rgb, Cut(0.5, Fbm(world * 0.006)));
                float2 border = min(t, 1.0 - t);
                float drawing = saturate(min(border.x, border.y) / 0.06);
                float paperLight = dot(paper.rgb, float3(0.3, 0.55, 0.15)) / 0.64;
                float4 island = Island(world);
                sea = lerp(sea, island.rgb, island.a);
                float3 ground = lerp(sea, tex2D(_TerrainTex, saturate(t)).rgb, drawing) * lerp(1.0, paperLight, 0.55);

                // The unknown: the paper under a thick grey mist that slowly rolls over itself.
                float swirl = Fbm((look + float2(time * 0.6, -time * 0.25)) * 0.045 + Noise(look * 0.02 + time * 0.01) * 1.3);
                float3 mist = lerp(paper.rgb, _Mist.rgb * (0.82 + 0.36 * paperLight), 0.62);
                mist = lerp(mist, mist * 0.9, Cut(0.52, swirl));
                mist = lerp(mist, lerp(mist, _Cloud.rgb * 0.9, 0.18), Cut(0.66, swirl));

                float3 color = lerp(mist, ground, full + (rim - full) * 0.42);
                // A faint ink line where the known ends.
                color *= 1.0 - 0.16 * saturate(rim - Cut(0.4, seen));

                // Cloud shadows first, then the clouds in a couple of flat painted layers.
                float shadow = Cut(0.585, Cloudiness(look + float2(-3.0, 4.0), time));
                color *= 1.0 - 0.12 * shadow * _CloudAmount;
                float cloud = Cloudiness(look, time);
                float body = Cut(0.585, cloud) * 0.6 + Cut(0.665, cloud) * 0.25 + Cut(0.745, cloud) * 0.15;
                float3 tint = _Cloud.rgb * lerp(0.86, 1.0, Cut(0.665, cloud));
                color = lerp(color, tint, body * 0.42 * _CloudAmount);

                // The wind blows over everything, a little paler where the paper is still mist.
                float wind = WindInk(look, time) * lerp(0.5, 0.72, full) * lerp(0.75, 1.0, _WindNow.z);
                color = lerp(color, _WindInk.rgb, wind);

                float alpha = paper.a * input.color.a;
                if (_Round > 0.5)
                {
                    float edge = length((input.uv - _Patch.xy) / _Patch.zw - 0.5);
                    alpha *= 1.0 - smoothstep(0.5 - fwidth(edge) * 1.5, 0.5, edge);
                }
                #ifdef UNITY_UI_CLIP_RECT
                alpha *= UnityGet2DClipping(input.local.xy, _ClipRect);
                #endif
                return float4(color * alpha, alpha);
            }
            ENDCG
        }
    }
}
