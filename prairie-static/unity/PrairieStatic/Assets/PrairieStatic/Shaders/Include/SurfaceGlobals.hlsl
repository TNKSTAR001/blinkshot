#ifndef SURFACE_GLOBALS_INCLUDED
#define SURFACE_GLOBALS_INCLUDED
// Shader side of Game/Rendering/PsGlobals.cs for the globals that belong to FrameLighting and LightField. Sky, cloud shadow and air are
// declared in PrairieAir.hlsl; wind, ground and damage in PrairieWind.hlsl. Include PsCore.hlsl first.

float4 _PsTime;          // x simulation time mod 3600 s, y simulated seconds this frame, z real time mod 3600 s, w frame index mod 1024
float4 _PsSunDir;        // xyz unit vector toward the sun, w 0..1 share of the disc above the horizon
float4 _PsSunColor;      // rgb light of the sun on a card facing it (E / pi), before cloud and shadow; w 1 = its shadow map is being drawn
float4 _PsLocalWeather;  // at the camera: x rain mm/h, y hail mm/h, z dust g/m3, w temperature minus dew point K

#define PS_MAX_LIGHTS 16
#define PS_MAX_FLASHES 4
int    _PsLightCount;
float4 _PsLightPosRange[PS_MAX_LIGHTS];    // xyz position, w range m
float4 _PsLightColorInner[PS_MAX_LIGHTS];  // rgb light on a card 1 m away, w cosine of the inner half angle
float4 _PsLightDirOuter[PS_MAX_LIGHTS];    // xyz spot direction, w cosine of the outer half angle, -2 for a point light
int    _PsFlashCount;
float4 _PsFlashPosRange[PS_MAX_FLASHES];   // xyz position, w reach m
float4 _PsFlashColor[PS_MAX_FLASHES];      // rgb light on a card 1 km away

#endif
