"""The tornado. Far away it is weight without a source: a wide low rumble that breathes. Closer, the roar gains a throat (a moving formant between 180 and
400 Hz), a turning pattern as denser sectors pass the near side, grinding debris and pressure you feel. All loops are one storm seen at different ranges, so
they stack and cross-fade without phase or pitch fights."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .lib import add
from .wind import aeolian, flow, gust, howl


def swirl(n, r, lobes, width=0.9, jitter=0.25):
    """Loudness of a turning, uneven ring of debris and subvortices, left and right. lobes: (count, turns per second of the pattern, depth)."""
    sec = n / SR; t = np.arange(n) / SR; out = np.ones((n, 2))
    for (m, rate, d) in lobes:
        cyc = max(1, round(rate * sec)); ph = 2 * np.pi * cyc * t / sec + jitter * m ** 0.5 * lfo(n, r, 0.05, 0.6) + r.uniform(0, 6.28); dd = d * np.clip(1 + 0.45 * lfo(n, r, 0.05, 0.5), 0.1, 2)
        for k in range(2):
            z = np.cos(ph + (k - 0.5) * width * np.pi * 0.5); out[:, k] += dd * (z + 0.28 * np.cos(2 * (ph + (k - 0.5) * width)))
    return np.clip(out, 0.08, 4)


def growl(n, r, lo=11, hi=38, depth=0.35):
    """Roughness: fast irregular loudness, the difference between a roar and a hiss."""
    return np.clip(1 + depth * c.unit(c.noise(n, curve([(lo * 0.5, -30), (lo, 0), (hi, 0), (hi * 2, -30)]), r)), 0.05, 4)


def throat(n, r, x, f0, q, depth, rate=(0.08, 0.7), move=0.22):
    """A formant that wanders: the roar seems to swallow."""
    f = f0 * np.exp(move * lfo(n, r, *rate)); y = ck.svf(x, f, q, 'band', SR, True); y2 = ck.svf(x, f * 2.35, q * 0.8, 'band', SR, True); return x + depth * (c.unit(y) + 0.45 * c.unit(y2)) * c.rms(x)


def _far():
    r = rng('tornado_far'); n = c.secs(32.0); U = gust(n, r, 0.16, 0.05, 0.4, 1.6); breathe = np.exp(0.30 * lfo(n, r, 0.05, 0.35)) * np.clip(1 + 0.10 * lfo(n, r, 2.5, 7, 0.0), 0.3, 2)
    x = flow(n, r, U, curve([(20, -7), (32, -1), (50, 0), (85, 0), (140, -2), (230, -6), (380, -10), (620, -15), (1000, -23), (1800, -34), (4000, -52)]), 2.0, 0.6, 0.30, 1); x = c.unit(x) * breathe
    body = c.unit(c.noise(n, curve([(120, -16), (190, 0), (300, 0), (430, -6), (700, -18), (1200, -34)]), r)) * np.exp(0.38 * lfo(n, r, 0.06, 0.5)) * growl(n, r, 5, 16, 0.22); x = x + 0.34 * body; x = throat(n, r, x, 205, 2.2, 0.35, (0.05, 0.3), 0.18)
    return c.warm(c.bass_hint(c.unit(x), 22, 80, 0.55), 0.22)


def _mid():
    r = rng('tornado_mid'); n = c.secs(30.0); U = gust(n, r, 0.18, 0.07, 0.8, 1.4); S = swirl(n, r, ((1, 0.13, 0.20), (2, 0.27, 0.24), (3, 0.43, 0.14))).mean(1)
    x = c.unit(flow(n, r, U, curve([(20, -6), (32, -1), (50, 0), (85, 0), (140, 0), (230, -1), (380, -3), (620, -6), (1000, -10), (1800, -17), (3500, -27), (7000, -40), (14000, -58)]), 2.3, 0.7, 0.32, 1)) * S
    x = throat(n, r, c.unit(x), 245, 1.9, 0.55, (0.07, 0.6), 0.22); hi = c.unit(flow(n, r, U, curve([(500, -20), (900, -5), (1500, 0), (2600, -4), (5000, -14), (11000, -30)]), 3.0, 0.4, 0.45, 1)) * S ** 1.6
    x = c.unit(x) * growl(n, r, 9, 30, 0.26) + 0.20 * hi; G = _wreck(r, 24, 1500); t = c.poisson_times(9 * S ** 1.5, n, r); g = c.scatter(n, G, t, r, r.pareto(1.8, len(t)).clip(0, 6) + 0.2, 0.0, (0.6, 1.2)); x = x + 0.20 * c.unit(g)
    return c.warm(c.bass_hint(c.unit(x), 22, 85, 0.5), 0.35)


def _wreck(r, count, lp):
    """Timber, tin and masonry colliding inside the cloud, dulled by the air between."""
    out = []
    for k in range(count):
        q = k % 4
        if q == 0:
            y = mat.strike(mat.plank(r, r.uniform(0.7, 2.4), 0.038, dur=0.5), r.uniform(0.0004, 0.0015))
        elif q == 1:
            y = mat.strike(mat.sheet(r, 1.5, dur=1.0, t60=(0.9, 0.25)), r.uniform(0.0003, 0.002))
        elif q == 2:
            y = mat.strike(mat.earth(r, r.uniform(48, 90)), 0.002); c.add(y, mat.strike(mat.stone(r, r.uniform(0.03, 0.09), 0.1), 0.0004), 0.0, 0.4)
        else:
            y = mat.fracture(0.6, 0.12, r, [mat.plank(r, r.uniform(0.5, 1.6)) for _ in range(3)], 14, 26)
        out.append(c.unit(c.lowpass(y, lp, 1)) * 0.5)
    return out


def _near_roar():
    r = rng('tornado_near_roar'); n = c.secs(30.0); U = gust(n, r, 0.17, 0.08, 1.4, 1.0); S = swirl(n, r, ((1, 0.17, 0.22), (2, 0.33, 0.30), (3, 0.60, 0.22), (5, 1.1, 0.12)), 1.1)
    x = c.unit(flow(n, r, U, curve([(20, -7), (32, -2), (50, 0), (85, 0), (140, 1), (230, 1.5), (380, 1), (620, -1), (1000, -4), (1800, -9), (3500, -16), (7000, -26), (14000, -40)]), 2.3, 0.7, 0.34, 2, 0.15)); x = x * S
    x = np.stack([throat(n, r, x[:, k], 268, 1.7, 0.75, (0.08, 0.9), 0.24) for k in range(2)], -1); x = c.unit(x) * np.stack([growl(n, r, 12, 42, 0.32) for _ in range(2)], -1)
    # tearing edges: short surges of mid noise as subvortices sweep by
    for (rate, f0, a) in ((0.55, 620, 0.42), (0.8, 1150, 0.30)):
        m = max(2, r.poisson(rate * n / SR)); 
        for _ in range(m):
            d = r.uniform(0.7, 1.9); k = c.secs(d); e = np.sin(np.pi * np.arange(k) / k) ** 2; f = f0 * np.exp(r.uniform(-0.25, 0.25)) * (1 + 0.35 * np.linspace(0.5, -0.5, k)); y = ck.svf(r.standard_normal(k), f, 2.2, 'band') * e; p = r.uniform(-1, 1) + np.linspace(-0.5, 0.5, k) * r.choice([-1, 1]); z = c.pan(c.unit(y) * a * r.uniform(0.4, 1), np.clip(p, -1, 1)); at = r.uniform(0, n / SR)
            for ch in range(2):
                c.add_wrap(x[:, ch], z[:, ch], at)
    y = c.warm(c.unit(x) * 0.9, 0.55, 0.12); return np.stack([c.bass_hint(y[:, k], 24, 85, 0.45) for k in range(2)], -1)


def _near_debris():
    r = rng('tornado_near_debris'); n = c.secs(28.0); S = swirl(n, r, ((1, 0.18, 0.35), (2, 0.36, 0.45), (3, 0.64, 0.25)), 1.3); out = np.zeros((n, 2)); G = _wreck(r, 48, 5200); s = S.mean(1)
    t = c.poisson_times(26 * s ** 1.8, n, r); p = np.clip((S[:, 1] - S[:, 0]) * 0.9, -0.9, 0.9)[t.astype(int)]; a = (r.pareto(1.6, len(t)) * 0.4 + 0.15).clip(0, 3.0); out += c.scatter(n, G, t, r, a, 0.5, (0.7, 1.4), True, p)
    g = np.zeros((n, 2))   # the grind: hard edges dragged round by the wind, rough at 8 to 30 Hz
    for (lo, hi, w, ra) in ((90, 240, 1.0, (6, 18)), (240, 700, 0.9, (9, 30)), (700, 2200, 0.5, (14, 48))):
        for k in range(2):
            m = np.exp(0.75 * c.unit(c.noise(n, curve([(ra[0] * 0.6, -30), (ra[0], 0), (ra[1], 0), (ra[1] * 1.8, -30)]), r))); g[:, k] += w * c.unit(c.unit(c.noise(n, curve([(lo * 0.7, -30), (lo, 0), (hi, 0), (hi * 1.5, -28)]), r)) * m) * S[:, k] ** 1.5
    st = [mat.strike(mat.stone(r, np.exp(r.uniform(np.log(0.006), np.log(0.04)))), 0.00015) for _ in range(40)]; t = c.poisson_times(420 * s ** 2, n, r); gr = c.scatter(n, st, t, r, r.pareto(2.0, len(t)).clip(0, 8) + 0.2, 0.9, (0.7, 1.4))
    return c.warm(c.unit(out) * 1.0 + 0.62 * c.unit(g) + 0.38 * c.unit(gr), 0.45, 0.1)


def _sub_pulse():
    r = rng('tornado_sub_pulse'); n = c.secs(20.0); x = np.zeros(n); t = 0.0
    while t < 19.6:
        k = c.secs(r.uniform(0.35, 0.7)); u = np.arange(k) / SR; f = r.uniform(24, 34); d = r.uniform(0.09, 0.16); y = np.sin(2 * np.pi * np.cumsum(f * (1 + 0.8 * np.exp(-u / 0.05))) / SR) * np.exp(-u / d) * (1 - np.exp(-u / 0.018)); a = c.secs(0.4); c.add_wrap(x, y * r.uniform(0.35, 1.0), t); w = c.bandpass(r.standard_normal(a), 70, 240) * np.sin(np.pi * np.arange(a) / a) ** 2; c.add_wrap(x, 0.16 * c.unit(w) * r.uniform(0.3, 1), t); t += r.gamma(5, 0.62 / 5) + 0.12
    x = c.unit(x) + 0.35 * c.unit(c.noise(n, curve([(18, 0), (45, 0), (80, -10), (160, -30)]), r)) * np.exp(0.4 * lfo(n, r, 0.1, 1)); return c.warm(c.bass_hint(x, 20, 80, 0.7, 3.0), 0.5, 0.2)


def _inflow():
    r = rng('tornado_inflow_hiss'); n = c.secs(24.0); U = gust(n, r, 0.16, 0.1, 1.8, 0.9); x = c.unit(flow(n, r, U, curve([(120, -22), (250, -12), (500, -6), (900, -2), (1700, 0), (3200, 0), (6000, -5), (10000, -14), (16000, -30)]), 3.0, 0.6, 0.42, 2, 0.3))
    low = c.unit(flow(n, r, U, curve([(25, -8), (50, 0), (110, 0), (220, -6), (500, -18), (1200, -36)]), 2.4, 0.8, 0.3, 2, 0.3)); g = [c.unit(c.burst(0.02, 2200, 14000, r.uniform(0.0008, 0.004), r)) for _ in range(40)]; t = c.poisson_times(520 * np.clip(U, 0.2, 2.5) ** 4, n, r)
    return x + 0.55 * low + 0.22 * c.unit(c.scatter(n, g, t, r, r.pareto(2.4, len(t)).clip(0, 6) + 0.15, 0.9, (0.7, 1.4)))


def _rattle():
    r = rng('tornado_debris_rattle'); n = c.secs(20.0); S = np.exp(0.7 * lfo(n, r, 0.15, 2.2)); G = []
    for k in range(60):
        q = k % 5
        G.append(c.unit([lambda: mat.strike(mat.panel(r, r.uniform(80, 150), (0.22, 0.04), 0.35), r.uniform(0.0002, 0.0009)), lambda: mat.strike(mat.stone(r, r.uniform(0.006, 0.02)), 0.0001), lambda: mat.strike(mat.plank(r, r.uniform(0.15, 0.4), 0.012, hold=0.08, dur=0.2), 0.0003), lambda: mat.strike(mat.shard(r, r.uniform(0.03, 0.07)), 0.0001), lambda: c.burst(0.05, 900, 9000, 0.008, r, 0.002)][q]()) * [0.8, 0.6, 0.7, 0.35, 0.6][q])
    t = c.poisson_times(55 * S, n, r); a = r.pareto(1.7, len(t)).clip(0, 9) * 0.35 + 0.08; x = c.scatter(n, G, t, r, a, 0.95, (0.8, 1.3)); h = c.unit(flow(n, r, np.clip(S, 0.4, 2) ** 0.4, curve([(200, -20), (700, -4), (1800, 0), (5000, -4), (12000, -18)]), 3, 0.3, 0.4, 2)); return c.warm(c.unit(x) + 0.16 * h, 0.35, 0.05)


def _rope():
    r = rng('tornado_rope'); n = c.secs(26.0); U = gust(n, r, 0.17, 0.08, 0.9, 1.0); x = c.unit(flow(n, r, U, curve([(30, -14), (60, -7), (120, -4), (240, 0), (450, 0), (800, -2), (1500, -8), (3000, -18), (7000, -34)]), 2.8, 0.8, 0.34, 1))
    for (f0, a, q) in ((285, 0.55, 7), (428, 0.34, 9), (690, 0.18, 11)):   # a hollow, wandering note as the vortex thins
        x = x + a * c.unit(howl(n, r, U * np.exp(0.12 * lfo(n, r, 0.1, 0.7)), f0, q, 2.5, 0.7, ((1, 1), (2.0, 0.2)), 0.02, 0.3))
    return c.unit(x) * growl(n, r, 8, 22, 0.18)


W = 'Weather'
add('tornado_far', _far, W, 'tornado', 84, 900, loop=True, quality=0.32, priority=9, caption='Low steady roar', distance=[1500, 9000])
add('tornado_mid', _mid, W, 'tornado', 98, 420, loop=True, quality=0.36, priority=9, caption='Tornado roar', distance=[400, 2500])
add('tornado_near_roar', _near_roar, W, 'tornado', 114, 160, loop=True, quality=0.42, priority=10, caption='Deafening roar', distance=[0, 700])
add('tornado_near_debris', _near_debris, W, 'tornado', 110, 90, loop=True, quality=0.42, priority=9, distance=[0, 450])
add('tornado_sub_pulse', _sub_pulse, W, 'tornado', 104, 140, loop=True, quality=0.30, priority=8, distance=[0, 600])
add('tornado_inflow_hiss', _inflow, W, 'tornado', 90, 0, loop=True, quality=0.36, priority=6, speed=38)
add('tornado_debris_rattle', _rattle, W, 'tornado', 96, 0, loop=True, quality=0.42, priority=7)
add('tornado_rope', _rope, W, 'tornado', 92, 220, loop=True, quality=0.36, priority=8, caption='Hollow howl from the thinning funnel', distance=[0, 2000])


def _pass(name):
    r = rng(name); dur = r.uniform(2.4, 3.6); n = c.secs(dur); t = np.arange(n) / SR; t0 = dur * r.uniform(0.40, 0.48); v = r.uniform(55, 85); d0 = r.uniform(14, 30); s = v * (t - t0); d = np.sqrt(d0 ** 2 + s ** 2); g = (d0 / d) ** 1.35; dop = 1 / (1 + (v * s / d) / 343.0); way = r.choice([-1, 1]); p = np.clip(way * s / d, -0.95, 0.95)
    m = c.secs(dur * 1.6); src = c.noise(m, curve([(30, -4), (60, 0), (140, 0), (300, 0), (650, -2), (1300, -7), (2800, -14), (6000, -24), (14000, -42)]), r); pos = np.cumsum(dop); x = ck.varispeed(src, pos); f = r.uniform(300, 420) * dop * (1 + 0.05 * lfo(c.good(n), r, 2, 9)[:n]); y = ck.svf(x, f, 3.0, 'band'); y2 = ck.svf(x, f * 1.9, 4.0, 'band'); x = c.unit(x) + 0.9 * c.unit(y) + 0.5 * c.unit(y2)
    x = x * g * growl(c.good(n), r, 14, 40, 0.35)[:n]; z = c.pan(x, p)
    G = _wreck(r, 16, 7000) + [mat.strike(mat.stone(r, r.uniform(0.008, 0.03)), 0.00015) for _ in range(16)]; lam = 60 * g ** 3; k = c.poisson_times(lam, n, r); z += 0.35 * ck.scatter(n, 2, G, k, r.integers(0, len(G), len(k)), r.uniform(0.7, 1.4, len(k)), r.pareto(1.8, len(k)).clip(0, 5) * np.cos((p[k.astype(int)] + 1) * np.pi / 4), r.pareto(1.8, len(k)).clip(0, 5) * np.sin((p[k.astype(int)] + 1) * np.pi / 4), False)
    # pressure falls as the core goes by: one long suck and release
    q = -(d0 / d) ** 2.2; low = c.butter(np.concatenate([np.zeros(SR // 2), np.gradient(q) * SR]), 'band', (14, 90), 2)[SR // 2:]; th = c.unit(c.noise(c.good(n), curve([(18, 0), (45, 0), (90, -10), (200, -34)]), r)[:n]) * g ** 1.6; z += (0.9 * low / (np.max(np.abs(low)) + 1e-9) + 0.7 * th)[:, None]
    return c.fade(c.warm(z / np.max(np.abs(z)) * 2.2, 0.9, 0.1), 0.12, 0.5)


for _i in range(4):
    add('vortex_pass_%02d' % (_i + 1), (lambda i=_i: _pass('vortex_pass_%02d' % (i + 1))), W, 'tornado', 112, 40, family='vortex_pass', quality=0.42, priority=8, lufs=-13.0)
