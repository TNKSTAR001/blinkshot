#ifndef SURFACE_LIGHT_INCLUDED
#define SURFACE_LIGHT_INCLUDED
// Part of PrairieLighting.hlsl: the lights and how a PsSurface answers them.

// ------------------------------------------------------------------ small helpers

/// Discards a share of pixels so two detail levels can cross-fade. fade 1 = solid, 0 = gone; negative values take the complementary pixels.
void PsDitherClip(float2 pixel, float fade)
{
    float d = PsDither(pixel) * 0.998 + 0.001;
    clip(fade >= 0.0 ? fade - d : d + fade);
}

/// Normal map texel (stored 0..1, +Y up) to a tangent-space normal that is not normalised: mips shorten it where they hide roughness.
float3 PsNormalMap(float4 texel, float scale) { float3 n = texel.xyz * 2.0 - 1.0; n.xy *= scale; return n; }

/// Tangent to world. tangentWS.w is the handedness.
float3 PsTangentToWorld(float3 normalTS, float3 vertexNormalWS, float4 tangentWS)
{
    float3 b = cross(vertexNormalWS, tangentWS.xyz) * tangentWS.w;
    return normalize(normalTS.x * tangentWS.xyz + normalTS.y * b + max(normalTS.z, 0.05) * vertexNormalWS);
}

/// Variance of the bumps that a shortened normal hides. mapped = PsNormalMap result before normalising. Goes into PsSurface.hidden.
float PsHiddenBumps(float3 mapped) { float l = saturate(length(mapped)); return min((1.0 - l) / max(l, 0.2), 0.3); }

/// The same worked straight into a smoothness, for shaders that do not fill PsSurface.hidden.
float PsFilterSmoothness(float smoothness, float3 mapped)
{
    float r = 1.0 - smoothness, a2 = r * r; a2 *= a2; return 1.0 - sqrt(sqrt(saturate(a2 + PsHiddenBumps(mapped))));
}

/// Clip position in a ShadowCaster pass. Casters behind the near plane are flattened onto it, which matters with the sun this low.
float4 PsShadowClip(float3 positionWS)
{
    float4 p = TransformWorldToHClip(positionWS);
#if UNITY_REVERSED_Z
    p.z = min(p.z, UNITY_NEAR_CLIP_VALUE * p.w);
#else
    p.z = max(p.z, UNITY_NEAR_CLIP_VALUE * p.w);
#endif
    return p;
}

// ------------------------------------------------------------------ sun

/// Light of the sun on a card facing it, after storm, cloud and nearby objects. Direction: _PsSunDir.xyz.
float3 PsSun(float3 positionWS, float3 vertexNormalWS, float2 pixel)
{
    return _PsSunColor.rgb * (PsCloudShadow(positionWS) * PsSunShadow(positionWS, vertexNormalWS, pixel));
}
/// The same for points in the air (smoke, spray, water).
float3 PsSun(float3 positionWS)
{
    return _PsSunColor.rgb * (PsCloudShadow(positionWS) * MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS)));
}

// ------------------------------------------------------------------ surface response

/// Everything about a surface that does not depend on the light.
struct PsResponse
{
    float3 diffuse, f0, mirror;   // diffuse colour, mirror colour straight on, share of an even surrounding that is mirrored
    float3 gain;                  // light the single-bounce lobe loses between facets, given back
    float  alpha, rough, nov, sigma;
};

PsResponse PsRespond(PsSurface s)
{
    PsResponse r; float a = PsAlpha(s.smoothness), rough; r.alpha = s.hidden > 0.0 ? sqrt(min(a * a + s.hidden, 1.0)) : a; r.rough = rough = sqrt(r.alpha); r.nov = max(abs(dot(s.normalWS, s.viewWS)), 0.02);
    r.f0 = lerp(s.reflectance.xxx, s.albedo, s.metallic);
    float2 e = PsMirrorShare(r.nov, rough);
    r.gain = 1.0 + r.f0 * (1.0 / max(e.x + e.y, 0.2) - 1.0);
    r.mirror = saturate((r.f0 * e.x + saturate(r.f0.g * 50.0) * e.y) * r.gain);
    r.diffuse = s.albedo * (1.0 - s.metallic) * (1.0 - max(r.mirror.r, max(r.mirror.g, r.mirror.b)));
    r.sigma = rough * rough * 0.6;
    return r;
}

