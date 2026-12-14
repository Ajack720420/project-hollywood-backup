// SlopCreator/Cornea: crystal-clear wet tear-film & cornea shell for URP 17.5.
// GoE's cornea shell is almost flat over the iris (normals 0-11 degrees), so a key light's reflection landed under the upper
// lid and eyes had no catchlight. The shader gives it the dome of a real cornea (about 45 degrees at the limbus) instead.
// Produces razor-sharp direct-light catchlights + physical Fresnel HDRI reflections (softboxes, sky, neon)
// with zero milky haze over the iris or pupil. Reflections fade softly under the upper eyelid overhang.
Shader "SlopCreator/Cornea"
{
    Properties
    {
        [HideInInspector] _Toon("Toon", Float) = 0
        _Smoothness("Wet Smoothness", Range(0.7, 0.995)) = 0.985
        _F0("Cornea Fresnel F0", Range(0.01, 0.08)) = 0.026
        _DirectSpec("Direct Catchlight Strength", Range(0, 8)) = 1.35
        _EnvReflection("HDRI Reflection Strength", Range(0, 2)) = 0.72
        _LidFade("Upper Lid Reflection Mask", Range(0, 1)) = 0.78
        [Header(Catchlight Keying)]
        _CatchKeyLow("Catchlight Key Low (radiance)", Range(0, 4)) = 0.45
        _CatchKeyHigh("Catchlight Key High (radiance)", Range(0.1, 8)) = 1.6
        _DimReflection("Dim Surroundings Reflection", Range(0, 1)) = 0.14
        [Header(Corneal Dome)]
        // xy = cornea centre UV, z = UV radius of the limbus (6 mm), w = dome angle there (degrees)
        _CorneaLayout("Cornea Layout (cx, cy, limbusR, domeDeg)", Vector) = (0.2341, 0.7741, 0.0268, 45)
        _CatchSize("Catchlight Size (GGX alpha)", Range(0.003, 0.15)) = 0.045
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CorneaVertex
            #pragma fragment CorneaFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half _Smoothness;
            half _F0;
            half _DirectSpec;
            half _EnvReflection;
            half _LidFade;
            half _CatchKeyLow;
            half _CatchKeyHigh;
            half _DimReflection;
            float4 _CorneaLayout;
            half _CatchSize;
            half _Toon;             // anime style (CharacterStyle): the eye shader draws its own flat catchlight, this layer is off
            CBUFFER_END

            // 32-bit math on mobile targets too (Hollywood): a2 and the 1e-5 floors are below half's smallest normal
            #include "Assets/CharacterCreator/Shaders/FullPrecision.hlsl"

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
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD2;
            #endif
                half4 tangentWS   : TEXCOORD3;
                float2 uv         : TEXCOORD4;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings CorneaVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionWS = vp.positionWS;
                VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.normalWS = vn.normalWS;
                output.tangentWS = half4(vn.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = input.texcoord;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(vp);
            #endif
                output.positionCS = vp.positionCS;
                return output;
            }

            half GGXSpec(half3 N, half3 V, half3 L, half roughness, half F0, half spread)
            {
                half3 H = SafeNormalize(L + V);
                half NoH = saturate(dot(N, H));
                half NoV = max(dot(N, V), 1e-4h);
                half NoL = saturate(dot(N, L));
                half LoH = saturate(dot(L, H));
                half a = max(roughness * roughness, _CatchSize); // the key is a softbox, not a laser: a spot a pixel or two wide
                half a2 = a * a + spread * spread;
                half d = NoH * NoH * (a2 - 1.0h) + 1.0h;
                half D = a2 / max(PI * d * d, 1e-5);
                half k = (roughness + 1.0h);
                k = (k * k) * 0.125h;
                half Gv = NoV / (NoV * (1.0h - k) + k);
                half Gl = NoL / (NoL * (1.0h - k) + k);
                half F = F0 + (1.0h - F0) * pow(saturate(1.0h - LoH), 5.0h);
                return (D * Gv * Gl * F) / max(4.0h * NoV, 1e-4h);
            }

            half4 CorneaFragment(Varyings input) : SV_Target
            {
                if (_Toon > 0.5h) discard;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 N = NormalizeNormalPerPixel(input.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);

                // Attenuate reflection under upper eyelid overhang (top of the eyeball, from the mesh's own normal)
                half upperMask = 1.0h - smoothstep(0.18h, 0.58h, N.y) * _LidFade;

                // corneal dome: lean the normal outward from the pupil, growing to domeDeg at the limbus, then back to the
                // eyeball's own normal (the flat shell's normals already lean about 8 degrees just off the centre)
                float2 d2 = input.uv - _CorneaLayout.xy;
                half domeR = (half)(length(d2) / max(_CorneaLayout.z, 1e-4));
                half3 Tw = normalize(input.tangentWS.xyz);
                half3 Bw = input.tangentWS.w * cross(N, Tw);
                half3 outward = Tw * (half)d2.x + Bw * (half)d2.y;
                outward = outward / max(length(outward), 1e-5);
                half lean = radians(max(_CorneaLayout.w * domeR - 8.0h * smoothstep(0.0h, 0.4h, domeR), 0.0h))
                          * (1.0h - smoothstep(0.85h, 1.3h, domeR));
                N = normalize(N * cos(lean) + outward * sin(lean));

                half NoV = saturate(dot(N, V));
                half perceptualRoughness = 1.0h - _Smoothness;
                // the dome's normal turns about 0.13 rad per mm, so a far pixel covers many reflections at once: the catchlight
                // spreads (and dims) with the pixel's size instead of flaring up whole pixels of a distant eye
                half mmPerPixel = (half)(max(length(ddx(input.positionWS)), length(ddy(input.positionWS))) * 1000.0);
                half spread = min(0.065h * max(mmPerPixel - 0.4h, 0.0h), 0.6h);
                half envRoughness = max(perceptualRoughness, sqrt(spread));
                half fresnel = _F0 + (1.0h - _F0) * pow(saturate(1.0h - NoV), 5.0h);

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
                half4 shadowMask = half4(1, 1, 1, 1);

                // Direct specular catchlights
                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, shadowMask);
                half3 spec = mainLight.color * (mainLight.distanceAttenuation * lerp(1.0h, mainLight.shadowAttenuation, 0.5h))
                           * GGXSpec(N, V, mainLight.direction, perceptualRoughness, _F0, spread) * _DirectSpec;

            #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light light = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
                    spec += light.color * (light.distanceAttenuation * lerp(1.0h, light.shadowAttenuation, 0.5h))
                          * GGXSpec(N, V, light.direction, perceptualRoughness, _F0, spread) * _DirectSpec;
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
                    spec += light.color * (light.distanceAttenuation * lerp(1.0h, light.shadowAttenuation, 0.5h))
                          * GGXSpec(N, V, light.direction, perceptualRoughness, _F0, spread) * _DirectSpec;
                LIGHT_LOOP_END
            #endif

                // Crisp HDRI cubemap environment reflection (softboxes / sky / street neon), clamped against extreme unclipped peaks
                half3 R = reflect(-V, N);
                half3 env = GlossyEnvironmentReflection(R, inputData.positionWS, envRoughness, 1.0h,
                                                        inputData.normalizedScreenSpaceUV);
                env = min(env, 4.0h);
                // Catchlight keying: only the bright features of the environment (softboxes, windows, sky, neon) reflect
                // as crisp catchlights; the dim surroundings stay a faint dark mirror. A broad gray reflection over the
                // whole cornea is the milky wash that makes CG eyes look like glass marbles.
                half envPeak = max(env.r, max(env.g, env.b));
                half catchKey = smoothstep(_CatchKeyLow, _CatchKeyHigh, envPeak);
                half3 refl = env * fresnel * _EnvReflection * lerp(_DimReflection, 1.9h, catchKey);

                // the tear film on the white of the eye is thinner and broken up: weaker, softer glints than on the dome
                half onDome = 1.0h - smoothstep(0.95h, 1.35h, domeR);
                half3 total = (spec * lerp(0.22h, 1.0h, onDome) + refl * lerp(0.6h, 1.0h, onDome)) * upperMask;
                // Pure additive optical reflection (alpha = 0 leaves underlying iris/pupil 100% crisp!)
                return half4(min(total, HALF_MAX), 0.0h);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
