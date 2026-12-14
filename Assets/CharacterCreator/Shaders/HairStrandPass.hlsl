#ifndef SLOP_HAIR_STRAND_PASS_INCLUDED
#define SLOP_HAIR_STRAND_PASS_INCLUDED

// GPU individual-strand hair shader passes for SlopCreator/HairStrand (URP 17.5).
// Evaluates Catmull-Rom guide splines from live per-strand XPBD simulation buffers (_GuideNodes)
// and head-locked skin-conforming curves (_StaticNodes) for laid edges / baby hairs / crown flyaways.
// Renders camera-facing (or skin-tangent for laid edges) sub-pixel anti-aliased tapered hair fibers
// with Marschner / Kajiya-Kay cylindrical R + TT (backlit translucency) + TRT fiber lighting.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Assets/CharacterCreator/Shaders/HairColorModel.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonProperties.hlsl"

#if !defined(SLOP_STRAND_DEPTH_PASS)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
#elif defined(SLOP_STRAND_SHADOW_PASS)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
float3 _LightDirection;
float3 _LightPosition;
#else
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#endif

// Keep exact byte layout synchronized with HairStrandData.cs (48 / 32 / 48 bytes)
struct GuideNode
{
    float4 posRad;   // xyz = world position, w = bundle radius / card half-width (m)
    float4 tanAux;   // xyz = unit tangent, w = normalized t (0..1)
    float4 normAux;  // xyz = unit parallel-transport normal N, w = card thickness (m)
};

struct StaticNode
{
    float4 posWidth; // xyz = head-local position, w = width multiplier along curve
    float4 skinNorm; // xyz = head-local skin normal (zero length => camera billboard), w = opacity along curve
};

struct StrandDesc
{
    uint guideA;
    uint guideB;
    float guideBlend;
    float offsetN;
    float offsetB;
    float width;
    float curlAmp;
    float curlFreq;
    float curlPhase;
    float melaninRnd;
    float tipStart;
    uint packedMeta; // 0..3: kind | 4..7: subStrand | 8..15: depthAO | 16..23: opacity | 24..31: clump
};

StructuredBuffer<GuideNode> _GuideNodes;
StructuredBuffer<StaticNode> _StaticNodes;
StructuredBuffer<StrandDesc> _Strands;
StructuredBuffer<GuideNode> _GuideNodesPrev;   // last frame's nodes (motion vectors only; HairStrandRenderer.PrepareMotion)

CBUFFER_START(UnityPerMaterial)
half4 _HairColor;
half4 _TipColor;
half _TipLength;
half _AllowTipDye;
half _RootDarken;
half _TipLighten;
half _StrandVariation;
half _SpecShift1;
half _SpecShift2;
half _SpecExp1;
half _SpecExp2;
half _SpecStrength1;
half _SpecStrength2;
half _Translucency;
half _AmbientSheen;
half _Wrap;
half _WidthScale;
half _AlphaBoost;
float _GuideNodesPerStrand;
float _StaticNodesPerStrand;
float4x4 _HeadToWorld;
float4x4 _WorldToHeadAnat;
float4x4 _GuideCarry;     // between physics steps of a far character: from the head of the last step to the head now (rigid)
float _GuideCarryOn;      // 1 while the guide nodes are carried (HairStrandLod simEvery); 0 = the nodes as they are
float4x4 _HeadToWorldPrev; // last frame's _HeadToWorld, _GuideCarry and _GuideCarryOn (motion vectors only)
float4x4 _GuideCarryPrev;
float _GuideCarryOnPrev;
half _HatClipOn;
float4 _HatCenter;
float4 _HatRim0;
float4 _HatRim1;
float4 _HatRim2;
float4 _HatRim3;
SLOP_TOON_PROPERTIES
CBUFFER_END

#if !defined(SLOP_STRAND_DEPTH_PASS)
#include "Assets/CharacterCreator/Shaders/ToonLighting.hlsl"
#endif

// Coverage of the opaque strands (2026-12-06, work/strand_veil): each strand covers samples / dither cells of its OWN, picked from a hash
// of its index, so strands lying over each other add up like real hair. Hardware alpha-to-coverage (and a screen-space dither) give every
// strand with the same alpha the SAME samples: a thousand strands over a white tee covered no more of it than one, a see-through checker
// veil over the tee and the face at a few hundred px. Global, outside the material: 1 = every strand the same samples again, like the old
// hardware alpha-to-coverage (HairStrandRenderer.SharedCoverage; on D3D11 / D3D12 an emulation of it: see the fragment).
float _SlopStrandSharedCoverage;
#if !defined(SLOP_STRAND_DEPTH_PASS) && !defined(_STRAND_BLEND) && defined(SHADER_API_D3D11)
    // D3D11 / D3D12: the fragment writes SV_Coverage itself (GetRenderTargetSampleCount is an SM 4.1 intrinsic); elsewhere hardware A2C as before
    #define SLOP_STRAND_SAMPLE_MASK 1
#endif

// PCG hash of the strand's index: the strands of one card share their melanin random, so it can't serve as the coverage seed
uint StrandCoverageSeed(uint id)
{
    uint h = id * 747796405u + 2891336453u;
    h = ((h >> ((h >> 28u) + 4u)) ^ h) * 277803737u;
    return (h >> 22u) ^ h;
}

static const uint KIND_SMOOTH_CARD  = 0u;
static const uint KIND_BRAID_PLAIT3 = 1u;
static const uint KIND_TWIST_HELIX2 = 2u;
static const uint KIND_LOC_COIL     = 3u;
static const uint KIND_AFRO_COIL    = 4u;
static const uint KIND_FLYAWAY      = 5u;
static const uint KIND_BABY_EDGE    = 6u;

