"""Build all ten totems in parallel: python forge_totems_all.py"""
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
BLENDER = os.environ.get('BLENDER', r'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe')
KEYS = sys.argv[1:] or ['searing', 'frostbind', 'healing', 'stoneclaw', 'storm', 'capacitor', 'magma', 'grounding', 'cloudburst', 'fireelem']
n = min(5, len(KEYS))
procs = [subprocess.Popen([BLENDER, '-b', '--factory-startup', '--python-exit-code', '1', '-P', os.path.join(HERE, 'forge_totems.py'),
                           '--'] + KEYS[i::n], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace')
         for i in range(n)]
ok = True
for p in procs:
    out = p.communicate()[0]
    print('\n'.join(l for l in out.splitlines() if l.startswith('TOTEM')))
    if p.returncode:
        ok = False
        print(out[-3000:])
sys.exit(0 if ok else 1)
