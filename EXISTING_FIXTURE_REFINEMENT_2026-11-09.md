# Freakwood café fixture refinement — 9 November 2026

The Poison Ivy café's existing equipment and cupboard are refined in place:

- The espresso machine has a recessed brewing bay and formed side walls. Its existing heads, portafilters, steam wand and gauge are retained.
- The solid black top becomes a slotted warming tray.
- The existing cupboard has three framed inset doors, a formed worktop and a recessed base.
- The three existing cups have open interiors, rolled rims, handles and separated saucers. Their spacing clears the machine housing.
- The existing milk jug has a smooth open vessel, a pouring lip and an open handle. The handle fits within the existing counter space.

Four original mesh assets are updated in place, preserving their asset identities. No scene objects, renderers, materials, lights, colliders or network components are added. The saved FreakwoodHills scene is byte-for-byte identical to its pre-pass backup, including every transform and gameplay component. The unrelated triangles' positions, normals, UVs and tangents are checked byte for byte during each mesh edit.

The existing Freakwood map generators use `CafeFixtureShapes` for the same shapes, so later rebuilds retain these refinements. The editor updater is `ExistingFixtureRefinement`; it selects the existing geometry by material and connected component bounds, with backups and rollback. It does not rebuild or redress the map.

Unity editor compilation and fresh-process saved-asset render review passed. Geometry remains below 65,535 vertices in each affected batch. Evidence and original mesh backups are under `Recordings/ExistingFixtures_2026-11-09/`, including `verification.txt`, `saved-validation.json`, `cafe-finished-comparison.jpg` and `Jug_handle_verified.jpg`.

This is a source-asset update. No game build or publishing step is performed.
