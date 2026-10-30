# White Party interior and transit finish pass

The subsequent civic/arrival pass is documented in `CivicPass.README.md`, including the stair railing correction, trackwork, signal room and entrance/arrival details. Counts below describe the interior/transit pass.

This continues the building and whole-level prop passes in the winter NYC scene. Run **ProjectHollywood / White Party / Improve interiors and trains and verify** (`WhitePartyVisualPolish.ApplyFinishAndVerify`). Normal level regeneration and the other object-polish commands include these models too.

## Authored replacements

- VIP pool table: turned timber supports, apron, segmented rails, felt with six open pockets, leather pocket linings, inlays, balls and a cue. Three suspended bronze/opal billiard lamps dress the existing light.
- Studio: sloping 18-channel console with rotary controls, faders, meter segments and screens; framed glass booth with acoustic tiles, microphone and pop filter; four mounted platinum records with grooves, labels and title plaques.
- Dining/service: supported trestle table, linen runner and folded ends, twelve place settings, cutlery, stemware, candlesticks and a piped three-tier cake; paneled salon bar with stone top, open shelves, shaped labelled bottles and brass footrail; fitted catering cabinets, hollow sink and curved faucet; arrival console with individual printed paper sheets; slatted service crates and shaped bottles.
- Study/suites: recessed dial safe with hinges and handle, a properly framed printed contract, framed skyline art using the existing mansion art texture, fitted wardrobe/coat-check joinery, hanging garments, hangers, lapels and hardware. Individual velvet banquette cushions and turned stanchions have sagging ropes. The disco ball has individual mirrored tiles.
- Architecture: 208 raised wainscot panels fitted to both perimeter linings and interior partitions. Existing doorways and windows remain open. Fine trim uses flat geometry where the bevel would be below pixel size.
- Site office: corrugated panel shell cut around glazed bays and the original entrance, window/door frames, sills, folded trim, gutter/downpipe, levelling feet, fitted snow and a supported drafting table with blueprint, rolled plan, clipboard and pencil.
- Six D-train cars: curved roofs with closed end caps and interior ceilings, roof vents, correct horizontal wheel axes, axles/bogies, fluted steel, window gaskets, smooth poles and 96 individual molded seats. All 48 existing sliding door leaves carry framed glass, gaskets, lower panels, vents and handles. Cab fronts have glazing, wipers, destination text, smooth circular lamps and route bullets.

Fifteen existing room/office lights are balanced and positioned to make the furniture legible. The scene retains 250 lights; no additional lights, colliders, gameplay components or texture files are introduced.

## Layout and persistence

One original sofa overlapped the studio desk. Its complete furniture root, including its existing collision, moves from `(44, 5.3, 14.6)` to `(43, 5.3, 18.9)` and faces the console. The source builder uses this corrected placement, and in-place application makes the same correction once. Saved navigation is rebuilt for this intentional layout change. The remaining collision/gameplay/checkpoint/network identity is checked after the move.

Static replacements live under **15 Object visual polish**. Original renderers are disabled while their objects and interactions survive. Train meshes and labels instead live under their original car/door transforms and have zero static flags. `OcclusionCullingBake.Moves` now recognizes `SubwayTrainPresenter`, so baking cannot mark these moving details static.

Files ending in `.FinishEntertainment.cs`, `.FinishDining.cs`, `.FinishRooms.cs`, `.FinishSite.cs`, `.FinishTrains.cs` and `.FinishLighting.cs` contain the models. `.FinishReview.cs` owns verification and matched captures. `PropMesh.Quad` supplies normalized UVs for the reused gallery artwork. `Emit` supports a moving local owner and shares pending/saved meshes across identical train cars and leaves, retaining asset GUIDs on regeneration. Meshes/materials are saved in `Assets/_Project/WhiteParty/VisualPolish/`; this pass uses `FP_` mesh prefixes.

## Review

`Recordings/WhiteParty_FinishPass_2026-10-29/` contains the original scene backup, sixteen matched before/after views, six extra detail views, reports, mesh audit, scene audit, test evidence and bounded Unity runner. Shot 22 is an undercarriage inspection with a temporary worklight; that light is destroyed immediately and is absent from the saved scene. The other views use saved scene lighting, with the same ambient review multiplier used by earlier review captures. Train and door transforms are restored after capture and their gameplay signature is checked again.

The verification workflow applies the pass twice, checks stable mesh/render counts and unchanged light count, refreshes snow, verifies the gameplay signature, saves/reopens, validates traversal/doors/assets/landmarks, rebuilds navigation, bakes occlusion, audits moving mesh parenting/static flags/materials and disabled placeholders, and captures the saved scene. `run_review.py --match-test` runs `ControllerMenuPlayTests.TheWhitePartyPlaysAReceiptsMatch`, which enters Play mode and covers train impact/boarding/travel, receipts, escape windows and bot movement.

Verified on 29 October 2026 (`finish-final-qa` and `solo-match-final`):

- Compilation, repeated application, saved-level navigation/door/landmark/asset checks, moving-renderer audit and occlusion bake passed; zero level-validation failures.
- 125 new saved mesh assets. All 410 prop-library meshes pass the index-buffer and finite vertex-attribute audit: 1,343,509 vertices and 1,394,996 triangles in the saved mesh library. Shared train geometry is reused across cars/leaves.
- The saved scene has 5,712,037 visible mesh triangles, versus 5,435,833 before this pass (+276,204, or 5.08%). It retains 250 lights. All 292 generated moving train renderers remain attached to their original car/door transforms with zero static flags.
- Collision/gameplay/checkpoint/network signature after the one documented sofa relocation is `l3Tw57GQ5MM16xDHtAFqpszJzOMhnkcA4KLml6xylms=`. It survives repeated application, saving/reopening, navigation/occlusion baking and restored review transforms.
- Solo-match test: 1 passed, 0 failed, 129.10 seconds. A guest was struck by the train, boarded it and rode between stations; receipts, escape windows and bot movement passed. The AI hunter travelled 120 m and three survivor bots 228–264 m; 476 snow footprints were recorded. Runtime loaded the rebuilt navigation asset in 9 ms.
- Saved scene SHA256 is unchanged by the match test, and saved navigation remains current. `delivery-summary.json`, `final-scene-hash.json`, `scene-audit.txt`, `mesh-audit.json`, `solo-match-final.xml` and `solo-match-details.txt` contain the final evidence.

The saved Unity scene is the deliverable. This pass does not rebuild a player executable or establish device frame-rate performance.
