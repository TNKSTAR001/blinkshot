#ifndef PS_RUNNER_COMPAT_INCLUDED
#define PS_RUNNER_COMPAT_INCLUDED
// The names Prairie Static's shaders use from URP's shader library, written for the preview runner from their documented behaviour. Unity never
// sees this file. Uniform block and member names are filled by tools/runner/Pipeline; change both together. README.md lists everything offered.

// ------------------------------------------------------------------ platform
// The runner's depth is 1 at the near plane and 0 far away on every device; textures and targets have their first row at the bottom.
#define UNITY_REVERSED_Z 1
#define UNITY_NEAR_CLIP_VALUE (1.0)
#define UNITY_RAW_FAR_CLIP_VALUE (0.0)
#define UNITY_UV_STARTS_AT_TOP 0

#define real float
#define real2 float2
#define real3 float3
#define real4 float4
#define real2x2 float2x2
#define real3x3 float3x3
#define real3x4 float3x4
#define real4x4 float4x4
#define REAL_MIN 1.175494351e-38
#define FLT_EPS 5.960464478e-8
#ifndef PI
#define PI 3.14159265358979323846
#define TWO_PI 6.28318530717958647693
#define HALF_PI 1.57079632679489661923
#define INV_PI 0.31830988618379067154
#endif

#define CBUFFER_START(name) cbuffer name {
#define CBUFFER_END };
#define UNITY_BRANCH [branch]
#define UNITY_FLATTEN [flatten]
#define UNITY_LOOP [loop]
#define UNITY_UNROLL [unroll]
#define ZERO_INITIALIZE(type, name) name = (type)0

// ------------------------------------------------------------------ textures
#define TEXTURE2D(t) Texture2D t
#define TEXTURE2D_FLOAT(t) Texture2D t
#define TEXTURE2D_HALF(t) Texture2D t
#define TEXTURE2D_ARRAY(t) Texture2DArray t
#define TEXTURE3D(t) Texture3D t
#define TEXTURECUBE(t) TextureCube t
#define TEXTURE2D_SHADOW(t) Texture2D t
#define TEXTURE2D_X(t) Texture2D t
#define TEXTURE2D_X_FLOAT(t) Texture2D t
#define TEXTURE2D_X_HALF(t) Texture2D t
#define TEXTURE2D_ARRAY_X(t) Texture2DArray t
#define SAMPLER(s) SamplerState s
#define SAMPLER_CMP(s) SamplerComparisonState s

#define TEXTURE2D_PARAM(t, s) Texture2D t, SamplerState s
#define TEXTURE2D_ARGS(t, s) t, s
#define TEXTURE2D_ARRAY_PARAM(t, s) Texture2DArray t, SamplerState s
#define TEXTURE2D_ARRAY_ARGS(t, s) t, s
#define TEXTURE3D_PARAM(t, s) Texture3D t, SamplerState s
#define TEXTURE3D_ARGS(t, s) t, s
#define TEXTURECUBE_PARAM(t, s) TextureCube t, SamplerState s
#define TEXTURECUBE_ARGS(t, s) t, s

#define SAMPLE_TEXTURE2D(t, s, uv) t.Sample(s, uv)
#define SAMPLE_TEXTURE2D_LOD(t, s, uv, lod) t.SampleLevel(s, uv, lod)
#define SAMPLE_TEXTURE2D_BIAS(t, s, uv, bias) t.SampleBias(s, uv, bias)
#define SAMPLE_TEXTURE2D_GRAD(t, s, uv, dx, dy) t.SampleGrad(s, uv, dx, dy)
#define SAMPLE_TEXTURE2D_X(t, s, uv) t.Sample(s, uv)
#define SAMPLE_TEXTURE2D_X_LOD(t, s, uv, lod) t.SampleLevel(s, uv, lod)
#define SAMPLE_TEXTURE2D_ARRAY(t, s, uv, slice) t.Sample(s, float3(uv, slice))
#define SAMPLE_TEXTURE2D_ARRAY_LOD(t, s, uv, slice, lod) t.SampleLevel(s, float3(uv, slice), lod)
#define SAMPLE_TEXTURE2D_ARRAY_BIAS(t, s, uv, slice, bias) t.SampleBias(s, float3(uv, slice), bias)
#define SAMPLE_TEXTURE2D_ARRAY_GRAD(t, s, uv, slice, dx, dy) t.SampleGrad(s, float3(uv, slice), dx, dy)
#define SAMPLE_TEXTURE3D(t, s, uvw) t.Sample(s, uvw)
#define SAMPLE_TEXTURE3D_LOD(t, s, uvw, lod) t.SampleLevel(s, uvw, lod)
#define SAMPLE_TEXTURECUBE(t, s, dir) t.Sample(s, dir)
#define SAMPLE_TEXTURECUBE_LOD(t, s, dir, lod) t.SampleLevel(s, dir, lod)
#define SAMPLE_TEXTURE2D_SHADOW(t, s, uvz) t.SampleCmpLevelZero(s, (uvz).xy, (uvz).z)

