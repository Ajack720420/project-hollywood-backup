Shader "ProjectHollywood/Printed sign panel"
{
    Properties
    {
        _BaseColor("Printed vinyl", Color) = (.115,.018,.045,1)
        _EmissionColor("Backlight", Color) = (.045,.008,.015,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            CBUFFER_END
            struct A { float4 p:POSITION; float2 uv:TEXCOORD0; };
            struct V { float4 p:SV_POSITION; float2 uv:TEXCOORD0; };
            V vert(A i) { V o; o.p=TransformObjectToHClip(i.p.xyz); o.uv=i.uv; return o; }
            half4 frag(V i):SV_Target
            {
                float grain=frac(sin(dot(floor(i.uv*float2(640,240)),float2(12.9898,78.233)))*43758.5453);
                return half4(_BaseColor.rgb*lerp(.97,1.01,grain)+_EmissionColor.rgb,1);
            }
            ENDHLSL
        }
    }
}
