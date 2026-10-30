# White Party object visuals

The 28 October whole-level extension is documented in [WholeLevelPolish.README.md](WholeLevelPolish.README.md). Use **Improve whole level and verify** for its expanded cameras, snow-cap refresh and validation. The historical counts below describe the earlier 27 October pass.

`WhitePartyVisualPolish` upgrades the coarse props in the saved NYC level. `WhitePartyBuilder.Build()` calls it automatically before saving, so rebuilding the level retains the improvements.

Run **ProjectHollywood / White Party / Improve object visuals and verify** to apply the pass to the existing saved scene. This regenerates the prop meshes, validates traversal and assets, bakes occlusion, and captures review images. The batch entry point is `ProjectHollywood.Editor.WhiteParty.WhitePartyVisualPolish.ApplyAndVerify`.

## Files

- `PropMesh.cs`: smooth swept tubes, turned profiles, rings, ellipsoids, softened boxes and stars.
- `WhitePartyVisualPolish.cs`: orchestration, material and mesh persistence, evergreen and winter trees, collision/network signature checks.
- `.Street.cs`: water tanks, street lights, traffic signals, park lanterns and snowmen.
- `.Interiors.cs`: ice swans, DJ equipment, laundry appliances and champagne coupes.
- `.ShopsAndSubway.cs`: pizza ovens and pies, sleeping cat, benches, turnstiles, entrance globes and signage.
- `.Groceries.cs`: packaged groceries fitted to the measured shelf geometry, and snowy hedges. `SurveyGondolas` records upward-facing surfaces from the imported LOD0 for placement checks.
- `.Terraces.cs`: a hollow rooftop spa, framed loungers, patio heaters, garden fire bowls, marquee and covered cocktail tables.
- `.Pavilions.cs`: detailed park pavilion, basketball hoops and nets, court markings and aluminium bleachers.
- `.Site.cs`: corrugated containers and door hardware, moulded portable toilets, hollow masonry, pallets and work-light fixtures.
- `.StreetObjects.cs`: recessed newsstand and printed magazines, collection mailbox, open steam pipes, warning beacons and manhole grids.
- `.Mews.cs`: rolled shutters, tracks and locks, numbered surrounds, carriage lanterns, workshop cabinet, tools and task light.
- `.Scaffolding.cs`: ledgers, flanges, baseplates, clamps, high braces, planked soffit, caged fixtures and festoon cables.
- `.Review.cs`: matched review cameras and screenshot capture.

Generated assets live in `Assets/_Project/WhiteParty/VisualPolish/`. The scene's replacement renderers are under **15 Object visual polish**. Coarse source renderers are disabled; their colliders and interaction roots are retained. Reapplying replaces that generated root and updates existing mesh assets through the Mesh API, including their GPU buffers when topology changes.

`OcclusionCullingBake` treats this root like other disconnected draw batches: walls may hide the props, while the combined bounds of separate pieces cannot hide a whole room.

## Verified 2026-10-27

- Unity compilation and saved-level validation: 0 failures.
- Collision, checkpoint transforms and network identity unchanged.
- 200 generated mesh index buffers and float32 vertex streams checked; none invalid.
- Occlusion rebaked for the final scene.
- `ControllerMenuPlayTests.TheWhitePartyPlaysAReceiptsMatch`: latest pass 1 passed, 0 failed, 142.36 seconds. This is an **EditMode** test that enters Play mode in its setup; selecting the PlayMode suite finds no matching tests.
- The match exercised train doors, a train collision, boarding and riding, receipt interactions, back windows, bot movement and snow footprints.

Review images, validation, logs and scene backups are in `Recordings/WhiteParty_VisualPolish_2026-10-27/`. `VISUAL_REVIEW.md` records the first pass; `ROUND2_REVIEW.md` has the terrace, park and construction comparisons; `ROUND3_REVIEW.md` covers streets, the mews and workshop. `solo-match-round3-results.xml` is the latest match test result. `verify_generated_meshes.py` reruns the saved-mesh audit and writes `mesh-audit-round3.json`.

Whole-scene visible mesh triangles changed from 3,165,123 to 3,782,053 (+19.5% overall; +2.7% for the third pass). Generated mesh/material assets occupy 74.12 MiB in source form. No textures, runtime scripts, colliders or additional lights were added. Selected existing practical lights were adjusted for prop visibility; the scene still has 235 lights. Reapplying the final pass produces the same triangle count and preserves gameplay identity. Device frame rate has not been benchmarked. The saved Unity scene is updated; an executable build was not produced by this pass.

On this machine, use `-force-d3d11 --burst-disable-compilation` for batch review captures if the editor stalls on its first render. These are process arguments; they do not change the project's player graphics settings.
