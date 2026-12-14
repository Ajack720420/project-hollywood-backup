// Hidden/SlopCreator/DecalBake: draws skin decals (tattoos, freckles, scars) into the body's own UV space, projected onto the
// bind pose in 3D (CharacterDecals). Color map: RGB = skin color multiplier x0.5 (0.5 = untouched), A = texel belongs to the body.
// Relief map: RG = tangent-space offset (0.5 = none), A = texel belongs to the body.
Shader "Hidden/SlopCreator/DecalBake"
{
    Properties
    {
        _MainTex("Decal", 2D) = "black" {}
        _DecalNormalTex("Decal Normal", 2D) = "gray" {}
    }
    HLSLINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _DecalNormalTex;
    float4x4 _MeshToBody;
    float4 _Center;     // xyz, w = limb radius / height of the skin over the plane
    float4 _Right;      // xyz, w = decal width (m)
    float4 _Up;         // xyz, w = decal height (m)
    float4 _Normal;     // xyz, w = 0 flat, 1 around up, 2 around right
    float4 _Options;    // x mirror, y opacity, z relief strength, w depth reach (m)
    float4 _Turn;       // cos, sin of the art's rotation on the skin
    float4 _TintDark;
    float4 _TintLight;

    struct Attributes
    {
        float4 vertex : POSITION;
        float3 normal : NORMAL;
        float4 tangent : TANGENT;
        float2 uv : TEXCOORD0;
    };

    struct Varyings
    {
        float4 pos : SV_POSITION;
        float3 p : TEXCOORD0;
        float3 n : TEXCOORD1;
        float3 t : TEXCOORD2;
        float3 b : TEXCOORD3;
    };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float2 c = v.uv * 2.0 - 1.0;
    #if UNITY_UV_STARTS_AT_TOP
        c.y = -c.y;
    #endif
        o.pos = float4(c, 0.5, 1.0);
        o.p = mul(_MeshToBody, float4(v.vertex.xyz, 1.0)).xyz;
        o.n = mul((float3x3)_MeshToBody, v.normal);
        o.t = mul((float3x3)_MeshToBody, v.tangent.xyz);
        o.b = mul((float3x3)_MeshToBody, cross(v.normal, v.tangent.xyz) * v.tangent.w);
        return o;
    }

    // decal coordinates of a skin point (0..1) and how squarely it faces the projection. Axes = the art's right / up there.
    float2 Project(Varyings i, out float facing, out float3 axisX, out float3 axisY)
    {
        float3 d = i.p - _Center.xyz;
        float x = dot(d, _Right.xyz), y = dot(d, _Up.xyz), z = dot(d, _Normal.xyz);
        float3 look = _Normal.xyz;
        float inReach = 1.0;
        axisX = _Right.xyz;
        axisY = _Up.xyz;
        if (_Normal.w > 1.5)
        {
            float a = atan2(y, z), s, c;
            sincos(a, s, c);
            inReach = step(length(float2(y, z)), _Center.w * 1.7);
            y = a * _Center.w;
            look = _Up.xyz * s + _Normal.xyz * c;
            axisY = _Up.xyz * c - _Normal.xyz * s;
        }
        else if (_Normal.w > 0.5)
        {
            float a = atan2(x, z), s, c;
            sincos(a, s, c);
            inReach = step(length(float2(x, z)), _Center.w * 1.7);
            x = a * _Center.w;
            look = _Right.xyz * s + _Normal.xyz * c;
            axisX = _Right.xyz * c - _Normal.xyz * s;
        }
        else
        {
            float h = z - _Center.w;
            inReach = step(-_Options.w, h) * step(h, 0.06);
        }
        facing = smoothstep(0.10, 0.38, dot(normalize(i.n), look)) * inReach;
        // turned on the skin itself (after unwrapping), so it works on limbs too
        float2 q = float2(x * _Turn.x + y * _Turn.y, y * _Turn.x - x * _Turn.y);
        float3 tx = axisX * _Turn.x + axisY * _Turn.y;
        axisY = axisY * _Turn.x - axisX * _Turn.y;
        axisX = tx;
        float2 uv = float2(q.x / _Right.w, q.y / _Up.w) + 0.5;
        if (_Options.x > 0.5) uv.x = 1.0 - uv.x;
        facing *= step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
        return uv;
    }
    ENDHLSL

    SubShader
    {
        Cull Off
        ZTest Always
        ZWrite Off

        Pass // 0: untouched skin, marks the body's texels
        {
            Name "Base"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target { return float4(0.5, 0.5, 0.5, 1.0); }
            ENDHLSL
        }

        Pass // 1: one decal's color. dst * src * 2: decals stack by multiplying
        {
            Name "Color"
            Blend DstColor SrcColor
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float facing;
                float3 ax, ay;
                float2 uv = Project(i, facing, ax, ay);
                float4 t = tex2Dbias(_MainTex, float4(uv, 0.0, -0.6));
                float light = saturate(dot(t.rgb, float3(0.3, 0.59, 0.11)) * 1.6);
                float3 tint = lerp(_TintDark.rgb, _TintLight.rgb, light);
                return float4(0.5 * lerp(float3(1, 1, 1), tint, saturate(t.a * _Options.y * facing)), 1.0);
            }
            ENDHLSL
        }

        Pass // 2: one decal's relief
        {
            Name "Relief"
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RG
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float facing;
                float3 ax, ay;
                float2 uv = Project(i, facing, ax, ay);
                float2 n = tex2D(_DecalNormalTex, uv).xy * 2.0 - 1.0;
                float amount = saturate(length(n) * 8.0 - 0.15) * facing;
                if (_Options.x > 0.5) n.x = -n.x;
                float3 bump = (ax * n.x + ay * n.y) * _Options.z;
                float2 ts = float2(dot(bump, normalize(i.t)), dot(bump, normalize(i.b)));
                return float4(ts * 0.5 + 0.5, 0.0, amount);
            }
            ENDHLSL
        }

        Pass // 4 (named PhotoSkin): a person's own skin over the face's part of the texture, drawn first. RGB = multiplier x0.5
        {
            Name "PhotoSkin"
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex VertUV
            #pragma fragment Frag
            float4 _PhotoRect;      // xy = lower left, zw = size, in UVs
            float _PhotoStrength;
            struct V2F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V2F VertUV(Attributes v)
            {
                V2F o;
                float2 c = v.uv * 2.0 - 1.0;
            #if UNITY_UV_STARTS_AT_TOP
                c.y = -c.y;
            #endif
                o.pos = float4(c, 0.5, 1.0);
                o.uv = v.uv;
                return o;
            }
            float4 Frag(V2F i) : SV_Target
            {
                float2 uv = (i.uv - _PhotoRect.xy) / _PhotoRect.zw;
                clip(min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y)));
                float3 m = max(tex2D(_MainTex, uv).rgb * 2.0, 0.02);
                return float4(0.5 * pow(m, _PhotoStrength), 1.0);
            }
            ENDHLSL
        }

        Pass // 5 (named PhotoBeard): the paint of a person's facial hair, on top of their skin
        {
            Name "PhotoBeard"
            Blend DstColor Zero
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex VertUV
            #pragma fragment Frag
            float4 _PhotoRect;
            float _PhotoStrength;
            struct V2F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V2F VertUV(Attributes v)
            {
                V2F o;
                float2 c = v.uv * 2.0 - 1.0;
            #if UNITY_UV_STARTS_AT_TOP
                c.y = -c.y;
            #endif
                o.pos = float4(c, 0.5, 1.0);
                o.uv = v.uv;
                return o;
            }
            float4 Frag(V2F i) : SV_Target
            {
                float2 uv = (i.uv - _PhotoRect.xy) / _PhotoRect.zw;
                clip(min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y)));
                float m = pow(max(tex2D(_MainTex, uv).r, 0.02), _PhotoStrength);
                return float4(m, m, m, 1.0);
            }
            ENDHLSL
        }

        Pass // 3: grow past the UV islands, so seams never show
        {
            Name "Grow"
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            float4 Frag(v2f_img i) : SV_Target
            {
                float4 c = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                if (c.a > 0.5) return c;
                float4 sum = 0.0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float4 s = tex2Dlod(_MainTex, float4(i.uv + float2(x, y) * _MainTex_TexelSize.xy, 0, 0));
                        sum += float4(s.rgb, 1.0) * step(0.5, s.a);
                    }
                return sum.a > 0.5 ? float4(sum.rgb / sum.a, 1.0) : float4(0.5, 0.5, 0.5, 0.0);
            }
            ENDHLSL
        }
    }
}
