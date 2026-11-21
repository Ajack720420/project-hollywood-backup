# Scores each variant of a locomotion gym sweep (loco-chain.sh gym-sweep:, rows named "B~g_stairs_jog").
#   python Tools/UnityJob/gym-sweep.py <label>-sweep            (a folder in Recordings/Locomotion_2026-11)
# Per variant: frames with a bone jump over 12 and 20 degrees and the worst jump (pops), planted feet below / above the
# real ground (cm, summed over segments), the hips' largest vertical speed on stairs and ramps, and planted-foot drift
# (each foot's slowest fifth of frames over the body's speed, as gym-drift.py).
import csv, math, os, sys
from collections import defaultdict

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Recordings", "Locomotion_2026-11")
folder = os.path.join(ROOT, sys.argv[1])


def num(v):
    try: return float(v)
    except (TypeError, ValueError): return float("nan")


metrics = defaultdict(dict)
with open(os.path.join(folder, "metrics.tsv"), newline="") as f:
    for r in csv.DictReader(f, delimiter="\t"):
        v, _, seg = r["segment"].partition("~")
        metrics[v][seg] = r

frames = defaultdict(lambda: defaultdict(list))
with open(os.path.join(folder, "frames.tsv"), newline="") as f:
    for r in csv.DictReader(f, delimiter="\t"):
        if r["phase"] != "2" or r["teleport"] == "1": continue
        v, _, seg = r["segment"].partition("~")
        frames[v][seg].append(r)


def drift(rs):
    if len(rs) < 30: return float("nan")
    t = [float(r["time"]) for r in rs]
    body = math.dist((float(rs[0]["x"]), float(rs[0]["z"])), (float(rs[-1]["x"]), float(rs[-1]["z"]))) / max(1e-3, t[-1] - t[0])
    if body < .3: return float("nan")
    out = []
    for foot in ("ball_l", "ball_r"):
        p = [(float(r[foot + "_x"]), float(r[foot + "_z"])) for r in rs]
        v = sorted(math.dist(p[j], p[j + 4]) / (t[j + 4] - t[j]) for j in range(len(p) - 4))
        low = v[:max(1, len(v) // 5)]
        out.append(sum(low) / len(low) / body)
    return sum(out) / 2


print(f"{'variant':8} {'pops12':>7} {'pops20':>7} {'worst':>6} {'under':>7} {'over':>7} {'stairHips':>9} {'drift':>6}   worst segments")
for v in metrics:
    rows = metrics[v]
    p12 = sum(int(num(r["pops_12"]) or 0) for r in rows.values() if num(r["pops_12"]) == num(r["pops_12"]))
    p20 = sum(int(num(r["pops_20"]) or 0) for r in rows.values() if num(r["pops_20"]) == num(r["pops_20"]))
    worst = max((num(r["pop_max_deg"]) for r in rows.values() if num(r["pop_max_deg"]) == num(r["pop_max_deg"])), default=0)
    under = sum(num(r["under_max_cm"]) for r in rows.values() if num(r["under_max_cm"]) == num(r["under_max_cm"]))
    over = sum(num(r["over_max_cm"]) for r in rows.values() if num(r["over_max_cm"]) == num(r["over_max_cm"]))
    hips = sum(num(r["hips_max_mps"]) for s, r in rows.items() if ("stairs" in s or "ramp" in s) and num(r["hips_max_mps"]) == num(r["hips_max_mps"]))
    ds = [drift(frames[v][s]) for s in frames[v]]
    ds = [d for d in ds if d == d]
    bad = sorted(((int(num(r["pops_20"]) or 0), s) for s, r in rows.items() if num(r["pops_20"]) == num(r["pops_20"])), reverse=True)[:3]
    print(f"{v:8} {p12:7d} {p20:7d} {worst:6.1f} {under:7.1f} {over:7.1f} {hips:9.2f} {sum(ds) / max(1, len(ds)):6.3f}   " + ", ".join(f"{s} {n}" for n, s in bad if n))
