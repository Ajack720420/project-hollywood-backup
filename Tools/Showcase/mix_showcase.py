"""Soundtrack for a showcase take: the game's own ambience, chase music and recorded SFX placed on the events the
recording logged (events.csv: time,type,loud), plus a few synthesized hits for title cards and freeze shots.
usage: python mix_showcase.py <take dir> <video seconds>
"""
import csv, glob, os, random, sys
import numpy as np
from scipy.io import wavfile
from scipy.signal import resample_poly

AUDIO = r'C:/Users/aubre/Downloads/ProjectHollywood (1)/ProjectHollywoodUnity/Assets/_Project/Resources/Audio'
SR = 44100
take, seconds = sys.argv[1], float(sys.argv[2])
rng = random.Random(7)


def load(path):
    rate, data = wavfile.read(path)
    if data.dtype == np.int16: data = data.astype(np.float32) / 32768.0
    elif data.dtype == np.int32: data = data.astype(np.float32) / 2147483648.0
    elif data.dtype == np.uint8: data = (data.astype(np.float32) - 128) / 128.0
    else: data = data.astype(np.float32)
    if data.ndim == 1: data = np.stack([data, data], axis=1)
    if rate != SR:
        g = np.gcd(rate, SR)
        data = np.stack([resample_poly(data[:, c], SR // g, rate // g) for c in range(2)], axis=1).astype(np.float32)
    return data


def bank(name):
    files = sorted(glob.glob(os.path.join(AUDIO, 'Sfx', name + '_*.wav')))
    return [load(f) for f in files]


def db(x): return 10 ** (x / 20)


n = int(seconds * SR) + SR
mix = np.zeros((n, 2), np.float32)
music = np.zeros((n, 2), np.float32)


def place(buf, clip, t, gain, pan=0.0):
    i = int(t * SR)
    if i >= len(buf) or i < 0: return
    seg = clip[: len(buf) - i] * gain
    seg = seg * np.array([1 - max(0, pan), 1 + min(0, pan)], np.float32)
    buf[i:i + len(seg)] += seg


def loop(clip, start, end, gain, fade_in=.6, fade_out=1.5):
    a, b = int(start * SR), min(n, int(end * SR))
    if b <= a: return
    reps = int(np.ceil((b - a) / len(clip))) + 1
    seg = np.tile(clip, (reps, 1))[: b - a] * gain
    env = np.ones(b - a, np.float32)
    fi, fo = min(len(env), int(fade_in * SR)), min(len(env), int(fade_out * SR))
    if fi: env[:fi] = np.linspace(0, 1, fi)
    if fo: env[-fo:] *= np.linspace(1, 0, fo)
    music[a:b] += seg * env[:, None]


def synth_boom(dur=2.2):
    t = np.arange(int(dur * SR)) / SR
    f = 55 * np.exp(-t * 1.2) + 28
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 2.2)
    noise = np.random.default_rng(3).standard_normal(len(t)) * np.exp(-t * 18) * .25
    s = (body + noise).astype(np.float32) * .9
    return np.stack([s, s], axis=1)


def synth_zap(dur=.55):
    t = np.arange(int(dur * SR)) / SR
    f = 2400 * np.exp(-t * 6) + 300
    s = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 5) * .45
    s += np.random.default_rng(5).standard_normal(len(t)) * np.exp(-t * 9) * .12
    s = s.astype(np.float32)
    return np.stack([s, s * .9], axis=1)


def synth_whoosh(dur=.5):
    t = np.arange(int(dur * SR)) / SR
    noise = np.random.default_rng(9).standard_normal(len(t)).astype(np.float32)
    env = np.sin(np.pi * t / dur) ** 2
    lp = np.convolve(noise, np.ones(24) / 24, mode='same')
    s = (lp * env * .7).astype(np.float32)
    return np.stack([s, s], axis=1)


sfx = {name: bank(name) for name in ['MeleeHit', 'MeleeSwing', 'PlayerEliminated', 'BatStunHit', 'HideEnterExit', 'DoorToggle', 'DoorClose',
                                     'BabyOilSplash', 'BabyOilThrow', 'ItemPickup', 'UiClick']}
chase_loop = load(os.path.join(AUDIO, 'Music', 'ChaseLoop.wav'))
stinger = load(os.path.join(AUDIO, 'Music', 'ChaseStinger.wav'))
escape = load(os.path.join(AUDIO, 'Music', 'ChaseEscape.wav'))
party_loop = load(os.path.join(AUDIO, 'Music', 'PartyLoop.wav'))
wind = load(os.path.join(AUDIO, 'Ambience', 'NeighborhoodWind.wav'))
insects = load(os.path.join(AUDIO, 'Ambience', 'WoodlandInsects.wav'))
boom, zap, whoosh = synth_boom(), synth_zap(), synth_whoosh()

events = []
with open(os.path.join(take, 'events.csv'), newline='') as f:
    for row in csv.reader(f):
        if len(row) >= 3: events.append((float(row[0]), row[1], row[2] == '1'))
events.sort()

# Ambience under everything.
reps = int(np.ceil(n / len(wind))) + 1
mix += np.tile(wind, (reps, 1))[:n] * db(-21)
reps = int(np.ceil(n / len(insects))) + 1
mix += np.tile(insects, (reps, 1))[:n] * db(-30)

# Chase music between chase_on and chase_off.
on = None
match_start = next((t for t, e, _ in events if e == 'matchstart'), 0.0)
end_card = next((t for t, e, _ in events if e.startswith('end_')), seconds)
for t, e, loud in events:
    if e == 'chase_on' and on is None: on = t
    elif e == 'chase_off' and on is not None:
        loop(chase_loop, on, t + 1.2, db(-9)); on = None
if on is not None: loop(chase_loop, on, end_card, db(-9))
# The club's party music between party_on and party_off (episodes).
pon = None
for t, e, loud in events:
    if e == 'party_on' and pon is None: pon = t
    elif e == 'party_off' and pon is not None: loop(party_loop, pon, t + 1.0, db(-10)); pon = None
if pon is not None: loop(party_loop, pon, end_card, db(-10))

ONE = {'hit': ('MeleeHit', 0), 'swing': ('MeleeSwing', -5), 'elim': ('PlayerEliminated', 0), 'batstun': ('BatStunHit', 0),
       'hide': ('HideEnterExit', -3), 'door': ('DoorToggle', -6), 'doorclose': ('DoorClose', -6), 'oilsplash': ('BabyOilSplash', -2),
       'oilshot': ('BabyOilThrow', -3), 'pickup': ('ItemPickup', -6)}
for t, e, loud in events:
    quiet = 0 if loud else -13
    pan = rng.uniform(-.25, .25)
    if e in ONE:
        name, gain = ONE[e]; clips = sfx[name]
        if clips: place(mix, rng.choice(clips), t, db(gain + quiet), pan)
    elif e == 'stinger': place(music, stinger, t, db(-5 + quiet))
    elif e == 'escape': place(music, escape, t, db(-3)); place(mix, sfx['ItemPickup'][0], t, db(-4))
    elif e in ('freeze', 'freezeshot'): place(mix, zap, t, db(-4 + quiet), pan)
    elif e == 'title': place(mix, boom, t + .1, db(-2)); place(music, stinger, t + .2, db(-6))
    elif e == 'title2': place(mix, boom, t, db(-4)); place(mix, whoosh, t, db(-8))
    elif e == 'card': place(mix, whoosh, t, db(-10)); place(mix, sfx['UiClick'][0], t + .05, db(-12))
    elif e == 'diddycard': place(mix, boom, t, db(-3)); place(music, stinger, t + .05, db(-4))
    elif e == 'matchstart': place(music, stinger, t, db(-8))
    elif e == 'end_diddy': place(mix, boom, t, db(-1)); place(music, stinger, t + .1, db(-3))
    elif e == 'end_guests': place(music, escape, t, db(-2)); place(mix, boom, t, db(-5))

# Duck the ambience a touch under the music, then a soft limiter and peak normalise.
out = mix + music
out = np.tanh(out * 1.2) / np.tanh(1.2)
peak = np.abs(out).max() or 1
out = out / peak * db(-1)
out = out[: int(seconds * SR)]
fade = int(1.5 * SR); out[-fade:] *= np.linspace(1, 0, fade)[:, None]
wavfile.write(os.path.join(take, 'soundtrack.wav'), SR, (out * 32767).astype(np.int16))
print(f'soundtrack: {len(out) / SR:.1f} s, {len(events)} events, chase music placed, peak normalised')
