# Android port: audit and plan (23 October 2026)

This document covers the work toward an Android build of Project Hollywood that leaves the Windows/Steam build as it is. Most of it was found by reading the repository. Nothing here has run on a device yet.

## What the project is today

| Area | State |
| --- | --- |
| Unity | 6000.5.3f1. Game code is one Assembly-CSharp (no asmdefs under `Assets/_Project`); the embedded `com.detroit.housebuilder` package has its own runtime and editor assemblies |
| Build scenes | Bootstrap, MainMenu, NetworkTest, Mansion, DetroitNeighborhood, AfterParty, WhiteParty |
| Render pipeline | URP 17.5 with a single pipeline asset (`Assets/_Project/Config/ProjectHollywoodURP_Pipeline.asset`) used by every quality level. The renderer is Forward+, with SSAO from depth normals and screen-space decals. HDR and soft shadows are on; color space is Gamma. `RuntimePlayerSettings` clones the asset at runtime and drives render scale, shadows, MSAA and SSAO from the Low/Medium/High presets |
| Input | Input System 1.19 (active handler: Both). Gameplay input is polled in `Player/GameControls.cs` from `Keyboard`, `Mouse` and `Gamepad.current`, plus a few direct reads: `YNArsenalControls`, the emote wheel, the HUD F1–F3 and F8 keys, and Vivox push-to-talk on N. Menus use `InputSystemUIInputModule`, and `OptionStepper` rows accept pointer clicks, so menus already respond to taps |
| Store layer | Steamworks.NET is Windows-only and fully guarded (`#if UNITY_STANDALONE_WIN && !DISABLESTEAMWORKS`, `SteamStartupRules`). Every other platform runs `PcPlatformServices` |
| Online | NGO 2.13 + Unity Transport + UGS Multiplayer (Relay/sessions). Voice is Vivox 16.11, reached only through reflection by type name (`NetCloudReflection`) |
| Other packages | glTFast + Draco, AI Navigation, Timeline, Test Framework. There are no native plugins, `Plugins/Android` folders, custom manifests or Gradle templates in the repo |
| Storage | All settings and preferences go through `PlayerPrefs`. File and process access is limited to dev-only review probes (`#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD`) and to paths that run only when launched with command-line arguments |
| Build scripts | `ProjectSetup`, `GameplayRevisionDelivery` and `MechanicsValidationBuild` build StandaloneWindows64 only. `MultiplayerBuildStamper` works for any target |

### Android settings already in `ProjectSettings/ProjectSettings.asset`

The table lists Android settings the project already sets, which stay as they are. "Unset" means Unity uses its own default.

| Setting | Value |
| --- | --- |
| Minimum API level | 26 (Android 8.0) |
| Target API level | Automatic (highest installed) |
| Architectures | ARM64 only |
| Frame pacing (Swappy) | On |
| Render outside safe area | On |
| Default orientation | Auto rotation, portrait and landscape all allowed |
| Default quality level (Android) | Medium |
| Package name | **Unset** (`applicationIdentifier: {}`) |
| Keystore | **Unset** (debug keystore) |
| Icons | **Unset** |
| Scripting backend, graphics APIs, texture compression | **Unset** (Unity defaults) |
| Version | `bundleVersion` 0.2.0, bundle version code 1 |

## Blockers and risks

1. **Touch controls (done; see the second and third passes).** Every action has a touch control. The only exception is weapon cycling, which touch doesn't need because each weapon has its own button. A Bluetooth gamepad works as before and hides the touch controls while in use.
2. **Display handling (fixed in this pass).** Every player build forced `Screen.SetResolution(1600×900 or 1280×720, borderless)` at startup. The Visual Settings page offered Resolution, Windowed/Borderless and APPLY DISPLAY. On a phone this would down-res and distort the surface.
3. **Graphics cost.** DetroitNeighborhood has **471 realtime lights, 88 of them shadow-casting**, and Mansion has 83. Forward+, SSAO, soft shadows and HDR are all expensive on mobile GPUs. The Medium quality level turns on realtime reflection probes. The 8 custom shaders are URP, target 3.5 or lower and use no compute or geometry stages, so they should compile for GLES3 and Vulkan; this is unconfirmed. Building for both Vulkan and GLES3, the default, doubles shader compile time. The fifth pass makes resolution, SSAO, bloom and textures lighter on phones. The sixth adds a phone light budget and an occlusion culling bake; the ninth runs the bake and merges small static pieces.
4. **Host load.** A phone that hosts runs the NGO server, the hunter bot AI and NavMesh on top of rendering.
5. **Build size and memory.** `Assets` is about 3.9 GB, including 1,825 textures (2.4 GB source, mostly 2048 max, 19 at 4096) and 671 FBX files. No texture has an Android override enabled. The first ASTC import will be long, and an AAB over 200 MB needs Play Asset Delivery. Low-RAM devices will need the texture limit and LOD tuning.
6. **UI layout.** Every canvas is built in code against a landscape 1280×720 reference; the app is now locked to landscape. The touch controls, the role HUD, the minimap and the panels on the screen's edges in the lobby stay inside `Screen.safeArea`. "Render outside safe area" is on, so the few HUD pieces still outside it can sit under camera cutouts (see Milestones).
7. **Permissions and voice.** No permissions were added. Vivox's Android library is expected to merge a microphone (`RECORD_AUDIO`) and network permissions into the manifest; check the merged manifest of the first build. The mic also needs a runtime prompt. Because Vivox is reached only by reflection, raising managed stripping above Minimal could strip it; a `link.xml` would be the fix if that happens.
8. **App lifecycle.** Android ignores `runInBackground`, so a host that switches apps pauses and its clients will time out. Predictive back is on (`androidPredictiveBackSupport: 1`); confirm on a device that Back still reaches the pause menu, which reads the Escape key.
9. **Not blockers:** Steam (guarded), storage (`PlayerPrefs`), and editor code (no runtime file uses `UnityEditor` unguarded). The Android compile check below confirms these.

## Decisions needed

These were left untouched because each is yours to make.

- **Package name.** Left unset, Unity derives one from the company and product names. Options:
  - Choose the final reverse-domain ID now. It is permanent once the app is published.
  - Use a throwaway ID for sideloaded dev builds and pick the real one before release.
- **Orientation: decided, landscape only.** Player Settings now allow landscape left and right only.
- **Signing.** The debug keystore is enough for sideloading. A release keystore, and optionally Play App Signing, is needed before any store upload. Keep the keystore out of the repo.
- **Mobile scope.**
  - Touch: decided. Contextual buttons show only what the player can do right now.
  - Hosting: whether phones may host matches or only join. They can for now, with the warnings described under crossplay.
  - Voice on Android: **decided, ask for the mic.** The prompt comes before going online; declining means listen-only.
  - Vibration: **decided, none for now.** It would add Android's VIBRATE permission.
- **Distribution.** A sideloaded APK only, or Google Play (AAB plus Play Asset Delivery for the size).
- **Mobile graphics tier.** A first phone tier, a phone light budget and an occlusion bake are in (fifth and sixth passes). After profiling on a target device, decide Forward vs Forward+, soft shadows, and the budget's size.

