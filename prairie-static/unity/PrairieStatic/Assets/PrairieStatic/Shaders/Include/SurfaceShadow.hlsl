#ifndef SURFACE_SHADOW_INCLUDED
#define SURFACE_SHADOW_INCLUDED
// Part of PrairieLighting.hlsl: what stands between a point and the sun, from the cascaded shadow map. The sun is half a degree wide, so a
// shadow is sharp at the foot of a pole and a metre soft at the far end of a grain elevator. With the sun this low that is most of what
// makes evening light look like evening light.

float4 _PsSunShadowSet;     // x samples that look for the caster, y samples that soften the edge; 0 and 1 give the plain hardware filter

#define PS_SUN_SPREAD 0.00465   // radius of the blur per metre between caster and receiver: tangent of the disc's angular radius

/// World centre and squared radius of what one cascade covers; radius 0 = not in use.
float4 PsShadowSphere(int i)
{
    return i == 0 ? float4(_CascadeShadowSplitSpheres0.xyz, _CascadeShadowSplitSphereRadii.x) : i == 1 ? float4(_CascadeShadowSplitSpheres1.xyz, _CascadeShadowSplitSphereRadii.y)
         : i == 2 ? float4(_CascadeShadowSplitSpheres2.xyz, _CascadeShadowSplitSphereRadii.z) : float4(_CascadeShadowSplitSpheres3.xyz, _CascadeShadowSplitSphereRadii.w);
}

/// 0..1 sun that gets past nearby objects. pixel = SV_Position.xy, only used to turn the sampling pattern.
float PsSunShadow(float3 positionWS, float3 vertexNormalWS, float2 pixel)
{
    if (_PsSunColor.w < 0.5) return 1.0;                                     // nothing casts now: night, or the whole neighbourhood lies under the storm
    int cascade = 4; [loop] for (int j = 3; j >= 0; j--)                      // the finest map that holds the point and the samples round it
    {
        float4 ball = PsShadowSphere(j); float3 d = positionWS - ball.xyz; if (dot(d, d) < ball.w * 0.94) cascade = j;
    }
    if (cascade > 3) return 1.0;

    // Axes of the light in world space, and how much of the map one metre covers along each.
    float4x4 m = _MainLightWorldToShadow[cascade]; float3 scale = float3(length(m[0].xyz), length(m[1].xyz), length(m[2].xyz)); float3 right = m[0].xyz / scale.x, up = m[1].xyz / scale.y, into = m[2].xyz / scale.z;
    float texel = _MainLightShadowmapSize.x / scale.x, side = dot(vertexNormalWS, _PsSunDir.xyz); float3 n = side < 0.0 ? -vertexNormalWS : vertexNormalWS;
    float3 p = mul(m, float4(positionWS + n * (texel * 1.3 + 0.006), 1.0)).xyz;
    // The receiver is a plane that leans steeply away from this light; compare every sample with the depth of the plane there, not with the depth here.
    float lean = dot(n, into); lean = abs(lean) < 0.045 ? (lean < 0.0 ? -0.045 : 0.045) : lean; float2 plane = -float2(dot(n, right), dot(n, up)) / lean * scale.z;
#if UNITY_REVERSED_Z
    float toward = 1.0;
#else
    float toward = -1.0;
#endif
    float slack = toward * texel * 0.6 * scale.z, turn = PsDither(pixel) * 6.2831853, blur = 0.75 * texel; int looks = (int)_PsSunShadowSet.x, taps = max((int)_PsSunShadowSet.y, 1);
    if (looks > 0)
    {
        float reach = clamp(0.4, 3.0 * texel, 26.0 * texel), found = 0.0, gap = 0.0;
        [loop] for (int i = 0; i < looks && i < 12; i++)
        {
            float2 o; sincos(turn + i * 2.3999632, o.y, o.x); o *= reach * sqrt((i + 0.5) / looks); float2 uv = p.xy + o * scale.xy; float z = p.z + dot(o, plane) + slack;
            float seen = (LOAD_TEXTURE2D_LOD(_MainLightShadowmapTexture, int2(uv * _MainLightShadowmapSize.zw), 0).r - z) * toward; if (seen > 0.0) { found += 1.0; gap += seen; }
        }
        if (found < 0.5) return 1.0; if (found > looks - 0.5) return 0.0; blur = max(gap / found / scale.z * PS_SUN_SPREAD, blur);
    }
    float lit = 0.0;
    [loop] for (int k = 0; k < taps && k < 12; k++)
    {
        float2 o; sincos(turn + 1.1 + k * 2.3999632, o.y, o.x); o *= blur * sqrt((k + 0.5) / taps) * (taps > 1 ? 1.0 : 0.0);
        lit += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(p.xy + o * scale.xy, p.z + dot(o, plane) + slack));
    }
    return lerp(lit / taps, 1.0, GetMainLightShadowFade(positionWS));
}
#endif
