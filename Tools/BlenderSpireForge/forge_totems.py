"""The 10 shaman totems: modelled from scratch (they have no painting), textured procedurally, rigged and exported.

  blender -b --factory-startup -P forge_totems.py -- [key...]

Metres, Z up, front faces -Y, origin on the ground. Every piece is weighted to one bone."""
import json
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from spire_forge import export, img, paths   # noqa: E402

TEX = 1024
# zone: base colour, variation colour, metallic, smoothness, emission strength, grain stretch (x, y, z), bump
ZONES = {
    'wood':    ((0.36, 0.22, 0.12), (0.16, 0.09, 0.05), 0.0, 0.22, 0.0, (38, 38, 4), 0.006),
    'darkwood': ((0.22, 0.13, 0.08), (0.09, 0.05, 0.03), 0.0, 0.2, 0.0, (38, 38, 4), 0.006),
    'stone':   ((0.42, 0.40, 0.37), (0.22, 0.21, 0.20), 0.0, 0.18, 0.0, (14, 14, 14), 0.008),
    'slate':   ((0.25, 0.27, 0.30), (0.12, 0.13, 0.15), 0.0, 0.25, 0.0, (14, 14, 14), 0.008),
    'basalt':  ((0.17, 0.14, 0.13), (0.07, 0.05, 0.05), 0.0, 0.2, 0.0, (16, 16, 16), 0.01),
    'bone':    ((0.82, 0.75, 0.60), (0.55, 0.45, 0.30), 0.0, 0.35, 0.0, (26, 26, 10), 0.002),
    'iron':    ((0.34, 0.33, 0.33), (0.24, 0.13, 0.08), 0.85, 0.45, 0.0, (20, 20, 20), 0.003),
    'copper':  ((0.66, 0.36, 0.18), (0.20, 0.38, 0.30), 0.9, 0.5, 0.0, (11, 11, 11), 0.002),
    'leather': ((0.34, 0.17, 0.09), (0.18, 0.09, 0.05), 0.0, 0.3, 0.0, (30, 30, 30), 0.003),
    'rope':    ((0.62, 0.48, 0.28), (0.38, 0.28, 0.15), 0.0, 0.15, 0.0, (80, 80, 80), 0.004),
    'redcloth': ((0.55, 0.10, 0.07), (0.30, 0.05, 0.04), 0.0, 0.2, 0.0, (40, 40, 40), 0.002),
    'feather': ((0.20, 0.45, 0.52), (0.85, 0.80, 0.66), 0.0, 0.25, 0.0, (9, 9, 30), 0.001),
    'fire':    ((1.0, 0.55, 0.08), (1.0, 0.20, 0.02), 0.0, 0.1, 1.0, (9, 9, 7), 0.0),
    'ember':   ((1.0, 0.80, 0.25), (1.0, 0.42, 0.04), 0.0, 0.1, 1.0, (18, 18, 18), 0.0),
    'lava':    ((1.0, 0.45, 0.05), (0.80, 0.10, 0.02), 0.0, 0.3, 1.0, (12, 12, 12), 0.003),
    'ice':     ((0.62, 0.86, 0.97), (0.30, 0.58, 0.86), 0.15, 0.85, 0.28, (10, 10, 6), 0.003),
    'water':   ((0.18, 0.72, 0.78), (0.05, 0.35, 0.62), 0.1, 0.92, 0.45, (10, 10, 10), 0.004),
    'spark':   ((0.75, 0.92, 1.0), (0.25, 0.55, 1.0), 0.0, 0.4, 1.0, (16, 16, 16), 0.0),
    'rune':    ((0.30, 0.95, 0.85), (0.10, 0.60, 0.75), 0.0, 0.4, 1.0, (20, 20, 20), 0.0),
    'goldrune': ((1.0, 0.78, 0.22), (0.90, 0.50, 0.08), 0.0, 0.4, 1.0, (20, 20, 20), 0.0),
    'cloud':   ((0.62, 0.66, 0.75), (0.36, 0.40, 0.52), 0.0, 0.1, 0.12, (7, 7, 9), 0.004),
}
ZLIST = list(ZONES)


