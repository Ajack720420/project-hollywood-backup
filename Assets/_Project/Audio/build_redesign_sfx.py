# The 2026-11-04 sound redesign: replaces every beep, blip and cartoon sweep with grounded sounds that fit a dark party-thriller
# (a moonlit estate, a hunter, a guest list that is running out of time). Original synthesis built on sfx_dsp.py, with a few
# real CC0 recordings layered in for transients (Kenney impacts / cloth / latches, the Free Firearm library).
#
#   python build_redesign_sfx.py            builds everything
#   python build_redesign_sfx.py horns pings  builds only the named groups (see GROUPS at the bottom)
#   python build_redesign_sfx.py --preview <dir>   also writes a spectrogram PNG per cue (to eyeball a result without playing it)
#
# Output: Resources/Audio/Sfx/<SoundCue>_<n>.wav (AudioManager picks the files up by name), plus Resources/Audio/{Vehicles,Train,Guns}.
# Supersedes build_cue_sfx.py (RoundHorn, CountdownBeep, HealUse, AbilityActivate, Leak, Shred, CameraFlash, Explosion).
import os
import sys

import numpy as np

import sfx_dsp as d
from sfx_dsp import (SR, t_of, rngf, white, pink, lp, hp, bp, peq, reson, sat, rise, expdec, mix_at, pad, reverb, modal,
                     smooth_rand, svf_sweep, gate, repitch, write_cue, harm_osc, horn_chord, horn_voice, brass_note, db)

PREVIEW = None
BUILT = {}


def emit(name, x, peak=.85, folder=None, out=.03, inn=.002, max_seconds=2.95, hp_hz=25):
    """Writes one cue. Sfx files are capped just under 3 s (CombatPresentationTests' limit); other folders pass None."""
    x = d.trim_tail(x)
    y = write_cue(name, x, peak, folder, out, inn, max_seconds=max_seconds, hp_hz=hp_hz)
    BUILT[name] = y
    if PREVIEW:
        os.makedirs(PREVIEW, exist_ok=True)
        d.spectrogram_png(y, os.path.join(PREVIEW, name + ".png"))
    return y


# =====================================================================================================================
# HORNS
# =====================================================================================================================
def round_horn():
    """RoundHorn: the match signal. A big diesel air horn chord, outdoors: flat-then-snap onset, detuned bells, slap off the
    house fronts and a long tail. Two takes: the major-third chord and a lower, darker ship's-horn cluster."""
    takes = [((196.0, 246.9, 311.1, 370.0), 1.15, .05), ((130.8, 164.8, 196.0, 261.6), 1.35, .06)]
    for i, (chord, dur, sag) in enumerate(takes):
        x = horn_chord(chord, dur, 100 + i * 31, sag=sag, attack=.06, release=.22, bright=3000 - 500 * i, buzz=.5,
                       detune=(-7, 6), air=.1, level=[1, .9, .8, .65])
        # the horn is a pressure wave first: a felt thump on the hit
        t = t_of(.35)
        thump = np.sin(2 * np.pi * np.cumsum(70 - 30 * (1 - np.exp(-t / .08))) / SR) * expdec(t, .09) * rise(t, .004)
        x = mix_at(x, thump, 0, .5)
        x = sat(x * 1.5, 1.0) * .8
        x = reverb(x, rt60=1.3, wet=.32, pre=.022, seed=3 + i)
        emit("RoundHorn_%d" % i, x, .68, out=.25)


def air_horn():
    """AirHorn: the DJ's canned-air horn. Two plastic trumpets a minor third apart, harsher and higher than the match horn,
    with the compressor hiss at the start and a ragged cut-off. Take 1 is the stutter (two short stabs and a long one)."""
    f1, f2 = 440.0, 523.0
    def blast(dur, seed):
        return horn_chord((f1, f2, f1 * 2.003), dur, seed, sag=.1, sag_time=.03, attack=.025, release=.07, bright=5200, buzz=.9,
                          detune=(-9, 8), air=.22, onset_noise=.9, wobble=.006, level=[1, .85, .25],
                          formants=((1400, 2.0, 6), (2800, 2.0, 5), (4200, 2.0, 1)))
    a = blast(.78, 7)
    b = np.zeros(int(1.6 * SR))
    for at, dur, seed in ((0, .14, 11), (.2, .14, 12), (.42, .62, 13)):
        b = mix_at(b, blast(dur, seed), at)
    for i, x in enumerate((a, b)):
        x = sat(x * 1.8, 1.2) * .8
        x = reverb(x, rt60=.9, wet=.22, pre=.012, seed=21 + i)
        emit("AirHorn_%d" % i, x, .74, out=.12)


def car_horn():
    """The hangout cars: a pair of electric horns (about a major third apart), reed buzz, no sustain wobble. Folder: Vehicles."""
    f1, f2 = 415.0, 523.0
    parts = []
    for f, s in ((f1, 41), (f2, 42)):
        parts.append(horn_voice(f, .5, s, sag=.03, sag_time=.012, attack=.012, release=.05, bright=6000, buzz=1.1, detune=(-2, 2),
                                air=.04, onset_noise=.25, wobble=.0008,
                                formants=((900, 2.0, 5), (2200, 2.2, 6), (3600, 2.0, 2))))
    n = max(len(p) for p in parts)
    x = sum(pad(p, n) for p in parts)
    x = sat(x * 1.6, 1.0)
    x = reverb(x, rt60=.5, wet=.16, pre=.01, seed=5)
    emit("CarHorn", x, .85, os.path.join(d.RES, "Vehicles"), out=.05, max_seconds=None)


def train_horn():
    """The D train: a two-chime subway horn, lower and softer-edged than an air horn, held longer. Folder: Train."""
    x = horn_chord((233.1, 311.1), 1.0, 77, sag=.05, attack=.07, release=.25, bright=2600, buzz=.35, detune=(-5, 4), air=.12,
                   level=[1, .9], formants=((700, 2, 6), (1500, 2, 4), (2600, 2, 0)))
    x = sat(x * 1.3, 1.0)
    x = reverb(x, rt60=2.2, wet=.4, pre=.03, seed=9)   # a tunnel
    emit("TrainHorn", x, .85, os.path.join(d.RES, "Train"), out=.2, max_seconds=None)


# =====================================================================================================================
# helpers for the power / pickup / foley sounds
# =====================================================================================================================
def sub_drop(t, f_start, f_end, pitch_tau, amp_tau, attack=.004):
    """A felt low thump: a sine whose pitch falls fast (a kick drum's body, a door slam's air)."""
    f = f_end + (f_start - f_end) * np.exp(-t / pitch_tau)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * expdec(t, amp_tau) * rise(t, attack)


def metal_click(rng, dur=.12, base=2300.0, hard=1.0, t60=.05):
    """A latch / switch / can tab: a noise tick exciting four inharmonic metal modes."""
    t = t_of(dur)
    ex = hp(white(len(t), rng), 1500) * expdec(t, .0025) * hard
    modes = [(base * r, t60 * k, a) for r, k, a in ((1.0, 1.0, 1.0), (1.77, .8, .55), (2.9, .6, .35), (4.4, .4, .2))]
    return ex * .8 + modal(t, modes) * .35 * rise(t, .0005)


def wood_knock(rng, dur=.2, base=210.0, hard=1.0, t60=.09):
    t = t_of(dur)
    ex = lp(white(len(t), rng), 2500) * expdec(t, .004) * hard
    modes = [(base, t60, 1.0), (base * 2.3, t60 * .7, .5), (base * 4.1, t60 * .5, .3), (base * 6.2, t60 * .35, .15)]
    return ex * .5 + modal(t, modes) * .6 * rise(t, .0007)


def breath(rng, dur, lo=300, hi=3500, peak_at=.4):
    t = t_of(dur)
    env = np.sin(np.pi * np.clip(t / dur, 0, 1) ** (np.log(.5) / np.log(max(peak_at, .05)))) ** 1.3
    return bp(white(len(t), rng), lo, hi) * env


def kenney_hit(rel, gain=1.0, lowpass=None, ratio=1.0):
    x = d.from_onset(d.kenney(rel))
    if ratio != 1.0: x = repitch(x, ratio)
    if lowpass: x = lp(x, lowpass, 2)
    return x / (np.abs(x).max() + 1e-9) * gain