struct StrandAttributes
{
    float4 positionOS : POSITION;  // x = t (0..1), y = side (-1 or +1), z = 0
    float2 uv0        : TEXCOORD0; // x = strand index (as float), y = unused
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

// ------------------------------------------------------------------------------------------------
// Hat rim clipping (mirrors HatHairClip / HairInput.hlsl for seamless headwear support)
// ------------------------------------------------------------------------------------------------

float StrandHatRimY(float2 xz)
{
    float r[16] = { _HatRim0.x, _HatRim0.y, _HatRim0.z, _HatRim0.w, _HatRim1.x, _HatRim1.y, _HatRim1.z, _HatRim1.w,
                    _HatRim2.x, _HatRim2.y, _HatRim2.z, _HatRim2.w, _HatRim3.x, _HatRim3.y, _HatRim3.z, _HatRim3.w };
    float f = (atan2(xz.x, xz.y) + 3.14159265) * (16.0 / 6.28318531) - 0.5;
    float i0 = floor(f);
    uint k0 = (uint)((int)i0 + 16) & 15u;
    uint k1 = (k0 + 1u) & 15u;
    return lerp(r[k0], r[k1], f - i0);
}

float StrandHatSideWS(float3 posWS)
{
    if (_HatClipOn < 0.5h) return -1.0;
    float3 pH = mul(_WorldToHeadAnat, float4(posWS, 1.0)).xyz;
    return pH.y - StrandHatRimY(pH.xz) - _HatCenter.w;
}

// ------------------------------------------------------------------------------------------------
// Catmull-Rom spline sampling along simulated dynamic guides & head-local static curves
// ------------------------------------------------------------------------------------------------

float3 CatmullRomPos(float3 p0, float3 p1, float3 p2, float3 p3, float u)
{
    float u2 = u * u;
    float u3 = u2 * u;
    return 0.5 * (
        (2.0 * p1) +
        (-p0 + p2) * u +
        (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * u2 +
        (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * u3
    );
}

float3 CatmullRomDer(float3 p0, float3 p1, float3 p2, float3 p3, float u)
{
    float u2 = u * u;
    return 0.5 * (
        (-p0 + p2) +
        (4.0 * p0 - 10.0 * p1 + 8.0 * p2 - 2.0 * p3) * u +
        (-3.0 * p0 + 9.0 * p1 - 9.0 * p2 + 3.0 * p3) * u2
    );
}

void SampleGuide(uint guideIdx, float t, out float3 posWS, out float3 tanWS, out float3 normWS, out float radius, out float thick, out float speedScale)
{
    int count = max(2, (int)_GuideNodesPerStrand);
    float f = saturate(t) * (float)(count - 1);
    int i1 = clamp((int)floor(f), 0, count - 2);
    float u = f - (float)i1;
    int i0 = max(0, i1 - 1);
    int i2 = min(count - 1, i1 + 1);
    int i3 = min(count - 1, i1 + 2);

    uint baseIdx = guideIdx * (uint)count;
    GuideNode n0 = _GuideNodes[baseIdx + (uint)i0];
    GuideNode n1 = _GuideNodes[baseIdx + (uint)i1];
    GuideNode n2 = _GuideNodes[baseIdx + (uint)i2];
    GuideNode n3 = _GuideNodes[baseIdx + (uint)i3];

    posWS = CatmullRomPos(n0.posRad.xyz, n1.posRad.xyz, n2.posRad.xyz, n3.posRad.xyz, u);
    float3 der = CatmullRomDer(n0.posRad.xyz, n1.posRad.xyz, n2.posRad.xyz, n3.posRad.xyz, u);
    float segLen = length(der);
    speedScale = max(segLen * (float)(count - 1), 0.03);
    tanWS = segLen > 1e-5 ? (der / segLen) : normalize(lerp(n1.tanAux.xyz, n2.tanAux.xyz, u));

    float3 nInterp = lerp(n1.normAux.xyz, n2.normAux.xyz, u);
    nInterp = nInterp - tanWS * dot(nInterp, tanWS);
    normWS = length(nInterp) > 1e-5 ? normalize(nInterp) : normalize(cross(tanWS, abs(tanWS.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));

    radius = lerp(n1.posRad.w, n2.posRad.w, u);
    thick = lerp(n1.normAux.w, n2.normAux.w, u);

    // A far character's physics steps every few frames (HairStrandLod.Level.simEvery): in between, its last step's nodes ride along
    // with the head. Rigid, so moving the interpolated point and frame is the same as moving the nodes.
    if (_GuideCarryOn > 0.5)
    {
        posWS = mul(_GuideCarry, float4(posWS, 1.0)).xyz;
        tanWS = normalize(mul((float3x3)_GuideCarry, tanWS));
        normWS = normalize(mul((float3x3)_GuideCarry, normWS));
    }
}

void SampleStaticCurve(uint startIdx, float t, out float3 posWS, out float3 tanWS, out float3 skinNormWS, out float widthMul, out float opMul)
{
    int count = max(2, (int)_StaticNodesPerStrand);
    float f = saturate(t) * (float)(count - 1);
    int i1 = clamp((int)floor(f), 0, count - 2);
    float u = f - (float)i1;
    int i0 = max(0, i1 - 1);
    int i2 = min(count - 1, i1 + 1);
    int i3 = min(count - 1, i1 + 2);

    StaticNode s0 = _StaticNodes[startIdx + (uint)i0];
    StaticNode s1 = _StaticNodes[startIdx + (uint)i1];
    StaticNode s2 = _StaticNodes[startIdx + (uint)i2];
    StaticNode s3 = _StaticNodes[startIdx + (uint)i3];

    float3 pL = CatmullRomPos(s0.posWidth.xyz, s1.posWidth.xyz, s2.posWidth.xyz, s3.posWidth.xyz, u);
    float3 dL = CatmullRomDer(s0.posWidth.xyz, s1.posWidth.xyz, s2.posWidth.xyz, s3.posWidth.xyz, u);
    float3 nL = lerp(s1.skinNorm.xyz, s2.skinNorm.xyz, u);

    posWS = mul(_HeadToWorld, float4(pL, 1.0)).xyz;
    float3 tW = mul((float3x3)_HeadToWorld, dL);
    tanWS = length(tW) > 1e-6 ? normalize(tW) : float3(0, -1, 0);

    float nLen = length(nL);
    skinNormWS = nLen > 0.25 ? normalize(mul((float3x3)_HeadToWorld, nL)) : float3(0, 0, 0);

    widthMul = lerp(s1.posWidth.w, s2.posWidth.w, u);
    opMul = lerp(s1.skinNorm.w, s2.skinNorm.w, u);
}

// ------------------------------------------------------------------------------------------------
// Shared strand vertex evaluation (used by ForwardLit, ShadowCaster, DepthOnly, DepthNormals)
// ------------------------------------------------------------------------------------------------

struct EvaluatedStrandVertex
{
    float3 posWS;
    float3 tanWS;
    float3 sideWS;
    float3 faceNormWS;
    float3 skinNormWS;
    float t;
    float uCross;
    float coverage;
    float depthAO;
    float melanin;
    float tipStart;
    uint kind;
    uint subStrand;
    float stitchFreq;
    float stitchPhase;
    float hatSide;
    float cylPhi;
    float radFrac;
    float rawT;
    uint seed;     // StrandCoverageSeed of the strand's index (the forward pass's own coverage samples)
};

EvaluatedStrandVertex EvaluateStrandVertex(StrandAttributes input)
{
    EvaluatedStrandVertex o = (EvaluatedStrandVertex)0;
    uint strandId = (uint)(input.uv0.x + 0.5);
    StrandDesc desc = _Strands[strandId];

    uint kind      = desc.packedMeta & 0xFu;
    uint subStrand = (desc.packedMeta >> 4) & 0xFu;
    float depthAO  = (float)((desc.packedMeta >> 8) & 0xFFu) * (1.0 / 255.0);
    float opacity  = (float)((desc.packedMeta >> 16) & 0xFFu) * (1.0 / 255.0);
    float clump    = (float)((desc.packedMeta >> 24) & 0xFFu) * (1.0 / 255.0);

    float rawT = saturate(input.positionOS.x);
    float side = input.positionOS.y; // -1 or +1
    float cylPhi = atan2(desc.offsetB, desc.offsetN);
    float radFrac = length(float2(desc.offsetN, desc.offsetB));

    // Map geometry t [0..1] into [0..tipStart] so staggered strands keep full segment resolution up to their natural tip!
    float t = rawT * desc.tipStart;
    float3 posWS = float3(0, 0, 0);
    float3 guideCenterWS = float3(0, 0, 0);
    float3 tanWS = float3(0, -1, 0);
    float3 skinNormWS = float3(0, 0, 0);
    float realWidth = desc.width * _WidthScale;
    float opFactor = opacity;

    if (kind == KIND_BABY_EDGE)
    {
        float wMul, oMul;
        SampleStaticCurve(desc.guideA, rawT, posWS, tanWS, skinNormWS, wMul, oMul);
        realWidth *= wMul;
        opFactor *= oMul;
    }
    else
    {
        float3 pA, tA, nA; float rA, thA, spdA;
        SampleGuide(desc.guideA, t, pA, tA, nA, rA, thA, spdA);

        float3 p = pA, T = tA, N = nA;
        float rad = rA, thick = thA, speed = spdA;

        if (desc.guideB != desc.guideA && desc.guideBlend > 1e-4)
        {
            float3 pB, tB, nB; float rB, thB, spdB;
            SampleGuide(desc.guideB, t, pB, tB, nB, rB, thB, spdB);
            // Align N_B hemisphere with N_A to avoid interpolation collapse
            if (dot(nA, nB) < 0.0) nB = -nB;
            p = lerp(pA, pB, desc.guideBlend);
            T = normalize(lerp(tA, tB, desc.guideBlend));
            N = lerp(nA, nB, desc.guideBlend);
            N = normalize(N - T * dot(N, T));
            rad = lerp(rA, rB, desc.guideBlend);
            thick = lerp(thA, thB, desc.guideBlend);
            speed = lerp(spdA, spdB, desc.guideBlend);
        }

        float3 B = normalize(cross(T, N));
        float3 off = float3(0, 0, 0);
        float3 dOff = float3(0, 0, 0);

        if (kind == KIND_SMOOTH_CARD)
        {
            // Clump slightly toward tips while preserving full sheet width & solid hem coverage over white clothing
            float clumpShrink = lerp(1.0, 1.0 - clump * 0.25, smoothstep(0.25, 0.95, t));
            float waveEnv = smoothstep(0.05, 0.32, t);
            float wAng = t * desc.curlFreq + desc.curlPhase;
            float wN = sin(wAng) * desc.curlAmp * waveEnv;
            float wB = cos(wAng * 0.92 + 0.7) * desc.curlAmp * 0.65 * waveEnv;
            float dwN = cos(wAng) * desc.curlAmp * desc.curlFreq * waveEnv;
            float dwB = -sin(wAng * 0.92 + 0.7) * desc.curlAmp * 0.60 * desc.curlFreq * waveEnv;

            off = N * (desc.offsetN * rad * clumpShrink + wN) + B * (desc.offsetB * thick + wB);
            dOff = N * dwN + B * dwB;
            realWidth *= lerp(0.62, 1.0, smoothstep(0.0, 0.06, rawT)) * lerp(1.0, 0.58, smoothstep(0.88, 1.0, rawT));
            opFactor *= 1.0 - smoothstep(0.94, 1.0, rawT);
        }
        else if (kind == KIND_BRAID_PLAIT3)
        {
            // Tightly bound cylindrical 3-lobe scalloped braid silhouette; per-pixel fragment shader renders crisp chevron plaits!
            float tight = 1.0 - 0.32 * smoothstep(0.90, 1.0, t);
            float scallop = 0.94 + 0.08 * cos(3.0 * cylPhi + desc.curlPhase);
            float rBraid = rad * tight * scallop;
            off = N * (desc.offsetN * rBraid) + B * (desc.offsetB * rBraid);
            dOff = float3(0, 0, 0);
            realWidth *= lerp(1.0, 0.45, smoothstep(0.90, 1.0, rawT));
            opFactor *= 1.0 - smoothstep(0.95, 1.0, rawT);
        }
        else if (kind == KIND_TWIST_HELIX2)
        {
            // Tightly bound 2-lobe helical twist cylinder; fragment shader adds deep diagonal helical groove relief!
            float tight = 1.0 - 0.28 * smoothstep(0.90, 1.0, t);
            float twistAng = 2.0 * cylPhi + t * min(desc.curlFreq * 0.10, 10.0) + desc.curlPhase;
            float scallop = 0.92 + 0.10 * cos(twistAng);
            float rTwist = rad * tight * scallop;
            off = N * (desc.offsetN * rTwist) + B * (desc.offsetB * rTwist);
            dOff = float3(0, 0, 0);
            realWidth *= lerp(1.0, 0.45, smoothstep(0.90, 1.0, rawT));
            opFactor *= 1.0 - smoothstep(0.95, 1.0, rawT);
        }
        else if (kind == KIND_LOC_COIL)
        {
            // Chunky organic lumpy dreadlock core strictly inside loc radius (zero merging between adjacent locs!)
            float lumpy = 1.0 + 0.13 * sin(t * 26.0 + desc.curlPhase) + 0.07 * cos(t * 43.0 + desc.melaninRnd * 6.283);
            float tipPinch = 1.0 - 0.32 * smoothstep(0.88, 1.0, t);
            float rLoc = rad * lumpy * tipPinch * desc.curlAmp;
            float kinkAng = t * 14.0 + desc.curlPhase + desc.melaninRnd * 6.283;
            float kink = (radFrac > 0.65) ? (0.10 * rad) : 0.0;
            float lx = desc.offsetN * rLoc + cos(kinkAng) * kink;
            float ly = desc.offsetB * rLoc + sin(kinkAng) * kink;
            off = N * lx + B * ly;
            dOff = (N * (-sin(kinkAng)) + B * cos(kinkAng)) * (kink * 14.0);
            realWidth *= lerp(1.0, 0.48, smoothstep(0.88, 1.0, rawT));
            opFactor *= 1.0 - smoothstep(0.94, 1.0, rawT);
        }
        else if (kind == KIND_AFRO_COIL)
        {
            // Tight 4C springy helical coils around afro/puff guides
            float ang = t * desc.curlFreq + desc.curlPhase;
            float coilEnv = smoothstep(0.05, 0.25, t);
            float cx = cos(ang) * desc.curlAmp * coilEnv;
            float cy = sin(ang) * desc.curlAmp * coilEnv;
            float dcx = -sin(ang) * desc.curlAmp * desc.curlFreq * coilEnv;
            float dcy =  cos(ang) * desc.curlAmp * desc.curlFreq * coilEnv;

            off = N * (desc.offsetN * rad + cx) + B * (desc.offsetB * thick + cy);
            dOff = N * dcx + B * dcy;
            realWidth *= lerp(1.0, 0.38, smoothstep(0.65, 1.0, rawT));
            opFactor *= 1.0 - smoothstep(0.84, 1.0, rawT);
        }
        else // KIND_FLYAWAY
        {
            // Loose delicate stray wisps arching cleanly off braids, locs, cards, and puffs
            float peel = smoothstep(0.04, 0.38, rawT);
            float arch = sin(rawT * 3.14159265) * 0.65 + rawT * 0.55;
            float wAng = t * desc.curlFreq + desc.curlPhase;
            float wx = sin(wAng) * desc.curlAmp * peel;
            float wy = cos(wAng * 1.13 + 0.9) * desc.curlAmp * 0.78 * peel;
            float dwx = cos(wAng) * desc.curlAmp * desc.curlFreq * peel;
            float dwy = -sin(wAng * 1.13 + 0.9) * desc.curlAmp * 0.88 * desc.curlFreq * peel;

            off = N * (desc.offsetN * rad * (0.75 + 0.45 * arch) + wx) + B * (desc.offsetB * thick * (0.75 + 0.45 * arch) + wy);
            dOff = N * dwx + B * dwy;
            realWidth *= lerp(0.85, 0.22, smoothstep(0.45, 1.0, rawT));
            opFactor *= smoothstep(0.0, 0.14, rawT) * (1.0 - smoothstep(0.58, 1.0, rawT));
        }

        guideCenterWS = p;
        posWS = p + off;
        // Blend analytical offset derivative with guide curve speed so braid/twist/curl speculars tilt accurately!
        tanWS = normalize(T * speed + dOff * 0.65);
    }

    // Ribbon side vector: skin-tangent for skin-projected laid edges / baby hairs (ZERO forehead clipping at side angles!),
    // camera-facing billboard for free-floating 3D strands and flyaways!
#if defined(SLOP_STRAND_SHADOW_PASS)
    // drawn for the shadow map: the ribbons face the LIGHT (facing the camera, a ribbon seen edge-on from the light cast nothing)
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 viewDir = normalize(_LightPosition - posWS);
    #else
    float3 viewDir = _LightDirection;
    #endif
#else
    float3 viewDir = normalize(_WorldSpaceCameraPos - posWS);
#endif
    float3 sideDir;
    float3 faceNorm;
    if (kind == KIND_BABY_EDGE && dot(skinNormWS, skinNormWS) > 0.25)
    {
        sideDir = cross(skinNormWS, tanWS);
        sideDir = length(sideDir) > 1e-5 ? normalize(sideDir) : normalize(cross(viewDir, tanWS));
        faceNorm = skinNormWS;
    }
    else
    {
        sideDir = cross(viewDir, tanWS);
        sideDir = length(sideDir) > 1e-5 ? normalize(sideDir) : float3(1, 0, 0);
        faceNorm = normalize(cross(tanWS, sideDir));
        if (dot(faceNorm, viewDir) < 0.0) faceNorm = -faceNorm;
        // Macro cylindrical tube shading for braids, twists, and locs: use true outward radial normal from each
        // braid/loc centerline so neighboring braids & chunky locs separate with crisp 3D cylindrical depth & shadow creases!
        if (kind == KIND_BRAID_PLAIT3 || kind == KIND_TWIST_HELIX2 || kind == KIND_LOC_COIL)
        {
            float3 radialOut = posWS - guideCenterWS;
            radialOut = radialOut - tanWS * dot(radialOut, tanWS);
            if (dot(radialOut, radialOut) > 1e-8)
            {
                float3 tubeN = normalize(radialOut);
                faceNorm = normalize(lerp(faceNorm, tubeN, 0.82));
                // Crevice darkening along the sides/back of each braid & loc tube separates adjacent braids cleanly
                float rimVis = saturate(dot(tubeN, viewDir) * 0.65 + 0.35);
                depthAO *= lerp(0.36, 1.0, rimVis);
            }
        }
    }

    // Sub-pixel screen-space AA width clamping + perceptual energy conservation (prevents shimmering & dropout)
#if defined(SLOP_STRAND_SHADOW_PASS)
    // the shadow map's texel, not the camera's pixel: a directional light's cascades are orthographic (no distance in it), and the
    // camera's distance made strand shadows thinner and then clipped as the camera pulled back. A cascade is a quarter of the atlas
    // (the size is last frame's during casting); a punctual light's tile is perspective from the light.
    float pixelSizeWS;
    if (UNITY_MATRIX_P._m33 > 0.5)
        pixelSizeWS = 2.0 / max(abs(UNITY_MATRIX_P._m11) * max(_MainLightShadowmapSize.w * 0.5, 256.0), 1.0);
    else
        pixelSizeWS = 2.0 * max(distance(posWS, _LightPosition), 0.04)
                    / max(abs(UNITY_MATRIX_P._m11) * max(_AdditionalShadowmapSize.w * 0.25, 256.0), 1.0);
#else
    float distCam = max(distance(posWS, _WorldSpaceCameraPos), 0.04);
    float projY = max(abs(UNITY_MATRIX_P._m11) * _ScreenParams.y, 1.0);
    float pixelSizeWS = (2.0 * distCam) / projY;
#endif

    bool isFine = (kind == KIND_FLYAWAY) || (kind == KIND_BABY_EDGE);
    float minWidthWS = pixelSizeWS * (isFine ? 1.18 : 1.38);
    float drawWidth = max(realWidth, minWidthWS);
    float rawCov = saturate(realWidth / max(drawWidth, 1e-6));
    // Gentle perceptual curve keeps gossamer edges legible while keeping primary strands opaque over white tops
    float aaCov = isFine ? pow(rawCov, 0.66) : saturate(pow(rawCov, 0.42) * 1.28);

    posWS += sideDir * (side * drawWidth * 0.5);

    o.posWS = posWS;
    o.tanWS = tanWS;
    o.sideWS = sideDir;
    o.faceNormWS = faceNorm;
    o.skinNormWS = skinNormWS;
    o.t = t;
    o.uCross = side;
    o.coverage = saturate(aaCov * opFactor * _AlphaBoost);
    o.depthAO = depthAO;
    o.melanin = desc.melaninRnd;
    o.tipStart = desc.tipStart;
    o.kind = kind;
    o.subStrand = subStrand;
    o.stitchFreq = desc.curlFreq;
    o.stitchPhase = desc.curlPhase;
    o.hatSide = StrandHatSideWS(posWS);
    o.cylPhi = cylPhi;
    o.radFrac = radFrac;
    o.rawT = rawT;
    o.seed = StrandCoverageSeed(strandId);
    return o;
}

// ------------------------------------------------------------------------------------------------
// Forward Lit Pass (Marschner / Kajiya-Kay Cylindrical Fiber R + TT + TRT Lighting)
// ------------------------------------------------------------------------------------------------

#if !defined(SLOP_STRAND_DEPTH_PASS)

struct StrandVaryings
{
    float3 posWS       : TEXCOORD0;
    half3  tanWS       : TEXCOORD1;
    half3  sideWS      : TEXCOORD2;
    half3  faceNormWS  : TEXCOORD3;
    half4  strandInfo  : TEXCOORD4; // x = t, y = uCross (-1..1), z = coverage, w = depthAO
    half4  strandMeta  : TEXCOORD5; // x = melaninRnd, y = isFlyaway, z = isBabyEdge, w = fogFactor
    half3  vertexSH    : TEXCOORD6;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD7;
#endif
    float4 stitchInfo  : TEXCOORD8; // x = hatSide, y = stitchFreq, z = stitchPhase, w = stitchMode (1=braid, 2=twist, 3=loc)
    half4  tubeMeta    : TEXCOORD9; // x = cylPhi, y = radFrac, z = rawT, w = 0
    nointerpolation uint strandSeed : TEXCOORD10; // StrandCoverageSeed (the same on every vertex of a strand: not interpolated, so exact)
    float4 positionCS  : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

StrandVaryings HairStrandForwardVertex(StrandAttributes input)
{
    StrandVaryings o = (StrandVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

    EvaluatedStrandVertex ev = EvaluateStrandVertex(input);
    o.posWS = ev.posWS;
    o.tanWS = (half3)ev.tanWS;
    o.sideWS = (half3)ev.sideWS;
    o.faceNormWS = (half3)ev.faceNormWS;
    o.strandInfo = half4((half)ev.t, (half)ev.uCross, (half)ev.coverage, (half)ev.depthAO);

    half isFly = (ev.kind == KIND_FLYAWAY || (ev.kind == KIND_BABY_EDGE && ev.subStrand == 1u)) ? 1.0h : 0.0h;
    half isEdge = (ev.kind == KIND_BABY_EDGE && ev.subStrand == 0u) ? 1.0h : 0.0h;

    float4 clipPos = TransformWorldToHClip(ev.posWS);
    o.positionCS = clipPos;
    o.strandMeta = half4((half)ev.melanin, isFly, isEdge, (half)ComputeFogFactor(clipPos.z));
    o.vertexSH = SampleSH(ev.faceNormWS);
    float stMode = ev.kind == KIND_BRAID_PLAIT3 ? 1.0 : ev.kind == KIND_TWIST_HELIX2 ? 2.0 : ev.kind == KIND_LOC_COIL ? 3.0 : 0.0;
    o.stitchInfo = float4(ev.hatSide, ev.stitchFreq, ev.stitchPhase, stMode);
    o.tubeMeta = half4((half)ev.cylPhi, (half)ev.radFrac, (half)ev.rawT, 0.0h);
    o.strandSeed = ev.seed;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    VertexPositionInputs vpi = (VertexPositionInputs)0;
    vpi.positionWS = ev.posWS;
    vpi.positionCS = clipPos;
    float4 ndc = clipPos * 0.5;
    vpi.positionNDC = float4(ndc.x, ndc.y * _ProjectionParams.x, clipPos.z, clipPos.w);
    vpi.positionNDC.xy += ndc.w;
    o.shadowCoord = GetShadowCoord(vpi);
#endif
    return o;
}

half StrandKajiyaSpec(half3 T, half3 H, half expVal)
{
    half TdotH = dot(T, H);
    half sinTH2 = saturate(1.0h - TdotH * TdotH);
    return pow(sinTH2 + 1e-4h, expVal * 0.5h);
}

half StrandMainShadow(float4 shadowCoord, float3 posWS)
{
#if !defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    return 1.0h;
#elif defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_STRAND_BLEND)
    return SampleScreenSpaceShadowmap(shadowCoord);
#else
    ShadowSamplingData data = GetMainLightShadowSamplingData();
    half4 params = GetMainLightShadowParams();
    float4 o0 = data.shadowOffset0 * 1.6, o1 = data.shadowOffset1 * 1.6;
    half4 tap;
    tap.x = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o0.xy, 0));
    tap.y = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o0.zw, 0));
    tap.z = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o1.xy, 0));
    tap.w = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz + float3(o1.zw, 0));
    half shadow = LerpWhiteTo(dot(tap, 0.25h), params.x);
    shadow = BEYOND_SHADOW_FAR(shadowCoord) ? 1.0h : shadow;
    return lerp(shadow, 1.0h, GetMainLightShadowFade(posWS));
