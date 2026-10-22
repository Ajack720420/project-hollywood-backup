Shader "ProjectHollywood/After Hours LED wall"
{
    Properties
    {
        _ColorA("Teal LEDs",Color)=(.10,.85,.77,1)
        _ColorB("Violet LEDs",Color)=(.65,.25,1,1)
        _Speed("Slow movement",Range(0,2))=.65
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _ColorA;
                half4 _ColorB;
                float _Speed;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            Varyings vert(Attributes i)
            { Varyings o; o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=i.uv;return o; }
            half4 frag(Varyings i):SV_Target
            {
                float band=floor(saturate(i.uv.x)*31.999);
                float t=_Time.y*_Speed;
                float height=.22+.29*(.5+.5*sin(band*.63+t))+.36*(.5+.5*sin(band*1.71-t*.61));
                float2 cell=frac(i.uv*float2(128,14));
                float pixel=step(.16,cell.x)*step(cell.x,.84)*step(.18,cell.y)*step(cell.y,.82);
                float lit=step(i.uv.y,height)*pixel;
                half3 color=lerp(_ColorA.rgb,_ColorB.rgb,.5+.5*sin(band*.38));
                // Constant dark background and gently moving levels; no flashing or hard cuts.
                return half4(half3(.005,.009,.015)+color*lit*(.65+.25*i.uv.y),1);
            }
            ENDHLSL
        }
    }
}
