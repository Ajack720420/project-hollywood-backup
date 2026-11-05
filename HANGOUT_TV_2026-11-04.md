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

The WebView has file and content access off and opens no popups. It refuses app, store and intent links.

## Security layer (always on, whatever the pop-up switch says)

Kept deliberately light: it costs almost nothing while browsing.

- **Google Safe Browsing** turns back phishing and malware sites (no report is sent).
- **Nothing on the phone's own network:** every navigation and every request a page makes is checked, not only typed addresses.
- **HTTPS only:** a whole page asked for over `http://` is upgraded, and a bad certificate is refused with no way past it.
- **Nothing is kept:** third-party cookies and autofill are off, and cookies, site storage, cache and history are wiped whenever the
  browser closes (TV off, or leaving the hangout).
- **Sign-in pages stay yours:** the room follows the remote holder's browsing, except sign-in and checkout pages and addresses with a
  secret in them. The on-screen keyboard also never types into password boxes.
- **A crashing page can't take the game down:** only the TV reloads, once, and stays blank if the page keeps doing it.

## Full screen and the address bar

- A page's own fullscreen button (YouTube's) really goes fullscreen: the page's fullscreen view is drawn into the TV's picture, and the
  picture fills the phone. **FULL SCREEN** on the toolbar (R2 on a pad) fills the phone on any page, and a playing video then fills the
  picture. **EXIT** (Circle / B) comes back.
- The **address bar** above the picture shows `HTTPS · the real host/path`. Press it (Options / Menu on a pad) to type an address straight
  in. The current one starts selected, so typing replaces it; `www.` and `.com` are keys. Plain words still search YouTube.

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

## Pop-up blocker (follow-up)

This is on by default. Each phone has its own switch: **POP-UP BLOCKER** on the remote, also under **TV SETTINGS**. It keeps the TV on the page you chose:

- **New tabs and windows:** a pop-up the page opens by itself never opens. A tapped "new tab" link opens in place only
  when it goes to the same site (`m.youtube.com` ↔ `www.youtube.com`, `bbc.co.uk`). Anything else is blocked. A throwaway
  view catches where the pop-up was going, then is destroyed.
- **Jumps to another site:** any page-started move of the whole page to another site is blocked, whether it comes from a
  script, a hidden full-page link or an iframe changing the top page. The remote can still go anywhere, and redirects of a
  remote-chosen address are allowed until that page shows.
- **Also stopped:** `alert` / `confirm` / `prompt` spam, downloads, app/store/intent links, and camera, microphone,
  location and notification requests. "Are you sure you want to leave?" never traps the TV.
- The USE THE SCREEN page flashes **POP-UP BLOCKED** when something is stopped. TV SETTINGS shows the count and what the last one was.

The same-site rule lives in `HangoutTvSites.java`, with no Android types. `Tools/AndroidPluginTests/run.sh` tests it on
a plain JVM and, with `ANDROID_JAR` set, compile-checks every plugin against the Android framework.

## Fixes from the debugging pass

- **Pop-ups hijacked the page.** With multiple windows off, Android loads every new-tab link and pop-up into the TV
  itself, which is why clicking sent you to another page. The browser now receives these as new-window requests, so the blocker can refuse them.
- **Scrolling broke the picture.** `webView.draw()` doesn't undo the page's scroll when drawn by hand, so a scrolled
  page slid off the TV. The canvas is now translated by the scroll first.
- **Keyboard and focus stealing.** The hidden WebView could take focus and open the phone's keyboard over the game when
  a page's text box was tapped. It is now never focusable; type in the remote instead.
- **A black TV on some phones.** If the GPU picture stays pure black for 4 s after a page has shown, the TV switches to
  drawing in software by itself. **PICTURE: COMPATIBLE** forces software. A surface can't change canvas type, so each switch gets a fresh reader and surface.
- **A possible crash on switching.** Old readers are now closed on the reader thread after any frame in progress, and
  a failed copy skips the frame instead of throwing on that thread.
- **Duplicate reloads.** A trailing slash (`https://twitch.tv` vs `https://twitch.tv/`) no longer sends the page around everyone's phones again.

**Checking a phone:** TV SETTINGS shows `PICTURE: GPU/COMPATIBLE · N FPS` and the blocked count. Logcat has page loads,
picture-mode switches and every block: `adb logcat -s HangoutTv`.

## Live video (follow-up)

These are general improvements, not tuned for any particular site.

