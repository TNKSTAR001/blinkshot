// Buildings. One mesh holds hundreds of pieces; each vertex names its piece in uv2.x, and the state texture of the building says where that piece is
// now, how wet, sooty and dusty it is and how much daylight reaches it. A house therefore comes apart without a single vertex being rewritten.
//
//   _PoseMap, 256 wide, RGBA float. Piece i lives in column i % 256 of block i / 256; a block has four rows:
//     0  xyz position in the building, w 0 = not there, 1 = there
//     1  rotation (quaternion)
//     2  wetness, soot, dust, mud
//     3  x share of daylight that reaches it (rooms and frames), y curl and z fold of a bent sheet in 1/m and radians, w flutter in metres
//   last row: paints. rgb multiplies the surface, a multiplies its gloss.
// uv2.y  whole part: number of the paint, fraction: how far this vertex takes part in flutter.
// Vertex colour: r sky it can see, g dirt and wear, b where water gathers, a streaks below edges and sills.
Shader "PrairieStatic/StructureLit"
{
    Properties
    {
        _BaseMap ("Base colour", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _NormalMap ("Normal, linear, +Y", 2D) = "bump" {}
        _NormalScale ("Normal strength", Float) = 1
        _MaskMap ("Metallic, occlusion, height, smoothness", 2D) = "white" {}
        _GrimeMap ("Streaks, drips, blotches, tone", 2D) = "black" {}
        _Grime ("Strength of streaks and dirt", Range(0, 2)) = 1
        _GrimeColor ("Dirt splashed up from the ground", Color) = (0.36, 0.29, 0.21, 1)
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.35
        _OcclusionStrength ("Occlusion strength", Range(0, 1)) = 1
        _Reflectance ("Reflectance of non-metal", Range(0, 0.2)) = 0.04
        [HDR] _Emission ("Emission, times the paint", Color) = (0, 0, 0, 1)
        _Porosity ("Porosity: 0 glass and paint, 0.5 concrete, 1 bare wood", Range(0, 1)) = 0.3
        _WetResponse ("Share of the rain that reaches it", Range(0, 1)) = 1
        _DustColor ("Dust colour", Color) = (0.55, 0.45, 0.34, 1)
        _MudColor ("Mud colour", Color) = (0.32, 0.23, 0.16, 1)
        _Transmission ("Light through a thin sheet", Color) = (0, 0, 0, 0)
        _Cutoff ("Cutoff, 0 = solid", Float) = 0
        _Sheet ("Thin, seen from both sides", Float) = 0
        _Cull ("Cull: 0 off, 2 back", Float) = 2
        _PoseMap ("State per piece", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Include/PsCore.hlsl"
        #include "Include/PrairieLighting.hlsl"
        TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);
        TEXTURE2D(_GrimeMap);  SAMPLER(sampler_GrimeMap);
        TEXTURE2D_FLOAT(_PoseMap);
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST, _PoseMap_TexelSize;
        half4 _BaseColor, _Emission, _DustColor, _MudColor, _Transmission, _GrimeColor;
        half _Metallic, _Smoothness, _NormalScale, _OcclusionStrength, _Reflectance, _WetResponse, _Porosity, _Grime, _Cutoff, _Sheet, _Cull;
        CBUFFER_END

        float3 PieceTurn(float4 q, float3 v) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }
        /// Component space to building space. Returns false for a piece that is not there.
        bool PiecePlace(float2 id, inout float3 p, inout float3 n, inout float3 t, out float4 state, out float4 extra)
        {
            int i = int(id.x + 0.5); int2 at = int2(i & 255, (i >> 8) * 4);
            float4 place = LOAD_TEXTURE2D_LOD(_PoseMap, at, 0), turn = LOAD_TEXTURE2D_LOD(_PoseMap, at + int2(0, 1), 0);
            state = LOAD_TEXTURE2D_LOD(_PoseMap, at + int2(0, 2), 0); extra = LOAD_TEXTURE2D_LOD(_PoseMap, at + int2(0, 3), 0);
            if (place.w < 0.5) return false;
            // a bent sheet: curled along its height, folded where it caught on something
            float own = frac(id.x * 0.754877 + 0.31), crease = p.y - (own - 0.5) * 0.7; p.z += extra.y * p.y * p.y + extra.z * max(crease, 0.0); n = normalize(n - float3(0.0, (2.0 * extra.y * p.y + extra.z * step(0.0, crease)) * sign(n.z) * step(0.5, abs(n.z)), 0.0));
            float loose = frac(id.y) * extra.w, w = _PsTime.x * 6.2831853; p.z += loose * (0.6 * sin(w * 2.1 + own * 40.0 + p.y * 3.0) + 0.4 * sin(w * 5.3 + p.x * 7.0 + own * 90.0)); p.x += loose * 0.35 * sin(w * 3.1 + own * 70.0 + p.y * 2.0);
            p = place.xyz + PieceTurn(turn, p); n = PieceTurn(turn, n); t = PieceTurn(turn, t); return true;
        }
        half4 PiecePaint(float2 id) { return LOAD_TEXTURE2D_LOD(_PoseMap, int2(int(id.y), int(_PoseMap_TexelSize.w) - 1), 0); }

        struct PieceVertex { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; half4 color : COLOR; };
        struct PiecePixel
        {
            float4 positionCS : SV_POSITION; float4 uvGrime : TEXCOORD0; float4 positionCloud : TEXCOORD1; float4 normalDay : TEXCOORD2; float4 tangentWS : TEXCOORD3; half4 color : TEXCOORD4; half4 state : TEXCOORD5; half4 paint : TEXCOORD6;
        };
        PiecePixel PieceVert(PieceVertex v)
        {
            PiecePixel o = (PiecePixel)0; float3 p = v.positionOS.xyz, n = v.normalOS, t = v.tangentOS.xyz; float4 state, extra;
            if (!PiecePlace(v.uv2, p, n, t, state, extra)) { o.positionCS = float4(0.0, 0.0, -8.0, 1.0); return o; }   // behind every camera: the triangle is dropped
            float3 world = TransformObjectToWorld(p); o.positionCloud = float4(world, PsCloudShadow(world)); o.positionCS = TransformWorldToHClip(world);
            o.normalDay = float4(TransformObjectToWorldNormal(n), extra.x); o.tangentWS = float4(TransformObjectToWorldDir(t), v.tangentOS.w); o.uvGrime = float4(v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw, v.uv * 0.25 + frac(float2(unity_ObjectToWorld[0][3], unity_ObjectToWorld[2][3]) * 0.0371));
            o.color = v.color; o.state = state; o.paint = PiecePaint(v.uv2); return o;
        }

        PsSurface PieceSurface(PiecePixel i, bool facing)
        {
            float2 uv = i.uvGrime.xy; half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor, mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv), grime = SAMPLE_TEXTURE2D(_GrimeMap, sampler_GrimeMap, i.uvGrime.zw);
            float3 mapped = PsNormalMap(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), _NormalScale);
            if (_Cutoff > 0.0) clip(base.a - _Cutoff);
            float3 n = normalize(i.normalDay.xyz); if (_Sheet > 0.5 && !facing) n = -n;
            PsSurface s = PsNewSurface(i.positionCloud.xyz, n); s.cloud = i.positionCloud.w; s.normalWS = PsTangentToWorld(mapped, n, i.tangentWS); s.hidden = PsHiddenBumps(mapped);
            s.albedo = base.rgb * i.paint.rgb; s.metallic = mask.r * _Metallic; s.smoothness = mask.a * _Smoothness * i.paint.a; s.reflectance = _Reflectance;
            s.cavity = lerp(1.0, mask.g, _OcclusionStrength); s.occlusion = i.color.r * s.cavity * i.normalDay.w; s.sunVisibility = saturate(i.normalDay.w * 3.0);
            // years of weather: slow change of tone, runs below sills and edges, soil splashed up the first half metre
            float runs = i.color.a * saturate(grime.r * 1.3 + grime.g * 0.6) * _Grime, splash = saturate(i.color.g * (0.35 + 0.9 * grime.b) * 1.1 - 0.08) * _Grime;
            s.albedo *= (1.0 + (grime.a - 0.5) * 0.22 * _Grime) * (1.0 - 0.42 * runs); s.albedo = lerp(s.albedo, _GrimeColor.rgb * (0.55 + 0.9 * PsLuminance(s.albedo)), splash * 0.62); s.smoothness *= 1.0 - 0.45 * max(runs, splash);
            s.transmission = _Transmission.rgb * s.albedo; s.emission = _Emission.rgb * i.paint.rgb;
            if (i.state.g > 0.004) PsChar(s, i.state.g, mask.b);
            if (i.state.b > 0.004) PsDust(s, i.state.b * (0.6 + 0.8 * i.color.g), _DustColor.rgb);
            if (i.state.a > 0.004) PsMud(s, i.state.a * (0.4 + 1.2 * i.color.g), mask.b, _MudColor.rgb, saturate(i.state.r * 1.5));
            float film = i.state.r * _WetResponse; if (film > 0.004) PsWet(s, film * (0.85 + 0.3 * i.color.b), 0.0, mask.b, _Porosity, _PsLocalWeather.x * saturate(i.normalDay.w * 1.5 - 0.5));
            return s;
        }

        struct PieceCaster { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
        struct PieceCastPixel { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
        bool CasterPlace(PieceCaster v, out float3 world, out float2 uv)
        {
            float3 p = v.positionOS.xyz, n = v.normalOS, t = float3(1.0, 0.0, 0.0); float4 state, extra; uv = v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw; bool there = PiecePlace(v.uv2, p, n, t, state, extra); world = TransformObjectToWorld(p); return there;
        }
        PieceCastPixel PieceShadowVert(PieceCaster v) { PieceCastPixel o; float3 world; o.positionCS = CasterPlace(v, world, o.uv) ? PsShadowClip(world) : float4(0.0, 0.0, -8.0, 1.0); return o; }
        PieceCastPixel PieceDepthVert(PieceCaster v) { PieceCastPixel o; float3 world; o.positionCS = CasterPlace(v, world, o.uv) ? TransformWorldToHClip(world) : float4(0.0, 0.0, -8.0, 1.0); return o; }
        float4 PieceCastFrag(PieceCastPixel i) : SV_Target { if (_Cutoff > 0.0) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff); return i.positionCS.z; }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PieceVert
            #pragma fragment Frag
            half4 Frag(PiecePixel i, bool facing : SV_IsFrontFace) : SV_Target { PsSurface s = PieceSurface(i, facing); return half4(PsShade(s, i.positionCS.xy), 1.0); }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PieceShadowVert
            #pragma fragment PieceCastFrag
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PieceDepthVert
            #pragma fragment PieceCastFrag
            ENDHLSL
        }
    }
}
