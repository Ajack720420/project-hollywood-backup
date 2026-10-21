# Prompt for Claude: implement mechanics using the selected animations

Work directly in this Unity project: `C:\Users\aubre\Downloads\ProjectHollywood (1)\ProjectHollywoodUnity`.

Implement the gameplay systems below using the curated animation assets already added to this project. Complete the actual features, wire them into the main level, and validate them. Make routine implementation choices yourself. Preserve ongoing unrelated work in this shared checkout.

## What is already prepared

- Exactly **30 new source FBXs**, about **98 MiB**, have been copied into `Assets/_Project/Animation/Source/<key>.fbx`. Do not import the entire external animation library or add speculative packs.
- `Assets/_Project/Animation/mechanic_candidates.json` is the authoritative candidate inventory. Each entry records the asset path, original source, SHA-256, intended system and proposed bake settings.
- Existing animations are referenced rather than duplicated: `interact_heal` supplies a standing drinking motion; `interact_pickup`, `interact_door`, `oil_slide`, and `vault` already exist in the active pack.
- The new files are imported source candidates. They have **not** been added to `motion_manifest.json`, baked into the runtime packs, or hooked to new mechanics. Source-skeleton compatibility is checked; final retargeted poses, hand placement, timing, transition alignment, and loop seams still require visual review. The candidate `loop`, `rootMode`, and `yMode` values are starting proposals.
- Source import report and contact sheets: `Recordings/MechanicAnimationCandidates_2026-10-20/`. See `import_audit.tsv`, `verification.txt`, `source_contact_sheet_*.png`, and `browse_list.txt`. Sheets show ten rows each, in browse-list order, with side/front views at six times per clip. Sheet 0 starts at list entry 1, sheet 1 at 11, and sheet 2 at 21.

## Read the current implementation first

Read any applicable AGENTS.md, then:

- `Assets/_Project/Animation/README.md` and `motion_manifest.json`.
- `Assets/_Project/Scripts/Editor/MotionBake.cs`, `MotionImportSettings.cs`, `MotionBrowse.cs`, `MotionPreview.cs`, and the motion tests.
- `Assets/_Project/Scripts/Motion/MotionDriver.cs`, `MotionPack.cs`, `MotionRigBinding.cs`.
- `Assets/_Project/Scripts/Player/NetworkPlayerCharacter.cs` and its `Actions`, `OilArsenal`, `Prediction`, `Recovery`, and `UniqueItems` partials.
- `Assets/_Project/Scripts/Gameplay/CharacterAction.cs`, `InteractionPresentation.cs`, and the existing item/configuration rules.
- `Assets/_Project/Scripts/Player/GameControls.cs`, `RuntimePlayerSettings`, existing prompt/UI/input conventions, and `Assets/_Project/Scripts/Interaction/IInteractable.cs`.
- The main scene `Assets/_Project/Scenes/DetroitNeighborhood.unity`. Inspect existing Combover seating, cup/food props, Wal-Debt checkout areas, carts, shelves, pickups, and functional hiding spots.

The game uses Netcode for GameObjects. The existing motion layer samples compact rig-specific binary packs and reads replicated gameplay state. It does not move the character controller or apply damage. Recovered character meshes use custom rigs; do not assume these FBXs can be assigned directly to a Humanoid Animator.

`MotionBake` currently reads `Assets/_Project/Animation/Source/<entry.key>.fbx`; the manifest `source` field records provenance and is not the bake input path. Its source mapping expects the UE5 Quinn bone names. The existing import postprocessor already gives this Source folder Generic, uncompressed animation imports.

## Selected clip keys and required mechanics

### 1. Emote wheel and celebrations

Keys: `emote_silly_dance`, `emote_chicken`, `emote_point`, `emote_clap`, `emote_shrug`, `emote_taunt`, `emote_cheer`, `emote_victory`. `react_disappointed` may also be exposed as an emote.

Source review note: `emote_clap` includes a seated lead-in/out around a standing applause section. Trim to the standing section (roughly 0.75–2.7 seconds as a first preview range) or use an upper-body mask over the current base pose; do not loop the entire untrimmed file as a standing emote. Recheck the loop seam after baking.

Build a usable emote selector for keyboard/mouse and controller, following the existing input/settings UI. Replicate the chosen key or validated enum, sequence and start time so other players see the same performance. Loop dances/clapping only after checking seams. Stop cleanly on player movement, attacks, damage/stun, oil control, entering a hiding spot, elimination, respawn, or disconnect. Prevent request spam. Emotes must not grant movement, combat or invulnerability advantages. Add a round-end celebration where appropriate. A pointing animation by itself is not a gameplay ping; add a ping only if it is deliberately implemented with server validation.

### 2. Physical baby-oil reactions

Keys: `oil_slip`, `oil_balance_fall`, `oil_stumble_back`, `oil_get_up`; reuse existing `oil_slide`, drunk movement and glossy oil-coat effects.

Integrate a readable slip/stagger and recovery sequence with the actual oil state machine. Preview which fall end pose matches the get-up start; trim or blend as needed. Keep existing oil drag/rush and immunity rules coherent. If adding knockdown, represent it explicitly in server-authoritative state with bounded duration, cancellation rules, recovery, and protection against endless stun chains. Do not let animation curves push the capsule, tunnel through geometry, apply damage, or extend control indefinitely. Every peer must see the correct phase when joining or observing mid-action. Preserve the clear satirical baby-oil bottle and existing glossy spray effect.