class Totem:
    def __init__(self, seed):
        self.rng = random.Random(seed)
        self.verts, self.faces, self.zone, self.bone, self.soft = [], [], [], [], []
        self.floats = {}
        self.b = 'Body'

    # ------------------------------------------------------------ core
    def add(self, bm, zone, bone=None, mat=None, soft=False):
        if mat is not None:
            bm.transform(mat)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.verts.ensure_lookup_table(); bm.verts.index_update()
        base = len(self.verts)
        self.verts += [tuple(v.co) for v in bm.verts]
        self.faces += [[base + v.index for v in f.verts] for f in bm.faces]
        self.zone += [ZLIST.index(zone)] * len(bm.faces)
        self.soft += [soft] * len(bm.faces)
        self.bone += [bone or self.b] * len(bm.verts)
        bm.free()

    def float_bone(self, at):
        name = 'Float_%d' % (len(self.floats) + 1)
        self.floats[name] = Vector(at)
        return name

    # ------------------------------------------------------------ shapes
    def lathe(self, profile, zone, seg=14, wobble=0.0, bone=None, center=(0, 0), soft=False, twist=0.0):
        """Surface of revolution through (radius, z) pairs."""
        bm = bmesh.new()
        rings = []
        for k, (r, z) in enumerate(profile):
            ring = []
            for i in range(seg):
                a = 2 * math.pi * i / seg + twist * k
                rr = r * (1 + wobble * (self.rng.random() - 0.5) * 2)
                ring.append(bm.verts.new((center[0] + rr * math.cos(a), center[1] + rr * math.sin(a), z)))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for i in range(seg):
                bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
        bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
        self.add(bm, zone, bone, soft=soft)

    def box(self, c, size, zone, rot=(0, 0, 0), bevel=0.012, taper=1.0, bone=None):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        for v in bm.verts:
            f = taper if v.co.z > 0 else 1.0
            v.co = Vector((v.co.x * size[0] * f, v.co.y * size[1] * f, v.co.z * size[2]))
        if bevel:
            bmesh.ops.bevel(bm, geom=bm.edges[:] + bm.verts[:], offset=min(bevel, min(size) * 0.3), segments=2,
                            profile=0.5, affect='EDGES')
        m = Matrix.Translation(c) @ (Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X'))
        self.add(bm, zone, bone, m)

    def rock(self, c, r, zone, scale=(1, 1, 1), rough=0.22, sub=2, bone=None, soft=False):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
        for v in bm.verts:
            v.co *= 1 + rough * (self.rng.random() - 0.5) * 2
            v.co = Vector((v.co.x * scale[0], v.co.y * scale[1], v.co.z * scale[2]))
        self.add(bm, zone, bone, Matrix.Translation(c), soft=soft)

    def tube(self, pts, radii, zone, seg=8, bone=None, soft=False, flat=1.0):
        """Sweep a circle (optionally flattened) along points; a zero radius makes a point."""
        bm = bmesh.new()
        pts = [Vector(p) for p in pts]
        rings, prev = [], None
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            ref = prev if prev is not None else (Vector((0, -1, 0)) if abs(d.y) < 0.9 else Vector((1, 0, 0)))
            u = d.cross(ref).normalized(); w = u.cross(d).normalized(); prev = w
            r = radii[i]
            if r <= 1e-4:
                rings.append([bm.verts.new(p)])
            else:
                rings.append([bm.verts.new(p + (u * math.cos(2 * math.pi * k / seg) + w * math.sin(2 * math.pi * k / seg) * flat) * r)
                              for k in range(seg)])
        for a, b in zip(rings, rings[1:]):
            for k in range(seg):
                j = (k + 1) % seg
                if len(a) == 1 and len(b) == 1:
                    continue
                if len(a) == 1:
                    bm.faces.new((a[0], b[j], b[k]))
                elif len(b) == 1:
                    bm.faces.new((a[k], a[j], b[0]))
                else:
                    bm.faces.new((a[k], a[j], b[j], b[k]))
        for end in (rings[0], rings[-1]):
            if len(end) > 1:
                bm.faces.new(end)
        self.add(bm, zone, bone, soft=soft)

    def crystal(self, c, r, h, zone, tilt=(0, 0), seg=6, bone=None):
        bm = bmesh.new()
        rings = [[bm.verts.new((r * s * math.cos(2 * math.pi * i / seg), r * s * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)]
                 for s, z in ((0.65, 0.0), (1.0, h * 0.18), (0.78, h * 0.7))]
        tip = bm.verts.new((r * 0.12, 0, h))
        for a, b in zip(rings, rings[1:]):
            for i in range(seg):
                bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
        for i in range(seg):
            bm.faces.new((rings[-1][i], rings[-1][(i + 1) % seg], tip))
        bm.faces.new(rings[0][::-1])
        m = Matrix.Translation(c) @ Matrix.Rotation(tilt[1], 4, 'Y') @ Matrix.Rotation(tilt[0], 4, 'X')
        self.add(bm, zone, bone, m)

    def ring(self, z, r, thick, zone, seg=16, bone=None, center=(0, 0), tilt=0.0):
        pts = [(center[0] + r * math.cos(2 * math.pi * i / seg), center[1] + r * math.sin(2 * math.pi * i / seg),
                z + tilt * math.cos(2 * math.pi * i / seg)) for i in range(seg + 1)]
        self.tube(pts, [thick] * len(pts), zone, seg=6, bone=bone)

    def flame(self, base, h, r, zone, lean=(0, 0), wave=0.35, bone=None):
        b = Vector(base)
        ph = self.rng.random() * 6.28
        pts, rad = [], []
        for i in range(8):
            t = i / 7
            sway = math.sin(t * 4.2 + ph) * r * wave * t * 2.2
            pts.append(b + Vector((lean[0] * t * t + sway, lean[1] * t * t + sway * 0.4, h * t)))
            rad.append(r * (math.sin(math.pi * min(t * 0.82 + 0.18, 1.0))) if i < 7 else 0.0)
        self.tube(pts, rad, zone, seg=8, bone=bone, flat=0.7)

    def feather(self, at, length, ang, zone='feather', bone=None):
        a = Vector(at)
        d = Vector((math.sin(ang), 0, -math.cos(ang)))
        pts = [a + d * length * t + Vector((0, -0.006, 0)) for t in (0, 0.25, 0.55, 0.82, 1.0)]
        self.tube([a + Vector((0, 0, 0.05)), a], [0.004, 0.004], 'rope', seg=5, bone=bone)
        self.tube(pts, [0.008, 0.045, 0.05, 0.03, 0.0], zone, seg=6, bone=bone, flat=0.18)

    def charm(self, at, bone=None):
        a = Vector(at)
        self.tube([a, a + Vector((0, -0.01, -0.09))], [0.004, 0.004], 'rope', seg=5, bone=bone)
        self.tube([a + Vector((0, -0.01, -0.09)), a + Vector((0, -0.015, -0.14)), a + Vector((0.012, -0.015, -0.19))],
                  [0.018, 0.014, 0.0], 'bone', seg=6, bone=bone)

    def horn(self, base, out, up, r, zone='bone', curl=0.5, bone=None):
        b = Vector(base); o = Vector(out); u = Vector((0, 0, up))
        pts = [b, b + o * 0.55 + u * 0.1, b + o * 0.95 + u * 0.45, b + o * (1.0 - 0.3 * curl) + u]
        self.tube(pts, [r, r * 0.8, r * 0.5, 0.0], zone, seg=8, bone=bone)

    def face(self, z, r, zone, eye='rune', mouth='teeth', s=1.0, bone=None):
        """A carved mask on the front (-Y) of a pole of radius r."""
        y = -r
        self.box((0, y - 0.015 * s, z + 0.085 * s), (0.24 * s, 0.07, 0.045 * s), zone, rot=(0, 0, 0), bone=bone, bevel=0.014)
        for sx in (-1, 1):
            self.box((sx * 0.065 * s, y - 0.03 * s, z + 0.102 * s), (0.12 * s, 0.05, 0.028 * s), zone, rot=(0, sx * 0.35, 0), bone=bone)
            self.rock((sx * 0.058 * s, y - 0.008, z + 0.042 * s), 0.029 * s, eye, scale=(1.25, 0.55, 0.8), rough=0.02, bone=bone)
            self.box((sx * 0.095 * s, y - 0.005, z - 0.005 * s), (0.055 * s, 0.05, 0.07 * s), zone, rot=(0, sx * -0.3, 0), bone=bone)
        self.box((0, y - 0.035 * s, z + 0.0 * s), (0.06 * s, 0.085, 0.13 * s), zone, taper=0.55, bone=bone)
        self.box((0, y - 0.0, z - 0.105 * s), (0.17 * s, 0.045, 0.072 * s), 'darkwood', bone=bone, bevel=0.01)
        if mouth == 'teeth':
            for i in range(5):
                x = (i - 2) * 0.031 * s
                self.box((x, y - 0.025, z - 0.083 * s), (0.022 * s, 0.022, 0.03 * s), 'bone', taper=0.7, bone=bone, bevel=0.005)
        for sx in (-1, 1):
            self.horn((sx * 0.072 * s, y - 0.028, z - 0.13 * s), (sx * 0.045 * s, -0.035, 0), 0.11 * s, 0.019 * s, bone=bone)
        self.box((0, y - 0.015, z - 0.155 * s), (0.2 * s, 0.05, 0.035 * s), zone, bone=bone)

    def rune_column(self, z0, z1, x, r, zone, bone=None):
        y = -r - 0.004
        z = z0
        while z < z1:
            h = 0.06
            self.box((x, y, z + h / 2), (0.009, 0.012, h), zone, bevel=0.002, bone=bone)
            a = self.rng.choice((-0.7, 0.7, 1.57))
            self.box((x + 0.012, y, z + h * self.rng.uniform(0.3, 0.75)), (0.008, 0.012, 0.038), zone, rot=(0, a, 0), bevel=0.002, bone=bone)
            z += h + 0.025

    def base_stones(self, zone='stone', r=0.25, n=9, bone='Base'):
        self.lathe([(r * 0.92, 0.0), (r, 0.03), (r * 0.8, 0.09), (r * 0.62, 0.12)], zone, seg=12, wobble=0.07, bone=bone)
        for i in range(n):
            a = 2 * math.pi * i / n + self.rng.uniform(-0.2, 0.2)
            s = self.rng.uniform(0.055, 0.09)
            self.rock((r * 0.98 * math.cos(a), r * 0.98 * math.sin(a), s * 0.6), s, zone, scale=(1.1, 1.1, 0.75), bone=bone)

    def chain(self, pts, link=0.034, thick=0.0085, zone='iron', bone=None):
        """Interlocking oval links along a path, each turned 90 degrees to the one before."""
        pts = [Vector(p) for p in pts]
        step, travelled, n = link * 1.45, link * 0.5, 0
        for a, b in zip(pts, pts[1:]):
            seg = (b - a).length
            d = (b - a).normalized()
            u = d.cross(Vector((0, 1, 0)) if abs(d.y) < 0.9 else Vector((1, 0, 0))).normalized()
            v = d.cross(u).normalized()
            while travelled < seg:
                c = a + d * travelled
                w = u if n % 2 == 0 else v
                loop = [c + d * math.cos(k / 10 * 6.2832) * link + w * math.sin(k / 10 * 6.2832) * link * 0.62 for k in range(11)]
                self.tube(loop, [thick] * len(loop), zone, seg=5, bone=bone)
                travelled += step
                n += 1
            travelled -= seg

    def wraps(self, z, r, turns=4, zone='rope', bone=None):
        for i in range(turns):
            self.ring(z + i * 0.026, r + 0.006, 0.014, zone, bone=bone, tilt=self.rng.uniform(-0.01, 0.01))


# ---------------------------------------------------------------- the ten designs
def searing(t):
    t.base_stones('stone')
    t.lathe([(0.15, 0.08), (0.14, 0.2), (0.155, 0.45), (0.13, 0.72), (0.15, 0.88)], 'wood', seg=16, wobble=0.04)
    t.wraps(0.16, 0.14, 3, 'leather'); t.wraps(0.76, 0.132, 4, 'rope')
    t.face(0.5, 0.15, 'wood', eye='ember', s=1.15)
    for sx in (-1, 1):
        t.feather((sx * 0.16, -0.05, 0.83), 0.27, sx * 0.35, 'redcloth'); t.charm((sx * 0.12, -0.1, 0.8))
    t.b = 'Crown'
    t.lathe([(0.11, 0.86), (0.19, 0.93), (0.24, 1.04), (0.25, 1.07), (0.2, 1.07), (0.15, 1.0)], 'iron', seg=16)
    t.ring(1.07, 0.245, 0.016, 'iron')
    for i in range(6):
        a = 2 * math.pi * i / 6
        t.horn((0.22 * math.cos(a), 0.22 * math.sin(a), 1.05), (0.07 * math.cos(a), 0.07 * math.sin(a), 0), 0.13, 0.022, 'iron', curl=1.2)
    t.rock((0, 0, 1.06), 0.16, 'lava', scale=(1, 1, 0.45))
    for i, (x, y, h, r) in enumerate(((0, 0, 0.46, 0.11), (-0.09, -0.03, 0.3, 0.07), (0.1, 0.02, 0.33, 0.07), (0.02, -0.09, 0.22, 0.06), (-0.03, 0.09, 0.27, 0.06))):
        t.flame((x, y, 1.06), h, r, 'fire', lean=(x * 0.6, y * 0.6), bone=t.float_bone((x, y, 1.1)))
        t.flame((x * 0.6, y - 0.04, 1.07), h * 0.6, r * 0.55, 'ember', bone='Float_%d' % len(t.floats))
    return (0, -0.05, 1.3)


def frostbind(t):
    t.base_stones('slate', n=8)
    t.lathe([(0.17, 0.08), (0.125, 0.3), (0.14, 0.62), (0.11, 0.86), (0.13, 0.94)], 'slate', seg=8, wobble=0.05)
    t.face(0.55, 0.135, 'slate', eye='ice', mouth='none')
    t.chain([((0.168 - 0.028 * k / 24) * math.cos(k * 0.42 - 2.4), (0.168 - 0.028 * k / 24) * math.sin(k * 0.42 - 2.4), 0.17 + 0.0115 * k)
             for k in range(25)])
    for i in range(7):
        a = 2 * math.pi * i / 7
        t.crystal((0.2 * math.cos(a), 0.2 * math.sin(a), 0.06), 0.045, 0.2 + 0.1 * (i % 3), 'ice', tilt=(-0.45 * math.sin(a), 0.45 * math.cos(a)))
    t.b = 'Crown'
    t.lathe([(0.14, 0.92), (0.18, 0.97), (0.13, 1.02)], 'iron', seg=8)
    t.crystal((0, 0, 0.98), 0.12, 0.62, 'ice')
    for sx, h, a in ((-1, 0.4, -0.55), (1, 0.34, 0.6)):
        t.crystal((sx * 0.08, 0, 0.99), 0.07, h, 'ice', tilt=(0, a))
    t.crystal((0, 0.08, 0.99), 0.06, 0.3, 'ice', tilt=(-0.55, 0))
    for sx in (-1, 1):
        for k in range(3):
            t.crystal((sx * (0.1 + k * 0.018), -0.1, 0.96), 0.014, -0.1 - 0.035 * k, 'ice')
        b = t.float_bone((sx * 0.3, 0, 1.28))
        t.crystal((sx * 0.3, 0, 1.2), 0.035, 0.17, 'ice', tilt=(0, sx * 0.25), bone=b)
    return (0, -0.1, 1.35)


def healing(t):
    t.base_stones('stone', r=0.27)
    t.lathe([(0.13, 0.08), (0.11, 0.3), (0.13, 0.6), (0.12, 0.78)], 'wood', seg=14, wobble=0.035)
    t.face(0.47, 0.128, 'wood', eye='rune', mouth='none', s=0.95)
    t.wraps(0.15, 0.118, 3, 'rope'); t.wraps(0.66, 0.122, 3, 'leather')
    for sx in (-1, 1):
        t.feather((sx * 0.15, -0.03, 0.74), 0.24, sx * 0.3); t.charm((sx * 0.21, -0.02, 0.98))
    t.b = 'Crown'
    t.lathe([(0.1, 0.76), (0.2, 0.83), (0.31, 0.96), (0.33, 1.0), (0.29, 1.0), (0.2, 0.92)], 'stone', seg=18)
    t.ring(0.995, 0.31, 0.022, 'stone', seg=20)
    t.lathe([(0.29, 0.95), (0.27, 0.975), (0.12, 0.985)], 'water', seg=18)
    for sx in (-1, 0, 1):
        x = sx * 0.19
        y = -0.26 if sx == 0 else -0.23
        t.tube([(x, y + 0.06, 0.985), (x * 1.08, y - 0.05, 0.985), (x * 1.16, y - 0.11, 0.9), (x * 1.2, y - 0.125, 0.68), (x * 1.2, y - 0.13, 0.45)],
               [0.022, 0.03, 0.027, 0.02, 0.0], 'water', flat=0.55)
    t.lathe([(0.06, 0.97), (0.035, 1.14), (0.05, 1.18)], 'stone', seg=10)
    b = t.float_bone((0, 0, 1.36))
    t.rock((0, 0, 1.33), 0.085, 'water', rough=0.03, bone=b)
    t.crystal((0, 0, 1.36), 0.062, 0.14, 'water', seg=10, bone=b)
    for i in range(3):
        a = i * 2.1 + 0.4
        t.rock((0.19 * math.cos(a), 0.19 * math.sin(a), 1.2 + 0.07 * i), 0.027, 'water', rough=0.04, bone=b)
    return (0, -0.1, 1.35)


def stoneclaw(t):
    t.base_stones('stone', r=0.3, n=11)
    t.rock((0, 0, 0.28), 0.21, 'stone', scale=(1.05, 0.95, 1.0), rough=0.13)
    t.rock((0, 0, 0.55), 0.19, 'stone', scale=(1.0, 0.9, 0.95), rough=0.13)
    t.face(0.55, 0.175, 'stone', eye='goldrune', s=1.2)
    t.wraps(0.36, 0.17, 2, 'leather')
    for sx in (-1, 1):
        t.rock((sx * 0.22, 0, 0.62), 0.11, 'stone', rough=0.18)
        t.tube([(sx * 0.25, 0, 0.62), (sx * 0.38, -0.02, 0.76), (sx * 0.36, -0.08, 0.98)], [0.085, 0.075, 0.07], 'stone', seg=7)
        t.rock((sx * 0.36, -0.09, 1.0), 0.1, 'stone', rough=0.14)
        for k in range(3):
            x = sx * (0.36 + (k - 1) * 0.085)
            t.tube([(x, -0.11, 1.05), (x + sx * 0.02, -0.19, 1.14), (x - sx * 0.01, -0.29, 1.12), (x - sx * 0.03, -0.34, 1.02)],
                   [0.042, 0.034, 0.022, 0.0], 'bone', seg=7)
    t.b = 'Crown'
    t.rock((0, 0, 0.82), 0.16, 'stone', scale=(1.1, 0.95, 0.85), rough=0.15)
    for x, y, h, lean in ((0, 0, 0.34, 0), (-0.09, 0.03, 0.22, -0.4), (0.1, 0.02, 0.25, 0.42), (0.01, 0.09, 0.2, 0.0)):
        t.crystal((x, y, 0.88), 0.055, h, 'stone', tilt=(0, lean), seg=5)
    for k in (-1, 0, 1):    # three claw slashes
        x = k * 0.042
        t.tube([(x + 0.035, -0.146, 0.9), (x, -0.166, 0.835), (x - 0.035, -0.146, 0.77)], [0.0, 0.015, 0.0], 'goldrune', seg=5)
    return (0, -0.25, 0.95)


def storm(t):
    t.base_stones('slate', n=8)
    t.lathe([(0.14, 0.08), (0.11, 0.35), (0.125, 0.75), (0.09, 0.98)], 'darkwood', seg=14, wobble=0.04)
    t.face(0.55, 0.125, 'darkwood', eye='spark', s=1.0)
    t.wraps(0.16, 0.12, 3, 'leather'); t.wraps(0.82, 0.104, 4, 'rope')
    t.rune_column(0.22, 0.38, -0.02, 0.114, 'spark')
    t.b = 'Crown'
    t.box((0, 0, 1.02), (0.46, 0.13, 0.085), 'darkwood', taper=0.85)
    for sx in (-1, 1):
        # spread thunderbird wings
        for k in range(4):
            x = sx * (0.17 + k * 0.075)
            t.tube([(x, 0, 1.05), (x + sx * 0.08, 0, 1.05 + 0.2 - k * 0.025), (x + sx * 0.16, 0, 1.05 + 0.33 - k * 0.05)],
                   [0.028, 0.046, 0.0], 'copper', seg=8, flat=0.25)
        t.feather((sx * 0.22, -0.04, 0.98), 0.22, sx * 0.15); t.feather((sx * 0.14, -0.06, 0.98), 0.18, sx * 0.05, 'redcloth')
    t.rock((0, -0.02, 1.15), 0.095, 'copper', scale=(1, 1.05, 1.15), rough=0.02)
    t.tube([(0, -0.09, 1.19), (0, -0.19, 1.17), (0, -0.215, 1.09)], [0.045, 0.03, 0.0], 'bone')
    for sx in (-1, 1):
        t.rock((sx * 0.045, -0.103, 1.19), 0.022, 'spark', rough=0.02)
        t.horn((sx * 0.05, 0.02, 1.23), (sx * 0.06, 0, 0), 0.15, 0.022, 'copper', curl=0.2)
    t.tube([(0, 0, 1.22), (0, 0, 1.55)], [0.016, 0.01], 'iron')
    b = t.float_bone((0, 0, 1.58))
    t.rock((0, 0, 1.58), 0.045, 'spark', rough=0.3, sub=1, bone=b)
    for sx in (-1, 1):
        pts = [(0, -0.01, 1.56), (sx * 0.12, -0.02, 1.54), (sx * 0.09, -0.02, 1.45), (sx * 0.24, -0.03, 1.41), (sx * 0.21, -0.03, 1.33), (sx * 0.36, -0.03, 1.28)]
        t.tube(pts, [0.014, 0.013, 0.011, 0.01, 0.007, 0.0], 'spark', seg=5, bone=b)
    return (0, -0.05, 1.56)


def capacitor(t):
    t.lathe([(0.26, 0.0), (0.27, 0.05), (0.2, 0.07), (0.2, 0.13), (0.14, 0.16)], 'iron', seg=8, bone='Base')
    for i in range(8):
        a = 2 * math.pi * i / 8 + 0.39
        t.rock((0.235 * math.cos(a), 0.235 * math.sin(a), 0.07), 0.024, 'copper', rough=0.02, sub=1, bone='Base')
    t.lathe([(0.11, 0.14), (0.09, 0.42), (0.11, 0.48)], 'darkwood', seg=12)
    t.face(0.33, 0.1, 'darkwood', eye='spark', mouth='none', s=0.72)
    for i in range(7):
        z = 0.52 + i * 0.075
        t.lathe([(0.09, z - 0.012), (0.165 - i * 0.006, z), (0.09, z + 0.022)], 'copper', seg=20)
    t.lathe([(0.06, 0.48), (0.06, 1.05)], 'iron', seg=10)
    t.b = 'Crown'
    t.lathe([(0.1, 1.04), (0.15, 1.08), (0.08, 1.12)], 'iron', seg=12)
    for i in range(4):
        a = i * math.pi / 2 + math.pi / 4
        c, s = math.cos(a), math.sin(a)
        t.tube([(0.11 * c, 0.11 * s, 1.08), (0.24 * c, 0.24 * s, 1.2), (0.2 * c, 0.2 * s, 1.36), (0.1 * c, 0.1 * s, 1.43)],
               [0.028, 0.024, 0.02, 0.0], 'copper')
        t.rock((0.1 * c, 0.1 * s, 1.43), 0.026, 'spark', rough=0.02, sub=1)
    b = t.float_bone((0, 0, 1.27))
    t.crystal((0, 0, 1.27), 0.085, 0.16, 'spark', bone=b)
    t.crystal((0, 0, 1.27), 0.085, -0.11, 'spark', bone=b)
    for i in range(4):
        a = i * math.pi / 2 + math.pi / 4
        c, s = math.cos(a), math.sin(a)
        t.tube([(0.05 * c, 0.05 * s, 1.29), (0.1 * c, 0.1 * s, 1.34), (0.11 * c, 0.11 * s, 1.41)], [0.007, 0.01, 0.003], 'spark', seg=5, bone=b)
    for sx in (-1, 1):
        t.ring(0.74, 0.05, 0.012, 'iron', seg=10, center=(sx * 0.19, 0))
        t.feather((sx * 0.2, -0.02, 0.69), 0.2, sx * 0.2, 'redcloth')
    return (0, -0.05, 1.27)


def magma(t):
    t.base_stones('basalt', r=0.33, n=12)
    t.lathe([(0.29, 0.08), (0.22, 0.3), (0.17, 0.52), (0.135, 0.76), (0.125, 0.92), (0.14, 0.98), (0.09, 0.98), (0.07, 0.9)],
            'basalt', seg=13, wobble=0.14)
    for i in range(6):
        a = 2 * math.pi * i / 6 + 0.35
        if abs(math.sin(a) + 1) < 0.2:
            continue
        pts, rad = [], []
        ang = a
        for k, (r, z) in enumerate(((0.137, 0.95), (0.152, 0.76), (0.188, 0.54), (0.235, 0.32), (0.3, 0.12))):
            ang += t.rng.uniform(-0.17, 0.17)
            pts.append((r * math.cos(ang), r * math.sin(ang), z)); rad.append(0.03 - k * 0.004)
        t.tube(pts, rad, 'lava', seg=6)
    t.face(0.46, 0.195, 'basalt', eye='ember', mouth='none', s=1.1)
    t.box((0, -0.215, 0.335), (0.14, 0.03, 0.05), 'lava')
    for i in range(7):
        a = 2 * math.pi * i / 7
        t.crystal((0.135 * math.cos(a), 0.135 * math.sin(a), 0.92), 0.05, 0.16 + 0.08 * (i % 2), 'basalt', tilt=(-0.3 * math.sin(a), 0.3 * math.cos(a)), seg=5)
    t.b = 'Crown'
    t.lathe([(0.1, 0.9), (0.115, 0.99), (0.07, 1.03)], 'lava', seg=13)
    for x, y, h, r in ((0, 0, 0.2, 0.07), (-0.05, -0.02, 0.13, 0.045), (0.055, 0.02, 0.14, 0.045)):
        t.flame((x, y, 0.99), h, r, 'fire', lean=(x * 0.5, y * 0.5))
    for i, (x, z, s) in enumerate(((-0.13, 1.2, 0.042), (0.1, 1.3, 0.032), (0.0, 1.42, 0.025), (0.17, 1.12, 0.028))):
        b = t.float_bone((x, 0, z))
        t.rock((x, 0, z), s, 'lava', sub=1, rough=0.35, bone=b)
    return (0, -0.05, 1.08)


def grounding(t):
    t.base_stones('stone', r=0.29, n=10)
    t.lathe([(0.2, 0.08), (0.18, 0.2), (0.14, 0.72), (0.15, 0.8)], 'stone', seg=4, twist=0.0)
    t.box((0, 0, 0.86), (0.33, 0.33, 0.11), 'stone', taper=0.85, bevel=0.03)
    t.face(0.55, 0.125, 'stone', eye='rune', mouth='none', s=0.95)
    for sx in (-1, 1):
        t.rune_column(0.2, 0.36, sx * 0.05, 0.12, 'rune')
    t.box((0, -0.175, 0.22), (0.3, 0.05, 0.06), 'iron')
    for sx in (-1, 1):
        t.tube([(sx * 0.14, -0.17, 0.22), (sx * 0.27, -0.2, 0.08), (sx * 0.34, -0.22, 0.02)], [0.03, 0.025, 0.012], 'iron')
        t.chain([(sx * 0.165, -0.11, 0.83), (sx * 0.215, -0.14, 0.6), (sx * 0.25, -0.16, 0.36), (sx * 0.265, -0.19, 0.13)])
    t.b = 'Crown'
    t.rock((0, 0, 0.96), 0.1, 'stone', rough=0.08)
    t.tube([(0, 0, 1.0), (0, 0, 1.58)], [0.028, 0.012], 'copper')
    t.crystal((0, 0, 1.55), 0.028, 0.12, 'copper')
    for sx in (-1, 1):
        t.tube([(0, 0, 1.18), (sx * 0.2, 0, 1.22), (sx * 0.23, 0, 1.45)], [0.022, 0.019, 0.0], 'copper')
        t.charm((sx * 0.19, -0.01, 1.2))
    for i, r in enumerate((0.11, 0.085, 0.062)):
        b = t.float_bone((0, 0, 1.08 + i * 0.14))
        t.ring(1.08 + i * 0.14, r, 0.011, 'rune', seg=18, bone=b, tilt=0.012 * (i - 1))
    return (0, 0, 1.6)


def cloudburst(t):
    t.base_stones('stone', r=0.24, n=8)
    t.lathe([(0.12, 0.08), (0.095, 0.4), (0.11, 0.85)], 'wood', seg=13, wobble=0.035)
    t.face(0.5, 0.11, 'wood', eye='water', mouth='none', s=0.88)
    t.wraps(0.14, 0.105, 3, 'rope'); t.wraps(0.72, 0.104, 4, 'leather')
    t.rune_column(0.22, 0.38, 0.0, 0.1, 'rune')
    for sx in (-1, 1):
        t.tube([(sx * 0.05, 0, 0.8), (sx * 0.21, 0, 0.92), (sx * 0.27, 0, 1.08)], [0.038, 0.03, 0.02], 'wood')
        t.feather((sx * 0.2, -0.03, 0.9), 0.22, sx * 0.18); t.charm((sx * 0.27, -0.01, 1.04))
    t.b = 'Crown'
    b = t.float_bone((0, 0, 1.32))
    for x, y, z, r in ((0, 0, 1.34, 0.19), (-0.19, 0.01, 1.28, 0.13), (0.2, 0.0, 1.29, 0.14), (-0.08, -0.08, 1.27, 0.12),
                       (0.09, -0.08, 1.28, 0.11), (-0.1, 0.04, 1.43, 0.11), (0.1, 0.05, 1.42, 0.12), (-0.31, 0.0, 1.26, 0.075), (0.32, 0.01, 1.26, 0.08)):
        t.rock((x, y, z), r, 'cloud', rough=0.05, sub=2, scale=(1.05, 0.9, 0.85), bone=b)
    for i in range(13):
        x = -0.3 + i * 0.05 + t.rng.uniform(-0.012, 0.012)
        z = 1.17 - t.rng.uniform(0, 0.1)
        y = t.rng.uniform(-0.12, 0.02)
        t.tube([(x, y, z), (x - 0.008, y, z - 0.07), (x - 0.014, y, z - 0.12)], [0.004, 0.013, 0.0], 'water', seg=5, bone=b)
    t.lathe([(0.05, 0.84), (0.16, 0.9), (0.18, 0.95), (0.15, 0.95), (0.09, 0.9)], 'copper', seg=14)
    t.lathe([(0.15, 0.92), (0.07, 0.935)], 'water', seg=14)
    return (0, -0.1, 1.2)


def fireelem(t):
    t.base_stones('basalt', r=0.3, n=11)
    t.lathe([(0.17, 0.08), (0.11, 0.3), (0.13, 0.52)], 'basalt', seg=10, wobble=0.1)
    t.lathe([(0.1, 0.5), (0.17, 0.57), (0.14, 0.62)], 'iron', seg=10)
    t.rune_column(0.18, 0.44, 0.0, 0.125, 'goldrune')
    for k, (z, h) in enumerate(((0.6, 0.42), (0.6, 0.3))):
        for i in range(5):
            a = 2 * math.pi * i / 5 + k * 0.6
            t.flame((0.09 * math.cos(a), 0.09 * math.sin(a), z), h, 0.075 - k * 0.02, 'fire' if k == 0 else 'ember',
                    lean=(0.11 * math.cos(a), 0.11 * math.sin(a)))
    t.b = 'Crown'
    t.flame((0, 0.03, 0.72), 0.62, 0.19, 'fire', wave=0.1)
    t.rock((0, -0.05, 1.07), 0.17, 'basalt', scale=(1.0, 0.75, 1.12), rough=0.07)
    t.face(1.07, 0.168, 'basalt', eye='ember', s=1.2)
    for sx in (-1, 1):
        t.horn((sx * 0.13, -0.05, 1.17), (sx * 0.22, 0, 0), 0.38, 0.055, 'bone', curl=0.55)
        t.flame((sx * 0.1, 0.03, 1.15), 0.38, 0.065, 'fire', lean=(sx * 0.12, 0))
        b = t.float_bone((sx * 0.42, -0.04, 0.92))
        t.rock((sx * 0.42, -0.04, 0.92), 0.105, 'basalt', rough=0.2, bone=b)
        for k in range(3):
            t.tube([(sx * (0.38 + 0.045 * k), -0.1, 0.88), (sx * (0.39 + 0.05 * k), -0.17, 0.8), (sx * (0.37 + 0.05 * k), -0.2, 0.73)],
                   [0.032, 0.022, 0.0], 'basalt', seg=6, bone=b)
        t.ring(0.92, 0.075, 0.018, 'lava', seg=12, center=(sx * 0.42, -0.04), bone=b)
        t.flame((sx * 0.42, -0.02, 0.98), 0.26, 0.055, 'fire', lean=(sx * 0.06, 0), bone=b)
    t.flame((0, 0.0, 1.22), 0.42, 0.09, 'ember', wave=0.3)
    return (0, -0.25, 1.05)


TOTEMS = [('searing', 'Searing Totem', searing), ('frostbind', 'Frostbind Totem', frostbind),
          ('healing', 'Healing Stream Totem', healing), ('stoneclaw', 'Stoneclaw Totem', stoneclaw),
          ('storm', 'Storm Totem', storm), ('capacitor', 'Capacitor Totem', capacitor), ('magma', 'Magma Totem', magma),
          ('grounding', 'Grounding Totem', grounding), ('cloudburst', 'Cloudburst Totem', cloudburst),
          ('fireelem', 'Fire Elemental Totem', fireelem)]


# ---------------------------------------------------------------- textures
def vnoise(p, seed=0):
    """Value noise, 0..1, for points (N, 3)."""
    i = np.floor(p).astype(np.int64)
    f = (p - i).astype(np.float32)
    f = f * f * (3 - 2 * f)

    def h(dx, dy, dz):
        n = ((i[:, 0] + dx) * 374761393 + (i[:, 1] + dy) * 668265263 + (i[:, 2] + dz) * 2147483647 + seed * 1442695040888963407 % (1 << 31))
        n = (n ^ (n >> 13)) * 1274126177
        return ((n ^ (n >> 16)) & 0xFFFF).astype(np.float32) / 65535.0
    fx, fy, fz = f[:, 0], f[:, 1], f[:, 2]
    a = h(0, 0, 0) * (1 - fx) + h(1, 0, 0) * fx; b = h(0, 1, 0) * (1 - fx) + h(1, 1, 0) * fx
    c = h(0, 0, 1) * (1 - fx) + h(1, 0, 1) * fx; d = h(0, 1, 1) * (1 - fx) + h(1, 1, 1) * fx
    return (a * (1 - fy) + b * fy) * (1 - fz) + (c * (1 - fy) + d * fy) * fz


def fbm(p, seed=0):
    return (vnoise(p, seed) * 0.6 + vnoise(p * 2.13, seed + 1) * 0.28 + vnoise(p * 4.37, seed + 2) * 0.12)


def vertex_ao(verts, faces, normals, soft_v):
    tree = BVHTree.FromPolygons([tuple(v) for v in verts], faces)
    rng = random.Random(7)
    dirs = []
    while len(dirs) < 40:
        d = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))
        if 0.1 < d.length <= 1:
            dirs.append(d.normalized())
    ao = np.ones(len(verts), np.float32)
    for i, v in enumerate(verts):
        if soft_v[i]:
            continue
        n = Vector(normals[i])
        o = Vector(v) + n * 0.004
        hit = tot = 0.0
        for d in dirs:
            c = d.dot(n)
            if c <= 0.15:
                continue
            tot += c
            r = tree.ray_cast(o, d, 0.22)
            if r[0] is not None or o.z + d.z * 0.22 < 0:
                hit += c
        ao[i] = 1.0 - 0.8 * hit / max(tot, 1e-6)
    return ao


