"""Turns the web game's painted card pieces into layered PBR textures.

    python Tools/CardTextureForge/remaster_card_frames.py [--only name,name]

Reads Games/spire/Art/Class Card Art (read only) and writes, per piece, into Assets/_Spire/Art/Cards/Textures:
    <name>_Albedo.png     the painting
    <name>_Normal.png     relief derived from the painting and its outline
    <name>_MaskMap.png    R metallic, G occlusion, B emboss height, A smoothness
    <name>_Emission.png   RGB what glows (gems, runes, veins), A where a rarity's foil trim goes
and card_layout.json: the slots on the card (the web game's CSS percentages) and each piece's crop inside its slot.
"""
import argparse, json, math, os
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
GAME = os.environ.get('SPIRE_GAME', r'G:\My Drive\Dunch Website\Games\spire')
SRC = os.path.join(GAME, 'Art', 'Class Card Art')
CARDS = os.path.join(ROOT, 'Assets', '_Spire', 'Art', 'Cards')
OUT = os.path.join(CARDS, 'Textures')

CARD_W, CARD_H = 1024, 1365

# x, y, width, height as fractions of the card, from the web game's card CSS (measured on the 1752x2336 templates).
PIP_Y = [0.1075, 0.2065, 0.3055, 0.4035, 0.5025]
# The Death Knight's template has six holes in three pairs, not five: measured on the template itself.
RUNE_Y = [0.082, 0.158, 0.263, 0.338, 0.444, 0.520]
SLOTS = {
    'frame': (0, 0, 1, 1),
    'art': (0.13, 0.096, 0.74, 0.49),
    'cost': (0.0423, 0.0368, 0.1614, 0.1614),
    'pip': (0.8411, PIP_Y[0] - 0.0429, 0.0858, 0.0858),
    'rune': (0.834, RUNE_Y[0] - 0.0325, 0.086, 0.065),
    'banner': (0.138, 0.505, 0.722, 0.232),
    'tagLeft': (0.127, 0.8803, 0.393, 0.1264),
    'tagRight': (0.479, 0.8803, 0.393, 0.1264),
    'name': (0.212, 0.587, 0.576, 0.068),     # inside the plate's pointed ends
    'text': (0.135, 0.666, 0.73, 0.24),
    'tagText': (0.521, 0.918, 0.309, 0.051),
    'costNumber': (0.058, 0.049, 0.13, 0.137),
    'pipNumber': (0.85, PIP_Y[0] - 0.0315, 0.068, 0.063),
}

CLASSES = {  # key: (folder, template file, banner file, empty pearl file)
    'warrior': 'Warrior', 'mage': 'Wizard', 'rogue': 'Rogue', 'shaman': 'Shaman', 'cleric': 'Priest',
    'shadow': 'Shadow Priest', 'barbarian': 'Barbarian', 'warlock': 'Warlock', 'monk': 'Monk', 'dk': 'Death Knight',
    'spellblade': 'Spellblade', 'paladin': 'Paladin',
}
# The two Priest templates are filed under each other's names; the web game (f_cleric, f_shadow) swaps them back.
TEMPLATE_FOLDERS = {'cleric': 'Shadow Priest', 'shadow': 'Priest'}
PEARLS = {  # resource: (class folder, file)
    'resolve': ('Warrior', 'Warrior Pearl'), 'crystals': ('Wizard', 'Wizard Pearl'), 'combo': ('Rogue', 'Rogue Pearl'),
    'faith': ('Priest', 'Priest Pearl'), 'insanity': ('Shadow Priest', 'Shadow Priest Pearl'),
    'maelstrom': ('Shaman', 'Shaman Pearl'), 'fury': ('Barbarian', 'Barbarian Pearl'), 'souls': ('Warlock', 'Warlock Pearl'),
    'chi': ('Monk', 'Monk Pearl'), 'charges': ('Spellblade', 'Spellblade Pearl'), 'seals': ('Paladin', 'Paladin Pearl'),
    'rf': ('Death Knight', 'Death Knight Frost Rune'), 'rd': ('Death Knight', 'Death Knight Unholy Rune'),
    'rb': ('Death Knight', 'Death Knight Blood Rune'),
}
TYPES = ['Attack', 'Spell', 'Skill', 'Buff']
PAINTED_SUBTYPES = {'arcane': 'Arcane', 'curse': 'Curse', 'death': 'Death', 'poison': 'Poison', 'fire': 'Fire',
                    'frost': 'Frost', 'holy': 'Holy', 'nature': 'Lightning', 'shadow': 'Shadow', 'demon': 'Fel',
                    'earth': 'Spirit'}
