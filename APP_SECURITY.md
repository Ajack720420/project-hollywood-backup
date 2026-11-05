# App security for the phone builds: anti-tamper, not DRM (5 November 2026)

There are two goals:

- The free, ad-supported edition shouldn't be easy to turn into an ad-free copy.
- Modified or repackaged copies shouldn't be able to pass as the real game.

None of this is DRM. An unmodified copy is never restricted, wherever it was installed from. The game never needs a license
check or an internet connection to start, and the checks never quit the game, lock solo or LAN play, touch saves, or send anything
anywhere.

**Limits.** Every client-side check can be removed by someone determined enough to patch the native code. These measures block the
easy routes and make modified copies identifiable. The strong fix, server-side attestation, needs a backend and the owner's
accounts (see the end of this document).

**Nothing here has run on a phone yet.** It is compile-checked and unit-tested in the cloud only; see the last two sections.

## What's in place

| Threat | Measure | Active now? |
| --- | --- | --- |
| Turning the free edition's ads off with a setting, a saved preference, a command-line flag, an edited file or remote config | The edition is a compile-time define (`PH_FREE_ADS`, set only per build by `MobileEditionBuilds`). The ad code reads no stored or external input. A headless test scans `Ads/` for preferences, command-line, environment, file, resource, JSON and remote-config reads | **Yes** |
| Making a store build show Google's test ads (they look normal but earn nothing) by flipping its development flag | Test ids are chosen by `MobilePlatformRules.DevelopmentBuild`, fixed at compile time (`DEVELOPMENT_BUILD`), not by the player's run-time development flag. A store build's compiled code always uses the production ids | **Yes** |
| Decompiling and editing the C# | Android and iOS are IL2CPP builds: the game code ships as native machine code, not editable .NET DLLs. Release builds are never debuggable | **Yes** (already true) |
| A patched APK (ads removed, cheats added) re-signed with the patcher's key | `AppIntegrityProbe.java` reads the installed app's signing certificates (`SigningInfo` on Android 9+, including key-rotation history; `GET_SIGNATURES` on 8.x). `AppIntegrityRules` compares their SHA-256 with the official ones | **Once the owner pins the Play app-signing certificate** |
| A clone republished under another package name or bundle id | The app id is compared with the official ids | **Once the owner lists the ids** |
| A repackaged release made debuggable (to attach tools) | `FLAG_DEBUGGABLE` on a release build counts as modified | **Yes** (report-only; see below) |
| Anything Unity itself can tell | Optional: Unity's `Application.genuine`, "false if the application is altered in any way after it was built" | **Off.** Its cost on a large APK and its behavior with Play re-signing couldn't be measured here |

**What a modified copy loses: internet play only, and only after the owner turns it on.**

`AppIntegritySettings.Response` starts as **ReportOnly**: the verdict goes into the log and into every bug report
(`Integrity: Official / Unverified / Modified (reasons)`), and nothing is restricted.

**RestrictInternetPlay** additionally refuses Unity Relay, the lobby browser and quick play, which the owner pays for and which
also keeps modded clients out of other players' matches. The message is "This copy of the game was modified, so internet play is
off. Solo and LAN still work…". Solo and LAN keep working.

The verdicts work like this:

- A copy is **Modified** only on positive evidence.
- Development builds, desktop builds, and certificates that can't be read are **Unverified**.
- **Unverified never loses anything.**

**Why restricting is off by default.** Google Play re-signs every install with Google's app signing key. If you pinned only your
upload key and then restricted, every real Play install would read "modified" and lose online play. So it stays report-only until
a store build has been seen reading **Official**.

## Turning it on (owner steps)

1. Choose the final store ids for both editions and both platforms (the development ids end in `.dev` and `.dev.free`). Put them in
   `AppIntegritySettings.OfficialIds`.
2. In Play Console, open the app's App integrity / App signing page and copy the **App signing key certificate** SHA-256. Put it in
   `AppIntegritySettings.AndroidSigningSha256`.
   - Also add your upload key's SHA-256 only if you distribute APKs you sign yourself.
   - Colons and case don't matter; `keytool -printcert` output can be pasted as is. A test checks that our hashing matches
     keytool's fingerprint.
3. Build and upload to the Play **internal testing** track and **TestFlight**. Install from there, then open Pause › REPORT BUG.
   - The report's `Integrity:` line must say **Official**.
   - If it says Unverified or Modified, the reasons say why: a wrong pin, a wrong id, or an unreadable certificate.
