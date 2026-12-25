// Panes, side windows, lamp lenses. UVs are metres on the pane, y up. Front faces look outward; seen from behind (from inside a cab or a
// room) the pane mirrors much less, because what it would mirror there is dark.
//   _BaseColor   tint: rgb what colour passes, a how strongly (0 = clear). Dark film on a rear window: (0.02, 0.02, 0.02, 0.8)
//   _BaseMap     what lies on the glass: rgb its colour, a how much it covers. Leave it out for a clean pane
//   _Hit0..3     impacts: xy place on the pane in metres, z reach of the cracks in metres (0 = none), w any number 0..1
Shader "PrairieStatic/Glass"
{
    Properties
    {
        _BaseMap ("Dirt: colour, cover", 2D) = "black" {}
        _BaseColor ("Tint and its strength", Color) = (0.86, 0.92, 0.9, 0.12)
        _NormalMap ("Normal, linear, +Y", 2D) = "bump" {}
        _NormalScale ("Waviness", Float) = 1
        _MaskMap ("Metallic, occlusion, height, smoothness", 2D) = "white" {}
        _Smoothness ("Smoothness", Range(0, 1)) = 0.97
        _Reflectance ("Reflectance straight on", Range(0, 0.2)) = 0.08
        _InnerMirror ("Reflection left when seen from behind", Range(0, 1)) = 0.2
        [HDR] _Emission ("Light given off", Color) = (0, 0, 0, 1)
        _Dust ("Dust and dirt now, multiplies the map", Range(0, 4)) = 1
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 1
        _Wetness ("Wetness now", Range(0, 1)) = 0
        _Fog ("Breath and mist on the inside", Range(0, 1)) = 0
        _Hit0 ("Impact", Vector) = (0, 0, 0, 0)
        _Hit1 ("Impact", Vector) = (0, 0, 0, 0)
        _Hit2 ("Impact", Vector) = (0, 0, 0, 0)
        _Hit3 ("Impact", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieLighting.hlsl"
            #include "Include/SurfaceGlass.hlsl"

            TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _Hit0, _Hit1, _Hit2, _Hit3;
            half4 _BaseColor, _Emission;
            half _NormalScale, _Smoothness, _Reflectance, _InnerMirror, _Dust, _WetResponse, _Wetness, _Fog;
            CBUFFER_END

            struct GlassVertex { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct GlassPixel { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; float4 positionCloud : TEXCOORD1; float3 normalWS : TEXCOORD2; float4 tangentWS : TEXCOORD3; };

            GlassPixel Vert(GlassVertex v)
            {
                GlassPixel o; UNITY_SETUP_INSTANCE_ID(v); float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p); o.positionCloud = float4(p, PsCloudShadow(p)); o.uv = float4(v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw, v.uv);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * unity_WorldTransformParams.w); return o;
            }

            half4 Frag(GlassPixel i, bool facing : SV_IsFrontFace) : SV_Target
            {
                float2 p = i.uv.zw, span = fwidth(p); float pixel = max(max(span.x, span.y), 1e-5);
                half4 dirt = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy), mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv.xy);
                float3 slope = PsNormalMap(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uv.xy), _NormalScale);
                float crack = 0.0; float2 tilt = 0.0;
                PsGlassStar(p, _Hit0, pixel, crack, tilt); PsGlassStar(p, _Hit1, pixel, crack, tilt); PsGlassStar(p, _Hit2, pixel, crack, tilt); PsGlassStar(p, _Hit3, pixel, crack, tilt);
                float film = saturate(_Wetness * _WetResponse); float3 drops = 0.0; if (film > 0.004) drops = PsGlassDrops(p, film, pixel);

                float side = facing ? 1.0 : -1.0; float3 n = normalize(i.normalWS) * side, t = normalize(i.tangentWS.xyz), b = cross(normalize(i.normalWS), t) * i.tangentWS.w;
                float3 lens = -(t * drops.x + b * drops.y);                                          // how the water bends light, in world space
                PsSurface s = PsNewSurface(i.positionCloud.xyz, n); s.cloud = i.positionCloud.w; s.occlusion = 1.0; s.reflectance = _Reflectance;
                s.normalWS = normalize(PsTangentToWorld(float3(slope.xy + tilt, slope.z), n, i.tangentWS) - lens * (0.55 * drops.z));

                // Dirt is loosened where water stands; cracks and fog are white because they scatter.
                float cover = saturate(dirt.a * _Dust) * (1.0 - 0.7 * drops.z), white = saturate(max(crack, _Fog * (1.0 - 0.8 * drops.z) * 0.85)), veil = 1.0 - (1.0 - cover) * (1.0 - white);
                s.albedo = lerp(dirt.rgb, lerp(0.55, 0.85, crack), white / max(veil, 1e-3)); s.transmission = s.albedo * 0.45;
                s.smoothness = lerp(mask.a * _Smoothness, 0.97, drops.z) * (1.0 - 0.5 * white);

                float3 diffuse, mirrored; PsShadeParts(s, i.positionCS.xy, diffuse, mirrored);
                float share = PsRespond(s).mirror.g, inner = facing ? 1.0 : _InnerMirror;
                // A drop shows the world upside down: bright sky in its lower half, dark ground in its upper.
                float3 through = PsSky(normalize(-s.viewWS + lens * -1.5)) * (drops.z * 0.75);
                float3 pass = 1.0 - _BaseColor.a * (1.0 - _BaseColor.rgb);
                float left = dot(pass, float3(0.3, 0.55, 0.15)) * (1.0 - veil) * (1.0 - share * inner) * (1.0 - 0.75 * drops.z), alpha = 1.0 - left;
                float3 color = diffuse * veil + mirrored * inner + through * (1.0 - veil) + _Emission.rgb;
                float4 air = PsAir(s.positionWS); color = color * air.a + air.rgb * alpha;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
