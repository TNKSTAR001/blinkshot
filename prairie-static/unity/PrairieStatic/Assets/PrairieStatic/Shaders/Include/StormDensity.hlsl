#ifndef STORM_DENSITY_INCLUDED
#define STORM_DENSITY_INCLUDED
// The storm as shaped volumes with displaced edges. Every volume is a signed distance (metres, negative inside); noise moves the surface, it never
// decides where cloud is. The camera march, the sun map, the light map and the panorama all call the functions in this file, so silhouette, shade and
// reflection agree. Storm space: x east, z north of the updraft base centre, y height above the plain.
#include "StormCommon.hlsl"

TEXTURE3D(_PsStormNoise); SAMPLER(sampler_PsStormNoise);   // tiles; r billow, g soft, b torn wisps, a second soft field

#define PS_CELL_VECTORS 18
#define PS_COLLARS 3
float4 _PsCell[PS_CELL_VECTORS];
float4 _PsCollar[PS_COLLARS];                              // where a funnel hangs from the base: xz world, y radius there, w how far down the cloud follows it
float4 _PsCollarLow[PS_COLLARS];                           // the same at the lower end: xz world, y radius, w 0..1 presence

// The cell being drawn, unpacked from _PsCell by StormLoadCell.
static float2 _cOrigin; static float _cBase, _cTop, _cUp, _cOver; static float2 _cTilt, _cAnvil, _cAnvilDir; static float _cAnvilR, _cAnvilD; static float2 _cMeso; static float _cMesoR, _cPower;
static float2 _cWall; static float _cWallR, _cWallD, _cWallA, _cTailA, _cTailL, _cBandA; static float2 _cTailDir, _cInflow, _cSlotDir; static float _cSlotA, _cSlotCos; static float2 _cFlankDir; static float _cFlankL, _cFlankT;
static float2 _cRfdDir; static float _cRfdR, _cRfdA; static float2 _cCore, _cCoreDir; static float _cCoreL, _cCoreW, _cHook, _cGust; static float2 _cTurn; static float _cLag0, _cLag1, _cW1, _cDt0, _cDt1; static float3 _cSeed; static float _cBound, _cRise, _cLift, _cLow; static float2 _cLobe2, _cLobe3;

void StormLoadCell()
{
    float4 v = _PsCell[0]; _cOrigin = v.xy; _cBase = v.z; _cTop = v.w;        v = _PsCell[1]; _cUp = v.x; _cTilt = v.yz; _cOver = v.w;
    v = _PsCell[2]; _cAnvil = v.xy; _cAnvilR = v.z; _cAnvilD = v.w;           v = _PsCell[3]; _cMeso = v.xy; _cMesoR = v.z; _cPower = v.w;
    v = _PsCell[4]; _cWall = v.xy; _cWallR = v.z; _cWallD = v.w;              v = _PsCell[5]; _cWallA = v.x; _cTailA = v.y; _cTailL = v.z; _cBandA = v.w;
    v = _PsCell[6]; _cTailDir = v.xy; _cInflow = v.zw;                        v = _PsCell[7]; _cSlotDir = v.xy; _cSlotA = v.z; _cSlotCos = v.w;
    v = _PsCell[8]; _cFlankDir = v.xy; _cFlankL = v.z; _cFlankT = v.w;        v = _PsCell[9]; _cRfdDir = v.xy; _cRfdR = v.z; _cRfdA = v.w;
    v = _PsCell[10]; _cCore = v.xy; _cCoreL = v.z; _cCoreW = v.w;             v = _PsCell[11]; _cCoreDir = v.xy; _cHook = v.z; _cGust = v.w;
    v = _PsCell[12]; _cTurn = v.xy; _cLag0 = v.z; _cLag1 = v.w;               v = _PsCell[13]; _cW1 = v.x; _cDt0 = v.y; _cDt1 = v.z; _cBound = v.w;
    v = _PsCell[14]; _cSeed = v.xyz; _cRise = v.w;                            v = _PsCell[15]; _cLift = v.x; _cLow = v.y; _cAnvilDir = v.zw;
    v = _PsCell[16]; _cLobe2 = v.xy; _cLobe3 = v.zw;
}

