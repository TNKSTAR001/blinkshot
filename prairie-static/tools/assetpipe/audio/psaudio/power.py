"""Electricity: arcs that relight 120 times a second, iron that hums at twice the mains, a relay-site generator, a tired neon sign, the dryer at the elevator."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .found import pitch, rec
from .lib import add

E = 'Effects'


def arc(n, r, wrap=False, strength=None, gap=0.35):
    """A power-line arc: every half cycle the gap breaks down with a snap, burns, and dies at the zero crossing. Heating pushes the air at 120 Hz."""
    per = SR / 120.0; k = int(np.ceil(n / per)); x = np.zeros(n); s = np.ones(n) if strength is None else strength; m = int(per); u = np.arange(m) / m; nz = r.standard_normal(n + m); hot = c.bandpass(nz, 700, 12000, 1); low = np.zeros(n)
    fire = np.clip(gap + 0.13 * r.standard_normal(k), 0.05, 0.8); live = np.clip(1 + 0.45 * r.standard_normal(k), 0, 2.5) * (r.random(k) > 0.06)
    for i in range(k):
        a = int(i * per); g = live[i] * s[min(a, n - 1)]
        if g <= 0:
            continue
        on = u > fire[i]; e = on * np.sin(np.pi * u) ** 0.7; att = np.exp(-np.maximum(u - fire[i], 0) * per / (0.00035 * SR)) * on; b = min(m, n - a); x[a:a + b] += g * (e * (0.55 + 2.2 * att) * hot[a:a + m] * 0.5)[:b]; low[a:a + b] += g * (e ** 2)[:b]
    low = c.filt(low, curve([(60, -20), (110, 0), (400, 0), (1500, -6), (5000, -16)]), wrap); return c.unit(x) * 0.7 + 0.8 * c.unit(low)


def _arc_loop():
    r = rng('power_arc_loop'); n = c.secs(5.0); s = np.clip(1 + 0.6 * lfo(n, r, 0.8, 12, 0.2), 0.05, 2.2); x = arc(n, r, True, s); t = c.poisson_times(26, n, r); G = [c.burst(0.03, 1200, 16000, r.uniform(0.0006, 0.004), r) for _ in range(12)]; return c.warm(x + 0.6 * c.scatter(n, G, t, r, r.pareto(1.8, len(t)).clip(0, 4) * 0.5 + 0.2, 0, (0.7, 1.4)), 0.5)


add('power_arc_loop', _arc_loop, E, 'power', 104, 10, loop=True, quality=0.46, priority=6)


def _arc_shot(i, r):
    d = (0.45, 0.9, 1.5, 2.2)[i]; n = c.secs(d); t = np.arange(n) / SR; s = c.adsr(n, [(0, 1.6), (0.05, 1), (d * 0.8, 0.8), (d, 0)]) * np.clip(1 + 0.5 * lfo(c.good(n), r, 2, 20, 0.2)[:n], 0.05, 2); x = arc(n, r, False, s); y = np.zeros(n + c.secs(0.8)); y[:n] = x * 0.55; p = ck.nwaves(c.secs(0.2), [0.001 * SR], [0.0016 * SR], [1.0], [0.7]); c.add(y, c.warm(p + 0.5 * c.burst(0.2, 300, 15000, 0.012, r), 1.5) * 2.0, 0.0)
    if i >= 2:
        c.add(y, p * 1.5 + 0.7 * c.burst(0.2, 300, 12000, 0.02, r), d * 0.97)
    G = [c.burst(0.012, 2500, 16000, 0.0008, r) for _ in range(10)]; k = d * 0.6 + r.gamma(2, 0.18, 40); sp = c.scatter(len(y), G, k * SR, r, r.pareto(1.8, 40).clip(0, 5) * 0.05 + 0.015, 0, (0.7, 1.4), False); return mat.outdoors(c.warm(y, 0.8) + sp, r, 0.16, 0.05, 0.8)


for _i in range(4):
    add('power_arc_%02d' % (_i + 1), (lambda i=_i: _arc_shot(i, rng('power_arc', i))), E, 'power', 108, 12, family='power_arc', caption='Electrical arc', priority=6)


def _hum():
    r = rng('transformer_hum'); n = c.secs(8.0); t = np.arange(n) / SR; x = sum(a * np.sin(2 * np.pi * (120 * k) * t + r.uniform(0, 6.28)) * (1 + 0.10 * lfo(n, r, 0.12, 0.8)) for k, a in ((1, 1.0), (2, 0.75), (3, 0.42), (4, 0.36), (5, 0.20), (6, 0.16), (7, 0.08), (8, 0.09), (10, 0.05), (12, 0.04))); return c.unit(x) + 0.06 * c.unit(c.noise(n, curve([(100, -10), (400, 0), (1200, -6), (4000, -20)]), r))


add('transformer_hum', _hum, E, 'power', 52, 3, loop=True, quality=0.36)


def _blow(i):
    """Pole transformer failing: fault bang, the fuse a moment later, oil and sparks falling."""
    r = rng('transformer_blow', i); n = c.secs(3.4); t = np.arange(n) / SR; x = np.zeros(n); T = 0.0075; x += ck.nwaves(n, [0.004 * SR, 0.011 * SR], [T * SR, T * 1.6 * SR], [1.0, 0.45], [1.0, 2.0]) * 1.3; body = c.shape_t(r.standard_normal(n), curve([(35, 0), (110, 0), (400, -4), (1500, -10), (6000, -20)]))[:n]; x += 0.8 * c.unit(body) * np.exp(-t / 0.13) * 0.5; m = c.secs(0.34); x[c.secs(0.02):c.secs(0.02) + m] += 0.55 * arc(m, r) * c.adsr(m, [(0, 0.6), (0.2, 1), (0.34, 0)]); c.add(x, ck.nwaves(c.secs(0.1), [0.001 * SR], [0.0022 * SR], [1.0], [0.8]) + 0.4 * c.burst(0.1, 500, 12000, 0.012, r), 0.38, 0.9)
    f = c.unit(c.bandpass(r.standard_normal(n), 1500, 11000, 1)) * c.adsr(n, [(0, 0), (0.45, 0.10), (1.2, 0.07), (3.2, 0)]); G = [c.burst(0.015, 2000, 16000, 0.001, r) for _ in range(10)]; k = 0.3 + r.gamma(2.2, 0.35, 90); x += f + c.scatter(n, G, k * SR, r, r.pareto(1.8, 90).clip(0, 5) * 0.06 + 0.01, 0, (0.7, 1.4), False); c.add(x, mat.strike(mat.sheet(r, 0.8, 0.002, (0.8, 0.2), 1.0, 130, 0.6), 0.0004), 0.0, 0.28); return mat.outdoors(c.warm(x, 1.8), r, 0.26, 0.08, 1.5)


for _i in range(2):
    add('transformer_blow_%02d' % (_i + 1), (lambda i=_i: _blow(i)), E, 'power', 118, 25, family='transformer_blow', caption='A transformer blows', priority=8)


def _clunk(i):
    r = rng('breaker', i); x = np.zeros(c.secs(0.9)); c.add(x, mat.strike(mat.sheet(r, 1.0, 0.003, (0.5, 0.12), 0.7, 140, 0.6), 0.0008), 0.0, 0.7); c.add(x, mat.strike(mat.earth(r, 74, 0.2), 0.002), 0.0, 0.8); c.add(x, pitch(rec('wyzowl/mechanical/mechanical-switch-heavy'), 0.55), 0.0, 0.8); c.add(x, pitch(rec('wyzowl/mechanical/mechanical-latch-heavy'), 0.7), 0.07 + 0.03 * i, 0.45); return mat.outdoors(x, r, 0.14, 0.05, 0.7)


for _i in range(2):
    add('breaker_clunk_%02d' % (_i + 1), (lambda i=_i: _clunk(i)), E, 'power', 80, 5, family='breaker_clunk')


def _supply(up):
    """A house losing or getting back its current: relays, the refrigerator, a lamp ballast."""
    r = rng('house_power', up); n = c.secs(1.8); t = np.arange(n) / SR; f = 60.0 * (1 - np.exp(-t / 0.35) if up else np.exp(-t / 0.55)); a = (1 - np.exp(-t / 0.3)) if up else np.exp(-t / 0.42); ph = 2 * np.pi * np.cumsum(f) / SR; m = sum(g * np.sin(k * ph + k) for k, g in ((1, 0.4), (2, 1), (4, 0.6), (6, 0.3), (8, 0.25))) * a; x = 0.22 * m + 0.12 * a * c.unit(c.bandpass(r.standard_normal(n), 150, 900)); c.add(x, pitch(rec('wyzowl/mechanical/mechanical-switch-heavy'), 0.7), 0.0, 0.9); c.add(x, mat.strike(mat.panel(r, 95, (0.14, 0.04), 0.25), 0.002), 0.35 if not up else 0.12, 0.35); x *= c.adsr(n, [(0, 1), (1.3 if up else 1.6, 1), (1.8, 0)]); return mat.room(x, r, 0.4, 0.3)


add('house_power_off', lambda: _supply(False), E, 'power', 58, 5)
add('house_power_on', lambda: _supply(True), E, 'power', 58, 5)


# ---------------------------------------------------------------- machines

def _gen(n, rpm, r, wrap, load=0.6):
    """Single-cylinder four-stroke generator: one bang every two turns through a tin silencer, flywheel, mains hum."""
    t = np.arange(n) / SR; cyc = np.cumsum(rpm / 120.0) / SR
    if wrap:
        cyc *= round(cyc[-1]) / cyc[-1]
    k = np.nonzero(np.diff(np.floor(np.concatenate([[-1e-9], cyc]))) > 0)[0]; x = np.zeros(n); p = np.exp(-np.arange(c.secs(0.02)) / SR / 0.0018) * (1 - np.exp(-np.arange(c.secs(0.02)) / SR / 0.0003))
    for q in k:
        (c.add_wrap if wrap else c.add)(x, p, q / SR, (0.8 + 0.12 * r.standard_normal()) * min(1.0, rpm[q] / 2600.0) ** 0.7)
    ex = c.filt(x, lambda f: curve([(20, -14), (40, -2), (90, 0), (260, 0), (500, -5), (1200, -10), (4000, -22), (12000, -44)])(f) * np.sqrt(sum(1 / (1 + (5 * (f / a - a / np.maximum(f, 1))) ** 2) for a in (88, 176, 310, 540, 820)) + 0.15), wrap); mech = np.zeros(n); G = [c.modal(0.02, np.array([1500, 2600, 4100]) * r.uniform(0.95, 1.05), 0.008, [1, 0.8, 0.5], r) for _ in range(8)]
    for q in k:
        for off in (0.21, 0.72):
            j = q / SR + off * 120.0 / rpm[q]; (c.add_wrap if wrap else c.add)(mech, G[int(r.integers(8))], j, r.uniform(0.5, 1))
    ph = 2 * np.pi * np.cumsum(rpm / 60.0) / SR
    if wrap:
        ph *= round(ph[-1] / (2 * np.pi)) * 2 * np.pi / ph[-1]
    hum = np.sin(2 * ph) + 0.5 * np.sin(4 * ph) + 0.3 * np.sin(8 * ph); fan = c.noise(n if wrap else c.good(n), curve([(150, -10), (400, 0), (1200, -4), (4000, -16)]), r)[:n]; return c.unit(ex) + 0.22 * c.unit(mech) + 0.10 * hum * load + 0.16 * fan * (rpm / 3600.0) ** 2


def _generator(kind):
    r = rng('generator', kind)
    if kind == 'run':
        n = c.secs(4.0); return c.warm(c.unit(_gen(n, np.full(n, 3600.0) * 1.0, r, True)), 0.3)
    d = 3.2 if kind == 'start' else 1.9; n = c.secs(d); t = np.arange(n) / SR
    if kind == 'start':   # one failed pull, then it catches
        rpm = np.interp(t, [0, 0.10, 0.45, 0.80, 0.95, 1.05, 1.20, 1.45, 1.9, 2.5, d], [60, 700, 620, 60, 60, 760, 1500, 2700, 3350, 3650, 3600]); x = _gen(n, np.maximum(rpm, 40), r, False); g = np.interp(t, [0, 0.03, 0.5, 0.8, 0.95, 1.0, 1.2, 1.5, d], [0, 0.35, 0.25, 0, 0, 0.45, 0.8, 1, 1]); x *= g
        for at in (0.0, 0.93):
            m = c.secs(0.5); rp = c.bandpass(r.standard_normal(m), 500, 5000, 1) * c.adsr(m, [(0, 0), (0.05, 1), (0.28, 0.5), (0.5, 0)]) * (1 + 0.6 * np.sign(np.sin(2 * np.pi * np.cumsum(np.linspace(70, 24, m)) / SR))); c.add(x, rp, at, 0.45)
    else:
        rpm = np.interp(t, [0, 0.15, 1.1, 1.35, d], [3600, 3500, 500, 60, 40]); x = _gen(n, np.maximum(rpm, 40), r, False) * np.interp(t, [0, 0.12, 0.3, 1.2, 1.4, d], [1, 1, 0.55, 0.3, 0, 0]); c.add(x, pitch(rec('wyzowl/mechanical/mechanical-switch-heavy'), 0.8), 0.05, 0.8); c.add(x, mat.strike(mat.panel(r, 60, (0.2, 0.05), 0.4), 0.004), 1.34, 0.4)
    return mat.outdoors(c.warm(x, 0.7), r, 0.12, 0.04, 0.5)


add('generator_start', lambda: _generator('start'), E, 'machine', 82, 5, endsAtRpm=3600)
add('generator_run', lambda: _generator('run'), E, 'machine', 82, 5, loop=True, quality=0.42)
add('generator_stop', lambda: _generator('stop'), E, 'machine', 80, 5)


def _sign():
    r = rng('diner_sign_buzz'); n = c.secs(9.0); t = np.arange(n) / SR; ph = (t * 120.0) % 1.0; w = np.exp(-ph / 0.10) - 0.35 * np.exp(-((ph - 0.5) / 0.12) ** 2); fl = np.ones(n)
    for _ in range(9):
        a = r.uniform(0, 8.8); d = r.uniform(0.03, 0.22); fl[c.secs(a):c.secs(a + d)] *= r.uniform(0.05, 0.5)
    fl = c.lowpass(fl, 120, 1, True); x = c.filt(w * fl, curve([(100, -8), (240, 0), (900, 0), (2400, 2), (4200, -2), (9000, -14), (16000, -28)])); G = [c.burst(0.012, 2500, 14000, 0.0007, r) for _ in range(8)]; k = c.poisson_times(7, n, r); return c.unit(x) + 0.35 * c.scatter(n, G, k, r, r.pareto(2, len(k)).clip(0, 4) * 0.4 + 0.1, 0, (0.8, 1.3))


add('diner_sign_buzz', _sign, E, 'machine', 46, 2, loop=True, quality=0.40)


def _dryer():
    """Grain dryer at the elevator: an axial fan the height of a man, a gas burner behind it."""
    r = rng('grain_dryer_hum'); n = c.secs(10.0); t = np.arange(n) / SR; b = 7 * 1750 / 60.0; b = round(b * 10) / 10; am = 1 + 0.10 * lfo(n, r, 0.2, 2.5); x = sum(a * np.sin(2 * np.pi * round(b * k * 10) / 10 * t + r.uniform(0, 6)) for k, a in ((0.142857, 0.25), (1, 1.0), (2, 0.5), (3, 0.22), (4, 0.10))) * am; f = c.noise(n, curve([(30, -8), (70, 0), (200, 0), (600, -5), (1500, -12), (4000, -24), (10000, -42)]), r) * am; burn = c.noise(n, curve([(40, -4), (90, 0), (200, -3), (500, -14), (1500, -30)]), r) * np.exp(0.25 * lfo(n, r, 2, 14)); return 0.55 * c.unit(x) + c.unit(f) + 0.6 * burn


add('grain_dryer_hum', _dryer, E, 'machine', 76, 14, loop=True, quality=0.34)
