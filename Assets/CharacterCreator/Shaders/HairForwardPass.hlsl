#ifndef SLOP_HAIR_FORWARD_PASS_INCLUDED
#define SLOP_HAIR_FORWARD_PASS_INCLUDED

// Forward pass of SlopCreator/Hair: Kajiya-Kay hair lighting (two shifted anisotropic lobes along the
// strand), wrapped diffuse, alpha-tested cards / fur shells. Same URP 17.5 light loop as the skin shader.
// Vertex color from make_hair.py: R = shell level (1 = solid), G = root(0)->tip(1), B = per-strand random.
//
// Cost (measured with RenderCostTests on the handheld): hair is many thin layers, so what one pixel costs counts several times.
// - the main light's shadow takes 4 taps here instead of the 16 of the project's soft shadow quality (noisy hair does not show it);
// - blended beard shells (_SHELL_BLEND) are lit per vertex (they are ~2.5 mm apart and smooth): ten layers of per-pixel light were
//   most of a beard's cost. Point and spot lights still reach them per pixel, so they keep their shadows.

#include "Assets/CharacterCreator/Shaders/HairInput.hlsl"
#include "Assets/CharacterCreator/Shaders/HairColorModel.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonLighting.hlsl"

#if defined(_PHOTO_BEARD)
TEXTURE2D(_PhotoBeardMap);
SAMPLER(sampler_PhotoBeardMap);
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    float2 texcoord   : TEXCOORD0;
    float2 zoneA      : TEXCOORD1; // beards: mustache, chin weight
    float2 zoneB      : TEXCOORD2; // beards: jaw weight, card id
#if defined(_PHOTO_BEARD)
    float4 photo      : TEXCOORD3; // where in the photo's map, z = strength, w = length (PhotoBeard)
#endif
    float3 bindPos    : TEXCOORD4; // bind-pose position (HatSide)
    half4 color       : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float3 uv         : TEXCOORD0; // z = beard zone weight (1 = full growth: jawline, chin; lower up the cheek)
    float3 positionWS : TEXCOORD1;
    float3 normalWS   : TEXCOORD2;
    half4 tangentWS   : TEXCOORD3;
    half4 color       : TEXCOORD4;
    half fogFactor    : TEXCOORD5;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD6;
#endif
    half3 vertexSH    : TEXCOORD7;
#if defined(_SHELL_BLEND)
    half3 litDiffuse  : TEXCOORD8;  // per-vertex light of the main and the other directional lights
    half3 litSpec1    : TEXCOORD9;
    half3 litSpec2    : TEXCOORD10;
#endif
#if defined(_PHOTO_BEARD)
    float4 photo      : TEXCOORD11;
#endif
    float hat         : TEXCOORD12; // > 0 = under a hat (HatSide)
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

// ------------------------------------------------------------------------------------------------
// light
// ------------------------------------------------------------------------------------------------

// The main light's shadow: four bilinear taps spread over about four texels (softness = the spread, in half texels).
half HairMainShadow(float4 shadowCoord, float3 positionWS, float softness)
{
#if !defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    return 1.0h;
#elif defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
    return SampleScreenSpaceShadowmap(shadowCoord);
#else
    ShadowSamplingData data = GetMainLightShadowSamplingData();
    half4 params = GetMainLightShadowParams();
    float4 o0 = data.shadowOffset0 * softness, o1 = data.shadowOffset1 * softness;
    half4 tap;
    tap.x = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o0.xy, 0));
    tap.y = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o0.zw, 0));
    tap.z = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o1.xy, 0));
    tap.w = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o1.zw, 0));
    half shadow = LerpWhiteTo(dot(tap, 0.25h), params.x);
    shadow = BEYOND_SHADOW_FAR(shadowCoord) ? 1.0h : shadow;
    return lerp(shadow, 1.0h, GetMainLightShadowFade(positionWS));
#endif
}

Light HairMainLight(float4 shadowCoord, float3 positionWS, float softness)
{
    Light light = GetMainLight();
    light.shadowAttenuation = HairMainShadow(shadowCoord, positionWS, softness);
#if defined(_LIGHT_COOKIES)
    light.color *= SampleMainLightCookie(positionWS);
#endif
    return light;
}

