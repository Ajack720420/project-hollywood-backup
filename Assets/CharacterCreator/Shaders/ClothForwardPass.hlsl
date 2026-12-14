#ifndef SLOP_CLOTH_FORWARD_PASS_INCLUDED
#define SLOP_CLOTH_FORWARD_PASS_INCLUDED

// Forward pass of SlopCreator/Cloth (URP 17.5 / Unity 6.5).
// Combines physical-meter fabric PBR micro-maps (Detail, Normal, Roughness) with multi-scale macro wash
// breakup, baked garment construction vertex colors (Fold AO, Seam/Topstitch Relief, Crest Wear, Rib Knit),
// Charlie microfiber grazing sheen, soft multi-scatter fabric wrap diffuse, and anisotropic silk/nylon highlights.

#include "Assets/CharacterCreator/Shaders/ClothInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonLighting.hlsl"
// everything below runs in 32-bit floats: on mobile targets `half` is 16-bit and the specular / sheen math overflowed into white sparkles
#include "Assets/CharacterCreator/Shaders/FullPrecision.hlsl"


struct Attributes
{
    float4 positionOS       : POSITION;
    float3 normalOS         : NORMAL;
    float4 tangentOS        : TANGENT;
    float2 texcoord         : TEXCOORD0;
    float2 staticLightmapUV : TEXCOORD1;
    float2 stitch           : TEXCOORD2;
    half4  color            : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float2 uv         : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS   : TEXCOORD2;
    half4  tangentWS  : TEXCOORD3; // xyz tangent, w sign
    half4  color      : TEXCOORD4; // R=FoldAO, G=Seam/Stitch, B=CrestWear, A=RibMask
    half   fogFactor  : TEXCOORD5;
    float2 printUV    : TEXCOORD7;
    float2 stitch     : TEXCOORD9;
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

Varyings ClothPassVertex(Attributes input, uint vertexID : SV_VertexID)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    input.positionOS.xyz = ClothKeepOut(input.positionOS.xyz, vertexID);   // skin stays behind the cloth (ClothKeepOut.hlsl)

    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

    output.uv = input.texcoord;
    output.printUV = input.staticLightmapUV; // UV2 in the garment's bind pose
    output.stitch = input.stitch;
    output.positionWS = vertexInput.positionWS;
    output.normalWS = normalInput.normalWS;
    real sign = input.tangentOS.w * GetOddNegativeScale();
    output.tangentWS = half4(normalInput.tangentWS.xyz, sign);
    output.color = input.color;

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
    output.positionCS = vertexInput.positionCS;
    return output;
}

// ------------------------------------------------------------------------------------------------
// Fabric Surface Evaluation
// ------------------------------------------------------------------------------------------------

struct ClothSurface
{
    half3 albedo;
    half  roughness;
    half  smoothness;
    half  metallic;
    half3 normalTS;
    half  ao;
    half  specOcc;
    half  sheenWeight;
    half3 sheenColor;
};

half3 PrintedFabric(half3 dye, float2 uv)
{
    if (_PrintMode < 0.5h) return dye;
    float2 stamp = float2(uv.x, (uv.y - 0.5) * _PrintAspect + 0.5);
    float2 dx = ddx(stamp), dy = ddy(stamp);
    if (_PrintMode > 2.5h)
    {
        // Seamless edge-to-edge all-over textile print (e.g. cloud camo with hidden emblems).
        // Texture is imported with TextureWrapMode.Repeat so hardware tiling stays seam-free across mips.
        half4 cam = SAMPLE_TEXTURE2D_GRAD(_BrandMap, sampler_BrandMap, stamp, dx, dy);
        return lerp(dye, cam.rgb, cam.a * 0.96h);
    }
    half opacity = 1.0h;
    if (_PrintMode > 1.5h)
    {
        // Half-drop textile repeat. Leave breathing room around each woven mark.
        stamp.x += 0.5 * fmod(abs(floor(stamp.y)), 2.0);
        stamp = (frac(stamp) - 0.5) * 1.30 + 0.5;
        dx *= 1.30;
        dy *= 1.30;
        // Dark thread on a pale ground needs more coverage to read at street distance.
        opacity = lerp(0.24h, 0.70h, smoothstep(0.08h, 0.40h, dot(dye, half3(0.22h, 0.70h, 0.08h))));
    }
    half4 ink = SAMPLE_TEXTURE2D_GRAD(_BrandMap, sampler_BrandMap, saturate(stamp), dx, dy);
    half inside = all(stamp >= 0.0) && all(stamp <= 1.0);
    return lerp(dye, ink.rgb, ink.a * opacity * inside);
}

