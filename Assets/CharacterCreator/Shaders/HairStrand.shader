// SlopCreator/HairStrand: GPU individual-strand hair shader for URP 17.5.
// Supports both opaque Alpha-To-Coverage primary strands (cards replacement, 3-strand braided plaits,
// 2-strand twists, coiled locs, 4C afro coils) and smooth alpha-blended gossamer flyaways & skin-conforming
// laid edges / baby hairs via _STRAND_BLEND.
Shader "SlopCreator/HairStrand"
{
    Properties
    {
        [HideInInspector] _Toon("Toon (art style, CharacterStyle)", Float) = 0
        [HideInInspector] _OutlineWidth("Outline Width", Float) = 0
        [HideInInspector] _OutlineColor("Outline Color", Vector) = (0.02, 0.015, 0.015, 3)
        [HideInInspector] _ToonShade("Toon Shade", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ToonHead("Toon Head", Vector) = (0, 0, 0, 0)

        _HairColor("Hair Color (linear)", Color) = (0.012, 0.009, 0.007, 1)
        _TipColor("Dyed Tip Color (linear)", Color) = (0, 0, 0, 0)
        _TipLength("Dyed Tip Length", Range(0, 1)) = 0
        _AllowTipDye("Allow Dyed Tips", Float) = 1
        _RootDarken("Root Darken", Range(0, 1)) = 0.28
        _TipLighten("Tip Lighten", Range(0, 1)) = 0.10
        _StrandVariation("Per-Strand Melanin Variation", Range(0, 1)) = 0.34

        _SpecShift1("Primary Cuticle Shift", Range(-1, 1)) = -0.07
        _SpecShift2("Secondary Internal Shift", Range(-1, 1)) = 0.11
        _SpecExp1("Primary Specular Exponent", Range(1, 300)) = 88
        _SpecExp2("Secondary Specular Exponent", Range(1, 200)) = 24
        _SpecStrength1("Primary Specular Strength", Range(0, 2)) = 0.28
        _SpecStrength2("Secondary Specular Strength", Range(0, 2)) = 0.34
        _Translucency("Backlit TT Translucency", Range(0, 2)) = 0.55
        _AmbientSheen("Ambient Cuticle Sheen", Range(0, 0.12)) = 0.024
        _Wrap("Diffuse Wrap", Range(0, 1)) = 0.32
        _WidthScale("Strand Width Scale", Range(0.25, 3)) = 1.0
        _AlphaBoost("Coverage Boost", Range(0.25, 2.5)) = 1.0

        [Toggle(_STRAND_BLEND)] _StrandBlend("Alpha Blend (flyaways & laid edges)", Float) = 0
        [HideInInspector] _GuideNodesPerStrand("Guide Nodes Per Strand", Float) = 16
        [HideInInspector] _StaticNodesPerStrand("Static Nodes Per Strand", Float) = 6
        [HideInInspector] _HatClipOn("Hat Clip On", Float) = 0
        [HideInInspector] _HatCenter("Hat Rim Center + Cut Lift", Vector) = (0, 0, 0, 0.014)
        [HideInInspector] _HatRim0("Hat Rim 0-3", Vector) = (1, 1, 1, 1)
        [HideInInspector] _HatRim1("Hat Rim 4-7", Vector) = (1, 1, 1, 1)
        [HideInInspector] _HatRim2("Hat Rim 8-11", Vector) = (1, 1, 1, 1)
        [HideInInspector] _HatRim3("Hat Rim 12-15", Vector) = (1, 1, 1, 1)

        [HideInInspector] _SrcBlend("Src Blend", Float) = 1
        [HideInInspector] _DstBlend("Dst Blend", Float) = 0
        [HideInInspector] _ZWriteMode("ZWrite", Float) = 1
        [HideInInspector] _AlphaToMask("Alpha To Coverage", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            ZWrite [_ZWriteMode]
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HairStrandForwardVertex
            #pragma fragment HairStrandForwardFragment
            #pragma shader_feature_local _STRAND_BLEND
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/HairStrandPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HairStrandDepthVertex
            #pragma fragment HairStrandShadowFragment
            #pragma shader_feature_local _STRAND_BLEND
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define SLOP_STRAND_DEPTH_PASS
            #define SLOP_STRAND_SHADOW_PASS
            #include "Assets/CharacterCreator/Shaders/HairStrandPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HairStrandDepthVertex
            #pragma fragment HairStrandDepthOnlyFragment
            #pragma shader_feature_local _STRAND_BLEND
            #pragma multi_compile_instancing
            #define SLOP_STRAND_DEPTH_PASS
            #include "Assets/CharacterCreator/Shaders/HairStrandPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HairStrandDepthVertex
            #pragma fragment HairStrandDepthNormalsFragment
            #pragma shader_feature_local _STRAND_BLEND
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #define SLOP_STRAND_DEPTH_PASS
            #include "Assets/CharacterCreator/Shaders/HairStrandPass.hlsl"
            ENDHLSL
        }

        // Object motion vectors for TAA (2026-12-06, work/motion_vectors): each strand moves with its guide (HairStrandPass.hlsl)
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HairStrandMotionVertex
            #pragma fragment HairStrandMotionFragment
            #pragma shader_feature_local _STRAND_BLEND
            #pragma multi_compile_instancing
            #define SLOP_STRAND_DEPTH_PASS
            #define SLOP_STRAND_MOTION_PASS
            #include "Assets/CharacterCreator/Shaders/HairStrandPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
