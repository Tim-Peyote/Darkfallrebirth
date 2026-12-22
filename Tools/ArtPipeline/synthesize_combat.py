"""Generate original combat Foley. Uses Python 3 and NumPy, no source recordings."""
from pathlib import Path
import wave
import numpy as np

OUT = Path(__file__).resolve().parents[2] / "Assets/Darkfall/Resources/Audio/Fx"
RATE = 44100
FAMILIES = (
    "Cleave", "Pierce", "Crush", "Guard", "Arrow", "Masonry", "Combust",
    "Rime", "Venom", "Wound", "ShatterWard", "BladeAir", "KnifeAir", "Rumble",
)


def render(name, seed):
    rng = np.random.default_rng(seed)
    t = np.arange(int(RATE * .96)) / RATE
    pitch = rng.uniform(.91, 1.08)
    signal = np.zeros_like(t)

    def layer(start, amp, decay, freq, drop=0, attack=.0008):
        a = np.maximum(0, t - start)
        env = np.minimum(1, a / attack) * np.exp(-a * decay)
        if freq < 0:
            # Smoothed, band-limited grit. Negative frequency encodes window width.
            n = int(-freq)
            window = np.hanning(n + 2)
            v = np.convolve(rng.standard_normal(len(t)), window, 'same') / np.linalg.norm(window)
            v -= .86 * np.roll(v, max(1, n // 2))
        else:
            phase = np.cumsum((freq + drop * np.exp(-a * 57)) * pitch * (2 * np.pi / RATE))
            v = np.sin(phase)
        signal[:] += amp * env * v

    def fragments(count, onset, size, metal=False):
        for d in np.sort(rng.uniform(0, size, count)):
            strength = rng.uniform(.09, .31) * (1 - .6 * d / size)
            f = rng.uniform(900, 4800) if metal else rng.uniform(230, 1020)
            layer(onset + d, strength, rng.uniform(24, 91), f, f * .13)
            layer(onset + d, strength, 112, -rng.integers(3, 21))

    def ring(base, gain, decay):
        for i, partial in enumerate([1., 1.481, 2.16, 3.275, 4.77]):
            layer(.003, gain / (i + 1)**.71, decay * (1 + i * .42), base * partial, 17)

    if name in ("BladeAir", "KnifeAir"):
        fast = name == "KnifeAir"
        for j in range(12):
            tau = .004 * j if fast else .007 * j
            layer(tau, .35, 40 if fast else 26, -max(2, 48 - j * 4), attack=.012)
        layer(.012, .32, 21, 256 if fast else 140, 496, .029)
        duration = .28
    else:
        heavy = name in ("Crush", "Rumble", "Combust")
        # A short contact transient, displaced low body, then material resonance.
        layer(.0, .56, 122, -4)
        layer(.001, .73, 56, -13)
        layer(.002, 1.05, 16 if heavy else 30, 65 if heavy else 111, 226)
        layer(.009, .5, 23, 167, 130)
        layer(.006, .85, 24, -77)
        duration = .44
        if name == "Cleave":
            layer(.012, .78, 36, -21)
            ring(616, .41, 12)
            fragments(9, .012, .096)
        elif name == "Pierce":
            layer(.002, .9, 54, -8)
            layer(.035, .46, 26, -42)
            ring(1069, .33, 23)
            fragments(6, .021, .081)
        elif name == "Crush":
            layer(.024, 1.09, 16, -106)
            layer(.026, .63, 22, 107, 86)
            fragments(21, .018, .22)
        elif name in ("Guard", "ShatterWard"):
            ring(521 if name == "Guard" else 871, .68, 7)
            ring(322, .39, 13)
            fragments(10 if name == "Guard" else 35, .03, .32, True)
            duration = .69
        elif name == "Arrow":
            layer(.0, .95, 72, -6)
            layer(.005, .42, 17, 347, 80)
            layer(.006, .27, 24, 818, -46)
            fragments(4, .014, .08)
        elif name == "Masonry":
            layer(.0, .96, 42, -10)
            ring(1371, .32, 18)
            fragments(23, .017, .27)
        elif name in ("Combust", "Rumble"):
            layer(.003, .71, 8, -87)
            layer(.016, .72, 6, -195)
            layer(.022, .67, 8, 58, 60)
            layer(.010, .53, 12, -18 if name == "Combust" else -55)
            fragments(38, .034, .44)
            duration = .8
        elif name == "Rime":
            ring(1221, .51, 10)
            fragments(42, .009, .33, True)
            duration = .58
        elif name == "Venom":
            layer(.006, .6, 14, -25)
            for d in rng.uniform(.005, .18, 19):
                layer(d, .22, 57, rng.uniform(310, 930), -241)
        elif name == "Wound":
            layer(.008, .93, 46, -32)
            layer(.039, .58, 23, -69)
            fragments(14, .005, .12)
    # Early reflections, no long effect tails to mask the next attack.
    for delay, gain in ((.023, .11), (.043, .08), (.068, .06), (.096, .035)):
        i = int(delay * RATE)
        signal[i:] += signal[:-i] * gain
    y = np.tanh(signal[:int(duration * RATE)] * .83)
    y -= y.mean()
    y[:16] *= np.linspace(0, 1, 16)
    y[-1024:] *= np.linspace(1, 0, 1024)
    return y * .74 / np.max(np.abs(y))


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True, parents=True)
    for index, name in enumerate(FAMILIES):
        for variant in range(3):
            y = render(name, 2341 + 31 * index + variant)
            with wave.open(str(OUT / f"{name}{variant}.wav"), "wb") as file:
                file.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
                file.writeframes((y * 32767).astype("<i2").tobytes())
