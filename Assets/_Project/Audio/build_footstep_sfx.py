# Regenerates the surface footsteps in Resources/Audio/Footsteps from Kenney's CC0 Impact Sounds as curated in
# the mix engine library. Each surface gets five takes named "<Surface>_<n>.wav" (Wood, Concrete, Grass, Carpet).
# Carpet has no Kenney recording, so it is the wood takes low-passed into a muffled thump.
# Needs numpy, scipy and ffmpeg on PATH. Usage: python build_footstep_sfx.py   (set MIX_AUDIO if the library moved)
import os, subprocess, io, warnings
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt

LIB = os.environ.get("MIX_AUDIO", r"C:/Users/aubre/Downloads/mix engine/public/assets/audio")
IMPACT = os.path.join(LIB, "presets", "kenney", "impact")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Footsteps")
SR = 44100
warnings.filterwarnings("ignore")  # ffmpeg pipes a streaming WAV header; scipy warns but reads it fine

def load(name):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(IMPACT, name + ".ogg"), "-ac", "1", "-ar", str(SR), "-f", "wav", "-"],
                         check=True, capture_output=True).stdout
    sr, x = wavfile.read(io.BytesIO(raw))
    return x.astype(np.float64) / 32768.0

def shape(x, peak, max_seconds, fade):
    on = int(np.argmax(np.abs(x) > np.abs(x).max() * .04))
    x = x[max(0, on - int(.003 * SR)):][:int(max_seconds * SR)].copy()
    n = min(len(x), int(fade * SR)); x[-n:] *= np.cos(np.linspace(0, np.pi / 2, n)) ** 2
    x -= x.mean()
    return x / np.abs(x).max() * peak

def write(name, x):
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))
    print("%-12s %.2fs  rms60 %.3f" % (name, len(x) / SR, np.sqrt(np.mean(x[:int(.06 * SR)] ** 2))))

# Peaks are set per surface; the RMS of the first 60 ms is printed so the surfaces can be compared.
for surface, source, peak in (("Wood", "wood", .48), ("Concrete", "concrete", .8), ("Grass", "grass", .75)):
    for i in range(5): write("%s_%d" % (surface, i), shape(load("footstep_%s_%03d" % (source, i)), peak, .42, .09))

lowpass = butter(4, 700, "low", fs=SR, output="sos")
for i in range(5):
    x = sosfilt(lowpass, load("footstep_wood_%03d" % i))
    write("Carpet_%d" % i, shape(x, .38, .32, .1))
