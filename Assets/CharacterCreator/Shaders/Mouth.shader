// SlopCreator/Mouth: physically-grounded AAA teeth, scalloped gingiva & tongue shader for URP 17.5 (Unity 6.5).
// Features:
//  - Dual-lobe wet mineral enamel specular (IOR ~1.63 base lobe + sharp wet saliva clearcoat + IBL reflection)
//  - Layered incisal edge translucency (subtle cool opalescent biting edge + warm dentin subsurface wrap)
//  - Living subsurface-scattered wet gingiva & tongue with orange-peel stipple / papillae micro-normals
//  - Skin-tone-aware physiological gingival melanin (_GumMelanin, driven per character by CharacterAppearance)
//  - Physically-grounded oral cavity depth attenuation & interdental/sulcus AO (eliminates glowing dentures)
//  - Full Anime / Toon art style support (CharacterStyle / ToonLighting.hlsl) & TAA MotionVectors
Shader "SlopCreator/Mouth"
{
    Properties
    {
        [HideInInspector] _Toon("Toon (art style, CharacterStyle)", Float) = 0
        [HideInInspector] _OutlineWidth("Outline Width (px at 1080p)", Float) = 0
        [HideInInspector] _OutlineColor("Outline Color (linear, a = widest mm)", Vector) = (0.02, 0.015, 0.015, 3)
        [HideInInspector] _ToonShade("Toon Shade (tint, a = edge softness)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ToonHead("Toon Head (world centre, radius)", Vector) = (0, 0, 0, 0)

        [NoScaleOffset] _BaseMap("Mouth Albedo (sRGB)", 2D) = "white" {}
        [NoScaleOffset] [Normal] _BumpMap("Mouth Normal", 2D) = "bump" {}
        [NoScaleOffset] _MaskMap("Mouth Mask (R:AO G:Depth B:Tissue A:Grad)", 2D) = "white" {}
        _BumpScale("Normal Strength", Range(0, 2)) = 0.55

        [Header(Teeth Enamel)]
        _TeethBrightness("Enamel Brightness", Range(0.5, 1.3)) = 0.98
        _EnamelSmoothness("Enamel Smoothness", Range(0.2, 0.98)) = 0.80
        _CoatSmoothness("Wet Saliva Coat Smoothness", Range(0.5, 0.99)) = 0.91
        _CoatStrength("Wet Saliva Coat Strength", Range(0, 1.5)) = 0.48
        _EnamelSSS("Dentin Subsurface Wrap", Range(0, 0.6)) = 0.28
        _IncisalTranslucency("Incisal Edge Translucency", Range(0, 1)) = 0.28

        [Header(Gums and Tongue)]
        _GumSmoothness("Gum Wet Smoothness", Range(0.2, 0.95)) = 0.56
        _GumSSS("Mucosa Subsurface Wrap", Range(0, 1)) = 0.50
        _GumMelanin("Gingival Melanin (from Skin Tone)", Range(0, 1)) = 0.55

        [Header(Oral Cavity Occlusion)]
        _CreviceAO("Interdental and Sulcus AO", Range(0, 1)) = 0.72
        _CavityDarken("Oral Cavity Depth Shadow", Range(0, 1)) = 0.92
        _OralAmbientScale("Intraoral Ambient Scale", Range(0.15, 1.0)) = 0.54
        _EnvSpecStrength("Wet Environment Reflection", Range(0, 1.5)) = 0.36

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
            #pragma vertex MouthPassVertex
            #pragma fragment MouthPassFragment

            #pragma shader_feature_local_fragment _NORMALMAP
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

            #include "Assets/CharacterCreator/Shaders/MouthInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/CharacterCreator/Shaders/ToonLighting.hlsl"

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

            Varyings MouthPassVertex(Attributes input)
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

            half MouthGGX(half ndh, half ndl, half ndv, half rough)
            {
                half a = max(rough * rough, 0.002h);
                half a2 = a * a;
                half d = ndh * ndh * (a2 - 1.0h) + 1.0h;
                half D = a2 / (PI * d * d + 1e-5h);
                half k = (rough + 1.0h);
                k = (k * k) * 0.125h;
                half gv = ndv / (ndv * (1.0h - k) + k + 1e-4h);
                half gl = ndl / (ndl * (1.0h - k) + k + 1e-4h);
                return (D * gv * gl) / max(4.0h * ndv * ndl, 0.001h);
            }

            half3 EvalMouthLight(
                Light light, half3 N, half3 Ncoat, half3 V, half3 albedo,
                half isEnamel, half incisalMask, half sssStrength, half3 sssColor,
                half f0, half roughBase, half coatRough, half coatWeight,
                half directOcc, half specOcc)
            {
                half3 L = light.direction;
                half3 H = SafeNormalize(L + V);
                half ndl = dot(N, L);
                half ndlSat = saturate(ndl);
                half ndv = max(dot(N, V), 0.001h);
                half ndh = saturate(dot(N, H));
                half ldh = saturate(dot(L, H));

                half shadow = lerp(1.0h, light.shadowAttenuation, 0.90h);
                half atten = light.distanceAttenuation * shadow * directOcc;

                // Soft subsurface wrap diffuse (warm creamy dentin on teeth, rich red-coral vascular scatter on gums/tongue)
                half wrap = saturate((ndl + sssStrength) / (1.0h + sssStrength));
                half scatter = max(wrap - ndlSat, 0.0h);
                // Incisal biting edge picks up gentle translucent glow when light skims or back-lights the enamel tip
                half incGlow = incisalMask * saturate(0.35h + 0.65h * wrap) * 0.14h * _IncisalTranslucency;
                half3 diff = albedo * (ndlSat + scatter * sssColor + incGlow * half3(0.95h, 0.92h, 0.85h));

                // Base dielectric GGX specular (mineral enamel IOR ~1.63 -> F0 ~0.056, wet mucosa F0 ~0.028)
                half fres = f0 + (1.0h - f0) * pow(1.0h - ldh, 5.0h);
                half specBase = MouthGGX(ndh, ndlSat, ndv, roughBase) * fres * ndlSat;

                // Sharp wet saliva clearcoat lobe (enamel & wet gingival collar)
                half ndhC = saturate(dot(Ncoat, H));
                half ndlC = saturate(dot(Ncoat, L));
                half ndvC = max(dot(Ncoat, V), 0.001h);
                half fresC = 0.025h + 0.975h * pow(1.0h - ldh, 5.0h);
                half specCoat = MouthGGX(ndhC, ndlC, ndvC, coatRough) * fresC * ndlC * coatWeight;

                half3 spec = (specBase + specCoat) * specOcc;
                return light.color * atten * (diff + spec);
            }

            void MouthPassFragment(
                Varyings input
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 Ngeo = NormalizeNormalPerPixel(input.normalWS);
                half3 T = normalize(input.tangentWS.xyz);
                half3 B = normalize(input.tangentWS.w * cross(Ngeo, T));
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);

                half3 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, input.uv);
                half bakedAO = saturate(mask.r);
                half cavityDepth = saturate(mask.g);
                half tissue = saturate(mask.b);
                half featGrad = saturate(mask.a);

                // Clean separation of the three oral tissues from the dedicated mouth atlas
                half isEnamel = 1.0h - smoothstep(0.20h, 0.30h, tissue);
                half isTongue = smoothstep(0.70h, 0.80h, tissue);
                half isGum = saturate(1.0h - isEnamel - isTongue);

                // Micro-normal (enamel perikymata, gingival orange-peel stippling, tongue papillae)
                half3 N = Ngeo;
            #if defined(_NORMALMAP)
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                N = normalize(nTS.x * T + nTS.y * B + nTS.z * Ngeo);
            #endif
                // Wet saliva clearcoat sits slightly smoother over enamel micro-striations
                half3 Ncoat = normalize(lerp(N, Ngeo, isEnamel * 0.55h));

                // --- Tissue-specific albedo refinement ---
                // 1) Enamel: warm living human ivory + subtle opalescent incisal translucency (never cool-gray or stark chalk!)
                half incisalMask = isEnamel * smoothstep(0.76h, 0.96h, featGrad) * (1.0h - 0.50h * smoothstep(0.95h, 1.0h, featGrad));
                half3 enamelCol = baseCol * (_TeethBrightness * half3(1.03h, 0.995h, 0.935h));
                enamelCol *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.84h, 0.87h, 0.90h), incisalMask * _IncisalTranslucency);

                // 2) Gingiva: rich natural vascular tone + physiological melanin pigmentation driven by skinTone!
                //    Light skin keeps natural warm rose-coral gums; medium-deep & deep Black skin tones get authentic
                //    subtle rose-brown / terracotta-plum gingival melanin across attached gingiva & papillae.
                half melBand = (1.0h - smoothstep(0.32h, 0.78h, featGrad));
                half mel = saturate(_GumMelanin);
                half3 melTint = lerp(half3(1.0h, 1.0h, 1.0h), half3(0.48h, 0.30h, 0.32h), mel * 0.72h * melBand);
                // Natural grounded gingival brightness (never bright pastel pink under studio lights!)
                half3 gumBaseTint = lerp(half3(0.84h, 0.72h, 0.72h), half3(0.56h, 0.41h, 0.43h), mel * 0.82h);
                half3 gumCol = baseCol * melTint * gumBaseTint;

                // 3) Tongue: rich natural moist coral-rose grounded inside the oral cavity
                half3 tongueCol = baseCol * lerp(half3(0.88h, 0.80h, 0.80h), half3(0.76h, 0.68h, 0.70h), mel * 0.45h);

                half3 albedo = enamelCol * isEnamel + gumCol * isGum + tongueCol * isTongue;

                // --- Oral cavity & upper-lip overhang occlusion ---
                // Keep interdental enamel shadows crisp while softening gingival-sulcus AO so scalloped gum borders
                // blend organically onto tooth necks (zero dark pen-outline artifact!).
                half aoPow = lerp(0.78h, 1.12h, isEnamel);
                half aoAmt = _CreviceAO * lerp(0.48h, 0.88h, isEnamel);
                half creviceAO = lerp(1.0h, pow(max(bakedAO, 0.02h), aoPow), aoAmt);
                // Smooth realistic oral-cavity falloff so back molars & deep tongue recede cleanly into shadow
                half depthAtten = lerp(1.0h, 0.07h, pow(cavityDepth, 1.15h) * _CavityDarken);
                // Lip overhang shadow: gums rising behind the lip fall naturally into warm shadow (zero bright pink strip
                // or white corner reflection above the gums!), while upper tooth necks get a gentle lip-edge shade.
                half gumLipShadow = lerp(1.0h, 0.16h, smoothstep(0.05h, 0.58h, featGrad));
                half toothCervShadow = lerp(0.86h, 1.0h, smoothstep(0.0h, 0.34h, featGrad));
                half lipShadow = isGum * gumLipShadow + isEnamel * toothCervShadow + isTongue;
                half directOcc = creviceAO * depthAtten * lipShadow;
                // Specular fades rapidly inside interdental gaps, upper vestibule, & mouth corners (kills white corner sparks!)
                half gumSpecGate = lerp(1.0h, 0.0h, smoothstep(0.04h, 0.35h, featGrad));
                half specDepth = pow(saturate(1.0h - cavityDepth), 2.4h);
                half specOcc = lerp(1.0h, pow(max(bakedAO, 0.02h), 1.8h), aoAmt)
                             * lerp(1.0h, specDepth, _CavityDarken)
                             * lerp(1.0h, gumSpecGate, isGum);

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

                // --- Anime / Toon Art Style ---
                if (SLOP_TOON_ON)
                {
                    half3 toonAlb = lerp(albedo, half3(0.94h, 0.92h, 0.89h), isEnamel * 0.45h);
                    toonAlb *= lerp(1.0h, 0.35h, pow(cavityDepth, 1.2h) * 0.85h) * lerp(1.0h, bakedAO, 0.45h);
                    half3 tCol = ToonLighting(toonAlb, Ngeo, V, input.positionWS, inputData.shadowCoord, inputData.normalizedScreenSpaceUV, 0.0h, 0.12h);
                    tCol = MixFog(tCol, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
                    outColor = half4(min(tCol, HALF_MAX), 1.0h);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
                    return;
                }

                half ssao = 1.0h;
            #if defined(_SCREEN_SPACE_OCCLUSION)
                ssao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV).indirectAmbientOcclusion;
            #endif

                // Per-tissue optical parameters:
                // - Enamel: glossy wet mineral sheen + soft wet saliva clearcoat
                // - Gums: velvety-moist satin mucosa (ZERO harsh mirror clearcoat -> never shiny plastic or white corner sparks!)
                // - Tongue: soft velvety dorsal center, gently moist margins
                half enamelSmooth = _EnamelSmoothness;
                half gumSmooth = _GumSmoothness * lerp(0.94h, 0.82h, smoothstep(0.20h, 0.70h, featGrad));
                half tongueSmooth = lerp(0.46h, 0.64h, featGrad);
                half smoothBase = saturate(enamelSmooth * isEnamel + gumSmooth * isGum + tongueSmooth * isTongue);
                half roughBase = max(1.0h - smoothBase, 0.06h);

                half coatRough = max(1.0h - _CoatSmoothness, 0.06h);
                // Clearcoat STRICTLY on tooth enamel only! Gums and tongue use soft satin dielectric specular only.
                half coatWeight = _CoatStrength * isEnamel;
                half f0 = isEnamel * 0.052h + isGum * 0.020h + isTongue * 0.020h;

                half sssStrength = _EnamelSSS * isEnamel + _GumSSS * (isGum + isTongue * 0.88h);
                half3 sssColor = lerp(half3(1.0h, 0.25h, 0.20h), half3(1.0h, 0.88h, 0.70h), isEnamel);

                half4 shadowMask = half4(1, 1, 1, 1);
                Light mainLight = GetMainLight(inputData.shadowCoord, input.positionWS, shadowMask);
                half3 color = EvalMouthLight(mainLight, N, Ncoat, V, albedo, isEnamel, incisalMask, sssStrength, sssColor, f0, roughBase, coatRough, coatWeight, directOcc, specOcc);

            #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                    color += EvalMouthLight(light, N, Ncoat, V, albedo, isEnamel, incisalMask, sssStrength, sssColor, f0, roughBase, coatRough, coatWeight, directOcc, specOcc);
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                    color += EvalMouthLight(light, N, Ncoat, V, albedo, isEnamel, incisalMask, sssStrength, sssColor, f0, roughBase, coatRough, coatWeight, directOcc, specOcc);
                LIGHT_LOOP_END
            #endif

                // Indirect ambient GI (attenuated by intraoral enclosure + upper-lip overhang + crevices + SSAO)
                half indirectOcc = creviceAO * lerp(1.0h, 0.08h, pow(cavityDepth, 1.20h) * _CavityDarken) * lipShadow * _OralAmbientScale * ssao;
                half3 giDiff = max(input.vertexSH, 0.0h) * albedo * indirectOcc;

                // Subtle wet environment reflection (enamel catches gentle life; gums stay soft satin with zero white glare)
                half3 R = reflect(-V, Ncoat);
                half ndv = saturate(dot(Ncoat, V));
                half envFres = f0 + (max(smoothBase, _CoatSmoothness * isEnamel) - f0) * pow(1.0h - ndv, 4.5h);
                half3 envSpec = GlossyEnvironmentReflection(R, input.positionWS, roughBase * lerp(1.0h, 0.65h, isEnamel), specOcc * ssao, inputData.normalizedScreenSpaceUV);
                color += giDiff + envSpec * envFres * _EnvSpecStrength * specOcc * lerp(0.12h, 1.0h, isEnamel);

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
            #include "Assets/CharacterCreator/Shaders/MouthInput.hlsl"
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
            #include "Assets/CharacterCreator/Shaders/MouthInput.hlsl"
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
            #include "Assets/CharacterCreator/Shaders/MouthInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }

        // Object motion vectors for TAA (SlopMotionVectors.hlsl)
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
            #include "Assets/CharacterCreator/Shaders/MouthInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/SlopMotionVectors.hlsl"
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
