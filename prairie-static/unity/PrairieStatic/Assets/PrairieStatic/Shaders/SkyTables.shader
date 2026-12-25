Shader "PrairieStatic/SkyTables"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off Blend Off
        Pass
        {
            Name "SkyView"
            HLSLPROGRAM
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/StormSky.hlsl"
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float3 through; bool ground; float3 dir = SkyViewDir(i.uv); float3 l = SkyIntegrate(0.03, dir, 32, through, ground);
                // Rows below the horizon hold only the air in front of the ground; the plain itself is added where it is drawn.
                return float4(l, 1.0);
            }
            ENDHLSL
        }
    }
}
