Shader "ProjectHollywood/X-ray silhouette"
{
    // Diddy's X-ray (XRayVision): a guest drawn through every wall, floor and hiding spot. Neither pass is depth-tested.
    // The glow is the body pushed out along its normals (_Width) with its front faces culled, so a thick bright edge rings
    // the figure, added on top. The fill is the body itself in _Color, blended over the scene rather than added, so it
    // keeps its colour on a pale wall (an additive glow washed out to pink there: Recordings/XRay_2026-11-01), strongest
    // at the silhouette (fresnel), with thin scanlines rising through it. _Strength (0..1) fades both.
    Properties
    {
        _Color("Colour", Color) = (1, .22, .08, 1)
        _RimPower("Rim power", Float) = 1.6
        _Fill("Fill opacity", Float) = .55
        _Width("Glow width (m)", Float) = .035
        _Glow("Glow strength", Float) = .9
        _Strength("Strength", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+50" "RenderType"="Transparent" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _RimPower, _Fill, _Width, _Glow, _Strength;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };
        ENDHLSL

        Pass
        {
            Name "Glow"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front ZWrite Off ZTest Always
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            Varyings vert(Attributes v)
            {
                Varyings o;
                // Out along the normal in world space, so the edge is the same width on every character's scale.
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz) + normalWS * _Width;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = normalWS;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(_Color.rgb * _Glow * _Strength, 0); }
            ENDHLSL
        }

        Pass
        {
            Name "Fill"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                float rim = pow(1 - saturate(abs(dot(n, view))), _RimPower);
                // Scanlines every 6 cm, drifting upwards.
                float scan = step(.5, frac(i.positionWS.y * 16.0 - _Time.y * 1.5)) * .12;
                float alpha = saturate(_Fill + rim * .45 + scan) * _Strength;
                return half4(_Color.rgb * (1 + rim), alpha);
            }
            ENDHLSL
        }
    }
}