# The subtypes nobody painted: the blank plate with veins of the subtype's colour (the name is drawn on top in Unity).
VEINED_SUBTYPES = {'knife': '#b8c4cc', 'blood': '#ff3a50', 'cantrip': '#c58bff', 'seal': '#ffd95c', 'chi': '#5fe3a0',
                   'flow': '#6fc8ff', 'bleed': '#ff4a2a', 'stance': '#e0a050', 'totem': '#c98a4a', 'combo': '#ffd21a',
                   'scry': '#8fb8ff', 'ward': '#fff0b8'}


def jobs():
    """name -> (kind, source path or None, slot, extra)"""
    out = {}
    p = lambda folder, name, ext='webp': os.path.join(SRC, folder, name + '.' + ext)
    for key, folder in CLASSES.items():
        template = TEMPLATE_FOLDERS.get(key, folder)
        out['frame_' + key] = ('frame', p(template, template + ' Template'), 'frame', None)
        out['banner_' + key] = ('banner', p(folder, folder + ' Card Name Banner'), 'banner', None)
        empty = 'Death Knight Empty Pearl' if key == 'dk' else folder + ' Empty Pearl'
        out['socket_' + key] = ('socket', p(folder, empty), 'rune' if key == 'dk' else 'pip', None)
    out['frame_neutral'] = ('slate', p('Default', 'Base Template'), 'frame', None)
    out['banner_neutral'] = ('banner', p('Default', 'Default Card Name Banner'), 'banner', None)
    out['socket_neutral'] = ('socket', p('Default', 'Empty Pearl'), 'pip', None)
    for res, (folder, name) in PEARLS.items():
        out['pearl_' + res] = ('pearl', p(folder, name), 'rune' if res in ('rf', 'rd', 'rb') else 'pip', None)
    for n in range(6):
        out['mana_%d' % n] = ('mana', p(os.path.join('Default', 'Mana Pearls'), 'Mana %d' % n, 'png'), 'cost', None)
    out['mana_blank'] = ('mana', p('Default', 'Mana Pearl', 'png'), 'cost', None)
    for t in TYPES:
        out['type_' + t] = ('tag', p(os.path.join('Default', 'Types'), t, 'png'), 'tagLeft', None)
    for key, name in PAINTED_SUBTYPES.items():
        out['sub_' + key] = ('tag', p(os.path.join('Default', 'Subtypes'), name, 'png'), 'tagRight', None)
    blank = p('Default', 'Blank Bottom Tag Template')
    out['sub_blank'] = ('tag', blank, 'tagRight', None)
    for key, colour in VEINED_SUBTYPES.items():
        out['sub_' + key] = ('veined', blank, 'tagRight', colour)
    return out


# ---------------------------------------------------------------- array helpers

def blur(a, radius):
    return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(radius)),
                      np.float32) / 255


