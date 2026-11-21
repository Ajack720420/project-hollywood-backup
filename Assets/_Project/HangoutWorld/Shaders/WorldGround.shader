Shader "ProjectHollywood/World Ground"
{
    // The open world's ground (HangoutWorldBuilder.Terrain): lush moonlit grass, cool dark organic loam/gravel (desaturated
    // so earth never reads as orange-brown mud), pale moonlit limestone sand, crisp snow, and automatic slope-driven slate/granite
    // cliff rock. Grass is the base; R = dark loam/gravel, G = snow, B = pale sand, A = ambient shade; UV1.x = sage dryness,
    // UV1.y = cultivated field/orchard furrows.
    Properties
    {
        _GrassMap("Grass", 2D) = "white" {} _GrassNormal("Grass normal", 2D) = "bump" {}
        _DirtMap("Dirt", 2D) = "white" {} _DirtNormal("Dirt normal", 2D) = "bump" {}
        _SnowMap("Snow", 2D) = "white" {} _SnowNormal("Snow normal", 2D) = "bump" {}
        _SandMap("Sand", 2D) = "white" {} _SandNormal("Sand normal", 2D) = "bump" {}
        _RockMap("Slope rock", 2D) = "white" {} _RockNormal("Slope rock normal", 2D) = "bump" {}
        _GrassTint("Grass tint", Color) = (.46,.49,.52,1) _DryTint("Sage grass tint", Color) = (.54,.52,.50,1)
        _DirtTint("Loam / gravel tint", Color) = (.42,.44,.45,1) _SnowTint("Snow tint", Color) = (.86,.89,.92,1)
        _SandTint("Moonlit sand tint", Color) = (.68,.69,.67,1) _RockTint("Rock tint", Color) = (.52,.54,.57,1)
        _Tiling("Metres per tile", Float) = 4.5
        _BumpScale("Normal strength", Float) = .88
        _Smoothness("Smoothness", Range(0,1)) = .14
        _SnowSmoothness("Snow smoothness", Range(0,1)) = .44
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "World ground" Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_GrassMap); SAMPLER(sampler_GrassMap); TEXTURE2D(_GrassNormal); SAMPLER(sampler_GrassNormal);
            TEXTURE2D(_DirtMap); SAMPLER(sampler_DirtMap); TEXTURE2D(_DirtNormal); SAMPLER(sampler_DirtNormal);
            TEXTURE2D(_SnowMap); SAMPLER(sampler_SnowMap); TEXTURE2D(_SnowNormal); SAMPLER(sampler_SnowNormal);
            TEXTURE2D(_SandMap); SAMPLER(sampler_SandMap); TEXTURE2D(_SandNormal); SAMPLER(sampler_SandNormal);
            TEXTURE2D(_RockMap); SAMPLER(sampler_RockMap); TEXTURE2D(_RockNormal); SAMPLER(sampler_RockNormal);
            CBUFFER_START(UnityPerMaterial)
                float4 _GrassMap_ST, _GrassTint, _DryTint, _DirtTint, _SnowTint, _SandTint, _RockTint;
                float _Tiling, _BumpScale, _Smoothness, _SnowSmoothness;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv1 : TEXCOORD1; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 tangentWS : TEXCOORD2; half4 color : TEXCOORD3; half2 extra : TEXCOORD4; half4 fogLight : TEXCOORD5; };
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p) { float2 c = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f); return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + 1), f.x), f.y); }
            Varyings Vert(Attributes v)
            {
                Varyings o; VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS; o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
                o.color = v.color; o.extra = v.uv1;
                o.fogLight = half4(ComputeFogFactor(p.positionCS.z), VertexLighting(p.positionWS, o.normalWS));
                return o;
            }
            half4 Frag(Varyings v) : SV_Target
            {
                float2 wp = v.positionWS.xz;
                float2 uv = wp / max(_Tiling, .01);
                float2 uvB = float2(uv.y * .86 - uv.x * .51, uv.x * .51 + uv.y * .86) * .33 + 17.3;
                float macro = Noise(wp * .016) * .55 + Noise(wp * .048 + 7.1) * .45;
                float meso = Noise(wp * .19 + 3.4) * .6 + Noise(wp * .61 - 11.2) * .4;

                // Natural velvety moonlit forest/meadow grass with emerald-to-sage variation (never neon AstroTurf, never muddy brown).
                half3 grassRaw = lerp(SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, uv).rgb, SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, uvB).rgb, macro * .58);
                half grassLum = dot(grassRaw, half3(.299, .587, .114));
                grassRaw = lerp(grassRaw, grassLum.xxx, .16);
                float dryVar = saturate(v.extra.x + (macro - .5) * .28 + (meso - .5) * .14);
                half3 grass = grassRaw * lerp(_GrassTint.rgb, _DryTint.rgb, dryVar) * lerp(.78, 1.18, macro * .65 + meso * .35);

                // Dark organic forest loam / cool charcoal rail ballast: desaturated so earth never reads as orange-brown mud.
                half3 dirtRaw = lerp(SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, uv).rgb, SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, uvB).rgb, macro * .55);
                half dirtLum = dot(dirtRaw, half3(.299, .587, .114));
                dirtRaw = lerp(dirtRaw, dirtLum.xxx, .78);
                half3 dirt = dirtRaw * _DirtTint.rgb * lerp(.74, 1.18, macro * .65 + meso * .35);

                // Crisp moonlit silver-white snow with wind-drift waves.
                float drift = Noise(float2(wp.x * .07 + wp.y * .02, wp.y * .03 - wp.x * .01)) * .6 + Noise(wp * .22) * .4;
                half3 snow = lerp(SAMPLE_TEXTURE2D(_SnowMap, sampler_SnowMap, uv * .55).rgb, SAMPLE_TEXTURE2D(_SnowMap, sampler_SnowMap, uvB * .65).rgb, .4) * _SnowTint.rgb;
                snow *= lerp(.90, 1.06, drift);

                // Cool pale moonlit Mojave desert sand & dusty limestone (heavily desaturated mineral stone-sand, zero orange-brown mud!).
                half3 sandRaw = lerp(SAMPLE_TEXTURE2D(_SandMap, sampler_SandMap, uv * .85).rgb, SAMPLE_TEXTURE2D(_SandMap, sampler_SandMap, uvB * .9).rgb, macro * .55);
                half sandLum = dot(sandRaw, half3(.299, .587, .114));
                sandRaw = lerp(sandRaw, sandLum.xxx, .86);
                float strata = sin(v.positionWS.y * 1.15 + macro * 4.0) * .5 + .5;
                half3 sand = sandRaw * _SandTint.rgb * lerp(half3(.86, .87, .89), half3(1.12, 1.11, 1.07), macro * .55 + strata * .45);

                // Cool weathered slate/granite cliff rock with true triplanar mapping (zero stretching on steep canyon walls & riverbanks).
                float3 nAbs = abs(normalize(v.normalWS));
                float3 blendW = pow(nAbs, 4.0);
                blendW /= max(blendW.x + blendW.y + blendW.z, 1e-4);
                float rockScale = .16;
                half3 rockX = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, float2(v.positionWS.z, v.positionWS.y) * rockScale).rgb;
                half3 rockY = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, wp * rockScale).rgb;
                half3 rockZ = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, float2(v.positionWS.x, v.positionWS.y) * rockScale).rgb;
                half3 rockRaw = rockX * blendW.x + rockY * blendW.y + rockZ * blendW.z;
                half rockLum = dot(rockRaw, half3(.299, .587, .114));
                half3 rock = lerp(rockRaw, rockLum.xxx, .78) * _RockTint.rgb * lerp(.76, 1.18, strata * .55 + meso * .45);

                float wDirt = saturate(v.color.r), wSnow = saturate(v.color.g), wSand = saturate(v.color.b);
                float patch = meso * .6 + Noise(wp * 1.85) * .4;
                wDirt = saturate(wDirt + (patch - .5) * .72 * wDirt * (1 - wDirt) * 4);
                wSnow = saturate(wSnow + (patch - .5) * .72 * wSnow * (1 - wSnow) * 4);
                wSand = saturate(wSand + (patch - .5) * .72 * wSand * (1 - wSand) * 4);

                half3 normal = normalize(v.normalWS);
                float slopeRaw = saturate((.91 - normal.y) / .20);
                float wRock = saturate(slopeRaw + (patch - .5) * .45 * slopeRaw * (1 - slopeRaw) * 4);
                float snowKeep = saturate(wSnow * (1.0 - wRock * .82));

                half3 albedo = grass;
                albedo = lerp(albedo, dirt, wDirt);
                albedo = lerp(albedo, sand, wSand);

                // Cultivated green crop / orchard row striping in Farmland & Orange Groves (rich greens, not brown mud).
                float field = saturate(v.extra.y);
                UNITY_BRANCH if (field > .01)
                {
                    float parcel = Noise(floor(wp / 95.0) * 3.7);
                    float ang = parcel > .5 ? 0.0 : 1.5707;
                    float coord = wp.x * cos(ang) + wp.y * sin(ang);
                    float furrow = sin(coord * 2.1 + macro * 1.2) * .5 + .5;
                    half3 ridgeTint = lerp(half3(.68, .76, .66), half3(1.16, 1.22, 1.04), furrow);
                    albedo = lerp(albedo, albedo * ridgeTint, field * .65);
                }

                // Cool moonlit cliff rock (pale limestone tint in desert, crisp charcoal granite everywhere else).
                half3 rockBiomed = lerp(rock, rock * half3(1.06, 1.04, .98), wSand);
                albedo = lerp(albedo, rockBiomed, wRock * .90);
                albedo = lerp(albedo, snow, snowKeep);
                albedo *= lerp(.52, 1.06, saturate(v.color.a));

                half3 nGrass = UnpackNormalScale(SAMPLE_TEXTURE2D(_GrassNormal, sampler_GrassNormal, uv), _BumpScale);
                half3 nDirt = UnpackNormalScale(SAMPLE_TEXTURE2D(_DirtNormal, sampler_DirtNormal, uv), _BumpScale);
                half3 nSand = UnpackNormalScale(SAMPLE_TEXTURE2D(_SandNormal, sampler_SandNormal, uv * .85), _BumpScale * 1.05);
                float2 rockNUV = (wp * blendW.y + float2(v.positionWS.z, v.positionWS.y) * blendW.x + float2(v.positionWS.x, v.positionWS.y) * blendW.z) * rockScale;
                half3 nRock = UnpackNormalScale(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, rockNUV), _BumpScale * 1.35);
                half3 nSnow = UnpackNormalScale(SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, uv * .55), _BumpScale * .65);

                half3 n = lerp(nGrass, nDirt, wDirt);
                n = lerp(n, nSand, wSand);
                n = lerp(n, nRock, wRock * .90);
                n = normalize(lerp(n, nSnow, snowKeep));

                half3 tangent = normalize(v.tangentWS.xyz);
                half3 bitangent = v.tangentWS.w * cross(normal, tangent);
                InputData d = (InputData)0; d.positionWS = v.positionWS;
                d.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(n, half3x3(tangent, bitangent, normal)));
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(v.positionWS); d.shadowCoord = TransformWorldToShadowCoord(v.positionWS);
                d.bakedGI = SampleSH(d.normalWS); d.vertexLighting = v.fogLight.yzw; d.fogCoord = v.fogLight.x;
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(v.positionCS); d.shadowMask = half4(1, 1, 1, 1);

                float snowSparkle = Hash(floor(wp * 4.5));
                float snowGloss = _SnowSmoothness + step(.92, snowSparkle) * .22;
                float surfSmooth = lerp(_Smoothness, .18, wDirt);
                surfSmooth = lerp(surfSmooth, .09, wSand);
                surfSmooth = lerp(surfSmooth, .20, wRock);
                surfSmooth = lerp(surfSmooth, snowGloss, snowKeep);

                SurfaceData s = (SurfaceData)0; s.albedo = albedo; s.metallic = 0; s.specular = half3(.2, .2, .2); s.normalTS = n;
                s.smoothness = surfSmooth; s.occlusion = 1; s.alpha = 1;
                half4 result = UniversalFragmentPBR(d, s); result.rgb = MixFog(result.rgb, d.fogCoord); return result;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
