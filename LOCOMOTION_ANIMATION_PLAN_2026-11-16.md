# Locomotion and movement animation — upgrade plan

Written 2026-11-16 by a planning session (Fable). This file is the whole hand-off: a fresh session can start from it. The status section below says what has been built since.

## Status

**2026-11-18:** the bake's loop closing no longer cuts a third off every gait cycle (`MotionBake` loopFill, all packs rebaked with `MotionBakeAll`). The gym (`Editor/LocomotionGym.cs`, `Tools/UnityJob/loco-chain.sh`) exists, so the phase 0 meters are there; pack format 2 is done (2026-11-20 below), the roster is a test, not a tool.

**2026-11-20 (phase 0, mostly done):** the gym, the meters and a baseline exist (see 2026-11-18 above; `Editor/LocomotionGym.cs` was written by the phase 0 session, `loco-chain.sh` gained a `raw:` step for any NUnit filter). Pack format 2 (`PHMOTN02`) is in `Motion/MotionPack.cs`: four 16-bit numbers a rotation and one key for a bone that stands still. It reads format 1 too, and `ToBytes(1)` still writes it. All 37 shipped packs were converted in place: 163 MB -> 66 MB, worst rounding 0.09 degrees (measured converting the packs; the still-bone test was loosened then and is tight now, so a rebake will do better). Any rebake writes format 2 by itself. Headless `MotionPackFormatTests` (6 tests: round trip, still bones, format 1 reads back exactly, rubbish refused, every shipped pack loads in format 2 and every full pack has the locomotion set) pass; `MotionPackTests`, `MotionDriverFollowsReplicatedGameplayState` and 8 of 9 `CrouchMotionTests` pass on the converted packs. The failing `CrouchClips("Survivor")` is the old batch-mode `OriginalSurvivor.phmesh` load failure. The headless shim gained `Quaternion.Dot/Angle/Slerp` and `TextAsset`. **Still open from phase 0:** foot contact windows, the left-foot phase offset and the `mirror` manifest option in the bake (no consumer until phase 3), the `full`/`npc` profile split (the roster test treats `HunterMenuDance` and `Zombie` as the two one-job packs), and the stand-in `Survivor` pack, which still cannot be rebaked in batch. The v1 copies of today's packs were not kept (the folder meant for them was overwritten by a mistaken run); `packs-before` holds the pre-loop-fix packs, and `MotionBakeAll` regenerates everything.

