Shader "ProjectHollywood/Clear Baby Oil VFX"
{
    Properties
    {
        [MainTexture] _BaseMap("Generated clear oil artwork", 2D) = "white" {}
        [MainColor] _BaseColor("Liquid tint and fade", Color) = (0.94,0.98,1,1)
        [HDR] _ReflectionColor("Wet reflected highlights", Color) = (1.5,1.65,1.8,1)
        _BodyOpacity("Clear liquid body", Range(0,1)) = 0.12
        _HighlightOpacity("Specular opacity", Range(0,1)) = 0.86
        _ContourOpacity("Meniscus on bright surfaces", Range(0,1)) = 0.3
        _FlowSpeed("Moving reflections", Float) = 2
        _FlowAmount("Surface ripple", Range(0,0.025)) = 0.008
        [HideInInspector] _ZWrite("Depth write", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "ClearOil"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _ReflectionColor;
                float _BodyOpacity, _HighlightOpacity, _ContourOpacity, _FlowSpeed, _FlowAmount, _ZWrite;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half3 normalWS : TEXCOORD2; half4 color : COLOR; };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionWS=TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.positionWS);
                o.normalWS=TransformObjectToWorldNormal(input.normalOS);
                o.uv=input.uv; o.color=input.color;
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv=input.uv;
                float phase=_Time.y*_FlowSpeed;
                // Warp inside this sprite's padded atlas region; never sample a neighbouring effect.
                uv+=float2(sin(uv.y*19+phase),sin(uv.x*23-phase*.8))*_FlowAmount*sin(saturate(uv.x)*PI)*sin(saturate(uv.y)*PI);
                uv=clamp(uv,0.002,0.998)*_BaseMap_ST.xy+_BaseMap_ST.zw;
                half4 tex=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
                half brightness=dot(tex.rgb,half3(.2126,.7152,.0722));
                // Keep the grey interior transparent; only white photographic reflections become bold.
                half reflection=pow(saturate(brightness),7);
                half3 normal=input.normalWS*rsqrt(max(dot(input.normalWS,input.normalWS),.0001));
                half fresnel=pow(1-saturate(abs(dot(normal,GetWorldSpaceNormalizeViewDir(input.positionWS)))),4);
                half shimmer=.91+.09*sin(input.uv.x*27+input.uv.y*17-phase*1.7);
                half contour=pow(1-saturate(brightness),4)*_ContourOpacity;
                half alpha=tex.a*saturate(_BodyOpacity+reflection*_HighlightOpacity+contour+fresnel*.12)*_BaseColor.a*input.color.a;
                half3 colour=lerp(_BaseColor.rgb*.42,_ReflectionColor.rgb,reflection*shimmer);
                colour+=_ReflectionColor.rgb*fresnel*.12;
                return half4(colour*input.color.rgb,alpha);
            }
            ENDHLSL
        }
    }
}
