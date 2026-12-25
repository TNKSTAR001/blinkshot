#ifndef POST_COMMON_INCLUDED
#define POST_COMMON_INCLUDED
// Shared by the finish passes: inputs and colour helpers. The full-screen triangle is PsFullScreenVert from PsCore.hlsl. Owner: FinishPass (Game/Rendering/Frame).
#include "PsCore.hlsl"

TEXTURE2D(_PostSource);
TEXTURE2D(_PostBloomTex);
TEXTURE2D(_PsExposureTex);  // r exposure for this frame, g the same before the flash limiter, b slow mean luminance of the frame
TEXTURE2D(_PsLensTex);      // water and dirt on the lens, drawn by Effects: rg offset around 0.5, b blur 0..1, a light held back 0..1

float4 _PostTexel;          // of _PostSource: xy 1 / size, zw size

float3 PostTap(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_PostSource, sampler_LinearClamp, uv, 0.0).rgb; }
float4 PostTap4(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_PostSource, sampler_LinearClamp, uv, 0.0); }

float PostLuminance(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
/// Cheap brightness of an already encoded colour, for edge finding.
float PostLuma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

float3 PostEncode(float3 c) { c = max(c, 0.0); return lerp(12.92 * c, 1.055 * pow(max(c, 1e-7), 0.41666667) - 0.055, step(0.0031308, c)); }
float3 PostDecode(float3 c) { c = max(c, 0.0); return lerp(c / 12.92, pow((c + 0.055) / 1.055, 2.4), step(0.04045, c)); }
#endif