# =====================================================================================================================
# POWER-UPS
# =====================================================================================================================
def ability_activate():
    """AbilityActivate (now the generic 'a power takes hold' cue: party-event fallback, YN arsenal): a breath in, then a low
    felt hit with a dull bell of metal under it. Cinematic, no pitched sweep."""
    for i, ratio in enumerate((1.0, .88)):
        rng = rngf(400 + i); t = t_of(1.5)
        inhale = svf_sweep(white(len(t), rng), np.linspace(500, 3200, len(t)), q=1.4, mode="band")
        inhale *= rise(t, .38) * gate(t, 0, .42) * .55
        thump = sub_drop(t_of(1.0), 118 * ratio, 38 * ratio, .09, .22) * 1.3
        punch = lp(white(int(.3 * SR), rng), 520) * expdec(t_of(.3), .035)
        bell = modal(t_of(1.2), [(190 * ratio, .9, 1), (452 * ratio, .6, .5), (716 * ratio, .45, .3), (1330 * ratio, .25, .12)]) * rise(t_of(1.2), .002)
        x = inhale
        x = mix_at(x, thump, .4); x = mix_at(x, punch, .4, .8); x = mix_at(x, bell, .4, .32)
        x = reverb(sat(x * 1.2, 1.0), rt60=1.2, wet=.28, pre=.015, seed=40 + i)
        emit("AbilityActivate_%d" % i, x, .86, out=.35)


def cloak_on():
    """CloakOn: the shades go on and the world goes quiet. A reversed room bloom swells into a soft cloth hit and a
    pressure drop; a dusting of air on top. Nothing pitched."""
    for i in range(2):
        rng = rngf(500 + i)
        puff = bp(white(int(.1 * SR), rng), 500, 6500) * expdec(t_of(.1), .025)
        bloom = reverb(puff, rt60=1.1, wet=2.5, seed=50 + i)[::-1]
        bloom = bloom[-int(.62 * SR):] * rise(t_of(.62), .5)
        cloth = kenney_hit("rpg/cloth%d.ogg" % (1 + i), .55, 6500)
        t = t_of(.9)
        drop = sub_drop(t, 96, 34, .22, .3, .02) * .9
        dust = hp(white(len(t), rng), 5200) * rise(t, .1) * expdec(t, .35) * (1 + .5 * np.sin(2 * np.pi * 13 * t)) * .05
        x = mix_at(np.zeros(1), bloom, 0, .9)
        x = mix_at(x, cloth, .5, .8); x = mix_at(x, drop, .55, .8); x = mix_at(x, dust, .5)
        emit("CloakOn_%d" % i, reverb(x, rt60=.7, wet=.15, seed=55 + i), .8, out=.2)


def cloak_off():
    """CloakOff: the pressure releases. A short air pop, cloth flutter, the dusting of high air falling away."""
    for i in range(2):
        rng = rngf(520 + i); t = t_of(.6)
        pop = lp(white(len(t), rng), 900) * expdec(t, .05) * rise(t, .002) * 1.2
        flutter = kenney_hit("rpg/cloth%d.ogg" % (3 + i), .5, 7000)
        air = bp(white(len(t), rng), 2500, 9000) * expdec(t, .12) * .25
        x = pop + air
        x = mix_at(x, flutter, .02, .7)
        x = mix_at(x, sub_drop(t_of(.3), 70, 40, .05, .1) * .6, 0)
        emit("CloakOff_%d" % i, reverb(x, rt60=.5, wet=.12, seed=60 + i), .8, out=.15)


def sniff(rng, dur=.13, tone=2600):
    t = t_of(dur)
    env = np.sin(np.pi * np.clip(t / dur, 0, 1) ** .55) ** 1.2
    x = bp(white(len(t), rng), 900, 7800) * env
    return reson(x, tone, 1.6) * .8 + x * .3


def heart_pair(rng, f=56, strength=1.0, gap=.115):
    t = t_of(.32)
    lub = (sub_drop(t, f * 1.6, f, .018, .05) + lp(white(len(t), rng), 190) * expdec(t, .02) * .6) * strength
    dub = (sub_drop(t, f * 1.9, f * 1.05, .014, .04) + lp(white(len(t), rng), 230) * expdec(t, .015) * .45) * strength * .6
    return mix_at(lub.copy(), dub, gap)


def pink_rush():
    """PinkRush (pink cocaine): two hard sniffs, then the heart takes off: thumps that speed up under a rising rush of air,
    and a thin ring in the ears. 'Realism' here is the body, not a power-up jingle."""
    for i in range(2):
        rng = rngf(600 + i)
        x = np.zeros(int(2.0 * SR))
        x = mix_at(x, sniff(rng, .12 + .02 * i, 2400 + 300 * i), 0, 1.0)
        x = mix_at(x, sniff(rng, .15, 3000), .17, 1.15)
        beat_times = [.36, .74, 1.05, 1.31, 1.52, 1.7]
        for k, bt in enumerate(beat_times):
            x = mix_at(x, heart_pair(rng, 54 + 2 * k, 1.0 + .05 * k, .105 - .006 * k), bt, 1.1)
        t = t_of(1.9)
        rush = svf_sweep(white(len(t), rng), 300 + 4200 * (t / 1.9) ** 1.6, q=1.1, mode="band") * (t / 1.9) ** 1.4 * rise(t, .3) * expdec(np.clip(t - 1.5, 0, None), .25)
        x = mix_at(x, rush, .3, .5)
        ring = np.sin(2 * np.pi * 7400 * t) * rise(t - .35, .2) * expdec(np.clip(t - .8, 0, None), .6) * (t > .35) * .02
        x = mix_at(x, ring, .3)
        emit("PinkRush_%d" % i, reverb(x, rt60=.45, wet=.14, seed=66 + i), .86, out=.3)


def energy_drink():
    """EnergyDrink: the can tab cracks, the carbonation hisses and pops, then three gulps and an 'ahh' of breath."""
    for i in range(2):
        rng = rngf(700 + i)
        x = np.zeros(int(2.8 * SR))
        x = mix_at(x, metal_click(rng, .15, 2100 + 160 * i, 1.0, .06), 0, 1.0)
        pss = hp(white(int(.5 * SR), rng), 2800) * np.exp(-t_of(.5) / .16) * rise(t_of(.5), .004)
        x = mix_at(x, pss, .015, .75)
        # fizz: dense bubbles (short resonant pops) over a hiss that thins out
        fz = t_of(1.8)
        hiss = bp(white(len(fz), rng), 3500, 11000) * np.exp(-fz / .75) * .22
        x = mix_at(x, hiss, .04)
        density = 900 * np.exp(-fz / .9)
        hits = (rng.random(len(fz)) < density / SR)
        bubbles = np.zeros(len(fz))
        for idx in np.nonzero(hits)[0]:
            n = int(.012 * SR); f0 = rng.uniform(1800, 5200)
            tt = np.arange(n) / SR
            seg = np.sin(2 * np.pi * f0 * tt) * np.exp(-tt / .003) * rng.uniform(.2, 1.0)
            end = min(len(fz), idx + n); bubbles[idx:end] += seg[:end - idx]
        x = mix_at(x, bubbles, .05, .35)
        # gulps: a throat's resonance sliding down, three of them, a little slower each time
        for k, at in enumerate((.95, 1.32, 1.74)):
            gt = t_of(.12); f = 520 - 230 * (gt / .12)
            ph = np.cumsum(f) / SR
            g = reson(white(len(gt), rng) * .5 + np.sin(2 * np.pi * ph) * 1.0, 380, 3.5) * np.sin(np.pi * gt / .12) ** 1.5
            x = mix_at(x, lp(g, 1400), at, .8)
        x = mix_at(x, breath(rng, .5, 350, 3200, .3) * .45, 2.05)
        emit("EnergyDrink_%d" % i, reverb(x, rt60=.35, wet=.1, seed=72 + i), .85, out=.25)


