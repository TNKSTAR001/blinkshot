#ifndef STORM_VORTEX_INCLUDED
#define STORM_VORTEX_INCLUDED
// Tornadoes, their suction vortices, satellites, elevated funnels and rolling tubes. What the eye sees is two separate things: water condensed by the
// low pressure, and soil lofted by the wind. Both come from the centreline nodes of the simulation, resampled into one small table per vortex along the line
// from its foot to its top. The pattern on them turns with the air: as a solid body inside the core, at the twist the simulation has accumulated at that height,
// and ever slower outside, at the rate of the same radial profile that blows on the truck.
#include "StormLight.hlsl"

#define PS_VORTICES 12
#define PS_VORTEX_COLUMNS 64.0
TEXTURE2D(_PsVortexTex); SAMPLER(sampler_PsVortexTex);     // two rows per vortex: xy offset of the centre from the straight axis, z core radius, w condensation radius; x opacity, y twist beyond that of the reference height (rad), z raggedness, w height above the ground
float4 _PsVortexCount;                  // x number in use
float4 _PsVortexFoot[PS_VORTICES];      // xyz foot (world), w length of the axis
float4 _PsVortexAxis[PS_VORTICES];      // xyz unit axis, w bounding radius round the axis
float4 _PsVortexSide[PS_VORTICES];      // xyz unit vector across the axis, w typical condensation radius: the size of the pattern
float4 _PsVortexSpin[PS_VORTICES];      // cosine and sine of the core's present turn at the reference height, then how far two copies of the pattern have lagged (rad, signed)
float4 _PsVortexFlow[PS_VORTICES];      // x weight of the second copy, y decay exponent, z climb of the pattern (m), w hollow core 0..1
float4 _PsVortexDust[PS_VORTICES];      // x extinction at the ground 1/m, y radius, z height, w radius of the wind maximum at the ground
float4 _PsVortexTint[PS_VORTICES];      // rgb scattering colour of the dust, w seed

float4 VortexRow(int i, float s, float row) { return SAMPLE_TEXTURE2D_LOD(_PsVortexTex, sampler_PsVortexTex, float2((saturate(s) * (PS_VORTEX_COLUMNS - 1.0) + 0.5) / PS_VORTEX_COLUMNS, (i * 2.0 + row + 0.5) / (PS_VORTICES * 2.0)), 0.0); }

/// Angular speed at x core radii as a share of that inside the core: the Wood and White profile the simulation uses.
float VortexTurn(float x, float decay) { float n = 1.0 + decay; return sqrt(decay / (decay + exp(n * log(max(x * x, 1e-6))))); }

float4 VortexNoise(float3 q, float lod) { return SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, q, lod); }

struct VortexMatter { float water; float dust; float clear; float fine; float3 outward; };   // extinction per metre; distance to the condensation surface or the dust; stride that resolves what is near; direction away from the axis

