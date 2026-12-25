"""Every line of Simulation/Session/RadioScript.cs, spoken by an invented cast and sent through a radio.

One file per key: voice_<key with dots as underscores>.ogg, 24 kHz mono (a radio channel ends below 4 kHz). Bulletins are put together from parts, so parts carry
their own pause at the end and neither key-up click nor squelch; whole messages carry both. The raw speech is cached in .work/voice, so changing the radio
chain does not need the speech model."""
import hashlib
import os
import re

import numpy as np

from . import core as c, lib, voice as v
from .core import SR, curve, rng, undb
from .lib import add

SCRIPT = os.path.join(lib.PROJECT, 'Simulation', 'Session', 'RadioScript.cs')
_LINE = re.compile(r'new Line\("([^"]+)",\s*Voice\.(\w+),\s*"((?:[^"\\]|\\.)*)"\)')
CACHE = os.path.join(lib.WORK, 'voice')

DISPATCH = curve([(100, -46), (240, -20), (340, -6), (460, 0), (800, 1), (1400, 2), (2000, 5), (2600, 5), (3000, 1), (3400, -9), (4100, -26), (6000, -50), (20000, -70)])
HANDHELD = curve([(120, -46), (300, -18), (430, -5), (600, 0), (900, 3), (1300, 1), (1900, 5), (2500, 6), (2900, 1), (3300, -10), (4000, -28), (6000, -52), (20000, -70)])

# timbre blend, manner blend, speed, pitch ratio, flattening, formant ratio, radio chain
CAST = {
    'Desk': dict(timbre={'af_sarah': 0.45, 'bf_emma': 0.30, 'af_kore': 0.25}, manner={'af_sarah': 0.6, 'bf_emma': 0.4}, speed=0.98, ratio=0.93, flatten=0.50, formant=0.975, centre=176.0, chain=dict(band=v.CLEAN, noise=-46, drive=1.1, squelch=False)),
    'Net': dict(timbre={'bm_george': 0.35, 'am_michael': 0.40, 'am_santa': 0.25}, manner={'am_michael': 1.0}, speed=0.99, ratio=0.93, flatten=0.10, formant=0.96, chain=dict(band=v.SPEAKER, noise=-42, drive=1.6, tail=0.13, cab=None)),
    'Dispatch': dict(timbre={'af_heart': 0.5, 'af_bella': 0.3, 'af_jessica': 0.2}, manner={'af_bella': 0.6, 'af_heart': 0.4}, speed=1.10, ratio=0.98, flatten=0.15, formant=1.0, chain=dict(band=DISPATCH, noise=-42, drive=1.5, tail=0.16)),
    'Crew': dict(timbre={'am_adam': 0.55, 'am_onyx': 0.45}, manner={'am_michael': 0.6, 'am_adam': 0.4}, speed=1.05, ratio=1.02, flatten=0.0, formant=0.99, chain=dict(band=HANDHELD, noise=-39, drive=1.7, tail=0.12, cab=-36, flutter=0.08, wind=0.05)),
    'Tow': dict(timbre={'am_santa': 0.55, 'am_adam': 0.45}, manner={'am_adam': 0.5, 'am_santa': 0.5}, speed=1.05, ratio=0.96, flatten=0.05, formant=0.95, chain=dict(band=v.SPEAKER, noise=-40, drive=1.7, tail=0.11, cab=-36)),
    'Fire': dict(timbre={'am_eric': 0.6, 'am_echo': 0.4}, manner={'am_eric': 0.7, 'am_michael': 0.3}, speed=1.10, ratio=1.04, flatten=0.0, formant=1.01, chain=dict(band=DISPATCH, noise=-40, drive=1.7, tail=0.14, cab=-33)),
    'Pell': dict(timbre={'af_kore': 0.5, 'af_aoede': 0.3, 'bf_isabella': 0.2}, manner={'af_kore': 0.6, 'af_aoede': 0.4}, speed=1.00, ratio=0.90, flatten=0.22, formant=0.96, chain=dict(band=v.SPEAKER, noise=-39, drive=1.7, tail=0.09, cab=-35, flutter=0.05)),
    'Okafor': dict(timbre={'am_fenrir': 0.55, 'am_puck': 0.25, 'am_onyx': 0.20}, manner={'am_puck': 0.7, 'am_fenrir': 0.3}, speed=1.02, ratio=0.95, flatten=-0.12, formant=0.97, chain=dict(band=v.SPEAKER, noise=-39, drive=1.7, tail=0.09, cab=-33, flutter=0.06)),
    'Lindqvist': dict(timbre={'am_liam': 0.6, 'bm_lewis': 0.4}, manner={'am_liam': 0.5, 'am_michael': 0.5}, speed=0.94, ratio=0.90, flatten=0.30, formant=0.98, chain=dict(band=HANDHELD, noise=-38, drive=1.6, tail=0.09, cab=-34, flutter=0.08)),
}
# moments that are said differently: speed factor, pitch factor
MOOD = {
    'chaser.down.1': (1.10, 1.07), 'chaser.down.2': (1.03, 1.02), 'chaser.strong.1': (1.06, 1.03), 'chaser.near.1': (1.05, 1.03), 'chaser.near.2': (1.0, 1.05), 'chaser.strong.2': (1.04, 1.04), 'crew.shut.tornado': (1.12, 1.06),
    'crew.near.2': (1.05, 1.03), 'net.copy.tornado.1': (1.06, 1.03), 'net.copy.tornado.2': (1.05, 1.02), 'net.probe.fall.2': (1.05, 1.03), 'dispatch.trapped': (1.06, 1.03), 'fire.rolling': (1.05, 1.02), 'fire.stuck': (1.04, 1.02),
    'desk.do.confirmed.1': (0.97, 1.02), 'desk.do.confirmed.2': (0.97, 1.02), 'desk.what.confirmed': (0.96, 1.02), 'net.close.1': (0.96, 0.98), 'net.close.2': (0.96, 0.99), 'chaser.quiet.1': (0.96, 0.99), 'chaser.quiet.4': (0.95, 0.98), 'chaser.late.2': (0.98, 0.99),
}
HEAD_ONLY, TAIL_ONLY = 'dispatch.name.', 'dispatch.why.'


