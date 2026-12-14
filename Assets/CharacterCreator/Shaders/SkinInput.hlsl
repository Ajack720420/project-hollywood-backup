#ifndef SLOP_SKIN_INPUT_INCLUDED
#define SLOP_SKIN_INPUT_INCLUDED

// Shared by every pass of SlopCreator/Skin so the SRP Batcher sees one UnityPerMaterial layout.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonProperties.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;
half _Cutoff;
half _BumpScale;

// tone (all colors are LINEAR albedo, set by CharacterAppearance)
half4 _SkinTone;
half4 _PalmTone;
half4 _LipColor;
half4 _LipUpper;        // the upper lip against _LipColor (deep skin: less red, lighter), set by CharacterAppearance
half _LipSeamV;         // skin-UV v where the upper and the lower lip meet (both bodies ~0.636; the upper lip is above)
half _LipLiner;         // the lower lip's darker border (deep skin), set by CharacterAppearance
half _LipStrength;
half _PalmStrength;
half _DetailStrength;
half _Redness;

// surface
half _Smoothness;
half _SpecularScale;
half _OilSmoothness;
half _OilSpecStrength;  // tight secondary GGX sebum/pore highlight (forehead, nose, cheeks, lips)
half _OilSpecSmoothness;
half _LipGloss;
half _PoreScale;        // fine micro relief tiling (pores + skin lines)
half _PoreStrength;
half _MicroScale;       // the same relief tiled ~4x bigger: skin texture still visible at mid distance
half _MicroStrength;
half _PoreFarFade;      // how fast the fine relief fades once its texels get smaller than a pixel (0.33: gone at 8 texels/px)
half _Mottle;           // patchy tone variation
half _MicroMottle;      // finer pigment breakup (mid + pore scale) and melanin/blood hue wobble
half _Pigment;          // deeper tone around the eyes and mouth and on knuckles/elbows/knees
half _OrbitalDepth;     // periorbital depth: thin skin around the eyes a little darker and cooler (violet-brown)
half _Vascular;         // living warmth on cheeks/nose/ears that stays visible on deep tones (never pink)
half _DryMatte;         // cheeks/jaw/forehead sides drier (rougher) than the oily T-zone
half _PoreDots;         // single visible pores (nose, inner cheeks, forehead, chin): small, a little darker and matte
half _PoreOilBreakup;   // pores break the T-zone oil film into points instead of a smooth sheet
half _AOStrength;       // baked crease/socket occlusion on color and ambient light
half _SpecOcclusion;    // creases and pores lose their highlight (skin is not plastic)
half _GrazingScale;     // glancing-angle reflection of rough skin (URP's default is far too strong)
half4 _SSSColor;
half _SSSWrap;
half _SSSStrength;

// scalp hair (fades, waves, line-ups)
half4 _HairColor;
half _HairDensity;
half _HairEdge;
half _LineUp;           // 0 natural .. 1 fresh barbershop line-up (crisp front/temple edge + squared 90-deg temple corner)
half _HairlineShift;    // per character: + moves the painted hairline up (higher / receding), in scalp-field units (1 = 2.8 cm)
half _HairlineShape;    // 0 natural, 1 straight/boxy, 2 rounded, 3 widow's peak, 4 receding M-shape
half _FadeHeight;
half _FadeSoftness;
half _FadeMin;
half _FadeShape;        // 0 = even, 1 = drop fade, 2 = burst fade (around ear), 3 = temp taper (temples + nape only)
half _HardPart;         // 0 = none, -1 = left side (camera-facing in 3/4), +1 = right side
half _HairDesign;       // 0 = none, 1 = one line, 2 = two lines, 3 = lightning, 4 = swoosh
half _WavesStrength;
half _WaveSwirl;        // 0 = 360 concentric waves, 1 = 720 swirled / grown-out wolf waves
half4 _HairTipColor;    // painted-fade dyed top tint (linear; only active when wearing a painted cut)
half _HairTipLength;    // 0 = off .. 1 = strong dyed top on painted fades
half _HairTiling;
half _ScalpPart;        // 1 = parted volume style (braids, cornrows): bare scalp in the parts, no buzz / line-up band
half _ScalpSleek;       // braid section bases: hair slicked flat and pulled into the braids (dark, satin), never a buzz cut
half _PartLine;         // clean bare centre part along the scalp's midline (front hairline -> crown)
half _HasMaskS;         // 1 = _MaskS (ScalpMask.cs) is assigned

// facial hair
half4 _BeardColor;
half _Mustache;
half _ChinBeard;
half _JawBeard;
half _BeardDensity;
half _ShaveShadow;      // 5 o'clock shadow over the shaved beard area (cool olive-charcoal cast + follicle grain)
half _BeardFeather;     // sparse stubble just past the beard's edge, fading outward (beards grow out of skin)

// default underwear
half4 _UnderwearColor;
half _UnderwearBottom;
half _UnderwearTop;
half _HasMaskU;         // 1 = _MaskU is assigned (0: the older, blurrier fields in _MaskB.a / _MaskC.a)
half4 _WaistShape;      // the waistband's height in mm (+ = up), as a polynomial of the direction round the hips: 1, c, c^2, c^3
half4 _WaistShape2;     // c^4, c^5 (set per character by CharacterAppearance from the body sliders)

