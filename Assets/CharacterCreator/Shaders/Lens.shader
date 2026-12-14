// Tinted sunglass lenses (M_Cloth_Lens, M_Cloth_AmberLens; ClothMaterials.cs picks this shader for any "*Lens" material).
// The cloth shader is opaque only, so the lenses rendered as solid slabs hiding the eyes. This is see-through glass:
// premultiplied alpha, the tint's own absorption (_Opacity, darker toward the top like a gradient lens, uv.y 0 bottom .. 1 top),
// Schlick Fresnel reflections of the environment and a tight glint from the main light. No depth write, no shadow.
Shader "SlopCreator/Lens"
{
    Properties
    {
        _BaseColor ("Tint (linear in shader)", Color) = (0.13, 0.17, 0.23, 1)
        _Opacity ("Opacity (how dark the tint is)", Range(0, 1)) = 0.75
        _Smoothness ("Smoothness", Range(0, 1)) = 0.96
        _Gradient ("Top darker than bottom", Range(0, 1)) = 0.30
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Opacity;
                half _Smoothness;
                half _Gradient;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half NdotV = saturate(dot(N, V));
                half F = 0.04h + 0.96h * pow(saturate(1.0h - NdotV), 5.0h);

                half3 env = GlossyEnvironmentReflection(reflect(-V, N), i.positionWS, 1.0h - _Smoothness, 1.0h,
                                                        GetNormalizedScreenSpaceUV(i.positionCS));
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 lightC = L.color * (L.shadowAttenuation * L.distanceAttenuation);
                half NdotL = saturate(dot(N, L.direction));
                half NdotH = saturate(dot(N, SafeNormalize(L.direction + V)));
                half glint = pow(NdotH, 700.0h) * 0.9h * NdotL;

                // the glass's own color: the tint lit softly by light scattering in it
                half op = saturate(_Opacity * lerp(1.0h - 0.5h * _Gradient, 1.0h + 0.5h * _Gradient, saturate((half)i.uv.y)));
                half3 body = _BaseColor.rgb * (SampleSH(N) * 0.55h + lightC * NdotL * 0.20h);

                half alpha = saturate(op + (1.0h - op) * F);
                half3 col = body * op * (1.0h - F) + env * F + lightC * glint;
                return half4(min(col, HALF_MAX), alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
