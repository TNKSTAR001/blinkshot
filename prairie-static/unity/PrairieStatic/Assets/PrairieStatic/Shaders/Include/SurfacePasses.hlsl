#ifndef SURFACE_PASSES_INCLUDED
#define SURFACE_PASSES_INCLUDED
// ShadowCaster and DepthOnly stages shared by the Lit family. Include SurfaceLit.hlsl (or anything that declares _BaseMap, _BaseMap_ST,
// _BaseColor and _Cutoff) first. PS_LIT_CUTOUT switches the alpha test on.

struct CasterVertex
{
    float4 positionOS : POSITION;
#ifdef PS_LIT_CUTOUT
    float2 uv : TEXCOORD0;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct CasterPixel
{
    float4 positionCS : SV_POSITION;
#ifdef PS_LIT_CUTOUT
    float2 uv : TEXCOORD0;
#endif
};

CasterPixel CasterCommon(CasterVertex v)
{
    CasterPixel o; o.positionCS = 0.0;
#ifdef PS_LIT_CUTOUT
    o.uv = v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
#endif
    return o;
}
CasterPixel ShadowVert(CasterVertex v) { UNITY_SETUP_INSTANCE_ID(v); CasterPixel o = CasterCommon(v); o.positionCS = PsShadowClip(TransformObjectToWorld(v.positionOS.xyz)); return o; }
CasterPixel DepthVert(CasterVertex v) { UNITY_SETUP_INSTANCE_ID(v); CasterPixel o = CasterCommon(v); o.positionCS = TransformWorldToHClip(TransformObjectToWorld(v.positionOS.xyz)); return o; }
float4 CasterFrag(CasterPixel i) : SV_Target
{
#ifdef PS_LIT_CUTOUT
    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
#endif
    return i.positionCS.z;
}
#endif
