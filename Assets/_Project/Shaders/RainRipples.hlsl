#ifndef PROJECT_HOLLYWOOD_RAIN_RIPPLES
#define PROJECT_HOLLYWOOD_RAIN_RIPPLES

// Rings spreading where rain lands on still water: one ring per grid cell, each on its own beat, in two overlapping grids.
// Returns a slope in the plane (add it to a water surface's normal). About two dozen instructions, no textures.
float2 RainHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(float2(p.x * p.y, p.x + p.y));
}

float2 RainRing(float2 p, float time)
{
    float2 cell = floor(p), inside = frac(p) - .5, h = RainHash(cell);
    float beat = frac(time * (.85 + h.x * .5) + h.y);
    float2 away = inside - (h - .5) * .5;
    float distance = length(away) + .0001;
    float ring = saturate(1 - abs(distance - beat * .42) * 20) * (1 - beat);
    return away / distance * ring;
}

float2 RainRipples(float2 world, float time)
{
    return RainRing(world * 2.1, time) + RainRing(world * 3.6 + 7.3, time * 1.13);
}

#endif
