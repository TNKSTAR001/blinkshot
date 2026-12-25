#ifndef LAND_CROP_INCLUDED
#define LAND_CROP_INCLUDED
// What grows on a spot: its colour from soil to tip, how tall it stands, how the wind and the damage map bend it. Near stalks, mid fins, the
// far canopy and the ground shader all take it from here, so nobody can see where one becomes the next. Owner: Vegetation (Game/World).
// Include PsCore, PrairieWind and LandCommon first (PsCover is described there).
//
//   float4 d   = PsLay(xz);                          // damage as PsDamage gives it, but blended across cells without breaking at north
//   float3 rgb = PsCropColor(cover, xz, h, d);       // h 0 soil .. 1 tip of the heads
//   float  top = PsCropHeight(cover, xz, d);         // m above the ground
//   PsCropPose p = PsCropMotion(cover, xz, d);       // lean of the stand now

#define PS_CROP_PASTURE 0
#define PS_CROP_WHEAT   1
#define PS_CROP_STUBBLE 2
#define PS_CROP_MILO    3
#define PS_CROP_FALLOW  4
#define PS_CROP_LAWN    5

bool PsIsCrop(PsCover cover, float kind) { return abs(cover.kind - kind) < 0.5; }

/// Repeatable random numbers from a place or an index.
float PsHash1(float2 p) { float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float2 PsHash2(float2 p) { float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
float4 PsHash4(float2 p) { float4 q = frac(p.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099)); q += dot(q, q.wzxy + 33.33); return frac((q.xxyz + q.yzzw) * q.zywx); }

/// Smooth 0..1 noise, one bump per unit.
float PsBumps(float2 p)
{
    float2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(PsHash1(i), PsHash1(i + float2(1.0, 0.0)), f.x), lerp(PsHash1(i + float2(0.0, 1.0)), PsHash1(i + float2(1.0, 1.0)), f.x), f.y);
}

// ---------------------------------------------------------------- damage

/// PsDamage with the direction blended as a vector between the four cells round the spot, and the cells themselves hidden by a slight warp.
float4 PsLay(float2 xz)
{
    float2 warp = (float2(PsBumps(xz * 0.61), PsBumps(xz * 0.61 + 37.0)) - 0.5) * 1.5, uv = (xz + warp) * _PsDamageRect.xy + _PsDamageRect.zw, whole = uv * _PsDamageWindow.w, d = abs(xz - _PsDamageWindow.xy);
    if (min(whole.x, whole.y) < 0.0 || max(whole.x, whole.y) > 1.0) return 0.0;
    bool fine = max(d.x, d.y) < _PsDamageWindow.z - 6.0; int slice = fine ? 0 : 1; float2 t = (fine ? uv : whole) * 512.0 - 0.5, i = floor(t), f = t - i; int2 p = int2(i) & 511, q = (p + 1) & 511;
    float4 a = LOAD_TEXTURE2D_ARRAY_LOD(_PsDamageTex, p, slice, 0), b = LOAD_TEXTURE2D_ARRAY_LOD(_PsDamageTex, int2(q.x, p.y), slice, 0), c = LOAD_TEXTURE2D_ARRAY_LOD(_PsDamageTex, int2(p.x, q.y), slice, 0), e = LOAD_TEXTURE2D_ARRAY_LOD(_PsDamageTex, q, slice, 0);
    float4 w = float4((1.0 - f.x) * (1.0 - f.y), f.x * (1.0 - f.y), (1.0 - f.x) * f.y, f.x * f.y); float3 rest = a.xzw * w.x + b.xzw * w.y + c.xzw * w.z + e.xzw * w.w;
    if (rest.x < 0.004) return float4(rest.x, 0.0, rest.y, rest.z);
    float2 v = PsCompass(a.y) * (a.x * w.x) + PsCompass(b.y) * (b.x * w.y) + PsCompass(c.y) * (c.x * w.z) + PsCompass(e.y) * (e.x * w.w);
    return float4(rest.x, frac(atan2(v.x, v.y) * 0.15915494 + 1.0), rest.y, rest.z);
}

