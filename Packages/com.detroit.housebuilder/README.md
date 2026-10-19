# Detroit House Builder (Unity plugin) v0.5.0

This plugin generates complete Detroit residential properties: the house, yards, driveway, detached garage, fences and gates, sidewalk, landscaping and utilities. House styles:
* ranches;
* side- and front-gable brick bungalows and Craftsman frame bungalows;
* foursquares, brick-and-siding two-stories and colonials;
* two-flats (up-and-down duplexes) and worker's cottages.

Every mesh and texture comes from the kit in `Kit/`, which was modeled in Blender.

## Install into any Unity 6 project

1. Copy this whole `com.detroit.housebuilder` folder into your project's `Packages` folder: `<YourProject>/Packages/com.detroit.housebuilder`.
2. Open or refocus the project in Unity. The plugin compiles and imports its kit, which takes a few minutes the first time.

It works with the Universal (URP), HDRP and Built-in render pipelines. On first use it builds its materials for the active pipeline into `Assets/DetroitHouseBuilder/Generated/`.

## Make a house

1. **Tools › Detroit House Builder › Builder Window**, or press `Ctrl+Shift+H`.
2. Click **New**. A property appears at the Scene view's pivot.
3. In **HOUSE › House Type**:
   * *Mixed* (the default) picks a style that suits the lot;
   * the other types pick a family: Detroit Ranch, Brick Bungalow, Frame Bungalow, Two-Story, Duplex or Cottage;
   * **Style** pins one exact style.
   * You can also start from a **Preset** under PROPERTY (for example "Foursquare", "Two-flat (double-decker)" or "Craftsman frame bungalow").
4. Use **RANDOMIZE** for a new seed, or **GENERATE** to rebuild with the current settings.
   * `<` / `>` step through your seed history. **Star** saves a favorite.
   * **LOCKS** keep parts, such as the house, while everything else re-rolls.
5. **Bake to Prefab** (under TOOLS) saves a static, lightmap-ready copy for your game.

| Shortcut | Action |
|---|---|
| `Ctrl+Shift+H` | Builder window |
| `Shift+Alt+G` / `Shift+Alt+R` | Generate / Randomize the selected properties |
| `Shift+Alt+←` / `→` | Previous / next seed |
| `Shift+Alt+D` | Duplicate with a new seed (next lot over) |
| `Shift+Alt+S` | Star (favorite) |

If houses show up pink or empty, run **Tools › Detroit House Builder › Rebuild Kit Catalog**, then **Rebuild Material Library** (or **TOOLS › Setup Kit** in the window).

For the look in the screenshots (URP): add **Screen Space Ambient Occlusion** to your URP renderer (intensity about 1.1, radius about 0.45) and use ACES tonemapping.