// Kajiya-Kay strand specular: brightest when the half vector is perpendicular to the strand. (pow of the sine squared: half the
// exponent, no square root)
half StrandSpecular(half3 T, half3 H, half exponent)
{
    half TdotH = dot(T, H);
    half dirAtten = smoothstep(-1.0h, 0.0h, TdotH);
    return dirAtten * pow(saturate(1.0h - TdotH * TdotH) + 1e-4h, exponent * 0.5h);
}

struct HairShade
{
    half3 N, V;
    half3 T1, T2;        // strand directions of the two lobes, shifted along the normal (and per pixel by the texture: the highlight
                         // breaks up along strands and braid stitches instead of running as one plastic-looking line down every tube)
    half3 albedo;
    half3 spec1, spec2;  // lobe strengths with all their masks and tints
    half2 exponents;
    half wrap;           // diffuse wrap: light hair scatters, its terminator is soft
    half3 direct;        // fur self-shadowing: inner shells get less of the direct light
};

half3 HairLight(Light light, HairShade s)
{
    half3 L = light.direction;
    half3 H = SafeNormalize(L + s.V);
    half NdotL = dot(s.N, L);
    half diffuse = saturate((NdotL + s.wrap) / (1.0h + s.wrap));
    half specVis = smoothstep(-0.15h, 0.35h, NdotL);
    half3 spec = s.spec1 * StrandSpecular(s.T1, H, s.exponents.x) + s.spec2 * StrandSpecular(s.T2, H, s.exponents.y);
    half3 atten = (light.distanceAttenuation * light.shadowAttenuation) * s.direct;
    return light.color * atten * (s.albedo * diffuse + spec * specVis);
}

// Physical cuticle Fresnel + subtle warm tint on the primary lobe so black braids/sleek hair catch crisp natural glints instead of bright
// silver-white metallic stripes. Fine hair and fur shells (_SpecBreakup) keep no glancing boost: their silhouettes would otherwise turn
// into a glossy plastic rim.
half CuticleFresnel(half3 N, half3 V)
{
    half k = 1.0h - saturate(dot(N, V));
    return lerp(0.28h + 0.72h * k * k * k, 0.32h, _SpecBreakup);
}

#if defined(_SHELL_BLEND)
// The main light for the per-vertex shell lighting. A vertex shader has no implicit derivatives, so URP's SampleScreenSpaceShadowmap
// (SAMPLE_TEXTURE2D) does not compile there: with screen-space shadows on, read the resolved map at mip 0 instead.
Light HairMainLightVertex(float4 shadowCoord, float3 positionWS, float softness)
{
#if defined(MAIN_LIGHT_CALCULATE_SHADOWS) && defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
    Light light = GetMainLight();
    float2 uv = shadowCoord.xy / max(0.00001, shadowCoord.w);
    uv = UnityStereoTransformScreenSpaceTex(uv);
    light.shadowAttenuation = half(SAMPLE_TEXTURE2D_X_LOD(_ScreenSpaceShadowmapTexture, sampler_PointClamp, uv, 0).x);
    #if defined(_LIGHT_COOKIES)
    light.color *= SampleMainLightCookie(positionWS);
    #endif
    return light;
#else
    return HairMainLight(shadowCoord, positionWS, softness);
#endif
}

void AddVertexLight(Light light, half3 N, half3 T1, half3 T2, half3 V, half wrap, half fresnel, inout half3 diffuse, inout half3 spec1, inout half3 spec2)
{
    half3 H = SafeNormalize(light.direction + V);
    half NdotL = dot(N, light.direction);
    half3 color = light.color * (light.distanceAttenuation * light.shadowAttenuation);
    half specVis = smoothstep(-0.15h, 0.35h, NdotL);
    diffuse += color * saturate((NdotL + wrap) / (1.0h + wrap));
    spec1 += color * (specVis * fresnel * StrandSpecular(T1, H, _SpecExp1));
    spec2 += color * (specVis * StrandSpecular(T2, H, _SpecExp2));
}
#endif