ClothSurface EvaluateCloth(float2 uv, float2 printUV, float2 stitch, half4 rawVCol)
{
    ClothSurface s;

    // Safeguard: external meshes without vertex colors default to (1,1,1,1); detect and treat as neutral (1, 0.5, 0, 0).
    half hasVCol = 1.0h - step(0.996h, min(min(rawVCol.r, rawVCol.g), min(rawVCol.b, rawVCol.a)));
    half4 vcol = lerp(half4(1.0h, 0.5h, 0.0h, 0.0h), rawVCol, hasVCol);

    float tile = max(_TileScale, 0.5);
    float2 weaveUV = uv * tile;

    // Distance-aware anti-aliasing factor: keep micro-weave razor-sharp up to ~3 m, soften gently only at long distance
    float2 texelsPerPx = fwidth(weaveUV) * 1024.0;
    half farFade = (half)saturate((log2(max(max(texelsPerPx.x, texelsPerPx.y), 1.0)) - 2.0) * 0.20);

    // 1) Fine physical-scale PBR fabric maps (Detail centered at 0.5, Normal tangent space, Roughness direct 0..1)
    half detailRaw = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, weaveUV).r;
    half detailMul = pow(max(detailRaw * 2.0h, 0.04h), _DetailStrength * lerp(1.0h, 0.78h, farFade));
    half roughRaw = SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap, weaveUV).r;
    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, weaveUV),
                                       _BumpScale * (1.0h - 0.45h * farFade));

    // Base colorway & luminance classification first so pale cotton/rib-knit can multi-scatter cleanly
    half3 baseLin = max(_BaseColor.rgb, half3(0.004h, 0.004h, 0.004h));
    half metalK = smoothstep(0.25h, 0.65h, _Metallic);
    half hardK = max(metalK, smoothstep(0.16h, 0.06h, _BaseRoughness)); // 0 on ALL fabrics/leather/horn/satin; 1 on gold/diamonds/lenses/dial
    half baseLum = dot(baseLin, half3(0.299h, 0.587h, 0.114h));
    half paleK = smoothstep(0.22h, 0.65h, baseLum) * (1.0h - hardK);

    // 2) Anisotropic directional yarn slub & garment-wash grain (damped on pale fabrics so white cotton has no blotches)
    float2 slubUV1 = float2(uv.x * (tile * 0.42), uv.y * (tile * 0.11)) + float2(0.37, 0.61);
    float2 slubUV2 = float2(uv.x * (tile * 0.12), uv.y * (tile * 0.36)) + float2(0.71, 0.19);
    half slubDet = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, slubUV1, 1.8).r * 0.65h
                 + SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, slubUV2, 2.2).r * 0.35h;
    half paleSlubDamp = lerp(1.0h, 0.30h, paleK);
    half macroVar = (slubDet - 0.5h) * 2.0h * _MacroVariation * paleSlubDamp;
    half3 macroNormal = UnpackNormalScale(SAMPLE_TEXTURE2D_BIAS(_BumpMap, sampler_BumpMap, slubUV1, 2.2),
                                          _MacroVariation * 0.20h * paleSlubDamp);

    // 3) Fine 2x2 vertical knit rib corrugation on cuffs, collars, waistbands, ribbed tanks & socks (vcol.a)
    half ribMask = vcol.a * _RibStrength;
    half ribShade = 1.0h;
    float ribPhase = uv.x * 460.0; // fine ~1.3 mm athletic 2x2 knit rib pitch (never chunky zebra stripes!)
    float ribFw = fwidth(ribPhase); // outside the branch: a quad half on the rib had no derivative inside it
    if (ribMask > 0.01h)
    {
        half ribAA = (half)saturate(1.0 - ribFw * 0.34);
        half ribWave = (half)sin(ribPhase);
        half ribSlope = (half)cos(ribPhase);
        normalTS.x += ribSlope * 0.18h * ribMask * ribAA;
        ribShade = lerp(1.0h, 0.955h + 0.055h * (0.5h + 0.5h * ribWave), ribMask * ribAA);
    }
    normalTS = normalize(half3(normalTS.xy + macroNormal.xy, normalTS.z * macroNormal.z));

    // 4) Garment construction from baked vertex color "Col" (R=True Self-Occlusion Fold AO, G=Seam/Stitch, B=Crest Wear, A=Rib)
    half foldAO = lerp(1.0h, vcol.r, _FoldAOStrength);
    half seamGroove = saturate((0.43h - vcol.g) * 2.4h) * _SeamStrength;
    half stitchRidge = saturate((vcol.g - 0.53h) * 2.2h) * _SeamStrength;
    float stitchWidth = max(0.025, fwidth(stitch.x));
    half thread = smoothstep(.77, .97, stitch.y)
                * (1.0 - smoothstep(.31 - stitchWidth, .31 + stitchWidth, abs(frac(stitch.x) - .5)))
                * (1.0 - smoothstep(.24, .61, stitchWidth));
    half crestWear = vcol.b * _WearStrength * (1.0h - 0.72h * paleK);

    // Combine base linear colorway with weave micro-detail, directional wash slub, rib shade & fold/seam construction
    // anime style (_Toon): the weave, wash and slub breakup go flat (prints, seams and stitches stay)
    half3 albedo = PrintedFabric(baseLin, printUV) * lerp(detailMul * (1.0h + macroVar) * ribShade, 1.0h,
                                                          max(hardK * 0.85h, saturate(_Toon) * 0.9h));

    // Two-tone yarn (denim): the dyed warp rides over a pale ecru weft that shows in the twill's low points. With one
    // dyed yarn (dye x grey weave) every bottom read as the same fleece; this is what makes jeans read as denim.
    half weftK = _WeftWhite * saturate((0.56h - detailRaw) * 3.5h) * (1.0h - hardK) * (1.0h - saturate(_Toon))
             * lerp(0.30h, 1.0h, saturate(baseLum * 9.0h)); // black denim: a dark weft, not salt and pepper
    half3 weftYarn = lerp(half3(0.50h, 0.48h, 0.43h), albedo * 2.2h + 0.06h, lerp(0.70h, 0.25h, saturate(baseLum * 9.0h))) * (0.70h + 0.30h * detailMul);
    albedo = lerp(albedo, weftYarn, weftK);

    // Luxury tinted eyewear lenses (smooth dark optical glass with UV.y 0..1 bottom->top): subtle authentic gradient tint
    half lensK = hardK * (1.0h - metalK) * saturate((0.35h - dot(baseLin, half3(0.3h, 0.6h, 0.1h))) / 0.20h);
    albedo *= lerp(1.0h, lerp(1.42h, 0.68h, saturate((half)uv.y)), lensK);

    // Deep fold & under-flap cavities lose light AND gain inter-reflection; white/pale cloth multi-scatters strongly so shallow folds stay luminous!
    half effFoldAO = lerp(foldAO, lerp(0.58h, 1.0h, foldAO), paleK * 0.70h);
    half foldPow = 1.0h + lerp(0.22h, 0.03h, max(hardK, paleK)) * (1.0h - effFoldAO);
    albedo = pow(max(albedo, 1e-4h), foldPow) * lerp(1.0h, effFoldAO, lerp(0.58h, 0.16h, max(hardK, paleK * 0.80h)));

    // Seam grooves darken cleanly; raised double-needle topstitch welts catch a crisp lighter thread edge
    albedo *= 1.0h - lerp(0.30h, 0.10h, paleK) * seamGroove;
    albedo += (albedo * 0.20h + 0.016h * (1.0h - 0.65h * paleK)) * stitchRidge;
    albedo += (albedo * 0.28h + 0.018h * (1.0h - 0.65h * paleK)) * thread;

    // Vintage crest edge wear / wash fade on high-friction fold crests, whiskers, pocket flaps, knees & stacks
    // Keep Jet Black / Charcoal rich slate-charcoal (readable folds without turning silvery!)
    half lum = dot(albedo, half3(0.299h, 0.587h, 0.114h));
    half3 washed = lerp(albedo, half3(lum, lum, lum), 0.28h) * 1.48h + (0.007h + lum * 0.14h);
    albedo = lerp(albedo, washed, saturate(crestWear * 0.72h * (1.0h - saturate(_Toon))));

    // Roughness: weave roughness map scaled cleanly on cloth; crisp low roughness directly from _BaseRoughness on metals/gems/lenses
    half roughness = saturate(roughRaw * _RoughnessScale + 0.04h * farFade + 0.07h * seamGroove - 0.05h * stitchRidge - 0.05h * crestWear + macroVar * 0.22h);
    roughness = lerp(max(roughness, 0.06h), max(_BaseRoughness, 0.02h), max(_Metallic, hardK));

    // Sheen tint: microfiber fuzz on dark streetwear reflects subtle cool-neutral fiber sheen so black folds stay crisp!
    half darkFabric = saturate(1.0h - lum * 8.0h);
    half3 normTint = albedo / max(max(albedo.r, max(albedo.g, albedo.b)), 0.05h);
    half3 sheenCol = lerp(half3(0.95h, 0.94h, 0.92h), lerp(half3(1.0h, 1.0h, 1.0h), normTint, 0.60h), _SheenTint);
    half darkSheenBoost = 1.0h + 0.42h * darkFabric;

    s.albedo = saturate(albedo);
    s.roughness = roughness;
    s.smoothness = saturate(1.0h - roughness);
    s.metallic = _Metallic;
    s.normalTS = normalTS;
    s.ao = lerp(effFoldAO * (1.0h - lerp(0.28h, 0.09h, paleK) * seamGroove), lerp(0.75h, 1.0h, foldAO), hardK);
    half clothSpecOcc = saturate(effFoldAO * effFoldAO * (1.0h - lerp(0.60h, 0.25h, paleK) * seamGroove) * (0.75h + 0.25h * detailRaw * 2.0h));
    s.specOcc = lerp(clothSpecOcc, lerp(0.78h, 1.0h, foldAO), hardK);
    s.sheenWeight = _Sheen * darkSheenBoost * saturate(0.35h + 0.65h * effFoldAO) * (1.0h - 0.45h * seamGroove);
    s.sheenColor = sheenCol;
    return s;
}

