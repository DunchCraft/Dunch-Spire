"""Recolour the warlock pet variants, then write and check character-catalog.json.

  python forge_catalog.py

Run after forge.py and forge_totems_all.py. Exits non-zero if any key, mesh, texture or socket is missing."""
import json
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from spire_forge import paths   # noqa: E402

PAINTED_SOCKETS = ('R_equip_joint', 'L_equip_joint', 'head_joint', 'chest_fx_joint')
TOTEM_SOCKETS = ('fx_joint', 'overhead_joint')
# pet: (height in metres, hue turn, saturation factor). The web game gives all three imps the same painting; the two
# poison imps are recoloured here so they can be told apart.
PETS = {'imp': (0.75, 0.0, 1.0), 'blight': (0.75, 0.19, 0.95), 'venom': (0.75, 0.42, 1.05), 'hound': (1.05, 0.0, 1.0),
        'dread': (1.3, 0.0, 1.0), 'darkglare': (1.2, 0.0, 1.0), 'infernal': (1.55, 0.0, 1.0)}


def recolour(src, dst, turn, sat):
    im = Image.open(os.path.join(paths.OUT, src))
    alpha = im.getchannel('A') if 'A' in im.getbands() else None
    hsv = np.array(im.convert('RGB').convert('HSV'))
    hsv[..., 0] = (hsv[..., 0].astype(np.int32) + int(round(turn * 255))) % 256
    hsv[..., 1] = np.clip(hsv[..., 1].astype(np.float32) * sat, 0, 255).astype(np.uint8)
    out = Image.fromarray(hsv, 'HSV').convert('RGB')
    if alpha is not None:
        out.putalpha(alpha)
    path = os.path.join(paths.OUT, dst)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    out.save(path)


def read(key):
    with open(os.path.join(paths.WORK, 'mesh', key + '.json'), encoding='utf-8') as f:
        return json.load(f)


def main():
    with open(os.path.join(paths.REPO, 'Assets', '_Spire', 'Data', 'Generated', 'spire_catalog.json'), encoding='utf-8') as f:
        data = json.load(f)
    problems, entries = [], []

    def add(key, make):
        try:
            entries.append(make())
        except (OSError, KeyError) as e:
            problems.append('%s: %s' % (key, e))

    for key in paths.art_keys():
        add(key, lambda: read(key))
    for totem in data['totems']:
        add('totem_' + totem['id'], lambda: read('totem_' + totem['id']))

    for demon in data['demons']:
        pid = demon['id']
        source = demon.get('art') or demon.get('artKey') or demon.get('a')

        def make():
            height, turn, sat = PETS[pid]
            e = dict(read(source))
            key = 'pet_' + pid
            e.update(key=key, name=demon.get('name') or demon.get('n'), kind='variant', group='Pets', source=source,
                     scale=round(height / e['height'], 4), height=height)
            if turn or sat != 1.0:
                tex = dict(e['textures'])
                for slot in ('albedo', 'emission'):
                    dst = 'Pets/%s/%s_%s.png' % (key, key, slot.capitalize())
                    recolour(tex[slot], dst, turn, sat)
                    tex[slot] = dst
                e['textures'] = tex
            return e

        add('pet_' + pid, make)

    for e in entries:
        for rel in [e['model']] + list(e['textures'].values()):
            path = os.path.join(paths.OUT, rel)
            if not os.path.isfile(path) or os.path.getsize(path) < 100:
                problems.append('%s: missing file %s' % (e['key'], rel))
        have = {b['name'] for b in e['bones']} | set(e.get('sockets') or [])
        need = TOTEM_SOCKETS if e['group'] == 'Totems' else PAINTED_SOCKETS
        problems += ['%s: missing socket %s' % (e['key'], s) for s in need if s not in have]
        if set(e['textures']) != {'albedo', 'normal', 'mask', 'emission'}:
            problems.append('%s: texture set is %s' % (e['key'], sorted(e['textures'])))

    counts = {
        'paintings': sum(e['kind'] == 'painted-relief' for e in entries),
        'totems': sum(e['group'] == 'Totems' for e in entries),
        'pets': sum(e['group'] == 'Pets' for e in entries),
    }
    with open(os.path.join(paths.OUT, 'character-catalog.json'), 'w', encoding='utf-8', newline='\n') as f:
        json.dump({'counts': counts, 'characters': entries}, f, indent=1, ensure_ascii=False)
        f.write('\n')
    print('catalog: %(paintings)d paintings, %(totems)d totems, %(pets)d pets' % counts)
    print('triangles %d..%d' % (min(e['stats']['triangles'] for e in entries), max(e['stats']['triangles'] for e in entries)))
    if counts != {'paintings': 59, 'totems': 10, 'pets': 7}:
        problems.append('expected 59 / 10 / 7')
    for p in problems:
        print('MISSING', p)
    print('%d problems' % len(problems))
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