#endif
}

struct StrandLightingContext
{
    half3 N, T, T1, T2, V;
    half3 albedo;
    half3 spec1Color, spec2Color, ttColor;
    half exp1, exp2;
    half wrap;
    half directAO;
    half ttBoost;
};

half3 EvalStrandLight(Light light, StrandLightingContext s)
{
    half3 L = light.direction;
    half3 H = SafeNormalize(L + s.V);
    half NdotL = dot(s.N, L);

    // Cylindrical hair diffuse (rich wrapped diffuse modulated by sin(T,L) — zero dusty-gray floor on jet-black hair!)
    half TdotL = dot(s.T, L);
    half sinTL = sqrt(saturate(1.0h - TdotL * TdotL));
    half wrapDiff = saturate((NdotL + s.wrap) / (1.0h + s.wrap));
    half diffuse = wrapDiff * lerp(0.72h, 1.0h, sinTL);

    // Primary cuticle R lobe + Secondary colored TRT lobe
    half specVis = smoothstep(-0.22h, 0.32h, NdotL);
    half rLobe = StrandKajiyaSpec(s.T1, H, s.exp1);
    half trtLobe = StrandKajiyaSpec(s.T2, H, s.exp2);

    // Forward backlit TT transmission lobe (gives rim-lit flyaways & outer strands genuine photographic halo!)
    half backCos = saturate(dot(-L, s.V));
    half ttLobe = pow(backCos, 3.5h) * sinTL * s.ttBoost;

    half atten = light.distanceAttenuation * light.shadowAttenuation * s.directAO;
    half3 direct = s.albedo * diffuse + (s.spec1Color * rLobe + s.spec2Color * trtLobe) * specVis + s.ttColor * ttLobe;
    return light.color * atten * direct;
}

