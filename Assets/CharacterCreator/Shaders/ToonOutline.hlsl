#ifndef SLOP_TOON_OUTLINE_INCLUDED
#define SLOP_TOON_OUTLINE_INCLUDED

// Ink outline of the anime style: the back faces drawn again, pushed out along the normal by a few pixels (inverted hull),
// in the "SRPDefaultUnlit" pass that URP draws next to the forward pass. Off (no triangle survives) unless _Toon and
// _OutlineWidth are set, so the realistic look costs one cheap extra vertex pass and nothing per pixel.
// Needs Core.hlsl and SLOP_TOON_PROPERTIES in the shader's CBUFFER.

// a NaN position: the triangle is dropped before rasterization (as HideZones does)
#define SLOP_NO_VERTEX asfloat(uint4(0x7fc00000u, 0x7fc00000u, 0x7fc00000u, 0x7fc00000u))

float4 ToonOutlinePosition(float3 positionWS, float3 normalWS, float widthScale = 1.0)
{
    if (_Toon < 0.5h || _OutlineWidth <= 0.0h || widthScale <= 0.01) return SLOP_NO_VERTEX;
    float4 cs = TransformWorldToHClip(positionWS);
    float3 nCS = mul((float3x3)GetWorldToHClipMatrix(), normalWS);
    float2 dirPx = nCS.xy * _ScreenParams.xy;
    float len = length(dirPx);
    if (len < 1e-6) return cs;
    dirPx /= len;
    // pixels at 1080p, but never wider than _OutlineColor.a millimetres on the model: far away the line thins out with it
    float px = _OutlineWidth * _ScreenParams.y / 1080.0;
    float mm = _OutlineColor.a > 0.0h ? _OutlineColor.a : 3.0;
    float pxCap = mm * 0.001 * _ScreenParams.y * 0.5 * abs(UNITY_MATRIX_P[1][1]) / max(cs.w, 1e-3);
    px = min(px, pxCap) * widthScale;
    cs.xy += dirPx * (px * 2.0 / _ScreenParams.xy) * cs.w;
    return cs;
}

half4 ToonOutlineColor(float fogCoord)
{
    half3 c = _OutlineColor.rgb;
    c = MixFog(c, fogCoord);
    return half4(c, 1.0h);
}

#endif
