// Small bright things and what they leave behind: lamps, the air they light up, reflectors, the glare of an arc, the scorched patch under it.
// Drawn instanced with a matrix that is really twelve numbers (its bottom row is the usual 0 0 0 1):
//   first column   light, or for a scorch its darkness          second column  size m, second size, kind
//   third column   direction                                    fourth column  place
// Kinds: 0 lamp: size = radius of the lens, second = share of light that goes sideways and up (0 shaded, 1 bare bulb)
//        1 lit air under a lamp: size = length of the cone, second = tangent of its half angle; first column = light on a card 1 m away
//        2 reflector: shines back only what headlamps near the eye throw at it; first column = its colour
//        3 scorch on the ground: size = radius, direction = ground normal
// Blending is premultiplied: light has no alpha, soot has.
Shader "PrairieStatic/WireGlow"
{
    Properties
    {
        _GlowHalo ("Aureole of a lamp in clear air", Float) = 0.0012
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-40" "IgnoreProjector" = "True" }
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
            #pragma multi_compile_instancing
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _GlowHalo;
            CBUFFER_END

            struct GlowVertex { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct GlowPixel
            {
                float4 positionCS : SV_POSITION;
                float4 uvKind : TEXCOORD0;     // xy place on the sprite, z kind, w core radius over sprite radius
                float4 light : TEXCOORD1;      // rgb core or colour, a halo or darkness
                float3 positionWS : TEXCOORD2;
            };

            float Pixel(float3 p) { return 2.0 * max(TransformWorldToHClip(p).w, 0.02) / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y); }

            /// What a reflector sends back to the eye: light from a lamp comes home only within a degree or two of where it came from.
            float3 Returned(float3 p, float3 facing)
            {
                float3 toEye = _WorldSpaceCameraPos.xyz - p, e = normalize(toEye), sum = 0.0; float front = saturate(dot(e, facing) * 1.6);
                for (int i = 0; i < PS_MAX_LIGHTS; i++)
                {
                    if (i >= _PsLightCount) break; float3 d = _PsLightPosRange[i].xyz - p; float dd = dot(d, d); float3 l = d / sqrt(max(dd, 1e-4)); float inner = _PsLightColorInner[i].w, outer = _PsLightDirOuter[i].w;
                    float cone = outer <= -1.0 ? 1.0 : smoothstep(outer, inner, dot(-l, _PsLightDirOuter[i].xyz)), window = saturate(1.0 - pow(dd / max(_PsLightPosRange[i].w * _PsLightPosRange[i].w * 6.0, 1.0), 2.0));
                    float away = saturate(1.0 - dot(l, e)); sum += _PsLightColorInner[i].rgb * (cone * window / max(dd, 1.0) * exp(-away * 900.0));
                }
                return sum * front * 160.0;
            }

            GlowPixel Vert(GlowVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v); GlowPixel o; float4x4 m = UNITY_MATRIX_M; float3 light = float3(m._m00, m._m10, m._m20), size = float3(m._m01, m._m11, m._m21), dir = float3(m._m02, m._m12, m._m22), at = float3(m._m03, m._m13, m._m23); float kind = size.z; float2 q = v.positionOS.xy;
                float3 toEye = _WorldSpaceCameraPos.xyz - at; float dist = max(length(toEye), 0.05), pixel = Pixel(at); toEye /= dist; float3 right = normalize(cross(float3(0.0, 1.0, 0.0), toEye) + float3(1e-5, 0.0, 0.0)), up = cross(toEye, right); float3 p = at;
                o.uvKind = float4(q, kind, 0.0); o.light = float4(light, 0.0);
                if (kind < 0.5)
                {
                    float shown = max(size.x, pixel * 0.75), share = size.x / shown, seen = lerp(size.y, 1.0, smoothstep(-0.05, 0.45, dot(toEye, dir)));
                    // Haze and rain near the lamp scatter its light into a glow that has a size of its own.
                    float haze = _GlowHalo * (1.0 + 0.35 * _PsLocalWeather.x + 60.0 * _PsLocalWeather.z), reach = max(shown * 4.0, min(size.x * 26.0, pixel * 90.0)); float whole = reach + pixel;
                    p += toEye * min(size.x * 1.5 + 0.12, dist * 0.4) + (right * q.x + up * q.y) * whole; o.uvKind.w = shown / whole; o.light = float4(light * share * share * seen, haze * (0.35 + 0.65 * seen));
                }
                else if (kind < 1.5)
                {
                    // A flat card through the axis of the cone, turned to face the eye.
                    float3 side = cross(dir, toEye); side /= max(length(side), 0.05); float along = q.y * 0.5 + 0.5; p += dir * (along * size.x) + side * (q.x * (0.12 + size.y * along * size.x)); o.uvKind.y = along;
                    float ends = 1.0 - abs(dot(dir, toEye)); o.light = float4(light, saturate(ends * 3.0) * saturate(dist * 0.25 - 0.5)); o.uvKind.w = size.x;
                }
                else if (kind < 2.5)
                {
                    float shown = max(size.x, pixel * 0.7), share = size.x / shown; float whole = shown * 2.4 + pixel; p += toEye * 0.06 + (right * q.x + up * q.y) * whole; o.uvKind.w = shown / whole; o.light = float4(light * Returned(at, dir) * share * share, 0.0);
                }
                else { float3 a = normalize(cross(dir, float3(0.31, 0.0, 0.95))), b = cross(dir, a); p += (a * q.x + b * q.y) * size.x + dir * 0.02; o.light = float4(light, 1.0); }
                o.positionWS = p; o.positionCS = TransformWorldToHClip(p); return o;
            }

            float Hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            float Noise(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f); return lerp(lerp(Hash(i), Hash(i + float2(1.0, 0.0)), f.x), lerp(Hash(i + float2(0.0, 1.0)), Hash(i + float2(1.0, 1.0)), f.x), f.y); }

            float4 Frag(GlowPixel i) : SV_Target
            {
                float kind = i.uvKind.z, r = length(i.uvKind.xy), soft = max(fwidth(i.uvKind.x), 1e-4);
                if (kind < 0.5 || kind > 1.5 && kind < 2.5)
                {
                    float core = saturate((i.uvKind.w - r) / soft + 0.5), x = r / i.uvKind.w, edge = saturate(1.0 - r); float halo = i.light.a * edge * edge / (0.25 + x * x) * 14.0;
                    float3 c = i.light.rgb * (core + (kind < 0.5 ? halo : 0.0)); return float4(c * PsAir(i.positionWS).a, 0.0);
                }
                if (kind < 1.5)
                {
                    // Drops and dust under the lamp: light falls off with the square of the distance, the path through the cone is longest on its axis.
                    float d = i.uvKind.y * i.uvKind.w, across = i.uvKind.x, path = sqrt(saturate(1.0 - across * across)) * saturate((1.0 - abs(across)) * 3.0), fall = 1.0 / (d * d + 1.2) * saturate(1.0 - i.uvKind.y) * saturate(d * 1.5);
                    float drops = 0.0011 * _PsLocalWeather.x + 0.12 * _PsLocalWeather.z + 0.0012; return float4(i.light.rgb * (i.light.a * path * fall * drops * (1.0 + d * 0.55)) * PsAir(i.positionWS).a, 0.0);
                }
                float n = Noise(i.positionWS.xz * 3.1) * 0.6 + Noise(i.positionWS.xz * 9.7) * 0.4, a = saturate((1.0 - r * (0.72 + 0.55 * n)) * 2.6) * (0.72 + 0.28 * n) * i.light.r;
                float3 ash = lerp(float3(0.012, 0.011, 0.011), float3(0.07, 0.065, 0.06), saturate(r * 1.5 - 0.35) * n) * (PsIrradiance(float3(0.0, 1.0, 0.0)) + _PsSunColor.rgb * 0.05); return float4(PsAirlight(ash, i.positionWS) * a, a);
            }
            ENDHLSL
        }
    }
}
