// SlopCreator/Cloth: AAA PBR fabric shader for URP 17.5 (Unity 6.5).
// Supports physical-scale tileable weave Detail/Normal/Roughness maps, macro wash breakup,
// vertex-color garment construction (Fold AO, Seam/Topstitch Relief, Crest Wear, Rib Knit),
// Charlie microfiber grazing fuzz sheen, soft multi-scatter fabric wrap, and anisotropic silk/nylon highlights.
Shader "SlopCreator/Cloth"
{
    Properties
    {
        [HideInInspector] _Toon("Toon (art style, CharacterStyle)", Float) = 0
        [HideInInspector] _OutlineWidth("Outline Width (px at 1080p)", Float) = 0
        [HideInInspector] _OutlineColor("Outline Color (linear, a = widest mm)", Vector) = (0.02, 0.015, 0.015, 3)
        [HideInInspector] _ToonShade("Toon Shade (tint, a = edge softness)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ToonHead("Toon Head (world centre, radius)", Vector) = (0, 0, 0, 0)
        [Header(Fabric Maps)]
        _BaseColor("Base Color (linear via MPB)", Color) = (0.85, 0.85, 0.85, 1)
        [NoScaleOffset] _BaseMap("Fabric Detail (tone-neutral x0.5)", 2D) = "gray" {}
        [NoScaleOffset] _BrandMap("Printed brand art", 2D) = "white" {}
        [HideInInspector] _PrintMode("Print mode", Float) = 0
        [HideInInspector] _PrintAspect("Print width / height", Float) = 1
        [NoScaleOffset][Normal] _BumpMap("Fabric Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 2.5)) = 1.0
        [NoScaleOffset] _RoughnessMap("Fabric Roughness Map (linear)", 2D) = "white" {}

        [Header(Weave Scale and Surface)]
        _TileScale("Repeats Per Meter (100 / tileSizeCm)", Float) = 12.5
        _DetailStrength("Weave Detail Strength", Range(0, 2.5)) = 1.0
        _RoughnessScale("Roughness Scale", Range(0.2, 1.5)) = 1.0
        _BaseRoughness("Base Roughness", Range(0.1, 1.0)) = 0.85
        _Metallic("Metallic", Range(0, 1)) = 0.0
        _SpecularScale("Specular F0 Scale", Range(0, 1.5)) = 0.65
        _MacroVariation("Macro Wash / Slub Breakup", Range(0, 0.35)) = 0.08
        _WeftWhite("Two-Tone Yarn (pale weft, denim)", Range(0, 1)) = 0

        [Header(Microfiber Sheen and Cloth BRDF)]
        _Sheen("Charlie Microfiber Sheen", Range(0, 1.5)) = 0.25
        _SheenRoughness("Sheen Roughness", Range(0.15, 0.9)) = 0.55
        _SheenTint("Sheen Dye Tint", Range(0, 1)) = 0.45
        _ClothWrap("Multi-Scatter Cloth Wrap", Range(0, 0.45)) = 0.14
        _AnisoStrength("Anisotropic Weave Specular", Range(0, 1)) = 0.0

        [Header(Baked Construction Vertex Color)]
        _FoldAOStrength("Fold and Seam Cavity AO (Col.r)", Range(0, 1.5)) = 1.0
        _SeamStrength("Seam Groove and Topstitch Relief (Col.g)", Range(0, 1.5)) = 1.0
        _WearStrength("Crest Edge Wear / Wash Fade (Col.b)", Range(0, 1.5)) = 0.35
        _RibStrength("2x2 Rib Knit Trim Relief (Col.a)", Range(0, 1.5)) = 1.0

        [HideInInspector] _Cutoff("Cutoff", Range(0, 1)) = 0.5
        // sock styles (CharacterOutfit, 2026-11-28): stripe colour (linear, a = on) and the sock's top edge in UV v (metres)
        [HideInInspector] _SockStripe("Sock Stripe", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SockTopV("Sock Top V", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off   // both sides (2026-11-28): a fold the skinning flips over shows as cloth, not a hole; openings show the inside
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClothPassVertex
            #pragma fragment ClothPassFragment
            #pragma multi_compile_vertex _ SLOP_KEEP_OUT   // runtime keep-out (ClothKeepOut): buffers in the vertex stage
            #pragma target 4.5 SLOP_KEEP_OUT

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

            #include "Assets/CharacterCreator/Shaders/ClothForwardPass.hlsl"
            ENDHLSL
        }

        // anime style only (CharacterStyle): ink outline
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClothOutlineVertex
            #pragma fragment ClothOutlineFragment
            #pragma multi_compile_vertex _ SLOP_KEEP_OUT   // runtime keep-out (ClothKeepOut): buffers in the vertex stage
            #pragma target 4.5 SLOP_KEEP_OUT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Assets/CharacterCreator/Shaders/ClothInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/ToonOutline.hlsl"

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                float fogCoord    : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            OutlineVaryings ClothOutlineVertex(OutlineAttributes input, uint vertexID : SV_VertexID)
            {
                OutlineVaryings o = (OutlineVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                input.positionOS.xyz = ClothKeepOut(input.positionOS.xyz, vertexID);
                o.positionCS = ToonOutlinePosition(TransformObjectToWorld(input.positionOS.xyz), TransformObjectToWorldNormal(input.normalOS));
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 ClothOutlineFragment(OutlineVaryings input) : SV_Target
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
            Cull Off   // both sides (2026-11-28): a fold the skinning flips over shows as cloth, not a hole; openings show the inside

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClothShadowVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ SLOP_KEEP_OUT   // runtime keep-out (ClothKeepOut): buffers in the vertex stage
            #pragma target 4.5 SLOP_KEEP_OUT
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Assets/CharacterCreator/Shaders/ClothInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            Varyings ClothShadowVertex(Attributes input, uint vertexID : SV_VertexID)
            {
                input.positionOS.xyz = ClothKeepOut(input.positionOS.xyz, vertexID);
                return ShadowPassVertex(input);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off   // both sides (2026-11-28): a fold the skinning flips over shows as cloth, not a hole; openings show the inside

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClothDepthVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_vertex _ SLOP_KEEP_OUT   // runtime keep-out (ClothKeepOut): buffers in the vertex stage
            #pragma target 4.5 SLOP_KEEP_OUT
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/ClothInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            Varyings ClothDepthVertex(Attributes input, uint vertexID : SV_VertexID)
            {
                input.position.xyz = ClothKeepOut(input.position.xyz, vertexID);
                return DepthOnlyVertex(input);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off   // both sides (2026-11-28): a fold the skinning flips over shows as cloth, not a hole; openings show the inside

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClothDepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_vertex _ SLOP_KEEP_OUT   // runtime keep-out (ClothKeepOut): buffers in the vertex stage
            #pragma target 4.5 SLOP_KEEP_OUT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/ClothInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            Varyings ClothDepthNormalsVertex(Attributes input, uint vertexID : SV_VertexID)
            {
                input.positionOS.xyz = ClothKeepOut(input.positionOS.xyz, vertexID);
                return DepthNormalsVertex(input);
            }
            ENDHLSL
        }

        // Object motion vectors for TAA (2026-12-06, SlopMotionVectors.hlsl): the keep-out moves the cloth as in the depth passes
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull Off   // both sides, as the depth passes

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClothMotionVertex
            #pragma fragment SlopMotionFragment
            #pragma multi_compile_vertex _ SLOP_KEEP_OUT   // runtime keep-out (ClothKeepOut): buffers in the vertex stage
            #pragma target 4.5 SLOP_KEEP_OUT
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/ClothInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/SlopMotionVectors.hlsl"
            SlopMotionVaryings ClothMotionVertex(SlopMotionAttributes input, uint vertexID : SV_VertexID)
            {
                SlopMotionVaryings o = (SlopMotionVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 positionOS = ClothKeepOut(input.position.xyz, vertexID);
                float3 previousOS = SlopPreviousOS(input.position.xyz, input.positionOld) + (positionOS - input.position.xyz);
                o.positionCS = TransformObjectToHClip(positionOS);
                SlopMotionFromObject(positionOS, previousOS, o.curCS, o.prevCS);
                return o;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
