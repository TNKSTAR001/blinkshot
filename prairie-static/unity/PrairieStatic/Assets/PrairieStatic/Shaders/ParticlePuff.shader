// Dust, smoke, steam and flame in one sorted draw. Every quad is four copies of one record (Game/Effects/ParticlePuffs.cs, FireFlames.cs); the vertex
// number tells the corner. Smoke and dust come from sheets lit from six sides beforehand: the vertex shader works out how much light arrives from each side
// (sky, sun, lamps, fires, lightning) and the pixel only blends the six pictures, so a column of smoke is as well lit as a wall and costs two texture reads.
// Output is premultiplied: smoke covers, flame adds, and both sort together.
Shader "PrairieStatic/ParticlePuff"
{
    Properties
    {
        [NoScaleOffset] _SmokeSideTex ("Smoke lit from right, left, top; opacity", 2D) = "gray" {}
        [NoScaleOffset] _SmokeDeepTex ("Smoke lit from bottom, back, front; thickness", 2D) = "gray" {}
        [NoScaleOffset] _DustSideTex ("Dust lit from right, left, top; opacity", 2D) = "gray" {}
        [NoScaleOffset] _DustDeepTex ("Dust lit from bottom, back, front; thickness", 2D) = "gray" {}
        [NoScaleOffset] _FlameTex ("Flame frames, 8 x 8", 2D) = "black" {}
        _Soft ("Fade against solid things (0 off)", Range(0, 1)) = 1
        _FlameLight ("Brightness of a flame", Float) = 5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+20" }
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

            TEXTURE2D(_SmokeSideTex); SAMPLER(sampler_SmokeSideTex);
            TEXTURE2D(_SmokeDeepTex); SAMPLER(sampler_SmokeDeepTex);
            TEXTURE2D(_DustSideTex);  SAMPLER(sampler_DustSideTex);
            TEXTURE2D(_DustDeepTex);  SAMPLER(sampler_DustDeepTex);
            TEXTURE2D(_FlameTex);     SAMPLER(sampler_FlameTex);
            CBUFFER_START(UnityPerMaterial)
            float _Soft, _FlameLight;
            CBUFFER_END

            struct PuffVertex { float3 positionOS : POSITION; float4 color : COLOR; float4 shape : TEXCOORD0; float4 axis : TEXCOORD1; uint id : SV_VertexID; };
            struct PuffPixel
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;          // xy place in the cell 0..1, z optical depth, w mip
                float4 screen : TEXCOORD1;      // xy times w, w distance along the view, z softness 1 / m
                float4 cell : TEXCOORD2;        // xy cell, z sheet, w spare
                float4 right : TEXCOORD3;       // light from each side with the albedo in it; w parts hold a seventh colour, the light
                float4 left : TEXCOORD4;        //   that haze adds
                float4 top : TEXCOORD5;
                float3 bottom : TEXCOORD6;
                float3 back : TEXCOORD7;
                float3 front : TEXCOORD8;
            };

            /// Adds one light, given as the brightness of a card facing it, to the six sides.
            void AddLight(float3 l, float3 light, inout float3 side[6])
            {
                float3 p = saturate(l), n = saturate(-l); p *= p; n *= n;
                side[0] += light * p.x; side[1] += light * n.x; side[2] += light * p.y; side[3] += light * n.y; side[4] += light * n.z; side[5] += light * p.z;
            }
            float Phase(float g, float c) { float g2 = g * g; return min((1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * c, 1e-3), 1.5), 9.0); }

            PuffPixel Vert(PuffVertex v)
            {
                PuffPixel o; float2 corner = float2(v.id & 1u, (v.id >> 1) & 1u) * 2.0 - 1.0;
                float3 centre = v.positionOS, right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz, toEye = UNITY_MATRIX_V[2].xyz;
                float radius = v.shape.x, sheet = floor(v.shape.w / 64.0), cell = v.shape.w - 64.0 * sheet, cells = sheet > 1.5 ? 8.0 : 4.0; float2 size = radius;
                float3 albedo = v.color.rgb * v.color.rgb;

                if (sheet > 1.5)
                {
                    // A flame stands on its foot and leans in space, not on the screen: seen along the wind it is short and broad, seen across it long and torn.
                    float3 look = normalize(float3(toEye.x, 0.0, toEye.z) + 1e-5); right = normalize(cross(look, float3(0.0, 1.0, 0.0))); up = float3(0.0, 1.0, 0.0);
                    size = float2(radius, v.shape.z * 0.5); centre += up * size.y + v.axis.xyz * (corner.y * 0.5 + 0.5);
                }
                else
                {
                    float s2 = dot(v.axis.xyz, v.axis.xyz);
                    if (s2 > 0.01)
                    {
                        // A long one lies along its axis as seen from here, and foreshortens when seen end on.
                        float stretch = sqrt(s2); float3 a = v.axis.xyz / stretch, flat = a - toEye * dot(a, toEye); float l = length(flat);
                        right = l > 0.05 ? flat / l : right; up = cross(right, toEye); size.x = radius * sqrt(1.0 + (stretch * stretch - 1.0) * l * l);
                    }
                    else { float s = sin(v.shape.z), c = cos(v.shape.z); float3 r = right * c + up * s; up = up * c - right * s; right = r; }
                }
                float3 p = centre + right * (corner.x * size.x) + up * (corner.y * size.y); o.positionCS = TransformWorldToHClip(p);
                o.screen = float4(o.positionCS.x * 0.5 + o.positionCS.w * 0.5, o.positionCS.y * _ProjectionParams.x * 0.5 + o.positionCS.w * 0.5, _Soft / max(radius * 0.7, 0.05), o.positionCS.w);
                float pixels = size.x * abs(UNITY_MATRIX_P[0][0]) * _ScreenParams.x / max(o.positionCS.w, 0.05); float texels = sheet > 1.5 ? 128.0 : 256.0;
                o.uv = float4(corner * 0.5 + 0.5, v.shape.y, max(0.0, log2(texels / max(pixels, 1.0)) - 0.3));
                o.cell = float4(fmod(cell, cells), floor(cell / cells), sheet, 0.0);

                float4 air = PsAir(p); float3 through = air.a * exp(-_PsAirTint.rgb * distance(p, _WorldSpaceCameraPos.xyz)); float3 side[6]; int i;
                if (sheet > 1.5)
                {
                    for (i = 0; i < 6; i++) side[i] = 0.0;
                    side[0] = albedo * through * _FlameLight; float tall = max(v.shape.z, 0.05), wide = max(2.0 * radius, 0.05);
                    side[1] = float3(clamp(dot(v.axis.xyz, right) / wide, -1.1, 1.1), saturate(length(v.axis.xyz) / tall * 0.45), v.axis.w); side[2] = float3(v.shape.y, v.color.a, tall / wide);
                }
                else
                {
                    // Skylight from six cards; a dense puff passes light around inside itself and returns more of it than a thin one.
                    float dense = saturate(v.shape.y * 0.7); float3 axes[6] = { right, -right, up, -up, -toEye, toEye };
                    for (i = 0; i < 6; i++) side[i] = PsIrradiance(axes[i]) * lerp(0.17, 0.27, dense);
                    float c = -dot(toEye, _PsSunDir.xyz); float3x3 toLocal = float3x3(right, up, toEye);
                    AddLight(mul(toLocal, _PsSunDir.xyz), PsSun(centre + up * (corner.y * size.y * 0.5)) * lerp(0.25 * Phase(v.axis.w, c), 0.85, dense * 0.8), side);
                    int n = min(_PsLightCount, PS_MAX_LIGHTS);
                    for (i = 0; i < n; i++)
                    {
                        float3 d = _PsLightPosRange[i].xyz - p; float dd = dot(d, d), range = _PsLightPosRange[i].w, w = saturate(1.0 - (dd * dd) / (range * range * range * range)); if (w <= 0.0) continue;
                        float3 l = d * rsqrt(max(dd, 1e-4)); float4 dir = _PsLightDirOuter[i]; float cone = saturate((dot(-l, dir.xyz) - dir.w) / max(_PsLightColorInner[i].w - dir.w, 1e-3)); if (dir.w < -1.5) cone = 1.0;
                        // Close to a lamp the light comes from a volume, not a point: floor the distance at the puff's own size.
                        AddLight(mul(toLocal, l), _PsLightColorInner[i].rgb * (w * w * cone * cone / max(dd, radius * radius * 0.5 + 0.05)) * lerp(0.25 * Phase(v.axis.w, -dot(toEye, l)), 0.8, dense * 0.8), side);
                    }
                    n = min(_PsFlashCount, PS_MAX_FLASHES);
                    for (i = 0; i < n; i++)
                    {
                        float3 d = _PsFlashPosRange[i].xyz - p; float dd = max(dot(d, d), 900.0), reach = _PsFlashPosRange[i].w, w = saturate(1.0 - dd / (reach * reach)); float3 l = normalize(d);
                        AddLight(mul(toLocal, l), _PsFlashColor[i].rgb * (w * w * 1e6 / dd) * lerp(0.25 * Phase(v.axis.w, -dot(toEye, l)), 0.8, dense * 0.8), side);
                    }
                    for (i = 0; i < 6; i++) side[i] *= albedo * through;
                }
                o.right = float4(side[0], air.r); o.left = float4(side[1], air.g); o.top = float4(side[2], air.b); o.bottom = side[3]; o.back = side[4]; o.front = side[5]; return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y); }

            /// One frame of the flame sheet. uv in the cell, y up.
            half4 Flame(float2 uv, float frame, float mip)
            {
                frame = fmod(frame, 64.0); float2 cell = float2(fmod(frame, 8.0), floor(frame / 8.0)); uv = clamp(uv, 0.012, 0.988);
                return SAMPLE_TEXTURE2D_LOD(_FlameTex, sampler_FlameTex, float2((cell.x + uv.x) / 8.0, 1.0 - (cell.y + 1.0 - uv.y) / 8.0), mip);
            }

            half4 Frag(PuffPixel i) : SV_Target
            {
                float2 uv = i.uv.xy; float fade = 1.0;
                if (i.screen.z > 0.0) { float scene = LinearEyeDepth(SampleSceneDepth(i.screen.xy / i.screen.w), _ZBufferParams); fade = saturate((scene - i.screen.w) * i.screen.z + 0.12) * step(i.screen.w * 0.999, scene + 0.6 / i.screen.z); }
                float3 haze = float3(i.right.w, i.left.w, i.top.w);
                if (i.cell.z > 1.5)
                {
                    // left.xyz: lean at the tip in widths, tear, seed. top.x frame number, top.y strength, top.z height over width.
                    float y = uv.y, tear = i.left.y, seed = i.left.z, t = i.top.x; float2 q = uv;
                    float2 n = float2(q.x * 2.2, q.y * 1.5 * i.top.z - t * 0.085) + seed * 17.3; float a = Noise(n * 1.3), b = Noise(n * 2.9 + 7.7);
                    // The quad is sheared straight; hot gas rises first and is laid over later, so the picture inside it is bent the other way low down.
                    q.x += i.left.x * 0.5 * (y - y * y) + (a - 0.5) * (0.10 + 0.26 * tear) * y; q.y = y + (b - 0.5) * 0.10 * y;
                    if (frac(seed * 5.31) > 0.5) q.x = 1.0 - q.x;
                    float f = floor(t), k = t - f; half4 c0 = Flame(q, f, i.uv.w), c1 = Flame(q, f + 1.0, i.uv.w), c = lerp(c0, c1, k);
                    // Holes eaten by the wind, larger toward the tip, and nothing at the rim of the cell.
                    float eaten = smoothstep(0.0, 0.35, c.a - (a * 0.65 + b * 0.35) * y * (0.25 + 0.75 * tear)); float rim = saturate((0.5 - abs(q.x - 0.5)) * 12.0) * saturate((1.0 - q.y) * 5.0) * saturate(q.y * 14.0 + 0.25);
                    float cover = c.a * eaten * rim * fade * i.top.y; float3 hot = c.rgb * c.rgb * i.right.rgb * (cover * 1.15);
                    return half4(hot + haze * cover * 0.35, cover * 0.55);
                }
                float2 at = float2((i.cell.x + uv.x) * 0.25, 1.0 - (i.cell.y + 1.0 - uv.y) * 0.25); half4 side, deep;
                if (i.cell.z > 0.5) { side = SAMPLE_TEXTURE2D_LOD(_DustSideTex, sampler_DustSideTex, at, i.uv.w); deep = SAMPLE_TEXTURE2D_LOD(_DustDeepTex, sampler_DustDeepTex, at, i.uv.w); }
                else { side = SAMPLE_TEXTURE2D_LOD(_SmokeSideTex, sampler_SmokeSideTex, at, i.uv.w); deep = SAMPLE_TEXTURE2D_LOD(_SmokeDeepTex, sampler_SmokeDeepTex, at, i.uv.w); }
                // The sheet holds a cover; what thins as a puff spreads is its optical depth, so thick middles last while edges go.
                float cover = 1.0 - exp(log(1.0 - side.a * 0.992) * i.uv.z * fade); clip(cover - 0.003);
                float3 color = side.r * i.right.rgb + side.g * i.left.rgb + side.b * i.top.rgb + deep.r * i.bottom + deep.g * i.back + deep.b * i.front;
                return half4((color + haze) * cover, cover);
            }
            ENDHLSL
        }
    }
}
