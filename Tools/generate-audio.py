"""Generate the game's audio bed with the Python standard library only.

Every clip is written as 16-bit mono WAV under Client/Assets/Resources/Audio, where Unity picks
it up as a Resource. Run from the repository root:  python Tools/generate-audio.py
"""
import math
import os
import random
import struct
import wave

RATE = 44100
OUT = os.path.join("Client", "Assets", "Resources", "Audio")
random.seed(7)


def write(name, samples):
    os.makedirs(OUT, exist_ok=True)
    peak = max(1e-6, max(abs(s) for s in samples))
    scale = 0.42 / peak
    data = b"".join(struct.pack("<h", int(max(-1.0, min(1.0, s * scale)) * 32767)) for s in samples)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as handle:
        handle.setnchannels(1)
        handle.setsampwidth(2)
        handle.setframerate(RATE)
        handle.writeframes(data)


def noise(count):
    return [random.uniform(-1, 1) for _ in range(count)]


def lowpass(samples, alpha):
    out, value = [], 0.0
    for sample in samples:
        value += alpha * (sample - value)
        out.append(value)
    return out


def env(count, attack, decay):
    attack = max(1, int(attack * RATE))
    tail = max(1, count - attack)
    return [min(1.0, i / attack) * math.exp(-3.2 * (i - attack) / tail) if i >= attack else i / attack
            for i in range(count)]


def step():
    count = int(0.11 * RATE)
    body = lowpass(noise(count), 0.18)
    return [sample * gain * 0.9 for sample, gain in zip(body, env(count, 0.002, 0.11))]


def gather():
    count = int(0.22 * RATE)
    out = []
    for i in range(count):
        t = i / RATE
        thump = math.sin(2 * math.pi * 165 * t) * math.exp(-16 * t)
        click = lowpass(noise(count), 0.5)[i] * math.exp(-60 * t) * 0.5
        out.append(thump + click)
    return out


def craft():
    count = int(0.34 * RATE)
    out = []
    for i in range(count):
        t = i / RATE
        bell = (math.sin(2 * math.pi * 880 * t) + 0.6 * math.sin(2 * math.pi * 1318 * t)) * math.exp(-11 * t)
        out.append(bell * 0.8)
    return out


def hit():
    count = int(0.18 * RATE)
    out = []
    grit = lowpass(noise(count), 0.35)
    for i in range(count):
        t = i / RATE
        thud = math.sin(2 * math.pi * 92 * t) * math.exp(-22 * t)
        out.append(thud + grit[i] * math.exp(-40 * t) * 0.7)
    return out


def coin():
    count = int(0.3 * RATE)
    out = []
    for i in range(count):
        t = i / RATE
        tone = math.sin(2 * math.pi * 1046 * t) * 0.7 + math.sin(2 * math.pi * 1568 * t) * 0.4
        out.append(tone * math.exp(-9 * t))
    return out


def ui():
    count = int(0.06 * RATE)
    return [math.sin(2 * math.pi * 660 * (i / RATE)) * math.exp(-40 * (i / RATE)) for i in range(count)]


def quest():
    notes = [523.25, 659.25, 783.99]
    out = []
    for index, note in enumerate(notes):
        start = int(index * 0.11 * RATE)
        length = int(0.3 * RATE)
        for i in range(length):
            t = i / RATE
            if index * start + i >= len(out) and index > 0:
                out.extend([0.0] * (start + i - len(out)))
            sample = (math.sin(2 * math.pi * note * t) + 0.35 * math.sin(4 * math.pi * note * t)) * math.exp(-6 * t)
            if start + i < len(out):
                out[start + i] += sample * 0.6
            else:
                out.append(sample * 0.6)
    return out


def ambience():
    # Soft wind plus two distant bird calls; looped with a short crossfade so the seam is silent.
    seconds = 6.0
    count = int(seconds * RATE)
    wind = lowpass(noise(count), 0.012)
    out = []
    for i in range(count):
        t = i / RATE
        breeze = wind[i] * (0.55 + 0.45 * math.sin(2 * math.pi * 0.06 * t))
        birds = 0.0
        for start, base in ((1.4, 2100.0), (4.1, 1750.0)):
            dt = t - start
            if 0.0 <= dt <= 0.28:
                birds += math.sin(2 * math.pi * (base - 900 * dt) * dt) * math.exp(-14 * dt) * 0.25
        out.append(breeze * 0.8 + birds)
    fade = int(0.05 * RATE)
    for i in range(fade):
        gain = i / fade
        out[i] *= gain
        out[-1 - i] *= gain
    return out


