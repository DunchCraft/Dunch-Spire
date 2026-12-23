"""Synthesise the game's sound effects (the web game only has oscillator beeps). Writes 44.1 kHz mono WAVs.

    python forge_sfx.py
"""
import wave
from pathlib import Path

import numpy as np

RATE = 44100
OUT = Path(__file__).resolve().parents[2] / "Assets" / "_Spire" / "Art" / "Audio"
rng = np.random.default_rng(7)


def t(seconds):
    return np.arange(int(RATE * seconds)) / RATE


def env(x, attack, decay):
    return np.minimum(1.0, x / max(attack, 1e-4)) * np.exp(-np.maximum(0.0, x - attack) / decay)


def band(noise, low, high):
    spectrum = np.fft.rfft(noise)
    f = np.fft.rfftfreq(len(noise), 1 / RATE)
    spectrum *= np.exp(-((f - (low + high) / 2) / ((high - low) / 2)) ** 4)
    return np.fft.irfft(spectrum, len(noise))


def noise(x, low, high):
    n = band(rng.standard_normal(len(x)), low, high)
    return n / (np.abs(n).max() + 1e-9)


def sine(x, f0, f1=None):
    f = f0 if f1 is None else f0 * (f1 / f0) ** (x / x[-1])
    return np.sin(2 * np.pi * np.cumsum(np.broadcast_to(f, x.shape)) / RATE)


def bell(x, partials, decay):
    return sum(a * sine(x, f) * np.exp(-x / (decay * d)) for f, a, d in partials) * np.minimum(1, x / 0.002)


def delayed(total, sound, at):
    out = np.zeros(int(RATE * total))
    i = int(RATE * at)
    n = min(len(sound), len(out) - i)
    out[i:i + n] = sound[:n]
    return out


def attack():
    x = t(0.34)
    whoosh = noise(x, 700, 5200) * np.exp(-((x - 0.07) / 0.045) ** 2)
    hit = delayed(0.34, sine(t(0.2), 170, 55) * env(t(0.2), 0.002, 0.05) + noise(t(0.2), 100, 1800) * env(t(0.2), 0.001, 0.025), 0.1)
    return 0.55 * whoosh + hit


def spell():
    x = t(0.6)
    rise = sum(sine(x, f, f * 2.1) * a for f, a in [(320, 0.5), (483, 0.35), (645, 0.25)])
    sparkle = noise(x, 3500, 9000) * (0.5 + 0.5 * sine(x, 23))
    return (rise * 0.8 + sparkle * 0.35) * env(x, 0.09, 0.16)


def draw():
    x = t(0.14)
    return noise(x, 1800, 7500) * env(x, 0.012, 0.03)


def block():
    x = t(0.45)
    clang = bell(x, [(523, 0.5, 1.0), (1187, 0.45, 0.8), (1873, 0.3, 0.6), (2891, 0.2, 0.4), (4210, 0.12, 0.3)], 0.13)
    return clang + noise(x, 1500, 6000) * env(x, 0.001, 0.012)


def coin():
    a = bell(t(0.45), [(2093, 0.6, 1.0), (3136, 0.35, 0.7), (4699, 0.2, 0.5)], 0.09)
    b = bell(t(0.45), [(2637, 0.6, 1.0), (3951, 0.35, 0.7), (5274, 0.2, 0.5)], 0.13)
    return delayed(0.55, a, 0.0) + delayed(0.55, b, 0.085)


def horn():
    def blast(seconds, f):
        x = t(seconds)
        wobble = 1 + 0.004 * sine(x, 5.2)
        tone = sum(sine(x, f * k * wobble) / k ** 1.15 for k in range(1, 14))
        swell = np.minimum(1, x / 0.11) * np.minimum(1, (seconds - x) / 0.25)
        return tone * swell + noise(x, 200, 900) * 0.12 * swell
    return delayed(1.9, blast(0.75, 110), 0.0) + delayed(1.9, blast(1.45, 82.4), 0.42)


def click():
    x = t(0.06)
    return sine(x, 900, 420) * env(x, 0.001, 0.012)


def heal():
    x = t(0.9)
    return (bell(x, [(523.25, 0.5, 1.0), (659.25, 0.4, 0.9), (783.99, 0.35, 0.8), (1046.5, 0.25, 0.6)], 0.28)) * np.minimum(1, x / 0.05)


def victory():
    notes = [(392.0, 0.0), (523.25, 0.16), (659.25, 0.32), (783.99, 0.5)]
    out = np.zeros(int(RATE * 1.9))
    for f, at in notes:
        x = t(1.3)
        tone = sum(sine(x, f * k) / k ** 1.6 for k in range(1, 8)) * env(x, 0.02, 0.45)
        out += delayed(1.9, tone, at)
    return out


def defeat():
    out = np.zeros(int(RATE * 2.2))
    for f, at in [(220.0, 0.0), (207.65, 0.45), (164.81, 0.9)]:
        x = t(1.2)
        tone = sum(sine(x, f * k) / k ** 1.4 for k in range(1, 8)) * env(x, 0.05, 0.4)
        out += delayed(2.2, tone, at)
    return out


def save(name, sound, peak):
    sound = sound / (np.abs(sound).max() + 1e-9) * peak
    fade = int(RATE * 0.008)
    sound[-fade:] *= np.linspace(1, 0, fade)
    with wave.open(str(OUT / f"sfx_{name}.wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes((sound * 32767).astype("<i2").tobytes())


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    everything = {"attack": (attack, 0.8), "spell": (spell, 0.6), "draw": (draw, 0.35), "block": (block, 0.6),
                  "coin": (coin, 0.55), "horn": (horn, 0.8), "click": (click, 0.35), "heal": (heal, 0.55),
                  "victory": (victory, 0.7), "defeat": (defeat, 0.7)}
    for name, (make, peak) in everything.items():
        save(name, make(), peak)
    print(f"{len(everything)} effects -> {OUT}")
