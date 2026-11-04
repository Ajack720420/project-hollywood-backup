Shader "ProjectHollywood/Daytime birds"
{
    // Birds wheeling over Freakwood Hills: every bird of every flock in one small mesh, flown by this vertex shader off the
    // shared clock, so they cost one draw call and no script. Each bird's vertices carry its orbit (centre, radius, height,
    // angular speed, phase) and how much it flaps; the mesh holds the bird's own shape (x = across the wings, z = nose to tail).
    // The wing's outer part rises and falls with the flap, the bird banks into its turn, and glides between bursts of flapping.
    // Drawn after the opaques with depth (no blending, so no sorting issues); fogged like the scene so far birds fade into haze.
    Properties
    {
        _Tint("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Pass
        {
            Name "Birds"
            Cull Off ZWrite On ZTest LEqual
            Blend Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float2 flap : TEXCOORD0;     // how much it flaps (0 soars .. 1 always flapping), wing beats in radians a second
                float2 orbit : TEXCOORD1;    // phase round the orbit, orbit radius
                float2 centre : TEXCOORD2;   // orbit centre, world x and z
                float2 height : TEXCOORD3;   // height, angular speed (radians a second; the sign is the way round)
            };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : COLOR; half fog : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                float t = _Time.y;
                float phase = v.orbit.x;
                float s, c; sincos(phase + v.height.y * t, s, c);
                float radius = v.orbit.y * (1 + .12 * sin(t * .21 + phase * 3.1));
                float3 at = float3(v.centre.x + c * radius, v.height.x + 1.5 * sin(t * .37 + phase * 5.3), v.centre.y + s * radius);
                float way = v.height.y >= 0 ? 1 : -1;
                float3 fwd = float3(-s, 0, c) * way;
                float3 right = float3(fwd.z, 0, -fwd.x);
                // Bank into the turn: the wing on the outside of the circle up.
                float sb, cb; sincos(.3 * way, sb, cb);
                float3 rightB = right * cb + float3(0, 1, 0) * sb;
                float3 upB = float3(0, 1, 0) * cb - right * sb;
                // Bursts of flapping between glides; the outer wing moves most.
                float gate = saturate((sin(t * .45 + phase * 7) - (1 - 2 * v.flap.x)) * 3);
                float beat = sin(t * v.flap.y + phase * 13) * gate;
                float span = abs(v.positionOS.x);
                float lift = span * (.15 + .6 * beat);
                float3 world = at + rightB * v.positionOS.x + upB * (v.positionOS.y + lift) + fwd * v.positionOS.z;
                Varyings o;
                o.positionCS = TransformWorldToHClip(world);
                o.color = v.color.rgb * _Tint.rgb;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(MixFog(i.color, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