**2026-11-20, later (phase 0 done):** the bake now measures foot contact windows (`Motion/MotionContacts.cs`: the toe joint within 2.5 cm of its lowest, two frames or more, or one frame when a foot has no longer plant, as in the sprint), turns every walk, run, sprint, crouch, hurt and oiled loop to start on the left foot's plant, and has two new manifest options: `mirror` (left for right, reflected about the body's middle) and `from` (bake from another entry's source file). Contacts are stored in pack format 3 (`PHMOTN03`, format 2 plus the windows); formats 1 and 2 still load. All 34 bakeable packs were rebaked in format 3 (`MotionBakeAll`, now also runnable windowed with the `loco-chain.sh` `method-gui:` step). `Survivor` still fails ("Missing rig model": `OriginalSurvivor.phmesh` does not load even in a windowed editor, so not a batch-only problem), and `HunterMenuDance` and `Zombie` stay format 2 without contacts. Mirror check (`Editor/MotionBakeChecks.MirrorCheck`, `Recordings/Locomotion_2026-11/mirror-check.txt`): the mirrored jog right travels right at +3.16 m/s, and the mirrored walk's foot timing is the original's with the sides swapped. No shipped clip uses `mirror` yet. Gym `final-1119` -> `contacts2` (all 52 segments): frames over 12 degrees 157 -> 149, over 20 degrees 4 -> 4, worst 21 -> 21 degrees, slide share .307 -> .305, pose cost .062 -> .067 ms a character (noise: contacts are not read at run time yet). A 28 degree crouch "pop" in the first run was the meter reading across the segment's teleport, so the gym now forgets pose history over a teleport. Unity tests on the rebaked packs: `MotionPackTests`, `MotionDriverFollowsReplicatedGameplayState`, `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` and 7 of 8 crouch cases pass; the old `CrouchClips("Survivor")` failure remains. With this, phase 0 is done except the `full`/`npc` profile split (the roster test treats `HunterMenuDance` and `Zombie` as the one-job packs) and the stand-in `Survivor` pack.

**2026-11-20, evening (phase 1, most of it).** Built over two sessions (the first ran out of usage after launching its last check). Not committed.

- **Blend space for sideways and backwards** (`Motion/LocomotionBlend.cs`, pure; headless `LocomotionBlendTests`). The jog clips of the two nearest directions (`run_r` 90°, `run_ba` 135°, `run_b` 180°, `run_bb` 225°, `run_l` 270°) and the walk clips (`walk_r`, `walk_b`, `walk_l`, finally used) are sampled at one shared share of the cycle; every gait loop starts on the left plant since the phase 0 bake. Code: `MotionDriver.SideMix` / `SampleMix`, with `MixDescription` for tests. The speed and angle the blend reads are smoothed at 4/s (`BlendFollow`). The 50 Hz capsule makes the frame-to-frame speed flutter, and the first try shook between walk and jog (91 frames over 20°). `run_ba` is now `run_bb` mirrored (`from` + `mirror`). A mirrored `run_r` was tried and dropped (pops up to 40°).
- **Walk and jog mix only in a narrow band.** The walk plays alone up to 1.25× its own speed (`LocomotionBlend.WalkAloneUpTo`) and the jog alone from 0.6× its own (`JogAloneFrom`), with a smoothstep between. Why: the side walks keep each foot down about two thirds of the cycle and the jogs about a quarter, so an even mix left one clip's foot planted while the other's swung. Spreading the mix over the whole range between the two speeds made the slow strafe's planted feet drift three times as much (.16 -> .47). With the band it is .22.
- **Soft masks and additive flinches.** Upper-body clips take `spine_01/02/03` by .3/.6/.85 (`MotionRigBinding.upperWeight`, `Apply(rotations, weight, mask)`). Flinches are additive (`ApplyAdditive`, the clip's change from its first frame), so a hit bends the run instead of replacing it.
- **Diddy's own idle, walk and run are in his pack**: `k_idle`, `k_walk` (2.16 m/s) and `k_run` (5.25 m/s), sampled from the recovered clips by `MotionBake` (part of `MotionBakeAll`). The driver plays them (walk/run switch at 3.5 m/s ± 0.3) with the orientation warp. `PH_LOCOMOTION=legacy` brings back the old player. The legacy `Animation` component keeps running underneath, for two reasons: his idle moves 13 twist and IK bones the pack cannot carry (`Editor/MotionBakeChecks.DiddyClipBones`, `Recordings/Locomotion_2026-11/diddy-bones.txt`), and its `OnEnable` puts on his full skin weights (`RecoveredHunterWeights`). Do not switch it off. `MotionDriverFollowsReplicatedGameplayState` now expects `k_idle` / `k_walk` (or `legacy` under the switch).
- **Numbers.**
  - Full gym `contacts2` -> `phase1b` (before the band fix): pops over 12° 149 -> 141, over 20° 4 -> 6, worst 21° -> 21°. Diddy's idle went from 8 frames over 12° to 0, his stairs walk from 8 to 1. Pose cost .067 -> .079 ms a character.
  - Planted-foot drift (`python -I Tools/UnityJob/gym-drift.py <label> [<label>...] [--only a,b]`), measured as each foot's mean speed over its slowest fifth of frames, as a share of body speed. The gym's own `slide_share` judges a plant by foot height and cannot tell a low walking swing from a plant, so it reads 0.7-1.0 on every walk. `contacts2` -> `blend2-only`: slow strafe right (1.5 m/s) .16 -> .22; slow back .15 -> .15; Diddy walking right .15 -> .15 and back .15 -> .17; `k_walk` .10 against the legacy walk's .08.
  - New creep segments (stick at 12%, 0.72 m/s) play `walk_r` / `walk_b` at 1.08× / 0.80×, drift .15 / .12. The old code played the jog at its 0.55× floor there, with the legs about twice too fast.
- **Diddy side by side** (old player on the left, his pack clips on the right, half speed, all 13 Diddy segments): `Recordings/Locomotion_2026-11/diddy_old_vs_new_2026-11-20.mp4`. Waiting for the user's eye.
- **Tests.** Headless `LocomotionBlendTests`, `MotionPackFormatTests` and `PoseInertializerTests`: 27 pass, run from a scratch csproj because the shared one is broken by other sessions' files. Unity: `MotionPackTests`, `MotionDriverFollowsReplicatedGameplayState` and `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` pass, and `CrouchMotionTests` 7 of 8 pass (the old `Survivor` case).
- **Phase 1's "done when" is not met yet.** Pops are not zero, and the rate still reaches 1.75× at 6 m/s sideways and backwards. Both come from the jogs at full speed, which phase 2's travel stance and sprint strafes fix. Keep an eye on `d_sprint_reverse`: `blend2-only` had 2 frames over 20° in Diddy's `k_run` reversal, where `phase1b` had none.

**2026-11-20, night (phase 1 finished apart from the meters phase 2 owns).** The user approved Diddy's side-by-side ("looks right").

- **Diddy's axe swing is in his pack** as `k_axe`: his recovered `AS_Attack_PrimaryA`, 1.71 s, a one-shot whose strike is frame 13 of 29.79 fps (`MotionBake.DiddyAxeContact`). The driver's action layer plays it timed to `CombatTimeline.AxeContact` / `AxeDuration`, the same mapping the old path used. `SkeletalActionPresentation` no longer samples the recovered clip over his whole skeleton when the driver has `k_axe`. That old path is still the fallback and what `PH_LOCOMOTION=legacy` shows. `MotionDriver.ActionLayerKey` reports the drawn swing clip, and `AxeAimAssistLandsAndADodgeThroughTheSwingEvadesIt` now asserts it is `k_axe` in a real match.
  - **Full waist for the axe.** The axe takes the whole trunk (`MotionRigBinding.upperFull`, 1 from `spine_01` up). With the soft waist the lunge's wind-up stood upright and read weaker than the old one. Guests' swings and flinches keep the soft waist.
  - **The arm fix stands back during the swing.** `RelaxHunterArms` fades out by the swing's weight. The old sample came after it, so it never touched the swing. Applied to the swing, it snapped on as the arm dropped through the follow-through: 67-70° jumps at 0.47 s.
  - **Gym:** new segments `d_axe_standing`, `d_axe_walking` and `d_axe_walk_diagonal` (two swings each, `GymSegment.swingAt`). Old path `axe-legacy` -> new path `axe2-only`: frames over 12° 41/39/36 -> 32/35/33, over 20° 18/18/18 -> 16/15/14, worst 75°/76°/73° -> 58°/58°/58° (the strike itself; a swing that fast always trips the meter). Side by side: `Recordings/Locomotion_2026-11/diddy_axe_old_vs_new_2026-11-20.mp4`.
- **`RelaxHunterArms` stays.** It also pulls in his elbows on the baked strafes, door pushes and the shout, not only on his own walk and run. Removing it would need those clips' arms fixed at bake time on his rig, so it is not worth doing for now.
- **`PoseBuffer` (one bone write a frame) is deferred to phase 3.** The pose costs about .08 ms a character on the dev PC, inside the .10 ms budget. The foot grounding pass in phase 3 needs a final pose in arrays anyway, so the refactor belongs there.
- **Tests:** `MotionPackTests`, `MotionDriverFollowsReplicatedGameplayState` and the axe play test passed with `k_axe` (before the waist and arm-fix tweak). The axe play test then failed once, at its third swing: "the swing started" was false, the run took 92 s against 49 s, and there were no errors in the log. The tweak only changes drawing. The melee cooldown counts down on physics steps, so a loaded editor whose physics falls behind can leave it running past the test's fixed 0.25 s wait. Re-run twice on the same code, each in its own Unity process (`jobs/axe3`), it passed both times (98 s and 177 s), so it is a timing flake under load.
- **What phase 2 starts from:** the gym's remaining pops and the 1.75× rates are the full-speed sideways and backwards jogs. Both need the travel stance and sprint strafes, so phase 1's last two meters close with phase 2.

**2026-11-20, late night (phase 2, mostly built; stopped by a full disk).** The user said "Yes, Phase 2". Not committed.

- **Facing.** `Gameplay/FacingRules.cs` (pure; headless `FacingRulesTests`, 6 pass) and `Motion/BodyFacing.cs`, which takes over `SkeletalActionPresentation.TurnBody` (deleted).
  - **Limits.** Guests 180°, Diddy 120°, flashlight on 90°, and 0° (square up) while aiming, locked on, in any action plus 0.45 s, pushing a cart or carrying a carton. 20° of hysteresis.
  - **Turn rates.** 720/540/360°/s by gait, through a critically damped spring (0.09 s). Standing realigns at 330°/s.
  - **Standing.** The body holds for 0.45 s after a stop, then turns back if it is more than 8° off. After that it turns only when the look is more than 70° off, and stops within 3° (`RealignDone`).
  - **Stand-down states** (swimming, seated, scooter, vehicle, carried, downed, vaulting, hidden, full-body clips) face the capsule. Swings still square up to the target, and dodges still ease round, as `TurnBody` did.
  - **Reading the travel.** The driver reads the travel against the drawn body (`MotionDriver.BodyYawOffset`). In the travel stance the forward gait plays whichever way the player moves.
  - **Dev switch.** `PH_FACING=look` forces the old style, and the `loco-chain.sh` step `gym-look-only:` films it.
- **Chest, head, lean.**
  - The spine turns back toward the look by up to 35° (`ChestShare`, spine_01/02/03 .3/.35/.35), fading out toward straight behind, where +35 and -35 meet.
  - `HeadLookPresenter`: a character with nothing to watch and a drawn body more than 15° off looks along its capsule's facing, so other players' heads follow their look. The head keeps to one shoulder while the look is behind (`FacingRules.ShoulderSide`, kept beyond 110°). Its aim sweeps at no more than 420°/s, so it never jumps sides.
  - Lean is rolled into turns (half the physical angle, up to 8° jogging and 12° sprinting) and pitched into speeding up or braking (up to 6°). It sits on the pelvis, with half taken back at spine_02, through a 0.12 s spring (`MotionDriver.LeanDegrees`).
- **Network.** `NetworkPlayerCharacter.PresentationFlags` (new file `NetworkPlayerCharacter.Presentation.cs`) is owner-written: bit 0 aiming (`HangoutAiming`, which covers match pad focus), bit 1 locked on. `ShownAiming` / `ShownLockedOn` read the owner's own value locally and the flag elsewhere. Protocol `PH-NGO-GAMEPLAY-14`. Only the local `local_check` compile and the Unity batch runs have seen it. **No two-process check yet**: the dev build needs disk space this PC does not have.
- **New clips (all 34 packs rebaked).** The library FBX goes into `Animation/Source/<key>.fbx`; the bake loads by key, not by the manifest's `source` path.
  - `sprint_r`, `sprint_l`, `sprint_b`, `sprint_ba` (back-right), `sprint_bb` (back-left): about 8.1 m/s; travel directions checked in the bake log.
  - `injured_sprint`: the sprint's legs (`from: sprint_f`) with `injured_run`'s arms (`upperBodySource`).
  - `drunk_run` (2.9 m/s) and `crouch_run` (3.0 m/s).
  - **Driver wiring.** The side blend gains a jog->sprint tier (`LocomotionBlend.SprintKeys`, same narrow band rule). The travel sets switch on speed with `GaitMargin`: crouched run above 2.2 m/s, oiled run above 1.45 m/s, hurt sprint in the sprint band. `GaitMatchRules.IsGait` knows the new keys.
  - **Watch:** `drunk_run` has a large loop seam (82°, two frames filled).
- **Gym (`facing2`, full course) against `phase1b`, the same 52 segments.**
  - Frames over 12° 141 -> 98, over 20° 6 -> 4, segments with a playback rate over 1.35× 20 -> 0.
  - Strafes, backing up and the diagonals play `sprint_f` at 0.91×, the body turned 45-180°.
  - Hurt runs play `injured_sprint` at 0.91× (was 1.75×), oiled runs `drunk_run` at 0.72× (was 1.75×), crouched moves `crouch_run` at 0.90× (was up to 1.75×).
  - Aimed strafes play `sprint_r` / `sprint_b` at 0.77×. Diddy walking or sprinting sideways plays his own `k_walk` / `k_run` with his body turned. Backing up is past his 120° limit, so he backpedals (`run_b`, or `sprint_b` at 0.70×).
  - New columns `body_off_max` / `body_turn_deg` and `frames.tsv` column `body_off`. New segments `look_small` (±55°), `aim_strafe_right` and `aim_back`.
- **Fixed during the gym work.**
  - Teleports left the driver's smoothed velocity decaying, so the body turned during a segment's lead-in and the head jumped 40-50°. The driver now zeroes the velocity on a teleport.
  - The chest share flipped at straight behind.
  - The head's side flip.
  - The standing turn-back chased a still-moving look for good. It now ends within 3°, and the gym snaps the body square at each segment start (`BodyFacing.Snap`).
  - **Not re-run:** these last two fixes (end within 3°, snap at segment start). `look_small` in `facing2` still shows the old 359° of body turn; the headless tests cover the rule.
- **Tests** on the rebaked packs (`jobs/facing2`):
  - `MotionPackTests`, `MotionDriverFollowsReplicatedGameplayState` and `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` pass. Their direction checks now set the aim flag for the eight-way clips, assert `sprint_r` / `sprint_l` / `sprint_b` at 6 m/s, and check the travel stance separately.
  - `AxeAimAssistLandsAndADodgeThroughTheSwingEvadesIt` passes. It now waits for the real melee cooldown, which counts down in frame time while the swing ends in network time; the fixed 0.25 s wait flaked 2 of 5.
  - `CrouchMotionTests` 7 of 8 pass (the old `Survivor` case).
- **Stopped by the disk.** C: went from about 4.2 GB free (17:30) to 1.8 GB (18:45) to 116 MB (19:05). The `gym-look-only` comparison run (`facing2-look`) crashed in the AMD driver as the disk filled and left no metrics. The project's Library rewrote about 0.7 GB in place (artifact DB, search index); the rest of the drop was not found, and the earlier session saw the same unexplained fall during the day.
- **Phase 2's "done when", still to do:**
  - The old-style comparison clip (`gym-look-only:` again, then `sidebyside.py`-style footage of both styles). The new style is filmed in `facing2/course.mp4`.
  - A re-run of `look_small` with the last fixes.
  - The remote-client check (two processes, or the reconnect probe).
  - The user's choice of style (section 7, decision 1).

**2026-11-20, after the user freed disk (11 GB free).**

- **`facing3-only` (new style, 32 segments): standing still holds.** `look_small` (±55°) turns the body 0° (it turned 359° before the last fixes). `look_around` (±100°) turns it only past 70°. Strafes, backing up and diagonals play `sprint_f` at 0.91×. `reverse` still has 2 frames over 20° (28°, calf_l) as the body flips 180°; phase 4's reversal clips are the fix.
- **`facing3-look` (`PH_FACING=look`, the old style) on the same segments.** It now uses the sprint strafes too: `sprint_r` / `sprint_b` at about 0.75× instead of jogs at 1.75×. So both styles have lost the fast-forward legs, and the choice is only about the look.
- **Comparison clip.** `Recordings/Locomotion_2026-11/movement_styles_2026-11-20.mp4`, old style on the left and new on the right, half speed, 14 segments. Built with the scratch side-by-side script, which drops a `%` in a segment note: ffmpeg's drawtext reads it as an expansion.
- **Remote check.** `Editor/FacingNetworkTests.cs`, explicit test `FacingHostClientValidation`. The host runs NetworkTest, and the `MechanicsValidationBuild` dev build joins through `MechanicsReviewProbe`, which now reports `bodyOff` per character. The host compares Diddy's drawn facing on both sides while he walks right, aims and walks right, backs up, and stands while the look turns 50°. It does the same for the guest's own survivor jogging right through its client prediction. Within 15° counts as agreeing.
- **Remote check passed (`jobs/facingnet8`, 43 s).** Host vs guest, the guest's view of Diddy:
  - walking right 90° vs 82.6° (the guest's window catches the end of the turn);
  - aiming 0° vs 0° (`run_r` on both);
  - backing up 0° vs 0° (`run_b`);
  - standing 0° vs 0°;
  - look turned 50° -50° vs -50°.

  The guest's own survivor jogging right: the host draws it at 87.3° and the guest at 85.2°. Phase 2's "a remote client shows the same stance as the owner" is met.
- **Two bugs found on the way, both from before phase 2.** They had kept any built client out of an editor-hosted session ("NetworkConfig mismatch", then an unknown in-scene object):
  - **The car prefab's Netcode id.** The hangout car prefab (`Assets/Resources/Hangout/HangoutVehicle.prefab`, built by `HangoutVehicleBuilder` in batch mode) was stored with `GlobalObjectIdHash: 0`. Player builds work the id out (2370085639); the editor host used 0, so its prefab list differed from every built client's. `Editor/NetworkPrefabIds.StampHangoutVehicle` writes it the way Netcode does (the GlobalObjectId hashed with its XXHash32); the stored value now matches the build's. The prefab also picked up the car radio's `Station` variable at its defaults. The builder's own `EnsureNetworkHash` does not take in batch mode, so run `StampHangoutVehicle` after any rebuild of the car.
  - **NetworkTest's scene ids.** NetworkTest's scene objects were stored with id 0; the editor-only tests renumber them to 1001+ (`PrepareSceneIdsForEditor`), which a built client cannot match. `NetworkPrefabIds.StampNetworkTestScene` ran Netcode's OnValidate on each and saved the scene. The diff is +1672/-16: the 8 ids, `SceneMigrationSynchronization` 1 -> 0 (Netcode's own value for in-scene objects, which the build bakes too), and network variables added in code since the scene was last saved, written at their code defaults. Revert with `git checkout -- Assets/_Project/Scenes/NetworkTest.unity` if it is unwanted; two-process tests would then need DetroitNeighborhood.
  - **Diagnostic.** `Networking/NetConfigReport.Describe` prints what Netcode's connection check hashes. The probe logs it each join attempt (`NETCONFIG`), and the test writes the host's to `netprobe-facing/host_netconfig.txt`.
- **Two-process pitfalls (2026-11-20).**
  - Hosting DetroitNeighborhood from the editor took about 13.6 GB of commit on its own (0.4 GB left) before the guest even started, so it was stopped; use NetworkTest.
  - `MechanicsValidationBuild.Build` took 47 minutes (2112 + 576 shader variants compiled from scratch, twice: the cache did not carry over) and makes a 4 GB folder, `Builds/Windows_MechanicsValidation_2026-10-20`.
  - The probe's `move` at 35% of the stick is a 0.7 m/s creep (the stick's response curve).
  - A guest running into a standing character stops after about 2 m.

**2026-11-19:** part of phase 1, and the orientation warp from 3.6. Not committed when written.

- Inertialization in place of the two-slot cross-fade: `Motion/PoseInertializer.cs` (pure, headless `Tools/HeadlessTests/Tests/PoseInertializerTests.cs`). It runs on the driver's whole drawn pose in `MotionDriver.FinishPose` (after the base, the seat/water/scooter offsets, every upper-body layer, Diddy's arm fix and the warp), so a reaction or stumble handed from the upper-body layer to the whole body is smoothed too. Half-life = 0.4 x the old fade time (0.18 s fade -> 0.072 s). The new target's speed is the base clip's, carried onto the whole pose.
- A new gait starts on the step the feet are on: `Motion/GaitMatchRules.cs` (pure) + `Motion/GaitFeatures.cs` (left foot minus right foot per frame, in leg lengths, measured once per clip by posing the rig and putting it back). Coming from another gait the feet's speed counts too.
- Walk/run/sprint bands have +-0.15 m/s hysteresis (`GaitMatchRules.GaitBand`), and the playback rate follows the speed through an 8/s filter (the capsule moves on the 50 Hz tick, so the frame-to-frame speed flutters).
- Orientation warp (`MotionDriver.ApplyWarp`): in the forward sectors (0, 1, 7) the forward set plays with the pelvis turned by the travel angle (clamped to 70 degrees) and spine_01/02/03 turning back by .35/.35/.30, so the chest still faces the look direction. `run_fa`/`run_fb` are no longer played. Diddy's own forward walk and run get the same warp. Drawn body only; the capsule is untouched. A bone nothing rewrote since the last warp has it taken off first, so it never stacks.
- Gym, all 52 segments, `base-1119` -> `final-1119`: frames with a bone more than 12 degrees off its path 310 -> 157, more than 20 degrees 134 -> 4, worst 124 -> 21 degrees; forward diagonals' slide share .53/.71 -> .16/.12; pose cost about .052 -> .062 ms a character. Before/after clip: `Recordings/Locomotion_2026-11/before_after_2026-11-19.mp4`. Regression play test: `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` (`Editor/LocomotionSmoothnessPlayTests.cs`).
- Still open from phase 1: PoseBuffer, soft masks, additive flinches, blend spaces (`walk_b/l/r` still unused), Diddy's clips into his pack. What the meters still flag is the strafe, backpedal and hurt jogs played at 1.75x (phase 2's travel stance is the fix).

