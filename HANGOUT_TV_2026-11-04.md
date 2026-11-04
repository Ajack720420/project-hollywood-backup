# Hangout TV — November 4, 2026

The hangout now has a big TV on a stand, about 7 m in front of the first spawn. Anyone can choose what's on with the
remote at Pause > **HANGOUT** > **PARTY GAMES** > **HANGOUT TV · REMOTE**. The picture plays on **Android phones only**.
It uses a browser we built ourselves on top of the phone's WebView, with no third-party plugin. PCs show what's on and
can use the remote.

## Using it

- **Search or type a website**, then **PUT IT ON**. Plain words search YouTube. A typed site (`twitch.tv/somebody`)
  opens on HTTPS. **YOUTUBE** and **TWITCH** are quick picks, and **TURN TV OFF** turns it off.
- **PLAY / PAUSE**, **BACK 10S** and **FORWARD 10S** control the room. The first press after a page opens starts from
  the presser's own video position. After that, every phone follows the room's play, pause and position, within 2.5 s.
- **USE THE SCREEN** (Android) opens the page full-size in the menu. Taps, swipes and scrolling go to the page, and
  whatever you open there plays on everyone's TV. Whoever last used the remote holds it. Only their browsing moves
  the room, so a redirect on someone else's phone doesn't move anyone.
- **TV SOUND** and **FOLLOW THE ROOM** are per-phone switches, and they're saved. The TV's sound is full within 5 m and fades to silent by 35 m.
- The host can **MOVE THE TV HERE**, which puts it 5 m in front of the host, or closer if a wall is in the way.
- Starting a real match takes the TV down.

## Safety

Every phone in the room loads what anyone puts on, so the remote and the host both check each address
(`HangoutTvRules.CleanUrl`):

- Only HTTPS pages are allowed, and `http://` is upgraded to HTTPS.
- Other schemes are refused, including `javascript:`, `data:`, `file:`, `intent:` and `market:`. Addresses with a username or password are refused too.
- Local addresses are refused: localhost, `.local` names, and private, loopback and link-local IPs. This stops anyone pointing everyone's phone at a home router.

The WebView has file and content access off and opens no popups. It refuses app, store and intent links. A page's own
fullscreen button is ignored, because the TV is already the fullscreen.

Nothing is built in for unlicensed streaming sites: no presets and no workarounds. The browser is general-purpose,
though, so it can't stop someone typing in an address.

## How it works

- `Assets/Plugins/Android/HangoutTv.java`: a WebView attached to the window behind the game. It never draws there and
  never takes a real touch. At 24 fps it draws into an `ImageReader` with a hardware canvas, so video plays, and
  falls back to software if needed. The reader thread copies each picture into a direct buffer.
- `HangoutTvBrowser.cs` views that buffer as a `NativeArray` (no copy, no unsafe code) and uploads it into the screen's
  texture. Phones more than 45 m from the TV stop drawing it, but the page keeps playing.
- `HangoutTvPresenter.cs` (every peer) builds the TV and runs the browser on Android. It sends the remote holder's
  browsing to the room, and every 0.5 s runs a small script that sets the volume and follows the room's playback.
- The host replicates the address (`HangoutTvUrl`) and `HangoutTvState`: placement, remote holder and playback. Owner
  RPCs carry the remote buttons, and each guest has a 0.4 s cooldown.

## Validation

- Offline compile check (`--android`): editor 0 errors in 849 files, Android release and development player 0 errors in 407 files each.
- The Java plugin compiles cleanly against the Android 14 framework (`javac -Xlint:all`, no warnings from the plugin).
- Headless .NET suite: **707 passed, 0 failed, 3 skipped**. This includes `HangoutTvRulesTests`, which covers address safety, playback,
  volume, a locale-proof sync script and status text, plus the automatic replication contract on `HangoutTvState`.
- New Unity play test `HangoutTvRemoteIsSharedSafeAndClearedForARealMatch`. It compiles but has **not run**, because no Unity editor was available.

**Not yet tested on a phone.** Things to check on a device:

- The page actually shows on the TV. The hardware-canvas capture is the riskiest part.
- Video frames appear, rather than a black screen with sound.
- Touch accuracy.
- Frame rate and battery with the TV on.
- Two phones staying in sync.
