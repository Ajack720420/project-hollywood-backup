// SlopCreator/EyeTear: wet tear-line meniscus & inner caruncle shader for M_EyeCorner in URP 17.5.
// Replaces the legacy Caucasian skin texture strip that caused pink aliased rims on dark skin.
// Renders a subtle, moist waterline glint + soft dark-skin-compatible rose-brown caruncle translucency.
Shader "SlopCreator/EyeTear"
{
    Properties
    {
        [HideInInspector] _Toon("Toon", Float) = 0
        _BaseColor("Tear Tint (linear)", Color) = (0.16, 0.055, 0.05, 0.16)
        _Smoothness("Wet Smoothness", Range(0.7, 0.99)) = 0.96
        _F0("Wet Fresnel F0", Range(0.01, 0.08)) = 0.032
        _SpecStrength("Specular Glint", Range(0, 2)) = 1.0
        _EnvStrength("Environment Glint", Range(0, 1.5)) = 0.45
        _PocketDepth("Caruncle / Corner Pocket Depth", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TearVertex
            #pragma fragment TearFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Smoothness;
            half _F0;
            half _SpecStrength;
            half _EnvStrength;
            half _PocketDepth;
            half _Toon;             // anime style (CharacterStyle): the eye shader draws its own flat catchlight, this layer is off
            CBUFFER_END

            // 32-bit math on mobile targets too (Hollywood): a2 (1.6e-5) and the 1e-5 floor are below half's smallest normal
            #include "Assets/CharacterCreator/Shaders/FullPrecision.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half3 vertexSH    : TEXCOORD2;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings TearVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionWS = vp.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.vertexSH = SampleSH(output.normalWS);
                output.positionCS = vp.positionCS;
                return output;
            }

            half4 TearFragment(Varyings input) : SV_Target
            {
                if (_Toon > 0.5h) discard;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 N = NormalizeNormalPerPixel(input.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half NoV = saturate(dot(N, V));

                // Softly fade the edges so the meniscus never reads as a hard pixelated strip
                half edgeFade = smoothstep(0.04h, 0.40h, NoV);
                half perceptualRoughness = 1.0h - _Smoothness;
                half a = max(perceptualRoughness * perceptualRoughness, 0.004h);
                half a2 = a * a;
                half fresnel = _F0 + (1.0h - _F0) * pow(1.0h - NoV, 5.0h);

                Light mainLight = GetMainLight();
                half3 H = SafeNormalize(mainLight.direction + V);
                half NoH = saturate(dot(N, H));
                half d = NoH * NoH * (a2 - 1.0h) + 1.0h;
                half D = a2 / max(PI * d * d, 1e-5);
                // the meniscus is a thin concave wet wedge on the lid margin: a crisp glint line, not a broad sheen
                half3 spec = mainLight.color * (min(D, 400.0h) * fresnel * 0.25h * _SpecStrength) * saturate(dot(N, mainLight.direction) * 2.0h + 0.3h);

                half3 R = reflect(-V, N);
                half3 env = GlossyEnvironmentReflection(R, input.positionWS, perceptualRoughness, 1.0h,
                                                        GetNormalizedScreenSpaceUV(input.positionCS));
                // only bright features of the surroundings glint along the waterline (same keying as the cornea)
                half envPeak = max(env.r, max(env.g, env.b));
                half3 refl = env * fresnel * _EnvStrength * lerp(0.25h, 1.6h, smoothstep(0.4h, 1.5h, envPeak));

                // The corner pocket (caruncle, the fold where the lids meet the eyeball) faces away from the view: it
                // gets a deeper, warmer rose-brown shade there, so the corners read as wet depth, not as flat skin.
                half pocket = (1.0h - smoothstep(0.12h, 0.65h, NoV)) * _PocketDepth;
                half alpha = saturate(_BaseColor.a * (1.0h + 2.2h * pocket)) * edgeFade;
                half3 tint = _BaseColor.rgb * lerp(1.0h, 0.55h, pocket);
                half3 diff = tint * (mainLight.color * saturate(dot(N, mainLight.direction)) + input.vertexSH) * alpha;
                // the strip is a fraction of a millimetre wide: once a pixel is bigger than it, its glint must not light the pixel
                float mmPerPixel = max(length(ddx(input.positionWS)), length(ddy(input.positionWS))) * 1000.0;
                half glint = (half)(1.0 / (1.0 + mmPerPixel * mmPerPixel * 1.5));
                half3 total = diff + (spec + refl) * (edgeFade * glint);
                return half4(min(total, HALF_MAX), alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