/// Adds one light. light = brightness of a white card facing it, already shadowed. l unit vector toward it.
void PsAddLight(PsSurface s, PsResponse r, float3 l, float3 light, float wrap, inout float3 diffuse, inout float3 specular)
{
    float nl = dot(s.normalWS, l), nol = saturate(nl), lov = dot(l, s.viewWS);
    float3 h = normalize(l + s.viewWS + 1e-5); float noh = saturate(dot(s.normalWS, h)), loh = saturate(dot(l, h));
    float lit = wrap > 0.0 ? saturate((nl + wrap) / ((1.0 + wrap) * (1.0 + wrap))) : PsRoughDiffuse(nol, r.nov, lov, r.sigma);
    diffuse += r.diffuse * light * lit;
    float3 f = r.f0 + (saturate(r.f0.g * 50.0) - r.f0) * PsPow5(1.0 - loh);
    specular += light * r.gain * f * min(PsGgx(noh, r.alpha) * PsSmithVisibility(nol, r.nov, r.alpha) * nol, 2000.0);
}

/// Light through a thin sheet: strongest looking into the light.
float3 PsThrough(PsSurface s, float3 l, float3 light)
{
    float back = saturate(-dot(s.normalWS, l) * 0.6 + 0.4), into = saturate(-dot(s.viewWS, l));
    return s.transmission * light * (back * (0.5 + 1.5 * into * into * into));
}

/// Lamps, fires and arcs, diffuse and mirrored.
void PsAddLocalLights(PsSurface s, PsResponse r, inout float3 diffuse, inout float3 specular)
{
    int n = min(_PsLightCount, PS_MAX_LIGHTS);
    for (int i = 0; i < n; i++)
    {
        float3 d = _PsLightPosRange[i].xyz - s.positionWS; float dd = dot(d, d), range = _PsLightPosRange[i].w;
        float w = saturate(1.0 - (dd * dd) / (range * range * range * range));
        if (w <= 0.0) continue;
        float3 l = d * rsqrt(max(dd, 1e-4)); float4 dir = _PsLightDirOuter[i]; float3 color = _PsLightColorInner[i].rgb;
        float cone = saturate((dot(-l, dir.xyz) - dir.w) / max(_PsLightColorInner[i].w - dir.w, 1e-3));
        if (dir.w > -1.5) color *= cone * cone;
        float3 light = color * (w * w / max(dd, 0.01));
        PsAddLight(s, r, l, light * lerp(1.0, s.occlusion, 0.5), 0.0, diffuse, specular);
        diffuse += PsThrough(s, l, light);
    }
}

/// Lightning. Reaches kilometres and lights whole clouds, so it wraps round things and casts no hard shadow.
void PsAddFlashes(PsSurface s, PsResponse r, inout float3 diffuse, inout float3 specular)
{
    int n = min(_PsFlashCount, PS_MAX_FLASHES);
    for (int i = 0; i < n; i++)
    {
        float3 d = _PsFlashPosRange[i].xyz - s.positionWS; float dd = max(dot(d, d), 900.0), reach = _PsFlashPosRange[i].w;
        float w = saturate(1.0 - dd / (reach * reach)); float3 light = _PsFlashColor[i].rgb * (w * w * 1e6 / dd);
        PsAddLight(s, r, normalize(d), light * s.occlusion, 0.35, diffuse, specular);
        diffuse += PsThrough(s, normalize(d), light);
    }
}

/// Lamps only, both parts together.
float3 PsLocalLights(PsSurface s) { float3 d = 0.0, m = 0.0; PsAddLocalLights(s, PsRespond(s), d, m); return d + m; }
/// Lightning only, both parts together.
float3 PsFlashes(PsSurface s) { float3 d = 0.0, m = 0.0; PsAddFlashes(s, PsRespond(s), d, m); return d + m; }