void HairStrandForwardFragment(
    StrandVaryings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
#if defined(SLOP_STRAND_SAMPLE_MASK)
    , out uint outCoverage : SV_Coverage
#endif
)
{
#if defined(SLOP_STRAND_SAMPLE_MASK)
    outCoverage = 0xFFFFFFFFu;   // every sample (ANDed with the triangle's own and alpha-to-coverage's)
#endif
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    clip(-input.stitchInfo.x);

    half t        = input.strandInfo.x;
    half uCross   = clamp(input.strandInfo.y, -1.0h, 1.0h);
    half coverage = input.strandInfo.z;
    half depthAO  = input.strandInfo.w;
    half melanin  = input.strandMeta.x;
    half isFly    = input.strandMeta.y;
    half isEdge   = input.strandMeta.z;

    // Cylindrical cross-section profile (rounded edge falloff across each hair fiber!)
    half crossProfile = sqrt(saturate(1.0h - uCross * uCross));

#if defined(_STRAND_BLEND)
    // True smooth alpha blending for gossamer baby hairs, laid edges, and backlit flyaways (zero stipple!)
    half outAlpha = saturate(coverage * lerp(0.70h, 1.0h, crossProfile)) * saturate(crossProfile * 1.35h);
    clip(outAlpha - 0.006h);
#else
    // Coverage with MSAA (solid hair even over bright white tops), stable IGN dither without MSAA; each strand its own samples / dither
    // cells (_SlopStrandSharedCoverage above): a strand of alpha a covers round(a x samples) samples, a run of them rotated by its seed, the
    // fraction dithered per pixel AND strand (stochastic transparency), so n strands over a pixel leave ~(1 - a)^n of it uncovered.
    half outAlpha = saturate(coverage * lerp(0.86h, 1.0h, crossProfile));
    bool ownCoverage = _SlopStrandSharedCoverage < 0.5;
    uint seed = input.strandSeed;
    float strandDither = ownCoverage ? (float)(seed & 0xFFFFu) * (1.0 / 65536.0) : 0.0;
    if (_AlphaToMaskAvailable != 0.0)
    {
        clip(outAlpha - 0.04h);
    #if defined(SLOP_STRAND_SAMPLE_MASK)
        uint samples = GetRenderTargetSampleCount();
        // A shader that writes SV_Coverage gets NO hardware alpha-to-coverage (measured on the handheld's AMD driver: alpha 0.25 left the
        // strands solid), so the mask is always made here; the shared coverage = every strand the same run of samples (no rotation, no
        // strand dither), which is what alpha-to-coverage did (its own 2x2 pattern instead of the noise here).
        if (samples > 1u && samples <= 16u)
        {
            float d = frac(InterleavedGradientNoise(input.positionCS.xy, 0) + strandDither);
            uint k = min((uint)((float)outAlpha * (float)samples + d), samples);
            clip(k == 0u ? -1.0 : 1.0);
            uint run = (1u << k) - 1u;
            uint r = ownCoverage ? (seed >> 16) % samples : 0u;
            outCoverage = ((run << r) | (run >> (samples - r))) & ((1u << samples) - 1u);
            outAlpha = 1.0h;
        }
    #endif
    }
    else
    {
        half dither = (half)frac(InterleavedGradientNoise(input.positionCS.xy, 0) + strandDither);
        clip(outAlpha - clamp(dither, 0.05h, 0.95h));
        outAlpha = 1.0h;
    }
#endif

    // Dyed tips (hair.tipColor + hair.tipLength): continuous salon ombré along individual strands (disabled on baby edges)
    half tipMix = 0.0h;
    if (_AllowTipDye > 0.5h && _TipLength > 0.001h && isEdge < 0.5h)
    {
        half tDye = max(t, (half)input.tubeMeta.z * 0.96h);
        half tipStart = 1.0h - saturate(_TipLength);
        half tipEdge = lerp(0.08h, 0.22h, saturate(_TipLength));
        half tipShift = (melanin - 0.5h) * 0.16h;
        tipMix = smoothstep(tipStart - tipEdge + tipShift, tipStart + tipEdge + tipShift, tDye);
    }
    half3 hairBase = lerp(_HairColor.rgb, _TipColor.rgb, tipMix);
    half light = HairLightness(hairBase);
    half3 scatter = HairScatter(hairBase);

    // Physical per-strand melanin variation + root-to-tip gradation + light-aware internal bundle AO
    half rootTip = lerp(1.0h - _RootDarken * (1.0h - 0.55h * light), 1.0h + _TipLighten * (1.0h - 0.45h * light), t);
    half varScale = 1.0h - _StrandVariation * 0.5h + _StrandVariation * melanin;
    half cylTone = lerp(lerp(0.80h, 0.94h, light), 1.06h, crossProfile);
    half3 internalAO = lerp(0.28h + 0.58h * max(scatter, (half3)(light * 0.55h)), 1.0h, depthAO);

    // Rotationally-symmetric per-pixel 3-strand chevron plait / 2-strand helix / matted loc relief
    half stitchMode = (half)input.stitchInfo.w;
    half stitchShade = 1.0h;
    half fiberTilt = 0.0h;
    half stitchNormalShift = 0.0h;
    if (stitchMode > 0.5h)
    {
        float cylPhi = (float)input.tubeMeta.x;
        float stFreq = input.stitchInfo.y;
        float stPhase = input.stitchInfo.z;
        if (stitchMode < 1.5h)
        {
            // Smooth continuous 3-strand plait waves without hard frac/step checkerboard boundaries
            float st = (float)t * stFreq + stPhase;
            float wA = 0.5 + 0.5 * sin(st + cylPhi);
            float wB = 0.5 + 0.5 * sin(st - cylPhi + 1.5708);
            half groove = (half)smoothstep(0.15, 0.85, max(wA, wB));
            stitchShade = lerp(0.70h, 1.08h, groove);
            fiberTilt = (half)((wA - wB) * 0.42);
            stitchNormalShift = (half)cos(st + cylPhi) * 0.14h;
        }
        else if (stitchMode < 2.5h)
        {
            // 2-strand helical rope twist around cylinder azimuth
            float helixAng = (float)t * stFreq + stPhase + 2.0 * cylPhi;
            half groove = (half)smoothstep(-0.80, 0.55, sin(helixAng));
            stitchShade = lerp(0.50h, 1.16h, groove);
            fiberTilt = 0.52h;
            stitchNormalShift = (half)cos(helixAng) * 0.36h;
        }
        else
        {
            // Matted coily 4C dreadlock pebble texture
            float matAng = (float)t * stFreq * 1.4 + cylPhi * 3.0 + (float)melanin * 12.0;
            half matTex = 0.5h + 0.30h * (half)sin(matAng) + 0.20h * (half)cos((float)t * stFreq * 2.7 - cylPhi * 2.0);
            stitchShade = lerp(0.58h, 1.12h, saturate(matTex));
            fiberTilt = (melanin - 0.5h) * 1.35h;
            stitchNormalShift = (matTex - 0.5h) * 0.40h;
        }
    }
    half3 albedo = hairBase * rootTip * varScale * cylTone * internalAO * stitchShade;

    // Cylindrical fiber normal & tangent reconstruction (with diagonal braid/twist/loc fiber flow tilt + stitch normal relief!)
    half3 T = SafeNormalize(input.tanWS);
    half3 S = SafeNormalize(input.sideWS);
    half3 F = SafeNormalize(input.faceNormWS);
    if (abs(fiberTilt) > 0.01h) T = SafeNormalize(T * cos(fiberTilt) + S * sin(fiberTilt));
    half3 N = SafeNormalize(S * (uCross * (isEdge > 0.5h ? 0.35h : 0.72h)) + F * max(0.35h, crossProfile));
    if (abs(stitchNormalShift) > 0.01h) N = SafeNormalize(N + T * stitchNormalShift);
    half3 V = GetWorldSpaceNormalizeViewDir(input.posWS);

    // Anime cel-shaded fallback if strands are explicitly enabled in anime art style
    if (SLOP_TOON_ON)
    {
        half3 toonAlb = max(hairBase * 1.15h, half3(0.008h, 0.0075h, 0.0095h)) * (0.90h + 0.20h * melanin);
        half3 tN = ToonNormal(N, input.posWS, 0.45h);
        #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        float4 tCoord = input.shadowCoord;
        #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
        float4 tCoord = TransformWorldToShadowCoord(input.posWS);
        #else
        float4 tCoord = float4(0, 0, 0, 0);
        #endif
        float2 tScreen = GetNormalizedScreenSpaceUV(input.positionCS);
        half3 tCol = ToonLighting(toonAlb, tN, V, input.posWS, tCoord, tScreen, 0.8h);
        outColor = half4(MixFog(tCol, InitializeInputDataFog(float4(input.posWS, 1.0), input.strandMeta.w)), outAlpha);
    #ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = EncodeMeshRenderingLayer();
    #endif
        return;
    }

    // Screen-space AO (modulated down on fine blended flyaways/edges so skin SSAO doesn't darken forehead baby hairs)
    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
    half ssao = 1.0h;
#if defined(_SCREEN_SPACE_OCCLUSION)
    ssao = lerp(GetScreenSpaceAmbientOcclusion(screenUV).indirectAmbientOcclusion, 1.0h, max(isFly, isEdge) * 0.75h);
#endif
    half gapShade = lerp(1.0h, ssao, 0.55h);

    // Cuticle Fresnel + per-strand highlight breakup (tame sub-pixel salt-and-pepper sparkle on braids/twists!)
    half ndv = saturate(dot(N, V));
    half fresnel = 0.22h + 0.78h * pow(saturate(1.0h - ndv), 3.0h);
    half glint = (stitchMode > 0.5h && stitchMode < 2.5h) ? (0.68h + 0.50h * melanin) : (0.45h + 1.05h * melanin);
    half edgeGelSheen = isEdge > 0.5h ? 1.25h : 1.0h; // sleek gel sheen on laid edges

    half shiftJitter = (melanin - 0.5h) * 0.14h;
    StrandLightingContext ctx = (StrandLightingContext)0;
    ctx.N = N;
    ctx.T = T;
    ctx.T1 = SafeNormalize(T + (_SpecShift1 + shiftJitter) * N);
    ctx.T2 = SafeNormalize(T + (_SpecShift2 + shiftJitter) * N);
    ctx.V = V;
    ctx.albedo = albedo;
    ctx.spec1Color = (_SpecStrength1 * fresnel * glint * edgeGelSheen) * half3(1.0h, 0.96h, 0.92h);

    half3 spec2Dark = saturate(albedo * 4.2h + half3(0.0055h, 0.0040h, 0.0030h));
    half3 spec2Light = sqrt(max(hairBase, 1e-4h)) * 0.72h;
    ctx.spec2Color = (_SpecStrength2 * (0.60h + 0.75h * melanin)) * lerp(spec2Dark, spec2Light, light);

    // Warm espresso-chestnut TT glow on dark hair, rich translucent self-color on light/dyed hair
    half3 ttDark = half3(0.055h, 0.032h, 0.018h) + hairBase * 1.2h;
    half3 ttLight = sqrt(max(hairBase, 1e-4h)) * 0.52h;
    ctx.ttColor = lerp(ttDark, ttLight, light) * _Translucency;
    ctx.ttBoost = lerp(0.42h, 2.25h, isFly) * (isEdge > 0.5h ? 0.22h : 1.0h);

    ctx.exp1 = _SpecExp1 * lerp(0.75h, 1.35h, melanin);
    ctx.exp2 = _SpecExp2;
    ctx.wrap = _Wrap + 0.22h * light;
    ctx.directAO = lerp(lerp(0.62h, 0.86h, light), 1.0h, depthAO);

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord = input.shadowCoord;
    #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    float4 shadowCoord = TransformWorldToShadowCoord(input.posWS);
    #else
    float4 shadowCoord = float4(0, 0, 0, 0);
    #endif

    Light mainLight = GetMainLight();
    mainLight.shadowAttenuation = isEdge > 0.5h ? 1.0h : StrandMainShadow(shadowCoord, input.posWS);
#if defined(_LIGHT_COOKIES)
    mainLight.color *= SampleMainLightCookie(input.posWS);
#endif
    half3 color = EvalStrandLight(mainLight, ctx);

    InputData inputData = (InputData)0;
    inputData.positionWS = input.posWS;
    inputData.normalizedScreenSpaceUV = screenUV;

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light lamp = GetAdditionalLight(lightIndex, input.posWS, half4(1, 1, 1, 1));
        lamp.color *= gapShade;
        color += EvalStrandLight(lamp, ctx);
    }
    #endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light lamp = GetAdditionalLight(lightIndex, input.posWS, half4(1, 1, 1, 1));
        lamp.color *= gapShade;
        color += EvalStrandLight(lamp, ctx);
    LIGHT_LOOP_END
