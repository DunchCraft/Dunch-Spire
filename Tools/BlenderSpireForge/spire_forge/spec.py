"""How a painting is described so it can be cut into layers and given a skeleton.

Units: 1 unit = 1% of the canvas HEIGHT (23.36 px) on both axes. x runs 0..75 left to right, y runs 0..100 top to
bottom, exactly as the grid of `forge_preview.py grid` shows them. Left/right in bone names are the CHARACTER's own.
See specs/README.md for the authoring guide."""
import importlib
import os
import sys

U = 23.36          # pixels per unit
RIGS = {}
GLOWS = ('red', 'orange', 'gold', 'green', 'cyan', 'blue', 'violet', 'magenta', 'white')

ROLE_BY_PREFIX = [('Hips', 'hips'), ('Torso', 'torso'), ('Body', 'torso'), ('Chest', 'chest'), ('Neck', 'neck'), ('Head', 'head'),
                  ('Jaw', 'jaw'), ('Arm', 'arm'), ('Hand', 'hand'), ('Claw', 'hand'), ('Leg', 'leg'), ('Foot', 'foot'),
                  ('Weapon', 'weapon'), ('Shield', 'offhand'), ('Offhand', 'offhand'), ('Cape', 'cape'), ('Cloak', 'cape'),
                  ('Robe', 'robe'), ('Skirt', 'robe'), ('Wing', 'wing'), ('Tail', 'tail'), ('Hair', 'hair'), ('Fx', 'fx')]


def _chain(c, r):
    out = []
    for p in c:
        if len(p) == 3:
            r = p[2]
        if r is None:
            raise ValueError('a point needs a radius: give (x, y, r) or r=')
        out.append((float(p[0]), float(p[1]), float(r)))
    return out


class Part:
    """One piece of the character: a chain of bones plus the seed shapes that mark its pixels."""

    def __init__(self, name, parent, pts, z=0, r=None, seed=None, rigid=False, role=None, bones=None, at=None):
        if len(pts) < 2:
            raise ValueError(name + ': a part needs at least 2 points (they make its bones)')
        self.name, self.parent, self.z, self.rigid, self.at = name, parent, int(z), bool(rigid), at
        # bone points only need a radius when they also mark the part's pixels (no separate seed)
        self.pts = _chain(pts, r if (r is not None or seed is None) else 1.0)
        if seed is None:
            self.seed = [self.pts]
        elif isinstance(seed, tuple):
            self.seed = [_chain([seed], r)]
        elif seed and isinstance(seed[0], tuple):
            self.seed = [_chain(seed, r)]
        else:
            self.seed = [_chain(c if isinstance(c, list) else [c], r) for c in seed]
        n = len(self.pts) - 1
        self.bones = list(bones) if bones else ([name] if n == 1 else ['%s_%d' % (name, i + 1) for i in range(n)])
        if len(self.bones) != n:
            raise ValueError('%s: %d bone names for %d bones' % (name, len(self.bones), n))
        self.role = role or next((v for k, v in ROLE_BY_PREFIX if name.startswith(k)), 'extra')


P = Part


class Rig:
    def __init__(self, key, name, height, parts, ground, cx, main, metal, gloss, glow, relief, sockets, attack, note, top=None):
        self.key, self.name, self.height, self.parts = key, name, float(height), list(parts)
        self.top = top
        self.ground, self.cx, self.main, self.metal, self.gloss = ground, cx, main, float(metal), float(gloss)
        self.glow, self.relief, self.sockets, self.attack, self.note = list(glow), float(relief), dict(sockets or {}), attack, note
        seen, bones = {}, set()
        for p in self.parts:
            if p.name in seen:
                raise ValueError('%s: part %s is defined twice' % (key, p.name))
            if p.parent is not None and p.parent not in seen:
                raise ValueError('%s: part %s comes before its parent %s' % (key, p.name, p.parent))
            for b in p.bones:
                if b in bones or b in ('Root',):
                    raise ValueError('%s: bone %s is used twice' % (key, b))
                bones.add(b)
            seen[p.name] = p
        if not any(p.parent is None for p in self.parts):
            raise ValueError(key + ': no part has parent None')
        if len({p.z for p in self.parts}) > 8:
            raise ValueError(key + ': more than 8 different z layers')
        for g in self.glow:
            if g not in GLOWS:
                raise ValueError('%s: unknown glow colour %s (use %s)' % (key, g, ' '.join(GLOWS)))
        self.by_name = seen

    def attack_parts(self):
        if self.attack:
            return list(self.attack)
        want = {'Arm_' + self.main, 'Hand_' + self.main}
        out = [p.name for p in self.parts if p.name in want]
        grew = True
        while grew:                                   # whatever hangs off the weapon hand
            grew = False
            for p in self.parts:
                if p.parent in out and p.name not in out:
                    out.append(p.name); grew = True
        return out or [p.name for p in self.parts if p.role in ('head', 'jaw')]


