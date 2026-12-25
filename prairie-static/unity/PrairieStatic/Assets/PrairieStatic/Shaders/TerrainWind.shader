// Brings the two latest wind sheets (WindSheet.cs) to the present moment: each is carried along by its own mean wind for as long as it is old, then they are blended.
Shader "PrairieStatic/TerrainWind"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off Blend Off
        Pass
        {
            Name "Wind"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PsFullScreenVert
            #pragma fragment Frag
            #include "Include/PsCore.hlsl"
            TEXTURE2D(_SheetOld); SAMPLER(sampler_SheetOld);
            TEXTURE2D(_SheetNew); SAMPLER(sampler_SheetNew);
            CBUFFER_START(UnityPerMaterial)
                float4 _OldRect, _NewRect, _PlaceRect;   // world xz to uv of each sheet; uv to world xz of the target
                float4 _Age;                             // seconds since each sheet was taken, share of the new one
            CBUFFER_END
            /// Metres per second the pattern at a texel moves: the wind there without its gust.
            float2 Drift(float4 w) { float2 v = w.xy * 100.0; float speed = max(length(v), 0.1); return v * saturate(1.0 - w.z * 50.0 / speed); }
            float4 Frag(PsFullScreen i) : SV_Target
            {
                float2 xz = i.uv * _PlaceRect.xy + _PlaceRect.zw, a = xz * _OldRect.xy + _OldRect.zw, b = xz * _NewRect.xy + _NewRect.zw;
                a -= Drift(SAMPLE_TEXTURE2D_LOD(_SheetOld, sampler_SheetOld, a, 0.0)) * _Age.x * _OldRect.xy; b -= Drift(SAMPLE_TEXTURE2D_LOD(_SheetNew, sampler_SheetNew, b, 0.0)) * _Age.y * _NewRect.xy;
                return lerp(SAMPLE_TEXTURE2D_LOD(_SheetOld, sampler_SheetOld, a, 0.0), SAMPLE_TEXTURE2D_LOD(_SheetNew, sampler_SheetNew, b, 0.0), _Age.z);
            }
            ENDHLSL
        }
    }
}
