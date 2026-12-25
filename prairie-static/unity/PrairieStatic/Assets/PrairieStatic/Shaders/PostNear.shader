// Keeps the picture a camera has just drawn, small and with distances, so that the next one can use it: wet ground mirrors what stands on it, and
// light is held back where things come close together (under a truck, behind a wheel, along the foot of a wall). Driven by NearField.cs, read by
// Include/SurfaceNear.hlsl.
Shader "Hidden/PrairieStatic/PostNear"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Include/PostCommon.hlsl"
        float4 _NearLens;       // xy half width and height of the view 1 m away, z texels that 1 m covers 1 m away, w radius looked at, m
        float4 _NearClip;       // x 1 / near, y 1 / far
        ENDHLSL

        Pass
        {
            Name "Copy"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float3 c = 0.0; float weight = 0.0;      // the sun's own disc is left out: every surface adds its mirror image itself
                for (int k = 0; k < 4; k++)
                {
                    float2 o = float2((k & 1) * 2.0 - 1.0, (k >> 1) * 2.0 - 1.0); float3 t = min(PostTap(i.uv + o * _PostTexel.xy), 48.0); float w = 1.0 / (1.0 + PostLuminance(t)); c += t * w; weight += w;
                }
                float raw = LOAD_TEXTURE2D_LOD(_CameraDepthTexture, int2(i.uv * _PostTexel.zw), 0).r;
#if !UNITY_REVERSED_Z
                raw = 1.0 - raw;
#endif
                return float4(c / weight, raw <= 0.0 ? 60000.0 : min(1.0 / lerp(_NearClip.y, _NearClip.x, raw), 30000.0));
            }
            ENDHLSL
        }
        Pass
        {
            // Open sky and neighbours within arm's reach, from distances alone: eight looks round every point, turned from pixel to pixel.
            Name "Shade"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float Far(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_PostSource, sampler_PointClamp, uv, 0.0).a; }
            float3 At(float2 uv) { float d = Far(uv); return float3((uv * 2.0 - 1.0) * _NearLens.xy * d, d); }
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float2 t = _PostTexel.xy; float3 p = At(i.uv); if (p.z > 160.0) return float4(1.0, p.z, 0.0, 1.0);
                float3 l = At(i.uv - float2(t.x, 0.0)), r = At(i.uv + float2(t.x, 0.0)), d = At(i.uv - float2(0.0, t.y)), u = At(i.uv + float2(0.0, t.y));
                float3 across = abs(r.z - p.z) < abs(p.z - l.z) ? r - p : p - l, up = abs(u.z - p.z) < abs(p.z - d.z) ? u - p : p - d, n = normalize(cross(up, across)); n = n.z > 0.0 ? -n : n;
                float radius = _NearLens.w * (1.0 + 0.02 * p.z), reach = clamp(radius * _NearLens.z / p.z, 2.5, 40.0), turn = frac(52.9829189 * frac(dot(floor(i.positionCS.xy), float2(0.06711056, 0.00583715)))) * 6.2831853, held = 0.0;
                for (int k = 0; k < 10; k++)
                {
                    float2 o; sincos(turn + k * 2.3999632, o.y, o.x); float far = (k + 0.7) / 10.0; float3 v = At(i.uv + o * t * (reach * far)) - p; float dd = dot(v, v);
                    float high = dot(v, n) * rsqrt(max(dd, 1e-6)) - 0.09 - 0.0015 * p.z; held += max(high, 0.0) * saturate(1.15 - dd / (radius * radius));
                }
                // Where one texel spans half the distance looked at, as on far ground, the answer would be a guess.
                float guess = max(saturate(max(abs(up.z), abs(across.z)) / radius * 2.0 - 0.6), saturate(p.z / 80.0 - 1.0)); return float4(lerp(saturate(1.0 - held * 0.21), 1.0, guess), p.z, 0.0, 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Soften"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float4 Frag(PsFullScreen i) : SV_Target
            {
                // Four by four texels, the size of the pattern above. A neighbour further off than the ground can slope does not count.
                float2 c = SAMPLE_TEXTURE2D_LOD(_PostSource, sampler_PointClamp, i.uv, 0.0).rg; float sum = c.x, weight = 1.0;
                for (int k = 0; k < 16; k++)
                {
                    float2 o = float2((k & 3) - 1.5, (k >> 2) - 1.5); float2 s = SAMPLE_TEXTURE2D_LOD(_PostSource, sampler_PointClamp, i.uv + (o + 0.25) * _PostTexel.xy, 0.0).rg;
                    float w = saturate(1.0 - abs(s.y - c.y) / (0.06 * c.y + 0.02)); sum += s.x * w; weight += w;
                }
                return float4(sum / weight, c.y, 0.0, 1.0);
            }
            ENDHLSL
        }
    }
}
