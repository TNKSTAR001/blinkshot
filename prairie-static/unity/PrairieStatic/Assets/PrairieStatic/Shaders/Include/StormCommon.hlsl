#ifndef STORM_COMMON_INCLUDED
#define STORM_COMMON_INCLUDED
// Shared by every storm and sky pass: camera rays, clock and small helpers. Lengths in metres, angles in radians.
#include "PsCore.hlsl"

float4 _PsStormTime;       // x simulation time modulo 3600 s, y simulated seconds this frame, z jitter 0..1 for this frame, w frame index modulo 64
float4 _PsRayOrigin;       // xyz eye, w 1 / (2 * earth radius) with standard refraction
float4 _PsRayRight, _PsRayUp, _PsRayForward;   // forward has length 1; right and up are scaled by the tangent of the half field of view
float4 _PsStormTexel;      // xy 1 / size of the target being drawn, zw size

#define PS_PI 3.14159265
#define PS_TAU 6.2831853

/// Texture coordinate of a screen-aligned target to -1..1 with +y up.
float2 PsNdc(float2 uv)
{
    float2 n = uv * 2.0 - 1.0;
#if UNITY_UV_STARTS_AT_TOP
    n.y = -n.y;
#endif
    return n;
}
float2 PsNdcToUv(float2 n)
{
#if UNITY_UV_STARTS_AT_TOP
    n.y = -n.y;
#endif
    return n * 0.5 + 0.5;
}

/// Unnormalised view ray: its length is the ratio of distance to eye depth.
float3 PsRay(float2 uv) { float2 n = PsNdc(uv); return _PsRayForward.xyz + _PsRayRight.xyz * n.x + _PsRayUp.xyz * n.y; }

float Sqr(float x) { return x * x; }
float Ramp01(float x, float a, float b) { return saturate((x - a) / (b - a)); }
float BlendMin(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }
float BlendMax(float a, float b, float k) { return -BlendMin(-a, -b, k); }
float LumaOf(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

/// Interleaved gradient noise (Jimenez 2014): neighbouring pixels differ, so a small blur or a few frames average it away.
float PsDitherPattern(float2 pixel) { return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))); }

float2 Turn2(float2 v, float2 cs) { return float2(v.x * cs.x - v.y * cs.y, v.x * cs.y + v.y * cs.x); }
#endif