/// Water and dust of one vortex at a world position. detail: size of a pixel there.
VortexMatter VortexAt(int i, float3 world, float detail)
{
    VortexMatter o; o.water = 0.0; o.dust = 0.0; o.fine = 1e5; float3 axis = _PsVortexAxis[i].xyz, e1 = _PsVortexSide[i].xyz, e2 = cross(e1, axis), v = world - _PsVortexFoot[i].xyz; float len = _PsVortexFoot[i].w, along = dot(v, axis), s = along / len, beyond = max(along - 1.10 * len, -0.05 * len - along);
    float4 a = VortexRow(i, s, 0.0), dust = _PsVortexDust[i]; float2 w = float2(dot(v, e1), dot(v, e2)) - a.xy; float cond = a.w, core = max(a.z, 1.0), r = length(w); o.outward = (e1 * w.x + e2 * w.y) / max(r, 0.5);
    float high = v.y, far = max(r - (cond * 1.42 + 5.0), beyond), dusty = dust.x > 0.0 ? max(r - dust.y * 1.26, high - dust.z * 1.4) : 1e5; if (cond < 0.6) far = 1e5; o.clear = min(far + 0.10 * cond, dusty + 0.16 * dust.z); if (min(far, dusty) > 0.0) return o;     // the envelopes are generous, so a ray may land a little inside them o.fine = max(far * 0.75, 3.0);
    float4 b = VortexRow(i, s, 1.0), flow = _PsVortexFlow[i]; float seed = _PsVortexTint[i].w, size = _PsVortexSide[i].w;
    // into the frame of the air: undo the turn of the core at this height, then give back what this radius lags behind it
    float lag = 1.0 - VortexTurn(r / core, flow.y); float2 t, l0, l1; sincos(-b.y, t.y, t.x); sincos(lag * _PsVortexSpin[i].z, l0.y, l0.x); sincos(lag * _PsVortexSpin[i].w, l1.y, l1.x);
    float2 c = Turn2(float2(w.x * _PsVortexSpin[i].x + w.y * _PsVortexSpin[i].y, w.y * _PsVortexSpin[i].x - w.x * _PsVortexSpin[i].y), t), m0 = Turn2(c, l0), m1 = Turn2(c, l1); float climb = along - flow.z;
    if (cond > 0.6 && b.x > 0.004 && far < 0.0)
    {
        // Folds and filaments are combed along the path of the air, which climbs while it circles. Their scale follows the size of the funnel.
        float2 h; sincos(climb / size * 0.42, h.y, h.x); float lod = log2(max(detail, 0.02) / size * 128.0); float3 k0 = float3(Turn2(m0, h) / size, climb / size * 0.40).xzy, k1 = float3(Turn2(m1, h) / size, climb / size * 0.40).xzy;
        float4 big = lerp(VortexNoise(k0 * 0.155 + seed, max(0.0, lod - 2.7)), VortexNoise(k1 * 0.155 + seed, max(0.0, lod - 2.7)), flow.x); float3 bend = (big.gag - 0.5) * 0.22;
        float4 mid = lerp(VortexNoise(k0 * 0.43 + bend + seed * 1.7, max(0.0, lod - 1.2)), VortexNoise(k1 * 0.43 + bend + seed * 1.7, max(0.0, lod - 1.2)), flow.x); float rag = b.z;
        float fold = (big.r - 0.45) * lerp(0.16, 0.34, rag) + (big.g - 0.5) * lerp(0.22, 0.42, rag), thread = (mid.b - 0.55) * lerp(0.07, 0.38, rag) + (mid.r - 0.45) * lerp(0.05, 0.16, rag);
        float rad = cond * (1.0 + fold + thread), edge = cond * lerp(0.10, 0.30, rag) + 1.5, d = r - rad, body = saturate(0.5 - d / edge); body = body * body * (3.0 - 2.0 * body);
        // opacity is what the simulation says a look straight through the middle should hide
        float tau = -log(max(1.0 - min(b.x, 0.992), 0.008)), hollow = flow.w * smoothstep(0.80, 0.30, r / max(rad, 1.0)), grain = lerp(1.0, 0.55 + 0.9 * mid.b, 0.35 + 0.5 * rag);
        o.water = tau / max(cond, 3.0) * 0.95 * body * grain * (1.0 - 0.8 * hollow) * smoothstep(1.10, 1.0, s) * smoothstep(-0.05, 0.0, s); o.clear = max(d, beyond); o.fine = d > edge ? max((d - edge * 0.5) * 0.65, edge * 0.3) : max(edge * 0.30, 1.6);
    }
    if (dusty < 0.0)
    {
        // Soil, in two parts. Out to the edge of the wind that can lift it, the ground smokes: a thin veil in spiral streaks, creeping inward. Round the wind maximum
        // stands the real cloud: thrown up, leaning outward, billowed, torn at the top. The outer envelope is the one the simulation uses for visibility.
        float k = max(high, 0.0) / dust.z, x = r / max(dust.w, 4.0), env = Sqr(saturate(1.0 - Sqr(r / (dust.y * 1.26)))), scale = clamp(dust.w * 1.6, 14.0, 260.0);
        float2 g; sincos(-1.6 * log(x + 0.35) * sign(_PsVortexSpin[i].z + 1e-5), g.y, g.x); float lod = log2(max(detail, 0.02) / scale * 128.0), y = (high - flow.z * 0.45) / scale; float3 k0 = float3(Turn2(m0, g) / scale, y * 0.8).xzy, k1 = float3(Turn2(m1, g) / scale, y * 0.8).xzy;
        float4 big = lerp(VortexNoise(k0 * 0.21 + seed * 2.3, max(0.0, lod - 2.2)), VortexNoise(k1 * 0.21 + seed * 2.3, max(0.0, lod - 2.2)), flow.x), fine = lerp(VortexNoise(k0 * 0.71 + big.gag * 0.3, max(0.0, lod - 0.5)), VortexNoise(k1 * 0.71 + big.gag * 0.3, max(0.0, lod - 0.5)), flow.x);
        float lump = big.r * 0.60 + fine.r * 0.30 + fine.b * 0.40, tall = k / (0.45 + 0.95 * big.g), lean = 1.05 + 1.3 * sqrt(saturate(k)), wall = exp(-Sqr((x - lean) / (0.40 + 0.45 * k))) + 0.30 * smoothstep(lean, lean * 0.5, x), top = saturate(1.35 - tall * 1.1);
        float veil = exp(-k * (3.0 + 5.0 * saturate(x * 0.25))) * smoothstep(0.3, 1.1, x) * saturate(2.4 * (fine.b * 0.6 + big.g * 0.6 - 0.36));
        o.dust = dust.x * (3.2 * wall * top * top * saturate((lump - 0.46 - 0.10 * saturate(k)) * 2.6) + env * 0.22 * veil); o.clear = min(o.clear, 0.0);
        o.fine = min(o.fine, dust.w * clamp(abs(x - lean) * 0.45, 0.16, 6.0) + 2.0);
    }
    return o;
}

