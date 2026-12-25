// The finished frame in three steps. Grade: lens water, exposure, bloom, tone curve, at render resolution into 10 bits. Smooth: stair-steps.
// Present: sharp enlargement to the display with dither against banding in dark cloud.
Shader "Hidden/PrairieStatic/PostFinish"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Include/PostCommon.hlsl"
        ENDHLSL

        Pass
        {
            Name "Grade"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/PostTone.hlsl"
            float4 _FinishParams;   // x bloom strength, y lens water strength, z corner darkening (0.05 at most), w aspect ratio
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float exposure : TEXCOORD1; };
            Varyings Vert(uint id : SV_VertexID)
            {
                PsFullScreen p = PsFullScreenVert(id); Varyings o; o.positionCS = p.positionCS; o.uv = p.uv; o.exposure = LOAD_TEXTURE2D_LOD(_PsExposureTex, int2(0, 0), 0).r; return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float4 lens = SAMPLE_TEXTURE2D_LOD(_PsLensTex, sampler_LinearClamp, i.uv, 0.0); float2 bend = (lens.rg - 0.5) * _FinishParams.y; float wet = saturate(lens.b * _FinishParams.y);
                float2 uv = i.uv + bend * float2(0.36 / _FinishParams.w, 0.36); float3 glow = SAMPLE_TEXTURE2D_LOD(_PostBloomTex, sampler_LinearClamp, uv, 0.0).rgb; float4 source = PostTap4(uv); float3 c = source.rgb;
                if (wet > 0.01)
                {
                    float2 r = _PostTexel.xy * (1.0 + 7.0 * wet);   // water in front of the lens is far out of focus
                    c = (c + PostTap(uv + float2(r.x, r.y * 0.4)) + PostTap(uv - float2(r.x, r.y * 0.4)) + PostTap(uv + float2(-r.x * 0.4, r.y)) + PostTap(uv - float2(-r.x * 0.4, r.y))) * 0.2;
                }
                c = (c + glow * _FinishParams.x) * (i.exposure * (1.0 - 0.6 * lens.a * saturate(_FinishParams.y)));
                float2 d = i.uv - 0.5; c *= 1.0 - _FinishParams.z * 2.0 * dot(d, d);
                return float4(PostEncode(PostTone(c)), lerp(1.0, saturate(source.a), _ToneColor.w));
            }
            ENDHLSL
        }
        Pass
        {
            Name "Smooth"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float Luma(float2 uv) { return PostLuma(PostTap(uv)); }
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float2 t = _PostTexel.xy, uv = i.uv; float4 center = PostTap4(uv);
                float m = PostLuma(center.rgb), n = Luma(uv + float2(0.0, t.y)), s = Luma(uv - float2(0.0, t.y)), e = Luma(uv + float2(t.x, 0.0)), w = Luma(uv - float2(t.x, 0.0));
                float high = max(m, max(max(n, s), max(e, w))), low = min(m, min(min(n, s), min(e, w))), range = high - low;
                if (range < max(0.0312, high * 0.11)) return center;
                float ne = Luma(uv + t), sw = Luma(uv - t), nw = Luma(uv + float2(-t.x, t.y)), se = Luma(uv + float2(t.x, -t.y));
                // Does the edge run across or down? Then step half a texel onto it and walk both ways until it ends.
                float across = abs(n + s - 2.0 * m) * 2.0 + abs(ne + se - 2.0 * e) + abs(nw + sw - 2.0 * w), down = abs(e + w - 2.0 * m) * 2.0 + abs(ne + nw - 2.0 * n) + abs(se + sw - 2.0 * s);
                bool flat = across >= down; float a = flat ? n : e, b = flat ? s : w, ga = abs(a - m), gb = abs(b - m), side = ga >= gb ? 1.0 : -1.0;
                float2 normal = flat ? float2(0.0, t.y) : float2(t.x, 0.0), along = flat ? float2(t.x, 0.0) : float2(0.0, t.y), p = uv + normal * side * 0.5;
                float edge = 0.5 * (m + (side > 0.0 ? a : b)), steep = 0.25 * max(ga, gb), d0 = 0.0, d1 = 0.0, l0 = 0.0, l1 = 0.0; bool end0 = false, end1 = false; float reach = 1.0;
                for (int k = 0; k < 8; k++)
                {
                    if (!end0) { d0 += reach; l0 = Luma(p - along * d0) - edge; end0 = abs(l0) >= steep; }
                    if (!end1) { d1 += reach; l1 = Luma(p + along * d1) - edge; end1 = abs(l1) >= steep; }
                    if (end0 && end1) break; reach = k < 2 ? 1.0 : (k < 5 ? 2.0 : 4.0);
                }
                float near = min(d0, d1), ending = d0 < d1 ? l0 : l1, shift = ((ending < 0.0) != (m - edge < 0.0)) ? 0.5 - near / (d0 + d1) : 0.0;
                // Single pixels and thin wires: blend toward the neighbourhood.
                float mean = (2.0 * (n + s + e + w) + ne + nw + se + sw) / 12.0, lone = saturate(abs(mean - m) / range); lone = smoothstep(0.0, 1.0, lone); lone *= lone * 0.6;
                return PostTap4(uv + normal * side * max(shift, lone));
            }
            ENDHLSL
        }
        Pass
        {
            Name "Present"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float4 _PresentParams;  // x sharpening 0..1, y dither in display steps, z frame number for the dither, w 1 = the target wants encoded values
            float Noise(float2 pixel) { return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))); }
            float4 Frag(PsFullScreen i) : SV_Target
            {
                // Catmull-Rom enlargement in five bilinear taps, then sharpening held inside the range of the four neighbours so nothing rings.
                float2 at = i.uv * _PostTexel.zw - 0.5, c0 = floor(at), f = at - c0, w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f), w12 = w1 + w2;
                float2 u0 = (c0 - 0.5) * _PostTexel.xy, u12 = (c0 + 0.5 + w2 / w12) * _PostTexel.xy, u3 = (c0 + 2.5) * _PostTexel.xy;
                float3 l = PostTap(float2(u0.x, u12.y)), r = PostTap(float2(u3.x, u12.y)), b = PostTap(float2(u12.x, u0.y)), t = PostTap(float2(u12.x, u3.y)), m = PostTap(u12);
                float k0 = w0.x * w12.y, k3 = w3.x * w12.y, j0 = w12.x * w0.y, j3 = w12.x * w3.y, k1 = w12.x * w12.y; float3 c = (l * k0 + r * k3 + b * j0 + t * j3 + m * k1) / (k0 + k3 + j0 + j3 + k1);
                float3 low = min(m, min(min(l, r), min(b, t))), high = max(m, max(max(l, r), max(b, t))), room = min(low, 1.0 - high);
                c += (c - 0.25 * (l + r + b + t)) * _PresentParams.x; c = clamp(c, low - 0.25 * room, high + 0.25 * room);
                float2 pixel = floor(i.positionCS.xy) + _PresentParams.z * float2(5.588238, 3.171); float n = Noise(pixel) + Noise(pixel + 47.0) - 1.0;
                c = saturate(c + n * _PresentParams.y / 255.0);
                return float4(lerp(PostDecode(c), c, _PresentParams.w), PostTap4(i.uv).a);
            }
            ENDHLSL
        }
    }
}
