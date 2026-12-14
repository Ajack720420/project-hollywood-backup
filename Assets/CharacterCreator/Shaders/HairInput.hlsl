#ifndef SLOP_HAIR_INPUT_INCLUDED
#define SLOP_HAIR_INPUT_INCLUDED

// Shared by every pass of SlopCreator/Hair (one UnityPerMaterial layout for the SRP Batcher).
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Assets/CharacterCreator/Shaders/ToonProperties.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;
half _Cutoff;
half _BumpScale;
half4 _HairColor;       // linear tint (set per character by CharacterAppearance)
half4 _TipColor;        // dyed tips linear tint (twists, locs, curls, braids)
half _TipLength;        // 0 = off .. 0.85 = how far up from the strand tip _TipColor reaches
half _AllowTipDye;      // 1 = strands/tufts/cards/shells take dyed tips; 0 = slicked scalp caps, brows, lashes, beards
half _ColorBoost;       // texture gray -> albedo scale (dark hair)
half _TexMean;          // average gray of the texture where it covers, measured by CharacterPipeline
half _LightMatch;       // light hair: 1 = the strands average exactly the chosen color, whatever texture they use
half _LightContrast;    // light hair: how much of the texture's light and dark is kept
half _RootDarken;
half _TipLighten;
half _StrandVariation;
half _ShellStep;        // extra alpha cutoff per fur-shell level (0 = not a shell material)
half _ShellAO;          // inner shells darker
half _SpecShift1;
half _SpecShift2;
half _SpecExp1;
half _SpecExp2;
half _SpecStrength1;
half _SpecStrength2;
half _ShiftNoise;       // texture-driven highlight shift: breaks highlights up per strand / braid stitch
half _FlowTilt;         // opaque cores: fiber angle (radians) for texture alpha 1 (alpha 0.5 = along the strand)
half _Wrap;
half _EdgeSoftness;     // alpha-test edge ramp in pixels: alpha-to-coverage with MSAA, a stable dither without
half _SpecBreakup;      // fine hair / fur: highlights break into scattered glints, no glancing sheen (no plastic rim)
half _AmbientSheen;     // faint scattered reflection of the surrounding light: black hair keeps strands and form in shade
half _BlendGain;        // alpha-blended cards (brows, lashes, laid edges): texture alpha -> coverage
half _TipFade;          // alpha-blended cards: hairs taper to nothing toward their tips
half _ShellBlend;       // 1 = shells blended from the inside out (beards): vertex R = (_ShellBase - _ShellSpan * G) * border
half _ShellBase;
half _ShellSpan;
half _ShellCount;       // blended shells (make_hair.py: 10): a beard far away draws fewer of them
float4 _HatClip;        // hat over the hair (HatHairClip.cs): plane in the hair mesh's bind-pose space, xyz.p - w > 0 = cut inside hat
half _HatClipOn;
float4 _HeadX;          // body frame axes in hair bind-pose space (w = -dot(axis, headOrigin))
float4 _HeadY;
float4 _HeadZ;
float4 _HeadCurX;       // same axes rotated into the hair mesh's current posed space (updated for animated head turns)
float4 _HeadCurY;
float4 _HeadCurZ;
float4 _HatCenter;      // xyz = hat rim centre in head frame, w = cut height above rim (metres)
float4 _HatTuck;        // xy = inner hat rim radii (rx, rz), z = tuck band below rim, w = tuck on (0/1)
float4 _GlassesArm;     // temple arm, front point (head frame): x = outer face |x|, y = centre height, z; w = lens front z
float4 _GlassesCrest;   // temple arm, back point over the root of the ear: x = outer face |x|, y, z; w = frame's outer |x| at the hinges
float4 _GlassesMode;    // x = on (0/1), y = +1 hanging (locs/braids) / -1 volume (afro/twists), z = lens half-h, w = lens centre y
float4 _HatRim0;        // the hat's rim height (head frame y) in 16 sectors around the head (HatHairClip.MeasureRim), 4 per vector
float4 _HatRim1;
float4 _HatRim2;
float4 _HatRim3;
float _HatSweep;        // 0..1: hair hanging below the rim swings round to the back (a durag: braids come out at the nape)
float4 _HairSway;       // secondary motion (HairSway.cs): xyz = mean tip offset (world, m), w = on (0/1)
float4 _HairSwayAxis;   // xyz = chest origin (world), w = head Y (world): hair hangs below it
float4 _HairSwayFrameX; // xyz = posed chest Right axis (world), w = per-strand spread/dispersion (0..1)
float4 _HairSwayFrameZ; // xyz = posed chest Forward axis (world), w = kinematic nape/collar clearance on forward lean (m)
float4 _HairCh0A;       // Front-Left chain: A = upper-mid, B = lower-mid, C = tip (w = dynamic strand flare)
float4 _HairCh0B;
float4 _HairCh0C;
float4 _HairCh1A;       // Front-Right chain
float4 _HairCh1B;
float4 _HairCh1C;
float4 _HairCh2A;       // Back-Left chain
float4 _HairCh2B;
float4 _HairCh2C;
float4 _HairCh3A;       // Back-Center chain (nape / spine / ponytail)
float4 _HairCh3B;
float4 _HairCh3C;
float4 _HairCh4A;       // Back-Right chain
float4 _HairCh4B;
float4 _HairCh4C;
// Last frame's sway (HairSway.cs writes the values it drew with the frame before): the MotionVectors pass sways last frame's
// position with them (2026-12-06, SlopMotionVectors.hlsl)
float4 _HairSwayPrev;
float4 _HairSwayAxisPrev;
float4 _HairSwayFrameXPrev;
float4 _HairSwayFrameZPrev;
float4 _HairCh0APrev;
float4 _HairCh0BPrev;
float4 _HairCh0CPrev;
float4 _HairCh1APrev;
float4 _HairCh1BPrev;
float4 _HairCh1CPrev;
float4 _HairCh2APrev;
float4 _HairCh2BPrev;
float4 _HairCh2CPrev;
float4 _HairCh3APrev;
float4 _HairCh3BPrev;
float4 _HairCh3CPrev;
float4 _HairCh4APrev;
float4 _HairCh4BPrev;
float4 _HairCh4CPrev;
SLOP_TOON_PROPERTIES     // art style (CharacterStyle): anime cel shading + outlines
CBUFFER_END

