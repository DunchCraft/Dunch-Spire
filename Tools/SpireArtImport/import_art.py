"""Copy the screen art and music the game uses out of the web game (read only) into the Unity project.

    python import_art.py [--force]

Arenas are saved at 2048x1152, map icons at 256 px PNG, hero portraits at 384 px high. arenas.json holds each
arena's floor colour (for the 3D pedestals and lights) and an accent colour (for their rune rings).
"""
import colorsys
import json
import shutil
import sys
from pathlib import Path

import numpy as np
from PIL import Image

SOURCE = Path("G:/My Drive/Dunch Website/Games/spire")
OUT = Path(__file__).resolve().parents[2] / "Assets" / "_Spire" / "Art"

GENERAL = ["Dungeon Prison Block", "Damp Stone Sewers", "Catacomb Ossuary", "Bioluminescent Fungal Cavern",
           "Goblin Warren Mine", "Cursed Deadwood Forest", "Ruined Castle Courtyard", "Abandoned Crypt Chapel",
           "Torchlit Fortress Armory", "Misty Ravine Stone Bridge"]
BOSSES = {"cinder": "Cinder Knight", "empress": "Void Empress", "sovereign": "Blood Sovereign",
          "dragonlord": "Dragonlord", "plague": "Plague Lord", "lichking": "Lich King", "behemoth": "Behemoth",
          "valkyrie": "Valkyrie", "harbinger": "Harbinger"}
ELITES = {"troll": "Cave Troll", "aknight": "Ashen Knight", "reaver": "Reaver", "dragonkin": "Dragonkin",
          "abom": "Abomination", "lich": "Lich", "ravager": "Ravager", "gargoyle": "Gargoyle",
          "horror": "Void Horror", "hollow": "Hollow Knight", "briar": "Briar Beast"}
ICONS = {"fight": "Normal Fight", "elite": "Elite Fight", "event": "Mystery Room", "rest": "Campfire",
         "shop": "Shop", "chest": "Treasure Room"}
HEROES = {"warrior": "Warrior", "mage": "Wizard", "rogue": "Rogue", "shaman": "Shaman", "cleric": "Priest",
          "shadow": "Shadow Priest", "barbarian": "Barbarian", "warlock": "Warlock", "monk": "Monk",
          "dk": "Death Knight", "spellblade": "Spellblade", "paladin": "Paladin"}

force = "--force" in sys.argv


def one(pattern):
    found = sorted(SOURCE.glob(pattern))
    if len(found) != 1:
        raise SystemExit(f"expected one file for {pattern}, found {[f.name for f in found]}")
    return found[0]


def fresh(path):
    path.parent.mkdir(parents=True, exist_ok=True)
    return force or not path.exists()


def arenas():
    wanted = {f"general_{i}": one(f"Art/Battlegrounds/General Arenas/General - {n}.jpg") for i, n in enumerate(GENERAL)}
    wanted.update({f"boss_{k}": one(f"Art/Battlegrounds/Boss Arenas/Boss - {n} (*).jpg") for k, n in BOSSES.items()})
    wanted.update({f"elite_{k}": one(f"Art/Battlegrounds/Elite Arenas/Elite - {n} (*).jpg") for k, n in ELITES.items()})
    info = []
    for key, src in sorted(wanted.items()):
        dst = OUT / "Arenas" / f"{key}.jpg"
        if fresh(dst):
            Image.open(src).convert("RGB").resize((2048, 1152), Image.LANCZOS).save(dst, quality=93)
        px = np.asarray(Image.open(dst).convert("RGB").resize((256, 144)), dtype=np.float32) / 255.0
        floor = px[60:125, 20:236].reshape(-1, 3)
        base = np.median(floor, axis=0)
        # the accent: the brightest strongly coloured pixels anywhere in the picture (flames, runes, magic)
        flat = px.reshape(-1, 3)
        score = (flat.max(1) - flat.min(1)) * flat.max(1)
        glow = flat[np.argsort(score)[-600:]].mean(0)
        h, s, _ = colorsys.rgb_to_hsv(*glow)
        accent = colorsys.hsv_to_rgb(h, max(0.55, s), 1.0)
        info.append({"key": key, "floor": [round(float(v), 4) for v in base], "accent": [round(float(v), 4) for v in accent]})
    (OUT / "Arenas" / "arenas.json").write_text(json.dumps({"arenas": info}, indent=1), encoding="utf-8")
    return len(info)


def screens():
    for name, src in [("shop_desk.jpg", "Art/Non-Combat Screens/Shop - The Fence Black Market.jpg"),
                      ("map.jpg", "Art/Non-Combat Screens/Room Select Map Framed.jpg"),
                      ("window_frame.jpg", "Art/Non-Combat Screens/Window Frame.jpg")]:
        dst = OUT / "Screens" / name
        if fresh(dst):
            shutil.copyfile(SOURCE / src, dst)


def icons():
    wanted = {k: one(f"Art/Non-Combat Screens/Map Icons/Map Icon - {n}.*") for k, n in ICONS.items()}
    wanted.update({f"boss_{k}": one(f"Art/Non-Combat Screens/Map Icons/Map Icon - Boss {n}.*") for k, n in BOSSES.items()})
    for key, src in wanted.items():
        dst = OUT / "MapIcons" / f"{key}.png"
        if not fresh(dst):
            continue
        im = Image.open(src).convert("RGBA")
        box = im.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
        im = im.crop(box)
        side = max(im.size)
        square = Image.new("RGBA", (side, side))
        square.paste(im, ((side - im.width) // 2, (side - im.height) // 2))
        square.resize((256, 256), Image.LANCZOS).save(dst)
    return len(wanted)


def portraits():
    for key, name in HEROES.items():
        dst = OUT / "Portraits" / f"hs_{key}.png"
        if not fresh(dst):
            continue
        im = Image.open(one(f"Art/Characters/Heroes/{name}.*")).convert("RGBA")
        im.resize((round(im.width * 384 / im.height), 384), Image.LANCZOS).save(dst)
    return len(HEROES)


def music():
    for name in ["spire_fight.mp3", "spire_boss.mp3"]:
        dst = OUT / "Audio" / name
        if fresh(dst):
            shutil.copyfile(SOURCE / "Audio" / name, dst)


if __name__ == "__main__":
    n = arenas()
    screens()
    k = icons()
    p = portraits()
    music()
    print(f"{n} arenas, 3 screens, {k} map icons, {p} portraits, 2 music loops -> {OUT}")
