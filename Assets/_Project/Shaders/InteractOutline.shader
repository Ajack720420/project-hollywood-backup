Shader "ProjectHollywood/Interact outline"
{
    // The outline half of the interact glow (InteractionHighlight): the object's mesh grown a little about its middle
    // (_HullCenter, _HullScale per axis, worked out so every face moves out by about the same distance) in solid gold,
    // drawn only where the fill pass (ProjectHollywood/Interact highlight) did not mark the stencil. What is left is a clean
    // rim round the object's silhouette, even for a flat door leaf, and never across glass panes or through gaps. Not
    // depth-tested: a door leaf sits back in its frame, which would hide a ring that thin. Only the thing within reach of
    // the interact button is ever outlined, so it never gives anything away. _Strength (0..1) fades it in and out.
    Properties
    {
        _Color("Colour", Color) = (1, .8, .4, 1)
        _Strength("Strength", Float) = 1
        _HullCenter("Hull centre (object space)", Vector) = (0, 0, 0, 0)
        _HullScale("Hull scale (object space)", Vector) = (1.02, 1.02, 1.02, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+11" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Outline"
            Cull Back ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil { Ref 64 ReadMask 64 Comp NotEqual }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Strength;
                float4 _HullCenter, _HullScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 grown = _HullCenter.xyz + (v.positionOS.xyz - _HullCenter.xyz) * _HullScale.xyz;
                o.positionCS = TransformObjectToHClip(grown);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float pulse = .8 + .2 * sin(_Time.y * 4.0);
                return half4(_Color.rgb, saturate(_Strength * pulse));
            }
            ENDHLSL
        }
    }
}
