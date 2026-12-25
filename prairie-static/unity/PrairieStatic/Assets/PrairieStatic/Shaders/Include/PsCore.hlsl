#ifndef PS_CORE_INCLUDED
#define PS_CORE_INCLUDED
// First include of every pass. In Unity it brings in URP's shader library; in the preview runner a small header with the same names and
// meanings (tools/runner/ShaderCompat/PsRunnerCompat.hlsl, which lists them all). Shaders never include URP themselves.
//
// Comes with it: sampler_PointClamp, sampler_LinearClamp, sampler_PointRepeat and sampler_LinearRepeat. Declaring them again is an error.

// Sun shadows are always cascaded and filtered in this game. Fixing the switches here gives every shader shadows without a line of
// multi_compile and without variants. How soft they are stays a setting of the quality level.
#ifndef _MAIN_LIGHT_SHADOWS_CASCADE
#define _MAIN_LIGHT_SHADOWS_CASCADE 1
#endif
#if !defined(_SHADOWS_SOFT) && !defined(_SHADOWS_SOFT_LOW) && !defined(_SHADOWS_SOFT_MEDIUM) && !defined(_SHADOWS_SOFT_HIGH)
#define _SHADOWS_SOFT 1
#endif

#ifdef PS_RUNNER
  #include "PsRunnerCompat.hlsl"
#else
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#endif

// ------------------------------------------------------------------ small things every pass needs, the same in both hosts

/// What the vertex stage of a full-screen pass hands on. uv reads a texture of the same size texel for texel on every API.
struct PsFullScreen { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

/// One triangle over the whole target: draw 3 vertices without a mesh, ZTest Always, ZWrite Off, Cull Off.
PsFullScreen PsFullScreenVert(uint id : SV_VertexID)
{
    PsFullScreen o; float2 uv = float2((id << 1) & 2, id & 2);
    o.positionCS = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
#if UNITY_UV_STARTS_AT_TOP
    uv.y = 1.0 - uv.y;
#endif
    o.uv = uv; return o;
}

/// Where a pixel lies in screen textures such as _CameraDepthTexture. positionCS is SV_POSITION in the fragment stage.
float2 PsScreenUV(float4 positionCS) { return GetNormalizedScreenSpaceUV(positionCS); }

/// 0..1 sun past nearby objects, fading out at the edge of the shadow distance instead of stopping there.
float PsMainLightShadow(float3 positionWS)
{
    float near = MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS));
    return lerp(near, 1.0, GetMainLightShadowFade(positionWS));
}
#endif
