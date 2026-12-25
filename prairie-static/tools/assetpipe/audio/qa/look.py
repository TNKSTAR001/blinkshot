#!/usr/bin/env python3
"""Contact sheet of spectrograms for built sounds, with the classifier's opinion when PS_YAMNET is set.
    look.py OUT.png file-or-glob [...] [--rows 6] [--seam]      --seam also shows the last and first 60 ms of each loop joined together"""
import glob
import os
import sys

os.environ.setdefault('OPENBLAS_NUM_THREADS', '2')
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
import numpy as np  # noqa: E402
import soundfile as sf  # noqa: E402
from psaudio import loud, pic  # noqa: E402
from psaudio.core import SR, sig  # noqa: E402


def load(f):
    x, sr = sf.read(f); return (sig.resample_poly(x, SR, sr, axis=0) if sr != SR else x)


if __name__ == '__main__':
    a = [q for q in sys.argv[1:] if not q.startswith('--')]; seam = '--seam' in sys.argv; row = 150
    files = sum((sorted(glob.glob(p)) or [p] for p in a[1:]), []); items = []; ear = None
    if os.environ.get('PS_YAMNET'):
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import ear as E; ear = E.Yamnet()
    for f in files:
        x = load(f); n = os.path.basename(f)
        if ear:
            t = ear.tag(x, SR, 6, 'mean' if len(x) > 2 * SR else 'max'); print('%-30s %6.2fs %6.1f LUFS  %s' % (n, len(x) / SR, loud.integrated(x, True) if len(x) > 3 * SR else loud.momentary_max(x), ', '.join('%s %.2f' % q for q in t)))
        items.append((n, x))
        if seam:
            k = int(0.06 * SR); items.append((n + ' seam', np.concatenate([x[-k:], x[:k]])))
    pic.sheet(items, a[0], row=row)
