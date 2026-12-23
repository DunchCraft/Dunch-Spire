"""Contact sheet of single clip frames, for checking motion by eye. Run from the project root with the editor closed:
    python Tools/PoseSheet/pose_sheet.py Logs/sheet.jpg 4 "hs_monk Idle_crane 0" "hs_monk Atk_FlyingKick hit0"
Each entry is: character key, clip name, time in seconds (or hit0, hit1 ...), and optionally a zoom-out factor.
A single argument of the form @file reads the entries from that file, one per line."""
import glob, os, shutil, subprocess, sys
from PIL import Image, ImageDraw, ImageFont
out, cols, rows = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
if len(rows) == 1 and rows[0].startswith('@'):
    rows = [l.strip() for l in open(rows[0][1:]) if l.strip()]
shutil.rmtree('Logs/poses', ignore_errors=True)
open('Logs/pose_request.txt', 'w').write('\n'.join(rows) + '\n')
subprocess.run([r'C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe', '-batchmode', '-quit', '-projectPath',
                os.getcwd(), '-executeMethod', 'Spire.EditorTools.PoseRenderer.Run', '-logFile', 'Logs/pose.log'])
for l in open('Logs/pose.log', errors='replace'):
    if 'error CS' in l or 'Exception' in l or 'SPIRE' in l and 'no clip' in l:
        print(l.strip()[:200])
T, lab = 384, 22
sheet = Image.new('RGB', (cols * T, ((len(rows) + cols - 1) // cols) * (T + lab)), (20, 20, 26))
d = ImageDraw.Draw(sheet)
font = ImageFont.truetype('arial.ttf', 15)
for i, row in enumerate(rows):
    x, y = i % cols * T, i // cols * (T + lab)
    p = 'Logs/poses/%04d.png' % i
    if os.path.exists(p):
        sheet.paste(Image.open(p), (x, y))
    d.text((x + 6, y + T + 3), row, fill=(230, 225, 210), font=font)
sheet.thumbnail((2400, 4000))
sheet.save(out, quality=88)
print(out, sheet.size, len(glob.glob('Logs/poses/*.png')), 'tiles')
