# iOS port: implementation and validation (5 November 2026)

This port builds on the Android port (`ANDROID_PORT.md`): the touch controls, safe-area layouts, phone graphics tier, gamepad
handling, lifecycle handling and crossplay all key off `Application.isMobilePlatform`, which is also true on iPhone and iPad. This
pass adds what is specific to iOS and checks the rest for iOS differences.

It was implemented in a Linux cloud session on branch `claude/ios-port-20261105`. That branch starts from
`cloud/ios-source-20261105` at `b6cf1fb227341b22fc82639a35e56ba52c99f121`, and that exact SHA is verified as an ancestor.

## What has and hasn't been verified

| Level | Status |
| --- | --- |
| C# type check of the iOS player scripts, release and development (Linux, against Unity 6000.5.3f1 API stubs) | **Done, 0 errors** |
| Headless rule tests, logic tests, Android plugin test | **Done, all pass** (numbers below) |
| Unity iOS export (Xcode project) | **Not done.** This environment has no Unity editor, no iOS Build Support module and no license. The four Git LFS assets are only pointer files here |
| Xcode build, `.ipa`, TestFlight | **Not done.** They need macOS and Xcode |
| iPhone or iPad | **Not done.** No device |

A clean Linux type check isn't an Xcode build or a device test. Nothing below claims any of those happened.

## Baseline (before any change, at b6cf1fb2)

| Check | Result |
| --- | --- |
| `Tools/CompileCheck/check.sh --android` | Editor 0 errors in 877 files; Android release 0 in 426; Android development 0 in 426 |
| `dotnet test Tools/HeadlessTests/HeadlessTests.csproj -c Release` | 794 passed, 0 failed, 4 skipped |
| `dotnet run --project Tools/LogicTests -- --noresult` | 17 of 17 passed |
| `Tools/AndroidPluginTests/run.sh` (no `ANDROID_JAR`) | 68 checks passed |

There were no failures before the change. The four skips are the same before and after. The .NET 8 SDK came from Ubuntu's
package archive (`dotnet-sdk-8.0` 8.0.133), because Microsoft's installer host was blocked in this session.

## Changes

### Player settings (`ProjectSettings/ProjectSettings.asset`, iOS keys only)

| Setting | Value | Notes |
| --- | --- | --- |
| Target SDK | Device SDK (`iPhoneSdkVersion: 988`) | Already set |
| Minimum iOS | 15.0 | Already set. A web search returned Unity 6.4's requirements page, which says iOS 15 and later and recommends Xcode 16 or later. The 6.5 page itself couldn't be opened from this session (docs.unity3d.com and docs.unity.com are blocked), so confirm it on the Mac |
| Devices | iPhone and iPad (`targetDevice: 2`) | Already set |
| Orientation | Landscape left and right only | Already set, shared with Android |
| Scripting backend | IL2CPP (`scriptingBackend: iPhone: 1`) | Explicit. iOS has no other backend |
| Architecture | ARM64 (`platformArchitecture: iPhone: 1`, `AppleMobileArchitecture.ARM64`) | |
| Graphics | Metal only | Set by `IosBuilds.ApplyPlayerSettings` through `PlayerSettings.SetGraphicsAPIs`, not hand-edited in YAML |
| Managed stripping | Minimal (`managedStrippingLevel: iPhone: 4`; `ManagedStrippingLevel.Minimal` is 4) | |
| Static batching | Off for iPhone | The same reason as Windows and Android: gigabytes of combined meshes for Detroit |
| Microphone usage text | "Voice chat: other players hear you while you talk in a match. Say no and you can still hear everyone." | The `MicrophoneUsageDescription` field is shared with macOS standalone. It only adds the macOS plist key, and no macOS build ships. Windows and Android are unaffected |
| System gestures | First swipe from the top or bottom edge deferred (`deferSystemGesturesMode: 5`) | So a stray swipe near the move stick or PAUSE doesn't leave the game. A second swipe still reaches Home or Notification Center |
| Status bar hidden, requires full screen, behavior in background | Hidden; on; Suspend | Already set. Suspend is also set again by the build script |
| Background modes, camera, location, ATT | None | Nothing added |
| ProMotion | Left off | The default frame limit is 60. With ProMotion off, "Unlimited" stays at 60 Hz instead of driving 120 Hz on Pro iPhones. Turn it on to offer 90 and 120 there |