#endif

    // Ambient GI + faint warm cuticle ambient sheen so black hair keeps individual strand separation in shade
    half ambAO = ssao * lerp(lerp(0.52h, 0.82h, light), 1.0h, depthAO);
    color += input.vertexSH * albedo * ambAO;
    half3 hairTint = hairBase / max(max(hairBase.r, max(hairBase.g, hairBase.b)), 1e-4h);
    half sheen = _AmbientSheen * (0.40h + 1.20h * melanin) * crossProfile;
    color += input.vertexSH * lerp(half3(1, 1, 1), hairTint, 0.65h) * (sheen * ambAO);

    color = MixFog(color, InitializeInputDataFog(float4(input.posWS, 1.0), input.strandMeta.w));
    outColor = half4(color, outAlpha);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#else

// ------------------------------------------------------------------------------------------------
// ShadowCaster / DepthOnly / DepthNormals Passes (Opaque A2C strands only; skip fine blended wisps!)
// ------------------------------------------------------------------------------------------------

struct StrandDepthVaryings
{
    float3 normalWS   : TEXCOORD0;
    half2  covHat     : TEXCOORD1; // x = coverage, y = hatSide
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

StrandDepthVaryings HairStrandDepthVertex(StrandAttributes input)
{
    StrandDepthVaryings o = (StrandDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

#if defined(_STRAND_BLEND)
    // Blended gossamer baby hairs & flyaways do not write shadow map or depth buffer (prevents forehead shadow acne!)
    o.positionCS = asfloat(0x7fc00000u);
    return o;
#else
    EvaluatedStrandVertex ev = EvaluateStrandVertex(input);
    o.normalWS = ev.faceNormWS;
    o.covHat = half2((half)ev.coverage, (half)ev.hatSide);

    #if defined(SLOP_STRAND_SHADOW_PASS)
        #if _CASTING_PUNCTUAL_LIGHT_SHADOW
        float3 lightDirWS = normalize(_LightPosition - ev.posWS);
        #else
        float3 lightDirWS = _LightDirection;
        #endif
        o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(ev.posWS, ev.faceNormWS, lightDirWS)));
    #else
        o.positionCS = TransformWorldToHClip(ev.posWS);
    #endif
    return o;
#endif
}