// ------------------------------------------------------------------------------------------------
// vertex
// ------------------------------------------------------------------------------------------------

Varyings HairPassVertex(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
    float3 accOffsetWS = HairAccessoryOffsetWS(input.bindPos);
    vp.positionWS += accOffsetWS;
    vp.positionWS += HairSwayWS(vp.positionWS, input.color.g, input.color.b);
    vp.positionCS = TransformWorldToHClip(vp.positionWS);
    float4 ndc = vp.positionCS * 0.5f;
    vp.positionNDC = float4(ndc.x, ndc.y * _ProjectionParams.x, vp.positionCS.z, vp.positionCS.w);
    vp.positionNDC.xy += ndc.w;
    VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    output.uv = float3(TRANSFORM_TEX(input.texcoord, _BaseMap), saturate(input.zoneA.x + input.zoneA.y + input.zoneB.x));
    output.positionWS = vp.positionWS;
    output.normalWS = vn.normalWS;
    output.tangentWS = half4(vn.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
    output.color = input.color;
    output.fogFactor = ComputeFogFactor(vp.positionCS.z);
    output.vertexSH = SampleSH(vn.normalWS);
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    output.shadowCoord = GetShadowCoord(vp);
#endif
    output.positionCS = DropFarShells(vp.positionCS, vp.positionWS, input.color.g);
    output.hat = HatSide(input.bindPos);
#if defined(_PHOTO_BEARD)
    output.photo = input.photo;
#endif

#if defined(_SHELL_BLEND)
    half3 N = vn.normalWS;
    half3 strand = output.tangentWS.w * cross(N, vn.tangentWS.xyz);
    half3 V = GetWorldSpaceNormalizeViewDir(vp.positionWS);
    half3 T1 = SafeNormalize(strand + _SpecShift1 * N);
    half3 T2 = SafeNormalize(strand + _SpecShift2 * N);
    // a beard is a thin layer on the jaw: the jaw's own form (lit cheek, shaded underside) must stay, so light beards wrap far less
    // than a head of light hair does
    half wrap = _Wrap + 0.08h * HairLightness(_HairColor.rgb);
    half fresnel = CuticleFresnel(N, V);
    half3 d = 0, s1 = 0, s2 = 0;
    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 coord = output.shadowCoord;
    #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    float4 coord = TransformWorldToShadowCoord(vp.positionWS);
    #else
    float4 coord = float4(0, 0, 0, 0);
    #endif
    AddVertexLight(HairMainLightVertex(coord, vp.positionWS, 3.0), N, T1, T2, V, wrap, fresnel, d, s1, s2);
    #if defined(_ADDITIONAL_LIGHTS) && USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK   // like the fragment loop: a subtractive-baked light is in the lightmap already
        AddVertexLight(GetAdditionalLight(lightIndex, vp.positionWS, half4(1, 1, 1, 1)), N, T1, T2, V, wrap, fresnel, d, s1, s2);
    }
    #endif
    output.litDiffuse = d;
    output.litSpec1 = s1;
    output.litSpec2 = s2;
#endif
    return output;
}

// ------------------------------------------------------------------------------------------------
// fragment
// ------------------------------------------------------------------------------------------------

void HairPassFragment(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    , bool isFrontFace : SV_IsFrontFace
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    clip(-input.hat);

    half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy);
    half level = 1.0h - input.color.r; // 0 = solid / base shell, grows outward
    half outAlpha = 1.0h;
#if defined(_HAIR_BLEND)
    // thin cards lying on the skin (brows, lashes, laid edges) blend for real: a hair thinner than a pixel stays a soft
    // line on any device instead of an aliased or dithered one. Vertex R fades the card out (feathered heads and tails).
    outAlpha = saturate(tex.a * _BlendGain) * saturate(1.0h - level * _ShellStep * 2.2h)
             * (1.0h - _TipFade * smoothstep(0.30h, 1.0h, input.color.g));
    clip(outAlpha - 0.004h);
