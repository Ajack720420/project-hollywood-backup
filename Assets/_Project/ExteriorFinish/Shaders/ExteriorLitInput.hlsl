#ifndef UNIVERSAL_LIT_INPUT_INCLUDED
#define UNIVERSAL_LIT_INPUT_INCLUDED

// Project Hollywood exterior finish. This is URP 17.5's LitInput.hlsl with the finish constants added to the material
// buffer and the finish functions at the end. It takes LitInput's include guard, so URP's own pass files (shadow
// caster, depth, depth normals, meta, motion vectors) compile against it unchanged, and every pass of
// ExteriorLit.shader sees the same UnityPerMaterial layout (the SRP batcher needs that). When URP is upgraded, copy its
// LitInput.hlsl again and put back the parts marked "exterior finish".

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ParallaxMapping.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SurfaceType.hlsl"

#if defined(_DETAIL_MULX2) || defined(_DETAIL_SCALED)
#define _DETAIL
#endif

// NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _BaseMap_TexelSize;
float4 _DetailAlbedoMap_ST;
half4 _BaseColor;
half4 _SpecColor;
half4 _EmissionColor;
half _Cutoff;
half _Smoothness;
half _Metallic;
half _BumpScale;
half _Parallax;
half _OcclusionStrength;
half _ClearCoatMask;
half _ClearCoatSmoothness;
half _DetailAlbedoMapScale;
half _DetailNormalMapScale;
// --- exterior finish ---
float4 _FinishScale;     // x: cloud tiles per metre, y: run tiles per metre across, z: run tiles per metre down
half4 _FinishGrime;      // rgb: what splash grime multiplies the surface by, a: how much
half4 _FinishStreak;     // rgb: what run-off multiplies the surface by, a: how much
half4 _FinishGrowth;     // rgb: moss/algae colour, a: how much
half4 _FinishLevels;     // x: sky occlusion on ambient light, y: sky occlusion on the colour, z: corner dirt, w: tonal drift
half4 _FinishWetness;    // x: how readily grime and run-off hold damp, y: the smoothness damp reaches
// --- end of exterior finish ---
UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

// NOTE: Do not ifdef the properties for dots instancing, but ifdef the actual usage.
// Otherwise you might break CPU-side as property constant-buffer offsets change per variant.
// NOTE: Dots instancing is orthogonal to the constant buffer above.
#ifdef UNITY_DOTS_INSTANCING_ENABLED

UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _SpecColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _EmissionColor)
    UNITY_DOTS_INSTANCED_PROP(float , _Cutoff)
    UNITY_DOTS_INSTANCED_PROP(float , _Smoothness)
    UNITY_DOTS_INSTANCED_PROP(float , _Metallic)
    UNITY_DOTS_INSTANCED_PROP(float , _BumpScale)
    UNITY_DOTS_INSTANCED_PROP(float , _Parallax)
    UNITY_DOTS_INSTANCED_PROP(float , _OcclusionStrength)
    UNITY_DOTS_INSTANCED_PROP(float , _ClearCoatMask)
    UNITY_DOTS_INSTANCED_PROP(float , _ClearCoatSmoothness)
    UNITY_DOTS_INSTANCED_PROP(float , _DetailAlbedoMapScale)
    UNITY_DOTS_INSTANCED_PROP(float , _DetailNormalMapScale)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

static float4 unity_DOTS_Sampled_BaseColor;
static float4 unity_DOTS_Sampled_SpecColor;
static float4 unity_DOTS_Sampled_EmissionColor;
static float  unity_DOTS_Sampled_Cutoff;
static float  unity_DOTS_Sampled_Smoothness;
static float  unity_DOTS_Sampled_Metallic;
static float  unity_DOTS_Sampled_BumpScale;
static float  unity_DOTS_Sampled_Parallax;
static float  unity_DOTS_Sampled_OcclusionStrength;
static float  unity_DOTS_Sampled_ClearCoatMask;
static float  unity_DOTS_Sampled_ClearCoatSmoothness;
static float  unity_DOTS_Sampled_DetailAlbedoMapScale;
static float  unity_DOTS_Sampled_DetailNormalMapScale;

