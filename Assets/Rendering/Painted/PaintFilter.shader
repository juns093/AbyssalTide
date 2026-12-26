// Full-screen brushwork (Kuwahara): flattens small detail into patches but keeps edges hard.
// Runs before transparents, so thin combat effects and the sea's foam stay crisp.
Shader "AbyssalTide/PaintFilter"
{
    Properties
    {
        _Radius("Brush Size (pixels at 1080p)", Range(0, 8)) = 3.5
        _Sharpness("Edge Hardness", Range(1, 16)) = 8
        _Amount("Amount", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        Pass
        {
            Name "PaintFilter"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _Radius, _Sharpness, _Amount;

            // Compressed so one very bright pixel cannot take over a whole dab.
            float3 Load(float2 uv)
            {
                float3 c = max(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb, 0.0);
                return c / (1.0 + max(c.r, max(c.g, c.b)));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 texel = _BlitTexture_TexelSize.xy * _Radius * _BlitTexture_TexelSize.w / 1080.0;
                float3 centre = Load(uv);

                float3 sum = 0.0;
                float weights = 0.0;
                for (int k = 0; k < 8; k++)
                {
                    float3 mean = centre, square = centre * centre;
                    float count = 1.0;
                    for (int ring = 1; ring <= 3; ring++)
                    {
                        for (int side = -1; side <= 1; side++)
                        {
                            float angle = (k + side * 0.45) * 0.785398;
                            float2 direction;
                            sincos(angle, direction.y, direction.x);
                            float3 c = Load(uv + direction * texel * (ring / 3.0));
                            mean += c;
                            square += c * c;
                            count += 1.0;
                        }
                    }
                    mean /= count;
                    float3 variance = abs(square / count - mean * mean);
                    float spread = sqrt(variance.r + variance.g + variance.b) * 40.0;
                    float weight = 1.0 / (1.0 + pow(spread, _Sharpness));
                    sum += mean * weight;
                    weights += weight;
                }

                float3 color = lerp(centre, sum / max(weights, 1e-6), _Amount);
                color /= max(1.0 - max(color.r, max(color.g, color.b)), 1e-3);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
