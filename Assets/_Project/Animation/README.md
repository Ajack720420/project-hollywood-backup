# Baked character motion

Locomotion, reactions and combat poses for the hunter and survivor rigs come from a
curated set of clips in `Source/` (UE5 "Quinn" skeleton, from the Mixamo library). They are
retargeted offline onto every rig and shipped as one binary pack a rig (Diddy's, the stand-in
survivor's, and one for each CC4 character):

    Assets/_Project/Resources/Motion/HunterPack.bytes
    Assets/_Project/Resources/Motion/CC4<Character>Pack.bytes

How the clips become movement (facing, blending, feet on the ground, starts and stops, jumps,
footsteps) is in [LOCOMOTION.md](LOCOMOTION.md).

At runtime `Scripts/Motion/MotionDriver.cs` poses the characters from the packs. It is
presentation only: it reads replicated state and moves bones. It never moves the controller and
cannot cause damage. If a pack is missing the game falls back to the original recovered/procedural
animation, so nothing breaks.

## What plays when

| Situation | Clip(s) |
|---|---|
| Standing | `idle`; Diddy his own `k_idle` |
| Moving | forward: `walk_f` / `run_f` / `sprint_f` by speed, the body facing where it goes; sideways and backwards: the walk and jog clips of the two nearest directions blended (`LocomotionBlend`); Diddy forward: his own `k_walk` / `k_run` |
| Setting off, stopping, turning on the spot | start, stop and turn clips played by distance and turn (`DistanceMatchRules`, root curves) |
| Crouching | `idle_crouch`, `crouch_f/b/l/r` (natural, lowered hands; see below) |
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
| Emote / round-end celebration | `emote_*`, `react_disappointed` (full body; the host ends them on movement) |
| Fresh coat of oil (stagger) | first 0.85 s of `oil_stumble_back` (full body standing, upper body moving) |
| Oil knockdown | `oil_slip` (puddle) or `oil_stumble_back` (second splash), cross-faded into `oil_get_up` over the "down" window |
| Seated | `seat_enter`, `seat_idle`, `seat_drink`, `seat_exit`; the pelvis is fitted onto the seat's authored point |
| Standing soda | `interact_heal` (upper body, cup in the left hand) |
| Carrying a carton | `store_carry` (upper body over locomotion) |
| Pushing the cart | `store_push_enter` / `store_push_loop` / `store_push_exit` (upper body over walking legs) |
| Shelf search / pocket pat | `store_search_high` (full body) / `store_search_pockets` (upper body) |
| Dodge | `dodge_forward` (dive roll), `dodge_left` / `dodge_right` (standing evades) |
| Fear / disappointment | `react_fear`, `react_disappointed` (full body standing, upper body moving) |
| In the estate pool (`SwimWater`) | `swim_idle` (treading water) / `swim` (strokes, levelled and sunk to the waterline by `MotionDriver.SinkIntoWater`; see `Gameplay/SwimRules.cs`) |
| Ambient staff and customers | `ambient_talk`, `ambient_phone`, `ambient_seated_talk`, `idle`, `react_fear` (AmbientNpc) |

Playback speed is matched to real movement speed using each clip's measured travel speed. The mechanics driven by
these clips, their controls and host rules are described in [ANIMATION_MECHANICS.md](ANIMATION_MECHANICS.md); trims,
root/height policy and pairings were chosen from `MechanicMotionReview` measurements
(`Recordings/MechanicAnimationBake_2026-10-20/analysis`, target-rig sheets in `target_sheets/`).

### Crouch motion

The original crouch idle and forward walk held the arms up and out, resembling an aiming or spellcasting gesture.
The current set uses Mixamo's `crouch_walk_forward_1` and matching `crouch_walk_strafe_left/right` clips from the
Mix Engine animation bank. The backward walk reverses the forward cycle. The idle holds a balanced moment of the same
forward cycle, so starting and stopping doesn't switch to an unrelated kneel. Only the arms are drawn from the existing
relaxed idle/walk clips; crouch legs, torso and head stay from the crouch sources. The four moving clips use the ground
height policy, and their root travel is removed so the controller remains in charge of movement.

`Tools > Project Hollywood > Rebake Crouch Motion` updates only these five clips on the hunter, original survivor,
and six CC4 rigs. It preserves the rest of each pack. `CrouchMotionTests` checks the crouch and hand positions on all
eight rigs across each cycle.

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
`-executeMethod ProjectHollywood.Editor.MotionBake.Bake`). That bakes only the hunter and the stand-in survivor;
`-executeMethod ProjectHollywood.Editor.MotionBakeAll.Run` re-bakes every pack in `Resources/Motion` (each matched to its rig
by name, report in `Recordings/Locomotion_2026-11/bake-all/`), which a change to the bake itself needs. The manifest is
`motion_manifest.json`; each entry names a file in `Source/<key>.fbx` and sets:

- `loop`: loop the clip. A sampled loop usually ends a frame or two short of its first pose, so the step across the loop
  point is two or three times any other step. The bake measures that against the clip's median step: a normal wrap is left
  alone, a gap of up to about four steps is filled with the missing frames (slerped, `loopFill(+Nf ...)` in the bake log;
  the cycle keeps the source's length and speed), and only clips that are not loops at all (a one-shot used as a loop)
  are cross-faded closed. The cross-fade used to be applied to every walk and run: it cut a third off each cycle, blended
  two different strides and ran the legs 1.3-1.5x too fast, so the jog looked hurt (fixed 18 Nov 2026)
- `rootMode`: `loop` (remove travel, keep sway), `inplace` (remove travel), `keep` (keep travel, e.g. falls)
- `yMode`: `keep`, `flat` (no hip height change), `rel` (remove the height path, for jumps), `ground` (keep the height path
  but lift frames where a limb would sink below the floor; rolls and falls recorded on a mat or a slope)
- `faceForward`: turn the clip so its mean hip facing is +Z (the seated sip's actor turns round to sit)
- `trimStart` / `trimEnd`: seconds of the source clip to keep
- `contact`: key moment in seconds after trimming (0 = detect from peak hand speed)
- `reverse`: sample a loop backwards (including its root travel and arm phase)
- `holdPose` / `poseTime`: hold a source pose at a time in seconds for a three-second idle loop
- `upperBodySource`: copy only the named clip's arms at matched phase, keeping the current clip's torso and legs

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
