Shader "PrairieStatic/StormMarch"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off Blend Off
        Pass
        {
            Name "Clouds"
            HLSLPROGRAM
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/StormMarch.hlsl"
            float4 _PsMarch;     // x radians per pixel, y steps, z farthest distance
            struct Clouds { float4 color : SV_Target0; float4 depth : SV_Target1; };     // light and what is left of the background; mean distance and front of the cloud, metres
            Clouds Frag(PsFullScreen i)
            {
                float3 dir = normalize(PsRay(i.uv)); float limit = _PsMarch.z; if (dir.y < 0.0) limit = min(limit, (_PsRayOrigin.y + 0.5) / -dir.y);
                StormResult r = StormMarch(dir, limit, frac(PsDitherPattern(i.positionCS.xy) + _PsStormTime.z), _PsMarch.x, (int)_PsMarch.y);
                Clouds o; o.color = float4(min(r.color, 4000.0), r.through); o.depth = float4(min(r.depth, 65000.0), r.front, 0.0, 0.0); return o;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Vortex"
            HLSLPROGRAM
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/StormVortex.hlsl"
            #include "Include/PrairieAir.hlsl"
            float4 _PsMarch;     // x radians per pixel, y steps, z farthest distance
            float4 _PsVortexView;   // part of the screen the target covers: xy scale, zw offset
            TEXTURE2D(_PsStormDepthTex);
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float2 uv = i.uv * _PsVortexView.xy + _PsVortexView.zw; float3 dir = normalize(PsRay(uv)); float limit = _PsMarch.z; if (dir.y < 0.0) limit = min(limit, _PsRayOrigin.y / -dir.y);
                float front = SAMPLE_TEXTURE2D_LOD(_PsStormDepthTex, sampler_LinearClamp, uv, 0.0).y;
                VortexResult r = VortexMarch(dir, limit, front, frac(PsDitherPattern(i.positionCS.xy) + _PsStormTime.z), _PsMarch.x, (int)_PsMarch.y); if (r.through > 0.999) return float4(0.0, 0.0, 0.0, 1.0);
                float4 air = PsAir(_PsRayOrigin.xyz + dir * r.depth); return float4(min(r.color * air.a + air.rgb * (1.0 - r.through), 4000.0), r.through);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Air"
            HLSLPROGRAM
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/StormMarch.hlsl"
            float4 _PsMarch;       // x slices, y steps for the farthest slice, z nearest distance, w log2(1 + farthest / nearest)
            // Air and rain between the eye and a set of distances, for surfaces and everything transparent. No cloud: none hangs in front of the land.
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float x = i.uv.x * _PsMarch.x, slice = floor(x); float2 n = float2(frac(x), i.uv.y) * 2.0 - 1.0; float3 dir = normalize(_PsRayForward.xyz + _PsRayRight.xyz * n.x + _PsRayUp.xyz * n.y), eye = _PsRayOrigin.xyz;
                float far = _PsMarch.z * (exp2((slice + 1.0) / _PsMarch.x * _PsMarch.w) - 1.0); if (dir.y < 0.0) far = min(far, max(_PsRayOrigin.y + 1.0, 1.0) / -dir.y * 1.02 + 5.0);
                int steps = (int)max(3.0, _PsMarch.y * (slice + 1.0) / _PsMarch.x); float c = dot(dir, _PsSunDirection.xyz), pr = SkyPhaseRayleigh(c), pm = SkyPhaseHaze(c), t0 = 0.0, tau = 0.0; float3 sum = 0.0, through = 1.0; StormLoadCell();
                float jitter = PsDitherPattern(i.positionCS.xy);
                [loop] for (int k = 0; k < steps; k++)
                {
                    float t1 = far * Sqr((k + 1.0) / steps), m = lerp(t0, t1, 0.25 + 0.5 * jitter); float3 w = eye + dir * m, loss, gain, clearGain; float h = max(StormSpace(w).y, 0.0), rain; StormAir(w, h, dir, pr, pm, 1.0, StormOpen(w, h), loss, rain, gain, clearGain);
                    float3 e = loss + rain, a = exp(-e * (t1 - t0)); sum += gain * through * (1.0 - a) / max(e, 1e-9); through *= a; t0 = t1;
                }
                return float4(sum, dot(through, 0.33333333));
            }
            ENDHLSL
        }
    }
}