/// Ambient occlusion with the light that bounces inside the crevice: what is blocked meets the same material again and again, so pale things stay
/// lighter and coloured ones grow more coloured. Closed form of ao (1 + q + q^2 + ...) with q = colour x blocked share; 0.85 for what escapes sideways.
float3 PsBounceOcclusion(float ao, float3 albedo) { return ao / (1.0 - 0.85 * albedo * (1.0 - ao)); }

/// Occlusion read as a round opening of the crevice: cosine of its half angle.
float PsOpening(float ao) { return sqrt(saturate(1.0 - ao)); }

/// Share of a reflection that gets out of the same crevice. A sharp one does or does not; a blurred one follows the ambient.
float PsMirrorOcclusion(float ao, float outward, float roughness)
{
    return lerp(saturate((outward - PsOpening(ao)) * 4.0 + 1.0) * saturate(ao * 3.0), ao, roughness);
}

/// Sun reaching the bottom of the small pits of a texture.
float PsPitSun(float cavity, float nol) { return saturate((nol - PsOpening(cavity)) * 2.2 + 1.0); }

/// Mirror image of the surroundings. Bumps must not reflect what lies behind the mesh.
float3 PsMirrored(PsSurface s, PsResponse r)
{
    float3 m = reflect(-s.viewWS, s.normalWS); float outward = dot(m, s.vertexNormalWS), horizon = saturate(1.0 + 1.3 * outward);
    // Looking along a surface one sees its crests, and they see the horizon: the pits of the texture stop counting there, real obstacles do not.
    float large = saturate(s.occlusion / max(s.cavity, 0.05)), open = PsMirrorOcclusion(large, saturate(outward), r.rough) * lerp(1.0, PsMirrorOcclusion(s.cavity, 1.0, r.rough), saturate(r.nov * 2.2));
    return PsEnvReflection(m, 1.0 - r.rough) * r.mirror * (horizon * horizon * open);
}

/// Complete lighting in two parts, for surfaces that fade one and not the other: glass = specular + diffuse * alpha.
void PsShadeParts(PsSurface s, float2 pixel, out float3 diffuse, out float3 specular)
{
    PsResponse r = PsRespond(s); s.occlusion *= PsNearShade(s.positionWS);
    // Sky: a hidden point sees what is left of the sky roughly along the mesh normal, not along the bump.
    float3 open = normalize(lerp(s.vertexNormalWS + float3(0.0, 0.3, 0.0), s.normalWS, saturate(s.occlusion * 1.2)));
    diffuse = r.diffuse * PsIrradiance(open) * PsBounceOcclusion(s.occlusion, r.diffuse); specular = PsMirrored(s, r);
    // Wet or polished ground also mirrors what stands on it.
    float level = saturate(s.vertexNormalWS.y * 12.0 - 11.0) * saturate(3.0 - r.alpha * 10.0);
    [branch] if (level > 0.0 && _PsNearParams.y > 0.5)
    {
        float3 n = normalize(lerp(s.vertexNormalWS, s.normalWS, saturate(s.smoothness * 5.0 - 4.0))); float4 near = PsNearMirror(s.positionWS, reflect(-s.viewWS, n), r.alpha, pixel); specular = lerp(specular, near.rgb * r.mirror, near.a * level);
    }
    // Sun: cloud, nearby things, and the small pits of the surface itself.
    float3 sun = _PsSunColor.rgb * (s.cloud * s.sunVisibility); float through = s.transmission.r + s.transmission.g + s.transmission.b;
    [branch] if (sun.r > 1e-4 && (dot(s.vertexNormalWS, _PsSunDir.xyz) > -0.05 || through > 0.0)) sun *= PsSunShadow(s.positionWS, s.vertexNormalWS, pixel); else sun = 0.0;
    PsAddLight(s, r, _PsSunDir.xyz, sun * PsPitSun(s.cavity, saturate(dot(s.normalWS, _PsSunDir.xyz))), 0.0, diffuse, specular);
    [branch] if (through > 0.0) diffuse += PsThrough(s, _PsSunDir.xyz, sun) + s.transmission * PsIrradiance(-s.normalWS) * s.occlusion * 0.5;
    PsAddLocalLights(s, r, diffuse, specular);
    PsAddFlashes(s, r, diffuse, specular);
    // Lacquer: a smooth clear skin that follows the mesh, not the bumps. What it mirrors no longer reaches the paint below, on the way in and out.
    [branch] if (s.coat > 0.004)
    {
        PsSurface c = s; c.normalWS = normalize(lerp(s.vertexNormalWS, s.normalWS, 0.15)); c.hidden = 0.0; c.albedo = 0.0; c.metallic = 0.0; c.smoothness = s.coatSmoothness; c.reflectance = 0.04; c.transmission = 0.0;
        PsResponse k = PsRespond(c); float3 none = 0.0, top = PsMirrored(c, k); PsAddLight(c, k, _PsSunDir.xyz, sun, 0.0, none, top); PsAddLocalLights(c, k, none, top); PsAddFlashes(c, k, none, top);
        float left = 1.0 - s.coat * k.mirror.g; diffuse *= left * left; specular = specular * (left * left) + top * s.coat;
    }
}

