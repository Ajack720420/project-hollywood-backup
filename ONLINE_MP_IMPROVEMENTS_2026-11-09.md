# Online multiplayer improvements — 9 November 2026

Find a Match now uses one protected operation from the first search through joining or opening a new lobby. It always requests fresh results, including immediately after using the public browser's REFRESH button.

- Searches that fail report the error and stop. They no longer fall through into hosting.
- Quick Play joins the fullest lobby for the selected opponent (AI Diddy/co-op or Player Diddy), tries at most three distinct lobbies, and then hosts with the selected map and opponent.
- Failed joins must finish closing their connection before another join or a fallback host can start. A connection still closing after three seconds stops the attempt with a clear message.
- Invalid, full, empty-host and duplicate listings do not consume repeated join attempts.
- CANCEL SEARCH appears in the existing menu connection controls. Cancellation prevents later steps and ignores late replies, including late errors. The connection stays protected while an outstanding service request settles and the session closes.
- Public joins clear previous leave/reconnect state and only offer a retry target after a successful join.
- A late browser refresh respects closing the page or navigating away. A failed Quick Join rebuilds the browser so old lobby buttons disappear.

## Implementation

`NetQuickPlayFlow` contains the shared asynchronous search/join/fallback sequence. `SessionController` holds its connection lock across that entire sequence, with shared internal join/host methods. `SessionModels` contains the existing result and listing types so the rule tests compile the actual declarations rather than copies.

## Validation

- Starting headless suite: 1,063 passed, four skipped, zero failures.
- Updated headless suite: 1,079 passed, four skipped, zero failures. New cases cover fresh searches, mode selection, duplicate listings, bounded retries, shutdown ordering, service failures and cancellation at every asynchronous step.
- Runtime and editor compilation against this project's installed Unity/package assemblies: zero errors.
- Focused Unity suite: 30 passed, zero skipped, zero failures. It covers the actual menu, connection lock, cancellation, retrying after cancellation, co-op host capacity, fresh results during the browser cooldown, failed searches and late browser replies, alongside the existing online foundation, upgrade and disconnect checks.

Evidence is saved under `Recordings/OnlineMP_2026-11-09/`: `baseline.trx`, `online-mp.trx`, and `unity-online-final.xml` with its corresponding log.

This pass changes the project source. It does not replace existing Windows, Android or iOS builds. Live Relay matches and physical phone suspend/resume were not exercised in this pass; the controlled service replies test the failure and timing paths without depending on cloud timing. Build peers from the same updated source before testing crossplay.
