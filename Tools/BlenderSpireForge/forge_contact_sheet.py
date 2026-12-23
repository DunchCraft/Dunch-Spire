"""Contact sheet of exported models, rendered by Blender from the FBX and texture files themselves.

  python forge_contact_sheet.py KEY [KEY...]            quick check of single characters
  python forge_contact_sheet.py all                     every catalog entry -> renders/roster_contact_sheet.png
  add --pose for the posed three-quarter view, --cols N, --out FILE"""
import json
import os
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from spire_forge import paths   # noqa: E402

BLENDER = os.environ.get('BLENDER', r'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe')


def font(n):
    try:
        return ImageFont.truetype('arial.ttf', n)
    except OSError:
        return ImageFont.load_default()


def main(argv):
    pose = '--pose' in argv
    argv = [a for a in argv if a != '--pose']
    cols, out = 8, None
    for opt in ('--cols', '--out'):
        if opt in argv:
            i = argv.index(opt); val = argv[i + 1]; argv = argv[:i] + argv[i + 2:]
            if opt == '--cols':
                cols = int(val)
            else:
                out = val
    catalog = os.path.join(paths.OUT, 'character-catalog.json')
    if argv == ['all']:
        entries = json.load(open(catalog, encoding='utf-8'))['characters']
        pairs = [(e['key'], catalog, e) for e in entries]
        out = out or os.path.join(paths.RENDERS, 'roster_contact_sheet%s.png' % ('_pose' if pose else ''))
    else:
        pairs = []
        listed = {}
        if os.path.exists(catalog):
            listed = {e['key']: e for e in json.load(open(catalog, encoding='utf-8'))['characters']}
        for k in argv:
            p = os.path.join(paths.WORK, 'mesh', k + '.json')
            if os.path.exists(p):
                pairs.append((k, p, json.load(open(p, encoding='utf-8'))))
            elif k in listed:
                pairs.append((k, catalog, listed[k]))
            else:
                print('not built:', k)
        out = out or os.path.join(paths.WORK, 'renders', 'sheet%s.png' % ('_pose' if pose else ''))
    tmp = os.path.join(paths.WORK, 'renders')
    os.makedirs(tmp, exist_ok=True); os.makedirs(os.path.dirname(out), exist_ok=True)
    n = min(6, len(pairs))
    procs = [subprocess.Popen([BLENDER, '-b', '--factory-startup', '--python-exit-code', '1', '-P',
                               os.path.join(HERE, 'forge_render.py'), '--', tmp] + (['--pose'] if pose else [])
                              + ['%s=%s' % (k, c) for k, c, _ in pairs[i::n]],
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace')
             for i in range(n)]
    failed = False
    for p in procs:
        log = p.communicate()[0]
        for line in log.splitlines():
            if line.startswith('RENDERED') and len(pairs) <= 16:
                print(line)
        if p.returncode:
            failed = True
            print(log[-3000:])
    cols = min(cols, len(pairs))
    cw, ch, lab = 384, 512, 26
    rows = (len(pairs) + cols - 1) // cols
    sheet = Image.new('RGB', (cols * cw, rows * (ch + lab)), (46, 47, 54))
    d = ImageDraw.Draw(sheet)
    for i, (k, _, e) in enumerate(pairs):
        x, y = i % cols * cw, i // cols * (ch + lab)
        p = os.path.join(tmp, k + ('_pose' if pose else '') + '.png')
        if os.path.exists(p):
            im = Image.open(p).convert('RGBA').resize((cw, ch), Image.LANCZOS)
            sheet.paste(im, (x, y), im)
        d.rectangle([x, y + ch, x + cw - 1, y + ch + lab - 1], fill=(28, 28, 34))
        d.text((x + 8, y + ch + 4), '%s  %s  %.2fm' % (k, e.get('name', ''), e.get('height', 0)), fill=(230, 225, 210), font=font(16))
    sheet.save(out)
    print(out)
    if failed:
        sys.exit(1)


if __name__ == '__main__':
    main(sys.argv[1:])
