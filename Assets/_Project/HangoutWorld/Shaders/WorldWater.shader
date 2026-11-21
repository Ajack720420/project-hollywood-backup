Shader "ProjectHollywood/World Water"
{
    // Night-lit reflective water for the open world's rivers, creek, swamp pools and fountains: dual-layer world-space scrolling
    // ripples, silvery moonlit horizon/cloud Fresnel reflection (clearly readable as liquid from EVERY heading, never pitch-black
    // and never bright plastic blue), moon glint path, subtle emerald/slate depth murk variation, and seamless URP fog.
    Properties
    {
        _Ripples("Ripple normals", 2D) = "bump" {}
        _RippleScale("Ripple tiles per metre", Float) = .18
        _RippleStrength("Ripple strength", Float) = .36
        _RippleSpeed("Ripple speed", Float) = .028
        _BodyColor("Deep water colour", Color) = (.028, .052, .056, 1)
        _MurkColor("Shallow / moss tint", Color) = (.048, .076, .054, 1)
        _MurkAmount("Surface variation amount", Range(0, 1)) = .45
        _Zenith("Reflected sky zenith", Color) = (.035, .044, .055, 1)
        _Horizon("Reflected sky horizon", Color) = (.22, .24, .26, 1)
        _CloudReflect("Cloud reflection contrast", Range(0, 1)) = .48
        _BaseReflect("Minimum Fresnel reflection", Range(0, 1)) = .16
        _MaxReflect("Grazing Fresnel reflection", Range(0, 1)) = .88
        _MoonSheen("Broad moon reflection", Float) = .45
        _Glint("Moon glint", Float) = 1.9
        _Alpha("Opacity", Range(0, 1)) = .92
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "World water"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Ripples); SAMPLER(sampler_Ripples);
            CBUFFER_START(UnityPerMaterial)
                float _RippleScale, _RippleStrength, _RippleSpeed;
                half4 _BodyColor, _MurkColor, _Zenith, _Horizon;
                half _MurkAmount, _CloudReflect, _BaseReflect, _MaxReflect, _MoonSheen, _Glint, _Alpha;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fog : TEXCOORD1;
            };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 c = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x),
                            lerp(Hash(c + float2(0, 1)), Hash(c + float2(1, 1)), f.x), f.y);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 wp = i.positionWS.xz;
                float t = _Time.y * _RippleSpeed;

                float patch = Noise(wp * .055) * .65 + Noise(wp * .17 + 13.7) * .35;
                float breeze = lerp(.48, 1.18, patch);

                float2 uv1 = wp * _RippleScale + float2(t * 1.1, t * .65);
                float2 uv2 = float2(wp.x * .82 - wp.y * .57, wp.x * .57 + wp.y * .82) * (_RippleScale * 1.68) + float2(-t * .85, t * 1.25) + .37;
                half3 n1 = UnpackNormal(SAMPLE_TEXTURE2D(_Ripples, sampler_Ripples, uv1));
                half3 n2 = UnpackNormal(SAMPLE_TEXTURE2D(_Ripples, sampler_Ripples, uv2));
                half2 slope = (n1.xy + n2.xy) * (_RippleStrength * breeze);
                half3 normal = normalize(half3(slope.x, 1.0h, slope.y));
                half3 calmNormal = normalize(half3(slope.x * .25h, 1.0h, slope.y * .25h));

                half3 view = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half ndotv = saturate(dot(calmNormal, view));
                half facing = 1.0h - ndotv;
                // Grazing mist & night-sky reflection so water reads clearly as glassy reflective liquid from every direction.
                half fresnel = lerp(_BaseReflect, _MaxReflect, facing * facing * facing);

                half3 reflected = reflect(-view, normal);
                half3 calmRefl = reflect(-view, calmNormal);
                half skyElev = sqrt(saturate(calmRefl.y * .72h + reflected.y * .28h));
                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, skyElev);

                // Moonlit cloud reflection + crisp omnidirectional ripple-crest sky sheen (so water shimmers even when facing away from the moon).
                float2 reflDeck = calmRefl.xz / (max(calmRefl.y, .05) + .22);
                float cloud = Noise(reflDeck * 1.35 + float2(2.3, -1.7)) * .6 + Noise(reflDeck * 3.1 + float2(-4.1, 3.2)) * .4;
                sky *= lerp(1.0h - _CloudReflect * .30h, 1.0h + _CloudReflect * .95h, smoothstep(.24, .70, cloud));
                half waveFacet = saturate((n1.x + n2.y) * 1.05h + .5h);
                half waveCrest = pow(waveFacet, 2.4h);
                sky += _Horizon.rgb * waveCrest * .52h;

                Light moon = GetMainLight();
                half3 halfVec = SafeNormalize(moon.direction + view);
                half sheen = pow(saturate(dot(normal, halfVec)), 24.0h) * _MoonSheen;
                half glint = pow(saturate(dot(normal, halfVec)), 200.0h) * _Glint;
                // Overhead cloud-deck bounce light so ripples catch subtle silver glints from every compass direction (e.g. facing south in Swamp/Creek).
                half3 skyFillDir = SafeNormalize(half3(-moon.direction.x * .4h, .78h, -moon.direction.z * .4h));
                half3 fillHalf = SafeNormalize(skyFillDir + view);
                half skySheen = pow(saturate(dot(normal, fillHalf)), 18.0h) * _MoonSheen * .42h;
                half skyGlint = pow(saturate(dot(normal, fillHalf)), 96.0h) * _Glint * .18h;

                float murkNoise = Noise(wp * .11 + 5.1) * .55 + Noise(wp * .43 - 9.4) * .45;
                half3 body = lerp(_BodyColor.rgb, _MurkColor.rgb, smoothstep(.28, .74, murkNoise) * _MurkAmount);
                body *= (moon.color * .55h + .78h);

                half3 color = lerp(body, sky, fresnel) + moon.color * (sheen + glint) + _Horizon.rgb * (skySheen + skyGlint);
                half alpha = saturate(lerp(_Alpha, 1.0h, fresnel * .85h) + glint * .2h);
                color = MixFog(color, i.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