half4 HairStrandShadowFragment(StrandDepthVaryings input) : SV_Target
{
    clip(-input.covHat.y);
    clip(input.covHat.x - 0.15h);
    return 0;
}

half HairStrandDepthOnlyFragment(StrandDepthVaryings input) : SV_Target
{
    clip(-input.covHat.y);
    clip(input.covHat.x - 0.15h);
    return input.positionCS.z;
}

void HairStrandDepthNormalsFragment(
    StrandDepthVaryings input
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    clip(-input.covHat.y);
    clip(input.covHat.x - 0.15h);
#if defined(_GBUFFER_NORMALS_OCT)
    float2 octNormalWS = PackNormalOctQuadEncode(normalize(input.normalWS));
    outNormalWS = half4(PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5)), 0.0);
#else
    outNormalWS = half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
#endif
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
#if defined(SLOP_STRAND_MOTION_PASS)
// ------------------------------------------------------------------------------------------------
// MotionVectors pass (2026-12-06, work/motion_vectors): URP's TAA reprojects each pixel by its motion vector. The strands are drawn
// in world space from buffers, so Unity knows nothing of their motion: the current position is the depth passes' (EvaluateStrandVertex,
// bit for bit: the pass is depth-tested against them) and last frame's = that position moved by its guide centre line's motion between
// last frame's nodes (_GuideNodesPrev, carried by _GuideCarryPrev) and this frame's; a laid edge moves with the head (_HeadToWorldPrev).
// The strand's turn round its guide and the camera-facing width are left out (millimetres). HairStrandRenderer.PrepareMotion fills them.
// ------------------------------------------------------------------------------------------------
#include "Assets/CharacterCreator/Shaders/SlopMotionVectors.hlsl"