#define LOAD_TEXTURE2D(t, pixel) t.Load(int3(pixel, 0))
#define LOAD_TEXTURE2D_LOD(t, pixel, lod) t.Load(int3(pixel, lod))
#define LOAD_TEXTURE2D_X(t, pixel) t.Load(int3(pixel, 0))
#define LOAD_TEXTURE2D_X_LOD(t, pixel, lod) t.Load(int3(pixel, lod))
#define LOAD_TEXTURE2D_ARRAY(t, pixel, slice) t.Load(int4(pixel, slice, 0))
#define LOAD_TEXTURE2D_ARRAY_LOD(t, pixel, slice, lod) t.Load(int4(pixel, slice, lod))
#define LOAD_TEXTURE3D(t, voxel) t.Load(int4(voxel, 0))
#define LOAD_TEXTURE3D_LOD(t, voxel, lod) t.Load(int4(voxel, lod))
#define GATHER_TEXTURE2D(t, s, uv) t.Gather(s, uv)
#define GATHER_RED_TEXTURE2D(t, s, uv) t.GatherRed(s, uv)
#define GATHER_GREEN_TEXTURE2D(t, s, uv) t.GatherGreen(s, uv)
#define GATHER_BLUE_TEXTURE2D(t, s, uv) t.GatherBlue(s, uv)
#define GATHER_ALPHA_TEXTURE2D(t, s, uv) t.GatherAlpha(s, uv)

SAMPLER(sampler_PointClamp);
SAMPLER(sampler_LinearClamp);
SAMPLER(sampler_PointRepeat);
SAMPLER(sampler_LinearRepeat);

// ------------------------------------------------------------------ what the pipeline sets

// Once per view: the camera, or the sun while shadow maps are drawn.
cbuffer PsView
{
    float4x4 unity_MatrixV;
    float4x4 unity_MatrixInvV;
    float4x4 glstate_matrix_projection;
    float4x4 unity_MatrixInvP;
    float4x4 unity_MatrixVP;
    float4x4 unity_MatrixInvVP;
    float4 _ScreenParams;        // size in pixels, 1 + 1 / size
    float4 _ScaledScreenParams;  // the same for the target in use, which dynamic resolution makes smaller
    float4 _ProjectionParams;    // 1, near, far, 1 / far
    float4 _ZBufferParams;       // far / near - 1, 1, (far / near - 1) / far, 1 / far
    float4 unity_OrthoParams;    // half width, half height, unused, 1 for orthographic
    float3 _WorldSpaceCameraPos; float psViewPad;
};

// Once per frame.
cbuffer PsFrame
{
    float4 _Time;                // t / 20, t, 2t, 3t
    float4 _SinTime;             // of t / 8, t / 4, t / 2, t
    float4 _CosTime;
    float4 unity_DeltaTime;      // dt, 1 / dt, smoothed dt, 1 / smoothed dt
    float4 _MainLightPosition;   // unit vector toward the light, 0
    float4 _MainLightColor;      // linear colour x intensity
};

// Sun shadows: up to four square tiles in one depth texture. Same names and meanings as URP's, for shaders with a filter of their own.
#define MAX_SHADOW_CASCADES 4
cbuffer PsShadow
{
    float4x4 _MainLightWorldToShadow[MAX_SHADOW_CASCADES + 1];   // world to texture coordinate and depth; the last one is all zero
    float4 _CascadeShadowSplitSpheres0;                          // world centre of the sphere a cascade covers
    float4 _CascadeShadowSplitSpheres1;
    float4 _CascadeShadowSplitSpheres2;
    float4 _CascadeShadowSplitSpheres3;
    float4 _CascadeShadowSplitSphereRadii;                       // squared radii, 0 = cascade not in use
    float4 _MainLightShadowParams;                               // x strength 0..1, y 1 = filtered, z and w scale and offset of the squared distance for the fade-out
    float4 _MainLightShadowmapSize;                              // xy 1 / size of the whole texture, zw size
};
Texture2D _MainLightShadowmapTexture;
SamplerComparisonState sampler_LinearClampCompare;

