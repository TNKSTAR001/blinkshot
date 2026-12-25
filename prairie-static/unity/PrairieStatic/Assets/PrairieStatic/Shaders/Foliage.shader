// Leaves and small plants on cut-out cards: hedges, garden plants, weeds, twigs. Both sides are lit, the low sun glows through them, and the
// wind that bends the wheat moves them too. Vertex colours: r occlusion, g phase of the branch 0..1, b how loosely it hangs (0 wood .. 1 leaf),
// a share of the sway (0 at the root .. 1 at the tip). The root of the plant is the origin of the object.
Shader "PrairieStatic/Foliage"
{
    Properties
    {
        _BaseMap ("Base colour, alpha = leaf", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _NormalMap ("Normal, linear, +Y", 2D) = "bump" {}
        _NormalScale ("Normal strength", Float) = 1
        _MaskMap ("Unused, occlusion, thickness, smoothness", 2D) = "white" {}
        _Smoothness ("Smoothness", Range(0, 1)) = 0.4
        _OcclusionStrength ("Occlusion strength", Range(0, 1)) = 1
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.4
        _Transmission ("Light through a leaf, times base colour", Color) = (0.95, 1, 0.55, 0)
        _Underside ("Underside, times base colour", Color) = (1, 1, 1, 1)
        _BentNormals ("1 = normals point out of the crown and hold for both sides, 0 = each card has its own", Range(0, 1)) = 1
        _Stiffness ("Stiffness: 1 ripe wheat, 4 twig, 30 trunk", Float) = 6
        _Flutter ("Travel of a loose leaf in a strong wind, m", Float) = 0.025
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 1
        _Wetness ("Wetness now", Range(0, 1)) = 0
        _Dust ("Dust now", Range(0, 1)) = 0
        _DustColor ("Dust colour", Color) = (0.55, 0.45, 0.34, 1)
        _Char ("Soot and char now", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/PrairieWind.hlsl"

        TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);

        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST, _BaseMap_TexelSize;
        half4 _BaseColor, _Transmission, _Underside, _DustColor;
        half _Smoothness, _NormalScale, _OcclusionStrength, _Cutoff, _BentNormals;
        float _Stiffness, _Flutter;
        half _WetResponse, _Wetness, _Dust, _Char;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        /// Where the wind has this vertex now. turned = how far the leaf shows its other side.
        float3 Blown(Attributes v, float3 normalWS, out float turned)
        {
            float3 p = TransformObjectToWorld(v.positionOS.xyz), root = TransformObjectToWorld(float3(0.0, 0.0, 0.0)); float4 wind = PsWind(root.xz);
            float phase = frac(v.color.g + dot(root.xz, float2(0.137, 0.291))), speed = length(wind.xy), hard = saturate(speed / 22.0);
            // Neighbouring leaves beat almost together, a branch further on is in another part of its beat.
            float beat = _PsTime.x * (11.0 + 7.0 * phase) + dot(p, float3(2.9, 2.1, 3.7)) + phase * 31.0, shiver = sin(beat) + 0.5 * sin(beat * 2.3 + 1.7);
            p = PsSwayBy(wind, p, root, v.color.a, _Stiffness, phase);
            float3 along = float3(wind.x, 0.0, wind.y) / max(speed, 0.5);
            turned = saturate(hard * 1.3 - 0.15 + 0.35 * shiver * hard) * v.color.b;
            return p + (normalWS * shiver * 0.7 + along * (0.8 + 0.4 * shiver)) * (_Flutter * v.color.b * hard);
        }

        /// Cuts the leaf out. Small mips blur thin leaves away, so the further down the chain, the more of the edge counts as leaf.
        void CutLeaf(half alpha, float2 uv)
        {
            float2 x = ddx(uv) * _BaseMap_TexelSize.zw, y = ddy(uv) * _BaseMap_TexelSize.zw; float mip = max(0.0, 0.5 * log2(max(max(dot(x, x), dot(y, y)), 1e-8)));
            clip(alpha * (1.0 + 0.25 * min(mip, 5.0)) - _Cutoff);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uvCloudTurn : TEXCOORD0;   // xy texture coordinate, z sun past the storm, w how far the leaf is turned over
                float4 positionAo : TEXCOORD1;    // w occlusion
                float3 normalWS : TEXCOORD2;
                float4 tangentWS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings Vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); float turned;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * unity_WorldTransformParams.w);
                float3 p = Blown(v, o.normalWS, turned); o.positionCS = TransformWorldToHClip(p);
                o.positionAo = float4(p, v.color.r); o.uvCloudTurn = float4(v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw, PsCloudShadow(p), turned); return o;
            }
            half4 Frag(Varyings i, bool facing : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); float2 uv = i.uvCloudTurn.xy;
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor, mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                float3 mapped = PsNormalMap(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), _NormalScale);
                CutLeaf(base.a, uv);
                float3 n = normalize(i.normalWS); n = facing ? n : normalize(lerp(-n, n, _BentNormals) + 1e-4);
                PsSurface s = PsNewSurface(i.positionAo.xyz, n); s.cloud = i.uvCloudTurn.z; s.normalWS = PsTangentToWorld(mapped, n, i.tangentWS);
                float under = facing ? i.uvCloudTurn.w : 1.0 - i.uvCloudTurn.w;
                s.albedo = base.rgb * lerp(1.0, _Underside.rgb, under); s.smoothness = PsFilterSmoothness(mask.a * _Smoothness, mapped) * (1.0 - 0.35 * under);
                s.occlusion = i.positionAo.w * lerp(1.0, mask.g, _OcclusionStrength); s.transmission = _Transmission.rgb * base.rgb * mask.b;
                // Deep in the crown the sun is caught by the leaves in front; the shadow map is too coarse for them.
                s.sunVisibility = saturate(0.25 + i.positionAo.w * 0.9);
                if (_Char > 0.004) { PsChar(s, _Char, 0.5); s.transmission *= 1.0 - _Char; }
                if (_Dust > 0.004) { PsDust(s, _Dust, _DustColor.rgb); s.transmission *= 1.0 - 0.6 * _Dust; }
                float film = _Wetness * _WetResponse; if (film > 0.004) PsWet(s, film, 0.0, 0.5, 0.15, _PsLocalWeather.x);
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
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); float turned; float3 p = Blown(v, TransformObjectToWorldNormal(v.normalOS), turned);
                o.positionCS = PsShadowClip(p); o.uv = v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw; return o;
            }
            float4 Frag(Varyings i) : SV_Target { CutLeaf(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a, i.uv); return i.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); float turned; float3 p = Blown(v, TransformObjectToWorldNormal(v.normalOS), turned);
                o.positionCS = TransformWorldToHClip(p); o.uv = v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw; return o;
            }
            float4 Frag(Varyings i) : SV_Target { CutLeaf(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a, i.uv); return i.positionCS.z; }
            ENDHLSL
        }
    }
}
