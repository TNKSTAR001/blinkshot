#ifndef STORM_SKY_INCLUDED
#define STORM_SKY_INCLUDED
// Clear-air scattering: Rayleigh, haze with some lofted soil, ozone. Heights and distances in this file are in kilometres because the planet's
// radius in metres does not fit a 32-bit float well enough near the ground. Tables come from SkyTables.cs, which uses the same formulas.
#include "StormCommon.hlsl"

TEXTURE2D(_PsSkyTransTex); SAMPLER(sampler_PsSkyTransTex);   // sunlight left after crossing the air: x cosine to the zenith, y height
TEXTURE2D(_PsSkyMultiTex); SAMPLER(sampler_PsSkyMultiTex);   // light scattered more than once per unit of sunlight: x cosine of the sun, y height
TEXTURE2D(_PsSkyViewTex);  SAMPLER(sampler_PsSkyViewTex);    // clear sky seen from the ground, x azimuth from the sun, y elevation

float4 _PsSunDirection;    // xyz toward the sun, w share of the disc above the horizon
float4 _PsSunRadiant;      // rgb solar irradiance above the air in scene units: a white card facing it would show rgb / pi. w cosine of the disc's angular radius
float4 _PsSkyRayleigh;     // rgb scattering per km at the ground, w scale height km
float4 _PsSkyHaze;         // rgb scattering per km at the ground, w scale height km
float4 _PsSkyHazeLoss;     // rgb absorption per km at the ground, w phase asymmetry
float4 _PsSkyOzone;        // rgb absorption per km at the layer's centre
float4 _PsSkySunDepth[3];  // optical depth toward the sun from the ground: rayleigh, haze, ozone. Good to a few per cent below 14 km for one sun height
float4 _PsSkyGround;       // rgb albedo of the plain

#define SKY_R 6371.0
#define SKY_TOP 100.0

float SkyDistanceToTop(float h, float mu) { float rm = (SKY_R + h) * mu; return -rm + sqrt(max(0.0, rm * rm + (SKY_TOP - h) * (2.0 * SKY_R + SKY_TOP + h))); }
float SkyDistanceToGround(float h, float mu) { float rm = (SKY_R + h) * mu, disc = rm * rm - h * (2.0 * SKY_R + h); return mu < 0.0 && disc >= 0.0 ? -rm - sqrt(disc) : -1.0; }
float SkyHeightAt(float h, float mu, float d) { float r = SKY_R + h, q = d * (d + 2.0 * r * mu); return max(0.0, (q + h * (2.0 * SKY_R + h)) / (SKY_R + sqrt(max(0.0, r * r + q)))); }

void SkyMedium(float h, out float3 rayleigh, out float3 haze, out float3 extinction)
{
    float m = exp(-h / _PsSkyHaze.w); rayleigh = _PsSkyRayleigh.rgb * exp(-h / _PsSkyRayleigh.w); haze = _PsSkyHaze.rgb * m;
    extinction = rayleigh + haze + _PsSkyHazeLoss.rgb * m + _PsSkyOzone.rgb * max(0.0, 1.0 - abs(h - 25.0) / 15.0);
}
float SkyPhaseRayleigh(float c) { return 0.0596831 * (1.0 + c * c); }
/// Cornette-Shanks lobe for haze.
float SkyPhaseHaze(float c) { float g = _PsSkyHazeLoss.w, g2 = g * g, d = max(1e-4, 1.0 + g2 - 2.0 * g * c); return 0.1193662 * (1.0 - g2) / (2.0 + g2) * (1.0 + c * c) / (d * sqrt(d)); }

