#ifndef SURFACE_WET_INCLUDED
#define SURFACE_WET_INCLUDED
// Part of PrairieLighting.hlsl: water, dust, mud and soot on any PsSurface. Apply in the order soot, dust, mud, water.

TEXTURE2D(_PsRainRingTex); SAMPLER(sampler_PsRainRingTex);   // rg slope of rain rings, b mean square of it, a runs down a wall. Drawn by RainRings.cs
float4 _PsRainRingParams;                                    // x share of the ring slots in use, w 1 while it rains
#define PS_RING_TILE 0.75                                    // metres

/// Colour of a surface seen through water that has soaked in: light bounces inside the film and is absorbed more often, so dark gets darker and
/// colour gets stronger. amount 0..1.
float3 PsSoak(float3 albedo, float amount, float porosity)
{
    float3 wet = albedo * 0.49 / (1.0 - 0.475 * albedo) * (1.0 - 0.25 * porosity);
    return lerp(albedo, wet, amount * saturate(porosity * 2.0));
}

/// Metres one pixel covers at this point, measured along the surface half way between its short and its long side.
float PsFootprint(PsSurface s)
{
    float3 d = _WorldSpaceCameraPos.xyz - s.positionWS; float2 one = 2.0 / (abs(float2(UNITY_MATRIX_P[0][0], UNITY_MATRIX_P[1][1])) * _ScaledScreenParams.xy);
    return length(d) * one.y / sqrt(max(abs(dot(s.vertexNormalWS, s.viewWS)), 0.03));
}

/// Rain on a surface.
/// film      0 dry .. 0.4 damp and dark .. 1 running wet (IGround.Wetness, component or body wetness)
/// pool      how far standing water has risen up the height map: 0 none .. 1 over the highest stone
/// height    height map here, 0 crevice .. 1 crest (mask map B)
/// porosity  0 glass, metal, paint .. 0.5 concrete, asphalt .. 1 soil, bare wood, cloth
/// rain      mm/h that actually reaches the surface: rings in pools, runs down walls. 0 under a roof
void PsWet(inout PsSurface s, float film, float pool, float height, float porosity, float rain)
{
    float up = saturate(s.vertexNormalWS.y * 4.0 - 3.0), solid = 1.0 - s.metallic; float4 pattern = 0.0;
    [branch] if (_PsRainRingParams.w > 0.5 && rain > 0.02 && film > 0.05)
    {
        // Flat ground takes the tile from above, walls from the side. The level is worked out by hand because the two do not meet smoothly.
        float2 along = normalize(float2(s.vertexNormalWS.z, -s.vertexNormalWS.x) + float2(1e-4, 0.0)), at = up > 0.0 ? s.positionWS.xz : float2(dot(s.positionWS.xz, along), s.positionWS.y);
        pattern = SAMPLE_TEXTURE2D_LOD(_PsRainRingTex, sampler_PsRainRingTex, at / PS_RING_TILE, log2(max(PsFootprint(s) * (256.0 / PS_RING_TILE), 1.0)));
        float wall = saturate(1.0 - 3.0 * abs(s.vertexNormalWS.y)) * saturate(rain); film = lerp(film, saturate(film * (0.62 + 0.9 * pattern.a)), wall); pattern.a *= wall; pattern.xyz *= up * saturate(rain);
    }
    // Crests dry first and hollows last, so a drying road turns blotchy along its own texture. A pool has a level surface: its outline follows the lie of
    // the ground, single stones only break the last centimetres of the edge, and the ground round it stays dark.
    float here = saturate(film * 1.6 - (height - 0.5) * 0.75 * (1.0 - film)), depth = pool > 1e-3 ? (pool * 1.2 - lerp(0.55, height, 0.4)) * up + min(up - 0.5, 0.0) : -1.0;
    float wetEdge = saturate(1.0 + depth * 4.0) * up, under = saturate(depth * 9.0 + 0.35);
    float shine = saturate((here - 0.42 + 0.4 * (0.5 - height)) * 1.9), flat = max(shine * 0.5, wetEdge * 0.6);
    s.albedo = lerp(s.albedo, PsSoak(s.albedo, max(here, wetEdge), porosity) * (1.0 - 0.35 * saturate(depth * 2.0)), solid);
    s.smoothness = lerp(s.smoothness, max(s.smoothness, 0.88), max(shine, wetEdge * 0.7) * (1.0 - 0.7 * porosity * porosity)); s.hidden *= (1.0 - flat) * (1.0 - flat) * (1.0 - under);
    s.smoothness = lerp(s.smoothness, 0.97, under); s.reflectance = lerp(s.reflectance, 0.022, under); s.metallic = lerp(s.metallic, 0.0, under * 0.5);
    float pits = s.cavity; s.cavity = lerp(pits, 1.0, max(under, flat)); s.occlusion = saturate(s.occlusion * s.cavity / max(pits, 0.05));      // water fills the pits that the map darkens
    float3 n = normalize(lerp(s.normalWS, s.vertexNormalWS, flat)); n = lerp(n, float3(0.0, 1.0, 0.0), under);
    // Rings and splashes. What is too small to see here still roughens the water.
    float stir = max(under, shine * 0.35); n.xz -= pattern.xy * stir; s.hidden += max(pattern.b - dot(pattern.xy, pattern.xy), 0.0) * stir * stir * 0.5;
    s.smoothness = lerp(s.smoothness, 0.93, pattern.a * 0.8); s.normalWS = normalize(n);
}

/// Dry dust settled on a surface: thickest on what faces up and in hollows. amount 0..1.
void PsDust(inout PsSurface s, float amount, float3 color)
{
    float a = saturate(amount * (0.55 + 0.6 * saturate(s.vertexNormalWS.y) + 0.35 * (1.0 - s.occlusion)));
    s.albedo = lerp(s.albedo, color, a); s.metallic *= 1.0 - a; s.smoothness = lerp(s.smoothness, 0.12, sqrt(a)); s.coat *= 1.0 - sqrt(a);
}

/// Mud thrown or caked on: opaque where it lies, with a wet sheen while fresh. amount 0..1, height breaks up the edge, wet 0..1.
void PsMud(inout PsSurface s, float amount, float height, float3 color, float wet)
{
    float a = saturate((amount * 1.6 - (1.0 - height)) * 3.0) * step(1e-3, amount);
    s.albedo = lerp(s.albedo, PsSoak(color, wet, 1.0), a); s.metallic *= 1.0 - a; s.smoothness = lerp(s.smoothness, lerp(0.15, 0.72, wet), a); s.coat *= 1.0 - a;
}

/// Fire damage: soot first, then charred and matt. amount 0..1.
void PsChar(inout PsSurface s, float amount, float height)
{
    float soot = saturate(amount * 1.5), burnt = saturate((amount - 0.35) * 2.0);
    s.albedo = lerp(s.albedo * (1.0 - 0.75 * soot), lerp(0.012, 0.045, height).xxx, burnt); s.metallic *= 1.0 - 0.8 * soot; s.smoothness = lerp(s.smoothness, 0.18 + 0.2 * height * burnt, soot); s.coat *= 1.0 - soot;
}
#endif
