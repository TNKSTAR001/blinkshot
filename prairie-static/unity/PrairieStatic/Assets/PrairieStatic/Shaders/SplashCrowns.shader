// Raindrops breaking on what they hit: crowns on road, water and sheet metal, a dusting of tiny ones farther out. Every quad is one place that is
// struck, shows the crown grow and fall back within a quarter of a second, and is then moved somewhere else. RainSplash.cs supplies places and rate.
//
// Vertex: POSITION seed 0..1. TEXCOORD0: x -1..1, y 0..1, z rank 0..1, w seed. TEXCOORD1: x kind (0 near ground, 1 far ground, 2 on a vehicle), y second seed.
Shader "PrairieStatic/SplashCrowns"
{
    Properties
    {
        _SplashMap ("16 frames of a crown, 4 x 4, water level a fifth above the lower edge", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }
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

            TEXTURE2D(_SplashMap); SAMPLER(sampler_SplashMap);
            TEXTURE2D(_RainGroundTex); SAMPLER(sampler_RainGroundTex);   // see RainStreaks.shader
            float4 _RainGroundRect;
            #define SPLASH_HULL 48
            float4 _SplashBox[2];                                        // xy centre on the ground, z cell size m, w crowns across one quad
            float4 _SplashRate;                                          // x share struck on the ground, y on the vehicle, z size of a crown m, w size of one pixel at 1 m
            float4 _HullPoint[SPLASH_HULL], _HullNormal[SPLASH_HULL];    // places on the vehicle, world; w of the point: 1 in the open, 0 under a roof

            struct Hit { float4 seed : POSITION; float4 corner : TEXCOORD0; float2 kind : TEXCOORD1; };
            struct Crown { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; half4 color : TEXCOORD1; };

            Crown Vert(Hit v)
            {
                Crown o; o.positionCS = float4(0.0, 0.0, -2.0, 1.0); o.uv = 0.0; o.color = 0.0; float3 eye = _WorldSpaceCameraPos.xyz;
                int kind = (int)(v.kind.x + 0.5); float life = 0.20 + 0.10 * v.corner.w, clock = _PsTime.x / life + v.kind.y * 7.0, id = floor(clock), age = clock - id;
                float2 place = frac(v.seed.xz + frac(id * float2(0.7548777, 0.5698403))); float3 at, up = float3(0.0, 1.0, 0.0); float fade = 1.0, strength, many = 1.0, size = _SplashRate.z * (0.65 + 0.7 * frac(v.corner.w * 7.31 + id * 0.618));
                if (kind < 2)
                {
                    float4 box = _SplashBox[kind]; if (v.corner.z > _SplashRate.x) return o; many = box.w;
                    float2 q = frac(place - box.xy / box.z) - 0.5; at.xz = box.xy + q * box.z; float2 e = abs(q) * 2.0; fade = saturate((1.0 - max(e.x, e.y)) * 5.0);
                    float2 d = abs(at.xz - _RainGroundRect.xy); if (max(d.x, d.y) > _RainGroundRect.z - 1.0) return o;
                    float4 g = SAMPLE_TEXTURE2D_LOD(_RainGroundTex, sampler_RainGroundTex, at.xz * _RainGroundRect.w, 0.0); if (g.b < g.r - 0.2) return o;
                    at.y = g.b; strength = g.g * g.a; size *= 0.55 + 0.45 * g.g;
                }
                else
                {
                    if (v.corner.z > _SplashRate.y) return o; int k = (int)(frac(v.seed.x + id * 0.618034) * SPLASH_HULL); at = _HullPoint[k].xyz; up = _HullNormal[k].xyz; strength = _HullPoint[k].w * 0.9; size *= 0.8;
                    float3 t = normalize(cross(up, float3(0.13, 0.0, 1.0))); float2 j = place - 0.5; at += (t * j.x + cross(up, t) * j.y) * 0.12;   // the place stands for the metal round it
                }
                float3 d3 = at - eye; float away = length(d3); if (dot(d3, -UNITY_MATRIX_V[2].xyz) < 0.1 || strength < 0.02) return o;
                float3 side = normalize(cross(up, d3)); float half0 = size * 0.5 * many, tall = size, pixel = away * _SplashRate.w, thin = saturate(size / (pixel * 3.0));
                // Never smaller than three pixels: fewer, fainter spots instead of sparks.
                float grow = max(1.0, pixel * 3.0 / size); half0 *= lerp(1.0, grow, many > 1.5 ? 0.0 : 1.0); tall *= grow;
                float3 p = at + side * (half0 * v.corner.x) + up * (tall * (v.corner.y - 0.2)) - d3 / away * 0.03; o.positionCS = TransformWorldToHClip(p);
                float lod = max(log2(128.0 * pixel / max(tall, 1e-3)), 0.0);
                o.uv = float4((v.corner.x * 0.5 + 0.5) * many, v.corner.y, age * 15.99, lod); float4 air = PsAir(at);
                float3 light = PsShadePuff(at, -d3 / away, 0.62, 0.6) + PsEnvReflection(normalize(d3 / away * float3(0.7, 0.0, 0.7) + float3(0.0, 0.6, 0.0)), 0.5) * 0.22;
                o.color = half4(light * air.a + air.rgb, strength * fade * thin * 0.85 * saturate((away - 0.4) * 2.0)); return o;
            }

            half4 Frag(Crown i) : SV_Target
            {
                float n = floor(i.uv.x), frame = fmod(floor(i.uv.z) + n * 5.0, 16.0); float2 cell = float2(fmod(frame, 4.0), 3.0 - floor(frame * 0.25));
                half a = SAMPLE_TEXTURE2D_LOD(_SplashMap, sampler_SplashMap, (cell + float2(frac(i.uv.x), i.uv.y)) * 0.25, i.uv.w).a * i.color.a; return half4(i.color.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
