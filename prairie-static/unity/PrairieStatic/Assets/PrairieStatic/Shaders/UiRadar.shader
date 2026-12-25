// The radar picture: one sweep, still in its own rays and gates, looked up for every pixel of the page. Zooming in shows true gates with clean edges instead of a blurred
// picture, and panning costs one small draw instead of a new texture. Renders into a texture that the interface shows like any other picture. Straight alpha.
Shader "PrairieStatic/UiRadar"
{
    Properties
    {
        [NoScaleOffset] _RadarScan ("Sweep: r reflectivity, g velocity, b correlation, a width. 0 = no signal", 2D) = "black" {}
        [NoScaleOffset] _RadarRain ("Rain on the ground since the start, map oriented", 2D) = "black" {}
        [NoScaleOffset] _RadarInk ("Colours: one row per product, one column per value", 2D) = "white" {}
        _RadarView ("Metres east per pixel right, east per pixel up, map position of the middle from the antenna", Vector) = (100, 0, 0, 0)
        _RadarSize ("Target size in pixels, supersampling 0 or 1", Vector) = (1, 1, 1, 0)
        _RadarGrid ("Rays, gates, first gate m, gate spacing m", Vector) = (360, 600, 250, 250)
        _RadarPick ("Product 0..5, Nyquist m/s, storm motion east and north m/s", Vector) = (0, 28, 0, 0)
        _RadarBeam ("Cosine of the tilt, effective earth radius m, sine of the tilt, 0", Vector) = (1, 8494667, 0, 0)
        _RadarMap ("Rain map: west, south, 1 / width, 1 / height", Vector) = (0, 0, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off Blend Off
        Pass
        {
            Name "Radar"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"

            TEXTURE2D(_RadarScan); TEXTURE2D(_RadarRain); TEXTURE2D(_RadarInk); SAMPLER(sampler_LinearClamp);
            CBUFFER_START(UnityPerMaterial)
                float4 _RadarView, _RadarSize, _RadarGrid, _RadarPick, _RadarBeam, _RadarMap;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float2 pixel : TEXCOORD0; };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o; float2 uv = float2((id << 1) & 2, id & 2); o.positionCS = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                // The picture is stored bottom row first on every API, so that the canvas shows it upright.
                #if UNITY_UV_STARTS_AT_TOP
                    o.positionCS.y = -o.positionCS.y;
                #endif
                o.pixel = (uv - 0.5) * _RadarSize.xy; return o;
            }

            float4 Ink(float value, float product) { return LOAD_TEXTURE2D_LOD(_RadarInk, int2((int)clamp(value * 255.0 + 0.5, 0.0, 255.0), (int)(product + 0.5)), 0); }

            float4 Tap(float2 pixel)
            {
                // (east, north) from the antenna
                float2 p = float2(_RadarView.x * pixel.x + _RadarView.y * pixel.y, _RadarView.x * pixel.y - _RadarView.y * pixel.x) + _RadarView.zw; float product = _RadarPick.x;
                if (product > 4.5)
                {
                    float2 uv = (p - _RadarMap.xy) * _RadarMap.zw; float inside = step(0.0, uv.x) * step(0.0, uv.y) * step(uv.x, 1.0) * step(uv.y, 1.0);
                    return Ink(SAMPLE_TEXTURE2D_LOD(_RadarRain, sampler_LinearClamp, uv, 0.0).r * inside, 5.0);
                }
                float ground = length(p); float2 dir = p / max(ground, 1.0);
                // Ground range to slant range over a curved earth; within a gate everywhere the radar can see.
                float slant = ground / max(0.05, _RadarBeam.x - _RadarBeam.z * ground / _RadarBeam.y);
                float gate = floor((slant - _RadarGrid.z) / _RadarGrid.w + 0.5), turn = atan2(dir.x, dir.y) * 0.15915494; turn = turn < 0.0 ? turn + 1.0 : turn;
                float ray = floor(turn * _RadarGrid.x + 0.5); ray = ray >= _RadarGrid.x ? 0.0 : ray; if (gate < 0.0 || gate >= _RadarGrid.y) return 0.0;
                float4 s = LOAD_TEXTURE2D_LOD(_RadarScan, int2((int)gate, (int)ray), 0); float v = product < 0.5 ? s.r : product < 2.5 ? s.g : product < 3.5 ? s.b : s.a; if (v < 0.002) return 0.0;
                if (product > 1.5 && product < 2.5)
                {
                    // Storm relative: take the storm's own motion along the beam out again and fold what then runs over the edge.
                    float n = _RadarPick.y, speed = (v * 255.0 - 128.0) / 127.0 * n - dot(dir, _RadarPick.zw); speed -= 2.0 * n * floor((speed + n) / (2.0 * n)); v = (speed / n * 127.0 + 128.0) / 255.0;
                }
                return Ink(v, product);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 a = Tap(i.pixel + float2(-0.125, -0.375)), b = Tap(i.pixel + float2(0.375, -0.125)), c = Tap(i.pixel + float2(-0.375, 0.125)), d = Tap(i.pixel + float2(0.125, 0.375));
                float alpha = a.a + b.a + c.a + d.a; float3 rgb = a.rgb * a.a + b.rgb * b.a + c.rgb * c.a + d.rgb * d.a; return float4(rgb / max(alpha, 1e-4), alpha * 0.25);
            }
            ENDHLSL
        }
    }
}
