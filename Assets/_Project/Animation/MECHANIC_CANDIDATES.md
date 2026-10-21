# Selected animations for the proposed mechanics

**Status (2026-10-20): integrated.** 29 of the 30 candidates are in `motion_manifest.json`, baked into both runtime
packs and driven by the mechanics described in [ANIMATION_MECHANICS.md](ANIMATION_MECHANICS.md). `oil_balance_fall` was
measured and left out: its actor starts on a ledge (pelvis 2.19 m above the floor) and falls about 1.2 m, so it cannot play
on flat ground; the puddle slip (`oil_slip`) and the stumble (`oil_stumble_back`, whose end pose is the get-up's first
frame) cover the knockdown instead. Trims and settings were chosen from `MechanicMotionReview` measurements in
`Recordings/MechanicAnimationBake_2026-10-20/`. The text below is the original preparation note.

30 additional source FBXs (102,999,312 bytes, about 98 MiB) are in `Source/`. Only the selected clips were copied from the local MIX animation collection. Original source paths and SHA-256 checksums are recorded in [mechanic_candidates.json](mechanic_candidates.json).

| System | Keys |
|---|---|
| Oil reactions | `oil_slip`, `oil_balance_fall`, `oil_stumble_back`, `oil_get_up` |
| Emotes | `emote_silly_dance`, `emote_chicken`, `emote_point`, `emote_clap`, `emote_shrug`, `emote_taunt`, `emote_cheer`, `emote_victory` |
| Seating and drinks | `seat_enter`, `seat_idle`, `seat_exit`, `seat_drink` |
| Store interactions | `store_carry`, `store_push_enter`, `store_push_loop`, `store_push_exit`, `store_search_high`, `store_search_pockets` |
| Dodge | `dodge_forward`, `dodge_left`, `dodge_right` |
| Reactions and ambient characters | `react_fear`, `react_disappointed`, `ambient_talk`, `ambient_seated_talk`, `ambient_phone` |

Existing standing drinking (`interact_heal`), pickup, door, oil-slide and vault source clips are reused; they are not copied again. The forward dodge is a dive roll; left/right are matching standing step/lean evades. No eating source clip was added.

These are imported candidates, not new active gameplay states. `motion_manifest.json`, the current runtime motion packs, and the main scene are unchanged by this preparation. Proposed loop/root/height settings in the candidate inventory require review before baking. The compatible source skeleton does not imply finalized retargeting, hand alignment, loop seams or gameplay contact times.

Source-preview note: the clap file includes seated entry/exit frames around standing applause. Trim the standing section or layer its upper body; the full source is not a ready-made standing loop. The Claude handoff records this explicitly.

`MotionImportSettings` already imports this Source folder as Generic with animation compression off. Use **Tools → Project Hollywood → Audit mechanic animation candidates** to verify imports. Audit output and source contact sheets are in `Recordings/MechanicAnimationCandidates_2026-10-20/`. SHA-256 source-copy verification is performed by `Tools/prepare_mechanic_animation_candidates.py`; it resolves only this explicit selection and refuses to overwrite a different existing asset.

The source files come from the same local Mixamo collection used by the project's current motion manifest. Their original names and paths are retained in the inventory for provenance; the top-level external-library README's CC0 description concerns its Quaternius packs, which are not part of this selection.

The complete mechanics handoff is [CLAUDE_ANIMATION_MECHANICS_PROMPT.md](../../../CLAUDE_ANIMATION_MECHANICS_PROMPT.md) at the Unity project root. Follow the existing [motion pipeline notes](README.md) when baking onto the Hunter and Survivor rigs.
