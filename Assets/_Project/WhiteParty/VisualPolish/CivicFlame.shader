Shader "ProjectHollywood/WhiteParty/Civic Flame"
{
    Properties { _Intensity ("Intensity", Range(0,4)) = 1.35 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "Soft flame"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1,311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p); f = f*f*(3-2*f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1,0)), f.x), lerp(Hash(cell + float2(0,1)), Hash(cell + 1), f.x), f.y);
            }
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p = input.positionOS.xyz;
                p.x += sin(input.uv.y * 7 - _Time.y * 2.6 + p.z * 3) * .018 * input.uv.y;
                output.positionCS = TransformObjectToHClip(p); output.uv = input.uv; return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float noise = Noise(float2(uv.x * 4.1, uv.y * 7.5 - _Time.y * 1.6));
                float flow = sin(uv.y * 8 - _Time.y * 3) * .11 + sin(uv.y * 19 + _Time.y * 2) * .035;
                float across = abs(uv.x * 2 - 1 + flow);
                float width = pow(saturate(1 - uv.y), .78) * (.58 + noise * .35);
                float edge = 1 - smoothstep(max(0, width - .12), width + .1, across);
                float vertical = smoothstep(0, .1, uv.y) * (1 - smoothstep(.7, 1, uv.y));
                float alpha = edge * vertical * (.4 + noise * .45);
                float core = saturate((1 - across * 2.1) * (1 - uv.y * .55));
                half3 color = lerp(half3(1,.12,.008), half3(1,.72,.25), core) * _Intensity;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
