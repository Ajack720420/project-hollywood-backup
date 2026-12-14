#ifndef SLOP_SKIN_FORWARD_PASS_INCLUDED
#define SLOP_SKIN_FORWARD_PASS_INCLUDED

// Forward pass of SlopCreator/Skin. Structure mirrors URP 17.5 LitForwardPass.hlsl / Lighting.hlsl
// (UniversalFragmentPBR), with a skin surface (tone x detail, regional color, pores, scalp hair,
// facial hair, underwear) and a wrapped-diffuse subsurface term added per light.

#include "Assets/CharacterCreator/Shaders/SkinInput.hlsl"
#include "Assets/CharacterCreator/Shaders/HairColorModel.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonLighting.hlsl"
// 32-bit math on mobile targets too (Hollywood): the oil lobe's a2 and its 1e-5 floor are below half's smallest normal
#include "Assets/CharacterCreator/Shaders/FullPrecision.hlsl"

struct Attributes
{
    float4 positionOS       : POSITION;
    float3 normalOS         : NORMAL;
    float4 tangentOS        : TANGENT;
    float2 texcoord         : TEXCOORD0;
    float2 staticLightmapUV : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float2 uv         : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS   : TEXCOORD2;
    half4 tangentWS   : TEXCOORD3; // xyz tangent, w sign
    half fogFactor    : TEXCOORD5;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD6;
#endif
    DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 8);
#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion : TEXCOORD10;
#endif
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings SkinPassVertex(Attributes input, uint vertexID : SV_VertexID)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    input.positionOS.xyz = CoverShrink(input.positionOS.xyz, input.normalOS, vertexID);
    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

    output.uv = input.texcoord;
    output.positionWS = vertexInput.positionWS;
    output.normalWS = normalInput.normalWS;
    real sign = input.tangentOS.w * GetOddNegativeScale();
    output.tangentWS = half4(normalInput.tangentWS.xyz, sign);

    half fogFactor = 0;
#if !defined(_FOG_FRAGMENT)
    fogFactor = ComputeFogFactor(vertexInput.positionCS.z);
#endif
    output.fogFactor = fogFactor;

    OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);
    OUTPUT_SH4(vertexInput.positionWS, output.normalWS.xyz, GetWorldSpaceNormalizeViewDir(vertexInput.positionWS), output.vertexSH, output.probeOcclusion);

#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    output.shadowCoord = GetShadowCoord(vertexInput);
#endif
    output.positionCS = HideSkin(vertexInput.positionCS, input.texcoord, vertexID);
    return output;
}

// ------------------------------------------------------------------------------------------------
// Skin surface
// ------------------------------------------------------------------------------------------------

struct SkinSurface
{
    half3 albedo;
    half smoothness;
    half3 normalTS;
    half subsurface; // 0 where hair/fabric covers the skin
    half ao;         // baked crease/socket occlusion
    half specOcc;    // how much highlight survives (creases, pores and lines are matte)
    half oilLobe;    // tight micro-oil GGX lobe weight (T-zone, cheekbones, patchy oil, moist lips)
    half lipMask;    // 0..1 lip vermilion mask
    half hairScatter; // painted light hair: lit with the soft wrapped light of the hair meshes it has to match
};

// Coverage of short hair with density d (0..1) over a noise spread evenly across 0..1: low densities show as single
// dots/strands. Once the noise is smaller than a pixel (farHair -> 1) it filters down to its mean, and a threshold on that
// is a hard on/off edge (fades ended in a cap line, stubble vanished): use the average coverage there instead.
half HairCoverage(half d, half noise, half farHair)
{
    d = saturate(d);
    d *= 0.55h + 0.45h * d; // a little sparser at the bottom of a fade, still full at 1
    half dots = smoothstep(1.0h - d - 0.12h, 1.0h - d + 0.12h, noise);
    return lerp(dots, d, farHair) * step(0.001h, d);
}

// Centre part of braids: 1 on the bare scalp line, 0 away from it. On both bodies the scalp's midline is u = 0.2524 of the
// skin UVs from the front hairline (about 0.21-0.23 from the top of the map) back to the crown (0.037, where the UVs split
// into the two back halves). The island stretches toward the crown: one uv unit is ~818 mm at the hairline, ~518 mm there.
half CentrePart(float2 uv, half wobble)
{
    float vTop = 1.0 - uv.y;
    half mmPerUv = (half)lerp(518.0, 818.0, saturate((vTop - 0.08) / 0.105));
    half mm = abs((half)(uv.x - 0.2524)) * mmPerUv + (wobble - 0.43h) * 2.2h;
    half onScalp = (half)(step(0.05, uv.x) * step(uv.x, 0.46) * smoothstep(0.045, 0.085, vTop) * step(vTop, 0.27));
    return (1.0h - smoothstep(1.7h, 4.4h, mm)) * onScalp;
}

