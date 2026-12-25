Shader "PrairieStatic/StormMaps"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off Blend Off
        Pass
        {
            Name "SunMap"
            HLSLPROGRAM
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/StormLight.hlsl"
            // Marches away from the sun through the shaped volumes and notes where the light goes out.
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float2 q = float2(SunUnwarp(i.uv.x * 2.0 - 1.0), SunUnwarp(i.uv.y * 2.0 - 1.0)); float reach = _PsSunMapOrigin.w; StormLoadCell();
                float3 o = _PsSunMapOrigin.xyz + _PsSunMapSide.xyz * (q.x * reach) + _PsSunMapUp.xyz * (q.y * _PsSunMapSide.w), d = -_PsSunDirection.xyz; float2 e;
                float t = -reach, tau = 0.0, front = 60.0, rainStart = 60.0, rainTau = 0.0, rainLen = 0.0;
                [loop] for (int k = 0; k < 72 && t < reach; k++)
                {
                    float3 w = o + d * t; e = w.xz - _PsRayOrigin.xz; w.y -= dot(e, e) * _PsRayOrigin.w; float3 p = StormSpace(w); float step = 900.0;
                    if (p.y > -200.0 && p.y < _cTop + 2500.0)
                    {
                        StormMatter s = StormDensity(p, 160.0); step = clamp(s.clear * 0.7, 140.0, 2500.0); if (s.clear < 0.0) { tau += 0.02 * step * saturate(-s.clear / 60.0); if (tau > 1.0) { front = t * 0.001; break; } }
                        if (p.y < _PsRainShape.z * 1.25) { step = min(step, 500.0); float2 r = StormRain(w, max(p.y, 0.0)); float x = (r.x + r.y) * step; if (x > 0.002) { rainStart = min(rainStart, t * 0.001); rainTau += x; rainLen += step; } }
                    }
                    t += step;
                }
                return float4(front, rainStart, rainLen > 0.0 ? rainTau / rainLen : 0.0, min(rainTau, 30.0));
            }
            ENDHLSL
        }
        Pass
        {
            Name "Horizon"
            HLSLPROGRAM
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/StormLight.hlsl"
            float4 _PsHorizonSet;      // x first direction index
            // How far the cloud ceiling reaches in one direction, lengthened by rain that hides the horizon behind it.
            float Reach(float2 xz, float2 d)
            {
                float far = 0.0, s = 120.0, tau = 0.0;
                [loop] for (int k = 0; k < 12; k++)
                {
                    float step = 180.0 * exp2(k * 0.42); float2 at = xz + d * (s + 0.5 * step); float3 p = float3(at.x - _cOrigin.x, _cBase + 260.0, at.y - _cOrigin.y); float cover = saturate(0.5 - StormAbove(p).x / 500.0);
                    far = max(far, (s + step) * smoothstep(0.35, 0.65, cover)); float2 r = StormRain(float3(at.x, 200.0, at.y), 200.0); tau += (r.x + r.y) * step; s += step;
                }
                float here = saturate(0.5 - StormAbove(float3(xz.x - _cOrigin.x, _cBase + 260.0, xz.y - _cOrigin.y)).x / 500.0); far = max(far, 0.0) * lerp(0.6, 1.0, here);
                float d2 = (far + 60.0) * exp(min(tau * 0.8, 5.0)); return d2 / (d2 + 4000.0);
            }
            float4 Frag(PsFullScreen i) : SV_Target
            {
                StormLoadCell(); float2 xz = (i.uv - _PsHorizonRect.zw) / _PsHorizonRect.xy; float a = _PsHorizonSet.x * 0.25 * PS_PI; float2 d0 = float2(sin(a), cos(a)), r = float2(0.70710678, 0.70710678), d1 = float2(d0.x * r.x + d0.y * r.x, d0.y * r.x - d0.x * r.x);
                return float4(Reach(xz, d0), Reach(xz, d1), Reach(xz, float2(d0.y, -d0.x)), Reach(xz, float2(d1.y, -d1.x)));
            }
            ENDHLSL
        }
    }
}
