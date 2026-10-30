# White Party building architecture

The saved winter NYC scene includes the building pass under **16 Building architecture polish**. It dresses six brownstones, the party townhouse, three shop buildings and 29 surrounding apartment roofs.

- Brownstones have individual stone/brick finishes, differentiated sash colours, fluted entrance pilasters, fanlight surrounds, address plaques, relief panels, newel finials and chimney pots. Seventy-two upper windows have recessed room cards with curtains, blinds and sill silhouettes. These sit behind the original glass and in front of the closed upper-floor fill; the old room cards were hidden behind that fill.
- The townhouse has dressed ashlar, fluted pilasters, volute capitals, a laurel crest, turned balcony balusters, console brackets, bronze trim and snowy roof urns.
- The shops have cast-iron piers, terracotta capitals, moulded sign bands and supported canvas canopies with scalloped hems and snow. Original doors, signs and shop interiors remain usable.
- Apartment roofs have jointed coping, selective snow, chimney crowns, open flues, sheet-metal ventilators, aerials and framed ridge skylights.

## Apply and review

Run **ProjectHollywood / White Party / Improve buildings and verify**. The batch entry point is `ProjectHollywood.Editor.WhiteParty.WhitePartyBuildingPolish.ApplyAndVerify`. It captures matching views, applies twice to check repeatability, saves, validates the level, bakes occlusion and captures the result. `WhitePartyBuilder.Build()` also applies the building pass after its snow-cap generation.

`WhitePartyBuildingPolish.cs` owns asset persistence, batched geometry, materials and the gameplay signature. `.Brownstones.cs` builds the brownstone details and skylights; `.City.cs` builds the townhouse, shops and apartment rooflines; `.Review.cs` defines twelve matched cameras. Roof positions come directly from the existing city footprint array.

Generated meshes/materials are in `Assets/_Project/WhiteParty/BuildingPolish/`. Existing shell and sash renderers receive dedicated material variants. Superseded room cards and coarse shop-awning renderers are disabled. Colliders and gameplay objects are retained. Generated meshes update existing asset GUIDs through the Mesh API, including uploaded GPU buffers when topology changes. Emissive materials set their GI flags as well as their shader keyword so the glow survives asset import and reopening.

Occlusion treats the new root as disconnected detail: existing walls can hide it, while its combined bounds cannot hide other buildings or streets. There are no new runtime scripts, textures, colliders or lights.

## Verification, 28 October 2026

- Unity compilation and saved-scene traversal/asset validation: zero failures.
- Collision, serialized gameplay components, checkpoints and network identity match before/after, including after saving, reopening and baking occlusion.
- Two successive applications produce the same 307 mesh batches and 162,296 triangles.
- Saved mesh audit: 307 meshes, 270,461 vertices, valid indices and finite float32 vertex attributes throughout.
- Mesh/material source assets: 27.81 MiB. Whole saved scene: 5,044,958 mesh triangles and 250 lights.
- Twelve before/after views were rendered with identical cameras, ambience and post processing, then visually reviewed. Refinements corrected emission persistence, completed canopy geometry and skylight ridge orientation.
- `ControllerMenuPlayTests.TheWhitePartyPlaysAReceiptsMatch`: 1 passed, 0 failed (139.41 seconds). This EditMode test enters Play mode and exercised train impact, boarding and riding between stations, receipts, escape windows, AI navigation and 237 snow footprints. The AI hunter travelled 126 m; three bot survivors travelled 156–225 m.

Reports, screenshots, the scene backup and the bounded review runner are in `Recordings/WhiteParty_Buildings_2026-10-28/`. The runner supports `--capture-only` and `--match-test`; match results are saved separately from scene validation. Source changes update the Unity scene; an executable player build and device frame-rate benchmark are outside this pass.
