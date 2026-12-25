#ifndef STORM_MARCH_INCLUDED
#define STORM_MARCH_INCLUDED
// One integrator for clear air, rain and cloud. Empty air is crossed in strides limited by the distance to the nearest cloud; the edge of a cloud is taken in
// short steps until nothing gets through. Light is worked out once where a surface is met, because storm cloud goes opaque within a few tens of metres.
#include "StormLight.hlsl"

struct StormResult { float3 color; float through; float depth; float front; };   // through: light left from the sky behind; depth: mean distance of what is seen; front: where cloud has hidden half of what lies behind

/// Diffuse light on cloud above the base: open sky to the sides and overhead, less what the tower and the anvil hide.
float3 StormUpperLight(float3 p, float3 n, float ice)
{
    float3 sum = 0.0; float under = saturate((_cTop - _cAnvilD * 0.5 - p.y) / 1500.0) * saturate(-StormAnvilOutline(p.xz) / 4000.0);
    static const float2 dirs[8] = { float2(0, 1), float2(0.7071, 0.7071), float2(1, 0), float2(0.7071, -0.7071), float2(0, -1), float2(-0.7071, -0.7071), float2(-1, 0), float2(-0.7071, 0.7071) };
    float2 outward = normalize(p.xz - _cTilt * (p.y - _cBase) + 1e-3);
    [unroll] for (int i = 0; i < 8; i++)
    {
        float face = saturate(dot(n.xz, dirs[i]) * 0.7 + 0.30), free = saturate(dot(outward, dirs[i]) * 0.8 + 0.75);
        sum += (_PsSkyLow[i].rgb * 0.16 + _PsSkyHigh[i].rgb * lerp(0.42, 0.20, under)) * face * free;
    }
    float3 up = _PsSkyZenith.rgb * (0.5 + 0.5 * n.y) * lerp(1.0, 0.22 + 0.25 * ice, under);
    float3 ground = _PsSkyGround.rgb * (_PsSkyZenith.rgb + 0.30 * (_PsSkyLow[2].rgb + _PsSkyLow[6].rgb)) * (0.5 - 0.5 * n.y);
    return sum * 0.30 + up + ground * 0.5;
}

/// Light leaving a cloud surface toward the eye, and the part that only thin edges between us and the sun show (silver).
float3 StormShade(float3 p, float3 world, float3 dir, float3 n, StormMatter s, float footprint, out float3 silver)
{
    float3 l = _PsSunDirection.xyz; float tau = 0.0, last = 0.0; float2 at[4] = { float2(60, 60), float2(180, 120), float2(480, 300), float2(1100, 620) };
    [loop] for (int i = 0; i < 4; i++) { StormMatter q = StormDensity(p + l * at[i].x, max(footprint, at[i].x * 0.12)); tau += saturate(-q.clear / 90.0 + 0.15) * at[i].y * 0.022; }
    float far = StormSunFarSmooth(world, 1.35); float3 sun = StormSunlight(max(p.y, 0.0)) * 0.3183 * far;
    float wrap = saturate(dot(n, l) * 0.74 + 0.26), crease = lerp(0.62, 1.0, s.crown); float c = dot(dir, l);
    float3 direct = sun * (0.80 * wrap * exp(-tau) + 0.055 * exp(-0.22 * tau)) * crease;
    float g = 0.82, hg = (1.0 - g * g) / pow(max(1.0 + g * g - 2.0 * g * c, 1e-3), 1.5) * 0.25; silver = sun * hg * exp(-0.55 * tau) * 0.8;
    float3 fill, low = StormSkyLight(p, world, n, fill), high = StormUpperLight(p, n, s.share); float lift = saturate((p.y - _cBase + 120.0) / 520.0);
    float3 sky = lerp(low, high, lift); return direct + sky * lerp(0.55, 1.08, s.crown);
}

