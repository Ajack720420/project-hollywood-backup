# Skin decals, clothing zones, presets, thumbnails (Unity side)

Everything here is rebuilt by the pipeline (`RefreshBatch` / `Batch`); nothing is edited by hand.

## Skin decals (tattoos, freckles, beauty marks, scars, wrinkles)
- `Editor/ArtLibraries.cs` copies the art from `concept/tattoos` and `concept/skin_decals` into `Decals/` and builds `Decals/SkinDecalLibrary.asset`.
- `Runtime/DecalPlacements.cs`: 50 named spots laid out from the bones in the bind pose (flat, or wrapped around a limb). `BodyBind` is the bind
  pose in meters, +X = the character's right, +Y up, +Z forward.
- `Runtime/CharacterDecals.cs` (on the prefab) bakes a character's decals once into one map in skin UV space with `Shaders/DecalBake.shader`
  (RGB = skin multiplier x0.5, linear), plus a relief map when a decal has a normal map. The skin shader reads one texture however many decals
  there are; a character without decals keeps no texture. 22 MB per map at 2048: use `resolution = 1024` for crowds.
- Decals MULTIPLY the skin, so one decal fits every tone; `_DecalStrength` weakens ink a little on deep skin.
- Recipe: `decals: [{ id, placement, x, y (cm), rotation, scale, opacity }]`, all but `id` optional.

## Clothing (Phase 5: `make_clothing.py` exports the starter set; Unity wears it once the FBXs are in `Characters/<Body>/Clothing`)
- `Editor/ArtLibraries.cs` turns `concept/clothing/phase5_wardrobe_blueprint.json` into `Clothing/ClothingLibrary.asset`.
- The Detroit summer pieces fit both bodies. Use `--items summer` in the clothing export to rebuild them together. Unity's `RefreshBatch -noReimport -previews summer,summer_fit` renders the outfits and the heavy/slim fit views.
- On printed garments Blender writes the screen-print placement or textile repeat to a second UV set. The blueprint's `printed` flag selects its first brand decal and each colorway's `brandVariant` picks the ink from `concept/brands/decals`.
- `garment_patterns.py` drafts the Greedy tee and Sike shorts from torso, shoulder, arm, seat and thigh measurements. Each cut has its own panel allowances, lengths and seam locations. `garment_fit.py` settles the fabric in Blender, regrades the panels for compatible body shapes, and bakes localized motion correctives using the export skin weights.
- The **Fit** control appears when a piece has alternate cuts for the current body. Recipe `outfit[].fit` stores the chosen cut. Existing recipes use the design default. Fit models share the garment's palette and print, with one worn model per slot.
- Rebuild the pilot with `make_clothing.py --items tee_greedy_block_party,shorts_sike_court --fit-profiles all` using the regular Blender arguments. `CharacterPipeline.GarmentFitBatch` imports the copied FBXs and writes the fitting, profile and motion sheets under `work/previews/`. Blender's `FIT` lines report sampled surface contacts for body shapes and pose fixtures. Unity drives the baked correctives from the live skeleton.
- The Greedy tee's `waistLayerBottom` references the Sike shorts. Blender measures clearance against every fitted shorts cut and bakes the tee's extra room around the waistband and hem. The creator applies those shapes only when both pieces are worn and blends the seated and heavy-body shapes in as needed.
- `GarmentFitBatch -previews garment_layering` renders the seated pair and logs crossing triangle counts on the posed Unity meshes with the layer shapes off and on.
- The seated fixture rolls back the pelvis and bends the lumbar spine. The tee blends out the standing waist shape and takes up fabric in folds above the thighs. The shorts' support shape is driven by `GarmentPose.SetSeatSupport` while the seat carries weight. The bench preview uses that signal and logs the shape of the contact patch.
- Run `GarmentFitBatch -previews garment_deformation` for front, side and rear views of the regular cut on both bodies in standing, sitting and crouching poses. The log reports tee-to-shorts crossings and the 95th-percentile change in edge lengths on the Unity meshes.
- The tee uses a shared armhole seam, a sloped yoke weighted into the clavicle, and a sleeve that blends from the sewn contour into measured arm sections. The lower armhole is graded from the rib width for each body shape. Local collision correction is baked with the shape and motion variants.
- After changing the body rigs or the creator poses, run Unity batch mode with `-executeMethod SlopCreator.Characters.Editor.CharacterPipeline.GarmentFixtureBatch`. This writes relaxed, arm swing, raised-arm, seated and crouching fixtures to `work/reports/shoulder_pose_<Body>.json`. `build_characters.ps1` uses those files when present. For a standalone clothing bake, pass the matching file with `--shoulder-pose`.
- `GarmentFitBatch -previews garment_shoulders` renders front, side and rear close-ups. For each body the rows show regular standing, fitted on the heavy morph, relaxed seated, and regular during a muscular arm swing. The log measures armhole and shoulder intersections on the posed meshes.
- `GarmentFitBatch -previews garment_construction,garment_waistbands` renders the regular outfit in standing, sitting, crouching, walking, running and raised-arm poses for both bodies. It also captures collar, sleeve, hem and waistband details. Save the sheets before changing the meshes for a matched camera and light comparison.
- On the benchmark tee and shorts, each folded edge has its own cross-section. The inside return is rebuilt from the panel on each shape key so the folded edge follows the material under tension. Cotton and ripstop use separate drape, stretch and compression values. The nylon panel gathers below the elastic casing and its free panels use a shallower fold profile.
- `StitchUV` carries the distance along each authored seam in stitch units and a mask. The existing cloth shader draws the thread within that mask, fading the stitches when they get too small to resolve. It uses the garment's own color and the existing weave normals.
- The tee hem turns in slightly at the standing side seams and lifts there during a deep bend. The shorts openings are graded from each thigh section. As the knee bends, the striped cuff can slide, tilt and shift as a sewn edge. The layer bake uses separate shapes for stance, stride, sitting and crouching. A standing tee gains extra waistband clearance when the worn shorts have a baggy or oversized cut.
- **Contract for the Blender side:** one FBX per piece and body, `Characters/<Body>/Clothing/<item id>.fbx`, skinned to the same bone names as the
  hair parts, with the same `Body*` shape names. It is imported like a hair part and attached as `Cloth<Slot>:*` by `CharacterOutfit`.
