import os, numpy as np
from scipy.io import wavfile
from scipy.signal import resample_poly, butter, sosfilt

# Writes Resources/Audio/Sfx/GoreImpact_<n>.wav: the wet layer played under MeleeHit when the axe draws blood
# (MeleeImpactFeel). Each take is a bone crack from the mix engine library (high-passed, so it adds snap and not a
# second punch), a short tearing hiss, a squelch with bubbling blips and a low body thud.
# Usage: python build_gore_sfx.py   (set MIX_AUDIO if the library moved). Needs numpy and scipy.
# The levels were set by measurement, not by ear: audition them in game and swap takes if one grates.
LIB = os.environ.get("MIX_AUDIO", r"C:/Users/aubre/Downloads/mix engine/public/assets/audio")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Sfx"); os.makedirs(OUT, exist_ok=True)
SR = 44100
rng = np.random.default_rng(2810)

def load(rel):
    sr, x = wavfile.read(os.path.join(LIB, rel))
    x = x.astype(np.float64) / 32768.0
    m = x.mean(axis=1) if x.ndim == 2 else x
    assert sr == 48000
    return resample_poly(m, 147, 160)          # 48k -> 44.1k

def onset(x, seconds):
    peak = np.abs(x).max()
    on = max(0, int(np.argmax(np.abs(x) > peak * 0.02)) - int(.003 * SR))
    return x[on:on + int(seconds * SR)].copy()

def filt(x, kind, cutoff, order=2):
    return sosfilt(butter(order, cutoff, kind, fs=SR, output="sos"), x)

def env(n, attack, decay):
    t = np.arange(n) / SR
    return np.clip(t / max(attack, 1e-4), 0, 1) * np.exp(-t * decay)

def fit(x, n):
    return np.pad(x, (0, max(0, n - len(x))))[:n]

def rms(x):
    return np.sqrt((x ** 2).mean()) + 1e-9

def take(crack_rel, seconds, crack_cut, tear_band, squelch_cut, thud_hz, blips):
    n = int(seconds * SR); t = np.arange(n) / SR
    crack = fit(filt(onset(load(crack_rel), .14), "high", crack_cut, 3), n) * env(n, .0005, 38)
    tear = filt(rng.standard_normal(n), "band", tear_band) * env(n, .002, 30)
    squelch = filt(rng.standard_normal(n), "low", squelch_cut) * env(n, .006, 9)
    squelch *= 1 + .5 * np.sin(2 * np.pi * 23 * t)  # a wet wobble
    for _ in range(blips):
        at = int(rng.uniform(.03, seconds * .6) * SR); ln = int(rng.uniform(.018, .04) * SR)
        f = rng.uniform(180, 420) * (1 + 1.8 * np.linspace(0, 1, ln))
        blip = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.hanning(ln) * rng.uniform(.3, .6)
        squelch[at:at + ln] += blip[:max(0, n - at)][:ln] * rms(squelch) * 4
    f = 30 + (thud_hz - 30) * np.exp(-t * 18)
    thud = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(n, .001, 13)
    # Levels relative to the squelch body, measured over the first 120 ms.
    w = int(.12 * SR); body = rms(squelch[:w])
    mix = squelch + crack * (.9 * body / rms(crack[:w])) + tear * (.45 * body / rms(tear[:w])) + thud * (.7 * body / rms(thud[:w]))
    k = int(.06 * SR); mix[-k:] *= np.cos(np.linspace(0, np.pi / 2, k)) ** 2
    return mix

def finish(name, x, peak=.8):
    x = x / np.abs(x).max() * peak
    x[:44] *= np.linspace(0, 1, 44)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))
    print(f"{name:16s} {len(x)/SR:.2f}s peak={np.abs(x).max():.2f}")

finish("GoreImpact_0", take("MELEE HEAVY/VIOLENTCRACK.wav", .55, 1400, (900, 3200), 1500, 95, 4))
finish("GoreImpact_1", take("MELEE MEDIUM/SERVICABLE3.wav", .5, 1700, (1100, 3800), 1300, 88, 5))
finish("GoreImpact_2", take("mELEE lIGHT/NICE4.wav", .48, 1900, (800, 2800), 1700, 100, 3))
finish("GoreImpact_3", take("MELEE HEAVY/HEAVYKICK.wav", .6, 1300, (700, 2600), 1200, 82, 6))