/// Haze and rain at a point: extinction and light gained per metre. clearGain is what the same air would show without the storm.
void StormAir(float3 world, float height, float3 dir, float pr, float pm, float streak, float3 open, out float3 airLoss, out float rainLoss, out float3 gain, out float3 clearGain)
{
    float km = height * 0.001; float3 r, m, e; SkyMedium(km, r, m, e); r *= 0.001; m *= 0.001; airLoss = e * 0.001;
    float3 sun = StormSunlight(height), multi = SkyMultiple(km, _PsSunDirection.y) * _PsSunRadiant.rgb * (r + m); clearGain = _PsSunRadiant.rgb * SkySunAt(km) * (r * pr + m * pm) + multi;
    float v = StormSunFar(world, 0.0); gain = sun * v * (r * pr + m * pm) + multi * open;
    float2 rain = StormRain(world, height) * streak; rainLoss = rain.x + rain.y;
    if (rainLoss > 0.0)
    {
        // drops throw light strongly forward; the rest of it diffuses through the curtain
        float c = dot(dir, _PsSunDirection.xyz), hg = 0.19 / pow(max(1.81 - 1.8 * c, 1e-3), 1.5) * 0.0796; gain += rainLoss * (sun * StormSunDiffuse(world) * (hg * 0.55 + 0.013) + open * (_PsSkyZenith.rgb * 0.16 + 0.10 * (_PsSkyLow[0].rgb + _PsSkyLow[2].rgb + _PsSkyLow[4].rgb + _PsSkyLow[6].rgb) * 0.25) * (1.0 + 0.6 * rain.y / rainLoss));
    }
}

/// How much of the evening's skylight reaches the air at a point, 0..1.
float3 StormOpen(float3 world, float height)
{
    float2 uv = world.xz * _PsHorizonRect.xy + _PsHorizonRect.zw; float4 a = SAMPLE_TEXTURE2D_LOD(_PsStormHorizonA, sampler_PsStormHorizonA, uv, 0.0), b = SAMPLE_TEXTURE2D_LOD(_PsStormHorizonB, sampler_PsStormHorizonB, uv, 0.0);
    float o = 1.0 - 0.125 * (dot(a, 1.0) + dot(b, 1.0)); return lerp(0.16 + 0.84 * o * o, 1.0, saturate((height - _cBase) / 6000.0));
}

/// Running sums of one ray through air and rain.
struct StormRay { float3 sum, clear, air; float through, depth, weight, streak; bool rain, met; };

/// Adds the open air between two distances, looked up at one jittered point between them.
void StormAirSpan(inout StormRay r, float3 dir, float t0, float t1, float jitter, float pixel, float pr, float pm)
{
    float len = t1 - t0; if (len <= 0.0) return; float m = t0 + len * jitter; float3 w = _PsRayOrigin.xyz + dir * m, loss, gain, clearGain; float h = max(StormSpace(w).y, 0.0), rain; float2 fall = StormRain(w, h); r.rain = fall.x + fall.y > 0.0;
    if (r.rain && !r.met) { r.met = true; float3 a = _PsRayOrigin.xyz + dir * (m + 260.0), b = _PsRayOrigin.xyz + dir * (m * 1.1 + 1500.0); r.streak = 0.6 * StormStreaks(a, StormSpace(a).y, m * pixel) + 0.4 * StormStreaks(b, StormSpace(b).y, m * pixel); }
    StormAir(w, h, dir, pr, pm, r.streak, StormOpen(w, h), loss, rain, gain, clearGain); float3 e = loss + rain, a1 = exp(-loss * len), a2 = exp(-e * len); float wet = exp(-rain * len);
    r.sum += gain * r.air * r.through * (1.0 - a2) / max(e, 1e-9); r.clear += clearGain * r.air * (1.0 - a1) / max(loss, 1e-9); if (rain > 0.0) { float x = r.through * (1.0 - wet) * 0.3; r.depth += x * m; r.weight += x; } r.air *= a1; r.through *= wet;
}

