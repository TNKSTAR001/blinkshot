// Pyramid behind bloom and the light meter. Pass 0 quarters the frame, pass 1 halves (the first time keeping only what earns a glow),
// pass 2 climbs back up. Alpha carries the plain log2 luminance of the frame all the way down, for PostExposure.
Shader "Hidden/PrairieStatic/PostBloom"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Include/PostCommon.hlsl"
        float4 _BloomParams;    // down: x threshold and y knee in displayed brightness, z 1 = cut here. up: x weight of this level, w blur radius in texels
        ENDHLSL

        Pass
        {
            Name "Quarter"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float4 Frag(PsFullScreen i) : SV_Target
            {
                // Four bilinear taps cover the 4 x 4 pixels exactly. Bright single pixels count less, so a glint does not make a blinking square.
                float3 sum = 0.0; float weight = 0.0, level = 0.0;
                for (int k = 0; k < 4; k++)
                {
                    float2 o = float2((k & 1) * 2.0 - 1.0, (k >> 1) * 2.0 - 1.0); float3 c = min(PostTap(i.uv + o * _PostTexel.xy), 4000.0); float l = PostLuminance(c), w = 1.0 / (1.0 + l);
                    sum += c * w; weight += w; level += log2(max(l, 1e-5));
                }
                return float4(sum / weight, level * 0.25);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Down"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float3 Earned(float3 c)
            {
                float exposure = LOAD_TEXTURE2D_LOD(_PsExposureTex, int2(0, 0), 0).g, l = max(c.r, max(c.g, c.b)) * exposure + 1e-5;
                float soft = clamp(l - _BloomParams.x + _BloomParams.y, 0.0, 2.0 * _BloomParams.y); soft = soft * soft / (4.0 * _BloomParams.y + 1e-4);
                float keep = max(soft, l - _BloomParams.x) / l;
                return c * lerp(1.0, saturate(keep) * min(1.0, 18.0 / l), _BloomParams.z);   // the sun itself must not drown the frame
            }
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float4 c = PostTap4(i.uv) * 0.25; c.rgb = Earned(c.rgb * 4.0) * 0.25;
                for (int k = 0; k < 4; k++)
                {
                    float2 o = float2((k & 1) * 2.0 - 1.0, (k >> 1) * 2.0 - 1.0); float4 t = PostTap4(i.uv + o * _PostTexel.xy); c += float4(Earned(t.rgb), t.a) * 0.1875;
                }
                return c;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Up"
            Blend One One, Zero One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float2 r = _PostTexel.xy * _BloomParams.w; float3 c = PostTap(i.uv) * 0.25;
                c += (PostTap(i.uv + float2(r.x, 0.0)) + PostTap(i.uv - float2(r.x, 0.0)) + PostTap(i.uv + float2(0.0, r.y)) + PostTap(i.uv - float2(0.0, r.y))) * 0.125;
                c += (PostTap(i.uv + r) + PostTap(i.uv - r) + PostTap(i.uv + float2(r.x, -r.y)) + PostTap(i.uv + float2(-r.x, r.y))) * 0.0625;
                return float4(c * _BloomParams.x, 0.0);
            }
            ENDHLSL
        }
    }
}