def power_case_open():
    """PowerCaseOpen: a hard case: two latches, the lid creaking up, foam-and-air as the contents are revealed, a deep swell
    underneath that says it matters."""
    for i in range(2):
        rng = rngf(800 + i)
        x = np.zeros(int(2.4 * SR))
        x = mix_at(x, metal_click(rng, .16, 1800 + 120 * i, 1.2, .07), 0, 1.0)
        x = mix_at(x, metal_click(rng, .16, 2250 - 100 * i, 1.0, .06), .13, .9)
        creak = kenney_hit("rpg/creak%d.ogg" % (1 + i), .5, 5500)
        x = mix_at(x, creak[:int(1.0 * SR)], .26, .55)
        t = t_of(1.8)
        air = lp(white(len(t), rng), 1800) * rise(t, .5) * expdec(np.clip(t - .7, 0, None), .4) * .25
        x = mix_at(x, air, .4)
        swell = np.sin(2 * np.pi * np.cumsum(46 + 10 * rise(t, 1.2)) / SR) * rise(t, .9) * expdec(np.clip(t - .9, 0, None), .5)
        swell += .4 * np.sin(2 * np.pi * np.cumsum(69 + 14 * rise(t, 1.2)) / SR) * rise(t, 1.0) * expdec(np.clip(t - .9, 0, None), .4)
        x = mix_at(x, swell, .3, .85)
        x = mix_at(x, kenney_hit("impact/impactMetal_medium_00%d.ogg" % (2 + i), .5, 3500), .02, .35)
        emit("PowerCaseOpen_%d" % i, reverb(x, rt60=.9, wet=.18, seed=80 + i), .86, out=.4)


def switch_engage():
    """SwitchEngage: time stretches. A heavy clunk, a sucking low-pass sweep and a deep drop, with a clock that ticks slower
    and slower under it."""
    for i in range(2):
        rng = rngf(900 + i)
        x = np.zeros(int(2.1 * SR))
        clunk = modal(t_of(.4), [(150, .35, 1), (370, .25, .6), (810, .18, .4), (1620, .12, .2)]) * rise(t_of(.4), .001)
        clunk += lp(white(int(.4 * SR), rng), 900) * expdec(t_of(.4), .01)
        x = mix_at(x, clunk, 0, .9)
        t = t_of(1.6)
        suck = svf_sweep(white(len(t), rng), 7500 * np.exp(-t / .35) + 140, q=1.6, mode="low") * rise(t, .01) * expdec(t, .45)
        x = mix_at(x, suck, .03, .8)
        x = mix_at(x, sub_drop(t, 128 - 14 * i, 27, .45, .6, .01) * 1.1, .02)
        gaps = np.cumsum([0, .17, .21, .27, .35, .46])
        for k, g in enumerate(gaps):
            x = mix_at(x, metal_click(rng, .1, 3300 - 280 * k, .8, .04) * 1.0, .3 + g, .5 * (.85 ** k))
        emit("SwitchEngage_%d" % i, reverb(x, rt60=1.1, wet=.26, seed=90 + i), .86, out=.4)


def monitors_on():
    """MonitorsOn: the security station wakes: two relay clacks, a transformer thunk, mains hum and a fan spinning up."""
    for i in range(2):
        rng = rngf(1000 + i)
        x = np.zeros(int(1.6 * SR))
        for k, at in enumerate((0, .09)):
            x = mix_at(x, wood_knock(rng, .12, 330 + 90 * k, 1.0, .03), at, .9)
            x = mix_at(x, metal_click(rng, .1, 3100, .6, .03), at, .6)
        t = t_of(1.4)
        hum = sum(np.sin(2 * np.pi * 60 * h * t + h) / h ** 1.1 for h in range(1, 9)) * rise(t, .03) * expdec(np.clip(t - .25, 0, None), .55)
        x = mix_at(x, lp(hum, 900) * .3, .12)
        thunk = sub_drop(t_of(.25), 90, 50, .03, .09) * 1.1
        x = mix_at(x, thunk, .14, .8)
        fan = bp(white(len(t), rng), 250, 2600) * rise(t, .7) * expdec(np.clip(t - .8, 0, None), .4) * .09
        x = mix_at(x, fan, .2)
        x = mix_at(x, np.sin(2 * np.pi * 6200 * t_of(1.0)) * rise(t_of(1.0), .1) * expdec(t_of(1.0), .35) * .012, .2)
        emit("MonitorsOn_%d" % i, reverb(x, rt60=.4, wet=.12, seed=96 + i), .84, out=.25)


def helmet_equip():
    """HelmetEquip: hard shell, foam, buckle."""
    for i in range(2):
        rng = rngf(1100 + i)
        x = np.zeros(int(.8 * SR))
        shell = modal(t_of(.3), [(520 + 40 * i, .09, 1), (1250, .07, .6), (2300, .05, .35), (3700, .03, .15)]) * rise(t_of(.3), .0006)
        x = mix_at(x, shell + lp(white(int(.3 * SR), rng), 2800) * expdec(t_of(.3), .005) * .8, 0, .9)
        x = mix_at(x, lp(white(int(.25 * SR), rng), 420) * expdec(t_of(.25), .045) * 1.4, .01, .8)
        x = mix_at(x, sub_drop(t_of(.2), 110, 60, .03, .07) * .6, .0)
        x = mix_at(x, kenney_hit("rpg/metalLatch.ogg", .55, 6500), .17 + .02 * i, .7)
        emit("HelmetEquip_%d" % i, reverb(x, rt60=.3, wet=.1, seed=100 + i), .84, out=.2)


def jug_slosh():
    """JugSlosh (cooking oil): a heavy plastic jug lifted, oil sloshing inside, glugging as it settles."""
    for i in range(2):
        rng = rngf(1200 + i)
        x = np.zeros(int(1.3 * SR))
        x = mix_at(x, wood_knock(rng, .2, 140, .8, .05), 0, .7)
        t = t_of(1.1)
        slosh = lp(white(len(t), rng), 650) * (.5 + .5 * np.sin(2 * np.pi * (2.3 + .4 * i) * t - 1.2)) * rise(t, .06) * expdec(t, .5) * .5
        x = mix_at(x, slosh, .05)
        for k in range(7):
            at = .08 + k * .105 + rng.uniform(-.015, .015)
            bt = t_of(.09); f = rng.uniform(190, 330) * (1 + 1.6 * bt / .09)
            glug = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-bt / .03) * rise(bt, .003)
            x = mix_at(x, glug, at, .55 * (.9 ** k))
        emit("JugSlosh_%d" % i, reverb(x, rt60=.35, wet=.1, seed=106 + i), .84, out=.2)


def spatula_grab():
    """SpatulaGrab: a thin steel spatula picked off a rack: ring and rattle."""
    for i in range(2):
        rng = rngf(1300 + i)
        t = t_of(.9)
        ring = modal(t, [(780 + 60 * i, .5, 1), (1830, .38, .6), (3110, .28, .45), (4900, .2, .25), (7100, .12, .12)]) * rise(t, .0008)
        x = ring * .5 + hp(white(len(t), rng), 2500) * expdec(t, .004) * .6
        x = mix_at(x, metal_click(rng, .12, 2900, .7, .03), .09, .45)
        emit("SpatulaGrab_%d" % i, reverb(x, rt60=.4, wet=.12, seed=110 + i), .82, out=.25)


def heal_use():
    """HealUse (medkit, soda, deal): the case clasp, a tape or velcro rip, an antiseptic spray and a settled exhale."""
    for i in range(2):
        rng = rngf(1400 + i)
        x = np.zeros(int(1.5 * SR))
        x = mix_at(x, kenney_hit("rpg/metalClick.ogg", .8, 7000), 0, .8)
        rt = t_of(.34)
        teeth = (np.sign(np.sin(2 * np.pi * (170 - 40 * rt / .34) * rt)) * .5 + .5)
        rip = bp(white(len(rt), rng), 1800, 9000) * (.35 + .65 * teeth) * rise(rt, .01) * np.clip((.34 - rt) / .06, 0, 1)
        x = mix_at(x, rip, .12, .6)
        sp = t_of(.45)
        spray = bp(white(len(sp), rng), 3200, 11000) * rise(sp, .02) * np.exp(-sp / .22)
        x = mix_at(x, spray, .52, .45)
        x = mix_at(x, breath(rng, .5, 300, 2600, .35) * .35, .98)
        emit("HealUse_%d" % i, sat(reverb(x, rt60=.4, wet=.12, seed=116 + i) * 2.0, 1.0), .84, out=.25)