/// Light leaving the surface toward the eye. pixel = SV_Position.xy.
float3 PsShade(PsSurface s, float2 pixel)
{
    float3 diffuse, specular; PsShadeParts(s, pixel, diffuse, specular);
    return diffuse + specular + s.emission;
}

/// Cheaper: no reflections. For grass, crops, leaves and anything far away.
float3 PsShadeMatte(PsSurface s, float2 pixel)
{
    float3 sun = _PsSunColor.rgb * (s.cloud * s.sunVisibility); float nol = saturate(dot(s.normalWS, _PsSunDir.xyz));
    [branch] if (sun.r > 1e-4) sun *= PsSunShadow(s.positionWS, s.vertexNormalWS, pixel);
    float3 light = PsIrradiance(s.normalWS) * s.occlusion + sun * nol, c = s.albedo * light + PsThrough(s, _PsSunDir.xyz, sun) + s.emission;
    int n = min(_PsFlashCount, PS_MAX_FLASHES);
    for (int i = 0; i < n; i++) { float3 d = _PsFlashPosRange[i].xyz - s.positionWS; float dd = max(dot(d, d), 900.0); c += s.albedo * _PsFlashColor[i].rgb * (saturate(0.5 + 0.5 * dot(s.normalWS, normalize(d))) * 1e6 / dd); }
    return c;
}

/// Smoke, dust, steam and spray: light scattered by a loose puff. forward 0 = even, 0.8 = glows when it stands before the sun.
float3 PsShadePuff(float3 positionWS, float3 viewWS, float3 albedo, float forward)
{
    float g2 = forward * forward, c = -dot(viewWS, _PsSunDir.xyz), phase = (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * forward * c, 1e-3), 1.5);
    float3 light = 0.5 * (PsIrradiance(float3(0.0, 1.0, 0.0)) + PsIrradiance(viewWS)) + PsSun(positionWS) * (0.25 * min(phase, 12.0));
    int n = min(_PsLightCount, PS_MAX_LIGHTS);
    for (int i = 0; i < n; i++)
    {
        float3 d = _PsLightPosRange[i].xyz - positionWS; float dd = dot(d, d), range = _PsLightPosRange[i].w, w = saturate(1.0 - (dd * dd) / (range * range * range * range)); if (w <= 0.0) continue;
        float4 dir = _PsLightDirOuter[i]; float cone = dir.w > -1.5 ? saturate((dot(-d, dir.xyz) * rsqrt(max(dd, 1e-4)) - dir.w) / max(_PsLightColorInner[i].w - dir.w, 1e-3)) : 1.0;
        light += _PsLightColorInner[i].rgb * (0.25 * cone * cone * w * w / max(dd, 0.25));
    }
    int m = min(_PsFlashCount, PS_MAX_FLASHES);
    for (int k = 0; k < m; k++) { float3 d = _PsFlashPosRange[k].xyz - positionWS; light += _PsFlashColor[k].rgb * (0.5e6 / max(dot(d, d), 900.0)); }
    return albedo * light;
}
#endif
