// Leaves, straw, chaff, splinters, paper, shingles, clods, glass: small flat things tumbling in the wind. Four copies of one record per piece
// (Game/Effects/ParticleScraps.cs); the vertex shader turns the piece about its long axis and lights it, the pixel only shapes it.
// A piece thinner than a pixel is drawn a pixel wide and fainter by the same amount, so litter thins out with distance instead of sparkling.
Shader "PrairieStatic/ParticleScrap"
{
    Properties
    {
        [NoScaleOffset] _PieceTex ("Leaves, straw, chaff, splinters, 8 x 4", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+30" }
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

            TEXTURE2D(_PieceTex); SAMPLER(sampler_PieceTex);

            struct ScrapVertex { float3 positionOS : POSITION; float4 color : COLOR; float4 shape : TEXCOORD0; float4 axis : TEXCOORD1; uint id : SV_VertexID; };
            struct ScrapPixel
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;       // xy place on the piece -1..1, z look, w mip
                float4 light : TEXCOORD1;    // rgb light times tint, w opacity
                float4 haze : TEXCOORD2;     // rgb light the air adds, w glint
                float2 cell : TEXCOORD3;
            };

            ScrapPixel Vert(ScrapVertex v)
            {
                ScrapPixel o; float2 corner = float2(v.id & 1u, (v.id >> 1) & 1u) * 2.0 - 1.0; float look = floor(v.shape.w / 64.0), cell = v.shape.w - 64.0 * look; float3 centre = v.positionOS, eye = normalize(_WorldSpaceCameraPos.xyz - centre);
                float3 along = normalize(v.axis.xyz + float3(0.0, 1e-4, 0.0)), a = normalize(cross(along, abs(along.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0))), b = cross(along, a);
                // Tumbling: about the long axis, and more slowly end over end.
                float tip = v.shape.z * 0.37 * v.axis.w; float st = sin(tip), ct = cos(tip); float3 l2 = along * ct + b * st; b = b * ct - along * st; along = l2; float s = sin(v.shape.z), c = cos(v.shape.z); float3 across = a * c + b * s, normal = b * c - a * s;
                if (look > 2.5) { across = UNITY_MATRIX_V[0].xyz * c + UNITY_MATRIX_V[1].xyz * s; along = UNITY_MATRIX_V[1].xyz * c - UNITY_MATRIX_V[0].xyz * s; normal = eye; }
                float depth = max(dot(centre - _WorldSpaceCameraPos.xyz, -UNITY_MATRIX_V[2].xyz), 0.05), pixel = 2.0 * depth / (UNITY_MATRIX_P[1][1] * _ScreenParams.y); if (UNITY_MATRIX_P[1][1] < 0.0) pixel = -pixel;
                // Never thinner than about a pixel in either direction, seen from here.
                float wide = max(v.shape.x, 1e-4), tall = max(v.shape.y, 1e-4), seenW = length(across - eye * dot(across, eye)) * wide, seenT = length(along - eye * dot(along, eye)) * tall, least = 0.62 * pixel, faint = 1.0;
                float3 e1 = across * wide, e2 = along * tall;
                if (seenW < least) { float3 side = normalize(cross(e2, eye) + UNITY_MATRIX_V[0].xyz * 1e-4); e1 = side * least; faint *= max(seenW, wide * 0.18) / least; } if (seenT < least) { float3 side = normalize(cross(eye, e1) + UNITY_MATRIX_V[1].xyz * 1e-4); e2 = side * least; faint *= max(seenT, tall * 0.18) / least; }
                float3 p = centre + e1 * corner.x + e2 * corner.y; o.positionCS = TransformWorldToHClip(p);

                float facing = dot(normal, eye); if (facing < 0.0) normal = -normal; float3 tint = v.color.rgb * v.color.rgb, sun = PsSun(centre); float ndl = dot(normal, _PsSunDir.xyz), through = look < 0.5 ? 0.45 : look < 1.5 ? 0.18 : 0.5;
                float3 light = PsIrradiance(normal) * 0.9 + PsIrradiance(-normal) * through * 0.6 + sun * (saturate(ndl) + through * saturate(-ndl) * (1.0 + 2.0 * pow(saturate(-dot(eye, _PsSunDir.xyz)), 3.0))); int n = min(_PsLightCount, PS_MAX_LIGHTS), i;
                for (i = 0; i < n; i++)
                {
                    float3 d = _PsLightPosRange[i].xyz - centre; float dd = dot(d, d), range = _PsLightPosRange[i].w, w = saturate(1.0 - (dd * dd) / (range * range * range * range)); if (w <= 0.0) continue; float3 dir = d * rsqrt(max(dd, 1e-4)); float4 spot = _PsLightDirOuter[i];
                    float cone = saturate((dot(-dir, spot.xyz) - spot.w) / max(_PsLightColorInner[i].w - spot.w, 1e-3)); if (spot.w < -1.5) cone = 1.0; float f = dot(normal, dir); light += _PsLightColorInner[i].rgb * (w * w * cone * cone / max(dd, 0.1) * (saturate(f) + through * saturate(-f)));
                }
                n = min(_PsFlashCount, PS_MAX_FLASHES); for (i = 0; i < n; i++) { float3 d = _PsFlashPosRange[i].xyz - centre; float dd = max(dot(d, d), 900.0), reach = _PsFlashPosRange[i].w, w = saturate(1.0 - dd / (reach * reach)); light += _PsFlashColor[i].rgb * (w * w * 1e6 / dd * saturate(0.4 + 0.6 * dot(normal, normalize(d)))); }
                // Glass shows the sky and, now and then, the sun: the facet that happens to stand right.
                float glint = 0.0; if (look > 1.5 && look < 2.5) { float3 r = reflect(-eye, normal); light = light * 0.35 + PsSky(r) * 1.1; glint = pow(saturate(dot(r, _PsSunDir.xyz)), 60.0) * 14.0; tint = lerp(tint, 1.0, 0.4); }
                float4 air = PsAir(centre); float3 keep = air.a * exp(-_PsAirTint.rgb * distance(centre, _WorldSpaceCameraPos.xyz)); o.light = float4(light * tint * keep, v.color.a * faint); o.haze = float4(air.rgb, 0.0); o.light.rgb += sun * keep * glint;
                float shown = max(length(e1), length(e2)) / pixel; o.uv = float4(corner, look, max(0.0, log2(64.0 / max(shown, 1.0)))); o.cell = float2(fmod(cell, 8.0), floor(cell / 8.0)); return o;
            }

            half4 Frag(ScrapPixel i) : SV_Target
            {
                float2 uv = i.uv.xy; float3 color = i.light.rgb; float cover = 1.0;
                if (i.uv.z < 0.5)
                {
                    float2 at = float2((i.cell.x + uv.x * 0.49 + 0.5) / 8.0, 1.0 - (i.cell.y + 0.5 - uv.y * 0.49) / 4.0); half4 t = SAMPLE_TEXTURE2D_LOD(_PieceTex, sampler_PieceTex, at, i.uv.w); cover = saturate(t.a * 1.15); color *= t.rgb;
                }
                else if (i.uv.z < 1.5) { float2 e = 1.0 - abs(uv); cover = saturate(min(e.x, e.y) * 14.0 + 0.2); color *= 0.92 + 0.08 * uv.y; }                                 // a plain sheet
                else if (i.uv.z < 2.5) cover = saturate((1.0 - abs(uv.x) - abs(uv.y) * 0.8) * 5.0) * 0.75;                                                                         // a chip of glass
                else if (i.uv.z < 3.5) { float r = length(uv * float2(1.0, 1.0 + 0.25 * uv.x)); cover = saturate((0.95 - r) * 5.0); color *= 0.72 + 0.4 * uv.y * 0.5; }            // a clod
                else { float r = length(uv); cover = saturate(1.0 - r) * (0.75 + 0.25 * sin(uv.x * 9.0 + uv.y * 7.0)); cover *= cover * 1.6; }                                     // a tuft of insulation
                cover = saturate(cover) * i.light.w; clip(cover - 0.004); return half4((color + i.haze.rgb) * cover, cover);
            }
            ENDHLSL
        }
    }
}
