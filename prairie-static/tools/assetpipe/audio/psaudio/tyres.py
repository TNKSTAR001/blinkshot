"""All-terrain tyres on every surface in the district. The tread is a real pitch sequence (three block lengths, 72 blocks), so it growls instead of whistling;
loose ground is thousands of separate stones, clods or slaps whose number follows road speed. A loop holds whole wheel turns."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .lib import add
from .rain import bubble, far_rain
from .wind import flow

ROLL = 2 * np.pi * 0.40
SEQ = None


def _turns(kmh, sec):
    v = kmh / 3.6; k = max(3, round(v / ROLL * sec)); return v, int(round(k * ROLL / v * SR)), k


def tread(n, turns, r, rows=5, offset=0.0, soften=0.0012):
    """Block edges meeting the road: one pulse per block per rib. The same random-looking sequence every turn, as on a real tyre."""
    q = rng('tread'); L = q.choice([0.84, 1.0, 1.19], 72, p=[0.3, 0.42, 0.28]); e = np.concatenate([[0], np.cumsum(L)[:-1]]) / L.sum(); x = np.zeros(n); per = n / turns; w = c.force(soften)
    for row in range(rows):
        a = 1.0 if row in (0, rows - 1) else 0.55; t = ((e + row * 0.37 + offset) % 1.0)[None, :] * per + np.arange(turns)[:, None] * per; g = a * (1 + 0.25 * q.standard_normal(72))[None, :] * np.ones((turns, 1)); x += ck.scatter(n, 1, [w], t.ravel() % n, np.zeros(t.size), np.ones(t.size), g.ravel(), g.ravel(), True)
    return x


def tyre_body(x, v):
    """Belt, sidewall and air column of the tyre, and the horn between tread and road that favours 700 to 1100 Hz."""
    return c.filt(x, curve([(25, -16), (55, -4), (85, 0), (130, -2), (196, 3), (240, -3), (420, -4), (700, 0), (950, 1), (1300, -3), (2500, -12), (5000, -22), (12000, -38)]))


def rumble(n, r, lo=1.0):
    return c.noise(n, curve([(22, -8), (38, 0), (75, 1), (120, -2), (190, -4), (330, -9), (700, -18), (1600, -32)]), r) * np.exp(0.10 * lfo(n, r, 0.5, 6))


def texture(n, r, v, peak=900.0, bright=0.0):
    f0 = peak * (0.75 + 0.25 * v / 28.0); return c.noise(n, lambda f: curve([(120, -26), (300, -12), (550, -3), (900, 0), (1300, -2), (2200, -8), (4000, -15 + bright), (8000, -25 + bright), (15000, -38 + bright)])(f * 900.0 / f0), r) * np.exp(0.05 * lfo(n, r, 2, 18))


def joints(n, v, spacing, r, make, wheelbase=3.65):
    """Both axles over evenly spaced seams."""
    x = np.zeros(n); k = max(1, round(n / SR * v / spacing)); per = n / SR / k; G = [make() for _ in range(4)]
    for i in range(k):
        a = r.uniform(0.75, 1.1); c.add_wrap(x, G[int(r.integers(4))], i * per + r.uniform(-0.004, 0.004), a); c.add_wrap(x, G[int(r.integers(4))], i * per + wheelbase / v, a * 0.85)
    return x


def asphalt(name, kmh, wet):
    r = rng(name); v, n, k = _turns(kmh, 5.0); u = v / 29.0; tr = sum(tread(n, k, r, 5, o) for o in (0.0, 0.31, 0.58, 0.83)); x = c.unit(tyre_body(tr * (1 + 0.10 * lfo(n, r, 1, 9)), v)) * (0.55 if not wet else 0.30); x += (0.62 + 0.25 * u) * c.unit(texture(n, r, v)); x += (0.55 - 0.15 * u) * c.unit(rumble(n, r))
    g = [c.unit(mat.strike(mat.stone(r, r.uniform(0.004, 0.011)), 0.0001)) for _ in range(20)]; t = c.poisson_times(3.0 + 14 * u, n, r); x += c.scatter(n, g, t, r, r.pareto(2.2, len(t)).clip(0, 5) * 0.05 + 0.02, 0, (0.8, 1.2))
    x += 0.10 * c.unit(joints(n, v, 9.0, r, lambda: mat.strike(mat.earth(r, 74, 0.14), 0.004)))   # tar seams
    if wet:   # water squeezed from the grooves and thrown off again
        pump = np.clip(c.filt(np.abs(tr), curve([(0.1, 0), (400, 0), (1600, -20)])), 0, None); pump = 0.6 + 0.6 * pump / (np.mean(pump) + 1e-9); h = c.noise(n, curve([(300, -30), (800, -13), (1600, -3), (3000, 0), (6000, -1), (10000, -6), (16000, -17)]), r) * pump * np.exp(0.12 * lfo(n, r, 0.5, 9)); x = 0.75 * x + (0.75 + 0.75 * u) * c.unit(h); d = [bubble(r, np.exp(r.uniform(np.log(700), np.log(4200))), r.uniform(0.006, 0.02), 0.6) for _ in range(40)]; t = c.poisson_times(260 + 700 * u, n, r); x += 0.18 * c.unit(c.scatter(n, d, t, r, r.pareto(2.4, len(t)).clip(0, 5) + 0.1, 0, (0.7, 1.4)))
    return x


def loose(name, kmh, kind):
    """Gravel and dry dirt: stones shearing under the block, being thrown at the arches, and the ground thudding underneath."""
    r = rng(name); v, n, k = _turns(kmh, 5.0); u = v / 25.0; hard = kind == 'gravel'; G = []
    for _ in range(90):   # stones grinding on stones: short packets of clicks
        d = r.uniform(0.004, 0.03); m = c.secs(d + 0.02); y = np.zeros(m)
        for _ in range(int(r.integers(1, 7 if hard else 3))):
            s = mat.stone(r, np.exp(r.uniform(np.log(0.008 if hard else 0.006), np.log(0.034 if hard else 0.014))), 0.03); c.add(y, s / np.max(np.abs(s)), r.uniform(0, d), r.uniform(0.3, 1))
        G.append(c.unit(c.lowpass(y, 9000 if hard else 3800, 1)))
    lam = (330 if hard else 90) * (0.25 + u) * np.exp(0.35 * lfo(n, r, 1.5, 14, 0.2)); t = c.poisson_times(lam, n, r); cr = c.unit(c.scatter(n, G, t, r, r.pareto(2.0, len(t)).clip(0, 7) + 0.15, 0, (0.65, 1.4)))
    grind = c.unit(c.noise(n, curve([(90, -18), (200, -6), (420, 0), (900, 0), (1800, -4), (3600, -9), (8000, -18), (15000, -30)] if hard else [(60, -10), (130, -1), (260, 0), (550, -4), (1200, -11), (3000, -21), (8000, -36)]), r)) * np.exp(0.35 * c.unit(c.noise(n, curve([(6, -20), (14, 0), (45, 0), (90, -20)]), r))); rb = c.unit(rumble(n, r)) * np.exp(0.25 * lfo(n, r, 2, 11)); x = (0.72 if hard else 0.24) * cr + (0.52 if hard else 0.62) * c.unit(grind) + (0.50 if hard else 0.80) * rb
    P = [c.unit(mat.strike(mat.panel(r, r.uniform(120, 240), (0.12, 0.03), 0.22, 0.9, 0.5), r.uniform(0.0001, 0.0004))) for _ in range(24)]; t = c.poisson_times((1.2 + 34 * u ** 2) * (1.0 if hard else 0.35), n, r); x += c.scatter(n, P, t, r, r.pareto(1.8, len(t)).clip(0, 5) * 0.12 + 0.03, 0, (0.8, 1.3))
    if u > 0.4:   # washboard
        x += 0.16 * c.unit(joints(n, v, 0.78 if hard else 1.1, r, lambda: mat.strike(mat.earth(r, 62, 0.12), 0.004)))
    return x


def mud(name, kmh):
    """Sticky clay: lugs pull free with small smacks, slabs hit the arches, everything low is slow and heavy."""
    r = rng(name); v, n, k = _turns(kmh, 5.0); u = v / 12.0; G = []
    for _ in range(70):
        d = r.uniform(0.006, 0.05); m = c.secs(d + 0.03); y = c.shape_t(r.standard_normal(m), curve([(80, -8), (220, 0), (700, 0), (1500, -6), (3500, -16), (9000, -32)]))[:m] * c.adsr(m, [(0, 0), (d * 0.25, 1), (d, 0), (1, 0)]); b = bubble(r, np.exp(r.uniform(np.log(140), np.log(900))), r.uniform(0.02, 0.07), r.uniform(-0.3, 1.2)); y[:min(m, len(b))] += 0.8 * np.max(np.abs(y)) * b[:m]; G.append(c.unit(y))
    lam = (34 + 60 * u) * np.exp(0.5 * lfo(n, r, 1, 9, 0.2)); t = c.poisson_times(lam, n, r); x = c.unit(c.scatter(n, G, t, r, r.pareto(1.9, len(t)).clip(0, 6) + 0.2, 0, (0.6, 1.4)))
    S = [c.unit(c.lowpass(mat.strike(mat.panel(r, r.uniform(80, 140), (0.14, 0.03), 0.25, 1, 0.3), 0.003) , 1100, 2)) for _ in range(12)]; t = c.poisson_times(2.0 + 11 * u, n, r); x += c.scatter(n, S, t, r, r.pareto(1.8, len(t)).clip(0, 4) * 0.25 + 0.08, 0, (0.7, 1.2))
    wet = c.unit(c.noise(n, curve([(200, -14), (500, 0), (1300, -2), (3000, -8), (7000, -18), (14000, -32)]), r)) * np.exp(0.4 * lfo(n, r, 1.5, 12, 0.1)); return x + (0.35 + 0.35 * u) * wet + 0.62 * c.unit(rumble(n, r)) * np.exp(0.3 * lfo(n, r, 1, 7))


def deck(name, kmh):
    """Steel truss bridge: plates and stringers answer the tyres with a hollow hum, floor-beam seams double-knock under the axles."""
    r = rng(name); v, n, k = _turns(kmh, 5.0); u = v / 25.0; tr = sum(tread(n, k, r, 5, o) for o in (0.0, 0.31, 0.58, 0.83)); base = 0.45 * c.unit(tyre_body(tr, v)) + 0.45 * c.unit(texture(n, r, v, 700)) + 0.55 * c.unit(rumble(n, r)); f = np.array([58, 87, 113, 149, 187, 236, 298, 377, 470, 612]); hum = c.unit(ck.resbank(np.concatenate([base, base]), f, 6.9 / (0.9 * (f / 58) ** -0.7), (f / 58) ** -0.35)[n:])
    def knock():
        y = mat.strike(mat.beam_steel(r, r.uniform(1.6, 2.6), 0.16, 0.45, 0.6), 0.0016); return c.unit(y) * 0.5 + 0.9 * c.unit(np.pad(mat.strike(mat.earth(r, 57, 0.3), 0.003), (0, len(y)))[:len(y)]) + 0.35 * c.unit(np.pad(mat.strike(mat.plank(r, 0.9, 0.09, hold=0.12, dur=0.3), 0.0012), (0, len(y)))[:len(y)])
    x = 0.7 * base + 0.75 * hum + 0.42 * c.unit(joints(n, v, 5.5, r, knock)); L = [c.unit(mat.strike(mat.beam_steel(r, r.uniform(0.25, 0.6), 0.02, 0.35, 0.4), 0.0003)) for _ in range(8)]; t = c.poisson_times(2 + 9 * u, n, r); return x + c.scatter(n, L, t, r, r.uniform(0.02, 0.09, len(t)), 0, (0.8, 1.2))


V = 'Vehicle'
SP = {'slow': 20, 'mid': 55, 'fast': 105}
for _i, (_k, _s) in enumerate(SP.items()):
    add('tyre_asphalt_dry_' + _k, (lambda k=_k, s=_s: asphalt('tyre_asphalt_dry_' + k, s, False)), V, 'tyre', (52, 64, 74)[_i], 3, loop=True, quality=0.40, kmh=_s, surface='Asphalt Concrete')
    add('tyre_asphalt_wet_' + _k, (lambda k=_k, s=_s: asphalt('tyre_asphalt_wet_' + k, s, True)), V, 'tyre', (56, 68, 79)[_i], 3, loop=True, quality=0.40, kmh=_s, surface='Asphalt Concrete, wet')
for _i, (_k, _s) in enumerate({'slow': 15, 'mid': 45, 'fast': 85}.items()):
    add('tyre_gravel_' + _k, (lambda k=_k, s=_s: loose('tyre_gravel_' + k, s, 'gravel')), V, 'tyre', (60, 74, 84)[_i], 3, loop=True, quality=0.44, kmh=_s, surface='Gravel Rock')
    add('tyre_dirt_' + _k, (lambda k=_k, s=_s: loose('tyre_dirt_' + k, s, 'dirt')), V, 'tyre', (54, 68, 78)[_i], 3, loop=True, quality=0.40, kmh=_s, surface='Dirt Stubble Grass Wheat')
    add('tyre_bridge_' + _k, (lambda k=_k, s=_s: deck('tyre_bridge_' + k, s)), V, 'tyre', (62, 74, 83)[_i], 3, loop=True, quality=0.42, kmh=_s, surface='BridgeDeck Metal WoodFloor')
for _i, (_k, _s) in enumerate({'slow': 8, 'mid': 24, 'fast': 45}.items()):
    add('tyre_mud_' + _k, (lambda k=_k, s=_s: mud('tyre_mud_' + k, s)), V, 'tyre', (56, 68, 77)[_i], 3, loop=True, quality=0.42, kmh=_s, surface='Mud Clay when wet')


def _spray():
    r = rng('tyre_spray'); n = c.secs(6.0); x = c.unit(flow(n, r, np.exp(0.12 * lfo(n, r, 0.4, 5)), curve([(80, -20), (180, -8), (400, -3), (900, 0), (2200, 0), (5000, -3), (9000, -9), (16000, -22)]), 2, 0.4, 0.4, 1)); P = [c.unit(c.lowpass(mat.strike(mat.panel(r, r.uniform(90, 170), (0.08, 0.02), 0.15, 1, 0.4), 0.0008), 2200, 1)) for _ in range(30)]
    t = c.poisson_times(260 * np.exp(0.4 * lfo(n, r, 1, 8)), n, r); return x + 0.42 * c.unit(c.scatter(n, P, t, r, r.pareto(2.0, len(t)).clip(0, 6) + 0.1, 0, (0.7, 1.5)))


def _hydro():
    """Riding on water: tread noise is gone, only sheets of water tearing under the floor."""
    r = rng('tyre_hydroplane'); n = c.secs(5.0); x = c.unit(flow(n, r, np.exp(0.10 * lfo(n, r, 0.4, 6)), curve([(40, -8), (90, 0), (200, 0), (450, -4), (1000, -6), (2500, -5), (6000, -9), (14000, -24)]), 2, 0.4, 0.45, 1)); b = [bubble(r, np.exp(r.uniform(np.log(160), np.log(900))), r.uniform(0.02, 0.06), 0.8) for _ in range(40)]; t = c.poisson_times(220, n, r); return x + 0.35 * c.unit(c.scatter(n, b, t, r, r.pareto(2.0, len(t)).clip(0, 5) + 0.1, 0, (0.6, 1.5)))


add('tyre_spray', _spray, V, 'tyre', 78, 4, loop=True, quality=0.40)
add('tyre_hydroplane', _hydro, V, 'tyre', 80, 3, loop=True, quality=0.40)


def squeal(n, r, f0, wrap, rough=0.35, am=None):
    """Rubber sticking and letting go many hundred times a second; two or three tyres never quite agree."""
    x = np.zeros(n); m = n if wrap else c.good(n)
    for (d, a) in ((1.0, 1.0), (1.047, 0.7), (0.932, 0.5)):
        f = f0 * d * np.exp(0.030 * lfo(m, r, 1.0, 9)[:n] + 0.012 * lfo(m, r, 20, 90, 0.1)[:n]); ph = np.cumsum(f) / SR
        if wrap:
            ph *= round(ph[-1]) / ph[-1]
        s = sum(np.sin(2 * np.pi * h * ph + 0.7 * h) * h ** -1.3 for h in range(1, 9)); x += a * s * np.clip(0.75 + 0.5 * lfo(m, r, 1, 12, 0.2)[:n], 0, 2)
    nz = c.unit(c.noise(m, curve([(300, -16), (700, -2), (1500, 0), (3200, -5), (7000, -16), (14000, -32)]), r)[:n]) * np.exp(0.4 * lfo(m, r, 6, 40, 0.1)[:n]); return c.unit(c.filt(x, curve([(300, -12), (700, 0), (1800, 2), (3200, -2), (6000, -14), (12000, -30)]), wrap)) + rough * 1.6 * nz


def _skid_loop(kind):
    r = rng('tyre_skid', kind); n = c.secs(4.0)
    if kind == 'asphalt':
        return squeal(n, r, 760, True, 0.42) + 0.35 * c.unit(rumble(n, r))
    if kind == 'wet':
        return c.unit(c.noise(n, curve([(150, -14), (400, -4), (900, 0), (2200, 0), (5000, -3), (10000, -10), (16000, -22)]), r)) * np.exp(0.25 * lfo(n, r, 2, 20, 0.1)) + 0.10 * squeal(n, r, 540, True, 0.2)
    x = loose('tyre_skid_gravel', 40, 'gravel')[:n]; k = len(x); q = c.unit(c.noise(k, curve([(120, -12), (300, 0), (1000, 0), (2600, -4), (6000, -11), (14000, -26)]), r)) * np.exp(0.45 * lfo(k, r, 4, 26, 0.1)); return c.unit(x) + 0.9 * q


def _spin():
    r = rng('tyre_spin_mud'); x = mud('tyre_spin_mud', 38); n = len(x); q = c.unit(c.noise(n, curve([(120, -10), (300, 0), (900, 0), (2200, -6), (6000, -18)]), r)) * np.exp(0.5 * lfo(n, r, 5, 30, 0.1)); return c.unit(x) + 0.7 * q


def _flat():
    """A dead tyre folding under the rim once a turn."""
    r = rng('tyre_flat'); v, n, k = _turns(35, 5.0); x = 0.4 * c.unit(rumble(n, r)) + 0.35 * c.unit(texture(n, r, v, 500)); per = n / SR / k
    for i in range(k):
        for (at, g, f) in ((0.0, 1.0, 62), (0.16, 0.45, 88), (0.33, 0.30, 74)):
            y = mat.strike(mat.earth(r, f, 0.22), 0.004); s = c.burst(0.06, 250, 3200, 0.014, r, 0.002); c.add_wrap(x, y, (i + at) * per, 1.7 * g * r.uniform(0.8, 1.1)); c.add_wrap(x, s, (i + at) * per + 0.004, 0.22 * g)
    return x


add('tyre_skid_asphalt', lambda: _skid_loop('asphalt'), V, 'tyre', 90, 5, loop=True, quality=0.42)
add('tyre_skid_wet', lambda: _skid_loop('wet'), V, 'tyre', 80, 4, loop=True, quality=0.42)
add('tyre_skid_loose', lambda: _skid_loop('loose'), V, 'tyre', 84, 4, loop=True, quality=0.42)
add('tyre_spin_mud', _spin, V, 'tyre', 80, 4, loop=True, quality=0.42)
add('tyre_flat', _flat, V, 'tyre', 80, 4, loop=True, quality=0.40)


def _chirp(i):
    r = rng('tyre_chirp', i); n = c.secs(r.uniform(0.20, 0.42)); t = np.arange(n) / SR; e = c.adsr(n, [(0, 0), (0.012, 1), (n / SR * 0.5, 0.7), (n / SR, 0)]); y = squeal(n, r, r.uniform(820, 1080), False, 0.4) * e; return mat.outdoors(y, r, 0.08, 0.02, 0.3)


for _i in range(3):
    add('tyre_chirp_%02d' % (_i + 1), (lambda i=_i: _chirp(i)), V, 'tyre', 84, 4, family='tyre_chirp')


def _burst():
    r = rng('tyre_burst'); n = c.secs(1.4); t = np.arange(n) / SR; x = np.zeros(n); x += ck.nwaves(n, [0.004 * SR], [0.0042 * SR], [1.0], [1.2]) * 1.5; b = c.shape_t(r.standard_normal(n), curve([(60, 0), (250, 0), (900, -3), (3000, -8), (9000, -18)]))[:n]; x += 0.9 * c.unit(b) * np.exp(-t / 0.045) * (1 - np.exp(-t / 0.001)) * 0.4; h = c.bandpass(r.standard_normal(n), 900, 9000, 1); x += 0.16 * c.unit(h) * c.adsr(n, [(0, 0), (0.03, 1), (0.5, 0.35), (1.4, 0)])
    for k in range(4):
        c.add(x, mat.strike(mat.earth(r, 66, 0.2), 0.004), 0.16 + k * 0.23, 0.35 * 0.8 ** k)
    return mat.outdoors(c.warm(x, 1.5), r, 0.16, 0.05, 0.9)


add('tyre_burst', _burst, V, 'tyre', 112, 8, priority=6)