The game version (`bundleVersion` 0.2.0), the Android settings and the desktop settings are unchanged. A headless test
(`IosPortTests.CommittedIosPlayerSettings`) guards all of the above.

### Xcode export entry point (`Editor/IosBuilds.cs`, `Editor/IosBuildRules.cs`)

There are menu items under ProjectHollywood › Builds › iOS, and batch entry points:

```bash
Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.IosBuilds.BuildDevelopment -quit -logFile -
```

```bash
Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.IosBuilds.BuildRelease -quit -logFile -
```

- **Output:** `Builds/iOS/Development/Xcode` or `Builds/iOS/Release/Xcode` (containing `Unity-iPhone.xcodeproj`), plus
  `Builds/iOS/<kind>/IOS_BUILD.txt`.
- **Bundle id:** `-iosBundleId com.example.game` or `PH_IOS_BUNDLE_ID` overrides the development id
  `com.redumbrellagames.projecthollywood.dev`, the same throwaway id as the Android dev build. Invalid ids fail the build.
- **Signing:** `-iosTeamId ABCDE12345` or `PH_IOS_TEAM_ID` turns on Xcode automatic signing for that team. Without it, signing is
  left for Xcode. Neither value is saved into ProjectSettings.
- **Development builds** cap textures at 1024 with the fast compressor, as the Android dev build does. Release builds don't.
- **Restores afterwards:** it applies the iOS settings above, then puts back the bundle id, team, signing mode, texture overrides
  and the previously active build target.
- **Build id check:** like the Android build, it fails if the multiplayer build id isn't inside
  `Data/Managed/Metadata/global-metadata.dat`. A player without it can't see the other platforms' lobbies.
- **Info.plist step** (`IosInfoPlistProcessor`, every iOS export, including File › Build). It adds keys that Player Settings has no
  field for, and only if they're missing:
  - `NSLocalNetworkUsageDescription`, for HOST/JOIN LOCAL / LAN. LAN play talks to a typed unicast address; there's no Bonjour,
    broadcast or multicast, so no multicast entitlement and no `NSBonjourServices`.
  - `UIFileSharingEnabled` and `LSSupportsOpeningDocumentsInPlace`, so bug reports in the app's Documents folder appear in the Files
    app.
  - `NSMicrophoneUsageDescription`, if it were ever missing.

### Microphone (`Networking/VoiceMicrophone.cs`)

- **The prompt:** iOS asks through `Application.RequestUserAuthorization(UserAuthorization.Microphone)`, and the permission is read
  with `Application.HasUserAuthorization`. Both APIs were confirmed in Unity's 6000.5.3f1 C# reference source. The prompt comes at
  the same point as on Android: when HOST, JOIN GAME or the hangout opens, or else when voice first starts.
- **Declining:** iOS shows its prompt only once ever. After "Don't Allow" the request completes at once, and voice stays
  listen-only, as on Android.
- **Status line:** it now names the right place to turn the mic back on: "turn on Microphone for this game in the iPhone or iPad
  Settings app".
- **Timeout:** the 30 s prompt timeout and the pause-menu guard (`Asking`) apply on iOS too.
- **Vivox and stripping:** Vivox, Unity Services Core and Authentication are reached only by reflection. `Assets/_Project/link.xml`
  keeps those assemblies whole, so raising stripping above Minimal can't silently break voice. At Minimal they're copied whole
  anyway. The format (`ignoreIfMissing="1"`) matches the Google Mobile Ads plugin's own link.xml.
- **Generic code:** the reflection helpers use only reference-type generics for Vivox (`CreateAction` is used only by the
  PlayFab path). Unity's package registry was blocked here, so the Vivox package's own iOS files couldn't be inspected.

### Platform differences (`Platform/MobilePlatformRules.cs`, tested on every platform)

- **No EXIT on iOS.** iOS has no API for an app to close itself, and an app that calls `exit` "will appear to the user to have
  crashed" (Apple Technical Q&A QA1561). The other buttons keep their places, and Android and desktop keep EXIT.
- **No automatic clipboard read on iOS.** The invite banner reads the clipboard when the menu opens and whenever focus returns.
  On iOS, reading another app's copied text shows the system's paste-permission alert. Answering it returns focus, which would
  read, and ask, again. So iOS players use PASTE on the JOIN GAME page instead, and the alert then follows a tap. Android and
  desktop are unchanged.
