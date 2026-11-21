Shader "ProjectHollywood/Detroit drifting ground mist"
{
    Properties
    {
        _FogColor("Moonlit mist", Color) = (.08,.11,.15,1)
        _Density("Density", Float) = .07
        _VolumeMin("Volume minimum", Vector) = (-1,0,-1,0)
        _VolumeMax("Volume maximum", Vector) = (1,1,1,0)
        [HideInInspector] _Lamp0("Lamp 0", Vector) = (0,0,0,0)
        [HideInInspector] _Lamp1("Lamp 1", Vector) = (0,0,0,0)
        [HideInInspector] _Lamp2("Lamp 2", Vector) = (0,0,0,0)
        [HideInInspector] _Lamp3("Lamp 3", Vector) = (0,0,0,0)
        [HideInInspector] _Lamp4("Lamp 4", Vector) = (0,0,0,0)
        [HideInInspector] _Lamp5("Lamp 5", Vector) = (0,0,0,0)
        [HideInInspector] _Lamp6("Lamp 6", Vector) = (0,0,0,0)
        [HideInInspector] _Lamp7("Lamp 7", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Name "Depth-clipped local mist"
            Cull Front ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            CBUFFER_START(UnityPerMaterial)
                float4 _FogColor, _VolumeMin, _VolumeMax;
                float _Density;
                float4 _Lamp0, _Lamp1, _Lamp2, _Lamp3, _Lamp4, _Lamp5, _Lamp6, _Lamp7;
            CBUFFER_END
            float hash21(float2 value)
            {
                float3 p=float3(value.xyx);
                p=frac(p*.1031); p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float noise(float2 p)
            {
                float2 q=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash21(q),hash21(q+float2(1,0)),f.x),lerp(hash21(q+float2(0,1)),hash21(q+1),f.x),f.y);
            }
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS=TransformObjectToWorld(v.positionOS.xyz); o.positionCS=TransformWorldToHClip(o.positionWS); return o;
            }
            float lampGlow(float3 p,float4 lamp)
            {
                float2 offset=p.xz-lamp.xz;
                return exp2(-dot(offset,offset)*.065)*lamp.w;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 origin=GetCameraPositionWS(), ray=normalize(i.positionWS-origin);
                float3 inv=rcp(ray+step(abs(ray),.00001)*.00001);
                float3 t0=(_VolumeMin.xyz-origin)*inv, t1=(_VolumeMax.xyz-origin)*inv;
                float3 lo=min(t0,t1), hi=max(t0,t1);
                float start=max(0,max(lo.x,max(lo.y,lo.z))), end=min(hi.x,min(hi.y,hi.z));
                float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 surface=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                end=min(end,max(0,dot(surface-origin,ray)));
                if(end<=start)discard;
                const int STEPS=8;
                float stride=(end-start)/STEPS, optical=0;
                float3 extent=max(.01,_VolumeMax.xyz-_VolumeMin.xyz);
                float3 wind=float3(_Time.y*.10,0,_Time.y*.045);
                [unroll] for(int step=0;step<STEPS;step++)
                {
                    float3 p=origin+ray*(start+(step+.5)*stride);
                    float3 local=(p-_VolumeMin.xyz)/extent;
                    float edge=smoothstep(0,.08,local.x)*smoothstep(0,.08,1-local.x)*smoothstep(0,.08,local.z)*smoothstep(0,.08,1-local.z);
                    float height=pow(saturate(1-local.y),1.7)*smoothstep(0,.055,local.y);
                    float wisps=smoothstep(.28,.73,noise(p.xz*.23+p.y*float2(.6,.28)-wind.xz));
                    optical+=wisps*height*edge*stride*_Density;
                }
                float3 midpoint=origin+ray*((start+end)*.5);
                float warm=lampGlow(midpoint,_Lamp0)+lampGlow(midpoint,_Lamp1)+lampGlow(midpoint,_Lamp2)+lampGlow(midpoint,_Lamp3)
                    +lampGlow(midpoint,_Lamp4)+lampGlow(midpoint,_Lamp5)+lampGlow(midpoint,_Lamp6)+lampGlow(midpoint,_Lamp7);
                float3 tint=_FogColor.rgb+float3(.15,.075,.025)*saturate(warm);
                // Far mist takes the scene's fog like everything else, or a distant bank glows through the murk unfogged.
                tint=MixFog(tint,ComputeFogFactor(TransformWorldToHClip(midpoint).z));
                return half4(tint,min(.32,1-exp(-optical)));
            }
            ENDHLSL
        }
    }
}
