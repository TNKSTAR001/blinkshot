#ifndef STORM_LIGHT_INCLUDED
#define STORM_LIGHT_INCLUDED
// What lights the storm. Direct sun comes through a depth map drawn along the sun's direction plus a few local steps; everything else is the sky seen
// past the edges of the cloud, taken from a small map that knows, for each place under the base, how far away the open sky is in eight directions.
#include "StormSky.hlsl"
#include "StormDensity.hlsl"

TEXTURE2D(_PsStormSunTex);     SAMPLER(sampler_PsStormSunTex);       // point sampled: x depth of the first dense cloud, y start of rain, z rain extinction, w rain optical depth. Depths in km along the sunbeam
TEXTURE2D(_PsStormHorizonA);   SAMPLER(sampler_PsStormHorizonA);     // distance to open sky toward N, NE, E, SE as d / (d + 4 km)
TEXTURE2D(_PsStormHorizonB);   SAMPLER(sampler_PsStormHorizonB);     // the same toward S, SW, W, NW
TEXTURE2D(_PsRainTex);         SAMPLER(sampler_PsRainTex);           // surface rain (r) and hail (g) round the storm, square root of mm/h over 200

float4 _PsSunMapOrigin;        // xyz centre, w half width m
float4 _PsSunMapSide, _PsSunMapUp;   // axes across the beam; w: half height m, texels across
float4 _PsHorizonRect;         // world xz to uv
float4 _PsSkyLow[8], _PsSkyHigh[8];  // sky radiance 0..8 and 8..45 degrees up, from north eastward
float4 _PsSkyZenith;           // rgb radiance overhead
float4 _PsRainRect;            // world xz to uv
float4 _PsRainShape;           // xy horizontal drift per metre of height, z height where rain leaves the cloud, w fall speed
float4 _PsSunVeil;             // x share of the direct beam that gets past the high cloud far to the west
float4 _PsFlashAt[4], _PsFlashLight[4];   // cloud flashes: position and reach; colour

// ---------------------------------------------------------------- sun

/// Texels crowd toward the axis of the storm and the low levels, where the shadows that matter fall.
float SunWarp(float x) { return x / (0.35 + 0.65 * abs(x)); }
float SunUnwarp(float y) { return 0.35 * y / (1.0 - 0.65 * abs(y)); }
float3 SunMapCoord(float3 world)
{
    float3 v = world - _PsSunMapOrigin.xyz; float2 e = world.xz - _PsRayOrigin.xz; v.y += dot(e, e) * _PsRayOrigin.w;
    return float3(SunWarp(clamp(dot(v, _PsSunMapSide.xyz) / _PsSunMapOrigin.w, -1.0, 1.0)) * 0.5 + 0.5, SunWarp(clamp(dot(v, _PsSunMapUp.xyz) / _PsSunMapSide.w, -1.0, 1.0)) * 0.5 + 0.5, -dot(v, _PsSunDirection.xyz) * 0.001);
}
/// Cloud stops the beam. Rain mostly bends it forward, so its light diffuses on through the curtain and only a third of the optical depth counts.
float SunThrough(float4 m, float s, float soft) { return saturate((m.x - s) / soft + 1.0) * exp(-0.33 * min(m.w, max(0.0, s - m.y) * m.z * 1000.0)); }
/// Direct sun at a height above the ground, before anything of this storm stands in its way: irradiance on a surface facing it.
float3 StormSunlight(float height) { return _PsSunRadiant.rgb * SkySunAt(height * 0.001) * _PsSunVeil.x; }
/// Share of sunlight that reaches a point past everything more than clear metres away from it.
float StormSunFar(float3 world, float clearKm)
{
    float3 c = SunMapCoord(world); return SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, c.xy, 0.0), c.z - clearKm, 0.25);
}
/// Sunlight inside rain: a curtain blurs the edge of any shadow falling on it over several hundred metres.
float StormSunDiffuse(float3 world)
{
    float3 c = SunMapCoord(world), u = SunMapCoord(world + _PsSunMapUp.xyz * 420.0), d = SunMapCoord(world - _PsSunMapUp.xyz * 420.0), s = SunMapCoord(world + _PsSunMapSide.xyz * 380.0);
    return 0.31 * SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, c.xy, 0.0), c.z, 0.6) + 0.23 * (SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, u.xy, 0.0), u.z, 0.6)
         + SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, d.xy, 0.0), d.z, 0.6) + SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, s.xy, 0.0), s.z, 0.6));
}
float StormSunFarSmooth(float3 world, float clearKm)
{
    float3 c = SunMapCoord(world); float2 size = float2(_PsSunMapUp.w, _PsSunMapUp.w * 0.5), t = c.xy * size - 0.5, f = frac(t), b = (floor(t) + 0.5) / size, o = 1.0 / size; float s = c.z - clearKm; f = f * f * (3.0 - 2.0 * f);
    float a00 = SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, b, 0.0), s, 0.35), a10 = SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, b + float2(o.x, 0.0), 0.0), s, 0.35);
    float a01 = SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, b + float2(0.0, o.y), 0.0), s, 0.35), a11 = SunThrough(SAMPLE_TEXTURE2D_LOD(_PsStormSunTex, sampler_PsStormSunTex, b + o, 0.0), s, 0.35);
    return lerp(lerp(a00, a10, f.x), lerp(a01, a11, f.x), f.y);
}

