# Third-party notices

## ambientCG PBR textures

Files under `Samples~/BuiltInTextures/PBR/` were selected from assets downloaded from [ambientCG](https://ambientcg.com/). ambientCG states that its assets are released under the Creative Commons CC0 1.0 Universal public-domain dedication and may be used, modified, and redistributed without attribution, including commercially.

Source asset identifiers included in Flint 1.1.0: Asphalt001, Bark001, Bricks002, Carpet001, Clay001, Coal001, Cobblestone001, Concrete001, Crystal001, Foliage001, Grass001, Ground068, Ground071, Ground080, Ground108, Ice003, Ice004, Lava001, Marble012, Metal055B, PavingStones122, Plaster001, Rocks010, Rust001, Sign001, Snow010A, SolarPanel001, Steel001, Terracotta001, Tiles139, ToxicSludge001, and WoodFloor054. The four additions in this release are Bricks002, Concrete001, Ice003 (used for the water semantic), and Sign001 (used for the neon semantic).

The extended bank additionally includes Concrete035, Fabric076, Plastic016A, RoofingTiles014B, Rock022, SheetMetal002, Tiles141, Wood095, and WoodSiding006. These were downloaded as 1K-JPG material sets from their corresponding ambientCG asset pages and are also CC0.

The bank also includes Footsteps002 and Porcelain001, downloaded as 1K-JPG material sets from their corresponding ambientCG asset pages. These assets are also CC0.

The latest additions are Paper003 and Tiles002, also downloaded as 1K-JPG material sets from their corresponding ambientCG asset pages and released under CC0.

## AI-generated PBR textures

`AIGenLeather001`, `AIGenRubber001`, `AIGenCork001`, `AIGenCarbonFiber001`, `AIGenTerrazzo001`, and `AIGenWicker001` were generated for this package with the built-in image generation tool, then converted into 1K color, OpenGL normal, ambient-occlusion, and roughness maps for the installer. They are original project assets for this build and do not contain downloaded third-party source textures.

Each identifier above is an ambientCG material identifier. The ambientCG material pages and API identify these downloads as ambientCG assets and publish them under the Creative Commons CC0 1.0 Universal dedication; the package keeps the original identifier in the folder and map filenames so the source can be audited.

- Source: https://ambientcg.com/
- CC0 1.0: https://creativecommons.org/publicdomain/zero/1.0/

Attribution is not required, but credit to ambientCG is appreciated.

## Creator-supplied anime and realistic textures

Files under `Samples~/BuiltInTextures/Anime/` and `Samples~/BuiltInTextures/Realistic/` were supplied by the package creator for inclusion. This notice records their provenance but does not create rights beyond those held by the package creator. Confirm ownership or redistribution permission before publishing Flint through a public marketplace.

Character Creator character, skin, hair, eye, clothing, and LOD texture folders were not copied into Flint.

## Creator-supplied world models

The GLB house and downtown source models under `Samples~/BuiltInWorldAssets/` were supplied by the package creator for this local Flint build. Their filenames and sidecar metadata retain source-generation details, but Flint exposes them through neutral Anime Neighborhood, Realistic Neighborhood, Anime City, and Realistic City presets. Confirm ownership or redistribution permission before publishing those model files outside the creator's projects.

## Creator-supplied open-world props

Files under `Samples~/BuiltInWorldProps/` are also creator-supplied GLB props. Their Blender glTF generator metadata is retained for provenance, but no third-party redistribution license is asserted here. Confirm ownership or redistribution permission before publishing the props outside the creator's projects.

## Natural Earth transport reference geometry

`Samples~/ReferenceMaps/DetroitTransport/` includes a clipped Detroit/Windsor extract from Natural
Earth's 10m vector layers: roads, North American railroads, airports, and ports. Natural Earth
publishes these data as public domain, so the extract may be used, modified, and redistributed,
including commercially, without an attribution requirement.

- Source repository: https://github.com/nvkelso/natural-earth-vector
- License statement: https://github.com/nvkelso/natural-earth-vector/blob/master/LICENSE.md

The pack contains vector geometry and Flint placement JSON only; it does not add audio, textures,
materials, or third-party 3D building models.

## Poly Haven modern infrastructure geometry

`Samples~/BuiltInWorldProps/PolyHavenModernAAA/` contains six curated high-detail infrastructure
meshes sourced from Poly Haven: a portable welding cart, portable generator, modular utility pipes,
modular electric cables, an overhead crane, and chain-link fencing. Poly Haven publishes its original
3D models under CC0 1.0 / public domain. The downloaded glTF files were repacked as self-contained
GLB geometry-only assets; texture images, PBR maps, and material definitions were intentionally
removed before inclusion.

- Source catalog: https://polyhaven.com/models
- License: https://polyhaven.com/license
- CC0 1.0: https://creativecommons.org/publicdomain/zero/1.0/

## Poly Haven residential yard geometry

`Samples~/BuiltInWorldProps/PolyHavenYardAAA/` contains eight curated high-detail residential yard
meshes sourced from Poly Haven: a flowering shrub, pine sapling, periwinkle groundcover, Gazania flower
clump, mossy rock set, tree stump, garden gnome, and wall-mounted garden hose. Poly Haven publishes its original 3D
models under CC0 1.0 / public domain. The downloaded glTF files were repacked as self-contained GLB
geometry-only assets; texture images, PBR maps, and material definitions were intentionally removed.

- Source catalog: https://polyhaven.com/models
- License: https://polyhaven.com/license
- CC0 1.0: https://creativecommons.org/publicdomain/zero/1.0/
