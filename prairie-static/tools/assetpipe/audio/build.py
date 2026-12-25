#!/usr/bin/env python3
"""Builds Resources/Audio. Examples:
    /opt/psvenv/bin/python tools/assetpipe/audio/build.py --list
    /opt/psvenv/bin/python tools/assetpipe/audio/build.py --only "wind_*" --jobs 2
    /opt/psvenv/bin/python tools/assetpipe/audio/build.py --manifest          (rewrites audio_manifest.json from what has been built)
Voices need PS_KOKORO (see psaudio/voice.py); recordings used as layers need PS_CC0 (see psaudio/found.py). Everything else is self-contained."""
import argparse
import concurrent.futures as cf
import fnmatch
import importlib
import os
import sys
import time

os.environ.setdefault('OPENBLAS_NUM_THREADS', '1')
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from psaudio import lib  # noqa: E402

MODULES = ('wind', 'tornado', 'rain', 'thunder', 'engine', 'truck', 'tyres', 'breakage', 'power', 'fire', 'field', 'gear', 'speech', 'ui')


_ready = False


def load(mods=MODULES):
    """Once per process, so files edited while a batch runs cannot mix versions."""
    global _ready
    if _ready:
        return
    _ready = True
    for m in mods:
        if os.path.exists(os.path.join(os.path.dirname(lib.__file__), m + '.py')):
            importlib.import_module('psaudio.' + m)


def one(a):
    load(); name, out = a; t = time.time()
    try:
        e = lib.render(name, out); return name, time.time() - t, e, None
    except Exception as x:  # one bad sound must not stop the rest
        import traceback
        return name, time.time() - t, None, ''.join(traceback.format_exception(x)[-3:])


def main():
    p = argparse.ArgumentParser(); p.add_argument('--only', nargs='*'); p.add_argument('--jobs', type=int, default=1); p.add_argument('--out', default=lib.OUT); p.add_argument('--list', action='store_true'); p.add_argument('--manifest', action='store_true'); p.add_argument('--missing', action='store_true')
    a = p.parse_args(); load(); names = [n for n in lib.REG if not a.only or any(fnmatch.fnmatch(n, q) for q in a.only)]
    if a.missing:
        names = [n for n in names if not os.path.exists(os.path.join(a.out, n + '.ogg'))]
    if a.list:
        print('\n'.join('%-34s %-10s %-12s %s' % (n, lib.REG[n].group, lib.REG[n].category, 'loop' if lib.REG[n].loop else '') for n in names)); print(len(names), 'sounds'); return 0
    if a.manifest:
        from psaudio import manifest
        return manifest.write(a.out)
    bad = 0; t0 = time.time()
    with cf.ProcessPoolExecutor(min(a.jobs, 2)) as ex:
        for name, dt, e, err in ex.map(one, [(n, a.out) for n in names]):
            if err:
                bad += 1; print('FAILED %s\n%s' % (name, err))
            else:
                print('%-34s %5.1fs %7.2f s  %6.1f LUFS  %5.1f dB peak' % (name, dt, e['seconds'], e['lufs'], e['peakDb']))
            sys.stdout.flush()
    print('%d sounds, %d failed, %.0f s' % (len(names), bad, time.time() - t0)); return 1 if bad else 0


if __name__ == '__main__':
    sys.exit(main())
