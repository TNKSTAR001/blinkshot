// Stands in for passes that did not compile and for materials whose shader is missing: loud magenta, as in Unity.
Shader "Hidden/PrairieStatic/Runner/Error"
{
    SubShader
    {
        Pass
        {
            Name "Error"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "PsRunnerCompat.hlsl"
            struct A { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vert(A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return TransformObjectToHClip(i.positionOS); }
            float4 Frag() : SV_Target { return float4(1.0, 0.0, 1.0, 1.0); }
            ENDHLSL
        }
    }
}