- **Invites.** `Platform/IosPlatformServices.cs` copies the join code or LAN address, and the toast says to paste it into Messages
  or any chat and come straight back. There's no native share sheet yet: that needs an Objective-C plugin that has to be built and
  checked in Xcode. The shared invite text now says "on PC, Android or iPhone".
- **Bug reports:** on iOS the toast points to the Files app.

### Hangout TV on iOS: fallback, not a port

The in-game TV picture is Android-only: `Plugins/Android/HangoutTv.java` draws an off-screen WebView into a texture. On iOS,
`HangoutTvBrowser.Supported` is false, as it is on PC:

- the TV shows what's on (the site name), with no picture;
- the remote still chooses what's on for everyone;
- USE THE SCREEN stays disabled;
- the help text says the picture plays on Android phones.

So no control promises a working embedded TV.

**Why not a WKWebView port in this pass.** An off-screen WKWebView's pixels can only be captured as snapshots. That is slow, and
whether video frames appear in it would have to be proved on a device. A native plugin that can't be compiled here would also put
the first Xcode build at risk. **Gap:** iOS players can't see the TV picture or browse it.

### Compile harness and CI

- **iOS passes:** `Tools/CompileCheck/check.sh --ios` adds iOS player passes, release and development, with Unity's iOS defines
  (`UNITY_IOS`, `UNITY_IPHONE`, `PLATFORM_IOS`), without editor folders, Steamworks.NET or NUnit.
  - An error planted under `#if UNITY_IOS && !UNITY_EDITOR` failed the iOS pass, while the editor and Android passes stayed clean,
    so the iOS branches really are compiled.
  - Flags combine, for example `--android --ios --ads`.
- **CI:** `compile-check.yml` runs `--android --ios --ads`. `headless-tests.yml` also checks out `ProjectSettings` for the
  settings drift guards.
- **Harness limits:** these are type checks only, and the editor API is in the same stub. Native iOS code (there is none) and IL2CPP
  and AOT behavior aren't exercised.

## Checks after the change (HEAD of this branch, including the bug-sweep commits)

| Check | Result |
| --- | --- |
| `Tools/CompileCheck/check.sh --android --ios --ads` | 13 passes, 0 errors each, parsed as C# 9 (Unity 6's language version): editor (894 files); Android and iOS × release and development (440 files each); free editions with and without the ads plugin (see `MOBILE_ADS.md`) |
| `dotnet test Tools/HeadlessTests/HeadlessTests.csproj -c Release` | 944 passed, 0 failed, 4 skipped (the same 4 as the baseline). New: 32 `IosPortTests`, 70 `MobileAdsTests` (see `MOBILE_ADS.md`), 24 `CrossplayRecoveryTests` (see `CROSSPLAY_TEST_PLAN.md`), 21 `AppSecurityTests` (see `APP_SECURITY.md`) and 3 `SweepFixTests` (see "Bug sweep" below) |
| `dotnet run --project Tools/LogicTests -- --noresult` | 17 of 17 passed |
| `Tools/AndroidPluginTests/run.sh` | 68 checks passed. With `ANDROID_JAR` set to Robolectric `android-all` 16, every Java plugin compiles warning-free against the Android 16 framework (CI: `android-plugins.yml`) |

## Bug sweep (after the app-security commit)

A pass over the whole branch and the game code around it. Tools used:

- the C# compiler with warnings on;
- a throwaway Roslyn checker for Unity-specific mistakes:
  - misspelled or mis-signed Unity messages;
  - coroutines that are never started;
  - discarded results of pure calls;
  - subscriptions that are never removed;
  - off-by-one `Random.Range`;
  - collections changed inside `foreach`;
  - `GetComponent` on non-components;
  - layer masks passed as distances;
  - `NetworkVariable` writes without a server guard;
- reading the code by hand.

Microsoft's `Microsoft.Unity.Analyzers` package wasn't run, because this session's permission rules blocked loading it.

