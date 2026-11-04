# Builds the party music and the party-event stingers in Resources/Audio/Music (original, synthesized; no third-party
# audio). Needs numpy + scipy. Usage: python build_party_audio.py
#   PartyLoop.wav        16-bar R&B / hip-hop groove at 94 BPM in C minor (Cm9 - Abmaj7 - Fm9 - G7b9): 808 kick and sub
#                        bass (saturated so laptop speakers still carry it), clap, swung hats with rolls, FM electric
#                        piano stabs with autopan, a warm pad ducked by the kick, and a plucked pentatonic hook with a
#                        ping-pong delay. Bars 9-16 answer the hook and drop the drums for a two-bar breakdown. Every
#                        tail wraps round, so the loop is seamless.
#   Event_Blackout.wav   the power cutting out: relay clunk, a mains hum sagging away to nothing.
#   Event_PowerBack.wav  the power coming back: a buzzing hum spinning up, fluorescent ticks, a clunk.
#   Event_BassDrop.wav   a noise riser into a huge sub drop.
#   Event_Paparazzi.wav  a volley of camera shutters over flash-capacitor whines.
#   Event_Sweep.wav      a two-tone security alarm with a radar sweep.
#   Event_SweepPass.wav  one short scanner blip with an echo.
#   Result_Win.wav       the results-screen win: a rising major brass fanfare over a kick and a cymbal swell.
#   Result_Lose.wav      the results-screen loss: a falling minor brass line into a low boom and a long tail.
#   Event_HypeMan.wav    a dancehall airhorn (three quick blasts and a long one) over a sub kick.
import os
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt, sosfiltfilt

SR = 44100
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Music")
rng = np.random.default_rng(940720)

def lowpass(x, hz, order=4): return sosfiltfilt(butter(order, hz, "low", fs=SR, output="sos"), x)
def highpass(x, hz, order=2): return sosfiltfilt(butter(order, hz, "high", fs=SR, output="sos"), x)
def bandpass(x, lo, hi): return sosfiltfilt(butter(2, [lo, hi], "band", fs=SR, output="sos"), x)
def midi(n): return 440.0 * 2 ** ((n - 69) / 12)
def t_of(seconds): return np.arange(int(seconds * SR)) / SR

def write(name, left, right, peak):
    stereo = np.stack([left, right], 1)
    stereo = np.tanh(stereo / np.abs(stereo).max() * 1.15) / np.tanh(1.15) * peak
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (stereo * 32767).astype(np.int16))
    print("%-18s %.2fs peak %.2f" % (name, len(left) / SR, peak))

# ------------------------------------------------------------------ instruments
def kick():
    t = t_of(.55)
    f = 48 + 110 * np.exp(-t * 32)
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 6.5)
    click = highpass(rng.standard_normal(len(t)), 1500) * np.exp(-t * 260) * .25
    return np.tanh((body + click) * 1.6)

def clap():
    t = t_of(.32)
    noise = bandpass(rng.standard_normal(len(t)), 900, 5200)
    env = np.zeros(len(t))
    for k, d in enumerate((0, .011, .022)):
        i = int(d * SR); env[i:] += np.exp(-(t[: len(t) - i]) * (180 if k < 2 else 16))
    body = np.sin(2 * np.pi * 190 * t) * np.exp(-t * 38) * .35
    return noise * env * .55 + body

def hat(open_):
    t = t_of(.32 if open_ else .06)
    noise = highpass(rng.standard_normal(len(t)), 7200, 4)
    metal = sum(np.sign(np.sin(2 * np.pi * f * t)) for f in (5920, 7360, 8240)) * .12
    return (noise + metal) * np.exp(-t * (11 if open_ else 70)) * (.55 if open_ else .45)

def sub(freq, seconds):
    t = t_of(seconds + .25)
    f = freq * (1 + .5 * np.exp(-t * 60))
    x = np.sin(2 * np.pi * np.cumsum(f) / SR)
    env = np.minimum(1, t / .004) * np.exp(-t * 1.1) * np.clip((seconds + .2 - t) / .2, 0, 1)
    return np.tanh(x * env * 2.2) * .8          # the saturation adds the harmonics small speakers can play

