#ifndef SURFACE_LIT_INCLUDED
#define SURFACE_LIT_INCLUDED
// The material behind Lit, LitCutout and LitTwoSided: textures, properties, vertex stage and the step from material to PsSurface.
// Include PsCore.hlsl and PrairieLighting.hlsl first. PS_LIT_CUTOUT and PS_LIT_SHEET are defined by the shaders that need them.

TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);
TEXTURE2D(_FlakeMap);  SAMPLER(sampler_FlakeMap);
TEXTURE2D(_StateMap);  SAMPLER(sampler_StateMap);   // one texel per piece, picked by uv2.x: r wetness, g soot, b dust, a mud

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _StateMap_TexelSize;
half4 _BaseColor, _Emission, _DustColor, _MudColor, _Transmission;
half _Metallic, _Smoothness, _NormalScale, _OcclusionStrength, _Cutoff, _Reflectance;
half _WetResponse, _Porosity, _Wetness, _Pool, _Dust, _Mud, _Char;
half _Coat, _CoatSmoothness, _UseStateMap, _Flake, _FlakeTiling;
CBUFFER_END

struct LitVertex
{
    float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; half4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct LitPixel
{
    float4 positionCS : SV_POSITION;
    float3 uvCloud : TEXCOORD0;      // xy texture coordinate, z sun past the storm
    float3 positionWS : TEXCOORD1;
    float3 normalWS : TEXCOORD2;
    float4 tangentWS : TEXCOORD3;
    half4 color : TEXCOORD4;         // r occlusion, g dirt and wear, b where water gathers, a free
    half4 state : TEXCOORD5;         // r wetness, g soot, b dust, a mud
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

LitPixel LitVert(LitVertex v)
{
    LitPixel o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * unity_WorldTransformParams.w);
    o.uvCloud = float3(v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw, PsCloudShadow(o.positionWS)); o.color = v.color;
    half4 piece = LOAD_TEXTURE2D_LOD(_StateMap, int2(v.uv2.x * _UseStateMap + 0.5, 0), 0);
    o.state = max(half4(_Wetness, _Char, _Dust, _Mud), piece * _UseStateMap);
    return o;
}

/// Material to surface. facing is SV_IsFrontFace for sheets that are seen from both sides.
PsSurface LitSurface(LitPixel i, bool facing)
{
    float2 uv = i.uvCloud.xy; half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor, mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
    float3 mapped = PsNormalMap(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), _NormalScale);
#ifdef PS_LIT_CUTOUT
    clip(base.a - _Cutoff);
#endif
    float3 n = normalize(i.normalWS);
#ifdef PS_LIT_SHEET
    n = facing ? n : -n;
#endif
    PsSurface s = PsNewSurface(i.positionWS, n); s.sunVisibility = 1.0; s.cloud = i.uvCloud.z;
    s.normalWS = PsTangentToWorld(mapped, n, i.tangentWS);
    s.albedo = base.rgb; s.metallic = mask.r * _Metallic; s.smoothness = mask.a * _Smoothness; s.hidden = PsHiddenBumps(mapped); s.reflectance = _Reflectance;
    s.cavity = lerp(1.0, mask.g, _OcclusionStrength); s.occlusion = i.color.r * s.cavity; s.emission = _Emission.rgb; s.coat = _Coat; s.coatSmoothness = _CoatSmoothness;
    if (_Flake > 0.0)   // metal flakes under the lacquer: they catch the light one by one near the eye and melt into a wider gloss further off
    {
        float3 f = SAMPLE_TEXTURE2D(_FlakeMap, sampler_FlakeMap, uv * _FlakeTiling).xyz * 2.0 - 1.0; s.hidden += PsHiddenBumps(f) * _Flake;
        s.normalWS = normalize(s.normalWS + (f.x * i.tangentWS.xyz + f.y * cross(n, i.tangentWS.xyz)) * _Flake);
    }
#ifdef PS_LIT_SHEET
    s.transmission = _Transmission.rgb * base.rgb;
#endif
    if (i.state.g > 0.004) PsChar(s, i.state.g, mask.b);
    if (i.state.b > 0.004) PsDust(s, i.state.b * (0.6 + 0.8 * i.color.g), _DustColor.rgb);
    if (i.state.a > 0.004) PsMud(s, i.state.a * (0.4 + 1.2 * i.color.g), mask.b, _MudColor.rgb, saturate(i.state.r * 1.5));
    float film = i.state.r * _WetResponse;
    if (film > 0.004) PsWet(s, film * (0.85 + 0.3 * i.color.b), _Pool * i.color.b, mask.b, _Porosity, _PsLocalWeather.x);
    return s;
}
#endif