/// World to storm space, with the ground falling away under the horizon.
float3 StormSpace(float3 world) { float2 e = world.xz - _PsRayOrigin.xz; return float3(world.x - _cOrigin.x, world.y + dot(e, e) * _PsRayOrigin.w, world.z - _cOrigin.y); }

float4 StormHash(float2 n) { float3 p = frac(float3(n.xyx) * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return frac((p.xxyz + p.yzzx) * p.zyxy); }

// A distance with the character of its surface: x distance, y billow height, z rag height, w edge softness, all metres.
float4 StormJoin(float4 a, float4 b, float k) { float h = saturate(0.5 + 0.5 * (b.x - a.x) / k); float4 r = lerp(b, a, h); r.x -= k * h * (1.0 - h); return r; }

/// The rotating frame. Noise is looked up where the air was: the core turns as one body with the mesocyclone, the outside lags behind it. Two
/// copies start fresh at different moments and fade across each other, so the lag never winds the pattern into threads. q2 is the plain turning frame,
/// good enough for the smallest detail.
void StormFlow(float3 p, out float3 q0, out float3 q1, out float3 q2)
{
    float h = p.y - _cBase, up = saturate(h / 3500.0); float2 c = lerp(_cMeso, _cTilt * h, up), v = p.xz - c; float r2 = dot(v, v) / (_cMesoR * _cMesoR);
    float slip = 1.0 - (1.0 - 0.65 * saturate(h / 9000.0)) / (1.0 + 0.55 * r2), rise = 9.0 * saturate((h + 300.0) / 1500.0) * exp(-r2 * 0.12);
    float2 m = Turn2(v, _cTurn), s0, s1; sincos(slip * _cLag0, s0.y, s0.x); sincos(slip * _cLag1, s1.y, s1.x); float2 m0 = Turn2(m, s0), m1 = Turn2(m, s1);
    q0 = float3(m0.x, p.y - rise * _cDt0, m0.y); q1 = float3(m1.x, p.y - rise * _cDt1, m1.y); q2 = float3(m.x, p.y - _cLift, m.y);
}

float4 StormNoise(float3 q, float period, float detail) { return SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, q / period + _cSeed, max(0.0, log2(detail * 128.0 / period))); }

// ---------------------------------------------------------------- shapes above the base

/// Barrel: flared where it breathes in, waisted above, widening where the air slows under the anvil.
float StormTowerRadius(float t) { return _cUp * (0.93 + 0.26 * exp(-18.0 * t) + 0.22 * smoothstep(0.12, 0.50, t) + 0.95 * Sqr(saturate((t - 0.68) / 0.32))); }

/// Domes that keep rising up the outside of the tower: a lattice wrapped round it, born small near the base and lost in the anvil.
float StormTurrets(float2 v, float r, float h, float rad)
{
    const float size = 2500.0, around = 7.0; float a = atan2(v.y, v.x) * (around / PS_TAU) + around, y = h / size - _cRise, best = 1e5;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float row = floor(y - 0.5) + (i / 2), x = a + 0.5 * fmod(row + 128.0, 2.0) + row * 0.21, col = floor(x - 0.5) + (i % 2); float4 n = StormHash(float2(fmod(col + 70.0, around) + 3.0, fmod(row + 128.0, 64.0) + 11.0));
        float big = lerp(950.0, 1900.0, n.z) * smoothstep(500.0, 3800.0, h); float3 d = float3((x - col - 0.5 - (n.x - 0.5) * 0.6) * (PS_TAU / around) * r, (y - row - 0.5 - (n.y - 0.5) * 0.6) * size, r - rad + big * 0.42);
        best = BlendMin(best, length(d) - big, 260.0);
    }
    return best;
}

/// Distance to the anvil's outline in plan, negative inside: an egg with its blunt, back-sheared end just upwind of the tower.
float StormAnvilOutline(float2 xz)
{
    float2 v = xz - _cAnvil; float a = dot(v, _cAnvilDir), c = dot(v, float2(-_cAnvilDir.y, _cAnvilDir.x)), wide = 0.62 + 0.16 * saturate(a / _cAnvilR * 0.5 + 0.5), l = length(float2(a, c / wide)), b = atan2(c, a);
    float ripple = 0.035 * sin(b * 7.0 + _cSeed.x * 40.0) + 0.02 * sin(b * 17.0 + _cSeed.y * 40.0);
    return (l - _cAnvilR * (1.0 + ripple)) * lerp(1.0, wide, saturate(abs(c) / (l + 1.0)));
}

