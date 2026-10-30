Shader "ProjectHollywood/Detroit Ground Surface"
{
    Properties
    {
        _BaseMap("Surface albedo",2D)="white"{} _BaseColor("Surface tint",Color)=(1,1,1,1)
        _BumpMap("Surface normal",2D)="bump"{} _BumpScale("Normal strength",Float)=.2
        _OcclusionMap("Surface occlusion",2D)="white"{} _OcclusionStrength("Occlusion strength",Float)=0
        _MetallicGlossMap("Surface roughness",2D)="white"{} _Smoothness("Smoothness",Range(0,1))=.18
        _FlatColor("Cement colour",Color)=(.57,.56,.53,1) _TextureContrast("Albedo contrast",Range(0,1))=1
        _Saturation("Albedo saturation",Range(0,1))=1 _Broom("Fine broom finish",Range(0,1))=0
        _LawnMix("World scaled lawn",Range(0,1))=0
        _SoilMap("Shoulder soil",2D)="white"{} _SoilNormal("Soil normal",2D)="bump"{}
        _SoilColor("Soil and thatch tint",Color)=(.42,.36,.25,1) _SoilMix("Use shoulder weights",Float)=0
        [HideInInspector] _Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+8" }
        Pass
        {
            Name "Pavement and grounded shoulder" Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);TEXTURE2D(_BumpMap);SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap);SAMPLER(sampler_OcclusionMap);TEXTURE2D(_MetallicGlossMap);SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_SoilMap);SAMPLER(sampler_SoilMap);TEXTURE2D(_SoilNormal);SAMPLER(sampler_SoilNormal);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST,_BaseColor,_FlatColor,_SoilColor;
                float _BumpScale,_OcclusionStrength,_Smoothness,_TextureContrast,_Saturation,_Broom,_SoilMix,_Cull,_LawnMix;
            CBUFFER_END
            struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;float4 tangentOS:TANGENT;float2 uv:TEXCOORD0;float2 soilUV:TEXCOORD1;float4 color:COLOR;};
            struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;half3 normalWS:TEXCOORD1;half4 tangentWS:TEXCOORD2;float2 uv:TEXCOORD3;float2 soilUV:TEXCOORD4;half4 color:TEXCOORD5;half4 fogLight:TEXCOORD6;};
            float Hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            float Noise(float2 p){float2 c=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(Hash(c),Hash(c+float2(1,0)),f.x),lerp(Hash(c+float2(0,1)),Hash(c+1),f.x),f.y);}
            Varyings Vert(Attributes v)
            {
                Varyings o;VertexPositionInputs p=GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS=p.positionCS;o.positionWS=p.positionWS;o.normalWS=TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS=half4(TransformObjectToWorldDir(v.tangentOS.xyz),v.tangentOS.w*GetOddNegativeScale());
                o.uv=TRANSFORM_TEX(v.uv,_BaseMap);o.soilUV=v.soilUV;o.color=v.color;
                o.fogLight=half4(ComputeFogFactor(p.positionCS.z),VertexLighting(p.positionWS,o.normalWS));return o;
            }
            half4 Frag(Varyings v):SV_Target
            {
                float2 surfaceUV=lerp(v.uv,v.positionWS.xz*.65,_LawnMix);
                half3 baseSample=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,surfaceUV).rgb;
                baseSample=lerp(dot(baseSample,half3(.2126,.7152,.0722)).xxx,baseSample,_Saturation)*_BaseColor.rgb;
                half3 albedo=lerp(_FlatColor.rgb,baseSample,_TextureContrast);
                float lawnPatch=Noise(v.positionWS.xz*.19)*.65+Noise(v.positionWS.xz*.63+31)*.35;
                albedo*=lerp(1,lerp(.84,1.12,lawnPatch),_LawnMix);
                float soil=saturate(v.color.r*_SoilMix);float patch=Noise(v.positionWS.xz*23);
                soil=saturate(soil+(patch-.5)*.32*soil*(1-soil));
                half3 soilColor=SAMPLE_TEXTURE2D(_SoilMap,sampler_SoilMap,v.soilUV).rgb*_SoilColor.rgb;
                // Original lawn meshes have no painted edge weights: their default white vertex
                // colour must not apply the pavement's dark edge mask to the entire lawn.
                albedo=lerp(albedo,soilColor,soil);albedo*=1-v.color.g*.56*(1-_LawnMix);
                half3 n=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,surfaceUV),_BumpScale);
                half3 sn=UnpackNormalScale(SAMPLE_TEXTURE2D(_SoilNormal,sampler_SoilNormal,v.soilUV),.22);
                n=normalize(lerp(n,sn,soil));
                float broomPhase=(v.positionWS.x+v.positionWS.z*.037)*560;
                n.x+=sin(broomPhase)*.055*_Broom*saturate(1-fwidth(broomPhase)*.35);n=normalize(n);
                half3 normal=normalize(v.normalWS),tangent=normalize(v.tangentWS.xyz);
                half3 bitangent=v.tangentWS.w*cross(normal,tangent);
                InputData d=(InputData)0;d.positionWS=v.positionWS;d.normalWS=NormalizeNormalPerPixel(TransformTangentToWorld(n,half3x3(tangent,bitangent,normal)));
                d.viewDirectionWS=GetWorldSpaceNormalizeViewDir(v.positionWS);d.shadowCoord=TransformWorldToShadowCoord(v.positionWS);
                d.bakedGI=SampleSH(d.normalWS);d.vertexLighting=v.fogLight.yzw;d.fogCoord=v.fogLight.x;
                d.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(v.positionCS);d.shadowMask=half4(1,1,1,1);
                SurfaceData s=(SurfaceData)0;s.albedo=albedo;s.metallic=0;s.specular=half3(.2,.2,.2);s.normalTS=n;
                s.smoothness=lerp(SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,v.uv).a*_Smoothness,.10,soil);
                s.occlusion=lerp(1,SAMPLE_TEXTURE2D(_OcclusionMap,sampler_OcclusionMap,v.uv).g,_OcclusionStrength);s.alpha=1;
                half4 result=UniversalFragmentPBR(d,s);result.rgb=MixFog(result.rgb,d.fogCoord);return result;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
