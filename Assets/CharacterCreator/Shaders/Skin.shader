// SlopCreator/Skin: character skin for URP 17.5 (Unity 6.5).
// Tone comes from _SkinTone (set by CharacterAppearance), not from a baked skin color texture, so one
// body works for every skin tone. Also paints short scalp hair (fades, 360 waves, line-ups), facial
// hair (stubble -> short beard) and default underwear from baked UV masks.
Shader "SlopCreator/Skin"
{
    Properties
    {
        [HideInInspector] _Toon("Toon (art style, CharacterStyle)", Float) = 0
        [HideInInspector] _OutlineWidth("Outline Width (px at 1080p)", Float) = 0
        [HideInInspector] _OutlineColor("Outline Color (linear, a = widest mm)", Vector) = (0.02, 0.015, 0.015, 3)
        [HideInInspector] _ToonShade("Toon Shade (tint, a = edge softness)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ToonHead("Toon Head (world centre, radius)", Vector) = (0, 0, 0, 0)
        [Header(Maps)]
        [NoScaleOffset] _BaseMap("Skin Detail (tone-neutral, linear x0.5)", 2D) = "gray" {}
        [NoScaleOffset][Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 2)) = 1
        [NoScaleOffset] _MaskA("Mask A (lips, palms, oil, redness)", 2D) = "black" {}
        [NoScaleOffset] _MaskB("Mask B (mustache, chin, jaw, underwear bottom)", 2D) = "black" {}
        [NoScaleOffset] _MaskC("Mask C (scalp, fade, waves, underwear top)", 2D) = "black" {}
        [NoScaleOffset] _MaskD("Mask D (R = ambient occlusion)", 2D) = "white" {}
        [Normal] _PoreNormal("Skin Micro Normal (pores + skin lines, tiling)", 2D) = "bump" {}
        [Normal] _LipNormal("Lip Micro Normal (vertical lip lines, tiling)", 2D) = "bump" {}
        [Normal] _PalmNormal("Palm Micro Normal (palm lines + ridges, tiling)", 2D) = "bump" {}
        _SkinMicro("Skin Micro Mask (R cavity, G mottle, B blotch, A oil; tiling)", 2D) = "white" {}
        _HairNoise("Hair Noise (tiling)", 2D) = "gray" {}

        [Header(Tone)]
        _SkinTone("Skin Tone (linear)", Color) = (0.13, 0.065, 0.04, 1)
        _PalmTone("Palm Tone (linear)", Color) = (0.35, 0.2, 0.14, 1)
        _LipColor("Lip Multiplier", Color) = (0.85, 0.7, 0.72, 1)
        _LipUpper("Upper Lip (x Lip Multiplier)", Color) = (1, 1, 1, 1)
        _LipSeamV("Lip Seam (UV v, upper lip above)", Float) = 0.636
        _LipLiner("Lower Lip Border Darkening", Range(0, 1)) = 0
        _LipStrength("Lip Strength", Range(0, 1)) = 0.8
        _PalmStrength("Palm Strength", Range(0, 1)) = 0.85
        _DetailStrength("Detail Strength", Range(0, 2)) = 1
        _Redness("Redness", Range(0, 1)) = 0.3

        [Header(Surface)]
        _Smoothness("Smoothness", Range(0, 1)) = 0.24
        _SpecularScale("Specular Scale (skin F0 ~0.028 = 0.7)", Range(0, 1.5)) = 0.7
        _OilSmoothness("T-Zone Oil", Range(0, 0.5)) = 0.1
        _OilSpecStrength("Dual-Lobe Micro Oil Specular", Range(0, 1.5)) = 0.34
        _OilSpecSmoothness("Dual-Lobe Oil Smoothness", Range(0.4, 0.95)) = 0.74
        _LipGloss("Lip Moisture Gloss", Range(0, 1.5)) = 0.65
        _PoreScale("Micro Relief Tiling (fine)", Float) = 40
        _PoreStrength("Micro Relief Strength (fine)", Range(0, 2)) = 0.8
        _MicroScale("Micro Relief Tiling (coarse)", Float) = 9
        _MicroStrength("Micro Relief Strength (coarse)", Range(0, 2)) = 0.3
        _PoreFarFade("Fine Relief Fade With Distance", Range(0.05, 0.6)) = 0.33
        _Mottle("Tone Mottling", Range(0, 0.3)) = 0.07
        _MicroMottle("Micro Pigment Breakup", Range(0, 0.2)) = 0.06
        _Pigment("Regional Pigment (eyes, mouth, joints)", Range(0, 1)) = 1
        _OrbitalDepth("Under-Eye Orbital Depth", Range(0, 1)) = 0.35
        _Vascular("Cheek / Nose Vascular Warmth", Range(0, 1)) = 0.5
        _DryMatte("Dry Cheeks (matte)", Range(0, 1)) = 0.6
        _PoreDots("Visible Pores", Range(0, 1)) = 0.5
        _PoreOilBreakup("Pore-Broken T-Zone Oil", Range(0, 1)) = 0.7
        _AOStrength("Crease Occlusion", Range(0, 1)) = 1
        _SpecOcclusion("Specular Occlusion", Range(0, 1)) = 0.85
        _GrazingScale("Glancing Reflection", Range(0, 1)) = 0.28
        _SSSColor("Subsurface Color", Color) = (0.9, 0.35, 0.2, 1)
        _SSSWrap("Subsurface Wrap", Range(0, 1)) = 0.32
        _SSSStrength("Subsurface Strength", Range(0, 2)) = 0.55

        [Header(Scalp Hair)]
        _HairColor("Hair Color (linear)", Color) = (0.006, 0.005, 0.004, 1)
        _HairDensity("Density (0 = bald)", Range(0, 1)) = 0
        _HairEdge("Hairline Softness", Range(0.005, 0.2)) = 0.03
        _LineUp("Line-Up Sharpness & Corner", Range(0, 1)) = 0.6
        _HairlineShift("Hairline Height Shift", Range(-0.45, 0.45)) = 0
        _HairlineShape("Hairline Shape (0 natural, 1 straight, 2 rounded, 3 widows peak, 4 receding)", Float) = 0
        _FadeHeight("Fade Height", Range(0, 1)) = 0.35
        _FadeSoftness("Fade Softness", Range(0.01, 0.5)) = 0.15
        _FadeMin("Fade Bottom Density", Range(0, 1)) = 0
        _FadeShape("Fade Shape (0 even, 1 drop, 2 burst, 3 temple)", Float) = 0
        _HardPart("Hard Part (-1 left, 0 none, +1 right)", Float) = 0
        _HairDesign("Shaved Design (0 none, 1..4)", Float) = 0
        _WavesStrength("360 Waves", Range(0, 1)) = 0
        _WaveSwirl("720 Swirl / Wolf Waves", Range(0, 1)) = 0
        _HairTipColor("Painted Fade Dyed Top Color (linear)", Color) = (0, 0, 0, 0)
        _HairTipLength("Painted Fade Dyed Top Strength", Range(0, 1)) = 0
        _HairTiling("Hair Noise Tiling", Float) = 34
        _ScalpPart("Parted Scalp (braids, cornrows)", Range(0, 1)) = 0
        _ScalpSleek("Slicked Braid Bases", Range(0, 1)) = 0
        _PartLine("Centre Part", Range(0, 1)) = 0
        [NoScaleOffset] _MaskS("Scalp Geometry Mask (x, y, azimuth, z)", 2D) = "gray" {}
        [HideInInspector] _HasMaskS("Has Scalp Geometry Mask", Float) = 0
        [NoScaleOffset] _HairDesignMap("Shaved Fade Designs Atlas (2x2)", 2D) = "black" {}

        [Header(Facial Hair)]
        _BeardColor("Beard Color (linear)", Color) = (0.006, 0.005, 0.004, 1)
        _Mustache("Mustache", Range(0, 1)) = 0
        _ChinBeard("Chin / Goatee", Range(0, 1)) = 0
        _JawBeard("Jaw / Cheeks / Neck", Range(0, 1)) = 0
        _BeardDensity("Beard Density (stubble -> full)", Range(0, 1)) = 0
        _ShaveShadow("5 O'Clock Shaving Shadow", Range(0, 1)) = 0
        _BeardFeather("Beard Edge Feather", Range(0, 1)) = 0.35

        [Header(Underwear)]
        _UnderwearColor("Underwear Color (linear)", Color) = (0.02, 0.02, 0.022, 1)
        _UnderwearBottom("Bottom", Range(0, 1)) = 1
        _UnderwearTop("Top", Range(0, 1)) = 1
        [NoScaleOffset] _MaskU("Underwear Distance (legs, top, direction, waist)", 2D) = "black" {}
        [HideInInspector] _HasMaskU("Has Underwear Distance Mask", Float) = 0
        [HideInInspector] _WaistShape("Waistband Height Curve (mm)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WaistShape2("Waistband Height Curve 2 (mm)", Vector) = (0, 0, 0, 0)

        [Header(Decals and Clothing)]
        [NoScaleOffset] _DecalMap("Decals (skin multiplier x0.5)", 2D) = "gray" {}
        [NoScaleOffset] _DecalRelief("Decal Relief", 2D) = "gray" {}
        [HideInInspector] _DecalOn("Decals On", Float) = 0
        [HideInInspector] _DecalReliefOn("Decal Relief On", Float) = 0
        _DecalStrength("Decal Strength", Range(0, 1)) = 1
        [NoScaleOffset] _ZoneMap("Body Zones (clothing; G = detail scale)", 2D) = "black" {}
        [HideInInspector] _HasDetailScale("Zone Map Has Detail Scale", Float) = 0
        _BodyMottle("Body Tone Breakup (of the face's)", Range(0, 1)) = 0.12
        _BodySheen("Body Sheen (of the T-zone's)", Range(0, 1)) = 0
        [HideInInspector] _HiddenZones("Hidden Zones", Float) = 0
        [HideInInspector] _SkinCover("Skin Under Clothes Hidden (SkinCover)", Float) = 0
        [HideInInspector][NoScaleOffset] _SkinCoverMap("Skin Under Clothes (per vertex, SkinCover)", 2D) = "black" {}
        [HideInInspector] _SkinCoverShrink("Skin Under Clothes Moved In (m, SkinCover)", Float) = 0

        // kept for URP pass compatibility (shadow/depth passes)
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
            #pragma vertex SkinPassVertex
            #pragma fragment SkinPassFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Assets/CharacterCreator/Shaders/SkinForwardPass.hlsl"
            ENDHLSL
        }

        // anime style only (CharacterStyle): ink outline, the zones under clothing stay hidden like in every other pass
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkinOutlineVertex
            #pragma fragment SkinOutlineFragment
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Assets/CharacterCreator/Shaders/SkinInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/ToonOutline.hlsl"

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 texcoord   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                float fogCoord    : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            OutlineVaryings SkinOutlineVertex(OutlineAttributes input, uint vertexID : SV_VertexID)
            {
                OutlineVaryings o = (OutlineVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // no ink inside cavities: the back faces of nostrils, ear canals and the mouth's corners would draw black blobs
                half cavityAO = SAMPLE_TEXTURE2D_LOD(_MaskD, sampler_ZoneMap, input.texcoord, 2).r; // (the sampler this pass binds already: HideZones)
                input.positionOS.xyz = CoverShrink(input.positionOS.xyz, input.normalOS, vertexID);
                float4 cs = ToonOutlinePosition(TransformObjectToWorld(input.positionOS.xyz), TransformObjectToWorldNormal(input.normalOS),
                                                smoothstep(0.55, 0.85, cavityAO));
                o.fogCoord = ComputeFogFactor(cs.z);
                o.positionCS = HideSkin(cs, input.texcoord, vertexID);
                return o;
            }

            half4 SkinOutlineFragment(OutlineVaryings input) : SV_Target
            {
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkinShadowVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Assets/CharacterCreator/Shaders/SkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            Varyings SkinShadowVertex(Attributes input, uint vertexID : SV_VertexID)
            {
                input.positionOS.xyz = CoverShrink(input.positionOS.xyz, input.normalOS, vertexID);
                Varyings output = ShadowPassVertex(input);
                output.positionCS = HideSkin(output.positionCS, input.texcoord, vertexID);
                return output;
            }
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
            #pragma vertex SkinDepthVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/SkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            // URP's DepthOnly Attributes carry no normal, which SkinCover's shrink needs: the same vertex stage with one
            struct SkinDepthAttributes
            {
                float4 position : POSITION;
                float3 normal   : NORMAL;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings SkinDepthVertex(SkinDepthAttributes input, uint vertexID : SV_VertexID)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionOS = CoverShrink(input.position.xyz, input.normal, vertexID);
                output.positionCS = HideSkin(TransformObjectToHClip(positionOS), input.texcoord, vertexID);
                return output;
            }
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
            #pragma vertex SkinDepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/SkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            Varyings SkinDepthNormalsVertex(Attributes input, uint vertexID : SV_VertexID)
            {
                input.positionOS.xyz = CoverShrink(input.positionOS.xyz, input.normal, vertexID);
                Varyings output = DepthNormalsVertex(input);
                output.positionCS = HideSkin(output.positionCS, input.texcoord, vertexID);
                return output;
            }
            ENDHLSL
        }

        // Object motion vectors for TAA (2026-12-06, SlopMotionVectors.hlsl): the skin under a garment shrinks and hides exactly as
        // in the depth passes; last frame's position moves by the same shrink
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkinMotionVertex
            #pragma fragment SlopMotionFragment
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/SkinInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/SlopMotionVectors.hlsl"
            SlopMotionVaryings SkinMotionVertex(SlopMotionAttributes input, uint vertexID : SV_VertexID)
            {
                SlopMotionVaryings o = (SlopMotionVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 positionOS = CoverShrink(input.position.xyz, input.normal, vertexID);
                float3 previousOS = SlopPreviousOS(input.position.xyz, input.positionOld) + (positionOS - input.position.xyz);
                o.positionCS = HideSkin(TransformObjectToHClip(positionOS), input.texcoord, vertexID);
                SlopMotionFromObject(positionOS, previousOS, o.curCS, o.prevCS);
                return o;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