# =====================================================================================================================
# PINGS, CUES AND UI-ISH SOUNDS (everything that used to be a chime)
# =====================================================================================================================
def glass_tap(rng, base, t60=.22, dur=.5, hard=1.0):
    t = t_of(dur)
    modes = [(base, t60, 1.0), (base * 1.62, t60 * .75, .5), (base * 2.51, t60 * .55, .32), (base * 3.96, t60 * .35, .18)]
    return modal(t, modes) * rise(t, .0004) * .5 + hp(white(len(t), rng), 3000) * expdec(t, .0018) * .35 * hard


def ability_ready():
    """AbilityReady: a mechanism re-arming: two ratchet clicks and a faint ring. The player's tell that the power is back."""
    for i in range(2):
        rng = rngf(1500 + i)
        x = np.zeros(int(.7 * SR))
        x = mix_at(x, metal_click(rng, .1, 2700 + 200 * i, 1.0, .03), 0, .9)
        x = mix_at(x, metal_click(rng, .12, 3500 + 250 * i, 1.0, .05), .06, 1.0)
        x = mix_at(x, glass_tap(rng, 1480 + 130 * i, .3, .5, .2), .06, .25)
        emit("AbilityReady_%d" % i, sat(reverb(x, rt60=.35, wet=.1, seed=120 + i) * 2.6, 1.0), .8, out=.15)


def team_ping():
    """TeamPing: a glass tap, soft and clear, with a little room."""
    for i in range(2):
        rng = rngf(1600 + i)
        x = glass_tap(rng, 2050 + 330 * i, .24, .55)
        emit("TeamPing_%d" % i, reverb(x, rt60=.5, wet=.2, seed=124 + i), .8, out=.2)


def team_ping_danger():
    """TeamPingDanger: two low metal knocks and a short rising growl of air: reads 'careful' without a siren."""
    for i in range(2):
        rng = rngf(1700 + i)
        x = np.zeros(int(1.0 * SR))
        for k, at in enumerate((0, .13)):
            t = t_of(.35)
            hit = modal(t, [(430 + 40 * i, .16, 1), (905, .12, .6), (1480, .09, .35), (2300, .06, .2)]) * rise(t, .0006)
            x = mix_at(x, hit * .5 + lp(white(len(t), rng), 1800) * expdec(t, .004) * .7 + sub_drop(t, 140, 85, .02, .08) * .6, at, 1.0 - .1 * k)
        t = t_of(.5)
        growl = svf_sweep(white(len(t), rng), 350 + 900 * (t / .5), q=2.0, mode="band") * rise(t, .15) * expdec(np.clip(t - .3, 0, None), .1) * .35
        x = mix_at(x, growl, .22)
        emit("TeamPingDanger_%d" % i, reverb(x, rt60=.5, wet=.16, seed=128 + i), .84, out=.2)


def xray():
    """XRay: a deep pulse through the walls: a low thoom, one long resonant sonar ping in a big dark room, and a thin sweep of
    air going the other way as the scan 'reads' the house."""
    for i in range(2):
        rng = rngf(1800 + i)
        x = np.zeros(int(3.4 * SR))
        x = mix_at(x, sub_drop(t_of(1.2), 96, 33, .12, .3, .006) * 1.3, 0)
        t = t_of(.22)
        ping = np.sin(2 * np.pi * (1050 + 90 * i) * t) * expdec(t, .06) * rise(t, .006)
        ping += .3 * np.sin(2 * np.pi * (1050 + 90 * i) * 2.01 * t) * expdec(t, .03) * rise(t, .006)
        x = mix_at(x, ping, .08, 1.0)
        t = t_of(1.4)
        scan = svf_sweep(white(len(t), rng), 7000 * np.exp(-t / .5) + 250, q=3.0, mode="band") * rise(t, .12) * expdec(t, .5) * .16
        x = mix_at(x, scan, .05)
        emit("XRay_%d" % i, reverb(x, rt60=2.4, wet=.5, pre=.02, seed=130 + i), .85, out=.4)


def countdown_beep():
    """CountdownBeep: a tick of a big wall clock / stopwatch: a hard wooden click over a soft low thump. Tick and tock."""
    for i in range(2):
        rng = rngf(1900 + i)
        x = wood_knock(rng, .25, 1050 - 220 * i, 1.0, .05)
        x = x + hp(white(len(x), rng), 2200) * expdec(t_of(.25), .0015) * .8
        x = mix_at(x, sub_drop(t_of(.2), 140 - 30 * i, 70, .02, .06) * .7, 0)
        emit("CountdownBeep_%d" % i, reverb(x, rt60=.3, wet=.1, seed=134 + i), .84, out=.1)


def hiding_spot_ping():
    """HidingSpotPing: someone shifts in the cupboard: a knock, a floorboard creak and a little rattle of things."""
    for i in range(3):
        rng = rngf(2000 + i)
        x = np.zeros(int(1.3 * SR))
        x = mix_at(x, wood_knock(rng, .25, 170 + 35 * i, 1.0, .08), 0, 1.0)
        cr = kenney_hit("rpg/creak%d.ogg" % (1 + i), .6, 4500)
        x = mix_at(x, cr[:int(.9 * SR)], .09, .45)
        for k, at in enumerate((.2, .31, .38)):
            x = mix_at(x, wood_knock(rng, .12, 420 + 90 * k + 40 * i, .5, .03), at, .35 * (.8 ** k))
        emit("HidingSpotPing_%d" % i, reverb(x, rt60=.45, wet=.14, seed=138 + i), .84, out=.2)


def heartbeat():
    """Heartbeat (private, the felt one): chest-body lub-dub, rounded, no tone. Two takes: resting and pounding."""
    for i, (f, strength, gap) in enumerate(((50, 1.0, .125), (56, 1.15, .105))):
        rng = rngf(2100 + i)
        x = heart_pair(rng, f, strength, gap)
        x = reson(x, 86, 1.6) * .35 + x * .8   # a little chest resonance
        x = lp(x, 400, 2)
        emit("Heartbeat_%d" % i, reverb(x, rt60=.18, wet=.08, seed=142 + i, early=False), .72, out=.06, max_seconds=.6)


# =====================================================================================================================
# ALARMS AND PHONES
# =====================================================================================================================
def siren():
    """Siren (the raid): a rotating electronic wail through a horn driver, bouncing off the houses. 2.8 s and seamless, so the
    van can loop it; also plays once as the raid announcement."""
    period = 2.8

    def render(periods):
        one = int(period * SR); t1 = np.arange(one) / one
        tri = 1 - np.abs(2 * t1 - 1)
        s = tri * tri * (3 - 2 * tri)
        f1 = 640 * (1520 / 640) ** s
        cycles = f1.sum() / SR
        f1 *= round(cycles) / cycles          # a whole number of cycles per wail, so every period starts at the same phase
        f = np.tile(f1, periods)
        amps = np.zeros(23)
        amps[0::2] = 1.0 / np.arange(1, 24, 2) ** 1.05
        amps[1::2][:11] = .1 / np.arange(2, 24, 2)[:11]
        x = harm_osc(f, amps)
        x = peq(x, 1300, 1.1, 7); x = peq(x, 2800, 2.0, 4); x = hp(x, 420, 2); x = lp(x, 5200, 2)
        x = sat(x * 1.6, 1.0, .08)
        return reverb(x, rt60=1.9, wet=.32, pre=.03, seed=11, tail=False)

    x = d.loopable(render, period, 4)
    emit("Siren_0", x, .52, out=.0, inn=.0, max_seconds=None, hp_hz=0)


def vibration(rng, dur, pulses=((0, .42), (.55, .97))):
    t = t_of(dur)
    out = np.zeros(len(t))
    for a, b in pulses:
        g = gate(t, a, b) * rise(t - a, .015) * np.clip((b - t) / .03, 0, 1)
        buzz = np.sin(2 * np.pi * 172 * t) * (.6 + .4 * np.sign(np.sin(2 * np.pi * 36 * t))) + lp(white(len(t), rng), 900) * .5
        out += buzz * g
    return reson(out, 190, .9) * .35 + out * .3


