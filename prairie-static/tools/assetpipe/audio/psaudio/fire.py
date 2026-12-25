"""Fire is three sounds: turbulence that rumbles and flutters, gas that hisses, and wood that cracks as its water boils. Size changes the balance and the tempo."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .lib import add
from .rain import bubble
from .wind import flow

E = 'Effects'


def flame(name, sec, roar, hiss, rate, big, whump=0.0, struct=0.0):
    r = rng(name); n = c.secs(sec); lick = np.exp(0.42 * lfo(n, r, 0.5, 9, 0.25)); x = np.zeros((n, 2))
    lo = curve([(24, -8), (45, 0), (90, 0), (200, -2), (450, -8), (900, -16), (2500, -30)]) if big else curve([(60, -14), (130, -3), (260, 0), (520, -2), (1000, -9), (2500, -22)])
    for k in range(2):
        a = c.unit(c.noise(n, lo, r)) * np.roll(lick, int(k * 0.05 * SR)) * np.clip(1 + 0.35 * c.unit(c.noise(n, curve([(5, -20), (9, 0), (26, 0), (60, -20)]), r)), 0.1, 3); b = c.unit(c.noise(n, curve([(900, -20), (2200, -4), (4500, 0), (9000, -4), (16000, -16)]), r)) * np.exp(0.35 * lfo(n, r, 1, 14, 0.1)); x[:, k] = roar * a + hiss * b
    G = []   # crackle: steam bursting out of fibres, heard through the piece of wood it leaves
    for _ in range(70):
        q = r.random(); y = np.zeros(c.secs(0.09)); c.add(y, c.burst(0.04, 900, 15000, np.exp(r.uniform(np.log(0.0004), np.log(0.004))), r), 0.0, r.uniform(0.4, 1)); w = mat.plank(r, r.uniform(0.12, 0.5), 0.03, hold=0.03, dur=0.08, rough=0.0); c.add(y, mat.strike(w, 0.00015), 0.0, 0.7 * q); G.append(y / (np.max(np.abs(y)) + 1e-9))
    bursts = np.exp(0.9 * lfo(n, r, 0.3, 6, 0.2)); t = c.poisson_times(rate * bursts, n, r); x += 0.9 * c.scatter(n, G, t, r, np.minimum(r.pareto(1.45, len(t)) * 0.10 + 0.03, 1.8), 0.85, (0.7, 1.4))
    for (kk, gg) in ((whump, 1.0),):
        for _ in range(int(kk * sec)):
            d = r.uniform(0.25, 0.7); m = c.secs(d); y = c.lowpass(r.standard_normal(m), 260, 2) * np.sin(np.pi * np.arange(m) / m) ** 2; y = c.pan(c.unit(y) * r.uniform(0.4, 1.0) * roar * 1.2, r.uniform(-0.7, 0.7)); at = r.uniform(0, sec)
            for ch in range(2):
                c.add_wrap(x[:, ch], y[:, ch], at)
    for _ in range(int(struct * sec)):   # burning timber shifting
        y = mat.fracture(0.7, 0.1, r, [mat.plank(r, r.uniform(0.8, 2.0), 0.05, hold=0.12, dur=0.3) for _ in range(3)], 8, 30, 0.8); y = c.pan(y / np.max(np.abs(y)) * r.uniform(0.6, 1.4), r.uniform(-0.7, 0.7)); at = r.uniform(0, sec)
        for ch in range(2):
            c.add_wrap(x[:, ch], y[:, ch], at)
    return c.warm(x, 0.35, 0.05)


add('fire_small', lambda: flame('fire_small', 12.0, 0.35, 0.10, 26, False), E, 'fire', 62, 2.5, loop=True, quality=0.42, powerKW=60)
add('fire_large', lambda: flame('fire_large', 14.0, 0.95, 0.16, 60, True, 0.5, 0.0), E, 'fire', 84, 8, loop=True, quality=0.42, powerKW=2500)
add('fire_roof', lambda: flame('fire_roof', 16.0, 1.15, 0.20, 95, True, 0.9, 0.35), E, 'fire', 94, 14, loop=True, quality=0.42, powerKW=12000)
add('fire_field', lambda: flame('fire_field', 12.0, 0.40, 0.42, 210, False, 0.3), E, 'fire', 78, 8, loop=True, quality=0.42, note='wheat and stubble: many small dry cracks')


def _ignite(i):
    r = rng('fire_ignite', i); n = c.secs(1.5); t = np.arange(n) / SR; f = 150 + 900 * np.exp(-((t - 0.16) / 0.13) ** 2); x = ck.svf(r.standard_normal(n), f, 0.8, 'low'); x = c.unit(x) * c.adsr(n, [(0, 0), (0.14, 1), (0.35, 0.5), (1.5, 0)]) * np.clip(1 + 0.4 * lfo(c.good(n), r, 6, 24, 0.1)[:n], 0, 2); x += 0.8 * c.unit(c.bandpass(r.standard_normal(n), 35, 140)) * c.adsr(n, [(0, 0), (0.10, 1), (0.4, 0.3), (1.2, 0)]); return mat.outdoors(x, r, 0.12, 0.04, 0.6)


for _i in range(2):
    add('fire_ignite_%02d' % (_i + 1), (lambda i=_i: _ignite(i)), E, 'fire', 86, 6, family='fire_ignite', caption='Fire catches')


def _hose(kind):
    """High-pressure stream: tearing jet, and what it lands on."""
    r = rng('hose', kind); n = c.secs(7.0); u = np.exp(0.06 * lfo(n, r, 0.6, 9)); jet = flow(n, r, u, curve([(80, -22), (200, -12), (500, -4), (1200, 0), (3000, 0), (6500, -4), (12000, -12), (18000, -24)]), 2, 0.4, 0.26, 2, 0.02)
    if kind == 'stream':
        G = [bubble(r, np.exp(r.uniform(np.log(500), np.log(3800))), r.uniform(0.006, 0.03), 0.5) for _ in range(40)]; t = c.poisson_times(700, n, r); return c.unit(jet) + 0.25 * c.unit(c.scatter(n, G, t, r, r.pareto(2.2, len(t)).clip(0, 5) + 0.1, 0.8, (0.7, 1.4)))
    st = flow(n, r, np.exp(0.18 * lfo(n, r, 0.4, 7)), curve([(300, -26), (900, -10), (2500, 0), (6000, 0), (11000, -5), (17000, -16)]), 2, 0.4, 0.5, 2, 0.05); lo = flow(n, r, np.exp(0.2 * lfo(n, r, 0.5, 9)), curve([(40, -6), (100, 0), (300, 0), (800, -8), (2500, -22)]), 2, 0.5, 0.4, 2, 0.05); G = [c.burst(0.03, 800, 12000, r.uniform(0.001, 0.006), r) for _ in range(20)]; t = c.poisson_times(45, n, r); return 0.7 * c.unit(jet) + 0.75 * c.unit(st) + 0.4 * c.unit(lo) + 0.5 * c.scatter(n, G, t, r, r.pareto(2, len(t)).clip(0, 4) * 0.4 + 0.1, 0.8, (0.7, 1.3))


add('hose_spray', lambda: _hose('stream'), E, 'fire', 84, 4, loop=True, quality=0.40)
add('hose_on_fire', lambda: _hose('steam'), E, 'fire', 88, 8, loop=True, quality=0.40)


def _steam(i):
    r = rng('steam_hiss', i); n = c.secs(1.8); t = np.arange(n) / SR; x = c.unit(c.shape_t(r.standard_normal(n), curve([(500, -24), (1500, -6), (4000, 0), (9000, -2), (16000, -12)]))[:n]) * c.adsr(n, [(0, 0), (0.03, 1), (0.5, 0.45), (1.8, 0)]) * np.clip(1 + 0.4 * lfo(c.good(n), r, 4, 40, 0.1)[:n], 0, 2); return mat.outdoors(x, r, 0.08, 0.02, 0.3)


for _i in range(2):
    add('steam_hiss_%02d' % (_i + 1), (lambda i=_i: _steam(i)), E, 'fire', 76, 4, family='steam_hiss')
