#ifndef PRAIRIE_LIGHTING_INCLUDED
#define PRAIRIE_LIGHTING_INCLUDED
// How everything solid is lit. Owner: FrameLighting (Game/Rendering/Frame). Include PsCore.hlsl first.
//
//   PsSurface s = PsNewSurface(positionWS, vertexNormalWS);     // sensible defaults, view vector filled in
//   s.albedo = ...; s.smoothness = ...; s.normalWS = ...;        // what the material knows
//   PsWet(s, film, pool, height, porosity, rain);                // optional: rain, puddles, runs
//   return half4(PsShade(s, input.positionCS.xy), 1);            // sun, sky, reflections, lamps, lightning, emission
//
// Units: 1.0 is the luminance of a white card in the open under the evening sky. Lights are given as the luminance they give such a card
// (E / pi), so diffuse light is albedo x light with no pi anywhere. Colours are linear.
// Opaque surfaces return light without haze; the storm composite adds the air in front of them. Transparent ones finish with PsAirlight.
//
// Shadow and depth passes: PsShadowClip(positionWS) gives the clip position for the ShadowCaster pass (no bias there, the receiving side
// has it), TransformWorldToHClip for DepthOnly. Lit.shader shows all three passes.

#include "SurfaceGlobals.hlsl"
#include "PrairieAir.hlsl"
#include "SurfaceBrdf.hlsl"

/// 0..1 threshold that is even over every 3 x 3 and 5 x 5 pixels, for screen-door fades and turned sampling patterns. pixel = SV_Position.xy.
float PsDither(float2 pixel) { return frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))); }

struct PsSurface
{
    float3 positionWS;
    float3 viewWS;          // unit, from the surface toward the eye
    float3 normalWS;        // unit shading normal, with normal map and ripples
    float3 vertexNormalWS;  // unit normal of the mesh itself: horizon fade, shadow offset, runs on walls
    half3  albedo;          // linear base colour (reflection colour where metallic)
    half   metallic;
    half   smoothness;      // perceptual, 0 chalk .. 1 mirror
    half   hidden;          // variance of bumps too small for this pixel (PsHiddenBumps); widens highlights so that nothing sparkles. 0 = none
    half   occlusion;       // 0..1 sky and lamp light that reaches the point; narrows reflections too
    half   cavity;          // 0..1 the share of that which comes from the texture itself: small pits and joints that a low sun does not reach into, 1 = none
    half   reflectance;     // mirror reflection of non-metals straight on: 0.04 ordinary, 0.02 water
    half   cloud;           // 0..1 sun past the storm. Filled per pixel; a vertex shader may work it out with PsCloudShadow and overwrite it
    half   sunVisibility;   // 0..1 extra sun shadow known to the material (inside a crop, under a leaf), 1 = none
    half3  transmission;    // light that comes through a thin sheet lit from behind: leaf, straw, cloth, canvas. 0 = solid
    half   coat;            // 0..1 clear layer on top with its own reflection: lacquer over metallic paint
    half   coatSmoothness;
    half3  emission;        // light given off, same units
};

/// Grey, dry, rough, solid. vertexNormalWS need not be unit length.
PsSurface PsNewSurface(float3 positionWS, float3 vertexNormalWS)
{
    PsSurface s;
    s.positionWS = positionWS; s.viewWS = normalize(_WorldSpaceCameraPos.xyz - positionWS);
    s.vertexNormalWS = s.normalWS = normalize(vertexNormalWS);
    s.albedo = 0.5; s.metallic = 0.0; s.smoothness = 0.25; s.hidden = 0.0; s.occlusion = 1.0; s.cavity = 1.0; s.reflectance = 0.04; s.cloud = PsCloudShadow(positionWS); s.sunVisibility = 1.0;
    s.transmission = 0.0; s.coat = 0.0; s.coatSmoothness = 0.93; s.emission = 0.0;
    return s;
}

#include "SurfaceShadow.hlsl"
#include "SurfaceNear.hlsl"
#include "SurfaceLight.hlsl"
#include "SurfaceWet.hlsl"
#endif
