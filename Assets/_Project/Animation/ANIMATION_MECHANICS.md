# Animation mechanics — controls and rules

Emotes, oil footing, Combover seats and sodas, Wal-Debt carry/search/cart, dodges, reactions and ambient staff. All of
them are host-authoritative: a player's game only sends a request; the host checks it, owns every timer, resource,
reservation and movement step, and replicates the result (`NetworkPlayerCharacter.BodyAction`, `Hold`, `StaminaPercent`,
`SodaCount`, and `MatchStateNetwork.MechanicsProp0-3` / `MechanicsShelves`). Animations only present that state.

## Controls

| Action | Keyboard & mouse | Controller | Who |
|---|---|---|---|
| Emote wheel | Hold **J**, move the mouse (or press **1-9**), release | Hold **View/Share**, right stick, release | Everyone |
| Dodge | **Left Alt** (+ A/D for a side evade, otherwise a forward dive roll) | **Left-stick press** (+ stick left/right) | Guests (hunter dodging is off by default) |
| Drink a soda | **R** | **D-pad left** | Guests |
| Sit / stand up, pour a soda, pick up / put down a carton, restock or search a shelf, push / let go of the cart | **F** | **X / Square** | Guests (anyone may sit or push the cart) |

Standing up also works by holding any direction (or jump) for 0.3 s. The interact prompt names the action, and refused
requests show a short notice (seat taken, hands full, too winded, shelf picked clean, no room to stand up...).
The F1 field guide lists the new keys.

## Rules

- **Emotes** (cheer, silly dance, point, applaud, shrug, chicken dance, taunt, disappointed, victory). Allowed while playing
  or on the results screen, standing still with free hands. Rate limited (0.6 s apart, at most 4 per 8 s). Moving, jumping,
  attacking, taking damage, a stun, an oil pull, hiding, elimination, a teleport/respawn or leaving ends one. They never move
  the capsule or protect anyone. Loops (dances, applause) last 9 s. At the end of a match living winners play the victory
  pose and living losers the disappointed shrug.
- **Oil footing.** A fresh coat of baby oil makes a guest stagger (no lock). Moving through a slick for 0.55 s, or a second
  direct splash while already oiled, knocks the guest down: fall, a moment on the floor, get up (3.1 s for a slip, 3.6 s for
  the stumble). No movement while down; damage lands normally and skips straight to the get-up; an oil pull replaces it.
  After getting up the guest is immune to another knockdown for 8 s. Cooking oil repels it like any other oil.
- **Seats.** 14 Combover chairs (two more belong to ambient customers). The host reserves a seat for one sitter; a second
  claim is refused. Sitting slides the capsule from a collision-checked approach point onto the seat while the sit-down
  plays; the visual pelvis is fitted onto the cushion. Standing up uses the approach point or a side exit, whichever is
  clear; with every exit blocked the guest stays seated and is told why. A hit, a stun, an oil pull, an attack, elimination,
  the round ending or a disconnect stands the sitter up at once (or frees the seat). Sitters can still be hit.
- **Sodas.** Pour one at the Combover fountain (carry one at a time; 30 s refill per guest). Drink standing (upper body,
  cup in the left hand) or seated (seated sip, right hand; the held weapon is stowed for the sip): +10 health up to the maximum and full stamina, applied once at
  the halfway point. Interrupted before that, the soda is kept; a second request while drinking does nothing. With no soda,
  the guest pats down their own pockets instead.
- **Supply cartons** (Wal-Debt stockroom, 3). One carrier at a time, carried at 78 % speed with both hands, weapon stowed (no attacks,
  emotes, dodges, sits or vaults; doors still open). Put it down on clear floor in front, or take it to a picked-clean shelf
  to restock it at once (the carton is used up and returns to the stockroom after 60 s). Dropped automatically, where the
  carrier stands, on a hit, a pull, elimination or disconnect. Cartons have no blocking collision, so they never block a
  door, a hiding spot or bot navigation.
- **Shelf searches** (4: pharmacy → medkit, drinks cooler → energy drink, cooking-oil shelf → cooking oil, backstock → bat).
  2.8 s reaching search, reserved for one searcher; the item is granted once, on completion, only if the guest can carry it.
  Moving or any interruption cancels it with nothing granted and the shelf untouched. A searched shelf restocks after 75 s
  (or with a carton). Searching an empty shelf gets a disappointed shrug.
