# Headless rules tests

Runs Project Hollywood's pure gameplay and networking rules, and their NUnit tests, on plain .NET, with no Unity
editor or license. GitHub Actions runs it on every push that touches `Assets/_Project/Scripts`
(`.github/workflows/headless-tests.yml`). It takes about a minute, compared with opening the editor.

```
dotnet test Tools/HeadlessTests/HeadlessTests.csproj
```

You need the .NET 8 SDK. Unity never sees this folder, because it is outside `Assets/`.

## How it works

- `HeadlessTests.csproj` compiles the game's own `.cs` files **in place** from `Assets/_Project/Scripts`. Nothing
  is copied, so the tests always run the code Unity runs.
- `Shims/UnityEngineShim.cs` reimplements the slice of `UnityEngine` those files use (`Mathf`, `Vector2/3`,
  `Quaternion`, `PlayerPrefs`, `JsonUtility`, ...). The math follows Unity's published C# reference source.
  Engine-only APIs (physics, components) exist only so the code compiles; they throw `NotSupportedException` if called.
- `Shims/NetcodeShim.cs` stands in for `Unity.Netcode` / `Unity.Collections`. Its `BufferSerializer` records and
  replays values, so a `NetworkSerialize` that skips or reorders a field fails here as it would desync in NGO.
  `FixedString*Bytes` throws on over-long text, as the editor's collection checks do.
- `Shims/ProjectStubs.cs` mirrors a few project types that live in engine-bound files. `HarnessIntegrityTests`
  parses the real source and fails if a mirror drifts.

## What the tests cover

