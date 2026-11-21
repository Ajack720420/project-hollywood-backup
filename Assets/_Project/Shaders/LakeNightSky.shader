Shader "ProjectHollywood/Lake night sky"
{
    // Cristal Lake's sky (2026-11-07): the Detroit overcast night shader with its clouds redone. Detroit's strongly warped
    // fbm drew marbled smoke swirls; over the lake that read as wisps of smoke, not weather. Here a low-frequency field decides
    // where the cloud banks are (with clear sky between, stars showing), a lightly warped detail field gives them puffy edges,
    // and the light follows the moon: thin edges silver near it, dense cores dark, the deck a touch lighter toward it, so
    // the banks read as moonlit cloud drifting across the moon. Everything else (moon, stars, horizon fog match) is unchanged.
    // About 10 noise lookups a sky pixel.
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
        _RidgeHeight("Hills height (degrees, 0 = no hills)", Float) = 0
        _RidgePeak("Extra height at the peak (degrees)", Float) = 0
        _RidgePeakDirection("Peak direction", Vector) = (0,0,1,0)
        _RidgeColor("Hills colour", Color) = (.02,.018,.035,1)
        _RidgeLights("Hillside house lights", Float) = 0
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
            float4 _Zenith, _Horizon, _MoonDirection, _MoonColor, _GlowColor, _GlowDirection, _CloudColor, _RidgePeakDirection, _RidgeColor;
            float _MoonSize, _MoonBrightness, _GlowHeight, _CloudCover, _CloudSpeed, _Stars, _RidgeHeight, _RidgePeak, _RidgeLights;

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

                // Clouds on a flat deck overhead: banks where the slow, large field is high; puffy edges from a lightly warped detail field.
                float2 deck = d.xz / (max(up, 0) + .12);
                float2 wind = float2(1, .35) * _Time.y * _CloudSpeed;
                float2 warp = float2(fbm(deck * .7 + wind * .4, 2), fbm(deck * .7 + float2(5.2, 1.3) - wind * .25, 2)) - .5;
                float banks = fbm(deck * .38 + wind * .7 + float2(11.3, 4.7), 2);
                float detail = fbm(deck * 2.1 + warp * .55 + wind, 4);
                float shape = lerp(detail, banks, .5);
                float threshold = lerp(.62, .4, _CloudCover);
                float cover = smoothstep(threshold - .05, threshold + .11, shape);
                cover *= smoothstep(-.02, .14, up);              // no clouds below the horizon; thinning into the haze
                float thick = smoothstep(threshold + .02, threshold + .22, shape);
                // Lighting: moonlit silver on the thin edges near the moon, dark dense cores, the deck lighter toward the moon.
                float moonDot = dot(d, moonDir);
                float behind = pow(saturate(moonDot), 10), near = pow(saturate(moonDot * .5 + .5), 3);
                float3 cloud = _CloudColor.rgb * lerp(1.35, .7, thick) * (.8 + .5 * near);
                cloud += _MoonColor.rgb * behind * (1 - thick) * .55;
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

                // Optional hills on the horizon (the After-Party's LA): a dark ridge all round, rising to a peak in one
                // direction, hazy toward its foot where the city glow lights the mist, with the odd lit window on its slopes.
                UNITY_BRANCH if (_RidgeHeight > 0)
                {
                    float az = atan2(d.z, d.x), deg = degrees(asin(clamp(up, -1, 1)));
                    float peak = pow(saturate(dot(flat, normalize(_RidgePeakDirection.xz + 1e-5))), 5);
                    float ridge = _RidgeHeight * (.45 + .55 * fbm(float2(az * 3.2, 1.7), 4)) + _RidgePeak * peak * (.8 + .2 * fbm(float2(az * 9, 4.1), 2));
                    float hill = 1 - smoothstep(ridge - .12, ridge + .12, deg);
                    float haze = exp(-max(deg, 0) / max(ridge, .5) * 2.4);
                    float3 hills = lerp(_RidgeColor.rgb, unity_FogColor.rgb, haze * .7);
                    // House lights: a small dot in some half-degree cells, only well below the ridgeline.
                    float2 grid = float2(degrees(az) * 2, deg * 2);
                    float2 cellId = floor(grid), offset = frac(grid) - .5 - (float2(hash2(cellId + 31), hash2(cellId + 47)) - .5) * .6;
                    float window = step(.955, hash2(cellId + 19)) * smoothstep(.14, .05, length(offset)) * step(deg, ridge - .6) * step(.4, deg);
                    hills += window * _RidgeLights * float3(1, .74, .46) * (.35 + .65 * hash2(cellId + 5)) * (1 - haze * .6);
                    colour = lerp(colour, hills, hill);
                }
                return half4(colour, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
