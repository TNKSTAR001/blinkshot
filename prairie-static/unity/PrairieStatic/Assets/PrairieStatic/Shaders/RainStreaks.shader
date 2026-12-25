// Rain between the lens and about thirty metres, and water dripping from edges. One mesh of quads; every quad is a drop drawn as the short line it
// covers while the shutter is open. RainField.cs supplies how far the drops have fallen, the wind and the camera's own speed.
//
// Vertex: POSITION seed 0..1 in three axes. TEXCOORD0: x -1..1 across, y 0..1 along, z rank 0..1 (quads below the wanted share are drawn), w seed 0..1.
//         TEXCOORD1: x layer (0 near, 1 middle, 2 far bundles, 3 drips), y second seed.
Shader "PrairieStatic/RainStreaks"
{
    Properties
    {
        _StreakMap ("Eight streaks side by side: r slope across, b bright core, a opacity", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieLighting.hlsl"

            TEXTURE2D(_StreakMap); SAMPLER(sampler_StreakMap);
            // Round the camera, 1 m cells, wraps: r nothing falls below this height (m), g how a drop breaks there 0..1, b height of what it lands on, a share of the rain that arrives.
            TEXTURE2D(_RainGroundTex); SAMPLER(sampler_RainGroundTex);
            float4 _RainGroundRect;          // xy centre, z half size, w 1 / tile size

            #define RAIN_LAYERS 3
            #define RAIN_BOXES 4
            #define RAIN_EDGES 16
            float4 _RainCell[RAIN_LAYERS];   // xyz where the lattice of this layer stands (fraction of its cell), w cell size m
            float4 _RainTurn[RAIN_LAYERS];   // x whole cells fallen, y fall speed m/s, z drop radius m, w opacity
            float4 _RainShift[RAIN_LAYERS];  // xyz centre of the box relative to the camera, w streaks per quad (bundles)
            float4 _RainWindLow, _RainWindHigh;   // xyz m/s near the ground and at w metres above it
            float4 _RainCamera;              // xyz velocity of the camera m/s, w exposure time s
            float4 _RainShare;               // x share of quads here, y the same 40 m ahead, z size of one pixel at 1 m, w strength of gust sheets
            float4 _RainAhead;               // xy unit vector of the view on the ground, zw drift of the gust pattern m
            float4 _RainBoxX[RAIN_BOXES], _RainBoxY[RAIN_BOXES], _RainBoxZ[RAIN_BOXES];   // rows world -> -1..1 inside a closed cab
            float4 _RainEdgeA[RAIN_EDGES], _RainEdgeB[RAIN_EDGES];                        // edges that drip: xyz ends; w of A how wet 0..1, w of B height below

            struct Drop { float4 seed : POSITION; float4 corner : TEXCOORD0; float2 kind : TEXCOORD1; };
            struct Line { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : TEXCOORD1; };

            float2 Hash2(float2 p) { float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
            float Wave(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f); return lerp(lerp(Hash2(i).x, Hash2(i + float2(1, 0)).x, f.x), lerp(Hash2(i + float2(0, 1)).x, Hash2(i + 1.0).x, f.x), f.y); }

            /// 1 where rain falls, 0 inside a closed cab or under a roof.
            float Open(float3 p)
            {
                float dry = 0.0;
                for (int i = 0; i < RAIN_BOXES; i++) { float4 q = float4(p, 1.0); float3 b = abs(float3(dot(_RainBoxX[i], q), dot(_RainBoxY[i], q), dot(_RainBoxZ[i], q))); dry = max(dry, step(max(b.x, max(b.y, b.z)), 1.0)); }
                float2 d = abs(p.xz - _RainGroundRect.xy); float near = step(max(d.x, d.y), _RainGroundRect.z);
                float roof = SAMPLE_TEXTURE2D_LOD(_RainGroundTex, sampler_RainGroundTex, p.xz * _RainGroundRect.w, 0.0).r;
                return (1.0 - dry) * (1.0 - near * step(p.y, roof));
            }

            /// What a drop shows: it gathers light from a cone of 165 degrees and turns it upside down, so it is as bright as the whole scene is on average, not as what lies behind it.
            float3 Water(float3 p, float3 ahead)
            {
                float3 up = normalize(ahead * float3(0.8, 0.35, 0.8) + float3(0.0, 0.55, 0.0));
                float3 c = PsEnvReflection(up, 0.42) * 0.55 + PsIrradiance(normalize(ahead + float3(0.0, 0.25, 0.0))) * 0.45;
                return c + PsShadePuff(p, -ahead, 0.55, 0.82) - 0.275 * (PsIrradiance(float3(0.0, 1.0, 0.0)) + PsIrradiance(-ahead));   // sun, lamps and lightning only
            }

            Line Vert(Drop v)
            {
                Line o; o.positionCS = float4(0.0, 0.0, -2.0, 1.0); o.uv = 0.0; o.color = 0.0;
                float3 eye = _WorldSpaceCameraPos.xyz, forward = -UNITY_MATRIX_V[2].xyz, at, move; float radius, opacity, fade = 1.0, cells = 1.0; int layer = (int)(v.kind.x + 0.5);
                if (layer < RAIN_LAYERS)
                {
                    float4 cell = _RainCell[layer], turn = _RainTurn[layer], shift = _RainShift[layer];
                    // Each time a drop leaves through the floor of its box it comes back somewhere else, so no path is seen twice.
                    float3 t = v.seed.xyz + cell.xyz; float id = floor(t.y) + turn.x; float2 other = frac(id * float2(0.7548777, 0.5698403)); t.xz += other;
                    float3 q = frac(t) - 0.5; at = eye + shift.xyz + q * cell.w; float3 e = abs(q) * 2.0; fade = saturate((1.0 - max(e.x, max(e.y, e.z))) * 4.0);
                    float height = saturate((at.y - _RainWindLow.w) / _RainWindHigh.w); float gustiness = 0.8 + 0.4 * v.corner.w;
                    move = lerp(_RainWindLow.xyz, _RainWindHigh.xyz, height) * gustiness; move.y -= turn.y * (0.82 + 0.36 * v.corner.w); radius = turn.z * (0.7 + 0.6 * v.kind.y); opacity = turn.w; cells = shift.w;
                    float along = saturate(dot(at.xz - eye.xz, _RainAhead.xy) / 40.0), share = lerp(_RainShare.x, _RainShare.y, along);
                    // Curtains: bands some thirty metres apart that ride on the wind, denser and thinner than the mean.
                    float sheet = Wave((at.xz - _RainAhead.zw) / 17.0) * 0.65 + Wave((at.xz - _RainAhead.zw) / 6.1) * 0.35; share *= lerp(1.0, 0.25 + 1.5 * sheet, _RainShare.w);
                    if (v.corner.z > share) return o;
                    fade *= saturate((share - v.corner.z) * 12.0 + 0.15) * lerp(1.0, 0.55 + 0.9 * sheet, _RainShare.w) * Open(at);
                }
                else
                {
                    // Drips: a drop hangs, lets go, falls freely. Every edge has as many as it is wet.
                    int k = (int)(v.seed.x * RAIN_EDGES); float4 a = _RainEdgeA[k], b = _RainEdgeB[k]; if (v.corner.z > a.w) return o;
                    float drop = max(b.w, 0.05), fall = sqrt(drop / 4.905), wait = 0.25 + 1.4 * v.corner.w * v.corner.w / max(a.w, 0.1), clock = _PsTime.x / (fall + wait) + v.kind.y, n = floor(clock), s = (clock - n) * (fall + wait) - wait;
                    float place = frac(v.seed.y + frac(n * 0.618034) * 0.04); at = lerp(a.xyz, b.xyz, place); float3 wind = _RainWindLow.xyz * 0.3; s = max(s, 0.0); at += wind * s * s * 0.6; at.y -= 4.905 * s * s;
                    move = float3(wind.x * s, -9.81 * s - 0.02, wind.z * s); radius = 0.0021 + 0.0008 * v.corner.w; opacity = 1.6; if (dot(at - eye, at - eye) > 900.0) return o;
                }
                float3 d = at - eye; float away = length(d); if (fade <= 0.0 || dot(d, forward) < 0.02) return o;
                float3 view = d / away, seen = move - _RainCamera.xyz; float speed = max(length(seen), 0.1); float3 axis = seen / speed; float reach = min(speed * _RainCamera.w, 0.9) * 0.5;
                if (cells > 1.5) reach *= 2.2;
                // Keep both ends in front of the lens.
                float z = dot(d, forward), slope = dot(axis, forward) * reach, low = max(z - abs(slope), 0.18), cut = abs(slope) > 1e-4 ? saturate((z - low) / abs(slope)) : 1.0; reach *= cut; if (z < 0.2) return o;
                float3 side = cross(axis, view); float turned = length(side); side = turned > 1e-3 ? side / turned : normalize(cross(view, float3(0.0, 1.0, 0.01))); float3 tip = cross(side, view);
                // A drop thinner than a pixel becomes a fainter pixel, never a flickering one.
                float width = radius * 1.7 * cells * (cells > 1.5 ? 9.0 : 1.0), least = away * _RainShare.z * 0.75; opacity *= min(width / least, 1.0); width = max(width, least);
                float2 c = float2(v.corner.x, v.corner.y * 2.0 - 1.0); float3 p = at + axis * (reach * c.y) + (side * c.x + tip * (c.y * sign(dot(tip, axis) + 1e-4))) * width;
                // The longer the line, the thinner the water is spread over it. Lines close to the lens are out of focus and fade.
                opacity *= pow(0.12 / max(reach * 2.0 * turned + 0.05, 0.05), 0.45) * saturate((away - 0.35) * 1.4) * fade;
                o.positionCS = TransformWorldToHClip(p); float strip = floor(v.corner.w * 7.99);
                o.uv = float2((strip + 0.5 + 0.5 * v.corner.x * cells) * 0.125, v.corner.y); float4 air = PsAir(at);
                o.color = half4(Water(at, view) * air.a + air.rgb, saturate(opacity) * 0.9); return o;
            }

            half4 Frag(Line i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_StreakMap, sampler_StreakMap, i.uv); half a = t.a * i.color.a;
                return half4(i.color.rgb * (0.8 + 0.7 * t.b) * a, a);
            }
            ENDHLSL
        }
    }
}
