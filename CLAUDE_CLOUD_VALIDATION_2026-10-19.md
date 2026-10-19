# Claude Cloud validation — 19 October 2026

Validated in the local Unity 6000.5.3f1 project on Windows.

## Cloud work included

All three published Cloud branch tips were included in local `main`:

- `claude/lucid-hypatia-1c1ryk` — `0847ef0`: hunter hearing, lead memory, pursuit and hiding-place searches, plus the earlier gameplay revisions.
- `claude/epic-gauss-7rljxt` — `6f42019`: travel allowances to prevent bot overshoot during slow frames.
- `claude/vigilant-goodall-ck1o7k` — `2f1dc55`: player-name cleaning, rules tests/CI, and objective drops when a carrier disconnects.

## Problems found and fixed locally

1. **Heard hiding sounds could send the hunter into a solid cupboard.** Investigations now target its walkable entrance. A hosted Unity test confirms the hunter reaches the occupied hiding place and finds the survivor.
2. **Automatic matches bypassed the host hunter's travel allowance.** That mode controls the ordinary owner avatar without setting `IsBot`. Its server movement now applies the same allowance. The regression test reproduces sixteen physics steps from one decision and confirms a 0.25 m command stops within 0.20–0.30 m; before the fix it travelled about 0.69 m.
3. **Doors could swing into bots, and a conservative retreat could repeat forever.** Opening requests now check the moving leaf's actual sweep, choose physically reachable waiting points, and open from the safe retreat position before replanning. The physical controller completed all eight houses and the two slow-frame door trials.

Added real Unity integration tests for rematch spawn separation, hearing through a wall, hiding-place searches, objective recovery after despawn, owner movement allowances, and door sweep geometry. The shared test fixture disables reflection probes only when running without a graphics device. The door stress assertion now records the actor position immediately before the synchronous opening request.

## Final results

| Check | Result |
| --- | --- |
| Selected Unity regressions, including hosted gameplay, navigation, physical house tour and door safety | **124 passed, 0 failed** |
| Unity automatic-match owner movement regression (`-botMatch`) | **1 passed** |
| Unity combat/equipment test with Direct3D graphics enabled | **1 passed** |
| `Tools/LogicTests` | **15 passed** |
| `Tools/HeadlessTests`, Release | **152 passed, 3 skipped, 0 failed** |
| Runtime scripts with player defines and real installed Unity/package references | **Compiled successfully, 0 errors** |

The three rules-test skips are intentional: `MovementCommand`, `MovementSnapshot` and `MatchResultSummary` do not implement `IEquatable`, so their `IEquatable` change-detection checks do not apply. The ordinary serialization tests still run.

The final Unity runs completed without source changes during execution. Raw logs, NUnit XML, source snapshots and guard reports remain locally in `../Porting/ClaudeCloudValidation20261019/`:

- `regression_final_20261019_183121`
- `owner_budget_final_20261019_183639`
- `rendered_combat_final_20261019_182934`
- `player_compile.log` and `player_compile.json`

## Scope

Unity checks used real scenes, hosted sessions, controllers and physics. The separate .NET rules suite uses its documented shims. This verifies the exercised systems; a complete match across remote PCs, sustained frame-rate profiling, and a fresh standalone game build were outside this validation. An earlier unrestricted suite was stopped by the memory guard; the final selected runs above completed successfully.

Run the new tests from Unity's Test Runner in the EditMode tab. The owner regression requires launching Unity with `-botMatch`; the combat/equipment test requires a graphics device. The two .NET suites can be rerun with the commands in their respective READMEs.
