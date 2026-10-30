# White Party civic and arrival polish

This continues the building, whole-level, and interior/transit passes in the winter NYC scene. Run **ProjectHollywood / White Party / Improve civic props and verify** (`WhitePartyVisualPolish.ApplyCivicAndVerify`). `ApplyToOpenScene()` and normal level regeneration include these replacements.

## Changes

- Townhouse stair: continuous shaped walnut handrails, upright turned brass spindles, newels, collars and anchored shoes replace the leaning fence-like railing. The source `WhitePartyBuilder.Railing` now keeps posts upright on sloped runs too.
- Seventeen subway, footbridge, back-entrance, fire-escape, construction and deck railing runs have smooth tubes, upright posts, footplates and cast collars. There are 298 fitted posts. Existing collision and openings remain unchanged.
- Trackwork: true rail profiles, polished running heads, 598 individual sleepers with plates, spring clips and bolts, jointed third-rail covers, ceramic insulators, detailed three-aspect signal housings with open visors, access ladders, and hanging information cases. Geometry is split into 28-metre sections for culling. Train treads now meet the rail heads, with correct gauge/flange placement; original car, door and presenter transforms are retained.
- Signal room: an eighteen-cartridge glazed relay rack with contacts, individual indicators, numbered labels and conduit; a supported sloping control desk with track diagram, toggles, telephone and coiled cord; and a vented, labelled locker with a recessed door and handle. The original hiding spot survives. Its existing light is balanced for the equipment.
- Arrival: double-sided tensioned canvas, scalloped sewn valances, roof frame, shaped posts, suspended bulbs with sockets/cable and fitted snow; a tube-backed photo wall with grommets; and turned press stanchions with continuous velvet ropes.
- Searchlights: rolled drums, cooling ribs, latches and fitted lenses attach to the original two sweeping heads. Turned swivel bases, yokes, pivots and bolts replace simple stands. Original sweep components and beams survive, and the occlusion bake recognizes the sweep hierarchy as moving.
- Entrances: smooth opal gate lanterns have bronze ribs/caps. Back-entrance subway globes have separate green and opal hemispheres, equatorial seams and turned enamel posts.
- Streets/court: thirty-four blue police A-frames have splayed legs, hinges, braces, feet, reflective stripes and lettering. The burn barrel has an open rolled shell, rims, ribs, charred logs and coals. `CivicFlame.shader` uses animated noise and transparent sheets to avoid rigid flame spikes, without adding textures or scripts. Existing fire lighting and smoke remain.

## Persistence and boundaries

Static replacements live under **15 Object visual polish**. Original renderer components are disabled; objects, colliders, gameplay scripts, checkpoints, raid gates, train references and searchlight sweeps retain their identities. Generated moving searchlight children use the `CV_Moving` prefix and are removed/recreated safely with the train children on reapplication. All moving children have zero static flags, including after occlusion baking.

Sources are the `.CivicRailings.cs`, `.CivicTracks.cs`, `.CivicSignalRoom.cs`, `.CivicArrival.cs` and `.CivicStreet.cs` partial files. `.CivicReview.cs` owns the verification and captures. New mesh assets use the `CV_` prefix under `Assets/_Project/WhiteParty/VisualPolish/`. Existing stable mesh/material GUIDs update in place. Two superseded flame meshes and their two materials were removed after a repository-wide GUID audit found no remaining references.

No colliders, gameplay components, lights or texture files are added. The saved level retains 250 lights. The gameplay/collision/checkpoint/network signature remains `l3Tw57GQ5MM16xDHtAFqpszJzOMhnkcA4KLml6xylms=`.

## Review and verification

`Recordings/WhiteParty_CivicPass_2026-10-29/` contains the original scene backup, twenty before views, twenty-two after views, the bounded Unity runner, reports, scene/mesh audits, cleanup evidence, and solo-match results. Seventeen views retain identical cameras; the photo-wall, searchlight and information-board cameras were adjusted for unobstructed detail review. Shot 21 adds a temporary inspection light to expose normally shadowed rail hardware; it is destroyed immediately and absent from the saved scene. Other views use saved scene lighting and the same ambient review multiplier as previous passes.

Verified on 29 October 2026:

- Compilation and shader compilation, repeated application, repeated snow-cap refresh, saved-level navigation/door/landmark/asset validation and occlusion bake passed. Level validation reports zero failures.
- All 607 saved prop mesh assets pass the index-buffer and finite vertex-attribute audit. This pass adds 197 mesh assets; the library contains 1,725,455 vertices and 1,770,112 triangles, including shared moving meshes reused by multiple objects.
- The saved scene has 6,049,729 visible mesh triangles, versus 5,712,037 before this pass (+337,692, or 5.91%). All 298 generated moving renderers remain under their original train or searchlight owners with zero static flags after baking.
- Collision and serialized gameplay identity survives application, saving, reopening, occlusion baking and review. Saved navigation remains current because collision is unchanged.
- `ControllerMenuPlayTests.TheWhitePartyPlaysAReceiptsMatch`: 1 passed, 0 failed, 125.55 seconds. Train impacts, boarding, station-to-station travel, receipts, escape windows and bot routes passed. The AI hunter travelled 288 m; three survivor bots travelled 284–338 m. There were 466 snow footprints, two train impacts and one boarding. Runtime loaded the baked navigation asset in 10 ms.
- Saved scene SHA256 is identical before and after the match test. `delivery-summary.json`, `final-scene-hash.json`, `scene-audit.txt`, `mesh-audit.json`, `obsolete-assets-audit.json`, `solo-match-final.xml` and `solo-match-details.txt` contain final evidence.

The saved Unity scene is the deliverable. No player executable is rebuilt, and this does not establish device frame-rate performance.
