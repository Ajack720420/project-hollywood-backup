#ifndef SLOP_EYE_INPUT_INCLUDED
#define SLOP_EYE_INPUT_INCLUDED

// Shared by every pass of SlopCreator/Eye so the SRP Batcher sees one UnityPerMaterial layout.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonProperties.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;
half _Cutoff;
float4 _IrisParams;
float4 _EyeLayout;
half _Refraction;
half _ConcaveStrength;
half _CausticStrength;
half _IrisBrightness;
half _IrisSaturation;
half _LimbusDarken;
half4 _ScleraTint;
half _ScleraBrightness;
half _ScleraSSS;
half _CornerRedness;
half _UpperLidShadow;
half _UpperLidStart;
half _UpperLidEnd;
half _LowerLidShadow;
half _SocketAO;
half _LidContact;     // narrow dark band right under the upper lid line (lid thickness + lash roots on the eyeball)
half _LidLineMm;      // where the relaxed upper lid crosses the eyeball, mm above the iris centre
half _LidArc;         // how fast the lid line drops toward the corners (mm per mm^2 sideways)
half _CornerAO;       // inner / outer corner occlusion (the eyeball turns away into the socket there)
half _ScleraAO;       // the socket hides about half the sky from the eyeball: ambient occlusion of the whole eye
half _VeinStrength;   // fine radial veinlets toward the corners
SLOP_TOON_PROPERTIES     // art style (CharacterStyle): anime cel shading + outlines
CBUFFER_END

TEXTURE2D(_VeinNoise);  SAMPLER(sampler_VeinNoise);

#endif