// ---------------------------------------------------------------- rain

/// Extinction of rain (x) and hail (y) per metre, without streaks. The map is what falls on the ground now; above it the same water is still on its way, upwind.
float2 StormRain(float3 world, float height)
{
    float top = 1.0 - smoothstep(_PsRainShape.z * 0.75, _PsRainShape.z * 1.25, height); if (top <= 0.0) return 0.0;
    float4 m = SAMPLE_TEXTURE2D_LOD(_PsRainTex, sampler_PsRainTex, (world.xz + _PsRainShape.xy * height) * _PsRainRect.xy + _PsRainRect.zw, 0.0); if (m.r + m.g < 0.012) return 0.0;
    return 0.28e-3 * pow(max(m.rg * m.rg * 200.0 * top, 1e-4), 0.68);
}
/// Shafts and threads as the eye sees them: columns that lean with the fall. Evaluated once or twice per ray, at the depth where the curtain is met, so thin
/// threads stay crisp instead of turning into grain.
float StormStreaks(float3 world, float height, float footprint)
{
    float2 xz = world.xz + _PsRainShape.xy * height; float fall = height + _PsStormTime.x * _PsRainShape.w;
    float broad = SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, float3(xz.x, fall * 0.030, xz.y) / 5200.0, max(0.0, log2(footprint / 40.0))).r;
    float shaft = SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, float3(xz.x, fall * 0.042, xz.y) / 1700.0 + 0.37, max(0.0, log2(footprint / 13.0))).g;
    float thread = SAMPLE_TEXTURE3D_LOD(_PsStormNoise, sampler_PsStormNoise, float3(xz.x, fall * 0.024, xz.y) / 560.0 + 0.61, max(0.0, log2(footprint / 4.4))).b;
    return max(0.12, 1.0 + 1.5 * (broad - 0.5) + 2.6 * (shaft - 0.5) + 0.9 * (thread - 0.6));
}

// ---------------------------------------------------------------- sky light

/// Diffuse light (as E / pi) on a surface below or beside the storm from the sky visible under the cloud's edge, and from the ground it brightens.
float3 StormSkyLight(float3 p, float3 world, float3 n, out float3 fill)
{
    float2 uv = world.xz * _PsHorizonRect.xy + _PsHorizonRect.zw; float4 a = SAMPLE_TEXTURE2D_LOD(_PsStormHorizonA, sampler_PsStormHorizonA, uv, 0.0), b = SAMPLE_TEXTURE2D_LOD(_PsStormHorizonB, sampler_PsStormHorizonB, uv, 0.0);
    float drop = max(_cBase - p.y, 0.0); float3 sum = 0.0, ground = 0.0; float all = 0.0;
    static const float2 dirs[8] = { float2(0, 1), float2(0.7071, 0.7071), float2(1, 0), float2(0.7071, -0.7071), float2(0, -1), float2(-0.7071, -0.7071), float2(-1, 0), float2(-0.7071, 0.7071) };
    [unroll] for (int i = 0; i < 8; i++)
    {
        float e = i < 4 ? a[i] : b[i - 4], d = 4000.0 * e / max(1.0 - e, 0.004);
        float s = drop / sqrt(drop * drop + d * d + 1.0);                                 // sine of the highest elevation still open toward this side
        float3 l = lerp(_PsSkyLow[i].rgb, _PsSkyHigh[i].rgb, saturate(s * 2.0 - 0.15)); float face = dot(n.xz, dirs[i]);
        sum += l * (saturate(face * 0.75 + 0.25) * s * 0.44 + 0.03 * s);
        float open = 1.0 / (1.0 + Sqr(d / 2100.0)); ground += _PsSkyLow[i].rgb * open; all += open;
    }
    // the plain under the storm, lit by the same gap, throws an amber light up; haze between the two carries some of the glow inward
    fill = ground * 0.125; return sum + fill * (_PsSkyGround.rgb * 0.42 * saturate(0.55 - 0.45 * n.y) + 0.018);
}
#endif
