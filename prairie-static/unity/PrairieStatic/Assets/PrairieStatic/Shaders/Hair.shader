// Hair, brows and beards on cards or caps. Strands run along V, root at the bottom. Base map alpha is coverage. Mask map: r random value per
// strand, g occlusion (roots and depth), b thickness (0 loose edge, 1 deep), a smoothness. A plain white mask works.
Shader "PrairieStatic/Hair"
{
    Properties
    {
        _BaseMap ("Hair colour, alpha coverage", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _NormalMap ("Normal, linear, +Y", 2D) = "bump" {}
        _NormalScale ("Normal strength", Float) = 1
        _MaskMap ("Strand value, occlusion, thickness, smoothness", 2D) = "white" {}
        _Metallic ("Unused", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.6
        _OcclusionStrength ("Occlusion strength", Range(0, 1)) = 1
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.35
        [HDR] _Emission ("Emission", Color) = (0, 0, 0, 1)
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 1
        _Wetness ("Rain now", Range(0, 1)) = 0
        _Dust ("Dust now", Range(0, 1)) = 0
        _DustColor ("Dust colour", Color) = (0.55, 0.45, 0.34, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #define PS_LIT_CUTOUT 1
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/SurfaceHair.hlsl"

        TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor, _Emission, _DustColor;
        half _Metallic, _Smoothness, _NormalScale, _OcclusionStrength, _Cutoff, _WetResponse, _Wetness, _Dust;
        CBUFFER_END
        #include "Include/SurfacePasses.hlsl"

        struct HairVertex { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct HairPixel { float4 positionCS : SV_POSITION; float3 uvCloud : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; float4 tangentWS : TEXCOORD3; half4 color : TEXCOORD4; };
        HairPixel HairVert(HairVertex v)
        {
            HairPixel o; UNITY_SETUP_INSTANCE_ID(v); o.positionWS = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * unity_WorldTransformParams.w); o.uvCloud = float3(v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw, PsCloudShadow(o.positionWS)); o.color = v.color; return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HairVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(HairPixel i, bool facing : SV_IsFrontFace) : SV_Target
            {
                float2 uv = i.uvCloud.xy; half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor; clip(base.a - _Cutoff); half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                float3 mapped = PsNormalMap(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), _NormalScale), n = normalize(i.normalWS); n = facing ? n : -n;
                PsSurface s = PsNewSurface(i.positionWS, n); s.cloud = i.uvCloud.z; s.normalWS = PsTangentToWorld(mapped, n, i.tangentWS);
                float wet = _Wetness * _WetResponse;
                s.albedo = PsSoak(base.rgb, wet, 1.0); s.smoothness = lerp(mask.a * _Smoothness, 0.9, wet * 0.7); s.occlusion = i.color.r * lerp(1.0, mask.g, _OcclusionStrength); s.emission = _Emission.rgb;
                s.albedo = lerp(s.albedo, _DustColor.rgb, _Dust * 0.45);
                PsHair k; float3 b = cross(n, i.tangentWS.xyz) * i.tangentWS.w; k.strandWS = normalize(b + s.normalWS * 0.0001); k.shift = mask.r - 0.5; k.thickness = mask.b;
                return half4(PsShadeHair(s, k, i.positionCS.xy), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment CasterFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment CasterFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