/// x standing, y lying flat, z stripped to stubble, w gone down to the soil. They add up to 1. Soil goes last: scour first takes heads and
/// leaves, then the stubble, then the ground itself.
float4 PsCropShares(float4 damage)
{
    float strip = smoothstep(0.06, 0.42, damage.z), bare = smoothstep(0.42, 0.85, damage.z), burnt = smoothstep(0.35, 0.9, damage.w);
    float left = 1.0 - max(strip, burnt * 0.82), flat = smoothstep(0.12, 0.95, damage.x) * left;
    return float4(left - flat, flat, (1.0 - left) * (1.0 - bare), (1.0 - left) * bare);
}

/// Height in metres of the top of the stand, after thinning, lodging, stripping and fire. Wind is not in it.
float PsCropHeight(PsCover cover, float2 xz, float4 damage)
{
    float grow = 0.90 + 0.20 * cover.macro, full = cover.height * grow * smoothstep(0.02, 0.45, cover.density);
    float4 s = PsCropShares(damage); float lying = min(full * 0.30, 0.22), stub = min(full * 0.35, 0.16);
    return full * s.x * (1.0 - 0.25 * saturate(damage.x)) + lying * s.y + stub * s.z;
}

// ---------------------------------------------------------------- motion

struct PsCropPose
{
    float2 lie;    // east, north: lean left by damage, radians from the vertical
    float2 lean;   // east, north: lean the wind gives now, radians, on top of it
    float  pale;   // 0..1 heads turned over: the stand looks lighter
    float  shake;  // radians: how much single stems swing about that lean
};

/// Steady lean of ripe wheat in a wind of v m/s at 2 m: 4 degrees at 5, 16 at 10, 38 at 20, 60 at 45. Drag grows with the square of the speed, a bent stem hides from it.
float PsCropLean(float speed) { float p = speed * speed / 361.0; return 1.25 * p / (1.0 + p); }

/// Ripe wheat is a weak spring with a heavy tip: it follows a gust about a tenth of a second late and swings past it. Gusts travel with the
/// wind, so "a moment ago" is a little way downwind. Shorter and greener plants are stiffer.
PsCropPose PsCropMotion(PsCover cover, float2 xz, float4 damage)
{
    PsCropPose p; float stiff = PsIsCrop(cover, PS_CROP_WHEAT) ? 1.0 : PsIsCrop(cover, PS_CROP_PASTURE) ? 0.85 : 0.35;
    float2 drift = PsWindMap(xz).xy; float4 now = PsWind(xz + drift * 0.10), past = PsWind(xz + drift * 0.42);
    float2 wind = now.xy * 1.35 - past.xy * 0.35; float speed = length(wind), lean = PsCropLean(speed) * stiff;
    float4 s = PsCropShares(damage); float up = s.x + 0.12 * s.y; float2 to = PsCompass(damage.y);
    p.lie = to * (1.42 * smoothstep(0.02, 0.85, damage.x)); p.lean = wind / max(speed, 0.1) * (lean * up);
    p.shake = up * stiff * (0.018 + 0.030 * saturate(now.w * 0.25) + 0.10 * lean); p.pale = saturate((lean - 0.16) * 1.9) * s.x; return p;
}

/// Unit vector along a stem that leans by the vector a (radians, east and north).
float3 PsStemDir(float2 a) { float l = length(a), s, c; sincos(min(l, 1.62), s, c); float2 h = a * (s / max(l, 1e-4)); return float3(h.x, c, h.y); }

// ---------------------------------------------------------------- colour

