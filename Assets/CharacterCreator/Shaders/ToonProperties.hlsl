#ifndef SLOP_TOON_PROPERTIES_INCLUDED
#define SLOP_TOON_PROPERTIES_INCLUDED

// Art style switch shared by the character shaders (skin, hair, cloth, eyes). Put SLOP_TOON_PROPERTIES inside the shader's
// UnityPerMaterial CBUFFER so every pass keeps one layout. All values are set per renderer by CharacterStyle (MaterialPropertyBlock);
// with _Toon = 0 (the material default) every shader renders exactly as before.
//   _Toon          0 = realistic, 1 = anime (cel shading + outlines)
//   _OutlineWidth  outline in pixels at 1080p (0 = none)
//   _OutlineColor  rgb = linear line color, a = widest line in millimetres (lines thin out with distance)
//   _ToonShade     rgb = shade tint (multiplies the albedo in shadow), a = how soft the light / shade edge is
//   _ToonHead      xyz = skull centre in world space, w = radius (m): normals near the head bend toward that sphere
#define SLOP_TOON_PROPERTIES \
    half _Toon; \
    half _OutlineWidth; \
    half4 _OutlineColor; \
    half4 _ToonShade; \
    float4 _ToonHead;

#endif
