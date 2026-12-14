#ifndef SLOP_CLOTH_KEEP_OUT_INCLUDED
#define SLOP_CLOTH_KEEP_OUT_INCLUDED

// Runtime keep-out (2026-12-04 prototype; Runtime/ClothKeepOut.cs): skin must not come through the cloth in ANY pose or slider
// mix, so instead of one more baked corrective for one more case, every frame the cloth checks the body it lies on.
// ClothKeepOut hands each garment renderer, per frame, the body's skinned vertices (_KeepOutBody: the raw GPU skinning output,
// SkinnedMeshRenderer.GetVertexBuffer) and, once per garment, for every cloth vertex up to 8 body vertices round the point under it
// in the bind pose (_KeepOutCand, 2 x uint4) with the cloth's height over each one's tangent plane at rest (_KeepOutRest, 2 x float4).
// Every pass calls ClothKeepOut on the object-space position (the garment's root-bone space) before anything else: of the 8, the
// body vertex nearest the cloth NOW decides; the cloth moves out along its normal until it is again as high over its plane as it
// was at rest, or _KeepOutParams.x high, whichever is less. Full move up to 40 % of _KeepOutParams.y sideways of that vertex, none
// past it; cloth more than _KeepOutParams.z behind it lies over another part of the body (no move); no move is larger than
// _KeepOutParams.w.
// Buffers in the vertex stage need shader model 4.5: only the SLOP_KEEP_OUT variants (global keyword, set by ClothKeepOut) read
// them; the others compile the plain stub. _SlopKeepOutOff (global, QA) = 1 draws the cloth as it was.
float _SlopKeepOutOff;

#if defined(SLOP_KEEP_OUT)
ByteAddressBuffer _KeepOutBody;
StructuredBuffer<uint4> _KeepOutCand;
StructuredBuffer<float4> _KeepOutRest;

float3 ClothKeepOut(float3 positionOS, uint vertexID)
{
    if (_KeepOut < 0.5 || _SlopKeepOutOff > 0.5) return positionOS;
    uint stride = (uint)(_KeepOutLayout.x + 0.5);
    uint po = (uint)(_KeepOutLayout.y + 0.5);
    uint no = (uint)(_KeepOutLayout.z + 0.5);
    float gap = _KeepOutParams.x;
    float lateral = max(_KeepOutParams.y, 1e-6);
    float depth = _KeepOutParams.z;
    // the NEAREST candidate decides (the closest-point inside test): every plane round the point, as in the first try, read cloth
    // bridging a hollow (the breastbone between a heavy man's pecs) as inside the pec planes either side and tore a hole there
    float nearest = 1e30;
    float h = 0.0, target = 0.0, lat = 0.0;
    float3 n = float3(0.0, 0.0, 0.0);
    [unroll] for (uint k = 0u; k < 2u; k++)
    {
        uint4 cand = _KeepOutCand[vertexID * 2u + k];
        float4 rest = _KeepOutRest[vertexID * 2u + k];
        [unroll] for (uint j = 0u; j < 4u; j++)
        {
            uint b = cand[j];
            if (b == 0xffffffffu) continue;
            float3 bp = mul(_KeepOutBodyToCloth, float4(asfloat(_KeepOutBody.Load3(b * stride + po)), 1.0)).xyz;
            float3 d = positionOS - bp;
            float dd = dot(d, d);
            if (dd >= nearest) continue;
            float3 bn = SafeNormalize(mul((float3x3)_KeepOutBodyToCloth, asfloat(_KeepOutBody.Load3(b * stride + no))));
            nearest = dd;
            h = dot(d, bn);
            n = bn;
            target = min(rest[j], gap);
            lat = length(d - h * bn);
        }
    }
    if (nearest > 1e29 || h < -depth) return positionOS;
    float need = (target - h) * (1.0 - smoothstep(0.4 * lateral, lateral, lat));
    return need > 0.0 ? positionOS + n * min(need, _KeepOutParams.w) : positionOS;
}
#else
float3 ClothKeepOut(float3 positionOS, uint vertexID)
{
    return positionOS;
}
#endif

#endif
