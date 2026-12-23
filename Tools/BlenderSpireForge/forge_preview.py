"""Authoring aids for the rig specs (plain Python with Pillow and numpy; not needed to build the models).

  python forge_preview.py grid KEY [KEY...]   the painting with the unit grid, to read coordinates from
  python forge_preview.py seg  KEY [KEY...]   the painting with every part's pixels tinted and the bones drawn
  python forge_preview.py seg  all | Heroes | Bosses | Minions | Elites | Mobs | NPCs
  add  --sheet N  to also tile the results N per row into _work/preview/sheet_<mode>_<i>.jpg

Output: _work/preview/<KEY>_<mode>.jpg (876 x 1168)."""
import colorsys
import os
import sys
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from spire_forge import img, paths, segment, spec   # noqa: E402

OUT = os.path.join(paths.WORK, 'preview')
S = 0.5                       # preview scale
PX = spec.U * S               # preview pixels per unit


def _font(size):
    try:
        return ImageFont.truetype('arial.ttf', size)
    except OSError:
        return ImageFont.load_default()


def _base(key):
    rgba = img.load_rgba(paths.art_path(key))
    small = img.resize(rgba, int(rgba.shape[0] * S), int(rgba.shape[1] * S))
    bg = np.array([0.33, 0.33, 0.36], np.float32)
    return rgba, small[..., :3] * small[..., 3:4] + bg * (1 - small[..., 3:4])


def _grid(d, w, h, labels=True):
    f = _font(13)
    for u in range(0, 76, 5):
        x = u * PX
        d.line([(x, 0), (x, h)], fill=(255, 255, 255, 70 if u % 10 == 0 else 28), width=1)
        if labels and u % 10 == 0:
            d.text((x + 2, 1), str(u), fill=(255, 255, 0, 255), font=f); d.text((x + 2, h - 15), str(u), fill=(255, 255, 0, 255), font=f)
    for u in range(0, 101, 5):
        y = u * PX
        d.line([(0, y), (w, y)], fill=(255, 255, 255, 70 if u % 10 == 0 else 28), width=1)
        if labels and u % 10 == 0:
            d.text((2, y + 1), str(u), fill=(255, 255, 0, 255), font=f); d.text((w - 22, y + 1), str(u), fill=(255, 255, 0, 255), font=f)


def grid(key):
    _, rgb = _base(key)
    im = Image.fromarray((rgb * 255).astype(np.uint8)).convert('RGBA')
    ov = Image.new('RGBA', im.size, (0, 0, 0, 0))
    _grid(ImageDraw.Draw(ov), im.size[0], im.size[1])
    im = Image.alpha_composite(im, ov).convert('RGB')
    ImageDraw.Draw(im).text((30, 18), key, fill=(255, 255, 255), font=_font(16))
    os.makedirs(OUT, exist_ok=True)
    p = os.path.join(OUT, key + '_grid.jpg'); im.save(p, quality=88)
    return p


