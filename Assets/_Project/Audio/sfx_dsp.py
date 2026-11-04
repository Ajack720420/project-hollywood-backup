# Shared DSP toolkit for the sound redesign (build_redesign_sfx.py and friends). Original synthesis; the only third-party audio
# it can read is whatever a builder passes to load() (CC0 Kenney / Free Firearm material from the mix engine library).
# Needs numpy + scipy (+ ffmpeg on PATH for load()).
#
# The goal of everything in here is "recorded-sounding" rather than "synth-sounding":
#   - causal filters only (no pre-ringing), noise-based transients, and a real convolution reverb on a synthetic room,
#   - struck metal / glass / wood are modal (damped partials at inharmonic ratios), not pitched blips,
#   - horns and brass are driven reeds through a bell, with pitch sag, turbulence, detuned players and a room.
import io
import os
import subprocess
import warnings
from fractions import Fraction

import numpy as np
from scipy import signal as sg
from scipy.io import wavfile

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
RES = os.path.normpath(os.path.join(HERE, "..", "Resources", "Audio"))
SFX = os.path.join(RES, "Sfx")
LIB = os.environ.get("MIX_AUDIO", r"C:/Users/aubre/Downloads/mix engine/public/assets/audio")
KENNEY = os.path.join(LIB, "presets", "kenney")
FIREARMS = os.path.join(LIB, "presets", "free-firearm")
warnings.filterwarnings("ignore")


# ------------------------------------------------------------------ basics
def t_of(seconds):
    return np.arange(int(round(seconds * SR))) / SR


def rngf(seed):
    return np.random.default_rng(seed)


def pad(x, n):
    x = np.asarray(x, dtype=float)
    return np.pad(x, (0, max(0, n - len(x))))[:n]


def mix_at(dst, src, at, gain=1.0):
    """Add src into dst starting at `at` seconds (grows dst if needed)."""
    i = int(round(at * SR))
    need = i + len(src)
    if need > len(dst):
        dst = np.pad(dst, (0, need - len(dst)))
    dst[i:i + len(src)] += src * gain
    return dst


def db(x):
    return 10 ** (x / 20.0)


# ------------------------------------------------------------------ filters (causal)
def lp(x, hz, order=2):
    return sg.sosfilt(sg.butter(order, min(hz, SR * .45), "low", fs=SR, output="sos"), x)


def hp(x, hz, order=2):
    return sg.sosfilt(sg.butter(order, max(hz, 5), "high", fs=SR, output="sos"), x)


def bp(x, lo, hi, order=2):
    return sg.sosfilt(sg.butter(order, [max(lo, 5), min(hi, SR * .45)], "band", fs=SR, output="sos"), x)


def peq(x, f, q, gain_db):
    """RBJ peaking EQ."""
    a = 10 ** (gain_db / 40.0)
    w0 = 2 * np.pi * f / SR
    al = np.sin(w0) / (2 * q)
    b = [1 + al * a, -2 * np.cos(w0), 1 - al * a]
    aa = [1 + al / a, -2 * np.cos(w0), 1 - al / a]
    return sg.lfilter(np.array(b) / aa[0], np.array(aa) / aa[0], x)


def reson(x, f, q):
    """Unity-peak resonator (RBJ band-pass, constant 0 dB peak): formants, body modes, tube resonances."""
    w0 = 2 * np.pi * f / SR
    al = np.sin(w0) / (2 * q)
    b = [al, 0, -al]
    a = [1 + al, -2 * np.cos(w0), 1 - al]
    return sg.lfilter(np.array(b) / a[0], np.array(a) / a[0], x)


def svf_sweep(x, fc, q=.7, mode="low"):
    """Time-varying state-variable filter. fc is an array (Hz) as long as x. Python loop: use on short signals."""
    f = 2 * np.sin(np.pi * np.clip(fc, 20, SR * .4) / SR)
    qd = 1.0 / max(q, .05)
    low = band = 0.0
    out = np.empty(len(x))
    xs = x.tolist()
    fs = f.tolist() if hasattr(f, "tolist") else [f] * len(x)
    for i in range(len(xs)):
        low += fs[i] * band
        high = xs[i] - low - qd * band
        band += fs[i] * high
        out[i] = low if mode == "low" else band if mode == "band" else high
    return out


# ------------------------------------------------------------------ noise, envelopes, modulation
def white(n, rng):
    return rng.standard_normal(n)


def pink(n, rng):
    spec = np.fft.rfft(rng.standard_normal(n))
    f = np.arange(len(spec)); f[0] = 1
    out = np.fft.irfft(spec / np.sqrt(f), n)
    return out / np.abs(out).max()


