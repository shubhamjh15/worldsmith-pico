"""
An original score for the Worldsmith trailer, synthesised from scratch (no samples, nothing to license).

A felt-piano motif over a low string pad in D major. It builds to a full swell when the village comes
alive, thins to a few glassy notes at night, rises again for day two and resolves on the title.

    python score.py out.wav [cues.json]

cues.json can move the sections to match the cut: {"alive": 14.0, "night": 36.0, "day2": 41.5,
"title": 52.0, "total": 60.0}. Times in seconds.
"""
import json
import sys

import numpy as np
import soundfile as sf
from scipy.signal import fftconvolve, butter, sosfilt

SR = 48000
CUES = {"alive": 14.0, "rain": 29.0, "night": 36.0, "day2": 41.5, "title": 52.0, "total": 60.0}
if len(sys.argv) > 2:
    CUES.update(json.load(open(sys.argv[2])))
TOTAL = CUES["total"]
N = int(TOTAL * SR) + SR * 4
L = np.zeros(N)
R = np.zeros(N)
rng = np.random.default_rng(7)


def hz(note):
    names = {"C": 0, "C#": 1, "D": 2, "D#": 3, "E": 4, "F": 5, "F#": 6, "G": 7, "G#": 8, "A": 9, "A#": 10, "B": 11}
    name, octave = note[:-1], int(note[-1])
    return 440.0 * 2 ** ((names[name] + 12 * (octave + 1) - 69) / 12)


def add(sig, t, pan=0.0, gain=1.0):
    i = int(t * SR)
    if i >= N:
        return
    sig = sig[: N - i] * gain
    a = np.sqrt(0.5 * (1 - pan))
    b = np.sqrt(0.5 * (1 + pan))
    L[i:i + len(sig)] += sig * a
    R[i:i + len(sig)] += sig * b


def piano(note, vel=0.6, dur=4.0):
    """A soft felt piano: slightly stretched partials, a warm roll-off, a quick hammer thump."""
    f = hz(note)
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    B = 0.0004
    for k in range(1, 12):
        fk = f * k * np.sqrt(1 + B * k * k)
        if fk > 16000:
            break
        amp = vel ** (1 + 0.15 * k) / k ** 2.1
        decay = 0.6 + 0.55 * k + f / 900
        out += amp * np.sin(2 * np.pi * fk * t + rng.uniform(0, 6.28)) * np.exp(-decay * t)
    attack = np.minimum(1, t / 0.006)
    thump = rng.normal(0, 1, n) * np.exp(-t * 90) * 0.02 * vel
    sos = butter(2, min(2600 + 5000 * vel, 20000), btype="low", fs=SR, output="sos")
    out = sosfilt(sos, out * attack + thump)
    release = np.ones(n)
    tail = int(0.4 * SR)
    release[-tail:] = np.linspace(1, 0, tail)
    return out * release


def pad(notes, start, length, level=0.12, bright=1400, attack=1.8, release=2.5):
    """Strings: three detuned saws per note, softly low-passed, with a slow swell and a slow fade."""
    n = int((length + release) * SR)
    t = np.arange(n) / SR
    env = np.minimum(1, t / attack) * np.clip((length + release - t) / release, 0, 1)
    for note in notes:
        f = hz(note)
        sig = np.zeros(n)
        for det in (-0.006, 0.0, 0.0055):
            ff = f * (1 + det)
            vib = 1 + 0.002 * np.sin(2 * np.pi * 5.1 * t + rng.uniform(0, 6.28))
            phase = 2 * np.pi * ff * np.cumsum(vib) / SR
            for k in range(1, 14):
                if ff * k > 9000:
                    break
                sig += np.sin(k * phase) / k
        sos = butter(2, bright, btype="low", fs=SR, output="sos")
        sig = sosfilt(sos, sig) * env * level / len(notes) ** 0.5
        add(sig, start, pan=rng.uniform(-0.5, 0.5))


def bell(note, vel=0.3, dur=3.0):
    """A celesta-like bell: a bright fundamental with an inharmonic upper partial, for air and sparkle."""
    f = hz(note)
    n = int(dur * SR)
    t = np.arange(n) / SR
    sig = (np.sin(2 * np.pi * f * t) + 0.35 * np.sin(2 * np.pi * f * 4.07 * t) * np.exp(-t * 6)
           + 0.18 * np.sin(2 * np.pi * f * 2.0 * t) * np.exp(-t * 3))
    return sig * np.exp(-t * 2.4) * np.minimum(1, t / 0.003) * vel


