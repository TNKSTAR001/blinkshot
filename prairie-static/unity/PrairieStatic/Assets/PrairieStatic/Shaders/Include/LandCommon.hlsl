#ifndef LAND_COMMON_INCLUDED
#define LAND_COMMON_INCLUDED
// The shape of the land and what is planted where, baked once from ITerrain, FieldDef and RoadDef. Owner: Ground (Game/World/GroundMaps.cs).
// Include PsCore.hlsl first. Every lookup names its mip or loads a texel, so all of this is safe in vertex shaders, loops and branches.
//
//   float   PsLandHeight(xz)    height of the ground, m. 1 m lattice round the camera, 8 m beyond, the same texels the terrain mesh uses
//   float3  PsLandNormal(xz)    unit normal of the same surface
//   PsCover PsLandCover(xz)     the crop that belongs on a spot and how thick it stands there; density 0 on roads, yards and the river bed
//   float4  PsLandKind(xz)      what lies on the ground near the camera: r ditch, g gravel, b bare earth, a concrete; g and a together mean broken rock

TEXTURE2D(_PsLandNearTex);   SAMPLER(sampler_PsLandNearTex);    // r height m, g b slope toward east and north, a metres the terrain mesh lies lower because a road mesh covers it; 1 m texels, wraps, window follows the camera
TEXTURE2D(_PsLandHeightTex); SAMPLER(sampler_PsLandHeightTex);  // the same for the whole district, 8 m texels
TEXTURE2D(_PsLandKindTex);                                      // PsLandKind on the 1 m window
TEXTURE2D(_PsLandMaskTex);   SAMPLER(sampler_PsLandMaskTex);    // r room for a crop: distance to grassed draws, yards and banks (0.5 = edge, +-16 m); g ripeness 0..1 (see PsCover.macro); b bare knob 0..1; a wet hollow 0..1
TEXTURE2D(_PsLandFieldTex);                                     // up to four fields that touch a 16 m cell, index + 1
TEXTURE2D(_PsLandTableTex);                                     // one column per field, rows: rectangle; kind, height, sin and cos of the row heading; tint, seed; drill spacing, tramline spacing and offset, passes round the edge m
TEXTURE2D(_PsLandNoiseTex);  SAMPLER(sampler_PsLandNoiseTex);   // four tiling noises, evenly spread over 0..1, finer from r to a: 4, 8, 16, 32 bumps per tile and two octaves on top

float4 _PsLandNearRect;      // xy centre of the valid window, z its half size m, w 1 / tile size
float4 _PsLandHeightRect;    // world xz to uv: xy scale, zw offset. Texel centres lie on the lattice
float4 _PsLandMaskRect;
float4 _PsLandFieldRect;     // world xz to cell: xy scale, zw offset
float4 _PsLandFieldSize;     // xy cells, z number of fields

struct PsCover
{
    float  kind;      // CropType as a number: 0 pasture and verge, 1 winter wheat, 2 stubble, 3 milo seedlings, 4 fallow, 5 lawn
    float  density;   // 0..1 share of a full stand: thins at field edges, in tramlines, on turn rows, in drowned spots
    float  height;    // m, height of a full stand in this field
    float2 row;       // unit vector along the drill rows (east, north)
    float3 tint;      // colour of this field relative to the average one, near 1
    float  macro;     // 0..1 how dry and ripe this place is compared with its field: 0 lush hollow, 0.5 average, 1 dry knob
    float  across;    // metres across the rows, for drill rows and tramlines
    float  spacing;   // metres between drill rows
    float  edge;      // metres inside the edge of the field, negative outside
    float  track;     // 0..1 in the wheel mark of a tramline or a turn row
    float  field;     // index in DistrictDef.Fields, -1 when none is near
    float4 wide, fine; // PsLandNoise at 173 m and 23 m, for whoever wants to vary with the same patches
};

/// How much the 1 m window is worth here, 0..1.
float PsLandNearShare(float2 xz)
{
    float2 d = abs(xz - _PsLandNearRect.xy); return saturate((_PsLandNearRect.z - max(d.x, d.y)) / 24.0);
}