void SetupDOTSLitMaterialPropertyCaches()
{
    unity_DOTS_Sampled_BaseColor            = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
    unity_DOTS_Sampled_SpecColor            = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SpecColor);
    unity_DOTS_Sampled_EmissionColor        = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissionColor);
    unity_DOTS_Sampled_Cutoff               = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Cutoff);
    unity_DOTS_Sampled_Smoothness           = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Smoothness);
    unity_DOTS_Sampled_Metallic             = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Metallic);
    unity_DOTS_Sampled_BumpScale            = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _BumpScale);
    unity_DOTS_Sampled_Parallax             = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Parallax);
    unity_DOTS_Sampled_OcclusionStrength    = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _OcclusionStrength);
    unity_DOTS_Sampled_ClearCoatMask        = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _ClearCoatMask);
    unity_DOTS_Sampled_ClearCoatSmoothness  = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _ClearCoatSmoothness);
    unity_DOTS_Sampled_DetailAlbedoMapScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _DetailAlbedoMapScale);
    unity_DOTS_Sampled_DetailNormalMapScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _DetailNormalMapScale);
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSLitMaterialPropertyCaches()

#define _BaseColor              unity_DOTS_Sampled_BaseColor
#define _SpecColor              unity_DOTS_Sampled_SpecColor
#define _EmissionColor          unity_DOTS_Sampled_EmissionColor
#define _Cutoff                 unity_DOTS_Sampled_Cutoff
#define _Smoothness             unity_DOTS_Sampled_Smoothness
#define _Metallic               unity_DOTS_Sampled_Metallic
#define _BumpScale              unity_DOTS_Sampled_BumpScale
#define _Parallax               unity_DOTS_Sampled_Parallax
#define _OcclusionStrength      unity_DOTS_Sampled_OcclusionStrength
#define _ClearCoatMask          unity_DOTS_Sampled_ClearCoatMask
#define _ClearCoatSmoothness    unity_DOTS_Sampled_ClearCoatSmoothness
#define _DetailAlbedoMapScale   unity_DOTS_Sampled_DetailAlbedoMapScale
#define _DetailNormalMapScale   unity_DOTS_Sampled_DetailNormalMapScale

#endif

TEXTURE2D(_ParallaxMap);        SAMPLER(sampler_ParallaxMap);
TEXTURE2D(_OcclusionMap);       SAMPLER(sampler_OcclusionMap);
TEXTURE2D(_DetailMask);         SAMPLER(sampler_DetailMask);
TEXTURE2D(_DetailAlbedoMap);    SAMPLER(sampler_DetailAlbedoMap);
TEXTURE2D(_DetailNormalMap);    SAMPLER(sampler_DetailNormalMap);
TEXTURE2D(_MetallicGlossMap);   SAMPLER(sampler_MetallicGlossMap);
TEXTURE2D(_SpecGlossMap);       SAMPLER(sampler_SpecGlossMap);
TEXTURE2D(_ClearCoatMap);       SAMPLER(sampler_ClearCoatMap);
// --- exterior finish: read with URP's shared sampler_LinearRepeat (GlobalSamplers.hlsl), so it takes no sampler slot of its own.
TEXTURE2D(_FinishNoise);

#ifdef _SPECULAR_SETUP
    #define SAMPLE_METALLICSPECULAR(uv) SAMPLE_TEXTURE2D(_SpecGlossMap, sampler_SpecGlossMap, uv)
#else
    #define SAMPLE_METALLICSPECULAR(uv) SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv)
#endif

half4 SampleMetallicSpecGloss(float2 uv, half albedoAlpha)
{
    half4 specGloss;

#ifdef _METALLICSPECGLOSSMAP
    specGloss = half4(SAMPLE_METALLICSPECULAR(uv));
    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
        specGloss.a = albedoAlpha * _Smoothness;
    #else
        specGloss.a *= _Smoothness;
    #endif
#else // _METALLICSPECGLOSSMAP
    #if _SPECULAR_SETUP
        specGloss.rgb = _SpecColor.rgb;
    #else
        specGloss.rgb = _Metallic.rrr;
    #endif

    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
        specGloss.a = albedoAlpha * _Smoothness;
    #else
        specGloss.a = _Smoothness;
    #endif
#endif

    return specGloss;
}

half SampleOcclusion(float2 uv)
{
    #ifdef _OCCLUSIONMAP
        half occ = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv).g;
        return LerpWhiteTo(occ, _OcclusionStrength);
    #else
        return half(1.0);
    #endif
}


// Returns clear coat parameters
// .x/.r == mask
// .y/.g == smoothness
half2 SampleClearCoat(float2 uv)
{
#if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
    half2 clearCoatMaskSmoothness = half2(_ClearCoatMask, _ClearCoatSmoothness);

#if defined(_CLEARCOATMAP)
    clearCoatMaskSmoothness *= SAMPLE_TEXTURE2D(_ClearCoatMap, sampler_ClearCoatMap, uv).rg;
#endif

    return clearCoatMaskSmoothness;
#else
    return half2(0.0, 1.0);
#endif  // _CLEARCOAT
}

