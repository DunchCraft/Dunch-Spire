"""Decide which part of the rig every pixel of the painting belongs to.

Each part marks its certain pixels with seed capsules; parts in front win where capsules overlap. The pixels left over are
claimed by growing the seeds outwards, which is cheap along flat colour and expensive across the painting's ink outlines,
so the borders between parts settle on the painted outlines."""
import heapq
import math
import numpy as np

from . import img
from .spec import U

Q = 4               # the analysis runs at 1/Q of the painting's size
CORE = 0.6          # inside this fraction of a capsule's radius a pixel is certain
BLOCK = 1.15        # a part in front keeps parts behind from seeding inside this fraction of its radius
EDGE = 10.0         # how much an ink outline slows the growth
REACH = 14          # growth may cross this many (1/Q) pixels of empty canvas, for sparks and wisps


def capsule(X, Y, chain, s):
    """Distance to a chain of capsules, divided by the local radius. Also which segment is nearest."""
    best = np.full(X.shape, 1e9, np.float32)
    idx = np.zeros(X.shape, np.int16)
    segs = list(zip(chain[:-1], chain[1:])) or [(chain[0], chain[0])]
    for i, (a, b) in enumerate(segs):
        ax, ay, ar = a[0] * s, a[1] * s, a[2] * s
        bx, by, br = b[0] * s, b[1] * s, b[2] * s
        vx, vy = bx - ax, by - ay
        l2 = vx * vx + vy * vy
        t = np.clip(((X - ax) * vx + (Y - ay) * vy) / l2, 0.0, 1.0) if l2 > 1e-9 else np.zeros(X.shape, np.float32)
        d = np.hypot(X - (ax + t * vx), Y - (ay + t * vy)) / np.maximum(ar + (br - ar) * t, 1e-3)
        m = d < best
        best = np.where(m, d, best).astype(np.float32)
        idx = np.where(m, i, idx).astype(np.int16)
    return best, idx


def _grow(seed, trav, cost, prior):
    """Multi-source shortest paths. seed: label or -1; trav: may be entered; cost: per pixel; prior: per label and pixel."""
    h, w = seed.shape
    wp = w + 2
    lab = np.full((h + 2, wp), -2, np.int32)
    lab[1:-1, 1:-1] = np.where(trav, seed, -2)
    flat = lab.ravel()
    free = flat == -1
    near = np.zeros_like(free)
    for off in (-1, 1, -wp, wp, -wp - 1, -wp + 1, wp - 1, wp + 1):
        near |= np.roll(free, -off)                      # near[i] is true if pixel i+off is free
    start = np.flatnonzero((flat >= 0) & near)
    labl = flat.tolist()
    costl = np.pad(cost, 1).ravel().tolist()
    pr = np.ascontiguousarray(np.pad(prior, ((0, 0), (1, 1), (1, 1))).reshape(prior.shape[0], -1), dtype=np.float32)
    prm = [memoryview(row) for row in pr]
    inf = float('inf')
    dist = [inf] * len(labl)
    for i in np.flatnonzero(flat >= 0).tolist():
        dist[i] = 0.0
    heap = [(0.0, i, labl[i]) for i in start.tolist()]
    heapq.heapify(heap)
    nb = ((-1, 1.0), (1, 1.0), (-wp, 1.0), (wp, 1.0), (-wp - 1, 1.4142), (-wp + 1, 1.4142), (wp - 1, 1.4142), (wp + 1, 1.4142))
    pop, push = heapq.heappop, heapq.heappush
    while heap:
        d, i, l = pop(heap)
        if d > dist[i]:
            continue
        row = prm[l]
        for off, wg in nb:
            j = i + off
            if labl[j] == -2:
                continue
            nd = d + wg * costl[j] * row[j]
            if nd < dist[j]:
                dist[j] = nd
                labl[j] = l
                push(heap, (nd, j, l))
    return np.asarray(labl, np.int32).reshape(h + 2, wp)[1:-1, 1:-1]


def analyse(rgba, rig, q=Q):
    """Returns a dict with, at 1/q size: alpha, colour, 'part' (index into rig.parts, -1 = nothing) and 'bone'
    (index into the flat bone list, -1 = nothing), plus the bone list itself."""
    a = img.down(rgba[..., 3], q)
    rgb = img.down(rgba[..., :3] * rgba[..., 3:4], q) / np.maximum(a, 1e-4)[..., None]
    h, w = a.shape
    Y, X = np.mgrid[0:h, 0:w].astype(np.float32) + 0.5
    s = U / q
    parts = rig.parts
    n = len(parts)
    D = np.empty((n, h, w), np.float32)
    for i, p in enumerate(parts):
        D[i] = np.minimum.reduce([capsule(X, Y, c, s)[0] for c in p.seed])
    z = np.array([p.z for p in parts], np.float32)
    zin = np.where(D <= BLOCK, z[:, None, None], -1e9).max(0)                     # the front-most part that may own the pixel
    cand = (D <= CORE) & (z[:, None, None] >= zin)
    score = np.where(cand, z[:, None, None] * 100.0 - D, -1e9)
    seed = np.where(cand.any(0), score.argmax(0), -1).astype(np.int32)

    solid = a > 0.03
    seed = np.where(solid, seed, -1)
    trav = img.dilate(solid, REACH)
    g = img.gauss(rgb * np.minimum(a * 4.0, 1.0)[..., None], 0.7)
    gy, gx = np.gradient(g, axis=(0, 1))
    e = np.sqrt((gx * gx + gy * gy).sum(-1))
    e = np.clip(e / max(float(np.percentile(e[solid], 97)) if solid.any() else 1.0, 1e-4), 0.0, 1.0)
    cost = (1.0 + EDGE * e + np.where(a < 0.5, 1.5, 0.0) + np.where(a < 0.03, 4.0, 0.0)).astype(np.float32)
    prior = (1.0 + 3.0 * np.clip(D - 1.0, 0.0, 6.0)).astype(np.float32)
    part = _grow(seed, trav, cost, prior)
    part = np.where(part < 0, -1, part).astype(np.int16)

    bones, first = [], []
    for p in parts:
        first.append(len(bones))
        for j, b in enumerate(p.bones):
            bones.append({'name': b, 'part': p.name, 'a': p.pts[j], 'b': p.pts[j + 1]})
    bone = np.full((h, w), -1, np.int16)
    for i, p in enumerate(parts):
        m = part == i
        if m.any():
            bone[m] = first[i] + (capsule(X, Y, p.pts, s)[1][m] if len(p.bones) > 1 else 0)
    return {'q': q, 'alpha': a, 'rgb': rgb, 'part': part, 'bone': bone, 'bones': bones, 'first': first, 'seed': seed}
