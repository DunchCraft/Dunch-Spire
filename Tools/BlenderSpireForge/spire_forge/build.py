"""Turn one painting plus its rig spec into textures and mesh data (plain Python: numpy + Pillow).

Output: the four textures in Assets/_Spire/Art/Characters/<Group>/<key>/, and in _work/mesh/ the geometry, skeleton and
catalog entry that forge_blender.py turns into an FBX. Lengths: 'u' = spec units (1% of canvas height), 'q' = pixels of the
quarter-size analysis, 'px' = painting pixels, metres in the exported model (X right, Z up, front faces -Y)."""
import json
import math
import os

import numpy as np

from . import img, paths, segment
from .spec import U

Q = segment.Q
CELL = 20                    # mesh grid, painting pixels
ATLAS = 2048
PAD = 6                      # atlas padding, atlas pixels
EXTEND = 2.8                 # u: gaps up to twice this wide, cut into a layer by the layers in front, are painted in
SLACK = 1.2                  # u: and every layer reaches this far under them past its own edge
RADIUS = 7.0                 # u: radius of the rounded cross-section
DEPTH = 0.55                 # how deep the rounding is, relative to RADIUS
GAP = 0.7                    # u: least distance between a layer and the one behind it
FLAT = {'cape': 0.3, 'wing': 0.3, 'weapon': 0.4, 'offhand': 0.45, 'robe': 0.9, 'hair': 0.7, 'tail': 0.7,
        'arm': 0.85, 'hand': 0.75, 'leg': 0.85, 'foot': 0.75, 'fx': 0.2, 'jaw': 0.8}
HUES = {'red': (345, 15), 'orange': (12, 42), 'gold': (38, 62), 'green': (62, 165), 'cyan': (160, 205),
        'blue': (200, 255), 'violet': (250, 292), 'magenta': (290, 345)}


def up(a, h, w):
    return img.resize(a.astype(np.float32), h, w)


def bbox(m):
    ys = np.flatnonzero(m.any(1)); xs = np.flatnonzero(m.any(0))
    return (int(ys[0]), int(ys[-1]) + 1, int(xs[0]), int(xs[-1]) + 1) if len(ys) else None


def glow_mask(rgb, glows):
    h, s, v = img.rgb_to_hsv(rgb)
    out = np.zeros(v.shape, np.float32)
    for g in glows:
        if g == 'white':
            m = img.smoothstep(0.86, 0.97, v) * (1 - img.smoothstep(0.12, 0.3, s))
        else:
            lo, hi = HUES[g]
            inside = (h >= lo) & (h <= hi) if lo < hi else (h >= lo) | (h <= hi)
            strong = 0.62 if g in ('orange', 'gold') else 0.5
            bright = 0.78 if g in ('orange', 'gold') else 0.62
            m = inside * img.smoothstep(strong, strong + 0.2, s) * img.smoothstep(bright, bright + 0.18, v)
        out = np.maximum(out, m)
    return out


def pack(sizes):
    """Shelf-pack rectangles (h, w) into ATLAS x ATLAS with one common scale. Returns scale and top-left corners."""
    order = sorted(range(len(sizes)), key=lambda i: -sizes[i][0])

    def attempt(s):
        pos = [None] * len(sizes)
        shelves = []                                   # [y, height, used width]
        top = 0
        for i in order:
            h, w = int(math.ceil(sizes[i][0] * s)) + 2 * PAD, int(math.ceil(sizes[i][1] * s)) + 2 * PAD
            if w > ATLAS or h > ATLAS:
                return None
            for sh in shelves:
                if h <= sh[1] and sh[2] + w <= ATLAS:
                    pos[i] = (sh[0] + PAD, sh[2] + PAD); sh[2] += w
                    break
            else:
                if top + h > ATLAS:
                    return None
                shelves.append([top, h, w]); pos[i] = (top + PAD, PAD); top += h
        return pos

    lo, hi = 0.05, 1.0
    if attempt(hi):
        return hi, attempt(hi)
    for _ in range(20):
        mid = (lo + hi) / 2
        if attempt(mid):
            lo = mid
        else:
            hi = mid
    return lo, attempt(lo)


