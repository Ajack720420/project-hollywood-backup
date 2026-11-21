# Existing asset refinement — 9 November 2026

This pass improves saved content in AfterParty, CristalLake and WhiteParty. It adds no scene objects, signs, props, components or lights.

- AfterParty: the original DJ booth has 35 mm rounded edges with its exact outer dimensions and original collider preserved. Its finish is charcoal paint, with less glossy aluminium on the existing console. Existing stage wash and fill lights are balanced down.
- CristalLake: the boathouse oil pickup keeps its colored cue and emissive model, with a smaller, weaker spill light. The existing overhead practical supplies more of the room lighting.
- WhiteParty: the active kitchen steel and chrome, laundry enamel, stainless rims and drum materials have more restrained finishes. Existing pickup and heat-lamp spill is tightened; existing room lights are balanced. The older disabled fixture stand-ins are unchanged.

The repeatable editor tool is `Assets/_Project/Scripts/Editor/ExistingArtRefinement.cs`. `Apply` refines existing assets; `VerifySaved` and `ReviewOverFrames` capture the saved scenes without editing them. Temporary review cameras are destroyed and never saved.

WhiteParty's active solid surfaces use the existing `PhonePass/Cells15/Palette_0` textures. The five kitchen/laundry finishes are matched by their complete original albedo, metallic and smoothness values, then updated in those textures. Exactly five existing texels change in each of the albedo and gloss textures; dimensions and every other texel remain unchanged. The source materials are kept in sync. Editing source materials alone would not affect the combined scene meshes.

Validation and matched engine captures are in `Recordings/ExistingArt_2026-11-09/`. Original scene/material backups are retained there. `saved-validation.json` compares the serialized scenes with these backups. Every object/component ID, transform, collider and network component is identical; only one existing mesh reference and fourteen existing lights differ. Seven existing material assets are refined. Unity compiles the editor tool and reloads each saved scene for verification.

No runtime or multiplayer behavior is changed by this pass.

## Continuation: stage models

The existing DJ cabinet mesh now has a formed worktop, recessed front panels, side cheeks and an inset plinth. It keeps the same mesh asset identity, single renderer/material, 2.6 x 1 x 0.9 m bounds and original box collider.

The existing stage backdrop now has thirty soft vertical fabric folds and a matte plum finish. Every fold stays inside the original 9.6 x 5 x 0.1 m bounds. The original object, renderer, material and collider are retained. Its mesh reference points to a dedicated refined asset, preserving other users of the original shared block mesh. The existing purple fill light is set to 1.8 intensity.

Review captures now use the URP standard render request with the scene's existing post-processing enabled. No global pipeline or grade asset changes are made. Fresh-process saved-asset views are `DJ_cabinet_saved.png` and `Stage_surface_saved.png` in the same recordings folder. `stage-continuation-validation.json` confirms zero added/removed scene objects or components; the saved scene differs from the continuation backup only in one mesh reference and one existing light. Collider, transform, renderer and network component data are identical.
