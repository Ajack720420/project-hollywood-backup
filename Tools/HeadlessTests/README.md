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
| `GameplayRulesTests` | Footstep cadence at 30 to 240 fps and 30 Hz network rates, heartbeat, oil slide (no overshoot), arsenal timers, receipts, announcements, combat feedback curves. |
| `TouchControlRulesTests` | Phone and tablet touch controls: move stick deadzone, rim and sprint; look turns that are the same at any resolution; one-frame presses; every HUD ability cell has a touch button. |
| `PhoneGraphicsTests` | Phone graphics tier: 900p render cap, phone presets (half-size textures at Medium), ambient occlusion and bloom tiers, and the phone light budget (nearest lights, no flicker at the edge, never over what a phone shades). |
| `OcclusionBakeRulesTests` | The occlusion bake's sorting: moving parts stay out, see-through, small and switched-off pieces never occlude, the view volume fits the walkable area; drift guards against the bots' movers and the receipt gates' fence. |
| `ControllerRulesTests` | Controllers on Android: an Escape right after B is the controller's echo, the trigger override's offsets and bits match Unity's own, and only `GameControls` reads triggers directly. |
| `AutoResolutionRulesTests` | Auto resolution on phones: steps down on slow seconds, undoes steps that don't help, probes back up with a doubling wait, never below 540p, thermal caps, hitch windows dropped. |
| `RateClockTests` | A solo match's network-clock deadlines and actions (door jams, hiding-spot locks, stations, attacks, vaults) freeze with a pause and speed up with the fast-forward. |
| `CrossplayInviteTests` | PC and Android invites: a whole pasted invite or lobby line still yields its join code or LAN address and port. |
| `HarnessIntegrityTests` | Shims behave like Unity; mirrors still match their source. |
| *(the project's own)* | `OnlineFoundationTests`, `NetBuildStampEditModeTests`, `UniqueItemTests` from `Assets/_Project/Scripts/Editor`, unchanged. |

## Adding coverage

1. Pure rule file (no MonoBehaviour, no physics query, no scene): add it to the first `<ItemGroup>` in
   `HeadlessTests.csproj`. If it needs a missing `UnityEngine` member, add that member to the shim, following
   Unity's reference source.
2. An existing Editor test file that only uses those files: add it to the second `<ItemGroup>`. It keeps running in
   Unity's Test Runner too.
3. New tests: put them in `Tests/`.

Anything that needs physics, scenes, prefabs, NGO sessions or rendering stays in Unity's Test Runner
(`Assets/_Project/Scripts/Editor`).