def violins(notes, start, length, level=0.05):
    """A high, bright string line, sustained, for lift."""
    pad(notes, start, length, level=level, bright=4200, attack=1.2, release=2.0)


def sub(note, start, length, level=0.18):
    n = int((length + 2) * SR)
    t = np.arange(n) / SR
    env = np.minimum(1, t / 1.2) * np.clip((length + 2 - t) / 2, 0, 1)
    add(np.sin(2 * np.pi * hz(note) * t) * env * level, start)


def swell(start, length, level=0.05):
    """A reversed cymbal-like rush into a downbeat: filtered noise that grows."""
    n = int(length * SR)
    t = np.arange(n) / SR
    noise = rng.normal(0, 1, n)
    sos = butter(2, [3000, 12000], btype="band", fs=SR, output="sos")
    sig = sosfilt(sos, noise) * (t / length) ** 3 * level
    add(sig, start, pan=-0.2)
    add(sosfilt(sos, rng.normal(0, 1, n)) * (t / length) ** 3 * level, start, pan=0.2)


def boom(t0, level=0.5):
    """A soft low drum hit, like a felt-beater timpani."""
    n = int(3 * SR)
    t = np.arange(n) / SR
    f = 55 * (1 + 0.6 * np.exp(-t * 18))
    sig = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 2.2) * level
    add(sig, t0)


bpm = 68
beat = 60 / bpm
bar = beat * 4

# Chords (pad voicing, bass) for each bar.
D = (["D3", "A3", "F#4"], "D2")
Bm = (["B2", "F#3", "D4"], "B1")
G = (["G2", "D3", "B3"], "G1")
A = (["A2", "E3", "C#4"], "A1")
Em = (["E3", "B3", "G4"], "E2")
Fsm = (["F#3", "C#4", "A4"], "F#2")

# The motif, in beats: a rising sixth that settles, like a question being answered.
MOTIF = [("A4", 0, 0.55), ("F#5", 1, 0.62), ("E5", 2, 0.5), ("D5", 2.5, 0.45), ("A4", 3, 0.42)]
ARP = {"D": ["D4", "F#4", "A4", "D5"], "Bm": ["B3", "D4", "F#4", "B4"], "G": ["G3", "B3", "D4", "G4"],
       "A": ["A3", "C#4", "E4", "A4"], "Em": ["E4", "G4", "B4", "E5"], "F#m": ["F#3", "A3", "C#4", "F#4"]}


def section(start, end, chords, density, level):
    """Bars of chords from start to end. density: 0 = pad only, 1 = slow arpeggio, 2 = arpeggio and bass pulse."""
    t = start
    i = 0
    while t < end - 0.5:
        name, (voicing, bass) = chords[i % len(chords)]
        length = min(bar, end - t)
        pad(voicing, t, length, level=0.11 * level, bright=900 + 900 * level)
        sub(bass, t, length, level=0.12 * level)
        if density >= 1:
            notes = ARP[name]
            for k in range(8 if density >= 2 else 4):
                step = beat / 2 if density >= 2 else beat
                if t + k * step < end:
                    add(piano(notes[k % 4] if k < 4 else notes[(7 - k) % 4], vel=0.32 + 0.12 * level),
                        t + k * step, pan=-0.3 + 0.2 * (k % 4), gain=0.55 * level)
        if density >= 2:
            hi = ARP[name]
            for k in range(8):
                note = hi[(k * 3) % 4]
                up = note[:-1] + str(int(note[-1]) + 2)
                add(bell(up, vel=0.10 + 0.04 * (k % 2 == 0)), t + k * beat / 2 + 0.01, pan=0.6 - 0.15 * (k % 8), gain=level)
            for k in range(4):
                add(piano(bass[:-1] + str(int(bass[-1]) + 1), vel=0.3, dur=1.2), t + k * beat, pan=0, gain=0.25 * level)
        t += bar
        i += 1


c = CUES
# 1. Intro: the motif alone over a low drone, with space around it.
sub("D2", 0.0, c["alive"] - 0.5, level=0.08)
pad(["D3", "A3"], 0.6, c["alive"] - 1.0, level=0.05, bright=700, attack=4)
for rep, t0 in enumerate([0.8, 0.8 + 2 * bar]):
    if t0 + bar < c["alive"]:
        for note, b, v in MOTIF:
            add(piano(note, vel=v * (0.85 + 0.1 * rep), dur=5), t0 + b * beat, pan=0.15)