StormResult StormMarch(float3 dir, float limit, float jitter, float pixel, int steps)
{
    StormResult o; float3 eye = _PsRayOrigin.xyz; float c = dot(dir, _PsSunDirection.xyz), pr = SkyPhaseRayleigh(c), pm = SkyPhaseHaze(c), end = min(limit, 72000.0), t = 0.0, done = 0.0, hit = 1e9, cover = 1.0; StormLoadCell(); bool have = false; float3 lit = 0.0, silver = 0.0;
    StormRay r; r.sum = 0.0; r.clear = 0.0; r.air = 1.0; r.through = 1.0; r.depth = 0.0; r.weight = 0.0; r.streak = 1.0; r.rain = false; r.met = false;
    float before = 1e5; o.front = 65000.0;
    [loop] for (int k = 0; k < steps; k++)
    {
        if (t >= end || r.through < 0.012) break; float3 world = eye + dir * t, p = StormSpace(world); if (p.y > _cTop + 3000.0 && dir.y > 0.0) break;
        StormMatter s = StormDensity(p, t * pixel); float edge = s.soft * 0.5;
        if (s.clear > edge)
        {
            // Open air: what has been crossed is certain now. Stride on by the distance to cloud, further when the ray is drawing away from it, but only half way to a
            // place already known to be cloud.
            float slope = done < t ? (s.clear - before) / (t - done) : -1.0, gain = lerp(0.70, 1.7, saturate((slope + 0.25) * 1.1)); before = s.clear; StormAirSpan(r, dir, done, t, jitter, pixel, pr, pm); done = t;
            float reach = min(max((s.clear - edge) * gain, 26.0 + t * 0.0034), 600.0 + 0.26 * t); if (r.rain) reach = min(reach, 520.0 + 0.09 * t); if (hit < 1e8) reach = min(reach, (hit - t) * 0.5); if (s.clear > 160.0) have = false; t = min(t + reach, end); continue;
        }
        // A noisy surface can lie closer than its distance says. When a stride has landed inside, walk back to where the cloud begins.
        if (!have && t - done > 18.0 + t * 0.0026) { hit = t; t = 0.5 * (t + done); continue; }
        if (t > done) { StormAirSpan(r, dir, done, t, jitter, pixel, pr, pm); done = t; } hit = 1e9;
        if (!have)
        {
            // light is worked out on the surface itself, wherever inside the edge the ray came to rest
            float e = lerp(80.0, 26.0, saturate((p.y - _cBase) / 700.0)) + t * 0.0022, fp = max(t * pixel, 12.0); float3 g = float3(StormDensity(p + float3(e, 0, 0), fp).clear, StormDensity(p + float3(0, e, 0), fp).clear, StormDensity(p + float3(0, 0, e), fp).clear) - s.clear, n = normalize(g + 1e-4), lift = n * clamp(-s.clear, -80.0, 160.0);
            lit = StormShade(p + lift, world + lift, dir, n, s, fp, silver); have = true;
        }
        float step = (clamp(s.soft * 0.45, 16.0, 220.0) + t * 0.0008) * lerp(0.7, 1.3, jitter), a = 1.0 - exp(-(s.liquid + s.ice) * step);
        r.sum += (lit + silver * exp(-(1.0 - r.through) * 3.0)) * r.air * r.through * a; r.depth += r.through * a * t; r.weight += r.through * a; cover *= 1.0 - a; if (cover < 0.5 && o.front > 64000.0) o.front = t; r.through *= 1.0 - a; t += step; done = t;
    }
    StormAirSpan(r, dir, done, min(t, end), jitter, pixel, pr, pm);
    // what lies beyond the march: the whole clear sky less the part of it already walked through
    o.color = r.sum + r.through * max(0.0, SkyClear(dir) - r.clear) * step(0.0, dir.y + 0.02); o.through = r.through; o.depth = r.weight > 0.02 ? r.depth / r.weight : end; return o;
}
#endif
