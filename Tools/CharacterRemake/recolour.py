"""Carry a painted recolour over to a remade model's texture, for the pets that are a recoloured enemy.

python recolour.py PAINTED PAINTED_RECOLOURED MODEL_ALBEDO OUT

The two paintings must match pixel for pixel. A colour table is read off them and applied to the model's albedo.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

SIDE = 24


def table(before, after):
    """SIDE^3 colours: what each colour of the first painting became in the second."""
    a = np.array(Image.open(before).convert('RGBA'), np.float32)
    b = np.array(Image.open(after).convert('RGBA'), np.float32)
    assert a.shape == b.shape, 'the two paintings differ in size'
    solid = (a[..., 3] > 200) & (b[..., 3] > 200)
    src, dst = a[solid][:, :3], b[solid][:, :3]
    cell = np.round(src / 255 * (SIDE - 1)).astype(int)
    index = (cell[:, 0] * SIDE + cell[:, 1]) * SIDE + cell[:, 2]
    count = np.bincount(index, minlength=SIDE ** 3).astype(np.float32)
    # The change of colour, not the colour itself, so that a gap borrows its neighbour's shift and keeps its own shade.
    shift = np.stack([np.bincount(index, weights=(dst - src)[:, k], minlength=SIDE ** 3) for k in range(3)], 1)
    grid = np.stack(np.meshgrid(*[np.arange(SIDE)] * 3, indexing='ij'), -1).reshape(-1, 3).astype(np.float32)
    seen = count >= 4
    mean = shift[seen] / count[seen, None]
    for start in range(0, SIDE ** 3, 512):
        gap = np.flatnonzero(~seen[start:start + 512]) + start
        if len(gap):
            nearest = ((grid[gap][:, None] - grid[seen][None]) ** 2).sum(-1).argmin(1)
            shift[gap] = mean[nearest]
            count[gap] = 1
    shift[seen] = mean
    return shift.reshape(SIDE, SIDE, SIDE, 3)


def apply(lut, picture):
    """The picture with the table's change of colour, blended between its eight nearest entries."""
    rgb = picture[..., :3]
    at = rgb / 255 * (SIDE - 1)
    low = np.clip(np.floor(at).astype(int), 0, SIDE - 2)
    part = at - low
    shift = np.zeros_like(rgb)
    for dr in (0, 1):
        for dg in (0, 1):
            for db in (0, 1):
                w = ((part[..., 0] if dr else 1 - part[..., 0]) * (part[..., 1] if dg else 1 - part[..., 1])
                     * (part[..., 2] if db else 1 - part[..., 2]))
                shift += w[..., None] * lut[low[..., 0] + dr, low[..., 1] + dg, low[..., 2] + db]
    return np.clip(rgb + shift, 0, 255)


def main():
    before, after, albedo, out = (Path(p) for p in sys.argv[1:5])
    model = np.array(Image.open(albedo).convert('RGB'), np.float32)
    out.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(apply(table(before, after), model).astype(np.uint8), 'RGB').save(out)


if __name__ == '__main__':
    main()
