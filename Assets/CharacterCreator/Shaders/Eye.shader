// SlopCreator/Eye: physically-grounded human eyeball shader for URP 17.5 (Unity 6.5).
// Features:
//  - Snell's Law corneal parallax refraction of the iris UV
//  - Concave iris bowl normal + warm internal caustic scatter opposite the key light
//  - True pitch-black optical pupil (zero diffuse/specular bounce inside the pupil aperture)
//  - Pose-invariant upper-eyelid shadow & socket corner occlusion across both iris and sclera UV islands
//  - Subtle sclera subsurface wrap & corner vascularity warmth
// Paired with SlopCreator/Cornea (outer glossy tear-film shell) and SlopCreator/EyeTear (waterline meniscus).
Shader "SlopCreator/Eye"
{
    Properties
    {
        [HideInInspector] _Toon("Toon (art style, CharacterStyle)", Float) = 0
        [HideInInspector] _OutlineWidth("Outline Width (px at 1080p)", Float) = 0
        [HideInInspector] _OutlineColor("Outline Color (linear, a = widest mm)", Vector) = (0.02, 0.015, 0.015, 3)
        [HideInInspector] _ToonShade("Toon Shade (tint, a = edge softness)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ToonHead("Toon Head (world centre, radius)", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _BaseMap("Eye Color Map (sRGB)", 2D) = "white" {}
        // xy = iris center UV, z = iris UV radius, w = pupil UV radius
        _IrisParams("Iris UV (cx, cy, irisR, pupilR)", Vector) = (0.7474, 0.2485, 0.1777, 0.062)
        // xy = sclera island center UV, z / w = mm along the eyeball per UV unit on the front / back island. Measured from
        // the mesh: the islands meet at 8.8 mm (front r 0.2299, back r 0.0516), so both must give 8.8 mm there
        _EyeLayout("Eye UV Layout (scx, scy, frontMm, backMm)", Vector) = (0.75, 0.75, 38.3, 171.0)

        [Header(Iris Optics)]
        _Refraction("Cornea Parallax Refraction", Range(0, 0.15)) = 0.045
        _ConcaveStrength("Concave Iris Bowl", Range(0, 1)) = 0.70
        _CausticStrength("Iris Internal Caustic", Range(0, 2.5)) = 1.05
        _IrisBrightness("Iris Brightness", Range(0.2, 4.0)) = 1.0
        _IrisSaturation("Iris Saturation", Range(0.0, 2.0)) = 1.15
        _LimbusDarken("Limbal Ring Darken", Range(0, 1)) = 0.45

        [Header(Sclera and Eyelid Occlusion)]
        _ScleraTint("Sclera Tint", Color) = (0.97, 0.94, 0.91, 1)
        // the EyeColor_* textures bake lid shading into the white (darker toward the lids) that this shader applies again
        _ScleraBrightness("Sclera Brightness", Range(0.5, 2)) = 1
        _ScleraSSS("Sclera Subsurface Wrap", Range(0, 1)) = 0.35
        _CornerRedness("Corner Vascularity", Range(0, 1)) = 0.28
        _UpperLidShadow("Upper Eyelid Shadow", Range(0, 1)) = 0.80
        _UpperLidStart("Upper Shadow Start (mm)", Float) = 0.8
        _UpperLidEnd("Upper Shadow End (mm)", Float) = 6.2
        _LowerLidShadow("Lower Lid & Socket AO", Range(0, 1)) = 0.38
        _SocketAO("Deep Corner Occlusion", Range(0, 1)) = 0.45

        [Header(Socket Depth)]
        _LidContact("Upper Lid Contact Line", Range(0, 1)) = 0.5
        _LidLineMm("Upper Lid Line (mm above iris centre)", Float) = 4.2
        _LidArc("Lid Arc (drop toward corners)", Range(0, 0.08)) = 0.018
        _CornerAO("Inner / Outer Corner Occlusion", Range(0, 1)) = 0.45
        _ScleraAO("Socket Ambient Occlusion", Range(0, 1)) = 0.4
        [NoScaleOffset] _VeinNoise("Vein Noise (tiling)", 2D) = "gray" {}
        _VeinStrength("Corner Veinlets", Range(0, 1)) = 0.3

        [HideInInspector] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Cutoff("Cutoff", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex EyePassVertex
            #pragma fragment EyePassFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            #include "Assets/CharacterCreator/Shaders/EyeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/CharacterCreator/Shaders/ToonLighting.hlsl"
            float4 _SlopSkinLift;   // global: dim skin and the eyes in it (SkinForwardPass.hlsl, LiftDimSkin)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 texcoord   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half4 tangentWS   : TEXCOORD3;
                half fogFactor    : TEXCOORD4;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD5;
            #endif
                half3 vertexSH    : TEXCOORD6;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings EyePassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.uv = input.texcoord;
                output.positionWS = vp.positionWS;
                output.normalWS = vn.normalWS;
                output.tangentWS = half4(vn.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
                output.fogFactor = ComputeFogFactor(vp.positionCS.z);
                output.vertexSH = SampleSH(vn.normalWS);
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(vp);
            #endif
                output.positionCS = vp.positionCS;
                return output;
            }

            half3 EvalEyeLight(Light light, half3 Nsclera, half3 Niris, half3 albedo, half irisMask, half pupilMask, half lidAO)
            {
                half3 L = light.direction;
                half atten = light.distanceAttenuation * lerp(1.0h, light.shadowAttenuation, 0.85h) * lidAO;

                // Sclera: soft wrapped diffuse with faint warm subsurface scatter
                half ndlS = dot(Nsclera, L);
                half diffS = saturate(ndlS);
                half wrapS = saturate((ndlS + 0.35h) / 1.35h);
                half3 sssS = max(wrapS - diffS, 0.0h) * half3(0.92h, 0.45h, 0.36h) * _ScleraSSS;
                half3 scleraLit = albedo * (diffS + sssS);

                // Iris: concave bowl normal focuses light onto the far side of the iris (internal caustic!)
                half ndlI = dot(Niris, L);
                half diffI = saturate(ndlI * 0.85h + 0.15h);
                // Caustic: strongest where the concave normal faces the light (opposite side from key light)
                half caustic = pow(saturate(ndlI), 2.2h) * _CausticStrength;
                half3 warmCaustic = albedo * half3(1.35h, 1.05h, 0.72h) * caustic;
                half3 irisLit = albedo * diffI + warmCaustic;

                half3 lit = lerp(scleraLit, irisLit, irisMask);
                // Pupil is an optical aperture into the dark interior of the eye -> strictly black
                lit *= (1.0h - pupilMask);
                return light.color * atten * lit;
            }

            void EyePassFragment(
                Varyings input
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 N = NormalizeNormalPerPixel(input.normalWS);
                half3 T = normalize(input.tangentWS.xyz);
                half3 B = normalize(input.tangentWS.w * cross(N, T));
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);

                // Determine which UV island we are on:
                // GoE Eyes mesh has front island (iris + inner sclera ring) at v < 0.5 centered on (0.75, 0.25)
                // and back sclera island at v >= 0.5 centered on (0.75, 0.75).
                bool isFrontIsland = (input.uv.y < 0.5);
                float2 eyeRelMm = isFrontIsland
                    ? (input.uv - _IrisParams.xy) * _EyeLayout.z
                    : (input.uv - _EyeLayout.xy) * _EyeLayout.w;
                half eyeUpMm = (half)eyeRelMm.y;
                half eyeSideMm = abs((half)eyeRelMm.x);
                half eyeRadMm = length(eyeRelMm);

                // Iris radial geometry in UV space (only on front island)
                float2 dIrisUV = input.uv - _IrisParams.xy;
                float rUV = length(dIrisUV);
                float irisR = _IrisParams.z;
                float pupilR = _IrisParams.w;

                // Far away the small mips mix the iris with the white around it, and the iris brightness lifts that mix: dark
                // eyes turned pale blue-gray. The texture read's footprint is capped so the iris keeps its own color, and the
                // iris and pupil edges are widened to the pixel instead, so each pixel gets its true share of iris and white.
                float2 gradX = ddx(input.uv), gradY = ddy(input.uv);
                float footUV = max(length(gradX), length(gradY));
                float gradScale = min(1.0, 0.014 / max(footUV, 1e-6));
                float edge = 0.5 * footUV;

                // Snell's Law corneal parallax refraction inside the iris dome
                float2 sampleUV = input.uv;
                half irisMask = 0.0h;
                half pupilMask = 0.0h;
                half3 Niris = N;

                if (isFrontIsland)
                {
                    float rNorm = saturate(rUV / max(irisR, 1e-4));
                    float domeHeight = sqrt(saturate(1.0 - rNorm * rNorm));
                    // Refract view ray through cornea (IOR air/cornea ~ 1/1.336 = 0.7485)
                    half3 Vts = half3(dot(V, T), dot(V, B), max(dot(V, N), 0.1h));
                    half3 Rts = refract(-normalize(Vts), half3(0, 0, 1), 0.7485h);
                    float2 uvShift = (Rts.xy / max(-Rts.z, 0.25h)) * (_Refraction * domeHeight);
                    // Only refract inside the iris so the sclera boundary stays clean
                    float refractWeight = smoothstep(1.04, 0.85, rNorm);
                    sampleUV = input.uv + uvShift * refractWeight;

                    float2 dRef = sampleUV - _IrisParams.xy;
                    float rRef = length(dRef);
                    irisMask = (half)smoothstep(irisR * 1.03 + edge, irisR * 0.94 - edge, rRef);
                    pupilMask = (half)smoothstep(pupilR * 1.08 + edge, pupilR * 0.88 - edge, rRef);

                    // Concave iris bowl normal: points inward toward pupil center in tangent space
                    float2 radialDir = dRef / max(rRef, 1e-4);
                    // Map UV radial direction onto world tangent/bitangent (approximate using ddx/ddy of UV)
                    float2 dUVdx = ddx(input.uv);
                    float2 dUVdy = ddy(input.uv);
                    float3 dPdx = ddx(input.positionWS);
                    float3 dPdy = ddy(input.positionWS);
                    float det = dUVdx.x * dUVdy.y - dUVdx.y * dUVdy.x;
                    float3 uAxisWS = T;
                    float3 vAxisWS = B;
                    if (abs(det) > 1e-10)
                    {
                        float invDet = 1.0 / det;
                        uAxisWS = normalize((dPdx * dUVdy.y - dPdy * dUVdx.y) * invDet);
                        vAxisWS = normalize((dPdy * dUVdx.x - dPdx * dUVdy.x) * invDet);
                    }
                    float3 radialWS = normalize(uAxisWS * radialDir.x + vAxisWS * radialDir.y + 1e-5);
                    // Inward tilt creates natural concave bowl shading & opposite-side caustic
                    half bowlSlope = (half)(smoothstep(0.25, 0.95, saturate(rRef / max(irisR, 1e-4))) * _ConcaveStrength * 0.85);
                    Niris = normalize(N - (half3)radialWS * bowlSlope);
                }

                half3 texColor = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, sampleUV, gradX * gradScale, gradY * gradScale).rgb;

                // Boost iris richness / saturation and crisp limbal ring
                half luma = dot(texColor, half3(0.299h, 0.587h, 0.114h));
                half3 irisColor = lerp(luma.xxx, texColor, _IrisSaturation) * _IrisBrightness;
                if (isFrontIsland)
                {
                    float rRef = length(sampleUV - _IrisParams.xy);
                    half limbus = (half)smoothstep(_IrisParams.z * 0.76, _IrisParams.z * 0.98, rRef);
                    irisColor *= (1.0h - limbus * _LimbusDarken);
                }

                // Sclera tint & subtle warm-pink corner vascularity near the inner/outer eye corners
                half3 scleraColor = texColor * _ScleraTint.rgb * _ScleraBrightness;
                half cornerMask = smoothstep(7.5h, 15.5h, eyeSideMm) * (1.0h - irisMask);
                scleraColor = lerp(scleraColor, scleraColor * half3(1.08h, 0.76h, 0.72h), cornerMask * _CornerRedness);
                // fine radial veinlets running in from the corners: the vein noise stretched along the radius in polar
                // coordinates (fixed LOD: the angle wraps at one side, which would upset the mip selection)
                float veinAngle = atan2(eyeRelMm.y, eyeRelMm.x) * (1.0 / 6.2831853) + 0.5;
                half veinN = SAMPLE_TEXTURE2D_LOD(_VeinNoise, sampler_VeinNoise, float2(veinAngle * 24.0, eyeRadMm * 0.035), 1.0).g;
                half veins = smoothstep(0.60h, 0.88h, veinN) * smoothstep(8.0h, 15.0h, eyeSideMm) * (1.0h - irisMask) * _VeinStrength;
                scleraColor *= lerp(half3(1, 1, 1), half3(0.97h, 0.64h, 0.60h), veins);

                half3 albedo = lerp(scleraColor, irisColor, irisMask);

                // Pose-invariant upper-eyelid shadow & lower-lid / socket ambient occlusion, measured from the eye's own
                // UVs (so they ride with the eyeball, independent of lights and shadow maps). The lids are arcs: the upper
                // lid line drops toward the corners, the lower one rises, so both shadows follow the lid shape.
                half sideSq = eyeSideMm * eyeSideMm;
                half eyeUpArc = eyeUpMm + _LidArc * sideSq;          // height measured from the upper lid's arc
                // broad soft overhang shadow across the top of the visible eyeball (sclera + upper iris): no staring doll
                half upperShadowT = smoothstep(_UpperLidStart, _UpperLidEnd, eyeUpArc);
                // ... plus a narrow dark contact band right under the lid line, where the lid's thickness and the lash
                // roots sit on the eyeball: this is what seats the eye inside the lids instead of in front of them
                half contactT = smoothstep(_LidLineMm - 2.4h, _LidLineMm - 0.3h, eyeUpArc);
                half upperAO = (1.0h - upperShadowT * _UpperLidShadow) * (1.0h - contactT * _LidContact);

                // Subtle lower eyelid overhang shadow (the lower lid rises toward the corners)
                half lowerShadowT = smoothstep(-2.4h, -6.2h, eyeUpMm - 0.6h * _LidArc * sideSq);
                half lowerAO = 1.0h - lowerShadowT * _LowerLidShadow;

                // Deep corner / socket edge occlusion (darkens inner/outer sclera corners into the orbital socket)
                half socketT = smoothstep(5.5h, 15.5h, eyeRadMm);
                half socketAO = 1.0h - socketT * _SocketAO;
                half cornerAO = 1.0h - smoothstep(9.5h, 16.0h, eyeSideMm) * (1.0h - irisMask) * _CornerAO;

                half lidAO = upperAO * lowerAO * socketAO * cornerAO;
                half directLidAO = lerp(1.0h, lidAO, 0.90h);

                if (SLOP_TOON_ON)
                {
                    // anime eye: a bigger flat iris (dark at the top under the lid, light at the bottom) with a dark rim, a black
                    // pupil, a clean white with the lid's flat shadow band, and a fixed white catchlight. The cornea layer is off.
                    float2 dI = input.uv - _IrisParams.xy;
                    float rI = length(dI);
                    float aIrisR = _IrisParams.z * 1.22;   // (the front UV island ends at 1.29x the iris)
                    float aPupilR = _IrisParams.w * 1.35;
                    float aw = max(fwidth(rI), 1e-5) * 0.75;
                    half front = isFrontIsland ? 1.0h : 0.0h;
                    half aIris = front * (half)smoothstep(aIrisR + aw, aIrisR - aw, rI);
                    half aPupil = front * (half)smoothstep(aPupilR + aw, aPupilR - aw, rI);
                    half aRim = aIris * (half)smoothstep(aIrisR * 0.80 - aw, aIrisR * 0.86 + aw, rI);
                    // the iris color: this eye map's own iris, averaged on a ring in a small mip
                    half3 irisMean = 0;
                    [unroll] for (int k = 0; k < 6; k++)
                    {
                        float ang = k * 1.0471976;
                        irisMean += SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, _IrisParams.xy + float2(cos(ang), sin(ang)) * _IrisParams.z * 0.62, 3.0).rgb;
                    }
                    irisMean = ToonSaturate(irisMean / 6.0h * _IrisBrightness, 1.45h);
                    half upK = (half)saturate(dI.y / aIrisR * 0.5 + 0.5); // 0 bottom .. 1 top of the iris
                    half3 aIrisCol = irisMean * lerp(1.55h, 0.42h, smoothstep(0.25h, 0.85h, upK));
                    aIrisCol = lerp(aIrisCol, irisMean * 0.22h, aRim);
                    half3 aAlb = lerp(half3(0.86h, 0.86h, 0.88h), aIrisCol, aIris);
                    aAlb = lerp(aAlb, half3(0.008h, 0.007h, 0.008h), aPupil);
                    // the upper lid's shadow: one flat band across the top of the white and the iris
                    half lidBand = (half)smoothstep(_LidLineMm - 2.9h, _LidLineMm - 2.5h, eyeUpArc);
                    aAlb *= lerp(half3(1, 1, 1), half3(0.62h, 0.60h, 0.72h), lidBand);
                    // the inked upper lash line every anime eye has, right under the lid
                    half lashLine = (half)smoothstep(_LidLineMm - 1.5h, _LidLineMm - 0.9h, eyeUpArc);
                    aAlb = lerp(aAlb, half3(0.015h, 0.012h, 0.014h), lashLine);
                    aAlb *= lerp(1.0h, 0.82h, (half)smoothstep(10.0h, 15.0h, eyeSideMm)); // the corners turn into the socket
                    half3 aColor = aAlb * ToonFlatLight(input.positionWS);
                    // catchlight up and to the side of the pupil, plus a small one opposite
                    float2 c1 = dI - float2(0.38, 0.40) * aIrisR;
                    float2 c2 = dI - float2(-0.42, -0.36) * aIrisR;
                    half catchK = front * max((half)smoothstep(0.23 * aIrisR + aw, 0.23 * aIrisR - aw, length(c1)),
                                              0.7h * (half)smoothstep(0.10 * aIrisR + aw, 0.10 * aIrisR - aw, length(c2)));
                    aColor = lerp(aColor, half3(1.0h, 1.0h, 1.0h) * max(ToonFlatLight(input.positionWS), 0.9h) * 1.05h, catchK);
                    aColor = MixFog(aColor, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
                    outColor = half4(min(aColor, HALF_MAX), 1.0h);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
                    return;
                }

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                inputData.shadowCoord = input.shadowCoord;
            #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #else
                inputData.shadowCoord = float4(0, 0, 0, 0);
            #endif

                half ssao = 1.0h;
            #if defined(_SCREEN_SPACE_OCCLUSION)
                ssao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV).indirectAmbientOcclusion;
            #endif

                half4 shadowMask = half4(1, 1, 1, 1);
                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, shadowMask);
                half3 color = EvalEyeLight(mainLight, N, Niris, albedo, irisMask, pupilMask, directLidAO);

            #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light light = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
                    color += EvalEyeLight(light, N, Niris, albedo, irisMask, pupilMask, directLidAO);
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
                    color += EvalEyeLight(light, N, Niris, albedo, irisMask, pupilMask, directLidAO);
                LIGHT_LOOP_END
            #endif

                // Indirect ambient lighting (also occluded by upper eyelid + SSAO; strictly zero in pupil). The socket,
                // brow and cheeks hide about half the sky from the eyeball, more toward its edges: a sclera lit by the
                // full ambient is what reads as a bright white marble
                half socketAmbient = 1.0h - _ScleraAO * lerp(0.65h, 1.0h, saturate(eyeRadMm / 15.0h));
                half3 gi = input.vertexSH * albedo * lidAO * ssao * socketAmbient * (1.0h - pupilMask);
                color += gi;

                if (_SlopSkinLift.x > 0.0)
                {
                    // the eyes come up with the face round them (0.06: a medium-deep skin's brightness)
                    float liftNear = 1.0 - smoothstep(_SlopSkinLift.z, max(_SlopSkinLift.w, _SlopSkinLift.z + 0.01), distance(input.positionWS, _WorldSpaceCameraPos));
                    float liftU = Luminance((float3)color) / max(Luminance((float3)albedo), 0.02) * 0.06 / max(_SlopSkinLift.y, 1e-4);
                    color *= (half)(1.0 + 0.45 * _SlopSkinLift.x * liftNear / (1.0 + liftU * liftU));
                }

                color = MixFog(color, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
                outColor = half4(min(color, HALF_MAX), 1.0h);

            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Assets/CharacterCreator/Shaders/EyeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/EyeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/EyeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }

        // Object motion vectors for TAA (2026-12-06, SlopMotionVectors.hlsl)
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SlopMotionVertex
            #pragma fragment SlopMotionFragment
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/EyeInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/SlopMotionVectors.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
