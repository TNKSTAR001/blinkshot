// Rubber on a wheel: the Lit material with a vertex stage that presses the carcass flat where it stands and lets the sidewalls bulge there. One shape serves a loaded tyre (a couple of centimetres) and a
// flat one (down to the rim). The wheel turns, the dent stays under it: VehicleWheels hands over the ground in the wheel's own axes every frame.
//   _TyreGround  xyz direction from the hub to the ground in the wheel's axes (axle = x), w distance from the hub to the ground
//   _TyreRadius  free radius, m      _TyreRim  radius where the steel begins, m
Shader "PrairieStatic/VehicleTyre"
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
        _Porosity ("Porosity: 0 glass and paint, 0.5 concrete, 1 soil", Range(0, 1)) = 0.3
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 1
        _Wetness ("Wetness now", Range(0, 1)) = 0
        _Pool ("Water level where vertex blue marks a hollow", Range(0, 1)) = 0
        _Dust ("Dust now", Range(0, 1)) = 0
        _DustColor ("Dust colour", Color) = (0.55, 0.45, 0.34, 1)
        _Mud ("Mud now", Range(0, 1)) = 0
        _MudColor ("Mud colour", Color) = (0.32, 0.23, 0.16, 1)
        _Char ("Soot and char now", Range(0, 1)) = 0
        [HideInInspector] _StateMap ("", 2D) = "black" {}
        [HideInInspector] _UseStateMap ("", Float) = 0
        _TyreGround ("Ground seen from the hub", Vector) = (0, -1, 0, 0.4)
        _TyreRadius ("Free radius", Float) = 0.4
        _TyreRim ("Rim radius", Float) = 0.22
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        // The constant buffer belongs to SurfaceLit.hlsl. Three of its values mean nothing on a tyre and are given a use, under a name of their own, so the batcher still sees one layout.
        #define _Transmission _TyreGround
        #define _Cutoff _TyreRim
        #define _Fade _TyreRadius
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/SurfaceLit.hlsl"
        #include "Include/SurfacePasses.hlsl"

        /// Where a point of the free tyre ends up. Everything between rim and tread is squeezed along the radius and pushed aside.
        float3 TyrePoint(float3 p)
        {
            float r = max(length(p.yz), 1e-4), wall = _TyreRadius - _TyreRim, up = (r - _TyreRim) / wall, press = _TyreRadius - _TyreGround.w;
            if (up <= 0.0 || press < 0.0004) return p;
            float2 d = p.yz / r; float c = dot(d, _TyreGround.yz), away = c > 0.2 ? _TyreGround.w / c : 9.0;    // how far out the ground lies that way
            float k = press * 0.55 + 0.002, h = saturate(0.5 + 0.5 * (away - _TyreRadius) / k), edge = lerp(away, _TyreRadius, h) - k * h * (1.0 - h);
            float squeeze = saturate((_TyreRadius - edge) / wall);
            p.yz = d * (_TyreRim + (r - _TyreRim) * (1.0 - squeeze));
            p.x *= 1.0 + squeeze * 0.95 * sin(3.14159 * saturate(up * 0.94 + 0.03)) + squeeze * 0.10;                 // the wall folds outward, the tread spreads a little
            return p;
        }
        void TyreShape(inout float3 p, inout float3 n)
        {
            float3 a = normalize(abs(n.x) < 0.9 ? cross(n, float3(1.0, 0.0, 0.0)) : cross(n, float3(0.0, 1.0, 0.0))), b = cross(n, a), q = TyrePoint(p);
            n = normalize(cross(TyrePoint(p + a * 0.003) - q, TyrePoint(p + b * 0.003) - q) + n * 1e-9); p = q;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TyreVert
            #pragma fragment Frag
            LitPixel TyreVert(LitVertex v) { TyreShape(v.positionOS.xyz, v.normalOS); return LitVert(v); }
            half4 Frag(LitPixel i) : SV_Target
            {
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
            #pragma vertex TyreShadow
            #pragma fragment CasterFrag
            CasterPixel TyreShadow(CasterVertex v) { v.positionOS.xyz = TyrePoint(v.positionOS.xyz); return ShadowVert(v); }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TyreDepth
            #pragma fragment CasterFrag
            CasterPixel TyreDepth(CasterVertex v) { v.positionOS.xyz = TyrePoint(v.positionOS.xyz); return DepthVert(v); }
            ENDHLSL
        }
    }
}