def brown(n, rng):
    out = np.cumsum(rng.standard_normal(n))
    out -= np.linspace(out[0], out[-1], n)
    return out / np.abs(out).max()


def smooth_rand(n, rate_hz, rng):
    """Slowly wandering random signal in about [-1, 1] (pitch wobble, amplitude flutter)."""
    k = max(2, int(SR / max(rate_hz, .1)))
    pts = rng.standard_normal(n // k + 4)
    x = np.interp(np.arange(n), np.arange(len(pts)) * k, pts)
    return x / max(np.abs(x).max(), 1e-9)


def expdec(t, tau):
    return np.exp(-np.clip(t, 0, None) / tau)


def ramp(t, a):
    return np.clip(t / a, 0, 1)


def rise(t, a):
    """Smooth (raised-cosine) attack: no clicks."""
    return .5 - .5 * np.cos(np.pi * np.clip(t / a, 0, 1))


def gate(t, start, end):
    return ((t >= start) & (t < end)).astype(float)


def sat(x, drive=1.0, bias=0.0):
    """Soft saturation (tanh) with optional asymmetry (even harmonics, like a tube / transformer)."""
    return np.tanh(drive * x + bias) - np.tanh(bias)


def fade(x, out=.03, inn=.002):
    x = np.array(x, dtype=float)
    n = min(len(x), int(out * SR)); m = min(len(x), int(inn * SR))
    if n: x[-n:] *= np.cos(np.linspace(0, np.pi / 2, n)) ** 2
    if m: x[:m] *= np.linspace(0, 1, m)
    return x


def trim_silence(x, thresh=.002):
    idx = np.nonzero(np.abs(x) > thresh * max(np.abs(x).max(), 1e-9))[0]
    return x[idx[0]:idx[-1] + 1] if len(idx) else x


def trim_tail(x, floor_db=-50.0, keep=.06):
    """Cut the silent end of a reverb tail: stop `keep` seconds after the level last rises above floor_db (re the peak)."""
    x = np.asarray(x, dtype=float)
    w = int(.01 * SR)
    n = len(x) // w
    if n < 3: return x
    rms = np.sqrt(np.mean(x[:n * w].reshape(n, w) ** 2, axis=1))
    above = np.nonzero(rms > np.abs(x).max() * 10 ** (floor_db / 20))[0]
    end = (above[-1] + 1) * w + int(keep * SR) if len(above) else len(x)
    return x[:min(len(x), end)]


# ------------------------------------------------------------------ oscillators and resonators
def harm_osc(f, amps, nyquist_frac=.45):
    """Band-limited additive oscillator. f: Hz array; amps: array of per-harmonic amplitudes (k = 1..len)."""
    phase = 2 * np.pi * np.cumsum(f) / SR
    out = np.zeros(len(f))
    for k, a in enumerate(amps, start=1):
        if a == 0: continue
        out += a * np.sin(k * phase) * (k * f < SR * nyquist_frac)
    return out


def modal(t, modes, strike=None, brightness=1.0):
    """Damped-partials model of a struck body. modes: [(freq Hz, decay seconds (T60), amplitude)]."""
    out = np.zeros(len(t))
    for f, t60, a in modes:
        out += a * np.sin(2 * np.pi * f * t) * np.exp(-6.91 * t / t60)
    if strike is not None:
        out = out + strike
    return out


def impulse_noise(n, rng, length_ms=2.0):
    """A click: a few samples of noise (the excitation for resonators)."""
    k = max(1, int(length_ms * SR / 1000))
    x = np.zeros(n)
    x[:k] = rng.standard_normal(k) * np.hanning(k + 2)[1:-1]
    return x


# ------------------------------------------------------------------ space
def make_ir(rt60, rng, pre=.008, early=True, bright=1.0):
    n = int(rt60 * 1.15 * SR) + int(pre * SR) + 64
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    lo, mid, hi = lp(noise, 400, 2), bp(noise, 400, 3500), hp(noise, 3500, 2)
    ir = (lo * np.exp(-6.91 * t / (rt60 * 1.35)) + mid * np.exp(-6.91 * t / rt60) +
          hi * bright * np.exp(-6.91 * t / (rt60 * .5)))
    ir[:int(pre * SR)] = 0
    ir *= rise(t - pre, .006)
    if early:
        for _ in range(14):
            at = pre + rng.uniform(.004, .075)
            ir[int(at * SR)] += rng.uniform(.5, 1.4) * rng.choice([-1, 1]) * np.exp(-at * 14) * np.sqrt(np.sum(ir ** 2) / n) * 55
    return ir / np.sqrt(np.sum(ir ** 2))


def reverb(x, rt60=1.0, wet=.25, pre=.008, seed=0, tail=True, bright=1.0, early=True):
    """Convolution reverb on a synthetic room (energy-matched IR: wet=.25 is about -6 dB of wet energy)."""
    ir = make_ir(rt60, rngf(seed + 991), pre, early, bright)
    x = np.asarray(x, dtype=float)
    w = sg.fftconvolve(x, ir)
    n = len(x) + (int(rt60 * 1.1 * SR) if tail else 0)
    dry = np.pad(x, (0, n - len(x)))
    return dry + wet * w[:n] * 1.0


def loopable(render, period_s, periods=4):
    """Render a periodic signal over several periods, return the last one (reverb tails already wrapped round)."""
    full = render(periods)
    n = int(round(period_s * SR))
    return full[(periods - 1) * n:(periods - 1) * n + n]


# ------------------------------------------------------------------ pitch, files
def repitch(x, ratio):
    """Play back faster (ratio > 1: higher and shorter) or slower."""
    fr = Fraction(ratio).limit_denominator(400)
    return sg.resample_poly(x, fr.denominator, fr.numerator)


def load(path, sr=SR):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ac", "1", "-ar", str(sr), "-f", "wav", "-"],
                         check=True, capture_output=True).stdout
    _, x = wavfile.read(io.BytesIO(raw))
    return x.astype(np.float64) / 32768.0


