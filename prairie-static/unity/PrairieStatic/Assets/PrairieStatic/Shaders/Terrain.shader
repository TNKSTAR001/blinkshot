// The land. Squares of cells from TerrainMesh, heights from the textures of GroundMaps. Within about 300 m (no keyword) the ground is made of the layer arrays: soil between drill
// rows, stubble, thatch, gravel, silt, mixed by height, wet by PsGround, torn up by PsDamage. PS_FAR_LAND is the same land from far away: colours without grain.
// Both turn into the crop itself where plants stop being drawn one by one: the surface rises to the top of the stand and is lit by PsShadeCanopy.
Shader "PrairieStatic/Terrain"
{
    Properties
    {
        [NoScaleOffset] _LayerAlbedo ("Layers: colour", 2DArray) = "" {}
        [NoScaleOffset] _LayerNormal ("Layers: normal", 2DArray) = "" {}
        [NoScaleOffset] _LayerMask ("Layers: metallic, occlusion, height, smoothness", 2DArray) = "" {}
        _Eye ("Camera x, height above the ground, camera z, reach of 1 m cells", Vector) = (0, 2, 0, 72)
        _Reach ("Plants become surface: crops from, to; grass from, to (m)", Vector) = (110, 160, 28, 60)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+40" }

        HLSLINCLUDE
        #define PS_LAND_GROUND 1
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/PrairieWind.hlsl"
        #include "Include/LandCommon.hlsl"
        #include "Include/LandCrop.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _Eye, _Reach;
        CBUFFER_END
        TEXTURE2D(_PsLandYardTex); SAMPLER(sampler_PsLandYardTex);   // PsLandKind for the whole district, 8 m texels

        struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float4 positionWS : TEXCOORD0;   // w metres lifted to the top of the crop
            float4 shape      : TEXCOORD1;   // xy slopes toward east and north, z share of the crop that is drawn as a surface, w cloud
            float4 mask       : TEXCOORD2;   // PsLandMask
            float4 wet        : TEXCOORD3;   // PsGround
            float4 damage     : TEXCOORD4;   // xy lodging as a vector, z scour, w burn
            float4 lean       : TEXCOORD5;   // PsCropPose: lean, lie
            float  pale       : TEXCOORD6;
        };

        /// Corner of a cell. Every second vertex slides onto its neighbour before the square is replaced by one with cells twice as wide.
        float2 Corner(float2 grid, out float cell, out float away)
        {
            float4x4 m = GetObjectToWorldMatrix(); cell = m._m00; float2 xz = float2(m._m03, m._m23) + grid * cell; float reach = _Eye.w * cell; away = length(float3(xz.x - _Eye.x, _Eye.y, xz.y - _Eye.z));
            float slide = cell > 30.0 ? 0.0 : saturate((away - reach * 0.70) / (reach * 0.29)); return xz - frac(grid * 0.5) * 2.0 * cell * slide;
        }

        /// Share of the plants of a kind that this shader draws at a distance: they reach less far when they are small.
        float AsSurface(PsCover c, float away) { bool crop = PsIsCrop(c, PS_CROP_WHEAT); float2 r = crop ? _Reach.xy : _Reach.zw; return smoothstep(r.x, r.y, away); }

        Varyings Vert(Attributes v)
        {
            UNITY_SETUP_INSTANCE_ID(v); Varyings o; float cell, away; float2 xz = Corner(v.positionOS.xz, cell, away); float4 h = PsLandSample(xz); float3 p = float3(xz.x, h.r - h.a, xz.y);
            o.mask = PsLandMask(xz); o.wet = PsGround(xz); float4 d = PsLay(xz); o.damage = float4(PsCompass(d.y) * d.x, d.z, d.w); o.lean = 0.0; o.pale = 0.0;
        #ifdef PS_FAR_LAND
            float4 kind = SAMPLE_TEXTURE2D_LOD(_PsLandYardTex, sampler_PsLandYardTex, xz * _PsLandHeightRect.xy + _PsLandHeightRect.zw, 0.0);
        #else
            float4 kind = PsLandKind(xz);
        #endif
            // The top of the stand. A cell never lifts what is not wholly inside the field, or it would hang over the road.
            PsCover c = PsLandCoverAt(xz, o.mask, kind, 0.0); float share = AsSurface(c, away), lift = 0.0;
            [branch] if (share > 0.0) { lift = PsCropHeight(c, xz, d) * share * saturate((c.edge + 0.5 - cell * 0.6) / cell); PsCropPose pose = PsCropMotion(c, xz, d); o.lean = float4(pose.lean, pose.lie); o.pale = pose.pale; }
            p.y += lift - PsLandDrop(xz); o.positionWS = float4(p, lift); o.shape = float4(h.gb, share, PsCloudShadow(p)); o.positionCS = TransformWorldToHClip(p); return o;
        }

        float4 Damage(float4 v) { float l = length(v.xy); return float4(l, l > 1e-3 ? frac(atan2(v.x, v.y) * 0.15915494 + 1.0) : 0.0, v.zw); }

        /// How closely a kind of plant covers the ground when it stands full.
        float Closed(PsCover c) { return PsIsCrop(c, PS_CROP_WHEAT) ? 1.0 : PsIsCrop(c, PS_CROP_STUBBLE) ? 0.0 : PsIsCrop(c, PS_CROP_MILO) ? 0.0 : PsIsCrop(c, PS_CROP_FALLOW) ? 0.0 : 0.92; }

        /// Layer that lies under a crop, and the one that breaks through it: x under, y through, z share of the second.
        float3 Layers(PsCover c, float4 kind, float room, float bare)
        {
            float under = PsIsCrop(c, PS_CROP_WHEAT) ? PS_LAYER_WHEATSOIL : PsIsCrop(c, PS_CROP_STUBBLE) ? PS_LAYER_STUBBLE : c.kind > 2.5 && c.kind < 4.5 ? PS_LAYER_DIRT : PS_LAYER_GRASS;
            float hard = saturate(kind.g + kind.b + kind.a); if (hard < 0.02) return float3(under, PS_LAYER_DIRT, max(bare, c.track * 0.85));
            return float3(under, min(kind.g, kind.a) > 0.6 ? PS_LAYER_COBBLE : kind.a > max(kind.g, kind.b) ? PS_LAYER_DECK : kind.g > kind.b ? PS_LAYER_SHOULDER : room < 0.0 ? PS_LAYER_RIVERMUD : PS_LAYER_DIRT, hard);
        }

        /// Colour of a place relative to its material: another soil every few hundred metres, pale knobs where the topsoil has gone, dark hollows; grass takes the colour of the plants above it.
        float3 Tint(PsCover c, float layer, float4 mask, float2 xz, float4 damage)
        {
            if (layer < 0.5) return clamp(PsCropColor(c, xz, 0.45, damage) / float3(0.160, 0.128, 0.058), 0.25, 2.2);
            float3 t = lerp(float3(1.12, 0.95, 0.84), float3(0.93, 1.0, 1.05), c.wide.r) * (1.0 + 0.30 * mask.b - 0.24 * mask.a + 0.30 * (c.fine.r - 0.5));
            return layer < 2.5 ? t * lerp(1.0, c.tint, 0.6) : t;
        }

        /// Combine and drill leave stripes as wide as the machine. -1 .. 1 brightness, and the row of straw behind the combine 0..1.
        float2 Passes(PsCover c, float3 pixel)
        {
            float w = dot(abs(float2(c.row.y, c.row.x)), pixel.xy), u = c.across / 9.144, lane = floor(u), blur = saturate(w / 9.0), side = frac(lane * 0.5) > 0.25 ? 1.0 : -1.0;
            return float2(side * (1.0 - blur), PsBand((frac(u) - 0.5) * 9.144, 0.9, max(w, 0.8)));
        }

        /// Terraces: low ridges along the contour that keep rain on a slope. Returns how much of one is here and which way its flank faces.
        float2 Terrace(PsCover c, float height, float2 slope, float seed)
        {
            float steep = length(slope); if (steep < 0.009 || c.kind < 0.5 || c.kind > 4.5 || seed < 0.35) return 0.0;
            float d = (frac(height / 0.8) - 0.5) * 0.8 / steep, on = saturate((steep - 0.009) * 160.0) * smoothstep(4.0, 12.0, c.edge); return float2(exp(-d * d * 0.12), -d * 0.5 * exp(-d * d * 0.12)) * on;
        }

        /// The crop as a surface.
        float3 Canopy(PsCover c, float3 p, float3 look, float3 land, float4 damage, float4 lean, float pale, float sun, float3 pixel, float lift)
        {
            float4 s = PsCropShares(damage); PsCanopy k; float grain = PsLandNoiseAt(p.xz, 2.9, pixel.z).a - 0.5, high = 0.93;
            k.tops = PsCropColor(c, p.xz, high, damage) * (1.0 + 0.34 * grain); k.deep = PsCropColor(c, p.xz, 0.35, damage);
            float seam = PsBand((frac(c.across / 9.144 + 0.5) - 0.5) * 9.144, 0.11, max(dot(abs(float2(c.row.y, c.row.x)), pixel.xy), 0.05)) * step(0.5, c.kind) * step(c.kind, 4.5);
            k.thick = saturate(c.density * (1.0 - 0.4 * seam)) * Closed(c); k.sink = 0.0; k.lean = lean.xy; k.lie = lean.zw; k.pale = pale; k.flat = s.y / max(s.x + s.y, 0.05); k.sun = sun; return PsShadeCanopy(k, p, look, land);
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
            #pragma multi_compile_local _ PS_FAR_LAND

            /// Water, hail, fire and dust on bare ground, in that order from below.
            void Weather(inout PsSurface s, PsCover c, float4 kind, float4 mask, float4 wet, float4 damage, float height, float3 pixel)
            {
                PsChar(s, damage.w, height);
                // Damp comes up from below long before a film shows. Water stands in ditches, hollows and wheel marks first.
                float film = max(wet.x, saturate(wet.y * 1.3 - 0.35) * 0.42), full = smoothstep(0.62, 0.98, wet.x), low = max(smoothstep(0.45, 0.95, kind.r), max(smoothstep(0.80, 1.0, mask.a + 0.25 * (c.fine.g - 0.5)), c.track * 0.8));
                float pool = max(saturate(wet.z * 14.0), low * full * 0.95); PsWet(s, film, pool, height, 1.0, _PsLocalWeather.x);
                [branch] if (wet.w > 0.01)
                {
                    float2 xz = s.positionWS.xz; float n = lerp(PsLandNoiseAt(xz, 1.35, pixel.z).a, PsLandNoiseAt(xz.yx + 3.1, 0.62, pixel.z).a, 0.5), on = smoothstep(0.92 - wet.w * 1.05, 1.08 - wet.w * 1.05, n - 0.1 * height);
                    s.albedo = lerp(s.albedo, 0.74, on); s.smoothness = lerp(s.smoothness, 0.55, on); s.occlusion = lerp(s.occlusion, 0.8 + 0.2 * n, on);
                }
            }

        #ifndef PS_FAR_LAND
            half4 Frag(Varyings i) : SV_Target
            {
                float3 p = i.positionWS.xyz; float2 xz = p.xz, dx = ddx(xz), dy = ddy(xz); float3 pixel = PsPixelOnLand(dx, dy), look = _WorldSpaceCameraPos.xyz - p; float away = length(look); look /= away;
                float4 damage = Damage(i.damage), kind = PsLandKind(xz), shares = PsCropShares(damage); PsCover c = PsLandCoverAt(xz, i.mask, kind, pixel);
                float seed = frac(c.field * 0.618 + 0.21); float2 slope = i.shape.xy, ridge = Terrace(c, p.y - i.positionWS.w, slope, seed); slope += normalize(slope + 1e-5) * ridge.y * 0.10; c.macro = saturate(c.macro - 0.30 * ridge.x);
                float3 land = normalize(float3(-slope.x, 1.0, -slope.y)); float surface = AsSurface(c, away), closed = surface * saturate(c.density * Closed(c) * (shares.x + shares.y) * 1.2); float3 rgb = 0.0;

                [branch] if (closed < 0.995)
                {
                    PsSurface s = PsNewSurface(p, land); float room = (i.mask.r - 0.5) * 32.0, torn = shares.w, thin = saturate(1.0 - c.density * 1.6) * saturate((c.fine.a + c.wide.a - 0.95) * 3.0);
                    float3 pick = Layers(c, kind, room, max(torn, thin * 0.7)); float2 row = c.row, side = float2(row.y, -row.x); bool rows = pick.x > 0.5 && pick.x < 2.5; if (!rows) { row = float2(0.0, 1.0); side = float2(1.0, 0.0); }
                    float over = 0.0; PsLayer a, b; a.albedo = 0.0; a.normal = float3(0.0, 0.0, 1.0); a.occlusion = 1.0; a.height = 0.5; a.smoothness = 0.2; b = a; float vary = c.fine.r;
                    // Stripes left by the combine; the straw row is thicker straw, not another colour.
                    float2 passes = Passes(c, pixel); if (!PsIsCrop(c, PS_CROP_STUBBLE)) passes = float2(passes.x * 0.35, 0.0);
                    [branch] if (pick.z < 0.995)
                    {
                        float r = PsLayerRepeat(pick.x); float2 uv = float2(dot(xz, side), dot(xz, row)) * r, ux = float2(dot(dx, side), dot(dx, row)) * r, uy = float2(dot(dy, side), dot(dy, row)) * r;
                        a = PsLandLayer(pick.x, uv, ux, uy, vary, rows ? 8.0 : 0.0); a.albedo *= Tint(c, pick.x, i.mask, xz, damage) * (1.0 + 0.07 * passes.x + 0.22 * passes.y); a.normal.xy = side * a.normal.x + row * a.normal.y; a.height = saturate(a.height + 0.25 * passes.y);
                    }
                    [branch] if (pick.z > 0.004)
                    {
                        float r = PsLayerRepeat(pick.y); b = PsLandLayer(pick.y, xz * r + 0.37, dx * r, dy * r, c.fine.g, 0.0); b.albedo *= Tint(c, pick.y, i.mask, xz, damage);
                        // Freshly scoured ground lies deeper: damp, red and combed along the wind that did it.
                        [branch] if (torn > 0.01) { float2 w = PsCompass(damage.y); float comb = PsLandNoiseAt(float2(dot(xz, w) * 0.16, dot(xz, float2(w.y, -w.x))), 5.0, pixel.z).b; b.albedo *= lerp(1.0, float3(0.72, 0.58, 0.50) * (0.7 + 0.6 * comb), torn); }
                        over = pick.z > 0.995 ? 1.0 : PsLayerOver(pick.z, a.height, b.height);
                    }
                    PsLayer m = PsLayerMix(a, b, over); s.albedo = m.albedo; s.smoothness = m.smoothness; s.cavity = m.occlusion; s.hidden = PsHiddenBumps(m.normal);
                    s.normalWS = normalize(land * max(m.normal.z, 0.2) + float3(m.normal.x, 0.0, m.normal.y));
                    // Milo comes up in rows; plants near the eye stand in the same ones.
                    if (PsIsCrop(c, PS_CROP_MILO)) { float leaf = PsBand((frac(c.across / 0.762 + 0.5) - 0.5) * 0.762, 0.13, max(dot(abs(side), pixel.xy), 0.02)) * c.density * smoothstep(18.0, 45.0, away) * smoothstep(0.25, 0.6, c.fine.a + pixel.z); s.albedo = lerp(s.albedo, PsCropColor(c, xz, 0.8, damage), leaf * 0.85); }
                    // What stands on it takes the light away.
                    float stand = c.density * (shares.x + shares.y) * (1.0 - surface) * (PsIsCrop(c, PS_CROP_WHEAT) ? 1.0 : PsIsCrop(c, PS_CROP_STUBBLE) ? 0.25 : Closed(c) * saturate(c.height * 1.6)); s.occlusion = lerp(1.0, 0.30, stand) * m.occlusion; s.sunVisibility = lerp(1.0, 0.14, stand);
                    Weather(s, c, kind, i.mask, i.wet, damage, m.height, pixel); rgb = PsShade(s, i.positionCS.xy);
                }
                [branch] if (closed > 0.005) rgb = lerp(rgb, Canopy(c, p, look, land, damage, i.lean, i.pale, PsPlantSun(p), pixel, i.positionWS.w), closed);
                return half4(rgb, 1.0);
            }
        #else
            half4 Frag(Varyings i) : SV_Target
            {
                float3 p = i.positionWS.xyz; float2 xz = p.xz; float3 pixel = PsPixelOnLand(ddx(xz), ddy(xz)), look = _WorldSpaceCameraPos.xyz - p; float away = length(look); look /= away;
                float4 damage = Damage(i.damage), shares = PsCropShares(damage), kind = SAMPLE_TEXTURE2D_LOD(_PsLandYardTex, sampler_PsLandYardTex, xz * _PsLandHeightRect.xy + _PsLandHeightRect.zw, 0.0); PsCover c = PsLandCoverAt(xz, i.mask, kind, pixel);
                float seed = frac(c.field * 0.618 + 0.21); float2 slope = i.shape.xy, ridge = Terrace(c, p.y - i.positionWS.w + PsLandDrop(xz), slope, seed); slope += normalize(slope + 1e-5) * ridge.y * 0.10; c.macro = saturate(c.macro - 0.30 * ridge.x);
                float3 land = normalize(float3(-slope.x, 1.0, -slope.y)); float closed = saturate(c.density * Closed(c) * (shares.x + shares.y) * 1.2); float3 rgb = 0.0;
                [branch] if (closed < 0.995)
                {
                    PsSurface s = PsNewSurface(p, land); s.cloud = i.shape.w; float3 pick = Layers(c, kind, (i.mask.r - 0.5) * 32.0, shares.w); float2 passes = Passes(c, pixel); if (!PsIsCrop(c, PS_CROP_STUBBLE)) passes = float2(passes.x * 0.35, 0.0);
                    float3 a = SAMPLE_TEXTURE2D_ARRAY_LOD(_LayerAlbedo, sampler_LayerAlbedo, float2(0.5, 0.5), pick.x, 12.0).rgb * Tint(c, pick.x, i.mask, xz, damage) * (1.0 + 0.07 * passes.x + 0.22 * passes.y), b = SAMPLE_TEXTURE2D_ARRAY_LOD(_LayerAlbedo, sampler_LayerAlbedo, float2(0.5, 0.5), pick.y, 12.0).rgb * Tint(c, pick.y, i.mask, xz, damage);
                    s.albedo = lerp(a, b, pick.z); if (PsIsCrop(c, PS_CROP_MILO)) s.albedo = lerp(s.albedo, PsCropColor(c, xz, 0.8, damage), 0.30 * c.density); s.albedo *= 1.0 + 0.22 * (PsLandNoiseAt(xz, 7.0, pixel.z).b - 0.5);
                    float film = max(i.wet.x, saturate(i.wet.y * 1.3 - 0.35) * 0.42), pool = max(saturate(i.wet.z * 10.0), smoothstep(0.80, 1.0, i.mask.a) * smoothstep(0.62, 0.98, i.wet.x));
                    s.albedo = lerp(PsSoak(s.albedo, film, 1.0), 0.74, i.wet.w * 0.9); s.smoothness = lerp(0.18, 0.62, film * film); s.hidden = 0.05; s.smoothness = lerp(s.smoothness, 0.95, pool); s.normalWS = normalize(lerp(land, float3(0.0, 1.0, 0.0), pool)); s.occlusion = 0.85; PsChar(s, damage.w, 0.5);
                    PsResponse r = PsRespond(s); float3 d = r.diffuse * PsIrradiance(land) * s.occlusion, m = PsMirrored(s, r); PsAddLight(s, r, _PsSunDir.xyz, _PsSunColor.rgb * s.cloud, 0.0, d, m); PsAddFlashes(s, r, d, m); rgb = d + m;
                }
                [branch] if (closed > 0.005)
                {
                    float4 lean = i.lean; float pale = i.pale; [branch] if (pixel.z < 5.0) { PsCropPose pose = PsCropMotion(c, xz, damage); lean = float4(pose.lean, pose.lie); pale = pose.pale; }
                    rgb = lerp(rgb, Canopy(c, p, look, land, damage, lean, pale, i.shape.w, pixel, i.positionWS.w), closed);
                }
                return half4(rgb, 1.0);
            }
        #endif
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
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PS_FAR_LAND
            float4 DepthFrag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