def analyse(rig, rgba):
    """Segmentation plus the figure's frame: ground line, top, stand point and metres per unit."""
    an = segment.analyse(rgba, rig)
    ys, ye, xs, xe = bbox(an['alpha'] >= 0.5)
    k = Q / U
    ground = rig.ground if rig.ground is not None else ye * k
    top = rig.top if rig.top is not None else ys * k
    cx = rig.cx if rig.cx is not None else (xs + xe) / 2 * k
    an['ground'], an['cx'], an['top'] = ground, cx, top
    an['m'] = rig.height / (ground - top)                 # metres per unit
    return an


def build(rig, key):
    rgba = img.load_rgba(paths.art_path(key))
    H, W = rgba.shape[:2]
    alpha = rgba[..., 3]; rgb = rgba[..., :3]
    an = analyse(rig, rgba)
    m_u = an['m']                                        # metres per unit
    part_q = an['part']; a_q = an['alpha']
    hq, wq = a_q.shape
    zs = sorted({p.z for p in rig.parts})
    layer_of_part = np.array([zs.index(p.z) for p in rig.parts] + [-1])
    lab_q = layer_of_part[part_q]                        # part -1 picks the trailing -1
    n = len(zs)

    # full-size layer labels with smooth borders
    stack = np.stack([up(lab_q == k, H, W) for k in range(n)])
    lab = np.where(stack.max(0) > 0.0, stack.argmax(0), -1).astype(np.int8)
    del stack
    vis = alpha > 0.03
    solid = alpha >= 0.5

    lum = img.luminance(rgb)
    detail = (img.gauss(lum, 1.2) - img.gauss(lum, 11.0)) * 0.55 - img.smoothstep(0.2, 0.06, lum) * 0.16      # u
    detail = img.gauss(detail * solid, 1.0).astype(np.float32)

    layers = []
    lower_h = np.zeros((hq, wq), np.float32)             # highest surface of the layers built so far
    lower_m = np.zeros((hq, wq), bool)
    E = EXTEND * U / Q
    R = RADIUS * U / Q * rig.relief
    for k in range(n):
        own_q = (lab_q == k) & (a_q >= 0.5)
        higher_q = (lab_q > k) & (a_q >= 0.5)
        dq = img.dist_in(~own_q, E + 1)                   # distance from the layer's own pixels
        # closing (grow, then shrink) fills what a front part cuts out of this layer without growing its silhouette
        closed = img.dist_in(dq <= E, E + 1) > E
        ext_q = higher_q & (closed | (dq <= SLACK * U / Q))
        mask = (lab == k) & vis
        ext = (up(ext_q, H, W) > 0.5) & solid & (lab > k)

        # rounded height, u
        shape_q = own_q | ext_q
        if shape_q.any():
            d = np.minimum(img.dist_in(shape_q, R), R)
            h_q = np.sqrt(np.maximum(d * (2 * R - d), 0.0)) * DEPTH * (Q / U)
            flat = np.ones((hq, wq), np.float32); w = np.zeros((hq, wq), np.float32)
            for i, p in enumerate(rig.parts):
                if p.z == zs[k]:
                    sel = part_q == i
                    flat[sel] = FLAT.get(p.role, 1.0); w[sel] = 1.0
            flat = img.gauss(img.pull_push(flat, w), 5.0)
            h_q = img.gauss(h_q * flat, 2.5)
        else:
            h_q = np.zeros((hq, wq), np.float32)
        if lower_m.any():
            floor = img.gauss(img.pull_push(lower_h, lower_m.astype(np.float32)), 3.0) + GAP
            near = np.clip(img.gauss(lower_m.astype(np.float32), 6.0) * 2.0, 0.0, 1.0)
            h_q = h_q + np.maximum(floor - h_q, 0.0) * near
        cover = shape_q | ((lab_q == k) & (a_q > 0.03))
        lower_h = np.where(shape_q, np.maximum(lower_h, h_q), lower_h)
        lower_m |= shape_q
        if not (mask.any() or ext.any()):
            continue
        h_out = img.pull_push(h_q, cover.astype(np.float32)) if cover.any() else h_q

        # colour painted in underneath the front layers: smooth spread of the layer's own colours, a little darker
        colour = None
        if ext.any():
            src = img.erode((img.down((mask & solid).astype(np.float32), 2) > 0.9), 3)
            if not src.any():
                src = img.down((mask & solid).astype(np.float32), 2) > 0.3
            colour = up(img.pull_push(img.down(rgb, 2), src.astype(np.float32)), H, W) * 0.82
        layers.append({'k': k, 'z': zs[k], 'mask': mask, 'ext': ext, 'h': h_out.astype(np.float32), 'fill': colour,
                       'box': bbox(mask | ext), 'contact': img.gauss(higher_q.astype(np.float32), 6.0)})

    mid = float(np.median(np.concatenate([l['h'][(lab_q == l['k']) & (a_q >= 0.5)] for l in layers
                                          if ((lab_q == l['k']) & (a_q >= 0.5)).any()])))

    # ---------------------------------------------------------- atlas
    sizes = [(l['box'][1] - l['box'][0], l['box'][3] - l['box'][2]) for l in layers]
    s, pos = pack(sizes)
    alb = np.zeros((ATLAS, ATLAS, 4), np.float32)
    nrm = np.zeros((ATLAS, ATLAS, 3), np.float32); nrm[..., 0] = 0.5; nrm[..., 1] = 0.5; nrm[..., 2] = 1.0
    msk = np.zeros((ATLAS, ATLAS, 4), np.float32); msk[..., 1] = 1.0; msk[..., 2] = 0.5
    emi = np.zeros((ATLAS, ATLAS, 4), np.float32)

    for l, (top, left) in zip(layers, pos):
        y0, y1, x0, x1 = l['box']
        th, tw = max(1, int(round((y1 - y0) * s))), max(1, int(round((x1 - x0) * s)))
        l['tile'] = (top, left, th, tw)
        cov = (l['mask'] | l['ext'])[y0:y1, x0:x1]
        col = rgb[y0:y1, x0:x1].copy()
        if l['fill'] is not None:
            e = l['ext'][y0:y1, x0:x1]
            col[e] = l['fill'][y0:y1, x0:x1][e]
        a = alpha[y0:y1, x0:x1] * cov
        premult = img.resize(col * a[..., None], th, tw)
        a_s = img.resize(a, th, tw)
        col_s = premult / np.maximum(a_s, 1e-4)[..., None]
        col_s = img.pull_push(col_s, (a_s > 0.02).astype(np.float32))
        alb[top:top + th, left:left + tw, :3] = col_s
        alb[top:top + th, left:left + tw, 3] = a_s

        # surface slopes that the coarse mesh does not carry
        yy = np.linspace(y0, y1, th, endpoint=False, dtype=np.float32) + (y1 - y0) / th / 2
        xx = np.linspace(x0, x1, tw, endpoint=False, dtype=np.float32) + (x1 - x0) / tw / 2
        Y, X = np.meshgrid(yy, xx, indexing='ij')
        fine = img.sample(l['h'], Y / Q - 0.5, X / Q - 0.5)
        gy, gx = Y / CELL, X / CELL
        iy, ix = np.floor(gy), np.floor(gx)
        fy, fx = (gy - iy).astype(np.float32), (gx - ix).astype(np.float32)

        def vert(j, i):
            return img.sample(l['h'], j * CELL / Q - 0.5, i * CELL / Q - 0.5)
        coarse = (vert(iy, ix) * (1 - fy) * (1 - fx) + vert(iy, ix + 1) * (1 - fy) * fx
                  + vert(iy + 1, ix) * fy * (1 - fx) + vert(iy + 1, ix + 1) * fy * fx)
        det = img.resize(detail[y0:y1, x0:x1], th, tw)
        surf = (np.clip(fine - coarse, -1.2, 1.2) + det) * m_u                    # metres
        step = (y1 - y0) / th * (m_u / U)                                          # metres per atlas pixel
        dy, dx = np.gradient(img.gauss(surf, 0.8))
        nx, ny = -dx / step, dy / step
        nz = np.ones_like(nx)
        ln = np.sqrt(nx * nx + ny * ny + 1.0)
        nrm[top:top + th, left:left + tw] = np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5

        # mask map and emission
        hh, ss, vv = img.rgb_to_hsv(col_s)
        steel = (1 - img.smoothstep(0.14, 0.3, ss)) * img.smoothstep(0.16, 0.45, vv)
        brass = ((hh > 25) & (hh < 55)) * img.smoothstep(0.3, 0.5, ss) * img.smoothstep(0.35, 0.6, vv) * 0.7
        metal = rig.metal * np.maximum(steel, brass)
        edge = np.clip(img.resize(np.minimum(img.dist_in(cov, 40).astype(np.float32) / 40.0, 1.0), th, tw), 0, 1)
        contact = img.sample(l['contact'], Y / Q - 0.5, X / Q - 0.5)
        ao = np.clip(0.72 + 0.28 * np.sqrt(edge) - 0.3 * contact + np.minimum(det, 0.0) * 0.5, 0.35, 1.0)
        cavity = np.clip(0.5 + det * 2.2, 0.0, 1.0)
        smooth = np.clip(0.18 + 0.55 * rig.gloss + 0.42 * metal + 0.1 * vv * metal, 0.0, 0.92)
        msk[top:top + th, left:left + tw] = np.stack([metal, ao, cavity, smooth], -1)

        own = l['mask'][y0:y1, x0:x1]
        soft = img.resize(np.where(own & (alpha[y0:y1, x0:x1] < 0.5), alpha[y0:y1, x0:x1], 0.0), th, tw)
        g = glow_mask(col_s, rig.glow) if rig.glow else np.zeros_like(a_s)
        erg = col_s * np.maximum(g * (a_s >= 0.5), soft > 0.02)[..., None]
        emi[top:top + th, left:left + tw, :3] = erg
        emi[top:top + th, left:left + tw, 3] = soft
        l['soft'] = own & (alpha[y0:y1, x0:x1] < 0.45)

    out = paths.out_dir(key)
    os.makedirs(out, exist_ok=True)
    img.save_png(os.path.join(out, key + '_Albedo.png'), alb)
    img.save_png(os.path.join(out, key + '_Normal.png'), nrm, srgb=False)
    img.save_png(os.path.join(out, key + '_MaskMap.png'), img.down(msk, 2), srgb=False)
    img.save_png(os.path.join(out, key + '_Emission.png'), img.down(emi, 2))

    return _geometry(rig, key, an, layers, lab_q, zs, s, mid, H, W)


