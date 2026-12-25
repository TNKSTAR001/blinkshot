// The scene as drops on glass see it: the finished opaque frame put into a wide round projection, with the cab cut out and the sky panorama beyond the
// edges of the picture. A drop is a short lens, so it shows all of this upside down; one texture with mips serves every drop, film and patch of fog.
// Projection: m = view.xy / (1 + view.z) of a unit view vector (x right, y up, z ahead), uv = 0.5 + m * _GlassMap.xy.
Shader "Hidden/PrairieStatic/GlassWaterScene"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            Name "Map"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieAir.hlsl"

            TEXTURE2D(_GlassSource);
            float4 _GlassMap;                                     // xy scale of the projection, z depth in metres below which a pixel belongs to the cab, w texel of the source, height
            float4 _GlassLens;                                    // xy tangent of half the field of view, zw texel of the source
            float4 _GlassRight, _GlassUp, _GlassForward;          // camera axes

            float4 Frag(PsFullScreen i) : SV_Target
            {
                float2 m = (i.uv - 0.5) / _GlassMap.xy; float mm = dot(m, m); float3 v = float3(2.0 * m, 1.0 - mm) / (1.0 + mm);
                float3 dir = _GlassRight.xyz * v.x + _GlassUp.xyz * v.y + _GlassForward.xyz * v.z, c = PsSky(dir);
                if (v.z > 0.08)
                {
                    float2 n = v.xy / (v.z * _GlassLens.xy); float inside = saturate((1.0 - max(abs(n.x), abs(n.y))) * 14.0);
                    if (inside > 0.0)
                    {
                        float2 s = n * 0.5 + 0.5;
                        // Four taps cover what one texel of the map stands for; lamps must not slip between them.
                        float2 r = _GlassLens.zw * 1.1; float depth = LinearEyeDepth(SAMPLE_TEXTURE2D_LOD(_CameraDepthTexture, sampler_PointClamp, s, 0.0).r, _ZBufferParams);
                        float3 a = SAMPLE_TEXTURE2D_LOD(_GlassSource, sampler_LinearClamp, s + r * float2(1.0, 0.4), 0.0).rgb + SAMPLE_TEXTURE2D_LOD(_GlassSource, sampler_LinearClamp, s - r * float2(1.0, 0.4), 0.0).rgb
                                 + SAMPLE_TEXTURE2D_LOD(_GlassSource, sampler_LinearClamp, s + r * float2(-0.4, 1.0), 0.0).rgb + SAMPLE_TEXTURE2D_LOD(_GlassSource, sampler_LinearClamp, s - r * float2(-0.4, 1.0), 0.0).rgb;
                        c = lerp(c, a * 0.25, inside * step(_GlassMap.z, depth));
                    }
                }
                return float4(min(c, 400.0), 1.0);
            }
            ENDHLSL
        }
    }
}
