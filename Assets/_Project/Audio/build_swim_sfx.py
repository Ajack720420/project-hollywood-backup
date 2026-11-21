# Swimming sounds (2026-11-09, user: make swimming look and feel better). The library has no water recordings (Kenney CC0 has
# none), so these are modelled physically, the way water really sounds: every splash is a burst of air bubbles ringing at their
# Minnaert frequency (3.26 kHz/mm of radius, rising a little as each bubble rises and shrinks, decaying in a few ms), on top
# of the broadband slap of the surface being hit and a low slosh of displaced water; then a little room (open air, a lake).
#   SwimStroke_0..3  a hand entering the water mid-stroke: a slap, a short cloud of small bubbles, a little slosh.
#   SwimEntry_0..1   a body dropping in: a heavy slap, a deep plunge, a long bubbly roar fading, water falling back.
#   SwimExit_0..1    climbing out: water sheeting off the body and pattering back onto the surface.
# Not auditioned by ear; checked on spectrograms and RMS (--preview DIR). Output Resources/Audio/Sfx.
#   python build_swim_sfx.py [--preview DIR]
import os
import sys

import numpy as np

from sfx_dsp import SR, SFX, rngf, t_of, lp, hp, bp, reverb, mix_at, expdec, rise, white, pink, write_cue, spectrogram_png, trim_tail


def bubble(radius_mm, rng, dur=.06, rise_rate=.12):
    """One bubble: a sine at the Minnaert frequency, rising a little, decaying by its radius (small bubbles ring briefly)."""
    f0 = 3260.0 / radius_mm
    n = int(dur * SR); t = np.arange(n) / SR
    tau = .0012 + radius_mm * .0018
    f = f0 * (1 + rise_rate * t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR + rng.uniform(0, 6.28)
    return np.sin(ph) * np.exp(-t / tau)


def bubble_cloud(dur, count, r_lo, r_hi, rng, shape=None):
    out = np.zeros(int(dur * SR) + int(.08 * SR))
    for _ in range(count):
        at = rng.uniform(0, dur) if shape is None else shape(rng)
        r = np.exp(rng.uniform(np.log(r_lo), np.log(r_hi)))
        out = mix_at(out, bubble(r, rng) * rng.uniform(.3, 1.0) * (r / r_hi) ** .3, at)
    return out


def slap(rng, dur, bright, level=1.0):
    n = int(dur * SR); t = np.arange(n) / SR
    x = white(n, rng) * expdec(t, dur * .25) * rise(t, .0015)
    return bp(x, 300, bright) * level


def slosh(rng, dur, level):
    n = int(dur * SR); t = np.arange(n) / SR
    body = lp(pink(n, rng), 600) * np.sin(np.pi * np.clip(t / dur, 0, 1)) ** 1.5
    return body * level


def space(x, seed, wet=.18):
    return trim_tail(reverb(hp(x, 60), rt60=.9, wet=wet, pre=.012, seed=seed, bright=.5, early=False), -50, .08)


def stroke(k):
    rng = rngf(9100 + k)
    out = np.zeros(int(.5 * SR))
    out = mix_at(out, slap(rng, .05, 5200, .9), 0)
    out = mix_at(out, bubble_cloud(.18, 26, .6, 3.5, rng, lambda r: abs(r.normal(0, .045))) * .55, .004)
    out = mix_at(out, slosh(rng, .28, .5), .01)
    return space(out, 9100 + k)


def entry(k):
    rng = rngf(9200 + k)
    out = np.zeros(int(2.2 * SR))
    out = mix_at(out, slap(rng, .11, 4200, 1.4), 0)
    out = mix_at(out, lp(white(int(.25 * SR), rng), 220) * expdec(t_of(.25), .07) * 2.2, .005)   # the plunge's thump
    out = mix_at(out, bubble_cloud(.9, 260, .8, 6.0, rng, lambda r: abs(r.exponential(.18))) * .45, .02)
    out = mix_at(out, slosh(rng, 1.1, .7), .05)
    # Water thrown up falls back: a patter of small drops a quarter to three quarters of a second later.
    for _ in range(70):
        at = .25 + abs(rng.normal(0, .22))
        drop = mix_at(slap(rng, .012, 7000, rng.uniform(.08, .25)), bubble(rng.uniform(.8, 2.0), rng, .03) * .12, 0)
        out = mix_at(out, drop, at)
    return space(out, 9200 + k, .22)


def exit_(k):
    rng = rngf(9300 + k)
    out = np.zeros(int(1.8 * SR))
    out = mix_at(out, slosh(rng, .5, .8), 0)
    # Water sheeting off: a dense, falling stream of drops thinning out over a second and a half.
    for _ in range(220):
        at = abs(rng.exponential(.38))
        if at > 1.6: continue
        drop = mix_at(slap(rng, .01, 7500, rng.uniform(.05, .2)), bubble(rng.uniform(.6, 1.8), rng, .025) * .1, 0)
        out = mix_at(out, drop * (1 - at / 1.8), at)
    return space(out, 9300 + k, .15)


def main():
    preview = sys.argv[sys.argv.index("--preview") + 1] if "--preview" in sys.argv else None
    made = []
    for k in range(4): made.append(("SwimStroke_%d" % k, write_cue("SwimStroke_%d" % k, stroke(k), peak=.8, out=.08)))
    for k in range(2): made.append(("SwimEntry_%d" % k, write_cue("SwimEntry_%d" % k, entry(k), peak=.85, out=.3)))
    for k in range(2): made.append(("SwimExit_%d" % k, write_cue("SwimExit_%d" % k, exit_(k), peak=.75, out=.3)))
    if preview:
        os.makedirs(preview, exist_ok=True)
        for name, x in made: spectrogram_png(x, os.path.join(preview, name + ".png"))


if __name__ == "__main__":
    main()
