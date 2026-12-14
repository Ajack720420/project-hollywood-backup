// SlopCreator/Hair: hair for URP 17.5. Strand tubes (braids, locs, twists), alpha-tested cards
// (ponytails, fuzz) and fur shells (afro puffs). Color comes from _HairColor (per character).
Shader "SlopCreator/Hair"
{
    Properties
    {
        [HideInInspector] _Toon("Toon (art style, CharacterStyle)", Float) = 0
        [HideInInspector] _OutlineWidth("Outline Width (px at 1080p)", Float) = 0
        [HideInInspector] _OutlineColor("Outline Color (linear, a = widest mm)", Vector) = (0.02, 0.015, 0.015, 3)
        [HideInInspector] _ToonShade("Toon Shade (tint, a = edge softness)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ToonHead("Toon Head (world centre, radius)", Vector) = (0, 0, 0, 0)
        _BaseMap("Hair Texture (gray RGB, alpha = coverage)", 2D) = "white" {}
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 2)) = 1
        _HairColor("Hair Color (linear)", Color) = (0.012, 0.009, 0.007, 1)
        _TipColor("Dyed Tip Color (linear)", Color) = (0, 0, 0, 0)
        _TipLength("Dyed Tip Length", Range(0, 1)) = 0
        [HideInInspector] _AllowTipDye("Allow Dyed Tips (strands/tufts)", Float) = 1
        _ColorBoost("Texture -> Albedo Boost", Range(0.5, 4)) = 1.8
        _TexMean("Texture Average (measured)", Range(0.05, 1)) = 0.6
        _LightMatch("Light Hair: Match The Chosen Color", Range(0, 1)) = 1
        _LightContrast("Light Hair: Texture Contrast", Range(0, 2)) = 0.6
        _RootDarken("Root Darken", Range(0, 1)) = 0.35
        _TipLighten("Tip Lighten", Range(0, 1)) = 0.1
        _StrandVariation("Per-Strand Variation", Range(0, 1)) = 0.35

        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clip (cards, fuzz, shells)", Float) = 0
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.4
        _EdgeSoftness("Edge Feather (pixels)", Range(0.5, 4)) = 1
        _ShellStep("Shell Cutoff Step", Range(0, 1)) = 0
        _ShellAO("Shell Self-Shadowing", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2

        _SpecShift1("Primary Shift", Range(-1, 1)) = -0.08
        _SpecShift2("Secondary Shift", Range(-1, 1)) = 0.12
        _SpecExp1("Primary Exponent", Range(1, 400)) = 90
        _SpecExp2("Secondary Exponent", Range(1, 400)) = 24
        _SpecStrength1("Primary Strength", Range(0, 2)) = 0.25
        _SpecStrength2("Secondary Strength", Range(0, 2)) = 0.35
        _ShiftNoise("Highlight Break-up (texture)", Range(0, 1)) = 0.3
        _SpecBreakup("Fine Hair Glints (no sheen)", Range(0, 1)) = 0
        _AmbientSheen("Ambient Sheen (scattered)", Range(0, 0.12)) = 0.02
        _FlowTilt("Fiber Tilt (opaque cores, from texture alpha)", Range(-1.6, 1.6)) = 0
        _Wrap("Diffuse Wrap", Range(0, 1)) = 0.3

        [Header(Alpha Blended Cards)]
        [Toggle(_HAIR_BLEND)] _HairBlend("Alpha Blend (brows, lashes, laid edges)", Float) = 0
        _BlendGain("Blend Coverage Gain", Range(0.5, 3)) = 1.4
        _TipFade("Blend Tip Fade", Range(0, 1)) = 0.3
        [Header(Blended Shells)]
        [Toggle(_SHELL_BLEND)] _ShellBlend("Blend Shells (beards)", Float) = 0
        _ShellBase("Shell Level At Skin (vertex R)", Range(0, 1)) = 0.94
        _ShellSpan("Shell Level Drop To Tip", Range(0, 1)) = 0.78
        _ShellCount("Shells In The Mesh", Float) = 10
        [HideInInspector] _HatClip("Hat Clip Plane (bind pose)", Vector) = (0, 1, 0, 100)
        [HideInInspector] _HatClipOn("Hat Clip", Float) = 0
        [HideInInspector] _HeadX("Head Body +X In Hair Mesh", Vector) = (1, 0, 0, 0)
        [HideInInspector] _HeadY("Head Body +Y In Hair Mesh", Vector) = (0, 1, 0, 0)
        [HideInInspector] _HeadZ("Head Body +Z In Hair Mesh", Vector) = (0, 0, 1, 0)
        [HideInInspector] _HeadCurX("Current Head +X In Hair OS", Vector) = (1, 0, 0, 0)
        [HideInInspector] _HeadCurY("Current Head +Y In Hair OS", Vector) = (0, 1, 0, 0)
        [HideInInspector] _HeadCurZ("Current Head +Z In Hair OS", Vector) = (0, 0, 1, 0)
        [HideInInspector] _HatCenter("Hat Rim Centre (head frame) + Cut Lift", Vector) = (0, 0, 0, 0.016)
        [HideInInspector] _HatTuck("Hat Rim Tuck (rx, rz, band, on)", Vector) = (0.08, 0.09, 0.095, 0)
        [HideInInspector] _GlassesArm("Glasses Arm Front (outerX, y, z, lensFrontZ)", Vector) = (0.08, 0.09, 0.08, 0.11)
        [HideInInspector] _GlassesCrest("Glasses Arm Back (outerX, y, z, frameX)", Vector) = (0.08, 0.09, 0.0, 0.08)
        [HideInInspector] _GlassesMode("Glasses Hair Fit (on, mode, lensH, lensY)", Vector) = (0, 0, 0.025, 0.09)
        [HideInInspector] _HatRim0("Hat Rim Height Sectors 0-3", Vector) = (1, 1, 1, 1)
        [HideInInspector] _HatRim1("Hat Rim Height Sectors 4-7", Vector) = (1, 1, 1, 1)
        [HideInInspector] _HatRim2("Hat Rim Height Sectors 8-11", Vector) = (1, 1, 1, 1)
        [HideInInspector] _HatRim3("Hat Rim Height Sectors 12-15", Vector) = (1, 1, 1, 1)
        [HideInInspector] _HatSweep("Hair Swept Back Under Hat (durag)", Float) = 0
        [HideInInspector][NoScaleOffset] _PhotoBeardMap("Photo Beard (G coverage, B length)", 2D) = "black" {}
        [HideInInspector] _SrcBlend("Src Blend", Float) = 1
        [HideInInspector] _DstBlend("Dst Blend", Float) = 0
        [HideInInspector] _ZWriteMode("ZWrite", Float) = 1
        [HideInInspector] _AlphaToMask("Alpha To Coverage", Float) = 1

        [HideInInspector] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            ZWrite [_ZWriteMode]
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairPassVertex
            #pragma fragment HairPassFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _HAIR_BLEND
            #pragma shader_feature_local _SHELL_BLEND
            #pragma multi_compile_local _ _PHOTO_BEARD
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/HairForwardPass.hlsl"
            ENDHLSL
        }

        // anime style only (CharacterStyle): ink outline round solid hair (braids, locs, twists, afro cores). Cards, fur shells,
        // brows, lashes and beards get none (a line round every card is black fuzz). Hats and glasses move and cut it like the hair.
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairOutlineVertex
            #pragma fragment HairOutlineFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _HAIR_BLEND
            #pragma shader_feature_local _SHELL_BLEND
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Assets/CharacterCreator/Shaders/HairInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/ToonOutline.hlsl"

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float3 bindPos    : TEXCOORD4;
                half4 color       : COLOR;      // G = root -> tip (the sway)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                float fogCoord    : TEXCOORD0;
                float hat         : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            OutlineVaryings HairOutlineVertex(OutlineAttributes input)
            {
                OutlineVaryings o = (OutlineVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            #if defined(_ALPHATEST_ON) || defined(_HAIR_BLEND) || defined(_SHELL_BLEND)
                o.positionCS = SLOP_NO_VERTEX;
            #else
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz) + HairAccessoryOffsetWS(input.bindPos);
                positionWS += HairSwayWS(positionWS, input.color.g, input.color.b);
                o.positionCS = ToonOutlinePosition(positionWS, TransformObjectToWorldNormal(input.normalOS));
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                o.hat = HatSide(input.bindPos);
            #endif
                return o;
            }

            half4 HairOutlineFragment(OutlineVaryings input) : SV_Target
            {
                clip(-input.hat);
                return ToonOutlineColor(input.fogCoord);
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairDepthVertex
            #pragma fragment HairShadowFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_vertex _SHELL_BLEND
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define SLOP_HAIR_SHADOW_PASS
            #include "Assets/CharacterCreator/Shaders/HairDepthPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairDepthVertex
            #pragma fragment HairDepthOnlyFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/HairDepthPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairDepthVertex
            #pragma fragment HairDepthNormalsFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/HairDepthPass.hlsl"
            ENDHLSL
        }

        // Object motion vectors for TAA (2026-12-06, SlopMotionVectors.hlsl; HairDepthPass.hlsl HairMotionVertex)
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairMotionVertex
            #pragma fragment HairMotionFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #define SLOP_HAIR_MOTION_PASS
            #include "Assets/CharacterCreator/Shaders/HairDepthPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