/// The bright hook: dry air sinking round the back of the wall cloud eats into the base. Negative inside the cut.
float StormSlot(float3 p, float h)
{
    float2 m = p.xz - _cWall; float r = length(m), wrap = _cSlotCos - dot(m, _cSlotDir) / max(r, 1.0); float inner = _cWallR * 1.12, outer = max(_cRfdR * 0.92, inner + 500.0);
    return max(max(wrap * r * 0.75, max(inner - r, r - outer)), h - 2400.0 * _cSlotA) + 260.0 * (1.0 - _cSlotA);
}

float4 StormAbove(float3 p)
{
    float h = p.y - _cBase, t = saturate(h / (_cTop - _cBase)); float2 v = p.xz - _cTilt * h; float r = max(length(v), 1.0); float2 u = v / r;
    // no updraft is round: two and three lobes that turn with height
    float c2 = u.x * u.x - u.y * u.y, s2 = 2.0 * u.x * u.y, c3 = u.x * c2 - u.y * s2, s3 = u.y * c2 + u.x * s2, sway = t * 5.0; float2 k2 = Turn2(_cLobe2, float2(cos(sway), sin(sway)));
    float lobe = 0.10 * (c2 * k2.x + s2 * k2.y) + 0.07 * (c3 * _cLobe3.x + s3 * _cLobe3.y), rad = StormTowerRadius(t) * (1.0 + lobe * smoothstep(0.0, 0.2, t));
    float boil = smoothstep(0.10, 0.36, t); float4 s = float4((r - rad) * 0.93, lerp(60.0, 1150.0, boil), 50.0 * (1.0 - boil), lerp(90.0, 42.0, boil));
    if (s.x < 3200.0 && h > 900.0) s.x = BlendMin(s.x, StormTurrets(v, r, h, rad), 420.0);
    s.x = max(s.x, p.y - _cTop);
    // low cloud packed round the foot of the tower, sloping away from it
    if (h < 5200.0)
    {
        float2 bv = p.xz - _cInflow * _cUp * 0.32 - _cCoreDir * _cUp * 0.20; float br = max(length(bv), 1.0), wide = _cUp * (1.62 + 1.5 * lobe); float roof = lerp(2900.0, 900.0, saturate((br - _cUp * 0.9) / (wide - _cUp * 0.9)));
        s = StormJoin(s, float4(BlendMax(br - wide, (h - roof) * 0.75, 600.0), 900.0, 70.0, 70.0), 700.0);
    }
    // forward mass: snow and rain falling out from under the anvil, a dim wall without edges
    float2 fv = p.xz - _cCore * 0.88 - _cTilt * h * 0.45; float fa = dot(fv, _cCoreDir), fc = dot(fv, float2(-_cCoreDir.y, _cCoreDir.x)), fr = length(float2(max(0.0, abs(fa) - _cCoreL * 0.55), fc));
    float4 fwd = float4(BlendMax((fr - _cCoreW * (0.80 + 1.15 * smoothstep(0.05, 0.85, t))) * 0.85, 1450.0 + 700.0 * saturate(fr / _cCoreW) - h, 1100.0), 380.0, 300.0, lerp(330.0, 620.0, t)); s = StormJoin(s, fwd, 1500.0);
    // flanking line: younger, lower towers feeding the updraft from behind; each grows as it is drawn in
    if (h < (_cTop - _cBase) * 0.75)
    {
        float2 side = float2(-_cFlankDir.y, _cFlankDir.x); float fl = dot(p.xz, _cFlankDir);
        if (fl > -2500.0 && fl < _cFlankL + _cUp * 1.5 + 2000.0) [loop] for (int i = 0; i < 4; i++)
        {
            float k = (i + _cFlankT) * 0.25, grow = Sqr(1.0 - k); float2 c = _cFlankDir * (_cUp * 0.95 + k * _cFlankL) + side * (sin(i * 2.4 + _cSeed.z * 30.0) * 520.0);
            float big = lerp(650.0, 1750.0, 1.0 - k) * smoothstep(1.0, 0.80, k), tall = (_cTop - _cBase) * (0.09 + 0.50 * grow) * smoothstep(1.0, 0.75, k); float2 w = p.xz - c - _cTilt * h * 0.7;
            float4 tower = float4(length(float2(length(w), max(0.0, h - max(0.0, tall - big)))) - big, 980.0 * (0.45 + 0.55 * (1.0 - k)), 60.0, 48.0); s = StormJoin(s, tower, 520.0);
        }
    }
    // overshooting top
    if (t > 0.7) { float2 ov = p.xz - _cTilt * (_cTop - _cBase); float3 o = float3(ov.x, (p.y - _cTop + _cUp * 0.55) * 1.25, ov.y); s = StormJoin(s, float4(length(o) - _cUp * 0.95 - _cOver * 0.7, 800.0, 0.0, 40.0), 500.0); }
    if (_cSlotA > 0.01 && h < 3200.0) s.x = BlendMax(s.x, -StormSlot(p, h), 320.0);
    return s;
}

