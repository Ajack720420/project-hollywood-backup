# Hangout open world — implementation plan (version 2)

Version 2, 2026-11-18. It replaces version 1 (2026-11-16) completely. Version 1 kept all four maps loaded inside one world; the user turned that down. Their words:

> "its like a three minute drive to each map ... and each map u go into its a loading screen in between the open world and the four levels on phones so it works on phones"

## Status, 2026-11-18 (Opus, this repo, nothing committed)

Built from this plan in one session. What differs from the plan is marked "Deviation".

- **Runtime:** `Gameplay/HangoutWorldLayout.cs` (all numbers; roads planned as straights and arcs from a hashed seed; ground height function with level pads at each road's end and swamp pools), `WorldTripRules.cs` (+ the replicated `WorldTripState`), `PerimeterGates.cs` (the raid uses it now), `WorldExitGate.cs`, `WorldScatter.cs`, `WorldRegionAtmosphere.cs`, `WorldMapTexture.cs`, `Networking/MatchStateNetwork.World.cs`, `Player/NetworkPlayerCharacter.World.cs`, `UI/WorldTripHud.cs`, `UI/PlayerMenuUI.HangoutWorld.cs`. Edits behind the open-world flag in the files listed in 6.2, plus `GameplayBrightness.RegionFog`, `VoiceChatDirector` (stays on the line through a trip's loading screen), `MapMarkers` (gates on the map), `MapSelectionUI` (OPEN WORLD button in the hangout flow), `FogDetailCullingProcessor` (lists the world).
- **Editor:** `Editor/HangoutWorld/HangoutWorldBuilder.cs` + partials `.Terrain .Roads .Hub .Towns .Lands .Gates`, `HangoutWorldValidation.cs` (Run, Capture), `HangoutWorldPlayTests.cs`. Shader `HangoutWorld/Shaders/WorldGround.shader` (grass/dirt/snow/sand blended by vertex colour). `PhoneDrawSurvey` takes `PHONE_SURVEY_MAP=HangoutWorld`.
- **Tests:** headless `HangoutWorldLayoutTests`, `WorldTripRulesTests`, `VehicleRulesOpenWorldTests`. Play tests: `HangoutWorldOpensWithCarsAtTheSquare`, `HangoutWorldCarReachesEachGate`, `HangoutWorldTripCancelsWhenEveryoneBacksOut`, `HangoutWorldTripTo{TheWhiteParty,Detroit,CristalLake,Freakwood}AndBack`, `HangoutWorldSingleMapHangoutHasNoExitGate`.
- **Deviation, RouteLength:** 6,800 m, not 6,000. The headless test drives each road with the open-world car numbers: a perfect flat-out run took 2:33 at 6,000 m and takes 2:53 at 6,800 m; real driving lands near 3:00.
- **Deviation, houses:** no `WhitePartyBuilder.HouseKit.cs`. The house kit is in `HangoutWorldBuilder.Towns.cs`: shared meshes (one per width/storeys/stoop) with an LOD box, walls in the White Party's painted-window facade textures (read only), modelled sills and lintels lined up with the painted bays, cornices, stone bases, stoops with iron railings, doors under lit transoms; apartment blocks with water towers and shopfronts. The eight colour variants of 7.2 are facade tints. Nothing under `Assets/_Project/WhiteParty` changes.
- **Deviation, trees:** drawn by GPU instancing (`WorldScatter`, placements in a .bytes file) with a cone/blob stand-in past 110 m (55 m on phones), trunk colliders made at load on every peer; not merged per chunk.
- **Deviation, corridor walls:** no wall colliders. The host brings anyone (and any car) past 344 m from every road back inside every quarter second (`HangoutWorldLayout.ClampToWorld`); the berm, trees and fog hide the edge.
- **Deviation, gate triggers:** checked by position on the host (`WorldTripRules.InBox`), not physics triggers.
- **Phase 0:** no survey run. The exit gate is chosen at runtime: the map's perimeter gate nearest `HangoutWorldLayout.MapExit` (White Party south, Detroit east (110, 0), Cristal Lake north, Freakwood east). The trip play tests check each one.
- **Not done:** phase 4's speed trap, the two-instance smoke run (5.2 phase 2 checks), a phone survey on a real device, occlusion bake.

## Status, 2026-11-18, second session (verification and fixes, nothing committed)

