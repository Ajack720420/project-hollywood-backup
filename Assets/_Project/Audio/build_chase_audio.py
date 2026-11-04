# Builds the chase audio in Resources/Audio/Music (original, synthesized; no third-party audio):
#   ChaseLoop.wav    8 s stereo loop at 120 BPM: sub drone, syncopated low drum hits, clock ticks, a tremolo dissonant
#                    string cluster that swells every two bars. Every pitch and LFO completes whole cycles in 8 s and
#                    hit tails wrap round, so the loop is seamless.
#   ChaseStinger.wav horror stab when a chase starts: sub boom, noise burst, dissonant cluster, metallic screech.
#   ChaseEscape.wav  relief cue when the hunter loses you: soft major pad with a falling air whoosh.
# Needs numpy + scipy. Usage: python build_chase_audio.py
import os
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfiltfilt

SR = 44100
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Music")
rng = np.random.default_rng(720420)

def lowpass(x, hz): return sosfiltfilt(butter(4, hz, "low", fs=SR, output="sos"), x)
def highpass(x, hz): return sosfiltfilt(butter(2, hz, "high", fs=SR, output="sos"), x)
def bandpass(x, lo, hi): return sosfiltfilt(butter(2, [lo, hi], "band", fs=SR, output="sos"), x)

def saw(freq, t, harmonics=14):
    return sum(np.sin(2 * np.pi * freq * k * t) / k for k in range(1, harmonics + 1)) * (2 / np.pi)

def drum(length, accent):
    t = np.arange(int(length * SR)) / SR
    f = 46 + 50 * np.exp(-t * 28)                      # pitch drop 96 -> 46 Hz
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 7.5)
    click = lowpass(rng.standard_normal(len(t)), 2400) * np.exp(-t * 90) * .35
    return (body + click) * accent

def write(name, left, right, peak):
    stereo = np.stack([left, right], 1)
    stereo = stereo / np.abs(stereo).max() * peak
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (stereo * 32767).astype(np.int16))
    print("%-13s %.2fs peak %.2f" % (name, len(left) / SR, peak))

def chase_loop():
    seconds, beat = 8.0, .5
    n = int(seconds * SR); t = np.arange(n) / SR
    # Pitches are multiples of 1/8 Hz so each completes whole cycles in the 8 s loop.
    drone = .55 * np.sin(2 * np.pi * 55 * t) + .45 * np.sin(2 * np.pi * 55.25 * t) + .22 * np.sin(2 * np.pi * 82.5 * t)
    drone *= .8 + .2 * np.sin(2 * np.pi * .25 * t)
    # Strings: A3, Bb3, E4 (tritone cluster), tremolo at 8 Hz, swelling every two bars.
    cluster = saw(220, t) + .8 * saw(233.125, t) + .55 * saw(329.625, t)
    tremolo = .55 + .45 * np.sin(2 * np.pi * 8 * t)
    swell = .45 + .55 * (.5 - .5 * np.cos(2 * np.pi * .25 * t))
    # Filter three tiled copies and keep the middle one, so the filter itself leaves no seam.
    strings = lowpass(np.tile(cluster, 3), 2200)[n:2 * n] * tremolo * swell
    # Drums: a syncopated figure per 4-beat bar, the downbeat accented, tails wrapped round to the loop start.
    drums = np.zeros(n + SR)
    for bar in range(4):
        for pos, accent in ((0, 1.0), (.75, .55), (1.5, .7), (2, .85), (3, .6), (3.5, .75)):
            start = int((bar * 4 + pos) * beat * SR); hit = drum(.9, accent)
            drums[start:start + len(hit)] += hit
    drums = drums[:n] + np.pad(drums[n:], (0, n - SR))
    # Clock ticks on eighth notes, alternating ears.
    ticks_l = np.zeros(n); ticks_r = np.zeros(n)
    tick = highpass(rng.standard_normal(int(.025 * SR)), 5500) * np.exp(-np.arange(int(.025 * SR)) / SR * 220)
    for i in range(16 * 2):
        start = int(i * beat / 2 * SR); level = .5 if i % 2 == 0 else .3
        (ticks_l if i % 4 < 2 else ticks_r)[start:start + len(tick)] += tick * level
    left = .9 * drone + .16 * strings + .75 * drums + .18 * ticks_l
    right = .9 * drone + .14 * np.roll(strings, int(.011 * SR)) + .75 * drums + .18 * ticks_r
    write("ChaseLoop", left, right, .55)

def stinger():
    n = int(1.8 * SR); t = np.arange(n) / SR
    boom = np.sin(2 * np.pi * np.cumsum(30 + 45 * np.exp(-t * 6)) / SR) * np.exp(-t * 2.4)
    burst = lowpass(rng.standard_normal(n), 3500) * np.exp(-t * 11)
    attack = np.clip(t / .012, 0, 1)
    stab = (saw(110, t) + saw(116.54, t) + .8 * saw(155.56, t) + .5 * saw(329.63, t)) * attack * np.exp(-t * 2.6)
    stab = lowpass(stab, 3000)
    screech = (np.sin(2 * np.pi * 1760 * t) + np.sin(2 * np.pi * 1864.7 * t)) * np.exp(-t * 4.5) * attack
    mix = 1.0 * boom + .35 * burst + .32 * stab + .07 * screech
    write("ChaseStinger", mix, np.roll(mix, int(.007 * SR)), .8)

def escape():
    n = int(2.2 * SR); t = np.arange(n) / SR
    env = np.clip(t / .35, 0, 1) * np.exp(-np.clip(t - .35, 0, None) * 1.6)
    pad = lowpass(saw(220, t, 8) + .8 * saw(277.18, t, 8) + .7 * saw(329.63, t, 8), 1400) * env
    sweep = 3200 * np.exp(-t * 1.4) + 300
    air = np.zeros(n); noise = rng.standard_normal(n)
    for i in range(0, n, 2048):   # piecewise band-pass that falls in pitch (a soft exhale)
        hz = sweep[i]; seg = bandpass(noise[max(0, i - 4096):i + 4096], hz * .7, min(hz * 1.4, 18000))
        a = i - max(0, i - 4096); air[i:i + 2048] = seg[a:a + 2048][:len(air[i:i + 2048])]
    air *= np.clip(t / .15, 0, 1) * np.exp(-t * 1.8)
    mix = .5 * pad + .22 * air
    write("ChaseEscape", mix, np.roll(mix, int(.009 * SR)), .5)

# ChaseStinger and ChaseEscape are rebuilt by build_redesign_sfx.py (brass cluster / bowed screech; breath and heartbeat). Only the loop is made here now.
chase_loop()
