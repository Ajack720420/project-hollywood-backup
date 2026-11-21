# Existing jewellery fixtures — 9 November 2026

The three existing ICE BY DIDDY display counters in Freakwood Hills are refined in place. Their lacquer bases now have inset panels and recessed plinths. Narrow structural frames support fitted glass panels within the original combined counter-and-glass volumes. The existing gems and their display positions are retained.

All 57 existing gemstones now use defined oval-cut crowns, girdles, pavilions and flat tables. Each stone retains its original placement and bounding box. The existing DiamondGlint finish uses restrained icy-blue shading and much lower emission so the facets remain visible. The existing shared BlackEnamel finish is lifted slightly to preserve detail in dark fixtures; this material adjustment intentionally applies to its other existing Freakwood users too.

Three original mesh assets and two original material assets are edited. No scene objects, materials, renderers, lights, colliders or network components are added. The FreakwoodHills scene file is byte-for-byte identical to its pre-pass backup. All unselected triangle positions, normals, UVs and tangents pass exact preservation checks, including the prior café geometry sharing the lacquer mesh. The affected mesh assets are referenced only by the FreakwoodHills scene and remain below 65,535 vertices each.

The existing map generators call `JewelleryCaseShapes` and use the updated finishes, preserving the refinements on future rebuilds. The saved map itself is not rebuilt or redressed.

Unity editor compilation and fresh-process saved-asset render review passed. Evidence and original asset backups are in `Recordings/ExistingJewellery_2026-11-09/`, including `verification.txt`, `saved-validation.json` and `jewellery-finished-comparison.jpg`. Captures use the map's established indoor palette and default brightness, with the scene's existing post-processing.

This updates project assets; no game build or publishing step is performed.
