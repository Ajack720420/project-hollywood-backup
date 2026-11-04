# SUPERSEDED on 2026-11-04 by build_redesign_sfx.py (grounded horns, medkit, cloak, camera, shredder, breach). Running this file
# would put the old synth-sounding takes back, so it refuses unless you pass --force-legacy. Kept for the record.
#
# Replaces the last plain generated tones with designed one-shots in Resources/Audio/Sfx (original, synthesized; no
# third-party audio). AudioManager picks up "<SoundCue>_<n>.wav" by itself and keeps the generated tone as a fallback.
# Needs numpy + scipy. Usage: python build_cue_sfx.py
#   RoundHorn      a brass chord stab over a low boom (match start and end).
#   CountdownBeep  a clock tick under a short bright tone.
#   HealUse        a spray hiss and a rising shimmer.
#   AbilityActivate a noise riser into a filtered saw sweep (pink cocaine, invisibility, powers).
#   Leak           "upload complete": a whoosh and a three-note marimba chime.
#   Shred          a shredder motor grinding through paper.
#   CameraFlash    a shutter double-click and the flash's capacitor pop.
#   Explosion      the Feds blowing the gate: sub drop, blast noise, falling debris.
# Two takes each (different seeds and small pitch changes), mono 44.1 kHz, peak .85.
import os
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfiltfilt

SR = 44100
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Sfx")

def lowpass(x, hz, order=4): return sosfiltfilt(butter(order, hz, "low", fs=SR, output="sos"), x)
def highpass(x, hz, order=2): return sosfiltfilt(butter(order, hz, "high", fs=SR, output="sos"), x)
def bandpass(x, lo, hi): return sosfiltfilt(butter(2, [lo, hi], "band", fs=SR, output="sos"), x)
def t_of(seconds): return np.arange(int(seconds * SR)) / SR
def saw(f, t, n=16): return sum(np.sin(2 * np.pi * f * k * t) / k for k in range(1, n + 1)) * (2 / np.pi)
def fade(x, out=.02):
    n = int(out * SR); x = x.copy(); x[-n:] *= np.linspace(1, 0, n); x[:64] *= np.linspace(0, 1, 64); return x

def write(name, x):
    x = fade(x)
    x = x / np.abs(x).max() * .85
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (x * 32767).astype(np.int16))
    print("%-20s %.2fs" % (name, len(x) / SR))

def round_horn(rng, pitch):
    t = t_of(1.7)
    chord = [130.81 * pitch, 164.81 * pitch, 196.0 * pitch, 261.63 * pitch]          # C major, brass register
    env = np.minimum(1, t / .03) * np.exp(-t * 1.4)
    brass = sum(saw(f * (1 + .003 * np.sin(2 * np.pi * 5.5 * t)), t, 20) for f in chord) / len(chord)
    cutoff_env = 600 + 3000 * np.exp(-t * 3)
    bright = lowpass(brass, 3600) * np.exp(-t * 3) + lowpass(brass, 900) * (1 - np.exp(-t * 3))
    boom = np.sin(2 * np.pi * np.cumsum(45 + 60 * np.exp(-t * 20)) / SR) * np.exp(-t * 3.5)
    return bright * env * (.8 + .2 * cutoff_env / 3600) + boom * .7

def countdown(rng, pitch):
    t = t_of(.22)
    tick = highpass(rng.standard_normal(len(t)), 2500) * np.exp(-t * 400) * .8
    tone = (np.sin(2 * np.pi * 988 * pitch * t) + .35 * np.sin(2 * np.pi * 1976 * pitch * t)) * np.exp(-t * 18)
    return tick + tone * .7

def heal(rng, pitch):
    t = t_of(1.0)
    hiss = bandpass(rng.standard_normal(len(t)), 2500, 9000) * np.minimum(1, t / .02) * np.exp(-t * 9) * .7
    shimmer = np.zeros(len(t))
    for k, (f, when) in enumerate(((523.25, .08), (659.25, .16), (783.99, .24), (1046.5, .32))):
        st = np.clip(t - when, 0, None)
        shimmer += np.sin(2 * np.pi * f * pitch * st) * np.exp(-st * 5) * (t >= when) * (.6 + .1 * k)
    return hiss + shimmer * .5

