# Yacht PBR materials

The teak base colour was generated with the built-in image_gen tool. The normal, roughness, occlusion, and packed metallic/smoothness maps are conservative estimates derived by the Unity editor builder, not measured surface scans. Coating and stainless masks use subtle procedural microvariation. Existing Flint leather and wood maps supply the cabin finishes.

The texture folder is self-contained. URP Lit materials use linear data maps, imported tangent-space normals, and metallic in RGB / smoothness in alpha. Teak is nonmetallic; painted gelcoat is nonmetallic; exposed stainless is metallic. The saved local cubemap supplies reflections without a recurring realtime probe cost. Android textures are capped at 1024 pixels.

Reapply with **ProjectHollywood > Cristal Lake > Improve Yacht Materials and Details**. This replaces only the yacht scene group and keeps the rest of Cristal Lake. The regular full-level builder also includes these changes.

Generation prompt:

```text
Use case: photorealistic-natural
Asset type: seamless PBR base-color texture for a realistic 3D motor yacht's teak deck, square image.
Primary request: Produce a flat orthographic full-frame scanned material texture of premium natural honey-brown marine teak decking. Eight narrow parallel straight planks running LEFT TO RIGHT across the image, each separated by a thin dark charcoal caulking seam. Subtle longitudinal fine wood fibers, restrained authentic plank-to-plank color variation, occasional inconspicuous staggered butt joins. Real teak, elegantly maintained, no peeling or heavy dirt. Natural midtone tan, not orange. Fine pores and grain visible at close range.
Lighting: perfectly diffuse flat albedo, no directional lighting, no highlights, no cast shadows, no ambient shading, no perspective.
Constraints: edge-to-edge tileable texture; seamless opposite edges; exactly parallel straight planks; no border, labels, text, logos, objects, screws, bevel-shadows, or rendered scene. This is a usable game material base-color map, not a photo of a yacht.
```