def epiano(freqs, seconds):
    t = t_of(seconds + .6)
    out = np.zeros(len(t))
    for f in freqs:
        index = 1.6 * np.exp(-t * 7) + .25
        tone = np.sin(2 * np.pi * f * t + index * np.sin(2 * np.pi * f * t))
        bell = np.sin(2 * np.pi * f * 7.0 * t) * np.exp(-t * 18) * .08
        out += (tone + bell) * np.exp(-t * 1.6)
    release = np.clip((seconds + .45 - t) / .45, 0, 1)
    return out * np.minimum(1, t / .003) * release / len(freqs)

def pad(freqs, seconds):
    t = t_of(seconds)
    out = np.zeros(len(t))
    for f in freqs:
        for detune in (-.006, 0, .006):
            ph = 2 * np.pi * f * (1 + detune) * t + rng.uniform(0, 6.28)
            out += sum(np.sin(ph * k) / k for k in range(1, 7))
    env = np.minimum(1, t / .35) * np.minimum(1, (seconds - t) / .35)
    return lowpass(out, 1100) * env / (len(freqs) * 3)

def pluck(freq, seconds):
    t = t_of(seconds + .4)
    saw = sum(np.sin(2 * np.pi * freq * k * t) / k for k in range(1, 12))
    bright = lowpass(saw, 4200) * np.exp(-t * 9) + lowpass(saw, 1300) * np.exp(-t * 4) * .6
    return bright * np.minimum(1, t / .002) * np.clip((seconds + .3 - t) / .3, 0, 1) * .5

