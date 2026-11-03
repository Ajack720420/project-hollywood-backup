Shader "ProjectHollywood/Clear Baby Oil Volume"
{
    Properties
    {
        [MainColor] _BaseColor("Colourless oil", Color) = (.94,.98,1,.075)
        [HDR] _ReflectionColor("Silky wet reflections", Color) = (1.1,1.25,1.4,1)
        _Smoothness("Smoothness", Range(0,1)) = .98
        _RimStrength("Liquid edge", Range(0,1)) = .5
        [HideInInspector] _ZWrite("Depth write", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _ReflectionColor;
                half _Smoothness, _RimStrength, _ZWrite;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings o; o.positionWS=TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.positionWS); o.normalWS=TransformObjectToWorldNormal(input.normalOS); return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half3 n=normalize(input.normalWS), v=GetWorldSpaceNormalizeViewDir(input.positionWS);
                half rim=pow(1-saturate(dot(n,v)),3);
                Light key=GetMainLight();
                half spec=pow(saturate(dot(n,normalize(key.direction+v))),lerp(32,192,_Smoothness));
                half3 environment=GlossyEnvironmentReflection(reflect(-v,n),input.positionWS,1-_Smoothness,1);
                half3 colour=_BaseColor.rgb*.3+environment*(.35+rim)*_ReflectionColor.rgb;
                colour+=_ReflectionColor.rgb*(rim*.8+spec*key.color*1.8);
                return half4(colour,saturate(_BaseColor.a+rim*_RimStrength+spec*.45));
            }
            ENDHLSL
        }
    }
}
