#ifndef PRAIRIE_AIR_INCLUDED
#define PRAIRIE_AIR_INCLUDED
// What the sky, the storm and the air do to everything else in the scene. Owner: StormRenderer (Game/Rendering/Storm), which sets every
// global below once per frame. Include PsCore.hlsl first.
//
// Units. Scene unit 1.0 = luminance of a white card lying in the open under the evening sky. Irradiance is always given as the luminance it
// gives a white Lambert card (E / pi), so diffuse light is simply albedo * PsIrradiance(n) and albedo * _PsSunColor.rgb * saturate(dot(n, l)).
//
// Everything samples with explicit LOD and is safe in vertex shaders, loops and branches.

TEXTURE2D(_PsEnvTex);         SAMPLER(sampler_PsEnvTex);          // panorama of sky, storm and plain ground, mips blurred for roughness
TEXTURE2D(_PsIrradianceTex);  SAMPLER(sampler_PsIrradianceTex);   // the same convolved with a cosine lobe
TEXTURE2D(_PsCloudShadowTex); SAMPLER(sampler_PsCloudShadowTex);  // r = share of direct sun that reaches this point on the reference height
TEXTURE2D(_PsAirTex);         SAMPLER(sampler_PsAirTex);          // slices of light added (rgb) and passed (a) by air and rain, side by side along x

float4 _PsEnvParams;          // x highest usable mip of _PsEnvTex (0 = not ready), y width, z height
float4 _PsCloudShadowRect;    // world xz to uv: xy scale, zw offset
float4 _PsCloudShadowParams;  // x reference height, y z horizontal shift per metre of height, w 1 when the map is valid
float4 _PsAirParams;          // x slices (0 = not ready), y 1 / nearest distance, z 1 / log2(1 + farthest / nearest), w tile width in texels
float4 _PsAirRight, _PsAirUp, _PsAirForward;   // camera axes; w of right and up = 1 / tan(half field of view)
float4 _PsAirTint;            // rgb extinction per metre relative to the mean one: distance reddens what is behind it

/// Direction to panorama uv. u wraps (0.5 = north, increasing eastward); v spends most of its rows near the horizon, where the light is.
float2 PsEnvUv(float3 dir)
{
    float e = asin(clamp(dir.y, -1.0, 1.0)) * 0.63661977;                         // -1..1 from nadir to zenith
    float flat = abs(dir.x) + abs(dir.z);
    float u = flat > 1e-6 ? atan2(dir.x, dir.z) * 0.15915494 : 0.0;
    return float2(u + 0.5, 0.5 + 0.5 * (e < 0.0 ? -sqrt(-e) : sqrt(e)));
}

/// Inverse of PsEnvUv.
float3 PsEnvDir(float2 uv)
{
    float a = (uv.x - 0.5) * 6.2831853, v = uv.y * 2.0 - 1.0, e = v * abs(v) * 1.5707963, c = cos(e);
    return float3(sin(a) * c, sin(e), cos(a) * c);
}

/// Light arriving from a direction: sky and storm above the horizon, plain ground below. No sun disc.
float3 PsSky(float3 dir)
{
    return SAMPLE_TEXTURE2D_LOD(_PsEnvTex, sampler_PsEnvTex, PsEnvUv(dir), 0.0).rgb;
}

/// Prefiltered light for a mirror direction. smoothness is perceptual (1 - roughness). Multiply by the split-sum Fresnel term.
float3 PsEnvReflection(float3 dir, float smoothness)
{
    float r = saturate(1.0 - smoothness);
    return SAMPLE_TEXTURE2D_LOD(_PsEnvTex, sampler_PsEnvTex, PsEnvUv(dir), r * (1.7 - 0.7 * r) * _PsEnvParams.x).rgb;
}

/// Diffuse light from sky, storm and ground on a surface facing normal, as E / pi. Direct sun is not included.
float3 PsIrradiance(float3 normal)
{
    return SAMPLE_TEXTURE2D_LOD(_PsIrradianceTex, sampler_PsIrradianceTex, PsEnvUv(normal), 0.0).rgb;
}

/// 0..1 share of direct sun left after the storm's clouds and rain, at any height near the ground.
float PsCloudShadow(float3 positionWS)
{
    float2 xz = positionWS.xz + _PsCloudShadowParams.yz * (_PsCloudShadowParams.x - positionWS.y);
    float s = SAMPLE_TEXTURE2D_LOD(_PsCloudShadowTex, sampler_PsCloudShadowTex, xz * _PsCloudShadowRect.xy + _PsCloudShadowRect.zw, 0.0).r;
    return lerp(1.0, s, _PsCloudShadowParams.w);
}

/// Light added by haze and rain between the eye and a point (rgb) and the mean share of light that gets through (a).
float4 PsAir(float3 positionWS)
{
    float3 d = positionWS - _WorldSpaceCameraPos.xyz;
    float n = _PsAirParams.x, depth = max(dot(d, _PsAirForward.xyz), 1e-3);
    if (n < 0.5) return float4(0.0, 0.0, 0.0, 1.0);
    float2 uv = saturate(float2(dot(d, _PsAirRight.xyz) * _PsAirRight.w, dot(d, _PsAirUp.xyz) * _PsAirUp.w) / depth * 0.5 + 0.5);
    float s = saturate(log2(1.0 + length(d) * _PsAirParams.y) * _PsAirParams.z) * n;   // 0 at the eye, k at the far side of slice k-1
    float hi = min(ceil(s), n), lo = hi - 1.0, f = s - lo, edge = 0.5 / _PsAirParams.w;
    uv.x = clamp(uv.x, edge, 1.0 - edge);
    float4 b = SAMPLE_TEXTURE2D_LOD(_PsAirTex, sampler_PsAirTex, float2((uv.x + max(hi - 1.0, 0.0)) / n, uv.y), 0.0), a = float4(0.0, 0.0, 0.0, 1.0);
    if (lo > 0.5) a = SAMPLE_TEXTURE2D_LOD(_PsAirTex, sampler_PsAirTex, float2((uv.x + lo - 1.0) / n, uv.y), 0.0);
    return lerp(a, b, saturate(f));
}

/// Colour of a surface or a transparent thing as seen from the eye through haze and rain. For blended output pass the unpremultiplied colour.
float3 PsAirlight(float3 color, float3 positionWS)
{
    float4 air = PsAir(positionWS);
    return color * air.a * exp(-_PsAirTint.rgb * distance(positionWS, _WorldSpaceCameraPos.xyz)) + air.rgb;
}

#endif
