Shader "ProjectHollywood/Ranger stove flame"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "Stove flame"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); o.uv=v.uv; return o;
            }

            float Hash(float2 p)
            {
                p=frac(p*float2(123.34,345.45)); p+=dot(p,p+34.345); return frac(p.x*p.y);
            }

            float Noise(float2 p)
            {
                float2 cell=floor(p),f=frac(p); f=f*f*(3.0-2.0*f);
                return lerp(lerp(Hash(cell),Hash(cell+float2(1,0)),f.x),
                    lerp(Hash(cell+float2(0,1)),Hash(cell+float2(1,1)),f.x),f.y);
            }

            float Tongue(float2 uv,float center,float width,float height,float noise,float time,float phase)
            {
                float tip=height+.055*sin(time*1.4+phase)+(noise-.5)*.12;
                float rise=saturate(uv.y/max(tip,.05));
                float sway=(.035*sin(time*1.7+phase+uv.y*4.0)
                    +.035*sin(uv.y*5.0+phase))*rise+(noise-.5)*.045;
                float halfWidth=width*(1.0-.94*pow(rise,.8));
                float side=1.0-smoothstep(halfWidth*.62,halfWidth+.012,abs(uv.x-center+sway));
                return side*(1.0-smoothstep(tip-.06,tip+.015,uv.y));
            }

            half4 frag(Varyings i):SV_Target
            {
                float2 uv=saturate(i.uv); float time=_Time.y*.9;
                float n0=Noise(uv*float2(5.5,3.8)+float2(3.1,-time*1.15));
                float n1=Noise(uv*float2(12.0,7.5)+float2(17.3,-time*1.8));
                float n=lerp(n0,n1,.32);
                float f=Tongue(uv,.12,.13,.46,n,time,1.0);
                f=max(f,Tongue(uv,.29,.16,.71,n,time,2.4));
                f=max(f,Tongue(uv,.48,.17,.88,n,time,4.2));
                f=max(f,Tongue(uv,.68,.16,.69,n,time,5.7));
                f=max(f,Tongue(uv,.87,.13,.47,n,time,7.1));
                f=max(f,(1.0-smoothstep(.04,.24,uv.y))*(.65+.35*n));
                float edges=smoothstep(0.0,.045,uv.x)*smoothstep(0.0,.045,1.0-uv.x);
                float alpha=smoothstep(.16,.55,f+(n-.5)*.18)*edges;
                float heat=saturate(.96-uv.y*.72+(n-.5)*.6);
                float3 color=lerp(float3(.55,.035,.002),float3(1.0,.22,.004),smoothstep(.12,.58,heat));
                color=lerp(color,float3(1.0,.68,.045),smoothstep(.55,.94,heat));
                color*=.78+.4*n1;
                return half4(color,alpha*.96);
            }
            ENDHLSL
        }
    }
}