def textures(key, me, t, folder):
    n_v = len(me.vertices)
    co = np.array([v.co[:] for v in me.vertices], np.float32)
    vn = np.array([v.normal[:] for v in me.vertices], np.float32)
    soft_v = np.zeros(n_v, bool)
    for fi, f in enumerate(t.faces):
        if ZONES[ZLIST[t.zone[fi]]][4] > 0.5:
            soft_v[f] = True
    ao_v = vertex_ao(co, t.faces, vn, soft_v)
    # convexity per vertex, for painted edge highlights
    conv = np.zeros(n_v, np.float32); cnt = np.zeros(n_v, np.float32)
    for e in me.edges:
        a, b = e.vertices
        d = co[a] - co[b]; d /= max(np.linalg.norm(d), 1e-6)
        conv[a] += float(np.dot(vn[a], d)); cnt[a] += 1
        conv[b] -= float(np.dot(vn[b], d)); cnt[b] += 1
    conv = np.clip(conv / np.maximum(cnt, 1), -0.6, 0.6)

    uv = np.zeros(len(me.loops) * 2, np.float32); me.uv_layers[0].data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
    me.calc_loop_triangles()
    P = np.zeros((TEX, TEX, 3), np.float32); T = np.zeros_like(P); B = np.zeros_like(P)
    AO = np.zeros((TEX, TEX), np.float32); CV = np.zeros_like(AO)
    Z = np.full((TEX, TEX), -1, np.int16)
    for tri in me.loop_triangles:
        vi = list(tri.vertices)
        u = uv[list(tri.loops)]
        px = u[:, 0] * TEX - 0.5; py = (1 - u[:, 1]) * TEX - 0.5
        x0, x1 = max(int(px.min()) - 1, 0), min(int(px.max()) + 2, TEX - 1)
        y0, y1 = max(int(py.min()) - 1, 0), min(int(py.max()) + 2, TEX - 1)
        det = (py[1] - py[2]) * (px[0] - px[2]) + (px[2] - px[1]) * (py[0] - py[2])
        if abs(det) < 1e-9 or x1 < x0 or y1 < y0:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        w0 = ((py[1] - py[2]) * (gx - px[2]) + (px[2] - px[1]) * (gy - py[2])) / det
        w1 = ((py[2] - py[0]) * (gx - px[2]) + (px[0] - px[2]) * (gy - py[2])) / det
        w2 = 1 - w0 - w1
        inside = (w0 >= -0.03) & (w1 >= -0.03) & (w2 >= -0.03)
        if not inside.any():
            continue
        ys, xs = gy[inside], gx[inside]
        w = np.stack([w0[inside], w1[inside], w2[inside]], 1).astype(np.float32)
        P[ys, xs] = w @ co[vi]
        AO[ys, xs] = w @ ao_v[vi]
        CV[ys, xs] = w @ conv[vi]
        Z[ys, xs] = t.zone[tri.polygon_index]
        # tangent frame: world direction of +u and +v
        e1, e2 = co[vi[1]] - co[vi[0]], co[vi[2]] - co[vi[0]]
        d1, d2 = u[1] - u[0], u[2] - u[0]
        r = d1[0] * d2[1] - d2[0] * d1[1]
        if abs(r) > 1e-12:
            tu = (e1 * d2[1] - e2 * d1[1]) / r; tv = (e2 * d1[0] - e1 * d2[0]) / r
            T[ys, xs] = tu / max(np.linalg.norm(tu), 1e-9)
            B[ys, xs] = tv / max(np.linalg.norm(tv), 1e-9)

    cov = Z >= 0
    alb = np.zeros((TEX, TEX, 3), np.float32); nrm = np.zeros_like(alb); emi = np.zeros_like(alb)
    msk = np.zeros((TEX, TEX, 4), np.float32)
    nrm[..., :2] = 0.5; nrm[..., 2] = 1.0
    height = float(co[:, 2].max())
    for zi, zname in enumerate(ZLIST):
        m = Z == zi
        if not m.any():
            continue
        base, var, metal, smooth, glow, stretch, bump = ZONES[zname]
        p = P[m]
        st = np.array(stretch, np.float32)
        nz = fbm(p * st, 11 + zi)
        blot = fbm(p * 6.0, 3)
        k = img.smoothstep(0.38, 0.66, nz)[:, None]
        col = np.array(base, np.float32) * (1 - k) + np.array(var, np.float32) * k
        col *= (0.86 + 0.28 * blot)[:, None]
        if zname == 'wood' or zname == 'darkwood':
            grain = np.abs(np.sin((p[:, 0] * 90 + fbm(p * np.array([20, 20, 3], np.float32), 5) * 9)))
            col *= (0.82 + 0.18 * img.smoothstep(0.0, 0.5, grain))[:, None]
        if zname in ('stone', 'slate', 'basalt'):
            speck = vnoise(p * 110.0, 9)
            col *= (1 + 0.22 * (img.smoothstep(0.72, 0.9, speck) - img.smoothstep(0.28, 0.1, speck)))[:, None]
            crack = 1 - img.smoothstep(0.0, 0.035, np.abs(fbm(p * 9.0, 21) - 0.5))
            col *= (1 - 0.45 * crack)[:, None]
        if zname == 'stone':
            moss = img.smoothstep(0.55, 0.72, fbm(p * 11.0, 31)) * img.smoothstep(0.35, 0.08, p[:, 2])
            col = col * (1 - moss[:, None]) + np.array((0.22, 0.34, 0.12), np.float32) * moss[:, None]
        ao = AO[m]; cv = CV[m]
        if glow > 0.5:
            hot = img.smoothstep(0.35, 0.7, fbm(p * 14.0, 41))
            col = col * (1 - 0.35 * hot[:, None]) + np.array(base, np.float32) * 0.35 * hot[:, None] + 0.12 * hot[:, None]
            col = np.clip(col, 0, 1)
            alb[m] = col; emi[m] = col * glow
        else:
            shade = 0.45 + 0.55 * ao
            shade *= 0.82 + 0.18 * img.smoothstep(0.0, height * 0.8, p[:, 2])
            painted = col * shade[:, None]
            edge = img.smoothstep(0.08, 0.4, cv)
            painted += (col * 0.55 + 0.1) * (edge * 0.55)[:, None]
            alb[m] = np.clip(painted * 1.08, 0, 1)
            if glow > 0:
                emi[m] = col * glow
        msk[m] = np.stack([np.full(len(p), metal), np.clip(0.3 + 0.7 * ao, 0, 1), np.clip(0.5 + (nz - 0.5) * 0.6 + cv * 0.4, 0, 1),
                           np.clip(smooth + (blot - 0.5) * 0.18, 0, 1)], 1)
        if bump > 0:
            eps = 0.004
            h0 = fbm(p * st, 11 + zi)
            du = (fbm((p + T[m] * eps) * st, 11 + zi) - h0) / eps * bump
            dv = (fbm((p + B[m] * eps) * st, 11 + zi) - h0) / eps * bump
            nn = np.stack([-du, -dv, np.ones(len(p), np.float32)], 1)
            nn /= np.linalg.norm(nn, axis=1)[:, None]
            nrm[m] = nn * 0.5 + 0.5
    w = cov.astype(np.float32)
    alb = img.pull_push(alb, w); msk = img.pull_push(msk, w); emi = img.pull_push(emi, w)
    nrm = img.pull_push(nrm, w)
    name = 'totem_' + key
    img.save_png(os.path.join(folder, name + '_Albedo.png'), alb)
    img.save_png(os.path.join(folder, name + '_Normal.png'), nrm, srgb=False)
    # RGBA with smoothness in alpha
    mi = bpy.data.images.new('mask', TEX, TEX, alpha=True)
    mi.colorspace_settings.name = 'Non-Color'; mi.alpha_mode = 'CHANNEL_PACKED'
    mi.pixels.foreach_set(np.ascontiguousarray(np.clip(msk[::-1], 0, 1), dtype=np.float32).ravel())
    mi.filepath_raw = os.path.join(folder, name + '_MaskMap.png'); mi.file_format = 'PNG'; mi.save()
    bpy.data.images.remove(mi)
    img.save_png(os.path.join(folder, name + '_Emission.png'), emi)


