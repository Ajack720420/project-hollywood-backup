Shader "ProjectHollywood/Pool water"
{
    // Sunlit water without a depth or opaque texture, so it costs a phone two texture reads: two scrolling ripple samples
    // for a moving surface, the sky reflected by Fresnel (from the sky's own two colours, no probe), a hard sun glint, and a
    // body the tiled floor shows through, with a faint moving net of caustics. The ripples read in world space, so pools and
    // fountains of any shape and size match without UVs.
    // Depth (2026-11-04: the pools read as an inch deep): each material knows how deep its water is, as a plane in world
    // space (_DepthPlane: depth = x*worldX + y*worldZ + z, so a pool sloping to a deep end is one plane). The path the light
    // travels down to the floor and back is worked out from that depth and the refracted view angle, and the water absorbs
    // along it: clear turquoise over the shallow steps, deep blue over the deep end, the floor fading out with depth.
    Properties
    {
        _Ripples("Ripple normals", 2D) = "bump" {}
        _RippleScale("Ripple tiles per metre", Float) = .25
        _RippleStrength("Ripple strength", Float) = .55
        _Body("Body colour", Color) = (.01, .12, .19, 1)
        _Alpha("Opacity looking straight down", Range(0, 1)) = .55
        _Zenith("Sky overhead", Color) = (.24, .47, .82, 1)
        _Horizon("Sky at the horizon", Color) = (.66, .77, .88, 1)
        _Glint("Sun glint", Float) = 14
        _Caustics("Caustics", Float) = .22
        _DepthPlane("Depth plane (m = x*X + y*Z + z)", Vector) = (0, 0, .4, 0)
        _Murk("Absorption per metre of path", Float) = .55
        _Shallow("Colour over the shallows", Color) = (.05, .42, .5, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Pool water"
            Cull Back ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "RainRipples.hlsl"
            #include "SwimWaves.hlsl"

            float _SunShowerRain, _SunShowerFlash;
            TEXTURE2D(_Ripples); SAMPLER(sampler_Ripples);
            CBUFFER_START(UnityPerMaterial)
                float _RippleScale;
                half _RippleStrength;
                half4 _Body;
                half _Alpha;
                half4 _Zenith;
                half4 _Horizon;
                half _Glint;
                half _Caustics;
                float4 _DepthPlane;
                half _Murk;
                half4 _Shallow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half fog : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.positionWS.xz * _RippleScale;
                float t = _Time.y;
                half3 a = UnpackNormal(SAMPLE_TEXTURE2D(_Ripples, sampler_Ripples, uv + float2(.031, .019) * t));
                half3 b = UnpackNormal(SAMPLE_TEXTURE2D(_Ripples, sampler_Ripples, uv * 1.73 + float2(-.027, .043) * t + .37));
                float2 rain = RainRipples(i.positionWS.xz, t) * .3 * _SunShowerRain;
                rain += SwimWaves(i.positionWS.xz, t);   // the surface bending round swimmers
                half3 normal = normalize(half3((a.x + b.x) * _RippleStrength + rain.x, 1, (a.y + b.y) * _RippleStrength + rain.y));

                half3 view = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half facing = 1 - saturate(dot(normal, view));
                half fresnel = .02 + .98 * facing * facing * facing * facing * facing;
                half3 reflected = reflect(-view, normal);
                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, sqrt(saturate(reflected.y))) * (1 + _SunShowerFlash * 1.5);

                Light sun = GetMainLight();
                half glint = pow(saturate(dot(reflected, sun.direction)), 700) * _Glint;
                half net = saturate(1 - abs(a.x - b.y) * 4);
                // Light from the floor travels down and back up through the water, bent towards the vertical as it enters.
                float depth = max(.05, dot(float3(i.positionWS.x, i.positionWS.z, 1), _DepthPlane.xyz));
                half cosIn = saturate(view.y);
                half cosOut = sqrt(saturate(1 - (1 - cosIn * cosIn) / 1.7689));
                half path = depth / max(cosOut, .25) * 2;
                half murk = 1 - exp(-path * _Murk);
                half3 tint = lerp(_Shallow.rgb, _Body.rgb, saturate(murk * 1.15));
                half3 body = tint * (sun.color * .6 + .55) + sun.color * (net * net * net * net) * _Caustics * (1 - murk * .6);

                half3 color = lerp(body, sky, fresnel) + sun.color * glint;
                half alpha = saturate(lerp(max(_Alpha * .45, murk), 1, fresnel) + glint);
                color = MixFog(color, i.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
