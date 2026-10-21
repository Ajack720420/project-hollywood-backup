# Mansion interior renovation — 19 October 2026

The combined master level is **Assets/_Project/Scenes/DetroitNeighborhood.unity**. The renovation is saved in that scene. The standalone Mansion scene is a recovered source and is not the edited level.

## Authored result

- Replace the mansion's stone floor and stair finishes with smoked oak: 144 existing material slots.
- Replace 125 wall/ceiling finish slots with warm plaster, plus olive library walls and walnut paneling in the new upstairs architecture.
- Split the former large bedroom into a master suite, dressing/reading nook, central gallery, guest bedroom and library.
- Turn the former cabinet room into a landing study and enclose the reading balcony with glazing.
- Add a 7.96 × 7.72 m gallery lounge (61.45 m²), ending before the original stair flights. Its balustrade guards the stair overlook.
- Create a continuous route: central gallery → library → gallery lounge → conservatory → guest room → central gallery.
- Retain the original working doors and stairs. Replace the wall-backed decorative glass doorway with a 2.4 m open passage.
- Move the existing upstairs hiding armoire into the gallery lounge. Preserve its network identity.
- Add stocked fitted bookcases, desk details, linen upholstery, muted burgundy rugs, walnut joinery, brass/opal pendants and local lamp lighting.

## Material provenance

SmokedOak_BaseColor.png is a new imagegen texture. Exact prompt and source file provenance are recorded in Porting/MansionRenovation20261019. It is imported as sRGB, repeat-wrapped, mipmapped, anisotropic 8, maximum 1024 pixels.

The oak combines that generated base color with **Flint Wood095** normal and roughness-derived metallic/smoothness maps at subtle normal strength. It is an authored hybrid material, rather than an exact scanned map set. Plaster and ceiling paint use a constant warm/olive/chalk base color with **Flint Plaster001** micro normals and roughness. Walnut uses Flint Wood095; upholstery and rugs use Flint Fabric076 and Carpet001. Existing assets and their notices are in Assets/_Project/DetroitInteriorPolish. Roughness follows the Flint channel convention: RGB metallic 0, alpha 1 − roughness, imported linear. NormalGL maps use Unity normal-map import.

Recovered render meshes have separate metric-UV, tangent-complete visual copies. Their original collider meshes are retained. New joinery and architecture use tangent-complete meshes and explicit collision shapes.

## Verification and review

Evidence is in Porting/MansionRenovation20261019:

- review_validation.json: 15 complete navigable/standable destinations, including four hiding exits; the 1.8 m tall, 0.38 m radius controller completes all 10 segments of the upstairs loop.
- master_collision_validation.json: 11 great-hall/upstairs destinations and the same physical loop pass against the combined level's collision copy.
- merge_verification.json: 33,992 unrelated scene objects unchanged; no new dangling references.
- final_asset_audit.json: all 108 existing network identities preserved and unique; Flint import flags checked; generated texture hash recorded.
- before_*.png and after_*.png: actual night-lighting screenshots and a neutral overhead inspection view.

The saved DetroitNeighborhood navigation asset has been rebaked. The collision review retains all 911 original prefab instances and their overrides and all 2,549 direct collider components; ordinary renderers and unrelated runtime behaviours are omitted to keep editor memory bounded. Editor compilation, collision traversal and image review passed. A Windows player build and multiplayer play session were not run for this art/layout change.

Review/MansionReview.unity is an isolated authoring/review copy with the same mansion geometry, materials and lighting. Review/CollisionBake.unity is a generated navigation-only copy of the combined map. Neither is added to build settings. The saved master scene is the delivered level.