// Smooth C1 piecewise cubic Hermite curve along a 3-segment chain:
// P0 = 0 (root pinned), P1 = A (upper-mid, u = 1/3), P2 = B (lower-mid, u = 2/3), P3 = C (tip, u = 1).
// Preserves S-curve root-to-tip traveling waves without convex-hull damping.
float3 EvalHairChain(float3 A, float3 B, float3 C, float u)
{
    float s = saturate(u) * 3.0;
    float3 p0, p1, m0, m1;
    float t;
    if (s < 1.0)
    {
        t = s;
        p0 = float3(0.0, 0.0, 0.0);
        p1 = A;
        m0 = float3(0.0, 0.0, 0.0);
        m1 = 0.5 * B;
    }
    else if (s < 2.0)
    {
        t = s - 1.0;
        p0 = A;
        p1 = B;
        m0 = 0.5 * B;
        m1 = 0.5 * (C - A);
    }
    else
    {
        t = s - 2.0;
        p0 = B;
        p1 = C;
        m0 = 0.5 * (C - A);
        m1 = C - B;
    }
    float t2 = t * t;
    float t3 = t2 * t;
    return (2.0 * t3 - 3.0 * t2 + 1.0) * p0
         + (t3 - 2.0 * t2 + t) * m0
         + (-2.0 * t3 + 3.0 * t2) * p1
         + (t3 - t2) * m1;
}

// True multi-chain, multi-segment secondary hair motion (HairSway.cs): blends 5 anatomical chains
// (Front-Left, Front-Right, Back-Left, Back-Center, Back-Right) x 3 coupled segments in the posed
// UpperChest frame, applies subtle per-strand phase/amplitude/fan breakup via vertex color B, and
// blocks inward torso/jacket penetration against a posed chest ellipse.
// The sway's inputs, this frame's (HairSwayNow) or last frame's (HairSwayLast: the MotionVectors pass)
struct HairSwayState
{
    float4 sway, axis, frameX, frameZ;
    float4 c0a, c0b, c0c, c1a, c1b, c1c, c2a, c2b, c2c, c3a, c3b, c3c, c4a, c4b, c4c;
};

