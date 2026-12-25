// Things that give off light and are too small or too thin to have a surface: molten drops, embers, arcs, and the light that air scatters round a bright source.
// Additive. Streaks are drawn from head to tail with their true width, or a pixel wide and dimmer by the same amount when they are finer than that.
Shader "PrairieStatic/ParticleSpark"
{
    Properties
    {
        _Soft ("Fade against solid things (0 off)", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+40" }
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
            float _Soft;
            CBUFFER_END

            struct SparkVertex { float3 positionOS : POSITION; float4 color : COLOR; float4 tail : TEXCOORD0; float4 look : TEXCOORD1; uint id : SV_VertexID; };
            struct SparkPixel
            {
                float4 positionCS : SV_POSITION;
                float4 light : TEXCOORD0;    // rgb brightness, w look
                float4 uv : TEXCOORD1;       // xy across and along in half widths, z half length in half widths, w softness 1 / m
                float4 screen : TEXCOORD2;   // xy times w, w distance along the view
            };

            SparkPixel Vert(SparkVertex v)
            {
                SparkPixel o; float2 corner = float2(v.id & 1u, (v.id >> 1) & 1u) * 2.0 - 1.0; float3 head = v.positionOS, eye = normalize(_WorldSpaceCameraPos.xyz - head), right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float depth = max(dot(head - _WorldSpaceCameraPos.xyz, -UNITY_MATRIX_V[2].xyz), 0.05), pixel = 2.0 * depth / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y), radius = v.tail.w, shine = v.look.x; float3 p; o.uv = 0.0; float4 air = PsAir(head);
                if (v.look.y > 0.5 && v.look.y < 1.5) { p = head + (right * corner.x + up * corner.y) * radius; o.uv = float4(corner, 1.0, v.look.z > 0.0 ? _Soft / v.look.z : 0.0); o.light.w = 1.0; }
                else
                {
                    // Half of what is lost to a pixel's minimum width is kept as brightness, so the total light stays the same at any distance.
                    float least = 0.65 * pixel, half_ = max(radius, least); shine *= radius / half_; if (v.look.y < 0.5) shine *= min(1.0, radius / half_ * 4.0 + 0.25); float3 tail = v.tail.xyz, flat = tail - eye * dot(tail, eye); float l = length(flat); float3 along = l > 1e-4 ? flat / l : up, side = normalize(cross(along, eye));
                    float reach = half_ * 1.6; p = head + (corner.y > 0.0 ? 0.0 : 1.0) * tail + side * (corner.x * reach) + along * (corner.y > 0.0 ? -reach : reach);
                    o.uv = float4(corner.x * 1.6, corner.y > 0.0 ? -1.6 : l / half_ + 1.6, l / half_, 0.0); o.light.w = v.look.y;
                }
                o.positionCS = TransformWorldToHClip(p); o.screen = float4((o.positionCS.x + o.positionCS.w) * 0.5, (o.positionCS.y * _ProjectionParams.x + o.positionCS.w) * 0.5, 0.0, o.positionCS.w);
                o.light.rgb = v.color.rgb * v.color.rgb * shine * air.a * exp(-_PsAirTint.rgb * distance(head, _WorldSpaceCameraPos.xyz)); return o;
            }

            half4 Frag(SparkPixel i) : SV_Target
            {
                float k;
                if (i.light.w > 0.5 && i.light.w < 1.5)
                {
                    float r = length(i.uv.xy); if (r >= 1.0) discard; k = 1.0 - r; k = k * k * 0.075 / (r + 0.075); if (i.uv.w > 0.0) { float scene = LinearEyeDepth(SampleSceneDepth(i.screen.xy / i.screen.w), _ZBufferParams); k *= saturate((scene - i.screen.w) * i.uv.w + 0.5); }
                }
                else
                {
                    // Distance to the line from head to tail; a streak fades toward its tail, an arc does not.
                    float t = clamp(i.uv.y, 0.0, i.uv.z), d = length(float2(i.uv.x, i.uv.y - t)); k = exp(-d * d * 1.7) - 0.013; if (i.light.w < 0.5) { float a = i.uv.z > 0.0 ? t / i.uv.z : 0.0; k *= 1.0 - 0.85 * a; }
                }
                return half4(i.light.rgb * max(k, 0.0), 0.0);
            }
            ENDHLSL
        }
    }
}