/// Height, slopes and what is taken off under roads, both lattices blended.
float4 PsLandSample(float2 xz)
{
    float k = PsLandNearShare(xz);
    float4 h = SAMPLE_TEXTURE2D_LOD(_PsLandHeightTex, sampler_PsLandHeightTex, xz * _PsLandHeightRect.xy + _PsLandHeightRect.zw, 0.0);
    float4 n = SAMPLE_TEXTURE2D_LOD(_PsLandNearTex, sampler_PsLandNearTex, xz * _PsLandNearRect.w + 0.5 * _PsLandNearRect.w, 0.0);
    return lerp(h, n, k);
}
float PsLandHeight(float2 xz) { return PsLandSample(xz).r; }
float3 PsLandNormal(float2 xz) { float4 h = PsLandSample(xz); return normalize(float3(-h.g, 1.0, -h.b)); }
float4 PsLandKind(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_PsLandKindTex, sampler_PsLandNearTex, xz * _PsLandNearRect.w + 0.5 * _PsLandNearRect.w, 0.0) * PsLandNearShare(xz); }
float4 PsLandMask(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_PsLandMaskTex, sampler_PsLandMaskTex, xz * _PsLandMaskRect.xy + _PsLandMaskRect.zw, 0.0); }

/// tile in metres, pixel = metres one pixel covers (0 for vertex shaders).
float4 PsLandNoiseAt(float2 xz, float tile, float pixel) { return SAMPLE_TEXTURE2D_LOD(_PsLandNoiseTex, sampler_PsLandNoiseTex, xz / tile, log2(max(pixel * 256.0 / tile, 1.0))); }
float4 PsLandNoise(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_PsLandNoiseTex, sampler_PsLandNoiseTex, uv, 0.0); }

/// Share of a pixel that a band covers: d from its middle, w half its width, pixel the size of the pixel. Lines drawn with it thin out with distance and never flicker.
float PsBand(float d, float w, float pixel) { float p = max(pixel, 1e-3), a = abs(d); return saturate((min(a + 0.5 * p, w) - max(a - 0.5 * p, -w)) / p); }

/// Distance from the middle of the nearest wheel mark of a pair, given metres across the rows. A sprayer keeps to the same tracks all season.
float PsWheelPair(float across, float spacing, float offset, float gauge)
{
    float a = abs(frac((across + offset) / spacing) - 0.5) * spacing; return abs(a - gauge * 0.5);
}

/// Size of a pixel on the ground from the derivatives of the position: x along east, y along north, z mean of its long and its short side.
float3 PsPixelOnLand(float2 dx, float2 dy) { return float3(abs(dx) + abs(dy), sqrt(abs(dx.x * dy.y - dx.y * dy.x))); }

