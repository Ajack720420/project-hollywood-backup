Shader "ProjectHollywood/Mobile Lawn Blades"
{
    Properties
    {
        _BaseMap("Approved grass atlas",2D)="white"{}
        _RootColor("Root green",Color)=(.055,.105,.023,1)
        _TipColor("Tip green",Color)=(.155,.235,.060,1)
        _Cutoff("Alpha cutoff",Range(0,1))=.38
        _Wind("Blade movement in metres",Float)=.006
        _GrassFadeStart("Fade start in metres",Float)=18
        _GrassFadeEnd("Grass distance in metres",Float)=24
        _LocalLightLimit("Vertex light budget",Float)=4
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest"}
        Cull Off ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST,_RootColor,_TipColor;
            float _Cutoff,_Wind,_GrassFadeStart,_GrassFadeEnd,_LocalLightLimit;
        CBUFFER_END
        struct Attributes {float4 positionOS:POSITION;half2 uv:TEXCOORD0;half4 color:COLOR;};
        struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;half2 uv:TEXCOORD1;half3 albedo:TEXCOORD2;half4 lightFog:TEXCOORD3;};
        Varyings Vert(Attributes v)
        {
            Varyings o;float3 p=TransformObjectToWorld(v.positionOS.xyz);
            p.xz+=float2(1,.38)*sin(p.x*1.71+p.z*1.19+_Time.y*1.4)*_Wind*v.uv.y*v.uv.y;
            o.positionWS=p;o.positionCS=TransformWorldToHClip(p);o.uv=TRANSFORM_TEX(v.uv,_BaseMap);
            o.albedo=lerp(_RootColor.rgb,_TipColor.rgb,smoothstep(0,.85,v.uv.y))*v.color.rgb;
            half3 lighting=SampleSH(half3(0,1,0));
            #if USE_CLUSTER_LIGHT_LOOP
                // Forward+ keeps secondary directional lights outside the punctual cluster list.
                // Include them here too (the neutral review key is one), once per vertex.
                for(uint directional=0;directional<min((uint)URP_FP_DIRECTIONAL_LIGHTS_COUNT,(uint)_LocalLightLimit);directional++)
                {
                    Light light=GetAdditionalLight(directional,p);
                    lighting+=light.color*light.distanceAttenuation*saturate(light.direction.y);
                }
            #endif
            #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX) || USE_CLUSTER_LIGHT_LOOP
                InputData inputData=(InputData)0;inputData.positionWS=p;
                float4 screen=ComputeScreenPos(o.positionCS);inputData.normalizedScreenSpaceUV=saturate(screen.xy/max(screen.w,.0001));
                uint lightCount=GetAdditionalLightsCount(),used=0;
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light=GetAdditionalLight(lightIndex,p);
                    if(light.distanceAttenuation>.001)
                    {
                        lighting+=light.color*light.distanceAttenuation*(.35+.65*saturate(light.direction.y));
                        if(++used>=(uint)_LocalLightLimit) break;
                    }
                LIGHT_LOOP_END
            #endif
            o.lightFog=half4(lighting,ComputeFogFactor(o.positionCS.z));return o;
        }
        half4 Atlas(Varyings v)
        {
            // Clip before lighting. The final six metres fade within one draw; LOD transitions do
            // not draw two overlapping alpha-tested grass layers on a tile-based phone GPU.
            half4 t=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,v.uv);clip(t.a-_Cutoff);
            float distanceXZ=length(v.positionWS.xz-_WorldSpaceCameraPos.xz);
            half fade=saturate((_GrassFadeEnd-distanceXZ)/max(.1,_GrassFadeEnd-_GrassFadeStart));
            half dither=frac(52.9829189*frac(dot(v.positionCS.xy,float2(.06711056,.00583715))));
            clip(fade-dither-.0001);return t;
        }
        ENDHLSL
        Pass
        {
            Name "Mobile diffuse grass" Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _GRASS_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            half4 Frag(Varyings v):SV_Target
            {
                half4 t=Atlas(v);
                #if defined(_GRASS_SHADOWS)
                    Light main=GetMainLight(TransformWorldToShadowCoord(v.positionWS));
                #else
                    Light main=GetMainLight();
                #endif
                half3 lighting=v.lightFog.rgb+main.color*main.distanceAttenuation*main.shadowAttenuation*saturate(main.direction.y);
                half textureVariation=saturate(dot(t.rgb,half3(.2126,.7152,.0722))*4);
                half3 color=v.albedo*lerp(.82,1.13,textureVariation)*lighting*lerp(.70,1,saturate(v.uv.y*3));
                return half4(MixFog(color,v.lightFog.a),1);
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
            half4 Normals(Varyings v):SV_Target {Atlas(v);return half4(0,1,0,0);}
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
