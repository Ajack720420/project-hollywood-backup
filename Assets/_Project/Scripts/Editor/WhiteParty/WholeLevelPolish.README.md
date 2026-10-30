# White Party whole-level prop pass

The subsequent interior/transit pass is documented in `FinishPass.README.md`, including its studio-sofa layout correction and updated verification. Counts below describe the 28 October pass.

This extends the existing object pass across the winter NYC level. Run **ProjectHollywood / White Party / Improve whole level and verify** (`WhitePartyVisualPolish.ApplyWholeLevelAndVerify`). The saved scene retains the building improvements under root 16; replacement props remain under **15 Object visual polish**.

## Changes

- Streets: 83 smooth wind-shaped snowbanks replace faceted mounds. Thirty-nine refuse bags have gathered necks, creases and fitted snow patches. Sleds have separate timber slats, bent runners and pull ropes.
- Park: panelled rink boards have joints, blue coping, kickplates, bolts and fitted snow. Ice has fine skating arcs. Existing floodlights have cases, cooling fins and lenses. The skate hut has clapboard, standing-seam pitched roofing, trim, open shelving, thirty individual skates, runner blades, laces, vented lockers and a pendant fixture.
- Playground: tubular A-frames, anchored footplates, individual chain links, rounded swing seats, an open slide ladder, formed curved slide, rolled edges and a triangulated climbing dome replace the box-built equipment.
- Monuments: the bronze figure has modelled anatomy, a coat, lapels, facial relief, bent arms, hat and raised bottle on a chamfered granite base. The garden ice bust has shaped shoulders, neck and facial features.
- Construction: true I-section columns and girders, bolted connection plates, anchored feet, tubular scaffold bracing, and seventy-three separate plywood hoarding panels with grain and nail heads.
- Subway: sixty-five I-section columns with rivets and baseplates, bridge girders, tactile warning domes, enclosed fluorescent fixtures, individually glazed token booths, coin trays and intercoms. Sixteen framed posters use three local print designs instead of the repeated billboard texture.
- Gardens: six corrugated sheds with fitted double doors, hinges, pulls and roof snow; cast-iron bistro tables; dressed pool-pavilion trim and timber soffit; a pleated striped changing curtain; dense boxwood; and a panelled bar with stone top, brass footrail, open shelves and labelled bottles.
- Interiors: two authored chandelier models from the supplied mansion assets replace floating cube clusters. Pearl and gold balloons have smooth surfaces, tied necks and curved ribbons.

Selected existing rental, monument and bar lights were positioned or adjusted to show the replacements. No lights, colliders, gameplay components or textures were added.

## Persistence and snow

`WhitePartyVisualPolish.ApplyToOpenScene()` includes the new features, so normal level regeneration retains them. Files ending in `.LevelPark.cs`, `.LevelEnvironment.cs`, `.LevelMonument.cs` and `.LevelStructures.cs` hold the new models; `.Level.cs` owns the matched review workflow. `PropMesh.Drift` produces smooth snow/refuse surfaces; `PropMesh.Append` batches authored model submeshes.

Original renderer components are disabled where they have replacements; their collision, network roots and interaction transforms remain in place. Replacement meshes update existing asset GUIDs through Mesh APIs. Generated meshes/materials are in `Assets/_Project/WhiteParty/VisualPolish/`, with `LP_` mesh prefixes for this pass.

Automatic snow caps are rebuilt after an in-place prop pass. Roots 15 and 16 carry authored snow and are excluded from automatic capping. This removes floating remnants of replaced props and avoids double snow. Snow-cap meshes also update their uploaded buffers through Mesh APIs.

## Review and verification

`Recordings/WhiteParty_LevelPolish_2026-10-28/` contains the original scene backup, eighteen matched before/after views, two additional garden detail views, validation, mesh audit, reports and the bounded runner. The runner accepts `--capture-only` or `--match-test`.

The workflow checks repeat application, refreshes snow twice to verify stable counts, compares collision/serialized gameplay/checkpoint/network signatures, saves, validates navigation and doors, bakes occlusion, reopens and compares the signature again. Existing match coverage is `ControllerMenuPlayTests.TheWhitePartyPlaysAReceiptsMatch`, an EditMode test that enters Play mode.

Verified on 28 October 2026:

- Unity compilation, saved-level navigation/door/landmark/asset validation: zero failures.
- Gameplay/collision/checkpoint/network SHA256 remains `e6Q4dPrOoNgHDZ+DsGN0FsLeUez1xWQsQNpuz0vjUhs=` after repeated application, saving, reopening and occlusion baking.
- 85 new prop mesh assets; all 285 saved prop mesh assets pass the index-buffer and finite vertex-attribute audit. The saved scene has 5,435,833 mesh triangles, versus 5,044,958 before this pass (+7.75%), with the same 250 lights.
- Solo-match test: 1 passed, 0 failed, 140.48 seconds. Train impact, boarding, travel, receipts, escape windows and bot movement passed; the AI hunter travelled 148 m, three survivor bots 167–253 m, with 601 snow footprints recorded.

The saved Unity scene is the deliverable. This pass does not build an executable or establish device frame-rate performance. Simple geometry remains where it is appropriate for a real surface or fixture; this is a broad replacement pass, not a claim that every simple shape has been removed.