**2026-11-21 (phase 3, feet on the ground: built and tuned; not every "done when" met).** The user said "Yes" to phase 3, then "keep tuning but find a way to make it go faster". Not committed.

- **Code.**
  - `Gameplay/GroundingRules.cs` (pure; headless `GroundingRulesTests`, 7 pass): the height spring with a climb-rate trend (`FollowHeightTrend`); a foot's rise (`FootRaise` = ground under the foot minus ground under the body, plus how far the drawn body lags the capsule, so flat ground is a no-op); the pelvis offset; the slope clamp (25°); the foot lock (`StepLock`: held from where the drawn foot is, released through a critically damped decay of the leftover offset, no re-grab within a plant).
  - `Motion/FootGrounding.cs` runs at the end of `SkeletalActionPresentation.LateUpdate` (`Ground()`), after every pose write. It binds to the motion driver's own bones (`MotionDriver.ActiveBone`): a guest's visual root also holds the hidden skeletons of other looks, and a search by name found those. It casts two ground rays a foot, from 1 m above the capsule's feet, taking ground only within ±0.5 m, with characters ignored. Legs are solved with `TwoBoneIK`, the knee aimed by a remembered bend, never past 97% of reach. A foot near the ground tilts to its slope: edge normals steeper than 45° count as flat, and the tilt is eased. Feet are held by `MotionDriver.FootDown` (the baked contact windows).
  - The visual root moves only while it hangs off its own capsule (a carried guest's is under Diddy's).
  - Level of detail: full for the local player and the three nearest visible characters within 15 m on PC, the local player only on a phone, height only for the rest.
  - `PH_GROUNDING=off`, or a list with `noheight`, `nofeet`, `nolock`, `withpelvis`.
- **Shipped settings, from four gym sweeps.**
  - The IK fades in over corrections of 0.3-5 cm.
  - Feet are held only after 0.2 s standing below 0.6 m/s.
  - The pelvis drop is off.

  What the sweeps showed:
  - Holding feet while moving gained nothing on drift (0.200 vs 0.207) and was torn loose by the next stride.
  - Aiming the knee at the clip's current bend was worse.
  - Slower smoothing let feet sink further.
  - The pelvis drop raised the hips' stair speed (24.7 vs 21.6) for no fewer feet in the ground.
- **Faster tuning: `gym-sweep`.** `FootGrounding.Configure("key=value,...")` sets the tunables at run time, and `LOCO_GYM_VARIANTS="A:settings;B:settings"` makes the gym run the chosen segments once per variant in one Unity launch (rows `B~g_stairs_jog`). The loco-chain step is `gym-sweep:<segments>|<variants>`, and `Tools/UnityJob/gym-sweep.py <label>-sweep` scores each variant. One 10-minute run tests 5-6 variants that used to take a 6-minute run each.
- **Sweep 4 (same 21 segments, five variants).** The shipped settings (Q) against height smoothing only (F):
  - frames over 12° 67 vs 41, over 20° 13 vs 4, worst 28.8° vs 34.5°;
  - planted feet below the real ground, summed over segments, 66.6 cm vs 141.7 cm;
  - the hips' largest vertical speed on stairs and ramps 21.6 vs 21.0 m/s summed.

  The same setting run twice (P1/P2) gave 13/13 frames over 20° and worst 27.9° both times, so the sweep is repeatable.
- **Full course with the shipped settings (`ground8`, 56 segments without the axe) against grounding off (`ground-noground`).**
  - Frames over 12° 85 -> 130, over 20° 3 -> 14, worst 27.9° -> 29.7°.
  - Planted feet under the ground, summed, 161 -> 140 cm.
  - The hips' largest vertical speed on stairs and ramps, summed, 29.2 -> 21.6 m/s (-26%).
  - Flat-run hip bounce 1.8 -> 0.8 m/s.

  Before/after clip (stairs, ramps, kerb, standing look-around, Diddy's stairs; half speed): `Recordings/Locomotion_2026-11/feet_on_ground_2026-11-21.mp4`. Play tests on the shipped settings, all passing: `MotionDriverFollowsReplicatedGameplayState`, `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips`, `TheDealDownsCarriesSignsAndFrees` (the carried guest's visual root), `ASlippedGuestFlopsAsAPhysicsRagdoll`, `SwimmersFloatSlowlyAndClimbOutOfThePool`, `AxeAimAssistLandsAndADodgeThroughTheSwingEvadesIt`. Headless: 40 pass.
- **What grounding fixed first.**
  - Hip bounce on flat ground went 1.8 -> 0.4-1.0 m/s: the height spring smooths the 50 Hz physics tick.
  - Standing turns no longer skate the feet: `look_small` slide 31 cm -> 0.1 cm.
  - Diddy's hip jumps on stairs dropped 27 -> 4.
- **Not met yet.**
  - A planted foot moving at most 2 cm at every speed: drift is unchanged while moving, since the moving lock is off.
  - Feet within 2 cm of the surface on ramps and stairs: halved, not 2 cm.
  - Hips' stair speed halved: about the same as before.
  - No knee flips: 13 frames over 20° vs 4.

  Stride warp and slope lean are not built.
- **Mistakes on the way, so they are not repeated.**
  - A first "ankle rest height" model compared ankles against two different floors, dropped the pelvis 8 cm on flat ground and sank feet.
  - Rays from capsule + 0.6 m started inside the stair ahead and hit the floor below it.
  - A plain 0.1 s height spring lags a staircase by about 22 cm.
  - The gym's guest is a bot no camera draws without video, so it never got full detail until `FootGrounding.ForceFullDetail`.

**2026-11-21, later (phase 4: stepping turns, breathing, starts and stops; crouch transitions and idle variety not done).** The user said "Start Phase 4". Not committed.

- **Bake: root curves, pack format 4 (`PHMOTN04`).** The new manifest option `rootCurves` records, per frame:
  - the hips' turn since the first frame: thigh line, smoothed over 7 frames, unwrapped, negated for a mirrored clip;
  - the pelvis's travel along the clip's own direction, never decreasing.

  The turn is taken out of the pose. `MotionClipData.yawCurve` / `distCurve` hold the curves; formats 1-3 still load, and `ToBytes()` writes format 4. The bake log prints `turn=` / `travel=`. All 34 packs were rebaked with eight new clips (files in `Animation/Source/<key>.fbx`):
  - `turn_l90` (-90°), `turn_r90` (+91°), `turn_l45` (-41°), and `turn_r45` (+41°, `turn_l45` mirrored);
  - `start_walk` (1.9 m), `start_run` (2.2 m, idle_to_running), `stop_walk` (1.7 m);
  - `idle_breath` (loop).
- **Stepping turns on the spot.**
  - When `FacingRules` starts a standing turn-back (past 70°, or after a stop), `BodyFacing` plays a turn clip instead: the 45° clip up to 67°, the 90° clip beyond (`FacingRules.PlanStepTurn`), scaled to the exact angle in [0.5, 2.2]. The body's yaw follows the clip's yaw curve; the driver plays the clip driven (`MotionDriver.SteppingKey`).
  - Moving, aiming, crouching, a swing, a teleport or the gym's segment snap ends it.
  - Gym (`p4b`/`p4c`), stepping vs smooth: 180° guest turn foot slide 41 vs 59 cm; Diddy's 90° turn 16 vs 68 cm; Diddy's look-around 18 vs 62 cm; the guest's look-around 50 vs 35 cm (worse). No frames over 20° in any turn segment.
  - `PH_STEPTURNS=off`, sweep key `stepturns`.
