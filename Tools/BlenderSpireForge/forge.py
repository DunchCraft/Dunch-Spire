"""Build characters from their paintings. Plain Python; starts Blender for the FBX files.

  python forge.py all | KEY [KEY...] | Heroes | Bosses ...      [--no-fbx] [--jobs N]
"""
import os
import subprocess
import sys
import time
from concurrent.futures import ProcessPoolExecutor, as_completed

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from spire_forge import build, paths, spec   # noqa: E402

BLENDER = os.environ.get('BLENDER', r'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe')


def work(key):
    rigs = spec.load_all(strict=False)
    entry = build.build(rigs[key], key)
    return key, entry['stats'], entry['layers']


def keys_from(args):
    keys = []
    for a in args:
        if a == 'all':
            keys += list(paths.art_keys())
        elif a in paths.GROUPS.values():
            keys += [k for k in paths.art_keys() if paths.group_of(k) == a]
        else:
            keys.append(a)
    return keys


def main(argv):
    jobs, fbx, args = 10, True, []
    it = iter(argv)
    for a in it:
        if a == '--no-fbx':
            fbx = False
        elif a == '--jobs':
            jobs = int(next(it))
        else:
            args.append(a)
    keys = keys_from(args)
    rigs = spec.load_all(strict=False)
    missing = [k for k in keys if k not in rigs]
    if missing:
        print('NO SPEC:', ' '.join(missing))
    keys = [k for k in keys if k in rigs]
    t0 = time.time()
    done, failed = [], []
    with ProcessPoolExecutor(max_workers=max(1, min(jobs, len(keys)))) as ex:
        futs = {ex.submit(work, k): k for k in keys}
        for f in as_completed(futs):
            try:
                key, stats, layers = f.result()
                done.append(key)
                print('built %-14s layers %d  verts %d  tris %d' % (key, layers, stats['vertices'], stats['triangles']), flush=True)
            except Exception as e:      # keep going; report at the end
                failed.append(futs[f])
                print('FAILED', futs[f], repr(e), flush=True)
    print('textures and geometry: %d in %.0f s' % (len(done), time.time() - t0))
    if fbx and done:
        n = min(8, len(done))
        chunks = [done[i::n] for i in range(n)]
        procs = [subprocess.Popen([BLENDER, '-b', '--factory-startup', '--python-exit-code', '1', '-P',
                                   os.path.join(HERE, 'forge_blender.py'), '--'] + c,
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace')
                 for c in chunks]
        ok = 0
        for p, c in zip(procs, chunks):
            out = p.communicate()[0]
            ok += out.count('EXPORTED ')
            if p.returncode:
                failed += c
                print(out[-3000:])
        print('fbx exported: %d / %d  (%.0f s total)' % (ok, len(done), time.time() - t0))
    if failed or missing:
        sys.exit(1)


if __name__ == '__main__':
    main(sys.argv[1:])