// ------------------------------------------------------------------------------------------------
// Physically-Based Cloth Direct Lighting (Charlie Sheen + Soft Fabric Wrap + Anisotropic Silk/Nylon)
// ------------------------------------------------------------------------------------------------

half ClothCharlieD(half roughness, half NoH)
{
    half invR = rcp(max(roughness, 0.08h));
    half cos2h = NoH * NoH;
    half sin2h = max(1.0h - cos2h, 0.0078125h);
    return (2.0h + invR) * pow(sin2h, invR * 0.5h) / (2.0h * PI);
}

half ClothNeubeltV(half NoV, half NoL)
{
    return rcp(4.0h * (NoL + NoV - NoL * NoV) + 1e-4h);
}

half3 DirectClothLighting(Light light, ClothSurface cloth, BRDFData brdfData,
                          half3 N, half3 T, half3 B, half3 V)
{
    half3 L = light.direction;
    half atten = light.distanceAttenuation * light.shadowAttenuation;
    half3 radiance = light.color * atten;

    half NoL_raw = dot(N, L);
    half NoL = saturate(NoL_raw);
    half NoV = max(dot(N, V), 1e-4h);
    half3 H = SafeNormalize(L + V);
    half NoH = saturate(dot(N, H));
    half LoH = saturate(dot(L, H));

    // 1) Multi-scatter wrapped cloth diffuse (softens harsh terminator shadows on fleece, sherpa, jersey, wool)
    half wrap = _ClothWrap;
    half wrapNoL = saturate((NoL_raw + wrap) / (1.0h + wrap));
    // Blend energy-conserving wrapped diffuse gently over Lambert
    half diffTerm = lerp(NoL, wrapNoL, saturate(wrap * 1.8h));
    half3 diffuse = brdfData.diffuse * diffTerm;

    // 2) Dielectric / Anisotropic / Metallic GGX Specular
    // Cloth keeps its soft 0.025 roughness^2 floor & 2.5 highlight cap; polished metals, diamonds & lenses get razor-sharp glints!
    half hardSpecK = max(smoothstep(0.25h, 0.65h, cloth.metallic), smoothstep(0.16h, 0.06h, cloth.roughness));
    half r2 = max(cloth.roughness * cloth.roughness, lerp(0.025h, 0.0010h, hardSpecK));
    half specD;
    if (_AnisoStrength > 0.01h)
    {
        half aniso = saturate(_AnisoStrength) * 0.78h;
        half at = max(r2 * (1.0h + aniso), 0.015h);
        half ab = max(r2 * (1.0h - aniso), 0.015h);
        half ToH = dot(T, H);
        half BoH = dot(B, H);
        half d = (ToH * ToH) / (at * at) + (BoH * BoH) / (ab * ab) + NoH * NoH;
        specD = rcp(PI * at * ab * d * d + 1e-4h);
    }
    else
    {
        half a2 = r2 * r2;
        half d = NoH * NoH * (a2 - 1.0h) + 1.0h;
        specD = a2 / max(PI * d * d, 1e-5);
    }
    half k = (cloth.roughness + 1.0h);
    k = (k * k) * 0.125h;
    half G = (NoV / (NoV * (1.0h - k) + k)) * (NoL / (NoL * (1.0h - k) + k));
    half3 F = brdfData.specular + (1.0h - brdfData.specular) * pow(saturate(1.0h - LoH), 5.0h);
    half specCap = lerp(2.5h, 20.0h, hardSpecK);
    half3 specular = min((specD * G * F) / max(4.0h * NoV, 1e-3h), specCap) * NoL * cloth.specOcc;

    // 3) Charlie Microfiber Fuzz Sheen (grazing velvet / fleece / sherpa / cotton / nubuck scatter)
    half sheenD = ClothCharlieD(_SheenRoughness, NoH);
    half sheenV = ClothNeubeltV(NoV, max(NoL, 0.05h));
    half sheenWrap = saturate((NoL_raw + 0.35h) / 1.35h);
    half grazing = 0.06h + 0.94h * pow(saturate(1.0h - NoV), 2.6h);
    half3 sheen = cloth.sheenColor * (sheenD * sheenV * sheenWrap * grazing * cloth.sheenWeight * 0.55h);

    return radiance * (diffuse + specular + sheen);
}

