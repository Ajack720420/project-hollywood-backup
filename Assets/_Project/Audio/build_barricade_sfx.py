import os, numpy as np
from scipy.io import wavfile
from scipy.signal import resample_poly, butter, sosfilt

# Writes Resources/Audio/Sfx/BarricadeCrash_<n>.wav: a knock-over barricade hitting the floor (or splitting under
# Diddy's axe). Each take is a heavy impact from the mix engine library for the body, a burst of wood cracks, a rattle
# of whatever was on it (bottles, binders, hangers) and a low rumble. Usage: python build_barricade_sfx.py
# (set MIX_AUDIO if the library moved). Needs numpy and scipy. Levels set by measurement: audition in game.
LIB = os.environ.get("MIX_AUDIO", r"C:/Users/aubre/Downloads/mix engine/public/assets/audio")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Sfx"); os.makedirs(OUT, exist_ok=True)
SR = 44100
rng = np.random.default_rng(2929)

def load(rel):
    sr, x = wavfile.read(os.path.join(LIB, rel))
    x = x.astype(np.float64) / 32768.0
    m = x.mean(axis=1) if x.ndim == 2 else x
    assert sr == 48000
    return resample_poly(m, 147, 160)

def onset(x, seconds):
    peak = np.abs(x).max()
    on = max(0, int(np.argmax(np.abs(x) > peak * 0.02)) - int(.003 * SR))
    return x[on:on + int(seconds * SR)].copy()

def filt(x, kind, cutoff, order=2):
    return sosfilt(butter(order, cutoff, kind, fs=SR, output="sos"), x)

def fit(x, n):
    return np.pad(x, (0, max(0, n - len(x))))[:n]

def rms(x):
    return np.sqrt((x ** 2).mean()) + 1e-9

def take(impact_rel, seconds, cracks, rattle_hz, rattles):
    n = int(seconds * SR); t = np.arange(n) / SR
    body = fit(onset(load(impact_rel), seconds), n) * np.exp(-t * 5)
    wood = np.zeros(n)
    for _ in range(cracks):                       # splintering: short band-passed bursts piling up just after the hit
        at = int(rng.uniform(0, .3) * SR); ln = int(rng.uniform(.02, .06) * SR)
        burst = filt(rng.standard_normal(ln), "band", (rng.uniform(500, 900), rng.uniform(2200, 3800))) * np.exp(-np.arange(ln) / SR * rng.uniform(40, 90))
        wood[at:at + ln] += burst[:max(0, n - at)][:ln] * rng.uniform(.5, 1)
    rattle = np.zeros(n)
    for _ in range(rattles):                      # things on it clattering down
        at = int(rng.uniform(.05, seconds * .7) * SR); ln = int(.03 * SR)
        f = rattle_hz * rng.uniform(.8, 1.4)
        ping = np.sin(2 * np.pi * f * np.arange(ln) / SR) * np.exp(-np.arange(ln) / SR * 120)
        rattle[at:at + ln] += ping[:max(0, n - at)][:ln] * rng.uniform(.2, .5)
    rumble = filt(rng.standard_normal(n), "low", 160) * np.exp(-t * 4)
    w = int(.15 * SR); level = rms(body[:w])
    mix = body + wood * (.8 * level / rms(wood[:w])) + rattle * (.25 * level / rms(rattle[:int(seconds * .7 * SR)])) + rumble * (.35 * level / rms(rumble[:w]))
    k = int(.12 * SR); mix[-k:] *= np.cos(np.linspace(0, np.pi / 2, k)) ** 2
    return mix

def finish(name, x, peak=.82):
    x = x / np.abs(x).max() * peak
    x[:44] *= np.linspace(0, 1, 44)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))
    print(f"{name:18s} {len(x)/SR:.2f}s peak={np.abs(x).max():.2f}")

finish("BarricadeCrash_0", take("MELEE FINISHER/NICEBOOM.wav", 1.0, 9, 2600, 10))   # bottles
finish("BarricadeCrash_1", take("MELEE HEAVY/HEAVY KICK 2.wav", .9, 12, 900, 8))    # binders and boards
finish("BarricadeCrash_2", take("MELEE HEAVY/HEAVYKICK.wav", .95, 10, 1800, 12))    # hangers
