Shader "ProjectHollywood/Lamp reflection"
{
    // Street lamps mirrored in the damp road (NightLightingDirector). All of them share one mesh: each lamp is a quad
    // whose four vertices sit at the lamp, with the corner in UV0 (x across, -1..1; y from the viewer's end, 0, to the
    // lamp's end, 1), the road's height under the lamp in UV1.x and the road's footprint (min x, min z, max x, max z) in
    // UV2. The vertex shader lays the quad flat on the road, along the line from the viewer to the lamp and around the
    // point where the lamp's mirror image falls. The fragment shader lights that strip with a glossy highlight of the
    // lamp seen from each spot of road (GGX with Fresnel, as URP's own lighting, made anisotropic: wet asphalt smears a
    // reflection along the line of sight into the long streak a wet street shows), breaks it up with damp patches, and
    // keeps it inside the road's footprint (a lawn level with the road must not shine). Vertex colour is the lamp's
    // colour times its intensity; alpha is how bright the lamp is now (the blackout takes it to 0). The strip sits 2 cm
    // above the road, so kerbs, pavements, cars and people hide it where they stand.
    Properties
    {
        _Intensity("Intensity", Float) = .22
        _Roughness("Roughness (perceptual)", Range(0.05, 1)) = 0.24
        _Patches("Damp patch size (m)", Float) = 1.8
        _Stretch("Stretch along the view", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Reflection"
            Cull Off ZWrite Off ZTest LEqual
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity, _Roughness, _Patches, _Stretch;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 corner : TEXCOORD0; float2 road : TEXCOORD1; float4 footprint : TEXCOORD2; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float3 positionWS : TEXCOORD0;
                float3 lampWS : TEXCOORD1;
                float fog : TEXCOORD2;
                float4 footprint : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 lamp = TransformObjectToWorld(v.positionOS.xyz);
                float road = v.road.x;
                float3 eye = _WorldSpaceCameraPos;
                float eyeHeight = eye.y - road, lampHeight = lamp.y - road;
                float2 toLamp = lamp.xz - eye.xz;
                float reach = length(toLamp);
                o.lampWS = lamp;
                o.footprint = v.footprint;
                // At or below the road (a basement, the subway), or almost under the lamp: nothing to draw. All four
                // corners take the same branch, so the quad collapses to nothing.
                if (eyeHeight < .1 || lampHeight < .5 || reach < 1 || v.color.a <= 0)
                {
                    o.positionCS = float4(2, 2, 2, 1);
                    return o;
                }
                float2 along = toLamp / reach, across = float2(-along.y, along.x);
                // The lamp's mirror image meets the road this far from the viewer; the strip runs from well short of it
                // (the lobe reaches toward the viewer at a grazing angle) most of the way to the lamp's foot.
                float mirror = reach * eyeHeight / (eyeHeight + lampHeight);
                float distance = lerp(mirror * .3, lerp(mirror, reach, .8), v.corner.y);
                float halfWidth = .3 + .09 * distance;
                float2 xz = eye.xz + along * distance + across * (v.corner.x * halfWidth);
                float3 positionWS = float3(xz.x, road + .02, xz.y);
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.color = half4(v.color.rgb * v.color.a * _Intensity, 1);
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 toEye = _WorldSpaceCameraPos - i.positionWS;
                float3 toLamp = i.lampWS - i.positionWS;
                float lampDistance2 = max(dot(toLamp, toLamp), .5);
                float3 V = normalize(toEye), L = toLamp * rsqrt(lampDistance2), H = normalize(V + L);
                // Inside the road's footprint only, faded over the last 30 cm.
                float2 p = i.positionWS.xz;
                float inside = saturate(min(min(p.x - i.footprint.x, i.footprint.z - p.x), min(p.y - i.footprint.y, i.footprint.w - p.y)) / .3);
                // Damp patches: the wetter the patch, the smoother and brighter its reflection.
                float wet = Noise(p / _Patches) * .65 + Noise(p / (_Patches * .37) + 17.3) * .35;
                float perceptual = _Roughness * lerp(1.4, .7, wet);
                float roughness = max(perceptual * perceptual, .0025);
                // Anisotropic GGX in the road's frame: rough along the line of sight, smooth across it.
                float2 along = normalize(i.lampWS.xz - _WorldSpaceCameraPos.xz + 1e-4);
                float s = sqrt(max(_Stretch, 1));
                float ax = roughness / s, ay = roughness * s;
                float hx = dot(H.xz, float2(-along.y, along.x)) / ax, hy = dot(H.xz, along) / ay, hz = H.y;
                float k = hx * hx + hy * hy + hz * hz;
                float LoH = saturate(dot(L, H)), NoL = saturate(L.y);
                // pi * D, over URP's visibility-Fresnel stand-in (DirectBRDFSpecular in Lighting.hlsl), with a Schlick
                // Fresnel for water on asphalt.
                float specular = 1 / (ax * ay * k * k * max(.1, LoH * LoH) * (roughness * 4 + 2));
                float fresnel = .02 + .98 * pow(1 - saturate(dot(V, H)), 5);
                float3 color = i.color.rgb * (specular * fresnel * NoL / lampDistance2) * lerp(.25, 1, wet) * inside;
                color = min(color, 6);
                return half4(MixFogColor(color, half3(0, 0, 0), i.fog), 0);
            }
            ENDHLSL
        }
    }
}
