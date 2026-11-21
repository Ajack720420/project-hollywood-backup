# Survivor roster discovery

The user wants all available characters offered from the start, including the two white male guests, white women, and East Asian women. Remove the duplicate Malik (Shopper) from the selectable roster and preserve old saved choices.

## Located files

- The existing Unity project has seven additional CC4 NPC visuals under `Assets/_Project/Characters/NpcCast/Prefabs/`, with baked animation packs in `Assets/_Project/Resources/Motion/`. It also contains the older Aubree and Jalen rigs under `Assets/_Project/Characters/CC4/`.
- The newer batch is outside Unity in `../Porting/NPC_Cast20261111/`. It contains 19 FBX exports and matching `.fbm` texture folders, including variants. The 19 FBX files and their matching `.fbm` folders have been copied to `.utmp/SurvivorRoster/Source` for staging outside Unity’s automatic importer. The original exports remain in Porting. The separate `textures` directory may contain additional maps referenced by export metadata; inventory exact dependencies before copying.
- Named exports include `Party_Guest_White_Chad_11`, `Party_Guest_White_Chad_12`, `Party_Guest_White_Glam_09`, and `Party_Guest_EastAsian_Glam_10`, eight numbered Black Glam guests and their two hair variants, `Party_Guest_Glam`, two versions of `Party_Guest_Man`, and outfit exports for Andre Kincaid and Darius Cole. Headshots are under the batch's `Headshots` directory.
- An earlier Codex chat, **Create party scene NPCs**, reports four CC4 Headshot projects for Darius, Andre, Sanaa, and Maya. Its last message says Maya's FBX had been imported into Unity and the others had not yet been imported at that time. The newer Porting batch also contains later FBX exports for Andre and Darius. The full chat exceeded the Codex history reader's per-turn size limit; the final message was retrieved through the thread status tool.

## Earlier preparation (superseded by the update below)

The survivor screen now lays out four cards per page with previous/next navigation and lazy portrait creation. Existing four-character Unity selection tests pass (3/3); the game and editor assemblies compile. The multi-page path still needs a test with the expanded roster. No characters have yet been added or removed from the actual roster.

## Earlier storage investigation (superseded by the update below)

The user freed space, but Unity began rebuilding thousands of existing project assets in addition to importing the cast. The rebuild used most of the available space, so the batch Unity process was stopped before filling C: and the copied exports were moved out of Assets into staging. As last checked, C: had about 7 GiB free and D: about 5 GiB free; the user has been asked for approximately another 15–20 GiB on C: or a drive with at least 25 GiB free. These are estimates, since the remaining project-wide cache rebuild is not yet complete. Do not automatically resume the import while space is tight.

A Character Creator recovery operation wrote `../Porting/NPC_Cast20261023/CC4Sources/Restore.ccRestore` (about 199 MiB); Character Creator has since closed. Sanaa Robinson remains a CC4 project without a located FBX export.

`Assets/_Project/Scripts/Editor/PlayableCastBuilder.cs` is a prepared conversion script that passes the local compile check but has not run or been validated in Unity. It produces a separate candidate prefab and must not be treated as a completed roster. In particular, inspect material and texture mappings, including Maya’s nested and embedded maps, and visually validate the resulting rigs before installation. The original visual prefab is backed up at `.utmp/SurvivorRoster/CC4SurvivorVisual.before.prefab`.

Once space is available: inventory all export material references and variants, import every requested character with its materials, create and verify survivor-compatible rig/animation packs, preserve the existing NPC prefabs, add all choices as starters, remove the duplicate Malik choice with an old-index preference migration, and test paged browsing, save/cancel behavior, each model's animation and rendering, multiplayer assignment, and solo play. Capture a contact sheet and selection pages for review. Avoid changing the Unity player prefab or shared survivor visual until all candidate rigs and mappings have been validated and a backup of the existing visual has been retained.


## Update after the storage workaround

Unity's rebuildable cache was compressed in place, and all 19 newer FBX exports plus Maya were imported and rigged. The reviewed survivor visual now has 32 looks, and the live roster follows the same order. The extra Malik shopper is removed; old preference indices migrate to the matching remaining character. All current looks are starters. The paged selector, saved choice behavior and real model/animation bindings passed Unity selection checks. The roster/skeleton checks passed, and the focused headless unlock/migration tests passed. The broader headless suite had one pre-existing screen-resolution expectation mismatch.

The underwear meshes that clipped through pants and bras that clipped through T-shirts were removed from the playable visual only. Maya's missing embedded textures were extracted from her own FBX. Imani Shopper uses separate corrected materials in the playable visual; original NPC materials and exports remain intact. Sanaa Robinson is still only located as a Character Creator project. A Unity FBX export was attempted but stopped at 48% when it generated over 3 GiB of temporary textures and the drive fell below 2 GiB free. Only temporary files created by that attempt were removed; the CC4 project remains intact. A smaller export configuration should be tried if feasible. The full visual loads many more character meshes and materials than before, so performance on lower-memory devices needs real-device assessment.

A comparison of Sanaa’s CC4 project and the exported `Party_Guest_Glam` found the same face texture and matching outfit, with minor appearance differences. That existing selectable look is labeled Sanaa Robinson rather than adding an almost identical extra body. The additional `4TH MAM.ccProject` contains an exact match for the Darius export’s head texture. The standalone Sanaa export was not completed.

The player selection also passed the hosted-match test, and controller navigation passed on the final roster page. A clothing regression check guards the removal of hidden underwear beneath pants and shirts.
