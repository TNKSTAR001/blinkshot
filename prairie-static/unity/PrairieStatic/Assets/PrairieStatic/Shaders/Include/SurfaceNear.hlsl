#ifndef SURFACE_NEAR_INCLUDED
#define SURFACE_NEAR_INCLUDED
// Part of PrairieLighting.hlsl: what the previous picture of this camera knows about things close to a point. Drawn by PostNear.shader, bound by
// NearField.cs. Nothing here is needed for a correct picture: without it wet ground mirrors only the sky, and creases are lighter.

float4x4 _PsNearMatrix;     // world to that picture: xy / w * 0.5 + 0.5 is the texture coordinate, w metres along its view axis
float4 _PsNearParams;       // x 1 = there is one, y steps along a mirrored ray, 0 = none, z texels that 1 m covers 1 m away, w 1 = the camera moves fast
float4 _PsNearTexel;        // xy 1 / size, zw size
TEXTURE2D(_PsNearTex);      // rgb light, a metres along the view axis (60000 = sky); mips blur the light
TEXTURE2D(_PsNearShadeTex); // r 0..1 light from the surroundings that gets past the neighbours, g metres along the view axis

/// 0..1 sky light left where other things stand close.
float PsNearShade(float3 positionWS)
{
    if (_PsNearParams.x < 0.5) return 1.0;
    float4 c = mul(_PsNearMatrix, float4(positionWS, 1.0)); if (c.w < 0.05) return 1.0;
    float2 uv = c.xy / c.w * 0.5 + 0.5, s = SAMPLE_TEXTURE2D_LOD(_PsNearShadeTex, sampler_LinearClamp, uv, 0.0).rg; float miss = abs(s.g - c.w), room = 0.03 * c.w + 0.05;
    if (_PsNearParams.w > 0.5)
    {
        // Inside a moving cab nothing stands where it stood: take the same place in the picture if its distance fits better.
        float4 h = mul(UNITY_MATRIX_VP, float4(positionWS, 1.0)); float2 v = h.xy / h.w * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
        if (_ProjectionParams.x < 0.0) v.y = 1.0 - v.y;
#endif
        float2 q = SAMPLE_TEXTURE2D_LOD(_PsNearShadeTex, sampler_LinearClamp, v, 0.0).rg; float other = abs(q.g - h.w); if (other < miss) { s = q; miss = other; uv = v; }
    }
    float2 edge = saturate((0.5 - abs(uv - 0.5)) * 25.0); return lerp(1.0, s.r, saturate(2.0 - miss / room) * edge.x * edge.y);
}

/// Follows a ray that leaves nearly flat ground until it meets something in that picture. rgb light found there, a how sure.
/// alpha is the width of the highlight (PsResponse.alpha), pixel = SV_Position.xy.
float4 PsNearMirror(float3 positionWS, float3 direction, float alpha, float2 pixel)
{
    int steps = (int)_PsNearParams.y; if (_PsNearParams.x < 0.5 || steps < 1) return 0.0;
    float4 a = mul(_PsNearMatrix, float4(positionWS, 1.0)), b = mul(_PsNearMatrix, float4(direction, 0.0)); if (a.w < 0.1 || b.w < 0.05) return 0.0;      // comes back toward the eye
    // Equal steps on the picture from the foot of the ray to the place where it meets the sky. At share s of that way it is a.w / (1 - s) metres off.
    float2 foot = a.xy / a.w * 0.5 + 0.5, sky = b.xy / b.w * 0.5 + 0.5; float turn = PsDither(pixel), last = 0.0, before = a.w, met = 1.0;
    [loop] for (int i = 0; i < steps && i < 16; i++)
    {
        float s = (i + 0.7 + 0.3 * turn) / steps, far = a.w / max(1.0 - s, 0.002); float2 uv = lerp(foot, sky, s); if (abs(uv.x - 0.5) > 0.5 || abs(uv.y - 0.5) > 0.5) break;
        float behind = far - SAMPLE_TEXTURE2D_LOD(_PsNearTex, sampler_PointClamp, uv, 0.0).a;
        if (behind > 0.01 * far && behind < (far - before) * 1.2 + 0.02 * far + 2.5)      // things are taken to be about as deep as a car
        {
            float low = last; met = s; [loop] for (int j = 0; j < 4; j++) { float m = 0.5 * (low + met); if (a.w / (1.0 - m) > SAMPLE_TEXTURE2D_LOD(_PsNearTex, sampler_PointClamp, lerp(foot, sky, m), 0.0).a) met = m; else low = m; }
            break;
        }
        last = s; before = far;
    }
    // Nothing in the way: the sky of that picture is sharper than the panorama and has the storm in it, if nothing else covers it.
    float2 at = lerp(foot, sky, met), edge = saturate((0.5 - abs(at - 0.5)) * 9.0); float sure = edge.x * edge.y;
    if (met >= 1.0) sure *= saturate(SAMPLE_TEXTURE2D_LOD(_PsNearTex, sampler_LinearClamp, at, 0.0).a / 5000.0 - 1.0);
    if (sure <= 0.0) return 0.0;
    // Seen this flat, rough water smears a reflection far up and down but little sideways. It cannot smear below the line where things stand on the ground.
    float wide = 2.0 * alpha * met / b.w * _PsNearParams.z * _PsNearTexel.y; float4 h = mul(_PsNearMatrix, float4(direction.x, 0.0, direction.z, 0.0)); float ground = lerp(a.y, h.y / max(h.w, 0.05) * a.w, met) / a.w * 0.5 + 0.5;
    float top = min(at.y + wide, 0.995), bottom = max(at.y - wide, min(ground, at.y)), lod = log2(max(max(wide * max(direction.y, 0.06), (top - bottom) * 0.2) * _PsNearTexel.w, 1.0)); float3 c = 0.0;
    [loop] for (int n = 0; n < 5; n++) c += SAMPLE_TEXTURE2D_LOD(_PsNearTex, sampler_LinearClamp, float2(at.x, lerp(bottom, top, (n + 0.25 + 0.5 * turn) * 0.2)), lod).rgb;
    return float4(c * 0.2, sure);
}
#endif
