# Planted-foot drift per gym segment, from the locomotion gym's frames.tsv (LocomotionGym, loco-chain.sh).
# For each foot: its ground speed smoothed over 4 frames, the mean of its slowest fifth of frames (inside the stance of
# any gait), as a share of the body's speed. 0 = the foot stands still while planted; .5 = it drags at half the body's
# speed. The gym's own slide_share decides "planted" by foot height, which cannot tell a low walking swing from a plant
# (every walk reads .7-1.0 there); this one does not care how high the foot is. Stable to about +-.02 between runs.
#   python Tools/UnityJob/gym-drift.py <label> [<label> ...] [--only a,b]   (labels are folders in Recordings/Locomotion_2026-11)
import csv, math, os, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Recordings", "Locomotion_2026-11")
args = sys.argv[1:]
only = []
if "--only" in args:
    i = args.index("--only"); only = args[i + 1].split(","); del args[i:i + 2]

def drift(label):
    rows = {}
    with open(os.path.join(ROOT, label, "frames.tsv"), newline="") as f:
        for r in csv.DictReader(f, delimiter="\t"):
            if r["phase"] != "2" or r["teleport"] == "1": continue
            rows.setdefault(r["segment"], []).append(r)
    out = {}
    for seg, rs in rows.items():
        if len(rs) < 30: continue
        t = [float(r["time"]) for r in rs]
        body = math.dist((float(rs[0]["x"]), float(rs[0]["z"])), (float(rs[-1]["x"]), float(rs[-1]["z"]))) / (t[-1] - t[0])
        if body < .3: continue
        feet = []
        for foot in ("ball_l", "ball_r"):
            p = [(float(r[foot + "_x"]), float(r[foot + "_z"])) for r in rs]
            v = sorted(math.dist(p[j], p[j + 4]) / (t[j + 4] - t[j]) for j in range(len(p) - 4))
            low = v[:max(1, len(v) // 5)]
            feet.append(sum(low) / len(low) / body)
        out[seg] = (body, feet[0], feet[1])
    return out

results = [(label, drift(label)) for label in args]
segments = []
for _, d in results:
    segments += [s for s in d if s not in segments and (not only or any(o in s for o in only))]
print(f"{'segment':24} {'m/s':>5}  " + "  ".join(f"{label[:16]:>16}" for label, _ in results) + "   (mean, left, right)")
for s in segments:
    cells = [f"{(d[s][1] + d[s][2]) / 2:.2f} L{d[s][1]:.2f} R{d[s][2]:.2f}" if s in d else "-".rjust(16) for _, d in results]
    speed = next(d[s][0] for _, d in results if s in d)
    print(f"{s:24} {speed:5.2f}  " + "  ".join(cells))
