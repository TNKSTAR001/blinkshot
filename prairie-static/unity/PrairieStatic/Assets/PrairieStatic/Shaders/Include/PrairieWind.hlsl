#ifndef PRAIRIE_WIND_INCLUDED
#define PRAIRIE_WIND_INCLUDED
// The air and the ground as everything that bends, gets wet or lies flat sees them. Owner: EnvironmentFields (Game/World). Include PsCore.hlsl
// first. Every lookup names its mip, so all of this is safe in vertex shaders, loops and branches.
//
//   float4 w = PsWind(xz);      // x east m/s, y north m/s, z gust: speed above the local mean m/s, w unresolved gustiness m/s
//   float4 g = PsGround(xz);    // x film on the surface 0..1, y water in the soil 0..1, z depth of standing water m, w hail cover 0..1
//   float4 d = PsDamage(xz);    // x lodging, y direction it lies in (share of a compass turn), z scour, w burn
//   p = PsSway(p, root, weight, stiffness, phase);     // anything that stands in the wind: stalk, blade, twig, crown

#include "SurfaceGlobals.hlsl"

TEXTURE2D(_PsWindNearTex); SAMPLER(sampler_PsWindNearTex);   // 12 m cells round the camera, made for this frame by TerrainWind.shader
TEXTURE2D(_PsWindFarTex);  SAMPLER(sampler_PsWindFarTex);    // 100 m cells
TEXTURE2D(_PsGustTex);     SAMPLER(sampler_PsGustTex);       // tile of fine gusts, u along the wind: r along it, g across it, zero mean, stored 0..1
TEXTURE2D(_PsGroundTex);   SAMPLER(sampler_PsGroundTex);
TEXTURE2D_ARRAY(_PsDamageTex); SAMPLER(sampler_PsDamageTex); // slice 0 full detail round the camera, wraps; slice 1 the whole map, coarser

float4 _PsWindNearRect, _PsWindFarRect;     // world xz to uv: xy scale, zw offset
float4 _PsGroundRect, _PsDamageRect;
float4 _PsDamageWindow;                     // xy centre and z half size of the full detail, m; w its texel size relative to the coarse one
float4 _PsGustDrift;                        // two generations of the fine tile: xy seconds each has drifted, zw their weights (squares add up to 1)
float4 _PsGustPlace;                        // xy, zw where each generation was laid down (world xz)
float4 _PsGustAxis;                         // xy, zw which way the wind blew then (unit vector)

#define PS_GUST_TILE 96.0                   // metres per repeat of the fine tile

/// 1 inside a map, 0 at its rim and beyond. band = share of the map used for the fade.
float PsMapFade(float2 uv, float band) { float2 e = min(uv, 1.0 - uv); return saturate(min(e.x, e.y) / band); }

/// Resolved wind only, exactly what the simulation gave at the cells.
float4 PsWindMap(float2 xz)
{
    const float4 unit = float4(100.0, 100.0, 50.0, 25.0);
    float2 un = xz * _PsWindNearRect.xy + _PsWindNearRect.zw, uf = xz * _PsWindFarRect.xy + _PsWindFarRect.zw;
    float4 wide = SAMPLE_TEXTURE2D_LOD(_PsWindFarTex, sampler_PsWindFarTex, uf, 0.0), close = SAMPLE_TEXTURE2D_LOD(_PsWindNearTex, sampler_PsWindNearTex, un, 0.0);
    return lerp(wide, close, PsMapFade(un, 0.12)) * unit;
}

