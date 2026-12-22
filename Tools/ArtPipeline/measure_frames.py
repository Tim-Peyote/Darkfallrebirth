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


def champion(path):
    """The column gutters move with the weapons. Register torso and feet independently."""
    a = alpha(path)
    h, w = a.shape
    if (w, h) != (1610, 977):
        raise ValueError(f"{path.name}: update reviewed grip and baseline locations")
    # Left/right profiles keep their original handedness. A raised weapon often extends
    # to the next band. Measure body size on the ready pose, excluding that weapon.
    bands, bases, heights, pivots = {
        "hero-mage": (
            [0, 240, 469, 705, 977],
            [237, 466, 702, 958],
            [224, 207, 208, 222],
            [
                [137, 331, 525, 721, 916, 1107, 1291, 1498],
                [112, 307, 501, 699, 895, 1076, 1270, 1486],
                [123, 321, 520, 711, 914, 1103, 1320, 1510],
                [120, 312, 511, 705, 901, 1080, 1278, 1492],
            ],
        ),
        "hero-warrior": (
            [0, 239, 477, 711, 977],
            [237, 471, 706, 950],
            [214, 215, 211, 217],
            [
                [115, 310, 505, 702, 902, 1095, 1295, 1498],
                [104, 301, 501, 698, 902, 1099, 1291, 1505],
                [122, 317, 517, 720, 918, 1100, 1325, 1515],
                [112, 313, 509, 707, 901, 1096, 1290, 1497],
            ],
        ),
        "hero-rogue": (
            [0, 241, 475, 705, 977],
            [236, 468, 697, 948],
            [229, 220, 213, 230],
            [
                [121, 318, 515, 713, 916, 1102, 1299, 1502],
                [113, 309, 507, 705, 915, 1092, 1299, 1503],
                [119, 326, 523, 717, 922, 1110, 1319, 1518],
                [120, 314, 512, 714, 914, 1102, 1297, 1501],
            ],
        ),
    }[path.stem]
    frames = []
    for row, (top, bottom) in enumerate(itertools.pairwise(bands)):
        xs = split(a[top:bottom].sum(axis=0), 8, 0.21)
        for col, (x0, x1) in enumerate(itertools.pairwise(xs)):
            if not a[top:bottom, x0:x1].any():
                raise ValueError(f"{path.name}: missing {row}, {col}")
            frames.extend(
                [
                    x0,
                    h - bottom,
                    x1 - x0,
                    bottom - top,
                    pivots[row][col] - x0,
                    bottom - bases[row],
                    heights[row],
                ]
            )
    return {"id": path.stem, "width": w, "height": h, "frames": frames}


def idle(path):
    # The tips of the cape move in the wind. Align the stance by the two soles.
    mask = alpha(path)
    h, w = mask.shape
    frames = []
    for y0, y1 in itertools.pairwise(split(mask.sum(axis=1), 4)):
        band = mask[y0:y1]
        xs = split(band.sum(axis=0), 4)
        height = round(
            np.median(
                [
                    upright(band[:, left:right])[2]
                    for left, right in itertools.pairwise(xs)
                ]
            )
        )
        for left, right in itertools.pairwise(xs):
            cell = band[:, left:right]
            sole = int(np.where(cell)[0].max())
            feet = np.where(cell[sole - 14 : sole + 1])[1]
            cx = round((float(np.min(feet)) + float(np.max(feet))) * 0.5)
            frames.extend(
                [left, h - y1, right - left, y1 - y0, cx, y1 - y0 - sole, height]
            )
    return {"id": path.stem, "width": w, "height": h, "frames": frames}


def strike(path):
    # All six poses share one scale. A raised blade and a low lunge must not
    # respectively shrink and enlarge the body. Align the stance at ground level.
    mask = alpha(path)
    h, w = mask.shape
    frames, corners = [], []
    for row, (top, bottom) in enumerate(itertools.pairwise(split(mask.sum(axis=1), 3))):
        band = mask[top:bottom]
        edges = split(band.sum(axis=0), 6)
        height = round(np.mean([upright(band[:, :edges[1]])[2], upright(band[:, edges[-2]:])[2]]))
        for col, (x0, x1) in enumerate(itertools.pairwise(edges)):
            # The extended blade and the next pose's trailing foot overlap in X
            # only. Give each a stepped mesh instead of cutting through either.
            if row == 1 and col in (2, 3) and band[:, edges[3]].any():
                cut = round(len(band) * .5)
                tip = split(band[:cut].sum(axis=0), 6)[3]
                foot = split(band[cut:].sum(axis=0), 6)[3]
                if not foot < tip or band[:cut, tip].any() or band[cut:, foot].any():
                    raise ValueError(f"{path.name}: inspect the extended blade")
                if col == 2:
                    x1 = tip
                else:
                    x0 = foot
                corners.extend([row * 6 + col, tip - foot if col == 2 else foot - tip, bottom - top - cut])
            cell = band[:, x0:x1]
            cx, sole, _ = upright(cell)
            frames.extend([x0, h - bottom, x1 - x0, bottom - top, round(cx),
                           bottom - top - round(sole), height])
    return {"id": path.stem, "width": w, "height": h, "frames": frames, "corners": corners}


if __name__ == "__main__":
    data = [
        creature(f)
        for f in sorted((base / "Sprites/Directional").glob("*.png"))
        if f.stem.startswith(("enemy-", "creature-"))
    ]
    data.extend(
        champion(base / "Sprites/Directional" / f"hero-{h}.png")
        for h in ["mage", "warrior", "rogue"]
    )
    data.extend(
        idle(base / "Sprites/Directional" / f"hero-{h}-idle.png")
        for h in ["mage", "warrior", "rogue"]
    )
    data.extend(
        strike(base / "Sprites/Directional" / f"hero-{h}-strike.png")
        for h in ["mage", "warrior", "rogue"]
    )
    (base / "Data/frame-metrics.json").write_text(
        '{"sheets":[\n'
        + ",\n".join(json.dumps(s, separators=(",", ":")) for s in data)
        + "\n]}\n"
    )
    print(len(data), "checked layouts")
