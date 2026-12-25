// The windshield and the rear window of the vehicle the camera sits in, seen from inside. Behind clean glass the picture stays as it is; where water
// lies, the pane shows the scene through that water instead (GlassWaterScene), bent by its slope. Fog, dirt and cracks lie over it. UVs are metres on
// the pane, v up. GlassPane.cs feeds it; running drops are drawn on top by GlassWaterDrops.shader.
Shader "PrairieStatic/GlassWaterPane"
{
    Properties
    {
        _DropsMap ("Standing drops: rg normal, b thickness, a random per drop; 0.35 m", 2D) = "black" {}
        _FlowMap ("Water running along v: rg normal, b thickness, a random per run; 0.35 m", 2D) = "black" {}
        _DirtMap ("Dirt: rgb colour, a cover", 2D) = "black" {}
        _FieldTex ("What the pane remembers", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+200" }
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
            #include "Include/SurfaceGlass.hlsl"

            TEXTURE2D(_DropsMap); SAMPLER(sampler_DropsMap);
            TEXTURE2D(_FlowMap);  SAMPLER(sampler_FlowMap);
            TEXTURE2D(_DirtMap);  SAMPLER(sampler_DirtMap);
            TEXTURE2D(_FieldTex); SAMPLER(sampler_FieldTex);
            TEXTURE2D(_PsGlassSceneTex); SAMPLER(sampler_PsGlassSceneTex);   // see GlassWaterScene.shader
            float4 _GlassMap;
            CBUFFER_START(UnityPerMaterial)
            float4 _DropsMap_ST, _FlowMap_ST, _DirtMap_ST;
            float4 _GlassArea;                 // pane metres to field texture: uv = p * xy + zw
            float4 _GlassCell;                 // xy texel of the field, z steepness of its lines
            float4 _GlassNow;                  // x share of the pane beaded 0..1, y sheet of running water 0..1, z fog inside 0..1, w dirt outside 0..1
            float4 _GlassRun;                  // xy velocity of running water m/s, z how it fans out per metre from the middle, w seconds
            float4 _GlassVent;                 // xy place of the vents, z height cleared above them m, w half width of the fan
            float4 _GlassTint;                 // rgb what passes, a height of the shade band (v)
            float4 _Hit0, _Hit1, _Hit2, _Hit3; // see Glass.shader
            CBUFFER_END

            struct PaneVertex { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct PanePixel
            {
                float4 positionCS : SV_POSITION; float4 p : TEXCOORD0;   // metres on the pane, field uv
                float3 ray : TEXCOORD1; float4 bend : TEXCOORD2;         // view-space ray; how one unit of slope along u and v moves the place looked up
                float4 flow : TEXCOORD3; half4 veil : TEXCOORD4;         // xy direction of running water here, zw place in its own frame; light on dirt, mirror share
            };

            PanePixel Vert(PaneVertex v)
            {
                PanePixel o; float3 p = TransformObjectToWorld(v.positionOS.xyz), n = normalize(TransformObjectToWorldNormal(v.normalOS)), t = normalize(TransformObjectToWorldDir(v.tangentOS.xyz)), b = cross(n, t) * v.tangentOS.w * unity_WorldTransformParams.w;
                o.positionCS = TransformWorldToHClip(p); o.p = float4(v.uv, v.uv * _GlassArea.xy + _GlassArea.zw); float3 view = p - _WorldSpaceCameraPos.xyz, eye = normalize(view);
                float3x3 m = (float3x3)UNITY_MATRIX_V; float3 r = mul(m, view), tv = mul(m, t), bv = mul(m, b); o.ray = float3(r.xy, -r.z); o.bend = float4(tv.xy, bv.xy);
                float2 run = _GlassRun.xy + float2(v.uv.x * _GlassRun.z, 0.0); o.flow = float4(run, 0.0, 0.0);
                o.veil = half4(PsShadePuff(p + eye * 0.4, -eye, 0.42, 0.72), 0.0); return o;
            }

            half4 Frag(PanePixel i) : SV_Target
            {
                float2 p = i.p.xy; half4 f = SAMPLE_TEXTURE2D(_FieldTex, sampler_FieldTex, i.p.zw);
                half gx = SAMPLE_TEXTURE2D(_FieldTex, sampler_FieldTex, i.p.zw + float2(_GlassCell.x, 0.0)).g, gy = SAMPLE_TEXTURE2D(_FieldTex, sampler_FieldTex, i.p.zw + float2(0.0, _GlassCell.y)).g;
                half2 slope = half2(f.g - gx, f.g - gy) * _GlassCell.z; half water = saturate(f.g * 3.0);
                // Standing drops: each comes back once enough rain has fallen since the spot was wiped, the later the higher its number.
                half grown = _GlassNow.x * (1.0 - f.r); half4 a = SAMPLE_TEXTURE2D(_DropsMap, sampler_DropsMap, p * 2.2), b = SAMPLE_TEXTURE2D(_DropsMap, sampler_DropsMap, p.yx * float2(4.3, -4.3) + 0.37);
                half sa = saturate(a.b * 12.0) * saturate((grown * 1.1 - a.a) * 9.0), sb = saturate(b.b * 12.0) * saturate((grown * 1.25 - 0.15 - b.a) * 9.0);
                half2 na = a.rg * 2.0 - 1.0, nb = half2(-(b.g * 2.0 - 1.0), b.r * 2.0 - 1.0); slope = lerp(slope, lerp(nb, na, sa), max(sa, sb)); water = max(water, max(sa, sb));
                // A sheet of water in pouring rain and the thin film behind a blade: ripples that run with it, two of them in turn so that nothing stretches.
                half sheet = max(_GlassNow.y * (1.0 - 0.75 * f.r), f.b);
                [branch] if (sheet > 0.02)
                {
                    float2 dir = i.flow.xy; float speed = max(length(dir), 1e-3); dir /= speed; float2 q = float2(p.x * dir.y - p.y * dir.x, dot(p, dir)) * float2(3.6, 0.9);
                    float s = _GlassRun.w * 1.3, k0 = frac(s), k1 = frac(s + 0.5); float2 step0 = float2(floor(s) * 0.37, -k0 * speed * 0.7), step1 = float2(floor(s + 0.5) * 0.37 + 0.19, -k1 * speed * 0.7);
                    half4 e0 = SAMPLE_TEXTURE2D(_FlowMap, sampler_FlowMap, q + step0), e1 = SAMPLE_TEXTURE2D(_FlowMap, sampler_FlowMap, q + step1); half4 e = lerp(e1, e0, 1.0 - abs(k0 * 2.0 - 1.0));
                    half2 ne = e.rg * 2.0 - 1.0; ne = half2(ne.x * dir.y + ne.y * dir.x, -ne.x * dir.x + ne.y * dir.y); half se = sheet * saturate(e.b * 4.0 + 0.15) * (1.0 - water); slope += ne * se * 0.8; water = max(water, se);
                }

                half crack = 0.0; float2 tilt = 0.0;
                [branch] if (_Hit0.z > 0.0) { float2 span = fwidth(p); float pixel = max(span.x, span.y); PsGlassStar(p, _Hit0, pixel, crack, tilt); PsGlassStar(p, _Hit1, pixel, crack, tilt); PsGlassStar(p, _Hit2, pixel, crack, tilt); PsGlassStar(p, _Hit3, pixel, crack, tilt); slope += tilt * 6.0; water = max(water, saturate(dot(tilt, tilt) * 900.0) * 0.8); }

                // Fog on the inside clears from the vents upward; its edge is ragged because the glass is not equally cold.
                half4 dirt = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, p * _DirtMap_ST.xy + _DirtMap_ST.zw);
                float2 d = p - _GlassVent.xy; half warm = saturate((_GlassVent.z * (1.0 - d.x * d.x * _GlassVent.w) - d.y) * 9.0 + (dirt.a - 0.5) * 0.8), fog = saturate(_GlassNow.z * (1.0 - warm));

                // Where the light behind this pixel comes from, and how far out of focus.
                float inv = rsqrt(dot(i.ray, i.ray)); float2 m = i.ray.xy * inv / (1.0 + i.ray.z * inv) - (i.bend.xy * slope.x + i.bend.zw * slope.y) * 0.34; float2 uv = 0.5 + m * _GlassMap.xy;
                half3 through = SAMPLE_TEXTURE2D_BIAS(_PsGlassSceneTex, sampler_PsGlassSceneTex, uv, fog * 4.0 - 0.7).rgb;
                half cover = 1.0 - (1.0 - water) * (1.0 - fog * 0.88); half3 color = through * (cover * lerp(1.0, 0.94, water));

                // Dirt: a dull film that glows against the light, thinner where the blades reach, streaked where they smear it.
                half lies = saturate(_GlassNow.w * (0.18 + 1.1 * dirt.a) * (1.0 - 0.80 * f.a + 0.35 * f.b)) * (1.0 - 0.5 * water) * 0.8, white = saturate(crack + fog * 0.25), veil = 1.0 - (1.0 - lies) * (1.0 - white);
                half3 shine = i.veil.rgb * lerp(dirt.rgb * 2.2, 1.6, white / max(veil, 0.01)); color = lerp(color, shine, veil); half alpha = 1.0 - (1.0 - cover) * (1.0 - veil);
                half band = saturate((p.y - _GlassTint.a) * 9.0); half3 pass = lerp(1.0, _GlassTint.rgb, band * band); half left = (1.0 - alpha) * dot(pass, half3(0.3, 0.55, 0.15)); return half4(color * pass, 1.0 - left);
            }
            ENDHLSL
        }
    }
}
