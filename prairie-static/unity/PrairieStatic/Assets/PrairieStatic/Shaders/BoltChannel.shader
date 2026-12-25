// Lightning channels: ribbons a few centimetres wide, never thinner on screen than about 1.3 pixels, with their true light spread over the pixels they cover.
// The mesh is made once per flash (Game/Effects/BoltChannels.cs); the material block says how bright the stroke is, how far the leader has come and whether the
// branches still carry current. The glow round a channel is the bloom's work and the air's, not painted here.
Shader "PrairieStatic/BoltChannel"
{
    Properties
    {
        _Shine ("x brightness, y share left in branches, z leader", Vector) = (0, 1, 0, 0)
        _Run ("x how far light has run 0..1, y softness of its front", Vector) = (2, 0.02, 0, 0)
        _Tint ("Colour", Vector) = (0.9, 0.95, 1.1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-20" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"
            #include "Include/PrairieAir.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Shine, _Run, _Tint;
            CBUFFER_END

            struct BoltVertex { float3 positionOS : POSITION; float4 along : TEXCOORD0; float4 look : TEXCOORD1; };
            struct BoltPixel { float4 positionCS : SV_POSITION; float3 light : TEXCOORD0; float2 across : TEXCOORD1; };

            BoltPixel Vert(BoltVertex v)
            {
                BoltPixel o; float side = v.along.w < 0.0 ? -1.0 : 1.0, width = abs(v.along.w); float3 p = v.positionOS, eye = normalize(_WorldSpaceCameraPos.xyz - p);
                // The side direction comes from the screen, not the world: a channel that points at the eye must not collapse or twist.
                float4 a = TransformWorldToHClip(p), b = TransformWorldToHClip(p + v.along.xyz * max(1.0, a.w * 0.002)); float2 size = _ScreenParams.xy * 0.5, dir = b.xy / max(b.w, 1e-3) * size - a.xy / max(a.w, 1e-3) * size; float l = length(dir); dir = l > 1e-3 ? dir / l : float2(0.0, 1.0);
                float real_ = width * abs(UNITY_MATRIX_P[1][1]) * size.y / max(a.w, 1.0), drawn = max(real_, 0.65), reach = drawn + 0.8;
                a.xy += float2(-dir.y, dir.x) * side * reach / size * a.w; o.positionCS = a; o.across = float2(side * reach, drawn);

                float gen = v.look.y, bright = v.look.x * _Shine.x * (gen < 0.5 ? 1.0 : _Shine.y); float late = v.look.z;
                // Light runs out along the channel; behind its front a crawler glows on and slowly pales.
                float front = saturate((_Run.x - late) / max(_Run.y, 1e-3)); bright *= front * front * (3.0 - 2.0 * front) * lerp(1.0, 0.35 + 0.65 * exp(-max(0.0, _Run.x - late) * 5.0), step(0.1, _Run.y)); if (_Shine.z > 0.5) bright *= 1.0 + 25.0 * exp(-max(0.0, _Run.x - late) * 40.0);
                float4 air = PsAir(p); o.light = _Tint.rgb * bright * (real_ / drawn) * air.a * exp(-_PsAirTint.rgb * distance(p, _WorldSpaceCameraPos.xyz) * 0.7); if (a.w < 1.0) o.light = 0.0; return o;
            }

            half4 Frag(BoltPixel i) : SV_Target
            {
                float d = abs(i.across.x), k = saturate(i.across.y + 0.5 - d); return half4(min(i.light * k, 4000.0), 0.0);
            }
            ENDHLSL
        }
    }
}
