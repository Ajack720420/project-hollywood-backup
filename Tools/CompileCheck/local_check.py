#!/usr/bin/env python3
"""Compile-check the game and editor assemblies on a PC that has Unity installed, without starting Unity.

    python Tools/CompileCheck/local_check.py [--out DIR] [game|editor|both]

Roslyn (csc) from Unity's own bundled .NET SDK compiles the project against the real engine, package and Library/ScriptAssemblies
DLLs, so it catches every C# error the Unity console would in seconds: missing members, wrong types, bad signatures. It works
while the editor is open (batch runs refuse to start next to one) and leaves the project alone; output goes to a temp folder.
It does not catch problems only Unity's own post-processing finds (Netcode RPC codegen, burst, asset import).

Sources are the generated csproj's list plus any .cs under Assets/_Project/Scripts the csproj doesn't list yet (the csproj is
only regenerated when Unity refreshes, so a script added since then is picked up here). The editor assembly is checked
against the game DLL built here, so a game-side API change shows up in the editor scripts that use it.

Needs Library/ScriptAssemblies (from one earlier Unity compile) and Assembly-CSharp(-Editor).csproj. UNITY_EDITOR_DIR overrides the
editor folder, which is otherwise Unity Hub's, found from ProjectSettings/ProjectVersion.txt. Exit code 1 if anything fails.
"""
import glob
import os
import pathlib
import re
import subprocess
import sys
import tempfile
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / "Assets" / "_Project" / "Scripts"


def unity_editor_dir():
    override = os.environ.get("UNITY_EDITOR_DIR")
    if override:
        return pathlib.Path(override)
    version = re.search(r"m_EditorVersion:\s*(\S+)", (ROOT / "ProjectSettings" / "ProjectVersion.txt").read_text()).group(1)
    for base in (r"C:\Program Files\Unity\Hub\Editor", os.path.expanduser("~/Unity/Hub/Editor"), "/Applications/Unity/Hub/Editor"):
        candidate = pathlib.Path(base) / version
        for sub in ("Editor", "Unity.app/Contents", ""):
            if (candidate / sub / "Data" / "DotNetSdk").exists() or (candidate / sub / "Contents" / "DotNetSdk").exists():
                return candidate / sub
    sys.exit(f"Unity {version} not found: set UNITY_EDITOR_DIR to its Editor folder")


def tools(editor):
    sdk = editor / "Data" / "DotNetSdk"
    dotnet = sdk / ("dotnet.exe" if os.name == "nt" else "dotnet")
    csc = sorted(glob.glob(str(sdk / "sdk" / "*" / "Roslyn" / "bincore" / "csc.dll")))
    if not dotnet.exists() or not csc:
        sys.exit(f"Unity's bundled .NET SDK not found under {sdk}")
    return dotnet, pathlib.Path(csc[-1])


def parse(csproj):
    text = (ROOT / csproj).read_text(encoding="utf-8-sig")
    compile_items = [c.replace("\\", "/") for c in re.findall(r'<Compile Include="([^"]+)"', text)]
    hints = re.findall(r"<HintPath>([^<]+)</HintPath>", text)
    defines = re.search(r"<DefineConstants>([^<]*)</DefineConstants>", text).group(1)
    return compile_items, hints, defines


def hidden(rel):
    return any(part.startswith(".") or part.endswith("~") for part in rel.split("/"))


def build(dotnet, csc, out, name, csproj, editor, extra_refs):
    compile_items, hints, defines = parse(csproj)
    sources = {c for c in compile_items if (ROOT / c).exists()}
    added = []
    for path in SCRIPTS.rglob("*.cs"):
        rel = path.relative_to(ROOT).as_posix()
        if hidden(rel) or ("/Editor/" in rel) != editor or rel in sources:
            continue
        sources.add(rel)
        added.append(rel)
    refs = [str(p if p.is_absolute() else ROOT / p) for p in (pathlib.Path(h) for h in hints)] + [str(r) for r in extra_refs]
    dll = out / (name + ".dll")
    lines = ["-target:library", f"-out:{dll}", "-nologo", "-nostdlib+", "-langversion:9", "-warn:0", "-nullable:disable", f"-define:{defines}"]
    lines += [f'-r:"{r}"' for r in refs]
    lines += [f'"{s}"' for s in sorted(sources)]
    rsp = out / (name + ".rsp")
    rsp.write_text("\n".join(lines), encoding="utf-8")
    started = time.time()
    result = subprocess.run([str(dotnet), str(csc), f"@{rsp}"], cwd=ROOT, capture_output=True, text=True)
    errors = [line for line in (result.stdout + result.stderr).splitlines() if "error " in line]
    note = f", {len(added)} not in the csproj" if added else ""
    print(f"[{name}] {len(sources)} files{note}, {time.time() - started:.0f} s, {len(errors)} errors")
    for line in errors[:80]:
        print("  " + line.replace(str(ROOT) + os.sep, ""))
    return dll, result.returncode == 0


def main():
    args = sys.argv[1:]
    out = pathlib.Path(tempfile.gettempdir()) / "ph_local_check"
    if "--out" in args:
        i = args.index("--out")
        out = pathlib.Path(args[i + 1])
        del args[i:i + 2]
    which = args[0] if args else "both"
    out.mkdir(parents=True, exist_ok=True)
    editor = unity_editor_dir()
    dotnet, csc = tools(editor)
    lib = ROOT / "Library" / "ScriptAssemblies"
    detroit = [lib / "DetroitHouseBuilder.dll", lib / "DetroitHouseBuilder.Editor.dll"]
    ok = True
    game = out / "Assembly-CSharp.dll"
    if which in ("game", "both"):
        game, good = build(dotnet, csc, out, "Assembly-CSharp", "Assembly-CSharp.csproj", False, detroit)
        ok &= good
        if not good:
            game = lib / "Assembly-CSharp.dll"
            print("the game assembly failed; the editor check uses the last good one in Library")
    if which in ("editor", "both"):
        _, good = build(dotnet, csc, out, "Assembly-CSharp-Editor", "Assembly-CSharp-Editor.csproj", True, detroit + [game])
        ok &= good
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
