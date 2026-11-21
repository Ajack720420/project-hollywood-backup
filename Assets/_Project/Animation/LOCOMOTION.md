# How characters move

This is the map of the locomotion system as built by the locomotion plan (`LOCOMOTION_ANIMATION_PLAN_2026-11-16.md` in the
project root, whose status section has every phase's numbers). [README.md](README.md) covers the clip packs and the bake.

Everything here is **presentation**. The capsule, its yaw (where the player looks) and every hit check are the host's;
these classes only move bones, and every peer works the pose out for itself from values it already has (the position
stream, the capsule's yaw, the replicated flags, server time and the owner's cosmetic `PresentationFlags` byte). The only
exception is the optional movement weight (phase 6), which is real movement and off by default.

## Order of work in a frame

`SkeletalActionPresentation.LateUpdate` (order 150):

1. `BodyRagdoll` has the body while a ragdoll runs (nothing below happens).
2. `BodyFacing` turns the visual root: the body faces where it travels (`FacingRules`: travel or strafe stance), squares up
   to a swing's target and eases round out of a dodge.
3. `MotionDriver.Apply` poses the 52 pack bones:
   - **base layer**: idle, the forward gaits blended by speed, the side/back blend space (`LocomotionBlend`), crouch, hurt,
     oil-slowed, starts and stops by distance (`DistanceMatchRules`), stepping turns, jumps and landings (`AirMotionRules`),
     vaults, swimming, seats, the 360 Deal, dodges, knockdowns, death;
   - **layers**: carry and cart, hand interactions, swings and throws on a soft waist mask (`MotionRigBinding.upperWeight`),
     flinches added on top;
   - **post passes**: Diddy's arm fix, the orientation warp (hips toward the travel, spine back), then `FinishPose`, where
     `PoseInertializer` smooths every switch of the drawn pose.
4. `FootGrounding` puts the feet on the ground (`GroundingRules`): height spring, foot placement, pelvis drop, foot lock
   from the baked contact windows.
5. `VaultHands` puts the hands on top of what is vaulted.

Later presenters add to the result: carry (160), head look with the chest's share (170), door brace (188), hit-stop (195),
held items (200 and up).

## Clips and packs

- One pack per rig in `Resources/Motion`, baked by `MotionBakeAll` (Tools/UnityJob `loco-chain.sh method-gui:ProjectHollywood.Editor.MotionBakeAll.Run`).
  Format 4: 16-bit rotations, one key for a bone that stands still, foot contact windows (`MotionContacts`), and root curves
  (travel and turn) for start, stop and turn clips. Formats 1 to 3 still load.
- Every walk, run, sprint, crouch, hurt and oiled loop starts on the left foot's plant, so clips can be blended at one
  shared share of their cycle.
- `mirror` and `from` in the manifest make a left-hand clip from a right-hand one (`run_ba` is `run_bb` mirrored).
- Diddy's own idle, walk, run and axe swing are baked into his pack (`k_idle`, `k_walk`, `k_run`, `k_axe`). His legacy
  `Animation` player keeps running underneath: his idle moves twist bones the pack cannot carry, and its `OnEnable` puts his
  full skin weights on.

## Everyone else

- The crowd (`AmbientNpc`) and Diddy on the menu stage (`MainMenuStage`) smooth their clip switches with `PoseSmoother`,
  the players' inertialization; a third clip mid-switch no longer pops.
- The pre-match cutscene puppets (`CutscenePuppet`) keep their authored cue-to-cue blends: their pose is a pure function of
  the scene time, which the cutscene tools evaluate at any moment.
- The survivor selection stage blends by continuous weights and needs no switch smoothing.

## Footsteps

`StealthAudioDirector` decides steps by distance (`StealthStepCadence`). For a character in view within 20 m, a foot
landing (`MotionDriver.TouchdownFrame`, from the clip's contact windows) takes the step early when the distance owes it
within 0.12 s, so the sound comes with the foot. A stride taken early is not owed again, so hearing ranges and the number
of steps stay as they were.

## Phones

`FootGrounding` does full detail for the local player only on a phone (and with `PH_EMULATE_PHONE=1` in the editor); other
characters get the height spring only. Far extras pose every second or fourth frame (`AmbientNpc`), and `PoseSmoother` is
told so.

## Movement weight (phase 6, off)

`GameConfig.moveAccelerationSeconds` and `moveBrakingSeconds` (both 0 as shipped) give the capsule a push to full speed and
a brake. It is prediction state (`MovementSnapshot.planar`, protocol `PH-NGO-GAMEPLAY-16`), so host and clients must agree:
change it in GameConfig, not per machine. `PH_WEIGHT="0.15,0.12"` overrides it for one-process runs only. A small AI bench
lost Diddy more matches with it on; it is a balance decision.

## Measuring

- **The gym**: `Editor/LocomotionGym.cs`, explicit test `LocomotionGymCourse`. Run it detached:
  `powershell -File Tools/UnityJob/start.ps1 loco-chain.sh <label> gym` (`gym-novideo`, `gym-only:a,b`, `gym-phone`).
  Numbers per segment in `Recordings/Locomotion_2026-11/<label>/metrics.tsv`, strips, a clip, and footstep counts in `run.txt`.
- **Foot drift**: `python -I Tools/UnityJob/gym-drift.py <label> [<label>...]` (the gym's `slide_share` misreads walks).
- **Tuning**: `Tools/UnityJob/gym-sweep.py` runs a setting across values in one Unity process.
- **Headless rules**: `PoseInertializerTests`, `LocomotionBlendTests`, `MotionPackFormatTests`, `FootfallSyncTests` and the
  rules fixtures for facing, grounding, distance matching and movement weight.
- **Play tests**: `MotionDriverFollowsReplicatedGameplayState`, `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips`,
  `MotionPackTests`, `CrouchMotionTests`.
- **Comparison switches** for footage: `PH_FACING=look` (the body always faces the look, as before phase 2),
  `PH_VAULTHANDS=off`.

## Known gaps

- The stand-in `Survivor` pack cannot be rebaked (`OriginalSurvivor.phmesh` does not load, even in a windowed editor); only
  the ambient stand-in rig uses it.
- No crouch-down / stand-up clips and no idle variety (phase 4 leftovers); no pivot clip for reversals with weight on.
- Phone costs are measured on the PC with the phone profile, not on a device.
