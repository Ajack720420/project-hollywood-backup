Shader "ProjectHollywood/Detroit Lawn Blades"
{
    Properties
    {
        _BaseMap("Approved grass atlas",2D)="white"{}
        _RootColor("Root green",Color)=(.055,.105,.023,1)
        _TipColor("Tip green",Color)=(.155,.235,.060,1)
        _Cutoff("Alpha cutoff",Range(0,1))=.38
        _Wind("Blade movement in metres",Float)=.009
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST,_RootColor,_TipColor;
            float _Cutoff,_Wind;
        CBUFFER_END
        struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;half4 color:COLOR;};
        struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;half3 normalWS:TEXCOORD1;float2 uv:TEXCOORD2;half4 color:TEXCOORD3;half4 fogLight:TEXCOORD4;};
        Varyings Vert(Attributes v)
        {
            Varyings o;float3 p=TransformObjectToWorld(v.positionOS.xyz);
            float wave=sin(p.x*1.71+p.z*1.19+_Time.y*1.4)+sin(p.x*.73-p.z*.88+_Time.y*.82)*.45;
            p.xz+=float2(1,.38)*wave*_Wind*saturate(v.uv.y)*saturate(v.uv.y);
            o.positionWS=p;o.positionCS=TransformWorldToHClip(p);
            o.normalWS=normalize(TransformObjectToWorldNormal(v.normalOS)*.25+half3(0,.85,0));
            o.uv=TRANSFORM_TEX(v.uv,_BaseMap);o.color=v.color;
            o.fogLight=half4(ComputeFogFactor(o.positionCS.z),VertexLighting(p,o.normalWS));return o;
        }
        half4 Atlas(Varyings v)
        {
            half4 t=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,v.uv);clip(t.a-_Cutoff);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(v.positionCS);
            #endif
            return t;
        }
        ENDHLSL
        Pass
        {
            Name "Living lawn" Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            half4 Frag(Varyings v):SV_Target
            {
                half4 t=Atlas(v);half textureVariation=saturate(dot(t.rgb,half3(.2126,.7152,.0722))*4);
                half3 green=lerp(_RootColor.rgb,_TipColor.rgb,smoothstep(0,.85,v.uv.y));
                green*=lerp(.82,1.13,textureVariation)*v.color.rgb;
                InputData d=(InputData)0;d.positionWS=v.positionWS;d.normalWS=NormalizeNormalPerPixel(v.normalWS);
                d.viewDirectionWS=GetWorldSpaceNormalizeViewDir(v.positionWS);d.shadowCoord=TransformWorldToShadowCoord(v.positionWS);
                d.bakedGI=SampleSH(d.normalWS);d.vertexLighting=v.fogLight.yzw;d.fogCoord=v.fogLight.x;
                d.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(v.positionCS);d.shadowMask=half4(1,1,1,1);
                SurfaceData s=(SurfaceData)0;s.albedo=green;s.normalTS=half3(0,0,1);s.smoothness=.10;s.occlusion=lerp(.70,1,saturate(v.uv.y*3));s.alpha=1;
                half4 result=UniversalFragmentPBR(d,s);result.rgb=MixFog(result.rgb,d.fogCoord);return result;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            half4 Depth(Varyings v):SV_Target {Atlas(v);return v.positionCS.z;}
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags {"LightMode"="DepthNormals"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Normals
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            half4 Normals(Varyings v):SV_Target {Atlas(v);return half4(NormalizeNormalPerPixel(v.normalWS),0);}
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
