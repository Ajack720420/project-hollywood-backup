#ifndef SLOP_CLOTH_INPUT_INCLUDED
#define SLOP_CLOTH_INPUT_INCLUDED

// Shared by every pass of SlopCreator/Cloth so the SRP Batcher sees one UnityPerMaterial layout.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonProperties.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;       // Linear albedo (material asset auto-linearizes sRGB; CharacterOutfit sets linear vector via MPB)
half _Cutoff;
half _BumpScale;
half _PrintMode;
float _PrintAspect;

// fabric weave tiling & micro-surface (UVs are physical meters: 1.0 UV = 1.0 m)
float _TileScale;       // repeats per meter (100 / tileSizeCm from fabrics_manifest.json)
half _DetailStrength;   // contrast of _BaseMap weave detail (neutral 0.5 -> multiplier 1.0)
half _RoughnessScale;   // multiplier on _RoughnessMap (or base roughness when map is white)
half _BaseRoughness;    // fallback/target roughness when blending or softening distant weave
half _Metallic;         // subtle metallic glint on satin / nylon (0..0.1)
half _SpecularScale;    // dielectric F0 scale (cloth ~0.45..0.75; leather/satin ~1.0)
half _MacroVariation;   // organic large-scale wash / dye slub variation (breaks up tiling on large panels)
half _WeftWhite;       // two-tone yarn: a pale ecru weft shows in the weave's low points (denim); 0 = one dyed yarn

// cloth microfiber BRDF (Charlie sheen + multi-scatter wrap + anisotropic silk/nylon)
half _Sheen;            // Charlie microfiber grazing fuzz intensity (fleece, sherpa, cotton, nubuck, wool, corduroy)
half _SheenRoughness;   // Charlie lobe roughness (0.28 tight velvet/satin .. 0.72 plush sherpa/fleece)
half _SheenTint;        // 0 = neutral warm-white microfiber rim, 1 = strongly tinted by fabric dye
half _ClothWrap;        // soft multi-scatter diffuse wrap around terminator (0 = leather/rubber, 0.28 = sherpa/fur)
half _AnisoStrength;    // anisotropic highlight stretch along weave (0 = isotropic, 0.65 = silky durag satin)

// vertex-color garment construction baked by make_clothing.py ("Col": R=FoldAO, G=Seam/Stitch, B=CrestWear, A=RibMask)
half _FoldAOStrength;   // fold & seam cavity darkening + specular occlusion from Col.r
half _SeamStrength;     // seam groove darkening & double-needle topstitch welt highlight from Col.g
half _WearStrength;     // vintage wash / crest edge fade from Col.b (denim whiskers, duck canvas seams, nubuck toes)
half _RibStrength;
half4 _SockStripe;      // striped socks: stripe colour (linear) in rgb, a = 1 on (MaterialPropertyBlock from CharacterOutfit)
float _SockTopV;        // UV v of the sock's top edge (the sneakers' sock UVs run in metres from the bottom up)      // 2x2 vertical knit rib corrugation on cuffs, collars, waistbands & socks from Col.a
// runtime keep-out (2026-12-04 prototype, ClothKeepOut.cs / ClothKeepOut.hlsl), set per renderer by MaterialPropertyBlock
float _KeepOut;              // 1 = this renderer's keep-out buffers are set
float4 _KeepOutParams;       // gap, sideways reach, depth, largest move (root-bone units)
float4 _KeepOutLayout;       // the body's skinned vertex buffer: stride, position offset, normal offset (bytes)
float4x4 _KeepOutBodyToCloth; // body root-bone space -> this garment's root-bone space
SLOP_TOON_PROPERTIES     // art style (CharacterStyle): anime cel shading + outlines
CBUFFER_END

TEXTURE2D(_RoughnessMap); SAMPLER(sampler_RoughnessMap);
TEXTURE2D(_BrandMap); SAMPLER(sampler_BrandMap);

#include "Assets/CharacterCreator/Shaders/ClothKeepOut.hlsl"

#endif
