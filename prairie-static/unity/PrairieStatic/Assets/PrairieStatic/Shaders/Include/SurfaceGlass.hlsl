#ifndef SURFACE_GLASS_INCLUDED
#define SURFACE_GLASS_INCLUDED
// What lies on a pane of glass and what happened to it: drops, fog, cracks. Used by Glass.shader (windows, lamp lenses, side glass) and free
// for any other pane. Positions are metres on the pane, y up. Nothing here samples a texture. Include PrairieLighting.hlsl first.

float4 PsGlassHash(float2 p)
{
    float4 h = frac(p.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099)); h += dot(h, h.wzxy + 33.33);
    return frac((h.xxyz + h.yzzw) * h.zywx);
}

/// One size of drops. xy slope of the water surface, z share of the pixel covered. pixel = metres one pixel spans on the pane.
float3 PsGlassDropLayer(float2 p, float perMetre, float amount, float pixel)
{
    float2 q = p * perMetre; q.y += PsGlassHash(float2(floor(q.x), perMetre)).x * 23.0;                          // columns slide past each other, so no lattice shows
    float2 c = floor(q); float4 h = PsGlassHash(c); float r = (0.16 + 0.26 * h.z * h.z) * step(h.w, amount);
    float2 d = (q - c - 0.5 - (h.xy - 0.5) * 0.5) * float2(1.12, 0.92); d.y += d.x * d.x * 0.25;               // hangs a little
    float soft = max(pixel * perMetre / 0.3, 0.12), l = length(d) / max(r, 1e-3);
    float seen = saturate(1.6 - pixel * perMetre * 2.6);                                                          // too small to see: an even haze of the same cover
    return float3(d / max(r, 1e-3) * seen, lerp(amount * 0.2, saturate((1.0 - l) / soft + 0.5) * step(1e-3, r), seen));
}

/// Drops standing on wet glass. film 0 dry .. 1 pouring. Same result as a layer.
float3 PsGlassDrops(float2 p, float film, float pixel)
{
    float3 fine = PsGlassDropLayer(p + 3.7, 230.0, film * 0.75, pixel), big = PsGlassDropLayer(p, 88.0, film * film * 0.8, pixel);
    return lerp(fine, big, big.z);
}

/// A star of cracks round one hit. hit: xy place, z reach of the longest crack (0 = none), w seed 0..1.
/// crack 0..1 grows where a crack or crushed glass shows; tilt is the slope the shard was left with.
void PsGlassStar(float2 p, float4 hit, float pixel, inout float crack, inout float2 tilt)
{
    float2 d = p - hit.xy; float r = length(d);
    if (hit.z <= 0.0 || r > hit.z) return;
    float arms = 9.0 + floor(hit.w * 7.0), wander = (sin(r * 29.0 + hit.w * 41.0) * 0.05 + sin(r * 83.0 + hit.w * 97.0) * 0.02) / (1.0 + r * 9.0);
    float a = (atan2(d.y, d.x) * 0.15915494 + 0.5) * arms + wander * min(r * 20.0, 1.0), k = floor(a);
    float shard = 0.0, width = max(0.00045, pixel * 0.7), show = min(0.00045 / (pixel * 0.7), 1.0) * 0.65 + 0.35, best = 0.0;
    for (int j = 0; j < 3; j++)
    {
        float n = k + j - 0.5; float4 h = PsGlassHash(float2(fmod(n + arms, arms) + 0.5, hit.w * 61.0)); float at = k + j - 1.0 + 0.5 + 0.55 * (h.x - 0.5);
        float gap = abs(a - at) * 6.2831853 / arms * r, reach = hit.z * (0.3 + 0.7 * h.y); shard += step(at, a) * (n + 7.0);
        best = max(best, saturate(1.5 - gap / width) * step(r, reach));
    }
    float4 s = PsGlassHash(float2(shard, hit.w * 173.0)); float rings = log2(max(r / (hit.z * 0.07), 1e-3)) * 1.6 + s.x, edge = abs(frac(rings) - 0.5);
    float ring = saturate(1.5 - (0.5 - edge) * r / width) * step(r, hit.z * 0.42) * step(0.3, frac(s.y + floor(rings) * 0.37));
    float crushed = saturate(1.6 - r / (hit.z * 0.035 + 0.004));
    crack = max(crack, max(max(best, ring) * show, crushed)); tilt += (s.zw - 0.5) * 0.09 * saturate(1.0 - r / hit.z);
}
#endif
