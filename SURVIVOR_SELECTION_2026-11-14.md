# Dedicated survivor selection

Implemented the Spotlight direction with a short VIP entrance in the Unity project.

## Player experience

- Solo setup's CHARACTER and the lobby's CHANGE CHARACTER open a dedicated full-screen selection view.
- Main-menu STATS > CHARACTERS opens the same picker. The in-match character list remains read-only.
- The screen uses the actual CC4 survivor roster, live retargeted idle/walk/gesture animation, a neon two-tier club stage, velvet ropes, speakers, and a disco ball.
- A short step-in and camera push accompany a new preview. Drag/swipe or the right stick rotates the model; scroll or right-stick vertical movement adjusts zoom. Buttons provide rotation and idle/pose previews.
- Portraits are rendered from the actual models. Controller shoulders browse the entire roster, including locked survivors. Directional navigation across portrait cards previews them immediately.
- Locked previews show the existing unlock requirement and real saved progress, and cannot be confirmed.
- Browsing never changes the saved pick. LOCK IN saves an unlocked survivor, shows a brief confirmation, then returns to the originating menu. Back cancels and restores focus without also closing that menu.
- Lobby confirmation uses the existing character request RPC and host assignment rules. If the host starts the match while the picker is open, the picker dismisses.
- The motion toggle holds a still model and freezes this preview's LED wall, floor, and disco-ball effects as well as the entrance/camera movement. This preference is saved between visits.
- Portrait cards have a visible focus frame and saved-pick/lock badges. Reselecting the current survivor preserves the current view instead of replaying the reveal. RESET restores the default view, and idle/pose controls show the active mode.
- The menu retains the existing typeface, dark panels, cream text, coral actions, gold status highlights, and pink/teal club lighting.

## Implementation

- `SurvivorSelectionUI` owns the selection state, modal input, roster, unlock display, and confirmation.
- `SurvivorSelectionStage` renders the visual-only prefab into a live texture using an isolated preview layer and owned camera/lights. It never spawns a network player or changes global scene lighting. Preview textures and materials are released when closing.
- `SurvivorSelectionOrbit` handles drag/swipe and scroll on the clear model area.
- `GameConfig.survivorPreviewPrefab` references the existing CC4 survivor visual, so it is included in builds.
- `PlayerProgress.SelectSurvivor` is the explicit unlock-checked save operation.
- Main-menu, player-menu, and lobby HUD input respect the modal and its closing frame. The underlying main-menu camera is suspended while previewing and restored afterward.
- Existing source changes elsewhere in the working tree were preserved.

## Verification

- Local game and editor compilation: zero errors.
- Latest Unity EditMode run with rendering enabled: 5 passed, 0 failed:
  - Actual model roster and retargeted motion-pack binding.
  - Browse, live animation, locked previews, cancel, focus restoration, still pose, explicit save, controller shoulder navigation, and controller Back.
  - Confirmed choice reaches the networked player, takes priority over a bot's choice, and remains locked during a running match.
  - Confirmed choice reaches an offline solo match against AI.
  - Added regression coverage for unlock catch-up while opening, repeat selection, pointer ownership, invalid input values, maximum zoom, frozen preview materials, rapid reopening/camera ownership, missing preview assets, and double confirmation.
- Focused unlock, controller mapping, mobile menu, and navigation rules: 46 passed, 0 failed.
- Broader headless suite: 1,099 passed, 4 skipped, 1 unrelated failure in `PlaytestReadinessTests.AStrongCardStartsOnHighAtTheScreensOwnSizeAndTheDevLaptopKeepsTheOldDefault`. The graphics-default rule returns 1366x768 for that display while the test expects 1280x720; graphics-default behavior was not changed for this work.
- Latest verified screenshots from Unity are in `Recordings/SurvivorSelectionPolish_2026-11-14/`: retail selection, locked Nia preview, shopper selection, polished focus, wide layout, and portrait layout. Earlier captures remain in `Recordings/SurvivorSelection_2026-11-14/`.
- Windows rendering and controller input were exercised. Touch drag and compact layouts are implemented; physical phone performance was not measured.

This updates the Unity project; it does not replace any previously built executable.

## Polish and debugging follow-up

- Made the background lighting quieter, added a soft contact shadow to ground the survivor, and improved face lighting and portrait framing.
- Added a short fade for identity changes, clear portrait focus outlines, status badges, active idle/pose states, and a reset-view control.
- Fixed repeat selections resetting the camera/pose and replaying the entrance.
- Fixed camera framing at maximum zoom so the head stays below the header and feet stay above the controls.
- Fixed deferred cleanup from a closing picker re-enabling the background camera behind a newly opened picker. Closing now stops its preview camera immediately and restores the background only once.
- Fixed a possible refresh before UI construction when loading stats earns a survivor unlock. Unlock notifications are subscribed after construction succeeds.
- Disabled all controls during confirmation, kept the callback single-use, and prevented drag/scroll changes while committing.
- Made a drag belong to one pointer, bounded scroll input, and rejected non-finite rotation/zoom values.
- Rebuilt controller navigation after layout and interactability changes, including portrait-to-landscape transitions.
- Added safe cleanup if construction fails and preserved a usable Back action when preview assets are missing.
- Limited preview texture height for tall windows while preserving aspect ratio. Avoided rebuilding footer text and pose-mode colors every frame.
- The shared stage shader defaults to its existing animated behavior; its freeze control is per material and is applied only to this preview's generated materials.