4. Set `Response = IntegrityResponse.RestrictInternetPlay`. Check again on the testing track that internet play still works for the
   official install.
5. Optional: set `UseUnityGenuineCheck = true` and repeat step 3. Keep it only if official installs still read Official and
   start-up isn't slower.

None of these values are secrets: they're public facts about the published app. The logs and the bug report warn about mistakes,
such as a typo'd fingerprint (which would otherwise silently switch that check off).

## Piracy of the paid, ad-free edition

An unmodified copy of the paid APK or IPA shared with others is indistinguishable from a bought one without a license check, and a
license check is DRM, which you asked not to add. So it isn't blocked. What still helps, with no code:

- **Store delivery.**
  - **iOS:** the App Store's own encryption and code signing stop a shared IPA from running on a non-jailbroken device.
  - **Android:** Play delivers the app as split APKs, which are harder to pass around than one file.
- **The free edition is the legal "free copy".** People who would pirate the paid edition can play the free one with ads.

**Options if you change your mind later (owner decisions, not implemented):**

- **Google Play Integrity API** with server-side verification can confirm a genuine, Play-licensed install. You could use it to
  gate only internet play, not the game itself. It needs a backend, for example Unity Cloud Code, and Google Cloud setup.
- **Apple App Attest / DeviceCheck** does the same on iOS, also verified on a server.
- **Play Console's automatic protection** adds Google's own anti-tamper and install-source checks. It can turn away sideloaded
  installs, so it is closer to DRM; your call.

## Deliberately not done

- **No DRM or license check at start-up.** It was requested, and a check that can lock out paying players offline is worse than the
  piracy it stops.
- **No root or jailbreak detection.** It flags legitimate players (custom ROMs, developers) and is easily bypassed.
- **No hooking or debugger detection.** It is fragile, causes false positives and slows the game down.
- **No punishment for ad blockers.** A free copy that can't load an ad (offline, ad-blocking DNS) just carries on, as `MOBILE_ADS.md`
  promises. Offline play is legitimate.
- **No obfuscator.** The good ones are paid tools, and buying anything wasn't authorized. IL2CPP already removes the managed code.
  The method names in `global-metadata.dat` remain readable.
- **Nothing sent anywhere.** The verdict stays on the device, in the log and in bug reports the player chooses to send.

## What was checked

All of this was checked in the Linux cloud session.

- **The Java probe against the real Android framework.**
  - `Tools/AndroidPluginTests/run.sh` with `ANDROID_JAR` set to Robolectric `android-all` 16 (Android 16 framework classes from
    Maven Central, SHA-1 `6c7b88d3…` matching the published checksum).
  - Every Java plugin, the new probe included, compiles with `-Xlint:all`; any warning fails it.
  - A call to a non-existent API failed the check, and so did removing a needed deprecation suppression.
  - The new **`android-plugins.yml`** workflow runs this in CI with the same pinned jar.
- **The C# compile matrix.** `Tools/CompileCheck/check.sh --android --ios --ads`: 13 passes, 0 errors.
- **Headless tests: 935 passed, 0 failed, 4 skipped.** The 21 new `AppSecurityTests` cover:
  - fingerprints, using a real certificate whose keytool SHA-256 matches our hashing;
  - official, re-signed, multi-signer and key-rotation, renamed, debuggable, development, desktop, unreadable and iOS verdicts;
  - the Unity check being opt-in;
  - only Modified-and-restricted losing internet play;
  - settings mistakes, and safe committed defaults;
  - all 5 internet entry points gated, with LAN and solo not gated;
  - the probe being an Android-only plugin;
  - no network, quit or delete calls in the integrity code;
  - no runtime input that can switch ads off or to test ads.

  Mutation checks were run by hand, and each one failed a test:
  - no longer exempting development builds;
  - restricting in report-only mode;
  - treating unreadable certificates as modified;
  - leaving join-by-code or the lobby search ungated.

**Still needs devices:**

- the probe's output on Android 8, 9–12 and 13+;
- a Play internal-testing install reading Official after pinning;
- a deliberately re-signed APK reading Modified and losing only internet play;
- TestFlight reading Official;
- optionally, the cost and Play behavior of Unity's genuine check.