def kenney(rel):
    return load(os.path.join(KENNEY, rel))


def from_onset(x, thresh=.04, pre_ms=3):
    on = int(np.argmax(np.abs(x) > np.abs(x).max() * thresh))
    return x[max(0, on - int(pre_ms * SR / 1000)):]


# ------------------------------------------------------------------ instruments shared by several sounds
def horn_voice(f0, dur, seed, sag=.06, sag_time=.045, attack=.05, release=.14, bright=3800.0, buzz=.55,
               detune=(-6, 5), air=.14, formants=((1150, 2.2, 7), (2300, 2.5, 5), (3700, 2.5, -3)), wobble=.0035,
               onset_noise=.4, harmonics=36):
    """One diaphragm / lip-reed horn: a pulse-like reed through a flared bell.
    Pitch starts flat and snaps up (the diaphragm filling), jitters slightly, and sags when the air is cut."""
    rng = rngf(seed)
    n = int((dur + release + .08) * SR)
    t = np.arange(n) / SR
    off = np.clip(t - dur, 0, None)
    f = f0 * (1 - sag * np.exp(-t / sag_time)) * (1 + wobble * smooth_rand(n, 9, rng)) * (1 - .03 * (1 - np.exp(-off / .05)))
    k = np.arange(1, harmonics + 1)
    out = np.zeros(n)
    for cents in detune:
        fd = f * 2 ** (cents / 1200)
        # reed spectrum: -6 dB/oct-ish, plus extra odd energy for the buzzy "diaphragm" character
        amps = (1.0 / k ** .92) * (1 + buzz * (k % 2)) * np.exp(-(k * f0 / bright) ** 2)
        out += harm_osc(fd, amps)
    # blowing noise: a burst as the diaphragm kicks in, then turbulence that follows the level
    nz = white(n, rng)
    env = rise(t, attack) * np.where(t < dur, 1.0, np.exp(-off / (release * .35)))
    turb = bp(nz, 900, 5200) * (onset_noise * np.exp(-t / .035) + air) * env
    # shimmering amplitude from the reed beating against itself
    out = out * env * (1 + .04 * smooth_rand(n, 38, rng))
    out += turb * (np.abs(out).max() + 1e-9) * .5
    for fc, q, g in formants:
        out = peq(out, fc, q, g)
    return out / (np.abs(out).max() + 1e-9)


def horn_chord(freqs, dur, seed, level=None, **kw):
    voices = [horn_voice(f, dur, seed + i * 13, **kw) for i, f in enumerate(freqs)]
    n = max(len(v) for v in voices)
    out = np.zeros(n)
    for i, v in enumerate(voices):
        out[:len(v)] += v * (level[i] if level else 1.0)
    return out / len(voices)


