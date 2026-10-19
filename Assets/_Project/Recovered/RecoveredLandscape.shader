Shader "ProjectHollywood/RecoveredLandscape"
{
    Properties { _Grass("Source Grass Diffuse",2D)="white"{} _Beach("Source Beach Diffuse",2D)="white"{} _Weights("Saved Grass/Beach Paint",2D)="white"{} _Section("Source Section Base",Vector)=(0,0,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Grass);SAMPLER(sampler_Grass);TEXTURE2D(_Beach);SAMPLER(sampler_Beach);TEXTURE2D(_Weights);SAMPLER(sampler_Weights);
            CBUFFER_START(UnityPerMaterial) float4 _Section; CBUFFER_END
            struct Input { float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0; };
            struct Output { float4 positionCS:SV_POSITION;float3 normalWS:TEXCOORD0;float2 uv:TEXCOORD1; };
            Output Vert(Input v) { Output o;o.positionCS=TransformObjectToHClip(v.positionOS.xyz);o.normalWS=TransformObjectToWorldNormal(v.normalOS);o.uv=v.uv;return o; }
            half4 Frag(Output v):SV_Target
            {
                float2 maskUV=(float2(v.uv.x-_Section.x/63.0,v.uv.y+_Section.y/63.0)*63.0+0.5)/64.0;
                half2 weights=SAMPLE_TEXTURE2D(_Weights,sampler_Weights,maskUV).rg;
                // Source close-detail tiling; macro/POM/procedural grass remain unsupported.
                float2 detailUV=float2(v.uv.x,1-v.uv.y)*63.0*0.3;
                half3 color=lerp(SAMPLE_TEXTURE2D(_Grass,sampler_Grass,detailUV).rgb,SAMPLE_TEXTURE2D(_Beach,sampler_Beach,detailUV).rgb,weights.g/max(weights.r+weights.g,0.001));
                Light light=GetMainLight();half3 illumination=SampleSH(normalize(v.normalWS))+light.color*saturate(dot(normalize(v.normalWS),light.direction));
                return half4(color*max(illumination,half3(.15,.15,.15)),1);
            }
            ENDHLSL
        }
    }
}
