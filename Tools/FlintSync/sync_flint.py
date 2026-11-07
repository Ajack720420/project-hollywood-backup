#!/usr/bin/env python3
"""Copies Flint's cinematic module (and its PBR texture import rules) from the local Flint checkout into the game.

Flint as a whole is not installed in this project: its package pulls in glTFast and Draco, and glTFast would take over the
project's .glb imports. The cinematic module needs neither, so just those files are kept in Assets/_Project/Scripts/Vendor/Flint,
unchanged. Run this after pulling Flint to bring the game up to date. Nothing in Vendor/Flint should be edited by hand.

    python Tools/FlintSync/sync_flint.py [--flint PATH] [--check]

--check reports what differs and exits 1 if anything does, without writing.
"""
import argparse
import filecmp
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.normpath(os.path.join(HERE, "..", ".."))
VENDOR = os.path.join(PROJECT, "Assets", "_Project", "Scripts", "Vendor", "Flint")
DEFAULT_FLINT = r"C:\Users\aubre\Downloads\flint"

RUNTIME = [
    "FlintCinematicEvaluation.cs",
    "FlintCinematicLookAtDriver.cs",
    "FlintCinematicPerformance.cs",
    "FlintCinematicPlayer.cs",
    "FlintCinematicSequence.cs",
    "FlintInspectorAttributes.cs",
]
EDITOR_FOLDERS = ["Toolkit/Cinematics"]
EDITOR_FILES = ["Toolkit/FlintToolkitPaths.cs", "FlintBuiltInTexturePostprocessor.cs"]


def pairs(flint):
    for name in RUNTIME:
        yield os.path.join(flint, "Runtime", name), os.path.join(VENDOR, "Runtime", name)
    for folder in EDITOR_FOLDERS:
        source = os.path.join(flint, "Editor", *folder.split("/"))
        for name in sorted(os.listdir(source)):
            if name.endswith(".cs"):
                yield os.path.join(source, name), os.path.join(VENDOR, "Editor", *folder.split("/"), name)
    for path in EDITOR_FILES:
        yield os.path.join(flint, "Editor", *path.split("/")), os.path.join(VENDOR, "Editor", *path.split("/"))
    yield os.path.join(flint, "LICENSE.md"), os.path.join(VENDOR, "LICENSE.md")


def commit_of(flint):
    try:
        out = subprocess.run(["git", "-C", flint, "log", "-1", "--format=%H %s"], capture_output=True, text=True, check=True)
        branch = subprocess.run(["git", "-C", flint, "rev-parse", "--abbrev-ref", "HEAD"], capture_output=True, text=True, check=True)
        return f"{branch.stdout.strip()} {out.stdout.strip()}"
    except (OSError, subprocess.CalledProcessError):
        return "unknown"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--flint", default=DEFAULT_FLINT)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if not os.path.isdir(os.path.join(args.flint, "Runtime")):
        print("No Flint checkout at " + args.flint, file=sys.stderr)
        return 2

    wanted = list(pairs(args.flint))
    changed = [(a, b) for a, b in wanted if not os.path.exists(b) or not filecmp.cmp(a, b, shallow=False)]
    keep = {os.path.normcase(os.path.normpath(b)) for _, b in wanted}
    stale = []
    if os.path.isdir(VENDOR):
        for root, _, names in os.walk(VENDOR):
            for name in names:
                path = os.path.join(root, name)
                if name.endswith(".meta") or name == "SOURCE.txt":
                    continue
                if os.path.normcase(os.path.normpath(path)) not in keep:
                    stale.append(path)

    for _, b in changed:
        print("update " + os.path.relpath(b, PROJECT))
    for path in stale:
        print("remove " + os.path.relpath(path, PROJECT))
    if args.check:
        print("up to date" if not changed and not stale else f"{len(changed)} to update, {len(stale)} to remove")
        return 1 if changed or stale else 0

    for a, b in changed:
        os.makedirs(os.path.dirname(b), exist_ok=True)
        shutil.copyfile(a, b)
    for path in stale:
        os.remove(path)
        meta = path + ".meta"
        if os.path.exists(meta):
            os.remove(meta)
    with open(os.path.join(VENDOR, "SOURCE.txt"), "w", encoding="utf-8", newline="\n") as f:
        f.write("Copied by Tools/FlintSync/sync_flint.py. Do not edit these files here: change Flint and run the script.\n")
        f.write(f"Source: {commit_of(args.flint)}\n")
    print(f"copied {len(changed)}, removed {len(stale)}, {len(wanted)} files in all")
    return 0


if __name__ == "__main__":
    sys.exit(main())