SkinSurface EvaluateSkin(float2 uv)
{
    SkinSurface s;
    half4 mA = SAMPLE_TEXTURE2D(_MaskA, sampler_MaskA, uv); // lips, palms/soles, oil, redness
    half4 mB = SAMPLE_TEXTURE2D(_MaskB, sampler_MaskA, uv); // mustache, chin, jaw beard, underwear bottom
    // the beard zones ~4.5 mips blurrier: soft, slightly grown copies that reach a few mm past the beard's edge
    half4 mBs = SAMPLE_TEXTURE2D_BIAS(_MaskB, sampler_MaskA, uv, 4.5);
    // the painted jaw zone also covers a narrow sideburn strip next to the ear that read as a pasted-on dark block: strips
    // narrower than a couple of centimetres are thinned out (a much blurrier copy is low there), wide areas keep their paint
    half jawWide = lerp(0.28h, 1.0h, smoothstep(0.30h, 0.62h, SAMPLE_TEXTURE2D_BIAS(_MaskB, sampler_MaskA, uv, 6.5).b));
    mB.b *= jawWide;
    mBs.b *= jawWide;
    half4 mC = SAMPLE_TEXTURE2D(_MaskC, sampler_MaskC, uv); // scalp hairline field, fade field, waves, underwear top
    half4 mS = _HasMaskS > 0.5h ? SAMPLE_TEXTURE2D(_MaskS, sampler_MaskC, uv) : half4(0.5h, 0.0h, 0.0h, 0.5h);
    half sx = (mS.r - 0.5h) * 0.24h; // signed head X (m): + = character's right, - = character's left (camera side in 3/4)
    half sy = mS.g * 0.26h - 0.10h;  // height above eye centre (m)
    half az = mS.b;                  // symmetric azimuth: 0 front, 0.25 temple corner, 0.5 ear, 1.0 nape
    half sz = (mS.a - 0.5h) * 0.26h; // signed head Z (m): + = forehead, - = occiput

    // Per-character hairline height + hairline shape contour (0 natural, 1 straight, 2 rounded, 3 widow's peak, 4 receding M-shape).
    // Keep mC.r shift clamped to [-0.44, +0.44] so saturated crown pixels (mC.r == 1) NEVER go bald; any extra recession
    // beyond +0.44 (e.g. receding temples + high hairline stacked) carves cleanly by height (sy) in the front/temple bay only.
    half shapeShiftM = 0.0h;
    if (_HasMaskS > 0.5h && _HairlineShape > 0.5h)
    {
        if (_HairlineShape < 1.5h) // 1 = straight / boxy barbershop forehead line
        {
            half kC = exp(-pow((az - 0.19h) / 0.065h, 2.0h));
            shapeShiftM = -0.0028h * kC;
        }
        else if (_HairlineShape < 2.5h) // 2 = rounded / soft arch
        {
            half kMid = smoothstep(0.24h, 0.0h, az);
            half kTmp = exp(-pow((az - 0.25h) / 0.070h, 2.0h));
            shapeShiftM = 0.0042h * kMid - 0.0026h * kTmp;
        }
        else if (_HairlineShape < 3.5h) // 3 = widow's peak (central V-dip + soft flanking arches)
        {
            half kPeak = exp(-pow(az / 0.068h, 2.0h));
            half kArch = exp(-pow((az - 0.155h) / 0.065h, 2.0h));
            shapeShiftM = -0.0072h * kPeak + 0.0040h * kArch;
        }
        else // 4 = receding M-shape (deepened temple bays, center forelock lower)
        {
            half kBay = exp(-pow((az - 0.185h) / 0.072h, 2.0h));
            half kMid = smoothstep(0.14h, 0.0h, az);
            shapeShiftM = 0.0125h * kBay + 0.0020h * kMid;
        }
    }
    half rawHlShift = _HairlineShift + shapeShiftM / 0.028h;
    half clampedHlShift = clamp(rawHlShift, -0.44h, 0.42h);
    mC.r = saturate(mC.r - clampedHlShift);
    half excessRecedeM = max(0.0h, (rawHlShift - 0.42h) * 0.028h);
    if (_HasMaskS > 0.5h && excessRecedeM > 0.0005h)
    {
        half bayAz = exp(-pow((az - 0.185h) / 0.085h, 2.0h));
        half bayMask = bayAz * smoothstep(0.008h, 0.032h, sz);
        half bayCut = (1.0h - smoothstep(0.070h + excessRecedeM - 0.006h, 0.070h + excessRecedeM + 0.006h, sy)) * bayMask;
        mC.r = min(mC.r, saturate(1.0h - bayCut * 0.85h));
    }
    half3 detail = max(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * 2.0h, 1e-3h);
    half3 detailK = pow(detail, _DetailStrength);
    // the source paint's own hue (a light-skinned face: greenish shaved lip, pink patches) is kept for the two-toned lips and
    // mostly dropped elsewhere; its light and dark stay. Regional hue comes from the masks below.
    half detailL = dot(detailK, half3(0.30h, 0.59h, 0.11h));
    detailK = lerp(half3(detailL, detailL, detailL), detailK, lerp(0.40h, 0.72h, mA.r));
    // anime style (_Toon): skin is one flat tone. The paint's light and dark, pores, mottling, freckles, regional pigment and the
    // baked creases all fade out (realK = 0); lips, blush, painted hair, beards, underwear and tattoos stay.
    half realK = 1.0h - saturate(_Toon);
    detailK = lerp(half3(1, 1, 1), detailK, realK);
    half4 mD = SAMPLE_TEXTURE2D(_MaskD, sampler_MaskC, uv); // AO, around eyes, around mouth, joints
    half ao = lerp(1.0h, mD.r, _AOStrength * realK);

    // micro relief (pores + skin lines) at two scales. When a fine texel gets smaller than a pixel its
    // bumps average out: fade them and make the skin rougher instead (otherwise distant skin turns glossy)
    // Everything tiled in UV space is scaled by the island's detail scale (1 on the face, ~2.7 on the body), so pores, lines and
    // tone patches keep their realK size everywhere: at the face's tiling the body's pores were 2.7x too big and read as smooth clay.
    half tileK = DetailScale(uv);
    half bodyK = saturate(tileK - 1.0h); // 0 on the face (and other islands as dense), 1 on the body
    float2 microUV = uv * (_PoreScale * tileK);
    float2 texelsPerPixel = fwidth(microUV) * 1024.0;
    half far = (half)saturate(log2(max(max(texelsPerPixel.x, texelsPerPixel.y), 1.0)) * _PoreFarFade);
    half4 mf = SAMPLE_TEXTURE2D(_SkinMicro, sampler_SkinMicro, microUV);                   // fine: R cavity, G pore-scale mottle
    half4 mc = SAMPLE_TEXTURE2D(_SkinMicro, sampler_SkinMicro, uv * (_MicroScale * tileK)); // coarse: G mottle, B blotch, A oil
    // mid scale, turned and offset so it never lines up with the other two: organic breakup in between
    half4 mm = SAMPLE_TEXTURE2D(_SkinMicro, sampler_SkinMicro, uv.yx * (_MicroScale * 2.37 * tileK) + float2(0.31, 0.67));
    half cavity = lerp(1.0h, mf.r, (1.0h - far) * realK);

    // --- skin color: chosen tone x original paint detail (with baked two-tone lips, eyelid crease,
    //     nostril depth & facial sub-tones), then regional color and subtle natural freckles
    half3 albedo = _SkinTone.rgb * detailK;
    albedo = lerp(albedo, _PalmTone.rgb * detailK, mA.g * _PalmStrength);
    albedo *= lerp(half3(1, 1, 1), half3(1.10h, 0.92h, 0.90h), mA.a * _Redness);
    // living vascular warmth (cheeks, nose, ears): a warm red-brown flush that stays visible on deep tones and is
    // broken up by the mid-scale blotches, so it never reads as painted-on blush
    albedo *= lerp(half3(1, 1, 1), half3(1.07h, 0.975h, 0.95h), mA.a * _Vascular * realK * (0.55h + 0.45h * mm.b));
    // the upper lip has its own color (on deep skin a darker, less red-orange brown than the paint gives it): in the skin UVs the
    // upper lip lies above the inner lip band at v ~0.636 on both bodies (tools/photo_match/photo_skin.py unity_albedo copies this)
    half upperLip = (half)smoothstep(_LipSeamV - 0.003, _LipSeamV + 0.003, uv.y);
    half3 lipColor = _LipColor.rgb * lerp(half3(1, 1, 1), _LipUpper.rgb, upperLip);
    // anime: the paint's dark lip base is gone with the detail, so the lips are a rosier, deeper version of the skin itself
    lipColor = lerp(half3(0.80h, 0.60h, 0.60h) * lerp(1.0h, 1.12h, upperLip), lipColor, realK);
    albedo = lerp(albedo, albedo * lipColor, mA.r * _LipStrength);
    // deep skin: the lower lip has a darker border, about a millimetre wide on the lip mask's edge (the upper lip's top edge in the
    // mask is a soft 4-9 mm fade, so it gets none); without it the lip melted into the chin
    albedo *= 1.0h - _LipLiner * saturate(mA.r * 2.4h) * saturate((1.0h - mA.r) * 2.4h) * (1.0h - upperLip);
    // melanin is never perfectly even: soft patches at three scales plus a small melanin (yellow-brown) /
    // blood (red) hue wobble, so skin never reads as one flat color
    half mottle = (mc.g - 0.5h) * 2.0h;
    half mottleMid = (mm.g - 0.5h) * 2.0h;
    half mottleFine = (mf.g - 0.5h) * 2.0h * (1.0h - far) * realK;
    // the wide patches are tiled in UV space, so they jump at UV seams: full strength on the face island, _BodyMottle on the
    // body, whose seams (shoulder to armpit) show as tone lines when it is too strong. (Until the detail scale, the body's patches
    // were 2.7x the face's and needed 0.12; the island test was a box around the face, which also caught part of the torso.)
    half faceK = _HasDetailScale > 0.5h ? 1.0h - bodyK
                                        : (half)(saturate((0.475 - uv.x) * 60.0) * saturate((uv.y - 0.495) * 60.0));
    half wide = lerp(_BodyMottle, 1.0h, faceK) * realK;
    albedo *= 1.0h + _Mottle * wide * mottle + _MicroMottle * (0.65h * wide * mottleMid + 0.35h * mottleFine);
    albedo *= lerp(half3(1, 1, 1), half3(1.05h, 0.97h, 0.94h), saturate((mc.b - 0.5h) * 2.0h) * _Mottle * 3.0h * wide);
    half hueWob = (mm.b - 0.5h) * 2.0h * _MicroMottle * wide;
    albedo *= half3(1.0h + 0.55h * hueWob, 1.0h - 0.05h * hueWob, 1.0h - 0.55h * hueWob);
    // subtle natural melanin specks / fine freckles across nose bridge & upper cheekbones (mA.a cheek/nose zone)
    half3 hnFine = SAMPLE_TEXTURE2D(_HairNoise, sampler_HairNoise, uv * (19.0 * tileK)).rgb;
    half freckleMask = smoothstep(0.74h, 0.89h, hnFine.r) * smoothstep(0.40h, 0.70h, mc.b) * mA.a * (1.0h - mA.r) * realK;
    // single visible pores (~0.5 mm apart) on the nose, inner cheeks, forehead and chin, hardly any on the dry cheeks
    half pores = smoothstep(0.30h, 0.72h, hnFine.r) * saturate(mA.b * 0.95h + mA.a * 0.45h + 0.06h)
               * (1.0h - mA.r) * (1.0h - mA.g) * (1.0h - 0.75h * far) * _PoreDots * realK;
    albedo *= 1.0h - 0.24h * pores;
    albedo *= lerp(half3(1, 1, 1), half3(0.74h, 0.63h, 0.56h), freckleMask * 0.54h * (1.0h - far * 0.55h));
    // regional pigment: deeper (and a little warmer) around the eyes and mouth, on knuckles/elbows/knees
    half pig = saturate(mD.g * 0.80h + mD.b * (1.0h - mA.r) * 0.55h + mD.a * 0.6h) * _Pigment * realK; // (around the mouth, not on the lips)
    albedo *= lerp(half3(1, 1, 1), half3(0.76h, 0.70h, 0.68h), pig);
    // periorbital depth: the thin skin around the eyes is darker and cooler (violet-brown), most in the socket crease
    half orbital = saturate(mD.g * 1.2h * lerp(0.75h, 1.25h, 1.0h - ao)) * _OrbitalDepth * realK;
    albedo *= lerp(half3(1, 1, 1), half3(0.86h, 0.82h, 0.88h), orbital);
    albedo *= lerp(1.0h, ao, 0.36h) * lerp(1.0h, cavity, 0.16h);  // deeper creases, sockets, nostrils & pore pits
    // tattoos, freckles, beauty marks, scars, wrinkles: they tint the skin under its pores and oil, so ink keeps the skin's surface
    if (_DecalOn > 0.5h)
        albedo *= lerp(half3(1, 1, 1), SAMPLE_TEXTURE2D(_DecalMap, sampler_MaskC, uv).rgb * 2.0h, _DecalStrength);

    // --- surface: dry matte cheeks and jaw, an oily T-zone film that the pores break into points (never one
    //     smooth sheet), and moist lips scaled by _LipGloss (natural matte-satin male lips, hydrated female lips)
    half lipMask = mA.r;
    // the body has a soft sheen of its own (shoulders, chest, arms), weaker than the T-zone: fully dry-matte it read as clay
    // next to the face
    half oilZone = saturate(max(mA.b, _BodySheen * bodyK));
    half poreHills = saturate((cavity - 0.35h) / 0.65h) * (1.0h - 0.8h * pores);
    half film = oilZone * _OilSmoothness * lerp(1.0h, poreHills * poreHills, _PoreOilBreakup);
    half dry = (1.0h - oilZone) * (1.0h - lipMask) * (1.0h - mA.g);
    half smooth = _Smoothness - 0.07h * _DryMatte * dry + film + lipMask * (_LipGloss * 0.36h);
    smooth *= lerp(1.0h, 0.84h + 0.32h * mc.a, lerp(max(0.35h, _BodyMottle), 1.0h, faceK));
    smooth *= lerp(1.0h, cavity, 0.45h) * (1.0h - 0.35h * pores);
    smooth -= 0.05h * far;

    // --- normal: sculpt normal map + crisp photographic micro-relief (pores, skin lines, lip creases, palm ridges).
    //     Pores are a little bigger and deeper through the oily T-zone.
    half relief = (1.0h - 0.88h * lipMask) * (1.0h - 0.80h * mA.g) * (1.0h + 0.22h * oilZone);
    half3 nBase = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
    half3 nFine = UnpackNormalScale(SAMPLE_TEXTURE2D(_PoreNormal, sampler_PoreNormal, microUV),
                                    _PoreStrength * relief * (1.0h - 0.65h * far));
    // coarse layer sampled ~2.5 mips blurrier: turns pore grain into soft organic macro skin waviness
    half3 nCoarse = UnpackNormalScale(SAMPLE_TEXTURE2D_BIAS(_PoreNormal, sampler_PoreNormal, uv * (_MicroScale * tileK), 2.5),
                                      _MicroStrength * relief);
    // crisp realK photographic vertical lip creases (Skin_Lip_N): the crease walls (steep slopes) also break the lip
    // sheen into vertical bands
    half3 nLipRaw = UnpackNormalScale(SAMPLE_TEXTURE2D(_LipNormal, sampler_LipNormal, uv * (_PoreScale * 1.45)), 1.0h);
    half lipFade = lipMask * (1.0h - 0.65h * far);
    half lipCrease = saturate(length(nLipRaw.xy) * 2.4h) * lipFade;
    half2 lipXY = nLipRaw.xy * (1.25h * lipFade);
    half3 nLip = half3(lipXY, sqrt(saturate(1.0h - dot(lipXY, lipXY))));
    // palm friction ridges (Skin_Palm_N)
    half3 nPalm = UnpackNormalScale(SAMPLE_TEXTURE2D(_PalmNormal, sampler_PalmNormal, uv * (_PoreScale * 0.85 * tileK)),
                                    0.75h * mA.g * (1.0h - 0.70h * far));
    half3 nMicro = normalize(half3(nFine.xy + nCoarse.xy + nLip.xy + nPalm.xy, nFine.z * nCoarse.z * nLip.z * nPalm.z));
    if (_DecalReliefOn > 0.5h) // scars, raised moles, wrinkles
        nMicro.xy += SAMPLE_TEXTURE2D(_DecalRelief, sampler_MaskC, uv).rg * 2.0h - 1.0h;
    half3 normalTS = normalize(half3(nBase.xy + nMicro.xy, nBase.z * nMicro.z));
    smooth = lerp(smooth, smooth * 0.62h, lipCrease);

    float2 hairUV = uv * (_HairTiling * 1.25);
    half3 hn = SAMPLE_TEXTURE2D(_HairNoise, sampler_HairNoise, hairUV).rgb; // crisp fine follicles, grain, coarse
    half farHair = (half)saturate(log2(max(max(fwidth(hairUV.x), fwidth(hairUV.y)) * 512.0, 1.0)) * 0.42 - 0.25);
    half evenGrain = saturate(smoothstep(0.24h, 0.78h, hn.g) + (hn.b - 0.43h) * 0.3h); // grain spread evenly over 0..1
    // follicles about 0.8 mm apart: the grain of shaved skin and stubble, still readable in a portrait shot
    half follicle = smoothstep(0.20h, 0.52h, SAMPLE_TEXTURE2D(_HairNoise, sampler_HairNoise, uv * (_HairTiling * 0.8) + float2(0.21, 0.58)).r);
    follicle = lerp(0.35h, follicle, realK); // anime: the shaved area is one even tint, no grain
    half subsurface = 1.0h;
    // blonde, red and gray hair (HairColorModel.hlsl): it does not darken the skin it grows on, and its single hairs blend together
    half hairLight = HairLightness(_HairColor.rgb);
    half beardLight = HairLightness(_BeardColor.rgb);

    // --- 5 o'clock shadow (men): hair cut at the skin shows through shaved skin as a faint cool olive-charcoal cast
    //     over the whole beard area, feathered a few mm past it (blurred mask), with fine follicle grain that thins
    //     out toward the edge. 3D beards then grow out of stubbled skin instead of sitting on baby-smooth cheeks.
    half beardArea = saturate(max(mBs.r, max(mBs.g, mBs.b)) * 1.5h);
    half shave = beardArea * _ShaveShadow * lerp(0.15h, 1.0h, realK); // anime: hardly any 5 o'clock shadow
    half lumA = dot(albedo, half3(0.30h, 0.59h, 0.11h));
    half3 shaved = lerp(albedo, lumA * half3(1.12h, 1.0h, 0.94h), 0.42h) * 0.62h;
    albedo = lerp(albedo, shaved, saturate(shave * 0.75h));
    albedo = lerp(albedo, albedo * 0.35h + _BeardColor.rgb * 0.5h, follicle * saturate(shave * 1.1h));

    // --- facial hair: follicle stubble -> dense coily root base under the beard cards / 3D beard, plus sparse stubble
    //     just past the trimmed edge that fades outward (blurred zones minus sharp zones)
    half beardZone = saturate(mB.r * _Mustache * 0.90h + mB.g * _ChinBeard + mB.b * _JawBeard);
    half beardZoneSoft = saturate((mBs.r * _Mustache * 0.90h + mBs.g * _ChinBeard + mBs.b * _JawBeard) * 1.4h);
    half beardD = saturate(beardZone * _BeardDensity * 1.15h);
    half feather = saturate(beardZoneSoft - beardZone) * saturate(_BeardDensity * 1.5h) * _BeardFeather;
    // cut hair under and at the skin darkens it as one soft tone (it keeps its depth at any distance)...
    albedo = lerp(albedo, albedo * lerp(0.38h, 0.50h, beardLight) + _BeardColor.rgb * lerp(0.8h, 0.55h, beardLight),
                  saturate(beardD * 1.45h + feather * 0.35h) * 0.85h * lerp(0.25h, 1.0h, realK));
    // ...and single follicles / short coils sit on top: dots for stubble, a filled-in coily base for a realK beard
    half stubbleD = min(max(beardD, feather * 0.6h), 0.78h);
    half dotCov = follicle * smoothstep(0.02h, 0.30h, stubbleD) * 0.85h;
    half baseCov = HairCoverage(saturate((stubbleD - 0.26h) * 1.75h), evenGrain, max(farHair, 0.45h * beardLight));
    half beardCov = max(dotCov, baseCov) * lerp(0.78h, 0.90h, saturate((beardD - 0.45h) * 2.0h));
    half3 beardAlb = _BeardColor.rgb * lerp((0.65h + 0.9h * hn.g) * (0.8h + 0.45h * hn.b), 0.90h + 0.25h * hn.g, beardLight);
    beardCov = lerp(smoothstep(0.22h, 0.50h, beardD), beardCov, realK); // anime: one solid shape with a clean edge, no stubble haze
    beardAlb = lerp(_BeardColor.rgb, beardAlb, realK);
    albedo = lerp(albedo, beardAlb, beardCov);
    smooth = lerp(smooth, 0.16h, beardCov);
    subsurface *= 1.0h - beardCov * 0.85h;
    half3 hairBump = UnpackNormalScale(SAMPLE_TEXTURE2D(_PoreNormal, sampler_PoreNormal, uv * _HairTiling * 1.7), 1.4h);
    normalTS = normalize(lerp(normalTS, hairBump, beardCov * 0.65h));

    // --- scalp hair: crisp follicle-textured line-up / hairline, per-azimuth fades (even / drop / burst / temp taper),
    //     hard part, shaved designs, dark velvety 360 & 720 waves.
    //     Under a parted volume style (braids, cornrows: _ScalpPart) the parts and the hairline are bare scalp:
    //     a soft natural edge, no buzz coverage, no scalp shadow band, only faint fine new growth on a slightly
    //     lighter, satin scalp (C# also caps the painted density there, see HairStyles.Scalp).
    half partK = _ScalpPart;

    // Crisp barbershop line-up: razor-clean front/temple edge + squared 90-degree temple corner at high _LineUp.
    half lu = saturate(_LineUp) * (1.0h - partK) * _HasMaskS;
    half frontTemple = _HasMaskS > 0.5h ? (1.0h - smoothstep(0.36h, 0.46h, az)) : 0.0h;
    // Straight hairline emphasizes crisp corner box; rounded/widow's peak soften it; receding has no box corner cut.
    // Height gate keeps the temple corner strictly at the hairline level (never cutting diagonal strips up into the crown!).
    half boxScale = (_HairlineShape > 3.5h) ? 0.0h
                  : (_HairlineShape > 1.5h) ? 0.25h
                  : (_HairlineShape > 0.5h) ? 1.25h : 1.0h;
    half hlCornerTop = 0.064h + max(0.0h, _HairlineShift * 0.028h);
    half cornerYGate = smoothstep(hlCornerTop + 0.004h, hlCornerTop - 0.014h, sy) * smoothstep(0.015h, 0.040h, sz);
    half luBox = smoothstep(0.45h, 0.95h, lu) * boxScale * cornerYGate;
    half cornerCut = smoothstep(0.185h, 0.238h, az) * (1.0h - smoothstep(0.244h, 0.268h, az)) * 0.30h * luBox;
    half scalpField = saturate(mC.r - cornerCut);

    half edgeW = lerp(_HairEdge, max(_HairEdge, 0.075h), partK);
    edgeW = lerp(edgeW, min(edgeW, lerp(0.045h, 0.006h, lu)), frontTemple);
    half hlBreakup = (evenGrain - 0.5h) * lerp(0.010h, 0.045h, saturate((edgeW - 0.012h) / 0.078h));
    hlBreakup *= lerp(1.0h, lerp(1.0h, 0.18h, lu), frontTemple);
    half hairline = smoothstep(0.5h - edgeW, 0.5h + edgeW, scalpField + hlBreakup);

    // Per-azimuth / 2D-head-space fade curve (_FadeShape):
    //   0 = even (default: constant height all round, identical to legacy fades)
    //   1 = drop fade (stays crisp/high at front & temples, drops smoothly down behind ear toward nape)
    //   2 = burst fade (true 2D semi-circular radial fade around the ear; full hair at temples and down the nape)
    //   3 = temp taper (silky 2D radial taper at the temple sideburn and lower nape only; sides over/behind ear stay full)
    half fadeH = _FadeHeight;
    half fadeSoft = _FadeSoftness;
    half fadeT = smoothstep(fadeH - fadeSoft, fadeH + fadeSoft, mC.g);
    if (_HasMaskS > 0.5h && _FadeShape > 0.5h)
    {
        if (_FadeShape < 1.5h) // drop fade
        {
            half drop = smoothstep(0.46h, 0.86h, az);
            fadeH = _FadeHeight + lerp(0.08h, -0.42h, drop);
            fadeT = smoothstep(fadeH - fadeSoft, fadeH + fadeSoft, mC.g);
        }
        else if (_FadeShape < 2.5h) // burst fade: true 2D semi-circle radiating smoothly around the ear
        {
            half rEar = length(half2((sz + 0.008h) * 0.86h, sy + 0.006h));
            half rIn = lerp(0.022h, 0.050h, saturate(_FadeHeight));
            half rOut = rIn + lerp(0.034h, 0.048h, saturate(_FadeSoftness / 0.15h));
            half burstT = smoothstep(rIn, rOut, rEar);
            half frontKeep = smoothstep(0.28h, 0.18h, az); // forehead stays full
            fadeT = max(burstT, frontKeep);
        }
        else // temp taper: silky 2D radial fade at temples (sideburn box) and lower nape only
        {
            half rTemp = length(half2((sz - 0.036h) * 0.90h, (sy - 0.004h) * 0.82h));
            half tIn = lerp(0.010h, 0.028h, saturate(_FadeHeight));
            half tOut = tIn + 0.036h;
            half tempT = smoothstep(tIn, tOut, rTemp);
            half tempGate = smoothstep(0.18h, 0.28h, az) * (1.0h - smoothstep(0.46h, 0.58h, az));
            half napeLo = lerp(-0.072h, -0.032h, saturate(_FadeHeight));
            half napeT = smoothstep(napeLo, napeLo + 0.044h, sy);
            half napeGate = smoothstep(0.66h, 0.82h, az);
            fadeT = min(lerp(1.0h, tempT, tempGate), lerp(1.0h, napeT, napeGate));
        }
    }

    // Razor hard part (-1 left / +1 right) and shaved fade designs (1..4 in 2x2 atlas on camera-facing right side fade)
    half razorCut = 0.0h;
    half hardPartCut = 0.0h;
    if (_HasMaskS > 0.5h && abs(_HardPart) > 0.5h && partK < 0.5h)
    {
        half backT = saturate((0.068h - sz) / 0.095h);
        half partX = (_HardPart > 0.0h ? 1.0h : -1.0h) * lerp(0.047h, 0.036h, backT);
        half dPart = abs(sx - partX) + (hn.b - 0.43h) * 0.00045h;
        half hlBaseY = 0.038h + _HairlineShift * 0.028h;
        hardPartCut = (1.0h - smoothstep(0.0012h, 0.0024h, dPart))
                    * smoothstep(0.44h, 0.55h, scalpField)
                    * smoothstep(hlBaseY - 0.004h, hlBaseY + 0.006h, sy)
                    * smoothstep(-0.034h, 0.004h, sz);
        razorCut = max(razorCut, hardPartCut);
    }
    if (_HasMaskS > 0.5h && _HairDesign > 0.5h && partK < 0.5h)
    {
        // Placed on character's right side (sx > 0: faces front34/head34/side studio cameras), above & behind the temple/ear
        float2 dUV = float2((0.038 - (float)sz) / 0.084, ((float)sy - 0.016) / 0.066);
        float2 dGradX = ddx(dUV) * 0.5;
        float2 dGradY = ddy(dUV) * 0.5;
        if (sx > 0.030h && dUV.x > 0.0 && dUV.x < 1.0 && dUV.y > 0.0 && dUV.y < 1.0)
        {
            int did = clamp((int)(_HairDesign + 0.5h) - 1, 0, 3);
            float2 cellUV = (float2((float)(did & 1), (float)(did >> 1)) + clamp(dUV, 0.02, 0.98)) * 0.5;
            half dSample = SAMPLE_TEXTURE2D_GRAD(_HairDesignMap, sampler_MaskC, cellUV, dGradX, dGradY).r;
            half dGate = smoothstep(0.030h, 0.044h, sx) * smoothstep(0.46h, 0.56h, scalpField);
            razorCut = max(razorCut, dSample * dGate);
        }
    }

    half fadeDensity = lerp(_FadeMin, 1.0h, fadeT);
    half lineUpEdgeBoost = smoothstep(0.49h, 0.56h, scalpField) * (1.0h - smoothstep(0.62h, 0.85h, scalpField))
                         * frontTemple * smoothstep(0.55h, 1.0h, lu) * smoothstep(0.15h, 0.55h, fadeDensity) * step(0.05h, _HairDensity);
    half hairD = hairline * fadeDensity * _HairDensity * (1.0h - 0.6h * partK);
    hairD = saturate(hairD + 0.14h * lineUpEdgeBoost * _HairDensity) * (1.0h - razorCut);

    half scalpSkin = smoothstep(0.46h, 0.58h, scalpField) * partK;
    albedo *= lerp(half3(1, 1, 1), half3(1.07h, 1.045h, 1.04h), saturate(scalpSkin * 0.8h + razorCut * hairline * fadeDensity * _HairDensity * 0.55h));
    smooth = lerp(smooth, max(smooth, 0.33h), saturate(scalpSkin * 0.45h + razorCut * hairline * fadeDensity * _HairDensity * 0.35h));

    // Painted fade dyed top (only active when no hair mesh is attached and tip dye is set; keeps subtle dark root grain)
    half paintedTipMix = _HairTipLength > 0.001h
        ? smoothstep(lerp(0.68h, 0.20h, _HairTipLength), lerp(0.96h, 0.62h, _HairTipLength), fadeT)
          * saturate(_HairTipLength * 1.35h) * (0.62h + 0.38h * hn.g)
        : 0.0h;
    half3 scalpHairCol = lerp(_HairColor.rgb, _HairTipColor.rgb, paintedTipMix);
    half scalpHairLight = HairLightness(scalpHairCol);

    // scalp shaded by the short hair on it (light hair hardly does: a dark scalp under a gray fade reads as dirt)
    half scalpShade = saturate(hairD * 1.5h + 0.22h * lineUpEdgeBoost * (1.0h - razorCut)) * hairline * (1.0h - partK);
    albedo *= lerp(1.0h, lerp(0.50h, 0.84h, scalpHairLight), scalpShade);
    half hairCov = HairCoverage(hairD, lerp(evenGrain, hn.r, partK * 0.7h), max(farHair * (1.0h - 0.7h * partK), 0.45h * scalpHairLight * (1.0h - partK)));
    // Waves only appear in the thicker brushed top zone; faded temple/ear stubble stays ultra-fine matte dots
    half waveAmt = _WavesStrength * smoothstep(0.28h, 0.72h, fadeT) * (1.0h - partK) * (1.0h - razorCut);
    half wavePat = mC.b;
    half2 w720Grad = half2(0.0h, 0.0h);
    if (_WaveSwirl > 0.01h && waveAmt > 0.01h && _HasMaskS > 0.5h)
    {
        // 720 swirled / wolf waves: seamless 2-arm spiral radiating from crown whorl (integer multiplier = zero midline seam)
        float3 relC = float3((float)sx, (float)sy - 0.115, (float)sz + 0.038);
        float rC = length(relC);
        float phiC = atan2((float)sx, -((float)sz + 0.038));
        float swirlFade = smoothstep(0.010, 0.034, rC);
        float ph720 = rC * 440.0 + phiC * 2.0 * swirlFade + sin(phiC * 3.0) * 0.32 * swirlFade;
        half w720 = (half)(0.5 + 0.5 * cos(ph720));
        wavePat = lerp(mC.b, w720, _WaveSwirl);
        half s720 = (half)sin(ph720) * (1.10h * waveAmt * _WaveSwirl);
        w720Grad = half2((half)cos(phiC), (half)sin(phiC)) * s720;
    }
    // Rich charcoal-black brushed waves with subtle dark ripple variation (never silver zebra stripes!)
    half waveLo = lerp(0.82h, 0.72h, _WaveSwirl);
    half waveHi = lerp(1.14h, 1.24h, _WaveSwirl);
    half wave = lerp(1.0h, lerp(waveLo, waveHi, wavePat), waveAmt);
    half grain = (0.60h + 0.80h * hn.g) * (0.84h + 0.32h * hn.b);
    half3 hairAlb = scalpHairCol * lerp(grain, 0.88h + 0.24h * hn.g, 0.8h * scalpHairLight) * lerp(wave, 0.5h + 0.5h * wave, scalpHairLight);
    // anime: the fade is a solid shape (its density steps the tone, no dots), waves stay as soft bands
    hairCov = lerp(smoothstep(0.08h, 0.30h, hairD) * saturate(0.55h + hairD), hairCov, realK);
    hairAlb = lerp(scalpHairCol * lerp(1.0h, wave, 0.6h), hairAlb, realK);
    albedo = lerp(albedo, hairAlb, hairCov);
    // Subtle 4K tangent-space 360/720-wave ridge normal: gentle brushed-hair ripple catching soft satin sheen
    half3 waveNormal = hairBump;
    // derivatives taken outside the branch: inside it, a 2x2 quad half in / half out of the waves has none (undefined mips on
    // Vulkan / Metal; D3D flattens the branch); same mip as the implicit sample wherever the branch is uniform
    float2 wDx = ddx(uv), wDy = ddy(uv);
    if (waveAmt > 0.02h && hairCov > 0.02h)
    {
        float wStep = 1.0 / 2048.0;
        half wR = SAMPLE_TEXTURE2D_GRAD(_MaskC, sampler_MaskC, uv + float2(wStep, 0.0), wDx, wDy).b;
        half wL = SAMPLE_TEXTURE2D_GRAD(_MaskC, sampler_MaskC, uv - float2(wStep, 0.0), wDx, wDy).b;
        half wU = SAMPLE_TEXTURE2D_GRAD(_MaskC, sampler_MaskC, uv + float2(0.0, wStep), wDx, wDy).b;
        half wD = SAMPLE_TEXTURE2D_GRAD(_MaskC, sampler_MaskC, uv - float2(0.0, wStep), wDx, wDy).b;
        half2 wGrad = half2(wR - wL, wU - wD) * (lerp(0.85h, 0.50h, _WaveSwirl) * waveAmt) + w720Grad;
        half3 wN = normalize(half3(-wGrad.x, -wGrad.y, 1.0h));
        waveNormal = normalize(half3(hairBump.xy * 0.75h + wN.xy, hairBump.z * wN.z));
    }
    half waveCrest = smoothstep(0.40h, 0.90h, wavePat) * waveAmt;
    smooth = lerp(smooth, lerp(0.13h, 0.16h, _WaveSwirl) + lerp(0.07h, 0.11h, _WaveSwirl) * waveCrest, hairCov);
    normalTS = normalize(lerp(normalTS, waveNormal, hairCov * 0.85h));
    subsurface *= 1.0h - hairCov * 0.86h;

    // --- sectioned braids: the skin between the braid roots is the base of each section, hair slicked flat and pulled into
    //     the braid: dark, satin, combed outward from a clean bare centre part, feathering into baby hair at the hairline.
    //     (A painted buzz cut there read as a fade; bare skin there read as hair loss.)
    half sleekCov = 0.0h;
    if (_ScalpSleek > 0.001h)
    {
        // combed strands: noise stretched along u, the direction from the part out over the sides (two widths: ~1 mm
        // clumps that read in a portrait, fine strands up close)
        half3 comb = SAMPLE_TEXTURE2D(_HairNoise, sampler_HairNoise, float2(uv.x * 2.6, uv.y * 46.0)).rgb;
        half combFine = SAMPLE_TEXTURE2D(_HairNoise, sampler_HairNoise, float2(uv.x * 5.0, uv.y * 24.0) + float2(0.37, 0.11)).g;
        half strand = saturate(smoothstep(0.2h, 0.7h, comb.b) * 0.6h + smoothstep(0.25h, 0.78h, combFine) * 0.4h);
        half bare = max(CentrePart(uv, hn.b) * _PartLine, hardPartCut);
        half sleekZone = smoothstep(0.46h, 0.70h, scalpField + (strand - 0.5h) * 0.22h); // thins out strand by strand at the hairline
        sleekCov = saturate(sleekZone * 1.3h - (1.0h - strand) * 0.36h) * (1.0h - bare) * _ScalpSleek;
        half3 sleekAlb = _HairColor.rgb * lerp(0.50h + 0.85h * strand, 0.78h + 0.40h * strand, hairLight);
        albedo = lerp(albedo, sleekAlb, sleekCov);
        smooth = lerp(smooth, 0.22h + 0.10h * strand, sleekCov);
        half3 combN = normalize(half3(nBase.x, nBase.y + (strand - 0.5h) * 0.35h, nBase.z));
        normalTS = normalize(lerp(normalTS, combN, sleekCov * 0.85h));
        subsurface *= 1.0h - sleekCov * 0.86h;
    }

    // --- default underwear (until clothing is chosen)
    //     _MaskU (UnderwearMask.cs) holds the distance to the garment's edge in mm: a clean edge at any distance, a hem
    //     band with its stitch line, and the soft dark line the fabric throws on the skin next to it.
    //     The waistband has its own distance (A) and is moved up or down by _WaistShape, a curve of the direction round the hips
    //     (B = its cosine, 1 in front): body sliders drag the skin up and down, the waistband stays level (CharacterAppearance).
    half4 uwMap = SAMPLE_TEXTURE2D(_MaskU, sampler_MaskA, uv);
    half dir = uwMap.b * 2.0h - 1.0h;
    half waistMm = (uwMap.a - 0.5h) * 72.0h
                 + clamp(_WaistShape.x + dir * (_WaistShape.y + dir * (_WaistShape.z + dir * (_WaistShape.w + dir * (_WaistShape2.x + dir * _WaistShape2.y)))),
                         -28.0h, 28.0h); // (never past the 36 mm the map holds: the rest of the body must stay outside)
    half2 uwMm = half2(min((uwMap.r - 0.5h) * 24.0h, waistMm), (uwMap.g - 0.5h) * 24.0h);
    uwMm = lerp(half2(-12.0h, -12.0h), uwMm, half2(_UnderwearBottom, _UnderwearTop));
    half uwIn = max(uwMm.x, uwMm.y);                     // mm inside the nearest garment edge (negative = skin)
    half uwPx = max(fwidth(uwIn) * 0.7h, 0.3h);
    half uw = smoothstep(-uwPx, uwPx, uwIn);
    half uwOld = smoothstep(0.35h, 0.65h, saturate(mB.a * _UnderwearBottom + mC.a * _UnderwearTop));
    uw = lerp(uwOld, uw, _HasMaskU);
    half hem = (1.0h - smoothstep(7.2h, 7.8h, uwIn)) * _HasMaskU;
    half stitch = saturate(1.0h - abs(uwIn - 7.6h) / max(0.6h, uwPx)) * saturate(1.0h - uwPx * 0.45h) * _HasMaskU;
    half contact = smoothstep(-5.0h, 0.0h, uwIn) * (1.0h - uw) * _HasMaskU;
    albedo *= 1.0h - 0.30h * contact;
    half3 cloth = _UnderwearColor.rgb * (0.9h + 0.2h * hn.b) * (1.0h + 0.28h * hem - 0.45h * stitch);
    albedo = lerp(albedo, cloth, uw);
    smooth = lerp(smooth, 0.18h, uw);
    normalTS = normalize(lerp(normalTS, half3(0, 0, 1), uw * 0.7h));
    subsurface *= 1.0h - uw;

    // Painted short scalp/beard hair absorbs glancing skin specular so waves stay deep velvet black (zero silver)
    half hairSpecDamp = 1.0h - saturate(hairCov * 0.82h * (1.0h - 0.28h * waveCrest) + beardCov * 0.55h + sleekCov * 0.62h);

    s.albedo = albedo;
    s.smoothness = saturate(smooth);
    s.normalTS = normalTS;
    s.subsurface = subsurface;
    s.ao = ao;
    s.specOcc = lerp(1.0h, ao * ao, _SpecOcclusion) * lerp(1.0h, cavity * cavity, 0.72h * _SpecOcclusion) * hairSpecDamp
              * (1.0h - 0.55h * lipCrease) * (1.0h - 0.65h * uw); // cotton has no glancing sheen (it drew bright dots along the groin fold)
    // Dual-lobe crisp sebum / pore-hill micro-sparkle (evaluated from direct lights on sharp pore normals):
    // gives living micro-highlights across forehead, brow ridge, nose, cheekbones & glossy lower lip while
    // keeping pore cavities, lip creases and dry cheeks matte (cavity^2 gating prevents any plastic look!).
    half patchOil = (0.10h + 0.90h * oilZone) * (0.55h + 0.45h * mc.a) * (0.35h + 0.65h * poreHills * poreHills)
                  * (1.0h - 0.45h * _DryMatte * dry);
    s.oilLobe = saturate(patchOil * _OilSpecStrength + lipMask * _LipGloss * (1.0h - 0.6h * lipCrease))
              * subsurface * s.specOcc * (1.0h - 0.35h * far);
    s.lipMask = lipMask * subsurface;
    s.hairScatter = saturate(hairCov * scalpHairLight + sleekCov * hairLight + beardCov * beardLight) * (1.0h - uw);
    return s;
}