Bugs found and fixed. Reverting a fix fails a test, a source guard, or (for the C# 9 check) a planted file:

| Bug | Fix | Commit |
| --- | --- | --- |
| An online guest whose leave took a few seconds (leaving the internet session is a round trip to the lobby service) lost its post-match ad: the menu was checked once, 0.75 s after it loaded, found the session still busy and dropped the chance. A consent form waiting for that menu was dropped the same way | The menu is re-checked every 0.25 s while the chance is fresh: up to 30 s after leaving Results, and for the consent form up to 30 s after the menu loads. Any other choice still cancels it | `2fe6f708` |
| Google Mobile Ads and UMP callbacks could run off Unity's main thread. `RaiseAdEventsOnUnityMainThread` is obsolete in v11.6.0 and never covered UMP | Every SDK callback is posted to a bounded main-thread queue (`AdsMainThread`) and drained in `PostMatchAds.Update`. Ad events are still checked against the request they belong to | `2fe6f708` |
| `RequestConfiguration.TagForUnderAgeOfConsent` is obsolete in v11.6.0 | `AgeRestrictedTreatment` from a new `AdProductionConfig.AgeRestriction` setting (Unspecified by default). UMP's own under-age tag is unchanged | `2fe6f708` |
| Hangout TV: a link the remote holder tapped within 0.4 s of a remote button (PLAY, BACK 10S, TV SIZE...) was refused by the host, and the holder's own TV then reloaded the old page | Buttons and browsing reports are rate-limited in separate per-guest buckets (`TvRemoteThrottle`) | `f4ad98ce` |
| The compile check parsed the project with the newest C# version, so syntax Unity 6 rejects (file-scoped namespaces, record structs, global usings...) would have passed CI | The project is checked as C# 9. A planted file-scoped namespace fails | `37e11059` |

Checked and found not to be bugs:

- every `NetworkVariable` write is server-guarded;
- the remaining checker hits are intended: literal ray distances, `TryParse` results ignored on purpose, static hooks that
  live for the whole app, and `Clone` onto another instance;
- weapon wheel, lock-on, scoreboard, evidence staging, ambience arrays and index wrap-around: no defects found;
- the JNI call that creates the TV view with the activity as its `Context` resolves the same way as the existing Android path.

## What was reused, and checked for iOS

- **Touch, layouts and keyboards.**
  - Every touch screen gets the compact phone layout (`PhoneHudLayout.Compact` is `TouchControls.Enabled`). The fourth pass's
    layout check covers 20:9 to 4:3, which includes iPhone and iPad shapes.
  - The touch layout and front menu re-lay-out when the screen changes size.
  - Keyboards: port is NumberPad, LAN address is NumbersAndPunctuation, join code is ASCIICapable, TV is URL. All exist on iOS.
- **Safe area.** HUD, menus and touch controls use `Screen.safeArea` (`SafeAreaFitter`). On iOS that excludes the notch or Dynamic
  Island on the left or right side in landscape, and the home indicator. The first swipe is deferred at the top and bottom edges.
- **Gamepad.** Polling goes through the Input System's `Gamepad.current`. The Android trigger layout override is
  `UNITY_ANDROID`-only and is never installed on iOS. MFi, Xbox and DualSense pads go through Unity's iOS GameController support
  and still need a device check.
- **Graphics and performance tiers.** The 900p cap, phone presets, light budget, auto resolution, grass, mesh LODs and occlusion are
  all keyed on `isMobilePlatform`. The scene processors run for every target, and `GrassMobileBuildProcessor` already includes
  iOS.
  - Thermal: `AutoResolution` reads Android's thermal status only. On iOS it gets -1 (no cap), and Unity's own iOS thermal
    frame-rate throttle (`adjustIOSFPSUsingThermalState: 1`: 30 fps when serious, 15 when critical) is already on.
  - Memory: `PhoneMemory` uses `Application.lowMemory`, which iOS raises on memory warnings.
- **Lifecycle.** Suspend on background. `OnApplicationPause` and `OnApplicationFocus` already:
  - pause solo matches;
  - mute the mic;
  - reset touch;
  - keep the pause menu shut during system prompts.

  As on Android, iOS doesn't run a hosting game in the background, so the phone-host lobby warning and the guest "host quiet"
  notice apply unchanged. No background modes were added.
- **Crossplay.** The platform isn't part of the build id. An iOS build from the same commit and game version has the same
  `v0.2.0 · <id>` label and meets PC and Android. Roster tags show "(PHONE)" for iOS too. Nothing in the protocol changed.
- **Steam, files and processes.** Steamworks is `UNITY_STANDALONE_WIN` only. The `Process` uses are in try/catch, behind mobile
  guards, or in command-line-only review probes that never start on iOS. Settings use `PlayerPrefs`.

## Remaining blockers and gaps

**Infrastructure (needed before an iOS build exists):**

1. A Mac with Xcode. Unity's 6.4 page, via search, recommends Xcode 16 or later; check Unity 6000.5's page.
2. Unity 6000.5.3f1 with **iOS Build Support** and a license.
3. The four Git LFS objects (`git lfs pull`), which are pointer files here. Roughly 10 GB of free disk, judging by the Android
   build's IL2CPP footprint.
4. An Apple Developer account owned by the user, for signing on a device.

**Known gaps:**

- No hangout TV picture on iOS.
- No native share sheet: invites use the clipboard.
- No iOS thermal input to auto resolution (Unity's thermal frame-rate throttle applies instead).
- No Game Center.
- Voice stops while the game is in the background (no background audio mode).
- The app size of a release build with full textures hasn't been measured. Compare it against App Store Connect's limits before
  release.

**To check on a device:**

- Vivox's audio route on iPhone (speaker vs earpiece). If voice or game audio drops to the earpiece when voice connects, try Player
  Settings › iOS › "Force iOS Speakers When Recording" and test with headphones as well.
- The Unity iOS keyboard's Done button on NumberPad.
- Whether `UIRequiresFullScreen` behaves on the newest iPadOS.

**Release paperwork (the owner):** export-compliance answers (the game uses HTTPS and TLS), the App Store privacy label, the age
rating, and the store bundle id.

## Mac build steps

1. On the Mac, clone the repository and run `git lfs pull`.
2. Open the project once in Unity 6000.5.3f1 with iOS Build Support installed.
3. Export the Xcode project:

```bash
Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.IosBuilds.BuildDevelopment -iosTeamId YOURTEAMID -quit -logFile -
```

4. Build for a connected device with the user's own team (automatic signing, profiles managed by Xcode):

```bash
xcodebuild -project Builds/iOS/Development/Xcode/Unity-iPhone.xcodeproj -scheme Unity-iPhone -configuration Debug -destination generic/platform=iOS -allowProvisioningUpdates DEVELOPMENT_TEAM=YOURTEAMID build
```

Or open `Unity-iPhone.xcodeproj` in Xcode, choose the team under Signing & Capabilities, pick the device and Run. If a plugin adds
CocoaPods (for example the ads plugin in a free build), open `Unity-iPhone.xcworkspace` instead.

**Signing:** use the user's own Apple ID and team in Xcode. Certificates and profiles stay in the Mac's keychain and Xcode account;
nothing is committed. A team ID is a public identifier and is passed on the command line, not saved. For TestFlight, archive with
`-configuration Release` and a store bundle id, then upload from Xcode's Organizer. That's the owner's step, and it isn't
authorized from this branch.

## Device acceptance (iPhone with a notch or Dynamic Island, and an iPad)

1. Boot to the main menu. There's no EXIT, and no paste alert appears on its own.
2. Solo play on each map (Mansion, DetroitNeighborhood, AfterParty, WhiteParty), in both landscape directions.
3. Touch controls, and switching to a gamepad and back.
4. Every menu and the HUD stay inside the safe area.
5. Microphone, on a fresh install:
   - JOIN GAME shows the prompt with the usage text;
   - **Allow** → TALK works;
   - **Don't Allow** → listen-only, with the Settings wording;
   - turning it on in Settings → TALK works after returning.
6. Suspend and resume:
   - Home in the middle of a solo match → paused on return;
   - a call or notification while holding TALK → the mic is muted and TALK released;
   - lock and unlock.
7. LAN:
   - HOST LOCAL / LAN shows the local network prompt;
   - allowing it lets a PC or Android player join by `address:port`;
   - denying it means only Internet play works.
8. Thermal and memory: 20 minutes in DetroitNeighborhood at night (frame rate, heat, no memory-warning termination), with an
   Instruments capture if possible.
9. Crossplay: a Windows build, an Android APK and the iOS build, all from one commit, show the same build label. Each one hosts
   while the other two join over Relay. The iOS host's lobby warning appears.
10. Hangout: the TV shows the site name without a picture, the remote works, and USE THE SCREEN is disabled.