### 3. Usable Combover seats and drinks

Keys: `seat_enter`, `seat_idle`, `seat_exit`, `seat_drink`; reuse standing `interact_heal` motion as a drinking source without coupling drink consumption to medkit use.

Add authored seat and hand/prop anchors to suitable existing restaurant tables/booths. Reserve seats on the server so two players cannot occupy the same place. Collision-check approach and exit positions; reject invalid seats, clear occupancy on death/disconnect, and allow a reliable exit/cancel. Align the animated pelvis to the actual seat without disabling collisions globally. Add a usable drink pickup/consumable with a visible attached cup, a server-confirmed consume point, inventory consumption exactly once, and a modest configurable benefit within the current health/stamina rules. Interrupted drinking must not duplicate items or benefits. Support seated and standing use. The selected library does not include a validated eating clip; do not present drinking as a finished burger-eating animation.

### 4. Wal-Debt carry, search and cart activities

Keys: `store_carry`, `store_push_enter`, `store_push_loop`, `store_push_exit`, `store_search_high`, `store_search_pockets`; reuse existing pickup animation.

Create a small, usable set of interactions: carry/drop a supply carton, search suitable containers/shelf locations for existing supported supplies, and push/release one usable shopping cart. Reuse the current props and satire branding. Carrying and pushing clips are general motions, so fit grip/hand anchors to the actual object and blend with locomotion where appropriate. Search-high reaches upward; pocket-search searches the actor's own pockets. Preview both and map them to suitable interactions rather than forcing pocket-search onto a world container. The server owns reservations, carried-object identity, loot grants, movement limits and cart collision. Prevent double grants, two simultaneous owners, wall clipping and abandonment softlocks. Keep this focused on functional interactions instead of adding an unrelated economy.

### 5. Forward roll and lateral dodges for chases

Keys: `dodge_forward`, `dodge_left`, `dodge_right`.

Implement bounded, collision-aware dodge movement with configurable stamina cost, cooldown and role eligibility. The server validates the request and controls displacement; the motion layer presents it. Respect current prediction/reconciliation and explicitly resolve conflicts with vaults, oil pulls/slides, hiding, stun, attacks and death. Do not add invulnerability by default. The forward candidate is a dive roll; left/right candidates are matching standing step/lean evades, not prone rolls. Fit each movement envelope to its real animation rather than using the same roll displacement for all directions. These standing side evades were selected after source preview showed the plain `roll_left` clip starts on the ground.

### 6. Character reactions and modest ambient NPC activity

Keys: `react_fear`, `react_disappointed`, `ambient_talk`, `ambient_seated_talk`, `ambient_phone`; reuse seating and carry clips where suitable.

Add readable fear/disappointment reactions at appropriate existing events with sensible cooldowns and cancellation. Add a small number of ambient customers/workers in Combover/Wal-Debt using authored activity anchors and a simple idle/activity state machine. NPC phone/talking motions need any visible prop attachments. They must not occupy player seats, block hiding spots/exits, count as human players, consume player spawns, or distort match win conditions. If NPCs are networked, use a dedicated NPC identity/state rather than registering fake players. Preserve the horror/comedy tone and keep processing modest.

## Implementation and validation requirements

1. Review the source candidates, append the needed keys to the active motion manifest, and bake for both current character rigs using the existing pipeline. Preserve all preexisting entries. Choose trims, root removal, pelvis-height policy, layer masks and transition priorities from actual previews. Review target-rig contact sheets to catch twisted limbs, clipping, foot sliding and hand misalignment.
2. Extend the current replicated action/presentation architecture. Server code decides resources, cooldowns, seat/cart occupancy, grants, damage and movement. Clients request actions and render replicated states. Animation events must not become client-authoritative gameplay decisions. Preserve existing combat contact times.
3. Keep the scene and existing store/restaurant art intact. Add only necessary interaction components, anchors and demonstrator props. Do not regenerate the whole neighborhood or overwrite other people's scene changes. Detect an external scene-file change before saving a loaded scene.
4. Support existing keyboard/mouse and controller flows, contextual prompts, cancellation, death/respawn and disconnect cleanup. Give players useful feedback when an action is unavailable.
5. Validate in host/client multiplayer, including a remote observer and join-in-progress where state persists. Check duplicate requests, simultaneous seat/cart use, interrupted consumables, blocked exits, collision-limited dodges, resource exhaustion and death during each action. Confirm solo play and existing oil, combat, hiding, pickups and vaulting still work. Run the relevant existing motion/gameplay tests plus focused tests for the new rules.
6. Deliver the integrated features, a concise controls/mechanics document, target-rig/gameplay screenshots or short recordings, test results, and any genuine remaining limitations. Clearly distinguish source import, retargeted animation playback, working mechanics, and a rebuilt Windows executable. Do not claim a build was updated unless you actually build and validate it.

Implement in coherent stages: animation integration first, then emotes/oil, seats/drinks, store interactions, dodge, and ambient activity. Continue until all the requested systems are wired and reviewed; do not stop at scaffolding or a plan.