# ------------------------------------------------------------------ the groove
def party_loop():
    bpm, bars = 94.0, 16
    breakdown = (12, 13)              # no kick, clap or bass: just keys, pad and a filtered hat
    beat = 60 / bpm; step = beat / 4
    n = int(round(bars * 16 * step * SR))
    L = np.zeros(n + SR * 3); R = np.zeros(n + SR * 3)
    duck = np.ones(n + SR * 3)

    def at(bar, s, swing=True):
        off = .17 * step if swing and s % 2 == 1 else 0
        return int(round(((bar * 16 + s) * step + off) * SR))

    def add(sig, i, gl=1.0, gr=1.0):
        L[i:i + len(sig)] += sig * gl; R[i:i + len(sig)] += sig * gr

    k = kick()
    for bar in range(bars):
        if bar in breakdown:
            for s in range(0, 16, 4): add(hat(False) * .5, at(bar, s), .5, .7)
            continue
        for s in ((0, 10) if bar % 2 == 0 else (0, 7, 10)):
            i = at(bar, s, False); add(k, i, .62, .62)
            env = 1 - .55 * np.exp(-np.arange(int(.3 * SR)) / SR * 14)
            duck[i:i + len(env)] = np.minimum(duck[i:i + len(env)], env)
        if bar % 4 == 3 and bar + 1 not in breakdown: add(k * .45, at(bar, 15, False))
        for s in (4, 12): add(clap(), at(bar, s, False), 1.35, 1.45)
        for s in range(0, 16, 2):
            add(hat(s == 14 and bar % 2 == 1), at(bar, s), .8, 1.15)
        if bar % 2 == 1:
            for r in range(6):                     # a triplet roll into the next bar
                i = int(round(((bar * 16 + 12) * step + r * step * 2 / 3) * SR))
                add(hat(False) * (.55 + r * .08), i, .7, 1.05)
        else:
            for s in (5, 13): add(hat(False) * .55, at(bar, s), .7, 1.05)

    roots = [midi(36), midi(32), midi(29), midi(31)]                 # C2, Ab1, F1, G1
    chords = [[midi(n) for n in c] for c in ([51, 55, 58, 62], [51, 55, 56, 60], [55, 56, 60, 63], [59, 62, 65, 68])]
    for bar in range(bars):
        root = roots[(bar // 2) % 4]
        bass_hits = ((0, 6, 1.0), (10, 5, 1.0)) if bar % 2 == 0 else ((0, 5, 1.0), (7, 2, 2.0), (10, 6, 1.0))
        if bar not in breakdown:
            for s, length, mult in bass_hits:
                add(sub(root * mult, length * step), at(bar, s, False), .5, .5)
        chord = chords[(bar // 2) % 4]
        for s, length in ((0, 5), (6, 2), (10, 3)) if bar % 2 == 0 else ((2, 3), (6, 4), (14, 2)):
            sig = epiano(chord, length * step) * 1.25
            i = at(bar, s)
            pan = .5 + .35 * np.sin(2 * np.pi * (bar * 16 + s) / 32)
            add(sig, i, 1.1 - pan, .4 + pan)
        if bar % 2 == 0:
            add(pad(chord, 32 * step) * (1.4 if bar in breakdown or bar + 1 in breakdown else .8), at(bar, 0, False), .9, .9)

    # The hook: C minor pentatonic, two-bar call and answer, played on bars 3-4 and 7-8 with a dotted-eighth echo.
    hook = [(0, 0, 79, 2), (0, 3, 82, 2), (0, 6, 79, 2), (0, 8, 77, 2), (0, 10, 75, 4), (1, 0, 72, 3), (1, 4, 75, 2),
            (1, 6, 77, 2), (1, 9, 79, 5)]
    answer = [(0, 0, 84, 2), (0, 2, 82, 2), (0, 4, 79, 4), (0, 10, 77, 2), (0, 12, 79, 2), (1, 0, 75, 2), (1, 2, 77, 2),
              (1, 4, 72, 6), (1, 12, 70, 3)]
    lead_l = np.zeros_like(L); lead_r = np.zeros_like(R)
    for start, phrase in ((2, hook), (6, hook), (10, answer), (14, answer)):
        for b, s, note, length in phrase:
            sig = pluck(midi(note), length * step) * .75
            i = at(start + b, s)
            lead_l[i:i + len(sig)] += sig; lead_r[i:i + len(sig)] += sig
    d = int(round(3 * step * SR))
    echo_l = np.zeros_like(L); echo_r = np.zeros_like(R)
    echo_l[d:] += lead_r[:-d] * .38; echo_r[2 * d:] += lead_l[:-2 * d] * .26
    L += (lead_l + echo_l) * duck; R += (lead_r + echo_r) * duck

    # Seamless: wrap everything past the loop point back onto the start.
    tail = len(L) - n
    L[:tail] += L[n:]; R[:tail] += R[n:]
    L, R = L[:n], R[:n]
    L = highpass(L, 28); R = highpass(R, 28)
    write("PartyLoop", L, R, .82)

# ------------------------------------------------------------------ stingers
def blackout():
    t = t_of(2.4)
    clunk = lowpass(rng.standard_normal(len(t)), 300) * np.exp(-t * 22) * 1.4
    clunk += np.sin(2 * np.pi * 55 * t) * np.exp(-t * 9)
    f = 120 * np.exp(-t * 1.6) + 18
    hum = sum(np.sin(2 * np.pi * np.cumsum(f * h) / SR) / h for h in (1, 2, 3, 5)) * np.clip(1 - t / 2.2, 0, 1) ** 1.5 * .5
    spark = highpass(rng.standard_normal(len(t)), 3000) * (rng.random(len(t)) < .002) * np.exp(-t * 5) * 2
    x = clunk + hum + spark
    write("Event_Blackout", x, x * .96, .8)

def power_back():
    t = t_of(1.8)
    f = 18 + 102 * (1 - np.exp(-t * 3))
    hum = sum(np.sin(2 * np.pi * np.cumsum(f * h) / SR) / h for h in (1, 2, 3, 5)) * np.minimum(1, t / .8) * np.clip((1.8 - t) / .4, 0, 1) * .45
    ticks = np.zeros(len(t))
    for when in (.35, .52, .61, .9, 1.02):
        i = int(when * SR); n = int(.03 * SR)
        ticks[i:i + n] += highpass(rng.standard_normal(n), 2500) * np.exp(-np.arange(n) / SR * 160)
    clunk = np.zeros(len(t)); i = int(1.15 * SR)
    seg = t_of(.4); clunk[i:i + len(seg)] += lowpass(rng.standard_normal(len(seg)), 320) * np.exp(-seg * 20) * 1.2
    x = hum + ticks * .8 + clunk
    write("Event_PowerBack", x * .98, x, .72)

def bass_drop():
    rise, total = 1.25, 3.4
    t = t_of(total)
    riser = np.zeros(len(t)); m = t < rise
    riser[m] = bandpass(rng.standard_normal(m.sum()), 600, 9000) * (t[m] / rise) ** 2 * .6
    tone_f = 200 * 2 ** (t[m] / rise * 2)
    riser[m] += np.sin(2 * np.pi * np.cumsum(tone_f) / SR) * (t[m] / rise) ** 2 * .3
    td = np.clip(t - rise, 0, None)
    f = 42 + 140 * np.exp(-td * 18)
    boom = np.tanh(np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-td * 1.2) * 2.4) * (t >= rise)
    hit = lowpass(rng.standard_normal(len(t)), 900) * np.exp(-td * 12) * (t >= rise) * .7
    x = riser + boom + hit
    write("Event_BassDrop", x, x, .86)

def paparazzi():
    t = t_of(2.2)
    x = np.zeros(len(t)); y = np.zeros(len(t))
    for k in range(11):
        when = .05 + k * .17 + rng.uniform(-.04, .05)
        i = int(when * SR); n = int(.09 * SR)
        click = highpass(rng.standard_normal(n), 1800) * (np.exp(-np.arange(n) / SR * 220) + np.exp(-np.maximum(0, np.arange(n) / SR - .035) * 260) * (np.arange(n) / SR > .035))
        pan = rng.uniform(.2, .8)
        x[i:i + n] += click * (1 - pan) * .9; y[i:i + n] += click * pan * .9
        if k % 3 == 0:                          # a flash recharging
            wn = int(.5 * SR); wt = np.arange(wn) / SR
            whine = np.sin(2 * np.pi * np.cumsum(2200 + 3800 * wt / .5) / SR) * .05 * np.minimum(1, wt / .1) * np.clip((.5 - wt) / .1, 0, 1)
            end = min(len(x), i + wn)
            x[i:end] += whine[: end - i]; y[i:end] += whine[: end - i]
    write("Event_Paparazzi", x, y, .7)

def sweep():
    t = t_of(2.6)
    x = np.zeros(len(t))
    for k in range(4):
        i = int(k * .36 * SR); n = int(.3 * SR); st = np.arange(n) / SR
        f = 880 if k % 2 == 0 else 660
        tone = sum(np.sin(2 * np.pi * f * h * st) / h for h in range(1, 8)) * np.minimum(1, st / .01) * np.clip((.3 - st) / .05, 0, 1)
        x[i:i + n] += lowpass(tone, 3000) * .5
    radar = np.sin(2 * np.pi * np.cumsum(300 + 1500 * ((t * 1.3) % 1)) / SR) * np.exp(-((t - 1.9) ** 2) * 6) * .25
    x += radar
    write("Event_Sweep", x, np.roll(x, 400), .66)

def sweep_pass():
    t = t_of(.9)
    x = np.zeros(len(t))
    for k, (delay, gain) in enumerate(((0, 1), (.18, .45), (.36, .2))):
        i = int(delay * SR); n = int(.12 * SR); st = np.arange(n) / SR
        blip = np.sin(2 * np.pi * np.cumsum(1150 + 900 * st / .12) / SR) * np.exp(-st * 22) * gain
        x[i:i + n] += blip
    write("Event_SweepPass", x, x, .55)

def hype_man():
    # The dancehall airhorn: three quick blasts and a long one, a buzzy saw with a fast wobble, over a sub kick.
    t = t_of(2.4)
    x = np.zeros(len(t))
    for start, length in ((0, .14), (.17, .14), (.34, .14), (.52, 1.1)):
        st = t_of(length)
        wobble = 1 + .035 * np.sin(2 * np.pi * 9 * st) + .02 * np.exp(-st * 12)
        f = 440 * wobble * (1 - .04 * st / length)
        horn = sum(np.sin(2 * np.pi * np.cumsum(f * k) / SR) / k for k in range(1, 18))
        horn = lowpass(horn, 4500) * np.minimum(1, st / .01) * np.clip((length - st) / .03, 0, 1)
        i = int(start * SR); x[i:i + len(horn)] += horn * .45
    tk = t_of(.5); kick_ = np.sin(2 * np.pi * np.cumsum(50 + 120 * np.exp(-tk * 30)) / SR) * np.exp(-tk * 7)
    i = int(.52 * SR); x[i:i + len(kick_)] += kick_ * .9
    write("Event_HypeMan", x, np.roll(x, 300), .82)

def brass(freq, seconds):
    t = t_of(seconds + .5)
    vib = 1 + .004 * np.sin(2 * np.pi * 5.2 * t) * np.minimum(1, t / .4)
    tone = sum(np.sin(2 * np.pi * np.cumsum(freq * k * vib) / SR) / k ** 1.2 for k in range(1, 14))
    env = np.minimum(1, t / .04) * np.clip((seconds + .35 - t) / .35, 0, 1)
    return lowpass(tone, 3200) * env

def fanfare(notes, total, boom_at, minor):
    t = t_of(total)
    L = np.zeros(len(t)); R = np.zeros(len(t))
    for start, length, freqs in notes:
        for k, f in enumerate(freqs):
            sig = brass(f, length) * .32
            i = int(start * SR); end = min(len(L), i + len(sig))
            pan = .35 + .3 * k / max(1, len(freqs) - 1)
            L[i:end] += sig[: end - i] * (1 - pan); R[i:end] += sig[: end - i] * pan
    tb = np.clip(t - boom_at, 0, None)
    boom = np.sin(2 * np.pi * np.cumsum(40 + 80 * np.exp(-tb * 20)) / SR) * np.exp(-tb * (2.2 if minor else 4)) * (t >= boom_at)
    swell = highpass(rng.standard_normal(len(t)), 5000) * np.exp(-((t - boom_at) ** 2) / (.02 if minor else .08)) * .25
    L += boom * .8 + swell; R += boom * .8 + swell * .9
    return L, R

def result_win():
    C, E, G, C5, E5, G5 = 261.63, 329.63, 392.0, 523.25, 659.25, 783.99
    notes = [(0, .16, [G / 2, C]), (.18, .16, [C, E]), (.36, .16, [E, G]), (.56, 1.5, [C, E, G, C5, E5, G5])]
    L, R = fanfare(notes, 2.8, .56, False)
    write("Result_Win", L, R, .8)

def result_lose():
    notes = [(0, .4, [311.13, 392.0]), (.45, .4, [293.66, 349.23]), (.9, 1.6, [196.0, 233.08, 277.18])]
    L, R = fanfare(notes, 3.2, .9, True)
    write("Result_Lose", lowpass(L, 2400), lowpass(R, 2400), .78)

# 2026-11-04: Event_HypeMan, Event_Sweep, Event_SweepPass, Result_Win and Result_Lose were beeps and synth brass; build_redesign_sfx.py
# (group "stingers") now makes them with its horn and brass models. The functions above are kept for reference only; pass
# --force-legacy to regenerate the old versions (--results / --hype / the full set).
if __name__ == "__main__":
    import sys
    legacy = "--force-legacy" in sys.argv
    if "--results" in sys.argv or "--hype" in sys.argv:
        if not legacy: sys.exit("Those stingers now come from build_redesign_sfx.py (pass --force-legacy for the old ones).")
        if "--results" in sys.argv: result_win(); result_lose()
        if "--hype" in sys.argv: hype_man()
        sys.exit()
    party_loop(); blackout(); power_back(); bass_drop(); paparazzi()
    if legacy: sweep(); sweep_pass(); result_win(); result_lose(); hype_man()
