Shader "ProjectHollywood/Detroit overcast night"
{
    // The Detroit night sky, all procedural (no textures): a deep blue gradient; a broken cloud deck on a flat plane
    // overhead (so clouds bunch toward the horizon), drifting slowly, with silver edges where the moon is behind them
    // and a warm underglow from the city's sodium lights; that light pollution as a low amber band above the treeline;
    // a large soft moon (bright enough to bloom) lined up with the scene's moonlight; and twinkling stars in the gaps.
    // At the horizon it fades into the scene's fog colour, so geometry cut off by the draw distance never shows a seam.
    // About 30 hash lookups a sky pixel and no extra passes, so it costs next to nothing on a phone.
    Properties
    {
        _Zenith("Midnight sky", Color) = (.006,.012,.026,1)
        _Horizon("Mist horizon", Color) = (.032,.047,.064,1)
        _MoonDirection("Moon direction", Vector) = (.3,.65,.4,0)
        _MoonColor("Moon colour", Color) = (.86,.9,1,1)
        _MoonSize("Moon size (degrees across)", Float) = 2.6
        _MoonBrightness("Moon brightness", Float) = 2.4
        _GlowColor("City glow (sodium)", Color) = (.17,.1,.05,1)
        _GlowDirection("Brightest city glow direction", Vector) = (-.6,0,-.8,0)
        _GlowHeight("City glow height", Float) = 7
        _CloudCover("Cloud cover", Range(0,1)) = .58
        _CloudColor("Cloud colour", Color) = (.085,.09,.112,1)
        _CloudSpeed("Cloud drift", Float) = .006
        _Stars("Star brightness", Float) = .5
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            float4 _Zenith, _Horizon, _MoonDirection, _MoonColor, _GlowColor, _GlowDirection, _CloudColor;
            float _MoonSize, _MoonBrightness, _GlowHeight, _CloudCover, _CloudSpeed, _Stars;

            float hash2(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash2(i), hash2(i + float2(1, 0)), f.x), lerp(hash2(i + float2(0, 1)), hash2(i + 1), f.x), f.y);
            }
            float fbm(float2 p, int octaves)
            {
                float sum = 0, amp = .5, norm = 0;
                for (int k = 0; k < octaves; k++) { sum += noise2(p) * amp; norm += amp; p = p * 2.07 + float2(17.1, 9.3); amp *= .5; }
                return sum / norm;
            }

            v2f vert(appdata v) { v2f o; o.position = UnityObjectToClipPos(v.vertex); o.direction = v.vertex.xyz; return o; }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float up = d.y, elevation = saturate(up);
                float3 moonDir = normalize(_MoonDirection.xyz);
                float3 sky = lerp(_Horizon.rgb, _Zenith.rgb, pow(elevation, .45));

                // City glow: sodium light scattered in the haze, low over the treeline, strongest toward downtown.
                float2 flat = normalize(d.xz + 1e-5);
                float toward = dot(flat, normalize(_GlowDirection.xz + 1e-5)) * .5 + .5;
                float glowBand = exp(-max(up, 0) * 57.3 / max(_GlowHeight, .5));
                float3 glow = _GlowColor.rgb * glowBand * (.35 + .65 * toward * toward);
                sky += glow;

                // Clouds on a flat deck overhead: projected, so they thin into streaks toward the horizon.
                float2 deck = d.xz / (max(up, 0) + .09);
                float2 wind = float2(1, .35) * _Time.y * _CloudSpeed;
                float2 warp = float2(fbm(deck * 1.1 + wind * .5, 2), fbm(deck * 1.1 + float2(5.2, 1.3) - wind * .3, 2));
                float shape = fbm(deck * 2.4 + warp * 1.8 + wind, 4);
                // fbm sits near 0.5 with a narrow spread: the threshold moves round the middle with the cover setting.
                float threshold = lerp(.66, .34, _CloudCover);
                float cover = smoothstep(threshold - .11, threshold + .15, shape);
                cover *= smoothstep(-.02, .1, up);              // no clouds below the horizon
                float thick = smoothstep(.45, 1, cover);
                // Lighting: moonlit silver where the moon sits behind thin cloud, a warm underglow from the city low down.
                float moonDot = dot(d, moonDir);
                float behind = pow(saturate(moonDot), 18);
                float3 cloud = _CloudColor.rgb * (.75 + .5 * (1 - thick));
                cloud += _MoonColor.rgb * behind * (1 - thick) * .32;
                cloud += _GlowColor.rgb * (glowBand * .9 + .25) * (.6 + .4 * toward);
                // Moon: a large soft disc with faint maria, and a corona that the clouds scatter.
                float moonRadius = radians(_MoonSize * .5);
                float angle = acos(clamp(moonDot, -1, 1));
                float disc = 1 - smoothstep(moonRadius * .9, moonRadius * 1.05, angle);
                float3 side = normalize(cross(moonDir, float3(0, 1, 0)) + 1e-5), top = cross(side, moonDir);
                float2 face = float2(dot(d, side), dot(d, top)) / max(moonRadius, 1e-4);
                float maria = 1;
                UNITY_BRANCH if (disc > 0) maria = .78 + .22 * fbm(face * 2.3 + 3.1, 3);   // only on the disc itself
                float limb = sqrt(saturate(1 - dot(face, face) * .9));
                float3 moon = _MoonColor.rgb * _MoonBrightness * disc * maria * (.65 + .35 * limb);
                float corona = exp(-angle / max(moonRadius * 2.5, 1e-4)) * .3 + exp(-angle * 6) * .07;
                sky += _MoonColor.rgb * corona;
                // Stars, fewer down in the city glow, twinkling.
                float2 cell = floor(float2(atan2(d.z, d.x) * 260, up * 420));
                float star = step(.9965, hash2(cell)) * smoothstep(.12, .55, up);
                float twinkle = .55 + .45 * sin(_Time.y * (2 + hash2(cell + 7) * 4) + hash2(cell + 3) * 6.28);
                sky += star * twinkle * _Stars * (.2 + .8 * hash2(cell + 11)) * (1 - glowBand);
                // Compose: the moon over the sky, then the clouds over both (thin cloud lets the moon glow through).
                sky += moon * step(0, up);
                float3 colour = lerp(sky, cloud + moon * (1 - thick) * .25 + _MoonColor.rgb * corona * .6, cover * .92);
                // At and below the horizon the sky is the scene's fog colour, exactly what fully fogged ground and trees
                // look like, so the camera's mist-limited draw distance never shows a seam; it lifts into the sky by ~7 degrees.
                colour = lerp(unity_FogColor.rgb, colour, smoothstep(-.02, .12, up));
                return half4(colour, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
