"""PreToolUse guard for Claude Code sessions in this project (wired up in .claude/settings.local.json).

Sessions kept dying on this PC. Two habits are enforced here instead of being left to memory:
  * Read of a big image: each one stays base64 in the session transcript for good (70 of 78 MB in one session, and
    claude.exe hung). Shrink first: Tools/ClaudeGuards/shrink.sh <image-or-video> [seconds-into-video].
  * Long foreground waits: the session dropped during them more than once. Long jobs go through
    Tools/UnityJob/start.ps1 and a run_in_background wait.
Exit code 2 refuses the tool call and tells Claude why. Anything unexpected lets the call through: a guard must never
be the thing that breaks a session.
"""
import json
import os
import re
import sys

MAX_IMAGE_BYTES = 400 * 1024
MAX_FOREGROUND_SECONDS = 200
IMAGE_EXTENSIONS = (".png", ".jpg", ".jpeg", ".bmp", ".tga", ".tif", ".tiff", ".webp", ".exr")


def refuse(message):
    print(message, file=sys.stderr)
    sys.exit(2)


def check_read(tool_input):
    path = tool_input.get("file_path") or ""
    if not path.lower().endswith(IMAGE_EXTENSIONS) or not os.path.isfile(path):
        return
    size = os.path.getsize(path)
    if size > MAX_IMAGE_BYTES:
        refuse(f"Blocked: {path} is {size // 1024} KB. Images stay in the session transcript forever and bloat it until the "
               f"app hangs. Read a small copy instead: bash Tools/ClaudeGuards/shrink.sh \"{path}\" (prints the JPG's path).")


def check_shell(tool_input):
    if tool_input.get("run_in_background"):
        return
    command = tool_input.get("command") or ""
    limit_ms = tool_input.get("timeout") or 0
    if limit_ms > MAX_FOREGROUND_SECONDS * 1000:
        refuse(f"Blocked: a {limit_ms // 1000} s foreground call. Sessions have died during long foreground waits. "
               f"Keep foreground calls under {MAX_FOREGROUND_SECONDS} s, or use run_in_background (it notifies when done).")
    for match in re.finditer(r"\btimeout\s+(\d+)\b", command):
        if int(match.group(1)) > MAX_FOREGROUND_SECONDS:
            refuse(f"Blocked: a foreground `timeout {match.group(1)}` wait. Use run_in_background with an until-loop instead.")


def main():
    payload = json.load(sys.stdin)
    tool = payload.get("tool_name")
    tool_input = payload.get("tool_input") or {}
    if tool == "Read":
        check_read(tool_input)
    elif tool in ("Bash", "PowerShell"):
        check_shell(tool_input)


if __name__ == "__main__":
    try:
        main()
    except SystemExit:
        raise
    except Exception:
        sys.exit(0)