- **Out of breath.** `FacingRules.Exertion`: +0.22/s sprinting, +0.06/s running, -0.125/s otherwise. A guest standing with exertion over 0.4 (until 0.2) plays `idle_breath` at 1 + 0.6 × exertion speed; Diddy keeps `k_idle`. The gym segment `breath` (run 5 s, then stand) shows it.
- **Starts and stops** (`Gameplay/DistanceMatchRules.cs`, headless 3 tests).
  - A guest setting off forward plays `start_walk` / `start_run`, chosen by the raw capsule speed, where its `distCurve` matches the distance actually travelled. It hands over to the gait once the clip keeps 80% of the pace.
  - Halting from under 2.6 m/s plays `stop_walk` from 12 cm before its end.
  - Gym `p4d`, on vs off: frames over 20° 0 vs 0; planted-foot speed walk 189 vs 193, jog 184 vs 219, run 391 vs 409, walk-then-stop 183 vs 255 cm/s.
  - At jog and run speeds the start hands over almost at once, because the capsule reaches full speed in one tick (as 3.5 expected).
  - `PH_STARTS=off`, sweep key `starts`.
  - **Three rules added after `MotionDriverFollowsReplicatedGameplayState` failed.** That test walks at 2 m/s straight out of a backpedal and found `start_walk`:
    - a start plays only after 0.2 s standing (`StartAfterStanding`), because a reversal passes through a standstill for a few frames;
    - only if the clip itself reaches 60% of the character's speed (`DistanceMatchRules.StartFits`), or it would play at double speed;
    - and for at most 0.5 s (`LongestStart`).
  - After the rules (`p4fix2`, on vs off): the walk start plays about 0.5 s, planted-foot speed walk 197 vs 221 and walk-then-stop 187 vs 470; the jog start is skipped (the run start cannot keep up); reversals are unchanged; no frames over 20°.
  - Play tests on the final code: `MotionDriverFollowsReplicatedGameplayState` and `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` pass (`p4fix2`). `TheDealDownsCarriesSignsAndFrees`, `ASlippedGuestFlopsAsAPhysicsRagdoll`, `SwimmersFloatSlowlyAndClimbOutOfThePool` and `AxeAimAssistLandsAndADodgeThroughTheSwingEvadesIt` passed just before the start rules (`p4final`). Headless: 45 pass.
  - Clip: `Recordings/Locomotion_2026-11/p4final-only/course.mp4` (walk stop, look-around, 50/90/180° turns, out of breath, Diddy's turn and look-around).
- **Bug fixed on the way (from phase 2).** Diddy's arm fix (`RelaxHunterArms`, `SwivelElbow`) took "outward" from the capsule's sides, not the drawn body's. With his body turned past about 100° (a stepping turn, a sideways run) it yanked an arm across his body: Diddy's look-around went from 4 frames over 20° and worst 87° to 0 and 16°.
- **Not done in phase 4.**
  - Crouch down / stand up clips: the library has `crouched_to_standing` but no matching crouch-down.
  - Idle variety on a timer and the look-around idle: no clip picked yet.
  - Hurt and crouched turn clips (crouched and hurt characters keep the smooth turn).
  - The run stop: no clean run-to-stop clip.
  - "Every transition interruptible without a pop" was checked only on the gym segments above, not exhaustively.

**2026-11-21, evening (phase 5: jumps, landings, vaults and the window dive).** The user said "Start Phase 5". Not committed.

- **Clips picked without Unity.** A scratch reader (`fbxcurves.py`) parses the binary FBX sources and runs their forward kinematics in Python, printing pelvis, toe and hand heights, so take-off, touch-down and hand-plant frames were measured, not guessed. The Quinn sources are Z-up, in cm, with forward along -Y.
- **New clips, all 34 packs rebaked (104 clips each):**
  - `jump_stand`: `standing_jump`, 0.45–2.10 s, flight 0.62–1.42 s.
  - `jump_run`: `running_jump`, 0–0.90 s, flight 0.04–0.83 s, root curves.
  - `land_stand`: `Standing_Land_To_Standing_Idle`, from touch-down at 0.38 s.
  - `land_roll`: `falling_to_roll`, from touch-down at 0.74 s.
  - `dive`: `run_to_dive`, 0.30–0.78 s, root curves.
  - `dive_roll`: `running_dive_roll`, from the hands-down at 0.50 s.
  - `vault` re-trimmed to 0.28–1.72 s (it was the apex-to-landing half), with root curves, and now keeps its own height.
  - New bake option yMode `air` (`airFrom`/`airTo`): the flight's rise comes out as a straight line, because the capsule does the rising.
- **Jumps** (`AirMotionRules`):
  - The standing or running jump is picked by speed at take-off (2.5 m/s). Its own flight is played by the share of the flight given by time in the air, offset by the 0.06 s the probe misses; for a ballistic jump that is the same share as by vertical speed.
  - It holds a frame short of touch-down when falling past its own height, and goes to `air` once falling faster than 1.3× the take-off speed.
  - Playing it by vertical speed directly juddered: the host moves capsules at 50 Hz, so that speed only changes per physics step.
- **Landings:**
  - The probe finds the floor up to 0.4 m early, so the touch-down is booked ahead (`SecondsToTouch`) and the flight pose holds until the feet really land.
  - What plays then (`AirMotionRules.Landing`):
    - standing still: the standing jump's own landing, or `land_stand`;
    - a hard landing (3.2 m or more): `land` standing, `land_roll` at speed;
    - otherwise the gait runs on while the hips dip, up to 16 cm with the size set by the impact. FootGrounding keeps the feet down and bows the chest, at full detail only.
- **Vaults:**
  - The host shares each vault's kind and line in a new `NetworkVariable<VaultMove> VaultShown`, so the protocol is now `PH-NGO-GAMEPLAY-15`.
  - The host's line is eased (`VaultRules.Ease`: 0.7× speed at the ends, 1.3× in the middle) with the same ends, arc and time.
  - Every peer plays the clip by how far along the line the capsule is, carried on from the last physics step between steps, and stretched by the clip's own travel.
  - Kinds are set by the caller:
    - a `VaultObstacle` is a tall vault (`vault`);
    - a fallen barricade is a hop (`jump_run`'s flight);
    - a back window is the head-first `dive`, followed by `dive_roll` played on as a landing for up to 0.9 s (faster when running out of it).
  - The server's pickup reach no longer plays over the dive.
- **The tall vault:**
  - Rays down the line once find the obstacle's near and far edges and its height (`SurveyVault`).
  - Started well short of it, the body runs on until the clip's run-up fits (`VaultRules.AlignedShare`), so the hands go down just past the near edge.
  - The capsule's arc is taken back out of the drawn body (its real height above the line, so both ends are exact), and the clip's rise is scaled to the obstacle's height.
  - `Motion/VaultHands.cs` holds each hand on the top with two-bone IK while the line carries the body over (`HandHold`).
  - The game's vault is 0.45 s for 1.5 to 3.9 m, so the clip runs about 5× fast after the plant. It reads as a speed vault (frame by frame: run-up, hands down on the box, legs tucked over, land), but the meter counts it.
- **Switches:** `PH_AIR=off` (the old air path, kept whole) and `PH_VAULTHANDS=off`. Gym: new geometry (a 1 m box, a 0.45 m box, a wall with a window) and segments `vault_tall_run`, `vault_tall_stand`, `vault_low_run`, `window_dive` and `window_dive_run` (`GymSegment.act`/`actAt`). Chain step `gym-noair-only`.
- **Driver fix on the way:**
  - The raw speed and vertical speed are now taken per physics step, not per frame. At a frame rate above 50 Hz most frames see no movement.
  - The first version divided the first step after standing by the whole wait. That made `start_walk` play when setting off at a run, and failed `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` (33°); fixed.
- **Numbers, `p5c-only` vs `p5a-noair` (frames over 20°, worst):**

  | Segment | New | Old |
  |---|---|---|
  | Standing jump | 2, 21° | 2, 21° |
  | Running jump | 1, 26° | 4, 30° |
  | Drop 1 m | 0 | 5 |
  | Drop 2 m | 0 | 6 |
  | Drop 4 m (rolls now) | 3, 40° | 4, 31° |
  | Low hop | 5, 31° | 11, 45° |
  | Window dive | 2, 24° | 4, 45° |
  | Window dive, run on | 6, 27° | 5, 45° |
  | Tall vault, running | 14, 100° | 8, 45° |
  | Tall vault, standing | 17, 78° | 4, 45° |

  - No foot under the floor anywhere (`under_max` 0). No held frame: every flight plays its clip through.
  - The tall vault's count is the speed, not a snap. The old vault never touched the box: it played the clip's second half over the capsule's arc.
- **Tests:**
  - Headless: 69 pass, in the scratch `blendtest` project. The full `Tools/HeadlessTests` project does not build because of other sessions' files: `AutoDoorRules` needs `ElectricScooterRules`, and `HangoutAimNpcTvRulesTests` uses editor APIs. The rules files for phases 2–5 were added to its csproj anyway.
  - Unity, on the final code: `MotionDriverFollowsReplicatedGameplayState` and `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` pass. `MotionPackTests`, `HouseEscapesDiveBraceAndArmsFull` and `SwimmersFloatSlowlyAndClimbOutOfThePool` pass (p5a: before the vault and step fixes, which touch neither packs nor dives).
  - `MechanicsEmotesDodgesOilAndCelebrationsWork` passes its vault checks, then fails at "a fresh coat of oil staggers". It failed the same way on 2026-11-19 (`recheck-1119`), before this phase.
  - The full course's `LocomotionGymCourse` "fails" only on the old axe speed expectation: Diddy's axe segments have measured about 3.4 m/s since they were added.
  - Not run: the two-process remote check (no disk for the 2.5 GB validation build).
- **Clip:** `Recordings/Locomotion_2026-11/air_vaults_old_vs_new_2026-11-21.mp4` (old left, new right, half speed, 9 segments).
- **Not done in phase 5:**
  - Hands on a hurdle or a window sill.
  - A clip for a hard landing at a walk.
  - The dive's roll keeps its own travel in place while a standing guest stays put.

**2026-11-21, late (phase 6: weight in real movement, built, opt-in, off by default).** The user said "Looks good, Phase 6" after phase 5's clip. Not committed. Nothing changes in a match unless `GameConfig` turns it on.

- **The rule** (`Gameplay/MovementWeightRules.cs`):
  - The ground velocity moves toward what the stick asks for at the character's top speed divided by `moveAccelerationSeconds`, or by `moveBrakingSeconds` once the stick is let go. Turns and reversals go at the acceleration rate.
  - Both at 0 (the default) returns the stick's velocity exactly, so the movement is the old one.
  - Values tried: 0.15 s up, 0.12 s to stop: 0.36 m of slide from a full run, a full reversal in 0.3 s.
  - `PH_WEIGHT="0.15,0.12"` (or `off`) overrides the config for one-process runs (gym, bench). A real match must take it from `GameConfig`, because host and clients have to agree.
- **Simulation state.**
  - The host keeps `_serverPlanar` and the owner's prediction keeps `_predictedPlanar`, both stepped in `SimulateOnFoot`. Bots go through the same code.
  - `MovementSnapshot.planar` carries the host's value; this bumped the protocol to `PH-NGO-GAMEPLAY-16`.
  - Every `PredictedFrame` stores it, a correction restores it before the replay, and a velocity off by more than 0.05 m/s counts as needing a correction (only with weight on).
  - It is zeroed on every epoch reset and is zero on the scooter. Late-input holds and the guest's own dodge leave it alone on both sides alike.
  - A vault carries its entry speed out along its line (`CarryOutOfVaultServer`). Otherwise every vault ended in a stop and a build-up, because a vault starts a new epoch.
- **Animation:**
  - Starts: with weight, a run builds up through the walk and jog bands, so it first picked the walk start. A start now hands over once the character outruns it by 40% (`DistanceMatchRules.Outrun`). Without weight a run never picks a start, so nothing changes.
  - Stops already settle by distance. The braking is too short for a real run-stop clip (0.36 m), so none was added.
  - No pivot clip yet; see "Not done".
- **Gym** (`p6a-only` weight off vs `p6b-weight` weight on, same 15 segments):

  | Segment | Measure | Off | On |
  |---|---|---|---|
  | Guest run stop | slide share | -0.21 | -0.05 |
  | Guest run stop | planted-foot speed (cm/s) | 430 | 392 |
  | Diddy sprint stop | planted-foot speed (cm/s) | 220 | 147 |
  | Guest reversal | slide share | 0.23 | 0.08 |
  | Guest reversal | planted-foot speed (cm/s) | 407 | 328 |
  | Diddy sprint circle | planted-foot speed (cm/s) | 359 | 302 |
  | All 15 | mean planted-foot speed (cm/s) | 310 | 297 |
  | All 15 | frames over 20° | 16 | 20 |

  - The extra frames over 20°: the guest reversal 1 → 4 (worst 35°), because the body passes through a moment of backing up before it turns. That is where a pivot clip would go.
  - The whole course with weight (`p6a-weight`, before the start fix) moved at every expected speed apart from the old axe expectation.
- **Tests:**
  - Headless: 75 pass, including `MovementWeightRulesTests`. Its model of the host and the owner's prediction with 120 ms each way checks that the same commands with the same weight cause no corrections, and that a stop only the host saw is corrected once when the replay restores the host's velocity (more often when it replays from its own).
  - Unity: `MotionDriverFollowsReplicatedGameplayState` and `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips` pass with weight on and with it off. `SharedGameplayUsabilityTests` (15, including the snapshot round trip with `planar`) pass.
  - Not run: the two-process check under induced lag. The validation build needs 2.5 GB and C: has 1.8 GB free.
- **AI bench** (Freakwood Hills, 2 AI-Diddy matches and 1 pilot each; `Recordings/AiAudit/p6off`, `p6on`):
  - Weight off: AI Diddy won 2/2 (5:40, 4:09), 4/4 first hits downed within 8 s, pilot 0/1.
  - Weight on: AI Diddy won 0/2 (4:47, 3:45), 2/4, pilot 0/1.
  - A tiny sample, but it points one way: the build-up costs the chaser more than the guests (bot Diddy stops to turn on sharp corners and builds up again each time).
  - The band was never agreed. Before it goes on, decide: Diddy quicker to speed than guests, weight for guests only, or retune the AI.
- **Clip:** `Recordings/Locomotion_2026-11/movement_weight_off_vs_on_2026-11-21.mp4` (left off, right on, half speed: run, run stop, reversal, turning run, circle, vault, Diddy's sprint stop, reversal and circle).
- **To play it:** set `Move Acceleration Seconds` 0.15 and `Move Braking Seconds` 0.12 under "Movement Weight" on `Assets/Resources/GameConfig.asset`. Every build in a match needs the same values.
- **Not done in phase 6:**
  - A pivot clip for reversals (`running_turn_180`, `quick_180_turn`).
  - The two-process lag check.
  - A bigger bench and a balance answer.
  - The user playing it.

**2026-11-21, night (phase 7: everyone else, footsteps, phone, clean-up; the plan is done).** The user said "commit and do phase 7". Phases 0-6 and the other sessions' work were committed first (`edd3414`, 10,584 files; review footage in `Recordings_Compressed/` and root build logs are now ignored).

- **Crowd and menu.** `Motion/PoseSmoother.cs` wraps `PoseInertializer` for posers outside the players. `AmbientNpc` and `MainMenuStage` use it instead of their two-slot cross-fades. It knows a far extra poses only every second or fourth frame. The crowd's cheer layer uses the soft waist mask. `CutscenePuppet` keeps its authored cue blends: its pose is a pure function of scene time, which the cutscene tools evaluate at any moment. `SurvivorSelectionStage` blends by continuous weights and needed nothing.
- **Footsteps with the feet.** `MotionDriver.TouchdownFrame` is the frame a gait loop's contact window opens. For a character within 20 m with its chest in view, `StealthAudioDirector` takes the step then if the distance owes it within 0.12 s (`StealthStepCadence.TakeEarly`). A stride taken early is not owed again, so hearing and step counts are unchanged (headless `FootfallSyncTests`, 3 pass). Gym, Diddy and guest walking, sprinting and swinging: 95 steps, 46 with a foot landing. The first try had 0: a point near the feet was under the over-the-shoulder camera's frame, so "in view" now uses the chest. `StealthAudioTests` 32/32 pass.
- **Phone.** `FootGrounding` treats the editor's phone profile (`PH_EMULATE_PHONE=1`, via `RuntimePlayerSettings.DesktopDisplay`) as a phone, and the gym keeps the phone's level of detail under it (`loco-chain.sh gym-phone`). Pose cost per character on the Ally's CPU: guest 0.120 -> 0.114 ms, Diddy 0.121 -> 0.117 ms. The ground pass is a small share; a phone CPU is several times slower and no device was measured.
- **Clean-up.** The `PH_LOCOMOTION=legacy` switch is gone (Diddy's legacy player still runs underneath for his twist bones and skin weights; it is also the fallback for a pack without his clips). `PH_FACING=look` and `PH_VAULTHANDS=off` stay as comparison switches. New `Assets/_Project/Animation/LOCOMOTION.md` maps the whole system; the README's table is updated.
- **Gym course fix.** `d_axe_walking` and `d_axe_walk_diagonal` no longer expect walking speed (the lunge carries Diddy at about 3.4 m/s; this failed `p5b` too).
- **Numbers.** Gym `p5b` -> `p7` (71 segments; phase 7 changes no player pose): frames over 20 degrees 111 -> 97, over 12 degrees 329 -> 309, slide share .394 -> .395, pose cost .111 -> .121 ms a character (noise and the touchdown check).
- **Reel.** `Recordings/Locomotion_2026-11/locomotion_reel_freakwood_900p.mp4`, 101 s (90 s of an AI Diddy match on Freakwood Hills, plus the pre-match scene), test `FootageLocomotionReel` (`loco-chain.sh footage:FootageLocomotionReel`, length from `FOOTAGE_SECONDS`).
- **Tests.** `MotionPackTests`, `MainMenuStageTests`, `MotionDriverFollowsReplicatedGameplayState`, `LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips`, `AxeAimAssistLandsAndADodgeThroughTheSwingEvadesIt`, `StealthAudioTests`: all pass. The main headless project still does not build because of two other files (`AutoDoorRules.cs`, `HangoutAimNpcTvRulesTests.cs`); the new headless tests were run in isolated projects.
- **Still open from the whole plan.** Crouch-down/stand-up clips and idle variety (phase 4), a pivot clip and the balance decision for movement weight (phase 6), phone costs on a device, the stand-in `Survivor` pack.

## 0. Read this first

**The request.** "Make a plan to improve locomotion and movement animations system to be more AAA and impressive."

**What gets built.** The game keeps its own animation system (baked clip packs posed by `MotionDriver`), and that system gets the parts every big third-person game has and this one lacks: blended gaits instead of one clip at a time, transitions that never pop, a body that turns and leans into where it is going, feet that stay planted and follow stairs and slopes, real starts, stops and turns on the spot, and better jumps, landings and vaults. Diddy moves onto the same system as everyone else. The work is split into eight phases, each one visible on its own and each one measured and filmed against a baseline.

**Five rules that hold in every phase.**

1. **Animation stays presentation.** The motion code reads replicated state and moves bones. It never moves the capsule and never changes a hit check. Phase 6 is the only phase that touches real movement, and it is opt-in.
2. **The capsule's yaw stays "where the player is looking".** About 31 gameplay lines read `transform.forward` (swing cones, the vault ray, Diddy's view cone, the flashlight). The drawn body may face somewhere else; gameplay never reads the drawn body.
3. **Every peer works the pose out for itself** from values it already has: the position stream, `SyncedYaw`, the replicated flags and server time. No per-frame animation state goes on the wire.
4. **Every phase ends measured and filmed.** Same test course, same cameras, numbers next to the phase 0 baseline (section 6). A phase is not done because it compiles.
5. **Clips go manifest → bake → every pack.** Packs are never edited by hand. The old pose path stays selectable (`PH_LOCOMOTION=legacy`) until phase 7 removes it, so before and after can be filmed from one build and a bad phase can be switched off.

**Working on this PC** (from earlier sessions, all still apply):

- Unity is `C:\Program Files\Unity\Hub\Editor\6000.5.3f1\Editor\Unity.exe`. One Unity at a time; the user's own open editor blocks batch runs. Batch runs use `-force-d3d11`.
- Long Unity work runs detached: `powershell -File Tools/UnityJob/start.ps1 <chain>.sh <label> <steps>`. Never a foreground wait over 200 s.
- Compile check before every Unity run: `python Tools/CompileCheck/local_check.py both`. It cannot see Netcode code generation, so phases 2 and 6 also need a Unity batch compile.
- Headless rule tests: `cd Tools/HeadlessTests`, then Unity's bundled `dotnet.exe test --filter "FullyQualifiedName~<Fixture>"`. New rules files must be added to `HeadlessTests.csproj`.
- Never read a full-size screenshot: `bash Tools/ClaudeGuards/shrink.sh <image>` first.
- Do not edit anything under `Assets` while a Unity job runs.
- Most `.cs` files are CRLF. Patch with bytes, not text mode.
- The working tree holds thousands of uncommitted files from other sessions. Do not commit unless the user asks.
- C: has about 15 GB free. Check `df -h /c` before each chain.

## 1. What the player gets

| # | What you see in the game | Phase |
|---|---|---|
| 1 | No more pops or snaps when the character changes what it is doing | 1 |
| 2 | Diddy has one consistent, heavy way of moving in every direction | 1 |
| 3 | Legs no longer spin at fast-forward speed while strafing, backing up, crouching or limping | 1, 2 |
| 4 | The body runs where it is going and the head and chest look where the camera looks, like GTA V and God of War 2018. A guest running away can look back at Diddy over a shoulder | 2 |
| 5 | The body leans into turns and into speeding up | 2 |
| 6 | Looking around while standing no longer spins the body like a turntable; it turns by stepping | 2, 4 |
| 7 | Feet land on each stair, kerb and slope, hips drop to reach, and a planted foot stays planted | 3 |
| 8 | Setting off, stopping, crouching and standing up are real movements, and a standing character breathes, shifts weight and catches breath after a chase | 4 |
| 9 | Jumps, falls, landings and vaults read as one movement, with hands on what is vaulted | 5 |
| 10 | Optional: movement itself gets a little weight (a short push to full speed, a short brake) | 6 |
| 11 | The crowd, the menu and the cutscenes get the same smoothness; footsteps sound when the foot lands; it all still runs on a phone | 7 |

## 2. What the game does today (verified 2026-11-16)

Line numbers are from today's tree. Re-check before relying on them.

**Real movement (the capsule)**

- `SimulateOnFoot` in [NetworkPlayerCharacter.Prediction.cs:288](Assets/_Project/Scripts/Player/NetworkPlayerCharacter.Prediction.cs) sets velocity to stick × speed on every 50 Hz physics tick (line 298). There is no acceleration and no braking: a full stop or a full reversal takes one tick.
- The same function sets the capsule's yaw to the camera's yaw every tick (line 290; host side at [NetworkPlayerCharacter.cs:791](Assets/_Project/Scripts/Player/NetworkPlayerCharacter.cs)). The whole body turns with the mouse, standing or moving.
- Speeds ([GameConfig.cs:29](Assets/_Project/Scripts/Config/GameConfig.cs)): guests 6.0 m/s (crouched 2.6, oil-slowed 2.0), Diddy walks 2.16 and sprints 5.25. The speed is the same in every direction. Only Diddy sprints.
- The capsule is 1.8 m tall, radius 0.38, step offset 0.4 m, slope limit 48°. A step is climbed in one tick and the drawn body pops up with it.
- Jump is 1.25 m with gravity −22 ([JumpRules.cs](Assets/_Project/Scripts/Gameplay/JumpRules.cs): 0.14 s buffer, 0.10 s edge grace). A vault is a straight line plus a sine arc over 0.45 s (NetworkPlayerCharacter.cs:776).
- Other players glide between network steps ([RemoteMotionRules.cs](Assets/_Project/Scripts/Gameplay/RemoteMotionRules.cs)); their yaw eases at 16/s.
- Bots turn the capsule at 240–720°/s and stand still to turn when more than 100° off ([BotPathFollower.cs:16](Assets/_Project/Scripts/Player/BotPathFollower.cs)).
- Swimming already turns the capsule to the swim direction (NetworkPlayerCharacter.Swimming.cs:61). It needs no facing work.
- Aiming (a guest's pad focus) and Diddy's lock-on are known only to the owner's client ([NetworkPlayerCharacter.HangoutAim.cs:32](Assets/_Project/Scripts/Player/NetworkPlayerCharacter.HangoutAim.cs), [NetworkPlayerCharacter.LockOn.cs](Assets/_Project/Scripts/Player/NetworkPlayerCharacter.LockOn.cs)).

**Animation**

- No Animator. [MotionPack.cs](Assets/_Project/Scripts/Motion/MotionPack.cs) holds clips as local rotations for 52 bones (30 of them fingers) plus the pelvis position at 30 fps. [MotionDriver.cs](Assets/_Project/Scripts/Motion/MotionDriver.cs) poses the rig from replicated state, called from [SkeletalActionPresentation.cs](Assets/_Project/Scripts/Player/SkeletalActionPresentation.cs) in LateUpdate at order 150. Later presenters add to the pose: carry and cart 160, head look 170, door brace 188, hit-stop 195, held items 200–210.
- Locomotion plays **one clip at a time**, chosen by 45° sector of travel relative to the capsule (MotionDriver.cs:358–384), with a 0.18 s cross-fade. Gait switches at 2.3 and 4.3 m/s. Nothing blends between directions or gaits.
- Playback rate is speed ÷ the clip's own speed, clamped to 0.55–1.75 (line 383).
- The cross-fade has two slots (lines 406–413). A third clip asked for mid-fade drops the oldest instantly, which is a visible pop. Sweeping the stick through sectors does this.
- Upper-body layers (swings, flinches, doors, pickups) use an on/off mask at `spine_01` ([MotionRigBinding.cs:33](Assets/_Project/Scripts/Motion/MotionRigBinding.cs)) and replace the pose. The waist hinges and the run's own torso motion is lost.
- `walk_b`, `walk_l` and `walk_r` are baked into every pack and never played.
- Diddy's idle and forward walk and run are **not** in this system. They play through Unity's legacy `Animation` component ([RecoveredCharacterAnimation.cs](Assets/_Project/Scripts/Player/RecoveredCharacterAnimation.cs)), the driver fades itself out for them (MotionDriver.cs:354, 366), and a runtime fix pulls his flared arms in (`RelaxHunterArms`). Strafing or backing up swaps him to the baked jog set, a different style, with no phase match.
- Several sets exist only for forward: hurt (`injured_walk`, `injured_run`), sprint, Diddy's own clips. Oil-slowed movement plays the forward `drunk_walk` whichever way the guest moves (line 371), so backing up slides.
- In the air: the jump clip holds its last frame, the falling loop comes after 1 s, and the landing crouch plays only after a 3.2 m drop ([AirMotionRules.cs](Assets/_Project/Scripts/Gameplay/AirMotionRules.cs)). A normal landing has no reaction in the body.
- There is nothing for: starts, stops, direction changes, turning on the spot, leaning, foot placement, foot locking, stairs or slopes.
- Footstep sounds are timed by distance travelled ([StealthAudioDirector.cs:169](Assets/_Project/Scripts/Audio/StealthAudioDirector.cs)), not by the feet.
- Pieces that already exist and get reused: `TwoBoneIK`, `HeadLookPresenter`, `TurnBody` (turns only the drawn body for dodges and swings), `BodyRagdoll`, `ImpactPosePresenter`, the camera feel layer, client-predicted dodges.

**Packs**

- 36 packs in `Assets/_Project/Resources/Motion`, about 4.46 MB each, 158 MB in total. Each holds 82 clips, 184 s of animation, as raw 16-byte rotations.
- Four different tools bake them (`MotionBake.Bake`, `CC4Survivors.Bake`, `PlayableCastBuilder.Prepare`, `NpcCastIntegration`). No single call bakes them all, and they have drifted: `SurvivorPack` has no `swim_out`.
- `MotionRigBinding.ApplyClip` allocates an array per call (used by `MainMenuStage`).

**How much the feet slide today.** Worked out from the clip speeds stored in `CC4NiaPack.bytes` (Diddy's row from `HunterPack.bytes`). These are calculations, not in-game measurements; phase 0 measures them.

| Moving | Clip played | Clip's own speed | Rate needed | Rate played | Share of the distance the feet do not cover |
|---|---|---|---|---|---|
| Guest forward, 6.0 m/s | `sprint_f` | 6.89 m/s | 0.87× | 0.87× | none |
| Guest strafing left | `run_l` | 3.37 | 1.78× | 1.75× | 2% |
| Guest strafing right | `run_r` | 2.69 | 2.23× | 1.75× | 22% |
| Guest backing up | `run_b` | 2.65 | 2.26× | 1.75× | 23% |
| Guest forward diagonals | `run_fa` / `run_fb` | 3.07 / 3.26 | 1.95× / 1.84× | 1.75× | 10% / 5% |
| Guest back diagonals | `run_ba` / `run_bb` | 2.56 / 2.85 | 2.34× / 2.11× | 1.75× | 25% / 17% |
| Hurt guest forward (no speed loss found for health) | `injured_run` | 2.79 | 2.15× | 1.75× | 19% |
| Crouched strafe right, 2.6 m/s | `crouch_r` | 1.12 | 2.32× | 1.75× | 25% |
| Oil-slowed, 2.0 m/s, any direction | `drunk_walk` | 0.97 | 2.06× | 1.75× | 15% |
| Diddy sprint-strafing right, 5.25 m/s | `run_r` | 2.52 | 2.08× | 1.75× | 16% |

So at a full run, everything except straight ahead is a jog played at 1.75× with up to a quarter of the travel skated. The left and right strafes are also different source clips with strides 25% apart.

## 3. The design

### 3.1 Order of work in a frame

```
observe movement            position stream -> velocity, turn rate, grounded
FacingRules / LocomotionRules   stance, drawn body yaw, gait weights, stride phase, lean   (pure, headless-tested)
pose graph                  blend space -> inertialization -> layers   (in arrays, no transforms touched)
write bones once
post passes                 body facing, lean, stride and orientation warp, foot grounding
existing presenters         carry 160, head look 170, hit-stop 195, held items 200+   (unchanged)
```

Everything up to "write bones once" works on arrays. Today each layer writes the transforms again.

### 3.2 Stance and facing

Two stances, decided per character on every peer from replicated values:

- **Travel.** The drawn body faces the direction of travel and plays the forward set. The chest and head turn toward the look direction as far as a body can (chest about 35°, head 70° through `HeadLookPresenter`). Past that the head holds over one shoulder and does not flip sides until the look comes back inside 60°.
- **Strafe.** The drawn body faces the look direction and plays the 8-way set. Used while aiming, locked on, swinging or throwing (plus a short linger), and whenever travel is further from the look direction than the state allows.

One number decides it: **how far the drawn body may turn away from the look direction.** Starting values, all in `FacingRules`: guest 180°, Diddy 120° (so his body never shows its back to where he can hit), 90° with the flashlight on, 0° while aiming, locked on or attacking. 20° of hysteresis at the boundary.

Standing still, the body keeps its facing while the head and chest follow the look. Past 70° off, or shortly after stopping, the body realigns to the look direction: a smooth turn in phase 2, stepping clips in phase 4. That realign is what keeps a standing Diddy honest about where his swing will go.

The drawn body's yaw is owned by one new class, `BodyFacing`, which takes over `TurnBody` (dodge pivots and swing square-ups become inputs to it, with their existing rates from `EvadeRules` and `MeleeAssistRules`). Turn rates start at 720°/s walking, 540°/s running, 360°/s sprinting.

Bots need no change: their look direction is already their travel direction, so they gain the lean and the stepping turns for free.

Network: aiming and lock-on are owner-only today, so phase 2 adds one owner-written cosmetic byte, `PresentationFlags` (bit 0 aiming, bit 1 locked on), following the owner-written `FlashlightPitch`. No gameplay code may read it. Adding a NetworkVariable changes the spawn data, so bump the protocol string in `RecoveryLedger.cs` (`PH-NGO-GAMEPLAY-11` today).

### 3.3 Pose core

- **Blend spaces.** A blend space returns a short weighted list of clips (at most four). All are sampled at one shared stride phase, and the phase advances by the weighted clip durations. For that to work every locomotion loop must start on the same foot, which the bake arranges (3.4).
  - Travel sets, blended by speed: walk → jog → sprint for guests; Diddy's own walk → run; hurt; oil-slowed; crouched.
  - Strafe set, blended by direction and speed: the four walk clips and eight jog clips, adjacent directions only. The seam where the hips flip between the forward family and the backward family switches with hysteresis, not by blending across it.
  - Rate is speed ÷ the blended clip speed, clamped to 0.8–1.2 once stride warping exists (phase 3) and 0.7–1.35 until then.
- **Inertialization** replaces the two-slot cross-fade. When the target pose changes abruptly (stance switch, set switch, an action starting, a ragdoll ending), the difference between what was on screen and the new target is captured per bone, with its velocity, and decayed to zero by a critically damped spring (half-life about 0.06–0.1 s). One sample set per frame however many changes stack up, and an interrupted transition cannot pop, because a new capture starts from what is on screen. Changes inside a blend space do not need it. Reset on teleports and role changes.
- **Layers with soft masks.** Per-bone weights instead of on/off (`spine_01` 0.3, `spine_02` 0.6, `spine_03` 0.85, neck and arms 1). Flinches become additive (the clip's difference from its first frame), so the run's torso motion survives a hit.
- `MotionDriver.CurrentKey` stays and reports the heaviest clip, so tests and diagnostics keep their meaning.

New code, kept small and separate: `Motion/PoseBuffer.cs`, `Motion/Inertializer.cs`, `Motion/BlendSpace.cs`, `Motion/LocomotionGraph.cs`, `Motion/BodyFacing.cs`, `Motion/FootGrounding.cs`, and the pure rules `Gameplay/LocomotionRules.cs`, `FacingRules.cs`, `GroundingRules.cs`, `DistanceMatchRules.cs`. The special states `SelectBase` handles today (death, the 360 Deal, vault, oil slide, swim, mechanics, stun) stay as they are and feed the same blender.

### 3.4 Pack format 2 and the bake

Magic `PHMOTN02`. The loader reads both formats so old packs keep working until they are rebaked, and `MotionPack.Sample` keeps its signature (the menu, selection stage, cutscenes and NPCs call it directly).

Per clip, on top of today's fields:

- **Foot contact windows** for each foot, detected from the source feet's height and speed.
- **Phase offset** so every locomotion loop starts on a left-foot plant.
- **Root curves** for transition clips: distance travelled and yaw turned over time, recorded before the bake removes the travel.
- **Additive reference** flag.
- **Smaller storage.** Rotations as three 16-bit numbers (6 bytes, down from 16), a single key for a bone that does not move in the clip (about a quarter of all tracks today), kept packed in memory and decoded when sampled.

New manifest options: `mirror` (make a right-hand clip from the left-hand one, so strafes and turns match), `rootCurves`, and a `recovered:` source for Diddy's own clips (phase 1).

**One roster.** `MotionPackRoster` lists every pack with its rig path and a profile: `full` for anything a player can be, `npc` for crowd-only rigs (only the clips `AmbientNpc` plays). `MotionBake.BakeEveryPack` bakes the roster. A test fails if a pack on disk is missing from the roster or lacks a key its profile needs.

Expected size: about 1.7 MB per full pack at today's clip count, about 2.1 MB with the new clips, so roughly 158 MB → under 80 MB, less with NPC profiles. Confirm in phase 0.

### 3.5 Transitions without sliding

- **Distance matching.** A start clip is not played by the clock. Its time is whatever time has the same baked distance as the character has actually travelled since setting off. The feet cannot slide by construction. Because the capsule reaches full speed in one tick, the clip's wind-up frames pass in a blink; that is accepted, and it gets better by itself if phase 6 happens.
- **Stops.** The capsule stops dead, so there is no distance to match. The stop plays the settle part of a stop clip in place, chosen by which foot is forward, and the drawn body is allowed to run on up to 10 cm past the capsule and spring back.
- **Direction reversals.** A plant and push-off as a quick lean and foot plant. The full pivot clip only looks right with phase 6.
- **Turning on the spot.** Turn clips carry a yaw curve; the drawn body's yaw follows the clip's curve scaled to the exact angle left, so the feet step and do not slide. Moving interrupts it cleanly.

### 3.6 Grounding

Runs inside `SkeletalActionPresentation.LateUpdate`, right after the pose is written, so everything from order 160 up sees the final hips.

1. The drawn body's height follows the capsule through a short spring (about 0.1 s), so a 0.4 m step up is a glide.
2. One ray per foot finds the ground height and normal. The pelvis drops to let the lower foot reach (clamped −0.35 to +0.1 m). Legs are solved with `TwoBoneIK`, the knee kept on its animated side, the ankle tilted to the ground (at most 25°).
3. **Foot lock.** While a clip's contact window says a foot is down, its world position is held. It lets go with a short blend when the window ends or the error passes 12 cm.
4. **Stride warp.** Foot targets are scaled along the travel direction (0.8–1.25) so the stride matches the speed before the playback rate has to change. **Orientation warp** turns the hips toward travel and counter-turns the spine for the in-between strafe angles.

Off while swimming, seated, carried, downed, rolling, vaulting, ragdolled or dead, each with a blend. Level of detail: everything for the local player and the three nearest visible characters within 15 m on PC; local player only on a phone; height smoothing only beyond that; nothing for a character no camera sees.

### 3.7 Budget

Phase 0 measures today's cost with a profiler marker round `SkeletalActionPresentation.LateUpdate`. Starting targets, to be corrected by that baseline: 0.10 ms per fully detailed character on the dev PC, 1.0 ms a frame for all characters and the crowd, no allocations per frame.

## 4. Phases

Sizes are relative (S, M, L). Each phase ends with the checks in section 6.

### Phase 0 — Baseline, tools and packs (M). Nothing looks different.

1. **Locomotion gym**: an explicit play test (`Editor/LocomotionGym.cs`) in the small `NetworkTest` scene. It builds its own geometry at run time (flat run, 15° and 30° ramps, eight 20 cm stairs, a 15 cm kerb, 1, 2 and 4 m ledges) and drives one guest and one Diddy through a fixed course: stand, walk, jog, full run, stop; circle strafe; reverse; figure of eight; look around standing; stairs up and down; ramp; jump; each drop; crouch through all of it; hurt; oil-slowed. Drive movement from a component's `Update`, not the test coroutine, and guard teleports.
2. **Meters** written to `Recordings/Locomotion_2026-11/<label>/metrics.tsv` per course segment: foot slide (cm a planted foot moves, and as a share of travel), pops (frames where a bone's turning speed jumps), feet under or over the ground, the largest vertical speed of the hips on stairs, and milliseconds per character.
3. **Review output**: fixed side, front and top cameras rendered from LateUpdate at an order above 210, a strip per segment, and a 30–40 s clip through the existing ffmpeg recorder.
4. Record the **baseline** with today's code.
5. `MotionPackRoster`, `MotionBake.BakeEveryPack`, pack format 2 (loader for both), contact windows, phase offsets, `mirror`. Rebake every pack with no clip changes.
6. Headless tests: format 2 round trip against format 1 within tolerance; roster test.

Done when: the baseline numbers and clip exist; all 36 packs load in format 2; `MotionPackTests`, `MotionDriverFollowsReplicatedGameplayState`, `CrouchMotionTests` and `SwimmingTests` pass unchanged; the pack folder size is recorded.

### Phase 1 — Pose core, and Diddy on one system (L)

1. `PoseBuffer`, soft masks, additive flinch, one bone write per frame.
2. `Inertializer` in place of the cross-fade.
3. Blend spaces for the 8-way set, with `walk_b/l/r` finally used at low speed and the mirrored strafes.
4. **Diddy's clips into his pack**: an editor tool samples the recovered idle, walk, run and axe swing at 30 fps on the hunter rig and adds them as `k_idle`, `k_walk` (2.16 m/s), `k_run` (5.25 m/s) and `k_axe`. Compare bone world positions between the old playback and the pack at ten times per clip; if any bone is more than 5 mm off, that bone animates position and needs a position track. Apply the arm fix at bake time and delete `RelaxHunterArms` only after a side-by-side render matches. Then the legacy component is switched off in matches (the menu pose keeps it).
5. Update the tests that expect `"legacy"` for Diddy.

Player sees: no pops; Diddy no longer changes style when he sidesteps; slow sidesteps walk and do not slow-motion jog.

Done when: pop count on the course is zero; no playback rate above 1.35×; slide in the strafe set at 4.5 m/s and below is at or under 8%; Diddy's idle, walk and run match the old look in a side-by-side strip.

### Phase 2 — Facing, turning and leaning (L)

1. `FacingRules`, `BodyFacing` (taking over `TurnBody`), `PresentationFlags`, protocol bump.
2. Travel sets by speed for guests, Diddy, hurt, oil-slowed and crouched. This needs four clips from section 5: a fast hurt gait, `drunk_run_forward`, a crouched run, and the sprint strafes for the strafe set.
3. Lean: roll into turns from turn rate × speed (up to 8° jogging, 12° sprinting), pitch into speeding up and braking (up to 6°), on the pelvis with half taken back out in the spine so the head stays level, through a 0.12 s spring.
4. Chest share of the look in `HeadLookPresenter`, and the over-the-shoulder side rule.
5. Standing realign as a smooth turn (stepping comes in phase 4).
6. Audit what hangs under the visual roots and must keep the look direction (flashlight beam, aim origins, name tags). Reparent or counter-turn.
7. Dev switch `PH_FACING=look` forces the strafe stance everywhere, for the comparison clip in section 7.
8. Rewrite the direction part of `MotionDriverFollowsReplicatedGameplayState`: strafe clips are asserted with the aim flag set, travel facing separately.

Player sees: items 3 to 6 of section 1.

Done when: slide at 6 m/s in any direction is at or under 5% in the travel stance; standing and looking around does not turn the body inside 70°; a remote client shows the same stance as the owner (two-process check, or the reconnect probe); both comparison clips are recorded.

### Phase 3 — Feet on the ground (L)

Build in this order, each behind its own switch: height spring, foot placement and pelvis drop, foot lock, stride warp, orientation warp, slope lean. Then spot checks on real ground: the Detroit mansion stairs, the Freakwood Hills slopes, the Cristal Lake woods, the NYC subway stairs, the pool edge.

Player sees: item 7 of section 1.

Done when: a planted foot moves at most 2 cm on flat ground at every course speed; feet are within 2 cm of the surface on the 20° ramp and the stairs; the hips' largest vertical speed on stairs drops by at least half; no knee flips in the strips; cost is inside the budget.

### Phase 4 — Starts, stops, turns and a living idle (M)

1. Root curves in the bake; `DistanceMatchRules`.
2. Starts for walk, jog and sprint; stop settles (left and right foot); the quick reversal.
3. Stepping turns on the spot (45°, 90°, 180°, both ways; crouched; hurt), driving `BodyFacing`. Bots get them too, since their capsule already turns in place.
4. Crouch down and stand up as clips.
5. Idle life: two or three idle variations and a look-around on a slow random timer taken from server time and the player id (so all peers agree), and breathing after a long run: an exertion value that rises with sprinting and chase heat and fades in about 8 s, blending in a breathing layer.

Player sees: item 8 of section 1.

Done when: starts and turns keep slide at or under 3 cm per step; a 180° standing turn shows steps and no rotation of a planted foot; every transition can be interrupted on any frame without a pop.

### Phase 5 — Air, landings and vaults (M)

1. Standing jump and running jump as different clips chosen by speed; the rise and fall poses blended by vertical speed, replacing the held last frame.
2. Landings for every drop: a procedural knee and hip dip sized by the fall (the camera already dips), a run-through landing clip when moving, the hard landing kept for 3.2 m and up, a roll shown when landing hard at speed.
3. Vaults: hands placed on the obstacle with `TwoBoneIK` from its top edge, the clip stretched to the real distance, a different clip for a low hurdle and a tall one, and a real dive clip for the back-window dive. The capsule's straight-line path gets an ease in and out with the same total time, on the host.

Player sees: item 9 of section 1.

Done when: jump, 1 m, 2 m and 4 m drops and both vault heights show no held frame and no foot under the floor on landing; `HouseEscapesDiveBraceAndArmsFull`, the swim climb-out and `AirMotionRulesTests` still pass.

### Phase 6 — Weight in real movement (M, opt-in, changes how the game plays)

Only if the user says yes after seeing phases 1 to 4 (section 7).

1. `GameConfig`: `moveAcceleration`, `moveBraking`, default off (today's instant behaviour).
2. Planar velocity becomes simulation state: kept per player on the host, added to `MovementSnapshot`, stored in each `PredictedFrame`, restored before replay, zeroed on every mode change and epoch reset. Bots go through the same code.
3. Starting values to try: full speed in about 0.15 s, stop in about 0.12 s, direction changes at the same rate.
4. Stops and pivots switch to true distance matching.
5. Checks: headless prediction tests, the two-process validation (needs the validation build and its disk space), and `Tools/UnityJob/ai-bench.sh` before and after for win rates and chase lengths.

Done when: prediction corrections under induced lag are no more frequent than before, the bench is inside the agreed band, and the user has played it.

### Phase 7 — Everyone else, sound, phone, clean-up (M)

1. `AmbientNpc`, `MainMenuStage`, `SurvivorSelectionStage` and `CutscenePuppet` use the shared blender, so their clip changes stop popping. `ApplyClip` stops allocating.
2. Footsteps: for a visible character within 20 m, the step sound fires when the clip's contact window opens, if the distance cadence owes a step within 0.12 s. Otherwise the cadence fires as today. Hearing ranges and decision counts do not change.
3. Phone tiers measured with `PH_EMULATE_PHONE`, then on a device when one is available.
4. Remove the legacy path and its switch. Update `Assets/_Project/Animation/README.md` and add `LOCOMOTION.md` beside it.
5. A final 60–90 s reel on real maps.

## 5. Clips to add

All from `Downloads/mix engine/public/assets/animations/mixamo-all` (UE5 Quinn skeleton, the same source as today's set). File names are `Mixamo_<name>_mixamo_Motion.Fbx`. These are candidates: pick by eye with `MotionBrowse` stick sheets, then `MotionPreview` on the real rigs, as the door-kick pass did.

| Need | Candidates | Phase |
|---|---|---|
| Fast hurt gait | `injured_jog`, or sprint legs with `injured_run` arms through `upperBodySource` | 2 |
| Faster oil-slowed gait | `drunk_run_forward`, `drunk_run_backward` | 2 |
| Crouched run | `crouched_run`, `crouch_running`, `crouch_run_backwards` | 2 |
| Sprint strafes | `sprint_left`, `sprint_right`, `sprint_backward`, `sprint_forward_left/right`, `sprint_backward_left/right` | 2 |
| Starts | `idle_to_running`, `idle_to_sprint`, `female_start_walking` | 4 |
| Stops | `run_to_stop`, `run_to_stop_1_`, `run_to_stop_2_`, `running_to_stop`, `standing_run_forward_stop`, `female_stop_walking`, `crouch_stop_walking` | 4 |
| Reversal | `running_turn_180`, `quick_180_turn`, `sprint_turn` | 4 |
| Turns on the spot | `left_turn_90`, `right_turn_90`, `left_turn_45`, `Standing_Turn_Left_90_1_`, `Standing_Turn_Right_90`; crouched `crouch_turn_left_90`, `crouch_turn_right_90`; hurt `injured_turn_left`, `injured_turn_right` | 4 |
| Crouch down, stand up | `Standing_Idle_To_Crouch`, `Crouch_To_Standing_Idle`, `crouched_to_standing`, `crouched_to_sprinting` | 4 |
| Idle life | `breathing_idle`, `weight_shift`, `look_around`, `nervously_look_around`, `standing_idle_02_looking`, `neutral_idle` | 4 |
| Out of breath | `running_tired` (upper body), `breathing_idle` played faster | 4 |
| Jumps | `Standing_Jump_Running`, `running_jump`, `jump_loop`, `jump_down` | 5 |
| Landings | `landing`, `falling_to_landing`, `hard_landing`, `fall_a_land_to_run_forward`, `Standing_Jump_Running_Landing`, `falling_to_roll` | 5 |
| Vault and dive | `jump_over`, `run_to_dive`, `standing_dive_forward` | 5 |
| Stairs (only if the foot placement alone is not enough) | `ascending_stairs`, `descending_stairs`, `running_up_stairs` | 3 |

The parkour folder next to it (`omen-parkour-locomotion`) has a few more vaults, but the swim pass found those files use a different skeleton with no reference pose. Prefer the twins in `mixamo-all`.

About 45 clips, roughly 45–60 s of new animation per full pack.

## 6. Measuring and reviewing

**Every phase**

- The gym course with the old path and the new path, `metrics.tsv` for both, and the difference written into `Recordings/Locomotion_2026-11/<phase>/summary.md`.
- The same 30–40 s clip from the same three cameras, old and new.
- `local_check.py both`, the headless fixtures for the rules touched, and these Unity fixtures: `MotionPackTests`, `MotionDriverFollowsReplicatedGameplayState`, `CrouchMotionTests`, `FullerCharacterMotionTests`, `AnimationMechanicsTests` (rules and scene), `SwimmingTests`, `EvadeAndAxePlayTests`, the ragdoll tests, `HouseEscapeTests`, `AaaPolishTests`, `CC4SurvivorTests`, `SurvivorSelectionTests`, `MainMenuStageTests`, `MatchCutsceneTests`. Run play tests in batches of about twelve per Unity process, give a test expected to fail its own process, and end every filter list with a throwaway name.

**New headless fixtures**: `InertializerTests` (continuous at the switch, gone after the settle time), `BlendSpaceTests` (weights sum to one, phase continuous across gait changes), `FacingRulesTests` (stance per state, hysteresis, shoulder side), `LocomotionRulesTests` (rates inside the clamps for every speed and set), `DistanceMatchRulesTests`, `GroundingRulesTests` (lock and release), pack format round trip.

**What the meters cannot judge.** Whether it looks good. Each phase's clip goes to the user, and nothing is called finished on numbers alone.

## 7. Decisions that are yours

None of these block phases 0 and 1.

1. **Movement style. Decided 2026-11-20: the new style (the body runs where it goes), after the user watched `movement_styles_2026-11-20.mp4`.** It is the default; `PH_FACING=look` keeps the old style for footage until phase 7 removes the switch. Phase 2 builds both and films both: the body runs where you steer (recommended; it is how GTA V and God of War 2018 move, it lets a fleeing guest look back at Diddy, and it removes the fast-forward backpedal without touching balance), or the body always faces the camera as it does today. If you keep today's style, a second question follows: slow down backing up and strafing (a balance change), or keep full speed and lean on sprint-strafe clips.
2. **Weight in real movement (phase 6).** Off unless you say yes after seeing phases 1 to 4. It changes chases by tenths of a second.
3. **How far Diddy's body may turn from where he looks.** Starts at 120°. Lower reads more honest to guests; higher uses his own walk more.
4. **Where to stop.** Phases 0 to 4 are the core. 5 to 7 are worth doing but each can wait.

## 8. Traps from earlier sessions

- A camera that renders from a coroutine or a default-order LateUpdate sees the pose before order 150 runs. Render from LateUpdate at a high order.
- Test coroutines tick faster than game frames. Wait on `Time.frameCount` and time loops with `Time.time`. A teleport makes observed speed huge.
- A failed or timed-out play test poisons later tests in the same Unity process: they finish in a few seconds and may pass falsely.
- `BodyRagdoll` lifts the visual root off the capsule and blends back over 0.45 s. `BodyFacing` and the grounding pass must stand down while it runs, and the ragdoll's end is an inertialization capture.
- Presenters that add offsets (`DealCarryPresenter`, `HeadLookPresenter`, `ImpactPosePresenter`) guard against a frame where nothing re-posed the rig. Keep posing every frame for any character one of them is active on, whatever the level of detail says.
- A carried guest's rig hangs under Diddy's visual root. Anything that searches bones by name must stop at another character's root.
- `HeadLookPresenter` clamps against the chest. Once the chest shares the look, keep one owner for the total so the two do not add up twice.
- The stand-in `Survivor` rig failed to load its mesh in batch mode on 2026-11-09, which is why its pack is stale. The roster test will flag it; fix the load or bake that pack in an editor run.
- The local player driven as a bot breaks the camera follow. Use `SetReviewPredictionInput` for owner-side course runs.
- `ControllerRulesTests` fails any non-editor script that reads the triggers directly.
- The two-process validation needs a 2.5 GB development build and paged badly at full texture quality on this PC; the notes for making it pass are in the animation mechanics memory.
- A new scene without baked navigation hangs in `MinimapHud.TakeSnapshot`. The gym builds its geometry inside `NetworkTest` for that reason.

## 9. Not in this plan

- New movement abilities: mantling, climbing, sliding, a guest sprint. They are gameplay, not animation.
- Any change to speeds.
- Replacing the pack system with Unity's Animator or Playables. The packs are what let 36 rigs share clips and let every peer pose from server time, and the pieces above fit them.
- Motion matching. It needs a large, consistent motion-capture set; this library is single clips.
- Faces, cloth and hair.