- Materials by FBX name (`M_Cloth_<Fabric>`), like hair: `Editor/ClothMaterials.cs` remaps them to shared matte URP Lit materials in
  `Characters/Shared/ClothMaterials` (CottonJersey, HeavyFleece, RibKnit, Denim, Ripstop, Leather, RubberSole). An unknown `M_Cloth_*` name gets
  a plain matte material and a WARN line in the report; add it to `ClothMaterials.Fabrics`.
- Colorways tint only a piece's **main fabric** (the material with the most triangles, `CharacterOutfit.MainFabric`), through a property block
  with a linear `SetVector`. Soles, trims and laces keep their material's own color. A colorway change re-tints; it does not attach again.
- Creator: the **Clothing** tab (last tab, full-body shot) lists the pieces that fit the body per slot (None + pieces, one per slot) and the worn
  piece's colorways. Pieces without a model for the body are dimmed but can be picked (saved with the outfit, hidden until exported).
  Controller API: `Wear(id, colorway)`, `TakeOff(slot)`, `SetColorway`, `ClearOutfit`, `Worn(slot)`, `ClothingFor(slot)`.
  Tested by `DecalAndOutfitTests.Creator_ClothingTabWearsAndTints` (real wardrobe through the buttons, plus a runtime-built piece for attach,
  zone hiding and the main-fabric tint).
- `tools/build_characters.ps1` runs `make_clothing.py` after the hairstyles (log `work/logs/clothing_<Body>.log`, preview
  `<body>_clothing.png` with `-Previews`) and copies `Exports/<Body>/Clothing/*.fbx` into `Characters/<Body>/Clothing/`.
- A piece hides the body zones it fully covers (`BodyZone`, `BodyZones.At`). `BodyZoneMask` writes `Textures/Skin_Zones.png` from the bind pose and
  the skin shader drops those triangles in the vertex stage of every pass (no discard). A triangle with one hidden vertex goes, so hems must
  overlap the next zone by about 2 cm. A piece without a model hides nothing.
