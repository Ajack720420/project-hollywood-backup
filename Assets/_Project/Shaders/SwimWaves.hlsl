#ifndef PROJECT_HOLLYWOOD_SWIM_WAVES
#define PROJECT_HOLLYWOOD_SWIM_WAVES

// The water surface answering swimmers (2026-11-09): a slope in the plane to add to a water shader's normal, so the sky, the
// moon and the treeline reflected in the water bend round the people in it. Fed per frame by Gameplay/SwimWaves.cs with the
// nearest swimmers (at most 8, 4 on a phone); with nobody in the water the loop never runs.
// Per swimmer, all analytic (no textures):
//  - body rings: a steady train of small waves running outward from the body, fading within a few metres;
//  - the wake: a moving body's V (the Kelvin arms at ~19.5 degrees either side of the path) with short crests feathered along
//    each arm. It is stationary in the swimmer's frame, as a real wake is, so it needs no time term;
//  - two splash pulses: the latest hand entries, a dive in or a climb out, each one ring running out and dying away.
// Waves shorter than about three pixels fade out with distance, so far swimmers don't shimmer.

#define SWIM_WAVES_MAX 8
float4 _SwimWaveA[SWIM_WAVES_MAX];   // xz: body position, zw: velocity (m/s, smoothed)
float4 _SwimWaveB[SWIM_WAVES_MAX];   // xy: a splash's position, z: when (_Time.y), w: strength (a stroke ~.6, a dive in 1.5)
float4 _SwimWaveC[SWIM_WAVES_MAX];   // the splash before it
float _SwimWaveCount;

float2 SwimSplash(float2 p, float4 s, float t)
{
    float age = t - s.z;
    if (age < 0 || age > 2.5 || s.w <= 0) return 0;
    float2 rel = p - s.xy;
    float r = length(rel) + 1e-4;
    float front = age * (.75 + .25 * s.w);                    // a bigger splash throws a faster, longer ring
    float d = r - front;
    float env = exp(-d * d * 18) * exp(-age * 2.2 / max(s.w, .6)) * s.w * saturate(r * 3);
    return rel / r * cos(d * 21) * env * .55;
}

float2 SwimWaves(float2 p, float t)
{
    float2 slope = 0;
    int n = (int)_SwimWaveCount;
    if (n <= 0) return slope;
    // How many metres one pixel covers here: the rings (k ~18/m) fade out before they alias.
    float pixel = length(fwidth(p));
    float detail = saturate(2 - pixel * 18 * .6);
    if (detail <= 0) return slope;
    [loop] for (int i = 0; i < n; i++)
    {
        // The splashes first: they outlive the swimmer being in the water (a climb out, a dive's last ring).
        slope += SwimSplash(p, _SwimWaveB[i], t) + SwimSplash(p, _SwimWaveC[i], t);
        float4 a = _SwimWaveA[i];
        float2 rel = p - a.xy;
        float r2 = dot(rel, rel);
        if (r2 > 64) continue;                                 // further than 8 m: nothing reaches
        float r = sqrt(r2) + 1e-4;
        float2 away = rel / r;
        float speed = length(a.zw);
        float moving = saturate(speed * .8);

        // Body rings: wavelength ~35 cm, running outward at ~.5 m/s; hidden under the body itself.
        float env = exp(-r * (1.1 - .35 * moving)) * saturate((r - .22) * 5);
        slope += away * cos((r - t * .5) * 18) * env * (.22 + .14 * moving);

        // The wake behind a moving swimmer.
        if (speed > .25)
        {
            float2 f = a.zw / speed, side = float2(f.y, -f.x);
            float behind = -dot(rel, f), across = dot(rel, side), off = abs(across);
            if (behind > 0)
            {
                float arm = off - behind * .36;                // 0 on the Kelvin arm
                float band = exp(-arm * arm * (5 / (1 + behind * .6))) * saturate(behind * 3) * exp(-behind * .32);
                float2 k = .82 * -f + .57 * sign(across) * side;   // crests at ~55 degrees to the path
                slope += k * cos((behind * .82 + off * .57) * 15) * band * .45 * moving;
                // The trough the body drags along behind it: a soft dip that pulls the reflections in.
                float trough = exp(-off * off * 14) * exp(-behind * 1.2) * saturate(behind * 4);
                slope += side * sign(across) * trough * .12 * moving;
            }
            // A bow swell pushed up in front of the head.
            float ahead = dot(rel, f) - .45;
            slope += f * -ahead * exp(-ahead * ahead * 30 - across * across * 10) * .5 * moving;
        }

    }
    return slope * detail;
}

#endif
