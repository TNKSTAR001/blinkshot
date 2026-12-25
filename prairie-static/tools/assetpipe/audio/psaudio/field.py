"""The district on foot: boots on every surface, buildings' doors, evening insects and birds, a windmill, the town siren.
Each step is a heel, a roll and a toe; recorded steps give the body, modelled grit, stalks, water and boards give the surface."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .found import loop_from, pitch, rec
from .lib import add
from .rain import bubble
from .wind import CAB, OPEN, flow, gust, howl

E, W = 'Effects', 'Weather'
K = 'kenney/impact-sounds/'
S = 'earshot/'


def pk(x):
    return x / (np.max(np.abs(x)) + 1e-9)


def cut(x, sec, out=0.06):
    """First part of a recording, faded rather than chopped."""
    x = x[:c.secs(sec)].copy(); w = min(len(x), c.secs(out)); x[-w:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(w) / w); return x


def grains(r, dur, env, rate, make, count=24, pitch_=(0.7, 1.4), sizes=2.0, floor=0.06):
    n = c.secs(dur); G = [pk(make()) for _ in range(count)]; t = c.poisson_times(rate * env, n, r); return c.scatter(n, G, t, r, np.minimum(r.pareto(sizes, len(t)) * 0.28 + floor, 1.0), 0.0, pitch_, False)


def two(dur, heel, toe, at=0.115):
    """Contact envelope of heel then ball of the foot."""
    n = c.secs(dur); t = np.arange(n) / SR; end = np.clip((dur - t) / 0.06, 0, 1); return end * (heel * np.exp(-((t - 0.018) / 0.020) ** 2) + 0.55 * np.exp(-((t - at * 0.6) / 0.045) ** 2) * min(heel, toe) + toe * np.exp(-((t - at - 0.02) / 0.034) ** 2))


# ---------------------------------------------------------------- boots

def boot(r, soft):
    """Rubber sole and body weight: a short dull knock, duller on soft ground."""
    y = mat.earth(r, (104 if not soft else 78) * r.uniform(0.92, 1.08), 0.16, soft); return c.lowpass(y, 1500 if not soft else 750, 1)


STEP_EQ = {'': curve([(60, 0), (4500, 0), (8000, -4), (14000, -11)]), 'asphalt': curve([(60, -1), (2500, 0), (5000, -4), (9000, -10), (15000, -20)]), 'dirt': curve([(60, 0), (1500, 0), (4000, -5), (9000, -13), (15000, -24)]), 'grass': curve([(60, -3), (150, 0), (6000, 0), (10000, -3), (15000, -9)])}


def step(surface, i):
    r = rng('step', surface, i); d = 0.42; e = two(d, 1.0, r.uniform(0.5, 0.8), r.uniform(0.09, 0.13)); at = 0.10 + 0.02 * r.random(); x = np.zeros(c.secs(d + 0.1)); p = r.uniform(0.92, 1.08); wet = surface.endswith('_wet'); base = surface.replace('_wet', '')

    def put(y, t, g):
        c.add(x, pk(y), t, g)
    scuff = c.shape_t(r.standard_normal(c.secs(0.12)), curve([(400, -18), (1200, -4), (2800, 0), (6000, -6), (12000, -18)])) * c.adsr(c.secs(0.12), [(0, 0), (0.03, 1), (0.12, 0)])
    if base == 'asphalt':
        put(pitch(rec(K + 'footstep_concrete_00%d' % i), 0.95 * p), 0.0, 0.8); put(cut(pitch(rec(S + 'step-stone'), p * 0.95), 0.22), 0.0, 0.32); put(boot(r, 0), 0.0, 0.42); put(boot(r, 0), at, 0.22); put(scuff, at + 0.01, 0.10); put(grains(r, d, e, 420, lambda: mat.stone(r, r.uniform(0.004, 0.010), 0.03)), 0.0, 0.13)
    elif base == 'gravel':
        put(grains(r, d, e, 1500, lambda: mat.stone(r, r.uniform(0.007, 0.026), 0.05), 40, (0.7, 1.4), 1.8), 0.0, 0.85); put(pitch(rec(S + ('step-gravel' if i % 2 == 0 else 'step-pebbles')), p * 0.96), 0.0, 0.62); put(boot(r, 1), 0.0, 0.40); put(grains(r, d, e, 2600, lambda: c.burst(0.012, 1200, 9000, 0.0012, r)), 0.0, 0.25)
    elif base == 'dirt':
        put(pitch(rec(K + 'footstep_carpet_00%d' % i), p * 0.92), 0.0, 0.7); put(cut(pitch(rec(S + 'step-lawn'), p), 0.3), 0.0, 0.35); put(boot(r, 1), 0.0, 0.6); put(grains(r, d, e, 900, lambda: c.burst(0.015, 700, 6000, 0.002, r)), 0.0, 0.20); put(scuff, at, 0.07)
    elif base == 'grass':
        n = c.secs(d); sw = c.shape_t(r.standard_normal(n), curve([(500, -26), (1500, -8), (3500, 0), (7000, -2), (14000, -14)]))[:n] * e * np.clip(1 + 0.6 * lfo(c.good(n), r, 15, 90, 0.0)[:n], 0, 3); put(sw, 0.0, 0.42); put(pitch(rec(K + 'footstep_grass_00%d' % i), p), 0.0, 0.8); put(pitch(rec(S + 'step-grass'), p), 0.0, 0.22); put(boot(r, 1), 0.0, 0.35); put(grains(r, d, e, 520, lambda: c.burst(0.010, 1800, 10000, 0.0012, r)), 0.0, 0.18)
    elif base == 'wheat':
        put(grains(r, d, e, 700, lambda: mat.plank(r, r.uniform(0.05, 0.12), 0.003, e=6e9, rho=300, hold=0.012, dur=0.03, rough=0.7), 40, (0.7, 1.6), 1.7), 0.0, 0.8); put(cut(pitch(rec(S + 'step-leaves'), 0.85 * p), 0.42), 0.0, 0.26); n = c.secs(d); br = c.shape_t(r.standard_normal(n), curve([(700, -24), (2200, -4), (4500, 0), (9000, -4), (16000, -16)]))[:n] * c.adsr(n, [(0, 0.2), (0.05, 0.6), (0.20, 0.35), (0.32, 1), (0.42, 0)]) * np.clip(1 + 0.8 * lfo(c.good(n), r, 20, 120, 0.0)[:n], 0, 3); put(br, 0.0, 0.34); put(boot(r, 1), 0.0, 0.38)
    elif base == 'mud':
        n = c.secs(d); sq = c.bandpass(r.standard_normal(n), 250, 3800, 1) * (e + 0.7 * np.exp(-((np.arange(n) / SR - 0.30) / 0.05) ** 2)) * np.clip(1 + 0.9 * lfo(c.good(n), r, 18, 80, 0.0)[:n], 0, 3); put(sq, 0.0, 0.62); put(pitch(rec(S + 'step-mud'), p * 0.88), 0.0, 0.42); put(boot(r, 1), 0.0, 0.75)
        for _ in range(9):
            put(bubble(r, r.uniform(260, 1100), r.uniform(0.012, 0.04), r.uniform(0.5, 1.6)), r.uniform(0.0, 0.33), r.uniform(0.05, 0.28))
        put(np.concatenate([np.zeros(4), mat.strike(mat.earth(r, 180, 0.08, 1), 0.002)]), 0.31, 0.22)   # the sole letting go
    elif base == 'wood':
        b = mat.strike(mat.plank(r, r.uniform(1.1, 1.8), 0.028, hold=0.14, dur=0.35, eta=0.05), 0.0028); put(b, 0.0, 0.75); put(mat.strike(mat.plank(r, r.uniform(1.1, 1.8), 0.028, hold=0.12, dur=0.3, eta=0.05), 0.004), at, 0.34); put(pitch(rec(K + 'footstep_wood_00%d' % i), p * 0.9), 0.0, 0.6); put(pitch(rec(S + 'step-floorboard'), p * 0.92), 0.0, 0.38); put(boot(r, 0), 0.0, 0.32); put(scuff, at, 0.06)
        if i in (1, 4):
            put(mat.creak(r, 0.22, np.linspace(38, 62, c.secs(0.22)), [420, 730, 1240, 2100], [0.03, 0.022, 0.014, 0.010]), 0.12, 0.12)
    elif base == 'metal':
        put(mat.strike(mat.panel(r, r.uniform(120, 165), (0.24, 0.07), 0.45, 0.8, 0.3), 0.0016), 0.0, 0.7); put(mat.strike(mat.beam_steel(r, r.uniform(0.5, 0.8), 0.03, 0.35, 0.45), 0.0012), 0.0, 0.22); put(pitch(rec(S + 'step-metal'), p * 0.95), 0.0, 0.6); put(mat.strike(mat.panel(r, 150, (0.18, 0.05), 0.35, 0.8, 0.3), 0.0025), at, 0.32); put(boot(r, 0), 0.0, 0.25)
    elif base == 'water':
        put(c.shape_t(r.standard_normal(c.secs(0.3)), curve([(250, -14), (700, -3), (2000, 0), (6000, -3), (13000, -12)])) * c.adsr(c.secs(0.3), [(0, 0), (0.012, 1), (0.08, 0.35), (0.3, 0)]), 0.0, 0.6); put(cut(pitch(rec(S + 'step-puddle'), p * 0.9), 0.42), 0.0, 0.55); put(boot(r, 1), 0.0, 0.35)
        for _ in range(26):
            put(bubble(r, np.exp(r.uniform(np.log(500), np.log(4200))), r.uniform(0.006, 0.02), 0.5), 0.01 + r.gamma(2, 0.05), r.uniform(0.03, 0.2))
    x = c.shape_t(x, STEP_EQ.get(base, STEP_EQ['']))[:len(x)]
    if wet:
        put(c.burst(0.05, 1300, 11000, 0.008, r, 0.002), 0.004, 0.24); put(c.burst(0.05, 900, 8000, 0.012, r, 0.004), at + 0.01, 0.15)
        for _ in range(8):
            put(bubble(r, np.exp(r.uniform(np.log(900), np.log(5000))), r.uniform(0.005, 0.012), 0.5), r.uniform(0.0, 0.24), r.uniform(0.03, 0.12))
    return mat.outdoors(c.warm(x, 0.6), r, 0.05, 0.015, 0.22, 0.2) if base != 'wood' else mat.room(c.warm(x, 0.6), r, 0.3, 0.10)


STEPS = {'asphalt': 60, 'asphalt_wet': 60, 'gravel': 62, 'dirt': 54, 'grass': 50, 'grass_wet': 51, 'wheat': 56, 'mud': 57, 'wood': 63, 'metal': 68, 'water': 64}
for _s, _l in STEPS.items():
    for _i in range(5):
        add('footstep_%s_%02d' % (_s, _i + 1), (lambda s=_s, i=_i: step(s, i)), E, 'footstep', _l, 1.5, family='footstep_' + _s, quality=0.35)


def _land(kind):
    r = rng('land', kind); x = np.zeros(c.secs(0.9))
    if kind == 'body':
        for (y, t, g) in ((rec(S + 'person-fall'), 0.0, 0.8), (mat.earth(r, 62, 0.4), 0.30, 0.6), (mat.earth(r, 88, 0.3), 0.42, 0.35), (rec(S + 'cloth-rustle'), 0.05, 0.25), (mat.dust(0.5, r, 500, 5000, 0.02, 0.12), 0.32, 0.2)):
            c.add(x, pk(y), t, g)
    else:
        for (y, t, g) in ((rec(S + ('land-dirt' if kind == 'soft' else 'land-concrete')), 0.0, 0.8), (mat.earth(r, 70, 0.3, 1), 0.0, 0.5), (rec('kenney/rpg-audio/cloth2'), 0.02, 0.2), (step('dirt' if kind == 'soft' else 'asphalt', 2), 0.05, 0.35)):
            c.add(x, pk(y), t, g)
    return mat.outdoors(c.warm(x, 0.8), r, 0.06, 0.02, 0.3, 0.2)


add('land_soft', lambda: _land('soft'), E, 'footstep', 66, 2)
add('land_hard', lambda: _land('hard'), E, 'footstep', 70, 2)
add('body_fall', lambda: _land('body'), E, 'footstep', 72, 2, caption='You are knocked down', priority=6)


# ---------------------------------------------------------------- buildings you can enter

def _bdoor(kind):
    r = rng('bdoor', kind); x = np.zeros(c.secs(2.6)); R = lambda n: rec('kenney/rpg-audio/' + n)

    def put(y, t, g):
        c.add(x, pk(y), t, g)
    if kind == 'house_open':
        put(R('doorOpen_1'), 0.0, 0.8); put(rec(S + 'lock-latch')[:c.secs(0.4)], 0.0, 0.3); put(mat.creak(r, 0.7, 30 + 26 * np.sin(np.pi * np.linspace(0, 1, c.secs(0.7))), [520, 960, 1650, 2700], [0.03, 0.02, 0.015, 0.01]), 0.25, 0.16)
    elif kind == 'house_close':
        put(R('doorClose_2'), 0.0, 0.7); put(mat.strike(mat.plank(r, 2.0, 0.042, hold=0.12, dur=0.35), 0.0018), 0.012, 0.7); put(mat.earth(r, 74, 0.25), 0.012, 0.4); put(rec(S + 'lock-latch')[:c.secs(0.3)], 0.03, 0.3)
    elif kind == 'house_slam':
        put(rec(S + 'door-slam'), 0.0, 0.8); put(mat.strike(mat.plank(r, 2.0, 0.042, hold=0.18, dur=0.45), 0.0009), 0.0, 0.8); put(mat.earth(r, 58, 0.35), 0.0, 0.7); put(mat.debris_fall(0.6, r, [mat.shard(r, 0.05) * 0.3, mat.strike(mat.plank(r, 0.3, 0.01, hold=0.04, dur=0.1), 0.0005)], 5, 0.02, 0.15), 0.02, 0.15)
    elif kind in ('barn_slide_open', 'barn_slide_close'):   # hung on rollers in a steel track
        n = c.secs(1.9); v = c.adsr(n, [(0, 0), (0.25, 1), (1.3, 0.9), (1.9, 0.1)]) * np.exp(0.12 * lfo(c.good(n), r, 1, 8)[:n]); roll = mat.scrape(r, 1.9, v, mat.beam_steel(r, 2.6, 0.05, 0.35, 0.4), 900, None, (120, 3500)); put(roll, 0.0, 0.42); put(mat.scrape(r, 1.9, v, mat.plank(r, 3.0, 0.04, hold=0.2, dur=0.4), 260, None, (80, 2500)), 0.0, 0.55); put(mat.creak(r, 1.6, 14 + 14 * v[:c.secs(1.6)], [360, 720, 1300, 2300], [0.05, 0.035, 0.02, 0.012]), 0.1, 0.22)
        for _ in range(12):
            put(mat.strike(mat.panel(r, r.uniform(180, 420), (0.08, 0.03), 0.15), 0.0006), r.uniform(0.1, 1.8), r.uniform(0.04, 0.18))
        put(mat.strike(mat.plank(r, 3.2, 0.05, hold=0.25, dur=0.5), 0.002), 1.88, 0.85); put(mat.earth(r, 60, 0.3), 1.88, 0.5)
    elif kind in ('shed_open', 'shed_close'):
        s = c.conv(mat.sheet(r, 1.6, 0.0006, (0.7, 0.16), 0.9, 70, 1.2), c.force(0.0012)); put(s, 0.0 if kind == 'shed_close' else 0.5, 0.75); put(mat.strike(mat.panel(r, 88, (0.24, 0.06), 0.4), 0.0014), 0.0 if kind == 'shed_close' else 0.5, 0.6); put(rec('kenney/rpg-audio/metalLatch'), 0.02 if kind == 'shed_close' else 0.0, 0.4); put(mat.creak(r, 0.5, np.linspace(22, 48, c.secs(0.5)), [480, 930, 1700, 2900], [0.04, 0.03, 0.018, 0.012]), 0.05, 0.0 if kind == 'shed_close' else 0.3)
    elif kind in ('cellar_open', 'cellar_close'):   # steel-faced storm cellar hatch over a concrete stair
        if kind == 'cellar_open':
            put(mat.creak(r, 1.1, np.linspace(16, 34, c.secs(1.1)), [330, 640, 1150, 2100, 3400], [0.10, 0.07, 0.04, 0.025, 0.015]), 0.1, 0.5); put(rec('kenney/rpg-audio/metalLatch'), 0.0, 0.5); put(mat.strike(mat.sheet(r, 1.6, 0.0025, (0.9, 0.2), 1.1, 95, 0.6), 0.0016), 1.25, 0.8); put(mat.earth(r, 66, 0.3), 1.25, 0.4)
        else:
            put(mat.strike(mat.sheet(r, 1.6, 0.0025, (1.1, 0.22), 1.3, 82, 0.6), 0.0014), 0.0, 0.9); put(mat.earth(r, 50, 0.45), 0.0, 0.8); put(rec(S + 'gate-metal')[:c.secs(0.9)], 0.0, 0.35); put(rec('wyzowl/mechanical/mechanical-lock-heavy'), 0.42, 0.4); put(mat.strike(mat.beam_steel(r, 0.5, 0.03, 0.3, 0.4), 0.0004), 0.5, 0.2)
    return mat.room(c.warm(x, 0.9), r, 0.45 if 'cellar' not in kind else 0.9, 0.16 if 'cellar' not in kind else 0.28)


for _k, _l in (('house_open', 60), ('house_close', 70), ('house_slam', 90), ('barn_slide_open', 76), ('barn_slide_close', 78), ('shed_open', 72), ('shed_close', 80), ('cellar_open', 76), ('cellar_close', 88)):
    add('building_' + _k, (lambda k=_k: _bdoor(k)), E, 'building', _l, 3, **({'caption': 'A door slams'} if 'slam' in _k else {}))


def _shake(kind):
    """Loose joinery in a rising wind: each gust knocks it against its stop. The game raises the level with gust strength."""
    r = rng('shake', kind); n = c.secs(9.0); x = np.zeros(n); t = 0.0; mood = np.clip(1 + 0.8 * lfo(n, r, 0.15, 1.2), 0.05, 2.5)

    def knock():
        y = np.zeros(c.secs(0.3))
        if kind == 'door':
            c.add(y, pk(mat.strike(mat.plank(r, 2.0, 0.042, hold=0.09, dur=0.25), r.uniform(0.0012, 0.003))), 0.0, 0.8); c.add(y, pk(mat.strike(mat.panel(r, r.uniform(420, 640), (0.05, 0.02), 0.08), 0.0004)), r.uniform(0, 0.004), 0.45)
        else:   # panes chattering in dry putty, sash against frame
            f = np.exp(r.uniform(np.log(260), np.log(4800), 22)); c.add(y, pk(mat.strike(c.modal(0.12, f, np.clip(9.0 / f, 0.006, 0.05), r.uniform(0.2, 1, 22), r), r.uniform(0.0002, 0.0007))), 0.0, 0.9); c.add(y, pk(mat.strike(mat.plank(r, 0.7, 0.03, hold=0.05, dur=0.12), 0.0008)), 0.0, 0.5)
        return y
    G = [knock() for _ in range(24)]
    while t < 8.97:
        g = mood[min(n - 1, c.secs(t))]; c.add_wrap(x, G[int(r.integers(24))], t, g * r.uniform(0.15, 1.0)); t += (0.055 if kind == 'window' else 0.12) * r.gamma(3, 1 / 3) / np.clip(g, 0.3, 2) + 0.018
    return c.conv(x, np.concatenate([[1.0], 0.25 * c.ir_space(0.4, 0.4, 0.2, r, 1, 0.003)]), True)


add('door_rattle', lambda: _shake('door'), E, 'building', 66, 3, loop=True, quality=0.38)
add('window_rattle', lambda: _shake('window'), E, 'building', 64, 3, loop=True, quality=0.40)


# ---------------------------------------------------------------- animals

def _insects():
    """Field and tree crickets and a few katydids around you at dusk. Each animal keeps its own beat, pitch and place."""
    r = rng('insects_dusk'); sec = 16.0; n = c.secs(sec); x = np.zeros((n, 2)); t = np.arange(n) / SR
    for k in range(9):   # field crickets: chirps of three or four pulses
        f = r.uniform(4100, 5000); far = r.uniform(0.12, 1.0) ** 1.5; m = round(r.uniform(1.7, 2.8) * sec); chirps = (np.arange(m) + 0.12 * r.random(m)) * sec / m + r.random() * 2; q = int(r.integers(3, 5)); p = r.uniform(-0.95, 0.95); g = c.secs(0.016); w = np.sin(np.pi * np.arange(g) / g) ** 1.4; pulse = w * np.sin(2 * np.pi * f * (np.arange(g) / SR) * (1 - 0.012 * np.arange(g) / g)); y = np.zeros(n); mute = lfo(n, r, 0.06, 0.3) > -1.0
        for a in chirps:
            if mute[c.secs(a) % n]:
                for j in range(q):
                    c.add_wrap(y, pulse, a + 0.031 * j, (0.7 + 0.1 * j) * r.uniform(0.9, 1.05))
        x += c.pan(c.lowpass(y, 9000 * far + 5200, 1, True) * far, p)
    for k in range(7):   # tree crickets: a soft continuous trill
        f = round(r.uniform(2750, 3250) * sec) / sec; pr = round(r.uniform(38, 52) * sec) / sec; far = r.uniform(0.1, 0.55); a = np.clip(np.sin(2 * np.pi * pr * t + r.uniform(0, 6)), 0, None) ** 0.8; s = np.clip(0.85 + 0.35 * lfo(n, r, 0.06, 0.4), 0, 1.4); x += c.pan(a * s * far * 0.5 * np.sin(2 * np.pi * f * t + 0.6 * lfo(n, r, 0.2, 3)), r.uniform(-1, 1))
    for k in range(3):   # katydids: a dry rasp now and then
        z = c.bandpass(r.standard_normal(n), 6500, 13000, 1, True); y = np.zeros(n)
        for a in np.arange(r.uniform(0, 2), sec, r.uniform(1.6, 3.2)):
            for j in range(int(r.integers(2, 5))):
                g = c.secs(0.05); e = np.sin(np.pi * np.arange(g) / g) * (0.6 + 0.4 * np.sign(np.sin(2 * np.pi * 95 * np.arange(g) / SR))); i0 = c.secs(a + 0.09 * j) % n; seg = np.arange(i0, i0 + g) % n; y[seg] += z[seg] * e
        x += c.pan(y * r.uniform(0.12, 0.3), r.uniform(-1, 1))
    return c.unit(x) + 0.05 * c.noise(n, curve([(60, -14), (200, 0), (500, -6), (2000, -24), (6000, -40)]), r, 2)


add('insects_dusk', _insects, W, 'ambience', 46, 0, loop=True, quality=0.36, note='fade out ahead of the storm: gone when wind passes 9 m/s or rain starts')


def _frogs():
    """Chorus frogs in the ditch: a thumbnail drawn along a comb."""
    r = rng('frogs_chorus'); sec = 14.0; n = c.secs(sec); x = np.zeros((n, 2))
    for k in range(13):
        far = r.uniform(0.15, 1.0) ** 1.6; f = r.uniform(2300, 3100); p = r.uniform(-0.95, 0.95); y = np.zeros(n); per = r.uniform(1.7, 2.7); m = max(4, round(sec / per)); d = r.uniform(0.55, 0.85)
        for j in range(m):
            if r.random() < 0.18:
                continue
            a = (j + 0.15 * r.random()) * sec / m; q = int(r.integers(17, 26)); u = np.linspace(0, 1, q)
            for i in range(q):   # clicks speed up and climb a little
                g = c.secs(0.012); s = np.exp(-np.arange(g) / SR / 0.0022) * np.sin(2 * np.pi * f * (0.92 + 0.12 * u[i]) * np.arange(g) / SR) + 0.35 * np.exp(-np.arange(g) / SR / 0.0016) * np.sin(2 * np.pi * f * 1.52 * np.arange(g) / SR); c.add_wrap(y, s, a + d * (1.35 * u[i] - 0.35 * u[i] ** 2) * 0.95, (0.25 + 0.75 * u[i]) * r.uniform(0.85, 1.1))
        x += c.pan(c.lowpass(y, 3500 + 6000 * far, 1, True) * far, p)
    ir = c.ir_space(0.5, 0.4, 0.2, r, 2, 0.01, 0.05); return c.unit(x) + 0.22 * c.unit(c.conv(x, ir, True)) + 0.04 * c.noise(n, curve([(60, -14), (200, 0), (500, -6), (2000, -24), (6000, -40)]), r, 2)


add('frogs_chorus', _frogs, W, 'ambience', 52, 0, loop=True, quality=0.36, note='near water at dusk; stops with the insects')


def _lark(i):
    """Western meadowlark: a couple of clear whistles, then a fast bubbling tumble. Sung from a fence post some way off."""
    r = rng('meadowlark', i); f0 = r.uniform(2300, 2700); notes = []; t = 0.0
    for k in range((2, 1, 3, 2)[i]):
        f = f0 * (1.18, 0.94, 1.32)[k % 3]; d = r.uniform(0.13, 0.22); notes.append((t, d, f * r.uniform(0.96, 1.0), f * r.uniform(0.88, 1.03), 0.7)); t += d + r.uniform(0.03, 0.07)
    for k in range((7, 9, 6, 8)[i]):
        d = r.uniform(0.045, 0.10); f = f0 * (1.55 - 0.085 * k) * r.choice([1.0, 0.72, 1.24, 0.86]); notes.append((t, d, f * r.uniform(0.85, 1.2), f * r.uniform(0.7, 1.15), r.uniform(0.6, 1.0))); t += d + r.uniform(0.004, 0.022)
    x = np.zeros(c.secs(t + 0.1))
    for (a, d, fa, fb, g) in notes:
        n = c.secs(d); u = np.linspace(0, 1, n); f = fa * (fb / fa) ** (0.5 - 0.5 * np.cos(np.pi * u)) * (1 + 0.012 * np.sin(2 * np.pi * r.uniform(24, 40) * np.arange(n) / SR)); ph = 2 * np.pi * np.cumsum(f) / SR; e = np.sin(np.pi * u ** 0.8) ** 0.7; c.add(x, e * (np.sin(ph) + 0.06 * np.sin(2 * ph) + 0.02 * np.sin(3 * ph)), a, g)
    x = c.filt(x, c.air(60), False); y = mat.outdoors(x, r, 0.20, 0.10, 1.0, 0.3); return y


for _i in range(4):
    add('meadowlark_%02d' % (_i + 1), (lambda i=_i: _lark(i)), W, 'ambience', 72, 12, family='meadowlark', quality=0.36)


def _far(key, p, i, times=(0.0,), cut=2400):
    """A recorded animal pushed across a couple of fields: treble gone, the ground and a tree line answering."""
    r = rng('far', key, i); s = pitch(rec(key), p); x = np.zeros(c.secs(times[-1]) + len(s) + 10)
    for t in times:
        c.add(x, pitch(s, r.uniform(0.96, 1.04)), t, r.uniform(0.6, 1.0))
    x = c.highpass(c.lowpass(x, cut, 2), 180, 1); return mat.outdoors(x, r, 0.45, 0.22, 1.6, 0.3)


for _i, (_p, _t) in enumerate(((0.86, (0.0, 0.42)), (0.94, (0.0,)), (0.80, (0.0, 0.36, 0.98)))):
    add('dog_distant_%02d' % (_i + 1), (lambda i=_i, p=_p, t=_t: _far('earshot/dog-bark', p, i, t)), W, 'ambience', 88, 30, family='dog_distant', quality=0.34)
for _i, _p in enumerate((0.92, 1.05)):
    add('cattle_distant_%02d' % (_i + 1), (lambda i=_i, p=_p: _far('earshot/cow-moo', p, i, (0.0,), 1700)), W, 'ambience', 90, 30, family='cattle_distant', quality=0.34)


# ---------------------------------------------------------------- things that move in the wind

def _windmill():
    """Farm windpump: eighteen sails, a rod that lifts once a turn, and a tail that never got its grease. Six turns to the loop."""
    r = rng('windmill_creak'); sec = 13.2; n = c.secs(sec); t = np.arange(n) / SR; turns = 6; ph = turns * t / sec; ph = ph + 0.03 * lfo(n, r, 0.08, 0.6); u = 1 + 0.25 * np.cos(2 * np.pi * ph); blade = np.clip(np.cos(2 * np.pi * 18 * ph), 0, 1) ** 2; sw = c.noise(n, curve([(120, -14), (350, 0), (900, -2), (2200, -10), (6000, -26)]), r) * (0.35 + 0.65 * blade) * u; x = 0.42 * c.unit(sw)
    for k in range(turns):
        a = (k + 0.18) * sec / turns; d = 0.85; m = c.secs(d); y = mat.creak(r, d, (15 + 21 * np.sin(np.pi * np.linspace(0, 1, m)) ** 0.8) * r.uniform(0.9, 1.1), np.array([610, 980, 1530, 2380, 3500]) * r.uniform(0.96, 1.04), [0.055, 0.045, 0.03, 0.02, 0.014], np.sin(np.pi * np.linspace(0, 1, m)) ** 1.1, 0.13, 0.0003, -0.2); c.add_wrap(x, pk(y), a, r.uniform(1.3, 2.4))
        c.add_wrap(x, pk(mat.strike(mat.beam_steel(r, 1.7, 0.03, 0.5, 0.6), 0.0009)), (k + 0.52) * sec / turns, r.uniform(0.9, 1.5)); c.add_wrap(x, pk(mat.strike(mat.panel(r, 190, (0.10, 0.03), 0.2), 0.001)), (k + 0.54) * sec / turns, 1.0); c.add_wrap(x, pk(mat.strike(mat.beam_steel(r, 1.7, 0.03, 0.4, 0.5), 0.0012)), (k + 0.02) * sec / turns, r.uniform(0.3, 0.7))
    for a in r.uniform(0, sec, 2):
        d = 0.5; m = c.secs(d); c.add_wrap(x, pk(mat.creak(r, d, np.linspace(70, 110, m), [1150, 2200, 3300, 4600], [0.05, 0.035, 0.02, 0.014], np.sin(np.pi * np.linspace(0, 1, m)), 0.10, 0.0002, 0.0)), a, 0.9)
    return c.conv(x, np.concatenate([[1.0], 0.12 * c.ir_space(0.6, 0.5, 0.25, r, 1, 0.02)]), True)


add('windmill_creak', _windmill, E, 'ambience', 66, 6, loop=True, quality=0.36, turnsPerLoop=6, note='pitch follows rotor speed; at 0.45 turns per second as recorded')


def _flag():
    r = rng('flag_flap'); n = c.secs(8.0); g = [rec(S + 'cloth-flag'), pitch(rec(S + 'cloth-flag'), 1.25), pitch(rec('kenney/rpg-audio/cloth3'), 0.8)]; x = np.zeros(n); t = 0.0; mood = np.clip(1 + 0.6 * lfo(n, r, 0.2, 1.5), 0.15, 2.2)
    while t < 7.98:
        k = r.random(); y = pk(c.burst(0.05, 180, 4200, r.uniform(0.006, 0.014), r, 0.002)) if k < 0.6 else pk(g[int(r.integers(3))][c.secs(0.18):c.secs(0.42)]) * np.hanning(c.secs(0.42) - c.secs(0.18))[:max(1, len(g[0][c.secs(0.18):c.secs(0.42)]))] if k < 0.8 else pk(c.burst(0.08, 120, 2500, 0.02, r, 0.004)); c.add_wrap(x, y, t, mood[min(n - 1, c.secs(t))] * r.uniform(0.2, 1.0)); t += r.gamma(4, 0.075 / 4) + 0.02
    fl = c.noise(n, curve([(150, -12), (400, 0), (1500, -3), (5000, -14)]), r) * np.clip(1 + 0.8 * np.sin(2 * np.pi * np.cumsum(9 + 3 * lfo(n, r, 0.3, 2)) / SR), 0, 2) * mood; return c.unit(x) + 0.35 * c.unit(fl)


add('flag_flap', _flag, E, 'ambience', 62, 4, loop=True, quality=0.36)
for _i in range(3):
    add('halyard_ping_%02d' % (_i + 1), (lambda i=_i: mat.outdoors(mat.strike(mat.beam_steel(rng('halyard', i), 5.5, 0.09, 1.0, 1.0), 0.0003), rng('hal', i), 0.08, 0.03, 0.5)), E, 'ambience', 64, 5, family='halyard_ping')


# ---------------------------------------------------------------- the town siren

def _siren(kind):
    """A two-row chopper: air driven through seven and ten ports of one spinning rotor. The pitch is the rotor's speed, nothing is an oscillator with a scale in mind.
    The horn turns slowly, so the note swells as it faces you. Heard only inside the game."""
    r = rng('siren', kind); period = 9.6; top = 2640.0; sec = {'windup': 8.0, 'loop': 2 * period, 'winddown': 15.0}[kind]; n = c.secs(sec); t = np.arange(n) / SR
    if kind == 'loop':
        rpm = top * (1 + 0.0022 * lfo(n, r, 0.1, 0.8)); g = np.ones(n)
    elif kind == 'windup':
        rpm = top * (1 - np.exp(-t / 2.1)) / (1 - np.exp(-sec / 2.1)); g = (rpm / top) ** 1.6
    else:
        rpm = top * np.exp(-t / 5.2); g = (rpm / top) ** 1.7
    rev = np.cumsum(rpm / 60.0) / SR
    if kind == 'loop':
        rev *= round(rev[-1]) / rev[-1]
    x = np.zeros(n)
    for ports, a in ((7, 1.0), (10, 0.82)):   # opening area against rotor angle, each port cut slightly differently
        th = np.arange(8192) / 8192; w = np.zeros(8192); wid = 0.46 + 0.02 * r.standard_normal(ports); off = 0.006 * r.standard_normal(ports)
        for p in range(ports):
            d = ((th * ports - p - off[p] + ports / 2) % ports) - ports / 2; w += np.clip((wid[p] / 2 - np.abs(d)) / 0.16 + 0.5, 0, 1)
        w -= w.mean(); H = np.fft.rfft(w); H *= np.exp(-(np.arange(len(H)) / (ports * 7.0)) ** 2); w = np.fft.irfft(H, 8192); x += a * np.interp((rev * 8192) % 8192, np.arange(8193), np.append(w, w[0]))
    rush = c.noise(n if kind == 'loop' else c.good(n), curve([(200, -12), (600, 0), (1800, -4), (5000, -14), (12000, -30)]), r)[:n]; x = c.unit(x) * (1 + 0.05 * rush) + 0.05 * rush; f = curve([(180, -20), (300, -5), (420, 0), (900, 1), (1500, -2), (3000, -10), (6000, -22), (12000, -40)]); x = c.filt(x, f, kind == 'loop')
    turn = 2 * np.pi * t / period + (0 if kind != 'winddown' else 0); face = 0.5 + 0.5 * np.cos(turn); dull = c.filt(x, curve([(300, 0), (700, -3), (1500, -10), (4000, -24)]), kind == 'loop'); y = (x * face + dull * (1 - face)) * (0.34 + 0.66 * face) * g * np.exp(0.05 * lfo(n if kind == 'loop' else c.good(n), r, 0.3, 4)[:n])
    ir = np.zeros(c.secs(1.6)); ir[0] = 1.0
    for (d, a) in ((0.19, 0.20), (0.41, 0.14), (0.77, 0.09), (1.21, 0.05)):   # grain bins, the school, the bluff
        ir[c.secs(d)] += a
    y = c.conv(y, ir, kind == 'loop'); y = y if kind == 'loop' else y[:n + c.secs(0.5)]; return y if kind == 'loop' else y * c.adsr(len(y), [(0, 1), (sec - (0.0 if kind == 'winddown' else 0.02), 1), (len(y) / SR, 0)])


add('siren_windup', lambda: _siren('windup'), W, 'siren', 122, 60, quality=0.36, priority=8, caption='Town siren', topRpm=2640, handOver='start siren_loop at 7.9 s with a 0.3 s cross-fade')
add('siren_loop', lambda: _siren('loop'), W, 'siren', 122, 60, loop=True, quality=0.36, priority=8, hornPeriodSeconds=9.6)
add('siren_winddown', lambda: _siren('winddown'), W, 'siren', 122, 60, quality=0.34, priority=7)