def seg(key):
    rigs = spec.load_all(strict=False)
    if key not in rigs:
        return None
    rig = rigs[key]
    rgba, rgb = _base(key)
    an = segment.analyse(rgba, rig)
    f = segment.Q * S
    part = np.repeat(np.repeat(an['part'], 2, 0), 2, 1) if f == 2 else an['part']
    part = part[:rgb.shape[0], :rgb.shape[1]]
    vis = np.repeat(np.repeat(an['alpha'] > 0.03, 2, 0), 2, 1)[:rgb.shape[0], :rgb.shape[1]]
    part = np.where(vis, part, -1)
    n = len(rig.parts)
    cols = np.array([colorsys.hsv_to_rgb((i * 0.618034) % 1.0, 0.85, 1.0) for i in range(n)], np.float32)
    tint = np.where((part >= 0)[..., None], cols[np.clip(part, 0, n - 1)], 0.0)
    edge = np.zeros(part.shape, bool)
    edge[:-1] |= part[:-1] != part[1:]; edge[:, :-1] |= part[:, :-1] != part[:, 1:]
    out = rgb[:part.shape[0], :part.shape[1]] * 0.62 + tint * 0.38 * (part >= 0)[..., None] + rgb[:part.shape[0], :part.shape[1]] * 0.38 * (part < 0)[..., None]
    out[edge] = out[edge] * 0.3
    im = Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).convert('RGBA')
    ov = Image.new('RGBA', im.size, (0, 0, 0, 0)); d = ImageDraw.Draw(ov)
    _grid(d, im.size[0], im.size[1])
    f11 = _font(11)
    for i, p in enumerate(rig.parts):
        c = tuple(int(v * 255) for v in cols[i]) + (255,)
        xy = [(x * PX, y * PX) for x, y, _ in p.pts]
        d.line(xy, fill=(0, 0, 0, 255), width=5); d.line(xy, fill=c, width=3)
        for x, y in xy:
            d.ellipse([x - 4, y - 4, x + 4, y + 4], fill=(255, 255, 255, 255), outline=(0, 0, 0, 255))
        mx, my = (xy[0][0] + xy[1][0]) / 2, (xy[0][1] + xy[1][1]) / 2
        t = '%s z%d' % (p.name, p.z)
        d.text((mx + 6, my - 5), t, fill=(0, 0, 0, 255), font=f11, stroke_width=2, stroke_fill=(0, 0, 0, 255))
        d.text((mx + 6, my - 5), t, fill=c, font=f11)
    lost = float(((an['part'] < 0) & (an['alpha'] > 0.3)).sum()) / max(float((an['alpha'] > 0.3).sum()), 1.0)
    solid = an['alpha'] > 0.3
    warn = []
    for i, p in enumerate(rig.parts):
        cnt = int(((an['part'] == i) & solid).sum()); sd = int(((an['seed'] == i) & solid).sum())
        if sd == 0:
            warn.append('%s: its seed covers no painted pixels (hidden behind a part in front, or off the figure)' % p.name)
        elif cnt < 12:
            warn.append('%s: only %d pixels' % (p.name, cnt))
    if lost > 0.002:
        warn.append('%.1f%% of the figure belongs to no part' % (lost * 100))
    d.text((30, 18), '%s  %s  parts %d  unclaimed %.1f%%' % (key, rig.name, n, lost * 100), fill=(255, 255, 255, 255), font=_font(16))
    os.makedirs(OUT, exist_ok=True)
    p = os.path.join(OUT, key + '_seg.jpg'); Image.alpha_composite(im, ov).convert('RGB').save(p, quality=88)
    return p + ''.join('\n    WARNING ' + w for w in warn)


def main(argv):
    mode, rest = argv[0], argv[1:]
    per = 0
    if '--sheet' in rest:
        i = rest.index('--sheet'); per = int(rest[i + 1]); rest = rest[:i] + rest[i + 2:]
    keys = []
    for a in rest:
        if a == 'all':
            keys += list(paths.art_keys())
        elif a in paths.GROUPS.values():
            keys += [k for k in paths.art_keys() if paths.group_of(k) == a]
        else:
            keys.append(a)
    with ProcessPoolExecutor(max_workers=min(10, max(1, len(keys)))) as ex:
        res = list(ex.map(grid if mode == 'grid' else seg, keys))
    for k, p in zip(keys, res):
        print(k, p or 'NO SPEC')
    if per:
        ok = [p.split('\n')[0] for p in res if p]
        for s in range(0, len(ok), per):
            ims = [Image.open(p) for p in ok[s:s + per]]
            w = 1920 // per; hh = int(w * ims[0].size[1] / ims[0].size[0])
            sh = Image.new('RGB', (w * per, hh), (40, 40, 44))
            for i, im in enumerate(ims):
                sh.paste(im.resize((w, hh), Image.LANCZOS), (i * w, 0))
            sp = os.path.join(OUT, 'sheet_%s_%s_%d.jpg' % (mode, keys[0], s // per)); sh.save(sp, quality=88); print(sp)


if __name__ == '__main__':
    main(sys.argv[1:])