/// Where a ray can meet a vortex: x entry, y exit, y < x when it misses. A cylinder round the straight axis, wide enough for its bends, and a flat one for its dust.
float2 VortexSpan(int i, float3 eye, float3 dir)
{
    float3 axis = _PsVortexAxis[i].xyz, o = eye - _PsVortexFoot[i].xyz; float len = _PsVortexFoot[i].w, da = dot(dir, axis), oa = dot(o, axis); float3 d = dir - axis * da, q = o - axis * oa; float A = max(dot(d, d), 1e-7), B = dot(d, q), C = dot(q, q) - Sqr(_PsVortexAxis[i].w), disc = B * B - A * C; float2 t = float2(1e6, -1e6);
    if (disc > 0.0) { disc = sqrt(disc); t = float2(-B - disc, -B + disc) / A; float2 e = (float2(-0.05, 1.10) * len - oa) / (abs(da) > 1e-5 ? da : 1e-5); t = float2(max(t.x, min(e.x, e.y)), min(t.y, max(e.x, e.y))); if (t.y < t.x) t = float2(1e6, -1e6); }
    if (_PsVortexDust[i].x > 0.0)
    {
        float R = _PsVortexDust[i].y * 1.26, H = _PsVortexDust[i].z * 1.4, a = max(dot(dir.xz, dir.xz), 1e-7), b = dot(dir.xz, o.xz), disc2 = b * b - a * (dot(o.xz, o.xz) - R * R);
        if (disc2 > 0.0) { disc2 = sqrt(disc2); float2 u = float2(-b - disc2, -b + disc2) / a, e = (float2(-20.0, H) - o.y) / (abs(dir.y) > 1e-5 ? dir.y : 1e-5); u = float2(max(u.x, min(e.x, e.y)), min(u.y, max(e.x, e.y))); if (u.y > u.x) t = float2(min(t.x, u.x), max(t.y, u.y)); }
    }
    return float2(max(t.x, 0.0), t.y);
}

struct VortexResult { float3 color; float through; float depth; };

struct VortexGlow { float3 sun, sky, behind; float shade; bool known; };       // what falls on one of the two materials where the ray first meets it

/// Light for a place on the funnel (wet) or in its dust: true relief, what stands between it and the sun, and the sky it can see.
VortexGlow VortexLight(int list[4], float2 span[4], int n, float3 w, float3 dir, float t, float detail, bool wet)
{
    VortexGlow o; o.known = true; float3 l = _PsSunDirection.xyz, g = 0.0; float size = _PsVortexSide[list[0]].w, e = max(size * 0.10, 3.0) + detail, block = 0.0;
    [loop] for (int q = 0; q < n; q++) if (t < span[q].y)
    {
        VortexMatter v = VortexAt(list[q], w, detail); if ((wet ? v.water : v.dust) > 0.0)
        {
            VortexMatter vx = VortexAt(list[q], w + float3(e, 0, 0), detail), vy = VortexAt(list[q], w + float3(0, e, 0), detail), vz = VortexAt(list[q], w + float3(0, 0, e), detail);
            if (wet) g += (float3(vx.clear, vy.clear, vz.clear) - v.clear) / e + v.outward * 0.35; else g += v.outward * 0.7 - float3(vx.dust - v.dust, vy.dust - v.dust, vz.dust - v.dust) / max(v.dust, 1e-4) * 0.6;
        }
        float reach = max(_PsVortexSide[list[q]].w * 0.35, 6.0); [unroll] for (int u = 0; u < 3; u++) { VortexMatter vs = VortexAt(list[q], w + l * reach * (0.5 + u * 1.1), detail * 2.0); block += (vs.water + vs.dust * 0.7) * reach * 1.1; }
    }
    float3 normal = normalize(g + 1e-4), p = StormSpace(w), fill; o.sky = StormSkyLight(p, w, normal, fill); o.behind = StormSkyLight(p, w, normalize(float3(dir.x, 0.0, dir.z) + 1e-4), fill);
    o.sun = StormSunlight(max(p.y, 0.0)) * StormSunFarSmooth(w + l * 300.0, 0.25) * saturate(dot(normal, l) * 0.65 + 0.35) * 1.2; o.shade = exp(-block); return o;
}

