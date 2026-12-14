#ifndef SLOP_GEM_INPUT_INCLUDED
#define SLOP_GEM_INPUT_INCLUDED

// Shared by every pass of SlopCreator/Gem so the SRP Batcher sees one UnityPerMaterial layout. _BaseMap / _BaseColor / _Cutoff
// are what URP's shadow and depth passes read.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;       // the stone's body color (linear): white for diamonds
half _Cutoff;
half _Brilliance;       // light coming back out through the crown after bouncing off the pavilion
half _Fire;             // dispersion: rainbow split of that light and of the glints
half _Sparkle;          // how bright the glints of the lights are (HDR: they bloom)
half _SparkleSharpness; // glint lobe exponent
half _FacetJitter;      // how differently neighbouring facets face (a real cut's facets go every way)
CBUFFER_END

#endif