HairSwayState HairSwayNow()
{
    HairSwayState s;
    s.sway = _HairSway; s.axis = _HairSwayAxis; s.frameX = _HairSwayFrameX; s.frameZ = _HairSwayFrameZ;
    s.c0a = _HairCh0A; s.c0b = _HairCh0B; s.c0c = _HairCh0C;
    s.c1a = _HairCh1A; s.c1b = _HairCh1B; s.c1c = _HairCh1C;
    s.c2a = _HairCh2A; s.c2b = _HairCh2B; s.c2c = _HairCh2C;
    s.c3a = _HairCh3A; s.c3b = _HairCh3B; s.c3c = _HairCh3C;
    s.c4a = _HairCh4A; s.c4b = _HairCh4B; s.c4c = _HairCh4C;
    return s;
}

HairSwayState HairSwayLast()
{
    HairSwayState s;
    s.sway = _HairSwayPrev; s.axis = _HairSwayAxisPrev; s.frameX = _HairSwayFrameXPrev; s.frameZ = _HairSwayFrameZPrev;
    s.c0a = _HairCh0APrev; s.c0b = _HairCh0BPrev; s.c0c = _HairCh0CPrev;
    s.c1a = _HairCh1APrev; s.c1b = _HairCh1BPrev; s.c1c = _HairCh1CPrev;
    s.c2a = _HairCh2APrev; s.c2b = _HairCh2BPrev; s.c2c = _HairCh2CPrev;
    s.c3a = _HairCh3APrev; s.c3b = _HairCh3BPrev; s.c3c = _HairCh3CPrev;
    s.c4a = _HairCh4APrev; s.c4b = _HairCh4BPrev; s.c4c = _HairCh4CPrev;
    return s;
}

