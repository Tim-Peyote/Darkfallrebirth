"""Rebuild 18 original mono effects in Resources/Audio/Fx. Requires NumPy."""

import wave
from pathlib import Path

import numpy as np

output = Path(__file__).resolve().parents[2] / "Assets/Darkfall/Resources/Audio/Fx"
rate = 44100


def write(name, s):
    s = s - np.mean(s)
    s = s / np.max(np.abs(s)) * 0.56
    s[-512:] *= np.linspace(1.0, 0.0, 512)
    with wave.open(str(output / (name + ".wav")), "wb") as f:
        f.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        f.writeframes((s * 32767).astype("<i2").tobytes())
    print(name, len(s) / rate, np.sqrt((s * s).mean()))


def wave_at(freq):
    return np.sin(np.cumsum(freq) * 2 * np.pi / rate)


def synthesize_cues():
    output.mkdir(exist_ok=True, parents=True)
    rng = np.random.default_rng(42)

    def noise(n):
        x = rng.normal(size=len(t))
        return np.convolve(x, np.hanning(n), "same") / n**0.5

    t = np.arange(int(rate * 0.34)) / rate
    s = 0
    for k in range(1, 9):
        s += (
            wave_at((207 + 115 * np.exp(-t * 40)) * k * (1 + k * 0.003))
            * np.exp(-t * (16 + 5 * k))
            / k**0.66
        )
    s += noise(6) * 2.1 * np.exp(-t * 225) + noise(14) * 0.76 * np.exp(
        -(((t - 0.072) / 0.05) ** 2)
    )
    write("BowRelease", s * np.minimum(1, t / 0.001))
    t = np.arange(int(rate * 0.42)) / rate
    s = (noise(31) + 0.42 * noise(10)) * np.exp(-(((t - 0.07) / 0.061) ** 2))
    for start in [0.008, 0.024, 0.056, 0.084, 0.109, 0.138, 0.187, 0.246]:
        a = np.maximum(0, t - start)
        s += (
            wave_at(rng.uniform(410, 1250) * (1 - 0.58 * np.exp(-a * 92)))
            * np.exp(-a * 55)
            * np.minimum(1, a / 0.0025)
            * rng.uniform(0.24, 1.05)
        )
    s += wave_at(80 + 310 * np.exp(-t * 14)) * 0.25 * np.exp(-t * 6)
    write("Spit", s * np.minimum(1, t / 0.003))

    def event(name, duration, parts):
        nonlocal t
        t = np.arange(int(rate * duration)) / rate
        y = np.zeros_like(t)
        for delay, freq, decay, gain in parts:
            a = np.maximum(0, t - delay)
            env = np.minimum(1, a / 0.0025) * np.exp(-decay * a)
            if freq < 0:
                v = noise(int(-freq))
            else:
                v = wave_at(
                    freq * (1 + 0.018 * np.sin(a * 31) + 0.03 * np.exp(-a * 27))
                )
                v += 0.22 * wave_at(freq * 2.013 * np.ones(len(a))) + 0.08 * wave_at(
                    freq * 3.93 * np.ones(len(a))
                )
            y += v * env * gain
        for i in [int(0.031 * rate), int(0.047 * rate), int(0.081 * rate)]:
            y[i:] += 0.088 * y[:-i]
        write(name, np.tanh(y * 0.78))

    event(
        "Latch",
        0.39,
        [
            (0, 143, 41, 0.63),
            (0, -15, 69, 1.3),
            (0.072, 333, 21, 0.39),
            (0.071, -9, 58, 1),
            (0.073, 1093, 17, 0.16),
        ],
    )
    event(
        "StoneGate",
        0.93,
        [
            (0, -33, 34, 1.4),
            (0, 82, 15, 0.47),
            (0.075, -109, 4, 1.24),
            (0.088, 53, 4, 0.64),
            (0.18, 186, 6, 0.22),
            (0.27, 194, 10, 0.21),
            (0.342, 65, 11, 0.74),
            (0.345, -39, 18, 1.4),
            (0.345, 411, 11, 0.11),
        ],
    )
    event(
        "Coffer",
        0.57,
        [
            (0, 124, 27, 0.56),
            (0, -19, 52, 1.5),
            (0.04, 778, 23, 0.29),
            (0.083, -43, 18, 0.91),
            (0.109, 197, 17, 0.24),
            (0.13, 244, 11, 0.27),
            (0.153, 233, 12, 0.16),
            (0.301, 101, 17, 0.5),
            (0.296, -41, 25, 0.82),
        ],
    )
    event(
        "Coin",
        0.48,
        [
            (0, 1218, 23, 0.28),
            (0, 2450, 24, 0.12),
            (0.01, -7, 63, 0.3),
            (0.073, 1840, 14, 0.32),
            (0.076, 2960, 19, 0.12),
            (0.093, 1831, 12, 0.13),
        ],
    )
    event(
        "Seal",
        1.25,
        [
            (0, 52, 4, 0.64),
            (0, -53, 7, 1),
            (0.024, 110, 4, 0.44),
            (0.024, 221, 5, 0.24),
            (0.058, 327, 3, 0.18),
            (0.067, 438, 5, 0.14),
            (0.09, 554, 5, 0.11),
            (0.16, 657, 3, 0.12),
        ],
    )
    event(
        "Ward",
        0.59,
        [
            (0, 730, 12, 0.35),
            (0, 340, 15, 0.4),
            (0, -12, 28, 0.7),
            (0.026, 1466, 9, 0.16),
            (0.047, 1098, 8, 0.14),
        ],
    )
    event(
        "MimicSnap",
        0.52,
        [
            (0, 69, 18, 0.8),
            (0, -23, 18, 1.3),
            (0.07, 133, 24, 0.6),
            (0.094, -13, 29, 0.92),
            (0.12, 118, 15, 0.77),
            (0.17, 103, 10, 0.6),
            (0.19, -40, 13, 0.83),
        ],
    )
    event("Focus", 0.14, [(0, 566, 45, 0.28), (0, -13, 62, 0.45), (0, 1144, 37, 0.11)])
    event(
        "Press",
        0.225,
        [
            (0, -15, 52, 0.95),
            (0, 168, 26, 0.76),
            (0.026, 511, 28, 0.23),
            (0.029, 256, 22, 0.24),
        ],
    )
    event(
        "StepStoneA",
        0.224,
        [
            (0, 89, 36, 0.48),
            (0, -44, 37, 0.94),
            (0.015, -9, 44, 0.39),
            (0.066, -17, 33, 0.3),
        ],
    )
    event(
        "StepStoneB",
        0.24,
        [
            (0, -57, 34, 1.3),
            (0, 107, 48, 0.46),
            (0.028, -16, 48, 0.58),
            (0.066, -15, 27, 0.23),
        ],
    )
    event(
        "StepWet",
        0.33,
        [
            (0, -46, 31, 0.94),
            (0.015, -12, 28, 0.66),
            (0.04, 532, 54, 0.18),
            (0.07, 890, 69, 0.15),
            (0.073, -7, 24, 0.32),
            (0.13, 1209, 52, 0.10),
        ],
    )
    event(
        "StepMetal",
        0.29,
        [
            (0, 87, 28, 0.49),
            (0, -34, 44, 0.88),
            (0.017, -10, 51, 0.38),
            (0.023, 499, 18, 0.23),
            (0.028, 1067, 22, 0.1),
        ],
    )
    event(
        "Rite",
        1.18,
        [
            (0, 147, 5, 0.38),
            (0, -42, 20, 0.75),
            (0.017, 220, 4, 0.29),
            (0.042, 443, 5, 0.18),
            (0.068, 293, 3, 0.28),
            (0.093, 734, 5, 0.08),
            (0.175, 881, 5, 0.09),
        ],
    )
    event(
        "Impact",
        0.30,
        [
            (0, -9, 57, 1.24),
            (0, 99, 29, 0.88),
            (0.02, 213, 31, 0.31),
            (0.008, -31, 26, 0.8),
            (0.039, 618, 21, 0.19),
        ],
    )
    event(
        "Threat",
        0.49,
        [
            (0, -73, 9, 1.3),
            (0, 103, 8, 0.51),
            (0.084, 110, 8, 0.48),
            (0.147, 127, 11, 0.45),
            (0.202, 147, 14, 0.46),
            (0.245, -25, 19, 0.62),
        ],
    )


if __name__ == "__main__":
    synthesize_cues()
