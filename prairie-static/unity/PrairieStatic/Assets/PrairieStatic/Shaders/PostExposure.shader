// The camera operator. Reads the small end of the pyramid, decides an exposure and moves toward it slowly. Writes the 1 x 1 history that
// everything else reads as _PsExposureTex: r exposure now, g without the flash limiter, b slow mean luminance.
Shader "Hidden/PrairieStatic/PostExposure"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        Pass
        {
            Name "Adapt"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/PostCommon.hlsl"

            TEXTURE2D(_PostHistory);
            float4 _MeterA;     // x exposure at the reference level, y reference luminance, z how much of a change is followed 0..1, w brightest displayed value the slot may reach
            float4 _MeterB;     // x lowest, y highest exposure, z meter bias toward bright areas (0 even, 1 looks out of the window), w factor on the result
            float4 _MeterC;     // x seconds since last frame, y and z time constants for closing and opening s, w largest sudden brightening let through
            float4 _MeterD;     // x fixed exposure, y 1 = use it, z 1 = jump there now

            float4 Frag(PsFullScreen i) : SV_Target
            {
                float logs = 0.0, logWeight = 0.0, bright = 0.0, mean = 0.0, weight = 0.0;
                for (int y = 0; y < 9; y++)
                    for (int x = 0; x < 16; x++)
                    {
                        float2 uv = float2((x + 0.5) / 16.0, (y + 0.5) / 9.0), d = uv - 0.5; float level = clamp(PostTap4(uv).a, -16.0, 12.0), l = exp2(level);
                        float w = 1.0 - 0.9 * dot(d, d) * 2.0, wl = w * exp2(clamp(level * _MeterB.z * 0.6, -8.0, 6.0));
                        logs += level * wl; logWeight += wl; float l2 = l * l; bright += w * l2 * l2 * l2; mean += w * l; weight += w;
                    }
                float field = exp2(logs / logWeight), slot = pow(bright / weight, 1.0 / 6.0); mean /= weight;
                float wanted = _MeterA.x * pow(_MeterA.y / max(field, 1e-5), _MeterA.z), limit = _MeterA.w / max(slot, 1e-5);
                float a = wanted * wanted, b = limit * limit; wanted = sqrt(sqrt(a * a * b * b / (a * a + b * b)));   // the smaller of the two, without a corner
                wanted = lerp(clamp(wanted * _MeterB.w, _MeterB.x, _MeterB.y), _MeterD.x, _MeterD.y);

                float4 before = LOAD_TEXTURE2D_LOD(_PostHistory, int2(0, 0), 0); float now = before.g, slow = before.b;
                float rate = 1.0 - exp(-_MeterC.x / (wanted < now ? _MeterC.y : _MeterC.z)), snap = max(_MeterD.z, before.a < 0.5 ? 1.0 : 0.0);
                now = max(now, 1e-4); now *= exp2(log2(wanted / now) * max(rate, snap));
                slow = lerp(slow, mean, max(1.0 - exp(-_MeterC.x / 1.2), snap));
                float held = min(1.0, _MeterC.w * max(slow, 1e-5) / max(mean, 1e-5));
                return float4(now * held, now, slow, 1.0);
            }
            ENDHLSL
        }
    }
}
