"""Wood, tin, glass, brick, trees and poles giving way. Failure is a sequence, not a bang: strain first (stick-slip groans that climb), micro-cracks that crowd
together, the break, then what the break lets go. Recorded wood, glass and metal hits thicken the modelled ones."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .found import loop_from, pitch, rec
from .lib import add

E = 'Effects'
K = 'kenney/impact-sounds/'


def pk(x):
    return x / (np.max(np.abs(x)) + 1e-9)


def mixdown(seconds, parts, r, drive=1.2, space=0.15, tail=0.8, late=0.05, hp=42):
    x = np.zeros(c.secs(seconds))
    for (y, at, g) in parts:
        c.add(x, pk(y), at, g)
    x = c.warm(x, drive); x = mat.outdoors(x, r, space, late, tail) if space else x; return c.highpass(x, hp, 2) if hp else x


def fam(prefix, count, fn, spl, radius, category, **k):
    for i in range(count):
        add('%s_%02d' % (prefix, i + 1), (lambda i=i: fn(i, rng(prefix, i))), E, category, spl, radius, family=prefix, **k)


def wood_hit(r, big=0.5):
    n = 'impactWood_heavy_00%d' if big > 0.6 else 'impactWood_medium_00%d' if big > 0.3 else 'impactWood_light_00%d'; return pitch(rec(K + n % int(r.integers(5))), 0.95 - 0.45 * big * r.uniform(0.7, 1.1))


def groan(r, dur, f0, f1, body, rough=0.16, rise=1.4, swell=None):
    """A joint under growing load: releases come faster as it nears its limit, so the note climbs; each stick shakes the member it holds. body: lowest member note."""
    n = c.secs(dur); u = np.linspace(0, 1, n); f = f0 * (f1 / f0) ** (u ** rise); e = (0.25 + 0.75 * u) * np.clip(1 + 0.75 * lfo(c.good(n), r, 0.5, 6, 0.3)[:n], 0.03, 2.2) if swell is None else swell; e = e * c.adsr(n, [(0, 0), (0.12 * dur, 1), (0.93 * dur, 1), (dur, 0)]); body = body * 1.9
    m = np.array([1, 1.56, 2.2, 2.95, 4.1, 5.5, 7.6, 10.4, 14.0]) * body * r.uniform(0.94, 1.06, 9); t60 = np.clip(0.075 * (m / 250.0) ** -0.6, 0.006, 0.12); drift = np.exp(0.05 * lfo(c.good(n), r, 0.5, 4)[:n]); a = mat.creak(r, dur, f, m, t60, e, rough, 0.0004, -0.22, drift, 0.35, 0.22); b = mat.creak(r, dur, f * 0.503, m * 0.71, t60 * 1.2, e, rough * 1.3, 0.0007, -0.45, None, 0.35, 0.12); y = pk(a) + 0.55 * pk(b)
    old = pitch(rec('earshot/door-creak' if r.random() < 0.5 else 'earshot/swing-creak'), 0.40 + 0.18 * r.random()); k = max(1, len(old) - n); j = int(r.integers(0, k)); q = old[j:j + n]; w = np.zeros(n); w[:len(q)] = q * np.sin(np.pi * np.linspace(0, 1, len(q))) ** 0.5   # a real hinge slowed down sits under the model
    return y + 0.40 * pk(w)


# ---------------------------------------------------------------- nails and boards

def _nail(i, r):
    d = r.uniform(0.28, 0.65); n = c.secs(d); u = np.linspace(0, 1, n); f = r.uniform(170, 300) * (1 + r.uniform(0.6, 1.6) * u ** 1.5); e = c.adsr(n, [(0, 0), (0.03, 0.7), (d * 0.8, 1), (d, 0)]) * np.clip(1 + 0.6 * lfo(c.good(n), r, 3, 16, 0.2)[:n], 0, 2); sq = mat.creak(r, d, f, np.array([640, 1120, 1780, 2600, 3900, 5600]) * r.uniform(0.85, 1.15), [0.03, 0.025, 0.02, 0.014, 0.01, 0.007], e, 0.10, 0.0002, -0.25, None, 0.2); bd = mat.creak(r, d, f * 0.5, [240, 410, 690, 1080], [0.05, 0.04, 0.03, 0.02], e, 0.14, 0.0006)
    parts = [(sq, 0.0, 0.62), (bd, 0.0, 0.5)]; at = d * 0.96
    parts += [(mat.strike(mat.plank(r, r.uniform(0.4, 1.0), 0.025, hold=0.10, dur=0.3), 0.0004), at, 0.8), (c.burst(0.03, 1500, 12000, 0.002, r), at, 0.35), (mat.strike(mat.beam_steel(r, 0.08, 0.0035, 0.25, 0.3), 0.0001), at + 0.004, 0.22)]
    return mixdown(d + 0.4, parts, r, 1.0, 0.10, 0.4)


fam('nail_pull', 5, _nail, 82, 4, 'timber', caption=None)


def _sheath(i, r):
    d = r.uniform(0.6, 1.3); irs = [mat.plank(r, r.uniform(0.5, 1.4), 0.013, eta=0.045, hold=0.08, dur=0.25, rough=0.4) for _ in range(8)]; n = c.secs(d + 0.3); lam = 700 * c.adsr(n, [(0, 0.05), (0.06, 1), (d * 0.7, 0.7), (d, 0)]); t = c.poisson_times(lam, n, r); fib = c.scatter(n, [c.burst(0.02, 700, 9000, r.uniform(0.0008, 0.004), r) for _ in range(30)], t, r, r.pareto(1.7, len(t)).clip(0, 8) + 0.1, 0, (0.6, 1.5), False)
    tear = pitch(rec('earshot/paper-rip'), 0.42)[:n]; parts = [(mat.fracture(d + 0.2, d * r.uniform(0.35, 0.6), r, irs, 60, 110, 0.9), 0.0, 1.0), (fib, 0.0, 0.55), (tear, 0.0, 0.45), (groan(r, d * 0.6, 70, 190, 260), 0.0, 0.3), (wood_hit(r, 0.5), d * 0.45, 0.5)]
    parts += [(_nail(0, rng('sh', i, k)), r.uniform(0, d * 0.7), 0.28) for k in range(3)]; return mixdown(d + 0.7, parts, r, 1.5, 0.14, 0.6)


fam('sheathing_tear', 4, _sheath, 94, 6, 'timber')


def _crack(i, r):
    L = r.uniform(1.6, 3.2); irs = [mat.plank(r, L * r.uniform(0.6, 1.1), 0.05, hold=0.22, dur=0.5) for _ in range(6)]; tc = r.uniform(0.04, 0.22); parts = [(mat.fracture(0.7, tc, r, irs, 26, 60, 1.0, (0.00006, 0.0004)), 0.0, 1.0), (wood_hit(r, 0.9), tc, 0.55), (pitch(rec('earshot/twigs-snap'), r.uniform(0.42, 0.6)), max(0, tc - 0.03), 0.35), (mat.earth(r, 96, 0.2), tc, 0.16)]; return mixdown(1.0, parts, r, 1.6, 0.18, 0.9, 0.05, 80)


fam('timber_crack', 6, _crack, 98, 7, 'timber')


def _splinter(i, r):
    d = r.uniform(0.9, 1.7); irs = [mat.plank(r, r.uniform(0.3, 1.1), 0.03, hold=0.08, dur=0.25, rough=0.5) for _ in range(10)]; a = mat.fracture(d, d * 0.3, r, irs, 80, 190, 1.0, (0.00005, 0.0004), 0.85); fall = mat.debris_fall(d + 0.8, r, [mat.strike(mat.plank(r, r.uniform(0.15, 0.5), 0.02, hold=0.07, dur=0.2), 0.0004) for _ in range(8)], 14, d * 0.45, 0.4); return mixdown(d + 0.9, [(a, 0.0, 1.0), (fall, 0.0, 0.35), (pitch(rec('earshot/break-crate'), 0.72), d * 0.27, 0.45), (wood_hit(r, 0.8), d * 0.3, 0.4)], r, 1.6, 0.16, 0.8)


fam('timber_splinter', 4, _splinter, 98, 7, 'timber')


def _beam(i, r):
    """A main member: long complaint, a cannon-shot crack, the frame dropping onto its neighbours."""
    d = r.uniform(1.1, 1.9); irs = [mat.plank(r, r.uniform(2.2, 4.2), 0.14, hold=0.4, dur=0.8, eta=0.03) for _ in range(6)]; parts = [(groan(r, d, 22, 85, 120), 0.0, 0.55), (mat.fracture(d + 1.1, d, r, irs, 70, 120, 1.0, (0.00006, 0.0005)), 0.0, 1.0), (wood_hit(r, 1.0), d, 0.7), (pitch(rec('earshot/tree-fall')[c.secs(0.2):c.secs(2.2)], 0.8), d - 0.1, 0.35), (mat.earth(r, 46, 0.5), d + 0.01, 0.8), (mat.earth(r, 52, 0.4), d + 0.32, 0.5)]; return mixdown(d + 1.6, parts, r, 1.9, 0.22, 1.1)


fam('beam_break', 3, _beam, 108, 10, 'timber', priority=5, caption='Timber breaks')


# ---------------------------------------------------------------- tin

def tin_ir(r, dur=1.3, ring=1.0):
    return mat.sheet(r, r.uniform(1.2, 2.2), 0.0005, (1.2 * ring, 0.30 * ring), dur, r.uniform(38, 60), r.uniform(1.0, 2.2), 0.15)


def warp(x, r, depth=0.06, rate=(1.5, 5.0)):
    """A sheet that is bending while it rings: its whole spectrum slides."""
    n = len(x); m = c.good(n); p = np.cumsum(np.exp(depth * lfo(m, r, *rate)[:n])); return ck.varispeed(x, p)


def _flex(i, r):
    d = r.uniform(1.0, 1.9); n = c.secs(d); e = np.clip(lfo(c.good(n), r, 1.2, 5.5, 0.1)[:n], 0, None); drv = c.lowpass(r.standard_normal(n), 2600, 1) * e ** 1.5; y = c.conv(drv, tin_ir(r, 0.9, 0.7))[:n + c.secs(0.6)]; pops = np.zeros(len(y))
    for _ in range(int(r.integers(3, 7))):   # oil-canning: the pan snaps through
        b = c.conv(tin_ir(r, 0.8, 0.6), c.force(r.uniform(0.0006, 0.003))); c.add(pops, pk(b), r.uniform(0.05, d * 0.9), r.uniform(0.35, 1.0))
    return mixdown(d + 0.7, [(warp(pk(y) + 1.1 * pops, r, 0.09), 0.0, 1.0)], r, 1.2, 0.14, 0.7)


fam('tin_flex', 4, _flex, 88, 7, 'tin')


def _rip(i, r):
    """Screws let go one after another while the edge tears."""
    d = r.uniform(0.7, 1.5); n = c.secs(d); u = np.linspace(0, 1, n); lam = 26 + 60 * u ** 1.5; t = c.poisson_times(lam, n, r); G = [pk(c.conv(tin_ir(r, 0.5, 0.45), c.force(r.uniform(0.00008, 0.0004)))) for _ in range(8)]; pops = c.scatter(n + c.secs(0.6), G, t, r, r.pareto(2.0, len(t)).clip(0, 5) * 0.35 + 0.2, 0, (0.8, 1.4), False)
    f = r.uniform(520, 800) * (1 + 0.9 * u) * np.exp(0.10 * lfo(c.good(n), r, 2, 14)[:n]); ph = np.cumsum(f) / SR; s = sum(np.sin(2 * np.pi * h * ph + h) * h ** -0.7 for h in range(1, 12)); e = c.adsr(n, [(0, 0), (0.05, 0.6), (d * 0.8, 1), (d, 0)]) * np.clip(0.6 + 0.8 * lfo(c.good(n), r, 4, 30, 0.1)[:n], 0, 2); scr = c.conv(s * e, tin_ir(r, 0.3, 0.3))[:n]; hs = c.bandpass(r.standard_normal(n), 1800, 11000, 1) * e
    return mixdown(d + 0.9, [(pops, 0.0, 1.0), (scr, 0.0, 0.42), (hs, 0.0, 0.24), (pitch(rec('earshot/cloth-tear'), 0.6), 0.0, 0.22), (warp(pk(c.conv(tin_ir(r, 1.0), c.force(0.001))), r), d * 0.97, 0.7)], r, 1.6, 0.16, 0.9)


fam('tin_rip', 4, _rip, 100, 9, 'tin')


def _tumble(i, r):
    d = r.uniform(1.6, 2.8); parts = []; t = 0.0; g = 1.0; base = tin_ir(r, 1.2, 0.8)
    while t < d:
        y = warp(pk(c.conv(tin_ir(r, 1.1, 0.8) * 0.6 + base[:c.secs(1.1)] * 0.4, c.force(r.uniform(0.0002, 0.0012)))), r, 0.10, (2, 7)); parts.append((y, t, g * r.uniform(0.5, 1.0))); parts.append((mat.strike(mat.stone(r, 0.03), 0.0003), t, 0.2 * g)); t += r.uniform(0.16, 0.52); g *= r.uniform(0.8, 1.05)
    n = c.secs(d); drag = mat.scrape(r, d, np.clip(lfo(c.good(n), r, 1, 6)[:n], 0, 2) * 0.6 + 0.05, tin_ir(r, 0.5, 0.4), 700, None, (300, 7000)); parts.append((drag, 0.05, 0.35)); return mixdown(d + 1.0, parts, r, 1.5, 0.15, 0.8)


fam('tin_tumble', 4, _tumble, 94, 8, 'tin')


def _clang(i, r):
    y = c.conv(tin_ir(r, 1.5, 1.1), c.force(r.uniform(0.00012, 0.0004))); b = c.conv(mat.beam_steel(r, r.uniform(0.9, 2.2), 0.05, 1.4, 1.6), c.force(0.0002)); return mixdown(1.9, [(warp(pk(y), r, 0.05), 0.0, 1.0), (b, 0.002, 0.32), (pitch(rec(K + 'impactTin_medium_00%d' % (i % 5)), 0.6), 0.0, 0.5), (pitch(rec(K + 'impactPlate_heavy_00%d' % (i % 5)), 0.72), 0.0, 0.35)], r, 1.4, 0.16, 1.0)


fam('tin_clang', 4, _clang, 98, 8, 'tin')


def _flap():
    """One loose sheet beating in the wind."""
    r = rng('tin_flap'); n = c.secs(8.0); x = np.zeros(n); t = 0.0; mood = np.clip(1 + 0.7 * lfo(n, r, 0.12, 0.8), 0.1, 2.2)
    while t < 7.98:
        g = mood[min(n - 1, c.secs(t))]; y = warp(pk(c.conv(tin_ir(r, 0.8, 0.55), c.force(r.uniform(0.0004, 0.002)))), r, 0.08, (2, 8)); c.add_wrap(x, y, t, g * r.uniform(0.4, 1.0)); t += r.gamma(6, 0.20 / 6) / g ** 0.5 + 0.04
    return c.warm(c.unit(x), 0.4)


add('tin_flap', _flap, E, 'tin', 86, 7, loop=True, quality=0.42)


def _shingle(i, r):
    d = r.uniform(0.8, 1.5); n = c.secs(d); lam = 34 * c.adsr(n, [(0, 0.2), (d * 0.5, 1), (d, 0.3)]); t = c.poisson_times(lam, n, r); G = [pk(c.burst(0.05, 250, 5000, r.uniform(0.004, 0.012), r, 0.001) + 0.4 * mat.strike(mat.plank(r, 0.25, 0.006, hold=0.03, dur=0.05), 0.0006)[:c.secs(0.05)]) for _ in range(12)]; fl = c.scatter(n, G, t, r, r.uniform(0.25, 1, len(t)), 0, (0.7, 1.3), False); return mixdown(d + 0.4, [(fl, 0.0, 1.0), (pitch(rec('earshot/tape-peel'), 0.5)[:n], 0.0, 0.30), (pitch(rec('earshot/cloth-flag'), 0.8)[:n], 0.0, 0.35)] + [(_nail(0, rng('shn', i, k)), r.uniform(0, d * 0.8), 0.22) for k in range(2)], r, 1.2, 0.12, 0.5)


fam('shingles_rip', 3, _shingle, 88, 6, 'roof')


# ---------------------------------------------------------------- glass

def glass_break(r, size, tempered=False):
    """size 0..1. Crack, the pane letting go, pieces landing and settling."""
    dur = 1.0 + 1.6 * size; n = c.secs(dur); x = np.zeros(n)
    pane = c.modal(0.5, np.exp(r.uniform(np.log(160 / (0.4 + size)), np.log(5200), 34)), np.exp(r.uniform(np.log(0.03), np.log(0.22), 34)), r.uniform(0.2, 1, 34), r); c.add(x, pk(mat.strike(pane, 0.0001)), 0.0, 0.8); c.add(x, pk(c.burst(0.06, 2000, 17000, 0.004, r)), 0.0, 0.7); c.add(x, mat.earth(r, 95 - 30 * size, 0.2), 0.0, 0.25 + 0.4 * size)
    if tempered:
        G = [mat.shard(r, r.uniform(0.012, 0.02), 0.004, 0.06, 0.03) for _ in range(40)]; k = c.poisson_times(3400 * np.exp(-np.arange(n) / SR / 0.16) + 900 * np.exp(-((np.arange(n) / SR - 0.42) / 0.20) ** 2), n, r); x += 0.5 * pk(c.scatter(n, G, k, r, r.pareto(2.4, len(k)).clip(0, 5) + 0.1, 0, (0.7, 1.5), False)); return x
    G = [mat.shard(r, np.exp(r.uniform(np.log(0.022), np.log(0.05 + 0.07 * size))), 0.003, 0.32, 0.13) for _ in range(40)]; k = np.concatenate([r.exponential(0.035, int(30 + 60 * size)), 0.28 + r.gamma(3, 0.07 + 0.08 * size, int(26 + 80 * size)), 0.5 + r.gamma(2.2, 0.16 + 0.15 * size, int(14 + 34 * size))]); a = r.pareto(1.8, len(k)).clip(0, 6) * 0.14 + 0.03; x += pk(c.scatter(n, G, k * SR, r, a, 0, (0.6, 1.4), False)) * 0.9
    return x


def _gsmall(i, r):
    return mixdown(1.7, [(glass_break(r, 0.15 + 0.08 * i), 0.0, 1.0), (rec(K + 'impactGlass_%s_00%d' % (('light', 'medium', 'medium', 'heavy')[i], i)), 0.0, 0.55)], r, 1.1, 0.10, 0.5)


def _glarge(i, r):
    a = rec('earshot/glass-break' if i % 2 == 0 else 'mediacut/031-glass-break' if i == 1 else 'mediacut/032-glass-break'); return mixdown(3.0, [(glass_break(r, 0.7 + 0.1 * i), 0.0, 1.0), (rec(K + 'impactGlass_heavy_00%d' % i), 0.0, 0.5), (pitch(a, (0.8, 0.85, 0.9, 0.7)[i]), 0.004, 0.5)], r, 1.2, 0.14, 0.7)


fam('glass_small', 4, _gsmall, 88, 4, 'glass', caption='Glass breaks', priority=4)
fam('glass_large', 4, _glarge, 98, 6, 'glass', caption='A window blows in', priority=6)
fam('glass_side_window', 2, lambda i, r: mixdown(1.6, [(glass_break(r, 0.5, True), 0.0, 1.0), (rec(K + 'impactGlass_medium_00%d' % (i + 2)), 0.0, 0.4)], r, 1.2, 0.08, 0.3), 96, 3, 'glass', caption='Side window shatters', priority=6)


def _tinkle(i, r):
    n = c.secs(1.1); G = [mat.shard(r, np.exp(r.uniform(np.log(0.02), np.log(0.06))), 0.003, 0.3, 0.14) for _ in range(16)]; k = r.gamma(2, 0.16, int(r.integers(7, 16))); return mat.outdoors(c.scatter(n, G, k * SR, r, r.uniform(0.15, 1, len(k)), 0, (0.7, 1.4), False), r, 0.08, 0.02, 0.4)


fam('glass_tinkle', 3, _tinkle, 68, 3, 'glass')


def _wcrack(i, r):
    """Laminated windshield starring: sharp ticks that run, no falling pieces."""
    n = c.secs(0.6); t = np.concatenate([[0.0], np.cumsum(r.gamma(1.4, 0.028, 9 + 3 * i))]); x = np.zeros(n); f = np.exp(r.uniform(np.log(260), np.log(7000), 40)); g = c.modal(0.12, f, np.clip(2.2 / (0.05 * f), 0.004, 0.07), r.uniform(0.2, 1, 40), r)
    for k, q in enumerate(t[t < 0.5]):
        c.add(x, pk(mat.strike(g, 0.00005)) + 0.6 * np.pad(pk(c.burst(0.02, 3000, 16000, 0.001, r)), (0, len(g)))[:len(g) + 2][:len(mat.strike(g, 0.00005))], q, 1.0 if k == 0 else r.uniform(0.08, 0.45))
    return x


fam('windshield_crack', 3, _wcrack, 84, 2, 'glass', caption='The windshield cracks', priority=5)


# ---------------------------------------------------------------- masonry, doors, frames

def _brick(i, r):
    d = 1.2 + 0.5 * i; irs = [mat.strike(mat.stone(r, r.uniform(0.05, 0.12), 0.14), 0.0005) for _ in range(10)]; f = mat.debris_fall(d, r, irs, 12 + 14 * i, 0.0, 0.3 + 0.14 * i, 0.0004); th = mat.debris_fall(d, r, [mat.earth(r, r.uniform(62, 110), 0.2) for _ in range(6)], 8 + 9 * i, 0.0, 0.3 + 0.14 * i, 0.002)
    return mixdown(d + 0.3, [(f, 0.0, 1.0), (th, 0.0, 0.9), (mat.dust(d, r, 300, 5000, 0.06, 0.25 + 0.12 * i), 0.0, 0.30), (pitch(rec(K + 'impactMining_00%d' % i), 0.75), 0.02, 0.5), (rec('earshot/break-rock'), 0.05, 0.35)], r, 1.5, 0.14, 0.7)


fam('brick_fall', 4, _brick, 94, 6, 'masonry')


def _garage(i, r):
    """A sectional steel door sucked out of its tracks: panels boom, hinges bend, rollers jump."""
    d = 2.4; n = c.secs(d); big = lambda: pk(warp(c.conv(mat.sheet(r, 4.5, 0.0006, (0.9, 0.18), 1.1, 31, 2.2, 0.0, 1.0, 1.0), c.force(r.uniform(0.0008, 0.004))), r, 0.07, (1, 4))); parts = [(groan(r, 1.0, 18, 60, 95), 0.0, 0.45)] + [(big(), t, g) for t, g in ((0.12, 0.35), (0.42, 0.5), (0.78, 0.75), (1.02, 1.0), (1.3, 0.6), (1.75, 0.4))]
    parts += [(mat.creak(r, 0.7, np.linspace(60, 190, c.secs(0.7)), [310, 620, 1080, 1850, 3000], [0.06, 0.05, 0.04, 0.02, 0.015]), 0.35, 0.35), (_rip(0, rng('garip', i)), 0.95, 0.5), (pitch(rec('earshot/garage_door-open')[:c.secs(1.2)], 0.8), 0.3, 0.25)] + [(mat.strike(mat.beam_steel(r, 0.3, 0.02, 0.3, 0.4), 0.0002), t, 0.25) for t in r.uniform(0.9, 2.0, 6)]
    return mixdown(d + 0.6, parts, r, 1.7, 0.20, 1.0)


fam('garage_buckle', 2, _garage, 104, 10, 'structure', caption='The garage door buckles', priority=6)


def _barn(i, r):
    d = (4.2, 5.0, 3.6, 5.6)[i]; b = (92, 118, 142, 80)[i]; parts = [(groan(r, d, (11, 14, 18, 9)[i], (46, 62, 88, 40)[i], b, 0.20, 1.6), 0.0, 1.0), (groan(r, d * 0.7, 26, 110, b * 1.9, 0.18, 1.3), d * 0.28, 0.42)]
    for _ in range(int(3 + 2 * i % 4)):
        parts.append((_crack(0, rng('barnc', i, r.integers(999))), r.uniform(d * 0.35, d * 0.95), r.uniform(0.10, 0.30)))
    parts.append((c.lowpass(c.noise(c.good(c.secs(d)), curve([(25, 0), (60, 0), (120, -10), (300, -34)]), r)[:c.secs(d)], 300) * np.linspace(0.2, 1, c.secs(d)), 0.0, 0.22)); return mixdown(d + 0.7, parts, r, 1.4, 0.24, 1.2)


fam('barn_groan', 4, _barn, 92, 14, 'structure', caption='The frame groans', priority=6)


def _strain(level):
    """Bed for a structure being loaded: play by how close its worst joint is to failing."""
    r = rng('structure_strain', level); n = c.secs(12.0); x = np.zeros(n); k = 7 if level == 'light' else 16
    for q in range(k):
        d = r.uniform(0.5, 1.8); b = r.uniform(120, 330); y = groan(r, d, r.uniform(18, 60), r.uniform(50, 150), b, 0.2, 1.2, np.sin(np.pi * np.linspace(0, 1, c.secs(d))) ** 1.4); c.add_wrap(x, pk(y), r.uniform(0, 12), r.uniform(0.25, 1.0))
    for q in range(5 if level == 'light' else 22):
        y = pk(mat.strike(mat.plank(r, r.uniform(0.6, 2.0), 0.04, hold=0.12, dur=0.3), 0.0004)); c.add_wrap(x, y, r.uniform(0, 12), r.uniform(0.05, 0.35))
    ir = c.ir_space(0.7, 0.6, 0.3, r, 1, 0.004); return c.unit(x) + 0.35 * c.unit(c.conv(x, ir, True))


add('structure_strain_light', lambda: _strain('light'), E, 'structure', 62, 9, loop=True, quality=0.38, demand=0.6)
add('structure_strain_heavy', lambda: _strain('heavy'), E, 'structure', 82, 12, loop=True, quality=0.40, demand=0.95)


def _collapse(kind, i):
    """Strain, first break, the run of failures, the mass arriving, then settling and dust."""
    r = rng('collapse', kind, i); d = {'house': 6.8, 'barn': 7.6, 'shed': 3.6}[kind]; big = {'house': 0.8, 'barn': 1.0, 'shed': 0.45}[kind]; t0 = d * 0.16; t1 = d * 0.44; parts = [(groan(r, t0 * 1.5, 16, 75, 100 / big ** 0.4), 0.0, 0.35), (_beam(0, rng('cb', kind, i)), max(0.0, t0 - 1.2), 0.55)]
    n = c.secs(d); lam = (18 + 22 * big) * c.adsr(n, [(0, 0), (t0, 0.15), (t1, 1.0), (t1 + 0.6, 0.55), (d * 0.8, 0.10), (d, 0)]); G = [pk(q) for q in [_crack(0, rng('cc', kind, i, k))[:c.secs(0.9)] for k in range(5)] + [_splinter(0, rng('cs', kind, i, k)) for k in range(3)] + [mat.strike(mat.plank(r, r.uniform(0.6, 2.2), 0.045, hold=0.18, dur=0.4), 0.0008) for _ in range(8)]]
    if kind != 'house':
        G += [pk(_clang(k, rng('ct', kind, i, k))[:c.secs(1.2)]) * 0.8 for k in range(3)] + [pk(_rip(0, rng('cr', kind, i)))]
    else:
        G += [pk(glass_break(r, 0.5)) * 0.6, pk(_brick(1, rng('cbk', i))) * 0.9]
    t = c.poisson_times(lam, n, r); parts.append((c.scatter(n + SR, G, t, r, r.pareto(1.8, len(t)).clip(0, 4) * 0.4 + 0.25, 0, (0.72, 1.15), False), 0.0, 1.0))
    for (at, f, g) in ((t1, 34, 1.0), (t1 + 0.24, 42, 0.7), (t1 + 0.62, 38, 0.8), (t1 + 1.1, 50, 0.4)):
        parts.append((mat.earth(r, f, 0.7), at, g * big * 0.95))
    m = c.secs(d - t0); rum = c.noise(c.good(m), curve([(24, -4), (45, 0), (110, -1), (260, -6), (700, -14), (2000, -26)]), r)[:m] * c.adsr(m, [(0, 0), (t1 - t0, 1), (t1 - t0 + 0.7, 0.6), (d - t0, 0)]); parts.append((rum, t0, 0.55 * big)); parts.append((mat.dust(d - t1, r, 300, 6000, 0.25, 1.0), t1, 0.22)); parts.append((mat.debris_fall(d - t1, r, G[5:12], 22 * big, 0.6, 1.3), t1, 0.28)); return mixdown(d + 0.6, parts, r, 2.0, 0.24, 1.4)


for _k, _n, _s, _rad in (('house', 2, 114, 22), ('barn', 2, 116, 26), ('shed', 2, 106, 14)):
    for _i in range(_n):
        add('collapse_%s_%02d' % (_k, _i + 1), (lambda k=_k, i=_i: _collapse(k, i)), E, 'structure', _s, _rad, family='collapse_' + _k, priority=9, caption='A building collapses', quality=0.42)


def _rooflift(i, r):
    d = 2.6; parts = [(groan(r, 1.1, 20, 90, 110), 0.0, 0.5), (_sheath(0, rng('rl', i)), 0.8, 0.7), (_beam(0, rng('rlb', i))[c.secs(0.9):], 1.0, 0.8), (_rip(0, rng('rlr', i)), 1.15, 0.45)] + [(_nail(0, rng('rln', i, k)), r.uniform(0.7, 1.5), 0.3) for k in range(6)]; n = c.secs(1.5); wh = c.shape_t(r.standard_normal(n), curve([(40, -4), (110, 0), (300, 0), (800, -6), (2500, -16)]))[:n] * c.adsr(n, [(0, 0), (0.4, 1), (1.5, 0)]); parts.append((wh, 1.1, 0.55)); return mixdown(d + 0.6, parts, r, 1.8, 0.22, 1.2)


fam('roof_lift', 2, _rooflift, 110, 16, 'structure', caption='A roof tears loose', priority=8)


def _bin(i, r):
    """Empty grain bin going oval: slow giant oil-can booms."""
    parts = [(warp(pk(c.conv(mat.sheet(r, 12, 0.0012, (2.2, 0.4), 2.2, 24, 4.0, 0.0, 1.3, 1.3), c.force(r.uniform(0.002, 0.006)))), r, 0.10, (0.8, 3)), t, g) for t, g in ((0.0, 0.7), (0.55, 1.0), (1.3, 0.8))]; parts.append((mat.creak(r, 1.6, np.linspace(24, 95, c.secs(1.6)), [150, 290, 520, 910, 1600], [0.12, 0.09, 0.06, 0.04, 0.02]), 0.2, 0.35)); return mixdown(3.4, parts, r, 1.5, 0.25, 1.4)


fam('bin_buckle', 2, _bin, 104, 18, 'structure', priority=5)


# ---------------------------------------------------------------- trees and poles

def _limb(i, r):
    irs = [mat.plank(r, r.uniform(0.8, 2.0), 0.09, e=8e9, rho=750, hold=0.09, dur=0.3, eta=0.05) for _ in range(6)]; tc = r.uniform(0.05, 0.3); n = c.secs(1.5); lv = c.bandpass(r.standard_normal(n), 900, 7500, 1) * c.adsr(n, [(0, 0), (tc, 0.05), (tc + 0.25, 1), (1.0, 0.4), (1.5, 0)]) * np.clip(1 + 0.6 * lfo(c.good(n), r, 6, 40, 0.1)[:n], 0, 3); return mixdown(1.8, [(mat.fracture(0.9, tc, r, irs, 24, 70, 1.0, (0.00008, 0.0005)), 0.0, 1.0), (pitch(rec('earshot/twigs-snap'), 0.55), max(0, tc - 0.05), 0.5), (lv, 0.0, 0.30), (mat.earth(r, 66, 0.3), tc + r.uniform(0.7, 0.95), 0.45)], r, 1.4, 0.18, 0.9)


fam('limb_snap', 4, _limb, 94, 9, 'tree')


def _trunk(i, r):
    d = 1.9; irs = [mat.plank(r, r.uniform(2.5, 5.0), 0.30, e=8e9, rho=800, hold=0.25, dur=0.7, eta=0.05) for _ in range(6)]; tc = r.uniform(0.7, 1.1); return mixdown(d + 0.8, [(groan(r, tc * 1.05, 14, 60, 90, 0.25), 0.0, 0.5), (mat.fracture(d, tc, r, irs, 60, 130, 1.0, (0.00010, 0.0008)), 0.0, 1.0), (pitch(rec('earshot/tree-fall')[c.secs(0.4):c.secs(2.4)], 0.75), tc - 0.2, 0.45), (wood_hit(r, 1.0), tc, 0.6), (mat.earth(r, 48, 0.5), tc, 0.65)], r, 1.9, 0.24, 1.3)


fam('trunk_crack', 3, _trunk, 108, 14, 'tree', caption='A tree cracks', priority=5)


def _treefall(i, r):
    d = 2.6; n = c.secs(d); w = c.shape_t(r.standard_normal(n), curve([(120, -14), (400, -3), (1200, 0), (4000, -3), (9000, -14)]))[:n] * c.adsr(n, [(0, 0), (0.9, 0.35), (1.55, 1), (1.75, 0.8), (2.6, 0)]) * np.clip(1 + 0.5 * lfo(c.good(n), r, 5, 40, 0.1)[:n], 0, 3); br = mat.fracture(1.1, 0.2, r, [mat.plank(r, r.uniform(0.3, 1.0), 0.04, hold=0.06, dur=0.2) for _ in range(6)], 10, 110, 0.7); return mixdown(d + 0.7, [(w, 0.0, 0.7), (br, 1.5, 0.8), (mat.earth(r, 38, 0.8), 1.6, 1.0), (mat.earth(r, 47, 0.5), 1.78, 0.6), (pitch(rec('earshot/tree-fall')[c.secs(2.0):c.secs(5.0)], 0.85), 0.5, 0.4)], r, 1.7, 0.24, 1.3)


fam('tree_fall', 2, _treefall, 106, 16, 'tree', caption='A tree comes down', priority=6)


def _uproot(i, r):
    d = 3.0; n = c.secs(d); t = c.poisson_times(26 * c.adsr(n, [(0, 0.1), (1.6, 1), (2.4, 0.4), (3.0, 0)]), n, r); G = [pk(c.lowpass(mat.fracture(0.25, 0.03, r, [mat.plank(r, r.uniform(0.3, 1.2), 0.03, hold=0.04, dur=0.12, eta=0.09)] * 2, 3, 12, 1.0, (0.0005, 0.002)), 1500, 1)) for _ in range(8)]; roots = c.scatter(n, G, t, r, r.pareto(2, len(t)).clip(0, 4) * 0.5 + 0.2, 0, (0.6, 1.3), False)
    soil = c.shape_t(r.standard_normal(n), curve([(40, -2), (90, 0), (260, -2), (700, -10), (2500, -22)]))[:n] * c.adsr(n, [(0, 0), (1.2, 0.5), (2.0, 1), (3.0, 0)]) * np.clip(1 + 0.7 * lfo(c.good(n), r, 3, 22, 0.1)[:n], 0, 3); return mixdown(d + 0.6, [(roots, 0.0, 1.0), (soil, 0.0, 0.75), (groan(r, 2.0, 9, 32, 70, 0.3), 0.1, 0.45), (mat.debris_fall(2.0, r, [mat.earth(r, r.uniform(80, 160), 0.12) for _ in range(6)], 26, 0.3, 0.8), 1.0, 0.4), (mat.earth(r, 36, 0.8), 2.0, 0.8)], r, 1.6, 0.18, 1.0)


fam('tree_uproot', 2, _uproot, 100, 13, 'tree', caption='Roots tear from the ground', priority=5)


def _pole(i, r):
    irs = [mat.plank(r, r.uniform(4, 8), 0.26, hold=0.45, dur=0.9, eta=0.02) for _ in range(5)]; tc = 0.35 + 0.2 * i; wires = [(_whip(k, rng('pw', i, k)), tc + 0.08 + 0.12 * k, 0.35) for k in range(2)]; return mixdown(3.0, [(groan(r, tc, 20, 90, 110), 0.0, 0.4), (mat.fracture(1.4, tc, r, irs, 34, 90, 1.0, (0.00006, 0.0004)), 0.0, 1.0), (wood_hit(r, 1.0), tc, 0.6), (mat.earth(r, 52, 0.5), tc, 0.5), (mat.earth(r, 44, 0.6), tc + 1.35, 0.9), (mat.strike(mat.plank(r, 5, 0.26, hold=0.3, dur=0.6), 0.002), tc + 1.35, 0.6)] + wires, r, 1.7, 0.22, 1.2)


def _whip(i, r):
    """A tight wire let go: dispersive chirps race along it, then it cuts the air."""
    d = 1.3; n = c.secs(d); t = np.arange(n) / SR; x = np.zeros(n)
    for k in range(5):   # echoes from the far insulator: high notes arrive before low ones
        t0 = 0.02 + 0.115 * k * r.uniform(0.97, 1.03); u = np.maximum(t - t0, 1e-6); f = np.clip(90 + 26.0 / (u + 0.0032), 90, 9000); y = np.sin(2 * np.pi * np.cumsum(f) / SR) * (t > t0) * np.exp(-u / 0.10) * np.minimum(1, u / 0.0006); x += y * 0.62 ** k
    f = 260 + 1500 * np.exp(-((t - 0.42) / 0.13) ** 2); sw = ck.svf(r.standard_normal(n), f, 3.0, 'band') * np.exp(-((t - 0.42) / 0.16) ** 2); s = c.modal(0.8, [128, 257, 389, 518, 655, 1290], [0.6, 0.5, 0.4, 0.3, 0.25, 0.15], [0.6, 1, 0.8, 0.5, 0.4, 0.2], r); return mixdown(d + 0.2, [(x, 0.0, 0.9), (sw, 0.0, 0.5), (s, 0.02, 0.35), (mat.strike(mat.beam_steel(r, 0.25, 0.02, 0.4, 0.4), 0.0002), 0.0, 0.4), (rec('earshot/whip-swish') if i % 2 == 0 else rec('earshot/whoosh_fast-whip'), 0.30, 0.4)], r, 1.2, 0.14, 0.7)


fam('pole_snap', 2, _pole, 106, 14, 'power', caption='A power pole snaps', priority=6)
fam('conductor_whip', 3, _whip, 92, 9, 'power')


def _fence(i, r):
    n = c.secs(1.2); t = np.arange(n) / SR; x = np.zeros(n)
    for k in range(3):
        t0 = 0.004 + 0.07 * k; u = np.maximum(t - t0, 1e-6); f = np.clip(320 + 14.0 / (u + 0.0022), 320, 11000); x += np.sin(2 * np.pi * np.cumsum(f) / SR) * (t > t0) * np.exp(-u / 0.06) * 0.6 ** k
    return mixdown(1.2, [(x, 0.0, 0.8), (c.modal(1.0, np.array([410, 822, 1236, 1655, 2080]) * r.uniform(0.85, 1.2), [0.8, 0.6, 0.5, 0.35, 0.25], [1, 0.7, 0.5, 0.35, 0.2], r), 0.004, 0.5), (mat.strike(mat.plank(r, 0.6, 0.09, hold=0.07, dur=0.2), 0.0006), 0.0, 0.45)], r, 1.0, 0.10, 0.5)


fam('fence_ping', 3, _fence, 80, 5, 'fence')


# ---------------------------------------------------------------- debris arriving

def _dbody(size):
    def f(i, r):
        s = ('small', 'medium', 'large').index(size); x = [(mat.strike(mat.panel(r, (190, 104, 62)[s] * r.uniform(0.85, 1.15), ((0.10, 0.03), (0.22, 0.05), (0.40, 0.07))[s], 0.6, 1, (0.6, 0.45, 0.4)[s]), (0.00012, 0.0004, 0.0009)[s]), 0.0, 1.0)]
        if s:
            x += [(c.conv(mat.sheet(r, 1.0, 0.0008, (0.35 + 0.2 * s, 0.10), 0.6, 84 - 14 * s, 1.0), c.force(0.0004 * s)), 0.001, 0.30 + 0.12 * s), (wood_hit(r, 0.4 * s), 0.0, 0.45), (mat.earth(r, 60 - 8 * s, 0.35), 0.0, 0.3 * s)]
        else:
            x += [(mat.strike(mat.stone(r, r.uniform(0.012, 0.03)), 0.0001), 0.0, 0.5)]
        if s == 2:
            x += [(mat.fracture(0.4, 0.01, r, [mat.plank(r, r.uniform(0.3, 1.0), 0.04, hold=0.08, dur=0.25) for _ in range(4)], 2, 40), 0.0, 0.5), (pitch(rec(K + 'impactMetal_heavy_00%d' % i), 0.62), 0.0, 0.5), (mat.debris_fall(0.8, r, [mat.strike(mat.plank(r, 0.2, 0.02, hold=0.05, dur=0.12), 0.0004) for _ in range(4)], 6, 0.08, 0.2), 0.05, 0.25)]
        return mixdown((0.35, 0.8, 1.3)[s], x, r, (0.9, 1.2, 1.7)[s], 0.10, 0.4, 0.03)
    return f


def _dglass(size):
    def f(i, r):
        s = ('small', 'medium', 'large').index(size); fr = np.exp(r.uniform(np.log((420, 230, 120)[s]), np.log(7000), 44)); g = c.modal(0.18, fr, np.clip(2.2 / (0.05 * fr), 0.004, 0.11), (fr / 900) ** -0.2 * r.uniform(0.2, 1, 44), r); x = [(mat.strike(g, (0.00006, 0.00018, 0.0005)[s]), 0.0, 1.0), (rec(K + 'impactGlass_%s_00%d' % (('light', 'medium', 'heavy')[s], (i + 1) % 5)), 0.0, 0.30 + 0.12 * s)]
        if s == 2:
            x += [(_wcrack(2, rng('dg', i)), 0.0, 0.7), (mat.earth(r, 70, 0.25), 0.0, 0.5)]
        return mixdown((0.3, 0.5, 0.9)[s], x, r, (0.9, 1.1, 1.5)[s], 0.05, 0.2, 0.01)
    return f


def _dground(size):
    def f(i, r):
        s = ('small', 'medium', 'large').index(size); f0 = (120, 78, 46)[s]; x = [(mat.earth(r, f0 * r.uniform(0.85, 1.15), (0.15, 0.3, 0.6)[s]), 0.0, 1.0), (mat.dust((0.2, 0.5, 1.0)[s], r, 400, 6000, 0.01, (0.04, 0.10, 0.22)[s]), 0.0, 0.35)]; q = i % 3
        if q == 0:
            x.append((wood_hit(r, (0.2, 0.5, 0.95)[s]), 0.0, 0.7)); x.append((mat.strike(mat.plank(r, (0.4, 1.2, 2.6)[s], (0.02, 0.04, 0.09)[s], hold=0.12, dur=0.4), 0.001), 0.0, 0.5))
        elif q == 1:
            x.append((c.conv(tin_ir(r, 0.8, 0.5), c.force((0.0003, 0.0008, 0.002)[s])), 0.0, 0.55))
        else:
            x.append((mat.debris_fall(0.5, r, [mat.strike(mat.stone(r, r.uniform(0.02, 0.06), 0.1), 0.0004) for _ in range(5)], (3, 7, 14)[s], 0.0, 0.12), 0.0, 0.7))
        b = r.uniform(0.16, 0.34); x.append((mat.earth(r, f0 * 1.15, 0.2), b, 0.35)); return mixdown((0.5, 0.9, 1.6)[s], x, r, (0.8, 1.2, 1.7)[s], 0.12, 0.6, 0.04)
    return f


for _z, _sp, _rd in (('small', 74, 3), ('medium', 90, 5), ('large', 106, 9)):
    fam('debris_body_' + _z, 4, _dbody(_z), _sp + 4, _rd, 'debris', energyJ={'small': 4, 'medium': 60, 'large': 900}[_z], priority=6 if _z == 'large' else 3)
    fam('debris_glass_' + _z, 3, _dglass(_z), _sp + 2, _rd - 1, 'debris', energyJ={'small': 3, 'medium': 40, 'large': 500}[_z], priority=5 if _z == 'large' else 3)
    fam('debris_ground_' + _z, 4, _dground(_z), _sp, _rd, 'debris', energyJ={'small': 20, 'medium': 400, 'large': 6000}[_z])
