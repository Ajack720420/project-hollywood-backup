# World typography and sign models — 9 November 2026

The live-scene survey found 572 TextMesh signs across AfterParty (29), Cristal Lake (102), Detroit Neighborhood (20), Freakwood Hills (46), and WhiteParty (375). The other six live scenes contain no saved TextMesh signs. Backup scenes were excluded from the upgrade.

## Changes

- Replaced the default world lettering with bundled, licensed fonts: Barlow Condensed SemiBold for commercial and street headings, Barlow Medium for long labels and instructions, and a renamed static bold instance of Libre Baskerville for estate, lodge and selected luxury signage.
- Retained the signs' text, location, rotation, colors, anchors, and available lettering space. Each changed sign passed a bounds check before saving. All characters used in the surveyed signs exist in each bundled font.
- Added shared depth-tested lettering materials and font-atlas refresh handling. Runtime evidence/prop lettering uses the same system. The principal map builders also apply the typography when generating new signs.
- Added modeled chamfered billboard frames and raised mounting caps, with one combined mesh per billboard. Replaced the Baby Oil Outlet's hot-pink face with a restrained oxblood printed panel and subtle surface variation.
- Regenerated the restaurant and retail item passes so their baked mesh labels use the new label font too. Both passes verified unchanged existing collision and network identity signatures; the cosmetic items add no colliders or network objects.
- Inventoried all 374 imported model assets and the live scenes' renderers and primitive meshes. No null material references were found in the scene survey. Primitive counts are an audit aid, not an instruction to replace functional floors, walls or collision shapes.

## Verification and evidence

- Runtime/editor compile checks: zero errors.
- Headless rules suite: 1,079 passed, four skipped, zero failures.
- `Recordings/WorldArt_2026-11-09/scene-audit-before.csv` and `scene-audit-after.csv`: scene inventory and changed sign counts.
- `saved-font-validation.json`: all 572 saved signs reference one of the bundled font assets; no remaining default/missing font references in those signs.
- Before/after engine views are saved beside those reports. Cristal Lake's entrance and the repaired Baby Oil Outlet billboard were inspected directly, as were shopfronts and the regenerated restaurant counter.
- `printed-label-validation.txt` records completion of the commercial passes. Their detailed verification and captures remain under `Recordings/CommercialInteriors_2026-10-20` and `Recordings/CommercialInteriors_SecondPass_2026-10-20`.
- `ModelReview` contains all 374 imported-model records: 262 renderable model previews and 112 animation-only imports. All five contact sheets were visually inspected. No mesh was missing normals or UVs. These previews show source assets; scene and character-specific material overrides can differ from their standalone appearance.
- `signs-before-after.jpg` compares the actual engine views of the Cristal Lake entrance and Baby Oil Outlet billboard.

Original scene files from immediately before this pass are retained under `Recordings/WorldArt_2026-11-09/Backups`. Existing Cristal Lake work and the prior multiplayer changes were preserved. This is a project-source update, not a rebuilt Windows/phone delivery.

The pass upgrades world typography, baked item labels and billboard construction. It does not claim that every character, furniture item or scenery mesh has been individually remodeled. The model catalog records the wider inventory for that subsequent detailed art work.
