// Wires, guys, fence strands, and poles too far away to be a mesh: everything that is a line from most places in the district.
//
// A thing thinner than a pixel cannot be rasterised as itself: it would break into dashes that crawl as the camera moves. So each line is a
// strip that always faces the eye and never gets narrower than one pixel at half strength (two at the foot, a tent filter, whose samples add up
// to the same darkness wherever the line falls between pixels), and its opacity carries the width it really has.
//
// Two ways in, by uv2.x:
//   -1        the vertex holds the line itself: position, normal = direction along it, uv2.y = radius; colour r = tint / 8, g visibility, b 1 = stands in for a
//             mesh, a strength. Fences.
//   -2        chain-link fabric: an ordinary quad with uv in metres; the diamonds are worked out per pixel and melt into an even veil with distance.
//   0 and up  number of a record in _WireTex, uv.y = place along it 0..1. Four texels per record, WIRE_COLUMNS records per row:
//               0  xyz one end, w radius there         1  xyz other end, w radius there
//               2  xyz how far the middle hangs from the chord (parabola), w 0 hidden, 1 shown, 2 follows row w of _WirePathTex
//               3  x tint, y visibility, z 1 = stands in for a mesh and only shows once that is thinner than a pixel or two, w path row
// Blending is premultiplied. Runs after the storm composite, so it adds its own air.
Shader "PrairieStatic/WireStrip"
{
    Properties
    {
        _WireTex ("Line records", 2D) = "black" {}
        _WirePathTex ("Nodes of broken wires", 2D) = "black" {}
        _WireColor ("Weathered aluminium", Color) = (0.42, 0.42, 0.41, 1)
        _WireTimber ("Weathered pole", Color) = (0.36, 0.31, 0.26, 1)
        _WireRust ("Rusty steel", Color) = (0.36, 0.25, 0.18, 1)
        [HDR] _WireArc ("Light of an arc", Color) = (22, 30, 42, 1)
        _WireVisibility ("Below 1 a thin line keeps more strength than it strictly has", Range(0.2, 1)) = 0.55
        _WireShine ("Strength of the glint", Float) = 1
        _WireFar ("Fence strands fade out from x to y metres, fence posts from z to w", Vector) = (130, 190, 420, 600)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-60" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieLighting.hlsl"

            #define WIRE_COLUMNS 256
            #define WIRE_NODES 32

            TEXTURE2D(_WireTex);     SAMPLER(sampler_WireTex);
            TEXTURE2D(_WirePathTex); SAMPLER(sampler_WirePathTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _WireTex_ST, _WirePathTex_ST;
            float4 _WireColor, _WireTimber, _WireRust, _WireArc, _WireFar;
            float _WireVisibility, _WireShine;
            CBUFFER_END

            struct WireVertex
            {
                float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; float4 color : COLOR;
            };
            struct WirePixel
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 line_ : TEXCOORD1;      // x metres to the side of the centre line, y radius, z visibility, w 1 = stands in for a mesh
                float4 axis : TEXCOORD2;       // xyz direction along the line, w sun past the storm
                float4 tint : TEXCOORD3;       // rgb colour, a strength
            };

            float4 Record(int id, int k) { return LOAD_TEXTURE2D_LOD(_WireTex, int2((id & (WIRE_COLUMNS - 1)) * 4 + k, id / WIRE_COLUMNS), 0); }
            float4 Node(int row, int i) { return LOAD_TEXTURE2D_LOD(_WirePathTex, int2(clamp(i, 0, WIRE_NODES - 1), row), 0); }
            // 0 aluminium, 1 timber, 2 rust, 3 black cable, 4 yellow guard, 5 grey paint, 6 straw, 7 white, 8 the arc itself; a tint above 1 is light given off.
            float3 Tint(float t)
            {
                if (t > 7.98) return _WireArc.rgb * (t - 7.0);
                if (t < 2.05) return t < 1.0 ? lerp(_WireColor.rgb, _WireTimber.rgb, t) : lerp(_WireTimber.rgb, _WireRust.rgb, saturate(t - 1.0));
                return t < 3.5 ? float3(0.03, 0.03, 0.032) : t < 4.5 ? float3(0.62, 0.38, 0.03) : t < 5.5 ? float3(0.38, 0.41, 0.41) : t < 6.5 ? float3(0.50, 0.40, 0.21) : float3(0.78, 0.78, 0.76);
            }

            WirePixel Vert(WireVertex v)
            {
                WirePixel o; float3 p, axis; float radius, visibility = 1.0, standin = 0.0, show = 1.0; float3 tint;
                if (v.uv2.x < 0.0)
                {
                    p = TransformObjectToWorld(v.positionOS.xyz); axis = TransformObjectToWorldDir(v.normalOS); radius = v.uv2.y; tint = Tint(v.color.r * 8.0); visibility = v.color.g; standin = v.color.b; show = v.color.a;
                    float2 far = standin > 0.5 ? _WireFar.zw : _WireFar.xy; show *= saturate((far.y - distance(p, _WorldSpaceCameraPos.xyz)) / max(far.y - far.x, 1.0));
                }
                else
                {
                    int id = int(v.uv2.x + 0.5); float t = v.uv.y; float4 a = Record(id, 0), b = Record(id, 1), s = Record(id, 2), k = Record(id, 3);
                    if (s.w > 1.5)
                    {
                        int row = int(k.w + 0.5), i = int(t * (WIRE_NODES - 1) + 0.5); float4 n = Node(row, i); float3 before = Node(row, i - 1).xyz, after = Node(row, i + 1).xyz;
                        p = n.xyz; axis = after - before; axis /= max(length(axis), 1e-4); show = n.w;
                    }
                    else { p = lerp(a.xyz, b.xyz, t) + s.xyz * (4.0 * t * (1.0 - t)); axis = normalize(b.xyz - a.xyz + s.xyz * (4.0 - 8.0 * t) + float3(0.0, 1e-5, 0.0)); show = saturate(s.w); }
                    radius = lerp(a.w, b.w, t); tint = Tint(k.x); visibility = k.y; standin = k.z;
                }
                if (v.uv2.x < -1.5)
                {
                    o.positionWS = p; o.positionCS = show > 0.0 ? TransformWorldToHClip(p) : float4(0.0, 0.0, 0.0, 0.0); o.line_ = float4(v.uv, visibility, 2.0); o.axis = float4(axis, PsCloudShadow(p)); o.tint = float4(tint, show); return o;
                }
                float3 toEye = _WorldSpaceCameraPos.xyz - p; float depth = max(TransformWorldToHClip(p).w, 0.02);
                // Metres per pixel here. The target may be drawn at a lower scale than the screen, so leave room for its larger pixels.
                float pixel = 2.0 * depth / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y), reach = max(radius, pixel * 0.9) + pixel * 0.9;
                float3 side = cross(axis, toEye); side /= max(length(side), 1e-5);
                p += side * (reach * v.uv.x); if (show <= 0.0) p = _WorldSpaceCameraPos.xyz - float3(0.0, 1e4, 0.0);
                o.positionWS = p; o.positionCS = show > 0.0 ? TransformWorldToHClip(p) : float4(0.0, 0.0, 0.0, 0.0);
                o.line_ = float4(reach * v.uv.x, radius, visibility, standin); o.axis = float4(axis, PsCloudShadow(p)); o.tint = float4(tint, show); return o;
            }

            /// Share of a pixel covered by lines of half width w that repeat every step: a box filter of width f over a row of bars, exact at any distance.
            float Bars(float x, float period, float w, float f)
            {
                float a = (x - f * 0.5) / period + 0.5, b = (x + f * 0.5) / period + 0.5, h = w / period; float2 whole = floor(float2(a, b)), part = float2(a, b) - whole;
                float2 sum = whole * 2.0 * h + clamp(part - 0.5 + h, 0.0, 2.0 * h); return saturate((sum.y - sum.x) / max(f / period, 1e-5));
            }

            float4 Frag(WirePixel i) : SV_Target
            {
                float2 slope = float2(ddx(i.line_.x), ddy(i.line_.x)), rise = float2(ddx(i.line_.y), ddy(i.line_.y)); float pixel = max(length(slope), 1e-6);   // metres per pixel across the line
                if (i.line_.w > 1.5)
                {
                    // Two sets of wires, 50 mm apart, crossing at 45 degrees.
                    float2 q = float2(i.line_.x + i.line_.y, i.line_.x - i.line_.y) * 0.70711; float fa = max(length(slope + rise) * 0.70711, 1e-5), fb = max(length(slope - rise) * 0.70711, 1e-5);
                    float cover = 1.0 - (1.0 - Bars(q.x, 0.05, 0.0019, fa)) * (1.0 - Bars(q.y, 0.05, 0.0019, fb)); float3 v = normalize(_WorldSpaceCameraPos.xyz - i.positionWS), n = normalize(i.axis.xyz); n = dot(n, v) < 0.0 ? -n : n;
                    float3 lit = i.tint.rgb * (PsIrradiance(n) + _PsSunColor.rgb * _PsSunDir.w * i.axis.w * (0.25 + 0.5 * abs(dot(n, _PsSunDir.xyz)))); float a = cover * i.tint.a; return float4(PsAirlight(lit, i.positionWS) * a, a);
                }
                float radius = i.line_.y / pixel, drawn = max(radius, 0.5), away = abs(i.line_.x) / pixel;
                float share = saturate(radius * 2.0), alpha = saturate(drawn + 0.5 - away) * i.tint.a * pow(share, i.line_.z * _WireVisibility);
                if (i.line_.w > 0.5) alpha *= saturate(2.6 - radius * 1.7);   // the mesh takes over from about three pixels
                // A round bar: the normal turns from one edge to the other. Too thin to see that, it gets the mean of all of them.
                float3 axis = normalize(i.axis.xyz), view = normalize(_WorldSpaceCameraPos.xyz - i.positionWS); float3 front = view - axis * dot(view, axis); front /= max(length(front), 1e-3); float3 side = cross(axis, front);   // the way line_.x grows
                float seen = saturate(radius * 0.7 - 0.5), x = clamp(i.line_.x / max(i.line_.y, 1e-5), -1.0, 1.0);
                float3 n = normalize(front * sqrt(max(1.0 - x * x, 0.02)) + side * x), l = _PsSunDir.xyz; float lf = dot(front, l), ls = dot(side, l), ll = sqrt(lf * lf + ls * ls), c = lf / max(ll, 1e-4);
                float3 sky = lerp(PsIrradiance(front) * 0.5 + (PsIrradiance(side) + PsIrradiance(-side)) * 0.25, PsIrradiance(n), seen);
                float sun = lerp(ll * saturate(0.25 + 0.3927 * c + 0.1427 * c * c), saturate(dot(n, l)), seen);
                float3 h = normalize(l + view); float along = dot(axis, h), glint = pow(saturate(1.0 - along * along), 90.0) * (0.35 + 0.65 * saturate(0.5 + 0.5 * c)) * _WireShine;
                float3 sunlight = _PsSunColor.rgb * _PsSunDir.w * i.axis.w; float3 color = i.tint.r > 1.0 ? i.tint.rgb : i.tint.rgb * (sky + sunlight * sun) + sunlight * glint * (0.10 + 0.5 * i.tint.r);
                return float4(PsAirlight(color, i.positionWS) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