void ApplyPerPixelDisplacement(half3 viewDirTS, inout float2 uv)
{
#if defined(_PARALLAXMAP)
    uv += ParallaxMapping(TEXTURE2D_ARGS(_ParallaxMap, sampler_ParallaxMap), viewDirTS, _Parallax, uv);
#endif
}

// Used for scaling detail albedo. Main features:
// - Depending if detailAlbedo brightens or darkens, scale magnifies effect.
// - No effect is applied if detailAlbedo is 0.5.
half3 ScaleDetailAlbedo(half3 detailAlbedo, half scale)
{
    return half(2.0) * detailAlbedo * scale - scale + half(1.0);
}

half3 ApplyDetailAlbedo(float2 detailUv, half3 albedo, half detailMask)
{
#if defined(_DETAIL)
    half3 detailAlbedo = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, detailUv).rgb;

    // In order to have same performance as builtin, we do scaling only if scale is not 1.0 (Scaled version has 6 additional instructions)
#if defined(_DETAIL_SCALED)
    detailAlbedo = ScaleDetailAlbedo(detailAlbedo, _DetailAlbedoMapScale);
#else
    detailAlbedo = half(2.0) * detailAlbedo;
#endif

    return albedo * LerpWhiteTo(detailAlbedo, detailMask);
#else
    return albedo;
#endif
}

half3 ApplyDetailNormal(float2 detailUv, half3 normalTS, half detailMask)
{
#if defined(_DETAIL)
#if BUMP_SCALE_NOT_SUPPORTED
    half3 detailNormalTS = UnpackNormal(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, detailUv));
#else
    half3 detailNormalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, detailUv), _DetailNormalMapScale);
#endif

    // With UNITY_NO_DXT5nm unpacked vector is not normalized for BlendNormalRNM
    // For visual consistancy we going to do in all cases
    detailNormalTS = normalize(detailNormalTS);

    return lerp(normalTS, BlendNormalRNM(normalTS, detailNormalTS), detailMask); // todo: detailMask should lerp the angle of the quaternion rotation, not the normals
#else
    return normalTS;
#endif
}

inline void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    half4 albedoAlpha = SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    outSurfaceData.alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

    half4 specGloss = SampleMetallicSpecGloss(uv, albedoAlpha.a);
    outSurfaceData.albedo = albedoAlpha.rgb * _BaseColor.rgb;
    outSurfaceData.albedo = AlphaModulate(outSurfaceData.albedo, outSurfaceData.alpha);

#if _SPECULAR_SETUP
    outSurfaceData.metallic = half(1.0);
    outSurfaceData.specular = specGloss.rgb;
#else
    outSurfaceData.metallic = specGloss.r;
    outSurfaceData.specular = half3(0.0, 0.0, 0.0);
#endif

    outSurfaceData.smoothness = specGloss.a;
    outSurfaceData.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    outSurfaceData.occlusion = SampleOcclusion(uv);
    outSurfaceData.emission = SampleEmission(uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));

#if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
    half2 clearCoat = SampleClearCoat(uv);
    outSurfaceData.clearCoatMask       = clearCoat.r;
    outSurfaceData.clearCoatSmoothness = clearCoat.g;
#else
    outSurfaceData.clearCoatMask       = half(0.0);
    outSurfaceData.clearCoatSmoothness = half(0.0);
#endif

#if defined(_DETAIL)
    half detailMask = SAMPLE_TEXTURE2D(_DetailMask, sampler_DetailMask, uv).a;
    float2 detailUv = uv * _DetailAlbedoMap_ST.xy + _DetailAlbedoMap_ST.zw;
    outSurfaceData.albedo = ApplyDetailAlbedo(detailUv, outSurfaceData.albedo, detailMask);
    outSurfaceData.normalTS = ApplyDetailNormal(detailUv, outSurfaceData.normalTS, detailMask);
#endif
}

///////////////////////////////////////////////////////////////////////////////
//                      Exterior finish                                      //
///////////////////////////////////////////////////////////////////////////////

// What the bake (ExteriorFinishBaker) leaves in the vertex colour. White means "not finished", so a surface the bake
// left alone (the room side of a wall in the same mesh) draws exactly as Lit draws it:
//   r  how open the point is to the sky and the air round it (1 = all of it; a finished point is never above 250/255)
//   g  1 - how strongly rain runs off a ledge above onto this point
//   b  1 - how close the point is above a surface rain splashes up from (the ground, a terrace, a step)
//   a  1 - how tight a corner the point sits in (where dirt collects)
// The bake is smooth, one value a vertex. The noise sheet turns it into weathering: green is long thin runs (read
// stretched down the wall), red a slow cloud, blue a fine speckle, alpha blotches.
struct ExteriorFinishMasks
{
    half streak;
    half grime;
    half dirt;
    half growth;
    half sky;
    half finished;
};

