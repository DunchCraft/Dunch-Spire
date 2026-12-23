"""Cut each hero's held gear out of their painting, by outlines traced by hand, ready for image-to-3D.

  python cut_gear.py KEY OUTDIR          KEY: hs_warrior, hs_mage, hs_rogue, hs_cleric, hs_shadow, hs_paladin, hs_dk,
                                              hs_barbarian, hs_spellblade, hs_shaman, hs_warlock, hs_monk

Each piece is turned upright on a square transparent canvas. Where a painted hand, sleeve or boot covers part of a grip
or shaft, a copy of a visible stretch fills it. The paintings are only read."""
import os
import sys

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

ART = r'G:\My Drive\Dunch Website\Games\spire\Art\Characters\Heroes'     # read only


def view(x0, y0, scale, points):
    """Points traced on an enlarged view (top left x0, y0 of the painting, enlarged by scale), as painting pixels."""
    return [(x0 + x / scale, y0 + y / scale) for x, y in points]


def disc(x, y, r):
    return [(x + r * np.cos(a), y + r * np.sin(a)) for a in np.linspace(0, 2 * np.pi, 48, endpoint=False)]


def mask(size, *polygons):
    m = Image.new('L', size, 0)
    d = ImageDraw.Draw(m)
    for p in polygons:
        d.polygon([(float(x), float(y)) for x, y in p], fill=255)
    return m.filter(ImageFilter.GaussianBlur(0.8))


def cut(painting, polygon, alpha=None):
    piece = painting.copy()
    a = painting.getchannel('A')
    if alpha == 'no_glow':            # soft light around a staff head is painted half see-through: drop it
        a = a.point(lambda v: v if v > 225 else 0)
    elif alpha == 'faded':            # an end the painter faded toward the ground: make it solid again
        a = a.point(lambda v: 255 if v > 60 else 0)
    piece.putalpha(ImageChops.multiply(a, mask(painting.size, polygon)))
    return piece


def cut_by(painting, chosen):
    """Like cut, with the part to keep given as a mask."""
    piece = painting.copy()
    a = painting.getchannel('A').point(lambda v: v if v > 225 else 0)
    piece.putalpha(ImageChops.multiply(a, chosen.filter(ImageFilter.GaussianBlur(0.8))))
    return piece


def shifted(piece, dx, dy):
    layer = Image.new('RGBA', piece.size, (0, 0, 0, 0))
    layer.paste(piece, (int(round(dx)), int(round(dy))), piece)
    return layer


def without_magic(piece):
    """Paints over the pale blue rings that float across the Wizard's book: they are thin bright lines, bluer than
    anything on the book itself, so each is filled in from its two sides."""
    a = np.array(piece).astype(np.float32)
    r, g, b, alpha = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    line = (alpha > 0) & (b >= r - 6) & (r + g + b > 330)
    hole = np.array(Image.fromarray((line * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(7))) > 0
    hole &= alpha > 0
    ys, xs = np.nonzero(hole)
    steps = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)]
    total = np.zeros((len(ys), 3), np.float32)
    weights = np.zeros(len(ys), np.float32)
    height, width = hole.shape
    for dy, dx in steps:                  # walk out of the line each way and take the first clean pixel
        found = np.zeros(len(ys), bool)
        for reach in range(1, 40):
            y, x = np.clip(ys + dy * reach, 0, height - 1), np.clip(xs + dx * reach, 0, width - 1)
            clean = ~found & ~hole[y, x] & (alpha[y, x] > 200)
            total[clean] += a[y[clean], x[clean], :3] / reach ** 2
            weights[clean] += 1.0 / reach ** 2
            found |= clean
    some = weights > 0
    a[ys[some], xs[some], :3] = total[some] / weights[some, None]
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')


def emptied(painting, polygons, seed, magic=(), clear=(), grow=7, spare=(), taken=None, smooth=False, force=()):
    """The painting for the body's model: what is held is painted out, so it is not built into the body.

    polygons: the things to remove. Inside each box of `magic`, pale glowing lines go too. Where a removed pixel had body
    around it the body's colour is carried in; where it had nothing around it, it becomes clear. `clear` holds
    (box, keep) pairs: everything in the box outside the traced `keep` outline is simply made clear, and what is removed
    inside it is always filled. `spare` outlines (a hand) are never touched. Whatever is left floating, not joined to
    the figure at `seed`, is dropped."""
    a = np.array(painting).astype(np.float32)
    height, width = a.shape[:2]
    kept = np.zeros((height, width), bool)
    for (x0, y0, x1, y1), keep in clear:
        inside = np.array(mask(painting.size, keep)) > 120
        box = np.zeros_like(kept)
        box[y0:y1, x0:x1] = True
        a[..., 3][box & ~inside] = 0
        kept |= box & inside
    alpha = a[..., 3].copy()
    hole = np.array(mask(painting.size, *polygons)) > 40
    if taken is not None:            # more to remove, already drawn as a mask
        hole |= np.array(taken) > 40
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    for x0, y0, x1, y1 in magic:
        pale = np.zeros_like(hole)
        pale[y0:y1, x0:x1] = True
        hole |= pale & (b >= r - 6) & (r + g + b > 440) & (alpha > 0)
    hole = np.array(Image.fromarray((hole * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(grow))) > 0
    hole &= (alpha > 0) | kept
    if spare:
        hole &= np.array(mask(painting.size, *spare)) < 120

    ys, xs = np.nonzero(hole)
    total = np.zeros((len(ys), 3), np.float32)
    body = np.zeros(len(ys), np.float32)
    empty = np.zeros(len(ys), np.float32)
    for dy, dx in [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)]:
        left = np.arange(len(ys))
        for reach in range(1, 260):
            y = np.clip(ys[left] + dy * reach, 0, height - 1)
            x = np.clip(xs[left] + dx * reach, 0, width - 1)
            out = ~hole[y, x]
            hit, yy, xx = left[out], y[out], x[out]
            solid = alpha[yy, xx] > 200
            weight = 1.0 / reach ** 2
            total[hit[solid]] += a[yy[solid], xx[solid], :3] * weight
            body[hit[solid]] += weight
            empty[hit[~solid]] += weight
            left = left[~out]
            if not len(left):
                break
    fill = (body > empty * 1.6) | (kept[ys, xs] & (body > 0))
    if force:                        # where the body is known to carry on behind what was removed
        fill |= (np.array(mask(painting.size, *force))[ys, xs] > 120) & (body > 0)
    a[ys[fill], xs[fill], :3] = total[fill] / body[fill, None]
    a[ys[fill], xs[fill], 3] = 255
    a[ys[~fill], xs[~fill], 3] = 0
    if smooth and fill.any():        # a wide patch comes out streaked: carry the paint on into it instead
        filled = np.zeros_like(hole)
        filled[ys[fill], xs[fill]] = True
        continued(a, alpha, hole, filled)

    result = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')
    joined = result.getchannel('A').point(lambda v: 255 if v > 110 else 0)
    ImageDraw.floodfill(joined, seed, 128)
    figure = joined.point(lambda v: 255 if v == 128 else 0).filter(ImageFilter.MaxFilter(3))
    result.putalpha(ImageChops.multiply(result.getchannel('A'), figure))
    return result


