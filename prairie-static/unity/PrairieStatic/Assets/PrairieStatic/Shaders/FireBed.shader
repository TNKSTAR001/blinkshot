// The ground under a fire: black char crossed by glowing cracks that brighten in the wind and die to grey. Laid on the ground as one quad per burning cell
// (Game/Effects/FireFlames.cs). Covers with char and adds glow in one premultiplied draw.
Shader "PrairieStatic/FireBed"
{
    Properties
    {
        _Glow ("Brightness of embers", Float) = 3.2
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Glow;
            CBUFFER_END

            struct BedVertex { float3 positionOS : POSITION; float4 color : COLOR; float4 shape : TEXCOORD0; uint id : SV_VertexID; };
            struct BedPixel { float4 positionCS : SV_POSITION; float4 place : TEXCOORD0; float4 look : TEXCOORD1; float3 light : TEXCOORD2; float4 air : TEXCOORD3; };

            BedPixel Vert(BedVertex v)
            {
                BedPixel o; float2 corner = float2(v.id & 1u, (v.id >> 1) & 1u) * 2.0 - 1.0; float s = sin(v.shape.y), c = cos(v.shape.y); float2 flat = float2(corner.x * c - corner.y * s, corner.x * s + corner.y * c) * v.shape.x;
                float3 p = v.positionOS + float3(flat.x, dot(flat, v.shape.zw), flat.y); o.positionCS = TransformWorldToHClip(p); o.place = float4(corner, p.xz); o.look = v.color; o.light = PsIrradiance(float3(0, 1, 0)) + PsSun(p) * saturate(_PsSunDir.y);
                o.air = PsAir(p); o.air.a *= exp(-_PsAirTint.g * distance(p, _WorldSpaceCameraPos.xyz)); return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y); }

            half4 Frag(BedPixel i) : SV_Target
            {
                float2 q = fmod(i.place.zw, 512.0); float big = Noise(q * 0.9), mid = Noise(q * 3.1 + 11.0), fine = Noise(q * 11.0 + 5.0), breath = Noise(q * 0.5 + float2(_PsTime.x * 0.7, _PsTime.x * 0.23));
                float r = length(i.place.xy), edge = saturate((1.0 - r) * 2.6 + (big - 0.5) * 1.1), cover = smoothstep(0.05, 0.55, edge) * i.look.g; if (cover < 0.004) discard;
                // Glow lives in the cracks between clumps: thin lines where two scales of noise cross their middle.
                float crack = 1.0 - saturate(abs(mid - 0.5) * 5.0), grain = saturate(1.6 * fine - 0.35), heat = saturate(i.look.r * (0.55 + 0.9 * breath)) * edge, live = saturate(crack * grain * 1.5 + heat - 0.72) * heat;
                float3 ember = float3(1.0, 0.21 + 0.22 * live, 0.03 + 0.05 * live) * (live * live * _Glow * 2.2); float3 ash = lerp(float3(0.018, 0.016, 0.015), float3(0.12, 0.115, 0.11), saturate((fine - 0.45) * 1.6) * (0.35 + 0.4 * (1.0 - i.look.r))) * i.light;
                float3 color = ash + ember; color = color * i.air.a + i.air.rgb; return half4(color * cover * 0.92, cover * 0.92);
            }
            ENDHLSL
        }
    }
}