TEXTURE2D(_CameraDepthTexture);

// ------------------------------------------------------------------ instances and object matrices

#ifdef INSTANCING_ON
    #define UNITY_INSTANCING_ENABLED 1
    #define UNITY_ANY_INSTANCING_ENABLED 1
    #define PS_INSTANCES 340
    cbuffer PsInstances { float4 psInstanceRow[PS_INSTANCES * 3]; };
    static uint unity_InstanceID = 0;
    #define UNITY_VERTEX_INPUT_INSTANCE_ID uint instanceID : SV_InstanceID;
    #define UNITY_SETUP_INSTANCE_ID(input) unity_InstanceID = (input).instanceID
    #define UNITY_TRANSFER_INSTANCE_ID(input, output) (output).instanceID = (input).instanceID
    #define UNITY_GET_INSTANCE_ID(input) (input).instanceID
    static const float4 unity_WorldTransformParams = float4(0.0, 0.0, 0.0, 1.0);
    float4x4 PsObjectToWorld() { uint i = unity_InstanceID * 3; return float4x4(psInstanceRow[i], psInstanceRow[i + 1], psInstanceRow[i + 2], float4(0.0, 0.0, 0.0, 1.0)); }
    /// Inverse of a matrix whose last row is 0 0 0 1.
    float4x4 PsWorldToObject()
    {
        uint i = unity_InstanceID * 3; float4 x = psInstanceRow[i], y = psInstanceRow[i + 1], z = psInstanceRow[i + 2];
        float3 a = float3(x.x, y.x, z.x), b = float3(x.y, y.y, z.y), c = float3(x.z, y.z, z.z), t = float3(x.w, y.w, z.w), r0 = cross(b, c), r1 = cross(c, a), r2 = cross(a, b); float d = 1.0 / dot(a, r0);
        r0 *= d; r1 *= d; r2 *= d; return float4x4(float4(r0, -dot(r0, t)), float4(r1, -dot(r1, t)), float4(r2, -dot(r2, t)), float4(0.0, 0.0, 0.0, 1.0));
    }
    #define UNITY_MATRIX_M PsObjectToWorld()
    #define UNITY_MATRIX_I_M PsWorldToObject()
#else
    cbuffer UnityPerDraw
    {
        float4x4 unity_ObjectToWorld;
        float4x4 unity_WorldToObject;
        float4 unity_WorldTransformParams;   // w -1 when the object is mirrored, otherwise 1
    };
    #define UNITY_VERTEX_INPUT_INSTANCE_ID
    #define UNITY_SETUP_INSTANCE_ID(input)
    #define UNITY_TRANSFER_INSTANCE_ID(input, output)
    #define UNITY_GET_INSTANCE_ID(input) 0u
    #define UNITY_MATRIX_M unity_ObjectToWorld
    #define UNITY_MATRIX_I_M unity_WorldToObject
#endif
#define UNITY_VERTEX_OUTPUT_STEREO
#define UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output)
#define UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input)

#define UNITY_MATRIX_V unity_MatrixV
#define UNITY_MATRIX_I_V unity_MatrixInvV
#define UNITY_MATRIX_P glstate_matrix_projection
#define UNITY_MATRIX_I_P unity_MatrixInvP
#define UNITY_MATRIX_VP unity_MatrixVP
#define UNITY_MATRIX_I_VP unity_MatrixInvVP
#define UNITY_MATRIX_MV mul(UNITY_MATRIX_V, UNITY_MATRIX_M)
#define UNITY_MATRIX_MVP mul(UNITY_MATRIX_VP, UNITY_MATRIX_M)

// ------------------------------------------------------------------ spaces

