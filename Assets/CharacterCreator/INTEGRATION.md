# Slop Creator characters in a game project

Everything lives under `Assets/CharacterCreator` (namespaces `SlopCreator.*`, assemblies `SlopCreator.Characters`,
`SlopCreator.CharacterCreator`, `SlopCreator.LipSync` + their `.Editor` ones). Nothing outside that folder is needed.

## Requirements
- Unity 6000.5.3f1 (or a later 6000.5), URP 17.5, Input System 1.19 (creator screen + gamepad), Timeline (lip sync), uGUI.
- **Linear color space.** Every skin, hair and cloth color is tuned in Linear. In Gamma the characters come out with wrong
  contrast and skin tones. (Project Settings > Player > Other Settings > Color Space.)
- **MSAA 4x** on the URP asset in use: hair, brows, lashes and fur shells use alpha-to-coverage (without MSAA they dither).
- Optional, for the look in the creator studio: SSAO on the URP renderer (radius 0.1, intensity 0.85) for contact shadows
  where cloth meets skin.

## Bring it in
1. In the Slop Creator project: `Slop Creator > Export Package for a Game Project...` (or the batch method
   `SlopCreator.Characters.Editor.PackageExport.Batch -exportOut <file>`).
2. In the game project: `Assets > Import Package > Custom Package...`, import everything.
3. `Slop Creator > Setup This Project for Characters`: sets MSAA 4x, adds the runtime-only shaders to Always Included, writes
   `Resources/SlopCharacterDatabase.asset`, and warns if the color space is not Linear (it does not change it for you).

Left out of the package on purpose: `Motion/` (Mixamo clips from Project Hollywood, the game has them), `Presets/PhotoMatch/`
(likenesses of real people), `Baked/`, and the play mode tests. The Blender / Python tools (rebuilding characters, clothing,
hair, Photo Match, lip sync from audio) stay in the Slop Creator repo: the editor menus that run them only work there, and the
creator's MATCH PHOTO button is hidden elsewhere.

## Spawn characters
```csharp
using SlopCreator.Characters;

// a recipe saved by the creator (JSON), or a preset by id
GameObject npc = SlopCharacters.Spawn(recipeJson, position, rotation);
GameObject dre = SlopCharacters.Spawn(SlopCharacters.Preset("dre"), position, rotation);

// re-dress / re-shape later (same body type)
SlopCharacters.Apply(npc, otherRecipe);
```
- Hairstyles and garments load when a character first wears them. For NPCs that walk in mid-game, read what they wear in the
  background first, then spawn:
