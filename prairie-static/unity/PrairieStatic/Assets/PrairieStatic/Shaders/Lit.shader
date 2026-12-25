// Solid things: metal, paint, wood, concrete, cloth, plastic. Vertex colour: r ambient occlusion, g dirt and wear, b where water gathers.
// State: set _Wetness, _Dust, _Mud, _Char with a MaterialPropertyBlock, or keep many pieces in one mesh, give each a number in uv2.x and
// write one RGBA8 texel per piece into _StateMap (width = number of pieces) with _UseStateMap = 1.
Shader "PrairieStatic/Lit"
{
    Properties
    {
        _BaseMap ("Base colour", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _NormalMap ("Normal, linear, +Y", 2D) = "bump" {}
        _NormalScale ("Normal strength", Float) = 1
        _MaskMap ("Metallic, occlusion, height, smoothness", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.35
        _OcclusionStrength ("Occlusion strength", Range(0, 1)) = 1
        _Reflectance ("Reflectance of non-metal", Range(0, 0.2)) = 0.04
        [HDR] _Emission ("Emission", Color) = (0, 0, 0, 1)
        _Coat ("Clear coat", Range(0, 1)) = 0
        _CoatSmoothness ("Clear coat smoothness", Range(0, 1)) = 0.93
        _FlakeMap ("Metal flakes, normal", 2D) = "bump" {}
        _Flake ("Flake strength", Range(0, 1)) = 0
        _FlakeTiling ("Flake repeats per base repeat", Float) = 8
        _Porosity ("Porosity: 0 glass and paint, 0.5 concrete, 1 soil", Range(0, 1)) = 0.3
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 1
        _Wetness ("Wetness now", Range(0, 1)) = 0
        _Pool ("Water level where vertex blue marks a hollow", Range(0, 1)) = 0
        _Dust ("Dust now", Range(0, 1)) = 0
        _DustColor ("Dust colour", Color) = (0.55, 0.45, 0.34, 1)
        _Mud ("Mud now", Range(0, 1)) = 0
        _MudColor ("Mud colour", Color) = (0.32, 0.23, 0.16, 1)
        _Char ("Soot and char now", Range(0, 1)) = 0
        _StateMap ("State per piece (uv2.x): wetness, soot, dust, mud", 2D) = "black" {}
        _UseStateMap ("Read the state map", Float) = 0
        [HideInInspector] _Transmission ("", Color) = (0, 0, 0, 0)
        [HideInInspector] _Cutoff ("", Float) = 0.4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/SurfaceLit.hlsl"
        #include "Include/SurfacePasses.hlsl"
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex LitVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(LitPixel i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                PsSurface s = LitSurface(i, true);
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