float3 GuideCentre(uint guideIdx, float t, bool last)
{
    int count = max(2, (int)_GuideNodesPerStrand);
    float f = saturate(t) * (float)(count - 1);
    int i1 = clamp((int)floor(f), 0, count - 2);
    float u = f - (float)i1;
    int i0 = max(0, i1 - 1);
    int i2 = min(count - 1, i1 + 1);
    int i3 = min(count - 1, i1 + 2);
    uint baseIdx = guideIdx * (uint)count;
    float3 p0, p1, p2, p3;
    if (last)
    {
        p0 = _GuideNodesPrev[baseIdx + (uint)i0].posRad.xyz; p1 = _GuideNodesPrev[baseIdx + (uint)i1].posRad.xyz;
        p2 = _GuideNodesPrev[baseIdx + (uint)i2].posRad.xyz; p3 = _GuideNodesPrev[baseIdx + (uint)i3].posRad.xyz;
    }
    else
    {
        p0 = _GuideNodes[baseIdx + (uint)i0].posRad.xyz; p1 = _GuideNodes[baseIdx + (uint)i1].posRad.xyz;
        p2 = _GuideNodes[baseIdx + (uint)i2].posRad.xyz; p3 = _GuideNodes[baseIdx + (uint)i3].posRad.xyz;
    }
    float3 p = CatmullRomPos(p0, p1, p2, p3, u);
    if (last ? (_GuideCarryOnPrev > 0.5) : (_GuideCarryOn > 0.5))
        p = mul(last ? _GuideCarryPrev : _GuideCarry, float4(p, 1.0)).xyz;
    return p;
}

