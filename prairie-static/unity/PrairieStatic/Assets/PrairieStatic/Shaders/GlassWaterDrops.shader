// Drops big enough to run, one quad each on the outside of the pane, and insects that met it. The outline of a drop hangs or trails with the way it
// goes; its slope bends the scene like the small ones do. GlassPane.cs sends places in metres on the pane and the curved surface they lie on.
Shader "PrairieStatic/GlassWaterDrops"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+201" }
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

            #define DROPS 160
            TEXTURE2D(_PsGlassSceneTex); SAMPLER(sampler_PsGlassSceneTex);
            float4 _GlassMap;
            float4 _GlassDrop[DROPS];          // xy place m, z radius m (0 none, below 0 an insect), w seed 0..1
            float4 _GlassLean[DROPS];          // xy unit vector the drop moves along, z how drawn out 0..1, w opacity
            float4 _GlassShape[6];             // object-space surface: 1, u, v, u2, uv, v2
            float4 _GlassLook;                 // x smallest radius to draw m (a pixel and a half at one metre of distance), y fog 0..1

            struct Corner { float3 positionOS : POSITION; };   // xy corner -1..1, z index
            struct DropPixel { float4 positionCS : SV_POSITION; float4 local : TEXCOORD0; float3 ray : TEXCOORD1; float4 bend : TEXCOORD2; half4 veil : TEXCOORD3; };

            float3 Place(float2 p) { return _GlassShape[0].xyz + _GlassShape[1].xyz * p.x + _GlassShape[2].xyz * p.y + _GlassShape[3].xyz * (p.x * p.x) + _GlassShape[4].xyz * (p.x * p.y) + _GlassShape[5].xyz * (p.y * p.y); }

            DropPixel Vert(Corner v)
            {
                DropPixel o; int k = (int)(v.positionOS.z + 0.5); float4 drop = _GlassDrop[k], lean = _GlassLean[k]; float r = abs(drop.z); float2 d = lean.xy, n = float2(-d.y, d.x), c = v.positionOS.xy * 1.15;
                // Pointed behind, round in front.
                float2 q = float2(c.x, c.y * (c.y < 0.0 ? 1.0 + 1.3 * lean.z : 1.0)); float3 a = TransformObjectToWorld(Place(drop.xy)); float away = distance(a, _WorldSpaceCameraPos.xyz), grow = max(1.0, _GlassLook.x * away / max(r, 1e-5));
                float2 at = drop.xy + (n * q.x + d * q.y) * r * grow; float3 os = Place(at), p = TransformObjectToWorld(os); float e = 0.01; float3 t = normalize(TransformObjectToWorld(Place(at + float2(e, 0.0))) - p), b = normalize(TransformObjectToWorld(Place(at + float2(0.0, e))) - p);
                p += normalize(_WorldSpaceCameraPos.xyz - p) * 0.0015; o.positionCS = r > 0.0 ? TransformWorldToHClip(p) : float4(0.0, 0.0, -2.0, 1.0); o.local = float4(c, lean.z, drop.w);
                float3x3 m = (float3x3)UNITY_MATRIX_V; float3 view = mul(m, p - _WorldSpaceCameraPos.xyz), tw = t * n.x + b * n.y, bw = t * d.x + b * d.y; o.ray = float3(view.xy, -view.z); o.bend = float4(mul(m, tw).xy, mul(m, bw).xy);
                o.veil = half4(drop.z < 0.0 ? PsShadePuff(p, -normalize(p - _WorldSpaceCameraPos.xyz), 1.0, 0.3) : float3(0.0, 0.0, 0.0), lean.w / (grow * grow) * (drop.z < 0.0 ? -1.0 : 1.0)); return o;
            }

            half4 Frag(DropPixel i) : SV_Target
            {
                float2 q = i.local.xy; float s = i.local.w; q.x *= 1.0 + (q.y < 0.0 ? -q.y * i.local.z * 0.9 : 0.0); q += 0.10 * sin(q.yx * 3.1 + s * 40.0) * (1.0 - 0.6 * i.local.z);   // no two outlines alike
                float rr = dot(q, q), px = fwidth(rr) + 1e-4; half a = saturate((1.0 - rr) / px + 0.5) * abs(i.veil.a); clip(a - 0.004);
                if (i.veil.a < 0.0)
                {
                    half body = saturate(1.6 - rr * 3.0 + 1.2 * sin(q.x * 9.0 + s * 50.0) * sin(q.y * 7.0 - s * 30.0)); half c = a * (0.25 + 0.6 * body); return half4(i.veil.rgb * lerp(half3(0.34, 0.30, 0.12), half3(0.05, 0.04, 0.03), body) * c, c);
                }
                // Flat on top, steep at the rim, like water that wets glass badly.
                half2 slope = q * (0.35 + 1.25 * rr * rr); float inv = rsqrt(dot(i.ray, i.ray)); float2 m = i.ray.xy * inv / (1.0 + i.ray.z * inv) - (i.bend.xy * slope.x + i.bend.zw * slope.y) * 0.34;
                half3 c = SAMPLE_TEXTURE2D_BIAS(_PsGlassSceneTex, sampler_PsGlassSceneTex, 0.5 + m * _GlassMap.xy, _GlassLook.y * 4.0 - 1.0).rgb * (0.97 - 0.35 * rr * rr * rr); return half4(c * a, a);
            }
            ENDHLSL
        }
    }
}
