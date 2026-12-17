#ifndef NML_SOLDIER_INPUT_INCLUDED
#define NML_SOLDIER_INPUT_INCLUDED

// Material data of NoMansLand/Soldier. It stands in for URP's LitInput.hlsl inside URP's own pass files (same function
// names), so shadows, depth and lighting are URP's and every pass shares one constant buffer (SRP batcher).
#define UNIVERSAL_LIT_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SurfaceType.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _BaseMap_TexelSize;
half4 _BaseColor;
half4 _EmissionColor;
half4 _ShineColor;
half _Cutoff;
half _Smoothness;
half _Metallic;
half _BumpScale;
half _OcclusionStrength;
half _Gloss;
half _Fill;
half _Rim;
half _Glint;
half _Skin;
half _ClearAir;
UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

TEXTURE2D(_OcclusionMap);       SAMPLER(sampler_OcclusionMap);
TEXTURE2D(_MetallicGlossMap);   SAMPLER(sampler_MetallicGlossMap);

half4 SampleMetallicSpecGloss(float2 uv, half albedoAlpha)
{
    #ifdef _METALLICSPECGLOSSMAP
    half4 mg = half4(SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv));
    mg.a *= _Smoothness;
    return mg;
    #else
    return half4(_Metallic.rrr, _Smoothness);
    #endif
}

half SampleOcclusion(float2 uv)
{
    #ifdef _OCCLUSIONMAP
    return LerpWhiteTo(SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv).g, _OcclusionStrength);
    #else
    return half(1.0);
    #endif
}

// How much of this spot is bare skin (pink: more red than green and blue). Only materials with a real face use it.
half SkinMask(half3 paint)
{
    return _Skin * smoothstep(half(0.045), half(0.16), paint.r - max(paint.g, paint.b));
}

inline void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData s)
{
    half4 tex = SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    half4 mg = SampleMetallicSpecGloss(uv, tex.a);
    half skin = SkinMask(tex.rgb);
    s.alpha = Alpha(tex.a, _BaseColor, _Cutoff);
    s.albedo = tex.rgb * _BaseColor.rgb;       // the original colours, never changed
    s.metallic = mg.r;
    s.specular = half3(0.0, 0.0, 0.0);
    s.smoothness = lerp(saturate(mg.a + _Gloss * (half(1.0) - mg.a)), half(0.42), skin);
    s.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    s.occlusion = SampleOcclusion(uv);
    s.emission = SampleEmission(uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));
    s.clearCoatMask = half(0.0);
    s.clearCoatSmoothness = half(0.0);
}

void ApplyPerPixelDisplacement(half3 viewDirTS, inout float2 uv) { }

#endif
