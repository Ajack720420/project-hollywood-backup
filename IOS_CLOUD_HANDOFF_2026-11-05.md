# iOS port: Claude cloud implementation brief

The user requested that Claude Code cloud implement the iOS port, with Codex coordinating and reviewing its progress. Work from the dedicated `cloud/ios-source-20261105` branch, which captures the latest local Unity source, including previously uncommitted gameplay/UI/Android TV changes. The local working branch is `perf/ally-memory-and-ao`, based on `718eee8`; GitHub main was nine commits behind that HEAD when inspected. Do not replace this source with main or an older cloud branch.

## Scope and constraints

- Implement the port in this Unity project (6000.5.3f1). Preserve current Windows/Steam and Android behavior, existing scenes, assets, networking protocol, game version and gameplay work.
- Work on a separate Claude implementation branch, commit and push changes for review. Do not merge to main, force-push, publish to an app store, purchase services, or introduce credentials. Keep signing material out of Git.
- This repository uses Git LFS for four large assets. Inspect whether LFS objects are actually available before claiming a full Unity build. Code-level work and offline checks can proceed without them.
- The Windows workspace has about 2 GiB free and no .NET SDK on PATH. Do not launch local Unity imports or large builds from the coordinating session. Use the cloud for implementation and baseline checks.

## First milestone

1. Confirm the exact checkout SHA and that it descends from the supplied source snapshot. Read `ANDROID_PORT.md`, the build/editor scripts, CI workflows, `Tools/CompileCheck/README.md`, `Tools/HeadlessTests/README.md`, and current package versions. Establish the baseline before editing; report pre-existing failures separately.
2. Audit and implement iOS build settings and an explicit editor/batch build entry point: device SDK, ARM64, IL2CPP, Metal, supported landscape orientations, current minimum OS requirements verified against official Unity/package documentation, and a development bundle identifier that can be overridden. Avoid upgrading Unity/packages or changing desktop defaults as an incidental fix. Document the macOS/Xcode build command and output location.
3. Reuse existing mobile touch, safe-area, rendering/performance tiers, gamepad, lifecycle and networking code. Check notches/Dynamic Island and iPad aspect ratios, app suspend/resume, native keyboard behavior, phone hosting notices, and PC/Android/iOS build compatibility. Preserve server authority and shared build stamps.
4. Audit native/platform features. `VoiceMicrophone.cs` currently has Android permission handling: add correct iOS consent/request/denial behavior and a microphone usage description, with listen-only fallback. Review Vivox IL2CPP/AOT and stripping preservation. Check Steam guards, file/process APIs, invites/share/clipboard, LAN/local-network usage descriptions and permissions only where actually needed. Do not add unnecessary tracking/permissions or blanket cleartext-network exceptions.
5. `HangoutTvBrowser.cs` and `Assets/Plugins/Android/HangoutTv*.java` provide an Android-only in-game TV browser. Implement an appropriate iOS path if practical (review WKWebView/rendering limitations); otherwise expose an accurate capability-aware fallback so controls do not promise a working embedded TV when unsupported. Document feature gaps explicitly. Keep current Android fixes.
6. Extend the existing offline compile harness with iOS release/development defines and CI coverage, alongside editor/Windows and Android. Exercise actual iOS conditional code; identify stub/harness limits. Run the headless rules tests and logic tests, plus relevant new tests for behavior changed. Fix regressions introduced by this work.

## Evidence and delivery

- Write `IOS_PORT.md` with changes, exact checks/results, remaining blockers, Mac/Xcode/iOS module prerequisites, signing setup using user-owned credentials, and physical iPhone/iPad acceptance steps.
- Attempt a real Unity iOS export only if this environment has the editor, iOS module, license and full assets. A Linux C# compile check is not an Xcode build, IPA, device test or TestFlight release. Report unavailable infrastructure plainly.
- Device acceptance includes solo play and each map, touch/gamepad switching, safe-area menus/HUD, microphone accept/deny, suspend/resume, memory/thermal performance, and PC/Android/iOS crossplay using builds from the same source/version.
- Commit/push coherent milestones. Return branch name, commit SHA, changed files, completed validations, known failures and exact remaining external requirements. Keep going through implementation and validation; do not stop at an audit or plan.
