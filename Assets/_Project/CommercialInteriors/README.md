# Combover Burger and Wal-Debt interior items

This pass updates the saved main level, `Assets/_Project/Scenes/DetroitNeighborhood.unity`, through the separate root **15 Commercial interior items — Combover and Wal-Debt**. The editor command is **ProjectHollywood > Detroit expansion > Polish restaurant and superstore items**. It opens the latest saved scene, preserves preceding work, checks collision/network object counts, saves, reloads and captures the result. It refuses to overwrite a scene changed on disk during the pass.

Combover has modelled meal trays with layered sesame burgers, fries, tapered printed cups and greaseproof liners; napkin dispensers; a three-flavour post-mix fountain with paddles, nozzles and drip grate; pump condiments and nested cups; a POS, card reader and receipt printer; takeout bags and a pickup stand; and a prep board/ticket rail. Local lighting reveals the surfaces while retaining the level's night atmosphere.

Wal-Debt has handled printed shopping bags, checkout groceries and belt dividers, aisle markers, shelf-edge price holders, detailed cereal cartons, apparel price flags, and shipping labels/barcodes on existing backstock cartons. The cereal display stays within its existing fixture and uses the measured shelf surfaces. Small geometry is combined by material; all labels are baked into two text meshes with a persistent glyph atlas and depth-tested shader. They use no dynamic text components or per-frame presentation script.

## Artwork

- [Textures/GrateValue_CerealAtlas.png](Textures/GrateValue_CerealAtlas.png): four cereal package panels generated with the **built-in image_gen** tool and consumed by the actual 3D cartons. Exact prompt: [generation-prompts.json](generation-prompts.json).
- [Textures/RestaurantFood_Source.png](Textures/RestaurantFood_Source.png): byte-for-byte copy of the supplied restaurant pack's food atlas, isolated here to avoid its original source-texture import loop. Bun and patty materials select regions through UV scale/offset. No source image was altered.
- Cups, liners and bags reuse the existing Combover/Wal-Debt branding from `Assets/_Project/StorefrontBranding/Textures/`.
- Meshes/materials live here and in `Assets/_Project/Art/PropModels/` with `CI_` mesh names. Geometry, printing and fixtures are native Unity assets, rather than flat images standing in for props.

## Verification

Review images and evidence: `Recordings/CommercialInteriors_2026-10-20/`. `verification.txt` records the before/after collision signature and network count check. `saved_scene_verification.txt` records checks after reloading the saved scene: persistent meshes, valid materials, no added colliders/network objects, baked labels, and cereal stock within its fixture. The review images use actual level lighting and matched before/after cameras.

Run `python Recordings/CommercialInteriors_2026-10-20/run_review.py ProjectHollywood.Editor.Expansion.CommercialInteriorPass.ApplyAndCapture` from the Unity project to reapply. The runner waits for the shared editor to be free. `CommercialInteriorPass.VerifySavedAndCapture` performs the read-only saved-scene audit and refreshes the review images.

The Windows executable was not rebuilt by this pass.