/// Sunlight reaching a height, as a share of what arrives above the air. mu is the cosine between the local vertical and the sun.
float3 SkySunTransmittance(float h, float mu)
{
    float horizon = -sqrt(max(0.0, h * (2.0 * SKY_R + h))) / (SKY_R + h), above = saturate((mu - horizon) * 53.8 + 0.5);
    float2 uv = float2(sqrt(saturate((max(mu, horizon + 1e-3) + 0.15) / 1.15)), sqrt(saturate(h / SKY_TOP)));
    return SAMPLE_TEXTURE2D_LOD(_PsSkyTransTex, sampler_PsSkyTransTex, uv * float2(127.0 / 128.0, 31.0 / 32.0) + float2(0.5 / 128.0, 0.5 / 32.0), 0.0).rgb * above;
}
float3 SkyMultiple(float h, float mu)
{
    float2 uv = float2(saturate((mu + 0.25) / 1.25), sqrt(saturate(h / 40.0)));
    return SAMPLE_TEXTURE2D_LOD(_PsSkyMultiTex, sampler_PsSkyMultiTex, uv * float2(31.0 / 32.0, 15.0 / 16.0) + float2(0.5 / 32.0, 0.5 / 16.0), 0.0).rgb;
}
/// The same for points of the storm, without a table: three exponentials fitted for the present height of the sun.
float3 SkySunAt(float hKm) { return exp(-_PsSkySunDepth[0].rgb * exp(-hKm / _PsSkyRayleigh.w) - _PsSkySunDepth[1].rgb * exp(-hKm / _PsSkyHaze.w) - _PsSkySunDepth[2].rgb); }

/// Clear-sky radiance along a direction from height h (km), and what is left of the light behind the air.
float3 SkyIntegrate(float h, float3 dir, int steps, out float3 through, out bool ground)
{
    float mu = dir.y, dg = SkyDistanceToGround(h, mu), c = dot(dir, _PsSunDirection.xyz), pr = SkyPhaseRayleigh(c), pm = SkyPhaseHaze(c); ground = dg > 0.0;
    float far = ground ? dg : SkyDistanceToTop(h, mu), t0 = 0.0; float3 sum = 0.0; through = 1.0;
    [loop] for (int i = 0; i < steps; i++)
    {
        float t1 = far * Sqr((i + 1.0) / steps), t = 0.5 * (t0 + t1), hh = SkyHeightAt(h, mu, t), ms = ((SKY_R + h) * _PsSunDirection.y + t * c) / (SKY_R + hh); float3 r, m, e;
        SkyMedium(hh, r, m, e); float3 s = exp(-e * (t1 - t0));
        sum += (SkySunTransmittance(hh, ms) * (r * pr + m * pm) + SkyMultiple(hh, ms) * (r + m)) * through * (1.0 - s) / max(e, 1e-9); through *= s; t0 = t1;
    }
    return sum * _PsSunRadiant.rgb;
}

/// The sky-view table keeps most rows near the horizon and most columns near the sun.
float2 SkyViewUv(float3 dir)
{
    float e = asin(clamp(dir.y, -1.0, 1.0)) * 0.63661977; float2 s = _PsSunDirection.xz, d = dir.xz; float l = sqrt(dot(s, s) * dot(d, d));
    float a = l > 1e-7 ? acos(clamp(dot(s, d) / l, -1.0, 1.0)) * 0.31830989 : 0.0;
    return float2(sqrt(a) * (127.0 / 128.0) + 0.5 / 128.0, 0.5 + 0.5 * (e < 0.0 ? -sqrt(-e) : sqrt(e)));
}
float3 SkyViewDir(float2 uv)
{
    float a = Sqr(saturate((uv.x - 0.5 / 128.0) * (128.0 / 127.0))) * PS_PI, v = uv.y * 2.0 - 1.0, e = v * abs(v) * 1.5707963, ce = cos(e); float2 s = normalize(_PsSunDirection.xz + float2(1e-6, 0.0));
    float2 h = Turn2(s, float2(cos(a), sin(a))); return float3(h.x * ce, sin(e), h.y * ce);
}
float3 SkyClear(float3 dir) { return SAMPLE_TEXTURE2D_LOD(_PsSkyViewTex, sampler_PsSkyViewTex, SkyViewUv(dir), 0.0).rgb; }

/// The disc itself, darkened toward the limb. Limited so that one pixel cannot flood the bloom.
float3 SkySunDisc(float3 dir)
{
    float c = dot(dir, _PsSunDirection.xyz), x = saturate((c - _PsSunRadiant.w) / (1.0 - _PsSunRadiant.w)); if (x <= 0.0) return 0.0;
    float3 limb = pow(max(x, 1e-3), float3(0.26, 0.30, 0.42)); return min(_PsSunRadiant.rgb * SkySunAt(0.0) * limb * 2200.0, 900.0) * smoothstep(0.0, 0.06, x);
}
#endif
