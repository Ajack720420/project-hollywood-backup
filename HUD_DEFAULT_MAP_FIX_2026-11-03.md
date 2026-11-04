Freakwood Hills is now the default arena in the game configuration, Bootstrap, multiplayer menu, hosting fallbacks, command-line hosting, and the solo/hangout map rotation. Saved map selections still take effect.

Controllers always retain the inventory/ability tray, health or oil-pressure card, nerve meter, timer, interaction prompts, aiming, combat feedback, stamina and carried-soda information. An older saved GAMEPLAY HUD: OFF preference cannot remove these essentials while a controller is in use. Connecting a controller continues to hide the touch buttons and drag zones.

The controller's optional role/objective cards, opening guide, routine feed and HUD-help line default to hidden. Pause > HUD DETAILS switches those extras independently of the keyboard/touch HUD preference. Major announcements and action progress remain visible.

Validation:

- Windows runtime, editor, Android release and Android development sources compile against the installed Unity assemblies with zero errors. Logs and the repeatable compile helper are in `Recordings/ControllerHud_2026-11-03/`.
- All six new Unity regression cases pass: serialized/menu map defaults; guest and hunter HUDs with the older HUD-OFF preference on desktop and simulated touch screens; and independent controller-detail settings. These also check the touch overlay, expanded tray Canvas, nerve meter, interaction prompts, stamina and soda. The complete HUD fixture run has 21 passes and two existing assertions expecting pre-photo-system text (`FIND A RECEIPT` and `RECEIPTS SENT`). Results: `Recordings/ControllerHud_2026-11-03/hud_v2.xml`.
- The headless suite has 635 passes, three skips and the previously documented lobby-banner length failure (49 characters versus its 44-character budget). Results: `Recordings/ControllerHud_2026-11-03/controller_hud_defaults.trx`.

The controller HUD canvases were rendered in Unity and visually checked for both roles. This pass uses simulated input modes in the editor; it does not constitute a physical Android/controller test. These are project-source changes; a rebuilt Android APK is needed to receive them on a device.