- **Trees fixed.** They drew as white shards lying across the roads. The tree FBXs (`Models/Mansion/StaticMeshes/Veg`, Synty Millionaire Mansions) carry a root rotation of 270° on X and a scale of 100–1,000, which `ImportKind` dropped, and they import with no materials. Now the root transform is kept, each model's foot is moved to the origin, each submesh gets bark or foliage by shape (the tallest-and-thinnest submesh is the trunk) using the pack's own textures under `Recovered/Textures/Millionaire_Mansions`, and the far stand-ins are fitted to each model's crown. The pack's "broken fir" is a fallen log, so the dead kind is now the second fir's trunk and branches without needles. `HangoutWorldBuilder.TreeLineup` (hw-chain `method:`) renders every kind near and far in daylight and writes `trees.txt`.
- **Review shots.** Outside play mode, instanced draws pile up from one shot to the next and draws aimed at one camera never show, so `Capture` and `TreeLineup` place temporary renderers per shot (`WorldScatter.BuildPreview`). The game itself still draws with instancing.
- **Map exit gate fixed.** The trigger 7 m outside the fence failed in Cristal Lake and Freakwood (what lies outside differs per map). It now covers the opened doorway (from 1 m inside the fence line to 6 m out; `ExitTriggerOut` 2.5, half depth 3.5), with its floor taken as the lowest surface under the gate.
- **Gates polished.** The Freakwood tunnel goes into a real hill: a height field round the portal in the world's ground material, rock where steep, a rock cutting and portal face, a mesh collider, and oaks and cypresses on top. Each gate's end wall now just fills its opening, and the flat white card is three layers of soft mist (`HW_GateMist.png`, generated, colour premultiplied: URP adds a transparent surface's emission without scaling it by alpha).
- **Audio leak fixed (`PartyMusicDirector`).** It started the map's speakers whenever its speaker list was empty. The open world has no party speakers, so it made a new "Bass drop floor" audio source every frame until FMOD ran out of channels ("Not enough memory or resources"), which would have broken all sound after a while in the open world. Now it starts once per map (reset on every scene change). `HangoutWorldOpensWithCarsAtTheSquare` checks there is at most one.
- **Play tests:** `HangoutWorldOpensWithCarsAtTheSquare` (the drive loop now steps in game time; 34 m/s on the Loop), `HangoutWorldCarReachesEachGate` (north 191 s, east 188 s, south 194 s, west 191 s), `HangoutWorldTripCancelsWhenEveryoneBacksOut`, the trips to the White Party (77 s from the gate in the editor), Cristal Lake (44–91 s) and Freakwood (29–49 s) and back, Detroit (324–430 s from the gate in the editor on this PC: the Detroit scene alone takes 5–6.5 minutes to load there; the test now waits up to 700 s) and back, and `HangoutWorldSingleMapHangoutHasNoExitGate` all pass. Regression: `HangoutCarsDriveCarryAndRunFriendsOver`, `HangoutRunsWithNoDiddyNoClockAndSlaps`, `PartyEventsPartyMusicAndTheLoadingScreen` and `FreakwoodHillsPlaysAReceiptsMatch` pass.
- **Speed trap (phase 4) built.** `Gameplay/SpeedTrapRules.cs` (the line at x 90 across the Loop's south straight, 250 m from the west bend; crossing either way on the road, teleports ignored; km/h; 40 km/h minimum; 4 s per car; the record logic and text) with `SpeedTrapState` replicated as `MatchStateNetwork.SpeedTrap` (inside protocol 12, which has not shipped). The host watches every driven car each frame (`TickSpeedTrapServer`), announces "SPEED TRAP · NAME 119 KM/H · NEW RECORD" (or the record to beat) and flashes the cameras on every peer (`SpeedTrapFlashRpc`, twice for a record). The board is kept in `HangoutSession.SpeedRecord`, so it survives trips and is cleared by any new session. `Gameplay/SpeedTrapBoard.cs` keeps the gantry's lines current and lights the lenses (plus a real light on a PC). The builder's `SpeedTrap()` makes the checkered line, the gantry with its black board read both ways, a camera over each direction's lanes, and a SPEED TRAP 200 M board on the way in. Headless `SpeedTrapRulesTests` (5); the open-world play test is clocked at 119 km/h and checks the board, and the Freakwood trip test checks a record comes back with the party.
- **Still not done:** a two-instance smoke run in a Windows build (real trip times; the editor's are far slower than a build's), a survey on a real phone, the occlusion bake.
- **Headless:** run from a scratch copy of `Tools/HeadlessTests` with an absolute `ScriptsRoot` and without `HangoutAimNpcTvRulesTests.cs` (another session's file that does not build headless). The 20 open-world tests pass.

The original hand-off text follows.

## 0. Read this first

**What gets built.**
- A new scene, `HangoutWorld`: the open world. Friends spawn at a hub of New York-style streets called Four Corners. A ring expressway, the Loop, goes round it, and four long roads leave it, one to each map. Each road is about a three-minute drive.
- At the end of each road is a gate. Driving or walking into it takes the whole party through a loading screen into that map, the normal map scene, as a hangout.
- Inside the map, the gate you arrived by is open. Going back out through it is another loading screen, back to the open world at the end of that map's road.
- Only one scene is ever loaded, so it works on phones.
- The single-map hangouts stay as they are.

**Rules that hold in every phase.**
1. The four map scenes are not edited and their builders are not changed. In a map, the open-world exit gate is opened at runtime, the same way the Feds raid already opens a gate.
2. The open-world scene is built for phones from the start (section 10). Only one scene is loaded at a time.
3. Everyone in a hangout is always in the same scene. A trip takes the whole party (section 5.1 says why).

**Working on this PC** (from earlier sessions, all still apply):
- Unity is `C:\Program Files\Unity\Hub\Editor\6000.5.3f1\Editor\Unity.exe`. One Unity at a time. Batch runs use `-force-d3d11`.
- Long Unity work runs detached: `powershell -File Tools/UnityJob/start.ps1 <chain>.sh <label> <steps>`. Wait on `tail -1 status.txt`, never with a foreground wait over 200 s.
- Run a compile check before every chain: `python Tools/CompileCheck/local_check.py both` (python is `C:\Program Files\Python311\python`).
- Never read a full-size screenshot. Run `bash Tools/ClaudeGuards/shrink.sh <image>` first.
- Do not edit anything under `Assets` while a Unity job runs.
- Generated scenes are never hand-edited. Change the builder and rebuild.
- The working tree has thousands of uncommitted files from other sessions. Do not commit unless the user asks.
- C: has about 16 GB free. Check `df -h /c` before each chain.

## 1. What the player gets

- HANGOUT page: a new first choice, **OPEN WORLD**, next to the existing pick-a-map hangout.
- You spawn at **Four Corners**: a paved square with parked cars, the hangout TV and a signpost to the four maps.
- **The Loop**: a four-lane ring road round the hub, about 1.6 km a lap. It is the place to open a car up.
- **Four roads**, each about three minutes at full speed. Each winds through several kinds of land: city, suburbs, countryside, forest, desert, snow. Section 8 lists them. New York-style houses in many variants line the city and suburb parts.
- **A gate at the end of each road**, styled for its map:

| Road | Gate | Map |
|---|---|---|
| North road | Stone railway viaduct with a skyline behind it | The White Party, NYC |
| East road | Rail underpass | Detroit |
| South road | Covered timber bridge into dark woods | Cristal Lake |
| West road | Tunnel into the hills | Freakwood Hills |

- **Going into a map**: drive or walk into the gate. Everyone sees a countdown: HEADING TO DETROIT IN 5, back out to cancel. Then a loading screen for everyone, and the party arrives just inside that map's gate, with cars parked there. The map works as a hangout does today: guns, slaps, tag, the TV, swimming, the D train, doors.
- **Coming back**: in the map, that gate stands open with an OPEN WORLD sign. Go through it, another countdown, another loading screen, and you are back at the end of that road, facing the hub.
- Pause menu in the open world: TRAVEL to Four Corners or to any road's end, for people on foot.

## 2. What the code looks like today (verified 2026-11-16 and 2026-11-18)

Line numbers are from those days. Re-check them before relying on them.

**Hangout**
- A hangout is `MatchPhase.Playing` with `MatchStateNetwork.HangoutMode` set: [MatchStateNetwork.Hangout.cs](Assets/_Project/Scripts/Networking/MatchStateNetwork.Hangout.cs). `HangoutMode` is read from the static `HangoutSession.Hosting` in `OnNetworkSpawn`. The static lives for the whole session, so a scene change keeps the room a hangout.
- `TickHangoutLobbyServer` opens the hangout as soon as anyone is registered. `BeginHangoutServer` spawns everyone at `survivorSpawnPoints` and puts cars out round those points.
- The host loads `SessionController.selectedGameplayScene` once, with `NetworkManager.SceneManager.LoadScene(scene, LoadSceneMode.Single)`: [SessionController.cs:240](Assets/_Project/Scripts/Networking/SessionController.cs:240). Nothing loads a second scene mid-session today. This plan adds that.
- The hangout map list is `SoloRules.Maps`: Freakwood Hills, Detroit, White Party, Cristal Lake ([SoloMatch.cs:64](Assets/_Project/Scripts/Gameplay/SoloMatch.cs:64), [MainMenuUI.Hangout.cs](Assets/_Project/Scripts/UI/MainMenuUI.Hangout.cs)).
- `GameConfig.maxPlayers` is 5. Netcode for GameObjects 2.13.0, tick rate 60, URP 17.5. Protocol string `PH-NGO-GAMEPLAY-11` in [RecoveryLedger.cs:18](Assets/_Project/Scripts/Networking/RecoveryLedger.cs:18).

**Changing scene mid-session (Netcode facts)**
- A `LoadSceneMode.Single` load moves every spawned NetworkObject with `DestroyWithScene == false` to DontDestroyOnLoad (`NetworkSceneManager.MoveObjectsToDontDestroyOnLoad`). Player objects made by connection approval are spawned that way, so **players survive a trip**. Their own NetworkVariables survive with them: chill mode, current gun, name.
- **Destroyed by a trip:** bots (`netObj.Spawn(true)`, [MatchStateNetwork.cs:480](Assets/_Project/Scripts/Networking/MatchStateNetwork.cs:480)), hangout cars (`Spawn(true)`), recovery proxies, and the scene's own `MatchStateNetwork` with everything on it (roster, tag, TV, voice channel id).
- The new scene's `MatchStateNetwork.OnNetworkSpawn` registers every character that already exists (`FindObjectsByType<NetworkPlayerCharacter>` → `RegisterSpawnedCharacterServer`). Names come from the admissions `SessionController` keeps.
- `OnNetworkSpawn` makes a fresh `VoiceChannelId` (a new GUID). Left alone, voice would switch channels on every trip.

**Loading screen** ([LoadingScreen.cs](Assets/_Project/Scripts/UI/LoadingScreen.cs))
- `LoadingScreen.Show(headline)` puts it up. It hides once the local player is spawned in a scene other than the menu. On a trip the player is spawned the whole time, so as it stands it would hide at once. It needs a "wait for this scene" mode (section 5.3).
- The tips are match tips.

**Cars**
- One runtime-registered network prefab with host-simulated arcade physics: [HangoutVehicle.cs](Assets/_Project/Scripts/Gameplay/HangoutVehicle.cs). Numbers are in [VehicleRules.cs](Assets/_Project/Scripts/Gameplay/VehicleRules.cs): `MaxForward` 22 m/s, `Accel` 9.
- Spawn spots must be "paved": `FootSurfaceProbe.Resolve(collider) == FootSurface.Concrete` ([HangoutVehicles.cs:139](Assets/_Project/Scripts/Gameplay/HangoutVehicles.cs:139)). The probe reads the material of the renderer next to the collider, then object names ("asphalt", "concrete" and "paving" count).
- Only cars have a fall rescue (`FallRespawnY` −25). Players have none.

**Gates in the maps**
- All four maps mark their perimeter gates the same way: pairs of objects named `Locked gate frame` 9 m apart under the root `05 Woodland buffer and security perimeter`, plus one `BoxCollider` named `Solid continuous boundary` per fence side. `ReceiptWorldPresenter.FindGates()` finds the gates.
- The raid already opens a gate at runtime: `ReceiptWorldPresenter.OpenGate` hides the short fence pieces in the doorway and splits the boundary collider round it ([ReceiptWorldPresenter.cs:530](Assets/_Project/Scripts/Gameplay/ReceiptWorldPresenter.cs:530), `GateHalfGap` 5.9). `RestoreGate` undoes it.
- Gates, in each map's coordinates:

| Map | Gates |
|---|---|
| White Party | (±72, 0), (0, ±72) |
| Freakwood Hills | (±80, 0), (−12, ±80) |
| Cristal Lake | (0, 105), (105, −48), (−30, −105), (−105, 34) |
| Detroit | on the expansion's polygon fence: confirm in phase 0 |

**Traps**
- `MinimapHud.TakeSnapshot` calls `BotNavigationWorld.EnsureReady()` during any Playing phase ([MinimapHud.cs:235](Assets/_Project/Scripts/UI/MinimapHud.cs:235)). With no baked nav asset for the scene, that builds a navmesh from all collision at a 3.8 cm voxel ([BotNavigationWorld.cs:29](Assets/_Project/Scripts/Player/BotNavigationWorld.cs:29)). In a world several kilometres across it would hang the game.
- `MapLandmarks.Current` falls back to Detroit's data for any scene it does not know ([MapLandmarks.cs:212](Assets/_Project/Scripts/Gameplay/MapLandmarks.cs:212)). The open world needs its own profile, or the map page, ambience and music read Detroit's spots.
- The night-lighting director installs itself in any scene with a root named `09 Night atmosphere and practical lights` and dresses lights by name (`NightLightingRules.Glows`: "Light source" gets a halo, a shaft and wet-road reflections on materials named like `WP_Asphalt`). The open world gets all of this by following those names.

**The New York house code**
- `WhitePartyBuilder` is one static partial class with static roots, materials and `rng`: [WhitePartyBuilder.cs](Assets/_Project/Scripts/Editor/WhiteParty/WhitePartyBuilder.cs). Mesh assets go to `const string Meshes` (line 33) through `Merged` → `SaveMesh`.
- Modelled facades: `PrewarFace(...)`, four styles from `StyleFor(kind, r)`, emitted by `Fx.Emit`: [WhitePartyBuilder.Architecture.cs](Assets/_Project/Scripts/Editor/WhiteParty/WhitePartyBuilder.Architecture.cs). `Fx.Emit` parents ledge snow to the static `snowRoot`. `PrewarFace` skips windows where the static `Footprints()` list puts a neighbour.
- Brownstones: `Brownstone(index, x0, x1, north)` builds the shell and the playable interior together ([WhitePartyBuilder.Brownstones.cs:53](Assets/_Project/Scripts/Editor/WhiteParty/WhitePartyBuilder.Brownstones.cs:53)). Its exterior helpers can be reused on their own: `WallBoxes`, `Courses`, `BrownstoneDressing`, `Cornice`, `WindowUnit`, `Stoop`, `FrontYard`.
- City blocks: a body box plus `CityFacades` on the visible sides, then roof, parapet, bulkhead, chimney stack and water tower ([WhitePartyBuilder.City.cs:37](Assets/_Project/Scripts/Editor/WhiteParty/WhitePartyBuilder.City.cs:37)).
- Known pitfall in this builder: never draw from its `rng` in new code paths, or the street's car and snow-mound pattern shifts.

**Phones and performance**
- The dev PC is a ROG Ally Z1 with 14 GB of memory shared with the GPU.
- Phone tools: `PhoneDrawSurvey` (env `PH_EMULATE_PHONE=1`, `PHONE_SURVEY_MAP`), `FogDetailCullingProcessor` (phone fog culling of static pieces), `HeavyPropMeshLods`, `AmbientNpc` phone draw distance, `PhoneLightBudget`.
- Earlier phone surveys per view: Freakwood 271–1243 draws and 0.9–2.0 M triangles; Detroit about 4,600 draws on the street.

## 3. Decisions

| # | Decision | Why |
|---|---|---|
| D1 | The open world is one generated scene, `HangoutWorld`, built by a new `HangoutWorldBuilder`. It is hosted like any map. | No new loading machinery for the world itself. |
| D2 | Going to a map is a whole-party trip: the host loads that map with `LoadSceneMode.Single`. Coming back loads `HangoutWorld` the same way. | Netcode keeps every peer in the host's scenes. To split the party, the host would have to hold several maps at once, which a phone cannot. |
| D3 | A trip is started by any guest entering a gate's trigger. It runs a 5 s countdown everyone sees, and it is cancelled if nobody is left in the trigger when the countdown ends. | Easy to do on purpose, hard to do by accident, and no vote screen. |
| D4 | The map scenes are not changed. A small runtime component opens the map's exit gate and adds its trigger and sign, but only in hangouts that started in the open world. | Matches and single-map hangouts stay exactly as they are. |
| D5 | Land is only built near roads: about 350 m either side of each road's centre line, plus the hub. Hills, tree walls and fog hide the edges, and invisible walls stop cars. | Five or more kilometres of road per map would otherwise mean a world tens of square kilometres in size. |
| D6 | The open world is night with a neutral grade (the user dislikes a blue night look). Fog and weather change along each road toward its map. | One sky keeps it cheap. The loading screen covers the jump to each map's own look. |
| D7 | The open world has no navmesh. `BotNavigationWorld.EnsureReady` refuses to build one there, and the minimap draws a schematic. | The minimap trap in section 2. Hangouts have no bots. |
| D8 | The New York houses come from a house kit: prefabs built once by calling the White Party facade code through a new partial file, with all output redirected to the open world's own folders. | Reuses the real generator and never touches the White Party's assets. |

## 4. World layout

World frame: +X east, +Z north, ground datum y = 0. All numbers live in the new runtime file `Gameplay/HangoutWorldLayout.cs` and are checked by headless tests. Treat them as starting values.

### 4.1 Hub and Loop

| Piece | Shape | Notes |
|---|---|---|
| Four Corners | 72 × 72 m square at the origin | Roundabout island of radius 9 with the signpost. Eight guest spawns off the carriageway, car bays, the TV. |
| Avenues | from the square's four sides out to the Loop | 14 m carriageway, 4.5 m sidewalks (the White Party's Blvd section). Lined with kit houses. |
| The Loop | stadium: straights at z = ±160 for x −160..160, semicircles of radius 160 centred on (±160, 0) | 16 m carriageway, 1.5 m shoulders, 1,645 m a lap. Crosses the avenues at grade at (0, ±160) and (±320, 0). |

### 4.2 The four roads

Each road starts where an avenue crosses the Loop and ends at its map gate.

- **Length:** `RouteLength`, starting at 6,000 m from Four Corners to the gate. At the open world's top speed (section 9) that is about 2:45–3:15 depending on driving. Tune it in phase 1 from a timed test drive; aim for 3:00 flat out.
- **Shape:** a smooth spline through control points kept in `HangoutWorldLayout`. Each road heads out in its compass direction and winds. Rules the layout tests enforce:
  - curve radius at least 220 m on the open stretches;
  - a bend at least every 900 m;
  - grades at most 6%;
  - at least one bridge or overpass per road;
  - the last 300 m slow down: radius 80 m, carriageway narrowing to 10 m, into the gate.
- **Section:** 14 m carriageway with 2 m shoulders outside towns; inside towns the avenue section with sidewalks.
- **Separation:** the corridors (350 m each side) of different roads never overlap, except inside the Loop.

### 4.3 Corridors and edges

- Ground exists within 350 m of each road centre line, and everywhere inside the Loop plus 300 m around it.
- An invisible wall 14 m tall runs along each corridor edge, with a berm, a tree wall or a cliff in front of it.
- Off-road driving is allowed anywhere inside a corridor.
- At the gate end, the corridor narrows into the gate set piece.

### 4.4 Gates

The far end of each gate set piece (underpass, viaduct, bridge, tunnel) is closed by a bright fog card and a wall. Inside it, across the road, is the trigger box: road width plus 4 m, 6 m high, 12 m deep. Just before the gate on the hub side is the road-end lot: a paved bay for six cars and the spawn point for people coming back from the map.

### 4.5 Map exit gates

Pick in phase 0, starting from these:

| Map | Exit gate (map coordinates) | Notes |
|---|---|---|
| The White Party | south gate (0, −72) | The Blvd runs on outside it. The police sawhorses and cruiser stand beyond the trigger, so they can stay. |
| Detroit | the gate whose outside is clearest (phase 0) | |
| Cristal Lake | north gate (0, 105), on the lodge drive | Use the west gate (−105, 34) if the dead car blocks the drive. |
| Freakwood Hills | east gate (80, 0), on Rodeo Drip | An asphalt strip already runs on outside it. |

### 4.6 Checks the layout tests enforce

- Every rule in 4.2.
- Corridors do not overlap.
- Each road's spline length, from Four Corners to its trigger, is within 5% of `RouteLength`.
- Spawns lie in the square, off the carriageway.
- Every road-end lot lies in its corridor and next to its road.

## 5. Trips between the open world and the maps

### 5.1 Why the whole party goes

In this game the host runs everyone's movement, and every door and hiding spot is part of a scene. Netcode makes every peer hold the same scenes as the host. If one friend went into Detroit while another stayed on the road, the host would have to hold both scenes, which is version 1's design, the one that does not fit a phone. So a trip moves everyone, and the countdown tells everyone where they are going.

### 5.2 Flow (host side, `MatchStateNetwork.World.cs`)

1. **Trigger.** A guest (on foot, driving, or riding) is inside a gate trigger, and no trip is running. The host starts a trip with destination, who started it, and an end time 5 s away. Replicate it in a NetworkVariable `WorldTrip`.
2. **Countdown.** Everyone's HUD shows HEADING TO DETROIT IN 5 · <NAME> IS AT THE GATE · BACK OUT TO CANCEL. When the time is up and no guest is in that trigger, the trip is cancelled with TRIP CANCELLED. The host can also cancel from the pause menu.
3. **Leave.**
   - The host saves the trip in the static `HangoutSession`: destination scene, arrival gate, voice channel id, and which car models had drivers.
   - Then: `HangoutVehicles.DespawnAllServer()` (riders are put on their feet), end tag, reset the TV, reset the downed-NPC list.
   - Send everyone `TripLoadingRpc(destination)`, which puts up the loading screen.
   - Call `NetworkManager.SceneManager.LoadScene(destination, LoadSceneMode.Single)`.
4. **Arrive.**
   - The new scene's `MatchStateNetwork` spawns. It keeps `HangoutMode` (static), takes the saved voice channel id instead of a new one, and registers the existing characters.
   - `BeginHangoutServer` spawns everyone at the arrival point instead of `survivorSpawnPoints`. In a map that is just inside the exit gate; in the open world it is that road's end lot. Search for free floor in rings, the way `WhitePartyBuilder.FreeFloor` does.
   - Cars go to the arrival point too: one per car that had a driver, same models, plus the usual count.
   - Clear the trip.
5. **Joining during a trip.** Refuse new joins from the countdown's last second until arrival, with the reason THE PARTY IS ON THE MOVE · TRY AGAIN IN A FEW SECONDS (`AcceptsFreshPlayers` false while a trip runs).

### 5.3 Loading screen

- Add `LoadingScreen.ShowForTrip(destination)`. It waits for the destination to become the active scene and for the local player to be moved to the arrival point, using `MovementEpoch` or a new arrival counter on the character. It does not hide just because the player is spawned. It keeps the existing give-up timer.
- Headline: the destination's name (`MapLandmarks.For(scene).displayName`, or OPEN WORLD).
- Tips: hangout lines for trips, not match tips.
- Clients get it from `TripLoadingRpc`, and also from Netcode's scene event `Load` starting, as a fallback.

### 5.4 The exit gate inside a map

New runtime component `WorldExitGate`. `MatchStateNetwork` adds it on every peer when `HangoutSession.World` is set (the room was hosted as an open world; replicate it as a NetworkVariable so clients know too).
- Open the chosen gate. Move the open and restore halves of `ReceiptWorldPresenter.OpenGate` / `RestoreGate` into a shared static helper, `PerimeterGates.Open(gate)` / `Restore(handle)`, and keep the raid using it.
- Put a trigger just outside the fence line (the same size as in 4.4) and an OPEN WORLD → sign on the gate beam. Use `Shaders/WorldSignText.shader`, keep font size 64 and scale with `characterSize`.
- Entering the trigger starts the same trip, with the destination `HangoutWorld`.
- Single-map hangouts and matches never get the component.
- **START A REAL MATCH** stays available in a map reached from the open world. Using it ends the open-world session (`HangoutSession.World` false, the gate restored). It is hidden in the open-world scene itself.

### 5.5 What carries across a trip

| Kept | Lost (by design) |
|---|---|
| Players, names, chill mode, current gun, the voice channel, the join code | Cars (re-made at the arrival point), tag, the TV, downed party NPCs, bots |

## 6. Files

### 6.1 New runtime files (`Assets/_Project/Scripts`)

| File | Holds |
|---|---|
| `Gameplay/HangoutWorldLayout.cs` | Scene name `HangoutWorld`, hub, Loop, road splines, corridors, gates, road-end lots, the map exit gates, places, the `MapLandmarks.Map` profile. Pure. |
| `Gameplay/WorldTripRules.cs` | The countdown, cancel, destination and arrival decisions, and the join refusal. Pure. |
| `Gameplay/WorldExitGate.cs` | Section 5.4. |
| `Gameplay/PerimeterGates.cs` | Gate opening, shared with the raid. |
| `Gameplay/WorldRegionAtmosphere.cs` | Fog, weather and grade by region along each road, inside the one scene. Writes through `GameplayBrightness`. |
| `Gameplay/WorldMapTexture.cs` | Draws the schematic map texture from the layout. |
| `Gameplay/WorldSpeedTrap.cs` | Phase 4. |
| `Networking/MatchStateNetwork.World.cs` | Trips, arrival spawns, fast travel, player fall rescue. |
| `UI/PlayerMenuUI.HangoutWorld.cs` | TRAVEL list and trip cancel on the pause menu. |

### 6.2 Edits to existing runtime files

Keep each one behind the open-world flag, so matches and single-map hangouts are untouched.

| File | Edit |
|---|---|
| `Gameplay/HangoutRules.cs` | `HangoutSession.World`, the saved trip, the saved voice channel id. |
| `Networking/MatchStateNetwork.cs` | Reuse the saved voice channel id; register and spawn at the arrival point after a trip. |
| `Networking/MatchStateNetwork.Hangout.cs` | `BeginHangoutServer`: arrival spawns and cars; hide START A REAL MATCH in the world scene. |
| `Networking/SessionController.cs` | Refuse joins during a trip. Raise `NetworkConfig.LoadSceneTimeOut` only if a measured trip needs it. |
| `UI/LoadingScreen.cs` | `ShowForTrip` (section 5.3). |
| `Gameplay/VehicleRules.cs`, `HangoutVehicle.cs` | Open-world top speed and steering (section 9). |
| `Gameplay/HangoutVehicles.cs` | Spawning at the hub bays and at an arrival point. |
| `Gameplay/MapLandmarks.cs` | `For("HangoutWorld")` returns the world's profile. Do not add it to `Maps`, which lists match maps. |
| `Player/BotNavigationWorld.cs` | `EnsureReady` returns false in the open world without building anything. |
| `UI/MinimapHud.cs`, `UI/PlayerMenuUI.Map.cs` | Use `WorldMapTexture` and the world's bounds in the open world. |
| `UI/MainMenuUI.Hangout.cs` | The OPEN WORLD choice. Hosting it sets `HangoutSession.World` and `selectedGameplayScene = "HangoutWorld"`. |
| `Gameplay/ReceiptWorldPresenter.cs` | Use `PerimeterGates` (no behaviour change). |
| `Networking/RecoveryLedger.cs` | Protocol → `PH-NGO-GAMEPLAY-12`. |

### 6.3 New editor files (`Assets/_Project/Scripts/Editor`)

| File | Holds |
|---|---|
| `HangoutWorld/HangoutWorldSurvey.cs` | Phase 0 survey of the four maps' gates. |
| `HangoutWorld/HangoutWorldBuilder.cs`, plus partials `.Roads`, `.Terrain`, `.Plaza`, `.Gates`, `.Houses`, `.Lands`, `.Dressing`, `.Lighting` | Builds the scene. Scaffold it on [CristalLakeBuilder.cs](Assets/_Project/Scripts/Editor/CristalLake/CristalLakeBuilder.cs): `Root`, `Mat`, `Emit`, pending meshes, `BuildAndVerify`, `FinalizeNetworkIds`. Meshes through `Geo`/`GeoSet`; the match object through `ProjectSetup.CreateSceneMatchStateAndHud`; the camera through `ProjectSetup.SetupSceneLightingAndCamera`. |
| `HangoutWorld/HangoutWorldHouseKit.cs` | Builds the kit prefabs. |
| `WhiteParty/WhitePartyBuilder.HouseKit.cs` | New partial of the White Party builder: the kit entry points (section 7). |
| `HangoutWorld/HangoutWorldValidation.cs` | `Run` and `Capture`. |
| `HangoutWorldPlayTests.cs`, `HangoutWorldRulesTests.cs` | Play tests (a partial of `ControllerMenuPlayTests`) and edit-mode rule tests. |

The only edit allowed in an existing builder: in `WhitePartyBuilder.cs`, `const string Meshes` and `const string Mats` become `static string`, with the same values.

### 6.4 Assets and tools

- `Assets/_Project/Scenes/HangoutWorld.unity`, added to the build settings.
- `Assets/_Project/HangoutWorld/Generated/{Materials, Meshes, Kit, Textures}`
- `Tools/UnityJob/hw-chain.sh`: a copy of `cl-chain.sh` with the steps `kit`, `build`, `occlusion`, `capture`, `playtest`, `survey` (phone draws), `tests:`. Output goes to `Recordings/HangoutWorld_2026-11-16/jobs/<label>/`.
- Headless tests in `Tools/HeadlessTests/Tests/`: `HangoutWorldLayoutTests.cs`, `WorldTripRulesTests.cs`.

## 7. The New York house kit

### 7.1 How it is built

New partial file `WhitePartyBuilder.HouseKit.cs`. It adds entry points and changes no existing function.

```csharp
internal sealed class KitScope : IDisposable { }
internal static KitScope BeginKit(string meshFolder, string materialFolder, string meshPrefix, int seed, Transform snowParent, Transform lightParent);
internal static GameObject KitRowHouse(Transform parent, RowHouseSpec spec);
internal static GameObject KitWalkup(Transform parent, WalkupSpec spec);
internal static GameObject KitApartmentBlock(Transform parent, BlockSpec spec);
```

`BeginKit` sets up the builder's statics the way `Build()` does, and disposing the scope puts them back:
- It points `Meshes` and `Mats` at the kit folders and sets `meshTag`.
- It sets `rng = new System.Random(seed)`, so the White Party's own random stream is never touched.
- It clears `matCache`, `meshNames` and `pendingMeshes`, and nulls `archBrickRed` so `ArchitectureMaterials()` runs again.
- It loads `catalog`, `library` and `kit` (lines 61–68 of `Build()`), then runs `Materials()`, `ArchitectureMaterials()` and the shop-facade materials.
- It sets `footprints` to an empty list, so `Covered()` never hides a window. Dispose sets it back to `null`.
- It points `snowRoot` and `night` at the given parents.
- On dispose: `CreatePendingMeshes()`, then clear `matCache` and null the cached material statics again, so a later White Party build in the same process cannot pick up kit materials.

What each builder makes:
- **`KitRowHouse`** is the exterior half of `Brownstone()`, written fresh in the new file from the same helpers: `WallBoxes` without colliders, `Courses`, `BrownstoneDressing`, `Cornice`, chimney, `WindowUnit` for every opening with a lit or dark backing card, `Stoop`, `FrontYard`, roof, and roof snow under the snow parent. Instead of a networked door it has a modelled front door (panelled slab, brass knob, transom). Collision: one box for the body, plus the stoop's ramp and cheek walls. It is built at the origin in the frame `Brownstone()` documents.
- **`KitApartmentBlock`** is one block of `City()`: a body box inset behind `PrewarFace` on each requested side, roof, parapets, bulkhead, chimney stack, optional water tower, and one box collider.
- **`KitWalkup`** is `Walkup` plus `WalkupFacades`.

`HangoutWorldHouseKit.Build` calls these inside one `KitScope`. It gives each result an `LODGroup` and saves it as `HangoutWorld/Generated/Kit/HWK_<name>.prefab`.

Each prefab has these children:

| Child | Content |
|---|---|
| `LOD0` | The modelled house, one renderer per material. |
| `LOD1` | One box with the painted-window facade material, tinted to the variant. Shown below about 15% of screen height, culled below 2%. |
| `Snow` | Ledge, sill, stoop and roof snow. Inactive by default; turned on for the snowy part of the north road. |
| `Lights` | The porch-light mesh. A real `Light` only where the placer asks: at most one house in four, and none past 40 m on phones (`PhoneLightBudget`). |
| `Collision` | Body box, stoop ramp, cheek walls. |

Guard: after the kit build, `git status --short Assets/_Project/WhiteParty` must show nothing new or changed.

### 7.2 The variants

Row houses, 11 m deep:

| Id | Name | Width (m) | Storeys | Stoop | Skin | Details |
|---|---|---|---|---|---|---|
| R1 | Brownstone | 9.5 | 4 | left | brownstone | carved hoods, rich cornice |
| R2 | Chocolate | 9.5 | 4 | right (mirrored) | dark brownstone | |
| R3 | Rose | 9.5 | 4 | left | rose brownstone | |
| R4 | Red brick | 9.5 | 4 | right | brick, dark stone trim | |
| R5 | Limestone | 9.5 | 5 | left | honed limestone | one more floor |
| R6 | Painted white | 6.6 | 4 | right | white-painted brick, black sashes | two bays wide |
| R7 | Sage | 6.6 | 3 | left | sage paint, cream trim | two bays wide |
| R8 | Buff brick | 9.5 | 4 | none | buff brick, limestone trim | door at street level |

Walk-ups over shops: W1 red tenement (12 × 14 m) with a roll-down gate and fire escape; W2 buff walk-up (14 × 14 m) with a glazed shopfront and sign band; W3 dark corner building (16 × 16 m) with two street faces.

Apartment blocks, using the four `StyleFor` styles: B1 brick tenement block (20 × 22 m, 18 m high); B2 buff pre-war (24 × 26 m, 24 m); B3 dark walk-up block (18 × 20 m, 15 m); B4 limestone house (26 × 24 m, 28 m, with a water tower).

Each placed copy also varies by seed: which lit-window pattern it uses (two built per variant), snow on or off, porch light on or off, and whether a filler lot follows it.

Budgets:
- a row house's LOD0 at most 12,000 triangles and 16 renderers;
- a block's LOD0 at most 40,000 triangles;
- every LOD1 at most 200 triangles;
- the whole kit at most 60 MB of mesh assets.

## 8. The lands along the roads

Each road is a run of segments. A segment is a land type, a stretch of the road, and a module in `HangoutWorldBuilder.Lands` that dresses its corridor. The same land type looks different on different roads through seeds and tints. These are the "alts".

| Road | Segments, from the Loop outwards (lengths are rough) | Ends with |
|---|---|---|
| North to New York | Uptown rows, NY houses (600 m) → river flats and a steel truss bridge (900 m) → pine hills where snow starts to fall (1,800 m) → snowy outskirts with apartment blocks (1,400 m) | The viaduct gate, snow falling, skyline glow |
| East to Detroit | Eastside walk-ups (600 m) → rail yards and empty factories (1,300 m) → flat farmland with silos and power lines (1,600 m) → overcast oak woods (1,200 m) → a run-down strip (500 m) | The rail underpass gate |
| South to Cristal Lake | Lakeside rows (600 m) → meadows and a farmstead (1,400 m) → pine forest past a small lake (1,800 m) → misty swamp woods on a causeway (1,400 m) | The covered bridge gate, thicker fog |
| West to Freakwood | Sunset Row (600 m) → desert scrub with a canyon cut (1,600 m) → orange groves (1,300 m) → palm-lined coastal hills (1,600 m) | The tunnel gate, a warm glow in the haze |

Inside the Loop, behind the avenues: a pocket park (north-east), a parking lot with a painted skid pad (south-east), a pine grove (south-west), a palm court (north-west).

Each segment owns:
- a ground material and a tint;
- a scatter list (trees, rocks, fences, poles, ruins) with densities;
- where kit houses go and which variants;
- its fog and weather for `WorldRegionAtmosphere`;
- at most two set pieces: a bridge, a silo, a billboard, a water tower or a diner.

Asset rules:
- Trees and palms come only from stable imported models: the Detroit kit's trees through `KitSpawner`, and the palms and cypress in `Models/Mansion/StaticMeshes/Veg`. Wrap those palm models: their roots carry a −90° x rotation and a non-uniform scale.
- Never reference meshes under another map's `Generated/Meshes`. Freakwood and Cristal Lake delete and rebuild those folders on every build.
- Ground and road textures come from `Assets/_Project/EnvironmentTextures20261019/Materials` (the `Flint(...)` materials the White Party builder already uses) and `WhiteParty/Textures/Snow010A`.
- No kids anywhere, no starting weapons. Player-facing words follow the current vocabulary (evidence, photos, upload).

Rough targets: 150 kit houses, 6–8 set pieces per road, 1 street lamp every 40 m in towns and none on open highway (reflective posts instead).

## 9. Driving

In `VehicleRules`, used only in the open-world scene:

| Number | Single map (unchanged) | Open world |
|---|---|---|
| Top speed | 22 m/s | 40 m/s |
| Acceleration | 9 m/s² | 9 up to 22 m/s, 3.5 up to 32, 1.8 up to 40 |
| Steering kept at top speed | 50% | 28% at 40 m/s |

From a standstill to 40 m/s takes about 10 s and 290 m.

Also:
- Engine pitch and the speedometer scale to the active top speed.
- Headlights reach further at speed: range 24 → 46 m, intensity 5 → 7. PC only, as today.
- Cars: `VehicleRules.CarsFor` at the square, plus two at each road-end lot. BRING BACK THE CARS refills both.
- The bumper launch stays capped at 17 m/s, and chill mode still protects.
- Phase 4 speed trap: a line on the Loop's south straight. The host announces the driver and speed and keeps the session's best.
- Distance boards along each road (DETROIT 4 KM).

Tests: extend `VehicleRulesTests` to prove the single-map numbers are unchanged and the open-world curve reaches 40 m/s.

## 10. Phones and performance

The open world must run on the phone tier. Build it that way from the start, not as a later pass.

**Construction rules**
- Terrain: chunks of 128 × 128 m. Each chunk has an 8 m grid near the road and 16 m further out, and a lower LOD at distance. Collision is one `MeshCollider` per chunk. Road straights are long box colliders; curves are one mesh collider per arc piece. Sphere wheels catch on the seams between many small boxes at speed.
- Scatter (trees, rocks, fences) is merged per chunk and per material, with an `LODGroup` per chunk that culls it at distance.
- Kit houses use their LOD1 box from 15% of screen height and are culled below 2%.
- Real lights only in towns and at gates. Everywhere else, emissive lamp heads; phones go through `PhoneLightBudget`.
- One shadow cascade on phones (the existing phone setting).
- Fog does the far work. Add `HangoutWorld` to `FogDetailCullingProcessor.Maps` and `HeavyPropMeshLods.Maps`. The camera's far clip follows the fog through `NightLightingRules.FarClip`.
- Bake occlusion for the hub and towns (`OcclusionCullingBake.BakeHangoutWorld`). If the bake takes over 15 minutes for the whole scene, drop it and rely on distance culling.

**Budgets, checked with `PhoneDrawSurvey` (`PH_EMULATE_PHONE=1`, `PHONE_SURVEY_MAP=HangoutWorld`), at least 10 views:** Four Corners, the Loop, each road's town and open stretch, each gate.

| Measure | Phone tier | PC (Ally, 900p Medium) |
|---|---|---|
| Draws per view | at most 700 | at most 2,500 |
| Visible triangles per view | at most 900 k | at most 2.5 M |
| Frame time | (measure on a real device if the user builds one) | 33 ms on the Loop |
| Memory | no more than Freakwood Hills uses on the same tier | |
| Scene load | no slower than Freakwood Hills | |

Whole-scene budgets: 3 M triangles at LOD0, 4,000 renderers, 120 real lights (none casting shadows), 150 MB of mesh assets.

**Trip time:** from the countdown ending to standing in the map, on the Ally in a Windows build, no longer than hosting that map from the menu takes.

## 11. Phases

Each phase ends in something that runs. Don't start a phase before the one before it passes its checks.

### Phase 0 — survey the map gates

`HangoutWorldSurvey.Run`, one Unity process per map. For each map write `Recordings/HangoutWorld_2026-11-16/survey_<Map>.txt` with:
- every gate (`ReceiptWorldPresenter.FindGates()`) and every `Solid continuous boundary` box;
- for each gate: the ground height inside and outside, every collider within 12 m of the gate's axis from 20 m inside to 20 m outside, and every renderer `OpenGate` would hide;
- whether a free standing spot exists 6–20 m inside the gate for 5 people and 6 cars.

Then choose each map's exit gate and record the choice in section 4.5.

Checks: four survey files; the Detroit gate is chosen; Cristal Lake's dead car question is answered.

### Phase 1 — the open world, drivable

Goal: host OPEN WORLD, spawn at Four Corners, drive the Loop and all four roads to their gates. Trips are not wired up yet; the gates are dead ends with a sign.

1. `HangoutWorldLayout.cs` and its headless tests.
2. `HangoutWorldBuilder`:
   - terrain chunks along the corridors;
   - all roads with kerbs, shoulders and sidewalks in towns;
   - the square, the Loop, simple gate set pieces with trigger volumes, road-end lots, corridor walls;
   - street lamps in towns;
   - the match object with eight guest spawns;
   - night lighting. Use the root name `09 Night atmosphere and practical lights` so the night director dresses it. Name the road material so it contains `WP_Asphalt` and the lamps `Light source`, which brings halos, shafts and wet-road reflections. Name paved colliders with "asphalt", "paving" or "concrete" so cars can spawn on them.
   - Lands are plain ground for now.
3. Runtime pieces:
   - the nav guard, the schematic minimap and map page;
   - `MapLandmarks.For`;
   - the player fall rescue (below y −40 → Four Corners);
   - the open-world car numbers;
   - the OPEN WORLD menu choice;
   - START A REAL MATCH hidden in the world;
   - fast travel.
4. `HangoutWorldValidation.Run` (section 12.2) and `Capture`.
5. A first `PhoneDrawSurvey` as a baseline.

Checks:
- Headless tests pass.
- Play test `HangoutWorldOpensWithCarsAtTheSquare`.
- Play test `HangoutWorldCarReachesEachGate`: a scripted full-throttle drive along each spline reaches each trigger, and the times are logged. Set `RouteLength` from them, aiming for 3:00.
- The existing `HangoutModeTests` and `HangoutGunsCarsTests` still pass on a single map.

### Phase 2 — trips

1. `WorldTripRules` with its tests, and `MatchStateNetwork.World.cs`: section 5.2.
2. The loading screen change: section 5.3.
3. `PerimeterGates` taken out of `ReceiptWorldPresenter`, then `WorldExitGate`: section 5.4. Afterwards the raid play test on one map must still pass (`FreakwoodHillsPlaysAReceiptsMatch`).
4. Voice channel carry-over, arrival spawns and cars, the join refusal during a trip.

Checks:
- Play test `HangoutWorldTripToEachMapAndBack`. Host plus two standing bots (both `SurvivorBotController` and `SurvivorTactics` disabled, as in the existing hangout tests). For each map: put the host in the gate trigger, wait for the countdown, check the map is the active scene, the host stands within 25 m inside the exit gate, cars are parked there, the voice channel id is unchanged, a door opens. Then walk out through the exit gate and check the host is back at that road's end lot. Bots do not survive trips (they are spawned to be destroyed with the scene), so check that the trip does not break when they vanish.
- Play test `HangoutWorldTripCancelsWhenEveryoneBacksOut`.
- Play test `HangoutWorldSingleMapHangoutHasNoExitGate`: a normal hangout on each map has its gates locked as before.
- A two-instance smoke run in a Windows development build (host and a real client) making one round trip. Add a `-hangout-world-trip` flag next to the existing smoke flags in `SessionController.ParseCommandLineArgs`; write trip times and memory to the telemetry file. Keep the build folder outside `Assets`.

### Phase 3 — houses, lands and gates

1. `WhitePartyBuilder.HouseKit.cs` and `HangoutWorldHouseKit` (section 7). Confirm nothing under `Assets/_Project/WhiteParty` changed.
2. The land segments (section 8) and the inner-Loop pieces.
3. The four gate set pieces, the signs at Four Corners, sign gantries where the roads cross the Loop, and distance boards.
4. `WorldRegionAtmosphere`: fog and weather along each road (snow on the north road's last two segments, thicker mist on the south road, warm haze on the west road).

Checks: the budgets in sections 7 and 10 hold in the build report and the phone survey. Look at review shots of each segment, gate and the square, shrunk. The Phase 1 and 2 play tests still pass.

### Phase 4 — driving polish

The speed trap, lane markings, reflective posts, gate lights, and better headlights at speed.

### Phase 5 — performance pass on both tiers

Measure first (section 10), then change. Report the numbers. Offer the user an Android dev build to try on a phone; the crossplay build steps already exist in `cl-chain.sh` (`android`, `windows`).

### Phase 6 — optional, only if the user asks

Enterable houses at Four Corners; small stops along the roads (a diner, a gas station); a trip vote instead of the countdown.

## 12. Tests and validation

### 12.1 Headless (`Tools/HeadlessTests`; seconds, no Unity)

- `HangoutWorldLayoutTests`: every check in 4.6.
- `WorldTripRulesTests`: a trip starts only with nobody else travelling; the countdown runs; it cancels when the trigger is empty; the destination for each gate and back; joins are refused during a trip; arrival-point choice.
- `VehicleRulesTests` additions (section 9).

### 12.2 Editor validation (`HangoutWorldValidation.Run`, batch)

- A car-sized box swept along every road and Loop spline hits nothing.
- Ground exists under every road sample, spawn, and lot bay.
- Corridor walls are closed: rays outward from road samples every 50 m, both sides, all hit a wall within 360 m.
- Every car bay passes `HangoutVehicles`' footprint test.
- Each gate's trigger spans the road.
- Counts by root and by segment: objects, renderers, triangles, lights.

### 12.3 Play tests

All in `HangoutWorldPlayTests.cs`, using ports from 18821 upward. Run each in its own `hw-chain` `tests:` step: a failed play test poisons the ones after it in the same process. Tests are named in phases 1 and 2.

### 12.4 Review captures

`HangoutWorldValidation.Capture` (env `HW_SHOT_LABEL`), in a fresh process after a build:
- the square;
- each avenue;
- each segment from the road;
- each gate from the road;
- the Loop's straights and curves.

Edit-mode shots must apply the moon gain, outdoor ambient scale and 2.5 brightness gain themselves, as `CristalLakeValidation.Capture` does.

## 13. Pitfalls

- A `//` comment appended to the end of a line in a patch has swallowed the statements after it more than once in this project. Put comments on their own line.
- Files written by the Write tool may come out CRLF. Read and write as bytes when patching by script, and keep each file's existing line endings.
- New in-scene NetworkObjects need a save, a reopen and Netcode's `OnValidate` before their hashes are right (`FinalizeNetworkIds`).
- Review shots taken in the same process that rewrote a mesh asset can show the old mesh. Capture in a fresh process.
- `TextMesh`: keep font size 64 and scale with `characterSize`. Text needs the world sign shader, or it draws through walls.
- Do not give combined dressing meshes box colliders.
- Play tests: wait on `Time.frameCount` for per-frame steps. End every `-testFilter` list with a throwaway name, because the last one is silently skipped.
- Status files of chain jobs append. Read the last line, not a grep of the whole file.
- Anything that holds a reference to the old scene's `MatchStateNetwork.Instance` across a trip will hold a destroyed object. Check every static cache that stores scene objects, such as `HangoutNpcs`, `HouseLayout`, `MinimapHud` and the night lighting director, by searching non-editor code for statics that store `MonoBehaviour` or `Transform` references.

## 14. Decisions taken for the user, changeable

| Decision | Default here | Alternative |
|---|---|---|
| Who goes on a trip | The whole party, after a 5 s countdown anyone can cancel by backing out | A vote, or host-only trips |
| Drive time | `RouteLength` 6 km, tuned to about 3:00 flat out | Any length; it is one number |
| Time of day in the open world | Night, neutral grade | Dusk |
| Menu | OPEN WORLD added; single-map hangouts stay | Replace them |
| Real matches | START A REAL MATCH works inside a map you drove to, and ends the open world for that room | Hidden everywhere in open-world rooms |
| Place names | Four Corners, the Loop, Uptown, Eastside, Lakeside, Sunset Row | Anything the user prefers |

## 15. Out of scope

Traffic, pedestrians, a day/night cycle, missions, car damage, bots in the open world, splitting the party across scenes.