float3 HairSwayFrom(HairSwayState s, float3 positionWS, half g, half strandRnd)
{
    if (s.sway.w < 0.5) return float3(0.0, 0.0, 0.0);

    // Fallback if a manual caller sets only _HairSway + _HairSwayAxis without the multi-chain frame
    if (dot(s.frameX.xyz, s.frameX.xyz) < 0.5)
    {
        float hangLegacy = smoothstep(s.axis.w - 0.10, s.axis.w - 0.30, positionWS.y);
        float3 offLegacy = s.sway.xyz * (hangLegacy * saturate(0.25 + 0.95 * (float)g));
        float2 outXZ = positionWS.xz - s.axis.xz;
        float len = length(outXZ);
        if (len > 1e-4)
        {
            float3 outward = float3(outXZ.x / len, 0.0, outXZ.y / len);
            offLegacy -= outward * min(dot(offLegacy, outward), 0.0);
        }
        return offLegacy;
    }

    // Posed UpperChest coordinates (-left/+right, along-spine up, -back/+front):
    // Spine-local distance below Head (dySpine) stays accurate even during a 30+ deg forward sprint lean.
    float3 rel = positionWS - s.axis.xyz;
    float3 chestU = normalize(cross(s.frameZ.xyz, s.frameX.xyz));
    float lx = dot(rel, s.frameX.xyz);
    float ly = dot(rel, chestU);
    float lz = dot(rel, s.frameZ.xyz);
    float headSpan = max(0.10, s.c0a.w);
    float dySpine = headSpan - ly;

    // Exact C1 partition of unity across the 5 anatomical chains (sums to 1.0 everywhere)
    float wFront = smoothstep(-0.045, 0.045, lz);
    float wBack  = 1.0 - wFront;

    // Scalp/crown stay locked; face-framing front strands stay calmer down past the jaw while back hair moves freely from the nape
    float hangStart = lerp(0.05, 0.12, wFront);
    float hangEnd   = lerp(0.22, 0.30, wFront);
    float hang = smoothstep(hangStart, hangEnd, dySpine);
    float napeClear = s.frameZ.w;
    if (hang <= 1e-5 && napeClear <= 1e-5) return float3(0.0, 0.0, 0.0);

    float tFrontR = smoothstep(-0.045, 0.045, lx);
    float wFL = wFront * (1.0 - tFrontR);
    float wFR = wFront * tFrontR;
    float wBL = wBack * smoothstep(-0.010, -0.115, lx);
    float wBR = wBack * smoothstep( 0.010,  0.115, lx);
    float wBC = max(0.0, wBack - wBL - wBR);

    float4 segA = s.c0a * wFL + s.c1a * wFR + s.c2a * wBL + s.c3a * wBC + s.c4a * wBR;
    float4 segB = s.c0b * wFL + s.c1b * wFR + s.c2b * wBL + s.c3b * wBC + s.c4b * wBR;
    float4 segC = s.c0c * wFL + s.c1c * wFR + s.c2c * wBL + s.c3c * wBC + s.c4c * wBR;

    // Per-strand micro-phase and amplitude dispersion (constant along each braid/card -> zero tearing)
    float rndSigned = ((float)strandRnd - 0.5) * 2.0;
    float spread = s.frameX.w;
    float u = saturate((float)g * (1.0 + rndSigned * 0.14 * spread));

    float3 offset = EvalHairChain(segA.xyz, segB.xyz, segC.xyz, u);
    offset *= hang * (1.0 + rndSigned * 0.55 * spread * u);

    // Outward normal of the posed torso ellipse (wider side-to-side than front-to-back: rx=0.165, rz=0.115)
    float2 nLocal = float2(lx * 36.7, lz * 75.6);
    float nLen = length(nLocal);
    if (nLen > 1e-4)
    {
        nLocal /= nLen;
        float3 outwardWS = nLocal.x * s.frameX.xyz + nLocal.y * s.frameZ.xyz;
        float3 tangentWS = -nLocal.y * s.frameX.xyz + nLocal.x * s.frameZ.xyz;

        // Kinematic C7/T1 nape/collar/fur-ruff arch on forward torso lean + neck extension (zero at rest):
        // compensates linear-blend-skinning chord-shortening across the neck bend so back hair clears collars & fur ruffs cleanly.
        if (napeClear > 1e-5 && wBack > 1e-4)
        {
            float napeEnv = smoothstep(0.008, 0.062, dySpine) * lerp(1.0, 0.35, smoothstep(0.18, 0.38, dySpine));
            float strandEnv = smoothstep(0.04, 0.16, (float)g);
            float centerEnv = 1.0 - 0.30 * smoothstep(0.09, 0.17, abs(lx));
            offset += outwardWS * (napeClear * wBack * napeEnv * strandEnv * centerEnv);
        }

        // Dynamic stride/whip strand flare (zero at rest because segC.w == 0)
        float flare = segC.w * hang * (u * u);
        offset += outwardWS * (flare * (0.55 + 0.45 * (float)strandRnd))
                + tangentWS * (flare * 0.80 * rndSigned);

        // Torso/jacket keep-out: never allow swaying vertices to penetrate inward into the body or outerwear
        offset -= outwardWS * min(dot(offset, outwardWS), 0.0);
    }
    return offset;
}

float3 HairSwayWS(float3 positionWS, half g, half strandRnd)
{
    return HairSwayFrom(HairSwayNow(), positionWS, g, strandRnd);
}

float3 HatHeadPos(float3 bindPos)
{
    return float3(dot(bindPos, _HeadX.xyz) + _HeadX.w, dot(bindPos, _HeadY.xyz) + _HeadY.w, dot(bindPos, _HeadZ.xyz) + _HeadZ.w);
}

// Rim height at a point's direction around the head (sector s covers angles -pi + s * 2pi/16 .. +1, atan2(x, z) from the head's
// vertical axis; linear between sector centres).
float HatRimY(float2 xz)
{
    float r[16] = { _HatRim0.x, _HatRim0.y, _HatRim0.z, _HatRim0.w, _HatRim1.x, _HatRim1.y, _HatRim1.z, _HatRim1.w,
                    _HatRim2.x, _HatRim2.y, _HatRim2.z, _HatRim2.w, _HatRim3.x, _HatRim3.y, _HatRim3.z, _HatRim3.w };
    float f = (atan2(xz.x, xz.y) + 3.14159265) * (16.0 / 6.28318531) - 0.5;
    float i0 = floor(f);
    uint k0 = (uint)((int)i0 + 16) & 15u;   // i0 is -1..15: the sum is never negative (uint mask: no slow signed modulus warning)
    uint k1 = (k0 + 1u) & 15u;
    return lerp(r[k0], r[k1], f - i0);
}

