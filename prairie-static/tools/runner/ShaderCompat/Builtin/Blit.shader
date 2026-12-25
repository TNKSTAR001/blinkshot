// CommandBuffer.Blit and Graphics.Blit without a material.
Shader "Hidden/PrairieStatic/Runner/Blit"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            Name "Copy"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "PsRunnerCompat.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex); float4 _MainTex_ST;
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V Vert(uint id : SV_VertexID) { V o; float2 uv = float2((id << 1) & 2, id & 2); o.positionCS = float4(uv * 2.0 - 1.0, 1.0, 1.0); o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw; return o; }
            float4 Frag(V i) : SV_Target { return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, i.uv, 0.0); }
            ENDHLSL
        }
    }
}
