#ifndef POST_TONE_INCLUDED
#define POST_TONE_INCLUDED
// From scene light to picture. The curve works on the strongest channel and carries the colour along as ratios, so an amber sky keeps its hue
// all the way up. The ratios are spread a little in the middle, as every photographic process does, and eased together near the top, which
// leads amber to pale gold and never to lemon or pink.

float4 _ToneCurve;      // x slope through the middle, y shoulder, z and w fitted by FinishPass.FitCurve
float4 _ToneColor;      // x colour strength left at the very top, y in the middle and below, z warm lights against cool shadows, w 1 = keep alpha

float PostCurve(float x) { float p = pow(max(x, 1e-6), _ToneCurve.x); return p / (pow(p, _ToneCurve.y) * _ToneCurve.z + _ToneCurve.w); }

float3 PostTone(float3 c)
{
    c = max(c, 0.0); float peak = max(c.r, max(c.g, c.b)); float3 ratio = c / max(peak, 1e-6);
    // No film and no sensor sees a colour as pure as the last sun of the day: the strongest colours are eased in, the rest is untouched.
    float pure = 1.0 - min(ratio.r, min(ratio.g, ratio.b)), ease = pure > 0.55 ? 0.55 + (pure - 0.55) / (1.0 + (pure - 0.55) * 0.95) : pure; ratio = 1.0 - (1.0 - ratio) * (ease / max(pure, 1e-4));
    float top = saturate(PostCurve(peak)), over = peak / (peak + 14.0); over *= over;      // only light far beyond white loses colour
    float3 o = top * pow(max(ratio, 1e-4), lerp(_ToneColor.y, _ToneColor.x, over));
    float split = _ToneColor.z * (smoothstep(0.05, 0.55, top) * 2.0 - 1.0); return saturate(o * float3(1.0 + split, 1.0, 1.0 - split));
}
#endif
