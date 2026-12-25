// The mass of a crop: a sheet that follows the ground at the height of the stand, or a little below the heads where single stalks are drawn
// (Crop.shader). Tiles of 16 x 16 cells from CropMeshes.Sheet, placed by CropField as a quadtree; the matrix of an instance is not a transform but
//   column 3: x, z corner of the tile in world metres;  m00: side of the tile, m;  m11: distance at which it has to look like the next coarser
//   level;  m22: distance at which it starts to.
Shader "PrairieStatic/CropFar"
{
    Properties { _Cells ("Cells per side", Float) = 16 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/PrairieWind.hlsl"
        #include "Include/LandCommon.hlsl"
        #include "Include/LandCrop.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float _Cells;
        CBUFFER_END
        float4 _PsCropView;   // x size of a pixel at 1 m
        float4 _PsCropSink;   // metres below the tops: at the eye, where whole stems end, where fins end; w distance where fins end
        float4 _PsCropNear;   // x no sheet nearer than this, y whole stems end, m

        struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

        /// Metres the sheet lies below the tops.
        float Sink(float far, float top) { return far < _PsCropNear.y ? lerp(max(top - 0.05, 0.02), _PsCropSink.y, smoothstep(_PsCropNear.x, _PsCropNear.y, far)) : lerp(_PsCropSink.y, _PsCropSink.z, smoothstep(_PsCropNear.y, _PsCropSink.w, far)); }

        struct Spot { float3 positionWS; float sink, top; PsCover cover; float4 damage; PsCropPose pose; };
        Spot FindSpot(Attributes v)
        {
            Spot o; float4x4 m = UNITY_MATRIX_M; float2 corner = float2(m._m03, m._m23), grid = v.positionOS.xz * _Cells; float cell = m._m00 / _Cells;
            // Every second vertex slides onto its neighbour as the distance to the next level comes near, so levels meet without cracks.
            float2 xz = corner + grid * cell; float far = distance(float3(xz.x, _WorldSpaceCameraPos.y, xz.y), _WorldSpaceCameraPos.xyz), merge = saturate((far - m._m22) / max(m._m11 - m._m22, 1e-3));
            xz -= frac(grid * 0.5) * 2.0 * cell * merge; o.cover = PsLandCover(xz); float dive = 0.0;
            // The two rows of vertices just outside a field both move onto its edge, one on top and one under the ground, which makes the wall upright.
            if (o.cover.field > -0.5 && cell < 2.1 && o.cover.edge < 0.6)
            {
                float4 r = LOAD_TEXTURE2D_LOD(_PsLandTableTex, int2(o.cover.field + 0.5, 0), 0) + float4(0.6, 0.6, -0.6, -0.6); float2 inward = step(xz, r.xy) - step(r.zw, xz);
                if (dot(inward, inward) > 0.5 && min(r.z - r.x, r.w - r.y) > 8.0)
                {
                    float2 g = grid + inward, one = corner + (g - frac(g * 0.5) * 2.0 * merge) * cell; g += inward; float2 two = corner + (g - frac(g * 0.5) * 2.0 * merge) * cell;
                    float2 p1 = max(r.xy - one, one - r.zw), p2 = max(r.xy - two, two - r.zw); if (max(p2.x, p2.y) <= 0.0) { dive = step(0.0, max(p1.x, p1.y)); xz = clamp(xz, r.xy, r.zw); o.cover = PsLandCover(xz); }
                }
            }
            o.damage = PsLay(xz); o.pose = PsCropMotion(o.cover, xz, o.damage); o.top = PsIsCrop(o.cover, PS_CROP_WHEAT) && dive < 0.5 ? PsCropHeight(o.cover, xz, o.damage) : 0.0; float lean = length(o.pose.lean); o.sink = min(Sink(distance(xz, _WorldSpaceCameraPos.xz), o.top), max(o.top, 0.0));
            float height = (o.top - o.sink) * (1.0 - 0.17 * lean * lean); o.positionWS = float3(xz.x, PsLandHeight(xz), xz.y);
            // Where nothing stands the sheet dives under the ground: what remains is the wall at the edge of the field.
            o.positionWS.y += o.top > 0.03 ? height : -0.35; o.positionWS.xz += o.pose.lean * (height * 0.45); return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 positionWS : TEXCOORD0;   // w share of the full height: 0 ground, 1 top
                float4 tops : TEXCOORD1;         // rgb colour of the heads, w how closely they stand
                float4 deep : TEXCOORD2;         // rgb colour below, w depth under the tops m
                float4 bend : TEXCOORD3;         // lean now, lean for good
                float4 mix : TEXCOORD4;          // pale, flat, sun, unused
                float3 land : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings Vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); Spot s = FindSpot(v); float2 xz = s.positionWS.xz; o.positionCS = TransformWorldToHClip(s.positionWS);
                float4 share = PsCropShares(s.damage); o.positionWS = float4(s.positionWS, s.top > 0.03 ? 1.0 : 0.0); o.tops = float4(PsCropColor(s.cover, xz, 0.96, s.damage), smoothstep(0.05, 0.6, s.cover.density)); o.deep = float4(PsCropColor(s.cover, xz, 0.45, s.damage) * float3(1.16, 1.0, 1.16), s.sink);   // stems with the dry leaves on them
                o.bend = float4(s.pose.lean, s.pose.lie); o.mix = float4(s.pose.pale, share.y, PsPlantSun(s.positionWS + float3(0.0, 0.08, 0.0)), 0.0); o.land = PsLandNormal(xz); return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); float3 look = _WorldSpaceCameraPos.xyz - i.positionWS.xyz; float far = length(look); look /= max(far, 1e-3); float2 xz = i.positionWS.xz - i.bend.xy * 0.3;
                PsCanopy c; c.tops = lerp(i.tops.rgb, i.tops.rgb * 1.22 + float3(0.05, 0.045, 0.03), i.mix.x); c.deep = i.deep.rgb; c.thick = i.tops.w; c.lean = i.bend.xy; c.lie = i.bend.zw; c.pale = i.mix.x; c.flat = i.mix.y; c.sun = i.mix.z;
                // On the wall at the edge of a field the eye looks in from the side: stems with dark gaps between them, heads only at the top.
                float3 face = normalize(cross(ddy(i.positionWS.xyz), ddx(i.positionWS.xyz)) + float3(0.0, 1e-5, 0.0)); face *= dot(face, look) < 0.0 ? -1.0 : 1.0; float wall = smoothstep(0.55, 0.85, 1.0 - abs(face.y)); float3 land = normalize(lerp(normalize(i.land), face, wall));
                float low = saturate(1.0 - i.positionWS.w) * wall, pixel = _PsCropView.x * far, flatPixel = pixel / max(abs(look.y), 0.12); c.tops = lerp(c.tops, c.deep, smoothstep(0.12, 0.35, low)); c.sink = i.deep.w + low * 0.25;
                // Grain: heads that stand up into the light and gaps between them, each scale fading out as it falls below a pixel.
                float g = (PsBumps(xz * 17.0) - 0.5) * saturate(0.16 / flatPixel - 0.6) + (PsBumps(xz * 5.3 + 11.0) - 0.5) * 0.8 * saturate(0.5 / flatPixel - 0.4) + (PsBumps(xz * 1.45 + 5.0) - 0.5) * 0.55 * saturate(1.8 / flatPixel - 0.4);
                float2 stems = float2(dot(i.positionWS.xz, float2(face.z, -face.x)), i.positionWS.y); float streak = (PsBumps(stems * float2(58.0, 5.0)) - 0.5) * 1.5 * saturate(0.03 / pixel - 0.3) + (PsBumps(stems * float2(9.0, 1.3) + 3.0) - 0.5) * 0.9 * saturate(0.2 / pixel - 0.3); g = lerp(g, streak, wall);
                c.sink = max(c.sink - g * 0.09, 0.0); float3 color = PsShadeCanopy(c, i.positionWS.xyz, look, land) * (1.0 + 0.55 * g);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            float4 Vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); Spot s = FindSpot(v); if (s.top > 0.03) s.positionWS.y += s.sink - 0.10; return PsShadowClip(s.positionWS); }
            float Frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            float4 Vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformWorldToHClip(FindSpot(v).positionWS); }
            float Frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