def tine(f, dur=.9, bark=1.0):
    t = t_of(dur)
    idx = 1.8 * bark * np.exp(-t / .045) + .35
    ph = 2 * np.pi * f * t
    x = np.sin(ph + idx * np.sin(ph)) * expdec(t, dur / 4.5)
    x += .25 * np.sin(2 * ph + .4 * np.sin(ph * 2)) * expdec(t, dur / 8)
    return x * rise(t, .002)


def phone_speaker(x):
    x = hp(x, 380, 2); x = lp(x, 5400, 2)
    x = peq(x, 1800, 1.2, 4); x = peq(x, 3200, 2.0, 3)
    return sat(x * 1.5, 1.0)


def ringtone():
    """Ringtone (the burner): a modern phone on a table. A bright electric-piano motif through a small speaker, over the
    buzz of the vibration motor rattling the surface. Two different motifs."""
    motifs = [((659.3, 0), (880.0, .13), (987.8, .26), (1318.5, .39), (987.8, .66), (1318.5, .79)),
              ((784.0, 0), (1046.5, .12), (1174.7, .24), (1568.0, .36), (1174.7, .6), (1568.0, .72))]
    for i, motif in enumerate(motifs):
        rng = rngf(2200 + i)
        x = np.zeros(int(1.6 * SR))
        for f, at in motif:
            x = mix_at(x, tine(f, .75), at, .8)
        x = phone_speaker(x)
        x = x * 1.0 + vibration(rng, 1.6) * .22
        emit("Ringtone_%d" % i, reverb(x, rt60=.4, wet=.12, seed=146 + i), .46, out=.25)


def dial():
    """Dial (the tip line): real touch-tone pairs, a keypad click before each, a thread of line hiss, through a handset."""
    rows = {"1": 697, "2": 697, "3": 697, "4": 770, "5": 770, "6": 770, "7": 852, "8": 852, "9": 852, "*": 941, "0": 941, "#": 941}
    cols = {"1": 1209, "2": 1336, "3": 1477, "4": 1209, "5": 1336, "6": 1477, "7": 1209, "8": 1336, "9": 1477, "*": 1209, "0": 1336, "#": 1477}
    for i, digits in enumerate(("5550119", "8675309")):
        rng = rngf(2300 + i)
        x = np.zeros(int(1.2 * SR))
        for k, ch in enumerate(digits):
            at = .02 + k * .125
            t = t_of(.075)
            tone = (np.sin(2 * np.pi * rows[ch] * t) + np.sin(2 * np.pi * cols[ch] * t) * 1.15) * rise(t, .004) * np.clip((.075 - t) / .006, 0, 1)
            x = mix_at(x, tone, at + .003, .3)
            x = mix_at(x, wood_knock(rng, .04, 1700, .8, .01), at - .004, .25)
        x += lp(white(len(x), rng), 3000) * .006
        x = bp(x, 300, 3400, 2)
        emit("Dial_%d" % i, reverb(x, rt60=.25, wet=.08, seed=150 + i), .46, out=.12)


def formant_voice(f0_curve, formants, dur, seed, breathy=.12, jitter=.012, h_noise=.0):
    """A shouted vowel: a glottal pulse train (with jitter and shimmer) through formant resonators. For gruff barks only."""
    rng = rngf(seed)
    n = int(dur * SR)
    t = np.arange(n) / SR
    f0 = f0_curve(t) * (1 + jitter * smooth_rand(n, 60, rng) + .01 * smooth_rand(n, 5.5, rng))
    ph = np.cumsum(f0) / SR
    # Rosenberg-ish glottal flow derivative: harmonic series with about -9 dB/oct tilt (a shout is brighter than speech)
    k = np.arange(1, 50)
    x = harm_osc(f0, 1.0 / k ** 1.45)
    x = x * (1 + .08 * smooth_rand(n, 70, rng)) + white(n, rng) * breathy * .35
    out = np.zeros(n)
    for fc, q, g in formants:
        track = fc(t) if callable(fc) else np.full(n, float(fc))
        out += svf_sweep(x, track, q=q, mode="band") * g
    if h_noise:
        out += bp(white(n, rng), 800, 5000) * np.exp(-t / .05) * h_noise
    return out


def shout():
    """Shout (Diddy's bark): three gruff shouted syllables ('HAH', 'HEY', 'OH') through a bullhorn: the horn's band-limit and
    drive hide most of what a formant model cannot do, and the park outside adds the slap."""
    voices = [
        ("HAH", lambda t: 118 + 38 * np.exp(-t / .05) - 28 * t, [(730, 6, 1.0), (1090, 7, .8), (2440, 9, .45), (3400, 10, .2)], .5),
        ("HEY", lambda t: 128 + 44 * np.exp(-t / .06) - 30 * t, [(lambda t: 650 - 330 * np.clip(t / .3, 0, 1), 6, 1.0), (lambda t: 1750 + 600 * np.clip(t / .3, 0, 1), 8, .8), (2600, 9, .4)], .55),
        ("OH", lambda t: 112 + 30 * np.exp(-t / .05) - 24 * t, [(470, 6, 1.0), (850, 7, .7), (2830, 9, .3)], .55),
    ]
    for i, (_, f0c, forms, dur) in enumerate(voices):
        rng = rngf(2400 + i)
        v = formant_voice(f0c, forms, dur, 2400 + i, breathy=.08, jitter=.014, h_noise=.25)
        t = t_of(dur)
        env = rise(t, .035) * np.where(t < dur * .62, 1.0, np.exp(-(t - dur * .62) / .08))
        v = v * env
        v = v / (np.abs(v).max() + 1e-9)
        v = bp(v, 420, 3800, 2); v = peq(v, 1500, 1.3, 6)
        v = sat(v * 1.7, 1.0, .05)
        emit("Shout_%d" % i, reverb(v, rt60=.9, wet=.28, pre=.035, seed=154 + i), .82, out=.15)


def leak():
    """Leak ('upload complete'): a message-sent swish and two clean electric-piano tines. Warm, not a game fanfare."""
    for i in range(2):
        rng = rngf(2500 + i)
        x = np.zeros(int(1.8 * SR))
        t = t_of(.3)
        swish = svf_sweep(white(len(t), rng), 900 + 5200 * (t / .3) ** 1.4, q=1.4, mode="band") * np.sin(np.pi * np.clip(t / .3, 0, 1)) ** 1.5 * .5
        x = mix_at(x, swish, 0)
        notes = ((783.99, .17), (1174.66, .31)) if i == 0 else ((880.0, .17), (1318.51, .3))
        for f, at in notes:
            x = mix_at(x, tine(f, 1.1, .8) * .75, at)
        x = mix_at(x, metal_click(rng, .06, 3600, .4, .02), .15, .25)
        emit("Leak_%d" % i, reverb(x, rt60=1.0, wet=.24, pre=.012, seed=158 + i), .84, out=.3)


# =====================================================================================================================
# IMPACTS AND MACHINES
# =====================================================================================================================
def launch():
    """Launch: a body is thrown. A real impact transient, the felt thump, then the air as it flies past: a fast swell and fade,
    and cloth. No whoop."""
    for i in range(3):
        rng = rngf(2600 + i)
        x = np.zeros(int(1.6 * SR))
        hit = kenney_hit("impact/impactPunch_medium_00%d.ogg" % i, 1.0, 3200, 1.0 - .08 * i)
        x = mix_at(x, hit, 0, .85)
        x = mix_at(x, sub_drop(t_of(.8), 112 - 10 * i, 36, .07, .2) * 1.2, 0)
        t = t_of(1.1)
        pas = svf_sweep(white(len(t), rng), 700 + 2600 * np.sin(np.pi * np.clip(t / 1.0, 0, 1)), q=1.2, mode="band")
        pas *= rise(t, .18) * expdec(np.clip(t - .25, 0, None), .22) * .75
        x = mix_at(x, pas, .03)
        x = mix_at(x, kenney_hit("rpg/cloth%d.ogg" % (1 + i), .5, 5500), .04, .5)
        emit("Launch_%d" % i, reverb(x, rt60=.7, wet=.16, seed=162 + i), .88, out=.3)


