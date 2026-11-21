Shader "ProjectHollywood/Menu stage"
{
    // Everything on the main-menu club stage except Diddy himself (MainMenuStage). Unlit, no textures, one pass, so a
    // phone draws the whole set for a handful of cheap draws. _Mode picks the look:
    //   0 flat     vertex colour x _Color (neon tubes, trusses, speaker boxes, confetti)
    //   1 beam     a soft cone of light: bright at the fixture (uv.y = 0), gone at the far end, soft at the silhouette
    //   2 pool     a soft disc of light (uv centre brightest): floor pools, haze
    //   3 LED wall equaliser bars and a sweeping scan that pump on the beat
    //   4 floor    black gloss with a glowing tile grid that fades away from the riser
    //   5 mirror   a faceted mirror ball: tinted patches that twinkle
    //   6 shadow   soft alpha-blended contact shadow for the survivor preview
    // Blending comes from _SrcBlend/_DstBlend (opaque One/Zero, additive One/One). _MenuBeat (0..1, falls off after each
    // beat) and _MenuHue (slow colour cycle) are globals set by MainMenuStage.
    Properties
    {
        _Color("Colour", Color) = (1,1,1,1)
        _ColorB("Second colour", Color) = (1,0,1,1)
        _Mode("Mode", Float) = 0
        _FreezeTime("Frozen animation time (-1 follows music)", Float) = -1
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Src blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Dst blend", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite("Z write", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "MenuStage"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite] ZTest LEqual Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _ColorB;
                float _Mode;
                float _FreezeTime;
                float _SrcBlend, _DstBlend, _ZWrite, _Cull;
            CBUFFER_END
            float _MenuBeat;
            float _MenuHue;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 viewWS : TEXCOORD2; float3 positionWS : TEXCOORD3; float3 normalOS : TEXCOORD4; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(o.positionWS);
                o.color = v.color;
                o.uv = v.uv;
                o.normalOS = v.normalOS;
                return o;
            }

            half3 Palette(float t)
            {
                // Hot pink -> champagne gold -> electric teal -> violet, looping.
                half3 a = half3(1.0, .16, .55), b = half3(1.0, .74, .32), c = half3(.12, .9, .95), d = half3(.55, .25, 1.0);
                t = frac(t) * 4;
                return t < 1 ? lerp(a, b, t) : t < 2 ? lerp(b, c, t - 1) : t < 3 ? lerp(c, d, t - 2) : lerp(d, a, t - 3);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float stageTime = _FreezeTime >= 0 ? _FreezeTime : _Time.y;
                float stageBeat = _FreezeTime >= 0 ? 0 : _MenuBeat;
                float stageHue = _FreezeTime >= 0 ? .08 : _MenuHue;
                half3 tint = _Color.rgb * i.color.rgb;
                if (_Mode > 5.5)
                {
                    float fall = saturate(1 - length(i.uv - .5) * 2);
                    return half4(_Color.rgb, fall * fall * _Color.a);
                }
                if (_Mode < .5) return half4(tint * i.color.a, 1);
                if (_Mode < 1.5)
                {
                    float facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                    float along = pow(saturate(1 - i.uv.y), 1.6) * smoothstep(0, .05, i.uv.y);
                    return half4(tint * i.color.a * facing * facing * along, 0);
                }
                if (_Mode < 2.5)
                {
                    float r = length(i.uv - .5) * 2;
                    float fall = saturate(1 - r); fall *= fall;
                    return half4(tint * i.color.a * fall, 0);
                }
                if (_Mode < 3.5)
                {
                    // LED wall: 84 columns of equaliser bars with a dot-matrix pitch, colour drifting across the wall.
                    float2 grid = float2(84, 34);
                    float2 cell = floor(i.uv * grid);
                    float2 local = frac(i.uv * grid);
                    float dot_ = smoothstep(.5, .32, length(local - .5));
                    float t = stageTime;
                    float centre = abs(cell.x - grid.x * .5) / (grid.x * .5);
                    float level = .18 + .32 * (.5 + .5 * sin(cell.x * .55 + t * 1.7)) + .22 * (.5 + .5 * sin(cell.x * 1.9 - t * 2.3));
                    level = level * (1 - .35 * centre) + stageBeat * .28 * (1 - centre);
                    float row = (cell.y + .5) / grid.y;
                    float lit = step(row, level);
                    float peak = step(abs(row - level - .03), .025);
                    half3 colour = Palette(stageHue + cell.x / grid.x * .5 + row * .15);
                    float scan = smoothstep(.12, 0, abs(frac(t * .23) - i.uv.x)) * .6;
                    half3 rgb = half3(.012, .006, .02) + dot_ * (colour * (lit * (.55 + .7 * row) + peak * 1.4) + scan * half3(1, .85, .9) * .35);
                    return half4(rgb * _Color.rgb, 1);
                }
                if (_Mode > 4.5)
                {
                    // Mirror ball: patches of the sphere (in object space, so they turn with it) each get a tint and a twinkle.
                    float3 cell = floor(normalize(i.normalOS) * 9.0);
                    float h = frac(sin(dot(cell, float3(12.9898, 78.233, 37.719))) * 43758.5453);
                    float twinkle = pow(saturate(sin(stageTime * 2.4 + h * 40.0)), 8.0);
                    half3 tile = Palette(stageHue + h * .6) * (.22 + .5 * h);
                    half3 rgb = tile + twinkle * half3(1, .95, .9) * 2.2 + stageBeat * .25;
                    return half4(rgb * _Color.rgb, 1);
                }
                // Floor: glossy black tiles, grid seams that glow nearer the riser and pulse on the beat.
                float2 p = i.positionWS.xz * 1.25;
                float2 seam = abs(frac(p) - .5);
                float line_ = smoothstep(.47, .5, max(seam.x, seam.y));
                float d = length(i.uv - .5) * 2;
                float near = saturate(1 - d * 1.15);
                half3 glow = Palette(stageHue + d * .35) * line_ * near * (.35 + .65 * stageBeat);
                half3 base = half3(.016, .012, .022) + _ColorB.rgb * near * near * .35;
                return half4(base + glow * _Color.rgb, 1);
            }
            ENDHLSL
        }
    }
}
