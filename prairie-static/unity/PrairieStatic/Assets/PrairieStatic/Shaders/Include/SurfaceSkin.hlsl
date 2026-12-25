#ifndef SURFACE_SKIN_INCLUDED
#define SURFACE_SKIN_INCLUDED
// Living skin on top of PrairieLighting.hlsl: red light travels furthest under the surface, so shadow edges turn warm, small bumps soften in
// red first, and thin parts glow when the sun stands behind them. Two mirror lobes, sharp oil over a broad one.

struct PsSkin
{
    float curvature;    // 1 / radius in 1/cm: forehead 0.1, cheek 0.2, nose and fingers 0.7
    float thin;         // 0 thick .. 1 ear rim, nostril wing
    float oil;          // 0 powdered .. 1 forehead in the heat; widens the gap between the two lobes
};

/// Diffuse answer of a round, scattering surface per colour channel; nl may be negative. Area under it equals a Lambert sphere's.
float3 PsSkinDiffuse(float3 nl, float curvature)
{
    float3 w = saturate(curvature * float3(0.62, 0.21, 0.11)), k = 1.0 + w;
    return saturate((nl + w) / (k * k)) * saturate(1.0 + nl * 0.15 * w);
}

/// Colour of light after crossing flesh. thin 1 is an ear rim of 2 mm, 0.5 a nostril wing of 5 mm, 0 a head. Mean free paths of living skin: 3.7, 1.4, 0.7 mm.
float3 PsFlesh(float thin) { float mm = 2.0 / max(thin * thin, 0.01) - 0.4 * thin; return exp(-mm * float3(0.27, 0.73, 1.45)) * smoothstep(0.02, 0.25, thin); }

float3 PsShadeSkin(PsSurface s, PsSkin k, float2 pixel)
{
    PsResponse r = PsRespond(s); float rough = 1.0 - s.smoothness; const float3 soft = float3(0.55, 0.22, 0.08); float3 l = _PsSunDir.xyz;
    float a1 = PsAlpha(saturate(1.0 - rough * 1.25)), a2 = PsAlpha(saturate(1.0 - rough * lerp(0.75, 0.55, k.oil)));
    float shadow = s.cloud * s.sunVisibility * PsSunShadow(s.positionWS, s.vertexNormalWS, pixel);
    float3 sun = _PsSunColor.rgb, nl = lerp(dot(s.normalWS, l).xxx, dot(s.vertexNormalWS, l).xxx, soft);
    // Light leaks a little way into the shadow, red furthest.
    float3 edge = lerp(shadow.xxx, sqrt(max(shadow, 1e-4)).xxx, soft * 0.6);
    float3 ao = pow(max(s.occlusion, 1e-3).xxx, float3(0.62, 0.85, 0.95));
    float3 sky = PsIrradiance(normalize(lerp(s.normalWS, s.vertexNormalWS, 0.4)));
    float3 c = r.diffuse * (sun * edge * PsSkinDiffuse(nl, k.curvature) + sky * ao);
    // Through ears and nostrils.
    float back = saturate(-dot(s.vertexNormalWS, l) * 0.7 + 0.3), into = saturate(-dot(s.viewWS, l));
    c += s.albedo * PsFlesh(k.thin) * (sun * (s.cloud * s.sunVisibility * back * (0.6 + 1.6 * into * into)) + PsIrradiance(-s.vertexNormalWS) * 0.5 * s.occlusion);
    // Mirror lobes.
    float3 h = normalize(l + s.viewWS + 1e-5); float noh = saturate(dot(s.normalWS, h)), nol = saturate(dot(s.normalWS, l)), f = 0.028 + 0.972 * PsPow5(1.0 - saturate(dot(l, h)));
    float lobe = PsGgx(noh, a1) * PsSmithVisibility(nol, r.nov, a1) * 0.7 + PsGgx(noh, a2) * PsSmithVisibility(nol, r.nov, a2) * 0.3;
    c += sun * shadow * (f * lobe * nol);
    c += PsMirrored(s, r);
    float3 d = 0.0, m = 0.0; PsAddLocalLights(s, r, d, m); PsAddFlashes(s, r, d, m);
    return c + d + m + s.emission;
}
#endif