// Curvature-aware 3-channel pre-integrated skin scattering (Penner GPU Pro 2 approximation) +
// dual-lobe tight oil/sebum micro-specular (breaks up across fine pores instead of turning plastic).
half3 SkinScatterAndOilLobe(Light light, half3 normalWS, half3 geoNormalWS, half3 viewDirWS,
                            half3 diffuseColor, half sssAmount, half curvature, half oilWeight, half lipMask, half hairScatter)
{
    half3 L = light.direction;
    half attenShadow = lerp(1.0h, light.shadowAttenuation, 0.78h);
    half atten = light.distanceAttenuation * attenShadow;

    // 1) 3-channel wavelength-dependent RGB wrap (R scatters widest, G medium, B narrow).
    // Uses smooth geometric normal so fine pores don't blur the subsurface scatter.
    half ndlGeo = dot(geoNormalWS, L);
    half lambert = saturate(ndlGeo);
    half curvScale = 0.55h + 0.75h * curvature;
    half3 radii = lerp(half3(1.0h, 0.42h, 0.16h) * (_SSSWrap * curvScale), half3(0.5h, 0.5h, 0.5h), hairScatter); // (light hair: SlopCreator/Hair's wrap)
    half3 rgbWrap = saturate((ndlGeo + radii) / (1.0h + radii));
    half3 scatterBell = max(rgbWrap - lambert, 0.0h);
    // Warm blood-under-skin terminator tint, scaled cleanly by diffuseColor so deep skin stays rich mahogany
    half3 sss = scatterBell * diffuseColor * lerp(_SSSColor.rgb * sssAmount, half3(1, 1, 1), hairScatter);

    // Subtle backlit translucency through thin regions (ears, nostrils, lips) where curvature is high
    half backWrap = pow(saturate(dot(viewDirWS, -L + geoNormalWS * 0.35h)), 3.5h);
    sss += backWrap * curvature * _SSSColor.rgb * diffuseColor * (0.22h * sssAmount);

    // 2) Dual-lobe tight sebum / pore micro-specular (GGX lobe evaluated on fine pore normalWS).
    // Gives realistic pinpoint sheen on forehead, nose bridge, cheekbones & moist lower lip.
    half3 H = SafeNormalize(L + viewDirWS);
    half NoH = saturate(dot(normalWS, H));
    half NoV = max(dot(normalWS, viewDirWS), 1e-4h);
    half NoL = saturate(dot(normalWS, L));
    half LoH = saturate(dot(L, H));
    half oilSmooth = saturate(lerp(_OilSpecSmoothness, 0.74h, lipMask));
    half r = max(1.0h - oilSmooth, 0.18h);
    half a = r * r;
    half a2 = a * a;
    half d = NoH * NoH * (a2 - 1.0h) + 1.0h;
    half D = a2 / max(PI * d * d, 1e-5);
    half k = (r + 1.0h);
    k = (k * k) * 0.125h;
    half G = (NoV / (NoV * (1.0h - k) + k)) * (NoL / (NoL * (1.0h - k) + k));
    half F0 = lerp(0.026h, 0.040h, lipMask);
    half F = F0 + (1.0h - F0) * pow(saturate(1.0h - LoH), 5.0h);
    half oilSpec = min((D * G * F) / max(4.0h * NoV, 1e-4h), 1.8h);
    half3 oil = oilSpec * oilWeight * light.shadowAttenuation * NoL;

    return light.color * (atten * sss + light.distanceAttenuation * oil);
}