def tone(freq, dur, decay, gain=1.0, second=0.22):
    # Guitar-adjacent pluck: a sine with one soft octave above it, exponential body.
    count = int(dur * RATE)
    attack = max(1, int(0.008 * RATE))
    return [gain * (math.sin(2 * math.pi * freq * (i / RATE))
                    + second * math.sin(2 * math.pi * freq * 2 * (i / RATE)))
            * min(1.0, i / attack) * math.exp(-(i / RATE) / decay)
            for i in range(count)]


def place(canvas, start, clip, gain=1.0):
    offset = int(start * RATE)
    for i, value in enumerate(clip):
        index = offset + i
        if index < len(canvas):
            canvas[index] += value * gain


def pad(canvas, freq, gain, wobble=.13):
    # A warm sustained chord tone whose amplitude breathes very slowly.
    for i in range(len(canvas)):
        t = i / RATE
        canvas[i] += math.sin(2 * math.pi * freq * t) * gain \
            * (0.72 + 0.28 * math.sin(2 * math.pi * wobble * t + freq))


def loop_fade(samples, edge=.35):
    # Long soft fades so the loop point never clicks; the crossfade in the client covers the seam.
    fade = int(edge * RATE)
    for i in range(fade):
        gain = i / fade
        samples[i] *= gain
        samples[-1 - i] *= gain
    return samples


C = [261.63, 293.66, 329.63, 392.00, 440.00, 523.25]      # C-major pentatonic
Am = [220.00, 261.63, 293.66, 329.63, 392.00, 440.00]     # A-minor pentatonic


def melody(canvas, scale, steps, decay, gain, octave=1.0):
    # steps: (start seconds, scale index); rests are simply gaps.
    for start, note in steps:
        place(canvas, start, tone(scale[note] * octave, decay * 2.4, decay), gain)


def music_day():
    # Pastoral guitar loop: C-major pentatonic plucks over a quiet C-G pad. A fixed, gentle
    # sequence - it should sound like a tavern hearth, not a composition that demands attention.
    seconds = 22.0
    canvas = [0.0] * int(seconds * RATE)
    pad(canvas, 130.81, .020)   # C3
    pad(canvas, 98.00, .014, wobble=.09)   # G2
    pattern = [(0.0, 0), (0.9, 2), (1.6, 4), (2.4, 5), (3.2, 3), (4.1, 2), (4.9, 4),
               (5.8, 5), (6.6, 3), (7.4, 1), (8.3, 2), (9.1, 4), (9.9, 5), (10.7, 3),
               (11.5, 0), (12.4, 2), (13.2, 4), (14.0, 3), (14.8, 5), (15.6, 2),
               (16.5, 1), (17.3, 3), (18.1, 4), (18.9, 2), (19.7, 0)]
    melody(canvas, C, pattern, 1.35, .30)
    # one bright answering octave phrase late in the loop
    melody(canvas, C, [(12.0, 5), (13.0, 4), (14.0, 5), (15.0, 3)], 0.9, .12, octave=2.0)
    return loop_fade(canvas, .8)


def music_night():
    # Lullaby loop: sparse A-minor pentatonic bells over one deep warm pad, slower and quieter
    # than the day loop so sleep-time play does not hum with activity.
    seconds = 20.0
    canvas = [0.0] * int(seconds * RATE)
    pad(canvas, 110.00, .016, wobble=.07)   # A2
    pad(canvas, 164.81, .010, wobble=.11)   # E3
    pattern = [(0.0, 4), (1.4, 3), (2.7, 5), (4.1, 2), (5.4, 4), (6.8, 1), (8.2, 3),
               (9.5, 5), (10.9, 2), (12.3, 4), (13.7, 3), (15.1, 1), (16.4, 0)]
    melody(canvas, Am, pattern, 2.2, .20)
    return loop_fade(canvas, 1.2)


def night():
    # Night bed: cricket chirp trains over a very low hum, so the loop reads as "dark and quiet"
    # next to the wind-and-birds day bed instead of simply quieter.
    seconds = 6.0
    count = int(seconds * RATE)
    hum = lowpass(noise(count), 0.006)
    out = []
    for i in range(count):
        t = i / RATE
        value = hum[i] * 0.9
        for rate, base, phase in ((1.9, 4300.0, 0.0), (2.3, 3700.0, 0.7), (1.6, 5100.0, 1.3)):
            in_chirp = (t + phase) % (1.0 / rate)
            if in_chirp < 0.07:
                value += math.sin(2 * math.pi * base * t) * 0.15 * (1 - in_chirp / 0.07)
        out.append(value)
    fade = int(0.05 * RATE)
    for i in range(fade):
        gain = i / fade
        out[i] *= gain
        out[-1 - i] *= gain
    return out


write("step", step())
write("gather", gather())
write("craft", craft())
write("hit", hit())
write("coin", coin())
write("ui", ui())
write("quest", quest())
write("ambience", ambience())
write("night", night())
write("music_day", music_day())
write("music_night", music_night())
print("wrote 11 clips to", OUT)
