import os, numpy as np
from scipy.io import wavfile
from scipy.signal import resample_poly, butter, sosfilt

# Regenerates Assets/_Project/Resources/Audio/Sfx from the mix engine library.
# Usage: python build_combat_sfx.py   (set MIX_AUDIO to the library's audio folder if it moved)
# Needs numpy and scipy. Review by ear after any change: the layering levels are set by number, not by listening.
LIB = os.environ.get("MIX_AUDIO", r"C:/Users/aubre/Downloads/mix engine/public/assets/audio")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Sfx"); os.makedirs(OUT, exist_ok=True)
SR = 44100
rng = np.random.default_rng(7204)

def load(rel):
    sr, x = wavfile.read(os.path.join(LIB, rel))
    x = x.astype(np.float64) / 32768.0
    m = x.mean(axis=1) if x.ndim == 2 else x
    assert sr == 48000
    return resample_poly(m, 147, 160)          # 48k -> 44.1k

def trim(x, seconds, fade=0.06, preroll=0.004):
    peak = np.abs(x).max()
    on = int(np.argmax(np.abs(x) > peak * 0.02))
    start = max(0, on - int(preroll * SR))
    y = x[start:start + int(seconds * SR)].copy()
    n = min(len(y), int(fade * SR))
    y[-n:] *= np.cos(np.linspace(0, np.pi / 2, n)) ** 2
    return y

def pad(x, n):
    return np.pad(x, (0, max(0, n - len(x))))[:n] if n > len(x) else x

def thump(seconds, f0, f1, amp=1.0, decay=14.0):
    t = np.arange(int(seconds * SR)) / SR
    f = f1 + (f0 - f1) * np.exp(-t * 30)
    ph = 2 * np.pi * np.cumsum(f) / SR
    return amp * np.sin(ph) * np.exp(-t * decay) * np.clip(t * 600, 0, 1)

def lowpassed_noise(seconds, cutoff, amp=1.0, decay=20.0):
    sos = butter(2, cutoff, "low", fs=SR, output="sos")
    n = sosfilt(sos, rng.standard_normal(int(seconds * SR)))
    n /= np.abs(n).max()
    t = np.arange(len(n)) / SR
    return amp * n * np.exp(-t * decay)

def whoosh(seconds, f0, f1, q=2.2, peak_at=0.42, amp=1.0):
    n = int(seconds * SR); t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    fc = np.exp(np.linspace(np.log(f0), np.log(f1), n))
    out = np.zeros(n); low = band = 0.0
    for i in range(n):                          # state-variable band-pass with sweeping cutoff
        f = 2 * np.sin(np.pi * fc[i] / SR)
        low += f * band
        high = noise[i] - low - band / q
        band += f * high
        out[i] = band
    env = np.where(t < seconds * peak_at, (t / (seconds * peak_at)) ** 1.6,
                   np.cos((t - seconds * peak_at) / (seconds * (1 - peak_at)) * np.pi / 2) ** 2)
    return amp * out / np.abs(out).max() * env

def splat(seconds):
    n = int(seconds * SR); out = np.zeros(n)
    body = lowpassed_noise(seconds, 1800, 0.8, 11)
    out += body
    t = np.arange(n) / SR
    for _ in range(int(rng.integers(4, 7))):    # wet bubbling blips
        at = int(rng.uniform(0.02, seconds * 0.7) * SR); ln = int(rng.uniform(0.02, 0.045) * SR)
        tt = np.arange(ln) / SR
        f = rng.uniform(260, 520) * (1 + 2.2 * tt / tt[-1])
        blip = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.hanning(ln) * rng.uniform(.25, .5)
        out[at:at + ln] += blip[:max(0, n - at)][:ln]
    out += thump(seconds, 130, 55, 0.35, 22)[:n]
    return out

def under(main, layer, ratio, win=0.12):
    n = int(win * SR); layer = layer[:len(main)]
    layer = np.pad(layer, (0, len(main) - len(layer)))
    r_main = np.sqrt((main[:n] ** 2).mean()); r_layer = np.sqrt((layer[:n] ** 2).mean()) + 1e-9
    return main + layer * (ratio * r_main / r_layer)

def finish(name, x, peak=0.8, fade_in_ms=1):
    x = x / np.abs(x).max() * peak
    k = int(fade_in_ms * SR / 1000); x[:k] *= np.linspace(0, 1, k)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))
    print(f"{name:18s} {len(x)/SR:.2f}s peak={np.abs(x).max():.2f}")

# --- axe hit: library crack/punch layered with a low body thump ---
for i, (rel, secs, f0) in enumerate([
        ("MELEE HEAVY/HEAVYPUNCH.wav", .55, 105), ("MELEE HEAVY/HEAVY KICK 2.wav", .60, 92), ("MELEE MEDIUM/SERVICABLE2.wav", .50, 110)]):
    s = trim(load(rel), secs)
    mix = under(under(s, thump(secs, f0, 48, 1, 16), .30), lowpassed_noise(secs, 900, 1, 22), .15)
    finish(f"MeleeHit_{i}", mix)

# --- bat hit: wooden crack plus a short dazed ring ---
for i, (rel, secs, ring) in enumerate([("MELEE HEAVY/VIOLENTCRACK.wav", .70, 880), ("MELEE MEDIUM/SERVICABLE.wav", .55, 990)]):
    s = trim(load(rel), secs)
    t = np.arange(len(s)) / SR
    dazed = np.sin(2 * np.pi * np.cumsum(ring * np.exp(-t * 2.2)) / SR) * np.exp(-t * 7) * 0.16
    mix = under(s, thump(secs, 120, 60, 1, 16), .25) + dazed
    finish(f"BatStunHit_{i}", mix)

# --- elimination: low cinematic boom ---
for i, (rel, secs) in enumerate([("MELEE FINISHER/CINEMATIC.wav", 2.1), ("MELEE FINISHER/BESTONE.wav", 1.8)]):
    s = trim(load(rel), secs, fade=.5)
    finish(f"PlayerEliminated_{i}", peak=.85, x=under(s, thump(secs, 70, 34, 1, 7), .3, .4))

# --- swings and throws: synthesized air whooshes ---
finish("MeleeSwing_0", whoosh(.34, 420, 2300, peak_at=.45), .5)
finish("MeleeSwing_1", whoosh(.30, 520, 2800, peak_at=.40), .5)
finish("BabyOilThrow_0", whoosh(.22, 900, 3200, q=3, peak_at=.35), .45)
finish("BabyOilThrow_1", whoosh(.24, 760, 2900, q=3, peak_at=.38), .45)
finish("BabyOilSplash_0", splat(.42), .6)
finish("BabyOilSplash_1", splat(.38), .6)
