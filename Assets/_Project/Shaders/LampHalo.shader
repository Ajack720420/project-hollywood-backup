Shader "ProjectHollywood/Lamp halo"
{
    // The soft glow around an outdoor lamp in the night mist (NightLightingDirector). All halos share one mesh: each is
    // a quad whose four vertices sit at the lamp, with the corner in UV0 and (radius, nudge) in UV1. The vertex shader
    // turns it to face the camera and nudges it toward the viewer, so the wall a lantern hangs on does not cut it in
    // half. Vertex colour is the lamp's colour; alpha is how bright the lamp is now (the blackout takes it to 0).
    Properties
    {
        _Intensity("Intensity", Float) = 1.6
        _Core("Hot core", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Halo"
            Cull Off ZWrite Off ZTest LEqual
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity, _Core;
            CBUFFER_END
            float _LampGlowFog;

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 corner : TEXCOORD0; float2 size : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 corner : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 centreVS = TransformWorldToView(TransformObjectToWorld(v.positionOS.xyz));
                float distance = length(centreVS);
                float nudge = min(v.size.y, max(distance - .4, 0));
                centreVS *= (distance - nudge) / max(distance, 1e-4);
                o.positionCS = TransformWViewToHClip(centreVS + float3(v.corner * v.size.x, 0));
                float fog = exp(-(distance * _LampGlowFog) * (distance * _LampGlowFog));
                float near = saturate((distance - .8) / 2.5);   // walking right under it, the glow gives way
                o.color = half4(v.color.rgb * v.color.a * fog * near * _Intensity, 1);
                o.corner = v.corner;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.corner);
                float glow = pow(saturate(1 - r), 2.6);
                float core = pow(saturate(1 - r * 3), 3) * _Core;
                return half4(i.color.rgb * (glow + core), 0);
            }
            ENDHLSL
        }
    }
}
