# Free, ad-supported mobile edition (5 November 2026)

This is the groundwork for a free Android and iOS edition that shows a between-match interstitial ad (often a video), next to the
existing paid / ad-free builds. **No ad has been loaded or shown on any device, and no live ad traffic was generated.** What was
verified here is described under [What was checked](#what-was-checked). Everything that needs Unity, a phone, or the owner's
AdMob account is listed under [Still needed](#still-needed).

## Status at a glance

| Item | State |
| --- | --- |
| Default for every existing build (Windows/Steam, Android, iOS) | **Ad-free, unchanged.** No ads code initializes; no SDK in the project |
| Free edition switch | `PH_FREE_ADS` scripting define, set for one build at a time by `Editor/MobileEditionBuilds.cs` (Android and iOS) |
| Ad network adapter | Google AdMob, `Ads/AdMobBackend.cs`, compiled only with `PH_ADMOB` |
| Google Mobile Ads Unity plugin | **SDK not installed in this project** (deliberate, see below). Pinned to **v11.6.0** (tag commit `8ea7b04`, 12 October 2026): GMA iOS SDK ~> 13.11, GMA Android SDK 25.5.0, Android min API 24, needs `com.unity.external-dependency-manager` 2.1.0 |
| Adapter verification | Type-checked against the plugin's **shipped v11.6.0 DLLs**. Not yet run in Unity or on a device |
| Ad ids | Development: Google's test ids only. Release: the owner's ids in `Ads/AdsProductionSettings.cs`, which are **empty**, so release FreeAds builds show no ads (fail closed). Which kind of build it is gets fixed at compile time (`MobilePlatformRules.DevelopmentBuild`), so a store build can't be flipped to test ads. Tamper measures: `APP_SECURITY.md` |
| Consent | Google UMP (consent form where required, live `CanRequestAds()`, privacy options entry). Runs on a device only |
| iOS tracking (ATT / IDFA) | **Not used.** No ATT prompt and no `NSUserTrackingUsageDescription`. Ads still work without the IDFA |
| Rewarded ads, in-app purchases | Not implemented (not requested) |

## Interstitial, not rewarded

The free edition uses an **interstitial**: a full-screen ad between matches. The network decides whether a given interstitial is a
video or a static ad, so nothing here guarantees video. It isn't a **rewarded** ad: the player gets nothing for watching and loses
nothing by closing it. No reward is offered, claimed or granted, and nothing in gameplay or progression depends on an ad.

## Why the SDK isn't in the shared project

When the Google Mobile Ads plugin is installed, it changes **every** Android and iOS build made from the project. These come from
the plugin's own v11.6.0 source:

- Its manifest and plist build steps (`ManifestProcessor`, `PListProcessor`) stop any Android or iOS build that has no AdMob app id.
- Its Android library merges in its own manifest entries, including the advertising-ID permission that Google Play's ads library
  declares.

Installing it in the shared project would break or change today's paid builds. So the plugin goes only into a **separate
checkout of the same commit** that makes free builds:

```bash
git worktree add ../hollywood-free HEAD
```

```bash
../hollywood-free/Tools/MobileAds/install-admob.sh
```

The script adds one line to that checkout's `Packages/manifest.json`, pinned to the version the adapter is checked against:

`"com.google.ads.mobile": "https://github.com/googleads/googleads-mobile-unity.git?path=packages/com.google.ads.mobile#v11.6.0"`

Don't commit that line to the shared branch.

The multiplayer build id hashes the game's `.cs` files plus the Unity version, game version and protocol. It doesn't hash
`Packages/manifest.json` or scripting defines (`MultiplayerBuildStamper.ComputeContentBuildId`). So a free build from that checkout
and a paid build from the same commit get **the same build id**, and free and paid players on PC, Android and iOS meet in the same
lobbies.

Why not OpenUPM? `package.openupm.com` and Unity's package registry were blocked from this cloud session, so a scoped-registry
install couldn't be tested here. The git URL above points at Google's own repository and tag. Google's quick start also documents
installing through Unity Package Manager.

## Build commands

Run these in the free checkout (after `install-admob.sh` and one Unity open so packages resolve), or in the shared checkout to get
a FreeAds build with no ad adapter. The no-adapter build shows no ads and logs why.

```bash
Unity -batchmode -projectPath . -buildTarget Android -executeMethod ProjectHollywood.Editor.MobileEditionBuilds.AndroidFreeAdsDevelopment -quit -logFile -
```

```bash
Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.MobileEditionBuilds.IosFreeAdsDevelopment -quit -logFile -
```

```bash
Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.MobileEditionBuilds.IosFreeAdsRelease -quit -logFile -
```

The same three are in the menu under ProjectHollywood › Builds › Free edition (ads).

| Build | Output | Id | Ads |
| --- | --- | --- | --- |
| Android free, development | `Builds/Crossplay_Dev/Android_FreeAds/ProjectHollywood-free-dev.apk` | `com.redumbrellagames.projecthollywood.dev.free` | Google test ads |
| iOS free, development | `Builds/iOS/Development/Xcode` | `com.redumbrellagames.projecthollywood.dev.free` (or `-iosBundleId`) | Google test ads |
| iOS free, release | `Builds/iOS/Release/Xcode` | as above | The owner's ids. **Refused** while the plugin is installed and the production settings are incomplete, so no store build carries a placeholder app id |

These reuse the existing Android dev build (`CrossplayDevBuilds`) and iOS export (`IosBuilds`). Each one adds `PH_FREE_ADS` (and
`PH_ADMOB` if the plugin is present) for that build only, writes the right AdMob app id into the plugin's settings, and puts both
back afterwards. There's no release Android pipeline in the project yet (signing, AAB), for either edition.

## When an ad can appear

The rules live in `Ads/AdOpportunityLedger.cs` and `Ads/PostMatchAds.cs`; the defaults are in `AdCadence`.

**One opportunity per normally completed match.** An opportunity is recorded when the host's `MatchResultRpc` reaches this
phone, right after `PlayerProgress.RecordMatch`, so results and progression are saved first. That RPC is only sent when
`ProgressionRules.CountsForProgress` holds. So these never earn one:

- leaving early;
- RESTART MATCH (`HostEndedMatch`);
- a host abort;
- the hangout, which never completes.

The match token is local to the phone: it counts each start of `Playing` that doesn't come from a round transition. A repeated
result for the same match is ignored, and an opportunity is used once at most.

| Moment | Ad? | Why |
| --- | --- | --- |
| Solo results, **PLAY AGAIN** | Yes, before the rematch starts | The phone runs the whole match against bots on a local host. Nothing is live during Results, and there's no other peer |
| Solo or online results, **RETURN TO MAIN MENU** | Yes, about 0.75 s after the main menu loads | The ad waits until the session has closed: the host has disconnected its guests, or the client has left. No peer depends on this phone any more |
| Online results, host's **PLAY REMATCH** | **No** | A native ad can pause or background the app. A paused host freezes the server for every guest and they may time out (up to 30 s) |
| Online results, client waiting for the host | **No** | The host can start the rematch at any time, and the client would be under an ad while live play began |
| Any later opportunity once a countdown or match starts | **Dropped** | No ad is ever delayed into gameplay that has resumed |
| Main menu reached by a disconnect, host leaving, or failed join | **No** | It isn't a voluntary between-match transition |
| App launch, gameplay, round transitions, death, spectating, pause, focus changes, scene loads | **No** | Only the two moments above ever ask |

**Cadence and caps.** These are the `AdCadence` defaults; every one can be changed.

| Setting | Default |
| --- | --- |
| Minimum match length | 150 s |
| Matches per ad | 1 qualifying match |
| Cooldown between ads | 240 s |
| Ads per app session | 6 |
| Wait for consent, start-up and load | 6 s, then carry on without an ad |
| Load attempts | 2 within that wait |
| Never-closed safety net | 150 s |
| Menu arrival window after RETURN TO MAIN MENU | 30 s |

A skipped opportunity isn't kept for later. A load that doesn't fill doesn't count against the cap or the cooldown.

**The game always carries on, exactly once** (`Ads/InterstitialFlow.cs`). Whatever the button would have done (the rematch, or
nothing at the menu) runs once in every case:

- the ad closes;
- there's no consent;
- the device is offline, or there's no fill (with bounded retries);
- initialization fails;
- the wait times out;
- the ad fails to show;
- the ad never reports closing;
- the adapter throws.

Late, repeated or stale callbacks are ignored (generation counters), and a late-arriving ad is destroyed rather than shown
later. A second tap does nothing while a transition waits, and PLAY AGAIN is disabled meanwhile.

**Every SDK callback reaches the game on Unity's main thread.** On Android the Google SDKs call back on Android's own threads.
The adapter posts each callback (consent update, form load and show, privacy options, start-up, ad load, and the full-screen
events) to `AdsMainThread`, which `PostMatchAds.Update` drains once a frame. The plugin's `RaiseAdEventsOnUnityMainThread`
switch is obsolete in v11.6.0 and wouldn't cover consent, which runs before ads start, so it isn't used.

**The menu waits for the session to finish closing.** A guest's menu loads as soon as its connection closes, but leaving the
internet session can keep going for seconds. Instead of checking once 0.75 s after the menu loads and dropping the opportunity,
the menu now re-checks every 0.25 s until it's idle, within the 30 s window. A still-needed consent form waits the same way.

**While an ad is up:**

- game audio is paused, and put back to exactly its previous state afterwards;
- touch input is reset;
- the pause menu doesn't open on the focus or pause change;
- on iOS, `MobileAds.SetiOSAppPauseOnBackground(true)` pauses Unity's loop.

A scene change or disconnect abandons the flow: audio and input are restored, and the stale continuation is dropped. The flow
never changes `Time.timeScale`, solo pause, or anyone's connection.

**Native UI appears only when the moment is still safe.** This was added after Codex's review. While a menu ad initializes and
loads (up to 6 s), HOST, JOIN, QUICK PLAY, SOLO and the pages stay usable. So every run carries its own check of whether an ad may
cover the screen now, and the flow asks it:

- on every frame while it waits;
- once more immediately before `Show`, even when the ad was preloaded.

The answer is "no" if any of these has happened since the ad was asked for:

- a scene loaded;
- a session started (`SessionController.BeginSessionOperation` calls `PostMatchAds.SessionStarting`, which also cancels the
  pending transition);
- a main-menu page opened (`MainMenuUI.ShowPage` calls `PostMatchAds.MenuIntent`).

It is also "no" whenever any of these holds:

- the main menu is no longer active;
- NGO is listening or shutting down;
- `SessionController` is busy or reconnecting;
- a solo match is active.

For solo PLAY AGAIN the check is that it's still the same solo match on its results with no remote peer. A "no" ends the run at
once (`NotEligible`), and the late ad is destroyed, never kept for later.

These sequences are regression tests:

- delayed load, then HOST, then the ad fills;
- eligibility lost while waiting;
- a preloaded ad when the check changes at the last moment;
- `SessionStarting` during a load.

**Multiplayer safety.** Ads are per-device UI. Nothing in the protocol changed:

- no RPC, network variable, join ticket or game rule refers to them (a headless test enforces this);
- the only networking touch is one local call inside the client-side body of the existing `MatchResultRpc`;
- the host never waits for a client's ad, and no peer can start live play under one;
- paid / ad-free clients never install `PostMatchAds`, so they never initialize the SDK or request anything.

## Consent and privacy

- **UMP at start-up, with no UI.** In the free edition, `ConsentInformation.Update` runs at launch, as Google advises:
  - It has a 10 s timeout and at most 3 attempts per run of the app.
  - Its callback **never opens a form itself**. A headless guard checks the adapter's `Refresh` for this.
- **The form only at an idle main menu, checked at the moment it appears.** If the update says the form is required
  (`ConsentStatus.Required`), the form goes through two stages, using the plugin's separate APIs (v11.6.0):
  1. **Load** (`ConsentForm.Load`, no UI). This starts only while the "idle main menu" check passes, and is limited to 8 s and 3
     loads per run of the app.
  2. **Show** (the loaded form's `Show`). This is called only if the load is still current and the check passes again at that
     instant.

  Google's combined `LoadAndShowConsentFormIfRequired` isn't used, because it presents without that last check (a headless guard
  enforces this). After Codex's second review:
  - Starting a session (`SessionStarting`), opening a menu page (`MenuIntent`) or a scene load **drops a form still loading**.
  - A late load is discarded and **never shown**: no surprise prompt later. A later idle main menu may start a fresh load.
  - A late `Update` answer after the player started hosting or joining shows nothing.
  - **While the form is on screen**:
    - `SessionController.BeginSessionOperation` refuses to start a session ("Finish the privacy choices first.");
    - no ad shows;
    - native UI that never reports closing stops being tracked after 120 s, so play is never blocked indefinitely.

  Until consent is resolved, a fresh player stays on the no-ad path (`CanRequestAds()` is false), and play is never blocked. This
  is a consent form, not an ad; no ad is shown at launch.
- **No cached consent.** `ConsentInformation.CanRequestAds()` is asked live before initialization, before each load and again
  right before showing. If consent is unresolved, denied or errored, no request is made and the game carries on.
- **Privacy options.** When `PrivacyOptionsRequirementStatus` is `Required`, an **AD PRIVACY CHOICES** button appears on the main
  menu's CREDITS page and opens `ConsentForm.ShowPrivacyOptionsForm`, only while the menu is idle. UMP loads and shows that form
  in one call (no separate load), so it's tracked as on screen from the call until it's dismissed (at most 120 s). Until then no
  session starts and no ad shows beneath it. Consider adding the button to OPTIONS as well before release.
- **iOS tracking.** The game doesn't track, so it doesn't call ATT and doesn't set `NSUserTrackingUsageDescription` (the
  plugin's "User Tracking Usage Description" setting stays empty). AdMob serves ads without the IDFA. **Don't** turn on the
  "IDFA explainer" message in AdMob › Privacy & messaging unless ATT is deliberately adopted, with that Info.plist text. Declining
  tracking can never block the game, because tracking is never requested.
- **Age.** The game isn't made for children and shouldn't be in the App Store Kids category or Google Play's Families program
  (Apple 1.3 and 5.1.4 limit third-party ads there). UMP's `TagForUnderAgeOfConsent` defaults to false. AdMob's
  `AgeRestriction` (`RequestConfiguration.AgeRestrictedTreatment` in v11.6.0, which replaced the deprecated child and under-age
  tags) defaults to Unspecified, and `MaxAdContentRating` is empty (AdMob's default). The owner should set the rating to match the store age rating (Apple 2.5.18: ads must suit the app's
  age rating).
- **No personal data is sent** by the game's code. The AdMob and UMP SDKs collect what Google documents for them. That has to be
  declared by the owner (see below).

## Test and demo

- **In the editor (no SDK):** turn on ProjectHollywood › Ads › Editor demo (fake interstitials), press Play, finish a solo match,
  then press PLAY AGAIN or RETURN TO MAIN MENU. A labelled "TEST INTERSTITIAL (EDITOR FAKE)" card covers the screen for 3 s. The
  demo cadence has no minimum length and no cooldown. Turn it off the same way.
- **Headless:** `dotnet test Tools/HeadlessTests/HeadlessTests.csproj` runs `MobileAdsTests` with deterministic fakes
  (`Ads/FakeAdBackends.cs`).
- **On a device (not done here):** build a free development APK or Xcode project from the free checkout, then finish a solo match
  of 150 s or more. Google's test interstitial (marked as a test ad) should appear after PLAY AGAIN or at the menu. To force the
  EEA consent form, add the device's hashed id to `ConsentRequestParameters.ConsentDebugSettings` (`DebugGeography.EEA`) in
  `UmpConsent.Gather`, locally only.

## Still needed

**From the owner, before any live ad:**

1. In the AdMob account: an Android app and an iOS app, and one **interstitial** ad unit each. Put the four ids into
   `Ads/AdsProductionSettings.cs`:
   - `AndroidAppId` and `IosAppId` (`ca-app-pub-<16 digits>~<10 digits>`);
   - `AndroidInterstitialUnitId` and `IosInterstitialUnitId` (`ca-app-pub-<same 16 digits>/<10 digits>`).

   Test ids, placeholders, or units from another account are refused.
2. AdMob › Privacy & messaging: publish the GDPR message (and US state regulations messages if wanted), then set
   `PrivacyMessagesPublished = true`.
3. Set `MaxAdContentRating`, and `AgeRestriction` or `TagForUnderAgeOfConsent` if relevant, to match the store age ratings.
4. Publish `app-ads.txt` on the developer website listed in both store entries. AdMob asks for it, and an app it can't verify
   may get limited ad serving.
5. A privacy policy URL that covers AdMob and UMP, for both stores. None was invented here.
6. Store disclosures for the free edition:
   - App Store privacy "nutrition label": the data Google's SDKs collect for advertising;
   - Google Play Data safety form and the advertising-ID declaration;
   - age rating questionnaires that mention ads.
7. Decide the free edition's final bundle / package ids. The development ones end in `.free`.
8. Apple 2.5.18 asks for a way to report inappropriate ads. Check on a device that the AdMob interstitial's AdChoices / feedback
   controls meet this, or add a "report an ad" contact.

**Needing Unity, Xcode or a device:**

- Package resolution of the plugin and EDM4U in Unity 6000.5.3f1. On iOS: CocoaPods / `pod install` for the GMA iOS SDK, and
  Xcode signing. On Android: Gradle resolution of play-services-ads 25.5.0.
- That Assembly-CSharp auto-references the plugin's precompiled DLLs in a real import (the check here passed them explicitly).
- A real test-ad load and show on Android and iPhone/iPad:
  - that game audio pauses and comes back;
  - touch input after closing;
  - the solo match is still on its results after PLAY AGAIN's ad and then rematches;
  - the menu after RETURN TO MAIN MENU;
  - no pause menu behind the ad.
- The consent form in the EEA (debug geography), denial, and the privacy options form.
- Offline, airplane mode mid-load, backgrounding during an ad, and a phone call during an ad.
- Mixed lobbies (free Android, paid iOS, PC) from one commit: the same build label, no ad on online PLAY REMATCH, and none on a
  client while the host rematches.

## What was checked

All in this Linux cloud session, with no Unity, Xcode or device.

- `Tools/CompileCheck/check.sh --android --ios --ads`: 0 errors in all 13 passes:
  - the editor;
  - Android and iOS, paid edition, release and development;
  - Android and iOS, free edition without the plugin, release and development;
  - Android and iOS, free edition with `PH_ADMOB`, compiled against the **real `GoogleMobileAds*.dll` files from the v11.6.0
    package**, release and development.

  A planted call to a missing member (`InterstitialAd.NoSuchMember()`) failed that pass, while the real `InterstitialAd.Load` call
  in the same file bound, so the adapter's calls are genuinely checked.
- `dotnet test Tools/HeadlessTests`: 944 passed, 0 failed, 4 skipped (the same 4 as before), on the branch's latest commit.
  That includes 70 `MobileAdsTests`: 45 in the first ads commit, 11 from the first review follow-up, 8 from the second and 6
  from the bug sweep. The rest of the total
  includes the crossplay tests in `CROSSPLAY_TEST_PLAN.md`. The tests cover:
  - free vs paid, mobile vs desktop, test ids only in development, fail-closed release config;
  - one opportunity per completed match, cadence, cooldown and cap;
  - the rematch race, disconnects and host abort, online host/client safety;
  - consent denied or unresolved, offline / no fill / init failure / timeout / show failure, an ad that never closes;
  - stale, late and duplicate callbacks, double taps, abandon, a throwing adapter;
  - drift guards that keep ads out of the protocol and wired after progression;
  - review follow-up:
    - a late load after HOST or JOIN;
    - eligibility lost while waiting;
    - the last check before `Show`;
    - a late consent answer after a session started;
    - no form without a safe-menu check;
    - consent timeouts and bounded refreshes;
    - no ad under the consent form;
    - a declined form;
    - wiring guards;
  - second review follow-up (two-stage fake: refresh, form load, form show, privacy options):
    - refresh at a safe menu, then the form load is held, HOST begins, and the late load completes twice: zero `Show` calls, and
      no prompt later while the session runs;
    - the last check alone stops a late form;
    - a menu choice alone drops a loading form;
    - a form load that never answers is dropped and never shown late;
    - a dropped form comes back only as a fresh load at the next idle menu, and is answered once;
    - bounded form loads;
    - the shown form blocks sessions and ads until dismissed or the 120 s bound;
    - privacy options tracked from the call, idle-menu only and bounded;
    - adapter guards (`ConsentForm.Load` plus the instance's `Show`, never the combined call; the session-start guard comes
      before `IsSessionBusy`).
  - bug sweep (commit `2fe6f708`):
    - a guest still busy when it leaves Results gets its menu ad once the menu is idle;
    - the menu wait is bounded at 30 s, and any other choice cancels it;
    - the menu waits for the consent form only while the form is still wanted;
    - SDK callbacks from other threads run only when the main thread drains them;
    - the queue keeps order, survives a throwing callback and is bounded;
    - every AdMob and UMP callback goes through the queue, and ad events are checked against the request they belong to.

  Mutation checks were run by hand, and each one made tests fail:
  - removing the stale-load guard, the re-entrancy guard or the duplicate-result guard;
  - removing the check right before `Show`;
  - letting the consent form ignore the menu check;
  - treating "no predicate" as allowed;
  - removing the last check before the form's `Show`;
  - not treating a late form load as stale;
  - making the cancel do nothing;
  - removing the bound on native consent UI;
  - letting privacy options ignore the menu check.
  - the sweep: running an SDK callback straight away instead of queueing it (2 behavior tests fail), and checking the menu
    only once (the wiring guard fails; `PostMatchAds` is a MonoBehaviour, so its timing loop isn't run headless).
- `dotnet run --project Tools/LogicTests`: 17 of 17 passed. `Tools/AndroidPluginTests/run.sh`: 68 checks passed.
- API names were read from the plugin's v11.6.0 source and sample (`samples/HelloWorld`, including the test ids).
  developers.google.com, docs.unity.com, OpenUPM and Unity's registry were blocked from this session, so Google's web pages that
  Codex listed (quick start, interstitial, privacy, AdMob policy) couldn't be reopened here. Apple's App Store Review Guidelines
  (1.3, 2.5.18, 5.1.2(i), 5.1.4) were read directly.
