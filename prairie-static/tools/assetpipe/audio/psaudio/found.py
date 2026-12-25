"""Recordings used as layers. Only openly licensed ones; every file that is used is copied to tools/assetpipe/audio/found so the build stays reproducible,
and found/LICENCES.json says who made it and under which terms."""
import os
import shutil

import numpy as np
import soundfile as sf
from scipy import signal as sig

from . import core as c
from .core import SR

HERE = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'found')
# first use looks here: PS_CC0 = "kenney=/path:wyzowl=/path:earshot=/path"
PLACES = dict(q.split('=', 1) for q in os.environ.get('PS_CC0', '').split(':') if '=' in q)
_cache = {}


def rec(key, hp=30.0, keep=False):
    """Mono float recording at 48 kHz, trimmed and peak-normalised. key: collection/folder/file without extension."""
    if (key, hp, keep) in _cache:
        return _cache[(key, hp, keep)].copy()
    lib, rest = key.split('/', 1); path = None
    for ext in ('.mp3', '.flac', '.wav', '.ogg'):
        p = os.path.join(HERE, lib, rest + ext)
        if os.path.exists(p):
            path = p; break
        q = os.path.join(PLACES.get(lib, '/nonexistent'), rest + ext)
        if os.path.exists(q):
            os.makedirs(os.path.dirname(p), exist_ok=True); tmp = p + '.%d' % os.getpid(); shutil.copyfile(q, tmp); os.replace(tmp, p); path = p; break
    if path is None:
        raise FileNotFoundError(key + ' (set PS_CC0)')
    x, sr = sf.read(path); x = x.mean(1) if x.ndim == 2 else x; x = sig.resample_poly(x, SR // 100, sr // 100) if sr != SR else x
    if hp:
        x = sig.sosfilt(sig.butter(2, hp / (SR / 2), 'high', output='sos'), x)
    if not keep:
        x = c.trim(x, -50, 0.001, 0.02)
    x = x / (np.max(np.abs(x)) + 1e-12); _cache[(key, hp, keep)] = x; return x.copy()


def pitch(x, ratio):
    """Plays faster or slower (ratio 2 = octave up)."""
    return c.ck.varispeed(x, np.arange(0, len(x) - 1, ratio))


def loop_from(x, r, seconds, grain=0.45, pool=None):
    """Seamless texture from a short steady recording: overlapping random pieces laid on a circular axis."""
    n = c.secs(seconds); g = min(c.secs(grain), len(x) // 3); hop = g // 2; w = np.sin(np.pi * (np.arange(g) + 0.5) / g); out = np.zeros(n); k = int(round(n / hop)); last = None
    for i in range(k):
        at = int(i * n / k); best, bc = None, -9
        for _ in range(12):   # choose a piece that lines up with what is already there
            j = int(r.integers(0, len(x) - g)); a = out[(at + np.arange(hop)) % n]; q = float(np.dot(a, x[j:j + hop] * w[:hop]) / (np.linalg.norm(a) * np.linalg.norm(x[j:j + hop]) + 1e-9))
            if q > bc and (last is None or abs(j - last) > hop // 2):
                best, bc = j, q
        last = best if best is not None else 0; c.add_wrap(out, x[last:last + g] * w, at / SR)
    return out