// skin decals (tattoos, freckles, scars: CharacterDecals) and clothing zones (CharacterOutfit)
half _DecalOn;
half _DecalReliefOn;
half _DecalStrength;    // ink sits under the melanin: a little weaker on deep skin (set by CharacterAppearance)
float _HiddenZones;     // bit per body zone (BodyZones) that clothing fully covers: those triangles are not drawn
half _SkinCover;        // 1 = _SkinCoverMap holds a flag per mesh vertex: skin deep under a worn garment (SkinCover.cs), not drawn
float _SkinCoverShrink; // m: _SkinCoverMap G = 1 moves the drawn skin under a garment this far in (SkinCover.ShrinkMax)
half _HasDetailScale;   // 1 = _ZoneMap.g holds each UV island's detail scale (BodyZoneMask)
half _BodyMottle;       // tone breakup and patchy sheen on the body, 0..1 of the face's
half _BodySheen;        // oil film / sebum lobe on the body, as a share of the T-zone's
SLOP_TOON_PROPERTIES     // art style (CharacterStyle): anime cel shading + outlines
CBUFFER_END

TEXTURE2D(_MaskA);      SAMPLER(sampler_MaskA);
TEXTURE2D(_MaskB);
TEXTURE2D(_MaskC);      SAMPLER(sampler_MaskC);
TEXTURE2D(_MaskD);
TEXTURE2D(_MaskU);
TEXTURE2D(_MaskS);
TEXTURE2D(_HairDesignMap);
TEXTURE2D(_DecalMap);
TEXTURE2D(_DecalRelief);
TEXTURE2D(_ZoneMap);    SAMPLER(sampler_ZoneMap);
TEXTURE2D(_PoreNormal); SAMPLER(sampler_PoreNormal);
TEXTURE2D(_LipNormal);  SAMPLER(sampler_LipNormal);
TEXTURE2D(_PalmNormal); SAMPLER(sampler_PalmNormal);
TEXTURE2D(_SkinMicro);  SAMPLER(sampler_SkinMicro);
TEXTURE2D(_HairNoise);  SAMPLER(sampler_HairNoise);

// Clothing hides whole body zones: a triangle with a hidden vertex is thrown away in every pass, so nothing can poke through
// cloth. _ZoneMap R = (zone + 1) * 16, written by BodyZoneMask.cs. Vertex stage only: no discard, no cost per pixel.
// How many times more skin one UV unit covers here than on the face (_ZoneMap G / 64, one value per UV island, point sampled): GoE's
// body has ~2.7x fewer texels per cm than the face, so everything tiled in UV space (pores, skin lines, tone breakup) is multiplied by
// it to keep its real size. 1 on the face.
half DetailScale(float2 uv)
{
    half g = SAMPLE_TEXTURE2D_LOD(_ZoneMap, sampler_ZoneMap, uv, 0).g;
    return _HasDetailScale > 0.5h ? max(g * (255.0h / 64.0h), 1.0h) : 1.0h;
}

float4 HideZones(float4 positionCS, float2 uv)
{
    uint hidden = (uint)(_HiddenZones + 0.5);
    if (hidden != 0u)
    {
        uint zone = (uint)(SAMPLE_TEXTURE2D_LOD(_ZoneMap, sampler_ZoneMap, uv, 0).r * 255.0 / 16.0 + 0.5);
        if (zone > 0u && ((hidden >> (zone - 1u)) & 1u) != 0u) positionCS = asfloat(0x7fc00000u);
    }
    return positionCS;
}

// Skin deep under a worn garment (2026-12-04, SkinCover.cs): one flag per MESH VERTEX in _SkinCoverMap (R; 256 texels a row, texel
// (id % 256, id / 256)), read by the vertex's index. The zones are too coarse where a garment only partly covers one (a short sleeve
// over the Shoulders zone: the zone had to stay drawn and the heavy shoulder came through the sleeve cap in every walk); the flags
// follow each garment's own edges, keeping a margin of skin at every hem, cuff and neckline. _SlopCoverOff (global, QA only) = 1
// draws that skin again (ClothClipScan's cover check).
TEXTURE2D(_SkinCoverMap);
float _SlopCoverOff;

float4 HideSkin(float4 positionCS, float2 uv, uint vertexID)
{
    positionCS = HideZones(positionCS, uv);
    if (_SkinCover > 0.5h && _SlopCoverOff < 0.5)
    {
        if (LOAD_TEXTURE2D_LOD(_SkinCoverMap, uint2(vertexID & 255u, vertexID >> 8u), 0).r > 0.5) positionCS = asfloat(0x7fc00000u);
    }
    return positionCS;
}

// The skin under a garment that stays drawn (its margins at hems, cuffs and necklines: you can look in there) moves in along its
// normal by _SkinCoverMap G x _SkinCoverShrink (SkinCover v4): none at the garment's edge, up to ~1.2 cm a few cm inside, so the last
// millimetres of skin pushing through cloth in motion stay behind it. Every pass calls it on the object-space position first.
float3 CoverShrink(float3 positionOS, float3 normalOS, uint vertexID)
{
    if (_SkinCover > 0.5h && _SlopCoverOff < 0.5)
    {
        float s = LOAD_TEXTURE2D_LOD(_SkinCoverMap, uint2(vertexID & 255u, vertexID >> 8u), 0).g * _SkinCoverShrink;
        positionOS -= SafeNormalize(normalOS) * s;
    }
    return positionOS;
}

#endif