float4x4 GetObjectToWorldMatrix() { return UNITY_MATRIX_M; }
float4x4 GetWorldToObjectMatrix() { return UNITY_MATRIX_I_M; }
float4x4 GetWorldToViewMatrix() { return UNITY_MATRIX_V; }
float4x4 GetViewToWorldMatrix() { return UNITY_MATRIX_I_V; }
float4x4 GetWorldToHClipMatrix() { return UNITY_MATRIX_VP; }
float4x4 GetViewToHClipMatrix() { return UNITY_MATRIX_P; }
float GetOddNegativeScale() { return unity_WorldTransformParams.w >= 0.0 ? 1.0 : -1.0; }
float3 GetAbsolutePositionWS(float3 positionRWS) { return positionRWS; }
float3 GetCameraRelativePositionWS(float3 positionWS) { return positionWS; }

float3 TransformObjectToWorld(float3 positionOS) { return mul(UNITY_MATRIX_M, float4(positionOS, 1.0)).xyz; }
float3 TransformWorldToObject(float3 positionWS) { return mul(UNITY_MATRIX_I_M, float4(positionWS, 1.0)).xyz; }
float3 TransformWorldToView(float3 positionWS) { return mul(UNITY_MATRIX_V, float4(positionWS, 1.0)).xyz; }
float3 TransformViewToWorld(float3 positionVS) { return mul(UNITY_MATRIX_I_V, float4(positionVS, 1.0)).xyz; }
float4 TransformWorldToHClip(float3 positionWS) { return mul(UNITY_MATRIX_VP, float4(positionWS, 1.0)); }
float4 TransformWViewToHClip(float3 positionVS) { return mul(UNITY_MATRIX_P, float4(positionVS, 1.0)); }
float4 TransformObjectToHClip(float3 positionOS) { return TransformWorldToHClip(TransformObjectToWorld(positionOS)); }

float3 SafeNormalize(float3 v) { return v * rsqrt(max(dot(v, v), 1.175494351e-38)); }
float3 TransformObjectToWorldDir(float3 dirOS, bool doNormalize = true) { float3 d = mul((float3x3)UNITY_MATRIX_M, dirOS); return doNormalize ? SafeNormalize(d) : d; }
float3 TransformWorldToObjectDir(float3 dirWS, bool doNormalize = true) { float3 d = mul((float3x3)UNITY_MATRIX_I_M, dirWS); return doNormalize ? normalize(d) : d; }
float3 TransformWorldToViewDir(float3 dirWS, bool doNormalize = false) { float3 d = mul((float3x3)UNITY_MATRIX_V, dirWS); return doNormalize ? normalize(d) : d; }
float3 TransformViewToWorldDir(float3 dirVS, bool doNormalize = false) { float3 d = mul((float3x3)UNITY_MATRIX_I_V, dirVS); return doNormalize ? normalize(d) : d; }
float3 TransformWorldToHClipDir(float3 dirWS, bool doNormalize = false) { float3 d = mul((float3x3)UNITY_MATRIX_VP, dirWS); return doNormalize ? normalize(d) : d; }

/// Normals follow the inverse transpose, so uneven scale keeps them square to the surface.
float3 TransformObjectToWorldNormal(float3 normalOS, bool doNormalize = true)
{
#ifdef INSTANCING_ON
    uint i = unity_InstanceID * 3; float3 x = psInstanceRow[i].xyz, y = psInstanceRow[i + 1].xyz, z = psInstanceRow[i + 2].xyz; // rows; cofactors spare the division
    float3 r = cross(y, z), n = float3(dot(r, normalOS), dot(cross(z, x), normalOS), dot(cross(x, y), normalOS)) * (dot(x, r) < 0.0 ? -1.0 : 1.0);
#else
    float3 n = mul(normalOS, (float3x3)UNITY_MATRIX_I_M);
#endif
    return doNormalize ? SafeNormalize(n) : n;
}
float3 TransformWorldToObjectNormal(float3 normalWS, bool doNormalize = true) { float3 n = mul(normalWS, (float3x3)UNITY_MATRIX_M); return doNormalize ? SafeNormalize(n) : n; }
float3x3 CreateTangentToWorld(float3 normal, float3 tangent, float flipSign) { return float3x3(tangent, cross(normal, tangent) * (flipSign * GetOddNegativeScale()), normal); }
float3 TransformTangentToWorld(float3 dirTS, float3x3 tangentToWorld, bool doNormalize = false) { float3 d = mul(dirTS, tangentToWorld); return doNormalize ? SafeNormalize(d) : d; }

