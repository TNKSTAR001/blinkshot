// Faces, hands, arms. Mask map: r thinness (ear rim 1, nostril wing 0.7, lips and fingers 0.3, elsewhere 0), g occlusion, b oil, a smoothness.
Shader "PrairieStatic/Skin"
{
    Properties
    {
        _BaseMap ("Skin colour", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _NormalMap ("Normal, linear, +Y", 2D) = "bump" {}
        _NormalScale ("Normal strength", Float) = 1
        _MaskMap ("Thinness, occlusion, oil, smoothness", 2D) = "white" {}
        _Metallic ("Thinness scale", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        _OcclusionStrength ("Occlusion strength", Range(0, 1)) = 1
        _Curvature ("Curvature, 1 / radius in 1/cm", Range(0, 1)) = 0.25
        [HDR] _Emission ("Emission", Color) = (0, 0, 0, 1)
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 1
        _Wetness ("Rain and sweat now", Range(0, 1)) = 0
        _Dust ("Dust now", Range(0, 1)) = 0
        _DustColor ("Dust colour", Color) = (0.55, 0.45, 0.34, 1)
        _Mud ("Mud now", Range(0, 1)) = 0
        _MudColor ("Mud colour", Color) = (0.32, 0.23, 0.16, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/SurfaceSkin.hlsl"

        TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor, _Emission, _DustColor, _MudColor;
        half _Metallic, _Smoothness, _NormalScale, _OcclusionStrength, _Cutoff, _Curvature, _WetResponse, _Wetness, _Dust, _Mud;
        CBUFFER_END
        #include "Include/SurfacePasses.hlsl"

        struct SkinVertex { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct SkinPixel { float4 positionCS : SV_POSITION; float3 uvCloud : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; float4 tangentWS : TEXCOORD3; half4 color : TEXCOORD4; };
        SkinPixel SkinVert(SkinVertex v)
        {
            SkinPixel o; UNITY_SETUP_INSTANCE_ID(v); o.positionWS = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * unity_WorldTransformParams.w); o.uvCloud = float3(v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw, PsCloudShadow(o.positionWS)); o.color = v.color; return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SkinVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(SkinPixel i) : SV_Target
            {
                float2 uv = i.uvCloud.xy; half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                float3 mapped = PsNormalMap(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), _NormalScale);
                PsSurface s = PsNewSurface(i.positionWS, i.normalWS); s.cloud = i.uvCloud.z; s.normalWS = PsTangentToWorld(mapped, s.vertexNormalWS, i.tangentWS);
                s.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * _BaseColor.rgb; s.smoothness = PsFilterSmoothness(mask.a * _Smoothness, mapped); s.reflectance = 0.028;
                s.occlusion = i.color.r * lerp(1.0, mask.g, _OcclusionStrength); s.emission = _Emission.rgb;
                if (_Dust > 0.004) PsDust(s, _Dust * (0.5 + 0.5 * mask.b), _DustColor.rgb);
                if (_Mud > 0.004) PsMud(s, _Mud * (0.4 + 1.2 * i.color.g), mask.b, _MudColor.rgb, saturate(_Wetness * 1.5));
                float wet = _Wetness * _WetResponse; s.smoothness = lerp(s.smoothness, max(s.smoothness, 0.8), wet);
                PsSkin k; k.curvature = _Curvature; k.thin = mask.r * _Metallic; k.oil = saturate(mask.b + wet);
                return half4(PsShadeSkin(s, k, i.positionCS.xy), 1.0);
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