/// Marches every vortex the ray crosses in one loop, so suction vortices, dust and parent funnel hide and shade each other correctly.
/// front: distance at which cloud already hides the background; the funnel fades into it.
VortexResult VortexMarch(float3 dir, float limit, float front, float jitter, float pixel, int steps)
{
    VortexResult o; o.color = 0.0; o.through = 1.0; o.depth = 0.0; float3 eye = _PsRayOrigin.xyz, l = _PsSunDirection.xyz; int list[4]; float2 span[4]; int n = 0; float t = 1e6, end = 0.0; int count = (int)_PsVortexCount.x;
    [unroll] for (int z = 0; z < 4; z++) { list[z] = 0; span[z] = float2(1e6, -1e6); }
    [loop] for (int i = 0; i < count; i++) { float2 s = VortexSpan(i, eye, dir); s.y = min(s.y, min(limit, front + 150.0)); if (s.y > s.x && n < 4) { list[n] = i; span[n] = s; n++; t = min(t, s.x); end = max(end, s.y); } }
    if (n == 0) return o;
    StormLoadCell(); float weight = 0.0, c = dot(dir, l), gw = 0.70, hw = (1.0 - gw * gw) / pow(max(1.0 + gw * gw - 2.0 * gw * c, 1e-3), 1.5) * 0.0796, gd = 0.55, hd = (1.0 - gd * gd) / pow(max(1.0 + gd * gd - 2.0 * gd * c, 1e-3), 1.5) * 0.0796;
    VortexGlow wet, dry; wet.known = false; dry.known = false; wet.sun = wet.sky = wet.behind = dry.sun = dry.sky = dry.behind = 0.0; wet.shade = dry.shade = 1.0; t += 1.0;
    [loop] for (int k = 0; k < steps; k++)
    {
        if (t >= end || o.through < 0.012) break;
        float3 w = eye + dir * t; float water = 0.0, dust = 0.0, stride = 1e5; float3 tint = 0.0; float detail = t * pixel;
        [loop] for (int j = 0; j < n; j++)
        {
            if (t < span[j].x) { stride = min(stride, span[j].x - t + 1.0); continue; } if (t > span[j].y) continue;
            VortexMatter v = VortexAt(list[j], w, detail); stride = min(stride, v.water + v.dust > 0.0 || v.clear <= 0.0 ? v.fine : v.clear * 0.8 + 1.0); water += v.water; dust += v.dust; tint += _PsVortexTint[list[j]].rgb * v.dust;
        }
        water *= saturate((front + 90.0 - t) / 110.0); float sigma = water + dust, step = max(stride, max(1.5 + detail, (end - t) / (steps - k) * 0.55)) * lerp(0.80, 1.20, jitter);      // the floor makes sure that every ray gets to the far side
        if (sigma < 1e-6) { t += step; continue; }
        float a = 1.0 - exp(-sigma * step), inner = 1.0 - o.through; float3 source = 0.0;
        if (water > 0.0 && !wet.known) wet = VortexLight(list, span, n, w, dir, t, detail, true);
        if (dust * step > 0.004 && !dry.known) dry = VortexLight(list, span, n, w, dir, t, detail, false);
        // a sharp forward lobe, a broad one for light that has bounced, and what the thin edges let through from behind
        if (water > 0.0) source += water * float3(0.96, 0.97, 1.0) * (wet.sun * wet.shade * (hw * 0.8 + 0.10) + wet.sun * 0.010 + wet.sky * lerp(1.0, 0.86, inner) + wet.behind * 0.50 * exp(-2.6 * inner));
        if (dust > 0.0) source += tint * (dry.sun * dry.shade * (hd * 0.8 + 0.09) + dry.sun * 0.008 + dry.sky + dry.behind * 0.28 * exp(-2.0 * inner));
        o.color += source / sigma * o.through * a; o.depth += o.through * a * t; weight += o.through * a; o.through *= 1.0 - a; t += step;
    }
    o.depth = weight > 1e-4 ? o.depth / weight : limit; return o;
}
#endif
