# Regenerates the interaction one-shots (doors, hiding, pickups, menu clicks) in Resources/Audio/Sfx from
# Kenney's CC0 packs as curated in the mix engine library. Needs numpy, scipy and ffmpeg on PATH.
# Usage: python build_world_sfx.py   (set MIX_AUDIO to the library's audio folder if it moved)
import os, subprocess, io, warnings
import numpy as np
from scipy.io import wavfile

LIB = os.environ.get("MIX_AUDIO", r"C:/Users/aubre/Downloads/mix engine/public/assets/audio")
KENNEY = os.path.join(LIB, "presets", "kenney")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Resources", "Audio", "Sfx")
SR = 44100
warnings.filterwarnings("ignore")  # ffmpeg pipes a streaming WAV header; scipy warns but reads it fine

def load(rel):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(KENNEY, rel), "-ac", "1", "-ar", str(SR), "-f", "wav", "-"],
                         check=True, capture_output=True).stdout
    sr, x = wavfile.read(io.BytesIO(raw))
    return x.astype(np.float64) / 32768.0

def make(name, rel, peak, max_seconds, fade=.08):
    x = load(rel)
    on = int(np.argmax(np.abs(x) > np.abs(x).max() * .03))
    x = x[max(0, on - int(.004 * SR)):][:int(max_seconds * SR)].copy()
    n = min(len(x), int(fade * SR)); x[-n:] *= np.cos(np.linspace(0, np.pi / 2, n)) ** 2
    x = x / np.abs(x).max() * peak
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))
    print("%-16s %.2fs" % (name, len(x) / SR))

for i, f in enumerate(["doorOpen_1", "doorOpen_2"]): make("DoorToggle_%d" % i, "rpg/%s.ogg" % f, .6, 1.0, .25)
for i, f in enumerate(["doorClose_1", "doorClose_2", "doorClose_3"]): make("DoorClose_%d" % i, "rpg/%s.ogg" % f, .6, .7, .15)
for i, f in enumerate(["cloth1", "cloth2", "cloth3"]): make("HideEnterExit_%d" % i, "rpg/%s.ogg" % f, .5, .5, .12)
for i, f in enumerate(["metalClick", "handleCoins2", "metalLatch"]): make("ItemPickup_%d" % i, "rpg/%s.ogg" % f, .5, .4, .1)
for i, f in enumerate(["click_001", "select_001", "select_002", "select_003"]): make("UiClick_%d" % i, "interface/%s.ogg" % f, .45, .15, .02)
# Flashlight thumb switch: the two warmest short Kenney UI switches (measured; the bright ones read as menu ticks).
for i, f in enumerate(["switch11", "switch21"]): make("FlashlightClick_%d" % i, "ui/%s.ogg" % f, .5, .12, .02)