// Only the main light casts shadows, so a back light (rim) shines right through the head: it lit the side of the nose and
// the front of the cheek with a hard wet-looking streak. A light from behind can only reach skin that turns away from the viewer.
// The middle of the face (nose, mouth, inner cheeks) is never reached: there the nostril's outline caught it like a nose ring.
half BackLightReach(half3 lightDir, half3 geoN, half3 viewDir, float2 uv)
{
    half2 fromFace = (half2)((uv - float2(0.2524, 0.655)) / float2(0.105, 0.125));
    half face = 1.0h - smoothstep(0.65h, 1.0h, dot(fromFace, fromFace));
    half behind = saturate(0.15h - dot(lightDir, viewDir) * 4.0h);
    half facing = smoothstep(0.22h, 0.55h, dot(geoN, viewDir));
    return 1.0h - behind * max(facing, face);
}

void InitializeSkinInputData(Varyings input, half3 normalTS, out InputData inputData)
{
    inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    float sgn = input.tangentWS.w;
    float3 bitangent = sgn * cross(input.normalWS.xyz, input.tangentWS.xyz);
    half3x3 tangentToWorld = half3x3(input.tangentWS.xyz, bitangent.xyz, input.normalWS.xyz);
    inputData.tangentToWorld = tangentToWorld;
    inputData.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));
    inputData.viewDirectionWS = viewDirWS;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    inputData.shadowCoord = input.shadowCoord;
#elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
#else
    inputData.shadowCoord = float4(0, 0, 0, 0);
#endif
    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

#if defined(_SCREEN_SPACE_IRRADIANCE)
    inputData.bakedGI = SAMPLE_GI(_ScreenSpaceIrradiance, input.positionCS.xy);
#elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
    inputData.bakedGI = SAMPLE_GI(input.vertexSH,
        GetAbsolutePositionWS(inputData.positionWS),
        inputData.normalWS,
        inputData.viewDirectionWS,
        input.positionCS.xy,
        input.probeOcclusion,
        inputData.shadowMask);
#else
    inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
#endif
}

float _SlopDebugId;   // global (Shader.SetGlobalFloat), clipping QA only

// Set by a game (Shader.SetGlobalVector), 0 in the creator: how much light dim skin gets back, the brightness it starts under, and the
// distances it fades over. In a dark room a white wall returns ten times the light of deep skin: a face went black long before the room did.
float4 _SlopSkinLift;

// Dim skin is multiplied up, never given light of its own: a room with no light stays black, and the form and the light's color stay.
// Judged by the light here on the person's skin tone, not on this texel, so hair, brows and lips keep their contrast with the skin.
half3 LiftDimSkin(half3 color, half3 albedo, float3 positionWS)
{
    float near = 1.0 - smoothstep(_SlopSkinLift.z, max(_SlopSkinLift.w, _SlopSkinLift.z + 0.01), distance(positionWS, _WorldSpaceCameraPos));
    float lit = Luminance((float3)color) / max(Luminance((float3)albedo), 0.004) * Luminance((float3)_SkinTone.rgb);
    float u = lit / max(_SlopSkinLift.y, 1e-4);
    return color * (half)(1.0 + _SlopSkinLift.x * near / (1.0 + u * u));
}