def body_slam():
    """BodySlam: a body meets the ground: the dull wood-and-flesh thud, a low settle, and a rustle of clothes."""
    for i in range(3):
        rng = rngf(2700 + i)
        x = np.zeros(int(.8 * SR))
        x = mix_at(x, kenney_hit("impact/impactWood_medium_00%d.ogg" % i, .9, 1800, .9 - .05 * i), 0, .8)
        x = mix_at(x, sub_drop(t_of(.5), 88 - 8 * i, 38, .05, .13) * 1.3, 0)
        x = mix_at(x, lp(white(int(.3 * SR), rng), 700) * expdec(t_of(.3), .06) * .6, 0)
        x = mix_at(x, kenney_hit("rpg/cloth%d.ogg" % (2 + i), .4, 4500), .03, .4)
        emit("BodySlam_%d" % i, reverb(x, rt60=.4, wet=.12, seed=166 + i), .86, out=.2)


def shred():
    """Shred: an office shredder: induction-motor whine spinning up, the cutter gears clattering, paper tearing, spinning down."""
    for i in range(2):
        rng = rngf(2800 + i)
        T = 1.6; t = t_of(T)
        spin = np.minimum(1, t / .18) ** .6 * np.where(t < 1.3, 1.0, np.exp(-(t - 1.3) / .12))
        f = (118 + 3 * i) * (.4 + .6 * np.minimum(1, t / .18))
        f = f * np.where(t < 1.3, 1.0, np.exp(-(t - 1.3) / .25))
        motor = harm_osc(f, [1, .6, .5, .35, .3, .2, .15, .1]) * spin * .35
        motor = reson(motor, 900, 1.2) * .5 + motor
        clat = np.zeros(len(t))
        for at in np.arange(.06, 1.35, 1 / (46 + 3 * i)):
            at += rng.uniform(-.002, .002)
            k = int(.012 * SR); idx = int(at * SR)
            clat[idx:idx + k] += bp(white(k, rng), 700, 4200) * np.exp(-np.arange(k) / SR / .003) * rng.uniform(.5, 1.0)
        paper = hp(white(len(t), rng), 2200) * (rng.random(len(t)) < .015) * 1.0
        paper = lp(np.convolve(paper, np.exp(-np.arange(400) / 70.0), "same"), 9000)
        env = rise(t, .06) * np.where(t < 1.3, 1.0, np.exp(-(t - 1.3) / .15))
        x = motor + clat * .5 * env + paper * .7 * env
        emit("Shred_%d" % i, reverb(x, rt60=.3, wet=.1, seed=170 + i), .56, out=.1)


def camera_flash():
    """CameraFlash: a pro camera: mirror slap, the shutter curtain, the flash capacitor's whine and pop."""
    for i in range(2):
        rng = rngf(2900 + i)
        x = np.zeros(int(1.2 * SR))
        x = mix_at(x, wood_knock(rng, .12, 190, .9, .025) * 1.0, 0, .9)
        x = mix_at(x, hp(white(int(.03 * SR), rng), 2500) * np.exp(-t_of(.03) / .006) * .9, .018, .9)
        x = mix_at(x, hp(white(int(.03 * SR), rng), 2800) * np.exp(-t_of(.03) / .005) * .7, .052 + .006 * i, .8)
        t = t_of(.9)
        pop = lp(white(len(t), rng), 2600) * expdec(t, .02) * rise(t, .001) * .8 + hp(white(len(t), rng), 4000) * expdec(t, .008) * .5
        x = mix_at(x, pop, .0, .55)
        whine = np.sin(2 * np.pi * np.cumsum(2400 + 3600 * np.minimum(1, t / .8)) / SR) * rise(t, .05) * expdec(np.clip(t - .45, 0, None), .15) * .05
        x = mix_at(x, whine, .12)
        emit("CameraFlash_%d" % i, sat(reverb(x, rt60=.3, wet=.1, seed=174 + i) * 2.4, 1.0), .84, out=.2)


def firearm_shots(rel, count, max_len, min_gap=.35, thresh=.3):
    """Cut `count` isolated shots out of a Free Firearm library recording (CC0): each keeps its natural room tail."""
    x = d.load(os.path.join(d.FIREARMS, rel))
    env = np.abs(x)
    sm = np.convolve(env, np.ones(441) / 441, "same")
    thr = sm.max() * thresh
    out, i = [], 0
    while len(out) < count and i < len(x):
        above = np.nonzero(sm[i:] > thr)[0]
        if not len(above): break
        pos = i + above[0]
        seg = x[max(0, pos - int(.004 * SR)):pos + int(max_len * SR)].copy()
        out.append(seg)
        i = pos + int(min_gap * SR)
    return out


def explosion():
    """Explosion (the Feds blow the gate): a breaching charge. A real shotgun blast dropped an octave and a half under a sub
    boom, the steel gate's ring, debris falling, and the street answering."""
    base = firearm_shots("mossberg/N_26P.wav", 2, 1.6, 1.0)
    for i in range(2):
        rng = rngf(3000 + i)
        shot = repitch(base[i % len(base)], .5 - .05 * i)
        shot = shot / (np.abs(shot).max() + 1e-9)
        x = np.zeros(int(3.4 * SR))
        x = mix_at(x, lp(shot, 4200), 0, .9)
        t = t_of(2.6)
        x = mix_at(x, sat(sub_drop(t, 70 - 6 * i, 26, .22, .75, .004) * 1.6, 1.4), 0, .9)
        blast = lp(white(len(t), rng), 1400) * expdec(t, .35) * rise(t, .003) * 1.0
        x = mix_at(x, blast, 0, .6)
        ring = modal(t_of(1.6), [(95, 1.4, 1), (231, 1.1, .6), (402, .9, .4), (777, .6, .25), (1310, .4, .12)]) * rise(t_of(1.6), .002)
        x = mix_at(x, ring, .02, .22)
        for _ in range(46):
            at = rng.uniform(.18, 2.2); n = int(rng.uniform(.03, .09) * SR)
            clink = bp(white(n, rng), rng.uniform(300, 1200), rng.uniform(2000, 5500)) * np.exp(-np.arange(n) / SR / rng.uniform(.008, .03))
            x = mix_at(x, clink, at, rng.uniform(.04, .22) * np.exp(-at / 1.2))
        emit("Explosion_%d" % i, reverb(x, rt60=2.4, wet=.34, pre=.04, seed=178 + i), .78, out=.5)