float3 GetCameraPositionWS() { return _WorldSpaceCameraPos; }
float3 GetCurrentViewPosition() { return _WorldSpaceCameraPos; }
float3 GetViewForwardDir() { return -unity_MatrixV[2].xyz; }
bool IsPerspectiveProjection() { return unity_OrthoParams.w == 0.0; }
float3 GetWorldSpaceViewDir(float3 positionWS) { return IsPerspectiveProjection() ? _WorldSpaceCameraPos - positionWS : -GetViewForwardDir(); }
float3 GetWorldSpaceNormalizeViewDir(float3 positionWS) { return SafeNormalize(GetWorldSpaceViewDir(positionWS)); }

struct VertexPositionInputs { float3 positionWS; float3 positionVS; float4 positionCS; float4 positionNDC; };
struct VertexNormalInputs { float3 tangentWS; float3 bitangentWS; float3 normalWS; };
float4 ComputeScreenPos(float4 positionCS) { return float4((positionCS.xy + positionCS.w) * 0.5, positionCS.zw); }
VertexPositionInputs GetVertexPositionInputs(float3 positionOS)
{
    VertexPositionInputs o; o.positionWS = TransformObjectToWorld(positionOS); o.positionVS = TransformWorldToView(o.positionWS); o.positionCS = TransformWorldToHClip(o.positionWS); o.positionNDC = ComputeScreenPos(o.positionCS); return o;
}
VertexNormalInputs GetVertexNormalInputs(float3 normalOS)
{
    VertexNormalInputs o; o.normalWS = TransformObjectToWorldNormal(normalOS); o.tangentWS = float3(1.0, 0.0, 0.0); o.bitangentWS = float3(0.0, 1.0, 0.0); return o;
}
VertexNormalInputs GetVertexNormalInputs(float3 normalOS, float4 tangentOS)
{
    VertexNormalInputs o; o.normalWS = TransformObjectToWorldNormal(normalOS); o.tangentWS = TransformObjectToWorldDir(tangentOS.xyz); o.bitangentWS = cross(o.normalWS, o.tangentWS) * (tangentOS.w * GetOddNegativeScale()); return o;
}
#define TRANSFORM_TEX(uv, name) ((uv).xy * name##_ST.xy + name##_ST.zw)

// ------------------------------------------------------------------ depth

float LinearEyeDepth(float depth, float4 zBufferParam) { return 1.0 / (zBufferParam.z * depth + zBufferParam.w); }
float LinearEyeDepth(float3 positionWS, float4x4 viewMatrix) { return -mul(viewMatrix, float4(positionWS, 1.0)).z; }
float Linear01Depth(float depth, float4 zBufferParam) { return 1.0 / (zBufferParam.x * depth + zBufferParam.y); }

float SampleSceneDepth(float2 uv) { return _CameraDepthTexture.SampleLevel(sampler_PointClamp, uv, 0.0).r; }
float LoadSceneDepth(uint2 pixel) { return _CameraDepthTexture.Load(int3(pixel, 0)).r; }

float4 ComputeClipSpacePosition(float2 positionNDC, float deviceDepth) { return float4(positionNDC * 2.0 - 1.0, deviceDepth, 1.0); }
float3 ComputeWorldSpacePosition(float2 positionNDC, float deviceDepth, float4x4 invViewProjMatrix) { float4 p = mul(invViewProjMatrix, ComputeClipSpacePosition(positionNDC, deviceDepth)); return p.xyz / p.w; }
float3 ComputeWorldSpacePosition(float4 positionCS, float4x4 invViewProjMatrix) { float4 p = mul(invViewProjMatrix, positionCS); return p.xyz / p.w; }
float3 ComputeViewSpacePosition(float2 positionNDC, float deviceDepth, float4x4 invProjMatrix) { float4 p = mul(invProjMatrix, ComputeClipSpacePosition(positionNDC, deviceDepth)); p.z = -p.z; return p.xyz / p.w; }
float2 GetNormalizedScreenSpaceUV(float2 positionCS) { return positionCS * (_ScaledScreenParams.zw - 1.0); }
float2 GetNormalizedScreenSpaceUV(float4 positionCS) { return positionCS.xy * (_ScaledScreenParams.zw - 1.0); }

