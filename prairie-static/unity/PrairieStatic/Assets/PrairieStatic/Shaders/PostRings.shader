// One tile of rain: rings on standing water and runs down walls, redrawn every frame while it rains. Owner: RainRings (Game/Rendering/Frame).
// Out: rg slope of the water, b mean square of that slope, a water running down a wall. The tile stands for 0.75 m and repeats.
Shader "Hidden/PrairieStatic/PostRings"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            Name "Rings"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/PostCommon.hlsl"
            #define TILE 0.75
            float4 _PsRainRingParams;   // x share of ring slots in use, y seconds, z steepness, w 1 = live

            float4 Hash(float3 p) { float4 h = frac(p.xyzx * float4(0.1031, 0.1030, 0.0973, 0.1099)); h += dot(h, h.wzxy + 33.33); return frac((h.xxyz + h.yzzw) * h.zywx); }

            // One size of drop on a lattice of n x n slots. Every slot hits again and again at a new place; a ring never leaves its slot.
            float2 Layer(float2 uv, float n, float seed, float life, float share)
            {
                float2 g = uv * n, cell = floor(g); float phase = Hash(float3(cell, seed)).x, beat = _PsRainRingParams.y / life + phase, turn = floor(beat), age = beat - turn;
                float4 h = Hash(float3(cell, seed + 17.0 + fmod(turn, 97.0))); if (h.w > share) return 0.0;
                float size = TILE / n, reach = size * (0.30 + 0.12 * h.z); float2 d = ((g - cell) - 0.5 - (h.xy - 0.5) * 0.12) * size; float r = length(d);
                // The front runs outward, fast at first; two to three waves follow it and die down.
                float front = reach * (1.0 - (1.0 - age) * (1.0 - age)), wave = 0.011 + 0.10 * size, x = (r - front) / wave;
                float pack = exp(-2.2 * x * x) * cos(6.2831853 * x + 0.8), fade = (1.0 - age) * (1.0 - age), crown = exp(-r * r / 1.6e-5) * saturate(1.0 - age * 7.0) * 2.0;
                return d / max(r, 1e-4) * ((pack * fade + crown * r * 400.0) * step(r, size * 0.5));
            }

            // Runs: narrow threads that wander a little and slide down behind a heavier head.
            float Runs(float2 uv)
            {
                float columns = 15.0, x = uv.x * columns, sum = 0.0;
                for (int k = -1; k <= 1; k++)
                {
                    float c = floor(x) + k, id = fmod(c + columns, columns); float4 h = Hash(float3(id, 5.0, 71.0));
                    float speed = 0.05 + 0.22 * h.y, head = frac(h.x - _PsRainRingParams.y * speed), above = frac(uv.y - head); float sway = 0.22 * sin(6.2831853 * (uv.y * (1.0 + floor(h.z * 2.0)) + h.w)) + 0.07 * sin(6.2831853 * (uv.y * 5.0 + h.x));
                    float at = c + 0.5 + (h.z - 0.5) * 0.6 + sway, width = 0.045 + 0.05 * h.w, live = step(h.y, 0.25 + 0.75 * _PsRainRingParams.x);
                    float body = exp(-above * 2.4) * (0.55 + 0.45 * smoothstep(0.03, 0.0, above)), d = (x - at) / width; sum += live * body * exp(-d * d);
                }
                return saturate(sum);
            }

            float4 Frag(PsFullScreen i) : SV_Target
            {
                float share = _PsRainRingParams.x; float2 s = Layer(i.uv, 5.0, 1.0, 0.62, share * 0.55) * 0.9 + Layer(i.uv + 0.37, 7.0, 2.0, 0.52, share * 0.75) * 0.8 + Layer(i.uv + 0.71, 10.0, 3.0, 0.43, share) * 0.65 + Layer(i.uv + 0.13, 14.0, 4.0, 0.34, share) * 0.5;
                s *= _PsRainRingParams.z; return float4(s, dot(s, s), Runs(i.uv));
            }
            ENDHLSL
        }
    }
}
