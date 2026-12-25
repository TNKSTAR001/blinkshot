// Hailstones: white, hard and quick. Falling ones are smeared by the shutter, those that strike hop two or three times and lie still, and what the
// ground map says has collected lies between the stalks and shrinks as it melts. A stone is a quad shaded as a ball. HailField.cs supplies the numbers.
//
// Vertex: POSITION seed 0..1. TEXCOORD0: xy corner -1..1, z rank 0..1, w seed. TEXCOORD1: x kind (0 strikes the ground, 1 strikes the vehicle, 2 lies), y second seed.
Shader "PrairieStatic/RainHail"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-30" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieLighting.hlsl"
            #include "Include/PrairieWind.hlsl"

            TEXTURE2D(_RainGroundTex); SAMPLER(sampler_RainGroundTex);   // see RainStreaks.shader
            float4 _RainGroundRect;
            #define HULL_POINTS 48
            float4 _HailBox[2];                                          // striking and lying stones: xy centre on the ground, z cell size m, w seconds from one stone of a quad to the next
            float4 _HailFall;                                            // xyz velocity of a falling stone m/s, w radius of the largest m
            float4 _HailShare;                                           // x share of quads that strike the ground, y the vehicle, z exposure time s, w size of one pixel at 1 m
            float4 _HailHull;                                            // xyz velocity of the vehicle m/s
            float4 _HailCamera;                                          // xyz velocity of the camera m/s
            float4 _HullPoint[HULL_POINTS], _HullNormal[HULL_POINTS];

            struct Stone { float4 seed : POSITION; float4 corner : TEXCOORD0; float2 kind : TEXCOORD1; };
            struct Ball { float4 positionCS : SV_POSITION; float4 local : TEXCOORD0; float3 axis : TEXCOORD1; half4 lamps : TEXCOORD2; float4 centre : TEXCOORD3; half4 air : TEXCOORD4; };

            float4 Ground(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_RainGroundTex, sampler_RainGroundTex, xz * _RainGroundRect.w, 0.0); }

            Ball Vert(Stone v)
            {
                Ball o; o.positionCS = float4(0.0, 0.0, -2.0, 1.0); o.local = 0.0; o.axis = 0.0; o.lamps = 0.0; o.centre = 0.0; o.air = half4(0, 0, 0, 1);
                float3 eye = _WorldSpaceCameraPos.xyz, at, move = 0.0; int kind = (int)(v.kind.x + 0.5); float r = _HailFall.w * (0.38 + 0.62 * v.corner.w * v.corner.w), fade = 1.0, sunk = 0.0;
                if (kind == 2)
                {
                    float4 box = _HailBox[1]; float2 q = frac(v.seed.xz - box.xy / box.z) - 0.5; at.xz = box.xy + q * box.z; float2 e = abs(q) * 2.0; float cover = PsGround(at.xz).w;
                    float2 d = abs(at.xz - _RainGroundRect.xy); if (v.corner.z > cover * 1.05 || max(d.x, d.y) > _RainGroundRect.z - 1.0) return o; float4 g = Ground(at.xz); if (g.b < g.r - 0.2) return o;
                    r = max(r, 0.004) * saturate((cover * 1.05 - v.corner.z) * 6.0 + 0.35); at.y = g.b + r * (0.75 - 0.5 * (1.0 - g.g)); fade = saturate((1.0 - max(e.x, e.y)) * 5.0);
                }
                else
                {
                    float period = _HailBox[0].w * (0.85 + 0.3 * v.kind.y), clock = _PsTime.x / period + v.kind.y * 13.0, id = floor(clock), s = (clock - id) * period, drop = 0.42;   // the last 0.42 s of the fall are shown
                    float4 h = frac(float4(v.seed.xz, v.corner.w, v.kind.y) * float4(17.13, 31.7, 57.9, 71.3) + id * float4(0.7548777, 0.5698403, 0.618034, 0.3247180)); float hard = 1.0; float3 base, up = float3(0.0, 1.0, 0.0), hull = 0.0;
                    if (kind == 0)
                    {
                        if (v.corner.z > _HailShare.x) return o; float4 box = _HailBox[0]; float2 q = frac(h.xy - box.xy / box.z) - 0.5; base.xz = box.xy + q * box.z; float2 e = abs(q) * 2.0; fade = saturate((1.0 - max(e.x, e.y)) * 5.0);
                        float2 d = abs(base.xz - _RainGroundRect.xy); if (max(d.x, d.y) > _RainGroundRect.z - 2.0) return o; float4 g = Ground(base.xz); if (g.b < g.r - 0.2) return o; base.y = g.b; hard = g.g;
                    }
                    else { if (v.corner.z > _HailShare.y) return o; int k = (int)(h.x * HULL_POINTS); base = _HullPoint[k].xyz; up = _HullNormal[k].xyz; hull = _HailHull.xyz; if (_HullPoint[k].w < 0.5) return o; hard = 0.8; }
                    at = base + up * r;
                    if (s < drop) { at -= (_HailFall.xyz - hull) * (drop - s); move = _HailFall.xyz; }
                    else
                    {
                        // Hops: each keeps a part of the speed. Loose ground swallows the first one.
                        float t = s - drop, bounce = lerp(0.05, 0.26, hard) * (0.6 + 0.8 * h.z), v0 = min(-_HailFall.y * bounce, 6.0), way = 6.2831853 * h.w; float3 away = float3(sin(way), 0.0, cos(way)) * (0.4 + 1.3 * h.z) * (0.35 + 0.65 * hard) + _HailFall.xyz * float3(0.12, 0.0, 0.12);
                        if (kind == 1)
                        {
                            // Off the hood it flies, and the vehicle drives out from under it.
                            float3 fly = up * v0 * 0.8 + away - hull * 0.75; at += fly * t + float3(0.0, -4.905 * t * t, 0.0); move = fly + hull + float3(0.0, -9.81 * t, 0.0); float floorY = Ground(at.xz).b + r; if (at.y < floorY) { at.y = floorY; move = 0.0; fade *= saturate(1.0 - (t - 1.2) * 2.0); }
                        }
                        else
                        {
                            float3 walk = 0.0; float hop = 0.0; float vy = v0; bool still = true;
                            for (int i = 0; i < 3; i++) { float len = vy * 0.2038736; if (t < len) { walk += away * t; hop = vy * t - 4.905 * t * t; move = away + float3(0.0, vy - 9.81 * t, 0.0); still = false; break; } walk += away * len; t -= len; away *= 0.45; vy *= 0.42; }
                            if (still) walk += away * min(t, 0.5) * (1.0 - min(t, 0.5));
                            at.xz += walk.xz; at.y = Ground(at.xz).b + r * (0.5 + 0.5 * hard) + hop; fade *= saturate((period - s) * 3.0);
                        }
                    }
                }
                float3 d3 = at - eye; float away3 = length(d3); if (dot(d3, -UNITY_MATRIX_V[2].xyz) < 0.15 || fade <= 0.01) return o;
                float3 view = d3 / away3, seen = move - _HailCamera.xyz * step(0.01, dot(move, move)); float3 flat = seen - view * dot(seen, view); float speed = length(flat); float3 along = speed > 0.05 ? flat / speed : normalize(cross(view, float3(0.31, 0.2, 0.93)));
                float3 side = cross(along, view); float pixel = away3 * _HailShare.w, shown = max(r, pixel * 0.6), smear = min(speed * _HailShare.z * 0.5, 0.35) / shown; fade *= min(r / shown, 1.0) * min(1.0, 2.6 / (1.0 + smear));
                float2 c = v.corner.xy * float2(1.0, 1.0 + smear); float3 p = at + (side * c.x + along * c.y) * shown - view * r * 0.5; o.positionCS = TransformWorldToHClip(p);
                o.local = float4(c, smear, shown / pixel); o.axis = side; o.centre = float4(at, v.corner.w); float3 only = PsShadePuff(at, -view, 0.8, 0.2) - 0.4 * (PsIrradiance(float3(0.0, 1.0, 0.0)) + PsIrradiance(-view)); o.lamps = half4(only, fade); o.air = PsAir(at); return o;
            }

            half4 Frag(Ball i) : SV_Target
            {
                float2 c = i.local.xy; c.y -= clamp(c.y, -i.local.z, i.local.z); float rr = dot(c, c), edge = saturate((1.0 - sqrt(rr)) * i.local.w + 0.5); clip(edge * i.lamps.a - 0.02);
                float3 view = normalize(i.centre.xyz - _WorldSpaceCameraPos.xyz), side = normalize(i.axis), along = cross(view, side), n = side * c.x + along * c.y - view * sqrt(saturate(1.0 - rr));
                n = normalize(n + 0.28 * sin(n.yzx * 6.0 + i.centre.w * 40.0));   // knobs of ice grown together
                float rim = 1.0 - saturate(-dot(n, view)); float3 light = PsIrradiance(n) * 0.72 + PsIrradiance(-n) * 0.16; light += PsEnvReflection(reflect(view, n), 0.62) * (0.03 + 0.25 * rim * rim * rim);
                float a = edge * i.lamps.a; float3 color = light * 0.92 + i.lamps.rgb; return half4((color * i.air.a + i.air.rgb) * a, a);
            }
            ENDHLSL
        }
    }
}
