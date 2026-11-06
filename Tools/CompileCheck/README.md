# Offline compile check

Type-checks every C# file Unity compiles for this project (Assets, editor scripts, tests and the
embedded `com.detroit.housebuilder` package) **without Unity installed**. It reports the same kind of
errors the Unity console would: missing members, wrong types, bad signatures, and so on. A full check takes about 5 seconds.

```bash
Tools/CompileCheck/check.sh             # first run fetches sources and builds stubs (~3 min), later runs ~5 s
Tools/CompileCheck/check.sh --rebuild   # after upgrading Unity or a package
Tools/CompileCheck/check.sh --android   # also check the Android player scripts (what CI runs)
```

`--android` runs two more passes after the normal one, compiling the scripts an Android player build compiles, once as a
release build and once as a development build. These passes leave out every `Editor` folder and use `UNITY_ANDROID`
in place of `UNITY_EDITOR` and the standalone defines. They also drop Steamworks.NET (desktop only) and NUnit. They
catch runtime code that only compiles for the editor or Windows, such as a Steam call outside its
`#if UNITY_STANDALONE_WIN` guard.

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

The project is parsed as **C# 9**, the language version Unity 6's compiler accepts, so syntax Unity would reject (file-scoped
namespaces, record structs, `global using`, raw string literals, ...) fails here too. The stubs are built from Unity's source
with the newest language version.

## Limits

- It is a type check only. It does not run Netcode IL post-processing, so RPC naming rules
  (methods must end in `Rpc`/`ServerRpc`/`ClientRpc`) are not enforced.
- Scripts are compiled as one assembly with `UNITY_EDITOR` defined, as the editor does for Assembly-CSharp
  (the `--android` passes drop it). The UnityEngine stub also contains the editor API, so an editor-only API used
  from runtime code without `#if UNITY_EDITOR` is not caught, even by `--android`.
- URP and uGUI stubs come from the latest sources, so very new APIs might pass here while failing
  on an older package version.

## On a PC with Unity installed: `local_check.py`

```bash
python Tools/CompileCheck/local_check.py          # game assembly, then the editor assembly (about 15 s)
python Tools/CompileCheck/local_check.py editor   # just the editor scripts and tests
```

Uses Roslyn from Unity's own bundled .NET SDK against the real engine and package DLLs in `Library/ScriptAssemblies`, so it needs
no stubs, no network and no SDK on the PATH (`check.sh` above needed all three on the dev PC). It works while the editor is
open, which batch runs do not, and it also picks up any script newer than the generated csproj. The editor assembly is
compiled against the game DLL it just built. Output goes to a temp folder; `--out DIR` changes that. It cannot see what only
Unity's post-processing finds (Netcode RPC codegen, Burst, asset import), so a new `[Rpc]` still needs one Unity compile.
