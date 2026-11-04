Shader "ProjectHollywood/Rain puddle"
{
    // A shallow puddle lying on the ground: it darkens what it covers, mirrors the sky at a low angle, and rain rings keep
    // moving across it. Puddles are small on screen, so the rings' cost is small too. uv.x is 1 inside and 0 at the rim.
    Properties
    {
        _Zenith("Sky overhead", Color) = (.24, .47, .82, 1)
        _Horizon("Sky at the horizon", Color) = (.66, .77, .88, 1)
        _Wet("Wet ground showing through", Color) = (.015, .017, .02, 1)
        _Opacity("Darkening looking straight down", Range(0, 1)) = .45
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Puddle"
            Cull Back ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "RainRipples.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith;
                half4 _Horizon;
                half4 _Wet;
                half _Opacity;
            CBUFFER_END
            float _SunShowerRain, _SunShowerFlash;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 uv : TEXCOORD1; half fog : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 slope = RainRipples(i.positionWS.xz, _Time.y) * .22 * saturate(_SunShowerRain + .35);
                half3 normal = normalize(half3(slope.x, 1, slope.y));
                half3 view = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half facing = 1 - saturate(dot(normal, view));
                half fresnel = .03 + .97 * facing * facing * facing * facing;
                half3 reflected = reflect(-view, normal);
                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, sqrt(saturate(reflected.y))) * (1 + _SunShowerFlash * 1.5);
                half3 color = lerp(_Wet.rgb, sky, fresnel);
                half alpha = saturate(lerp(_Opacity, 1, fresnel)) * saturate(i.uv.x);
                return half4(MixFog(color, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