// ------------------------------------------------------------------ main light and its shadow

struct Light { half3 direction; half3 color; float distanceAttenuation; half shadowAttenuation; uint layerMask; };

/// Index of the smallest cascade that holds the point, 4 when none does.
half ComputeCascadeIndex(float3 positionWS)
{
    float3 a = positionWS - _CascadeShadowSplitSpheres0.xyz, b = positionWS - _CascadeShadowSplitSpheres1.xyz, c = positionWS - _CascadeShadowSplitSpheres2.xyz, d = positionWS - _CascadeShadowSplitSpheres3.xyz;
    float4 beyond = step(_CascadeShadowSplitSphereRadii, float4(dot(a, a), dot(b, b), dot(c, c), dot(d, d)));
    return beyond.x * (1.0 + beyond.y * (1.0 + beyond.z * (1.0 + beyond.w)));
}
/// xy place in the shadow texture, z depth. z is 0 beyond the last cascade, which counts as lit.
float4 TransformWorldToShadowCoord(float3 positionWS) { return float4(mul(_MainLightWorldToShadow[(int)ComputeCascadeIndex(positionWS)], float4(positionWS, 1.0)).xyz, 0.0); }

/// Share of light over a 4 x 4 texel neighbourhood with cubic B-spline weights: smooth edges without stairs. A linear comparison lookup already blends
/// 2 x 2 texels, so placing it between two texels in the ratio of their weights gives the sixteen comparisons for four lookups.
float PsFilterShadow(float3 coord)
{
    float2 t = coord.xy * _MainLightShadowmapSize.zw - 0.5, cell = floor(t), f = t - cell, g = 1.0 - f;
    float2 w0 = g * g * g * (1.0 / 6.0), w3 = f * f * f * (1.0 / 6.0), w1 = 2.0 / 3.0 - f * f * (1.0 - 0.5 * f), a = w0 + w1, b = 1.0 - a, w2 = b - w3;
    float2 p = (cell - 0.5 + w1 / a) * _MainLightShadowmapSize.xy, q = (cell + 1.5 + w3 / b) * _MainLightShadowmapSize.xy;
    float n = _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_LinearClampCompare, float2(p.x, p.y), coord.z) * a.x + _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_LinearClampCompare, float2(q.x, p.y), coord.z) * b.x;
    float m = _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_LinearClampCompare, float2(p.x, q.y), coord.z) * a.x + _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_LinearClampCompare, float2(q.x, q.y), coord.z) * b.x;
    return n * a.y + m * b.y;
}
/// 1 lit, 0 shadowed.
half MainLightRealtimeShadow(float4 shadowCoord)
{
#ifdef _RECEIVE_SHADOWS_OFF
    return 1.0;
#else
    if (shadowCoord.z <= 0.0 || shadowCoord.z >= 1.0) return 1.0;
    float s = _MainLightShadowParams.y > 0.5 ? PsFilterShadow(shadowCoord.xyz) : _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_LinearClampCompare, shadowCoord.xy, shadowCoord.z);
    return lerp(1.0, s, _MainLightShadowParams.x);
#endif
}
/// 0 near the camera, 1 where shadows have ended.
half GetMainLightShadowFade(float3 positionWS) { float3 d = positionWS - _WorldSpaceCameraPos; return saturate(dot(d, d) * _MainLightShadowParams.z + _MainLightShadowParams.w); }

Light GetMainLight() { Light l; l.direction = _MainLightPosition.xyz; l.color = _MainLightColor.rgb; l.distanceAttenuation = 1.0; l.shadowAttenuation = 1.0; l.layerMask = 1; return l; }
Light GetMainLight(float4 shadowCoord) { Light l = GetMainLight(); l.shadowAttenuation = MainLightRealtimeShadow(shadowCoord); return l; }

// ------------------------------------------------------------------ colour

float Luminance(float3 linearRgb) { return dot(linearRgb, float3(0.2126729, 0.7151522, 0.0721750)); }
float3 LinearToSRGB(float3 c) { c = max(c, 0.0); return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 1e-7), 1.0 / 2.4) - 0.055; }
float3 SRGBToLinear(float3 c) { return c <= 0.04045 ? c / 12.92 : pow(max((c + 0.055) / 1.055, 0.0), 2.4); }
#endif