# =====================================================================================================================
# VEHICLES, GUNS, TRAIN (non-Sfx folders; the code loads them when present and keeps its synth as a fallback)
# =====================================================================================================================
def engine_loop():
    """EngineLoop: a V8 at idle, two seconds that loop with no seam (every component repeats within the 2 s). The cars change
    its playback pitch with speed."""
    n = 2 * SR
    rng = rngf(3100)
    fire = 42                                   # firing frequency in Hz: 84 pulses in the loop
    per = SR // fire
    pulse = np.zeros(n)
    amp = rng.uniform(.8, 1.2, 8)
    for k in range(2 * fire):
        pos = k * per + int(rng.integers(-6, 7))
        seg_n = 1100
        tt = np.arange(seg_n) / SR
        puff = (lp(white(seg_n, rng), 330, 2) * np.exp(-tt / .012) * 1.0 + np.sin(2 * np.pi * (74 + 9 * (k % 8)) * tt) * np.exp(-tt / .018) * .9)
        idx = (pos + np.arange(seg_n)) % n
        np.add.at(pulse, idx, puff * amp[k % 8])
    tile = np.tile(pulse, 3)
    tile = reson(tile, 92, 1.4) * .6 + reson(tile, 188, 1.6) * .3 + tile
    tile = lp(tile, 1800, 2)
    # a periodic intake roar: random-phase spectrum is periodic by construction
    spec = np.exp(2j * np.pi * rng.random(n // 2 + 1)); f = np.fft.rfftfreq(n, 1 / SR)
    spec *= 1.0 / np.sqrt(1 + (f / 260.0) ** 2) * (f > 30)
    roar = np.fft.irfft(spec, n); roar /= np.abs(roar).max()
    # valve train: a tick every other firing (21 Hz), periodic
    tick = np.zeros(n)
    for k in range(fire):
        pos = (k * 2 * per) % n; seg_n = 220; tt = np.arange(seg_n) / SR
        np.add.at(tick, (pos + np.arange(seg_n)) % n, hp(white(seg_n, rng), 2500) * np.exp(-tt / .0015) * .4)
    mid = tile[n:2 * n]
    x = mid / np.abs(mid).max() * .85 + np.tile(roar, 1) * .22 + tick * .1
    x = sat(x * 1.5, 1.0)
    d.write_wav(os.path.join(d.RES, "Vehicles", "EngineLoop.wav"), x / np.abs(x).max() * .8)
    print("%-24s %5.2fs (loop)" % ("EngineLoop", n / SR))


def guns():
    """Hangout guns from the Free Firearm library (CC0): isolated shots with their natural tails, three takes each. The SMG
    shot is the first three rounds of a PPSh burst, cut to the gun's 75 ms cadence."""
    spec = {"Pistol": (("1911/A_34P.wav", "1911/A_42P.wav"), 1.0, .5, .12), "Smg": (("ppsh/P_22P.wav",), .11, .055, .05),
            "Shotgun": (("mossberg/N_26P.wav", "mossberg/N_30P.wav"), 1.5, 1.0, .15)}
    for gun, (files, max_len, gap, tail) in spec.items():
        takes = []
        for f in files:
            takes += firearm_shots(f, 2 if len(files) > 1 else 3, max_len, gap)
        for i, seg in enumerate(takes[:3]):
            seg = seg / (np.abs(seg).max() + 1e-9)
            seg = fade(seg, tail)
            d.write_wav(os.path.join(d.RES, "Guns", "%s_%d.wav" % (gun, i)), seg * .9)
            print("%-24s %5.2fs" % ("%s_%d" % (gun, i), len(seg) / SR))


def fade(x, out=.1):
    return d.fade(x, out, .0005)


def door_chime():
    """DoorChime (the D train): the two-tone door-closing chime, soft electronic bells in a tiled station."""
    x = np.zeros(int(2.0 * SR))
    for f, at, g in ((784.0, 0, 1.0), (622.3, .42, .95)):
        t = t_of(1.4)
        note = (np.sin(2 * np.pi * f * t) + .22 * np.sin(2 * np.pi * f * 2.0 * t) + .08 * np.sin(2 * np.pi * f * 3.0 * t)) * expdec(t, .55) * rise(t, .006)
        x = mix_at(x, note, at, g)
    x = reverb(lp(x, 4800, 2), rt60=1.5, wet=.3, pre=.02, seed=181)
    emit("DoorChime", x, .8, os.path.join(d.RES, "Train"), out=.2, max_seconds=None)


# =====================================================================================================================
# MUSIC FOLDER STINGERS (stereo): the ones that were beeps or synth brass
# =====================================================================================================================
def stinger_path(name):
    return os.path.join(d.RES, "Music", name + ".wav")


def stereo_reverb(x, rt60, wet, seed, pre=.02):
    """Two decorrelated rooms (left / right), the silent end of the tail trimmed and faded so a stinger is as long as it sounds."""
    left, right = reverb(x, rt60, wet, pre, seed), reverb(x, rt60, wet, pre * 1.2, seed + 17)
    n = len(d.trim_tail(left + right, -46.0, .1))
    return d.fade(left[:n], .12, 0), d.fade(right[:n], .12, 0)


def hype_man():
    """Event_HypeMan: the dancehall air horn: three quick blasts and a long one over a sub kick, with the horn model."""
    x = np.zeros(int(3.2 * SR))
    for at, dur, seed in ((0, .14, 31), (.19, .14, 32), (.38, .14, 33), (.58, 1.0, 34)):
        v = horn_chord((440.0, 523.0, 880.6), dur, seed, sag=.1, sag_time=.03, attack=.02, release=.07, bright=5200, buzz=.9,
                       detune=(-9, 8), air=.2, onset_noise=.9, wobble=.006, level=[1, .85, .25],
                       formants=((1400, 2.0, 6), (2800, 2.0, 5), (4200, 2.0, 1)))
        x = mix_at(x, v, at, .8)
    x = sat(x * 1.8, 1.2) * .8
    tk = t_of(.6)
    x = mix_at(x, sub_drop(tk, 120, 44, .05, .22, .003) * 1.1, .58)
    L, R = stereo_reverb(x, 1.3, .3, 41)
    d.write_stereo(stinger_path("Event_HypeMan"), L, np.roll(R, 120), .86)
    print("Event_HypeMan")


def sweep():
    """Event_Sweep: security's klaxon: two slow low horn blasts and a searchlight motor turning, in a courtyard."""
    x = np.zeros(int(3.2 * SR))
    for at, dur, seed in ((.0, .8, 51), (1.05, .8, 52)):
        v = horn_voice(196.0, dur, seed, sag=.08, sag_time=.06, attack=.08, release=.2, bright=2400, buzz=.7, detune=(-10, 9), air=.1,
                       formants=((600, 2, 6), (1300, 2, 5), (2400, 2, 1)))
        x = mix_at(x, sat(v * 1.6, 1.0), at, .9)
    t = t_of(3.0)
    motor = harm_osc(np.full(len(t), 74.0) * (1 + .02 * np.sin(2 * np.pi * .8 * t)), [1, .5, .3, .2]) * .08 * rise(t, .4) * np.clip((3.0 - t) / .5, 0, 1)
    x = mix_at(x, motor, .1)
    L, R = stereo_reverb(x, 1.6, .34, 43)
    d.write_stereo(stinger_path("Event_Sweep"), L, np.roll(R, 160), .8)
    print("Event_Sweep")


def sweep_pass():
    """Event_SweepPass: the searchlight's servo whirring across, a lens tick, and a little echo."""
    rng = rngf(61)
    x = np.zeros(int(1.4 * SR))
    t = t_of(.45)
    whirr = svf_sweep(white(len(t), rng), 450 + 1500 * np.sin(np.pi * np.clip(t / .45, 0, 1)), q=3.0, mode="band") * np.sin(np.pi * np.clip(t / .45, 0, 1)) ** 1.2 * .5
    x = mix_at(x, whirr, 0)
    x = mix_at(x, glass_tap(rng, 1650, .25, .5, .4), .05, .35)
    x = mix_at(x, metal_click(rng, .08, 2800, .6, .02), .46, .5)
    L, R = stereo_reverb(x, 1.2, .3, 47)
    d.write_stereo(stinger_path("Event_SweepPass"), L, np.roll(R, 90), .72)
    print("Event_SweepPass")


def fanfare_voice(notes, total, boom_at, minor, seed):
    """Brass section over a timpani-and-cymbal bed. notes: (start, length, [freqs])."""
    rng = rngf(seed)
    x = np.zeros(int(total * SR))
    for start, length, freqs in notes:
        for k, f in enumerate(freqs):
            v = brass_note(f, length, seed + k * 7 + int(start * 100), vel=.55 if minor else .85, attack=.05 if minor else .035,
                           release=.35, vibrato=.003)
            x = mix_at(x, v, start, .34 / np.sqrt(len(freqs)))
    tb = t_of(1.6)
    boom = sub_drop(tb, 85 if not minor else 65, 34, .09, .5 if minor else .3, .003) * 1.1
    drum = lp(white(len(tb), rng), 380) * expdec(tb, .1) * .8
    x = mix_at(x, boom + drum, boom_at, .9)
    if not minor:
        tc = t_of(1.4)
        cym = hp(white(len(tc), rng), 4500) * rise(tc, .5) * expdec(np.clip(tc - .5, 0, None), .3) * .18
        x = mix_at(x, cym, boom_at - .3)
    return x


def result_win():
    C, E, G, C5, E5, G5 = 261.63, 329.63, 392.0, 523.25, 659.25, 783.99
    notes = [(0, .16, [G / 2, C]), (.18, .16, [C, E]), (.36, .16, [E, G]), (.56, 1.5, [C, E, G, C5, E5, G5])]
    x = fanfare_voice(notes, 3.2, .56, False, 71)
    L, R = stereo_reverb(x, 1.9, .3, 53, .03)
    d.write_stereo(stinger_path("Result_Win"), L, np.roll(R, 140), .8)
    print("Result_Win")


def result_lose():
    notes = [(0, .4, [311.13 / 2, 392.0 / 2]), (.45, .4, [293.66 / 2, 349.23 / 2]), (.9, 1.6, [196.0 / 2, 233.08, 277.18 / 2])]
    x = fanfare_voice(notes, 3.6, .9, True, 73)
    L, R = stereo_reverb(x, 2.4, .36, 57, .04)
    d.write_stereo(stinger_path("Result_Lose"), lp(L, 3200), lp(np.roll(R, 140), 3200), .78)
    print("Result_Lose")


# =====================================================================================================================
# WEAPON SHOTS (Resources/WeaponPolish/Shot_<style>.wav, loaded by WeaponSfx; the test wants mono, .2-.8 s)
# =====================================================================================================================
def weapon_shots():
    """The three hunter weapons that are not an axe. Oil gun: a pressure pump thunk and a jet of liquid. Freeze ray: a CO2 blast,
    an ice crack and crystals chiming. Time gun: a clock-spring release and the world's pitch sagging."""
    folder = os.path.join(d.RES, "..", "WeaponPolish")
    rng = rngf(3200)
    # Oil: pump, then a wet jet (the spray flutters because the liquid is pulsing through the nozzle)
    x = np.zeros(int(.7 * SR))
    x = mix_at(x, wood_knock(rng, .15, 260, 1.0, .03), 0, .9)
    x = mix_at(x, metal_click(rng, .1, 2000, .8, .03), 0, .55)
    t = t_of(.42)
    jet = bp(white(len(t), rng), 1400, 9000) * rise(t, .012) * np.exp(-t / .2) * (.75 + .25 * np.sin(2 * np.pi * 68 * t + 1.1))
    x = mix_at(x, jet, .035, .75)
    x = mix_at(x, sub_drop(t_of(.25), 130, 62, .04, .09) * .7, .0)
    emit("Shot_Oil", reverb(x, rt60=.3, wet=.1, seed=190), .8, folder, out=.1, max_seconds=.62)
    # Cryo: pressure release over an ice crack and falling crystals
    x = np.zeros(int(.8 * SR))
    t = t_of(.5)
    blast = hp(white(len(t), rng), 1800) * rise(t, .004) * np.exp(-t / .13) + lp(white(len(t), rng), 700) * expdec(t, .06) * .8
    x = mix_at(x, blast, 0, .75)
    x = mix_at(x, hp(white(int(.03 * SR), rng), 3500) * np.exp(-t_of(.03) / .004) * 1.0, .0, .8)
    x = mix_at(x, sub_drop(t_of(.3), 110, 48, .05, .09) * .8, 0)
    for k in range(9):
        at = .05 + k * .04 + rng.uniform(0, .02)
        x = mix_at(x, glass_tap(rng, rng.uniform(3200, 8200), .09, .15, .1) * .6, at, .5 * np.exp(-k / 6))
    emit("Shot_Cryo", reverb(x, rt60=.35, wet=.12, seed=191), .8, folder, out=.1, max_seconds=.68)
    # Chrono: spring release, a metallic clunk, and the pitch of the room sagging as the clock slows
    x = np.zeros(int(.8 * SR))
    clunk = modal(t_of(.3), [(210, .22, 1), (530, .16, .6), (1180, .12, .4), (2250, .08, .2)]) * rise(t_of(.3), .0008)
    x = mix_at(x, clunk * .8 + hp(white(int(.3 * SR), rng), 2200) * expdec(t_of(.3), .004) * .6, 0, .85)
    t = t_of(.6)
    sag = svf_sweep(white(len(t), rng), 5200 * np.exp(-t / .22) + 160, q=1.8, mode="low") * rise(t, .01) * expdec(t, .28) * .7
    x = mix_at(x, sag, .02)
    x = mix_at(x, sub_drop(t, 120, 36, .22, .38, .005) * 1.0, .02)
    for k, g in enumerate((.1, .24, .43)):
        x = mix_at(x, metal_click(rng, .08, 3600 - 400 * k, .6, .03), g, .45 * (.8 ** k))
    emit("Shot_Chrono", reverb(x, rt60=.5, wet=.16, seed=192), .8, folder, out=.15, max_seconds=.74)


def chase_stinger():
    """ChaseStinger (the hunter spots you): a hit meant to be felt. A reversed room bloom into a deep boom with a real metal
    impact on top, three low brass notes clustered a semitone apart, and a bowed-string screech sliding down over them."""
    rng = rngf(3300)
    x = np.zeros(int(3.0 * SR))
    puff = bp(white(int(.12 * SR), rng), 400, 7000) * expdec(t_of(.12), .03)
    bloom = reverb(puff, rt60=1.0, wet=2.4, seed=70)[::-1]
    x = mix_at(x, bloom[-int(.5 * SR):] * rise(t_of(.5), .45), 0, .8)
    hit = .5
    x = mix_at(x, sub_drop(t_of(2.0), 92, 31, .1, .65, .004) * 1.3, hit)
    x = mix_at(x, kenney_hit("impact/impactMetal_heavy_001.ogg", .9, 5000, .8), hit, .75)
    x = mix_at(x, lp(white(int(.5 * SR), rng), 1100) * expdec(t_of(.5), .09), hit, .8)
    for k, f in enumerate((110.0, 116.5, 155.6)):
        x = mix_at(x, brass_note(f, .55, 3310 + k, vel=.95, attack=.03, release=.5) * .5, hit, .4)
    t = t_of(1.5)
    f = np.linspace(1560, 1180, len(t)) * (1 + .006 * np.sin(2 * np.pi * 6.2 * t))
    screech = harm_osc(f, 1.0 / np.arange(1, 20) ** 1.1) + bp(white(len(t), rng), 2200, 9500) * .1
    screech = peq(peq(screech, 1500, 1.5, 6), 3000, 2.0, 4) * rise(t, .09) * expdec(t, .5)
    x = mix_at(x, screech, hit + .02, .2)
    L, R = stereo_reverb(x, 1.8, .3, 91)
    d.write_stereo(stinger_path("ChaseStinger"), L, np.roll(R, 160), .82)
    print("ChaseStinger")


def chase_escape():
    """ChaseEscape (you lost him): relief, in the body: a long exhale, a heartbeat settling, a little air."""
    rng = rngf(3400)
    x = np.zeros(int(3.2 * SR))
    x = mix_at(x, breath(rng, 1.3, 220, 2600, .3) * .6, .1)
    for k, at in enumerate((.35, 1.25, 2.3)):
        x = mix_at(x, heart_pair(rng, 50 - k, .85 - .1 * k, .13 + .015 * k), at, .9)
    t = t_of(2.4)
    air = hp(white(len(t), rng), 4500) * rise(t, .4) * expdec(np.clip(t - .4, 0, None), .6) * .05
    x = mix_at(x, air, .2)
    L, R = stereo_reverb(x, 1.6, .26, 93)
    d.write_stereo(stinger_path("ChaseEscape"), L, np.roll(R, 140), .6)
    print("ChaseEscape")


GROUPS = {
    "horns": [round_horn, air_horn, car_horn, train_horn],
    "weapons": [weapon_shots],
    "power": [ability_activate, cloak_on, cloak_off, pink_rush, energy_drink, power_case_open, switch_engage, monitors_on,
              helmet_equip, jug_slosh, spatula_grab, heal_use],
    "pings": [ability_ready, team_ping, team_ping_danger, xray, countdown_beep, hiding_spot_ping, heartbeat],
    "alarms": [siren, ringtone, dial, shout, leak],
    "impacts": [launch, body_slam, shred, camera_flash, explosion],
    "vehicles": [engine_loop, guns, door_chime],
    "stingers": [hype_man, sweep, sweep_pass, result_win, result_lose, chase_stinger, chase_escape],
}


def main(argv):
    global PREVIEW
    args = list(argv)
    if "--preview" in args:
        i = args.index("--preview"); PREVIEW = args[i + 1]; del args[i:i + 2]
    names = args or list(GROUPS)
    for g in names:
        print("== " + g)
        for fn in GROUPS[g]:
            fn()


if __name__ == "__main__":
    main(sys.argv[1:])