// ------------------------------------------------------------------------------------------------
// InputData + Fragment Entry
// ------------------------------------------------------------------------------------------------

void InitializeClothInputData(Varyings input, half3 normalTS, out InputData inputData, out half3 tangentWS, out half3 bitangentWS)
{
    inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    float sgn = input.tangentWS.w;
    half3 nWS = NormalizeNormalPerPixel(input.normalWS);
    half3 tWS = SafeNormalize(input.tangentWS.xyz - nWS * dot(nWS, input.tangentWS.xyz));
    half3 bWS = sgn * cross(nWS, tWS);
    half3x3 tangentToWorld = half3x3(tWS, bWS, nWS);

    inputData.tangentToWorld = tangentToWorld;
    inputData.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));
    inputData.viewDirectionWS = viewDirWS;
    // Re-orthogonalize tangent frame around perturbed normal for crisp anisotropic highlights
    tangentWS = SafeNormalize(tWS - inputData.normalWS * dot(inputData.normalWS, tWS));
    bitangentWS = sgn * cross(inputData.normalWS, tangentWS);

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

void ClothPassFragment(
    Varyings input
    , FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    ClothSurface cloth = EvaluateCloth(input.uv, input.printUV, input.stitch, input.color);
    if (_SockStripe.a > 0.5h)
    {
        // striped sock: two 8 mm bands, 12 and 28 mm under the top edge (antialiased with the pixel's footprint in v)
        float d = _SockTopV - input.uv.y;
        float aa = max(fwidth(input.uv.y), 1e-5);
        half band = (half)(saturate((d - 0.012) / aa + 0.5) * saturate((0.020 - d) / aa + 0.5)
                         + saturate((d - 0.028) / aa + 0.5) * saturate((0.036 - d) / aa + 0.5));
        cloth.albedo = lerp(cloth.albedo, _SockStripe.rgb, saturate(band));
    }
    // Cloth is drawn on both sides: the inside (seen through openings, or where a fold of the skinned cloth turns over) faces the
    // other way and sits in the garment's own shadow
    bool clothFront = IS_FRONT_VFACE(frontFace, true, false);
    // A back face whose own (skinned) normal still faces the camera is not the inside seen through an opening (there the normal points
    // away: the far wall of a sleeve, the back of a collar) but cloth the skinning turned over, a fold pressed through itself (2026-12-04,
    // clothing in motion: the crouching arm folded the tee's sleeve into a dark gash, sitting crumpled the hem on the lap the same way).
    // It is drawn as the fabric's outside with that normal: a crease, not a hole.
    float3 viewDirFold = normalize(_WorldSpaceCameraPos - input.positionWS);
    half clothFold = clothFront ? 0.0h : (half)saturate(dot(normalize(input.normalWS), viewDirFold) * 8.0);
    if (!clothFront && clothFold < 0.5h)
    {
        input.normalWS = -input.normalWS;
    }
    if (!clothFront)
    {
        // the inside: no sheen and a deeper shadow (2026-11-29): where a sprinting arm folds the armpit of a hoodie or jacket over, the
        // inside caught the fleece sheen and read as a pale grey hole (heavyweight oversized hoodie, plain and heavy man)
        cloth.ao *= lerp(0.4h, 1.0h, clothFold);
        cloth.albedo *= lerp(0.6h, 1.0h, clothFold);
        cloth.sheenWeight *= clothFold;
    }

    // Clipping QA (Editor/ClothClipScan.cs): a flat colour, skin green / cloth red, after every discard. Global, 0 in the game.
    if (_SlopDebugId > 0.5)
    {
        // 1 = flat colour; 2 = distance to the camera in mm (R high byte, G low byte), B marks the part (skin 1, cloth 0.5; the cloth's
        // inside 0.4, 2026-12-04: ClothClipScan's cover check finds holes as the inside of a garment showing where skin was before)
        float slopMM = min(65535.0, length(input.positionWS - _WorldSpaceCameraPos) * 1000.0);
        // (a fold drawn as the outside, see above: 0.45)
        outColor = _SlopDebugId > 1.5 ? half4(floor(slopMM / 256.0) / 255.0, fmod(floor(slopMM), 256.0) / 255.0, clothFront ? 0.5 : (clothFold >= 0.5h ? 0.45 : 0.4), 1) : half4(1, 0, 0, 1);
    #ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = 0;
    #endif
        return;
    }

    if (SLOP_TOON_ON)
    {
        // anime style: the fabric's color, prints and seams in two flat tones on the smooth mesh normal (the weave's relief and the
        // fold shading would read as dirt); metals, satin and leather get one crisp highlight instead of reflections
        InputData toonData;
        half3 toonT, toonB;
        InitializeClothInputData(input, half3(0, 0, 1), toonData, toonT, toonB);
        half3 toonN = NormalizeNormalPerPixel(input.normalWS);
        half3 toonAlb = lerp(cloth.albedo, cloth.albedo / max(cloth.ao, 0.35h), 0.6h); // most of the baked fold darkening back out
        half3 toonColor = ToonLighting(toonAlb, toonN, toonData.viewDirectionWS, input.positionWS,
                                       toonData.shadowCoord, toonData.normalizedScreenSpaceUV, 0.45h);
        Light toonKey = GetMainLight(toonData.shadowCoord, input.positionWS, half4(1, 1, 1, 1));
        half gloss = max(smoothstep(0.25h, 0.65h, cloth.metallic), smoothstep(0.45h, 0.15h, cloth.roughness) * 0.6h);
        half3 toonH = SafeNormalize(normalize(toonKey.direction + toonData.viewDirectionWS * 0.55h) + toonData.viewDirectionWS);
        half spot = smoothstep(0.90h, 0.93h, dot(toonN, toonH)) * toonKey.shadowAttenuation * gloss;
        toonColor += toonKey.color * spot * lerp(half3(0.8h, 0.8h, 0.8h), toonAlb * 2.0h + 0.25h, cloth.metallic);
        outColor = half4(min(MixFog(toonColor, toonData.fogCoord), HALF_MAX), 1.0h);
    #ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = EncodeMeshRenderingLayer();
    #endif
        return;
    }

    SurfaceData surfaceData = (SurfaceData)0;
    surfaceData.albedo = cloth.albedo;
    surfaceData.metallic = cloth.metallic;
    surfaceData.specular = half3(0, 0, 0);
    surfaceData.smoothness = cloth.smoothness;
    surfaceData.normalTS = cloth.normalTS;
    surfaceData.occlusion = cloth.ao;
    surfaceData.alpha = 1.0h;

    InputData inputData;
    half3 tangentWS, bitangentWS;
    InitializeClothInputData(input, surfaceData.normalTS, inputData, tangentWS, bitangentWS);

    BRDFData brdfData;
    InitializeBRDFData(surfaceData, brdfData);
    half metalK = smoothstep(0.25h, 0.65h, cloth.metallic);
    half hardK = max(metalK, smoothstep(0.16h, 0.06h, cloth.roughness));
    // Metals keep their true metallic F0 (albedo) without dark foldAO^2 crushing; dielectrics scale F0 via _SpecularScale
    brdfData.specular *= lerp(_SpecularScale * cloth.specOcc, cloth.specOcc, metalK);
    // Matte fabrics must never exhibit glossy dielectric grazing rims from studio HDRIs (metals, gems & lenses keep crisp reflections!)
    half matteK = saturate((cloth.roughness - 0.55h) / 0.35h) * (1.0h - cloth.metallic);
    brdfData.grazingTerm = lerp(brdfData.grazingTerm, max(brdfData.specular.r, 0.015h), matteK * 0.85h) * cloth.specOcc;

    BRDFData noClearCoat = (BRDFData)0;
    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData);
    half paleCloth = smoothstep(0.22h, 0.65h, dot(cloth.albedo, half3(0.299h, 0.587h, 0.114h))) * (1.0h - hardK);
    aoFactor.indirectAmbientOcclusion = lerp(lerp(0.0h, 0.45h, paleCloth), 1.0h, aoFactor.indirectAmbientOcclusion);
    aoFactor.directAmbientOcclusion = lerp(1.0h, aoFactor.directAmbientOcclusion, lerp(0.70h, 0.22h, paleCloth))
                                    * lerp(1.0h, cloth.ao, lerp(0.35h, 0.10h, max(hardK, paleCloth)));
    uint meshRenderingLayers = GetMeshRenderingLayer();

    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    LightingData lightingData = CreateLightingData(inputData, surfaceData);

    // Indirect GI: diffuse + controlled IBL specular (compressed on matte cotton/fleece; full crisp reflections on metals/gems/lenses)
    half3 rawGI = GlobalIllumination(brdfData, noClearCoat, 0.0h,
                                     inputData.bakedGI, aoFactor.indirectAmbientOcclusion, inputData.positionWS,
                                     inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV);
    half3 giDiff = inputData.bakedGI * brdfData.diffuse * aoFactor.indirectAmbientOcclusion;
    half3 giSpec = max(rawGI - giDiff, 0.0h);
    half specComp = lerp(1.0h, 0.25h, matteK);
    half giCrush = lerp(lerp(0.8h, 10.0h, matteK), 0.10h, hardK);
    giSpec = (giSpec * specComp) / (1.0h + giSpec * giCrush);

    // Studio & interior bounce for polished jewelry: in dark-walled studio HDRIs pure mirror reflection reads dark olive;
    // multi-bounce metallic room fill & diamond internal refraction brilliance keep gold lustrous and pave stones icy white!
    half NoV = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
    half fres = pow(1.0h - NoV, 3.0h);
    half3 metalFill = brdfData.specular * inputData.bakedGI * (0.52h + 0.36h * fres) * aoFactor.indirectAmbientOcclusion * metalK;
    half diamondK = hardK * (1.0h - metalK) * saturate((dot(cloth.albedo, half3(0.30h, 0.59h, 0.11h)) - 0.50h) / 0.25h);
    half3 diamondFire = cloth.albedo * inputData.bakedGI * (0.52h + 0.55h * fres) * diamondK;
    // Optical lenses: subtle sky/studio top sheen so tinted glass reads sleek and glossy instead of flat opaque plastic
    half lensK = hardK * (1.0h - metalK) * (1.0h - diamondK);
    half3 lensSheen = lerp(cloth.albedo * 0.5h, half3(0.75h, 0.82h, 0.90h), 0.45h + 0.55h * fres)
                    * inputData.bakedGI * (0.14h + 0.38h * fres) * lensK;

    // Ambient microfiber grazing fuzz (keeps dark fleece/wool/sherpa silhouettes softly luminous in shadow!)
    half3 giSheen = cloth.sheenColor * (pow(1.0h - NoV, 3.0h) * cloth.sheenWeight * 0.24h)
                  * inputData.bakedGI * aoFactor.indirectAmbientOcclusion;
    lightingData.giColor = giDiff + giSpec + giSheen + metalFill + diamondFire + lensSheen;

#ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
#endif
    {
        lightingData.mainLightColor = DirectClothLighting(mainLight, cloth, brdfData,
                                                          inputData.normalWS, tangentWS, bitangentWS, inputData.viewDirectionWS);
    }

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();

    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
    #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
    #endif
        {
            lightingData.additionalLightsColor += DirectClothLighting(light, cloth, brdfData,
                                                                      inputData.normalWS, tangentWS, bitangentWS, inputData.viewDirectionWS);
        }
    }
    #endif

    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
    #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
    #endif
        {
            lightingData.additionalLightsColor += DirectClothLighting(light, cloth, brdfData,
                                                                      inputData.normalWS, tangentWS, bitangentWS, inputData.viewDirectionWS);
        }
    LIGHT_LOOP_END
#endif

    half4 color = CalculateFinalColor(lightingData, 1.0h);
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    outColor = half4(min(color.rgb, HALF_MAX), 1.0h);

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