```csharp
IEnumerator SpawnGroup(List<CharacterRecipe> recipes, Vector3 position)
{
    var preload = SlopCharacters.Preload(recipes);   // starts reading at once, returns a handle
    yield return preload;                             // done when every hair / garment model is read
    foreach (var recipe in recipes) SlopCharacters.Spawn(recipe, position, Quaternion.identity);
    preload.Release();                                // the characters keep what they wear loaded
}
```
  Keep the handle until Release (it holds what it read; a scene load would free it otherwise). `IsDone` / `Progress` work without a
  coroutine, `Finish()` completes the read at once (a loading screen's end).
- The result is a Humanoid (Animator + the body's avatar), facing +Z. Give it your AnimatorController; Mixamo / Unreal
  mannequin clips retarget as Humanoid. Set `Animator.applyRootMotion` the way your controller needs (the creator turns it off).
- Clothing follows the body: `GarmentPose` drives the cloth's pose correctives from the arm and leg angles every frame,
  `CharacterOutfit` hides the skin under clothes, `HatHairClip` / `NecklaceFit` keep hair and chains on hats and tops.
- `CharacterRecipe` fields: body type, face / body sliders (`shapes`), skin tone, hair, beard, outfit (`outfit[].id` = a
  `ClothingLibrary` item, `colorway`), decals, etc. Recipes from older versions load fine (missing parts are filled in).

## The creator screen
- Scene `Assets/CharacterCreator/Scenes/CharacterCreator.unity` (add it to Build Settings). It has its own camera, lights,
  EventSystem and UI Toolkit document: load it additively from your game, or as its own scene.
- `CharacterCreatorController` (on the scene's creator object): `Recipe` is the character being edited, `Save()` writes it
  (in a build: `Application.persistentDataPath/Presets/<id>.json`), `Recipe.ToJson(true)` gives the JSON to hand to
  `SlopCharacters.Spawn`. `StudioRenderQuality` shortens the shadow distance while the creator runs and restores it after.
- The player keeps two characters of their own: the footer's SAVE AS CHARACTER 1 / 2 saves one and plays as it.
  `SlopCharacters.PlayerCharacter()` = the one played now (null = none), `PlayerCharacter(slot)` = the one in a slot (0 / 1),
  `SelectPlayerCharacter(slot)` switches (-1 = none of them), `PlayerCharacterChanged` fires on any of it
  (`persistentDataPath/SlopCreator/player_character.json` and `player_character_2.json`).
- Opening it from a game menu: set `CharacterCreatorController.ExitHandler` (shows BACK TO GAME) and `StartSlot` (which of
  the player's characters it opens with, -1 = the start preset), then load the scene.

## Multiplayer
- `SlopCharacters.Pack(recipe)` gives a short string (gzip + base64, ~1.8 KB for a dressed character) to send to other
  players, `Unpack(string)` turns it back into a recipe. Photo Match data (personal face, photo skin, photo beard) is left
  out: it is somebody's likeness and runs to 100+ KB. Fits a `FixedString4096Bytes` NetworkVariable.

## Driving a creator character from your own rig
- If your game animates its own skeleton (procedural motion, IK, ragdoll), keep it doing that, hide its meshes and copy its
  pose onto the creator character every frame after everything else (LateUpdate, late execution order) with two
  `HumanPoseHandler`s: the creator body's avatar, and one built at runtime for your skeleton (`AvatarBuilder.BuildHumanAvatar`
  on a bare copy of it, its rest pose straightened into a T-pose). Project Hollywood does this in `CreatorSurvivor.cs`.

## Animation (2026-12-08)
Every spawned or baked character finishes its own pose after your animation, so plain Humanoid clips, IK and face clips look
right with nothing extra to set up:
- **Twist bones.** `CharacterRig` (order 32060) turns the 8 arm / leg twist bones (not Humanoid bones, no clip moves them) from
  the limbs' roll every frame. Together with the avatar's twist settings (upper arm / leg 2/3, lower arm / leg 1/3) a forearm roll
  turns the skin in three equal steps (elbow, along the forearm, wrist) instead of pinching the wrist, an arm roll likewise (shoulder,
  along the upper arm, elbow). Don't change the avatar's
  twist settings on its own: `CharacterRig`'s shares go with them.
- **Eyes.** Turn the eyes ONE way: the Humanoid eye bones (look-at IK with eye weight, eye muscle curves, a pose copy) OR the
  `eyeLook*` blend shapes, not both (they add up). `FaceRig` (order 32040) shows a bone turn with the eye-look shapes (eyeballs
  turn about their own centres, lids follow) and puts the bones back; turns past the shapes' range go back on the bone.
- **Face clips.** Animate the renderer at path `Body` with curves `blendShape.<name>` (no mesh prefix: `blendShape.jawOpen`,
  `blendShape.eyeBlinkLeft`, `blendShape.AnimHappy`). The 52 ARKit and the `Anim*` shapes are copied from the Body to the teeth,
  tongue, eyes, brows, lashes and beard each frame. Lip sync (`LipSyncPlayer`, 32050) layers on top.
- **Execution order** if you write the pose late yourself: your pose copy before 32040 (Hollywood's is 32000), then `FaceRig`
  32040, `LipSyncPlayer` 32050, `CharacterRig` 32060, `GarmentPose` 32065 (cloth pose correctives), `HairSway` 32100,
  `HairStrandRenderer` 32120.
- **Culling.** Every skinned part's bounds hold it in any pose its bones can take (`PartBounds`), so the Animator's default
  `CullUpdateTransforms` is safe: an NPC is only skipped when it is really off screen. Use `AlwaysAnimate` for a character that
  must keep its pose off screen (a camera cut target, editor batch renders).
- **Skin weights.** Setup sets every quality level to at least 4 bones per vertex (Unity's Mobile level uses 2: faces and
  fingers tear).
- **Baked prefabs** (BAKE PREFAB) keep `CharacterRig`, `FaceRig`, `GarmentPose` and the cloth pose correctives.

## Memory
- Hair and clothing models load one at a time (2026-12-04). `HairLibrary` entries and `ClothingLibrary` pieces hold the Resources
  paths of a `HairModel` / `ClothingModel` (`Characters/Resources/SlopHair/<Body>/<style>.asset`,
  `Characters/Resources/SlopClothing/<Body>/<garment>.asset`), and a model loads when a character first wears it. Before, loading the
  database loaded every hair model (180 files, ~5.9 GB in memory) and the body prefabs every garment (289 files, ~2.7 GB); now the
  database takes ~1 GB (Unity's allocations, editor). Unity frees a style or garment nobody wears any more at
  `Resources.UnloadUnusedAssets()`. That runs on every scene load; call it yourself after despawning many NPCs.
- The first wear of a model reads it from disk on the main thread (a few tens of ms to ~0.2 s a model): `SlopCharacters.Preload`
  (see Spawn characters) moves that to the background.
- Besides loading, a spawn measures how the clothes sit the first time a character wears a COMBINATION (a top under a jacket,
  trousers under a top, long hair over a top). Since 2026-12-05 these measurements run on every core: ~0.3-0.8 s on the main thread
  for a new combination (editor numbers, models read ahead; it was ~0.5 s to ~34 s, most of it a slow hash in the long-hair fit),
  50-400 ms for one seen before (the last ~50 are kept for the session). The skin hidden under the clothes is measured on worker
  threads in play mode (~1 s a garment; until it arrives the garment's body zones hide the skin), synchronously in `-batchmode`.
- Characters in the same look share what does not depend on them (2026-12-05): everyone in the same long hairstyle over the same top
  and body shapes wears ONE fitted copy of the hair (a silk press is ~90 MB; it was a copy each), and the same strands draw one strand
  mesh (14-18 MB). A character that spawns in a look someone wears, or wore last, skips making them: a woman in a silk press under a
  jacket spawns again in ~0.2 s instead of ~0.36-0.39 s (editor, models read ahead). The last copy nobody wears stays for the next
  character in that look (`HairClothPush.IdleFittedMeshes` = 1, `HairStrandRenderer.IdleRibbons` = 2); `SlopCharacters.ReleaseUnused()`
  lets them go now, with the cached hair fits and strand data: call it on a scene change or when memory runs low, before
  `Resources.UnloadUnusedAssets()`.
- The same holds for clothes worn in layers (2026-12-05): everyone in the same top under the same jacket, the same trousers under the
  same top, or a hoodie under long braids / locs / twists wears ONE copy of that garment (a top under a jacket is ~19 MB; it was a
  copy each), so a woman in a hoodie under a jacket spawns again in ~0.15-0.19 s instead of ~0.2-0.22 s. The last copies nobody wears
  stay (`GarmentCopies.IdleCopies` = 4) until `SlopCharacters.ReleaseUnused()`. Never change a worn mesh in place (a renderer's
  `sharedMesh`, hair or clothes): other characters may wear it; copy it first.
- A chain worn over a top is fitted to the cloth under it on every spawn and every body change (~25-100 ms, editor). Since 2026-12-05
  it keeps its answer: a character in the same chain, tops and body shapes as one fitted before takes it (~5 ms), with the same
  result to the bit (it is compared against every number the fit reads). The answers hold what they were worked out from, at most
  `NecklaceFit.AnswerBudgetBytes` (16 MB, the one used longest ago goes first); `SlopCharacters.ReleaseUnused()` lets them go.
- The hair's strand build (strands mode) also runs its per-card and per-tube work on every core since 2026-12-05: with the two above,
  a woman in card hair, a hoodie under a jacket and a chain spawns again in ~0.06-0.07 s (it was ~0.15-0.19 s; editor, models read
  ahead). It is part of every spawn (it reads the posed hair), so nothing of it is kept between characters.

## Cost (Ryzen Z1 handheld, 1280x800)
Measured before clothing existed (2026-11-24): one full-body man with a 3D beard ~4 ms over an empty scene at 4x MSAA, six
men with 3D beards ~15 ms over it. Clothes add to that. Shoes and jewelry have levels of detail (2026-12-06): `ClothLod` swaps their
meshes by the character's height on screen (shoes below ~480 px, rings / earrings / bracelet not drawn when small), measured every
frame from each Game camera; six men in outfits cost ~1.2 / 1.7 / 2.1 ms less at 6.6 / 12 / 25 m. `ClothLod.Enabled = false` turns it
off, `ClothLod.Scale` above 1 switches sooner. No levels for hair, beards, tops, outerwear or bottoms (only baked prefabs get a
2-level LODGroup: `Slop Creator > Bake Selected Recipe to Prefab`): use baked prefabs or cull far NPCs in a street scene.
