# Hangout party games and host tools — November 4, 2026

Pause > **HANGOUT** > **PARTY GAMES** adds a game of tag for everyone and two tools for the host. The pause menu's
hangout button now reads **HANGOUT**, since that page covers more than invites and warps.

## Tag

- Any guest can choose **START A GAME OF TAG** once at least two people are out of chill mode. One player is picked at random to be IT.
- When IT lands a slap, IT passes to the slapped friend, who is still thrown as usual. That friend can't tag the previous IT back for 3 seconds.
- Each round lasts 3:00. The player who spent the least time as IT wins, and ties go to whoever joined the game first. The results announcement names the winner and the player who was IT longest.
- Chilling guests sit out, because a slap can't reach them. If IT turns chill on, leaves or drops out, IT passes to a random remaining player. If fewer than two players remain, tag ends.
- Guests who arrive mid-game join in automatically. The host can end tag early, and starting a real match clears it.
- The HUD shows **YOU'RE IT · SLAP SOMEONE · 2:31** in pink for IT. Everyone else sees **TAG · KAI IS IT · 14 m · 2:31**, which is placed below the chill indicator and, on touch screens, below the speedometer.

## Host tools

- **GATHER EVERYONE HERE** brings available guests into rings around the host, starting in front of the host and facing inward. Every landing uses the same checks as a meet-up warp: supporting ground, standing room and a clear view of the host. Landings are at least 0.9 m apart. Guests who are chilling, hiding, swimming, riding or down stay where they are, and the announcement counts how many couldn't come.
- **BRING BACK THE CARS** removes the current cars, puts their riders on foot, and parks a fresh set near the spawns.
- These two tools share a 3-second cooldown, so pressing either twice does nothing extra.

## Code

- `HangoutRules` contains the tag and gather rules: start conditions, IT selection, tag-backs, the winner, HUD and announcement text, and ring positions.
- `MatchStateNetwork.HangoutExtras.cs` contains the host-side tag state. Peers read two replicated values, `HangoutTagIt` and `HangoutTagLeft`. The file also contains gather and car respawn.
- `NetworkPlayerCharacter.Hangout.cs` passes IT when a hangout slap lands. It also adds `RequestHangoutTagRpc`, available to the owner only, and `GatherToServer`. Meet-up warps and gathers share the landing check `TryHangoutLanding`.
- `PlayerMenuUI.HangoutGames.cs` is the live-updating PARTY GAMES page. `HangoutHud` shows the tag status line.

## Validation

- Offline compile check (`Tools/CompileCheck/check.sh --android`): editor **0 errors in 841 files**, Android release and development player **0 errors in 400 files** each.
- .NET headless suite: **666 passed, 0 failed, 3 skipped**. This includes 8 new `HangoutSocialRulesTests` cases for tag and gather rules.
- The new Unity play test `HangoutTagAndHostToolsWorkFromThePartyGamesMenu` covers the menu path, a real slap passing IT, the tag-back block, chill ending a two-player game, gathering versus chilling guests, the car respawn and clearing tag for a real match. It compiles, but it **has not run**, because this environment has no Unity editor. Run it in the Test Runner before shipping, along with the existing hangout suites, to confirm the menu layout on PC and touch.
