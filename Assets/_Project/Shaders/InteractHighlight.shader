Shader "ProjectHollywood/Interact highlight"
{
    // The fill half of the glow on whatever the local player's interact button would use right now (InteractionHighlight),
    // drawn over the object's own mesh: additive, brightest at the silhouette (fresnel) with a faint fill, and a band that
    // sweeps up the object now and then so it catches the eye without shouting. Its first pass marks the object's whole
    // footprint in the stencil (bit 64, not depth-tested, no colour), so the outline (ProjectHollywood/Interact outline,
    // drawn just after) is a clean ring round the silhouette even where a door frame or the player stands in front of it.
    // The fill itself is depth-tested like the object, so it never glows through walls. _Strength (0..1) fades it.
    Properties
    {
        _Color("Colour", Color) = (1, .78, .36, 1)
        _RimPower("Rim power", Float) = 2.2
        _Rim("Rim strength", Float) = .45
        _Fill("Fill", Float) = .06
        _Strength("Strength", Float) = 1
        _SweepHeight("Sweep height (m)", Float) = 1
        _SweepBase("Sweep base (world y)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Mask"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest Always
            ColorMask 0
            Stencil { Ref 64 WriteMask 64 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "Highlight"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite Off ZTest LEqual
            Offset -1, -1
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _RimPower, _Rim, _Fill, _Strength, _SweepHeight, _SweepBase;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };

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
                float rim = pow(1 - saturate(abs(dot(n, view))), _RimPower) * _Rim;
                // A thin bright band rising through the object every 1.6 s.
                float h = (i.positionWS.y - _SweepBase) / max(_SweepHeight, .05);
                float phase = frac(_Time.y / 1.6) * 1.6 - .2;
                float sweep = saturate(1 - abs(h - phase) * 9) * .35;
                return half4(_Color.rgb * (rim + _Fill + sweep) * _Strength, 0);
            }
            ENDHLSL
        }
    }
}
