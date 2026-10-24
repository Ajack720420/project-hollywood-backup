// The showcase overlay (captions, titles, cards) drawn over a finished frame after its post-processing, so the lens blur
// never touches the text. The overlay texture is premultiplied (UI drawn over transparent black).
Shader "Hidden/ShowcaseOverlayComposite"
{
    Properties { _MainTex ("Overlay", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 frag (v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv); }
            ENDCG
        }
    }
}
