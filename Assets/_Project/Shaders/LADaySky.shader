Shader "ProjectHollywood/LA day sky"
{
    // A clear Southern California afternoon, all procedural (no textures): deep blue overhead fading to a pale, hazy
    // horizon that meets the scene's fog colour (so the hills and the draw distance never show a seam), a hot sun disc lined
    // up with the scene's sun (bright enough to bloom), and fair-weather cumulus on a flat plane overhead, bunching toward
    // the horizon, lit on the sun's side and greyer underneath. About as cheap as the night sky: one fbm for the cloud
    // shape and a short one for their shading.
    Properties
    {
        _Zenith("Sky overhead", Color) = (.2,.45,.86,1)
        _Horizon("Sky at the horizon", Color) = (.66,.8,.94,1)
        _Haze("Haze at the horizon (fog colour)", Color) = (.78,.85,.92,1)
        _HazeHeight("Haze height (0-1 of the sky)", Float) = .09
        _SunDirection("Sun direction", Vector) = (-.3,.75,-.6,0)
        _SunColor("Sun colour", Color) = (1,.95,.85,1)
        _SunSize("Sun size (degrees across)", Float) = 1.4
        _SunBrightness("Sun brightness", Float) = 18
        _SunGlow("Glow round the sun", Float) = .35
        _CloudCover("Cloud cover", Range(0,1)) = .42
        _CloudColor("Cloud tops", Color) = (1,1,1,1)
        _CloudShade("Cloud undersides", Color) = (.66,.72,.82,1)
        _CloudScale("Cloud size (bigger = smaller clouds)", Float) = .55
        _CloudSpeed("Cloud drift", Float) = .004
        _Ground("Below the horizon", Color) = (.56,.6,.58,1)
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
            float4 _Zenith, _Horizon, _Haze, _SunDirection, _SunColor, _CloudColor, _CloudShade, _Ground;
            float _HazeHeight, _SunSize, _SunBrightness, _SunGlow, _CloudCover, _CloudScale, _CloudSpeed;

            float hash2(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash2(i), hash2(i + float2(1, 0)), f.x), lerp(hash2(i + float2(0, 1)), hash2(i + 1), f.x), f.y);
            }
            float fbm(float2 p, int octaves)
            {
                float sum = 0, amp = .5, norm = 0;
                for (int k = 0; k < octaves; k++) { sum += noise2(p) * amp; norm += amp; p = p * 2.03 + float2(17.1, 9.3); amp *= .5; }
                return sum / norm;
            }

            v2f vert(appdata v) { v2f o; o.position = UnityObjectToClipPos(v.vertex); o.direction = v.vertex.xyz; return o; }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float3 sun = normalize(_SunDirection.xyz);
                float up = d.y;
                // Overhead to horizon, with the blue deepening fast above the haze.
                float t = saturate(up);
                float3 sky = lerp(_Horizon.rgb, _Zenith.rgb, pow(t, .55));
                // The haze band at the horizon blends into the fog colour (and below it, the ground haze).
                float haze = 1 - smoothstep(0, _HazeHeight, up);
                sky = lerp(sky, _Haze.rgb, haze * .85);
                if (up < 0) sky = lerp(_Haze.rgb, _Ground.rgb, saturate(-up * 6));

                // The sun and its glow (the glow brightens the sky round it, and the haze toward it).
                float cosSun = dot(d, sun);
                float radius = radians(_SunSize * .5);
                float disc = smoothstep(cos(radius * 1.25), cos(radius * .85), cosSun);
                float glow = pow(saturate(cosSun), 24) * _SunGlow + pow(saturate(cosSun), 4) * _SunGlow * .25;
                sky += _SunColor.rgb * glow;

                // Cumulus on a plane overhead: they crowd together toward the horizon and fade into the haze there.
                if (up > .015)
                {
                    float2 plane = d.xz / (up + .12) * _CloudScale;
                    float2 drift = float2(_Time.y * _CloudSpeed, _Time.y * _CloudSpeed * .37);
                    float shape = fbm(plane + drift, 5);
                    // Puffy: a soft threshold on the shape, with billows from a finer layer.
                    float billow = fbm(plane * 2.3 + drift * 1.7 + 4.7, 3);
                    // The mix sits round 0.5: the cover moves the threshold so about that share of the sky is cloud.
                    float thr = lerp(.66, .36, _CloudCover);
                    float density = smoothstep(thr - .05, thr + .13, shape * .72 + billow * .28);
                    // Lit from the sun's side: sample the shape a little toward the sun; denser there = in shadow.
                    float2 toSun = normalize(sun.xz + 1e-4) * .18;
                    float shadow = saturate((fbm(plane + drift + toSun, 3) - shape) * 2.6 + .5);
                    float3 cloud = lerp(_CloudColor.rgb, _CloudShade.rgb, shadow * .8 + (1 - smoothstep(0, .4, density)) * .15);
                    // Silver lining toward the sun.
                    cloud += _SunColor.rgb * pow(saturate(cosSun), 12) * (1 - density) * .6;
                    float fade = smoothstep(.015, .16, up);
                    sky = lerp(sky, cloud, density * fade * .96);
                    // Clouds in front of the sun dim its disc.
                    disc *= 1 - density * fade;
                }
                sky += _SunColor.rgb * disc * _SunBrightness;
                return half4(sky, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
