# Hangout social improvements — November 3, 2026

Pause > **HANGOUT** now has a live room summary, the invite code, a personal chill switch, and **MEET UP WITH A FRIEND**.

- The friend picker shows names, distances, and what each guest is doing. It updates while open as people arrive, leave, hide, get up, or enter a vehicle. Select a guest to meet that particular person. Unavailable destinations show why, and larger rooms have pages.
- **CHILL MODE** opts you out of prank effects in both directions. Slaps, bullet shoves/flinches, shotgun launches, and car bumper launches respect both guests' settings. You can still fire at scenery, drive, emote, explore, and talk. A small HUD indicator reminds you when chill mode is on. Respawning preserves the setting; starting a real match clears it.
- Meet-up warps try behind the friend, then either side, then in front, using the friend's actual heading. Each landing needs supporting ground, standing room, and a clear view on the same floor. A blocked destination leaves you in place and explains why.
- **BACK TO SPAWN** immediately releases your car seat. Hangout respawn requests also stop at the mode boundary, so they cannot interrupt actions in a regular match.
- Touch gun aiming now measures the assist cone from the camera view. The shoulder-camera offset used to make a nearby friend miss the cone even when the crosshair was only slightly off. Targets still need to be in the gun's range and visible from both the muzzle and camera.

The front-menu description explains chill mode and meeting up. The menus support keyboard/mouse, controller navigation, and the compact touch layout.

## Validation

- Unity 6000.5.3f1 compiled the runtime and editor scripts, including Netcode's RPC processing.
- **57 / 57** desktop Unity checks passed in `Recordings/HangoutSocial_2026-11-03/social_v2.xml`. These cover the original hangout, guns, driving, touch rules, rotated warp directions, live friend selection, blocked/unsupported landings, car-seat recovery, mode changes, and mutual chill protection.
- The new pure-rule cases also run in the .NET headless suite. Full result: **625 passed, 1 failed, 3 skipped**. The existing `DiddyRotationRulesTests.TheLobbyBannerSaysWhatYouAskedForUntilRolesAreCast` failure was present before this work: a 49-character lobby line exceeds its 44-character budget.
- Desktop menu captures were rendered and visually reviewed in `../Porting/ControllerMenus/Captures/hangout_social_hub.png` and `hangout_friend_picker.png`.
- **59 unique Unity checks have passing final results across the runs.** In addition to the 57 desktop checks, `HangoutSocialMenusWorkWithTouch` passed with the phone graphics tier and compact menus, and `HangoutTouchControlsFireDriveAndRelabel` passed after the aim correction. The latter's final result is in `Recordings/HangoutSocial_2026-11-03/touch_complete_v1.xml`. Its driving wait now requires both travel and speed before releasing GAS, since the speed threshold alone can be reached before two metres.
- Compact phone menu captures were rendered, checked for text overflow, and visually reviewed in `hangout_social_hub_phone.png` and `hangout_friend_picker_phone.png` in the same captures folder. `Recordings/HangoutSocial_2026-11-03/verification.json` maps the latest result for each Unity check to its raw XML run, including earlier diagnostic runs.

## Windows review build

Launch `Builds/HangoutSocial_Windows_2026-11-03/ProjectHollywood.exe` and open **HANGOUT**. Keep the entire build folder together when sharing it with friends. Everyone joining must use this build; the earlier Android APK has a different multiplayer content id.

- All eight enabled saved scenes are included. Unity reported **Succeeded, 0 errors, 2862 MB**.
- Multiplayer content id: `content:9098d0c4ee373d57`. The id was verified in the compiled player; `windows_verify_v1.exit.json` records exit 0.
- The built Windows host and client connected locally, loaded the replicated match state, entered a normal round, and completed with **exit codes 0 / 0** and no detected runtime exceptions. Evidence: `Recordings/HangoutSocial_2026-11-03/player_smoke.json` and the accompanying player logs. This complements the hangout-specific Unity checks above.

The graphics-enabled packaging attempt was stopped by the memory guard. Building with graphics disabled completed all scenes. The first wrapper check then incorrectly decoded the DLL's whole binary as UTF-16, missing an id stored at an odd byte offset. The checker now compares bytes; the corrected verification passed against the completed player. The original logs are retained in the recordings folder.

These checks use local hosted sessions with bots standing in for guests. Real internet peers and a physical Android device have not been tested in this pass.
