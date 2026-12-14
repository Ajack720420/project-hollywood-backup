// Full precision for the character shaders' own code (2026-11-29).
//
// On a mobile shader target (Project Hollywood's editor and its Android build compile with SHADER_API_MOBILE) `half` is a real
// 16-bit float: it tops out at 65504 and its smallest normal number is 6e-5. The cloth lighting divides by squared half-vectors
// and raises small numbers to large powers, so a pixel whose value under- or overflows turns into Inf / NaN and shows as a
// white sparkle (bright single pixels scattered on the cargo pants and the sherpa, only in Hollywood's lights: the creator's own
// scene is a desktop target, where `half` is a 32-bit float). Character pixels are few, so the cost of float is small, and it makes
// the look the same on every platform.
//
// Include this AFTER the URP headers (they keep their own precision) and before the shader's code.
#ifndef SLOP_FULL_PRECISION_INCLUDED
#define SLOP_FULL_PRECISION_INCLUDED

// (#undef first: on Vulkan / unified-precision targets the SRP headers #define half as min16float already)
#undef half
#define half float
#undef half2
#define half2 float2
#undef half3
#define half3 float3
#undef half4
#define half4 float4
#undef half2x2
#define half2x2 float2x2
#undef half3x3
#define half3x3 float3x3
#undef half4x4
#define half4x4 float4x4

#endif