- The blueprint's `Back` zone is split into `UpperBack` and `LowerBack`: cropped pieces (Back but not Belly) keep the bare lower back.
- Recipe: `outfit: [{ id, colorway, fit }]`.
- **Accessories & jewelry (2026-11-26):** `ClothingSlot` includes independent `Eyewear`, `Neck`, `Ears` and `Wrist` slots (all wearable alongside `Headwear`).
  - Jewelry (`tools/blender_scripts/jewelry.py` + `make_clothing.py`) uses `M_Cloth_Gold` (main fabric tinted by colorway) and flat-shaded `M_Cloth_Diamond` (imported with blendshape normals off so diamond facets stay sharp).
  - `Runtime/NecklaceFit.cs` lifts necklaces (`NeckLift00..11`, `NeckLiftPendant`, UV1 `Fit`) onto worn tops/outerwear by sampling front-facing cloth triangles, ignoring back-facing inner collar walls and handling jersey/hoodie sternum bridges; `CharacterOutfit.TuckWatches` hides watches under long-sleeve cuffs; `CharacterParts.BindBounds` anchors single-limb/head accessories to their own bone so lowered arms are never frustum-culled.
  - `Runtime/HatHairClip.cs` + `Shaders/HairInput.hlsl` (using UV4 `TEXCOORD4` bind-pose positions written on hair import) smoothly tuck long hanging styles (`knotless_braids`, `box_braids`, `freeform_locs`, `cornrows`) inside the hat rim and clip 1.6 cm inside the crown, while volume/short/upward styles hide their mesh under hats (`HairStyles.FitsUnderHat`). Under eyewear, hair tucks cleanly behind temple arms and clears front lenses/hinges (`DrapesOverGlasses` / `GroovesForGlasses`), updated in world space via the `Head` bone skinning matrix (`CharacterOutfit.LateUpdate`).
  - Preview: `-previews accessories` writes `work/previews/unity_accessories.png`. Tested by `AccessoryTests`.

## Presets
- `Editor/PresetImport.cs`: `presets_ai/*.json` -> `Presets/detroit_expansion.json`, `Presets/detroit_npcs.json` (hairstyles that are not built are
  swapped using `hair_style_mapping.json`, decal and wardrobe ids are resolved, the relaxed resting face is added). `concept_lineup.json` is hand tuned.
- The validation report checks every preset (shapes, hair, beard, eyes, colors, ranges, decals, clothing) and fails on anything unknown.

## Hair look and cost (Unity shaders)
- Light hair (`Shaders/HairColorModel.hlsl`, shared by the hair and skin shaders): black hair keeps its tuned contrast; red, blonde, gray and
  white fibers pass light on (`HairLightness`, `HairScatter`), so every part of a style lands on the chosen color. Each hair material is
  normalized by its texture's measured average (`_TexMean`, `CharacterPipeline.HairTextureMean`) and keeps `_LightContrast` of its texture:
  fur shells little (or gray buzz cuts turn into static), beards 0.95 (or white beards turn into flat paint).
- Cost on the handheld (`RenderCostTests` with `-ccPerf`; `MeasureWhatCostsWhat` toggles one thing on and off): opaque and alpha-tested hair
  draws BEFORE the skin (`DrawStrands/Cards/Shells/Under`, Geometry -40..-20), so covered skin is never shaded; hair takes a 4-tap main-light
  shadow; blended beard shells (`_SHELL_BLEND`) are lit per vertex, drop shells with distance (`DropFarShells`: all in face shots, half at
  upper body, a third at full body) and cast shadows from their inner shells only.
- Default underwear waistband: `Skin_MaskU` B = direction round the hips, A = the waistband's own height (36 mm each way). Body sliders drag
  the skin up and down, so `CharacterAppearance.waistShapes` moves the band back level per slider (`_WaistShape`); the report's Waistband line
  checks it. The old male lower-lip UV-mirror patch in `SkinForwardPass.hlsl` is gone: `export_character.py` bakes the full lip into `Skin_MaskA`.

## Thumbnails and other notes
- `Editor/StyleThumbnails.cs` renders the hair and beard pictures into `Characters/Thumbnails` (gitignored). Re-run after a hair sync: `-previews thumbs`.
- `CreatorPose.Relax` starts from the avatar's own T-pose. Zeroed muscles splay the legs and tilt the feet.
- Only the main light casts shadows: `BackLightReach` (skin shader) keeps the rim light from shining through the head.
- The project is linear: translucent white in USS blends far brighter than in a design tool. Use opaque colors for panel fills and borders.
- `RenderCostTests.MeasureRenderCost` (PlayMode test that only measures with `-ccPerf`) measures MSAA, beards, hair and decals into `work/reports/unity_perf.txt`.
- HDRIs are imported with specular convolution; without it rough skin mirrors hard-edged softboxes.
- New preview sheets: `unity_decals`, `unity_zones`, `unity_presets_*` (`-previews decals,zones,presets`).
