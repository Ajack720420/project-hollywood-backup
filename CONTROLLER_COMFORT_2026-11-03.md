# PlayStation controller comfort and menu focus

Movement reaches full speed at a three-quarter left-stick tilt. Lighter movement remains analog, and releasing the stick still stops immediately. The configured centre deadzone and the right stick's aim precision remain available.

Controllers use **Tap L3** for Diddy's sprint by default: click once and release the click, then click again or stop moving to end the sprint. **Pause > Gameplay > Assists > Controller sprint** can switch to **Hold L3**. Controller and keyboard sprint settings are saved independently. Guests already run by tilting the stick; their L3 action is dodge.

A controller reconnecting while its stick is held now takes over correctly. A deliberately held stick retains priority over mouse events from a PlayStation touchpad.

The selected main-menu option has an opaque gold tile, dark text and a `>` cursor. The phone/PC layout previously multiplied the button's focus tint by a dark or almost transparent image color, which erased the highlight. The layout now styles the normal state separately. Idle button feedback also stays subscribed to input events after its animation settles.

## Verification

- **12/12 Unity checks passed** in `Recordings/ControllerComfort_2026-11-03/controls_v4.xml`. These use Unity's real PlayStation Android, Android D-pad-axis and Android D-pad-button layouts; exercise sustained pressure changes in all eight directions; check reconnect/touchpad priority and independent L3 sprint; run an actual hosted guest across movement commands for four seconds; and check controller selection after idle time.
- The rendered phone menu was reviewed at `../Porting/ControllerMenus/Captures/controller_focus_phone.png`. The check verifies the effective rendered highlight color and opacity, rather than only the configured selected color.
- Full headless suite: **636 passed, 1 failed, 3 skipped**. The failure is the pre-existing 49-character lobby banner exceeding its 44-character test budget. Results: `Recordings/ControllerComfort_2026-11-03/controller-comfort-headless.trx`.
- These checks emulate Android controller reports in Unity. A physical phone/controller session has not been tested in this pass.

The Android APK and matching Windows build are being rebuilt under `Builds/Crossplay_Dev`. Final package results will be added here.
