"""Interface: a field notebook and a dashboard, not a computer. Quiet mechanical ticks, pencil and paper, and one two-note chime of our own."""
import numpy as np

from . import core as c, mat
from .core import SR, curve, lfo, rng
from .field import cut, pk
from .found import pitch, rec
from .gear import layer
from .lib import add

I = 'Interface'
S, W, IX = 'earshot/', 'wyzowl/writing-and-drawing/', 'wyzowl/interface/'
SOFT = curve([(120, -14), (260, -3), (500, 0), (3500, 0), (7000, -6), (14000, -20)])


def tick(name, key, p=1.0, body=360.0, amount=0.35, hold=0.035):
    """A recorded click, shortened, with a small wooden body under it."""
    r = rng('ui', name); x = layer(0.16, (cut(pitch(rec(key), p), hold + 0.03, 0.03), 0.0, 0.9), (mat.strike(mat.plank(r, 0.16 * (360.0 / body) ** 0.5, 0.008, hold=0.03, dur=0.09), 0.0005), 0.0004, amount)); return c.shape_t(x, SOFT)


T = {'ui_tick': ('wyzowl/interface/click-tap-soft', 1.05, 480, 0.25, 40), 'ui_tick_soft': ('wyzowl/interface/click-hover-soft', 1.0, 520, 0.15, 34), 'ui_select': ('wyzowl/interface/click-button-soft', 0.92, 340, 0.45, 44), 'ui_confirm': ('wyzowl/interface/click-latch-soft', 0.88, 260, 0.6, 48), 'ui_back': ('wyzowl/interface/click-toggle-off-soft', 0.86, 280, 0.45, 43),
     'ui_toggle_on': ('wyzowl/interface/click-toggle-on-medium', 0.95, 380, 0.35, 45), 'ui_toggle_off': ('wyzowl/interface/click-toggle-off-medium', 0.90, 320, 0.35, 44), 'ui_slider': ('earshot/tick-wood', 1.15, 600, 0.12, 34), 'ui_map_tap': ('wyzowl/interface/click-tap-medium', 0.8, 240, 0.6, 42)}
for _n, (_k, _p, _b, _a, _s) in T.items():
    add(_n, (lambda n=_n, k=_k, p=_p, b=_b, a=_a: tick(n, k, p, b, a)), I, 'ui', _s, 0, lufs=-20.0, quality=0.34)


def _no():
    """Cannot do that: two dull knocks on a board."""
    r = rng('ui_denied'); y = mat.strike(mat.plank(r, 0.42, 0.018, hold=0.05, dur=0.14), 0.0022); return c.shape_t(layer(0.36, (y, 0.0, 1.0), (y, 0.12, 0.7)), curve([(80, -10), (200, 0), (900, 0), (2500, -10), (8000, -30)]))


add('ui_denied', _no, I, 'ui', 44, 0, lufs=-20.0, quality=0.34)


# ---------------------------------------------------------------- paper and pencil

def desk(x, r):
    return c.shape_t(mat.room(x, r, 0.22, 0.05), curve([(90, -16), (220, -4), (450, 0), (6000, 0), (10000, -5), (16000, -16)]))


def _write(i):
    """A few words in a notebook: separate strokes on paper laid over a clipboard."""
    r = rng('pencil_write', i); full = rec(S + 'pencil-write'); d = (0.9, 1.3, 0.7, 1.6)[i]; x = np.zeros(c.secs(d + 0.2)); t = 0.0
    while t < d:
        L = r.uniform(0.06, 0.19); n = c.secs(L); u = np.linspace(0, 1, n); s = c.shape_t(r.standard_normal(n), curve([(300, -16), (1200, -3), (3200, 0), (7000, -2), (13000, -12)]))[:n] * np.sin(np.pi * u ** 0.8) ** 0.7 * np.clip(1 + 0.6 * lfo(c.good(n), r, 40, 220, 0)[:n], 0, 2.5); c.add(x, pk(s), t, r.uniform(0.25, 0.7)); c.add(x, pk(mat.strike(mat.plank(r, 0.24, 0.004, hold=0.025, dur=0.06), 0.0006)), t, r.uniform(0.08, 0.22)); t += L + r.gamma(2.5, 0.024)
    j = c.secs(r.uniform(0.0, 3.0 - min(d, 1.6))); q = full[j:j + c.secs(d)] * np.sin(np.pi * np.linspace(0, 1, len(full[j:j + c.secs(d)]))) ** 0.3; c.add(x, pk(q), 0.0, 0.55); return desk(x, r)


for _i in range(4):
    add('pencil_write_%02d' % (_i + 1), (lambda i=_i: _write(i)), I, 'paper', 42, 0, lufs=-20.0, family='pencil_write', quality=0.36)
