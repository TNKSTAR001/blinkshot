"""Rain, hail, wipers and running water. Drops follow a real size distribution; each one is an impact on a surface with its own response, and the roar of a
downpour is simply very many of them. Nothing is filtered hiss except the far field."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .lib import add
from .wind import CAB, cab_modes, stalk_grains, flow, gust

W = 'Weather'


def drops(hits, slope, seconds, r, dmin):
    """Arrival times (samples) and impact strengths of the drops that can be told apart. Sizes follow the exponential law measured in rain (slope per mm);
    strength is momentum, and some land nearer than others."""
    D = np.linspace(dmin, 6.2, 400); v = 9.65 - 10.3 * np.exp(-0.6 * D); F = np.exp(-slope * D) * v; cdf = np.cumsum(F); k = r.poisson(hits * seconds); d = np.interp(r.random(k) * cdf[-1], cdf, D)
    return r.uniform(0, seconds * SR, k), (d ** 3 * (9.65 - 10.3 * np.exp(-0.6 * d))) / (27 * 8.0) * (0.55 + 0.9 * r.pareto(3.0, k).clip(0, 4))


def splat(r, tc, noise=0.4):
    """Force of a drop on something solid: a very short water-hammer peak, then the slower collapse."""
    n = c.secs(0.004); t = np.arange(n) / SR; y = np.exp(-t / tc) + 0.35 * np.exp(-t / (tc * 5)) * (1 - np.exp(-t / tc)); y *= 1 + noise * r.standard_normal(n); return y / np.sum(np.abs(y))


def cab_ir(r, ch=2):
    """The inside of the truck: close surfaces, soft trim, gone in under a tenth of a second."""
    n = c.secs(0.16); t = np.arange(n) / SR; out = np.zeros((n, ch))
    for k in range(ch):
        x = r.standard_normal(n) * (r.random(n) < 0.25) * 10 ** (-3 * t / 0.085); x = c.lowpass(x, 4200, 1) * (1 - np.exp(-t / 0.0015)); out[:, k] = x / np.sqrt(np.sum(x ** 2)); out[0, k] += 1.0
        for d in (0.0021, 0.0037, 0.0058, 0.0071):
            out[c.secs(d * r.uniform(0.9, 1.1)), k] += 0.35 * r.choice([-1, 1])
    return out


# ---------------------------------------------------------------- surfaces

def g_glass(r):
    """Laminated screen: a flat pat, the plastic layer kills any ring."""
    n = c.secs(0.10); t = np.arange(n) / SR; k = 40; f = np.exp(r.uniform(np.log(140), np.log(5200), k)); y = c.modal(0.10, f, np.clip(2.2 / (0.085 * f), 0.004, 0.06), (f / 500) ** -0.35 * r.uniform(0.2, 1, k), r); x = c.conv(y, splat(r, r.uniform(0.00005, 0.00014)))[:n]
    return c.shape_t(x, curve([(90, -30), (180, -14), (330, -4), (600, 0), (1300, 0), (2600, -1), (5000, -4), (10000, -11), (16000, -20)]))[:n]


def g_roof(r):
    """Cab roof skin under a headliner: a small tight drum."""
    k = 40; f = 105 * np.exp(r.uniform(0, np.log(36), k)); y = c.modal(0.20, f, np.clip(0.17 * (f / 100) ** -0.70, 0.008, 0.2), (f / 400) ** -0.10 * r.uniform(0.2, 1, k), r); x = c.conv(y, splat(r, r.uniform(0.00012, 0.0003)))[:len(y)]
    return c.shape_t(x, curve([(50, -32), (100, -16), (190, -5), (380, 0), (900, 0), (1700, -4), (3500, -9), (7000, -14), (14000, -24)]))[:len(y)]


def g_tin(r):
    """Bare corrugated roof: bright, dense, ringing on."""
    return c.shape_t(c.conv(mat.sheet(r, 1.2, 0.0005, (0.30, 0.07), 0.36, 240, 0.4, 0.45, 0.25, 0.06), splat(r, r.uniform(0.00005, 0.00014)))[:c.secs(0.36)], curve([(110, -26), (220, -9), (420, -1), (900, 0), (4000, 0), (8000, -3), (15000, -12)]))[:c.secs(0.36)]


def g_wood(r):
    y = mat.plank(r, r.uniform(0.35, 0.9), 0.02, eta=0.05, hold=0.055, dur=0.14, rough=0.12); return c.filt(c.conv(y, splat(r, r.uniform(0.0001, 0.0003)))[:len(y)], curve([(80, -22), (170, -8), (330, 0), (900, 0), (2500, -4), (6000, -11), (14000, -24)]), False)


def bubble(r, f, t60, rise=0.25):
    n = c.secs(min(0.12, t60 * 1.3)); t = np.arange(n) / SR; ff = f * (1 + rise * (1 - np.exp(-t / (t60 * 0.4)))); return np.sin(2 * np.pi * np.cumsum(ff) / SR) * np.exp(-6.9 * t / t60) * (1 - np.exp(-t / 0.0003))


def g_wet(r, deep=0.35):
    """A drop on wet blacktop or a puddle: a thin slap and often the note of the bubble it drags under."""
    y = np.zeros(c.secs(0.07)); c.add(y, c.burst(0.03, r.uniform(350, 1300), 12000, r.uniform(0.0008, 0.0035), r) * 0.42, 0.0)
    if r.random() < 0.45:
        f = np.exp(r.uniform(np.log(1500), np.log(9000))) if r.random() > deep else np.exp(r.uniform(np.log(420), np.log(1600))); b = bubble(r, f, 14.0 / f ** 0.8 * 1.6); c.add(y, b * r.uniform(0.08, 0.55), r.uniform(0.0005, 0.012))
    return y


def g_leaf(r):
    """Drop on a stem, leaf or dry head."""
    n = c.secs(0.035); f = np.exp(r.uniform(np.log(420), np.log(3600), 5)); y = c.modal(0.035, f, r.uniform(0.005, 0.016, 5), r.uniform(0.3, 1, 5), r); y = c.conv(y, splat(r, r.uniform(0.0002, 0.0007)))[:n]; return y / np.max(np.abs(y)) + 0.30 * c.burst(0.035, 700, 6000, 0.003, r)


def g_soil(r):
    y = np.zeros(c.secs(0.06)); c.add(y, c.burst(0.03, 180, 2600, r.uniform(0.002, 0.006), r) * 0.6); c.add(y, c.burst(0.012, 2500, 11000, 0.001, r) * 0.18); return y


def far_rain(n, r, bright=0.0, ch=2):
    """The rest of the field: every drop too small or too far to pick out."""
    x = c.unit(c.noise(n, curve([(60, -34), (150, -20), (400, -8), (900, -1), (2000, 0), (5000, -2 + bright), (9000, -6 + bright), (16000, -16)]), r, ch)); return x * np.stack([np.exp(0.10 * lfo(n, r, 0.08, 1.2)) for _ in range(ch)], -1)


# mm per hour, drops a second that can be told apart, size slope per mm, smallest of them in mm
RATES = {'light': (5, 34, 1.5, 1.9), 'medium': (28, 330, 1.75, 1.6), 'heavy': (115, 3000, 1.55, 1.5)}


def _rain(name, make, area, strength, wash, colour, inside, quality_far=0.0, count=110, extra=None):
    r = rng(name); sec = {'light': 14.0, 'medium': 12.0, 'heavy': 11.0}[strength]; n = c.secs(sec); mmh, hits, slope, dmin = RATES[strength]; G = [make(r) for _ in range(count)]; G = [g / np.sqrt(np.sum(g ** 2)) * np.exp(r.normal(0, 0.18)) for g in G]; t, a = drops(hits * area, slope, sec, r, dmin)
    slow = np.exp({'light': 0.22, 'medium': 0.14, 'heavy': 0.10}[strength] * lfo(n, r, 0.15, 2.0)); a = np.minimum(a, 16.0) * slow[np.minimum(t.astype(int), n - 1)]; x = c.scatter(n, G, t, r, a, 0.95, (0.84, 1.19)); x = c.unit(x)
    if strength != 'light':   # sheets of it arriving with the gusts
        x *= np.stack([np.exp(0.10 * lfo(n, r, 0.3, 3)) for _ in range(2)], -1)
    if wash:
        x = x + wash[strength] * c.filt(far_rain(n, r, quality_far), colour)
    if extra:
        x = x + extra(n, r, strength)
    if inside is not None:
        x = c.conv(x, inside(r), True)
    for key, eq in TRIM.items():
        if key in name:
            x = c.filt(x, eq, True)
    return c.warm(c.unit(x), 0.10, 0.0)


TRIM = {'wheat': curve([(50, -34), (120, -18), (260, -6), (520, 0), (9000, 0)]), 'wood': curve([(45, -26), (100, -10), (200, -2), (400, 0), (9000, 0)]), 'asphalt': curve([(100, 6), (250, 7), (500, 3), (900, 0), (3500, 0), (8000, -3), (15000, -8)])}


CABIN = curve([(60, -18), (130, -6), (300, 0), (900, 0), (2000, -4), (4500, -10), (9000, -18), (16000, -30)])
FLAT = curve([(100, 0), (10000, 0)])


def hall(t60, amount):
    def f(r):
        ir = c.ir_space(t60 * 1.2, t60, t60 * 0.6, r, 2, 0.003) * amount; ir[0] += 1.0; return ir
    return f


def gutters(level):
    """Water already on the ground: trickle and run-off under heavier rain."""
    def f(n, r, strength):
        if strength == 'light':
            return 0.0
        rate = 120 if strength == 'medium' else 420; G = [bubble(r, np.exp(r.uniform(np.log(300), np.log(2600))), r.uniform(0.01, 0.035), 0.5) for _ in range(60)]; t = c.poisson_times(rate, n, r); return level * c.unit(c.scatter(n, G, t, r, r.pareto(2.4, len(t)).clip(0, 5) + 0.2, 0.9, (0.7, 1.4)))
    return f


SURF = {
    'windshield': (g_glass, 0.9, {'light': 0.04, 'medium': 0.16, 'heavy': 0.34}, CABIN, cab_ir, None, (56, 66, 76), 'cab glass, heard inside'),
    'truck_roof': (g_roof, 1.0, {'light': 0.04, 'medium': 0.14, 'heavy': 0.30}, CABIN, cab_ir, None, (58, 70, 82), 'cab roof, heard inside'),
    'tin_roof': (g_tin, 1.3, {'light': 0.05, 'medium': 0.18, 'heavy': 0.34}, curve([(120, -14), (300, -4), (700, 0), (3500, 0), (9000, -6), (16000, -16)]), hall(1.1, 0.45), None, (62, 76, 90), 'barn, shed or diner canopy'),
    'wood': (g_wood, 1.0, {'light': 0.08, 'medium': 0.32, 'heavy': 0.60}, curve([(80, -14), (250, -3), (600, 0), (1500, -1), (5000, -7), (14000, -20)]), hall(0.45, 0.35), None, (50, 62, 74), 'porch, house roof from inside'),
    'asphalt': (g_wet, 1.4, {'light': 0.18, 'medium': 0.55, 'heavy': 0.95}, FLAT, None, gutters(0.16), (48, 60, 72), 'road and yard'),
    'wheat': (g_leaf, 1.6, {'light': 0.20, 'medium': 0.55, 'heavy': 0.90}, curve([(100, -8), (500, -1), (1300, 0), (3000, -3), (7000, -8), (15000, -20)]), None, None, (47, 60, 72), 'crop and grass'),
    'open': (g_soil, 1.5, {'light': 0.35, 'medium': 0.85, 'heavy': 1.35}, curve([(100, 3), (600, 1), (2500, 0), (7000, -3), (15000, -12)]), None, gutters(0.16), (45, 58, 72), 'standing outdoors'),
}
for _s, (_g, _a, _w, _col, _in, _ex, _spl, _where) in SURF.items():
    for _i, _k in enumerate(('light', 'medium', 'heavy')):
        _n = 'rain_%s_%s' % (_s, _k)
        add(_n, (lambda nm=_n, g=_g, a=_a, k=_k, w=_w, col=_col, i=_in, ex=_ex: _rain(nm, g, a, k, w, col, i, 0.0, 110, ex)), W, 'rain', _spl[_i], 0, loop=True, quality=0.38, surface=_s, rateMmPerHour=RATES[_k][0], heard=_where)


# ---------------------------------------------------------------- hail

def stone_hit(r, kind, size):
    """One hailstone, size in mm. Heavier stones: longer contact, more low end, more bounce."""
    m = (size / 20.0) ** 3
    if kind == 'metal':
        y = mat.panel(r, r.uniform(66, 120) * (20 / size) ** 0.2, (0.30, 0.06), 0.55, 0.85, 0.35); y = mat.strike(y, 0.00010 * (size / 10) ** 0.9); y += 0.10 * c.conv(mat.sheet(r, 0.9, 0.0008, (0.5, 0.14), len(y) / SR, 90, 0.4), c.force(0.0001))[:len(y)] * 0.6
    elif kind == 'glass':
        n = 0.16; f = np.exp(r.uniform(np.log(170), np.log(7800), 46)); y = c.modal(n, f, np.clip(2.2 / (0.045 * f), 0.004, 0.10), (f / 700) ** -0.15 * r.uniform(0.2, 1, 46), r); y = mat.strike(y, 0.00006 * (size / 10) ** 0.8); y = y + 0.4 * c.burst(n, 2500, 14000, 0.0014, r)[:len(y)] if len(y) <= c.secs(n) else y[:c.secs(n)] + 0.4 * c.burst(n, 2500, 14000, 0.0014, r)
    else:
        y = mat.strike(mat.earth(r, r.uniform(70, 130) * (20 / size) ** 0.3, 0.20), 0.001); y = y + 0.45 * np.pad(mat.strike(mat.stone(r, r.uniform(0.012, 0.03)), 0.0002), (0, len(y)))[:len(y)] + 0.5 * c.burst(len(y) / SR, 500, 5000, 0.006, r)[:len(y)]
    return y / (np.max(np.abs(y)) + 1e-9) * min(1.0, 0.35 + 0.65 * m ** 0.4)


def _hail(name, kind, strength):
    r = rng(name); sec = 12.0 if strength == 'light' else 10.0; n = c.secs(sec); rate = {'light': 11, 'heavy': 95}[strength] * (1.6 if kind == 'ground' else 1.0); G = [stone_hit(r, kind, np.clip(r.gamma(5, 2.6 if strength == 'light' else 3.6) + 5, 6, 45)) for _ in range(80)]
    lam = rate * np.exp(0.35 * lfo(n, r, 0.2, 2.5)); t = c.poisson_times(lam, n, r); a = np.minimum(r.pareto(1.9, len(t)) * 0.45 + 0.12, 2.6); x = c.scatter(n, G, t, r, a, 0.95, (0.85, 1.2))
    k = r.random(len(t)) < 0.6; x += c.scatter(n, G, t[k] + r.uniform(0.05, 0.16, k.sum()) * SR, r, a[k] * r.uniform(0.08, 0.35, k.sum()), 0.95, (0.95, 1.3)); x = c.unit(x)
    if kind in ('metal', 'glass'):
        x = c.conv(c.filt(x, curve([(40, 0), (1500, 0), (4000, -5), (9000, -14), (16000, -26)])), cab_ir(r), True)
    elif strength == 'heavy':
        x = x + 0.35 * far_rain(n, r)
    return c.warm(c.unit(x), 0.18, 0.0)


for _k in ('metal', 'glass', 'ground'):
    for _st in ('light', 'heavy'):
        add('hail_%s_%s' % (_k, _st), (lambda k=_k, s=_st: _hail('hail_%s_%s' % (k, s), k, s)), W, 'hail', {'metal': 86, 'glass': 84, 'ground': 70}[_k] + (10 if _st == 'heavy' else 0), 0, loop=True, quality=0.42, surface=_k)
    for _i in range(5):
        add('hail_hit_%s_%02d' % (_k, _i + 1), (lambda k=_k, i=_i: mat.outdoors(stone_hit(rng('hh', k, i), k, (14, 20, 27, 35, 44)[i]), rng('hho', k, i), 0.06, 0.02, 0.25) if k == 'ground' else c.conv(stone_hit(rng('hh', k, i), k, (14, 20, 27, 35, 44)[i]), cab_ir(rng('hho', k, i), 1)[:, 0])), 'Effects', 'hail', (84, 88, 92, 96, 100)[_i] - (12 if _k == 'ground' else 0), 3, family='hail_hit_' + _k, diameterMm=(14, 20, 27, 35, 44)[_i])


# ---------------------------------------------------------------- wipers

def _wiper(name, dur, wetness, back):
    """Rubber over glass: speed follows the crank, water piles up ahead of the blade, and the blade flips over at the end with a small knock."""
    r = rng(name); n = c.secs(dur + 0.16); m = c.secs(dur); u = np.arange(m) / m; v = np.zeros(n); v[:m] = np.sin(np.pi * u) ** 0.8; x = np.zeros(n); a = c.unit(c.bandpass(r.standard_normal(n), 320, 1500, 1)); b = c.unit(c.bandpass(r.standard_normal(n), 1800, 7500, 1)); g = np.clip(1 + 0.35 * lfo(c.good(n), r, 5, 40, 0.1)[:n], 0.1, 3)
    f = 700 + 900 * v; x = 0.55 * ck.svf(a, f, 1.0, 'band') * v ** 1.3 * g + wetness * 0.55 * b * v ** 1.8 * g + 0.35 * c.unit(c.bandpass(r.standard_normal(n), 90, 300, 1)) * v; G = [bubble(r, np.exp(r.uniform(np.log(700), np.log(3500))), 0.012, 0.6) for _ in range(20)]
    t = c.poisson_times(260 * wetness * v ** 2, n, r); x += 0.5 * c.scatter(n, G, t, r, r.uniform(0.05, 0.35, len(t)), 0, (0.8, 1.3), False)
    k = mat.strike(mat.panel(r, 118 if not back else 96, (0.10, 0.03), 0.16, 0.9, 0.5), 0.0009); c.add(x, k, dur * 0.985, 0.55); c.add(x, k[::1] * 0.5, 0.004, 0.35); link = c.modal(0.12, [240, 415, 760], [0.05, 0.04, 0.02], [1, 0.6, 0.4], r); c.add(x, link, dur * 0.985 + 0.012, 0.25)
    return c.conv(c.filt(x, curve([(60, -6), (150, 0), (2500, 0), (6000, -7), (12000, -20)]), False), cab_ir(r, 1)[:, 0])


def _squeak(name, dur):
    """The same blade on glass that is nearly dry: rubber chatters, the pitch follows how fast it moves."""
    r = rng(name); n = c.secs(dur); u = np.arange(n) / n; v = np.sin(np.pi * u) ** 0.7; f = r.uniform(430, 620) * (0.72 + 0.5 * v) * (1 + 0.02 * lfo(c.good(n), r, 4, 25)[:n]); ph = 2 * np.pi * np.cumsum(f) / SR; s = sum(np.sin(k * ph + 0.3 * k) * k ** -1.15 for k in range(1, 11)); on = np.clip(0.35 + 0.8 * lfo(c.good(n), r, 2, 14, 0.2)[:n], 0, 1.4) * v ** 0.6
    y = c.shape_t(s * on, curve([(300, -14), (700, 0), (1500, 3), (2600, 2), (4200, -8), (9000, -24)])); return c.conv(y[:n] * 0.5 + 0.20 * _wiper(name + 'b', dur - 0.16, 0.25, False)[:n], cab_ir(r, 1)[:, 0])


for _i, (_d, _w, _b) in enumerate(((0.62, 0.9, False), (0.62, 0.9, True), (0.40, 1.0, False), (0.40, 1.0, True))):
    add('wiper_%s_%s' % ('slow' if _d > 0.5 else 'fast', 'back' if _b else 'out'), (lambda i=_i, d=_d, w=_w, b=_b: _wiper('wiper%d' % i, d, w, b)), 'Vehicle', 'wiper', 58 if _d > 0.5 else 63, 1.5, strokeSeconds=_d)
for _i in range(3):
    add('wiper_squeak_%02d' % (_i + 1), (lambda i=_i: _squeak('wsq%d' % i, (0.62, 0.55, 0.42)[i])), 'Vehicle', 'wiper', 60, 1.5, family='wiper_squeak')


def _wmotor():
    r = rng('wiper_motor'); n = c.secs(4.0); t = np.arange(n) / SR; f = 62.0; x = sum(np.sin(2 * np.pi * f * k * t + r.uniform(0, 6)) * a for k, a in ((1, 0.5), (2, 1), (3, 0.4), (5, 0.35), (8, 0.3), (16, 0.22), (24, 0.10))) * (1 + 0.12 * np.sin(2 * np.pi * 1.0 * t)); w = 0.5 * c.unit(c.noise(n, curve([(200, -10), (500, 0), (1300, -3), (4000, -18)]), r)); return c.filt(c.unit(x) + w, CABIN)


add('wiper_motor', _wmotor, 'Vehicle', 'wiper', 46, 1.5, loop=True, quality=0.3)


# ---------------------------------------------------------------- water that has landed

def _drips():
    r = rng('water_drips'); n = c.secs(16.0); x = np.zeros((n, 2))
    for k in range(9):   # nine leaking places, each with its own beat and note
        f = np.exp(r.uniform(np.log(520), np.log(2400))); per = r.uniform(0.7, 2.6); m = int(16.0 / per); p = r.uniform(-0.9, 0.9); g = r.uniform(0.25, 1.0)
        for j in range(m):
            y = np.zeros(c.secs(0.16)); c.add(y, bubble(r, f * r.uniform(0.93, 1.07), r.uniform(0.03, 0.08), 0.35) * r.uniform(0.5, 1)); c.add(y, c.burst(0.02, 1500, 9000, 0.0012, r) * 0.25)
            if r.random() < 0.3:
                c.add(y, bubble(r, f * 1.5, 0.03, 0.4) * 0.4, 0.05)
            z = c.pan(y * g, p)
            for ch in range(2):
                c.add_wrap(x[:, ch], z[:, ch], (j + r.uniform(-0.12, 0.12)) * per + k * 0.13)
    ir = c.ir_space(0.6, 0.5, 0.35, r, 2, 0.004); return x + 0.35 * c.conv(x, ir, True)


def _flow_water(name, sec, speed, depth):
    """Running water is a crowd of bubbles over a turbulent rush. depth lowers the notes."""
    r = rng(name); n = c.secs(sec); G = [bubble(r, np.exp(r.uniform(np.log(260 / depth), np.log(3200 / depth ** 0.5))), np.exp(r.uniform(np.log(0.008), np.log(0.05))), r.uniform(0.1, 0.9)) for _ in range(140)]; x = np.zeros((n, 2))
    for p in (-0.7, 0.0, 0.7):
        lam = 420 * speed * np.exp(0.5 * lfo(n, r, 0.4, 6, 0.2)); t = c.poisson_times(lam, n, r); x += c.scatter(n, G, t, r, r.pareto(2.1, len(t)).clip(0, 7) + 0.15, 0.3, (0.7, 1.4), True, p)
    rush = c.unit(flow(n, r, np.exp(0.10 * lfo(n, r, 0.2, 3)), curve([(40, -16), (90, -8), (200, -3), (450, 0), (900, -1), (2000, -6), (5000, -15), (12000, -30)]), 2.0, 0.5, 0.30, 2, 0.1)); return c.unit(x) * 0.75 + (0.6 + 0.5 * speed) * rush


add('water_drips', _drips, W, 'water', 44, 4, loop=True, quality=0.38)
add('water_river', lambda: _flow_water('water_river', 16.0, 0.55, 1.5), W, 'water', 58, 14, loop=True, quality=0.36, heard='Vesper River at normal level')
add('water_flood', lambda: _flow_water('water_flood', 16.0, 1.3, 2.6), W, 'water', 76, 18, loop=True, quality=0.38, heard='river over the road at the low crossing')


def _splash(name, big):
    r = rng(name); dur = 1.7 if big else 0.8; n = c.secs(dur); t = np.arange(n) / SR; x = np.zeros(n); e = (1 - np.exp(-t / (0.03 if big else 0.008))) * np.exp(-t / (0.34 if big else 0.11)); w = c.shape_t(r.standard_normal(n), curve([(60, -12), (150, -2), (400, 0), (1200, -1), (3500, -5), (9000, -16)]))[:n]; f = 2600 * np.exp(-t / 0.25) + 700; x += c.unit(ck.svf(w, f, 0.8, 'low')) * e
    G = [bubble(r, np.exp(r.uniform(np.log(220 if big else 500), np.log(3000))), np.exp(r.uniform(np.log(0.01), np.log(0.07))), 0.6) for _ in range(60)]; k = c.poisson_times((900 if big else 380) * np.exp(-t / (0.45 if big else 0.16)) * (1 - np.exp(-t / 0.05)), n, r); x += 0.5 * c.scatter(n, G, k, r, r.pareto(2.2, len(k)).clip(0, 5) * 0.4 + 0.1, 0, (0.7, 1.4), False)
    if big:
        c.add(x, mat.earth(r, 48, 0.4) * 1.2, 0.004); c.add(x, c.modal(0.4, [72, 118, 175], [0.2, 0.15, 0.1], [1, 0.7, 0.5], r) * 0.5, 0.01)
    return mat.outdoors(x, r, 0.10, 0.03, 0.5)


for _i in range(3):
    add('splash_truck_%02d' % (_i + 1), (lambda i=_i: _splash('splash_truck%d' % i, True)), 'Vehicle', 'water', 88, 5, family='splash_truck')
    add('splash_small_%02d' % (_i + 1), (lambda i=_i: _splash('splash_small%d' % i, False)), 'Effects', 'water', 66, 2, family='splash_small')