def smooth(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def to_image(*channels):
    bands = [Image.fromarray((np.clip(c, 0, 1) * 255 + 0.5).astype(np.uint8)) for c in channels]
    return Image.merge({3: 'RGB', 4: 'RGBA'}[len(bands)], bands)


def trim_band(alpha, width, window=None):
    """1 on the opaque pixels within `width` of the outline (and of the art window, when given)."""
    h, w = alpha.shape
    pad = width + 2
    solid = np.zeros((h + 2 * pad, w + 2 * pad), np.uint8)
    solid[pad:-pad, pad:-pad] = (alpha > 0.5) * 255
    outside = Image.fromarray(solid).copy()         # an image that still shares the array ignores the fill
    ImageDraw.floodfill(outside, (0, 0), 128)
    reach = Image.fromarray((np.asarray(outside) == 128).astype(np.uint8) * 255)
    if window is not None:
        holes = (np.asarray(outside) == 0).astype(np.uint8) * 255
        keep = np.zeros_like(holes)
        x, y, ww, wh = window
        keep[pad + int(y * h): pad + int((y + wh) * h), pad + int(x * w): pad + int((x + ww) * w)] = 1
        reach = ImageChops.lighter(reach, Image.fromarray(holes * keep))
    for _ in range(max(1, width // 3)):
        reach = reach.filter(ImageFilter.MaxFilter(7))
    band = np.asarray(reach, np.float32)[pad:-pad, pad:-pad] / 255
    return blur(band * (alpha > 0.5), 1.5)


# ---------------------------------------------------------------- the maps

def maps(rgba, kind):
    a = rgba[..., 3]
    rgb = rgba[..., :3]
    lum = rgb @ np.array([0.299, 0.587, 0.114], np.float32)
    mx, mn = rgb.max(axis=2), rgb.min(axis=2)
    sat = (mx - mn) / np.maximum(mx, 1e-3)
    h, w = a.shape
    scale = max(w, h) / 1365                                    # filter sizes follow the texture size
    r = lambda px: max(0.6, px * max(scale, 0.25))

    parchment = np.zeros_like(a)
    if kind in ('frame', 'slate'):
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        box = (yy / h > 0.655) & (yy / h < 0.915) & (xx / w > 0.095) & (xx / w < 0.905)
        parchment = smooth(0.35, 0.65, blur((box & (lum > 0.55) & (sat < 0.4) & (a > 0.5)).astype(np.float32), 3))

    bevel = a * (blur(a, r(3)) + blur(a, r(8)) + blur(a, r(18))) / 3
    detail = np.clip(lum - blur(lum, r(5)), -0.3, 0.3)
    height = np.clip(bevel * 0.65 + detail * (1.0 - 0.75 * parchment) * a + lum * 0.14 * a * (1 - parchment), 0, 1)

    soft = blur(height, 0.8)
    dy, dx = np.gradient(soft)
    strength = 5.5 if kind != 'pearl' and kind != 'mana' else 3.5
    nx, ny, nz = -dx * strength, dy * strength, np.ones_like(dx)
    if kind in ('pearl', 'mana', 'socket'):                     # domed (a socket: hollowed) rather than flat-topped
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        u, v = (xx + 0.5) / w * 2 - 1, (yy + 0.5) / h * 2 - 1
        rad = np.clip(u * u + v * v, 0, 0.92)
        dome = (-0.6 if kind == 'socket' else 1.0) / np.sqrt(1 - rad)
        nx += u * dome * 0.8 * (a > 0.5)
        ny += -v * dome * 0.8 * (a > 0.5)
    length = np.sqrt(nx * nx + ny * ny + nz * nz)
    normal = to_image(nx / length * 0.5 + 0.5, ny / length * 0.5 + 0.5, nz / length * 0.5 + 0.5)

    gem = smooth(0.55, 0.75, sat) * smooth(0.45, 0.75, mx) * a * (1 - parchment)
    if kind in ('pearl', 'mana'):
        metallic = 0.12 * a
        smoothness = 0.92 * a
    else:
        metallic = np.clip(0.45 + 0.5 * smooth(0.2, 0.8, lum), 0, 1) * (1 - parchment) * (1 - 0.6 * gem) * a
        smoothness = (0.34 + 0.36 * smooth(0.15, 0.75, lum)) * (1 - parchment) + 0.12 * parchment
        smoothness = smoothness * (1 - gem) + 0.9 * gem
    occlusion = 1 - np.clip((blur(height, r(9)) - height) * 1.8, 0, 0.5) * (1 - 0.6 * parchment)
    mask = to_image(metallic, occlusion, height, smoothness)

    glow = smooth(0.55, 0.82, sat) * smooth(0.66, 0.92, mx)
    if kind in ('pearl', 'mana'):
        glow = np.maximum(glow * 0.75, smooth(0.88, 0.99, lum) * (0.7 if kind == 'pearl' else 0.0))
    elif kind == 'socket':
        glow = glow * 0
    glow = glow * a * (1 - parchment)

    if kind in ('frame', 'slate'):
        trim = trim_band(a, max(6, int(w * 0.017)), window=SLOTS['art']) * (1 - parchment)
    elif kind == 'banner':
        trim = trim_band(a, max(3, int(h * 0.14)))
    else:
        trim = a * 0
    emission = to_image(rgb[..., 0] * glow, rgb[..., 1] * glow, rgb[..., 2] * glow, trim)
    return normal, mask, emission


# ---------------------------------------------------------------- kind-specific painting

def crack(draw, rng, start, heading, steps, stride, width):
    """A jagged, branching vein."""
    x, y = start
    for i in range(steps):
        heading += (rng.random() - 0.5) * 1.3
        nx, ny = x + math.cos(heading) * stride, y + math.sin(heading) * stride * 0.7
        draw.line((x, y, nx, ny), fill=int(255 * (1 - 0.6 * i / steps)), width=max(1, int(round(width * (1 - i / steps)))))
        if rng.random() < 0.3 and steps > 3:
            crack(draw, rng, (nx, ny), heading + (rng.random() - 0.5) * 2.4, steps // 2, stride * 0.75, width * 0.6)
        x, y = nx, ny


def veined(tag, colour, seed):
    """The blank plate, cracked from both ends with light of the subtype's colour."""
    w, h = tag.size
    rng = np.random.default_rng(seed)
    veins = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(veins)
    for side in (0, 1):
        for k in range(4):
            start = (w * (0.07 if side == 0 else 0.93), h * (0.3 + 0.13 * k))
            crack(d, rng, start, (0 if side == 0 else math.pi) + (k - 1.5) * 0.45, 9, w * 0.028, h * 0.03)
    rim = tag.getchannel('A').point(lambda v: 255 if v > 200 else 0)
    inner = rim.filter(ImageFilter.MinFilter(9))
    edge = ImageChops.subtract(inner, inner.filter(ImageFilter.MinFilter(5)))
    lines = ImageChops.lighter(veins, edge.point(lambda v: v * 0.55))
    lines = ImageChops.multiply(lines, inner)
    rgb = np.array([int(colour[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)
    base = np.asarray(tag, np.float32) / 255
    core = np.asarray(lines.filter(ImageFilter.GaussianBlur(0.7)), np.float32)[..., None] / 255
    halo = np.asarray(lines.filter(ImageFilter.GaussianBlur(h * 0.045)), np.float32)[..., None] / 255
    base[..., :3] = np.clip(base[..., :3] + halo * rgb * 1.5 + core * (rgb * 0.8 + 0.3), 0, 1)
    return Image.fromarray((base * 255).astype(np.uint8))


def slate(frame):
    """The unaligned frame: the plain template turned to cold slate, cracked and chained."""
    w, h = frame.size
    rng = np.random.default_rng(66)
    a = np.asarray(frame, np.float32) / 255
    rgb, alpha = a[..., :3], a[..., 3]
    lum = (rgb @ np.array([0.299, 0.587, 0.114], np.float32))[..., None]
    yy = np.mgrid[0:h, 0:w][0].astype(np.float32) / h
    parchment = ((yy > 0.655) & (yy < 0.915))[..., None] & (lum > 0.55)
    cold = lum * np.array([0.60, 0.65, 0.74], np.float32)
    rgb = np.where(parchment, lum * np.array([0.93, 0.93, 0.95], np.float32), cold)

    cracks = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(cracks)
    for x, y, heading in ((0.06, 0.2, 0.9), (0.94, 0.33, 2.3), (0.08, 0.56, -0.5), (0.92, 0.62, 3.6), (0.2, 0.04, 1.2),
                          (0.75, 0.96, -1.9), (0.06, 0.86, -0.8), (0.95, 0.08, 2.0)):
        crack(d, rng, (x * w, y * h), heading, 11, w * 0.022, w * 0.008)
    cut = np.asarray(cracks.filter(ImageFilter.GaussianBlur(0.6)), np.float32)[..., None] / 255
    lit = np.asarray(ImageChops.offset(cracks, 2, 2), np.float32)[..., None] / 255
    rgb = np.clip(rgb * (1 - cut * 0.75) + np.clip(lit - cut, 0, 1) * 0.22, 0, 1)
    out = Image.fromarray((np.dstack([rgb, alpha[..., None]]) * 255).astype(np.uint8))

    # this template paints a stone where the price goes: open it, so the Mana pearl behind shows
    hole = Image.new('L', (w * 4, h * 4), 255)
    ImageDraw.Draw(hole).ellipse((w * 4 * 0.059, h * 4 * 0.05, w * 4 * 0.187, h * 4 * 0.184), fill=0)
    out.putalpha(ImageChops.multiply(out.getchannel('A'), hole.resize((w, h), Image.LANCZOS)))

    # chains slung across the two lower corners and under the head of the card
    link_w, link_h = int(w * 0.036), int(w * 0.022)

    def link(flat):
        im = Image.new('RGBA', (link_w * 4, link_h * 4), (0, 0, 0, 0))
        dd = ImageDraw.Draw(im)
        if flat:
            box = (4, 4, link_w * 4 - 5, link_h * 4 - 5)
            dd.rounded_rectangle(box, radius=link_h * 2, outline=(22, 24, 30, 255), width=link_h + 6)
            dd.rounded_rectangle((8, 8, link_w * 4 - 9, link_h * 4 - 9), radius=link_h * 2 - 4, outline=(118, 124, 138, 255), width=link_h - 4)
            dd.arc((14, 12, link_w * 4 - 15, link_h * 4 - 13), 190, 300, fill=(205, 210, 222, 255), width=7)
        else:                                       # the link seen edge on
            box = (link_w * 0.3, link_h * 1.3, link_w * 3.7, link_h * 2.7)
            dd.rounded_rectangle(box, radius=link_h * 0.7, fill=(92, 97, 110, 255), outline=(22, 24, 30, 255), width=5)
            dd.line((link_w * 0.7, link_h * 1.6, link_w * 3.2, link_h * 1.6), fill=(186, 192, 205, 255), width=6)
        return im.resize((link_w, link_h), Image.LANCZOS)

    for (x0, y0), (x1, y1), sag in (((0.02, 0.56), (0.25, 0.655), 0.03), ((0.98, 0.56), (0.75, 0.655), 0.03),
                                    ((0.2, 0.035), (0.8, 0.035), 0.05)):
        pts = []
        for i in range(400):
            t = i / 399
            pts.append(((x0 + (x1 - x0) * t) * w, (y0 + (y1 - y0) * t + math.sin(math.pi * t) * sag) * h))
        walked, count = 0.0, 0
        for (ax, ay), (bx, by) in zip(pts, pts[1:]):
            walked += math.hypot(bx - ax, by - ay)
            if walked >= link_w * 0.66:
                walked = 0.0
                piece = link(count % 2 == 0).rotate(-math.degrees(math.atan2(by - ay, bx - ax)), expand=True, resample=Image.BICUBIC)
                shadow = Image.new('RGBA', piece.size, (0, 0, 0, 255))
                shadow.putalpha(piece.getchannel('A').point(lambda v: v // 2))
                out.alpha_composite(shadow, (max(0, int(bx - piece.width / 2) + 4), max(0, int(by - piece.height / 2) + 6)))
                out.alpha_composite(piece, (max(0, int(bx - piece.width / 2)), max(0, int(by - piece.height / 2))))
                count += 1
    return out


def filigree():
    """The upgraded card's ornament: vines of emerald and gold curling up both sides and along the head."""
    w, h, k = CARD_W, CARD_H, 2
    ink = Image.new('L', (w * k, h * k), 0)
    d = ImageDraw.Draw(ink)

    def curl(x, y, radius, start, turn, width):
        pts = []
        for i in range(60):
            t = i / 59
            ang = start + turn * t * 1.6 * math.pi
            rr = radius * (1 - 0.82 * t)
            cx, cy = x + math.cos(start + math.pi) * radius, y + math.sin(start + math.pi) * radius
            pts.append(((cx + math.cos(ang) * rr) * k, (cy + math.sin(ang) * rr) * k))
        for i, (p, q) in enumerate(zip(pts, pts[1:])):
            d.line(p + q, fill=255, width=max(2, int(width * k * (1 - i / 70))))

    def leaf(x, y, ang, size):
        tip = (x + math.cos(ang) * size, y + math.sin(ang) * size)
        sx, sy = -math.sin(ang) * size * 0.32, math.cos(ang) * size * 0.32
        mid = ((x + tip[0]) / 2, (y + tip[1]) / 2)
        d.polygon([(x * k, y * k), ((mid[0] + sx) * k, (mid[1] + sy) * k), (tip[0] * k, tip[1] * k),
                   ((mid[0] - sx) * k, (mid[1] - sy) * k)], fill=235)

    for side, x in ((1, w * 0.055), (-1, w * 0.945)):
        pts = []
        for i in range(260):
            t = i / 259
            y = h * (0.93 - 0.76 * t)
            pts.append((x + side * math.sin(t * 9 * math.pi) * w * 0.011, y))
        for i, (p, q) in enumerate(zip(pts, pts[1:])):
            d.line((p[0] * k, p[1] * k, q[0] * k, q[1] * k), fill=255, width=int(9 * k * (1 - 0.55 * i / 260)))
        for i in range(12, 250, 27):
            px, py = pts[i]
            out = 1 if (i // 27) % 2 == 0 else -1
            curl(px, py, w * 0.027, 0.0 if out * side > 0 else math.pi, out, 6.5)
            leaf(px, py, -math.pi / 2 - out * side * 0.75, w * 0.045)
    for side, x in ((1, w * 0.2), (-1, w * 0.8)):
        for j in range(4):
            px = x + side * j * w * 0.062
            curl(px, h * 0.035, w * 0.022, math.pi / 2 if j % 2 else -math.pi / 2, side, 5.5)
            d.line((px * k, h * 0.035 * k, (px + side * w * 0.062) * k, h * 0.035 * k), fill=255, width=6 * k)

    ink = ink.resize((w, h), Image.LANCZOS)
    a = np.asarray(ink, np.float32) / 255
    halo = blur(a, 11)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    t = (np.sin(yy * 0.017 + xx * 0.009) * 0.5 + 0.5)[..., None]
    colour = np.array([0.24, 0.93, 0.55], np.float32) * (1 - t) + np.array([1.0, 0.86, 0.36], np.float32) * t
    alpha = np.clip(a + halo * 1.1, 0, 1)
    return to_image(colour[..., 0], colour[..., 1], colour[..., 2], alpha)


# ---------------------------------------------------------------- run

def bake(item):
    name, (kind, path, slot, extra) = item
    src = Image.open(path).convert('RGBA')
    alpha = src.getchannel('A')
    if kind == 'frame' or kind == 'slate':
        crop = (0.0, 0.0, 1.0, 1.0)
        size = (CARD_W, CARD_H)
        art = src.resize(size, Image.LANCZOS)
    else:
        box = alpha.point(lambda v: 255 if v > 6 else 0).getbbox()
        crop = (box[0] / src.width, box[1] / src.height, (box[2] - box[0]) / src.width, (box[3] - box[1]) / src.height)
        sx, sy, sw, sh = SLOTS[slot]
        # twice the size it is drawn at on a 1024-wide card, but never larger than the painting
        tw = min(box[2] - box[0], int(round(sw * crop[2] * CARD_W * 2)))
        th = min(box[3] - box[1], int(round(sh * crop[3] * CARD_H * 2)))
        size = (max(4, tw + tw % 2), max(4, th + th % 2))
        size = ((size[0] + 3) // 4 * 4, (size[1] + 3) // 4 * 4)      # block compression wants multiples of four
        art = src.crop(box).resize(size, Image.LANCZOS)
    if kind == 'slate':
        art = slate(art)
    if kind in ('tag', 'veined'):                                    # the web game lifts its tags by the same amounts
        rgb = ImageEnhance.Contrast(ImageEnhance.Brightness(art.convert('RGB')).enhance(1.35)).enhance(1.2)
        rgb.putalpha(art.getchannel('A'))
        art = rgb
    if kind == 'veined':
        art = veined(art, extra, sum(map(ord, name)))
    pixels = np.asarray(art, np.float32) / 255
    normal, mask, emission = maps(pixels, 'tag' if kind == 'veined' else kind)
    art.save(os.path.join(OUT, name + '_Albedo.png'))
    normal.save(os.path.join(OUT, name + '_Normal.png'))
    mask.save(os.path.join(OUT, name + '_MaskMap.png'))
    emission.save(os.path.join(OUT, name + '_Emission.png'))
    return name, slot, [round(c, 5) for c in crop]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--only', help='comma-separated piece names; the layout file is left alone')
    args = ap.parse_args()
    os.makedirs(OUT, exist_ok=True)
    todo = jobs()
    if args.only:
        todo = {n: todo[n] for n in args.only.split(',')}
    with ProcessPoolExecutor() as pool:
        done = sorted(pool.map(bake, todo.items()))
    if not args.only:
        filigree().save(os.path.join(OUT, 'filigree.png'))
        layout = {
            'slots': [{'name': n, 'x': s[0], 'y': s[1], 'width': s[2], 'height': s[3]} for n, s in SLOTS.items()],
            'pipCentres': PIP_Y,
            'runeCentres': RUNE_Y,
            'pieces': [{'name': n, 'slot': s, 'x': c[0], 'y': c[1], 'width': c[2], 'height': c[3]} for n, s, c in done],
        }
        with open(os.path.join(CARDS, 'card_layout.json'), 'w', encoding='utf-8') as f:
            json.dump(layout, f, indent=1)
    print('%d card pieces written to %s' % (len(done), os.path.relpath(OUT, ROOT)))


if __name__ == '__main__':
    main()
