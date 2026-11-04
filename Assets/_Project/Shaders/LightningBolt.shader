Shader "ProjectHollywood/Lightning bolt"
{
    // A daylight lightning bolt: added far over white so it holds against a bright sky and blooms. Drawn only while it is lit.
    Properties
    {
        _Color("Colour", Color) = (.85, .92, 1, 1)
        _Brightness("Brightness", Float) = 16
        _Level("Level", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Bolt"
            Cull Off ZWrite Off ZTest LEqual
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Brightness;
                half _Level;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half across = 1 - abs(i.uv.x * 2 - 1);
                return half4(_Color.rgb * across * across * _Brightness * _Level, 1);
            }
            ENDHLSL
        }
    }
}
