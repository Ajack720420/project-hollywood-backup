Shader "ProjectHollywood/Detroit overcast night"
{
    Properties
    {
        _Zenith("Midnight sky", Color) = (.006,.012,.026,1)
        _Horizon("Mist horizon", Color) = (.032,.047,.064,1)
        _MoonDirection("Moon direction", Vector) = (.3,.65,.4,0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            float4 _Zenith, _Horizon, _MoonDirection;
            float hash(float3 p) { return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453); }
            float noise(float3 p)
            {
                float3 i=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),
                    lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),lerp(hash(i+float3(0,1,1)),hash(i+1),f.x),f.y),f.z);
            }
            v2f vert(appdata v) { v2f o; o.position=UnityObjectToClipPos(v.vertex); o.direction=v.vertex.xyz; return o; }
            half4 frag(v2f i) : SV_Target
            {
                float3 d=normalize(i.direction);
                float elevation=saturate(d.y);
                float3 sky=lerp(_Horizon.rgb,_Zenith.rgb,pow(elevation,.45));
                float3 drift=float3(_Time.y*.002,0,_Time.y*.001);
                float cloud=noise(d*7+float3(4,1,7)+drift)*.6+noise(d*17+2+drift*1.6)*.27+noise(d*39+drift*2)*.13;
                float blanket=smoothstep(.30,.68,cloud);
                sky=lerp(sky,sky*.33,blanket*.85);
                float moon=dot(d,normalize(_MoonDirection.xyz));
                float disk=smoothstep(.99978,.9999,moon);
                float halo=pow(saturate(moon),180)*.035;
                sky+=float3(.52,.61,.72)*(disk*.7+halo)*(1-blanket*.9)*step(0,d.y);
                float stars=step(.9988,hash(floor(d*1100)))*pow(saturate(noise(d*430)),15)*.08;
                sky+=stars*(1-blanket)*smoothstep(.1,.5,d.y);
                return half4(sky,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
