# Clearer match objectives and messages

The guest loop is now presented as **find a receipt → send it at a payphone → escape through an open gate**. The objective follows the player's current task across the desktop role card, objective card, map and phone summary. Traitors see their own objective.

- Replaced burned-line and tip-off messages with direct phone-move and gate-location updates.
- Standardized objective language on “receipts sent” and “payphone,” including interaction prompts and booth signs.
- Receipt sends, moved phones, stuns and other routine events use a small feed. A send and its phone move are combined. Phones show the latest feed update.
- Major gate changes replace the current banner immediately. Pending warnings are bounded and expire, so old instructions do not play after the objective changes.
- The objective card switches from receipt progress to **escaped / needed to win** when the gate sequence starts. The starting guest count now replicates so clients and late joiners see the same target as the host.
- Removed inactive receipt and payphone markers during the escape stage. Diddy's first gate marker remains hidden until the existing reveal delay expires.
- Kept the open exit instruction visible while another gate is opening. The smoke offer appears as a contextual interaction hint.
- Simplified the opening guide, help page, loading tip and results summary. Explained the two-minute escape window and the shorter last call after the team secures its win.

No balance constants, objective requirements, AI decisions, gate selection, interaction durations or escape rules were changed. The first gate still opens after six seconds and is revealed to Diddy after eight seconds.

The polish pass makes the next action larger and adds a dark objective card. Progress sits beneath the action. The card moves below the timer on narrow layouts rather than shrinking to a 150-pixel column. Routine notices have their own background below the objective, and phone summaries have enough height for wrapped directions and progress.

Fixed the following presentation bugs:

- Downed, carried, trapped, escaped and spectating players now receive instructions appropriate to their state. Escape progress tells the guest to stay at the gate.
- Dropping or sending a receipt, dying or starting the gate sequence dismisses the pickup card immediately. Picking the same receipt back up shows fresh directions.
- Hiding the HUD hides its intro, announcements, notices and progress panels consistently.
- Repeated identical announcements do not restart an active banner. New matches clear transient messages and progress animations.
- Unopened world gate markers say when they open; open gates show the direction and distance to the exit.
- The goal-complete label identifies the guests' goal on Diddy's and the traitor's HUD.
- Objective directions, marker labels and counters are reused until their visible state changes, reducing per-frame string allocations.

Validation: all 490 active headless tests passed (three existing skips). Windows and Android player source compiled against the installed Unity libraries. All 17 Unity EditMode integration tests passed, including role/state instructions, delayed gate information, second gate, escape target, small phone widths, popup lifecycle, repeated announcements and HUD visibility. Native renders and test results for the polish pass are in `Recordings/CasualHudPolish_2026-10-30/` and `Logs/CasualHudPolishTests.xml`.

These changes are in the Unity source project. Existing packaged Windows/Android builds have not been replaced.
