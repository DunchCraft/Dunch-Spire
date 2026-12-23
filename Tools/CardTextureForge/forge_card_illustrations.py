"""Bakes one 768x576 illustration for every card face.

    python Tools/CardTextureForge/forge_card_illustrations.py [--ai-override DIR] [--only id,id] [--force]

Where a picture comes from, in this order:
  1. DIR/card_<id>[_sh].png|.webp|.jpg when --ai-override is given (hot-swap: Unity reimports the same asset)
  2. the web game's own painting, Games/spire/Art/card_<id>[_sh].webp   (read only)
  3. composed here from the hero paintings' silhouettes (the three status cards that have none)

A swapped-in picture stays on later runs until that card is baked with --only, or everything with --force.

A card's art window is 1.13:1, the shape of the paintings, while the files are 768x576 (1.33:1). The painting
therefore fills the full height and the sides carry a soft bleed, which the window crops away.
"""
import argparse, json, math, os, sys
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
GAME = os.environ.get('SPIRE_GAME', r'G:\My Drive\Dunch Website\Games\spire')
CATALOG = os.path.join(ROOT, 'Assets', '_Spire', 'Data', 'Generated', 'spire_catalog.json')
OUT = os.path.join(ROOT, 'Assets', '_Spire', 'Art', 'Cards', 'Illustrations')

WIDTH, HEIGHT = 768, 576
WINDOW_ASPECT = 256 / 226          # the art window of the frame templates


# ---------------------------------------------------------------- the card list

def faces():
    """(file stem, class) for every card face, the Priest's Shadow faces included."""
    with open(CATALOG, encoding='utf-8') as f:
        cards = json.load(f)['cards']
    out = []
    for c in cards:
        out.append(('card_' + c['id'], c['face']['cls']))
        if c.get('shadow'):
            out.append(('card_' + c['id'] + '_sh', c['shadow']['cls']))
    return out


def find_source(stem, override):
    if override:
        for ext in ('.png', '.webp', '.jpg', '.jpeg'):
            p = os.path.join(override, stem + ext)
            if os.path.isfile(p):
                return p, 'override'
    p = os.path.join(GAME, 'Art', stem + '.webp')
    return (p, 'painting') if os.path.isfile(p) else (None, 'composed')


# ---------------------------------------------------------------- finishing