# ---------------------------------------------------------------- assembly
def build(key, name, design):
    export.reset_scene()
    scene = bpy.context.scene
    t = Totem(sum(map(ord, key)) * 7919)
    fx = design(t)

    me = bpy.data.meshes.new('totem_' + key)
    me.from_pydata(t.verts, [], t.faces)
    me.materials.append(bpy.data.materials.new('Totem'))
    me.polygons.foreach_set('use_smooth', np.ones(len(t.faces), bool))
    me.set_sharp_from_angle(angle=math.radians(42))
    ob = bpy.data.objects.new('totem_' + key, me)
    scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    me.uv_layers.new(name='UVMap')
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(62), island_margin=0.003)
    bpy.ops.object.mode_set(mode='OBJECT')

    folder = os.path.join(paths.OUT, 'Totems', 'totem_' + key)
    os.makedirs(folder, exist_ok=True)
    textures(key, me, t, folder)

    top = max(v[2] for v in t.verts)
    bones = [('Root', None, (0, 0, 0), (0, 0, 0.1)), ('Base', 'Root', (0, 0, 0.0), (0, 0, 0.14)),
             ('Body', 'Base', (0, 0, 0.14), (0, 0, 0.8))]
    crown_z = min((t.verts[i][2] for i, b in enumerate(t.bone) if b == 'Crown'), default=0.9)
    bones.append(('Crown', 'Body', (0, 0, crown_z), (0, 0, crown_z + 0.3)))
    for b, at in t.floats.items():
        bones.append((b, 'Crown', tuple(at), (at.x, at.y, at.z + 0.1)))
    bones.append(('fx_joint', 'Crown', fx, (fx[0], fx[1], fx[2] + 0.06)))
    bones.append(('overhead_joint', 'Root', (0, 0, top + 0.15), (0, 0, top + 0.21)))

    arm = bpy.data.armatures.new('Rig')
    rig = bpy.data.objects.new('Rig', arm)
    scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    made = {}
    for bname, parent, head, tail in bones:
        e = arm.edit_bones.new(bname)
        e.head, e.tail = head, tail
        e.align_roll(Vector((0, -1, 0)))
        if parent:
            e.parent = made[parent]
        made[bname] = e
    bpy.ops.object.mode_set(mode='OBJECT')
    for bname, *_ in bones:
        idx = [i for i, b in enumerate(t.bone) if b == bname]
        if idx:
            ob.vertex_groups.new(name=bname).add(idx, 1.0, 'REPLACE')
    ob.parent = rig
    ob.modifiers.new('Armature', 'ARMATURE').object = rig
    export.export_fbx(os.path.join(folder, 'totem_%s.fbx' % key), [rig, ob])

    me.calc_loop_triangles()
    rel = 'Totems/totem_%s/totem_%s' % (key, key)
    entry = {'key': 'totem_' + key, 'name': name, 'kind': 'modelled-3d', 'group': 'Totems', 'model': rel + '.fbx',
             'textures': {'albedo': rel + '_Albedo.png', 'normal': rel + '_Normal.png', 'mask': rel + '_MaskMap.png',
                          'emission': rel + '_Emission.png'},
             'materials': ['Totem'], 'height': round(top, 3),
             'bones': [{'name': b, 'parent': p} for b, p, *_ in bones], 'sockets': ['fx_joint', 'overhead_joint'],
             'stats': {'vertices': len(me.vertices), 'triangles': len(me.loop_triangles)}}
    work = os.path.join(paths.WORK, 'mesh')
    os.makedirs(work, exist_ok=True)
    json.dump(entry, open(os.path.join(work, 'totem_%s.json' % key), 'w'), indent=1)
    print('TOTEM %s height %.2f tris %d' % (key, top, len(me.loop_triangles)))


args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
for k, n, fn in TOTEMS:
    if not args or k in args:
        build(k, n, fn)