// Long hair under a hat: what lies above the hat's rim (plus the cut lift, inside the opaque hat wall) is not drawn (nor shadowed).
// The rim is followed all the way round, sector by sector: one plane through it could not follow a durag running from the forehead
// (eye+40 mm) down to the nape (eye-43 mm), and braids hung from halfway up the back of the head over the durag. Positions come
// from uv channel 4 (the bind-pose position, written at import: CharacterImportPostprocessor), so the cut rides with the head in
// any pose. > 0 = cut.
float HatSide(float3 bindPos)
{
    if (_HatClipOn < 0.5h) return -1.0;
    float3 pH = HatHeadPos(bindPos);
    return pH.y - HatRimY(pH.xz) - _HatCenter.w;
}

// Smooth vertex-stage fit for hair wearing hats and/or glasses (HatHairClip.cs), returned in WORLD SPACE:
// - Hat tuck: pulls hanging braids/locs radially inside the hat's rim ellipse over a ~9.5 cm band below the rim and cuts inside
//   the hat wall, so strands emerge cleanly from underneath the rim instead of ending in floating stubs.
// - Glasses fit: the temple arms go on under the hair. Strands in the arm's band ride out over it; hair on the scalp under
//   the arm stays there; strands in front of the lenses are kept clear of them.
float3 HairAccessoryOffsetWS(float3 bindPos)
{
    if (_HatTuck.w < 0.5 && _GlassesMode.x < 0.5) return float3(0.0, 0.0, 0.0);
    float3 pH = float3(
        dot(bindPos, _HeadX.xyz) + _HeadX.w,
        dot(bindPos, _HeadY.xyz) + _HeadY.w,
        dot(bindPos, _HeadZ.xyz) + _HeadZ.w
    );
    float3 deltaH = float3(0.0, 0.0, 0.0);

    // 1) Hat rim tuck: smoothly pull hanging braids/locs onto the hat's inner sweatband super-ellipse (clamped outside the skull
    // by HatHairClip.MeasureRim so strands NEVER pierce into the cheeks/temples/neck, and always tuck cleanly underneath the rim!)
    if (_HatTuck.w > 0.5 && _HatClipOn > 0.5h)
    {
        float dRim = HatSide(bindPos) + _HatCenter.w; // 0 = hat rim, >0 = inside hat
        float hatBand = smoothstep(-_HatTuck.z, 0.002, dRim);
        // Only apply a tiny 4% pinch STRICTLY inside the opaque hat wall (dRim > 0.001), never below the rim
        float innerPinch = 1.0 - 0.05 * smoothstep(0.001, max(_HatCenter.w, 0.008), dRim);
        float2 targetR = max(_HatTuck.xy * innerPinch, float2(0.04, 0.05));
        float2 relXZ = pH.xz - _HatCenter.xz;
        // Super-ellipse (p = 2.25) matches the natural forehead/temple contour without cutting diagonally into the temple corners
        float2 an = abs(relXZ) / targetR;
        float ell = pow(pow(an.x, 2.25) + pow(an.y, 2.25) + 1e-6, 1.0 / 2.25);
        if (ell > 1.0 && hatBand > 1e-4)
        {
            float2 targetXZ = _HatCenter.xz + relXZ / ell;
            deltaH.xz += (targetXZ - pH.xz) * hatBand;
        }
    }

    // 1b) Durag sweep: under a durag the side braids are pulled back with the rest and come out at the nape. Right below the rim
    // a strand swings round the head's vertical axis into the back fan (120-180 degrees from the front, order kept, radius kept:
    // inside the durag above the nape rim, so hidden by it), fading out 5-16 cm below the rim so the lower lengths fall back over
    // the shoulders where they hung. Only vertical axis rotation: strand directions stay vertical.
    if (_HatTuck.w > 0.5 && _HatClipOn > 0.5h && _HatSweep > 0.001)
    {
        float3 pS = pH + deltaH;
        float2 rel = pS.xz - _HatCenter.xz;
        float rad = length(rel);
        float th = atan2(rel.x, rel.y);
        float at = abs(th);
        const float thMin = 2.1;
        const float PIv = 3.14159265;
        float fanStart = thMin + 0.6 * (PIv - thMin);
        float th2 = at < thMin ? thMin + (fanStart - thMin) * (at / thMin)
                               : lerp(fanStart, PIv, (at - thMin) / (PIv - thMin));
        float dBelow = HatRimY(pH.xz) - pH.y;
        float w = _HatSweep * (1.0 - smoothstep(0.05, 0.16, dBelow));
        if (w > 1e-4 && rad > 1e-4)
        {
            float thN = (th >= 0.0 ? 1.0 : -1.0) * lerp(at, th2, w);
            deltaH.xz += (_HatCenter.xz + float2(sin(thN), cos(thN)) * rad) - pS.xz;
        }
    }

    // 2) Glasses: hair over the temple arms, clear of the lenses
    if (_GlassesMode.x > 0.5)
    {
        float3 pG = pH + deltaH;
        float ax = abs(pG.x);
        float sx = pG.x >= 0.0 ? 1.0 : -1.0;
        float3 armF = _GlassesArm.xyz;
        float3 armB = _GlassesCrest.xyz;
        float zFront = _GlassesArm.w;
        float frameX = _GlassesCrest.w;
        float lensH = _GlassesMode.z;
        float lensY = _GlassesMode.w;

        // The arm as a line from its front point to where it reaches the ear (it climbs toward the ear root). Anything in its
        // band that is inside its outer face + 2.5 mm rides out over it, as hair does over real glasses (2026-11-27: locs were
        // pulled in behind the arm, so the arm lay on top of them). Hair more than ~5.5 mm in, i.e. between the arm and the
        // skull (cornrow roots, the painted fade's cap), stays under the arm. Behind the top of the ear the arm runs down
        // behind the pinna, where hanging hair already covers it.
        float t = saturate((armF.z - pG.z) / max(armF.z - armB.z, 1e-3));
        float armX = lerp(armF.x, armB.x, t);
        float armY = lerp(armF.y, armB.y, t);
        float span = smoothstep(armB.z - 0.016, armB.z - 0.004, pG.z) * (1.0 - smoothstep(zFront - 0.002, zFront + 0.008, pG.z));
        float band = 1.0 - smoothstep(0.005, 0.017, abs(pG.y - armY));
        float depth = armX + 0.0025 - ax;
        float over = span * band * (1.0 - smoothstep(0.004, 0.0058, depth));
        if (depth > 0.0 && over > 1e-4)
            deltaH.x += sx * depth * over;

        // In front of the lenses: hanging strands step back off them, volume styles (bangs) lift above them.
        float wfZ = smoothstep(zFront - 0.026, zFront - 0.005, pG.z);
        float wfX = 1.0 - smoothstep(frameX - 0.002, frameX + 0.014, ax);
        if (_GlassesMode.y > 0.0)
        {
            float wfY = 1.0 - smoothstep(lensH + 0.002, lensH + 0.024, abs(pG.y - lensY));
            float wFront = wfZ * wfY * wfX;
            if (wFront > 1e-4) deltaH.z -= 0.014 * wFront;
        }
        else if (_GlassesMode.y < 0.0)
        {
            float topY = lensY + lensH + 0.004;
            if (pG.y < topY && pG.y > lensY - lensH - 0.014 && wfZ * wfX > 1e-4)
                deltaH.y += (topY - pG.y) * wfZ * wfX;
        }
    }

    return _HeadCurX.xyz * deltaH.x + _HeadCurY.xyz * deltaH.y + _HeadCurZ.xyz * deltaH.z;
}

// Blended shells (beards) sit about 1 mm apart. Once that is under a pixel, every other shell adds cost but nothing to see: those are
// left out in the vertex stage (a NaN position throws the triangle away). Shell 0 (the skin side) always stays.
float4 DropFarShells(float4 positionCS, float3 positionWS, half shellG)
{
#if defined(_SHELL_BLEND)
    float pixelsPerMetre = abs(UNITY_MATRIX_P._m11) * 0.5 * _ScreenParams.y / max(distance(positionWS, _WorldSpaceCameraPos), 0.01);
    uint shell = (uint)(shellG * (_ShellCount - 1.0h) + 0.5h);
    uint keep = pixelsPerMetre > 1000.0 ? 1u : pixelsPerMetre > 420.0 ? 2u : 3u; // face shots keep all, upper body half, full body a third
    if (shell % keep != 0u) positionCS = asfloat(0x7fc00000u);
#endif
    return positionCS;
}

#endif