- **Live streams are no longer broken by the room's sync.** The sync script used to seek every video to the room's
  clock. A live stream has no fixed length, so that was wrong for every live site. A video whose length is infinite
  (or over a day) is now treated as live:
  - it never seeks to the room's time;
  - the room's play and pause still apply;
  - while it plays, a phone more than 10 s behind the newest part jumps to 3 s from it, so everyone watches roughly the same moment.
  - The remote says **LIVE**, and the skip buttons don't apply.
- **The main video is picked better.** The script used to take the first video on the page, often an ad or a preview.
  It now picks a playing video before a paused one, then the biggest.
- **PLAYER FILLS THE TV** (TV SETTINGS, on by default): the page's player fills the TV, letterboxed, over the page's
  clutter. That is the main video when it is playing and covers at least 15% of the page, or else the biggest embedded
  frame. This works on cross-site embedded players too, because only the frame element is restyled. It is
  undone when switched off, and paused while USE THE SCREEN is open so the page can still be used.
- **Embedded players** inside another site's frame can't be reached by the page's script. The remote says so: TV sound
  and room sync don't apply to them, so use the player's own controls on USE THE SCREEN.
- **Adaptive frame rate:** 30 fps while the page has a video or an embedded player, and 15 fps on a still page, to save battery.

Checked: all eight sync-script variants pass `node --check`. Run against a fake page, a playing live stream 40 s behind
jumps to 3 s from its newest part, a recorded video follows the room clock, and theater marks and styles the player.

## Polish (follow-up)

- The remote's status says **LIVE** (or **PAUSED · LIVE**) on a live stream, instead of a clock that means nothing there.
- The play button says what it will do: **PAUSE** while the room plays, **PLAY** while it's paused.
- **BACK 10S** and **FORWARD 10S** grey out on live streams.
- While a site the remote asked for is opening, the TV says **LOADING TWITCH.TV…** instead of sitting black.

## Validation

- Offline compile check (`--android`): editor 0 errors in 849 files, Android release and development player 0 errors in 407 files each.
- `Tools/AndroidPluginTests/run.sh` with the Android 14 framework jar: `HangoutTvSitesTest` 26 checks passed, and both plugins
  compile with no warnings or errors of their own (`javac -Xlint:all`).
- Headless .NET suite: **718 passed, 0 failed, 3 skipped**. This includes `HangoutTvRulesTests`, which covers address safety, playback,
  volume, a locale-proof sync script, status text, same-page matching and the phone report, plus the automatic
  replication contract on `HangoutTvState`.
- Unity play test `HangoutTvRemoteIsSharedSafeAndClearedForARealMatch` now also covers the TV SETTINGS page and both
  pop-up blocker switches. It compiles but has **not run**, because no Unity editor was available.

**Not yet tested on a phone.** Things to check on a device:

- The page actually shows on the TV.
- Video frames appear, or the automatic switch kicks in.
- Touch accuracy and scrolling.
- Frame rate and battery with the TV on.
- Two phones staying in sync.
- The blocker on pop-up-heavy pages.

## RECENT and each phone's own address check (follow-up, November 5)

- **RECENT** on the remote (between USE THE SCREEN and TV SETTINGS) lists the last 8 things the room watched on this phone, newest
  first, named by the page's title once it has loaded (or the search words for a YouTube search). One tap puts it back on for
  everyone, through the same checks as a typed address. **CLEAR RECENT** empties it. It's saved on this phone only
  (`HangoutTvRecent`), and sign-in pages, checkout pages and addresses with a secret in them are never kept. Page titles are shown as
  plain text, on one line, with invisible characters removed, so a page can't restyle the remote.
- **Every phone checks the room's address itself.** The host is just another player, so the remote's and host's checks
  weren't enough on their own: a modified host could have sent everyone a `javascript:` address or their home router's page. Now each
  phone runs `HangoutTvRules.CleanUrl` on the replicated address before showing or loading it (once per address, not per frame),
  and the Android plugin refuses anything but a public web page in `loadUrl` (`HangoutTvSites.roomAddress`, which reads the host the
  way a browser does, so an `@` or a backslash can't hide it). A refused address shows "The host put on an address this TV won't open".
- Checked: `HangoutTvRecentTests` (headless), 20 new `roomAddress` checks in `HangoutTvSitesTest`, and the plugins compiled against
  the Android 16 framework jar. Not yet tried in Unity or on a phone.
