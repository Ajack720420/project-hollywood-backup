# Existing handbags — verified 10 November 2026

Refined the 27 existing Freakwood Hills handbags: 21 in Louis Vuittone Deaf's walnut wall cases and six in the Gucci Gang and Prada-Noia window displays. The rectangular bodies become tapered, softly shaped satchels with pinched tops, closed fold-over flaps and raised edge seams. Their square brass handles become continuous arches with fitted mounts and shaped turn-lock hardware.

The original display positions, counts, colours, materials and individual bounding spaces are retained. Ten original mesh assets are updated in place, preserving their GUIDs and existing renderers. There are no added scene objects, renderers, materials, lights, colliders or network components. FreakwoodHills.unity remains byte-for-byte identical to its pre-pass backup.

The mesh replacement checks verify that every unrelated triangle's positions, normals, UVs and tangents remain byte-for-byte identical, including the previously refined coats and hangers sharing these batches. All affected meshes remain below 65,535 vertices, and their only scene/prefab reference is FreakwoodHills.unity. The existing map generator now calls BoutiqueBagShapes so subsequent rebuilds retain the shapes.

Unity editor compilation, replacement-normal and footprint validation, unchanged scene/gameplay checks, and fresh-process saved-model rendering passed. The saved views show the shelves, a bag closeup and the storefront display under the same camera and lighting settings as their before images.

Evidence and original asset backups are under Recordings/ExistingHandbags_2026-11-10/. The final comparison is handbag-verified-comparison.jpg; verification.txt and saved-validation.json record the preservation checks and mesh counts.

This updates project assets; no game build or publishing step is performed.