def rig(key, name, height, parts, *, top=None, ground=None, cx=None, main='R', metal=0.3, gloss=0.1, glow=(), relief=1.0,
        sockets=None, attack=None, note=''):
    """Register a character.
    height   metres from the ground line up to `top`.
    top      y that `height` is measured to (default: the highest solid pixel). Give the top of the head when horns,
             wings or a raised weapon reach higher than the head.
    ground   y of the ground line (default: the lowest solid pixel). Give it for floating figures (it may exceed 100).
    cx       x of the spot on the ground the figure stands on (default: middle of the solid figure).
    main     'R' or 'L': the character's weapon hand.
    metal    0..1 how much of the figure is polished metal; gloss 0..1 wetness/shine (slime, polished stone).
    glow     colours that really emit light in the painting: any of red orange gold green cyan blue violet magenta white.
    sockets  {'R_equip_joint': ('PartName', (x, y)), ...} to override where the attachment points sit.
    attack   part names that swing when the character attacks (default: the main arm, hand and what it holds)."""
    if key in RIGS:
        raise ValueError(key + ' is defined twice')
    RIGS[key] = Rig(key, name, height, parts, ground, cx, main, metal, gloss, glow, relief, sockets, attack, note, top)
    return RIGS[key]


def humanoid(pelvis, chest, neck, head, armR=None, armL=None, legR=None, legL=None, *, zR=1, zL=-1, zLegR=0, zLegL=0,
             bulk=1.0, limb=1.0, robe=None):
    """Standard two-legged figure.
    pelvis, chest, neck: (x, y) along the spine (hip centre, middle of the ribcage, base of the neck).
    head: (x, y, r) centre and radius of the skull (without hat or hair).
    armR / armL: [shoulder, elbow, wrist] or [shoulder, elbow, wrist, fingertips]; the CHARACTER's right / left.
    legR / legL: [hip, knee, ankle, toe]. Leave out for a robe and give robe=[(x, y, r), ...] from the hips to the hem.
    zR, zL: layer of each arm (+1 in front of the body, -1 behind it). bulk widens the trunk, limb widens the limbs."""
    hx, hy, hr = head
    tb, lb = hr * bulk, hr * limb
    px, py = pelvis
    cxx, cy = chest
    parts = [
        P('Hips', None, [(px, py), (px + (cxx - px) * 0.3, py + (cy - py) * 0.3)], r=1.15 * tb, seed=(px, py, 1.15 * tb)),
        P('Torso', 'Hips', [(px, py, 1.15 * tb), (cxx, cy, 1.3 * tb)]),
        P('Chest', 'Torso', [(cxx, cy, 1.3 * tb), (neck[0], neck[1], 0.6 * tb)]),
        P('Head', 'Chest', [neck, (hx + (hx - neck[0]) * 0.6, hy - hr)], r=hr, seed=(hx, hy, hr)),
    ]
    for side, arm, z in (('R', armR, zR), ('L', armL, zL)):
        if not arm:
            continue
        sh, el, wr = arm[0], arm[1], arm[2]
        if len(arm) > 3:
            tip = arm[3]
        else:
            dx, dy = wr[0] - el[0], wr[1] - el[1]
            n = max((dx * dx + dy * dy) ** 0.5, 1e-6)
            tip = (wr[0] + dx / n * 0.9 * hr, wr[1] + dy / n * 0.9 * hr)
        parts.append(P('Arm_' + side, 'Chest', [(sh[0], sh[1], 0.56 * lb), (el[0], el[1], 0.47 * lb), (wr[0], wr[1], 0.4 * lb)], z=z,
                       bones=['Arm_%s_Upper' % side, 'Arm_%s_Lower' % side]))
        parts.append(P('Hand_' + side, 'Arm_' + side, [(wr[0], wr[1], 0.42 * lb), (tip[0], tip[1], 0.42 * lb)], z=z))
    for side, leg, z in (('R', legR, zLegR), ('L', legL, zLegL)):
        if not leg:
            continue
        hp, kn, an, toe = leg
        parts.append(P('Leg_' + side, 'Hips', [(hp[0], hp[1], 0.72 * lb), (kn[0], kn[1], 0.54 * lb), (an[0], an[1], 0.42 * lb)], z=z,
                       bones=['Leg_%s_Upper' % side, 'Leg_%s_Lower' % side]))
        parts.append(P('Foot_' + side, 'Leg_' + side, [(an[0], an[1], 0.42 * lb), (toe[0], toe[1], 0.36 * lb)], z=z))
    if robe:
        parts.append(P('Robe', 'Hips', robe))
    return parts


def load_all(strict=True):
    """Import every specs/*.py file; each registers its characters with rig(). With strict=False a file that fails to
    load is reported on stderr and skipped, so one broken file does not hide the others."""
    here = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'specs')
    if here not in sys.path:
        sys.path.insert(0, here)
    RIGS.clear()
    for f in sorted(os.listdir(here)):
        if f.endswith('.py') and not f.startswith('_'):
            name = f[:-3]
            try:
                if name in sys.modules:
                    importlib.reload(sys.modules[name])
                else:
                    importlib.import_module(name)
            except Exception:
                if strict:
                    raise
                import traceback
                sys.stderr.write('SPEC FILE FAILED: specs/%s\n%s\n' % (f, traceback.format_exc(limit=-2)))
    return RIGS


def reseed(parts, name, *chains):
    """Replace the seed of one part made by humanoid(): reseed(parts, 'Hand_L', [(x, y, r), ...], ...)."""
    next(p for p in parts if p.name == name).seed = [_chain(c, None) for c in chains]
    return parts


def widen(parts, name, *chains):
    """Add more seed shapes to one part, keeping the ones it has."""
    next(p for p in parts if p.name == name).seed += [_chain(c, None) for c in chains]
    return parts