void SkinPassFragment(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SkinSurface skin = EvaluateSkin(input.uv);

    // Clipping QA (Editor/ClothClipScan.cs): a flat colour, skin green / cloth red, after every discard. Global, 0 in the game.
    if (_SlopDebugId > 0.5)
    {
        // 1 = flat colour; 2 = distance to the camera in mm (R high byte, G low byte), B marks the part (skin 1, cloth 0.5)
        float slopMM = min(65535.0, length(input.positionWS - _WorldSpaceCameraPos) * 1000.0);
        // hands (zone 12 in Skin_Zones R) get B = 0.9: under long sleeves a hand is a separate skin patch and is not a hole
        uint slopZone = (uint)(SAMPLE_TEXTURE2D_LOD(_ZoneMap, sampler_ZoneMap, input.uv, 0).r * 255.0 / 16.0 + 0.5);
        half slopPart = slopZone == 12u ? 0.9 : 1.0;
        outColor = _SlopDebugId > 1.5 ? half4(floor(slopMM / 256.0) / 255.0, fmod(floor(slopMM), 256.0) / 255.0, slopPart, 1) : half4(0, 1, 0, 1);
    #ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = 0;
    #endif
        return;
    }

    if (SLOP_TOON_ON)
    {
        // anime style: flat cel shading on the smooth (mesh) normal, bent toward the skull near the face
        InputData toonData;
        InitializeSkinInputData(input, half3(0, 0, 1), toonData);
        half3 toonN = ToonNormal(NormalizeNormalPerPixel(input.normalWS), input.positionWS, 0.85h);
        half faceK = ToonFaceAmount(input.positionWS); // the face is lit almost all over, shade only at its far sides
        half3 toonColor = ToonLighting(ToonSaturate(skin.albedo, 1.08h), toonN, toonData.viewDirectionWS, input.positionWS,
                                       toonData.shadowCoord, toonData.normalizedScreenSpaceUV, 0.7h, 0.30h * faceK);
        outColor = half4(min(MixFog(toonColor, toonData.fogCoord), HALF_MAX), 1.0h);
    #ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = EncodeMeshRenderingLayer();
    #endif
        return;
    }

    SurfaceData surfaceData = (SurfaceData)0;
    surfaceData.albedo = skin.albedo;
    surfaceData.metallic = 0.0h;
    surfaceData.specular = half3(0, 0, 0);
    surfaceData.smoothness = skin.smoothness;
    surfaceData.normalTS = skin.normalTS;
    surfaceData.occlusion = 1.0h;
    surfaceData.alpha = 1.0h;

    InputData inputData;
    InitializeSkinInputData(input, surfaceData.normalTS, inputData);

    BRDFData brdfData;
    InitializeBRDFData(surfaceData, brdfData);
    // skin F0 is ~0.028, URP's dielectric default is 0.04: too much white sheen makes deep skin look ashy.
    // Creases, pores and skin lines lose most of their highlight (specular occlusion).
    brdfData.specular *= _SpecularScale * skin.specOcc;
    // URP lets rough surfaces reflect up to (smoothness + F0) of the environment at glancing angles: on
    // skin that reads as a wet, vaseline rim. Keep only part of it.
    brdfData.grazingTerm = lerp(max(brdfData.specular.r, max(brdfData.specular.g, brdfData.specular.b)),
                                brdfData.grazingTerm, _GrazingScale) * skin.specOcc;
    BRDFData noClearCoat = (BRDFData)0;
    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData);
    // screen-space AO is noisy on a face this close (its 0.3 m radius sees the hair next to it): soften it, the baked map
    // carries the creases. On the body it is the contact shadow where clothes meet skin (collar, sleeve openings, armholes,
    // short hems; the SSAO radius is 0.1 m since 2026-11-28): nearly full strength there, or the clothes look pasted on.
    half ssaoK = lerp(0.6h, 0.95h, saturate(DetailScale(input.uv) - 1.0h));
    aoFactor.indirectAmbientOcclusion = lerp(1.0h, aoFactor.indirectAmbientOcclusion, ssaoK) * skin.ao;
    aoFactor.directAmbientOcclusion = lerp(1.0h, aoFactor.directAmbientOcclusion, ssaoK);
    uint meshRenderingLayers = GetMeshRenderingLayer();
    half sss = _SSSStrength * skin.subsurface;

    // Screen-space geometric curvature (Penner GPU Pro 2): high on ears/nose/lips, low on torso/cheeks
    half3 geoN = NormalizeNormalPerPixel(input.normalWS);
    half curvature = clamp((half)(length(fwidth(geoN)) / max(length(fwidth(input.positionWS)), 1e-4) * 0.032), 0.08h, 1.0h);

    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    LightingData lightingData = CreateLightingData(inputData, surfaceData);
    half3 rawGI = GlobalIllumination(brdfData, noClearCoat, 0.0h,
                                     inputData.bakedGI, aoFactor.indirectAmbientOcclusion, inputData.positionWS,
                                     inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV);
    // Split diffuse GI from specular IBL and compress specular IBL strongly on matte skin so unclipped
    // studio HDRI stripboxes (1000+ radiance) can never stamp rectangular wet glare stripes onto cheeks/forehead.
    // (Cornea.shader still receives full unclipped HDRI catchlights!)
    half3 giDiff = inputData.bakedGI * brdfData.diffuse * aoFactor.indirectAmbientOcclusion;
    half3 giRef = giDiff;
    // ambient light scatters inside skin too, which makes shaded skin warmer and richer (shade on skin is never gray)
    giDiff *= lerp(half3(1, 1, 1), half3(1.08h, 0.98h, 0.90h), skin.subsurface);
    half3 giSpec = max(rawGI - giRef, 0.0h);
    giSpec = (giSpec * 0.26h) / (1.0h + giSpec * 14.0h); // silky ambient sheen capped <= ~0.019 linear (more: wet strip-light streaks)
    lightingData.giColor = giDiff + giSpec;

    // Subtle HDRI micro-oil sheen on T-zone & moist lips (also softly compressed, never white glare spots)
    half3 oilReflDir = reflect(-inputData.viewDirectionWS, inputData.normalWS);
    half oilEnvRough = max(1.0h - lerp(_OilSpecSmoothness, 0.62h, skin.lipMask), 0.34h);
    half3 oilEnv = GlossyEnvironmentReflection(oilReflDir, inputData.positionWS, oilEnvRough,
                                               aoFactor.indirectAmbientOcclusion, inputData.normalizedScreenSpaceUV);
    oilEnv = oilEnv / (1.0h + oilEnv * 1.5h);
    half oilFres = lerp(0.022h, 0.032h, skin.lipMask) + 0.06h * pow(1.0h - saturate(dot(inputData.normalWS, inputData.viewDirectionWS)), 4.0h);
    lightingData.giColor += oilEnv * oilFres * skin.oilLobe * 0.14h;

#ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
#endif
    {
        lightingData.mainLightColor = LightingPhysicallyBased(brdfData, noClearCoat, mainLight,
                                                              inputData.normalWS, inputData.viewDirectionWS, 0.0h, false)
                                    + SkinScatterAndOilLobe(mainLight, inputData.normalWS, geoN, inputData.viewDirectionWS,
                                                            brdfData.diffuse, sss, curvature, skin.oilLobe, skin.lipMask, skin.hairScatter);
    }

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();

    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
        light.color *= BackLightReach(light.direction, geoN, inputData.viewDirectionWS, input.uv);
    #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
    #endif
        {
            lightingData.additionalLightsColor += LightingPhysicallyBased(brdfData, noClearCoat, light,
                                                      inputData.normalWS, inputData.viewDirectionWS, 0.0h, false)
                                                + SkinScatterAndOilLobe(light, inputData.normalWS, geoN, inputData.viewDirectionWS,
                                                                        brdfData.diffuse, sss, curvature, skin.oilLobe, skin.lipMask, skin.hairScatter);
        }
    }
    #endif

    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
        light.color *= BackLightReach(light.direction, geoN, inputData.viewDirectionWS, input.uv);
    #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
    #endif
        {
            lightingData.additionalLightsColor += LightingPhysicallyBased(brdfData, noClearCoat, light,
                                                      inputData.normalWS, inputData.viewDirectionWS, 0.0h, false)
                                                + SkinScatterAndOilLobe(light, inputData.normalWS, geoN, inputData.viewDirectionWS,
                                                                        brdfData.diffuse, sss, curvature, skin.oilLobe, skin.lipMask, skin.hairScatter);
        }
    LIGHT_LOOP_END
#endif

    half4 color = CalculateFinalColor(lightingData, 1.0h);
    if (_SlopSkinLift.x > 0.0) color.rgb = LiftDimSkin(color.rgb, brdfData.diffuse, inputData.positionWS);
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    outColor = half4(min(color.rgb, HALF_MAX), 1.0h);

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
