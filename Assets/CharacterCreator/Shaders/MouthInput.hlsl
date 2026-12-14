#ifndef SLOP_MOUTH_INPUT_INCLUDED
#define SLOP_MOUTH_INPUT_INCLUDED

// Shared by every pass of SlopCreator/Mouth so the SRP Batcher sees one UnityPerMaterial layout.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonProperties.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;
half _Cutoff;
half _BumpScale;
half _TeethBrightness;
half _EnamelSmoothness;
half _CoatSmoothness;
half _CoatStrength;
half _EnamelSSS;
half _IncisalTranslucency;
half _GumSmoothness;
half _GumSSS;
half _GumMelanin;
half _CreviceAO;
half _CavityDarken;
half _OralAmbientScale;
half _EnvSpecStrength;
SLOP_TOON_PROPERTIES     // art style (CharacterStyle): anime cel shading
CBUFFER_END

TEXTURE2D(_MaskMap);    SAMPLER(sampler_MaskMap);

#endif