/// Average colour at a height in the stand, linear, as the leaf, straw or head itself would measure: shade between the plants is not in it.
float3 PsCropColor(PsCover cover, float2 xz, float height01, float4 damage)
{
    float h = saturate(height01), m = cover.macro; float3 c;
    if (PsIsCrop(cover, PS_CROP_WHEAT))
    {
        // Ripens from the head down: straw-gold heads over a neck still green, dead leaves at the foot. Low wet ground stays greener.
        float green = saturate(0.62 - 0.75 * (m - 0.5));
        float3 foot = float3(0.150, 0.118, 0.052), stem = lerp(float3(0.330, 0.268, 0.105), float3(0.205, 0.232, 0.070), green), head = lerp(float3(0.520, 0.375, 0.158), float3(0.400, 0.338, 0.128), green * 0.6);
        c = lerp(foot, stem, smoothstep(0.02, 0.45, h)); c = lerp(c, head, smoothstep(0.72, 0.92, h));
    }
    else if (PsIsCrop(cover, PS_CROP_STUBBLE)) c = lerp(float3(0.200, 0.155, 0.090), float3(0.400, 0.315, 0.180), smoothstep(0.0, 0.6, h));
    else if (PsIsCrop(cover, PS_CROP_MILO)) c = lerp(float3(0.075, 0.110, 0.028), float3(0.115, 0.190, 0.042), h);
    else if (PsIsCrop(cover, PS_CROP_LAWN)) c = lerp(float3(0.070, 0.085, 0.026), float3(0.120, 0.165, 0.048), h);
    else
    {
        // Pasture and verge: this year's green coming through last year's cured bluestem.
        float cured = saturate(0.55 + 0.9 * (m - 0.5));
        c = lerp(lerp(float3(0.085, 0.080, 0.032), float3(0.128, 0.150, 0.046), h), lerp(float3(0.165, 0.118, 0.060), float3(0.345, 0.250, 0.130), h), cured);
    }
    c *= cover.tint;
    // Flat stems show their pale sides; what is left after stripping is torn straw full of dust; fire leaves charcoal with a little grey ash.
    float4 s = PsCropShares(damage); float straw = PsIsCrop(cover, PS_CROP_WHEAT) ? 1.0 : 0.35;
    c = lerp(c, lerp(float3(0.265, 0.205, 0.100), float3(0.455, 0.365, 0.190), h) * cover.tint, s.y * 0.75 * straw);
    c = lerp(c, float3(0.255, 0.190, 0.115), saturate(s.z + s.w) * 0.8);
    float burn = smoothstep(0.08, 0.55, damage.w); float3 char_ = lerp(float3(0.016, 0.014, 0.013), float3(0.075, 0.070, 0.066), 0.35 * PsBumps(xz * 0.9) * h);
    return lerp(c, char_, burn);
}
// ---------------------------------------------------------------- light
// Needs PrairieLighting.hlsl; a shader that only wants colours and heights may leave it out.
#ifdef PRAIRIE_LIGHTING_INCLUDED

/// Sun on a plant at positionWS after cloud and shadow map, for vertex shaders: stems and leaves are small, one answer per vertex is enough.
float PsPlantSun(float3 positionWS) { return PsCloudShadow(positionWS) * (_PsSunColor.w < 0.5 ? 1.0 : MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS))); }

/// Light leaving a leaf, stem or head. s.cloud holds PsPlantSun, s.occlusion the sky that gets this deep into the plants, s.sunVisibility the sun.
float3 PsShadePlant(PsSurface s)
{
    float3 sun = _PsSunColor.rgb * s.cloud, l = _PsSunDir.xyz; float nol = saturate(dot(s.normalWS, l));
    // The last term is sunlight that the tops scatter down between the stems.
    float3 c = s.albedo * (PsIrradiance(s.normalWS) * s.occlusion + sun * (nol * s.sunVisibility + 0.10 * s.occlusion * s.occlusion)) + PsThrough(s, l, sun * s.sunVisibility) + s.transmission * PsIrradiance(-s.normalWS) * (0.35 * s.occlusion);
    int n = min(_PsFlashCount, PS_MAX_FLASHES);
    for (int i = 0; i < n; i++) { float3 d = _PsFlashPosRange[i].xyz - s.positionWS; float dd = max(dot(d, d), 900.0); c += s.albedo * _PsFlashColor[i].rgb * (s.occlusion * saturate(0.5 + 0.5 * dot(s.normalWS, normalize(d))) * 1e6 / dd); }
    if (_PsLightCount > 0) c += PsLocalLights(s);
    return c;
}

/// What a stand of plants shows from far enough away that single heads melt together.
struct PsCanopy
{
    float3 tops, deep;     // colour of the heads and of what lies below them
    float  thick;          // 0..1 how closely they stand
    float  sink;           // m below the tops at which this surface lies (fine heads are drawn above it), 0 far away
    float2 lean, lie;      // from PsCropPose
    float  pale, flat;     // pale from PsCropPose, flat = share lying on the ground
    float  sun;            // PsPlantSun
};

