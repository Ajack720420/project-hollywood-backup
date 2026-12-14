#ifndef SLOP_HAIR_DEPTH_PASS_INCLUDED
#define SLOP_HAIR_DEPTH_PASS_INCLUDED

// Shadow, depth and depth-normals passes of SlopCreator/Hair. Same as URP 17.5's, with one difference that matters: they cut
// the hair exactly like the forward pass does (vertex color R raises the cutoff on outer fur shells and faded edges). URP's
// own passes only know _Cutoff, so a shell or cap edge that is invisible on screen still cast a shadow and occluded ambient
// light: thin dark lines on the skin along hairlines, and gray rims around beards.

#include "Assets/CharacterCreator/Shaders/HairInput.hlsl"
#if defined(SLOP_HAIR_SHADOW_PASS)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
// set per light by URP (ShadowUtils.SetupShadowCasterConstantBuffer)
float3 _LightDirection;
float3 _LightPosition;
#else
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 texcoord   : TEXCOORD0;
    float3 bindPos    : TEXCOORD4; // bind-pose position (HatSide)
    half4 color       : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float2 uv         : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    half level        : TEXCOORD2; // 0 = solid / base shell, grows outward
    float hat         : TEXCOORD3; // > 0 = under a hat
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings HairDepthVertex(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz) + HairAccessoryOffsetWS(input.bindPos);
    positionWS += HairSwayWS(positionWS, input.color.g, input.color.b);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    output.level = 1.0h - input.color.r;
    output.hat = HatSide(input.bindPos);
#if defined(SLOP_HAIR_SHADOW_PASS)
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
    #else
    float3 lightDirectionWS = _LightDirection;
    #endif
    output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, output.normalWS, lightDirectionWS)));
    #if defined(_SHELL_BLEND)
    if (input.color.g > 0.45h) output.positionCS = asfloat(0x7fc00000u); // beards: the sparse outer shells hardly cast a shadow
    #endif
#else
    output.positionCS = TransformWorldToHClip(positionWS);
#endif
    return output;
}

void HairAlphaClip(float2 uv, half level, float hat)
{
    clip(-hat);
#if defined(_ALPHATEST_ON)
    half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a;
    clip(a - (_Cutoff + level * _ShellStep));
#endif
}

half4 HairShadowFragment(Varyings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    HairAlphaClip(input.uv, input.level, input.hat);
    return 0;
}

half HairDepthOnlyFragment(Varyings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    HairAlphaClip(input.uv, input.level, input.hat);
    return input.positionCS.z;
}

void HairDepthNormalsFragment(
    Varyings input
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    HairAlphaClip(input.uv, input.level, input.hat);
#if defined(_GBUFFER_NORMALS_OCT)
    float2 octNormalWS = PackNormalOctQuadEncode(normalize(input.normalWS));
    outNormalWS = half4(PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5)), 0.0);
#else
    outNormalWS = half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
#endif
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#if defined(SLOP_HAIR_MOTION_PASS)
// Object motion vectors (2026-12-06, SlopMotionVectors.hlsl). Here TEXCOORD4 is last frame's skinned position (Unity hands it to the
// MotionVectors pass of a skinned mesh in place of the mesh's uv4), so the bind pose behind the hat / glasses fit (HairAccessoryOffsetWS,
// HatSide) is not available: with a hat or glasses worn the fit's few centimetres of tuck are left out here (both frames alike, so the
// motion stays the head's). Without them the position is the depth passes' to the bit (+ 0). The sway is evaluated twice: this frame's
// position with this frame's chains, last frame's position with last frame's (HairSway.cs writes both).
#include "Assets/CharacterCreator/Shaders/SlopMotionVectors.hlsl"

struct HairMotionVaryings
{
    float2 uv         : TEXCOORD0;
    half level        : TEXCOORD1;
    float4 curCS      : TEXCOORD2;
    float4 prevCS     : TEXCOORD3;
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

HairMotionVaryings HairMotionVertex(Attributes input)
{
    HairMotionVaryings output = (HairMotionVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    positionWS += HairSwayWS(positionWS, input.color.g, input.color.b);
    float3 previousOS = SlopPreviousOS(input.positionOS.xyz, input.bindPos);   // bindPos = TEXCOORD4 = last frame's position here
    float3 previousWS = mul(UNITY_PREV_MATRIX_M, float4(previousOS, 1.0)).xyz;
    previousWS += HairSwayFrom(HairSwayLast(), previousWS, input.color.g, input.color.b);

    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    output.level = 1.0h - input.color.r;
    output.positionCS = TransformWorldToHClip(positionWS);
    SlopMotionFromWorld(positionWS, previousWS, output.curCS, output.prevCS);
    return output;
}

float4 HairMotionFragment(HairMotionVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    HairAlphaClip(input.uv, input.level, -1.0);
    return SlopMotionOutput(input.curCS, input.prevCS);
}
#endif

#endif