def brass_note(f0, dur, seed, vel=.8, attack=.04, release=.12, vibrato=.0):
    """A trumpet / trombone-ish note: brightness follows the level (louder = more harmonics), lip jitter, a chiff at the start."""
    rng = rngf(seed)
    n = int((dur + release) * SR)
    t = np.arange(n) / SR
    off = np.clip(t - dur, 0, None)
    env = rise(t, attack) * (.75 + .25 * np.exp(-t / .25)) * np.where(t < dur, 1.0, np.exp(-off / (release * .4)))
    f = f0 * (1 + .004 * smooth_rand(n, 6, rng) + vibrato * np.sin(2 * np.pi * 5.2 * t) * rise(t - .25, .3))
    k = np.arange(1, 28)
    bright_env = 900 + (900 + 5200 * vel) * env
    out = harm_osc(f, 1.0 / k ** .85)
    out = svf_sweep(out, np.minimum(bright_env, SR * .4), q=1.15)
    chiff = bp(white(n, rng), 1500, 5500) * np.exp(-t / .03) * .25
    out = out * env + chiff
    out = peq(out, 1200, 1.5, 4)
    return out / (np.abs(out).max() + 1e-9)


def finalize(x, peak=.85, out=.03, inn=.002, hp_hz=25):
    """Peak-normalise with a rumble filter and short fades (hp_hz=0 / fades 0 leave a loop untouched)."""
    x = np.asarray(x, dtype=float)
    x = x - np.mean(x[:max(8, len(x) // 50)]) * 0  # (kept explicit: no DC removal by mean, the high-pass handles it)
    if hp_hz: x = hp(x, hp_hz, 2)
    if out or inn: x = fade(x, out, inn)
    m = np.abs(x).max()
    return x / m * peak if m > 0 else x


def write_wav(path, x, sr=SR):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    wavfile.write(path, sr, (np.clip(x, -1, 1) * 32767).astype(np.int16))


def write_cue(name, x, peak=.85, folder=None, out=.03, inn=.002, report=True, max_seconds=None, hp_hz=25):
    x = np.asarray(x, dtype=float)
    if max_seconds is not None and len(x) > int(max_seconds * SR):
        x = x[:int(max_seconds * SR)]
        out = max(out, .25)          # a long tail cut by the length cap still has to end smoothly
    x = finalize(x, peak, out, inn, hp_hz)
    write_wav(os.path.join(folder or SFX, name + ".wav"), x)
    if report: print("%-24s %5.2fs  peak %.2f  rms %5.1f dB" % (name, len(x) / SR, np.abs(x).max(), 20 * np.log10(np.sqrt(np.mean(x ** 2)) + 1e-9)))
    return x


def write_stereo(path, left, right, peak=.85):
    n = max(len(left), len(right))
    L, R = pad(left, n), pad(right, n)
    m = max(np.abs(L).max(), np.abs(R).max())
    L, R = L / m * peak, R / m * peak
    os.makedirs(os.path.dirname(path), exist_ok=True)
    wavfile.write(path, SR, (np.clip(np.stack([L, R], axis=1), -1, 1) * 32767).astype(np.int16))


# ------------------------------------------------------------------ review helpers (no ears needed: numbers + a picture)
_JET = [(0, 0, 0), (20, 10, 60), (60, 20, 120), (130, 30, 130), (200, 60, 90), (240, 130, 40), (255, 210, 80), (255, 255, 220)]


def spectrogram_png(x, path, width=560, height=170, max_hz=12000):
    """Tiny log-magnitude spectrogram so a sound can be eyeballed without playing it."""
    from PIL import Image
    nper = 1024
    f, tt, S = sg.spectrogram(x, SR, nperseg=nper, noverlap=nper - max(32, len(x) // width), window="hann")
    S = 10 * np.log10(S + 1e-12)
    keep = f <= max_hz
    S = S[keep][::-1]
    S = np.clip((S - (S.max() - 80)) / 80, 0, 1)
    idx = S * (len(_JET) - 1)
    lo = np.floor(idx).astype(int); hi = np.minimum(lo + 1, len(_JET) - 1); fr = (idx - lo)[..., None]
    pal = np.array(_JET, dtype=float)
    img = (pal[lo] * (1 - fr) + pal[hi] * fr).astype(np.uint8)
    Image.fromarray(img).resize((width, height), Image.BILINEAR).save(path)


def report(name, x):
    rms = np.sqrt(np.mean(x ** 2)) + 1e-12
    spec = np.abs(np.fft.rfft(x * np.hanning(len(x))))
    fr = np.fft.rfftfreq(len(x), 1 / SR)
    centroid = (spec * fr).sum() / (spec.sum() + 1e-12)
    return "%-22s %5.2fs peak %.2f rms %6.1f dB crest %4.1f dB centroid %5.0f Hz dc %.4f" % (
        name, len(x) / SR, np.abs(x).max(), 20 * np.log10(rms), 20 * np.log10(np.abs(x).max() / rms), centroid, np.mean(x))
