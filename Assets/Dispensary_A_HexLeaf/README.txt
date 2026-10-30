Dispensary A - HexLeaf
======================
Real-scale cannabis-dispensary interior (fictional brand), game-ready.

FOLDER
  Models/HexLeaf_Interior.fbx   whole interior (1,062,692 triangles, 404 objects: shell, floors, ceiling, fixtures, stocked
                     shelving, vault, back of house, signage)
  Props/*.fbx        individual spawnable props: loot packs (mylar flower bags, jars, pre-rolls, carts, edibles,
                     bulk bags, cash bundles), totes/cases/pallet, safes, cash counter, doors + frames, vault door
                     (pivot on the hinge or base, 1 unit = 1 metre)
  Textures/          images used by the materials
  Editor/            material setup script (auto-runs)
  DispA.materials.json   material definitions read by that script

HOW TO IMPORT
1. Copy this whole folder into your Unity project's Assets folder (any subfolder is fine).
2. Wait for the import to finish. The editor script in Editor/ runs automatically, builds the materials
   into Materials/ and assigns them to every FBX in this folder. (Re-run it any time from the menu:
   Tools > Game Assets > Dispensary A - HexLeaf > Build Materials.)
3. Drag Models/HexLeaf_Interior.fbx into a scene.

NOTES
- Units: 1 Unity unit = 1 metre, Y is up, scale factor 1 (the FBX is exported with baked axes, no -90 rotation).
- Hierarchy: the FBX is exported flat as "<Collection>__<Object>". On import the editor script regroups it into one
  GameObject per collection (ARCH_*, FIX_*, LAY_*). Doors are single objects whose pivot is on the hinge: rotate Y to open.
- Materials work in the Built-in pipeline (Standard), URP (Universal Render Pipeline/Lit) and HDRP (HDRP/Lit); the
  script picks the shader from your active render pipeline. HDRP: glass transparency and emission may need a quick
  touch-up in the material inspector.
- Textures/ holds the albedo, label and screen images, plus *_ms.png maps (R = metallic, A = smoothness, set up as the
  metallic map for Standard / URP and as the mask map for HDRP). The tiling surfaces repeat in metres, so their
  materials are given the matching tiling.
- No colliders, lights, cameras, lightmap UVs or LODs are generated. Suggestions: enable "Generate Lightmap UVs" and
  add MeshColliders to ARCH_Floors / ARCH_Walls / ARCH_Glass. The source Blender file has the area-light positions if you want to match the lighting.