float3 StaticCurveLocal(uint startIdx, float t)
{
    int count = max(2, (int)_StaticNodesPerStrand);
    float f = saturate(t) * (float)(count - 1);
    int i1 = clamp((int)floor(f), 0, count - 2);
    float u = f - (float)i1;
    int i0 = max(0, i1 - 1);
    int i2 = min(count - 1, i1 + 1);
    int i3 = min(count - 1, i1 + 2);
    return CatmullRomPos(_StaticNodes[startIdx + (uint)i0].posWidth.xyz, _StaticNodes[startIdx + (uint)i1].posWidth.xyz,
                         _StaticNodes[startIdx + (uint)i2].posWidth.xyz, _StaticNodes[startIdx + (uint)i3].posWidth.xyz, u);
}

// last frame's position minus this frame's, for every vertex of the strand at this t
float3 StrandMotionShift(StrandAttributes input)
{
    uint strandId = (uint)(input.uv0.x + 0.5);
    StrandDesc desc = _Strands[strandId];
    uint kind = desc.packedMeta & 0xFu;
    float rawT = saturate(input.positionOS.x);
    if (kind == KIND_BABY_EDGE)
    {
        float4 pL = float4(StaticCurveLocal(desc.guideA, rawT), 1.0);
        return mul(_HeadToWorldPrev, pL).xyz - mul(_HeadToWorld, pL).xyz;
    }
    float t = rawT * desc.tipStart;
    float3 shift = GuideCentre(desc.guideA, t, true) - GuideCentre(desc.guideA, t, false);
    if (desc.guideB != desc.guideA && desc.guideBlend > 1e-4)
        shift = lerp(shift, GuideCentre(desc.guideB, t, true) - GuideCentre(desc.guideB, t, false), desc.guideBlend);
    return shift;
}

struct StrandMotionVaryings
{
    half2  covHat     : TEXCOORD0; // x = coverage, y = hatSide (the depth passes' clips)
    float4 curCS      : TEXCOORD1;
    float4 prevCS     : TEXCOORD2;
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

StrandMotionVaryings HairStrandMotionVertex(StrandAttributes input)
{
    StrandMotionVaryings o = (StrandMotionVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
#if defined(_STRAND_BLEND)
    o.positionCS = asfloat(0x7fc00000u);   // blended flyaways / edges: transparent, never in the motion pass
#else
    EvaluatedStrandVertex ev = EvaluateStrandVertex(input);
    o.covHat = half2((half)ev.coverage, (half)ev.hatSide);
    o.positionCS = TransformWorldToHClip(ev.posWS);
    SlopMotionFromWorld(ev.posWS, ev.posWS + StrandMotionShift(input), o.curCS, o.prevCS);
#endif
    return o;
}

float4 HairStrandMotionFragment(StrandMotionVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    clip(-input.covHat.y);
    clip(input.covHat.x - 0.15h);
    return SlopMotionOutput(input.curCS, input.prevCS);
}
#endif

#endif