def _geometry(rig, key, an, layers, lab_q, zs, s, mid, H, W):
    m_u, cx, ground = an['m'], an['cx'], an['ground']
    part_q = an['part']
    hq, wq = part_q.shape
    bones = an['bones']
    first = an['first']

    # ---------------------------------------------------------- skeleton
    layer_h = {l['z']: l['h'] for l in layers}

    def depth_at(x, y, z):
        h = layer_h.get(z)
        if h is None:
            h = layers[0]['h']
        return float(img.sample(h, np.array(y * U / Q - 0.5), np.array(x * U / Q - 0.5))) - mid

    def world(x, y, z, pull=0.5):
        return [(x - cx) * m_u, -depth_at(x, y, z) * pull * m_u, (ground - y) * m_u]

    skel = [{'name': 'Root', 'parent': None, 'head': [0, 0, 0], 'tail': [0, 0, 0.12]}]
    index = {'Root': 0}

    def near_bone(part, x, y):
        """Name of the bone of `part` closest to the point."""
        best, name = 1e9, part.bones[0]
        for j, b in enumerate(part.bones):
            ax, ay = part.pts[j][:2]; bx, by = part.pts[j + 1][:2]
            vx, vy = bx - ax, by - ay
            t = min(max(((x - ax) * vx + (y - ay) * vy) / max(vx * vx + vy * vy, 1e-9), 0.0), 1.0)
            d = math.hypot(x - ax - t * vx, y - ay - t * vy)
            if d < best - 1e-6:
                best, name = d, b
        return name

    for p in rig.parts:
        for j, b in enumerate(p.bones):
            if j:
                parent = p.bones[j - 1]
            elif p.parent:
                parent = near_bone(rig.by_name[p.parent], *p.pts[0][:2])
            else:
                parent = 'Root'
            index[b] = len(skel)
            skel.append({'name': b, 'parent': parent, 'head': world(*p.pts[j][:2], p.z), 'tail': world(*p.pts[j + 1][:2], p.z)})

    def first_of(*names):
        return next((rig.by_name[n] for n in names if n in rig.by_name), None)

    def mid_pt(p, t=0.5):
        a, b = p.pts[0], p.pts[1]
        return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)

    roots = [p for p in rig.parts if p.parent is None]
    trunk = first_of('Chest', 'Torso', 'Body', 'Body_A') or roots[0]
    head = first_of('Head', 'Head_A', 'Head_C') or next((p for p in rig.parts if p.role == 'head'), trunk)
    hand_r = first_of('Hand_R', 'Claw_R', 'Arm_R') or head
    hand_l = first_of('Hand_L', 'Claw_L', 'Arm_L') or head
    head_at = head.seed[0][0][:2] if len(head.seed[0]) == 1 else mid_pt(head)
    socket_def = {'R_equip_joint': (hand_r, mid_pt(hand_r, 0.5 if hand_r.role == 'hand' else 1.0)),
                  'L_equip_joint': (hand_l, mid_pt(hand_l, 0.5 if hand_l.role == 'hand' else 1.0)),
                  'head_joint': (head, head_at),
                  'chest_fx_joint': (trunk, mid_pt(trunk)),
                  'overhead_joint': (None, (cx, an['top'] - 5.0))}
    for name, (pname, xy) in rig.sockets.items():
        socket_def[name] = (rig.by_name[pname] if pname else None, xy)
    for name, (p, xy) in socket_def.items():
        z = p.z if p else trunk.z
        pos = world(xy[0], xy[1], z, 1.0)
        if name != 'overhead_joint':
            pos[1] -= 0.02
        else:
            pos[1] = 0.0
        index[name] = len(skel)
        skel.append({'name': name, 'parent': near_bone(p, *xy) if p else 'Root', 'head': pos,
                     'tail': [pos[0], pos[1], pos[2] + 0.06]})

    # ---------------------------------------------------------- mesh and weights
    verts, uvs, faces, mats, widx, wval = [], [], [], [], [], []
    bone_q = an['bone']
    for l in layers:
        k, z = l['k'], l['z']
        y0, y1, x0, x1 = l['box']
        top, left, th, tw = l['tile']
        cov = np.zeros((H, W), bool); cov[y0:y1, x0:x1] = True
        cov &= l['mask'] | l['ext']
        ny, nx = H // CELL + 1, W // CELL + 1
        padded = np.zeros((ny * CELL, nx * CELL), bool); padded[:H, :W] = cov
        cells = img.down_max(padded, CELL)
        soft = np.zeros((ny * CELL, nx * CELL), bool); soft[y0:y1, x0:x1] = l['soft']
        soft_cells = img.down(soft.astype(np.float32), CELL) > 0.01

        parts_here = [i for i, p in enumerate(rig.parts) if p.z == z]
        ids = [first[i] + j for i in parts_here for j in range(len(rig.parts[i].bones))]
        src = (bone_q >= 0) & np.isin(bone_q, ids) & (an['alpha'] > 0.03)
        if not src.any():
            src = np.isin(bone_q, ids)
        onehot = np.stack([(bone_q == b) & src for b in ids], -1).astype(np.float32)
        filled = img.pull_push(onehot, src.astype(np.float32))
        smoothw = np.stack([img.gauss(filled[..., c], 4.5) for c in range(len(ids))], -1)
        hard = filled.argmax(-1)
        rigid_part = np.array([rig.parts[i].rigid for i in parts_here for _ in rig.parts[i].bones])

        used = {}
        for cy, cxx in zip(*np.nonzero(cells)):
            quad = [(cy + 1, cxx), (cy + 1, cxx + 1), (cy, cxx + 1), (cy, cxx)]      # counter-clockwise seen from the front
            face = []
            for v in quad:
                if v not in used:
                    used[v] = None
                face.append(v)
            faces.append(face); mats.append(0)
            if soft_cells[cy, cxx]:
                faces.append([('fx',) + v for v in face]); mats.append(1)
                for v in face:
                    used[('fx',) + v] = None
        keys_v = list(used)
        if not keys_v:
            continue
        py = np.array([v[-2] * CELL for v in keys_v], np.float32)
        px = np.array([v[-1] * CELL for v in keys_v], np.float32)
        hv = img.sample(l['h'], py / Q - 0.5, px / Q - 0.5) - mid
        sy = np.clip(py / Q, 0, hq - 1).astype(int); sx = np.clip(px / Q, 0, wq - 1).astype(int)
        weights = img.sample(smoothw, py / Q - 0.5, px / Q - 0.5)
        near = hard[sy, sx]

        base = len(verts)
        for n_, v in enumerate(keys_v):
            y_px, x_px = float(py[n_]), float(px[n_])
            isfx = v[0] == 'fx'
            verts.append([(x_px / U - cx) * m_u, -float(hv[n_]) * m_u - (0.003 if isfx else 0.0), (ground - y_px / U) * m_u])
            u = (left + (x_px - x0) / (x1 - x0) * tw) / ATLAS
            vv = 1.0 - (top + (y_px - y0) / (y1 - y0) * th) / ATLAS
            uvs.append([u, vv])
            w = {}
            j = int(near[n_])
            if rigid_part[j]:
                w[index[bones[ids[j]]['name']]] = 1.0
            else:
                row = weights[n_]
                for c in np.argsort(row)[::-1][:4]:
                    if row[c] > 0.02 and not rigid_part[c]:
                        w[index[bones[ids[c]]['name']]] = float(row[c])
                if not w:
                    w[index[bones[ids[j]]['name']]] = 1.0
                # soften the joint where this part hangs on a part of another layer
                part = rig.by_name[bones[ids[j]]['part']]
                if part.parent and rig.by_name[part.parent].z != part.z:
                    jx, jy, jr = part.pts[0]
                    d = math.hypot(x_px / U - jx, y_px / U - jy)
                    reach = max(jr, 1.5) * 1.3
                    if d < reach:
                        wp = 0.6 * (1.0 - d / reach)
                        tot = sum(w.values())
                        w = {b: val / tot * (1.0 - wp) for b, val in w.items()}
                        pb = index[near_bone(rig.by_name[part.parent], jx, jy)]
                        w[pb] = w.get(pb, 0.0) + wp
            top4 = sorted(w.items(), key=lambda t: -t[1])[:4]
            tot = sum(v_ for _, v_ in top4)
            widx.append([b for b, _ in top4] + [0] * (4 - len(top4)))
            wval.append([v_ / tot for _, v_ in top4] + [0.0] * (4 - len(top4)))
        lookup = {v: base + i for i, v in enumerate(keys_v)}
        for f in range(len(faces) - 1, -1, -1):
            if isinstance(faces[f][0], int):
                break
            faces[f] = [lookup[v] for v in faces[f]]

    work = os.path.join(paths.WORK, 'mesh')
    os.makedirs(work, exist_ok=True)
    np.savez(os.path.join(work, key + '.npz'), verts=np.array(verts, np.float32), uvs=np.array(uvs, np.float32),
             faces=np.array(faces, np.int32), mats=np.array(mats, np.int8), widx=np.array(widx, np.int16),
             wval=np.array(wval, np.float32), skel=json.dumps(skel),
             fbx=os.path.join(paths.out_dir(key), key + '.fbx'))

    rel = '%s/%s/%s' % (paths.group_of(key), key, key)
    roles = {}
    for p in rig.parts:
        roles.setdefault(p.role, []).extend(p.bones)
    entry = {
        'key': key, 'name': rig.name, 'kind': 'painted-relief', 'group': paths.group_of(key),
        'art': paths.art_keys()[key], 'model': rel + '.fbx',
        'textures': {'albedo': rel + '_Albedo.png', 'normal': rel + '_Normal.png', 'mask': rel + '_MaskMap.png',
                     'emission': rel + '_Emission.png'},
        'materials': ['Body', 'Fx'] if any(mats) else ['Body'],
        'height': rig.height, 'metersPerUnit': round(m_u, 6), 'layers': len(layers),
        'bones': [{'name': b['name'], 'parent': b['parent']} for b in skel],
        'sockets': list(socket_def), 'roles': roles,
        'attack': [b for n_ in rig.attack_parts() for b in rig.by_name[n_].bones],
        'stats': {'vertices': len(verts), 'triangles': len(faces) * 2},
    }
    with open(os.path.join(work, key + '.json'), 'w', encoding='utf-8') as f:
        json.dump(entry, f, indent=1)
    return entry
