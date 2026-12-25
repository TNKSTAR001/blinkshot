// What a pane remembers, drawn into a small texture that lies on it: r how recently the spot was cleared (1 just now, 0 long ago and fully beaded),
// g water standing in lines: tracks, the wave a blade pushes, the line it leaves, b the thin streaky film behind a blade, a how clean blades keep it.
// Everything fades by multiplication, so nothing has to be read back. GlassPane.cs draws the passes in this order each frame.
Shader "Hidden/PrairieStatic/GlassWaterField"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        float4 _GlassArea;                     // pane metres to texture: uv = p * xy + zw
        /// Clip position of a point on the pane inside the field texture.
        float4 GlassPlace(float2 p)
        {
            float2 uv = p * _GlassArea.xy + _GlassArea.zw;
#if UNITY_UV_STARTS_AT_TOP
            uv.y = 1.0 - uv.y;
#endif
            return float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
        }
        float2 Corner(uint id) { uint k = id % 6; return float2(k == 1 || k == 2 || k == 4 ? 1.0 : -1.0, k == 2 || k == 4 || k == 5 ? 1.0 : -1.0); }
        ENDHLSL

        Pass
        {
            Name "Fade"
            Blend Zero SrcColor, Zero SrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            float4 _GlassFade;                 // share of each channel that is left after this frame
            float4 Frag(PsFullScreen i) : SV_Target { return _GlassFade; }
            ENDHLSL
        }
        Pass
        {
            // A running drop wipes its own path and leaves a thread of water in the middle of it.
            Name "Track"
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #define TRACKS 160
            float4 _GlassTrack[TRACKS];        // xy from, zw to
            float4 _GlassTrackWide[TRACKS];    // x radius m, y height of the thread it leaves, z 1 while it runs
            struct Path { float4 positionCS : SV_POSITION; float4 local : TEXCOORD0; float2 water : TEXCOORD1; };
            Path Vert(uint id : SV_VertexID)
            {
                Path o; uint k = id / 6; float2 c = Corner(id), a = _GlassTrack[k].xy, b = _GlassTrack[k].zw, d = b - a; float r = _GlassTrackWide[k].x, l = length(d); d = l > 1e-5 ? d / l : float2(0.0, -1.0);
                float2 n = float2(-d.y, d.x), p = lerp(a, b, c.y * 0.5 + 0.5) + (d * c.y * 1.4 + n * c.x * 1.4) * r; o.positionCS = GlassPlace(p); if (_GlassTrackWide[k].z < 0.5) o.positionCS = float4(0.0, 0.0, -2.0, 1.0);
                o.local = float4(c.x * 1.4, c.y * (l * 0.5 / r + 1.4), l * 0.5 / r, 0.0); o.water = _GlassTrackWide[k].xy; return o;
            }
            float4 Frag(Path i) : SV_Target
            {
                float2 q = i.local.xy; q.y -= clamp(q.y, -i.local.z, i.local.z); float d = length(q), mask = saturate((1.15 - d) * 3.0), thread = saturate(1.0 - abs(i.local.x) * 2.3); return float4(1.0, i.water.y * thread * thread * (3.0 - 2.0 * thread), 0.0, mask);
            }
            ENDHLSL
        }
        Pass
        {
            // The sector a blade has swept since the last frame, and the wave of water it pushes ahead.
            Name "Wipe"
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            float4 _GlassWiper;                // xy pivot, zw inner and outer radius, metres on the pane
            float4 _GlassSweep;                // x middle of the sector, y half its width (radians, counter-clockwise), z +1 or -1 direction of travel, w wave it pushes 0..1
            float4 _GlassWear;                 // x seed of the streaks this blade leaves, y how wet it is 0..1, z height of the line left where it turned round, w its angle
            struct Swept { float4 positionCS : SV_POSITION; float2 p : TEXCOORD0; };
            Swept Vert(uint id : SV_VertexID)
            {
                Swept o; float2 c = Corner(id); o.p = c * (_GlassWiper.w + 0.03); o.positionCS = GlassPlace(_GlassWiper.xy + o.p); return o;
            }
            float Line(float x) { float2 h = frac(float2(floor(x), floor(x) + 1.0) * 0.1031 + _GlassWear.x); h = frac(h * (h + 33.33) * 7.1); float f = frac(x); return lerp(h.x, h.y, f * f * (3.0 - 2.0 * f)); }
            float4 Frag(Swept i) : SV_Target
            {
                float r = length(i.p), a = atan2(i.p.y, i.p.x), off = a - _GlassSweep.x; off -= 6.2831853 * round(off * 0.15915494);
                float ends = saturate((r - _GlassWiper.z) * 260.0 + 0.5) * saturate((_GlassWiper.w - r) * 260.0 + 0.5), edge = 0.0018 / max(r, 0.02), swept = saturate((_GlassSweep.y + edge - abs(off)) / edge);
                // Worn rubber: thin rings of water stay at the same radius stroke after stroke, a few wide ones among many fine.
                float fine = Line(r * 620.0), wide = Line(r * 95.0 + 7.0), rings = saturate(fine * 1.7 - 0.85) * 0.5 + saturate(wide * 2.6 - 1.75), film = _GlassWear.y * saturate(0.16 + rings);
                float ahead = (off * _GlassSweep.z - _GlassSweep.y) * r, wave = _GlassSweep.w * saturate(1.0 - abs(ahead - 0.0035) / 0.0045) * ends;
                float rim = _GlassSweep.w * 0.7 * saturate(1.0 - abs(r - _GlassWiper.w - 0.002) / 0.004) * swept;                      // what is squeezed out past the tip
                float turn = off + _GlassSweep.x - _GlassWear.w; turn -= 6.2831853 * round(turn * 0.15915494); float left = _GlassWear.z * saturate(1.0 - abs(turn * r) / 0.0045) * ends;
                float mask = max(swept * ends, max(wave, max(rim, left)) > 0.05 ? 1.0 : 0.0); return float4(1.0, max(max(wave, rim), left) * (0.7 + 0.6 * Line(r * 130.0)), film, mask);
            }
            ENDHLSL
        }
    }
}