def ability(rng, pitch):
    t = t_of(.75)
    riser = bandpass(rng.standard_normal(len(t)), 800, 7000) * (t / .75) ** 1.5 * .5
    f = 110 * pitch * 2 ** (t / .75 * 2.5)
    sweep = lowpass(saw(1, np.cumsum(f) / SR, 12), 5000) * np.minimum(1, t / .05) * .5
    pop = np.sin(2 * np.pi * 880 * pitch * t) * np.exp(-np.clip(t - .62, 0, None) * 30) * (t > .62)
    return riser + sweep + pop * .6

def leak(rng, pitch):
    t = t_of(1.1)
    whoosh = bandpass(rng.standard_normal(len(t)), 500, 5000) * np.exp(-((t - .12) ** 2) / .004) * .5
    chime = np.zeros(len(t))
    for f, when in ((784 * pitch, .14), (1046.5 * pitch, .25), (1568 * pitch, .36)):
        st = np.clip(t - when, 0, None)
        index = 2.5 * np.exp(-st * 30)
        chime += np.sin(2 * np.pi * f * st + index * np.sin(2 * np.pi * f * 4 * st)) * np.exp(-st * 6) * (t >= when)
    return whoosh + chime * .55

def shred(rng, pitch):
    t = t_of(1.2)
    grind = 1 + .6 * np.sign(np.sin(2 * np.pi * 31 * pitch * t))
    motor = lowpass(saw(105 * pitch, t, 24), 2400) * grind * .35
    paper = bandpass(rng.standard_normal(len(t)), 1500, 8000)
    crinkle = (rng.random(len(t)) < .02).astype(float)
    crinkle = np.convolve(crinkle, np.exp(-np.arange(300) / 40), "same")
    env = np.minimum(1, t / .05) * np.clip((1.2 - t) / .25, 0, 1)
    return (motor + paper * (.15 + .55 * crinkle)) * env

def camera_flash(rng, pitch):
    t = t_of(.6)
    def click(at, gain):
        st = np.clip(t - at, 0, None)
        return highpass(rng.standard_normal(len(t)), 2000) * np.exp(-st * 300) * (t >= at) * gain
    whine = np.sin(2 * np.pi * np.cumsum(3000 * pitch + 2500 * t) / SR) * np.exp(-t * 7) * .12
    pop = lowpass(rng.standard_normal(len(t)), 1800) * np.exp(-t * 60) * .5
    return click(0, 1) + click(.045 * pitch, .7) + whine + pop

def explosion(rng, pitch):
    t = t_of(2.6)
    sub = np.tanh(np.sin(2 * np.pi * np.cumsum(32 * pitch + 90 * np.exp(-t * 9)) / SR) * np.exp(-t * 1.8) * 2.5)
    blast = lowpass(rng.standard_normal(len(t)), 1400) * np.exp(-t * 4.5) * 1.1
    crack = highpass(rng.standard_normal(len(t)), 2000) * np.exp(-t * 30) * .6
    debris = np.zeros(len(t))
    for _ in range(40):
        at = rng.uniform(.25, 2.2); n = int(.04 * SR); i = int(at * SR)
        debris[i:i + n] += bandpass(rng.standard_normal(n), 300, 3000) * np.exp(-np.arange(n) / SR * 90) * rng.uniform(.1, .4) * np.exp(-at)
    return sub + blast + crack + debris

if __name__ == "__main__":
    import sys
    if "--force-legacy" not in sys.argv:
        sys.exit("build_cue_sfx.py is superseded by build_redesign_sfx.py; pass --force-legacy to regenerate the old takes.")
    for name, make in (("RoundHorn", round_horn), ("CountdownBeep", countdown), ("HealUse", heal), ("AbilityActivate", ability),
                       ("Leak", leak), ("Shred", shred), ("CameraFlash", camera_flash), ("Explosion", explosion)):
        for take, pitch in enumerate((1.0, 1.06)):
            write(f"{name}_{take}", make(np.random.default_rng(1000 + take * 7 + len(name)), pitch))