/// The stand at a spot, for PsShadeCanopy.
PsCanopy PsCanopyAt(PsCover cover, float2 xz, float4 damage, PsCropPose pose, float sink, float sun)
{
    PsCanopy c; float4 share = PsCropShares(damage); c.tops = PsCropColor(cover, xz, 0.96, damage); c.tops = lerp(c.tops, c.tops * 1.22 + float3(0.05, 0.045, 0.03), pose.pale);
    c.deep = PsCropColor(cover, xz, 0.45, damage) * float3(1.16, 1.0, 1.16);   // stems with the dry leaves on them
    c.thick = smoothstep(0.05, 0.6, cover.density); c.sink = sink; c.lean = pose.lean; c.lie = pose.lie; c.pale = pose.pale; c.flat = share.y; c.sun = sun; return c;
}

/// Light leaving a canopy, without grain. The eye looks between the heads as deep as its angle allows; sky and sun come in by the same rule, so
/// a field is all glowing heads at eye height and shows its shade from the air. The numbers are fitted to full stands of single stems drawn by
/// Crop.shader, for eyes from 1.7 to 14 m up and all round the compass (3 per cent off on average).
float3 PsShadeCanopy(PsCanopy c, float3 positionWS, float3 viewWS, float3 land)
{
    float3 l = _PsSunDir.xyz; float2 vh = viewWS.xz / max(length(viewWS.xz), 1e-3), lh = l.xz / max(length(l.xz), 1e-3); float down = max(dot(viewWS, land), 0.015), up = max(dot(l, land), 0.045);
    float deep = min(lerp(1.2, 0.49, c.thick) * down / max(1.0 - down, 0.05), 0.6) + c.sink; float3 albedo = lerp(c.tops, c.deep, exp(-0.107 / max(deep, 0.01)));
    float sky = 0.30 + 0.70 / (1.0 + 1.16 * deep), lit = 1.0 / (1.0 + 0.09 * deep / up), through = 1.0 / (1.0 + 2.7 * deep / up);
    // Stems and heads are upright cylinders: how much of their bright side one sees depends on the angle between eye and sun, seen from above.
    float cosine = clamp(dot(vh, lh), -1.0, 1.0), angle = acos(cosine), facing = ((3.14159 - angle) * cosine + sin(angle)) * 0.275;
    // Leaning stems catch less when they lean along the light and show their pale flanks to whoever they lean away from.
    float2 all = c.lean + c.lie; float3 stem = PsStemDir(all); float across = length(cross(stem, l)); facing *= across * (1.0 + 0.35 * dot(stem.xz, -vh));
    float3 sun = _PsSunColor.rgb * c.sun; float into = saturate(-dot(viewWS, l)); into *= into; float3 glow = albedo * (2.21 * (0.104 + 0.896 * saturate(-cosine)) * (1.0 + 1.1 * into * into * into));
    // A mat of straw on the ground shines across its fibres and not along them: this is what makes swirls readable.
    float3 h = normalize(l + viewWS + 1e-4); float along = dot(stem, h), sheen = pow(saturate(1.0 - along * along), 24.0) * c.flat, lay = lerp(1.0, 0.45 + 0.75 * across * across, c.flat);
    float3 skyLight = PsIrradiance(normalize(land + float3(viewWS.x, 0.2, viewWS.z) * 0.6)) * sky; float3 r = albedo * (skyLight + sun * (lit * facing + 0.117 * sky * sky)) * lay + glow * sun * (through * (1.0 - c.flat)) + sun * sheen * 0.05;
    int n = min(_PsFlashCount, PS_MAX_FLASHES);
    for (int i = 0; i < n; i++) { float3 d = _PsFlashPosRange[i].xyz - positionWS; r += albedo * _PsFlashColor[i].rgb * (sky * 0.6 * 1e6 / max(dot(d, d), 900.0)); }
    if (_PsLightCount > 0) { PsSurface s = PsNewSurface(positionWS, normalize(viewWS + land * 0.5)); s.albedo = albedo; s.occlusion = sky; r += PsLocalLights(s); }
    return r;
}
#endif
#endif
