# Cristal Lake's woods at night (2026-11-07, user: "make the level more scary"): the occasional sound out in the trees that the
# night ambience plays somewhere off in the dark woods (NightAmbienceDirector, maps with MapLandmarks.Map.eerieWoods).
#   WoodsCreak_0..2  a trunk or a dead limb creaking as it leans in the wind: Kenney's recorded creaks (CC0, RPG Audio),
#                    slowed so the body sounds tree-sized, dulled by distance and put out in an open wood (sparse early
#                    reflections, a long soft tail off the trunks).
#   WoodsSnap_0..2   a dry stick breaking under a foot somewhere out there: a short train of fracture clicks through a
#                    stick's modes, a muffled wood knock from Kenney's impacts underneath, a little leaf-litter crunch, then
#                    the same distance and wood.
# Real recorded sources plus physical modelling, nothing pitched or swept (feedback: realism, no arcade sounds). Not auditioned
# by ear; check the spectrograms (--preview DIR) and the RMS report.
#   python build_woods_sfx.py [--preview DIR]
import os
import sys

import numpy as np

from sfx_dsp import (SR, RES, kenney, repitch, lp, hp, bp, reverb, rngf, t_of, modal, impulse_noise, mix_at, rise, expdec,
                     smooth_rand, trim_tail, write_cue, spectrogram_png, white)

OUT = os.path.join(RES, "Ambience")


def distance(x, hz, rt60, wet, seed):
    """Far off in an open wood: highs lost to distance and foliage, then the trees' reverb."""
    x = lp(x, hz, 2)
    x = hp(x, 70, 2)
    return trim_tail(reverb(x, rt60=rt60, wet=wet, pre=.02, seed=seed, bright=.45, early=False), -48, .1)


def creak(take, seed):
    rng = rngf(seed)
    src = kenney("rpg/creak%d.ogg" % (take + 1))
    # Bigger and slower: a trunk, not a hinge. A slow wander in speed keeps it from sounding like the same door played slow.
    ratio = (.62, .7, .56)[take]
    x = repitch(src, ratio)
    wob = 1 + .025 * smooth_rand(len(x), 1.3, rng)
    idx = np.clip(np.cumsum(wob) - 1, 0, len(x) - 1)
    x = np.interp(idx, np.arange(len(x)), x)
    # Two creaks of the same limb on the second take, the wind leaning on it twice.
    if take == 1:
        x = mix_at(x, x * .55, len(x) / SR * .8)
    body = bp(x, 160, 2600) * 1.0 + lp(x, 400) * .5
    return distance(body, 2600, 1.5, .45, seed)


def snap(take, seed):
    rng = rngf(seed)
    n = int(.4 * SR); t = t_of(.4)
    out = np.zeros(n)
    # The fracture: 2-4 clicks a few ms apart, each ringing the stick's modes for a moment.
    clicks = (3, 2, 4)[take]
    at = 0.0
    for k in range(clicks):
        f0 = rng.uniform(900, 1500)
        modes = [(f0, .012, 1.0), (f0 * 2.31, .009, .8), (f0 * 3.87, .006, .6), (f0 * 5.6, .004, .4)]
        exc = impulse_noise(n, rng, rng.uniform(.4, 1.1))
        ring = np.convolve(exc, modal(t_of(.05), modes))[:n]
        crack = hp(impulse_noise(n, rng, rng.uniform(.8, 2.0)), 1200) * 4.0
        out = mix_at(out, (ring * 1.2 + crack) * (1.0 if k == 0 else rng.uniform(.4, .8)), at)
        at += rng.uniform(.004, .022)
    out = out[:n]
    # A dull knock of the wood under it, quiet (Kenney's recorded impact, CC0).
    knock = kenney("impact/impactWood_medium_%03d.ogg" % (take * 2))
    out = mix_at(out, lp(knock, 1500) * .25 / max(np.abs(knock).max(), 1e-9), .002)
    # Leaf litter shifting under the weight: a few grains of dry crunch just after.
    litter = np.zeros(int(.25 * SR))
    for g in range(9):
        L = int(rng.uniform(.004, .014) * SR)
        grain = bp(white(L, rng), 2500, 7000) * np.hanning(L) * rng.uniform(.1, .3)
        litter = mix_at(litter, grain, rng.uniform(0, .18))
    out = mix_at(out, litter * expdec(t_of(len(litter) / SR), .09)[:len(litter)], .015)
    return distance(out, 4800, 1.1, .32, seed)


def main():
    preview = None
    if "--preview" in sys.argv: preview = sys.argv[sys.argv.index("--preview") + 1]
    made = []
    for k in range(3):
        made.append(("WoodsCreak_%d" % k, write_cue("WoodsCreak_%d" % k, creak(k, 7100 + k), peak=.8, folder=OUT, out=.3, max_seconds=6)))
        made.append(("WoodsSnap_%d" % k, write_cue("WoodsSnap_%d" % k, snap(k, 7200 + k), peak=.85, folder=OUT, out=.25, max_seconds=3)))
    if preview:
        os.makedirs(preview, exist_ok=True)
        for name, x in made: spectrogram_png(x, os.path.join(preview, name + ".png"))


if __name__ == "__main__":
    main()