def continued(a, before, hole, filled):
    """Carry the paint above and below a gap on into it, mirrored, column by column. The weapons these heroes hold lie
    nearly level, and cloth, armour and legs run up and down, so their folds and edges join up across the gap.

    a: the picture being filled. before: the painting's alpha. hole: all that was removed. filled: the part of it that
    stays solid."""
    height = hole.shape[0]
    source = a[..., :3].copy()
    good = ~hole & (before > 200)
    for x in np.unique(np.nonzero(filled)[1]):
        rows = np.nonzero(hole[:, x])[0]
        for run in np.split(rows, np.nonzero(np.diff(rows) > 1)[0] + 1):
            top, bottom = run[0], run[-1] + 1
            for y in run[filled[run, x]]:
                sides = []
                for edge, mirrored, near in ((top - 1, 2 * top - 1 - y, bottom - y), (bottom, 2 * bottom - 1 - y, y - top + 1)):
                    if 0 <= edge < height:
                        at = mirrored if 0 <= mirrored < height and good[mirrored, x] else edge
                        if good[at, x]:
                            sides.append((source[at, x], float(near) ** 3))     # the nearer side wins
                if sides:
                    a[y, x, :3] = sum(c * w for c, w in sides) / sum(w for _, w in sides)


def save(piece, degrees, path):
    piece = piece.rotate(degrees, Image.BICUBIC, expand=True)
    piece = piece.crop(piece.getchannel('A').point(lambda v: 255 if v > 24 else 0).getbbox())
    side = int(max(piece.size) * 1.12)
    canvas = Image.new('RGBA', (side, side), (0, 0, 0, 0))
    canvas.paste(piece, ((side - piece.width) // 2, (side - piece.height) // 2), piece)
    canvas.save(path)
    print(path, piece.size)


def stack(*layers):
    """Later layers lie on top."""
    out = Image.new('RGBA', layers[0].size, (0, 0, 0, 0))
    for layer in layers:
        out.alpha_composite(layer)
    return out


# ------------------------------------------------------------------ Warrior

def warrior(p, out):
    shield = [(1335, 398), (1371, 410), (1396, 448), (1442, 471), (1490, 496), (1509, 558), (1512, 600), (1525, 667),
              (1531, 702), (1552, 705), (1534, 722), (1540, 742), (1553, 800), (1576, 858), (1590, 925), (1596, 972),
              (1606, 1030), (1620, 1048), (1606, 1056), (1621, 1131), (1640, 1231), (1641, 1285), (1633, 1362),
              (1617, 1438), (1594, 1523), (1578, 1557), (1550, 1560), (1488, 1529), (1435, 1490), (1419, 1479),
              (1281, 1364), (1271, 1331), (1252, 1246), (1225, 1131), (1206, 1046), (1198, 1025), (1173, 933),
              (1159, 867), (1146, 783), (1125, 700), (1106, 588), (1117, 577), (1200, 513), (1229, 496), (1275, 456),
              (1306, 408)]
    pommel_and_grip = [(160, 1127), (188, 1111), (216, 1111), (231, 1128), (237, 1146), (262, 1160), (345, 1201),
                       (328, 1247), (262, 1213), (232, 1192), (212, 1181), (197, 1190), (171, 1186)]
    guard_and_blade = [(556, 1171), (592, 1194), (575, 1212), (547, 1250), (536, 1270), (600, 1303), (662, 1324),
                       (702, 1364), (792, 1410), (851, 1441), (872, 1455), (952, 1491), (1052, 1550), (1152, 1601),
                       (1252, 1656), (1332, 1696), (1382, 1731), (1460, 1816), (1380, 1806), (1290, 1786),
                       (1200, 1741), (1100, 1691), (1000, 1641), (900, 1581), (800, 1526), (700, 1471), (600, 1411),
                       (532, 1366), (500, 1352), (481, 1400), (472, 1447), (457, 1463), (430, 1451), (446, 1420),
                       (464, 1370), (479, 1300), (508, 1248), (540, 1190)]
    wrap = cut(p, [(252, 1155), (332, 1195), (312, 1239), (232, 1199)])     # one stretch of wrapping, to repeat
    save(cut(p, shield), -11.8, os.path.join(out, 'Shield.png'))
    sword = stack(*[shifted(wrap, 58 * i, 30 * i) for i in range(4, 0, -1)],
                  cut(p, pommel_and_grip), cut(p, guard_and_blade))
    save(sword, -61.4, os.path.join(out, 'Sword.png'))


# ------------------------------------------------------------------ Wizard

def mage(p, out):
    crescent = view(50, 100, 1.5, [
        (492, 163), (465, 130), (430, 108), (395, 98), (374, 68), (347, -2), (340, 60), (338, 98), (300, 114),
        (262, 138), (238, 172), (232, 186), (170, 154), (194, 192), (220, 220), (213, 256), (210, 300), (214, 332),
        (180, 354), (131, 386), (178, 388), (232, 384), (250, 422), (268, 462), (298, 497), (324, 522), (298, 621),
        (326, 590), (352, 564), (380, 578), (398, 602), (392, 650), (392, 672), (428, 722), (440, 792), (450, 852),
        (462, 902), (470, 978), (562, 978), (550, 940), (545, 880), (524, 800), (541, 750), (516, 690), (530, 640),
        (521, 620), (500, 562), (510, 520), (541, 495), (606, 524), (558, 462), (576, 428), (584, 390), (582, 338),
        (568, 292), (540, 242), (545, 292), (552, 340), (547, 392), (528, 430), (508, 422), (505, 448), (480, 478),
        (446, 440), (438, 478), (420, 490), (386, 478), (373, 450), (360, 464), (330, 440), (302, 402), (294, 370),
        (325, 345), (290, 338), (282, 300), (290, 262), (322, 248), (298, 232), (296, 205), (320, 170), (362, 140),
        (385, 190), (393, 136), (440, 142)])
    orb = disc(325, 307, 51)
    collar = [(378, 745), (428, 745), (443, 802), (392, 808)]
    grip = [(412, 935), (459, 930), (484, 1085), (487, 1099), (440, 1106), (436, 1090)]
    lower = [(440, 1096), (484, 1095), (494, 1150), (502, 1200), (511, 1250), (519, 1300), (526, 1350), (534, 1400),
             (543, 1475), (555, 1525), (566, 1560), (575, 1600), (584, 1648), (592, 1700), (601, 1750), (612, 1800),
             (622, 1850), (634, 1910), (642, 1965), (650, 2015), (656, 2070), (667, 2095), (672, 2130), (681, 2150),
             (681, 2178), (678, 2226), (665, 2224), (654, 2206), (636, 2181), (628, 2156), (629, 2135), (626, 2095),
             (620, 2050), (611, 2000), (600, 1950), (590, 1900), (579, 1850), (569, 1800), (560, 1750), (547, 1700),
             (541, 1625), (536, 1600), (527, 1550), (515, 1520), (503, 1480), (496, 1400), (489, 1350), (482, 1300),
             (473, 1250), (461, 1200), (450, 1150)]
    wrap = cut(p, [(416, 950), (463, 944), (480, 1062), (434, 1068)])
    staff = stack(shifted(wrap, -34, -200), shifted(wrap, -17, -100), cut(p, collar), cut(p, grip), cut(p, lower),
                  cut(p, crescent, 'no_glow'), cut(p, orb))
    save(staff, -9.7, os.path.join(out, 'Staff.png'))

    book = view(1050, 600, 1.7, [
        (150, 745), (232, 650), (302, 558), (383, 462), (384, 415), (408, 414), (433, 374), (482, 396), (562, 430),
        (640, 466), (682, 420), (722, 378), (762, 344), (810, 282), (792, 330), (772, 378), (832, 354), (887, 334),
        (864, 374), (852, 398), (916, 368), (927, 386), (956, 396), (988, 394), (992, 406), (976, 427), (942, 472),
        (892, 540), (822, 620), (762, 716), (702, 766), (642, 810), (576, 866), (520, 874), (488, 862), (420, 851),
        (330, 839), (250, 831), (166, 826), (160, 800), (169, 764)])
    save(without_magic(cut(p, book)), 0, os.path.join(out, 'Book.png'))

    casting_arm = view(1000, 450, 1.4, [
        (60, 470), (230, 430), (350, 400), (418, 364), (440, 340), (385, 322), (420, 310), (446, 318), (482, 298),
        (502, 262), (532, 232), (562, 192), (582, 186), (592, 202), (577, 235), (552, 264), (576, 266), (620, 253),
        (662, 259), (670, 272), (652, 284), (592, 291), (582, 305), (642, 318), (675, 350), (666, 360), (620, 346),
        (597, 342), (617, 365), (642, 395), (647, 410), (628, 412), (590, 372), (560, 392), (515, 418), (520, 426),
        (508, 452), (468, 492), (420, 560), (432, 700), (470, 850), (546, 920), (516, 1048), (470, 1022),
        (420, 962), (390, 902), (250, 722), (140, 600), (60, 560)])
    emptied(p, [crescent, orb, collar, grip, lower, book], seed=(900, 900),
            magic=[(1040, 790, 1450, 1250)],
            clear=[((1170, 420, 1752, 1130), casting_arm),
                   ((340, 660, 462, 796), [(0, 0), (1, 0), (0, 1)])]        # nothing above the gripping hand
            ).save(os.path.join(out, 'Body.png'))


# ------------------------------------------------------------------ Rogue (both daggers are one design)

def rogue(p, out):
    blade = [(1186, 946), (1228, 936), (1222, 962), (1268, 990), (1327, 1072), (1386, 1122), (1376, 1140),
             (1400, 1160), (1430, 1163), (1452, 1157), (1482, 1163), (1590, 1158),          # not the falling drop
             (1565, 1140), (1505, 1116), (1446, 1062), (1388, 998), (1380, 1000), (1324, 950), (1298, 915),
             (1266, 899), (1278, 888), (1284, 868), (1256, 870), (1232, 880), (1210, 894), (1197, 906), (1184, 924),
             (1166, 930), (1172, 944)]
    pommel = view(1000, 600, 1.7, [(92, 268), (100, 228), (122, 210), (165, 205), (183, 244), (152, 254),
                                   (217, 296), (205, 318), (176, 320), (140, 292)])
    wrap = cut(p, view(1000, 600, 1.7, [(142, 262), (178, 248), (214, 297), (182, 318)]))
    dagger = stack(*[shifted(wrap, 22 * i, 27 * i) for i in range(5, 0, -1)], cut(p, pommel), cut(p, blade))
    save(dagger, -44, os.path.join(out, 'Dagger.png'))

    # The body: both daggers out of the fists, which stay closed.
    low = lambda points: view(180, 1150, 2, points)
    up = lambda points: view(1030, 700, 2, points)
    daggers = [
        low([(38, 90), (110, 44), (135, 60), (140, 85), (232, 122), (205, 218), (185, 205), (100, 175), (45, 185)]),
        low([(455, 300), (505, 255), (560, 240), (600, 208), (645, 230), (585, 300), (600, 325), (655, 340),
             (700, 378), (760, 428), (900, 512), (1000, 540), (1075, 610), (1240, 702), (1450, 765), (1545, 780),
             (1500, 805), (1340, 845), (1262, 840), (1245, 880), (1248, 1092), (1228, 1102), (1210, 1090),
             (1212, 865), (1140, 830), (1030, 802), (960, 732), (840, 652), (690, 542), (560, 496), (540, 440),
             (470, 442), (452, 542), (420, 522), (398, 478), (440, 412), (490, 345)]),
        disc(*low([(1035, 852)])[0], 12),
        up([(45, 100), (95, 42), (140, 42), (158, 95), (205, 165), (170, 205), (132, 200), (108, 152), (48, 132)]),
        up([(490, 340), (508, 368), (470, 398), (455, 405), (520, 448), (548, 490), (600, 538), (700, 615),
            (742, 678), (860, 788), (1000, 882), (1100, 912), (1040, 924), (890, 918), (835, 900), (825, 1000),
            (828, 1090), (822, 1128), (798, 1126), (797, 1090), (806, 1000), (793, 892), (740, 878), (715, 868),
            (703, 832), (668, 808), (598, 742), (508, 602), (458, 552), (384, 522), (398, 494), (378, 466),
            (350, 458), (315, 498), (286, 492), (272, 462), (328, 438), (338, 398), (400, 362)]),
    ]
    body = emptied(p, daggers, seed=(850, 800), grow=13)
    a = np.array(body).astype(np.float32)
    lit = np.array(mask(p.size, *daggers).filter(ImageFilter.MaxFilter(61))) > 0
    lit &= (a[..., 1] > a[..., 0] * 0.96) & (a[..., 1] > a[..., 2])
    a[lit, 1] = a[lit, 0] * 0.88
    a[lit, 2] = a[lit, 0] * 0.76
    Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA').save(os.path.join(out, 'Body.png'))


# ------------------------------------------------------------------ Priest and Shadow Priest (one layout of staff)

def sun_staff(p, out, x_at_707, slope, cap):
    def x(y):
        return x_at_707 + slope * (y - 707)

    def band(y0, y1, half):
        return [(x(y0) - half, y0), (x(y0) + half, y0), (x(y1) + half, y1), (x(y1) - half, y1)]

    head = [(1140, 60), (1680, 60), (1680, 610), (1420, 640), (x(760) + 46, 760), (x(760) - 46, 760), (1200, 620),
            (1140, 520)]
    upper = [cut(p, band(750, 868, 24)), cut(p, band(992, 1270, 24))]
    grip = cut(p, band(1010, 1085, 21))                                  # repeated under the hand
    under_hand = [shifted(grip, -slope * 70 * i, -70 * i) for i in (2, 1)]
    plain = cut(p, band(1160, 1250, 19))                                 # repeated down to the end
    hidden = stack(*[shifted(plain, slope * 85 * i, 85 * i) for i in range(1, 10)])
    hidden.paste((0, 0, 0, 0), (0, 1972, hidden.width, hidden.height))   # it ends inside the foot
    staff = stack(hidden, *under_hand, *upper, cut(p, head, 'no_glow'), cut(p, cap, 'faded'))
    save(staff, 9.4, os.path.join(out, 'Staff.png'))


def bright_lines(painting, centre):
    """The thin strokes of a painted spell circle: a ring of radius about 103 with a long point up, down, left and
    right. Only pixels inside that shape, and lighter (or far more violet) than their close surroundings, are taken."""
    cx, cy = centre
    turns = np.linspace(0, 2 * np.pi, 72)
    ring = ([(cx + 122 * np.cos(a), cy + 122 * np.sin(a)) for a in turns]
            + [(cx + 84 * np.cos(a), cy + 84 * np.sin(a)) for a in turns[::-1]])
    points = [[(cx + dx * 62, cy + dy * 62), (cx + dx * 100 - dy * 30, cy + dy * 100 + dx * 30),
               (cx + dx * 156, cy + dy * 156), (cx + dx * 100 + dy * 30, cy + dy * 100 - dx * 30)]
              for dx, dy in ((0, -1), (0, 1), (-1, 0), (1, 0))]
    shape = np.array(mask(painting.size, ring, *points)) > 120
    crop = painting.convert('RGB')
    light = np.array(crop.convert('L')).astype(np.float32)
    box = (cx - 180, cy - 180, cx + 180, cy + 180)
    around = light.copy()
    around[box[1]:box[3], box[0]:box[2]] = np.array(crop.crop(box).convert('L').filter(ImageFilter.MedianFilter(19)))
    rgb = np.array(crop).astype(np.float32)
    violet = (rgb[..., 2] > rgb[..., 1] + 50) & (light > around + 3)
    return shape & ((light > around + 9) | violet)


def healed(painting, lines, spare):
    """Fill thin lines smoothly from the paint on both sides (each filled pixel settles to its neighbours' average)."""
    hole = np.array(Image.fromarray((lines * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(7))) > 0
    hole &= np.array(mask(painting.size, *spare)) < 120
    a = np.array(painting).astype(np.float32)
    ys, xs = np.nonzero(hole)
    y0, y1, x0, x1 = ys.min() - 20, ys.max() + 21, xs.min() - 20, xs.max() + 21
    crop, inside = a[y0:y1, x0:x1, :3], hole[y0:y1, x0:x1]
    start = np.array(painting.crop((x0, y0, x1, y1)).convert('RGB').filter(ImageFilter.MedianFilter(21)))
    crop[inside] = start[inside]
    for _ in range(300):
        mean = (np.roll(crop, 1, 0) + np.roll(crop, -1, 0) + np.roll(crop, 1, 1) + np.roll(crop, -1, 1)) / 4
        crop[inside] = mean[inside]
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')


# Both Priest paintings hold the staff in the same place, so one set of outlines takes it (and the spell ring round the
# raised hand) out of either.
def empty_handed(p, out):
    hand = lambda points: view(1050, 600, 2, points)
    low = lambda points: view(900, 1100, 1.2, points)
    ring = view(500, 650, 2.5, [(250, 650), (300, 510), (380, 430), (470, 365), (600, 296), (630, 312), (545, 398),
                                (606, 448), (592, 472), (505, 448), (548, 575), (510, 592), (640, 522), (668, 548),
                                (620, 592), (480, 662), (470, 642), (380, 708), (300, 718), (252, 682)])   # the hand
    fist = hand([(355, 610), (400, 555), (465, 538), (500, 580), (545, 548), (582, 565), (582, 600), (560, 620),
                 (582, 640), (567, 670), (572, 700), (547, 720), (552, 748), (520, 762), (390, 762), (355, 700)])
    p = healed(p, bright_lines(p, (698, 851)), [ring])
    # The violet light round the Shadow Priest's hand would be baked onto the coat as a stain: take the colour out of
    # everything near the hand but the hand itself. (The Priest's warm light is close to the coat's own colour.)
    a = np.array(p).astype(np.float32)
    yy, xx = np.mgrid[0:p.height, 0:p.width]
    near = np.clip((230 - np.hypot(xx - 698, yy - 851)) / 60, 0, 1) * (np.array(mask(p.size, ring)) < 120)
    near *= a[..., 2] > a[..., 1] + 8
    for c, share in ((0, 1.03), (2, 1.10)):
        a[..., c] += near * 0.85 * (a[..., 1] * share - a[..., c])
    p = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')
    staff = [
        disc(1383, 365, 322),
        [(1290, 585), (1380, 585), (1378, 690), (1345, 718), (1352, 775), (1334, 792), (1324, 888), (1276, 888),
         (1290, 770), (1296, 700), (1298, 640)],
        [(1262, 968), (1306, 968), (1286, 1090), (1252, 1302), (1242, 1308), (1208, 1290), (1228, 1125),
         (1244, 1040)],
        [(1180, 1398), (1210, 1420), (1226, 1442), (1204, 1542), (1180, 1548), (1160, 1522), (1172, 1450)],
        [(1100, 1905), (1152, 1910), (1144, 1975), (1152, 1995), (1140, 2040), (1100, 2052), (1096, 2000),
         (1108, 1975), (1096, 1955)],
    ]
    emptied(p, staff, seed=(700, 1200), grow=11, spare=[fist]).save(os.path.join(out, 'Body.png'))


def cleric(p, out):
    empty_handed(p, out)
    cap = [(1103, 1948), (1140, 1955), (1147, 1976), (1134, 1986), (1143, 2000), (1120, 2048), (1103, 2040),
           (1097, 2000), (1105, 1985), (1095, 1966)]
    sun_staff(p, out, 1307, -0.167, cap)


def shadow(p, out):
    # The smoke curling round the Shadow Priest would be built as solid tentacles. The Priest painting is the same figure
    # without it, so its outline trims the smoke off, and lends its planted boots (darkened) for the floating ones.
    plain = Image.open(os.path.join(ART, 'Priest.png')).convert('RGBA')
    a, b = np.array(p).astype(np.float32), np.array(plain).astype(np.float32)
    figure = np.array(plain.getchannel('A').point(lambda v: 255 if v > 200 else 0).filter(ImageFilter.MaxFilter(5))) > 0
    boots = figure & (a[..., 3] < 200)
    a[boots, :3] = b[boots, :3] * 0.72
    a[boots, 3] = b[boots, 3]
    a[..., 3][~figure] = 0
    empty_handed(Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA'), out)
    cap = [(1103, 1952), (1141, 1966), (1141, 1988), (1127, 2007), (1138, 2016), (1108, 2068), (1097, 2048),
           (1094, 2013), (1104, 1993), (1092, 1973)]
    sun_staff(p, out, 1324, -0.166, cap)


# ------------------------------------------------------------------ Paladin, Death Knight, Barbarian, Spellblade

def solid(painting):
    """The painted figure without its glows, mists and spell circles, which are all half see-through."""
    out = painting.copy()
    out.putalpha(painting.getchannel('A').point(lambda v: v if v > 225 else 0))
    return out


def band(a, b, half):
    """A straight stretch of a haft or grip, from point a to point b, half as wide as it is."""
    dx, dy = b[0] - a[0], b[1] - a[1]
    length = (dx * dx + dy * dy) ** 0.5
    nx, ny = -dy / length * half, dx / length * half
    return [(a[0] + nx, a[1] + ny), (b[0] + nx, b[1] + ny), (b[0] - nx, b[1] - ny), (a[0] - nx, a[1] - ny)]


def repeated(stretch, a, b, distances):
    """Copies of a visible stretch of grip, slid along the line from a towards b, to lie under a painted hand."""
    dx, dy = b[0] - a[0], b[1] - a[1]
    length = (dx * dx + dy * dy) ** 0.5
    return [shifted(stretch, dx / length * d, dy / length * d) for d in distances]


def paladin(p, out):
    at = lambda points: view(390, 560, 1.0, points)
    axis = lambda x: (x, 571 - 0.486 * (x - 428))              # the line down the middle of the haft, in that view
    head = at([(1040, 12), (1085, 28), (1107, 88), (1098, 135), (1115, 142), (1135, 150), (1160, 132), (1162, 160),
               (1190, 170), (1238, 154), (1200, 190), (1192, 215), (1216, 229), (1188, 232), (1180, 245), (1172, 270),
               (1222, 282), (1268, 345), (1240, 420), (1180, 455), (1095, 496), (1050, 492), (1018, 420), (1025, 360),
               (1000, 330), (965, 350), (940, 350), (900, 362), (890, 320), (905, 295), (940, 290), (960, 260),
               (975, 245), (962, 240), (905, 205), (878, 185), (868, 160), (900, 80), (955, 48)])
    pommel = at([(8, 775), (22, 735), (55, 716), (80, 700), (100, 712), (112, 735), (118, 750), (85, 790), (40, 790)])
    wrap = at(band(axis(100), axis(170), 23))
    middle = at(band(axis(292), axis(778), 24))
    rings = [at(band(axis(400), axis(446), 32)), at(band(axis(698), axis(738), 32))]
    neck = at(band(axis(898), axis(962), 30))
    low_grip = cut(p, at(band(axis(300), axis(398), 23)), 'no_glow')
    bare = cut(p, at(band(axis(560), axis(690), 23)), 'no_glow')
    a, b = at([axis(100), axis(900)])
    hammer = stack(*repeated(low_grip, a, b, [-105, -200]), *repeated(bare, a, b, [178, 255]),
                   *[cut(p, piece, 'no_glow') for piece in (pommel, wrap, middle, *rings, neck, head)])
    save(hammer, 64.1, os.path.join(out, 'Hammer.png'))

    fists = [at([(160, 600), (200, 575), (240, 565), (280, 600), (300, 640), (290, 700), (250, 722), (210, 715),
                 (175, 690), (155, 640)]),
             at([(780, 330), (820, 305), (850, 284), (882, 296), (906, 350), (912, 400), (890, 430), (850, 450),
                 (800, 445), (775, 410), (785, 370)])]
    haft = [at(band(axis(10), axis(960), 27))] + rings
    emptied(solid(p), [head, pommel, *haft], seed=(900, 750), grow=11, spare=fists,
            smooth=True).save(os.path.join(out, 'Body.png'))


def death_knight(p, out):
    at = lambda points: view(260, 1180, 1.0, points)
    blade = at([(430, 40), (475, 35), (500, 50), (495, 80), (450, 95), (430, 130), (434, 150), (470, 165), (500, 155),
                (525, 180), (560, 195), (600, 188), (612, 180), (640, 213), (697, 238), (702, 255), (742, 278),
                (800, 303), (870, 338), (950, 373), (1050, 408), (1096, 436), (1122, 434), (1207, 463), (1262, 498),
                (1302, 510), (1348, 570), (1398, 633), (1300, 634), (1198, 620), (1148, 606), (1084, 577),
                (1074, 550), (1060, 558), (1008, 537), (950, 507), (848, 462), (758, 427), (698, 402), (658, 402),
                (628, 387), (618, 364), (575, 357), (540, 362), (522, 352), (534, 320), (505, 302), (460, 307),
                (408, 297), (414, 270), (440, 262), (400, 250), (385, 266), (368, 302), (380, 346), (343, 342),
                (308, 320), (303, 298), (330, 274), (346, 240), (340, 200), (333, 165), (355, 138), (402, 128),
                (404, 100)])
    pommel = at([(20, 22), (55, 13), (102, 40), (108, 75), (82, 97), (54, 92), (38, 65), (18, 45)])
    grip = at([(102, 48), (205, 84), (190, 128), (94, 86)])
    stretch = cut(p, grip, 'no_glow')
    a, b = at([(62, 52), (385, 185)])
    sword = stack(*repeated(stretch, a, b, [90, 175, 255]), cut(p, pommel, 'no_glow'), stretch,
                  cut(p, blade, 'no_glow'))
    save(sword, -66.5, os.path.join(out, 'Sword.png'))

    fist = at([(195, 0), (298, 0), (342, 70), (366, 92), (342, 140), (336, 214), (292, 216), (240, 190), (205, 165),
               (198, 100)])
    # The frost mist that drifts over the legs and boots would be built as solid lumps: it is pale and blue.
    body = solid(p)
    a = np.array(body).astype(np.float32)
    mist = np.zeros(a.shape[:2], bool)
    for x0, y0, x1, y1 in ((700, 1320, 1400, 1850), (380, 1800, 820, 2250), (1050, 1700, 1500, 2150)):
        mist[y0:y1, x0:x1] = True
    mist &= (a[..., 2] > a[..., 0] + 22) & (a[..., 1] > a[..., 0] + 10) & (a[..., :3].sum(axis=2) > 190)
    taken = Image.fromarray((mist * 255).astype(np.uint8))
    thigh = view(900, 1550, 2, [(430, 90), (520, 0), (640, 0), (700, 90), (732, 212), (560, 224), (430, 182)])
    emptied(body, [blade, pommel, grip], seed=(900, 1000), grow=11, spare=[fist], taken=taken, smooth=True,
            force=[thigh]).save(os.path.join(out, 'Body.png'))


def barbarian(p, out):
    axe_at = lambda points: view(60, 1090, 1.5, points)
    pommel = axe_at([(20, 140), (35, 114), (64, 95), (68, 40), (100, 23), (142, 28), (162, 55), (167, 88), (207, 103),
                     (192, 192), (120, 187), (100, 207), (55, 202), (24, 180)])
    top = axe_at([(188, 93), (345, 148), (345, 248), (178, 190)])
    strap = axe_at([(195, 190), (227, 200), (217, 280), (237, 330), (221, 372), (214, 300), (196, 330), (186, 400),
                    (182, 476), (170, 442), (138, 390), (150, 338), (190, 280)])
    haft = axe_at([(545, 272), (600, 283), (722, 343), (882, 423), (1002, 468), (1112, 493), (1096, 522), (1060, 628),
                   (898, 548), (688, 438), (528, 352)])
    head = axe_at([(1095, 495), (1150, 500), (1200, 444), (1188, 415), (1260, 374), (1305, 230), (1342, 318),
                   (1360, 390), (1357, 486), (1302, 516), (1290, 540), (1326, 555), (1367, 600), (1364, 642),
                   (1342, 702), (1306, 716), (1270, 724), (1246, 737), (1234, 800), (1230, 900), (1254, 985),
                   (1300, 1049), (1200, 1058), (1100, 1049), (1050, 1027), (998, 1027), (943, 994), (883, 946),
                   (876, 907), (848, 907), (813, 871), (808, 850), (773, 815), (743, 765), (706, 699), (762, 717),
                   (882, 707), (945, 751), (998, 741), (1050, 709), (1080, 655), (1058, 640), (1048, 590)])
    wrapping = cut(p, axe_at([(558, 272), (702, 344), (682, 428), (538, 350)]), 'no_glow')
    a, b = axe_at([(90, 115), (1320, 660)])
    axe = stack(*repeated(wrapping, a, b, [-80, -150]), *[cut(p, piece, 'no_glow') for piece in
                                                          (strap, pommel, top, haft, head)])
    save(axe, -66.1, os.path.join(out, 'Axe.png'))

    blade_at = lambda points: view(1200, 480, 1.5, points)
    blade = blade_at([(630, 13), (667, 80), (707, 190), (697, 233), (717, 233), (727, 300), (714, 322), (724, 335),
                      (720, 466), (662, 482), (651, 496), (622, 531), (607, 607), (570, 602), (537, 640), (537, 662),
                      (502, 707), (487, 737), (466, 737), (472, 760), (432, 868), (400, 852), (370, 857), (356, 892),
                      (330, 892), (298, 862), (260, 830), (228, 790), (248, 758), (290, 718), (358, 590), (363, 570),
                      (378, 558), (418, 488), (418, 468), (444, 463), (458, 420), (484, 408), (484, 358), (519, 338),
                      (524, 278), (578, 210), (599, 160)])
    guard = blade_at([(178, 778), (200, 752), (237, 763), (300, 868), (345, 903), (396, 943), (437, 956), (406, 977),
                      (359, 982), (298, 920), (250, 882), (178, 782)])
    handle = blade_at([(28, 1132), (60, 1108), (85, 1074), (104, 1028), (162, 1050), (141, 1100), (126, 1150),
                       (132, 1200), (96, 1224), (44, 1217), (33, 1180)])
    wrapping = cut(p, blade_at([(98, 1040), (162, 1054), (122, 1122), (68, 1104)]), 'no_glow')
    a, b = blade_at([(80, 1170), (285, 855)])
    cleaver = stack(*repeated(wrapping, a, b, [45, 90, 135]), cut(p, handle, 'no_glow'), cut(p, blade, 'no_glow'),
                    cut(p, guard, 'no_glow'))
    save(cleaver, -153.0, os.path.join(out, 'Cleaver.png'))

    fists = [axe_at([(340, 150), (360, 98), (420, 88), (502, 98), (582, 140), (632, 250), (632, 292), (572, 302),
                     (560, 382), (500, 402), (438, 382), (378, 320), (343, 260)]),
             blade_at([(78, 878), (130, 848), (202, 843), (232, 878), (302, 930), (322, 962), (297, 1012), (262, 1052),
                       (232, 1087), (178, 1092), (138, 1062), (108, 1032), (93, 990), (78, 940)])]
    emptied(solid(p), [pommel, top, strap, haft, head, blade, guard, handle], seed=(850, 850), grow=11,
            spare=fists, smooth=True).save(os.path.join(out, 'Body.png'))


def spellblade(p, out):
    long_at = lambda points: view(470, 590, 1.15, points)
    hilt_at = lambda points: view(460, 810, 3, points)
    blade = long_at([(318, 378), (398, 353), (400, 336), (431, 344), (560, 298), (700, 240), (800, 198), (900, 158),
                     (1000, 123), (1100, 86), (1200, 49), (1280, 30), (1367, 16), (1300, 62), (1200, 104), (1100, 142),
                     (1000, 180), (900, 220), (800, 260), (700, 300), (600, 330), (520, 364), (450, 387), (420, 410),
                     (398, 404), (330, 430)])
    # The swept guard is thin bent metal with daylight between the loops, so it is traced as strokes, not outlines.
    loops = [
        [(735, 530), (715, 620), (660, 710), (580, 765), (500, 785), (430, 780), (380, 760), (320, 730), (270, 720),
         (245, 740), (250, 762), (272, 766)],
        [(860, 590), (820, 660), (760, 720), (690, 760), (600, 790), (520, 802), (430, 800), (390, 790)],
        [(735, 530), (718, 430), (718, 330), (745, 260), (790, 218), (840, 208), (890, 235), (935, 290), (975, 360),
         (987, 450), (975, 522), (940, 576), (890, 590), (860, 590)],
        [(740, 420), (755, 370), (790, 345), (832, 355), (852, 400), (832, 442), (790, 472), (745, 520)],
        [(790, 260), (765, 300), (775, 380), (820, 480), (858, 540), (850, 565), (810, 545), (770, 480), (750, 420),
         (740, 330), (760, 270), (792, 250), (830, 240)],
        [(755, 70), (770, 160), (782, 230)],
        [(855, 580), (880, 700), (905, 780)],
    ]
    wire = Image.new('L', p.size, 0)
    pen = ImageDraw.Draw(wire)
    for loop in loops:
        pen.line([tuple(map(float, q)) for q in hilt_at(loop)], fill=255, width=9, joint='curve')
    ends = [hilt_at([(720, 90), (755, 55), (790, 88), (772, 104), (746, 104)]),
            hilt_at([(875, 790), (905, 818), (942, 776), (915, 758), (890, 770)]),
            hilt_at([(848, 340), (1002, 338), (900, 462), (860, 440)])]
    guard = stack(cut_by(p, wire), *[cut(p, piece, 'no_glow') for piece in ends])
    pommel = hilt_at([(45, 700), (98, 620), (120, 594), (202, 610), (212, 660), (232, 690), (180, 747), (108, 720),
                      (50, 716)])
    grip = hilt_at([(206, 598), (420, 536), (434, 608), (240, 684)])
    wrapping = cut(p, hilt_at([(225, 598), (392, 546), (418, 612), (250, 672)]), 'no_glow')
    a, b = hilt_at([(140, 665), (850, 430)])
    sword = stack(*repeated(wrapping, a, b, [66, 128, 185]), cut(p, pommel, 'no_glow'), cut(p, grip, 'no_glow'),
                  cut(p, blade, 'no_glow'), guard)
    save(sword, -109.5, os.path.join(out, 'Sword.png'))

    # The raised hand: clear the flecks of the spell circle round it, and paint over the strokes that cross the arm.
    hand_at = lambda points: view(1040, 260, 2, points)
    arm = hand_at([(0, 660), (40, 648), (75, 626), (150, 588), (230, 528), (282, 488), (300, 440), (288, 370),
                   (300, 353), (332, 360), (347, 395), (370, 348), (398, 290), (430, 238), (462, 208), (475, 225),
                   (468, 262), (442, 300), (432, 345), (442, 348), (470, 308), (500, 283), (556, 256), (572, 272),
                   (552, 297), (502, 332), (492, 368), (515, 360), (602, 368), (611, 382), (592, 397), (540, 397),
                   (502, 406), (496, 428), (532, 430), (594, 478), (582, 493), (535, 472), (497, 468), (472, 522),
                   (442, 562), (421, 578), (401, 612), (366, 652), (331, 702), (291, 762), (251, 812), (180, 842),
                   (100, 882), (0, 920)])
    body = solid(p)
    light = body.convert('L')
    strokes = (np.array(light).astype(np.float32) > np.array(light.filter(ImageFilter.MedianFilter(15))) + 22.0)
    inside = np.array(mask(p.size, hand_at([(150, 380), (560, 380), (560, 700), (150, 760)]))) > 120
    body = healed(body, strokes & inside, [[(0, 0), (1, 0), (0, 1)]])

    # the glove round the gripping hand, and its bracer
    fist = hilt_at([(330, 330), (420, 278), (522, 268), (622, 294), (692, 350), (722, 440), (702, 520), (692, 602),
                    (600, 632), (500, 647), (438, 602), (398, 500), (328, 420)])
    bracer = hilt_at([(0, 0), (300, 40), (500, 262), (420, 462), (200, 472), (0, 330)])
    taken = Image.fromarray(np.maximum(np.array(wire.filter(ImageFilter.MaxFilter(5))),
                                       np.array(mask(p.size, blade, pommel, grip, *ends))))
    # The spell lights the raised hand and arm pale blue. Give the glove the other hand's leather, the fingertips skin,
    # and the bracer its steel.
    a = np.array(body).astype(np.float32)
    lum = a[..., :3] @ np.array([0.3, 0.59, 0.11], np.float32)
    inside = np.array(mask(p.size, arm)) > 120
    inside[:, :1090] = False
    hand = np.array(mask(p.size, hand_at([(270, 190), (640, 190), (640, 500), (440, 600), (270, 470)]))) > 120
    blue = a[..., 2] > a[..., 0] + 6
    for where, tint in ((inside & hand & blue & (lum > 60), (0.50, 0.40, 0.34)),
                        (inside & hand & ~blue & (lum > 140), (0.90, 0.68, 0.56)),
                        (inside & ~hand & blue & (lum > 80), (0.52, 0.56, 0.66))):
        a[where, :3] = lum[where, None] * np.array(tint, np.float32)
    body = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')
    emptied(body, [], seed=(850, 850), grow=9, spare=[fist, bracer], taken=taken, smooth=True,
            clear=[((1080, 260, 1480, 660), arm)]).save(os.path.join(out, 'Body.png'))


# ------------------------------------------------------------------ Shaman, Warlock, Monk

def zone(painting, polygon):
    return np.array(mask(painting.size, polygon)) > 120


def tinted(a, where, tint, ceiling=255.0):
    """Recolour what a spell lit, keeping its shading."""
    lum = a[..., :3] @ np.array([0.3, 0.59, 0.11], np.float32)
    a[where, :3] = np.clip(np.minimum(lum[where], ceiling)[:, None] * np.array(tint, np.float32), 0, 255)


def shaman(p, out):
    head_at = lambda points: view(40, 100, 2, points)
    up = lambda points: view(130, 640, 1.5, points)
    low = lambda points: view(300, 1400, 1.25, points)
    head = head_at([(255, 58), (275, 80), (295, 120), (308, 165), (314, 208), (285, 260), (268, 300), (262, 345),
                    (272, 375), (300, 390), (330, 370), (360, 375), (385, 395), (420, 370), (440, 320), (455, 305),
                    (480, 330), (525, 390), (545, 380), (560, 350), (600, 340), (590, 280), (560, 230), (520, 180),
                    (505, 120), (510, 60), (522, 22), (540, 60), (565, 110), (600, 150), (640, 190), (680, 240),
                    (710, 290), (740, 365), (690, 420), (660, 470), (650, 500), (735, 500), (760, 486), (800, 500),
                    (840, 530), (870, 568), (790, 555), (750, 560), (740, 630), (775, 680), (700, 670), (660, 690),
                    (640, 720), (700, 800), (725, 830), (740, 860), (735, 900), (702, 945), (690, 860), (650, 810),
                    (625, 860), (610, 900), (675, 975), (660, 1010), (640, 1060), (665, 1140), (650, 1160),
                    (678, 1230), (680, 1262), (650, 1300), (540, 1300), (505, 1235), (495, 1180), (500, 1140),
                    (480, 1095), (435, 1035), (465, 950), (455, 905), (420, 850), (390, 870), (385, 920), (392, 1012),
                    (360, 985), (330, 950), (305, 880), (302, 860), (340, 820), (320, 800), (262, 780), (232, 790),
                    (240, 760), (262, 735), (255, 700), (215, 645), (180, 650), (140, 675), (92, 714), (105, 680),
                    (130, 640), (170, 600), (200, 588), (228, 590), (232, 510), (190, 495), (143, 468), (150, 360),
                    (160, 270), (200, 220), (232, 180), (248, 130)])
    ribbons = up([(262, 110), (262, 140), (268, 200), (262, 260), (250, 300), (230, 380), (210, 470), (170, 580),
                  (60, 520), (-70, 470), (-60, 380), (40, 260), (120, 180), (225, 90)])
    feathers = up([(262, 640), (272, 700), (255, 760), (225, 830), (170, 870), (100, 910), (95, 850), (130, 820),
                   (80, 740), (90, 715), (190, 680), (240, 640)])
    above = up([(225, -20), (340, -20), (355, 25), (375, 45), (370, 100), (362, 140), (378, 200), (392, 300),
                (405, 380), (414, 440), (325, 440), (310, 330), (290, 270), (268, 140), (245, 90), (262, 60),
                (235, 30)])
    below = up([(383, 660), (465, 660), (480, 780), (495, 870), (525, 1000), (545, 1100), (556, 1205), (478, 1205),
                (458, 1070), (428, 920), (405, 780)])
    foot = low([(186, -10), (243, -10), (258, 130), (290, 270), (312, 430), (340, 560), (372, 720), (398, 858),
                (412, 872), (406, 885), (430, 960), (446, 1000), (432, 1056), (420, 1068), (390, 1064), (345, 1010),
                (350, 955), (335, 890), (340, 840), (325, 770), (290, 600), (262, 450), (238, 300), (210, 180),
                (195, 60)])
    fist = up([(262, 455), (300, 420), (375, 405), (430, 420), (430, 395), (470, 385), (495, 420), (495, 490),
               (470, 500), (480, 530), (470, 640), (420, 672), (330, 680), (270, 640), (240, 540)])
    a, b = up([(355, 340), (430, 740)])
    wrapping = cut(p, up(band((432, 735), (472, 945), 40)), 'no_glow')
    staff = stack(*repeated(wrapping, a, b, [-215, -105]),
                  *[cut(p, piece, 'no_glow') for piece in (ribbons, feathers, above, below, foot, head)])
    s = np.array(staff).astype(np.float32)
    lightning = (s[..., 3] > 0) & (s[..., 2] > s[..., 0] + 14) & (s[..., 2] > 190)
    staff = emptied(staff, [], seed=tuple(map(int, up([(445, 820)])[0])), grow=9,
                    taken=Image.fromarray((lightning * 255).astype(np.uint8)))
    save(staff, -8.9, os.path.join(out, 'Staff.png'))

    cast_at = lambda points: view(1120, 860, 1.6, points)
    arm = cast_at([(100, 40), (170, 90), (200, 200), (262, 195), (305, 205), (335, 262), (385, 325), (445, 355),
                   (498, 310), (520, 290), (548, 284), (575, 300), (590, 320), (585, 345), (550, 362), (548, 392),
                   (610, 430), (645, 430), (655, 400), (672, 398), (700, 420), (720, 440), (715, 465), (695, 490),
                   (652, 505), (680, 535), (690, 560), (670, 580), (640, 582), (606, 545), (592, 562), (610, 600),
                   (603, 632), (580, 640), (555, 620), (545, 592), (520, 605), (515, 635), (490, 642), (465, 630),
                   (442, 590), (420, 585), (385, 570), (325, 565), (270, 545), (215, 520), (150, 512), (105, 470),
                   (100, 380)])
    skin = cast_at([(400, 370), (470, 320), (548, 284), (590, 320), (550, 362), (565, 400), (645, 430), (672, 398),
                    (720, 440), (695, 490), (690, 560), (640, 582), (603, 632), (580, 640), (520, 605), (465, 630),
                    (420, 585), (370, 560), (370, 470)])
    body = solid(p)
    c = np.array(body).astype(np.float32)
    on_arm = zone(p, cast_at([(150, 150), (760, 250), (760, 660), (150, 640)])) & zone(p, arm)
    hand_zone = zone(p, skin)
    r, g, b = c[..., 0], c[..., 1], c[..., 2]
    lightning = ((b > r + 8) & (b > 130)) | (r + g + b > 620)
    flame = (r > 185) & (r > g * 1.45) & ~hand_zone
    taken = Image.fromarray(((on_arm & (lightning | flame)) * 255).astype(np.uint8))
    body = emptied(body, [], seed=(900, 1100), grow=9, taken=taken, force=[arm])
    c = np.array(body).astype(np.float32)
    lum = c[..., :3] @ np.array([0.3, 0.59, 0.11], np.float32)
    hand = hand_zone & on_arm & (lum > 45)                           # leave the dark outlines
    low_light, high_light = np.percentile(lum[hand], (3, 97))        # the spell washed it out: spread its shading again
    shade = 58 + np.clip((lum - low_light) / (high_light - low_light), 0, 1) * 82
    c[hand, :3] = shade[hand, None] * np.array((0.95, 1.10, 0.52), np.float32)        # the other hand's green
    cold = on_arm & (lum > 45) & ~hand_zone & (c[..., 2] > c[..., 0])
    tinted(c, cold, (1.20, 0.92, 0.68), 140.0)                       # the bracer's leather
    body = Image.fromarray(np.clip(c, 0, 255).astype(np.uint8), 'RGBA')
    emptied(body, [head, ribbons, feathers, above, below, foot], seed=(900, 1100), grow=13, spare=[fist],
            magic=[(1180, 1250, 1340, 1420)],
            clear=[((1210, 850, 1720, 1322), arm),
                   ((1270, 1322, 1720, 1470), [(0, 0), (1, 0), (0, 1)])]).save(os.path.join(out, 'Body.png'))


def warlock(p, out):
    head_at = lambda points: view(100, 80, 2, points)
    up = lambda points: view(250, 660, 1.5, points)
    low = lambda points: view(380, 1380, 1.25, points)
    head = head_at([(118, 103), (150, 120), (185, 160), (215, 205), (232, 250), (238, 300), (210, 380), (205, 420),
                    (240, 480), (320, 520), (345, 490), (343, 403), (360, 430), (400, 490), (450, 495), (505, 420),
                    (500, 340), (440, 270), (420, 220), (410, 150), (425, 100), (455, 46), (450, 140), (465, 200),
                    (500, 245), (540, 270), (610, 340), (625, 360), (615, 400), (620, 450), (612, 500), (580, 520),
                    (555, 600), (575, 680), (610, 670), (640, 640), (668, 588), (678, 640), (655, 735), (600, 760),
                    (590, 800), (640, 860), (652, 943), (600, 885), (545, 900), (535, 965), (584, 1030), (550, 1140),
                    (580, 1220), (605, 1262), (605, 1290), (430, 1290), (440, 1230), (450, 1190), (440, 1150),
                    (380, 1080), (385, 1040), (400, 1005), (380, 960), (320, 940), (300, 960), (292, 1027),
                    (260, 950), (262, 915), (295, 860), (250, 825), (195, 830), (170, 800), (118, 682), (190, 740),
                    (250, 740), (245, 660), (200, 625), (150, 600), (110, 500), (80, 470), (85, 440), (100, 390),
                    (140, 320), (168, 240), (165, 200), (130, 125)])
    above = up([(101, -10), (194, -10), (225, 70), (212, 140), (222, 190), (228, 250), (240, 330), (175, 330),
                (168, 260), (140, 205), (150, 130), (105, 60)])
    below = up([(215, 480), (282, 478), (300, 600), (335, 800), (368, 980), (395, 1110), (407, 1205), (356, 1205),
                (330, 1040), (302, 900), (270, 720), (232, 560)])
    foot = low([(121, -10), (165, -10), (190, 130), (215, 280), (248, 420), (275, 560), (300, 700), (320, 800),
                (338, 830), (330, 870), (357, 915), (353, 940), (357, 1058), (343, 1058), (325, 1010), (305, 970),
                (298, 930), (278, 900), (285, 860), (272, 760), (248, 650), (225, 520), (205, 420), (185, 300),
                (152, 140), (128, 40)])
    fist = up([(122, 330), (165, 300), (245, 298), (248, 272), (285, 272), (300, 310), (305, 345), (320, 380),
               (310, 440), (285, 485), (215, 500), (165, 480), (140, 440), (120, 390)])
    a, b = up([(200, 300), (260, 610)])
    wrapping = cut(p, up(band((250, 505), (298, 715), 30)), 'no_glow')
    staff = stack(*repeated(wrapping, a, b, [-135, -70]),
                  *[cut(p, piece, 'no_glow') for piece in (above, below, foot, head)])
    save(staff, -11.3, os.path.join(out, 'Staff.png'))

    cast_at = lambda points: view(1060, 480, 1.6, points)
    arm = cast_at([(150, 240), (216, 172), (208, 232), (195, 275), (306, 290), (265, 360), (240, 390), (245, 420),
                   (225, 460), (262, 485), (240, 500), (262, 545), (235, 545), (275, 600), (300, 670), (345, 695),
                   (430, 710), (500, 700), (515, 690), (540, 640), (555, 600), (575, 565), (600, 545), (618, 558),
                   (615, 590), (600, 610), (598, 640), (620, 660), (660, 660), (690, 628), (720, 640), (728, 600),
                   (720, 565), (738, 557), (757, 590), (765, 620), (757, 665), (740, 680), (748, 715), (742, 735),
                   (700, 750), (690, 775), (650, 800), (630, 820), (575, 830), (555, 845), (480, 865), (455, 905),
                   (448, 875), (380, 880), (360, 920), (325, 920), (340, 890), (250, 888), (150, 870), (100, 800),
                   (50, 700), (0, 600), (0, 240)])
    skin = cast_at([(505, 700), (540, 640), (575, 565), (600, 545), (618, 558), (598, 640), (660, 660), (728, 600),
                    (720, 565), (738, 557), (765, 620), (740, 680), (745, 735), (690, 775), (630, 820), (555, 845),
                    (505, 830)])
    body = solid(p)
    c = np.array(body).astype(np.float32)
    on_arm = zone(p, cast_at([(240, 520), (780, 520), (780, 920), (240, 920)])) & zone(p, arm)
    strokes = on_arm & (c[..., 1] > c[..., 0] + 14) & (c[..., 1] > 90) & ~zone(p, skin)
    taken = Image.fromarray((strokes * 255).astype(np.uint8))
    body = emptied(body, [], seed=(900, 900), grow=11, taken=taken, force=[arm])
    c = np.array(body).astype(np.float32)
    lum = c[..., :3] @ np.array([0.3, 0.59, 0.11], np.float32)
    hand = zone(p, skin) & (lum > 50)
    tinted(c, hand, (1.20, 0.94, 0.82), 165.0)                       # the other hand's skin
    bracer = zone(p, cast_at([(255, 690), (515, 690), (515, 880), (255, 880)])) & zone(p, arm) & (lum > 28)
    tinted(c, bracer & (c[..., 1] > c[..., 0] - 20), (1.24, 0.91, 0.70), 120.0)       # the other bracer's leather
    # Elsewhere the flame only glances off what is near it: take most of that green back out.
    yy, xx = np.mgrid[0:p.height, 0:p.width]
    hx, hy = cast_at([(640, 690)])[0]
    near = np.clip((620 - np.hypot(xx - hx, yy - hy)) / 120, 0, 1) * ~zone(p, skin)
    near *= c[..., 1] > c[..., 0] + 6
    middle = (c[..., 0] + c[..., 2]) / 2
    c[..., 1] += near * 0.85 * np.minimum(middle + 3 - c[..., 1], 0)
    body = Image.fromarray(np.clip(c, 0, 255).astype(np.uint8), 'RGBA')
    emptied(body, [head, above, below, foot], seed=(900, 900), grow=13, spare=[fist],
            clear=[((1140, 420, 1700, 1105), arm)]).save(os.path.join(out, 'Body.png'))


def monk(p, out):
    # The wisps are see-through light over finished paint: take the light back out and the linework is still there.
    body = solid(p)
    c = np.array(body).astype(np.float32)
    arms = np.zeros(c.shape[:2], bool)
    arms[560:1010, 300:780] = True                                   # both arms; the green sash is lower down
    arms[640:1120, 1080:1660] = True
    light = np.clip((c[..., 1] - c[..., 0] - 3) / 90, 0, 0.72) * arms
    c[..., :3] = np.clip((c[..., :3] - light[..., None] * np.array((125, 220, 185), np.float32)) / (1 - light[..., None]),
                         0, 255)
    # What green is left is greyed.
    left = arms & (c[..., 1] > c[..., 0] + 4)
    c[left, 1] = c[left, 0] + 4
    c[left, 2] = np.minimum(c[left, 2], c[left, 0] + 8)
    body = emptied(Image.fromarray(c.astype(np.uint8), 'RGBA'), [], seed=(870, 900), grow=3)
    # The brightest cores still show as thin lines: paint over just those, well inside the outline.
    inside = np.array(body.getchannel('A').filter(ImageFilter.MinFilter(15))) > 200
    healed(body, (light > 0.42) & inside, [view(0, 0, 1, [(0, 0), (1, 0), (0, 1)])]).save(os.path.join(out, 'Body.png'))


HEROES = {'hs_warrior': ('Warrior', warrior), 'hs_mage': ('Wizard', mage), 'hs_rogue': ('Rogue', rogue),
          'hs_cleric': ('Priest', cleric), 'hs_shadow': ('Shadow Priest', shadow),
          'hs_paladin': ('Paladin', paladin), 'hs_dk': ('Death Knight', death_knight),
          'hs_barbarian': ('Barbarian', barbarian), 'hs_spellblade': ('Spellblade', spellblade),
          'hs_shaman': ('Shaman', shaman), 'hs_warlock': ('Warlock', warlock), 'hs_monk': ('Monk', monk)}

if __name__ == '__main__':
    name, pieces = HEROES[sys.argv[1]]
    os.makedirs(sys.argv[2], exist_ok=True)
    painting = os.path.join(ART, name + '.png')
    if not os.path.exists(painting):
        painting = os.path.join(ART, name + '.webp')
    pieces(Image.open(painting).convert('RGBA'), sys.argv[2])
