# Crossplay, rematch and reconnect: what's automated and what needs devices (5 November 2026)

This covers matches and rematches between PC, Android and iOS, recovery from dropped connections, backgrounding, and the free
edition's between-match ads.

Two kinds of check are involved. The cloud runs the game's own rules and timings as tests (`Tools/HeadlessTests`). The
phone-side behavior (NGO, Relay, real Wi-Fi, OS suspend, native ads) can only be confirmed on devices, with the matrix at the end.

## Fixed in this pass: a guest who drops during the results could never get back

**Before.** The host held a dropped guest's place (`RecoveryLedger`, 45 s) only while a match was **Playing**. Fresh joins are only
taken in the lobby and countdown (`SessionController.AllowsFreshPlayers`), so on the **results** screen a guest whose connection
dropped had neither:

- a held place;
- a way to join fresh.

Their automatic reconnect was refused with "This match has already started". That refusal is final, so they stopped retrying and
missed the rematch.

This happens easily on phones. The transport drops a silent peer after 30 s (`m_DisconnectTimeoutMS: 30000` in `Bootstrap.unity`),
which covers:

- a phone that switches apps on the results screen for more than 30 s;
- a Wi-Fi blip;
- a phone **host** that goes to the background, which drops all its guests at once.

**Now.**
- **Held during results too.** `NetDisconnectRules.HoldsPlaceForReturn` holds the place during the match and its results
  (`SessionController.CaptureServerDeparture` uses it). It never holds it for RETURN TO MAIN MENU or while the host is closing.
- **Same mechanism as before.** The reconnect goes through the existing capability-checked reservation. Nothing in the protocol,
  the game version or the build id changed.
- **One source for the retry timing.** The retry waits (1, 2, 4, then 8 s) and the 6 s per attempt are now constants in
  `NetDisconnectRules`, used by `ReconnectRoutine` and by the tests.

**Timelines checked by `CrossplayRecoveryTests`.** They use the real constants: 30 s transport timeout, 45 s grace, the backoff and
the attempt length.

| Situation | Result |
| --- | --- |
| Phone guest backgrounded on the results for under 30 s | Never dropped |
| ... for 31 to about 73 s | Dropped, then **restored to its place** on resume (before this fix: refused) |
| ... for longer than that | Told the match has moved on; stops retrying (one attempt, no loop) |
| Phone host backgrounded 40 or 55 s on the results, or 55 s mid-match, with PC, Android and iOS guests | All three get their places back after the host returns |
| Phone host away longer than the guests' 45 s retry window | Guests give up and go back to the menu. The host's own message names backgrounding |
| Host presses PLAY REMATCH while a guest is reconnecting | The held place ends (as before). The guest joins the countdown fresh, which sends the lobby back to waiting until they press READY; it then restarts by itself |
| Guest returns after the rematch has started | Refused once with a clear reason; no retry loop |
| A ticket with the right peer id but the wrong capability | Refused. The real guest still gets the place |
| Every phase | Either holds a dropped guest's place or takes fresh joins (no phase strands them) |

**Platform matrix (`CrossplayRecoveryTests`).**
- A PC, Android or iOS guest's join ticket decodes on any host, keeping its platform, name and reconnect identity.
- A different build is refused once with "Different game build", without a retry loop, and frees the guest's internet lobby slot.
- A future platform value is shown untagged rather than refused.
- Android and iOS both show as "(PHONE)": the roster can't tell them apart without a protocol change, so none was made.

## Ads between matches: covered by `MobileAdsTests`

See `MOBILE_ADS.md`. The parts relevant to sessions:

- **Where an ad can appear.** An ad never shows during online results or a rematch, for host or client. It can only appear on
  solo PLAY AGAIN, or at an idle main menu after RETURN TO MAIN MENU.
- **No ad or consent form over a new session.** After Codex's review, an ad that finishes loading after HOST, JOIN or SOLO starts
  is never shown. Neither is a consent form whose answer arrives after a session started.
- **Reconnect paths never show an ad.** A guest that drops to the menu while reconnecting doesn't get one, because the menu isn't
  idle while reconnecting and the opportunity is dropped.

## Running the checks

```bash
dotnet test Tools/HeadlessTests/HeadlessTests.csproj -c Release
```

```bash
Tools/CompileCheck/check.sh --android --ios --ads
```

## Device matrix (still to do)

**Build** a Windows player, an Android APK and an iOS build from **one commit**:

- `CrossplayDevBuilds.BuildWindows`
- `CrossplayDevBuilds.BuildAndroid`
- `IosBuilds.BuildDevelopment`

All three must show the same `v0.2.0 · <id>` build label. For ads, add the free Android and iOS development builds
(`MobileEditionBuilds`); they carry the same label.

**Run every row over Relay (internet), and the LAN rows over one Wi-Fi network:**

| # | Host | Guests | Steps | Expect |
| --- | --- | --- | --- | --- |
| 1 | PC | Android, iOS | Join by code, play a full match, PLAY REMATCH twice | Everyone in each rematch; roster shows (PC)/(PHONE) |
| 2 | Android | PC, iOS | The same | The same, and the phone-host warning |
| 3 | iOS | PC, Android | The same | The same |
| 4 | Any | iOS guest | On results, Home for 45–60 s, then return | iOS guest restored to its place; the rematch includes them |
| 5 | Any | Android guest | Airplane mode for 40 s on results, then off | Restored |
| 6 | Any | Phone guest | Home for 90 s on results | "already started" / menu, no retry loop; can join the next lobby |
| 7 | Phone | PC, phone | Host goes Home 40 s on results, then 40 s mid-match | Guests see "no reply from the host", then are restored after the host returns (LAN first; Relay may close the host's allocation, record what happens) |
| 8 | Any | Any | Guest reconnecting while the host presses PLAY REMATCH | Guest joins the countdown fresh, readies, and the match starts |
| 9 | PC | Free Android, free iOS | Finish an online match, RETURN TO MAIN MENU | Test interstitial at the menu only; nothing during results or rematch; no ad for a guest whose host ended the session |
| 10 | Free phone | none (solo) | Finish a solo match of 150 s or more, PLAY AGAIN | Test interstitial, then the rematch; audio and touch come back; no pause menu behind it |
| 11 | Free phone | none | RETURN TO MAIN MENU, then press HOST within 2 s | No ad over the new lobby |
| 12 | Free phone, fresh install, EEA debug geography | none | Launch, start hosting immediately | The consent form doesn't appear over the lobby; it appears at the next idle menu |

**Record for every row:**

- the build label on each device;
- the platform and OS version;
- network type;
- time away;
- the outcome;
- the host and guest log lines `CLIENT_DISCONNECTED`, `PLAYER_REGISTERED` and `ROLE_ASSIGNED`.