section(0.8 + bar, c["alive"] - 0.2, [("Bm", Bm), ("G", G)], 1, 0.55)

# 2. It comes alive: a swell into a soft drum hit and the full progression.
swell(c["alive"] - 2.0, 2.0, level=0.012)
boom(c["alive"], level=0.45)
section(c["alive"], c["night"], [("D", D), ("A", A), ("Bm", Bm), ("G", G)], 2, 1.0)
for note, b, v in MOTIF:
    add(piano(note.replace("4", "5").replace("5", "5"), vel=v + 0.1, dur=5), c["alive"] + bar * 2 + b * beat, pan=0.25, gain=0.8)

violins(["F#5", "A5"], c["alive"] + bar * 2, c["night"] - c["alive"] - bar * 2, level=0.035)

# 3. Night: the band drops away; a few high glassy notes under a thin pad.
pad(["F#3", "A3", "D4"], c["night"], c["day2"] - c["night"], level=0.05, bright=600, attack=1.0, release=1.5)
for k, note in enumerate(["A5", "F#5", "D6", "A5"]):
    t0 = c["night"] + 0.6 + k * (c["day2"] - c["night"] - 1.0) / 4
    add(piano(note, vel=0.35, dur=6), t0, pan=0.4 - 0.25 * k, gain=0.6)

# 4. Day two: everything back, a step higher in energy.
swell(c["day2"] - 1.5, 1.5, level=0.014)
boom(c["day2"], level=0.5)
section(c["day2"], c["title"], [("G", G), ("A", A), ("F#m", Fsm), ("Bm", Bm)], 2, 1.1)

violins(["A5", "D6"], c["day2"] + 0.5, c["title"] - c["day2"] - 0.5, level=0.04)
for note, b, v in MOTIF:
    up = note[:-1] + str(int(note[-1]) + 1)
    add(bell(up, vel=0.22), c["day2"] + bar + b * beat, pan=-0.3)

# 5. The title: one last motif, resolving on D, and a long ring-out.
boom(c["title"], level=0.35)
pad(D[0] + ["D5"], c["title"], c["total"] - c["title"] - 1.0, level=0.10, bright=1300, attack=0.4, release=3.0)
sub("D2", c["title"], c["total"] - c["title"] - 1.0, level=0.10)
for k, note in enumerate(["D6", "A5", "F#6", "D7"]):
    add(bell(note, vel=0.16, dur=4), c["title"] + 0.3 + 4 * beat + k * beat / 2, pan=-0.4 + 0.25 * k)
for note, b, v in MOTIF[:4] + [("D5", 4, 0.5)]:
    add(piano(note, vel=v, dur=6), c["title"] + 0.3 + b * beat, pan=0.1)

# Room: a stereo hall made of decaying noise.
ir_len = int(3.2 * SR)
ti = np.arange(ir_len) / SR
irL = rng.normal(0, 1, ir_len) * np.exp(-ti * 2.1)
irR = rng.normal(0, 1, ir_len) * np.exp(-ti * 2.1)
sos = butter(1, 5000, btype="low", fs=SR, output="sos")
irL, irR = sosfilt(sos, irL), sosfilt(sos, irR)
irL /= np.sqrt((irL ** 2).sum())
irR /= np.sqrt((irR ** 2).sum())
wetL = fftconvolve(L, irL)[:N]
wetR = fftconvolve(R, irR)[:N]
mixL = L * 0.72 + wetL * 0.55
mixR = R * 0.72 + wetR * 0.55

# Tone: clear the rumble, take a little weight off the low end, and open up the top.
hp = butter(2, 32, btype="high", fs=SR, output="sos")
lo = butter(2, 110, btype="low", fs=SR, output="sos")
air = butter(2, 4500, btype="high", fs=SR, output="sos")
for ch in (mixL, mixR):
    ch[:] = sosfilt(hp, ch)
    ch[:] = ch - 0.35 * sosfilt(lo, ch) + 0.9 * sosfilt(air, ch)

end = int(TOTAL * SR)
fade = int(2.5 * SR)
mix = np.stack([mixL[:end], mixR[:end]], axis=1)
mix[-fade:] *= np.linspace(1, 0, fade)[:, None]
mix /= np.abs(mix).max() + 1e-9
mix = np.tanh(mix * 1.4) / np.tanh(1.4) * 0.89
sf.write(sys.argv[1], mix.astype(np.float32), SR, subtype="PCM_24")
print("wrote", sys.argv[1], round(len(mix) / SR, 2), "s")