/// The same as PsLandCover for a caller that has the maps already and knows its pixel (PsPixelOnLand, 0 in a vertex shader).
PsCover PsLandCoverAt(float2 xz, float4 mask, float4 kind, float3 pixel)
{
    PsCover c; c.kind = 0.0; c.density = 0.0; c.height = 0.45; c.row = float2(0.0, 1.0); c.tint = 1.0; c.macro = 0.5; c.across = xz.x; c.spacing = 0.19; c.edge = -1000.0; c.track = 0.0; c.field = -1.0;
    float4 wide = PsLandNoiseAt(xz, 173.0, pixel.z), fine = PsLandNoiseAt(xz, 23.0, pixel.z); c.wide = wide; c.fine = fine;
    c.macro = saturate(mask.g + (wide.b - 0.5) * 0.35 + (fine.g - 0.5) * 0.18);

    // The field here: the one of the cell's candidates we are deepest inside. Edges are exact because rectangles are compared, not texels.
    float2 cell = xz * _PsLandFieldRect.xy + _PsLandFieldRect.zw; float inside = step(0.0, min(cell.x, cell.y)) * step(cell.x, _PsLandFieldSize.x - 0.001) * step(cell.y, _PsLandFieldSize.y - 0.001);
    int4 pick = int4(LOAD_TEXTURE2D_LOD(_PsLandFieldTex, int2(clamp(cell, 0.0, _PsLandFieldSize.xy - 1.0)), 0) * 255.0 * inside + 0.5); int best = 0; float4 area = 0.0;
    for (int i = 0; i < 4; i++)
    {
        if (pick[i] == 0) break;
        float4 r = LOAD_TEXTURE2D_LOD(_PsLandTableTex, int2(pick[i] - 1, 0), 0); float2 e = min(xz - r.xy, r.zw - xz); float d = min(e.x, e.y);
        if (d > c.edge) { c.edge = d; best = pick[i]; area = r; }
    }
    float room = (mask.r - 0.5) * 32.0, ragged = (fine.b - 0.5) * 1.6 + (fine.r - 0.5) * 0.8, hard = saturate(kind.g + kind.b + kind.a), open = 1.0 - smoothstep(0.22, 0.62, hard + (fine.a - 0.5) * 0.45);
    // Verges: mown short beside the road, brome to the hip in the ditch, greener where the water runs.
    float verge = lerp(0.34, 0.78, saturate(kind.r * 1.6)), lush = saturate(c.macro - 0.3 * kind.r);
    if (best > 0)
    {
        float4 a = LOAD_TEXTURE2D_LOD(_PsLandTableTex, int2(best - 1, 1), 0), b = LOAD_TEXTURE2D_LOD(_PsLandTableTex, int2(best - 1, 2), 0), t = LOAD_TEXTURE2D_LOD(_PsLandTableTex, int2(best - 1, 3), 0);
        c.kind = a.x; c.height = a.y; c.row = a.zw; c.tint = b.rgb; c.field = best - 1; c.spacing = t.x;
        bool tilled = a.x > 0.5 && a.x < 4.5;
        // Farmers go round the edge first: the outer passes follow the boundary, the field itself is drilled one way.
        c.across = dot(xz, float2(c.row.y, -c.row.x));
        float body = tilled ? smoothstep(0.15, 0.9, c.edge + ragged * 0.35) * smoothstep(-0.4, 1.2, room + ragged) : smoothstep(-0.2, 1.4, c.edge + ragged * 0.6) * smoothstep(-0.5, 1.5, room + ragged);
        float lines = PsBand(PsWheelPair(c.across, t.y, t.z, 1.9), 0.22, max(dot(abs(float2(c.row.y, c.row.x)), pixel.xy), 0.12)), turn = PsBand(PsWheelPair(c.edge, 2000.0, 1000.0 - t.w, 1.9), 0.22, max(pixel.z, 0.12));
        c.track = tilled && t.y > 1.0 ? max(lines, turn) * step(0.0, c.edge) : 0.0;
        float drowned = smoothstep(0.72, 0.95, mask.a + (fine.b - 0.5) * 0.5), thin = 0.80 + 0.45 * (wide.g - 0.35) - 0.35 * mask.b;
        c.density = body * (1.0 - 0.92 * c.track) * (1.0 - (tilled ? 0.8 * drowned : 0.0)) * saturate(thin + 0.25);
        // In a grassed draw or on a verge inside the field the crop gives way to pasture grass.
        if (tilled && room < ragged * 0.3 - 0.4) { c.kind = 0.0; c.height = 0.55; c.tint = 1.0; c.density = saturate(0.75 + (fine.g - 0.5)) * smoothstep(-0.4, 0.6, -room) * step(0.0, c.edge); }
        if (c.edge < 0.0) { c.kind = 0.0; c.height = verge; c.macro = lush; c.tint = 1.0; c.density = saturate(0.85 + (fine.g - 0.5) * 0.6); }
    }
    else { c.height = verge; c.macro = lush; c.density = saturate(0.7 + (fine.g - 0.5)); }
    c.density *= open; return c;
}
PsCover PsLandCover(float2 xz) { return PsLandCoverAt(xz, PsLandMask(xz), PsLandKind(xz), 0.0); }

/// The earth curves away: metres everything on the ground drops at a distance, refraction included. Nothing within 2.5 km.
float PsLandDrop(float2 xz) { float d = max(distance(xz, _WorldSpaceCameraPos.xz) - 2500.0, 0.0); return d * d / 1.486e7; }

