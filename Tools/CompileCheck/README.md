# Offline compile check

Type-checks every C# file Unity compiles for this project (Assets, editor scripts, tests and the
embedded `com.detroit.housebuilder` package) **without Unity installed**. It reports the same kind of
errors the Unity console would: missing members, wrong types, bad signatures, and so on. A full check takes about 5 seconds.

```bash
Tools/CompileCheck/check.sh             # first run fetches sources and builds stubs (~3 min), later runs ~5 s
Tools/CompileCheck/check.sh --rebuild   # after upgrading Unity or a package
```

Requirements: .NET SDK 8+, `git`, `curl`, `unzip`, and on the first run network access to github.com and api.nuget.org.
On Windows run it from Git Bash or WSL.

## How it works

Unity publishes the C# source of the engine and editor (`UnityCsReference`, tagged per editor version) and of
most packages. `Refizer` (a small Roslyn tool) turns that source into API-only stub assemblies:

1. Every method body is replaced with `throw null`, so only signatures remain.
2. The stubs are compiled. Anything that cannot bind (internal native glue, dependencies that are not
   open source) is deleted, and the compile is repeated until it is clean. Usually this takes 2–3 passes.

Then `--check` mode compiles the project against those stubs and prints every semantic error, including
errors inside method bodies.

| Stub | Source | Version |
|---|---|---|
| UnityEngine + UnityEditor | UnityCsReference | `ProjectSettings/ProjectVersion.txt` |
| Netcode for GameObjects | com.unity.netcode.gameobjects | `Packages/manifest.json` |
| Input System | InputSystem | `Packages/manifest.json` |
| uGUI | uGUI (main) | latest |
| URP + Core RP | Graphics (sparse checkout) | latest |
| Steamworks.NET | Steamworks.NET | `Packages/manifest.json` |
| Collections, Burst, Test Framework, Unity Gaming Services | `Shims/*.cs` (hand-written) | only the surface the project uses |

If you call a closed-source package API that the project did not use before, add it to `Shims/`.

## Limits

- It is a type check only. It does not run Netcode IL post-processing, so RPC naming rules
  (methods must end in `Rpc`/`ServerRpc`/`ClientRpc`) are not enforced.
- Scripts are compiled as one assembly with `UNITY_EDITOR` defined, as the editor does for Assembly-CSharp.
  An editor-only API used from runtime code without `#if UNITY_EDITOR` is not caught.
- URP and uGUI stubs come from the latest sources, so very new APIs might pass here while failing
  on an older package version.
