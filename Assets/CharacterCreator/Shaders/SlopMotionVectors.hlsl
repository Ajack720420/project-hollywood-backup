#ifndef SLOP_MOTION_VECTORS_INCLUDED
#define SLOP_MOTION_VECTORS_INCLUDED

// Object motion vectors (2026-12-06, work/motion_vectors/STATUS.md). URP's TAA reprojects every pixel by its motion vector; without a
// "MotionVectors" pass a renderer only gets the camera's motion, so a running character smeared under TAA (a doubled face: TAA blended
// in where the face was a frame ago). URP draws this pass only when a camera needs motion vectors (TAA, object motion blur): the
// creator's own renders (4x MSAA, no TAA) never run it.
// The pass is depth-tested against a copy of the camera's depth, so each shader computes its CURRENT position with the same code as
// its depth passes (bit for bit, or the test fails and the pixel keeps the camera's motion), and its PREVIOUS position as last frame's
// position moved by the same shader offset. For a skinned mesh Unity hands last frame's skinned position in TEXCOORD4
// (unity_MotionVectorsParams.x == 1; that is why the hair meshes, whose uv4 holds their bind pose, can't read it here).

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"

struct SlopMotionAttributes
{
    float4 position    : POSITION;
    float3 normal      : NORMAL;
    float2 texcoord    : TEXCOORD0;
    float3 positionOld : TEXCOORD4;   // last frame's skinned position (skinned motion vectors), else the mesh's uv4
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct SlopMotionVaryings
{
    float4 positionCS : SV_POSITION;  // jittered, exactly as the depth passes
    float4 curCS      : TEXCOORD0;    // without jitter: this frame
    float4 prevCS     : TEXCOORD1;    // without jitter: last frame
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

// Last frame's object-space position where Unity has one (a skinned mesh with skinned motion vectors), else this frame's (the
// object's own matrix still moves it: UNITY_PREV_MATRIX_M).
float3 SlopPreviousOS(float3 positionOS, float3 positionOld)
{
    return unity_MotionVectorsParams.x == 1 ? positionOld : positionOS;
}

void SlopMotionFromObject(float3 positionOS, float3 previousOS, out float4 curCS, out float4 prevCS)
{
    curCS = mul(_NonJitteredViewProjMatrix, mul(UNITY_MATRIX_M, float4(positionOS, 1.0)));
    prevCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4(previousOS, 1.0)));
}

void SlopMotionFromWorld(float3 positionWS, float3 previousWS, out float4 curCS, out float4 prevCS)
{
    curCS = mul(_NonJitteredViewProjMatrix, float4(positionWS, 1.0));
    prevCS = mul(_PrevViewProjMatrix, float4(previousWS, 1.0));
}

float4 SlopMotionOutput(float4 curCS, float4 prevCS)
{
    return float4(CalcNdcMotionVectorFromCsPositions(curCS, prevCS), 0.0, 0.0);
}

// The plain case (eyes, gems): no shader offset.
SlopMotionVaryings SlopMotionVertex(SlopMotionAttributes input)
{
    SlopMotionVaryings o = (SlopMotionVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = TransformObjectToHClip(input.position.xyz);
    SlopMotionFromObject(input.position.xyz, SlopPreviousOS(input.position.xyz, input.positionOld), o.curCS, o.prevCS);
    return o;
}

float4 SlopMotionFragment(SlopMotionVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    return SlopMotionOutput(input.curCS, input.prevCS);
}

#endif
