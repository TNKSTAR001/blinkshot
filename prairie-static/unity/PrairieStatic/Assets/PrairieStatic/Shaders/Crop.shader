// Standing wheat: whole stems with leaves, heads and awns, bent in the vertex shader. Tiles from CropMeshes (see PlantMesh there for what
// each vertex carries), placed by CropField. Drawn with Graphics.RenderMeshInstanced; the matrix of an instance is not a transform but
//   column 3: x, z corner of the patch in world metres;  m00: 1 rows run north, 0 rows run east;  m11: nearest and m22: farthest distance
//   at which this level is the one that shows.
Shader "PrairieStatic/Crop"
{
    Properties
    {
        _TileSize ("Side of the basic tile, m", Float) = 0.5715
        _FullHeight ("Height the tile was modelled at, m", Float) = 0.85
        _AwnWidth ("Half width of an awn in this mesh, m", Float) = 0.00026
        _Melt ("0 = every head is lit on its own, 1 = heads show the light of the whole stand", Range(0, 1)) = 0
    }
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
        float _TileSize, _FullHeight, _AwnWidth, _Melt;
        CBUFFER_END
        float4 _PsCropView;   // x size of a pixel at 1 m, y share of the stems kept far away, z and w distances over which they thin out

        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float4 normalWS   : TEXCOORD1;   // w sun that gets this deep into the stand
            float4 albedo     : TEXCOORD2;   // w sky that gets this deep
            float4 through    : TEXCOORD3;   // rgb light that comes through, w cloud
            float3 mass       : TEXCOORD4;   // finished light of the stand as a whole
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Stem { float3 root; float2 lie, lean, nod; float height, size, turn, alive; PsCover cover; float4 damage; PsCropPose pose; float4 dice; };

        Stem FindStem(Attributes v)
        {
            Stem s; float4x4 m = UNITY_MATRIX_M; float2 corner = float2(m._m03, m._m23), tile = floor(corner / _TileSize + 0.5) + v.uv1.yz;
            float2 local = v.uv0.xy; s.dice = PsHash4(tile * 7.0 + float2(v.uv1.x * 0.37, v.uv1.x * 1.73)); float4 t = PsHash4(tile + 0.5);
            local += (s.dice.xy - 0.5) * float2(0.030, 0.110); float2 xz = corner + (m._m00 > 0.5 ? local : local.yx); s.root = float3(xz.x, PsLandHeight(xz), xz.y);
            s.cover = PsLandCover(xz); s.damage = PsLay(xz); s.pose = PsCropMotion(s.cover, xz, s.damage); float4 share = PsCropShares(s.damage);
            float order = v.uv1.w, keep = saturate(s.cover.density) * (1.0 - share.w); if (abs(s.cover.kind - PS_CROP_WHEAT) > 0.5) keep = 0.0;
            float far = distance(s.root, _WorldSpaceCameraPos.xyz); keep *= lerp(1.0, _PsCropView.y, smoothstep(_PsCropView.z, _PsCropView.w, far));
            // Between two levels every stem changes over at its own distance, one by one.
            float mine = far * (0.93 + 0.14 * s.dice.w); s.alive = saturate((keep * 1.07 - order) * 16.0) * (mine >= m._m11 && mine < m._m22 ? 1.0 : 0.0);
            // Most stems reach the same level, some tillers stay behind; heavy heads nod toward the side they grew.
            float tall = 1.0 + 0.085 * (s.dice.z + s.dice.x - 1.0) - 0.17 * smoothstep(0.78, 1.0, s.dice.w); s.height = s.cover.height * (0.90 + 0.20 * s.cover.macro) * tall * lerp(1.0, 0.24 + 0.2 * s.dice.y, share.z); s.size = 0.92 + 0.16 * s.dice.y;
            s.turn = (t.y + s.dice.w) * 6.2831853; float2 any; sincos(s.dice.w * 6.2831853, any.x, any.y);
            s.nod = any * (0.10 + 0.42 * s.dice.y * s.dice.y); s.lie = s.pose.lie * (0.90 + 0.16 * s.dice.z) + any * lerp(0.055, 0.20, saturate(s.damage.x * 1.5)) * s.dice.x;
            float beat = _PsTime.x * 6.2831853 * (0.95 + 0.25 * s.dice.y), swing = s.pose.shake * (sin(beat + s.dice.x * 6.28 + dot(xz, float2(0.9, 1.3))) + 0.35 * sin(beat * 2.63 + s.dice.z * 6.28));
            float2 to = s.pose.lean / max(length(s.pose.lean), 1e-3); s.lean = s.pose.lean * (0.93 + 0.14 * s.dice.z) + to * swing + float2(-to.y, to.x) * (s.pose.shake * 0.6 * sin(beat * 0.87 + s.dice.w * 6.28)); return s;
        }

        /// Lean of the stem at a share of its length: the root gives way a little, the thin neck under the head most.
        float2 Lean(Stem s, float along) { return s.lie * (0.55 + 0.45 * saturate(along * 3.0)) + s.lean * (0.35 + 1.05 * along - 0.15 * along * along) + s.nod * smoothstep(0.62, 1.0, along); }

        bool IsAwn(Attributes v) { return v.color.g > 0.55 && v.color.g < 0.65; }

        struct Placed { float3 positionWS, normalWS; };
        Placed Place(Attributes v, Stem s, float3 eye)
        {
            Placed o; float along = v.uv0.z; float3 t = PsStemDir(Lean(s, along)), p = (PsStemDir(Lean(s, along * 0.2113)) + PsStemDir(Lean(s, along * 0.7887))) * (0.5 * along * s.height);
            float cs, sn; sincos(s.turn, sn, cs); float3 off = v.positionOS * s.size, n = v.normalOS; off.xz = float2(off.x * cs - off.z * sn, off.x * sn + off.z * cs); n.xz = float2(n.x * cs - n.z * sn, n.x * sn + n.z * cs);
            // Loose parts stream out downwind and shiver.
            float loose = v.color.b, breeze = length(s.pose.lean); float2 away = s.pose.lean * (loose * loose * 0.14) + float2(sin(_PsTime.x * 23.0 + s.dice.x * 40.0 + loose * 3.0), cos(_PsTime.x * 19.0 + s.dice.y * 40.0 + loose * 2.0)) * (0.010 * loose * saturate(breeze * 3.0));
            float3 w = float3(t.z, 0.0, -t.x), c1 = cross(w, off), c2 = cross(w, n); off += c1 + cross(w, c1) / (1.0 + t.y); n += c2 + cross(w, c2) / (1.0 + t.y); off.xz += away; off.y -= loose * loose * 0.05 * breeze;
            o.positionWS = s.root + (p + off) * s.alive; float3 look = eye - o.positionWS; float far = length(look); look /= max(far, 1e-3);
            if (dot(v.normalOS, v.normalOS) < 0.5)
            {
                // A ribbon that turns toward the eye round its own axis. Nothing gets thinner than about three quarters of a pixel; awns make up
                // for that by getting fewer: colour alpha says which go first.
                float3 axis = normalize(n), side = normalize(cross(axis, look) + 1e-5), front = cross(side, axis); float least = _PsCropView.x * far * 0.37, baked = abs(v.uv0.w), sided = sign(v.uv0.w), wide = max(baked, min(least, 0.012)) * s.alive;
                if (IsAwn(v) && v.color.a > _AwnWidth / least) { o.positionWS = s.root + p; wide = 0.0; }
                o.positionWS += side * (sided * wide); n = front * 0.75 + side * (sided * 0.66);
            }
            else if (dot(n, look) < 0.0 && v.color.g < 0.3) n = -n;
            o.normalWS = normalize(n); return o;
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
            Varyings Vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                Stem s = FindStem(v); Placed p = Place(v, s, _WorldSpaceCameraPos.xyz); o.positionWS = p.positionWS; o.positionCS = TransformWorldToHClip(p.positionWS);
                float h = v.color.r, part = v.color.g, m = s.cover.macro - 0.5; bool leaf = part > 0.1 && part < 0.3, husk = part > 0.3 && part < 0.5, awn = part > 0.5; float alpha = awn ? 1.0 : v.color.a;
                float3 c = PsCropColor(s.cover, s.root.xz, h, s.damage) * (0.82 + 0.36 * s.dice.z); c = lerp(c, c * float3(0.90, 1.04, 0.86), s.dice.x * 0.6);
                if (leaf) { float dry = smoothstep(0.62, 0.40, s.dice.y + m * 0.5); c = lerp(c * float3(0.80, 1.02, 0.80), h > 0.45 ? float3(0.36, 0.275, 0.125) : float3(0.23, 0.165, 0.080), dry * 0.85); }
                if (awn) c = c * 1.10 + float3(0.06, 0.045, 0.015);
                c = lerp(c, c * 1.22 + float3(0.05, 0.045, 0.03), s.pose.pale * smoothstep(0.75, 0.95, h));
                // Light inside the stand. The sky dims smoothly with depth. The low sun comes in almost level, so it reaches single heads that stick
                // out and leaves others in the shadow of a neighbour: which ones is a throw of the dice per stem, with a soft edge along it.
                float top = PsCropHeight(s.cover, s.root.xz, s.damage), depth = top - (p.positionWS.y - s.root.y), thick = smoothstep(0.1, 0.6, s.cover.density), sun = max(saturate(_PsSunDir.y), 0.045);
                float sky = lerp(1.0, 0.08 + 0.92 * exp(-max(depth, 0.0) * 4.0), thick), through = exp(-max(depth + 0.03, 0.0) * 1.15 / sun), dice = s.dice.w * 0.75 + 0.25 * PsBumps(float2(p.positionWS.y * 31.0, s.dice.y * 50.0));
                float fuzzy = saturate(_PsCropView.x * distance(p.positionWS, _WorldSpaceCameraPos.xyz) / 0.016 - 0.25), lit = lerp(1.0, lerp(smoothstep(dice - 0.16, dice + 0.16, through), through, 0.75 * fuzzy), thick);   // single heads melt together far away
                float glow = awn ? 1.45 : husk ? 0.20 : leaf ? 0.75 : 0.06;
                o.albedo = float4(c, sky); o.normalWS = float4(p.normalWS, lit); o.through = float4(c * glow, PsPlantSun(p.positionWS)); o.mass = 0.0;
                if (_Melt > 0.01)
                {
                    // A coarse mesh has a fraction of the heads and next to no awns. Lit one by one they would come out too dark, so they carry the
                    // light the full stand would send to the eye, brighter at the tip, each head a little different.
                    PsCanopy k = PsCanopyAt(s.cover, s.root.xz, s.damage, s.pose, 0.0, o.through.w); float3 look = normalize(_WorldSpaceCameraPos.xyz - p.positionWS);
                    o.mass = PsShadeCanopy(k, p.positionWS, look, PsLandNormal(s.root.xz)) * (lerp(0.42, 1.36, smoothstep(0.70, 0.98, h)) * (0.70 + 0.60 * s.dice.w));
                }
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                if (_Melt > 0.99) return half4(i.mass, 1.0);
                PsSurface s; s.positionWS = i.positionWS; s.viewWS = normalize(_WorldSpaceCameraPos.xyz - i.positionWS); s.normalWS = s.vertexNormalWS = normalize(i.normalWS.xyz); s.albedo = i.albedo.rgb; s.occlusion = i.albedo.a; s.sunVisibility = i.normalWS.w; s.transmission = i.through.rgb;
                s.cloud = i.through.a; s.smoothness = 0.35; s.metallic = 0.0; s.reflectance = 0.03; s.coat = 0.0; s.coatSmoothness = 0.0; s.emission = 0.0;
                return half4(lerp(PsShadePlant(s), i.mass, _Melt), 1.0);
            }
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
            float4 Vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformWorldToHClip(Place(v, FindStem(v), _WorldSpaceCameraPos.xyz).positionWS); }
            float Frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
