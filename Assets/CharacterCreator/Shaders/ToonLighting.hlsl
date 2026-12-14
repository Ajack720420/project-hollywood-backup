#ifndef SLOP_TOON_LIGHTING_INCLUDED
#define SLOP_TOON_LIGHTING_INCLUDED

// Anime ("toon") shading for the SlopCreator character shaders, used when _Toon > 0.5 (CharacterStyle).
// Needs URP's Lighting.hlsl and SLOP_TOON_PROPERTIES in the shader's CBUFFER.
//
// The look: two flat tones (lit / shade) with a narrow soft edge, a shade that is darker AND more saturated and shifted a little
// toward red-violet (a gray shade reads as ash on deep skin), one flat ambient level, a thin rim from the back lights, and no
// physically based specular. The key light leans toward the viewer: the creator's Rembrandt key would cut a cel-shaded face in half.

#define SLOP_TOON_ON (_Toon > 0.5h)

half3 ToonSaturate(half3 c, half s)
{
    half l = dot(c, half3(0.2126h, 0.7152h, 0.0722h));
    return max(lerp(l.xxx, c, s), 0.0h);
}

// Normals near the head bend toward a sphere round the skull: nose, brow and cheekbones then no longer throw blotchy cel shadows
// across the face (what anime models get from hand-edited normals). amount 0 = mesh normal, 1 = sphere.
half3 ToonNormal(half3 N, float3 positionWS, half amount)
{
    if (_ToonHead.w <= 0.0) return N;
    float3 d = positionWS - _ToonHead.xyz;
    float r = length(d);
    half k = amount * (half)(1.0 - smoothstep(_ToonHead.w * 0.9, _ToonHead.w * 1.35, r));
    return normalize(lerp(N, (half3)(d / max(r, 1e-4)), k));
}

half3 ToonShadeColor(half3 albedo)
{
    half3 tint = _ToonShade.r + _ToonShade.g + _ToonShade.b > 0.01h ? _ToonShade.rgb : half3(0.78h, 0.66h, 0.74h);
    return ToonSaturate(albedo * tint, 1.3h);
}

half ToonSoftness()
{
    return _ToonShade.a > 0.001h ? _ToonShade.a : 0.035h;
}

// one extra light (fill, rim, lamps): a little flat fill where it faces the light, plus a crisp rim along the silhouette
half3 ToonAdditional(Light light, half3 albedo, half3 N, half3 V, half rimK)
{
    half3 c = light.color * light.distanceAttenuation * light.shadowAttenuation;
    half ndl = dot(N, light.direction);
    half soft = ToonSoftness();
    half fill = smoothstep(-soft, soft, ndl - 0.1h);
    half edge = 1.0h - saturate(dot(N, V));
    half rim = smoothstep(0.58h, 0.64h, edge) * smoothstep(-0.05h, 0.15h, ndl);
    return albedo * c * (0.18h * fill + 1.1h * rimK * rim);
}

// Lit color of an anime surface. shadowCoord as usual; screenUV = GetNormalizedScreenSpaceUV(positionCS) (the clustered light
// loop needs it); rimK 0..1 = how much the back lights trace the silhouette.
// How much of the face's sphere (_ToonHead) a point is in: 1 on the face, 0 away from the head.
half ToonFaceAmount(float3 positionWS)
{
    if (_ToonHead.w <= 0.0) return 0.0h;
    float r = length(positionWS - _ToonHead.xyz);
    return (half)(1.0 - smoothstep(_ToonHead.w * 0.9, _ToonHead.w * 1.35, r));
}

half3 ToonLighting(half3 albedo, half3 N, half3 V, float3 positionWS, float4 shadowCoord, float2 screenUV, half rimK, half litBias = 0.0h)
{
    Light mainLight = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
    half3 L = SafeNormalize(mainLight.direction + V);   // zero when the key shines straight at the camera
    half soft = ToonSoftness();
    // cast shadows count only half: the shadow map's edges on a face (brow, nose, jaw over the neck) read as dirty blotches in cel shading
    half shadow = smoothstep(0.2h, 0.8h, mainLight.shadowAttenuation);
    half lit = smoothstep(-soft, soft, dot(N, L) + 0.08h + litBias) * lerp(1.0h, shadow, 0.55h - 0.35h * saturate(litBias * 3.0h));
    half3 key = mainLight.color * mainLight.distanceAttenuation;
    half3 ambient = max(SampleSH(half3(0, 1, 0)), 0.0h) * 0.6h; // one flat ambient level: no ambient shading at all
    half3 color = lerp(ToonShadeColor(albedo) * (key * 0.55h + ambient), albedo * (key + ambient), lit);

#if defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = screenUV;
    uint pixelLightCount = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        color += ToonAdditional(GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1)), albedo, N, V, rimK);
    }
    #endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        color += ToonAdditional(GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1)), albedo, N, V, rimK);
    LIGHT_LOOP_END
#endif
    return color;
}

// The main light's level (for things drawn flat, like anime eyes, so they match the skin's lit tone)
half3 ToonFlatLight(float3 positionWS)
{
    Light mainLight = GetMainLight();
    return mainLight.color * mainLight.distanceAttenuation * 0.85h + max(SampleSH(half3(0, 1, 0)), 0.0h) * 0.6h;
}

#endif