#elif defined(_SHELL_BLEND)
    // beard shells, drawn inside out and really blended (no stipple). make_hair.py stores vertex R = the shell's own level
    // times a border value (0 at the beard's edge, 1 inside): the two are taken apart again, the shell sets the cutoff and
    // the border thins the hairs out and fades them, so a beard feathers into the skin instead of tearing off.
#if defined(_PHOTO_BEARD)
    // a beard from a photo: the map says per pixel how closely hair covers the skin. Long hair stays whole almost to its tips
    half4 hairMap = SAMPLE_TEXTURE2D(_PhotoBeardMap, sampler_PhotoBeardMap, input.photo.xy);
    half hairLength = hairMap.b * (half)input.photo.w; // 1 = 32 mm
    half along = lerp(input.color.g, input.color.g * input.color.g, smoothstep(0.12h, 0.30h, hairLength));
    half shellTop = max(_ShellBase - _ShellSpan * along, 0.05h);
    half border = smoothstep(0.12h, 1.0h, hairMap.g * (half)input.photo.z) * smoothstep(0.026h, 0.06h, hairLength);
    half thin = 1.0h - smoothstep(0.06h, 0.16h, hairLength); // short hair: the paint under it shows between the strands
    level = 1.0h - shellTop;
#else
    half shellTop = max(_ShellBase - _ShellSpan * input.color.g, 0.05h);
    half border = saturate(input.color.r / shellTop);
    // beards.py (2026-12-07): vertex A below 1 marks a lined-up edge. The border is then a linear ramp across the barber's line (exact
    // over the mesh's ~2.5 mm triangles) and is sharpened here per pixel to a ~1 mm edge. A = 1 (every other beard): unchanged
    border = saturate((border - 0.5h) * lerp(8.0h, 1.0h, input.color.a) + 0.5h);
    // growth is fullest along the jawline and the chin and thins out up the cheek and over the lip: fewer hairs there
    half thin = 1.0h - smoothstep(0.30h, 0.90h, (half)input.uv.z);
#endif
    half cutIn = _Cutoff + (1.0h - shellTop) * _ShellStep + (1.0h - border) * 0.30h + thin * 0.13h;
    half rampIn = max(fwidth(tex.a) * _EdgeSoftness, 0.16h);
    outAlpha = saturate((tex.a - cutIn) / rampIn + 0.5h) * smoothstep(0.0h, 1.0h, border) * lerp(0.5h, 1.0h, border);
    clip(outAlpha - 0.015h);
#elif defined(_ALPHATEST_ON)
    // anti-aliased alpha test over an _EdgeSoftness-pixel ramp around the cutoff. With MSAA, alpha-to-coverage turns
    // the ramp into soft coverage (CharacterPipeline.EnsureRenderSettings turns 4x MSAA on for the PC quality level).
    // Without MSAA AlphaToMask does nothing, so the same ramp is spread by a stable per-pixel dither: card and fur-shell
    // edges feather into the skin instead of ending in a hard cut-out rim.
    half cut = _Cutoff + level * _ShellStep;
    half ramp = max(fwidth(tex.a), 1e-4h) * max(_EdgeSoftness, 0.5h);
    outAlpha = saturate((tex.a - cut) / ramp + 0.5h);
    outAlpha *= saturate((1.05h - cut) * 7.0h); // faded out completely: the soft ramp must not let stray pixels through
    if (IsAlphaToMaskAvailable())
    {
        clip(outAlpha - 0.01h);
    }
    else
    {
        half dither = (half)InterleavedGradientNoise(input.positionCS.xy, 0);
        clip(outAlpha - clamp(dither, 0.02h, 0.98h));
        outAlpha = 1.0h;
    }
#endif

    half t = input.color.g;
    half rnd = input.color.b;
    // Dyed tips (hair.tipColor + hair.tipLength): smoothly bleeds from _HairColor into _TipColor past (1 - _TipLength)
    // along the strand (vertex G), with subtle per-strand random stagger. Disabled on caps, brows, lashes and beards.
    half tipMix = 0.0h;
