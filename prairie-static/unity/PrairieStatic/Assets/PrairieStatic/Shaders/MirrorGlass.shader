// Rear-view mirrors. The far part of what they show (sky, storm, plain ground) comes from the panorama of the surroundings for the exact
// direction each point of the glass reflects; the near part (the side of the truck, the road behind) from a small picture taken at the mirror
// now and then, looked up by the same direction. Bent glass, a shaking arm and drops all bend that direction, so both parts move together.
//   uv 0..1 over the glass, +x to the viewer's right, +y up. _Size metres
Shader "PrairieStatic/MirrorGlass"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (0.86, 0.90, 0.92, 1)
        _Picture ("Small picture, a = something is there", 2D) = "black" {}
        _Size ("Width, height m, curvature 1/m, picture on 0..1", Vector) = (0.17, 0.2, 0, 0)
        _Shake ("Tilt now: right, up, rad; blur; seed", Vector) = (0, 0, 0, 0)
        _Hit0 ("Impact", Vector) = (0, 0, 0, 0)
        _Hit1 ("Impact", Vector) = (0, 0, 0, 0)
        _Dust ("Dirt", Range(0, 1)) = 0
        _Wetness ("Wetness now", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        #include "Include/SurfaceGlass.hlsl"
        TEXTURE2D(_Picture); SAMPLER(sampler_Picture);
        CBUFFER_START(UnityPerMaterial)
        float4x4 _MirrorView;                       // world direction to the picture's clip space
        float4 _Size, _Shake, _Hit0, _Hit1;
        half4 _BaseColor;
        half _Dust, _Wetness;
        CBUFFER_END
        struct MirrorVertex { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct MirrorPixel { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; };
        MirrorPixel MirrorVert(MirrorVertex v)
        {
            MirrorPixel o; UNITY_SETUP_INSTANCE_ID(v); o.positionWS = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.uv = v.uv; return o;
        }
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex MirrorVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(MirrorPixel i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * _Size.xy, span = fwidth(p); float pixel = max(max(span.x, span.y), 1e-5);
                float3 n = normalize(i.normalWS), v = normalize(i.positionWS - _WorldSpaceCameraPos), right = normalize(cross(float3(0, 1, 0), -n)), up = cross(-n, right);
                float crack = 0.0; float2 tilt = 0.0; PsGlassStar(p, _Hit0, pixel, crack, tilt); PsGlassStar(p, _Hit1, pixel, crack, tilt);
                float3 drops = 0.0; if (_Wetness > 0.02) drops = PsGlassDrops(p + _Shake.w, _Wetness * 0.8, pixel);
                float2 lean = p * _Size.z + _Shake.xy + tilt * 0.9 - drops.xy * (0.35 * drops.z);
                float3 m = normalize(n + right * lean.x + up * lean.y), r = reflect(v, m);
                float edge = min(min(i.uv.x, 1.0 - i.uv.x) * _Size.x, min(i.uv.y, 1.0 - i.uv.y) * _Size.y);        // silvering dies a millimetre before the rim
                float3 seen = PsEnvReflection(r, 0.985 - 0.25 * drops.z); float4 clip = mul(_MirrorView, float4(r, 0.0));
                if (_Size.w > 0.0 && clip.w > 0.02)
                {
                    float2 q = clip.xy / clip.w * 0.5 + 0.5, k = min(q, 1.0 - q); float2 b = float2(0.35, 0.35) * _Shake.z / _Size.xy * pixel;
                    float4 c = SAMPLE_TEXTURE2D_LOD(_Picture, sampler_Picture, q + b, 0.0) * 0.5 + SAMPLE_TEXTURE2D_LOD(_Picture, sampler_Picture, q - b, 0.0) * 0.5;
                    float on = _Size.w * saturate(min(k.x, k.y) * 40.0) * c.a; seen = lerp(seen, c.rgb / max(c.a, 1e-3), on);
                }
                float3 color = seen * _BaseColor.rgb * 0.86; float cloud = PsCloudShadow(i.positionWS); float3 white = PsIrradiance(n);
                float grime = saturate(_Dust * (0.10 + 0.5 * PsGlassHash(floor(p * 900.0)).x * saturate(1.0 - edge * 40.0)) * (1.0 - 0.8 * _Wetness)); color = lerp(color, white * float3(0.34, 0.28, 0.21), grime);
                color = lerp(color, white * 0.55, saturate(crack) * 0.75); color = lerp(white * 0.03, color, saturate(edge * 900.0 - 0.4)); return half4(color + cloud * 0.0, 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex MirrorVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            float DepthFrag(MirrorPixel i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
