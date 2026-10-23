Shader "ProjectHollywood/Lamp shaft"
{
    // A faint cone of light under a street lamp, as if lit mist (NightLightingDirector). Brightest by the lamp, gone at
    // the ground (uv.x runs 0 to 1), soft at the silhouette (faces seen edge-on fade out), and it thins away when the
    // camera stands inside it. Vertex colour is the lamp's colour; alpha is how bright the lamp is now.
    Properties
    {
        _Intensity("Intensity", Float) = .1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Shaft"
            Cull Off ZWrite Off ZTest LEqual
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
            CBUFFER_END
            float _LampGlowFog;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float along : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                float distance = length(o.viewWS);
                float fog = exp(-(distance * _LampGlowFog) * (distance * _LampGlowFog));
                float near = saturate((distance - 1.5) / 4);
                o.color = half4(v.color.rgb * v.color.a * fog * near * _Intensity, 1);
                o.along = v.uv.x;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float soft = facing * facing;
                float along = pow(saturate(1 - i.along), 1.7) * smoothstep(0, .06, i.along);
                return half4(i.color.rgb * soft * along, 0);
            }
            ENDHLSL
        }
    }
}