| Suite | Guards |
| --- | --- |
| `NetworkSerializationContractTests` | Every replicated struct, found by reflection: round-trips all fields, and `Equals` sees every field (NetworkVariable only sends values `Equals` reports as changed). New structs are covered automatically. |
| `JoinTicketTests` | Name cleaning (5,000 fuzzed hostile names: no rich text, invisible or control characters, fits `FixedString64Bytes`, idempotent) and join-ticket decoding of hostile payloads. |
| `RecoveryLedgerTests` | Reconnect reservations: owner-only, single use, a grace window that cannot be extended; the host's reused snapshot writes every field every time. |
| `NetworkingRulesTests` | Attempt limiter, kick bans, disconnect classification and the host-silence notice, lobby proofs, quick-play ranking, Steam connect strings, voice routing and mutes, movement sequence wraparound. |
| `MovementInputBufferTests` | The host's movement input buffer: one input per tick, a late input holds the player still and is caught up, a stalling host loses no inputs, a jittery phone connection builds up no lag, and sending inputs early never buys speed. |
| `JumpRulesTests` | Shared PC/Android jump timing: a 140 ms landing buffer, 100 ms edge grace, one jump per press, cancellation during blocked movement, and restoring pending input from a movement snapshot for replay. |
| `AutoDoorRulesTests` | A run toward a house entrance opens it only from outside, within 2.2 m, with a path through the doorway. Inside approaches, crouching, walking, running past/away, other floors and distant approaches stay manual. |
| `AutoPickupRulesTests`, `GameplayAssistPreferenceTests` | Saved, independent pickup/load/door switches; no automatic melee replacement or energy-drink use; gadget/ray refills; and avoiding pickups that increase carried slowdown. |
| `InteractionSelectionRulesTests` | Usable actions take priority over explanations; distance/facing still choose between actions; vault/window prompts use the current keyboard, controller or touch bindings and expose the phone USE button. |
| `GameplayRulesTests` | Footstep cadence at 30 to 240 fps and 30 Hz network rates, heartbeat, oil slide (no overshoot), arsenal timers, receipts, announcements, combat feedback curves. |
| `TouchControlRulesTests` | Phone and tablet touch controls: move stick deadzone, rim and sprint; look turns that are the same at any resolution; one-frame presses; every HUD ability cell has a touch button. |
| `TouchInputStateTests` | The real touch state and gameplay input: bottle press/hold/release, interruption cleanup, pointer ownership, latched voice/emotes, and controller isolation. Only the input-device selector and engine clock/screen are substituted. |
| `PhoneGraphicsTests` | Phone graphics tier: 900p render cap, phone presets (half-size textures at Medium), ambient occlusion and bloom tiers, and the phone light budget (nearest lights, no flicker at the edge, never over what a phone shades). |
| `OcclusionBakeRulesTests` | The occlusion bake's sorting: moving parts stay out, see-through, small and switched-off pieces never occlude, the view volume fits the walkable area; drift guards against the bots' movers and the receipt gates' fence. |
| `ControllerRulesTests` | Controllers on Android: an Escape right after B is the controller's echo, the trigger override's offsets and bits match Unity's own, and only `GameControls` reads triggers directly. |
| `AutoResolutionRulesTests` | Auto resolution on phones: steps down on slow seconds, undoes steps that don't help, probes back up with a doubling wait, never below 540p, thermal caps, hitch windows dropped. |
| `RateClockTests` | A solo match's network-clock deadlines and actions (door jams, hiding-spot locks, stations, attacks, vaults) freeze with a pause and speed up with the fast-forward. |
| `CrossplayInviteTests` | PC and Android invites: a whole pasted invite or lobby line still yields its join code or LAN address and port. |
| `CharacterUnlockRulesTests` | Unlockable survivors: starters for a new player, a locked pick never asked for, CHANGE CHARACTER skipping locked ones, earning by matches and by matches with other people, saves from before unlocks keeping the launch roster, a newer build's keys surviving, outside grants, and `PlayerProgress` saving and announcing each unlock once. |
| `HangoutTvRecentTests` | The TV remote's RECENT list: newest first, one entry per page, at most 8, unsafe and private pages never kept, titles made plain and one line (no cut emoji), search words for untitled searches, and a hand-edited save cleaned on load. |
| `HarnessIntegrityTests` | Shims behave like Unity; mirrors still match their source. |
| *(the project's own)* | `OnlineFoundationTests`, `NetBuildStampEditModeTests`, `UniqueItemTests` from `Assets/_Project/Scripts/Editor`, unchanged. |

The shared movement and interaction changes also have engine tests in `SharedGameplayUsabilityTests` (Unity EditMode).
They run the actual movement method with `CharacterController` collisions for landing jumps, edge grace, cancellation
and low ceilings; exercise the real interaction query with walls and range limits; and round-trip the movement input
cancellation flag and jump windows with Netcode's buffer writer/reader. These physics tests do not run in this .NET harness.

`ControllerMenuPlayTests.AutoDoorEntryRunsFromOutsideButInsideStillNeedsUse` also runs a hosted match with a house
entrance. It drives the actual server movement path, checks automatic outside entry and manual inside USE, keeps an
already-open door open, and verifies intervening walls, braces, jams, lockdown and the existing inside-close brace rule.
Automatic entry runs on the host and replicates through the existing door state on PC and Android; it adds no input RPC.

`ControllerMenuPlayTests.ConvenienceSettingsAndPickupsRespectEachPlayerAndTheirLoadout` opens Gameplay > Pickup & Doors
in a hosted match, changes saved settings and checks that the owner's choices do not change another character's options.
It then checks automatic and manual pickup, held-weapon selection, melee replacement, load protection, energy drinks,
walls, inventory limits and ray caches. These switches are sent through an owner-only settings RPC; pickup and door
actions remain host-authoritative. A nearby scan also handles enabling auto-pickup while already beside an item.

The convenience regression pass also checks that automatic spatula pickup emits no temporary weapon switches,
an unusable traitor bat does not block a nearby medkit, pickups pause while menu input is cancelled, and consecutive
scans respect their interval. Gadget pickup now applies the same wall and floor checks to manual and automatic
collection. Remote characters stay manual until their owner's settings arrive; despawning clears assist state.
The menu regression checks that help follows selection, shows the current interact binding, fits its panel, and marks
the selected tab; graphics-enabled runs save a menu preview to `../Porting/ControllerMenus/Captures/pickup_doors_polished.png`.

The pickup, load-protection and auto-door switches default to On. Pickups are checked within 1.25 m every 0.15 seconds;
receipt objectives, interactions that consume items and searches stay deliberate. These checks do not replace a device
or full crossplay playtest.

## Adding coverage

1. Pure rule file (no MonoBehaviour, no physics query, no scene): add it to the first `<ItemGroup>` in
   `HeadlessTests.csproj`. If it needs a missing `UnityEngine` member, add that member to the shim, following
   Unity's reference source.
2. An existing Editor test file that only uses those files: add it to the second `<ItemGroup>`. It keeps running in
   Unity's Test Runner too.
3. New tests: put them in `Tests/`.

Anything that needs physics, scenes, prefabs, NGO sessions or rendering stays in Unity's Test Runner
(`Assets/_Project/Scripts/Editor`).