- **Shopping cart** (one, Wal-Debt). One pusher, weapon stowed, both hands pinned to the handle bar by arm IK. Steers toward the camera at up to 120°/s, 3.1 m/s forward, half speed
  backing up. Every step sweeps the cart box and the pusher's capsule: it never overlaps a wall, shelf or player, and it
  cannot leave the store. Let go with interact; it stays where it stopped for everyone. A hit, death or disconnect lets go
  at once. It is excluded from the bot navigation bake and carves the navmesh while parked.
- **Dodges.** Forward dive roll 3.6 m over 1.35 s; side evades 1.8 m over 0.75 s (distances and curves measured from the
  clips). 34 stamina each (100 max, refills at 22/s after 0.9 s), 1.1 s cooldown after a dodge ends. The host casts the
  capsule along the path first and moves it with the character controller, so walls and players stop it early. No
  invulnerability; a hit does not cancel the roll. Not while carrying, pushing, seated, attacking, vaulting, being pulled,
  rushing or knocked down. Tunable in `Resources/MechanicsTuning.asset` (cost, cooldown, which roles may dodge).
- **Reactions.** Guests flinch in fear when the hunter steps into view within 7 m after being away 6 s, or a teammate is
  eliminated beside them (20 s cooldown). A hunter recovering from a bat stun shakes his head (12 s cooldown). Reactions play
  full-body when standing still and on the upper body while moving.
- **Ambient staff and customers** (5: Combover cashier, two seated customers, Wal-Debt cashier, a shopper on the phone).
  Local presentation only: no network object, no collider, never a player, a spawn, a player seat or a hiding-spot user.
  Every peer picks the same activity from the server clock (talk, idle, phone call with a phone prop, seated chat), and they
  cower when the hunter comes close. Far or off-screen ones update a few times a second.

## Where things are

- Rules and tuning: `Scripts/Gameplay/MechanicsRules.cs`, `MechanicsTuning.cs` (+ `Resources/MechanicsTuning.asset`).
- Host logic: `Scripts/Player/NetworkPlayerCharacter.Mechanics.cs` (state, interrupts, emotes, oil, reactions, input),
  `.Seating.cs`, `.StoreProps.cs`, `.Dodge.cs`; world props `Scripts/Interaction/MechanicsWorldDirector.cs`,
  `SeatInteractable`, `SodaFountainInteractable`, `ShelfSearchSpot`, `SupplyCartonProp`, `ShoppingCartProp`;
  `Networking/MatchStateNetwork.Mechanics.cs`; `Gameplay/OilFooting.cs`.
- Presentation: `Scripts/Motion/MotionDriver.cs` (mechanic base clips, upper-body layers, seat pelvis fit),
  `Player/MechanicsPresentation.cs` (hands, soda cup, cart-handle arm IK); weapon presenters hide held items while
  `NetworkPlayerCharacter.HandsOccupiedByMechanics`, `UI/MechanicsHud.cs` (emote wheel, stamina, soda),
  `Gameplay/AmbientNpc.cs`, `Gameplay/MechanicsPropMeshes.cs`.
- Scene layer: root "16 Animation mechanics — seats, sodas, Wal-Debt props and staff" in DetroitNeighborhood, built by
  `Scripts/Editor/Expansion/AnimationMechanicsPass.cs` (replaceable; it refuses to save if existing collision or network
  identities change, or if the scene changed on disk meanwhile).
- Tests: `Scripts/Editor/AnimationMechanicsTests.cs` (rules, scene contract, two hosted play tests) and the explicit
  two-process `AnimationMechanicsNetworkTests.cs` (needs `MechanicsValidationBuild.Build`). The editor hosts; a development
  build joins as a guest through `MechanicsReviewProbe` and checks everything on its side: the host's emote on its rig,
  its own emote/dodge/seat/soda/cart requests, the contested seat, spam limits, and a mid-match drop + rejoin through the
  normal recovery path (fresh players cannot join a running match), which must show the seated bot, the looping applause,
  a remote carrier's carton, the parked cart and the restocking shelf; then a disconnect while carrying frees the carton.
  On one 14 GB PC the guest runs quarter-resolution textures with longer transport/approval timeouts (probe only) so it
  does not page; shipped settings are unchanged.
