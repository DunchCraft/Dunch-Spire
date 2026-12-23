"""Where things are read from and written to."""
import os
import re

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))          # Tools/BlenderSpireForge
REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
# The web game is read only. Nothing in this package writes below SPIRE.
SPIRE = os.environ.get('SPIRE_WEB_GAME', r'G:\My Drive\Dunch Website\Games\spire')
OUT = os.path.join(REPO, 'Assets', '_Spire', 'Art', 'Characters')
WORK = os.path.join(HERE, '_work')
RENDERS = os.path.join(HERE, 'renders')

GROUPS = {'hs': 'Heroes', 'b': 'Bosses', 'bm': 'Minions', 'e': 'Elites', 'm': 'Mobs', 'n': 'NPCs'}
CANVAS = (1752, 2336)   # every character painting, width x height


def group_of(key):
    return GROUPS[key.split('_')[0]]


def art_keys():
    """The character entries of SP_ART in spire.js, in the game's order: key -> path below the web game folder."""
    src = open(os.path.join(SPIRE, 'spire.js'), encoding='utf-8').read()
    block = src[src.index('const SP_ART'):]
    block = block[:block.index('\n};')]
    out = {}
    for key, path in re.findall(r"^\s*(\w+): '([^']+)'", block, re.M):
        if path.startswith('Art/Characters/') and '/Lords/' not in path and key.split('_')[0] in GROUPS:
            out[key] = path
    return out


def art_path(key):
    return os.path.join(SPIRE, art_keys()[key].replace('/', os.sep))


def out_dir(key):
    return os.path.join(OUT, group_of(key), key)
