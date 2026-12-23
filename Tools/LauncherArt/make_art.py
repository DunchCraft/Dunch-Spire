"""The two pictures Nwah Launcher shows for the game, composed from the original Spire paintings.

    python Tools/LauncherArt/make_art.py

Writes .launcher/launcher-hero.png (1920 x 1080) and .launcher/launcher-icon.png (640 x 360).
The launcher draws its own title and buttons over them, so they carry no lettering.
The source folder is only ever read.
"""
import os
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

ART = os.environ.get('SPIRE_ART', r'G:\My Drive\Dunch Website\Games\spire\Art')
OUT = os.path.join(os.path.dirname(__file__), '..', '..', '.launcher')


def painting(*parts):
    return Image.open(os.path.join(ART, *parts)).convert('RGBA')


def cover(img, w, h, focus_x=0.5, focus_y=0.5):
    """Scale to fill w x h and crop around the focus."""
    k = max(w / img.width, h / img.height)
    img = img.resize((round(img.width * k), round(img.height * k)), Image.LANCZOS)
    x, y = round((img.width - w) * focus_x), round((img.height - h) * focus_y)
    return img.crop((x, y, x + w, y + h))


def figure(name, height):
    """A hero cut to what is painted, at the given height."""
    img = painting('Characters', 'Heroes', name)
    img = img.crop(img.getchannel('A').point(lambda a: 255 if a > 24 else 0).getbbox())
    return img.resize((round(img.width * height / img.height), height), Image.LANCZOS)


def place(canvas, name, centre_x, feet_y, height, light=1.0):
    hero = figure(name, height)
    if light != 1.0:
        alpha = hero.getchannel('A')
        hero = ImageEnhance.Brightness(hero).enhance(light)
        hero.putalpha(alpha)
    x, y = round(centre_x - hero.width / 2), feet_y - hero.height
    shadow = Image.new('RGBA', canvas.size, (0, 0, 0, 0))
    shadow.paste((0, 0, 0, 200), (x + 14, y + 10), hero)
    canvas.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(height / 60)))
    layer = Image.new('RGBA', canvas.size, (0, 0, 0, 0))
    layer.paste(hero, (x, y), hero)
    canvas.alpha_composite(layer)


def shade(canvas, side, reach, strength):
    """Darken from one edge so the launcher's text stays readable."""
    w, h = canvas.size
    mask = Image.new('L', canvas.size, 0)
    draw = ImageDraw.Draw(mask)
    span = round((w if side == 'left' else h) * reach)
    for i in range(span):
        value = round(255 * strength * (1 - i / span) ** 1.4)
        if side == 'left':
            draw.line([(i, 0), (i, h)], fill=value)
        else:
            draw.line([(0, h - 1 - i), (w, h - 1 - i)], fill=value)
    black = Image.new('RGBA', canvas.size, (6, 6, 12, 255))
    black.putalpha(mask)
    canvas.alpha_composite(black)


def arena():
    return painting('Battlegrounds', 'Boss Arenas', 'Boss - Dragonlord (Obsidian Caldera Roost).jpg')


def hero_picture():
    canvas = ImageEnhance.Brightness(cover(arena(), 1920, 1080)).enhance(0.72).convert('RGBA')
    # back row first, then the front
    place(canvas, 'Paladin.png', 870, 960, 720, 0.8)
    place(canvas, 'Rogue.png', 1075, 1070, 820)
    place(canvas, 'Wizard.png', 1730, 1070, 830)
    place(canvas, 'Warrior.png', 1400, 1110, 900)
    shade(canvas, 'left', 0.55, 0.92)
    shade(canvas, 'bottom', 0.34, 0.85)
    return canvas


def icon_picture():
    canvas = ImageEnhance.Brightness(cover(arena(), 1280, 720)).enhance(0.6).convert('RGBA')
    # taller than the frame: the icon is small, so faces matter more than feet
    place(canvas, 'Rogue.png', 275, 950, 850, 0.9)
    place(canvas, 'Wizard.png', 1075, 950, 850, 0.9)
    place(canvas, 'Warrior.png', 650, 990, 940)
    shade(canvas, 'bottom', 0.3, 0.7)
    return canvas.resize((640, 360), Image.LANCZOS)


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    for name, picture in (('launcher-hero.png', hero_picture()), ('launcher-icon.png', icon_picture())):
        path = os.path.join(OUT, name)
        picture.convert('RGB').save(path, optimize=True)
        print(name, picture.size, f'{os.path.getsize(path) / 1024:.0f} KB')