## Changed in the first pass

All changes are platform checks. Desktop and editor behavior is unchanged.

- `Config/RuntimePlayerSettings.cs`: adds `DesktopDisplay` (`!Application.isMobilePlatform`). On phones and tablets, startup no longer writes the 900p display defaults or calls `Screen.SetResolution`, so the game runs fullscreen at the device's resolution. The render scale setting still applies.
- `UI/PlayerMenuUI.cs`: on mobile only, Visual Settings drops the Resolution and Display mode rows and the APPLY DISPLAY button, and the left column closes up. The desktop rows, positions and text are unchanged.
- `Tools/CompileCheck/check.sh --android`, now run in CI: type-checks the scripts an Android player compiles, as both a release and a development build. Editor folders, `UNITY_EDITOR`, Steamworks.NET and NUnit are left out, so editor-only or Windows-only code that reaches the Android build breaks CI instead of the device build.

## Changed in the second pass: touch controls v1

These only switch on where `Application.isMobilePlatform` is true (phones, tablets, and the editor's Device Simulator), and they hide while a gamepad is in use. Desktop is unchanged.

- **Layout (landscape):**
  - A floating move stick on the left third: it appears where the thumb lands, and pushing to the rim sprints.
  - Drag anywhere on the right to look.
  - ATTACK, JUMP, CROUCH and USE sit above the HUD's ability tray, plus PINK and LIGHT for Diddy or DECOY for a guest. NEXT cycles the camera once out.
  - PAUSE and hold-to-TALK (with push-to-talk on) sit in the top-right corner (fourth pass; first beside the round timer).
- **Role abilities:** the HUD's ability tray cells are the buttons. Tap OIL GUN, WIDE SPRAY, OIL RUSH, SWITCH, CLOAK or TAKE THAT!; for a guest, FREEZE, TIME, MEDKIT, GADGET or LIGHT. Each cell keeps showing its cooldown and status.
- **Other changes:** on touch the minimap moves out of the right thumb's corner (top left since the fourth pass), and prompts say USE, ATTACK, NEXT and so on instead of keys.
- **Code:**
  - `Player/TouchControlRules.cs` holds the pure rules, tested in `Tools/HeadlessTests`.
  - `Player/TouchControls.cs` holds the state that `GameControls`, `YNArsenalControls` and push-to-talk read.
  - `UI/TouchControlsHud.cs` is the overlay.
- **Player Settings:** portrait autorotation is off. If the editor was open when you pulled this, check Player Settings › Resolution and Presentation and save the project, so Unity doesn't write the old values back.
- **HeadlessTests compile again.** They had stopped compiling when `ProgressionRules` started naming `DiddyDare` and `UniqueItemTests` started using `GameConfig`. The harness now mirrors the enum, with a drift test, and its shim runs `GameConfig` defaults.

### Try touch controls without the Android module

1. Open the project in Unity and go to Window › General › Device Simulator.
2. Pick a phone and rotate it to landscape.
3. Press Play and start a solo match. Mouse clicks in the simulator count as touches.
4. Check movement, look, sprint, every ability cell, pause, and spectating after being caught.

Button positions are first guesses tuned in canvas units. Say which ones feel off and they can be moved in `TouchControlsHud.Build`.

## Crossplay: PC and Android together

**How it works.** Crossplay comes from the existing design: matches run on NGO and Unity Relay, never on Steam networking.
- Every copy publishes a compatibility key: the protocol plus a hash of the shipped game scripts, the Unity version and the game version (`NetBuildIdentity`, `MultiplayerBuildStamper`). The platform isn't part of it.
- The public lobby browser and quick play only list sessions with the same key.
- The host only checks that key when someone joins.
- So a Windows build (Steam or not) and an Android build made from the **same commit and game version** find and join each other's lobbies with no extra setup.

**The one rule: build PC and Android from the same commit.** Don't change the game version (`bundleVersion`) between the two builds. If they differ, the lobby browser hides the other side's lobbies, and a join code gets "Different game build. Use the same build as the host." Runs in the editor use a separate dev key, so an editor session (Device Simulator included) won't meet a built player. Test crossplay with two builds.

**Inviting and joining.**
- **PC host:** COPY CODE or INVITE copies the code. A Steam overlay invite only reaches Steam friends, so send the code to an Android friend through any messenger.
- **Android host:** INVITE opens the system share sheet with a ready-made message (no permission needed).
- **Joining, either side:** JOIN GAME › JOIN CODE takes the bare code, the lobby's "Join code: ..." line, or the whole pasted invite. On Android, PASTE fills the box from the clipboard. FIND PUBLIC LOBBIES and FIND A MATCH show lobbies from both platforms.
- **Same Wi-Fi:** HOST LOCAL / LAN works both ways. An Android host now shows its Wi-Fi address instead of 127.0.0.1, and the Host IP box accepts the shared `address:port` form.

**Still to watch.**
- **An Android host pauses whenever the app goes to the background.** Android doesn't run apps in the background, so the game stands still for the guests, and they time out if the host stays away (after up to 30 s). Mitigations:
  - Phone hosts are warned in the lobby, and INVITE says "come straight back".
  - Guests see how long the host has been quiet, and that a phone host may have the game in the background (eighth pass).
  - If the lobby is lost anyway, the host is sent back to the menu with the reason instead of being left in a dead scene.
- **Touch vs. mouse balance:** touch players have no aim assist yet.

## Changed in the third pass: QoL and crossplay polish

Desktop is unchanged except where noted.
- **Who's on what:** in a lobby that mixes PC and phone players, the roster tags names "(PC)" or "(PHONE)". An all-PC lobby looks as before. The join ticket and roster carry the platform, which bumps the protocol to `PH-NGO-GAMEPLAY-7`. Builds from different commits never matched anyway.
- **Build label:** the HOST, JOIN GAME and public-lobby pages, and the lobby's join-code line, show `v0.2.0 · 1a2b3c4d`. Two players can read it out to check they're on the same build. This also shows on desktop.
- **Host connection lost:** if a host's connection drops (on a phone, usually from being backgrounded), it now leaves the lobby and returns to the menu with a reason instead of sitting in a dead scene. This applies to desktop too; it's a fix.
- **Phone hosts:** a one-time lobby warning to keep the game open. INVITE's message says to come straight back. The share sheet and the mic prompt no longer pop the pause menu open behind them.
- **Voice on Android:** the mic prompt appears when HOST or JOIN GAME opens (before going online, because the prompt pauses the game). There's a fallback when voice first starts. Declining keeps voice listen-only, and the voice HUD and settings say how to turn the mic on later. Push-to-talk on touch is the TALK button, and the hints now say so.
- **Touch, complete:** new buttons:
  - REVEAL and a hold-and-slide EMOTE wheel for both roles.
  - DODGE wherever the mechanics tuning allows it (guests by default).
  - SODA when a guest is holding one.
  - BOTTLE when Diddy has oil bottles.
  - All HUD hints, prompts and the pause menu's controls page name the touch buttons on phones.
- **Phone settings:**
  - A "Touch buttons" size setting (Small / Medium / Large) replaces V-Sync on Visual Settings. Android ignores V-Sync anyway.
  - The "Unlimited" frame limit now means the display's refresh rate. It used to fall back to Android's 30 FPS.
  - The screen stays awake during a session.
  - The role HUD and the minimap stay inside the safe area (camera cutouts).

## Changed in the fourth pass: phone polish

Desktop is unchanged. All of this applies to phones and tablets only.
- **Layout fixes, checked across screen shapes.** A layout check covers 20:9, 19.5:9, 16:9 and 16:10 phones and 4:3 tablets, at every button size and both interface sizes.
  - REVEAL used to sit on the minimap on every phone shape, and USE did too at the Large button size. The minimap now sits top left on touch screens, under the role card, and REVEAL is down the right edge beside USE.
  - In receipt matches, PAUSE / TALK / EMOTE covered the objective card. They now own the top-right corner (where phone games put pause), and the card sits beside them, narrowed to clear the timer.
  - The interaction prompt stops short of the thumb cluster.
- **Buttons show state:**
  - ATTACK names the weapon in hand (AXE, OIL GUN, THROW / BAT, SPATULA, FREEZE, TIME).
  - USE lights up when there's something to use.
  - DECOY, BOTTLE and SODA show how many are left.
  - PINK says HALFTIME, READY, ON or USED.
  - LIGHT and REVEAL light up while on, and DODGE dims until there's stamina.
  - Labels are larger and easier to read.
- **Interface size (Visual Settings): Standard or Large.** Large scales every HUD and menu up 15%, the most the touch layout fits on every common screen. Text drawn for a monitor reads small on a phone.
- **First matches:** for a player's first three matches on a phone, "MOVE" and "LOOK" hints show which side does what, then fade.
- **Roster:** tap the round timer to show or hide it. That's F2 on a keyboard.
- **Phone keyboards:** digits for the port and LAN address, and letters and digits for a join code.
- **Android Back on the main menu** sends the game to the background, as Android apps do; on a page it still closes the page.

## Changed in the fifth pass: phone performance

Desktop graphics, presets and frame pacing are unchanged. Nothing here has been profiled on a device. Each change targets a cost visible in the project itself (scene contents, pipeline settings and the URP source), and every graphics change stays adjustable in Visual Settings.
- **Phones render the world at up to 900p** (the desktop default), then Render scale applies. Menus, the HUD and the touch controls stay at the screen's full sharpness.
  - At native size, a 1080-tall phone shaded 44% more pixels than that each frame, and a 1440-tall one two and a half times as many.
  - On every phone, Low now renders at 720p and Medium and High at 900p.
  - The cap is worked out again when the screen height changes (split screen, a folding phone).
- **Ambient occlusion is High-only on phones.** It reads depth and normals, so URP draws the whole scene a second time before every frame. Detroit has about 14,000 mesh renderers and no baked occlusion culling, so that pass costs a full set of draw calls as well as GPU time. Desktop still has it from Medium up.
- **Cheaper bloom.** Detroit's night grade runs bloom's high-quality filter, from half resolution, over six iterations.
  - Phones skip the high-quality filter and, below High, start at quarter resolution.
  - A runtime volume changes only the filtering; threshold, strength and tint stay as authored.
- **Half-size textures at Medium on phones,** about a quarter of the texture memory. A phone runs out of memory before it runs out of detail, and Android closes apps that use too much. Low was already half and High stays full. Textures can still be set to Full.
- **Vulkan pre-transform is on** (`vulkanEnablePreTransform`, Player Settings › Android › "Apply display rotation during rendering").
  - Most phone panels are portrait, so without it the system rotates every frame of a landscape-only game.
  - Unity documents this option as a performance gain.
  - If a device shows a rotated or stretched picture, revert that one line in `ProjectSettings.asset`.
- **Less CPU work per frame.**
  - The gadget and receipt presenters, the speaking tags and the oil slick searched the whole scene for players every frame. A search by script type walks every script in the scene: the Detroit scene file alone has about 2,700, and the Mansion 5,200. They now read the game's existing list of spawned characters and reuse their bookkeeping sets, so they allocate nothing per frame.
  - The main menu no longer looks up its canvas by name every frame.

Still expensive. Each of these needs the editor or a device:
- **Occlusion culling.** Baked for both maps in the ninth pass.
- **GPU Resident Drawer** (URP asset; Vulkan) could cut the CPU cost of 14,000 renderers. It needs BatchRendererGroup variants kept and testing alongside static batching.
- **Lights.** URP's Forward+ shades at most 32 lights per camera on phones (16 on OpenGL ES 3.0), against 256 on desktop. Detroit has 470 realtime lights. Addressed by the sixth pass's light budget.
- **Exposure metering** on the Mansion and main menu renders the scene again at 64×36 every two seconds. Look for a hitch at that interval in the profiler.
- **Builds.** Android texture import overrides (ASTC), and whether to build Vulkan only.

## Changed in the sixth pass: phone light budget and occlusion culling

**Phones keep at most 12, 18 or 24 map lights on** (Low, Medium and High): the ones nearest the camera, re-ranked five times a second. Desktop keeps every light.
- Detroit has 470 realtime lights and the Mansion 83. URP shades at most 32 per camera on a phone and drops the rest without regard to where the player is, so a lamp right beside you could go dark. Now the nearest lights are always the lit ones, with room to spare for flashlights, gadget flashes and the match's own markers, which the budget never touches.
- A light ranks by how far the camera is from the edge of its reach, so a street lamp's pool outranks a closer desk lamp. A light at the edge of the budget stays on until three more outrank it, so lamps don't flicker as you walk.
- A switched-off ("parked") lamp keeps its halo, so distant streets still look lit. Blackouts and the party light show still take parked lamps along, so none comes back at full brightness in a blackout.
- Lights are presentation only: no gameplay rule reads them, so a phone host plays the same match as a PC host.

**Occlusion culling is ready to bake**, from ProjectHollywood › Performance › Bake occlusion culling (Detroit + Mansion), or in batch mode:
`Unity -batchmode -projectPath . -executeMethod ProjectHollywood.Editor.OcclusionCullingBake.BakeMaps -quit`.
It needs the Unity editor (not the Android module), so it couldn't run here; it was run in the ninth pass. Run "Preview occlusion culling setup" first: it logs what the bake would do and changes nothing.
- **What the bake changes:** only the occlusion flags on mesh renderers. Batching, navigation and the other static flags stay as they are.
- **Left out entirely, because they move:**
  - Door leaves (everything under a door's hinge, not the frame) and closet door leaves.
  - Pickups, carts and cartons, flames and water, NPCs, and anything animated, physical or moved by the network.
  - They're still culled behind walls at runtime, by their live bounds.
- **Hidden behind walls but never hiding anything:**
  - Glass and other transparent or cutout materials, and pieces under 1 m across.
  - Anything switched off when the bake runs.
  - The woodland perimeter, whose fence pieces receipt mode hides where a gate opens.
- **Everything else static hides what's behind it.** A read of the scene files estimates about 10,000 occluders in Detroit, against 1,400 see-through, 750 moving and 2,000 perimeter pieces, and about 2,200 in the Mansion. The preview gives the real counts.
- **View volume:** the bake covers the bots' saved navmesh, plus 4 m around it and 8 m up for the orbit camera, so it skips views nobody has (treetops, sky). Without a saved navmesh it bakes the whole map.
- **Resolution:** the smallest occluder is 3 m in Detroit and 1.5 m in the Mansion, and gaps under 10 cm count as closed (25 cm until the ninth pass). The report gives bake time and data size.
- **PC benefits too:** the baked data applies on every platform. "Clear occlusion culling data" removes the data and the view volume again; the occlusion flags stay, and do nothing without data. The minimap's top-down snapshot ignores occlusion.
- **Checking it:** after baking, walk both maps; the Scene view's Occlusion Culling visualization helps. Look for things popping in and out round corners and through open doors, windows and the receipt gates. Then commit the scenes with the new data beside them.

## Changed in the seventh pass: controllers, auto resolution, solo pause

Controllers already worked on Android: pair one over Bluetooth (or plug in over USB) and it plays as on PC, the touch controls hide while it's in use, prompts and the pause menu's controls page name its buttons, and menus are navigated the same way. This pass fixes what's different on Android. None of it has been tried on a device.
- **Triggers on more controllers.** Unity reads an Android controller's LT and RT from the brake and gas axes only. Many controllers report them on the trigger axes or as L2 / R2 buttons instead, and on those ATTACK and the oil gun / freeze ray never fired.
  - The other two readings are now added to Unity's Android gamepad layouts at startup (a layout override built from Unity's own constants), and the game counts all three as one trigger.
  - Pulling a trigger that reports two readings still fires once.
- **B no longer doubles as Back.** Some controllers make Android send its Back key along with B, and Back is the game's Escape.
  - B used to crouch *and* open the pause menu, close two menu pages at once, flash the touch controls on, and on the main menu send the game to the background.
  - An Escape within 0.3 s of B is now treated as the controller's. The phone's own Back gesture works as before.
- **Connect and disconnect notices.** During a match a short notice says when a controller connects or disconnects.
  - If the controller drops out while you're playing with it, the pause menu opens, which also stops a solo match, and the touch controls are back at once.
- **Auto resolution** (Visual Settings, phones only, on by default). During a match the world's resolution follows how the phone keeps up. The HUD and menus stay sharp.
  - Two seconds in a row over the frame budget step it down 10%. A step that doesn't make frames faster is undone: the phone is held up by its processor, not the picture, and it won't try again for 30 s.
  - Phones can't run faster than their frame limit, so spare speed can't be measured. Instead the resolution probes back up 5% after 8 s. A probe that misses drops back, and the wait doubles, up to a minute.
  - It never goes below 540p or 60% of the starting resolution.
  - It holds frame rates up to 60. With a 90 or 120 limit (or Unlimited on a fast screen), frames above 60 come as fast as the phone manages, without blurring the world to chase them.
  - When Android reports the phone running hot (thermal status, Android 10 and up, no permission needed), it's capped at 85%, or 70% when severe.
  - The setting shows how far down it is ("On · 80%"). Leaving the match puts it back to full.
- **Solo pause safety net.** A solo match already paused whenever the app lost focus: the pause menu opens and the match stops. Now going to the background without a focus change first does the same, so on returning a solo match is always waiting in the pause menu.

## Fixed in the bug sweep

A sweep of everything above (and the game systems it touches) found these; all are fixed.
- **Paused solo matches really stop.** Pausing froze game time, but door jams, hiding-spot locks, hunter-station cooldowns, body actions and the traitor tip run on the network clock, which kept going: a jammed door un-jammed behind the pause menu. Those deadlines now use a match clock (`MatchClock`) that keeps time with the solo match: it stands still while the match is paused. Online it is exactly the network clock, as before.
- **Fast-forward speeds up everything.** Once you're out of a solo match it plays out at 3×, but attacks, vaults, dodges and the deadlines above stayed at normal speed, so characters glided along at 3× between slow-motion actions. The match clock now also runs at 3× while the match fast-forwards.
- **Auto resolution no longer chases high frame limits** down to 540p (it holds up to 60 FPS).
- **A drifting controller no longer locks a phone out of touch.** A stick now counts as picked up when it moves from where it rested, not whenever it's off-centre. This also stops a drifting stick from flipping PC prompts to controller ones.
- **Touch ATTACK tells the truth.** A guest with nothing to swing sees ATTACK dimmed instead of a ready-looking BAT, and Diddy's traitor sees DIRTY WORK.
- **The mic prompt can't block forever.** If Android never answers it, it counts as answered after 30 s, so voice starts and the pause menu works again.
- **First-match hints** show only at the start of a match, not after switching from a controller to touch partway through.
- **A controller dropping out** opens the pause menu only while you're alive and playing a round, not in the lobby, countdown or results.
- **"Clear occlusion culling data"** also removes the bake's view volume.
- **Hosting on LAN** after pasting a shared address ("192.168.1.20:7777") used to host on "192.168.1.20:7777:7777", which nobody could join; the address and port are now split. The join-code box remembers the code rather than a whole pasted invite.
- **Voice status on phones** sat under the touch JUMP and ATTACK buttons; it now sits under the round timer. The voice HUD and achievement toasts now follow Interface size, as every other HUD does.
- **The lobby clears camera cutouts.** On phones, the match header (PAUSE / MENU and the host buttons), the roster, vitals and interaction prompt, and the lobby's READY / CHANGE ROLE / COPY CODE / INVITE, connection and REMOVE panels now sit inside the safe area, as the in-match HUD does.
- **Phone wording:** the pause menu's footer says to tap (not D-pad / Enter), and push-to-talk is labelled TALK, not N.

The sweep found nothing to fix in the following:
- Runtime file writes: only debug runs launched from the command line write files.
- Language-dependent number parsing: the only parsing is digits-only.
- Server checks on positions and numbers sent by clients: every one rejects bad values.
- Async menu code running after its object is gone, and lists changed while being looped over.
- Per-frame saves, and settings saved under one name but read under another.
- Disconnects and the solo session's start and end.

## Changed in the eighth pass: online stability

All of this applies to PC and phones alike; phones gain most. None of it has been tried in Unity or on a device.
- **Movement keeps up on uneven connections.** The host replays each guest's movement inputs in order, one per physics tick.
  - A late packet (common for a phone on Wi-Fi or mobile data) or a host that stalls (a phone host's hiccup) left inputs waiting. The host never caught up, so that player stayed behind on the host from then on.
  - Once 12 inputs had piled up the host threw all of them away, which snapped the player back.
  - Now a late input holds the player still until it arrives, instead of stopping them or letting them fall. Afterwards the host catches up with one extra input per tick.
  - In the headless test's simulated poor mobile connection, inputs used to wait about 90 ms on average. Now they wait about 17 ms, and half the time not at all.
  - Extra inputs are paid for out of a budget that only real time earns, so sending inputs early never makes anyone faster than the clock allows (`MovementInputBuffer`).
- **Slow-loading guests keep the lobby in sync.** A guest starts receiving the lobby's updates (roster, doors, timers) while it is still loading the map. NGO threw those away after 10 s (`SpawnTimeout`), so a phone that took longer to load could keep a wrong roster for the rest of the session. They're now kept for as long as a scene load may take (120 s).
- **Guests see when the host stops responding.** When the host goes quiet (a phone host that switched apps, or a lost connection), the game stands still until the connection comes back or times out, up to 30 s. A notice above the crosshair now says how long the host has been quiet, and for a phone host that they may have the game in the background.
- **Going online can't fail over a profile name.** Each copy signs in to Unity's services under a profile named after its process id. If a player build ever couldn't report one, it now uses a random profile instead of failing to sign in.
- **Less garbage on the host and in the HUD**, so a phone host's garbage collector stalls everyone less often:
  - The host keeps a reconnect snapshot of every player, refreshed every physics tick. It made a new one each time, about 250 a second with five players; now it refreshes one per player in place. A headless test checks that every field is still written every time.
  - In receipt mode the host searched the scene for characters up to three times a frame; it now reads the list of spawned characters, as the presenters already do.
  - The roster was rebuilt every frame on every screen, even when hidden, which it is for most of a match. It now waits while hidden and refreshes the moment it shows.

## Changed in the ninth pass: occlusion bake run, small pieces merged, phone-tier counts

Done on 23 October 2026 in the desktop editor, where Unity could run.

**Phone-tier draw counts in the editor.** Run Unity with `PH_EMULATE_PHONE=1` and the editor takes the phone path everywhere `RuntimePlayerSettings.DesktopDisplay` is read: the phone tier, the 900p cap and the light budget. The switch is editor-only and compiled out of players. The explicit test `ControllerMenuPlayTests.PhoneDrawCounts` (in `Editor/PhonePerfEstimate.cs`) starts a solo Detroit match at Medium. It draws ten fixed views with a 20:9, 60° camera into a 1600×720 target. For each view it records draw calls, set-pass calls and triangles, with and without occlusion culling. Results go to `Recordings/Graphics_2026-10-23/phone_counts.txt`.
- The counts come from the editor on a PC, not from a device. They measure what the CPU has to submit, not frame time.
- Draw calls include the moonlight's shadow casters (two cascades out to 32 m at Medium), which occlusion culling doesn't touch.

| View (phone tier, Medium) | Draw calls before → after | Triangles before → after |
| --- | --- | --- |
| Street | 6,571 → 4,822 (−27%) | 3.37M → 3.22M |
| Front yard | 5,506 → 4,401 (−20%) | 2.71M → 2.62M |
| Back alley | 5,331 → 2,800 (−47%) | 2.66M → 1.44M |
| Family home, inside | 7,313 → 5,214 (−29%) | 3.88M → 3.61M |
| Combover dining room | 2,191 → 1,393 (−36%) | 1.92M → 1.73M |
| Wal-Debt sales floor | 4,620 → 2,393 (−48%) | 4.64M → 2.95M |
| Estate drive | 5,295 → 3,147 (−41%) | 3.65M → 2.68M |
| Mansion foyer | 5,706 → 2,273 (−60%) | 3.10M → 1.79M |
| Mansion gallery | 3,896 → 1,978 (−49%) | 3.35M → 2.13M |
| Club | 1,862 → 1,801 (−3%) | 1.32M → 1.22M |
| All ten views | 48,291 → 30,222 (−37%) | 30.6M → 23.4M (−24%) |

Repeat runs vary by about 5%: bots, NPCs and party events move between runs.

**Small static pieces merged** (`Editor/StaticDrawMerge.cs`, Detroit root 23). Detroit had thousands of tiny pieces, each costing its own draw call: pallet boards, trim, lockers, counter items and wall art.
- **What gets merged:** 4,737 renderers (5,253 draws) became 1,129 renderers. A piece qualifies if it is static and opaque, under 1 m across and at most 1,200 vertices.
- **How:** pieces are combined per 24 m cell, per group, per material and per shadow mode. A group is the child of a scene root a piece sits under, such as one home's interior finish or the Combover's service counter. Keeping groups apart lets the occlusion bake still hide a room's props behind its walls.
- **Never merged:** anything that moves, is switched at runtime, or sits under a game script or a network object. Also left alone: LOD-group members, see-through materials and the receipt-gate perimeter.
- **The originals stay.** They keep their objects, colliders and scripts; only their renderers are switched off. The pass lists what it switched off, and a re-run turns those back on first.
- **Storage:** 84 mesh assets, 42 MB, in `Assets/_Project/Generated/DrawMerge`. They use Unity's Low mesh compression (the vertex error is far under a millimetre), and tangents are kept only for normal-mapped materials. The GPU still gets full-precision meshes.
- **Checked:** the in-game review shots before and after match pixel for pixel, apart from match items such as pickups and door states.
- **Keeping it in step:** re-run the merge after any pass that rebuilds props (MapFinishPass, RoomDressingPass, GrottoSwimPass), then the occlusion bake. The edit-mode test `TheMergedCellsStillMatchThePiecesTheyReplace` fails when a merged piece has gone from the scene or draws again on its own.

**The occlusion bake was run on both maps.** Each map took under a minute; the data is 1.5 MB (Detroit) and 2.6 MB (Mansion) of text.
- **Detroit counts:** 2,384 occluders, 1,304 see-through, 2,378 small, 8,872 switched off (4,737 of those are the merged originals) and 4,100 that move.
- **Mansion counts:** 1,258 occluders, 255 see-through, 897 small, 13 switched off and 54 that move.
- **Sky domes and far planes stay out of the bake.** That means anything over 2 km across. The Mansion's recovered sky sphere is scaled 5,000 times, which made Umbra's grid about 125,000 km wide, and the first Mansion bake was still running after ten minutes.
- **Gaps now close only under 10 cm (was 25 cm).** At 25 cm, the mansion's slatted window screens counted as shut, so objects seen through them went missing.
- **Checking it:** the counts test draws every view twice in the same frame, with and without occlusion, and compares the pixels. After these two fixes, 0.00% of pixels differ in all ten views. Where a view does differ, the test saves both pictures under `occlusion_check/<label>/`.
- **Navigation:** the bake still doesn't change it. Saving a scene leaves the saved bot navigation looking older than the scene, and editor play then rebuilds the navmesh from collision. So the bake only marks the saved navigation as current again; the bake changes no collider.

Still the heaviest: the street, the front yard and the family homes, at 4,400 to 5,200 draw calls. Houses have windows on every side, so occlusion can't hide much there. The next levers:
- Shadow casting for small props and a shorter phone shadow distance (shadow casters aren't occlusion-culled).
- LODs for the 1,530 detailed props over 1,200 vertices.
- The GPU Resident Drawer on Vulkan.
- A profiler capture on a device.

## Changed in the tenth pass: snow, shadows, garbage and Android build settings

Done on 27 October 2026 in the desktop editor. Nothing here has run on a device either: the numbers come from the editor on the dev PC with the phone tier switched on.

**Measuring.** The explicit play test `ControllerMenuPlayTests.WhitePartyPhoneCost` (`Editor/WhitePartyPhoneCost.cs`) plays a solo White Party match and stops at seven views (six outdoors, one in the townhouse). For each view it records:
- draw calls, set-pass calls and triangles, also with the moonlight's shadows reaching 32 m and with no shadows;
- the snow's particles per layer, and how many full screens of blended pixels each layer covers (every particle's quad at its size and depth; faint pixels cost the same as solid ones);
- the particle systems' CPU time with the snow on and off;
- the garbage allocated per frame, by the script that allocates it (read from the editor profiler), plus each HUD part's garbage per call.

Run Unity with `PH_EMULATE_PHONE=1` for the phone tier (counted at Medium). Results are appended to `Recordings/WhiteParty_2026-10-27/phone_cost.txt` under `PHONE_COUNT_LABEL`.

**Snow on phones** (`Gameplay/SnowRules.cs`, used by `SnowfallPresenter`). Desktop is unchanged.
- **The main fall** keeps 40% of the PC's flakes (was 55%), in a box shrunk to match (29 m across instead of 46 m). Near the player the snow falls as thick as on a PC. Only far flakes go: at a phone's render size they were a pixel or two, yet each one was simulated and rebuilt as a quad every frame, which was the snow's main processor cost.
- **Close flakes**, the big ones just ahead of the camera, go up from 55% to 80% of the PC's. They cover only a few hundredths of the screen.
- **Veils**, the big faint sheets of flakes 20–38 m out, come every 0.45 s instead of every 0.3 s. Each is a little denser (peak opacity 0.25 instead of 0.2), so far streets keep most of the haze. The veils were the snow's main graphics cost.
- Footprints and glints remember which ground colliders are deep snow. Reading a material's name made a new string on every check.
- **Results over the six outdoor views:**
  - Blended pixels: −24% (1.67 → 1.27 screens). The veils alone went from 1.06 to 0.66 screens.
  - Particles: −15% (about 3,730 → 3,180), and the particle work on the dev PC is about 15% lower.
  - Review shots: `snow_phone/` (phone tier) against `snow_after4/` (PC).

**Shorter moonlight shadows at Medium on phones: 24 m instead of 32 m** (`PlayerSettingsData.ShadowDistance`).
- Shadow casters were 41–52% of a phone's draw calls on the White Party's streets. Occlusion culling doesn't hide them, and each one near the camera draws once per cascade.
- In the same run, 24 m drew 10.5% fewer calls over the seven views (9,024 → 8,072).
- The two cascades now share the shorter reach, so near shadows are sharper.
- Low (18 m), High (50 m) and desktop are unchanged.
- Tried and dropped: turning off shadows for props under 0.5 m. It saved 3–5 draw calls per view.

**Less garbage every frame.** This applies on every platform; phones feel garbage as collector hitches. Script garbage in a White Party match fell from about 8.2 KB a frame to about 1.9 KB (−77%).
- **The match HUD (`GameplayHudUI`)** made about 5.5 KB a frame. Now it makes about 0.25 KB:
  - Panels that are hidden during play no longer rebuild their texts: the top header, the role banner, the vitals text, the lobby panel and the connection line.
  - The timer, round label, map label, receipt feed, objective, marker distances and guests' names are rebuilt only when they change.
  - The role HUD's status lines and the ability tickets' numbers are cached (`UI/HudNumbers.cs`).
  - The heartbeat trace uses 128 precomputed steps.
  - The marquee bulbs and round pips are rebuilt only when they change, instead of every frame. Every rebuild re-batches the HUD canvas.
- **The old arsenal readout (`YNArsenalHud`)** is always hidden, but it built its text every frame (about 0.55 KB).
- **Left:** UI canvas rebuilds, about 1.2 KB a frame. They come from the heartbeat trace and the other animated HUD pieces.

**Android build settings.**
- **Static batching is off for Android,** as it already was for Windows. On the dev PC it built 2.4 GB of combined meshes for Detroit, which alone would get a phone app closed. The SRP Batcher stays on.
- **The scripting backend is IL2CPP for Android,** set explicitly. ARM64, the only architecture set, needs it.
- **Low-memory warnings** (`Config/PhoneMemory.cs`): when Android warns that memory is low, unused textures, meshes and sounds are unloaded, at most once every 20 s.

**Crossplay development builds** (`Editor/CrossplayDevBuilds.cs`, menu ProjectHollywood › Builds). They build a Windows player and an Android APK from the same files into `Builds/Crossplay_Dev/`, and both carry the same multiplayer build id.
- **Android build settings:**
  - A throwaway package id, `com.redumbrellagames.projecthollywood.dev`. The store id is still undecided.
  - The debug keystore, IL2CPP ARM64 and Vulkan only.
  - Textures capped at 1024 and compressed with the fast ASTC encoder.
  - The settings it changes are put back afterwards, and the editor returns to Windows.
- **Build check:** after a build, the script looks for the id inside the player itself, in Assembly-CSharp.dll or in the APK's IL2CPP metadata, and fails loudly if it's missing. Without the id, a player falls back to its own build GUID and never sees the other platform's lobbies.
- **Fixed: a missing build id.** An asset-import worker that started mid-build ran `MultiplayerBuildStamper`'s "restore after an aborted build" hook. That reverted the freshly stamped id before the player scripts compiled, and the worker's own log was the only trace. The hook now skips import workers and builds in progress.
- **Android permissions:** Internet access is now required (`ForceInternetPermission`). On Auto it depends on Unity spotting its own networking APIs, and the game's online play goes through Unity Transport sockets.
- **First build (27–28 October):**
  - The Android build took about 1 hour from scratch and about 11 minutes incrementally.
  - The APK is 765 MB.
  - It needs roughly 10 GB of free disk for `Library/Bee` (IL2CPP objects and the exported Gradle project).
  - Two Windows copies hosted and joined an Internet (Relay) session through the cloud project.

**Not done, for later:**
- Low soft-shadow quality on phones. URP keeps the setting internal, and a build may strip its shader variants unless a pipeline asset uses them, so it needs a device build to check.
- GPU-instanced flakes, which would also cut the fall's per-particle quad building.
- Android texture size overrides. They re-import every texture.
- The bots' scene searches. Each takes about 50 µs on the dev PC, so they aren't worth changing yet.

## Full-coverage grass optimization (29 October 2026)

Android build scenes now keep every full-density lawn and woodland clump in its original place. The rejected sparse mobile distribution is removed. `GrassMobileBuildProcessor` packs vertex buffers to 20 bytes, discards CPU mesh copies and unused desktop distance levels, and assigns a cheaper diffuse grass shader with bounded vertex lighting. `GrassQualityController` fades grass at 16/24/32 m for Low/Medium/High and uses native culling without overlapping crossfade draws. No per-blade runtime updates or new collision are added.

The verified Detroit data uses 47.3 MB of mobile grass GPU buffers versus 125.2 MB of desktop grass data (62.3% less), with all 1,027,666 full-density source triangles retained. These are mesh-buffer counts, not a device memory/FPS measurement. Android Vulkan/GLES3 shader variants and native release/development player-script compilation pass. No device was connected and the existing APK was not regenerated. The next Android build applies the scene processor automatically. Full evidence and previews are in `Recordings/Detroit_GrassMobile_2026-10-29/`.

## Milestones

1. **Installable dev build, played with a gamepad or touch** (on the device, also try a PlayStation and a generic controller's triggers and B) (needs the package name decision).
   - Install the Unity Android module and switch a build profile to Android.
   - Build a Development APK (IL2CPP, ARM64, debug keystore) and sideload it.
   - On the device, check: boot to MainMenu, a solo match with a Bluetooth gamepad, joining a Relay match from desktop, the merged-manifest permissions and the Back button.
   - Take a first profiler capture of DetroitNeighborhood at night.
2. **Touch play.** Done (second to fourth passes). Remaining:
   - Layout tuning from playtests (the fourth pass's layout check is geometry, not feel).
   - Safe area for the few HUD pieces still outside it: the HUD-toggle hint and the receipt objective strip.
3. **Mobile graphics and performance.** A first phone tier is in (fifth pass). Remaining:
   - A profiler capture of Detroit at night on a target device, to confirm what's GPU-bound and what's CPU-bound.
   - Walk both maps on a device and look for occlusion popping (the bake is in, ninth pass); tune the light budget on a device; Forward vs Forward+.
   - Android texture overrides, and memory on a low-end target device.
   - Host behavior when the app is backgrounded.
4. **Release.**
   - Release signing, icons, AAB with Play Asset Delivery, and the store target-API requirements.
   - A scripted Android build entry next to the Windows ones.

## Phone HUD simplification (2026-10-29)

Phones below 600 logical dp use an essentials HUD: health (or hunter oil pressure), timer, current objective and urgent conditions. Android configuration supplies the device size, with DPI/aspect fallback for simulation. Tablets retain the existing layout.

- MORE / LESS reveals the wider ability bar and secondary touch actions; movement, attack, jump, crouch and dodge stay direct. USE appears when an interaction is available. Opening Pause, switching to a controller or leaving active play closes MORE.
- MAP opens the existing full map in place of the persistent phone minimap. Tapping the timer opens the roster and closes MORE.
- Duplicate role/status cards, the activity feed and the large round introduction are suppressed on phones. The short objective replaces the introduction; the full guide remains in Pause. First-match touch hints fade after four seconds.
- Ability raycasts sit above the movement touch zone and below Pause. The expanded objective sits in the safe area. No ability or gameplay binding is removed.

Validation: 49 touch-control rules tests passed, including phone/tablet classification and access to secondary actions. Runtime sources compiled against installed Unity references for editor, Android release and Android development defines with zero errors. Device rendering and touch playtesting remain necessary; no APK was built by this change.

## Android interaction and lifecycle audit (2026-10-29)

This pass addresses assumptions inherited from mouse/keyboard play:

- **Finger ownership:** look, action buttons and the emote wheel accept one initiating finger. Another finger cannot double the camera movement, trigger the same press twice, or release another finger's hold. The movement stick already tracked its owner; all controls now release ownership when input is cancelled.
- **Interrupted gestures:** opening menus, losing focus, backgrounding, changing input device, or rotating/resizing the touch surface clears pending actions, look movement, the stick, the latched emote wheel and TALK. Cancelling an emote press no longer counts as a short tap. Returning requires a fresh gesture.
- **Missing hold action:** the BOTTLE touch button now reports both the initial press and its held state. A tap throws; holding pours an oil trap using the same gameplay path as B / RB. A menu or interruption cancels an unfinished bottle action rather than throwing on resume.
- **Voice during interruptions:** mobile focus and pause callbacks immediately request a mic mute, including open-mic mode, without changing the saved preference. Both callback states must be clear before foreground capture resumes. Latched TALK is cleared, so push-to-talk requires another tap. Permission changes also update open-mic mode while connected.
- **Display pacing:** automatic resolution uses the effective display cadence instead of an unattainable requested FPS (60 requested on 90 Hz is paced at 45). This prevents a normally paced phone from repeatedly reducing resolution. Refresh-rate changes also update the Unlimited frame target without needing to reopen settings. The pacing rule follows [Unity's targetFrameRate documentation](https://docs.unity.cn/6000.1/Documentation/ScriptReference/Application-targetFrameRate.html).
- **Native navigation and menus:** Android Back dismisses MORE before opening Pause. EXIT uses the same Android background action as Back on the front page. Main-menu buttons, join forms and reconnect actions now fit inside the safe area. Phone pause/settings pages use more of the safe width and height; tablet and desktop panel proportions remain the same.
- **Touch instructions:** the Controls page prioritizes the touch guide, exposes button sizing beside swipe sensitivity, and stops labelling touch settings as joystick controls. The guide explains MORE/MAP and tap-versus-hold BOTTLE. Voice instructions now correctly say to tap TALK on/off.

Validation: the full headless suite passed **407 tests**, with **3 existing skips**. New tests run the real touch state/input code for held bottles, cancellation, latched voice/emote state and controller isolation; additional tests cover pointer ownership, mobile voice muting and 90/144 Hz resolution budgets. Editor, Android release and Android development runtime-source compile checks use the installed Unity references.

Still requires a device: multi-finger play and thumb reach; rotate both landscape directions with a camera cutout; Home/lock/call/notification interruptions while holding an action or TALK; controller connect/disconnect; mic permission revocation; 60/90/120/144 Hz and battery-saver modes; an extended thermal/memory session; Wi-Fi/cellular transitions and a backgrounded host. No APK, merged-manifest inspection, GPU profiling or physical-device validation was performed in this pass.

## Two-thumb gameplay pass (2026-10-30)

- **Aim from action buttons:** ATTACK, JUMP, DODGE, OIL GUN/FREEZE and SPRAY let the initiating finger drag to look, including outside the button. The action still fires once per press. Action buttons and the ordinary look area share one camera owner, so another finger cannot double the turn or release it. Menus, backgrounding and other input resets release that ownership.
- **Steadier sprint:** the hunter starts sprinting at 92% of the movement-stick radius and returns to walking below 78%. Small adjustments near the rim no longer flicker between speeds. Releasing the stick clears sprint. The stick turns gold while the hunter is actually sprinting; guest movement hints correctly describe their analog walk/run movement.
- **Readable crouch state:** the survivor's CROUCH button becomes a lit STAND button while the replicated character is crouching. The hunter's ineffective crouch button is hidden. The controls guide and brief match hints explain the new gestures and role-specific movement.

Validation: **64 focused touch tests passed**, covering exclusive camera ownership across controls, movement plus attack/aim, no repeated attacks from dragging, final swipe delivery, gesture cancellation, sprint jitter/release, and crouch labels. Runtime-source compilation passed against the installed Unity references for editor, Android release and Android development with zero errors. Thumb feel and on-device rendering still need physical-device playtesting; no APK was built for this pass.

## Mobile menu and preference pass (2026-10-29)

- **Phone front menu:** PLAY SOLO, QUICK PLAY, JOIN GAME, OPTIONS, STATS and CREDITS use two rows of large tiles, with EXIT beneath. Opening a page hides the front navigation and gives that page the safe width. Status and reconnect controls have their own space below. The layout switches back to the existing side-by-side layout when the device becomes tablet-sized, without rebuilding forms or losing typed text.
- **Settings arrows:** clicks are measured against the value/arrow area, not the whole row. Previously the left arrow was still on the right half of the row, so it could increase the value. Values are centred between their arrows. Tapping a setting's label selects it without changing it.
- **Separate touch preferences:** swipe sensitivity and vertical inversion have their own saved values. Existing saves copy their previous shared controller/swipe settings once; subsequent touch adjustments do not alter controller aiming, and vice versa. The real touch input uses the new preferences.
- **Accidental restart protection:** on mobile, RESTART MATCH opens a confirmation with KEEP PLAYING selected by default. Back returns to Pause. The match stays paused until the player resumes or confirms the restart.
- **Settings overlap:** the mobile graphics explanation no longer covers the last two rows; it is a short footer between the settings and navigation buttons.

Validation: **418 headless tests passed, 3 existing skips**. Added coverage for saved-preference migration/round-tripping, independent swipe input, value-area arrow direction and non-overlapping phone-menu targets. Runtime source checks passed against installed Unity references for editor, Android release and Android development, with zero errors. No device rendering, APK build or battery measurements were performed in this pass.

## Changed in the eleventh pass: phone draw calls, shadows and mesh detail (2 November 2026)

Measured in the desktop editor with the phone tier switched on (`PH_EMULATE_PHONE=1`, Medium), with the new explicit play test `ControllerMenuPlayTests.PhoneDrawSurvey` (`Editor/PhoneDrawSurvey.cs`; `PHONE_SURVEY_MAP` picks DetroitNeighborhood, AfterParty or WhiteParty). For each view it records draws and triangles with and without shadows, then sorts the drawn renderers by scene root, by size and distance, and by mesh. It also renders the same frame with and without the mist rule below and counts the pixels that differ. Output: `Recordings/PhonePerf_2026-11-02/survey.txt`. Nothing here has run on a device yet.

**Where the draws went.** Outdoors, half the draw calls were objects 50–120 m away, deep in the night mist. Indoors, the moon's shadow pass was half or more of a room's draw calls (club, mansion, dispensary), because every piece of furniture was drawn again into both shadow cascades. Ten to fourteen 50,000-triangle parked cars were in every street view.

**Pieces the mist hides are not drawn** (phones only; `Gameplay/FogDetailCulling.cs`, `Gameplay/FogCullRules.cs`, build step `Editor/FogDetailCullingProcessor.cs`).
- A static piece is skipped once its size on a 900p screen, times the share of its colour the exponential-squared mist lets through, is under one pixel. The test uses its depth along the view, which is the depth URP's fog uses.
- Only pieces whose top is below the camera's eye are skipped. Above the eye, a piece can stand against the sky, which is darker than the mist, so even a fully fogged roof still shows as a silhouette there.
- Which pieces may be skipped is fixed when the scene is built: renderers the occlusion bake marked as never moving, whose materials all take the scene fog and don't glow. Emissive and HDR-bright materials (lit windows, neon), signs, LED walls, the sky and the lamp glows are never skipped.
- Only `Renderer.forceRenderingOff` is used, so scripts that switch renderers on and off are unaffected. The minimap's top-down snapshot draws everything.
- Result: Detroit's street views draw 3–6% fewer calls and 6–14% fewer triangles. Every view on all three maps is pixel-identical, with no pixel changing by more than 10%.

**Furniture in the moon's shadow stops casting** (every platform; `Editor/MoonShadowedCasters.cs`).
- This is the White Party phone pass's test, generalised. A static piece up to 4 m across that lies wholly in other casters' moon shadow, within 15 m, adds nothing to the shadow map. It is tested against the casters' own triangles, at many points on it and around it.
- Detroit: 938 pieces stop casting (351 in the mansion, 116 in the club). After-Party: 465 (321 in the dispensary).
- The scenes are not edited. ProjectHollywood › Performance › *Find moon-shadowed casters* writes `Generated/MoonShadowedCasters/<map>.txt`, and a build step switches those shadows off. It first checks that each piece is still the same mesh in the same place.
- **Re-run it after changing a map's pieces.** `PhonePerfPassTests` fails when the list no longer fits the scene.

**One bigger moon shadow map on phones at Medium** (`PlayerSettingsData.ShadowCascades` / `ShadowResolution`): one 2048 cascade instead of two.
- URP packs two cascades as 512-pixel tiles, so the new map is as sharp up close and sharper further out.
- Each caster near the camera is drawn once instead of twice. This saved 7–21% of draws indoors (club 1,628 → 1,290).
- Desktop presets are unchanged.

**Mesh LODs for heavy imported props** (every platform; `Editor/HeavyPropMeshLods.cs`).
- Props over 8,000 triangles outside LOD groups draw from copies with Mesh LODs: the parked cars, rocks, cranes, shelving and so on. Walls, floors and ceilings (`ARCH_`) are left whole.
- Up close a prop is unchanged; further off Unity picks a simplified level by its size on screen.
- ProjectHollywood › Performance › *Make Mesh LODs for heavy props* writes the copies to `Generated/MeshLods`, about 32 MB, with low mesh compression. Copies the White Party pass already made of the same car are reused. A build step swaps them in, so the scene files are unchanged.

**The decal pass only where it's used** (every platform; `RuntimePlayerSettings.ApplySceneFeatures`).
- URP runs the screen-space decal pass, and the mid-frame depth copy it needs, every frame even when no decal exists. On a phone's tiled GPU that copy also splits the frame's single render pass in two.
- The After-Party, the White Party and the menu have no decals, so the pass is off there. Detroit keeps it, because its ground mist reads that depth.

**Phone tier, Medium, against the morning's baseline** (draws / triangles; views drift by ±100 draws between runs because bots and NPCs move):

| View | Before | After |
| --- | --- | --- |
| Detroit street | 4,771 / 3.65M | 4,648 / 3.25M |
| Detroit back alley | 3,413 / 1.93M | 3,193 / 1.65M |
| Detroit estate drive | 3,444 / 2.70M | 3,189 / 2.25M |
| Detroit Wal-Debt floor | 2,525 / 2.75M | 2,250 / 2.17M |
| Mansion foyer | 2,049 / 1.63M | 1,787 / 1.35M |
| Mansion gallery | 2,039 / 1.76M | 1,629 / 1.29M |
| Club | 1,702 / 1.50M | 1,281 / 1.13M |
| After-Party avenue | 3,462 / 2.69M | 3,263 / 2.11M |
| After-Party dispensary | 3,347 / 2.71M | 2,452 / 2.31M |
| After-Party house | 2,480 / 1.56M | 2,242 / 1.34M |
| White Party street | 1,732 / 2.97M | 1,627 / 2.54M |
| White Party townhouse inside | 390 / 1.10M | 327 / 0.84M |

**Still the biggest costs:** Detroit's outdoor views at 3,000–4,700 draws, and the family-home view (5,500 draws through every window, with the indoor haze too thin to cull). Next levers:
- Let the mist rule skip pieces above the eye when something taller stands behind them, which needs a baked "backdrop" per direction.
- Cull far networked pickups by their live bounds.
- Profile on the tablet.
