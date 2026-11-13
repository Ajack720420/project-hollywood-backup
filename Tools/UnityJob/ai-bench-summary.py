#!/usr/bin/env python3
"""Summarise bot-match audits written by ai-bench.sh (Recordings/AiAudit/<label>/bench_*.txt).

    python Tools/UnityJob/ai-bench-summary.py <label> [<label> ...] [--lines] [--only fh,dt]

One row a match (who won, how long, hits) and the DUMB findings BotBehaviourAudit counted, then totals per label so two
runs can be compared: findings per ten minutes of match, AI Diddy's win rate, how often one hit became a down.
--lines also prints every DUMB line; --only keeps the maps with those codes.
"""
import glob
import os
import pathlib
import re
import sys
from collections import Counter, defaultdict

ROOT = pathlib.Path(__file__).resolve().parents[2]
KINDS_DIDDY = ["diddyStood", "diddyIgnored", "diddyStared", "diddyKited", "diddyPaced", "diddyWhiff", "diddyBumped"]
KINDS_GUEST = ["guestStood", "guestPaced", "guestIdlePhotos", "guestIdleEvidence", "guestWalkedIn", "guestFroze", "guestExposed", "guestHidInSight", "guestBumped"]


def read(path):
    text = open(path, encoding="utf-8", errors="replace").read().splitlines()
    head = {}
    for line in text[:30]:
        if not line.strip():
            break
        prefix = line.split(":")[0] if re.match(r"^\w+: ", line) else ""
        for key, value in re.findall(r"(\w+)=(\S+)", line):
            head.setdefault((prefix + "." if prefix in ("unstuck", "dumbGuests", "dumbDiddy", "kit", "deal") else "") + key, value)
    findings = {}
    for line in text[:30]:
        if line.startswith("dumbDiddy:") or line.startswith("dumbGuests:"):
            for key, count, seconds in re.findall(r"(\w+)=(\d+)(?:/(\d+)s)?", line):
                if key in KINDS_DIDDY or key in KINDS_GUEST:
                    findings[key] = (int(count), int(seconds or 0))
    dumb = [line.strip() for line in text if " DUMB " in line]
    blockers = next((line for line in text[:30] if line.startswith("blockers ")), "")
    states = next((line for line in text[:30] if line.startswith("diddyBackOutsByState ")), "")
    return head, findings, dumb, blockers + " " + states


def number(head, key, default=0.0):
    try:
        return float(head.get(key, default))
    except ValueError:
        return default


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    lines = "--lines" in sys.argv
    only = None
    if "--only" in sys.argv:
        only = sys.argv[sys.argv.index("--only") + 1].split(",")
        args = [a for a in args if a != ",".join(only)]
    for label in args:
        files = sorted(glob.glob(str(ROOT / "Recordings" / "AiAudit" / label / "bench_*.txt")))
        if only:
            files = [f for f in files if os.path.basename(f)[6:8] in only]
        print(f"===== {label}: {len(files)} matches")
        totals = defaultdict(lambda: [0, 0]); seconds = {"ai": 0.0, "pilot": 0.0}; wins = Counter(); played = Counter()
        first = downed = 0; backouts = []; guest_backouts = []; blocker_totals = Counter()
        for path in files:
            head, findings, dumb, blockers = read(path)
            kind = head.get("hunter", "?")
            length = number(head, "seconds")
            seconds[kind] = seconds.get(kind, 0.0) + length
            played[kind] += 1
            if head.get("winner") == "DIDDY":
                wins[kind] += 1
            for key, (count, secs) in findings.items():
                totals[(kind, key)][0] += count; totals[(kind, key)][1] += secs
            if kind == "ai":
                first += int(number(head, "dumbDiddy.firstHits")); downed += int(number(head, "dumbDiddy.downedWithin8s"))
                backouts.append(number(head, "dumbDiddy.backOutsPerMin"))
            guest_backouts.append(number(head, "dumbGuests.backOutsPerMin"))
            for key, count in re.findall(r"(\S+)=(\d+)", blockers):
                blocker_totals[key] += int(count)
            shown = " ".join(f"{k}={v[0]}" + (f"/{v[1]}s" if v[1] else "") for k, v in findings.items() if v[0])
            print(f"  {os.path.basename(path)[6:-4]:7} {kind:5} {head.get('winner', '?'):9} {head.get('reason', '?'):20} {length:4.0f}s hits={head.get('hits')} elim={head.get('eliminated')} esc={head.get('escaped')} leaked={head.get('receiptsLeaked')}"
                  f" unstuck={head.get('unstuck.diddy')}/{head.get('unstuck.guests')} rescued={head.get('unstuck.rescued')}/{head.get('unstuck.guestsRescued')} backouts={head.get('dumbDiddy.backOutsPerMin')}/{head.get('dumbGuests.backOutsPerMin')} | {shown or 'clean'}")
            if lines:
                for line in dumb:
                    print("        " + line[:230])
        for kind in ("ai", "pilot"):
            if not played[kind]:
                continue
            minutes = max(.1, seconds[kind] / 60.0)
            print(f"  -- {kind}: {played[kind]} matches, {minutes:.0f} min, Diddy won {wins[kind]}/{played[kind]}")
            for key in (KINDS_DIDDY if kind == "ai" else []) + KINDS_GUEST:
                count, secs = totals[(kind, key)]
                if count:
                    print(f"       {key:18} {count:3}  ({count / minutes * 10:.1f} per 10 min, {secs}s)")
        if first:
            print(f"  -- AI Diddy: {downed}/{first} first hits became a down within 8 s; back-outs per min: Diddy {sum(backouts) / max(1, len(backouts)):.1f}, guests {sum(guest_backouts) / max(1, len(guest_backouts)):.1f}")
        if blocker_totals:
            print("  -- blockers: " + " ".join(f"{k}={v}" for k, v in blocker_totals.most_common(12)))


if __name__ == "__main__":
    main()
