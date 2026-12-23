"""Put a painting and the review renders side by side.

  python sheet.py PAINTING RENDERDIR OUT.png [title]"""
import sys

from PIL import Image, ImageDraw

painting, folder, out = sys.argv[1:4]
title = sys.argv[4] if len(sys.argv) > 4 else ''
src = Image.open(painting).convert('RGBA')
bb = src.getchannel('A').point(lambda a: 255 if a > 24 else 0).getbbox()
src = src.crop((bb[0] - 40, bb[1] - 40, bb[2] + 40, bb[3] + 40))     # the renders' framing
views = [Image.open('%s/%s.png' % (folder, n)).convert('RGBA') for n in ('game', 'quarter', 'side', 'back')]
h = views[0].height
src = src.resize((int(src.width * h / src.height), h), Image.LANCZOS)
tiles = [src] + views
labels = ['your painting', 'model: game camera', 'model: turned', 'model: side', 'model: back']
sheet = Image.new('RGB', (sum(t.width for t in tiles) + 10 * (len(tiles) - 1), h + 34), (92, 96, 108))
draw = ImageDraw.Draw(sheet)
x = 0
for tile, label in zip(tiles, labels):
    sheet.paste(tile, (x, 34), tile)
    draw.text((x + 10, 8), label if x else (title + ' - ' if title else '') + label, fill=(255, 255, 255),
              font_size=20)
    x += tile.width + 10
sheet.save(out)
print(out, sheet.size)