ExteriorFinishMasks ExteriorFinish(half4 finish, float3 positionWS, half3 normalWS, out half3 cloudOut)
{
    half streakBaked = half(1.0) - finish.g;
    half grimeBaked = half(1.0) - finish.b;
    half creviceBaked = half(1.0) - finish.a;

    // Walls are mapped along their run and up; roofs, floors and ledge tops across and down their fall.
    half flatness = step(half(0.7), abs(normalWS.y));
    half2 fall = normalWS.xz;
    half slope = length(fall);
    half2 downhill = slope > half(0.05) ? fall / slope : half2(0.0, 1.0);
    float2 roofUV = float2(dot(positionWS.xz, float2(-downhill.y, downhill.x)), dot(positionWS.xz, float2(downhill.x, downhill.y)));

    // The slow cloud: one projection that no common wall heading flattens.
    float2 cloudUV = lerp(float2(positionWS.x * 0.819 + positionWS.z * 1.181, positionWS.y), roofUV, flatness);
    half4 cloud = SAMPLE_TEXTURE2D(_FinishNoise, sampler_LinearRepeat, cloudUV * _FinishScale.x);

    // Thin runs: a wall that runs along x and one that runs along z each read their own projection, blended by which
    // way the wall faces, so the runs stay thin on a wall at any heading and all the way round a column.
    half alongZ = saturate((abs(normalWS.x) - abs(normalWS.z)) * half(2.5) + half(0.5));
    float2 runAlongX = lerp(float2(positionWS.x, positionWS.y), roofUV, flatness) * _FinishScale.yz;
    float2 runAlongZ = lerp(float2(positionWS.z, positionWS.y), roofUV, flatness) * _FinishScale.yz + float2(0.37, 0.61);
    half drip = lerp(SAMPLE_TEXTURE2D(_FinishNoise, sampler_LinearRepeat, runAlongX).g,
                     SAMPLE_TEXTURE2D(_FinishNoise, sampler_LinearRepeat, runAlongZ).g, alongZ);
    cloudOut = cloud.rgb;

    ExteriorFinishMasks masks;
    // Run-off breaks into separate runs as it thins out; a level top holds none, a pitched roof some.
    masks.streak = saturate((streakBaked - (half(1.0) - drip) * half(0.75)) * half(2.2)) * lerp(half(1.0), saturate(slope * half(4.0) - half(0.6)), flatness);
    // Splash grime has a ragged top edge; growth takes the dampest hearts of the blotches.
    masks.grime = saturate((grimeBaked - (half(1.0) - cloud.a) * half(0.55)) * half(1.9));
    masks.growth = masks.grime * smoothstep(half(0.5), half(0.75), cloud.a);
    masks.dirt = saturate(creviceBaked * (half(0.55) + half(0.9) * cloud.b));
    masks.sky = finish.r;
    masks.finished = saturate((half(1.0) - finish.r) * half(50.0));
    return masks;
}

void ApplyExteriorFinish(half4 finish, float3 positionWS, half3 normalWS, inout SurfaceData surfaceData)
{
    half3 cloud;
    ExteriorFinishMasks masks = ExteriorFinish(finish, positionWS, normalWS, cloud);

    half3 albedo = surfaceData.albedo;
    albedo *= half(1.0) + (cloud.r - half(0.5)) * half(2.0) * _FinishLevels.w * masks.finished;
    albedo = lerp(albedo, albedo * _FinishGrime.rgb, masks.grime * _FinishGrime.a);
    albedo = lerp(albedo, albedo * _FinishStreak.rgb, masks.streak * _FinishStreak.a);
    albedo = lerp(albedo, _FinishGrowth.rgb * (half(0.65) + half(0.7) * cloud.b), masks.growth * _FinishGrowth.a);
    albedo *= half(1.0) - masks.dirt * _FinishLevels.z;
    albedo *= lerp(half(1.0), masks.sky, _FinishLevels.y);
    surfaceData.albedo = albedo;

    // Ambient (sky, probes, reflections) is what open air brings, so it is what a sheltered spot loses; direct light
    // and its shadows are left to the shadow maps.
    surfaceData.occlusion *= lerp(half(1.0), masks.sky, _FinishLevels.x);

    half damp = saturate(max(masks.streak, masks.grime) * _FinishWetness.x);
    surfaceData.smoothness = lerp(surfaceData.smoothness, max(surfaceData.smoothness, _FinishWetness.y), damp);
}

#endif // UNIVERSAL_INPUT_SURFACE_PBR_INCLUDED
