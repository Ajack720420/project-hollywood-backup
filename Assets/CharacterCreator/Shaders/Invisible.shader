// Draws nothing in any pass URP knows (its one pass has a LightMode URP never renders): no colour, depth or shadow.
// CharacterOutfit swaps a no-show sock's material for this one (2026-11-28).
Shader "SlopCreator/Invisible"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Never"
            Tags { "LightMode" = "SlopNever" }
            ColorMask 0
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