/// Anvil: thick and hard-edged upwind, a long smooth shelf downwind.
float4 StormAnvil(float3 p, float detail)
{
    float edge = StormAnvilOutline(p.xz), down = saturate(dot(p.xz, _cAnvilDir) / _cAnvilR), thick = _cAnvilD * sqrt(saturate(-edge / 5200.0 + 0.02)) * lerp(1.0, 0.45, down), roof = _cTop - 80.0 * down, low = roof - thick;
    // mammatus: smooth pouches hanging in herds from the underside. The coarse mips of the billow field are exactly that, turned upside down.
    if (p.y < low + 300.0 && p.y > low - 900.0 && edge < 0.0)
    {
        float3 q = float3(p.x, _cSeed.z * 9000.0, p.z); float herd = SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, q / 31000.0 + _cSeed.yzx, 1.0).g, pouch = SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, q / 7800.0 + _cSeed.zxy, max(2.6, log2(detail * 128.0 / 7800.0))).r;
        low -= 1050.0 * saturate((herd - 0.40) * 3.4) * saturate(-edge / 4000.0) * saturate(1.25 - down) * saturate(pouch * 1.35 - 0.18);
    }
    return float4(BlendMax(max(low - p.y, p.y - roof), edge, 300.0), lerp(240.0, 30.0, saturate(-edge / (_cAnvilR * 0.35) + down)), 70.0 * down, lerp(45.0, 420.0, down * saturate(1.0 + edge / (_cAnvilR * 0.3))));
}

// ---------------------------------------------------------------- shapes below the base

