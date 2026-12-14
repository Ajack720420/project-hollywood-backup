#ifndef SLOP_HAIR_COLOR_MODEL_INCLUDED
#define SLOP_HAIR_COLOR_MODEL_INCLUDED

// How hair color changes the way hair takes light. Shared by SlopCreator/Hair (meshes) and SlopCreator/Skin (hair painted on the scalp
// and face), so a painted fade, a cap, a fur shell and a ponytail in the same color really look the same color.
// Black fibers absorb what hits them: gaps, roots and inner layers stay dark, and everything tuned on black hair keeps that contrast.
// Light fibers (blonde, gray, white) pass light on to their neighbours: gaps fill up, shading gets soft, shadows keep their color. Without
// this the contrast of black hair turns into noise on gray hair (a "static" buzz cut) and the parts drift apart in brightness.

// Per channel: 0 = the fibers absorb this color, 1 = they pass it on (so shadows in red hair stay red instead of going gray).
half3 HairScatter(half3 hairColor)
{
    return smoothstep(0.03h, 0.30h, hairColor);
}

// One number for the whole color: 0 = black and dark brown (the tuned look, unchanged) .. 1 = red, blonde, gray, white.
half HairLightness(half3 hairColor)
{
    return smoothstep(0.02h, 0.12h, max(hairColor.r, max(hairColor.g, hairColor.b)));
}

#endif
