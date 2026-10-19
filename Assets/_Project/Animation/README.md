# Baked character motion

Locomotion, reactions and combat poses for the hunter and survivor rigs come from a
curated set of clips in `Source/` (UE5 "Quinn" skeleton, from the Mixamo library). They are
retargeted offline onto both rigs and shipped as two small binary packs:

    Assets/_Project/Resources/Motion/HunterPack.bytes
    Assets/_Project/Resources/Motion/SurvivorPack.bytes

At runtime `Scripts/Motion/MotionDriver.cs` poses the characters from the packs. It is
presentation only: it reads replicated state and moves bones. It never moves the controller and
cannot cause damage. If a pack is missing the game falls back to the original recovered/procedural
animation, so nothing breaks.

## What plays when

| Situation | Clip(s) |
|---|---|
| Standing | `idle` (hunter keeps the original killer idle) |
| Moving, any direction | 8-way `run_*` (jog) with phase sync, `walk_f` at low speed, `sprint_f` above ~4.3 m/s |
| Hunter moving forward | original recovered walk/run (unchanged); baked clips take over for strafe/backpedal |
| Crouching | `idle_crouch`, `crouch_f/b/l/r` |
| Survivor at or under 50% health | `idle_injured`, `injured_walk`, `injured_run` |
| Oil-slowed | `idle_drunk`, `drunk_walk` |
| Stunned | `idle_stun` (a reeling stagger) |
| Airborne | `jump` take-off, `air` loop, `land` |
| Vault | `vault` (driven by the replicated `VaultPresentation` flag) |
| Dragged by the oil gun | `oil_slide` |
| Confirmed hit | `hit_a..d` (upper body, variant picked from the replicated hit time) |
| Bat swing / bottle throw / oil-gun recoil | `bat_swing` / `throw` / `fire` (upper body, timed to `CombatTimeline`) |
| Elimination | `death_back/fwd/left/right`, chosen by where the nearest hunter stands |
| Opening or closing a door / closet door, or the hunter searching a hiding spot | `interact_door` (upper body) |
| Picking up an item, gadget or receipt; the hunter shredding a receipt | `interact_pickup` (upper body) |
| Using a medkit | `interact_heal` (upper body) |
| The hunter's shout | `interact_shout` (upper body) |
| Leaking a receipt at the payphone | `interact_phone` (upper body, loops while the upload runs) |

Playback speed is matched to real movement speed using each clip's measured travel speed.

### Hand interactions

Interactions are announced by the server through the replicated `NetworkPlayerCharacter.Interaction`
state (`Scripts/Gameplay/InteractionPresentation.cs`): a kind, a sequence number, a start time and a
duration. It never blocks attacks or movement. Call `PresentInteractionServer(InteractionKind.X)` from
any server-side code that should be animated; the existing hooks are `DoorInteractable`,
`BuiltInClosetDoor`, `HidingSpotInteractable` (hunter search), `TryCollectItemServer`,
`PerformHealServer`, `PerformShoutServer`, and the gadget and receipt grabs in `MatchStateNetwork`.
To add a new one: add an `InteractionKind` and a duration in `InteractionTimeline`, add a clip
to the manifest, and map the kind to the clip key in `MotionDriver.InteractionClipKey`.

## Re-baking

Tools > Project Hollywood > Bake Motion Packs (or in batch mode:
`-executeMethod ProjectHollywood.Editor.MotionBake.Bake`). The manifest is
`motion_manifest.json`; each entry names a file in `Source/<key>.fbx` and sets:

- `loop`: loop the clip; loops that do not close are cross-faded closed automatically
- `rootMode`: `loop` (remove travel, keep sway), `inplace` (remove travel), `keep` (keep travel, e.g. falls)
- `yMode`: `keep`, `flat` (no hip height change), `rel` (remove the height path, for jumps)
- `trimStart` / `trimEnd`: seconds of the source clip to keep
- `contact`: key moment in seconds after trimming (0 = detect from peak hand speed)

To add a clip: drop an FBX that uses the same skeleton into `Source/`, add a manifest entry,
bake, then reference the new key from `MotionDriver`.

## Reviewing

- `MotionPreview` renders a clip on the real rig with the source skeleton overlaid
  (`-executeMethod ProjectHollywood.Editor.MotionPreview.RunFromCommandLine -previewSpec "Survivor:vault:6" -previewOut <dir>`).
- `MotionBrowse` draws stick-figure sheets of candidate source FBXs before they are chosen.
- The opt-in test `MotionContactSheetsFromTheRealGame` screenshots the actual in-game characters
  in each state (set `MOTION_CAPTURE_DIR`, default `Logs/MotionCaptures`).
- `MotionPackTests` and `MotionDriverFollowsReplicatedGameplayState` guard the packs and the driver.

## Notes

- The `Source/` FBXs (about 65 MB) are only needed to re-bake; the game itself uses the packs.
  They can be deleted if you do not plan to re-bake.
- These clips come from the Mixamo library. Check Adobe's Mixamo terms before redistributing
  the raw files outside the game.