float2 PsGustTile(float2 xz, float2 place, float2 axis)
{
    float2 p = xz - place; return SAMPLE_TEXTURE2D_LOD(_PsGustTex, sampler_PsGustTex, float2(dot(p, axis), p.x * axis.y - p.y * axis.x) / PS_GUST_TILE, 0.0).rg * 2.0 - 1.0;
}
/// Wind 2 m or so above the ground. Between the cells of the map finer gusts ride along with it: their strength is the turbulence the
/// simulation reports there and they travel at the speed it reports, so they add texture to a gust and never a gust of their own.
float4 PsWind(float2 xz)
{
    float4 w = PsWindMap(xz); float speed = length(w.xy); float2 dir = w.xy / max(speed, 0.1);
    float2 g = (PsGustTile(xz - w.xy * _PsGustDrift.x, _PsGustPlace.xy, _PsGustAxis.xy) * _PsGustDrift.z + PsGustTile(xz - w.xy * _PsGustDrift.y, _PsGustPlace.zw, _PsGustAxis.zw) * _PsGustDrift.w) * (w.w * 2.0);
    g.x = max(g.x, -0.7 * speed); w.xy += dir * g.x + float2(dir.y, -dir.x) * (g.y * 0.6); w.z += g.x;
    return w;
}

float4 PsGround(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_PsGroundTex, sampler_PsGroundTex, xz * _PsGroundRect.xy + _PsGroundRect.zw, 0.0); }

float4 PsDamage(float2 xz)
{
    float2 uv = xz * _PsDamageRect.xy + _PsDamageRect.zw, d = abs(xz - _PsDamageWindow.xy); bool fine = max(d.x, d.y) < _PsDamageWindow.z - 4.0;
    float2 whole = uv * _PsDamageWindow.w, at = fine ? uv : whole; float slice = fine ? 0.0 : 1.0, inside = step(0.0, min(min(whole.x, whole.y), min(1.0 - whole.x, 1.0 - whole.y)));
    float4 v = SAMPLE_TEXTURE2D_ARRAY_LOD(_PsDamageTex, sampler_PsDamageTex, at, slice, 0.0);
    v.g = LOAD_TEXTURE2D_ARRAY_LOD(_PsDamageTex, int2(frac(at) * 512.0), int(slice), 0).g;   // an angle must not be averaged across north
    return v * float4(inside, 1.0, inside, inside);
}

/// Unit vector (east, north) of a direction stored as a share of a compass turn.
float2 PsCompass(float turn) { float a = turn * 6.2831853; return float2(sin(a), cos(a)); }

/// Moves a point of something rooted at rootWS as the wind bends it. weight 0 at the root .. 1 at the tip (the share of the full lean this point has),
/// stiffness 1 = ripe wheat, about 4 = brome or a twig, 30 and more = a trunk; phase 0..1 different for every plant. Length is kept: the tip comes down as it goes over.
float3 PsSwayBy(float4 wind, float3 positionWS, float3 rootWS, float weight, float stiffness, float phase)
{
    float speed = length(wind.xy); float2 dir = wind.xy / max(speed, 0.1);
    // Drag grows with the square of the speed; a bent stem hides from the wind, so the lean closes in on about 75 degrees.
    float push = speed * speed / (stiffness * 95.0), lean = 1.32 * push / (1.0 + push);
    float t = _PsTime.x * 6.2831853, own = sqrt(stiffness) * 0.42 + 0.35, turn = phase * 6.2831853;   // sways per second
    float shake = saturate(wind.w * 0.22 + speed * 0.012) * (0.10 + 0.22 * lean) / (0.6 + 0.4 * sqrt(stiffness));
    lean += shake * (sin(t * own + turn) + 0.45 * sin(t * own * 2.37 + turn * 3.1)); float side = shake * 0.7 * sin(t * own * 0.83 + turn * 1.7);
    float angle = lean * weight, s = sin(angle), c = cos(angle); float3 up = positionWS - rootWS; float height = up.y;
    float2 flat = dir * s + float2(-dir.y, dir.x) * (side * weight);
    return rootWS + float3(up.x + flat.x * height, height * c, up.z + flat.y * height);
}
float3 PsSway(float3 positionWS, float3 rootWS, float weight, float stiffness, float phase) { return PsSwayBy(PsWind(rootWS.xz), positionWS, rootWS, weight, stiffness, phase); }
#endif
