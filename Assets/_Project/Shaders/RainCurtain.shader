Shader "ProjectHollywood/Rain curtain"
{
    // Far rain on open rings round the camera: faint streaks falling at two speeds, depth tested, so nearer walls hide it and a
    // window shows it. Two reads of one small texture, nothing lit; the rings' fade to the top comes from the vertex alpha.
    Properties
    {
        _MainTex("Streaks", 2D) = "black" {}
        _Tint("Streak colour", Color) = (.9, .94, 1, .3)
        _Speed("Fall speed", Float) = 1.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Far rain"
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Speed;
            CBUFFER_END
            float _SunShowerRain, _SunShowerFlash;

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half fade : COLOR; float4 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.fade = v.color.a * saturate(_SunShowerRain);
                // The wind leans the rain over: u slides with height.
                float2 uv = v.uv + float2(v.positionOS.y * .011, 0);
                o.uv.xy = uv + float2(0, _Time.y * _Speed);
                o.uv.zw = uv * float2(1.7, 1.4) + float2(.37, _Time.y * _Speed * 1.35);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half streaks = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy).r + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.zw).r * .7;
                return half4(_Tint.rgb * (1 + _SunShowerFlash * 2), saturate(streaks * _Tint.a * i.fade));
            }
            ENDHLSL
        }
    }
}
