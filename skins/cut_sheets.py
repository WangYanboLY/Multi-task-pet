#!/usr/bin/env python3
"""Cut a theme's drawn sheets into one picture per pet and pose.

    python3 skins/cut_sheets.py <theme id> <folder with coords.json and its sheets> [scale]

coords.json lists nine [x, y, width, height] boxes per sheet: three pets, each
sleeping, noticing you and happy. The pets follow the order in skins.json. A whole
theme shares one scale, never too large for its tallest drawing. Every pose stands on
the bottom edge with its feet in the middle, so changing the pose never makes a pet
jump.
"""

import json
from pathlib import Path
import sys

import numpy as np
from PIL import Image
from scipy import ndimage
from scipy.cluster.vq import kmeans2
from scipy.spatial import cKDTree

HERE = Path(__file__).resolve().parent
CANVAS = (480, 360)
SCALE = 0.9
MARGIN = 2


def clean(picture):
    """Drop stray marks around the drawing but keep its soft outline."""
    pixels = np.array(picture)
    solid = pixels[..., 3] >= 128
    labels, count = ndimage.label(solid, structure=np.ones((3, 3)))
    sizes = ndimage.sum(solid, labels, range(1, count + 1))
    drawing = np.isin(labels, 1 + np.flatnonzero(sizes >= max(sizes) * 0.002))
    pixels[~ndimage.binary_dilation(drawing, iterations=3)] = 0
    pixels[pixels[..., 3] < 8] = 0
    return Image.fromarray(pixels)


def solid(picture):
    return np.array(picture)[..., 3] >= 128


def scale_for(drawings, wanted):
    """The wanted scale, or less if a drawing would not fit on the canvas."""
    height = max(np.ptp(np.flatnonzero(solid(drawing).any(1))) + 1 for drawing in drawings)
    width = max(np.ptp(np.flatnonzero(solid(drawing).any(0))) + 1 for drawing in drawings)
    return min(wanted, (CANVAS[0] - 2 * MARGIN) / width, (CANVAS[1] - 2 * MARGIN) / height)


def stand(picture, scale, beside=None):
    """Place the drawing on the canvas: feet in the middle, or in step with another pose."""
    picture = picture.resize([round(length * scale) for length in picture.size], Image.LANCZOS)
    mask = solid(picture)
    rows, columns = np.flatnonzero(mask.any(1)), np.flatnonzero(mask.any(0))
    top, bottom = CANVAS[1] - rows[-1] - 1, rows[-1] + 1
    feet = np.flatnonzero(mask[bottom - max(1, round((bottom - rows[0]) * 0.06)):bottom].any(0))
    # Long tails and ears may not fit when the feet are centered.
    lowest, highest = MARGIN - columns[0], CANVAS[0] - MARGIN - 1 - columns[-1]
    left = min(max(round(CANVAS[0] / 2 - (feet[0] + feet[-1] + 1) / 2), lowest), highest)

    def placed(left):
        canvas = Image.new("RGBA", CANVAS)
        canvas.paste(picture, (int(left), int(top)))
        return canvas

    if beside is not None:
        other = solid(beside)
        left = max(range(max(lowest, left - 40), min(highest, left + 40) + 1),
                   key=lambda left: (solid(placed(left)) & other).sum())
    return placed(left)


def save(picture, path):
    """Store the picture with a palette of its own, less than half the size."""
    pixels = np.array(picture).astype(np.float32)
    pixels[..., :3] *= pixels[..., 3:] / 255
    shape, pixels = pixels.shape[:2], pixels.reshape(-1, 4)
    drawn = pixels[:, 3] > 0
    sample = np.random.default_rng(0).choice(pixels[drawn], 12_000)
    colors, _ = kmeans2(sample, 255, iter=12, minit="++", seed=0)
    index = np.zeros(len(pixels), np.uint8)
    index[drawn] = 1 + cKDTree(colors).query(pixels[drawn])[1]
    alpha = colors[:, 3:].clip(1, 255)
    palette = np.vstack([np.zeros(4), np.hstack([(colors[:, :3] * 255 / alpha).clip(0, 255), alpha])]).round().astype(np.uint8)
    result = Image.fromarray(index.reshape(shape), "P")
    result.putpalette(palette[:, :3].tobytes())
    path.parent.mkdir(parents=True, exist_ok=True)
    result.save(path, optimize=True, transparency=palette[:, 3].tobytes())


def main(theme_id, folder, scale=SCALE):
    folder = Path(folder)
    manifest = json.loads((HERE / "skins.json").read_text(encoding="utf-8"))
    pets = [pet["id"] for theme in manifest["themes"] if theme["id"] == theme_id for pet in theme["pets"]]
    boxes = [(sheet, box) for sheet, rows in json.loads((folder / "coords.json").read_text()).items() for box in rows]
    if len(boxes) != len(pets) * 3:
        sys.exit("{} boxes for {} pets".format(len(boxes), len(pets)))
    sheets = {sheet: Image.open(folder / (sheet + ".png")).convert("RGBA") for sheet, _ in boxes}
    drawings = [clean(sheets[sheet].crop((x, y, x + width, y + height))) for sheet, (x, y, width, height) in boxes]
    scale = scale_for(drawings, float(scale))
    for index, pet in enumerate(pets):
        sleep, idle, hop = drawings[index * 3:index * 3 + 3]
        idle = stand(idle, scale)
        for pose, picture in (("sleep", stand(sleep, scale)), ("idle", idle), ("hop", stand(hop, scale, beside=idle))):
            save(picture, HERE / theme_id / pet / (pose + ".png"))


if __name__ == "__main__":
    main(*sys.argv[1:])