float4 StormBelow(float3 p, float2 turned)
{
    float drop = _cBase - p.y; float4 s = float4(1e5, 0.0, 0.0, 60.0); float2 w = p.xz - _cWall; float r = max(length(w), 1.0);
    if (_cWallA > 0.01)
    {
        // wall cloud: a lowered block that flares into the base, deepest on the rain side, its lobes going round with the rotation
        float2 u = turned / max(length(turned), 1.0); float lobe = 0.13 * (u.x * u.x - u.y * u.y) + 0.10 * (u.x * _cLobe3.x + u.y * _cLobe3.y), rain = clamp(dot(w, _cTailDir) / _cWallR, -1.0, 1.0);
        float depth = max(_cWallD * (0.30 + 0.70 * _cWallA) * (1.0 + 0.24 * rain + 0.9 * lobe), 20.0), k = saturate(drop / depth), rad = _cWallR * (0.80 + lobe * 0.8 - 0.06 * k + 0.75 * Sqr(1.0 - k) * (1.0 - k));
        s = float4(BlendMax(r - rad, drop - depth, 170.0) * 0.88, 40.0, 170.0, 60.0);
        // tail cloud: a ragged finger reaching toward the rain, streaming in
        if (_cTailA > 0.01)
        {
            float2 v = w - _cTailDir * _cWallR * 0.60; float along = dot(v, _cTailDir), k2 = saturate(along / max(_cTailL, 1.0)), side = dot(v, float2(-_cTailDir.y, _cTailDir.x)) + 300.0 * sin(k2 * 2.4), y = p.y - (_cBase - _cWallD * (0.72 - 0.42 * k2));
            float thick = lerp(230.0, 60.0, k2) * (0.35 + 0.65 * _cTailA); s = StormJoin(s, float4((length(float3(side * 0.75, y * 1.45, max(0.0, max(-along, along - _cTailL)))) - thick) * 0.68, 0.0, 150.0, 55.0), 220.0);
        }
    }
    if (_cBandA > 0.02 && drop < 420.0 && r < _cUp * 3.2)
    {
        // inflow bands: long smooth rolls curving into the updraft, each a stack of thin layers
        float2 u = w / r; float curl = 0.62 * log(r / _cWallR);
        [unroll] for (int i = 0; i < 2; i++)
        {
            float a = curl + (i == 0 ? -0.62 : 0.30) + _cSeed[i] * 0.3; float2 d = Turn2(_cInflow, float2(cos(a), sin(a))); float along = dot(u, d); if (along < 0.5) continue;
            float side = r * (u.x * d.y - u.y * d.x), reach = _cUp * (i == 0 ? 2.7 : 2.1), taper = smoothstep(_cWallR * 1.0, _cWallR * 1.9, r) * (1.0 - smoothstep(reach * 0.55, reach, r)) * _cBandA, y = drop - 60.0 - 70.0 * i + 0.02 * r;
            float layer = abs(frac(y / 62.0 + side / 900.0) - 0.5) * 26.0, roll = length(float2(side * 0.34, y)) - 95.0 * taper + layer + 200.0 * (1.0 - smoothstep(0.0, 0.25, taper)); s = StormJoin(s, float4(roll * 0.6, 0.0, 46.0, 50.0), 90.0);
        }
    }
    if (_cRfdA > 0.05)
    {
        // shelf on the gust front of the cold downdraft: a tilted, layered plate that leans back up into the base
        float2 m = p.xz - _cMeso; float mr = max(length(m), 1.0), facing = dot(m, _cRfdDir) / mr, x = mr - _cRfdR * (1.0 + 0.06 * sin(facing * 9.0 + _cSeed.x * 20.0)), y = p.y - _cBase * 0.42, window = (0.30 - facing) * mr;
        float tilt = dot(float2(x, y), float2(0.50, 0.866)), run = dot(float2(x, y), float2(-0.866, 0.50)), layer = abs(frac(tilt / 95.0) - 0.5) * 40.0, thick = 150.0 * _cRfdA * smoothstep(-60.0, 380.0, run + 60.0);
        float shelf = max(max(abs(tilt) - thick + layer, max(-run - 40.0, run - 1150.0)), window); s = StormJoin(s, float4(shelf * 0.72, 0.0, 70.0, 55.0), 130.0);
    }
    if (drop > -80.0 && drop < 560.0 && r < _cWallR * 3.0 && _cWallA + _cTailA > 0.1)
    {
        // scud: torn scraps of cloud forming in rain-cooled air, stretched by the inflow and lifted into the base
        const float3 room = float3(760.0, 400.0, 560.0); float3 q = float3(turned.x, p.y - _cLift, turned.y) / room, id = floor(q); float4 n = StormHash(id.xz + id.y * 17.0 + 200.0); float keep = step(n.w, 0.42 * saturate(1.6 - r / (_cWallR * 2.0)));
        if (keep > 0.5)
        {
            float3 c = (q - id - 0.5 - (n.xyz - 0.5) * 0.40) * room; float size = lerp(28.0, 78.0, n.z) * smoothstep(560.0, 250.0, drop), d = length(c * float3(0.42, 1.25, 0.75)) - size;
            if (d < 130.0) { float4 torn = SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, q * room / 330.0, 1.0); d -= (torn.b - 0.58) * 130.0 + (torn.g - 0.5) * 60.0; } s = StormJoin(s, float4(d * 0.62, 0.0, 30.0, 95.0), 30.0);
        }
    }
    [unroll] for (int j = 0; j < PS_COLLARS; j++) if (_PsCollarLow[j].w > 0.01)
    {
        // the cloud follows each funnel a little way down, so the two are one body
        float4 a = _PsCollar[j], b = _PsCollarLow[j]; float k = saturate(drop / a.w); float2 c = lerp(a.xz, b.xz, k) - _cOrigin; float rad = lerp(a.y * 1.35, b.y * 0.95, 1.0 - Sqr(1.0 - k)) * b.w;
        s = StormJoin(s, float4(BlendMax((length(p.xz - c) - rad) * 0.85, drop - a.w * b.w, 60.0), 0.0, 40.0, 45.0), 190.0);
    }
    return s;
}

