// Screens, gauges, lamp glass, lit signs, windows with a lamp behind them. _Emission is luminance in scene units (1 = white card in the
// open; a laptop is about 0.25, a headlamp lens 30 and more) and multiplies _EmissionMap. Lit from outside like any glossy surface.
Shader "PrairieStatic/Emissive"
{
    Properties
    {
        _BaseMap ("Colour when off", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (0.02, 0.02, 0.02, 1)
        _EmissionMap ("Picture that glows", 2D) = "white" {}
        [HDR] _Emission ("Luminance", Color) = (0, 0, 0, 1)
        _NormalMap ("Normal, linear, +Y", 2D) = "bump" {}
        _NormalScale ("Normal strength", Float) = 1
        _MaskMap ("Metallic, occlusion, height, smoothness", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.85
        _OcclusionStrength ("Occlusion strength", Range(0, 1)) = 1
        _Falloff ("Dims away from straight on: 0 lit card, 1 screen, 6 lamp lens", Range(0, 16)) = 0.7
        _Adapt ("Follows the evening like a screen with a light sensor", Range(0, 1)) = 0
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 0
        _Wetness ("Wetness now", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"

        TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
        TEXTURE2D(_PsExposureTex);
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor, _Emission;
        half _Metallic, _Smoothness, _NormalScale, _OcclusionStrength, _Cutoff, _Falloff, _Adapt, _WetResponse, _Wetness;
        CBUFFER_END
        #include "Include/SurfacePasses.hlsl"

        struct GlowVertex { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct GlowPixel { float4 positionCS : SV_POSITION; float4 uvCloudAdapt : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half4 color : TEXCOORD3; };
        GlowPixel GlowVert(GlowVertex v)
        {
            GlowPixel o; UNITY_SETUP_INSTANCE_ID(v); o.positionWS = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.color = v.color;
            // At night the frame is exposed longer; a self-dimming screen gives most of that back.
            float exposure = max(LOAD_TEXTURE2D_LOD(_PsExposureTex, int2(0, 0), 0).r, 1e-3);
            o.uvCloudAdapt = float4(v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw, PsCloudShadow(o.positionWS), lerp(1.0, min(1.0, 1.6 / exposure), _Adapt)); return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GlowVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(GlowPixel i) : SV_Target
            {
                float2 uv = i.uvCloudAdapt.xy; PsSurface s = PsNewSurface(i.positionWS, i.normalWS); s.cloud = i.uvCloudAdapt.z;
                s.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * _BaseColor.rgb; s.metallic = _Metallic; s.smoothness = _Smoothness; s.occlusion = i.color.r;
                float straight = saturate(abs(dot(s.normalWS, s.viewWS)));
                s.emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * _Emission.rgb * (pow(max(straight, 1e-3), _Falloff) * i.uvCloudAdapt.w);
                if (_Wetness * _WetResponse > 0.004) PsWet(s, _Wetness * _WetResponse, 0.0, 0.5, 0.0, _PsLocalWeather.x);
                return half4(PsShade(s, i.positionCS.xy), 1.0);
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
