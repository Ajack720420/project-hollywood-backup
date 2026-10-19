# Prompt for Codex: play a full match against bots and record it

You are working in a Unity 6 (6000.5.3f1) multiplayer game at
`C:\Users\aubre\Downloads\ProjectHollywood (1)\ProjectHollywoodUnity` (Windows 11, Netcode for GameObjects,
URP). It is a hunter-versus-survivor game with bot players. Your job is to **play one complete match against
bots on the best level and produce a screen recording (with audio) that shows the newly added combat
presentation**. You are a player and a camera operator, not a developer: do not change gameplay code.

## The level

Use **`DetroitNeighborhood`** (not the default `Mansion`). It is the fullest level: eight homes, a wilderness
edge, polished interiors, and bot navigation that the test suite verifies by walking a bot into every home.

## What is new and must be visible and audible in the footage

These were added recently. The recording should clearly show each at least once, in this order (an
elimination ends the match, so do it last):

1. **Door sounds** - opening and closing a door now use different recorded sounds (open vs close).
2. **Hide / pickup sounds** - entering or leaving a hiding spot (cloth rustle), picking up an item (metal click / coins).
3. **Swing whoosh + axe hit** - hunter axe swing, then on contact a recorded heavy hit sound and a red-orange starburst with sparks.
4. **Bat stun** - a survivor holding the baseball bat hits the hunter: blue-white electric flash, yellow sparks, crack sound.
5. **Oil splash** - the hunter throws baby oil: whoosh on throw, splat sound and a gold droplet spray on impact.
6. **Elimination** - the killing axe hit gives a bigger flash, smoke puff and a low boom.
7. Menu clicks (recorded click sounds) if you start from the menu.

Also give a short, honest verdict on how it looks and sounds: timing of sound versus visual contact,
anything too loud, too long, clipped or missing, and any effect hidden inside a character or wall.

## Read these first (do not guess)

- `Assets/_Project/Audio/README.md` - the sound set and effect system, with file names.
- `Assets/_Project/Scripts/Networking/SessionController.cs` - command-line flags (`-autoHost`, `-scene`, `-role`,
  `-name`, `-port`, `-telemetry <file>`, `-smokeSeconds`) and how a local match starts.
- `Assets/_Project/Scripts/Player/GameControls.cs` and `Assets/_Project/Scripts/UI/GameplayHudUI.cs` - keyboard,
  mouse and gamepad controls and what the HUD shows.
- `Assets/_Project/Scripts/Editor/CombatPresentationTests.cs` - the test
  `CombatImpactEffectsContactSheetFromTheRealGame` shows how to stage two characters and trigger each hit
  (use as a reference; it renders still frames, it is not the recording).
- `Assets/_Project/Scripts/Editor/GameplayRevisionPlayTests.cs` - shows how a local host, bot survivors and the
  round flow are started (`SpawnBotSurvivorServer`, `RequestAdvanceRoundOrEndServerRpc` twice to reach Playing).
- `Assets/_Project/Scripts/Player/HunterBotController.cs` and `SurvivorTactics.cs` - the bot brains.

## Important constraints

- **The existing player builds in `Builds/` were made before the new sounds and effects. They will not show
  them.** Run the game from the Unity Editor (Play mode, Game view) instead, or make a fresh build. A fresh build
  uses the menu "Build fresh Windows candidate" and needs about **12.5 GiB free; the drive had only about 8 GiB**.
  Do not start that build unless you have confirmed enough free space, and do not delete anything in `Builds/`
  to make room.
- Unity cannot open the same project twice. Close any batch run before opening the editor, and never run two
  Unity processes on this project. Unity is at
  `C:\Program Files\Unity\Hub\Editor\6000.5.3f1\Editor\Unity.exe`. Do not pass `-nographics` (effects are skipped
  without a graphics device).
- Do not edit gameplay scripts, scenes, prefabs or tests. If you need a small helper to drive the match (for
  example a script that starts the match and puts the local player under bot control), put it in a new file under
  `Assets/_Project/Scripts/Editor/` or run it through `-executeMethod`, keep it separate, and say so in your report.
- Write all outputs to `C:\Users\aubre\Downloads\ProjectHollywood (1)\ProjectHollywoodUnity\Recordings\` (create it;
  it is outside `Assets`, so Unity will not import it). Do not put video in `Assets`.
- No git history exists. Do not overwrite files you did not create.

## How to play

Prefer whichever of these you can make reliable, and state which you used:

**A. Bot-driven (most reliable).** Host `DetroitNeighborhood` locally, spawn bot survivors, and let the local
hunter be driven by `HunterBotController` (the tests do this with `hunter.IsBot.Value = true`). Use a
third-person camera that follows the action so hits are in frame. Take over for the scripted moments you need
(a door open/close, a hide, a pickup, the oil throw, the bat hit, the final kill) by calling the same server
methods the tests use, e.g. `PerformPrimaryAttackServer`, `PerformThrowBabyOilServer`, `TeleportServer` to stage
a meeting, and `SurvivorTactics` / bat equip for the bat hit.

**B. Real input.** Play the hunter yourself with simulated keyboard and mouse (AutoHotkey, pyautogui or
Win32 SendInput) against the bot survivors. Use this only if you can keep the window focused and the camera
sensible; a match recorded while the game loses focus is useless.

Either way, finish a normal round flow: lobby ready, countdown, play, elimination or round end, results.

## How to record

Check what is installed, in this order, and use the first that works: **OBS Studio** (record the Unity Game
window or display plus desktop audio), then **ffmpeg** (found at `ffmpeg` on PATH: use `gdigrab` for video and a
WASAPI/loopback or `dshow` virtual audio device for sound). The recording **must include game audio**, because
the new sounds are the point. If you cannot capture game audio, say so plainly and, as a fallback, also have
the game write its audio cue log (`AudioManager.LastCue` / `LastClip` exist in the editor) to a text file with
timestamps so the sounds can be checked without listening.

Target: 1920x1080 (or the display's native size), 30 fps or better, H.264 MP4, 3 to 6 minutes, one take of a
whole match plus a 20 to 40 second highlight cut of the seven moments above if you can produce it
(ffmpeg `-ss/-to` and concat are fine). Verify the file: duration, resolution, that it has an audio stream
(`ffprobe`), and that frames are not black (extract a few stills and look at them).

## Done means

- `Recordings\match_full.mp4` (and `Recordings\highlights.mp4` if made), with a one-paragraph description of
  each moment and its timestamp.
- A short report: the level and method used (A or B), how you recorded, anything that failed or looked
  wrong, free disk space before and after, and whether you built or used the editor.
- If a feature never showed up on screen or in the audio, list it as **not observed**; do not claim it.
  A true "I could not get X" beats a confident guess.
