// Faceted gemstones (M_Cloth_Diamond; ClothMaterials.cs picks this shader). The cloth shader drew diamonds as white beads: a stone
// is mostly light coming BACK out of it (brilliance), split into colors (fire), plus tiny bright flashes of the lights off single
// facets (scintillation). Per pixel: the facet normal from screen derivatives (sharp facets on any mesh), a Fresnel reflection
// (n = 2.42), the environment seen through the crown after a bounce off a pseudo-random pavilion facet (per facet, per color
// channel: fire), and glints of the main and additional lights off each facet's own jittered normal, so facets light up one by
// one as the stone or the camera moves. Opaque; the stones sit in metal.
Shader "SlopCreator/Gem"
{
    Properties
    {
        _BaseColor ("Body color (linear in shader)", Color) = (0.97, 0.98, 1.0, 1)
        [HideInInspector] _BaseMap ("Unused (depth passes)", 2D) = "white" {}
        [HideInInspector] _Cutoff ("Unused", Range(0, 1)) = 0.5
        _Brilliance ("Brilliance", Range(0, 2)) = 1.15
        _Fire ("Fire (dispersion)", Range(0, 1)) = 0.55
        _Sparkle ("Sparkle", Range(0, 80)) = 30
        _SparkleSharpness ("Sparkle sharpness", Range(50, 3000)) = 900
        _FacetJitter ("Facet jitter", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include "Assets/CharacterCreator/Shaders/GemInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                return o;
            }

            float Hash31(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half3 Hue(half h)
            {
                half3 c = saturate(abs(frac(h + half3(0.0h, 0.6667h, 0.3333h)) * 6.0h - 3.0h) - 1.0h);
                return c;
            }

            // a light's flash off one facet: each facet has its own jittered normal, so only a few catch the light at a time
            half3 Glint(Light light, float3 Nj, float3 V, half3 fireCol)
            {
                half atten = light.shadowAttenuation * light.distanceAttenuation;
                float3 H = SafeNormalize(light.direction + V);
                half g = pow(saturate(dot(Nj, H)), _SparkleSharpness) * saturate(dot(Nj, light.direction) * 4.0h);
                return light.color * atten * g * _Sparkle * lerp(half3(1, 1, 1), fireCol, _Fire * 0.8h);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // the facet's own flat normal, facing the viewer's side of the surface
                float3 Nf = cross(ddy(i.positionWS), ddx(i.positionWS));
                // edge-on or sub-pixel facets have no area in screen space: take the vertex normal instead of normalize(0) = NaN
                Nf = dot(Nf, Nf) > 1e-24 ? Nf * rsqrt(dot(Nf, Nf)) : normalize(i.normalWS);
                if (dot(Nf, i.normalWS) < 0.0) Nf = -Nf;
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                if (dot(Nf, V) < 0.0) Nf = normalize(Nf - 2.0 * dot(Nf, V) * V);

                // a value per facet: its normal in the piece's own space, quantised (steady while the piece moves rigidly)
                float3 nOS = cross(ddy(i.positionOS), ddx(i.positionOS));
                nOS = dot(nOS, nOS) > 1e-24 ? nOS * rsqrt(dot(nOS, nOS)) : float3(0, 0, 1);
                float h = Hash31(floor(nOS * 9.0 + 0.5) + 17.0);
                float h2 = frac(h * 7.137 + 0.31);
                float h3 = frac(h * 3.711 + 0.77);
                float3 jitter = float3(h - 0.5, h2 - 0.5, h3 - 0.5) * 2.0;

                half NdotV = saturate(dot(Nf, V));
                half F = 0.17h + 0.83h * pow(saturate(1.0h - NdotV), 5.0h);   // diamond: n = 2.42, F0 = 0.17

                // outside reflection of the surroundings (the position / screen overload: reflection probes, their blending and box
                // projection, Forward+'s probe atlas; the 3-argument one only sees the sky)
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 outside = GlossyEnvironmentReflection(reflect(-V, Nf), i.positionWS, 0.02h, 1.0h, suv);

                // brilliance + fire: into the stone, off a pavilion facet, out again in a direction that depends on the facet,
                // a little differently for each color
                float3 inDir = refract(-V, Nf, 1.0 / 2.42);
                float3 back = normalize(-Nf + jitter * _FacetJitter * 1.6);
                float3 outDir = reflect(inDir, back);
                float3 side = normalize(cross(outDir, Nf + float3(0.001, 0.0, 0.0)));
                half3 inside;
                inside.r = GlossyEnvironmentReflection(normalize(outDir - side * 0.10 * _Fire), i.positionWS, 0.03h, 1.0h, suv).r;
                inside.g = GlossyEnvironmentReflection(normalize(outDir), i.positionWS, 0.03h, 1.0h, suv).g;
                inside.b = GlossyEnvironmentReflection(normalize(outDir + side * 0.10 * _Fire), i.positionWS, 0.03h, 1.0h, suv).b;
                // a real stone returns a lot of the light that falls on it: lift the dim parts of the environment
                inside = inside * (1.0h + 0.6h * h2) + SampleSH(outDir) * 0.35h;

                half3 fireCol = Hue((half)h3);
                float3 Nj = normalize(Nf + jitter * _FacetJitter * 0.55);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 glints = Glint(mainLight, Nj, V, fireCol);
                // the main light seen through the stone: a soft colored flash from the pavilion
                half throughL = pow(saturate(dot(normalize(outDir), mainLight.direction)), 24.0h) * mainLight.shadowAttenuation;
                half3 lightInside = mainLight.color * throughL * 1.5h * lerp(half3(1, 1, 1), fireCol, _Fire);

            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = Nf;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light light = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    glints += Glint(light, Nj, V, fireCol);
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    glints += Glint(light, Nj, V, fireCol);
                LIGHT_LOOP_END
            #endif

                half3 col = outside * F + (inside * _Brilliance + lightInside) * (1.0h - F) * _BaseColor.rgb + glints;
                return half4(min(col, HALF_MAX), 1.0h);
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
            #include "Assets/CharacterCreator/Shaders/GemInput.hlsl"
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
            #include "Assets/CharacterCreator/Shaders/GemInput.hlsl"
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
            #include "Assets/CharacterCreator/Shaders/GemInput.hlsl"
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
            #include "Assets/CharacterCreator/Shaders/GemInput.hlsl"
            #include "Assets/CharacterCreator/Shaders/SlopMotionVectors.hlsl"
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
