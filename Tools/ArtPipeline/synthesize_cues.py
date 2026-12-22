"""Rebuild original mono effects and five seamless chapter ambience tracks in Resources/Audio/Fx. Requires NumPy."""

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

    # Different resonant bodies, then smaller fragments making staggered contacts.
    for name, base, grit, tail, partials in [
        ("Clay", 390, 18, 26, [1, 1.52, 2.38, 4.7]),
        ("Censer", 182, 11, 8, [1, 2.71, 4.35, 7.23]),
        ("Porcelain", 812, 6, 22, [1, 1.73, 2.94, 3.8]),
        ("Husk", 143, 26, 41, [1, 1.15, 1.53, 1.87]),
        ("Shards", 987, 5, 11, [1, 1.41, 2.12, 3.33]),
    ]:
        parts = [(0, -grit, 33, 1.25), (0, 91, 19, 0.58), (0.014, -7, 63, 0.56)]
        for i, k in enumerate(partials):
            parts.append((0.007 * i, k * base, tail + i * 1.7, 0.45 / (1 + i * 0.35)))
        for j in range(13):
            delay = 0.06 + 0.31 * (j / 13) ** 1.4 + rng.uniform(0, 0.026)
            amp = 0.44 * (1 - j / 15)
            parts.extend(
                [
                    (delay, -grit, 105, amp * 1.8),
                    (delay, base * rng.uniform(1.3, 4), tail * 1.75, amp),
                ]
            )
        event(name, 0.94, parts)
    event(
        "StepBriar",
        0.32,
        [
            (0, -33, 34, 1),
            (0, 82, 29, 0.46),
            (0.04, -20, 32, 0.5),
            (0.057, -8, 95, 0.5),
            (0.074, -11, 110, 0.62),
            (0.081, 405, 69, 0.19),
            (0.113, -6, 66, 0.31),
        ],
    )
    event(
        "StepGlass",
        0.36,
        [
            (0, -23, 41, 0.93),
            (0, 129, 32, 0.6),
            (0.042, -14, 39, 0.63),
            (0.056, 1247, 22, 0.135),
            (0.101, 1661, 31, 0.1),
            (0.12, -6, 39, 0.12),
        ],
    )
    event(
        "Brand",
        0.79,
        [
            (0, -44, 7, 1.6),
            (0.008, -15, 12, 0.54),
            (0.02, 96, 7, 0.55),
            (0.057, 147, 8, 0.35),
            (0.11, 313, 10, 0.21),
            (0.13, -7, 22, 0.27),
            (0.17, -12, 15, 0.2),
        ],
    )
    event(
        "Rupture",
        0.71,
        [
            (0, -32, 23, 1.2),
            (0, 97, 9, 0.7),
            (0.012, 67, 7, 0.74),
            (0.035, -7, 16, 0.47),
            (0.096, 187, 12, 0.26),
            (0.17, -23, 12, 0.42),
            (0.18, 62, 7, 0.39),
        ],
    )
    event(
        "KillingBlow",
        0.45,
        [
            (0, -7, 70, 1.4),
            (0, 129, 22, 0.51),
            (0.015, -22, 27, 1.4),
            (0.031, 83, 12, 0.69),
            (0.062, 71, 13, 0.44),
            (0.081, 539, 16, 0.18),
            (0.103, -8, 24, 0.25),
        ],
    )

    # Circular, band-limited noise. Integer Fourier bins keep both the wave
    # and its first difference continuous across the loop boundary.
    duration = 13
    n = duration * rate
    t = np.arange(n) / rate
    hz = np.fft.rfftfreq(n, 1 / rate)

    def bed(center, width):
        spectrum = rng.normal(size=len(hz)) + 1j * rng.normal(size=len(hz))
        spectrum *= np.exp(-0.5 * ((hz - center) / width) ** 2)
        spectrum[hz < 34] = 0
        layer = np.fft.irfft(spectrum)
        return layer / layer.std()

    def tide(k, phase=0):
        return 0.5 + 0.5 * np.sin(t * (2 * np.pi * k / duration) + phase)

    for index, (fundamental, upper, events) in enumerate(
        [(81, 417, 7), (58, 196, 57), (69, 930, 26), (95, 1420, 37), (49, 610, 9)]
    ):
        air = bed(fundamental, 23) * (0.23 + 0.53 * tide(2, index))
        air += bed(fundamental * 1.51, 5) * (0.16 + 0.27 * tide(3))
        air += bed(upper, upper * 0.23) * (0.04 + 0.09 * tide(5, index))
        air += bed(107, 0.62) * (0.18 * tide(1, index))
        for _ in range(events):
            start = rng.integers(n)
            u = np.arange(rate) / rate
            f = upper * rng.uniform(0.51, 1.76)
            if index == 2:
                click = wave_at(f * (1 - 0.39 * np.exp(-u * 97))) * np.exp(-u * 27)
            elif index in (1, 3):
                click = (
                    np.convolve(
                        rng.normal(size=rate),
                        np.hanning(9 if index == 1 else 21),
                        "same",
                    )
                    * 0.28
                    * np.exp(-u * rng.uniform(17, 70))
                )
            else:
                click = wave_at(f * (1 + 0.015 * np.exp(-u * 9))) * np.exp(-u * 5)
            click *= np.minimum(1, u * 215) * np.minimum(1, (1 - u) * 30)
            air[(start + np.arange(rate)) % n] += click * rng.uniform(0.35, 2.2)
        air -= air.mean()
        air *= 0.065 / air.std()
        assert np.max(np.abs(air)) < 0.96
        with wave.open(str(output / f"Ambience{index + 1}.wav"), "wb") as stream:
            stream.setparams((1, 2, rate, 0, "NONE", "not compressed"))
            stream.writeframes((air * 32767).astype("<i2").tobytes())


if __name__ == "__main__":
    synthesize_cues()