/// Laminar plates of the lower updraft: stacked shelves that climb round the barrel. Returns the change of radius in metres.
float StormPlates(float3 q, float h, float soft)
{
    float a = atan2(q.z, q.x) / PS_TAU, s = h / 240.0 + a * 2.0 + (soft - 0.5) * 2.4, x = frac(s);       // two starts of the helix, wandering spacing; measured in the turning frame, so the bands carry the rotation
    float shelf = smoothstep(0.0, 0.28, x) * (1.0 - smoothstep(0.40, 1.0, x)); return (shelf - 0.45) * 170.0 * smoothstep(40.0, 420.0, h) * (1.0 - smoothstep(2300.0, 4400.0, h)) * saturate(0.35 + 1.5 * (soft - 0.25));
}

struct StormMatter { float clear; float soft; float crown; float liquid; float ice; float share; };       // distance to cloud, width of its edge, 0 crease .. 1 crown of the billows, extinction per metre of droplets and of ice crystals, frozen share of the nearest cloud

/// Cloud at a point of storm space. detail is the size of a pixel there: anything finer is left to the mip chain. Rain and hail (StormRain) and dust
/// (VortexAt) have sources of their own and are added where the marches need them.
StormMatter StormDensity(float3 p, float detail)
{
    StormMatter o; o.liquid = 0.0; o.ice = 0.0; o.crown = 1.0; o.soft = 60.0; o.share = 0.0; float h = p.y - _cBase; float4 s = float4(max(-h - 300.0, 20.0), 0.0, 0.0, 80.0);
    if (h > -380.0) { s = StormAbove(p); if (p.y > _cTop - _cAnvilD - 2500.0) { float4 a = StormAnvil(p, detail); o.share = saturate(0.5 + (s.x - a.x) / 1500.0); s = StormJoin(s, a, 1500.0); } }
    float2 turned = Turn2(p.xz - _cWall, _cTurn); float4 lowPart = h < 260.0 ? StormBelow(p, turned) : float4(1e5, 0.0, 0.0, 60.0);
    float reach = s.y * 0.62 + s.z * 0.55 + 210.0, plain = min(h > -380.0 ? BlendMax(s.x, -h - 170.0, 90.0) - reach : s.x, lowPart.x - lowPart.z * 0.55 - 40.0);
    if (plain > 0.0) { o.clear = plain + 0.30 * reach; return o; }
    float3 q0, q1, q2; StormFlow(p, q0, q1, q2); float4 big = lerp(StormNoise(q0, 6100.0, detail), StormNoise(q1, 6100.0, detail), _cW1); float3 warp = (big.gag - 0.5) * 520.0;
    float4 mid = lerp(StormNoise(q0.zyx + warp, 1730.0, detail), StormNoise(q1.zyx + warp, 1730.0, detail), _cW1), fine = StormNoise(q2.yzx + warp * 0.4, 470.0, detail);
    // the base: broad soft scallops, a faint grain, sinking a little toward the wall cloud
    float br = length(p.xz - _cWall), under = _cBase - 110.0 * _cWallA * exp(-Sqr(br / (_cWallR * 2.3))) - (big.g - 0.5) * 300.0 - (mid.g - 0.5) * 110.0 - (fine.b - 0.5) * 34.0 - p.y; s.x = BlendMax(s.x, under, 120.0); s.y *= smoothstep(-40.0, 520.0, h);
    s = StormJoin(s, lowPart, 200.0);
    float billow = (big.r - 0.42) * 0.62 + (mid.r - 0.42) * 0.31 + (fine.r - 0.42) * 0.085, d = s.x - s.y * billow - s.z * ((mid.b - 0.5) * 0.85 + (fine.b - 0.5) * 0.45);
    if (h > 40.0 && h < 4400.0) { float2 v = p.xz - _cTilt * h; d -= StormPlates(q0, h, big.g) * saturate(1.0 - (length(v) - _cUp * 1.15) / 700.0); }
    o.clear = d; o.soft = s.w; o.crown = saturate(big.r * 0.45 + mid.r * 0.50 + fine.r * 0.25); float dense = saturate(0.5 - d / s.w); dense = 0.030 * dense * dense * (3.0 - 2.0 * dense); o.liquid = dense * (1.0 - o.share); o.ice = dense * o.share * 0.35; return o;
}
#endif