def table(path=SCRIPT):
    if not os.path.exists(path):
        return []
    s = open(path, encoding='utf-8').read(); return [(k, w, t.replace('\\"', '"').replace('\\\\', '\\')) for (k, w, t) in _LINE.findall(s)]


def clip_name(key):
    return 'voice_' + key.replace('.', '_')


def raw(key, who, text):
    """24 kHz speech before any radio, cached. Automated bulletins are spoken sentence by sentence, people in one breath group."""
    m = CAST[who]; sp, pt = MOOD.get(key, (1.0, 1.0)); parts = re.findall(r'[^.?!]+[.?!]+|[^.?!]+$', re.sub(r'(\d)\.(\d)', r'\1\2', text)) if who == 'Desk' else [text]; out = []
    for p in parts:
        p = p.strip()
        if not p:
            continue
        say = p if p[-1] in '.?!,' else p + ','; ps = v.phonemes(say); tag = repr((2, ps, m['timbre'], m['manner'], round(m['speed'] * sp, 4))); f = os.path.join(CACHE, hashlib.sha1(tag.encode()).hexdigest()[:20] + '.npy')
        if os.path.exists(f):
            x = np.load(f).astype(float)
        else:
            x = v.speak(ps, v.style(m['timbre'], m['manner']), m['speed'] * sp); os.makedirs(CACHE, exist_ok=True); np.save(f + '.%d.npy' % os.getpid(), x.astype(np.float32)); os.replace(f + '.%d.npy' % os.getpid(), f)
        x = c.sig.sosfiltfilt(c.sig.butter(2, 60 / (v.VR / 2), 'high', output='sos'), x); k = np.nonzero(np.abs(x) > 0.012 * np.max(np.abs(x)))[0]; x = x[max(0, k[0] - 240):k[-1] + 700]; w = min(400, len(x) // 4); x[-w:] *= np.linspace(1, 0, w)
        gap = (0.36 if p[-1] in '.?!' else 0.15 if p[-1] == ',' else 0.045) if who == 'Desk' else 0.05; out += [x, np.zeros(int(gap * v.VR))]
    return np.concatenate(out)


def line(key, who, text):
    m = CAST[who]; r = rng('voice', key); x = raw(key, who, text); pt = MOOD.get(key, (1.0, 1.0))[1]; x = v.reshape_voice(x, m['ratio'] * pt, m['flatten'], m['formant'], m.get('centre'))
    x = v.to48(x); chain = dict(m['chain']); wind = chain.pop('wind', 0.0)
    if wind:   # microphone out in the gusts on the bridge
        n = len(x); b = c.noise(c.good(n), curve([(40, 0), (120, 0), (400, -8), (1200, -18), (4000, -34)]), r)[:n] * np.clip(c.lfo(c.good(n), r, 0.6, 7, 0.2)[:n], 0, None); x = c.peak1(x) + wind * b
    if who == 'Desk':
        return bulletin(x, r, chain)
    return v.radio(x, r, dict(chain, open=not key.startswith(TAIL_ONLY), close=not key.startswith(HEAD_ONLY)))


def bulletin(x, r, k):
    """The desk is a continuous broadcast: steady level, clean narrow band, a trace of vocoder grain. No carrier noise in the file, the game runs a quiet bed under it."""
    n = len(x); x = c.peak1(c.highpass(x, 170, 2)); x = v.compress(x, -28, 4.0, 0.003, 0.10); f = 24 * 1000 / 256.0   # frame rate of the speech coder
    hold = np.exp(0.05 * np.repeat(r.standard_normal(int(n / SR * f) + 2), int(SR / f) + 1)[:n]); y = c.peak1(x * hold); y = c.warm(y, k['drive'], 0.05); return c.fade(c.shape_t(y, k['band'], 0.0)[:n], 0.003, 0.004)


for (_key, _who, _text) in table():
    if _who not in CAST:
        continue
    _w = {'Desk': 'WeatherRadio', 'Net': 'CoOpNet', 'Pell': 'ChaserNet', 'Okafor': 'ChaserNet', 'Lindqvist': 'ChaserNet'}.get(_who, 'CountyDispatch')
    add(clip_name(_key), (lambda k=_key, w=_who, t=_text: line(k, w, t)), 'Radio', 'voice', 70, 1.0, lufs=-16.0, quality=0.42, rate=24000, priority=7, key=_key, voice=_who, channel=_w, text=_text, part=bool(_who == 'Desk' or _key.startswith((HEAD_ONLY, TAIL_ONLY))))