#if !defined(_HAIR_BLEND) && !defined(_SHELL_BLEND)
    if (_AllowTipDye > 0.5h && _TipLength > 0.001h)
    {
        half tipStart = 1.0h - saturate(_TipLength);
        half tipEdge = lerp(0.08h, 0.20h, saturate(_TipLength));
        half tipShift = (rnd - 0.5h) * 0.14h;
        tipMix = smoothstep(tipStart - tipEdge + tipShift, tipStart + tipEdge + tipShift, t);
    }
#endif
    half3 hairBase = lerp(_HairColor.rgb, _TipColor.rgb, tipMix);
    half light = HairLightness(hairBase);         // 0 = black hair (everything below is the tuned black look) .. 1 = light hair
    half3 scatter = HairScatter(hairBase);        // per channel: how much light the fibers pass on
    // dark hair: the texture's own contrast. Light hair: the texture averages 1, so every hair material (caps, cards, shells, tubes)
    // lands on the chosen color itself, and only part of its contrast stays (the gaps are lit through)
    half3 strandTex = tex.rgb * _ColorBoost;
    half3 evenTex = 1.0h + (tex.rgb / _TexMean - 1.0h) * _LightContrast;
    strandTex = lerp(strandTex, evenTex, light * _LightMatch);
    half rootTip = lerp(1.0h - _RootDarken * (1.0h - 0.6h * light), 1.0h + _TipLighten * (1.0h - 0.5h * light), t);
    half3 albedo = hairBase * strandTex * rootTip
                 * (1.0h - _StrandVariation * 0.5h + _StrandVariation * rnd);
    // fur shells: inner shells sit in the shade of the outer ones. Their color darkens a little, ambient light a
    // lot and direct light partly (fur self-shadowing): depth without the flat dark "felt" of a uniformly darkened base.
    // Light hair lets most of that light through.
    // (beards keep more of it: light passed between fibers still leaves a dense beard dark inside, and that depth is what reads as hair)
    half3 shellDepth = saturate(1.0h - level * 1.3h) * _ShellAO * (1.0h - 0.65h * scatter * (1.0h - 0.5h * _ShellBlend)); // 1 at the base shell .. 0 outer
    albedo *= 1.0h - 0.30h * shellDepth;
    half3 shellAmbient = 1.0h - 0.60h * shellDepth;
    half3 shellDirect = 1.0h - 0.35h * shellDepth;

    if (SLOP_TOON_ON)
    {
        // anime style: one flat hair color in two tones (black hair lifted to a deep charcoal so the shape still reads), the volume
        // shaded like one smooth mass round the skull, and a crisp highlight band along the strands (none on brows and lashes)
        half3 toonAlb = max(hairBase * 1.15h, half3(0.008h, 0.0075h, 0.0095h)) * (0.92h + 0.16h * rnd) * (1.0h - 0.25h * shellDepth);
        half3 tN = normalize(input.normalWS) * (isFrontFace ? 1.0h : -1.0h);
        tN = ToonNormal(tN, input.positionWS, 0.45h);
        half3 tV = GetWorldSpaceNormalizeViewDir(input.positionWS);
        #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        float4 tCoord = input.shadowCoord;
        #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
        float4 tCoord = TransformWorldToShadowCoord(input.positionWS);
        #else
        float4 tCoord = float4(0, 0, 0, 0);
        #endif
        float2 tScreen = GetNormalizedScreenSpaceUV(input.positionCS);
        half3 tColor = ToonLighting(toonAlb, tN, tV, input.positionWS, tCoord, tScreen, 0.8h);
        #if !defined(_HAIR_BLEND)
        Light tKey = GetMainLight(tCoord, input.positionWS, half4(1, 1, 1, 1));
        half3 tStrand = SafeNormalize(input.tangentWS.w * cross(tN, normalize(input.tangentWS.xyz)));   // tN can lie along the tangent
        half3 tH = SafeNormalize(normalize(tKey.direction + tV * 0.55h) + tV);
        half band = smoothstep(0.80h, 0.88h, StrandSpecular(SafeNormalize(tStrand + 0.12h * tN), tH, 140.0h))
                  * smoothstep(0.0h, 0.2h, dot(tN, tKey.direction)) * tKey.shadowAttenuation;
        half3 shine = max(toonAlb * 2.6h, half3(0.06h, 0.064h, 0.075h)); // dark hair: a cool gray band, light hair: its own color
        tColor += shine * tKey.color * band * 0.9h;
        #endif
        outColor = half4(MixFog(tColor, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor)), outAlpha);
    #ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = EncodeMeshRenderingLayer();
    #endif
        return;
    }

    AmbientOcclusionFactor aoFactor = (AmbientOcclusionFactor)0;
    aoFactor.directAmbientOcclusion = 1.0h;
    aoFactor.indirectAmbientOcclusion = 1.0h;
    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
