"""Measure foot anchors and cell edges. Source art is read-only. Requires NumPy and Pillow."""

import itertools
import json
from pathlib import Path

import numpy as np
from PIL import Image

base = Path(__file__).resolve().parents[2] / "Assets/Darkfall/Resources"


def split(hist, n, swing=0.26):
    step = len(hist) / n
    result = [0]
    for i in range(1, n):
        centre = i * step
        candidates = np.arange(
            round(centre - swing * step), round(centre + swing * step)
        )
        # Prefer clear gutters over the mechanical cell boundary; prefer local minima to blank tails.
        score = (hist[candidates] + hist[candidates + 1] + hist[candidates - 1]) + abs(
            candidates - centre
        ) / step
        result.append(int(candidates[np.argmin(score)]))
    return result + [len(hist)]


def alpha(f):
    return np.asarray(Image.open(f).convert("RGBA"))[:, :, 3] > 110


def upright(mask):
    y, x = np.where(mask)
    if not len(x):
        raise ValueError("missing body")
    hi, lo = np.percentile(y, [0.12, 99.86])
    # Middle torso, deliberately ignoring toes and protruding weapons.
    center = np.median(x[(y > hi + 0.34 * (lo - hi)) & (y < hi + 0.72 * (lo - hi))])
    return np.array([center, lo, lo - hi])


def creature(f):
    a = alpha(f)
    h, w = a.shape
    cols, rows = (4, 3) if f.name.startswith("creature") else (8, 4)
    if a.mean() > 0.72:
        raise ValueError(f.name + " has a matte")
    ys = split(a.sum(axis=1), rows)
    frames = []
    for row, (y0, y1) in enumerate(itertools.pairwise(ys)):
        band = a[y0:y1]
        xs = split(band.sum(axis=0), cols)
        measurements = np.array(
            [upright(band[:, x0:x1]) + [x0, 0, 0] for x0, x1 in itertools.pairwise(xs)]
        )
        ordinary = measurements[: 3 if cols == 4 else 4]
        height = np.median(ordinary[:, 2])
        baseline = np.median(ordinary[:, 1])
        for col, (x0, x1) in enumerate(itertools.pairwise(xs)):
            mx, my, _mh = measurements[col]
            weight = 0.94 if col < 4 else 0.82
            cx = np.clip(mx, col * w / cols + 0.20 * w / cols, (col + 0.80) * w / cols)
            cy = (
                baseline
                + np.clip(my - baseline, -height * 0.075, height * 0.05) * weight
            )
            # The spitter's striking silhouette includes flying acid. Keep its body at rest.
            if f.stem == "creature-spitter" and col == 3:
                cy = baseline
                cx = [1275, 1180, 1270][row]
            if f.stem == "creature-orc" and row == 1 and col == 3:
                cx = 1203
            if f.stem == "creature-assassin" and row == 1 and col == 3:
                cx = 1242
            frames.extend(
                [
                    x0,
                    h - y1,
                    x1 - x0,
                    y1 - y0,
                    round(cx - x0),
                    round(y1 - y0 - cy),
                    round(height),
                ]
            )
    return {"id": f.stem, "width": w, "height": h, "frames": frames}


def hero(path):
    frames = []
    for motion, count in [("idle", 4), ("walk", 4), ("attack", 3), ("hurt", 2)]:
        for i in range(1, count + 1):
            f = path / f"{motion}_{i}.png"
            if motion == "idle" and path.name == "left":
                f = path / "idle.png"
            a = alpha(f)
            h, _w = a.shape
            cx, cy, mh = upright(a) * 256 / h
            frames.append([round(cx), round(256 - cy), round(mh)])
    measures = np.array(frames)
    height = int(np.median(measures[:8, 2]))
    for i, frame in enumerate(frames):
        frame[2] = height
        if i >= 8:
            frame[0] = round(frame[0] * 0.87 + frames[0][0] * 0.13)
    return {
        "id": path.parent.name + "/" + path.name,
        "width": 256,
        "height": 256,
        "frames": [x for f in frames for x in f],
    }


if __name__ == "__main__":
    data = [
        creature(f)
        for f in sorted((base / "Sprites/Directional").glob("*.png"))
        if f.stem.startswith(("enemy-", "creature-"))
    ]
    data.extend(
        hero(base / "Sprites/Characters" / h / d)
        for h in ["mage", "warrior", "rogue"]
        for d in ["up", "down", "right", "left"]
    )
    (base / "Data/frame-metrics.json").write_text(
        '{"sheets":[\n'
        + ",\n".join(json.dumps(s, separators=(",", ":")) for s in data)
        + "\n]}\n"
    )
    print(len(data), "checked layouts")
