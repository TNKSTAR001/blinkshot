#ifndef SURFACE_BRDF_INCLUDED
#define SURFACE_BRDF_INCLUDED
// Reflectance math with no scene inputs, so the numeric tests can run it on its own. Lights are given as the brightness of a white card
// facing them (E / pi), therefore every lobe here already carries the factor pi and the diffuse lobe of a white card is 1.

#define PS_PI 3.14159265
#define PS_MIN_ALPHA 0.0045   // keeps the sun's mirror image finite; about as wide as the disc itself

float PsPow5(float x) { float x2 = x * x; return x2 * x2 * x; }
float PsLuminance(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

/// Perceptual smoothness to GGX alpha.
float PsAlpha(float smoothness) { float r = 1.0 - smoothness; return max(r * r, PS_MIN_ALPHA); }

/// Share of an even surrounding that a GGX surface mirrors in one bounce: x scales F0, y is added at the edge (Fresnel). x + y is what a perfect
/// mirror metal would return; the rest is lost between facets and given back by the callers. Fitted to a numerical integration with height-correlated
/// Smith shadowing, mean error 0.009 (Labs/Look checks it).
float2 PsMirrorShare(float nov, float roughness)
{
    float a = roughness * roughness, a2 = a * a, lost = a2 * nov * ((4.4885 * a + 5.5517) * a + 0.8007) / (nov * (nov * nov + 9.91 * a2) + 4.4416 * a2 * a + 1e-6);
    float edge = PsPow5(1.0 - nov) / (1.0 + a * (14.85 * exp2(-11.6 * nov) + 21.5 * a));
    return float2(1.0 - lost - edge, edge);
}

/// GGX distribution, times pi.
float PsGgx(float noh, float alpha)
{
    float a2 = alpha * alpha, d = (noh * a2 - noh) * noh + 1.0;
    return a2 / (d * d);
}

/// Height-correlated Smith visibility, close linear form. Includes the 1 / (4 nol nov).
float PsSmithVisibility(float nol, float nov, float alpha)
{
    return 0.5 / max(lerp(2.0 * nol * nov, nol + nov, alpha), 1e-4);
}

/// Rough diffuse (Oren-Nayar in the energy-keeping form that needs no trigonometry). sigma 0 is Lambert. Includes nol.
/// Dry soil, plaster and asphalt look flatter and brighter with the sun behind the eye than Lambert says; low sun makes that obvious.
float PsRoughDiffuse(float nol, float nov, float lov, float sigma)
{
    float s = lov - nol * nov, t = s > 0.0 ? max(max(nol, nov), 1e-3) : 1.0;
    float a = 1.0 / (1.0 + 0.2877934 * sigma);
    return nol * a * (1.0 + sigma * s / t);
}
#endif