#if defined(_SCREEN_SPACE_OCCLUSION)
    aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
#endif
    // fill and rim lights usually cast no shadows: strands inside the hair would catch the rim as a thin bright outline on
    // every braid, so the screen-space occlusion of the gaps shades those lights too
    half gapShade = lerp(1.0h, aoFactor.indirectAmbientOcclusion, 0.6h);

    // Keep dark hair deep charcoal/warm-espresso in the secondary lobe instead of a +0.05 gray metallic floor. Light hair: that lobe is
    // light that went through the fibers, so it has the hair's own color (5x its albedo is plain white: silver glitter on gray hair)
    half3 spec2Dark = saturate(albedo * 5.0h + half3(0.012h, 0.009h, 0.007h));
    half3 spec2Light = sqrt(hairBase) * (0.45h + 0.4h * strandTex);
    half3 spec2Color = lerp(spec2Dark, spec2Light, light);
    half spec2Mask = 0.55h + 0.45h * tex.r;
    half spec1Mask = lerp(0.20h, 1.15h, tex.r * tex.r); // grooves between strands catch less of the primary highlight
    spec1Mask = lerp(spec1Mask, 0.55h, 0.5h * light);
    // fine hair and fur: the highlight lives on scattered single strands (bright texels of random strands), never
    // a continuous band across the whole brow / beard / short-hair surface
    half glint = saturate(tex.r * tex.r * 1.8h) * (0.35h + 1.3h * rnd);
    glint = lerp(glint, 0.6h, 0.75h * light); // bright fibers hide single glints among themselves: no salt on gray hair
    spec1Mask *= lerp(1.0h, glint, _SpecBreakup);
    spec2Mask *= lerp(1.0h, 0.5h + 0.5h * glint, _SpecBreakup);
    // far away a braid, loc or card is only a pixel or two wide: its narrow highlight would switch on and off from pixel to
    // pixel (glitter). The lobes widen with the pixel's footprint across the strand and the per-strand break-up averages out.
    half farK = (half)smoothstep(0.07, 0.36, max(fwidth(input.uv.x), fwidth(input.uv.y) * 0.5));
    half widen = lerp(1.0h, 0.08h, farK);
    half2 lobe = half2(widen, sqrt(widen));
    spec1Mask = lerp(spec1Mask, min(spec1Mask, 0.36h), farK);

    half3 spec1 = (_SpecStrength1 * lobe.y * spec1Mask) * half3(1.0h, 0.96h, 0.92h);
    half3 spec2 = (_SpecStrength2 * lobe.y * spec2Mask) * spec2Color;

    InputData inputData = (InputData)0; // what the cluster light loop needs
    inputData.positionWS = input.positionWS;
    inputData.normalizedScreenSpaceUV = screenUV;
    half3 color;

