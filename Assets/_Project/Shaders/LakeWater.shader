Shader "ProjectHollywood/Lake water"
{
    // Sunlit water without a depth or opaque texture, so it costs a phone two texture reads: two scrolling ripple samples
    // for a moving surface, the sky reflected by Fresnel (from the sky's own two colours, no probe), a hard sun glint, and a
    // body the tiled floor shows through, with a faint moving net of caustics. The ripples read in world space, so pools and
    // fountains of any shape and size match without UVs.
    // Depth (2026-11-04: the pools read as an inch deep): each material knows how deep its water is, as a plane in world
    // space (_DepthPlane: depth = x*worldX + y*worldZ + z, so a pool sloping to a deep end is one plane). The path the light
    // travels down to the floor and back is worked out from that depth and the refracted view angle, and the water absorbs
    // along it: clear turquoise over the shallow steps, deep blue over the deep end, the floor fading out with depth.
    // Cristal Lake (2026-11-07): the pool water with the two things that make a lake read as a lake at night. The far shore's
    // treeline mirrored in it: the reflected ray is traced across the water to the ring of trees round the lake (an ellipse at
    // the origin, _Shore.xy) and, where it would meet them below their height (_Shore.z, jagged along the ring like pine tops),
    // it reflects the dark wall of trees instead of the sky. And the moon laid on the water as a broad soft smear under the
    // hard glint. A few more ALU, no extra texture reads.
    Properties
    {
        _Ripples("Ripple normals", 2D) = "bump" {}
        _RippleScale("Ripple tiles per metre", Float) = .95
        _RippleStrength("Ripple strength", Float) = .16
        _Body("Body colour", Color) = (.01, .12, .19, 1)
        _Alpha("Opacity looking straight down", Range(0, 1)) = .55
        _Zenith("Sky overhead", Color) = (.24, .47, .82, 1)
        _Horizon("Sky at the horizon", Color) = (.66, .77, .88, 1)
        _Glint("Sun glint", Float) = 14
        _Caustics("Caustics", Float) = .22
        _DepthPlane("Depth plane (m = x*X + y*Z + z)", Vector) = (0, 0, .4, 0)
        _Murk("Absorption per metre of path", Float) = .55
        _Shallow("Colour over the shallows", Color) = (.05, .42, .5, 1)
        _Shore("Tree ring (x, z half-axes, tree height m)", Vector) = (74, 58, 15, 0)
        _TreeColor("Treeline reflection", Color) = (.004, .006, .008, 1)
        _MoonGlow("Broad moon reflection", Float) = .35
        _DryBoatMask("Dry boat interior mask", 2D) = "black" {}
        _DryBoatBounds("Dry boat centre XZ and beam/length", Vector) = (0,0,0,0)
        _DryBoatAxes("Dry boat across XZ / along XZ", Vector) = (1,0,0,1)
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
            TEXTURE2D(_DryBoatMask); SAMPLER(sampler_DryBoatMask);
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
                float4 _Shore;
                half4 _TreeColor;
                half _MoonGlow;
                float4 _DryBoatBounds;
                float4 _DryBoatAxes;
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
                // The static rowboat displaces the lake inside its hull. Only its small footprint needs this mask read.
                if (_DryBoatBounds.w > 0)
                {
                    float2 delta = i.positionWS.xz - _DryBoatBounds.xy;
                    float2 boat = float2(dot(delta, _DryBoatAxes.xy), dot(delta, _DryBoatAxes.zw));
                    float2 maskUV = boat / _DryBoatBounds.zw + .5;
                    if (all(maskUV >= 0) && all(maskUV <= 1))
                        clip(.1h - SAMPLE_TEXTURE2D(_DryBoatMask, sampler_DryBoatMask, maskUV).r);
                }
                float2 uv = i.positionWS.xz * _RippleScale;
                float2 uv2 = float2(uv.x * .86 - uv.y * .51, uv.x * .51 + uv.y * .86) * 1.37;
                float t = _Time.y;
                half3 a = UnpackNormal(SAMPLE_TEXTURE2D(_Ripples, sampler_Ripples, uv + float2(.031, .019) * t));
                half3 b = UnpackNormal(SAMPLE_TEXTURE2D(_Ripples, sampler_Ripples, uv2 + float2(-.027, .043) * t + .37));
                float2 rain = RainRipples(i.positionWS.xz, t) * .3 * _SunShowerRain;
                rain += SwimWaves(i.positionWS.xz, t);   // the surface bending round swimmers
                half2 slope = half2((a.x + b.x) * _RippleStrength + rain.x, (a.y + b.y) * _RippleStrength + rain.y);
                half3 normal = normalize(half3(slope.x, 1, slope.y));
                half3 calmNormal = normalize(half3(slope.x * .18, 1, slope.y * .18));

                half3 view = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half facing = 1 - saturate(dot(calmNormal, view));
                half fresnel = .10 + .90 * facing * facing * facing * facing;
                half3 reflected = reflect(-view, normal);
                half3 calmReflected = reflect(-view, calmNormal);
                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, sqrt(saturate(calmReflected.y * .7 + reflected.y * .3))) * (1 + _SunShowerFlash * 1.5);

                // The treeline across the water: distance along the reflected ray to the tree ring, then the trees' height at
                // that distance as a tangent, compared with the reflected ray's own climb.
                float2 r2 = calmReflected.xz; float rl = max(length(r2), 1e-4); r2 /= rl;
                float2 inv = 1 / max(_Shore.xy, 1);
                float2 po = i.positionWS.xz * inv, rd = r2 * inv;
                float qa = dot(rd, rd), qb = 2 * dot(po, rd), qc = dot(po, po) - 1;
                float dist = max((-qb + sqrt(max(qb * qb - 4 * qa * qc, 0))) / (2 * qa), 1);
                float az = atan2(r2.y, r2.x);
                float tips = abs(frac(az * 41 + sin(az * 7) * .6) - .5) * 2;          // pine tops along the ring
                float jag = .78 + .14 * sin(az * 5.3 + 1.1) + .1 * tips * tips;
                float reflY = max(lerp(view.y, max(calmReflected.y, 0), .35), 0);
                half trees = (1 - smoothstep(.55, 1.35, (reflY / rl) / (_Shore.z * jag / dist))) * saturate(1 + calmReflected.y * 4);
                sky = lerp(sky, _TreeColor.rgb, trees * .72);

                Light sun = GetMainLight();
                sky += sun.color * pow(saturate(dot(reflected, sun.direction)), 60) * _MoonGlow * (1 - trees);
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