def finish(art):
    """Painting (any size) -> 768x576: upscaled, gently sharpened, with side bleed."""
    w = int(round(HEIGHT * WINDOW_ASPECT))
    art = art.convert('RGB')
    # cover-crop to the window shape
    sw, sh = art.size
    if sw / sh > WINDOW_ASPECT:
        cw = int(round(sh * WINDOW_ASPECT))
        art = art.crop(((sw - cw) // 2, 0, (sw - cw) // 2 + cw, sh))
    else:
        ch = int(round(sw / WINDOW_ASPECT))
        art = art.crop((0, (sh - ch) // 2, sw, (sh - ch) // 2 + ch))
    enlarged = art.size[0] < w
    art = art.resize((w, HEIGHT), Image.LANCZOS)
    if enlarged:
        # soften the source's compression blocks, then bring the edges back
        art = Image.blend(art, art.filter(ImageFilter.MedianFilter(3)), 0.45)
        art = art.filter(ImageFilter.UnsharpMask(radius=2.2, percent=85, threshold=2))
        grain = np.random.default_rng(len(art.tobytes()) % 9973).normal(0, 2.2, (HEIGHT, w, 1))
        art = Image.fromarray(np.clip(np.asarray(art, np.float32) + grain, 0, 255).astype(np.uint8))

    pad = (WIDTH - w + 1) // 2
    canvas = Image.new('RGB', (WIDTH, HEIGHT))
    left = art.crop((0, 0, pad, HEIGHT)).transpose(Image.FLIP_LEFT_RIGHT).filter(ImageFilter.GaussianBlur(6))
    right = art.crop((w - pad, 0, w, HEIGHT)).transpose(Image.FLIP_LEFT_RIGHT).filter(ImageFilter.GaussianBlur(6))
    canvas.paste(left, (0, 0))
    canvas.paste(right, (WIDTH - pad, 0))
    canvas.paste(art, ((WIDTH - w) // 2, 0))
    return canvas


# ---------------------------------------------------------------- composed pictures

def noise(rng, size, cell):
    w, h = size
    small = rng.random((max(2, h // cell), max(2, w // cell)))
    return np.asarray(Image.fromarray((small * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC), np.float32) / 255


def smoke(rng, size, dark, light, focus=(0.5, 0.42)):
    """The painted backdrop: two colours mixed by soft noise, brighter behind the subject."""
    w, h = size
    n = noise(rng, size, 130) * 0.55 + noise(rng, size, 55) * 0.3 + noise(rng, size, 20) * 0.15
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d = np.hypot((xx / w - focus[0]) * 1.15, yy / h - focus[1])
    t = np.clip((n - 0.35) * 1.5 + np.clip(0.62 - d, 0, 1) * 0.9, 0, 1)[..., None]
    return np.asarray(dark, np.float32) * (1 - t) + np.asarray(light, np.float32) * t


def silhouette(name, height, crop_top=1.0):
    """The alpha of a hero painting, scaled; crop_top keeps only that share from the head down."""
    im = Image.open(os.path.join(GAME, 'Art', 'Characters', 'Heroes', name)).convert('RGBA')
    a = im.getchannel('A').point(lambda v: 255 if v > 96 else 0)
    a = a.crop(a.getbbox())
    a = a.crop((0, 0, a.width, int(a.height * crop_top)))
    return a.resize((max(1, int(a.width * height / a.height)), height), Image.LANCZOS)


def figure(canvas, mask, at, body, rim, light=(-1, -1), width=7):
    """Paint a dark silhouette with a coloured rim on the side facing the light."""
    w, h = canvas.shape[1], canvas.shape[0]
    full = Image.new('L', (w, h), 0)
    full.paste(mask, at)
    a = np.asarray(full, np.float32) / 255
    shifted = np.asarray(ImageChops.offset(full, -light[0] * width, -light[1] * width), np.float32) / 255
    edge = np.clip(a - shifted, 0, 1)
    edge = np.asarray(Image.fromarray((edge * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(2)), np.float32) / 255
    halo = np.asarray(full.filter(ImageFilter.GaussianBlur(16)), np.float32) / 255
    canvas += np.clip(halo - a, 0, 1)[..., None] * np.asarray(rim, np.float32) * 0.45
    canvas[:] = canvas * (1 - a[..., None]) + np.asarray(body, np.float32) * a[..., None]
    canvas += edge[..., None] * np.asarray(rim, np.float32)
    return full


def glow(canvas, layer, color, blur=12, strength=1.0, core=1.0):
    """Add a drawn mask as light."""
    soft = np.asarray(layer.filter(ImageFilter.GaussianBlur(blur)), np.float32) / 255
    hard = np.asarray(layer.filter(ImageFilter.GaussianBlur(1)), np.float32) / 255
    canvas += (soft * strength + hard * core)[..., None] * np.asarray(color, np.float32)


def star(draw, x, y, r, angle, fill=255):
    pts = []
    for i in range(8):
        rr = r if i % 2 == 0 else r * 0.28
        a = angle + i * math.pi / 4
        pts.append((x + math.cos(a) * rr, y + math.sin(a) * rr))
    draw.polygon(pts, fill=fill)


def bust(w, h, hands, tilt=0.0):
    """A drawn figure from the waist up. hands: where each hand is, in units of the head radius from the head's centre."""
    k = 3                                                   # drawn large, then scaled down for a smooth edge
    im = Image.new('L', (w * k, h * k), 0)
    d = ImageDraw.Draw(im)
    R = h * 0.135 * k
    cx, cy = w * 0.5 * k + tilt * R, h * 0.40 * k

    def limb(points, widths):
        for (p0, p1), (w0, w1) in zip(zip(points, points[1:]), zip(widths, widths[1:])):
            for i in range(41):
                t = i / 40
                x, y = p0[0] + (p1[0] - p0[0]) * t, p0[1] + (p1[1] - p0[1]) * t
                r = (w0 + (w1 - w0) * t) * R
                d.ellipse((x - r, y - r, x + r, y + r), fill=255)

    at = lambda x, y: (cx + x * R, cy + y * R)
    d.polygon([at(-0.62, 0.9), at(0.62, 0.9), at(1.9 - tilt, 1.75), at(1.45 - tilt, 3.6), at(1.7 - tilt, 6),
               at(-1.7 - tilt, 6), at(-1.45 - tilt, 3.6), at(-1.9 - tilt, 1.75)], fill=255)
    limb([at(-tilt * 0.5, 0.4), at(-tilt, 1.7)], [0.5, 0.62])                      # neck
    head = Image.new('L', im.size, 0)
    ImageDraw.Draw(head).ellipse((cx - R * 0.86, cy - R * 1.08, cx + R * 0.86, cy + R * 1.02), fill=255)
    im.paste(255, (0, 0), head.rotate(-tilt * 26, center=(cx, cy + R), resample=Image.BICUBIC))
    for side, hand in zip((-1, 1), hands):
        shoulder = at(side * 1.55 - tilt, 1.95)
        low = hand[1] > 2.5
        elbow = at(side * (2.35 if not low else 2.0) - tilt, 1.55 if not low else 3.5)
        limb([shoulder, elbow, at(*hand)], [0.62, 0.42, 0.26])
        if not low:                                         # fingers spread into the hair
            for j, (fx, fy) in enumerate(((0.1, -0.75), (-0.22, -0.68), (-0.5, -0.48), (-0.68, -0.2))):
                limb([at(*hand), at(hand[0] + side * fx, hand[1] + fy)], [0.17, 0.07])
    return im.resize((w, h), Image.LANCZOS)


def compose_dazed(rng, w, h):
    c = smoke(rng, (w, h), (34, 33, 46), (138, 124, 92))
    figure(c, bust(w, h, hands=((-0.95, -0.15), (1.75, 4.6)), tilt=0.42), (0, 0), (17, 14, 16), (214, 172, 84))
    rings = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(rings)
    cx, cy = w * 0.53, h * 0.2
    for k, (rx, ry) in enumerate(((150, 42), (188, 58))):
        d.arc((cx - rx, cy - ry, cx + rx, cy + ry), 150 + k * 100, 460 + k * 100, fill=160, width=4)
    glow(c, rings, (255, 214, 110), blur=8, strength=0.7, core=0.45)
    stars = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(stars)
    for i in range(5):
        a = i / 5 * math.tau + 0.5
        star(d, cx + math.cos(a) * 172, cy + math.sin(a) * 52, 36 if math.sin(a) > 0 else 24, a * 0.7)
    glow(c, stars, (255, 226, 140), blur=11, strength=1.1)
    return c


def compose_frozen(rng, w, h):
    c = smoke(rng, (w, h), (16, 30, 48), (100, 154, 180))
    m = silhouette('Barbarian.png', int(h * 0.84))
    figure(c, m, ((w - m.width) // 2, int(h * 0.1)), (14, 27, 42), (150, 225, 255))
    yy = np.mgrid[0:h, 0:w][0].astype(np.float32) / h

    def shard(x, y, length, lean, thick, alpha):
        """A crystal of two facets, one lit and one in shade, thinning away toward its point."""
        up = (math.sin(lean), -math.cos(lean))
        side = (math.cos(lean), math.sin(lean))
        P = lambda u, v: (x + up[0] * length * u + side[0] * thick * v, y + up[1] * length * u + side[1] * thick * v)
        tip, ridge = P(1, 0), P(0, 0.15)
        for pts, colour in (([P(0, -1), P(0.72, -0.72), tip, ridge], (134, 196, 226)),
                            ([ridge, tip, P(0.66, 0.78), P(0, 1)], (46, 100, 142))):
            layer = Image.new('L', (w, h), 0)
            ImageDraw.Draw(layer).polygon(pts, fill=255)
            face = np.asarray(layer.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255
            body = face * np.clip(alpha * (0.45 + 0.75 * yy), 0, 0.96)
            c[:] = c * (1 - body[..., None]) + np.asarray(colour, np.float32) * body[..., None]
        line = Image.new('L', (w, h), 0)
        ImageDraw.Draw(line).line([ridge, tip, P(0.72, -0.72)], fill=200, width=2)
        glow(c, line, (215, 248, 255), blur=4, strength=0.4, core=0.45)

    for i in range(5):                                     # the block that holds them
        shard(w * (0.3 + 0.1 * i) + rng.random() * 16, h * 1.04, h * (0.72 + rng.random() * 0.2), (i - 2) * 0.09, 50, 0.34)
    for i in range(12):                                    # a crown of broken ice round the feet
        t = i / 11
        shard(w * (0.06 + 0.88 * t), h * 1.04, h * (0.12 + 0.3 * abs(t - 0.5) * 2 + rng.random() * 0.24),
              (t - 0.5) * 1.1 + rng.random() * 0.3 - 0.15, 22 + rng.random() * 30, 0.7)
    mist = np.clip((yy - 0.72) * 3.2, 0, 1) * noise(rng, (w, h), 40)
    c += mist[..., None] * np.asarray((120, 170, 196), np.float32) * 0.35
    flakes = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(flakes)
    for _ in range(150):
        x, y, r = rng.random() * w, rng.random() * h, rng.random() * 2.4 + 0.6
        d.ellipse((x - r, y - r, x + r, y + r), fill=int(120 + rng.random() * 135))
    glow(c, flakes, (215, 245, 255), blur=3, strength=0.8, core=0.6)
    return c


def compose_madness(rng, w, h):
    c = smoke(rng, (w, h), (20, 8, 34), (112, 48, 140))
    swirl = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(swirl)
    cx, cy = w / 2, h * 0.38
    for arm in range(5):
        pts = []
        for i in range(90):
            t = i / 89
            a = arm / 5 * math.tau + t * 4.4
            r = 40 + t * w * 0.62
            pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r * 0.8))
        d.line(pts, fill=150, width=9, joint='curve')
    glow(c, swirl, (196, 90, 255), blur=13, strength=0.9, core=0.3)
    figure(c, bust(w, h, hands=((-1.0, -0.2), (1.0, -0.2))), (0, 0), (11, 4, 19), (210, 96, 245), light=(1, -1))
    eyes = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(eyes)
    pupils = Image.new('L', (w, h), 0)
    p = ImageDraw.Draw(pupils)
    for ex, ey, r in ((0.12, 0.22, 36), (0.86, 0.17, 44), (0.13, 0.66, 24), (0.89, 0.62, 30), (0.28, 0.08, 18), (0.72, 0.86, 16)):
        x, y = ex * w, ey * h
        upper = [(x + r * math.cos(t), y - r * 0.55 * math.sin(t)) for t in np.linspace(math.pi, 0, 18)]
        lower = [(x + r * math.cos(t), y + r * 0.55 * math.sin(t)) for t in np.linspace(0, math.pi, 18)]
        d.polygon(upper + lower, fill=235)
        p.ellipse((x - r * 0.13, y - r * 0.5, x + r * 0.13, y + r * 0.5), fill=255)
    glow(c, eyes, (214, 130, 255), blur=10, strength=0.9, core=0.85)
    cut = np.asarray(pupils.filter(ImageFilter.GaussianBlur(1)), np.float32)[..., None] / 255
    c[:] = c * (1 - cut) + np.asarray((24, 4, 36), np.float32) * cut
    return c


COMPOSED = {'card_x_dazed': compose_dazed, 'card_x_frozen': compose_frozen, 'card_x_madness': compose_madness}


def compose(stem):
    if stem not in COMPOSED:
        raise KeyError('no painting and no composition for ' + stem)
    w, h = int(round(HEIGHT * WINDOW_ASPECT)), HEIGHT
    rng = np.random.default_rng(sum(map(ord, stem)))
    pixels = COMPOSED[stem](rng, w, h)
    pixels += (noise(rng, (w, h), 3)[..., None] - 0.5) * 7           # canvas grain
    return Image.fromarray(np.clip(pixels, 0, 255).astype(np.uint8))


# ---------------------------------------------------------------- run

def bake(job):
    stem, cls, override, force = job
    source, kind = find_source(stem, override)
    target = os.path.join(OUT, cls, stem + '.jpg')
    if not force and os.path.isfile(target) and source and os.path.getmtime(target) >= os.path.getmtime(source) and kind == 'painting':
        return stem, cls, kind, False
    art = Image.open(source) if source else compose(stem)
    os.makedirs(os.path.dirname(target), exist_ok=True)
    finish(art).save(target, quality=92, subsampling=0)
    return stem, cls, kind, True


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--ai-override', metavar='DIR', help='folder of card_<id>.png/.webp/.jpg files that replace the paintings')
    ap.add_argument('--only', help='comma-separated card ids (add _sh for a Shadow face)')
    ap.add_argument('--force', action='store_true', help='rebake pictures that are already up to date')
    args = ap.parse_args()
    if args.ai_override and not os.path.isdir(args.ai_override):
        sys.exit('no such folder: ' + args.ai_override)
    todo = faces()
    if args.only:
        wanted = {'card_' + i.strip() for i in args.only.split(',')}
        unknown = wanted - {s for s, _ in todo}
        if unknown:
            sys.exit('no such card: ' + ', '.join(sorted(unknown)))
        todo = [f for f in todo if f[0] in wanted]
    jobs = [(s, c, args.ai_override, args.force or bool(args.only)) for s, c in todo]
    with ProcessPoolExecutor() as pool:
        done = list(pool.map(bake, jobs, chunksize=8))
    counts = {}
    for _, _, kind, _ in done:
        counts[kind] = counts.get(kind, 0) + 1
    print('%d card faces: %s; %d written to %s' % (len(done), ', '.join('%d %s' % (n, k) for k, n in sorted(counts.items())),
                                                  sum(1 for d in done if d[3]), os.path.relpath(OUT, ROOT)))


if __name__ == '__main__':
    main()
