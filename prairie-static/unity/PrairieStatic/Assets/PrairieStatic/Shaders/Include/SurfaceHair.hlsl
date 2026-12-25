#ifndef SURFACE_HAIR_INCLUDED
#define SURFACE_HAIR_INCLUDED
// Hair and beard cards on top of PrairieLighting.hlsl. A strand mirrors light into a cone round itself, twice: once off the outside (white,
// tilted toward the tip) and once off the inside of the far wall (hair coloured, broader, tilted toward the root); and it lets light straight
// through, which is the glow round a head that stands before the sun.

struct PsHair
{
    float3 strandWS;    // unit, root to tip
    float  shift;       // -0.5..0.5 small random tilt per strand
    float  thickness;   // 0 loose edge strands .. 1 deep inside the hair
};

float PsStrand(float3 t, float3 n, float shift, float3 h, float exponent)
{
    float3 b = normalize(t + n * shift); float th = dot(b, h), s2 = saturate(1.0 - th * th);
    return saturate(th + 1.0) * pow(max(s2, 1e-4), exponent * 0.5) * sqrt(exponent * 0.16 + 0.32);
}

void PsAddHairLight(PsSurface s, PsHair k, float3 l, float3 light, inout float3 c)
{
    float nl = dot(s.normalWS, l), lv = dot(l, s.viewWS), tl = dot(k.strandWS, l); float3 h = normalize(l + s.viewWS + 1e-5);
    float body = sqrt(saturate(1.0 - tl * tl)) * saturate(nl * 0.65 + 0.35) * lerp(1.0, 0.55, k.thickness), e = exp2(2.0 + 7.0 * s.smoothness);
    float first = PsStrand(k.strandWS, s.normalWS, 0.10 + k.shift * 0.25, h, e), second = PsStrand(k.strandWS, s.normalWS, -0.16 + k.shift * 0.35, h, e * 0.3);
    float edge = 0.046 + 0.954 * PsPow5(1.0 - saturate(dot(l, h))), into = saturate(-lv), face = saturate(nl * 0.8 + 0.35);
    c += light * (s.albedo * body * 0.8 + (edge * first + sqrt(s.albedo) * s.albedo * second * 0.55) * face);
    c += light * sqrt(s.albedo) * (PsPow5(into) * into * into * 2.6 * (1.0 - 0.85 * k.thickness));
}

float3 PsShadeHair(PsSurface s, PsHair k, float2 pixel)
{
    float3 c = 0.0, sun = _PsSunColor.rgb * (s.cloud * s.sunVisibility * PsSunShadow(s.positionWS, s.vertexNormalWS, pixel));
    PsAddHairLight(s, k, _PsSunDir.xyz, sun * lerp(1.0, s.occlusion, 0.6), c);
    // Sky: the fibre sees a ring of it, not a hemisphere, so blur between the normal and the eye.
    float3 toward = normalize(s.normalWS + s.viewWS * 0.35), across = normalize(toward - k.strandWS * dot(toward, k.strandWS));
    c += s.albedo * PsIrradiance(across) * s.occlusion;
    float3 mirrored = reflect(-s.viewWS, normalize(lerp(across, s.normalWS, 0.5)));
    c += PsEnvReflection(mirrored, s.smoothness * 0.75) * (0.046 + 0.35 * s.albedo) * (0.55 * s.occlusion * s.occlusion);
    int n = min(_PsLightCount, PS_MAX_LIGHTS);
    for (int i = 0; i < n; i++)
    {
        float3 d = _PsLightPosRange[i].xyz - s.positionWS; float dd = dot(d, d), range = _PsLightPosRange[i].w, w = saturate(1.0 - (dd * dd) / (range * range * range * range)); if (w <= 0.0) continue;
        float3 l = d * rsqrt(max(dd, 1e-4)); float4 dir = _PsLightDirOuter[i]; float cone = dir.w > -1.5 ? saturate((dot(-l, dir.xyz) - dir.w) / max(_PsLightColorInner[i].w - dir.w, 1e-3)) : 1.0;
        PsAddHairLight(s, k, l, _PsLightColorInner[i].rgb * (cone * cone * w * w / max(dd, 0.01)), c);
    }
    int m = min(_PsFlashCount, PS_MAX_FLASHES);
    for (int j = 0; j < m; j++) { float3 d = _PsFlashPosRange[j].xyz - s.positionWS; float dd = max(dot(d, d), 900.0); PsAddHairLight(s, k, normalize(d), _PsFlashColor[j].rgb * (s.occlusion * 1e6 / dd), c); }
    return c + s.emission;
}
#endif