// ---------------------------------------------------------------- ground as a surface
// For the terrain, road and water-edge shaders: define PS_LAND_GROUND before the include, and bind the layer arrays (Game/World/GroundLayers.cs).
#ifdef PS_LAND_GROUND
TEXTURE2D_ARRAY(_LayerAlbedo); SAMPLER(sampler_LayerAlbedo);    // colour
TEXTURE2D_ARRAY(_LayerNormal); SAMPLER(sampler_LayerNormal);    // xyz * 2 - 1
TEXTURE2D_ARRAY(_LayerMask);   SAMPLER(sampler_LayerMask);      // metallic, occlusion, height, smoothness

// Order of GroundLayers.Names.
#define PS_LAYER_GRASS     0.0
#define PS_LAYER_WHEATSOIL 1.0
#define PS_LAYER_STUBBLE   2.0
#define PS_LAYER_DIRT      3.0
#define PS_LAYER_CLAYDRY   4.0
#define PS_LAYER_CLAYWET   5.0
#define PS_LAYER_RIVERMUD  6.0
#define PS_LAYER_COBBLE    7.0
#define PS_LAYER_SHOULDER  8.0
#define PS_LAYER_GRAVEL    9.0
#define PS_LAYER_WASHBOARD 10.0
#define PS_LAYER_ASPHALT   11.0
#define PS_LAYER_DECK      12.0
float PsLayerRepeat(float layer) { return layer < 0.5 ? 0.625 : layer < 2.5 ? 0.65617 : 0.5; }   // repeats per metre

struct PsLayer { float3 albedo; float3 normal; float occlusion, height, smoothness; };   // normal: x along u, y along v, z out of the ground

/// One material layer without visible repeats: the tile is laid with another offset on every patch of a slow noise, and two patches melt where they meet.
/// uv in repeats, dx dy its derivatives, vary 0..1 the slow noise, rows = drill rows per tile along u that must stay in step (0 = free).
PsLayer PsLandLayer(float layer, float2 uv, float2 dx, float2 dy, float vary, float rows)
{
    float k = vary * 7.0, i = floor(k), f = k - i; float2 oa = frac(sin(float2(3.0, 7.0) * (i + 1.0)) * 43.5453), ob = frac(sin(float2(3.0, 7.0) * (i + 2.0)) * 43.5453);
    if (rows > 0.0) { oa.x = floor(oa.x * rows) / rows; ob.x = floor(ob.x * rows) / rows; }
    float3 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerAlbedo, sampler_LayerAlbedo, uv + oa, layer, dx, dy).rgb, b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerAlbedo, sampler_LayerAlbedo, uv + ob, layer, dx, dy).rgb;
    float w = smoothstep(0.25, 0.75, f - 0.35 * dot(a - b, 1.0)); float2 at = uv + (w > 0.5 ? ob : oa);
    float3 n = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerNormal, sampler_LayerNormal, at, layer, dx, dy).xyz * 2.0 - 1.0; float4 m = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerMask, sampler_LayerMask, at, layer, dx, dy);
    PsLayer l; l.albedo = lerp(a, b, w); l.normal = n; l.occlusion = m.g; l.height = m.b; l.smoothness = m.a; return l;
}
/// Share of b where two layers meet: whichever stands higher shows first, so gravel lies in the grass instead of fading into it.
float PsLayerOver(float share, float heightA, float heightB) { return saturate((share * 2.0 - 1.0 + (heightB - heightA) * 0.9) * 2.4 + 0.5) * step(0.004, share) ; }
PsLayer PsLayerMix(PsLayer a, PsLayer b, float w)
{
    a.albedo = lerp(a.albedo, b.albedo, w); a.normal = lerp(a.normal, b.normal, w); a.occlusion = lerp(a.occlusion, b.occlusion, w); a.height = lerp(a.height, b.height, w); a.smoothness = lerp(a.smoothness, b.smoothness, w); return a;
}
#endif
#endif
