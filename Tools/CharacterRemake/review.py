"""One review sheet per remade character: the painting, the model from four sides, and the model posed in Unity.

    python review.py KEY PAINTING WORKDIR [ATTACK_CLIP]

WORKDIR is the folder rig.py worked in (its rig/ sub-folder holds the four renders). Build the character first
(Spire > Build Remade Characters), and close the Unity editor: the poses are rendered by a batch run of it.
Writes Logs/review/KEY.png.
"""
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw

PROJECT = Path(__file__).resolve().parents[2]
UNITY = r'C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe'
TILE = 400
BACK = (41, 43, 54)


def tile(sheet, path, column, row, label):
    picture = Image.open(path).convert('RGBA')
    picture.thumbnail((TILE, TILE), Image.LANCZOS)
    at = (column * TILE + (TILE - picture.width) // 2, row * TILE + (TILE - picture.height) // 2)
    sheet.paste(picture, at, picture)
    ImageDraw.Draw(sheet).text((column * TILE + 8, row * TILE + 6), label, fill=(255, 230, 120))


def main(key, painting, work, attack='Atk_Slash'):
    poses = [('idle', 'Idle 0 0.85'), ('attack', attack + ' hit0'), ('block', 'Act_GuardBrace hit0'),
             ('hit', 'Hit_Stagger 0.12'), ('down', 'Death_Collapse 9 1.5')]
    logs = PROJECT / 'Logs'
    logs.mkdir(exist_ok=True)
    (logs / 'pose_request.txt').write_text(''.join('%s %s\n' % (key, p) for _, p in poses), encoding='ascii')
    for old in (logs / 'poses').glob('0*.png'):
        old.unlink()
    quality = PROJECT / 'ProjectSettings' / 'QualitySettings.asset'
    before = quality.read_bytes()
    try:
        subprocess.run([UNITY, '-batchmode', '-quit', '-projectPath', str(PROJECT),
                        '-executeMethod', 'Spire.EditorTools.PoseRenderer.Run', '-logFile', str(logs / 'poses.log')],
                       check=True)
    finally:
        quality.write_bytes(before)      # the render run switches anti-aliasing on in the project's settings

    sheet = Image.new('RGB', (TILE * 5, TILE * 2), BACK)
    tile(sheet, painting, 0, 0, 'your painting')
    for i, view in enumerate(['game', 'front', 'side', 'back']):
        tile(sheet, Path(work) / 'rig' / (view + '.png'), i + 1, 0, view + ' view')
    for i, (label, _) in enumerate(poses):
        tile(sheet, logs / 'poses' / ('%04d.png' % i), i, 1, label + ' (in Unity)')

    out = logs / 'review' / (key + '.png')
    out.parent.mkdir(exist_ok=True)
    sheet.save(out)
    print(out)


if __name__ == '__main__':
    main(*sys.argv[1:])
