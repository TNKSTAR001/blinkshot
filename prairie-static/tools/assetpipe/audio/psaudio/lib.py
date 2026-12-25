"""The catalogue: every sound registers a maker here with the facts a mixer needs. build.py renders, levels, encodes, checks and lists them."""
import json
import os
import zlib

import numpy as np
import soundfile as sf

from . import core as c, loud
from .core import SR

REG = {}
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PROJECT = os.path.normpath(os.path.join(ROOT, '..', '..', '..', 'unity', 'PrairieStatic', 'Assets', 'PrairieStatic'))
OUT = os.path.join(PROJECT, 'Resources', 'Audio')
WORK = os.path.join(ROOT, '.work')

GROUPS = ('Weather', 'Vehicle', 'Effects', 'Radio', 'Interface')


class Spec:
    def __init__(s, name, make, group, category, loop, family, spl, radius, lufs, quality, caption, priority, params, sources, rate):
        s.name, s.make, s.group, s.category, s.loop, s.family = name, make, group, category, loop, family
        s.spl, s.radius, s.lufs, s.quality, s.caption, s.priority, s.params, s.sources, s.rate = spl, radius, lufs, quality, caption, priority, params, sources, rate


def add(name, make, group, category, spl, radius, loop=False, family=None, lufs=None, quality=0.45, caption=None, priority=1, sources=(), rate=SR, **params):
    """spl: rough A-weighted level at one metre from the real thing (for beds: at the listener). radius: distance at which the clip is at full level in the game.
    family: shared name of interchangeable variants. params: anything the mixer interpolates on."""
    assert name not in REG, name
    assert group in GROUPS, group
    REG[name] = Spec(name, make, group, category, loop, family, spl, radius, lufs if lufs is not None else (-18.0 if loop else -14.0), quality, caption, priority, params, tuple(sources), rate)


def sound(name, group, category, spl, radius, **k):
    def deco(fn):
        add(name, fn, group, category, spl, radius, **k); return fn
    return deco


def mix_gain(spl):
    """Suggested clip gain in dB when everything is normalised alike: real level differences, compressed to what a phone can play (120 dB -> 0, 40 dB -> about -30)."""
    return float(np.clip((spl - 118) * 0.40, -32, 0))


def clean(x, loop):
    """Removes DC and infrasound that only eats headroom."""
    x = np.asarray(x, float)
    if loop:
        return c.filt(x, lambda f: np.clip((f - 14) / 10, 0, 1) ** 2 * (3 - 2 * np.clip((f - 14) / 10, 0, 1)), True)
    y = c.sig.sosfilt(c.sig.butter(2, 18 / (SR / 2), 'high', output='sos'), x, axis=0)
    return y


def write_ogg(path, x, quality, rate=SR):
    """libsndfile's Vorbis writer in small blocks (large single writes overflow its stack)."""
    x = np.asarray(x, np.float32); ch = 1 if x.ndim == 1 else x.shape[1]; tmp = path + '.tmp.ogg'
    with sf.SoundFile(tmp, 'w', rate, ch, format='OGG', subtype='VORBIS', compression_level=1.0 - quality) as f:
        for k in range(0, len(x), 4096):
            f.write(x[k:k + 4096])
    # a fixed stream serial keeps rebuilds byte-identical
    _fix_serial(tmp, zlib.crc32(os.path.basename(path).encode())); os.replace(tmp, path)


_CRC = []


def _crc(data):
    if not _CRC:
        for i in range(256):
            r = i << 24
            for _ in range(8):
                r = ((r << 1) ^ 0x04c11db7) & 0xffffffff if r & 0x80000000 else (r << 1) & 0xffffffff
            _CRC.append(r)
    r = 0
    for b in data:
        r = ((r << 8) & 0xffffffff) ^ _CRC[((r >> 24) & 255) ^ b]
    return r


def _fix_serial(path, serial):
    d = bytearray(open(path, 'rb').read()); i = 0
    while i < len(d):
        assert d[i:i + 4] == b'OggS'
        n = d[i + 26]; L = 27 + n + sum(d[i + 27:i + 27 + n]); d[i + 14:i + 18] = int(serial).to_bytes(4, 'little'); d[i + 22:i + 26] = b'\0\0\0\0'; d[i + 22:i + 26] = _crc(d[i:i + L]).to_bytes(4, 'little'); i += L
    open(path, 'wb').write(d)


def _back(path):
    """The decoded file, at the working rate for measuring, and its own rate."""
    y, sr = sf.read(path); return (y if sr == SR else c.sig.resample_poly(y, SR // 100, sr // 100, axis=0)), sr


def render(name, out=OUT):
    """Makes one sound and returns its manifest entry, measured on the decoded file."""
    s = REG[name]; x = clean(s.make(), s.loop)
    assert np.all(np.isfinite(x)), name
    if not s.loop:
        x = c.trim(x, -60, 0.0005, 0.02); x = c.fade(x, 0.0004, min(0.02, len(x) / SR / 6))
    x = loud.level(x, s.lufs, s.loop, -1.6, 4.0); os.makedirs(out, exist_ok=True); path = os.path.join(out, name + '.ogg')
    if s.rate != SR:   # narrow-band material needs no 48 kHz
        x = c.sig.resample_poly(x, s.rate // 100, SR // 100, axis=0)
    write_ogg(path, x, s.quality, s.rate); y, sr = _back(path)
    for _ in range(3):   # the codec can overshoot
        if loud.true_peak_db(y) <= -1.0:
            break
        x = x * c.undb(-1.2 - loud.true_peak_db(y)); write_ogg(path, x, s.quality, s.rate); y, sr = _back(path)
    e = {'name': name, 'group': s.group, 'category': s.category, 'loop': s.loop, 'channels': 1 if y.ndim == 1 else 2, 'rate': sr, 'samples': sf.info(path).frames, 'seconds': round(sf.info(path).frames / sr, 3)}
    if s.loop:
        e['loopStart'] = 0; e['loopEnd'] = e['samples']
    e['lufs'] = round(loud.integrated(y, True) if s.loop or len(y) > 3 * SR else loud.momentary_max(y), 1); e['peakDb'] = round(loud.true_peak_db(y), 1); e['splAt1m'] = s.spl; e['gainDb'] = round(mix_gain(s.spl), 1); e['radius'] = s.radius; e['priority'] = s.priority
    if s.family:
        e['family'] = s.family
    if s.caption:
        e['caption'] = s.caption
    if s.params:
        e['params'] = s.params
    if s.sources:
        e['sources'] = list(s.sources)
    d = os.path.join(WORK, 'meta'); os.makedirs(d, exist_ok=True); json.dump(e, open(os.path.join(d, name + '.json'), 'w')); return e