#if defined(_SHELL_BLEND)
    color = shellDirect * lerp(1.0h, gapShade, 0.4h) * (albedo * input.litDiffuse + spec1 * input.litSpec1 + spec2 * input.litSpec2);
    #if defined(_ADDITIONAL_LIGHTS)
    {
        uint pixelLightCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(pixelLightCount)
            Light lamp = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
            lamp.color *= gapShade;
            HairShade s = (HairShade)0;
            s.N = normalize(input.normalWS);
            s.V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            half3 strand = input.tangentWS.w * cross(s.N, normalize(input.tangentWS.xyz));
            s.T1 = SafeNormalize(strand + _SpecShift1 * s.N);
            s.T2 = SafeNormalize(strand + _SpecShift2 * s.N);
            s.albedo = albedo;
            s.spec1 = spec1 * CuticleFresnel(s.N, s.V);
            s.spec2 = spec2;
            s.exponents = half2(_SpecExp1, _SpecExp2);
            s.wrap = _Wrap + 0.22h * light;
            s.direct = shellDirect;
            color += HairLight(lamp, s);
        LIGHT_LOOP_END
    }
    #endif
#else
    // normal + strand direction (along the UV v axis = mesh bitangent). Light hair blurs the relief the same way skin does.
    half bump = _BumpScale * (1.0h - light * (0.25h + 0.35h * _ShellAO));
    half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv.xy), bump);
    half3 Nv = normalize(input.normalWS) * (isFrontFace ? 1.0h : -1.0h);
    half3 Tv = normalize(input.tangentWS.xyz);
    half3 Bv = input.tangentWS.w * cross(Nv, Tv) * (isFrontFace ? 1.0h : -1.0h);
    half3x3 tbn = half3x3(Tv, Bv, Nv);
    half3 strand = normalize(Bv);
    #if !defined(_ALPHATEST_ON)
    // opaque strand cores keep the fiber direction in texture alpha: braids lean +/- per plait column,
    // twists follow their helix, locs are matted in random directions (0.5 = along the strand)
    half tilt = (tex.a * 2.0h - 1.0h) * _FlowTilt;
    strand = normalize(strand * cos(tilt) + Tv * sin(tilt));
    #endif
    half shiftN = ((tex.r - 0.5h) * _ShiftNoise + (rnd - 0.5h) * 0.12h) * (1.0h - farK);

    HairShade s = (HairShade)0;
    s.N = normalize(mul(nTS, tbn));
    s.V = GetWorldSpaceNormalizeViewDir(input.positionWS);
    s.T1 = SafeNormalize(strand + (_SpecShift1 + shiftN) * s.N);
    s.T2 = SafeNormalize(strand + (_SpecShift2 + shiftN) * s.N);
    s.albedo = albedo;
    s.spec1 = spec1 * CuticleFresnel(s.N, s.V);
    s.spec2 = spec2;
    s.exponents = half2(_SpecExp1, _SpecExp2) * lobe.x;
    s.wrap = _Wrap + 0.22h * light;
    s.direct = shellDirect;

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 coord = input.shadowCoord;
    #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    float4 coord = TransformWorldToShadowCoord(input.positionWS);
    #else
    float4 coord = float4(0, 0, 0, 0);
    #endif
    color = HairLight(HairMainLight(coord, input.positionWS, 1.8), s);

    #if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
        #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light lamp = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
        lamp.color *= gapShade;
        color += HairLight(lamp, s);
    }
        #endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light lamp = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
        lamp.color *= gapShade;
        color += HairLight(lamp, s);
    LIGHT_LOOP_END
    #endif
#endif

    color += input.vertexSH * albedo * shellAmbient * aoFactor.indirectAmbientOcclusion;
    // the cuticle reflects ~4% of everything around it: scattered over the strands this faint sheen is what gives black
    // hair its form in the shade (without it a dark beard or afro is a flat black cut-out). Kept dim and per strand, less
    // deep inside the fur, so it never turns into a gray or plastic coat.
    half sheen = _AmbientSheen * (0.25h + 1.5h * tex.r * tex.r) * (0.6h + 0.8h * rnd);
    half3 hairTint = hairBase / max(max(hairBase.r, max(hairBase.g, hairBase.b)), 1e-4h); // warm black, not gray-blue
    color += input.vertexSH * lerp(half3(1, 1, 1), hairTint, 0.65h)
           * (sheen * aoFactor.indirectAmbientOcclusion * shellAmbient * (1.0h - 0.35h * shellDepth));
    color = MixFog(color, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
    outColor = half4(color, outAlpha);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