for _n, _k, _p, _d in (('pencil_check', W + 'writing-pencil-tick', 1.0, 0.4), ('pencil_circle', W + 'writing-pencil-draw', 0.95, 0.9), ('pencil_underline', W + 'writing-pencil-draw', 1.15, 0.45), ('pencil_strike', W + 'writing-scribble', 1.0, 0.8)):
    add(_n, (lambda k=_k, p=_p, d=_d, n=_n: desk(cut(pitch(rec(k), p), d, 0.08), rng(n))), I, 'paper', 42, 0, lufs=-20.0, quality=0.36)
for _i, (_k, _p) in enumerate(((S + 'page-turn', 0.95), ('mediacut/014-page-turn', 1.0), (S + 'paper-page', 0.92))):
    add('paper_turn_%02d' % (_i + 1), (lambda k=_k, p=_p, i=_i: desk(cut(pitch(rec(k), p), 1.0, 0.15), rng('pt', i))), I, 'paper', 44, 0, lufs=-20.0, family='paper_turn', quality=0.36)
add('map_unfold', lambda: desk(layer(1.7, (pitch(rec(S + 'paper-crumple'), 0.80), 0.0, 0.5), (rec(S + 'page-turn'), 0.25, 0.6), (pitch(rec(S + 'paper-page'), 0.8), 0.75, 0.7), (pitch(rec(S + 'paper-card'), 0.7), 1.15, 0.5)), rng('mu')), I, 'paper', 48, 0, lufs=-19.0, quality=0.36)
add('map_fold', lambda: desk(layer(1.2, (pitch(rec(S + 'paper-page'), 0.86), 0.0, 0.7), (pitch(rec(S + 'paper-card'), 0.75), 0.42, 0.6), (pitch(rec(S + 'paper-crumple'), 0.9)[:c.secs(0.4)] * np.linspace(1, 0, c.secs(0.4)), 0.5, 0.3)), rng('mf')), I, 'paper', 47, 0, lufs=-19.0, quality=0.36)
add('photo_print', lambda: desk(layer(0.8, (pitch(rec(S + 'slide-paper'), 0.9), 0.0, 0.7), (rec(S + 'paper-card'), 0.32, 0.6), (mat.strike(mat.plank(rng('pp'), 0.3, 0.01, hold=0.03, dur=0.08), 0.0012), 0.42, 0.3)), rng('pp2')), I, 'paper', 44, 0, lufs=-19.0, quality=0.36)
add('stamp', lambda: desk(layer(0.5, (rec('mediacut/029-stamp'), 0.0, 0.6), (mat.strike(mat.plank(rng('st'), 0.6, 0.02, hold=0.06, dur=0.2), 0.0018), 0.0, 0.8), (rec(S + 'paper-card'), 0.10, 0.2)), rng('st2')), I, 'paper', 54, 0, lufs=-18.0, quality=0.36)
add('ledger_tick', lambda: desk(layer(0.2, (cut(rec(S + 'typewriter-key'), 0.12, 0.05), 0.0, 0.6), (mat.strike(mat.panel(rng('lt'), 640, (0.03, 0.012), 0.08), 0.0003), 0.0, 0.3)), rng('lt2')), I, 'paper', 42, 0, lufs=-20.0, quality=0.34)


# ---------------------------------------------------------------- the chime

def bar(r, f, t60, dur):
    """A soft-struck wooden bar, overtones where a marimba has them, a knock of the mallet in front."""
    n = c.secs(dur); y = c.modal(dur, np.array([f, f * 3.98, f * 10.2]), [t60, t60 * 0.30, t60 * 0.10], [1.0, 0.30, 0.08], r, np.zeros(3)); k = c.bandpass(r.standard_normal(n), 300, 1400, 1) * np.exp(-np.arange(n) / SR / 0.006); return y * (1 - np.exp(-np.arange(n) / SR / 0.0018)) + 0.14 * c.peak1(k)


CHIME = (311.0, 233.0)   # two wooden notes falling a fourth, both far below and unlike any signalling tone; gone in a second


def chime(gain2=0.9):
    r = rng('chime'); x = np.zeros(c.secs(1.5)); c.add(x, bar(r, CHIME[0], 0.75, 1.0), 0.0, 1.0); c.add(x, bar(r, CHIME[1], 0.95, 1.2), 0.24, gain2); return mat.room(x, r, 0.5, 0.10)


add('chime_notice', chime, I, 'chime', 52, 0, lufs=-19.0, quality=0.40, caption=None, note='objective or message; never for danger')


def _radio_chime():
    """The same two bars played into the Weather Desk microphone, ahead of a bulletin flagged Tone."""
    from .gear import BAND
    return c.shape_t(c.warm(chime(0.95), 1.2), BAND, 0.02)


add('radio_chime', _radio_chime, 'Radio', 'chime', 62, 1, lufs=-18.0, rate=24000, quality=0.36, note='plays before a bulletin whose Tone flag is set')
