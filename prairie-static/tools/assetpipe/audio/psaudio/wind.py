"""Wind. A gust record drives everything: level rises with a power of speed, the spectrum slides upward with speed (fixed Strouhal number), and each
part of the spectrum has its own slow life. Low movement carries the weight; hiss is only the edge of a gust."""
import numpy as np

from . import core as c, ck
from .core import SR, curve, lfo, rng, undb
from .lib import add


# ---------------------------------------------------------------- the engine all moving air uses

def gust(n, r, ti=0.25, slow=0.03, fast=1.2, skew=1.0, lull=0.25):
    """Speed over mean speed. Rises quicker than it falls, like real gust fronts passing."""
    a = lfo(n, r, slow, fast, 0.75); b = lfo(n, r, slow * 6, fast * 3, 0.9); g = 0.92 * a + 0.35 * b
    g = ck.asym(g, 0.10, 0.55 * skew) if skew > 0 else g; g = (g - np.mean(g)) / np.std(g)
    return np.clip(1 + ti * (g + 0.18 * (g ** 2 - 1)), lull, 3.0)


def local(n, r, centres, depth, lo=0.12, hi=5.0, sr=SR):
    """Independent slow life for each part of the spectrum: random fields anchored an octave apart, faster towards the top. Values are log gains."""
    a = np.arange(np.floor(np.log2(centres[0])), np.ceil(np.log2(centres[-1])) + 1.01); F = np.stack([lfo(n, r, lo * 2 ** (0.18 * k), min(hi, 0.7 * 2 ** (0.38 * k)), 0.35, sr) for k in range(len(a))])

    def at(fc):
        u = np.log2(fc) - a[0]; i = min(int(u), len(a) - 2); w = u - i; w = w * w * (3 - 2 * w); return depth * (F[i] * (1 - w) + F[i + 1] * w) / np.sqrt(w * w + (1 - w) ** 2)
    return at


def flow(n, r, U, shape, power=2.4, shift=0.8, depth=0.32, ch=2, travel=0.25, lo=22, hi=15000, per_oct=2):
    """Broadband air noise for a speed record. shape: curve at U = 1. travel: seconds a gust takes to cross from left ear to right."""
    f = c.log_bands(lo, hi, per_oct); m = max(256, n // 128); L = [local(m, r, f, depth, sr=SR * m / n) for _ in range(ch)] if depth > 0 else None; half = int(travel * SR / 2); at = (np.arange(m) * (n / m)).astype(int)
    Us = [np.roll(U, -half if k == 0 else half)[at] for k in range(ch)] if ch == 2 else [U[at]]; grid = np.linspace(-3, 3, 121); lv = [np.log2(np.maximum(u, 1e-3)) for u in Us]

    def g(b, fc, k):
        s = np.log(shape(fc / 2 ** (grid * shift)) + 1e-9) + np.log(2) * grid * power; a = np.interp(lv[k], grid, s)
        return np.exp(a + (L[k](fc) if L else 0)) * fc ** -0.5 * 10
    return c.band_noise(n, f, g, r, ch)


def mono(x):
    return x.mean(1) * np.sqrt(2) if x.ndim == 2 else x


def howl(n, r, U, f0, q=9.0, power=3.0, shift=0.55, harm=((1.0, 1.0), (2.02, 0.35)), wob=0.03, breath=0.25):
    """Air through a gap or past an edge: noise ringing a resonance whose pitch rides the gusts. Broad at low speed, nearly a note at high speed."""
    e = c.noise(n, None, r); out = np.zeros(n); j = 1 + wob * lfo(n, r, 0.3, 6, 0.4)
    for (m, a) in harm:
        fc = f0 * m * U ** shift * j; qq = q * np.clip(U, 0.4, 2.0) ** 1.5; y = ck.svf(e, fc, qq, 'band', SR, True); y = ck.svf(y, fc, qq * 0.6, 'band', SR, True); out += a * c.unit(y) * 1.0
    on = np.clip(U - 0.55, 0, None) ** power; on = on / np.mean(on); am = np.clip(1 + 0.45 * lfo(n, r, 0.4, 7, 0.3), 0.05, 3)
    return out * on * am + breath * c.unit(ck.svf(e, f0 * 1.4 * U ** shift, 1.2, 'band', SR, True)) * on


# body shapes at mean speed: dB per band (pink = flat) against Hz
OPEN = curve([(20, -18), (35, -9), (60, -4), (110, -1.5), (200, 0), (350, 0), (600, -3), (1100, -9), (2200, -17), (5000, -29), (10000, -42), (16000, -54)])
OPEN_STRONG = curve([(20, -13), (35, -6), (60, -2.5), (110, -0.5), (200, 0), (380, 1), (700, 0), (1200, -4), (2400, -12), (5000, -23), (10000, -36), (16000, -48)])


def _open(name, sec, ti, power, shape, howls, hiss, buffet):
    r = rng(name); n = c.secs(sec); U = gust(n, r, ti, 1.6 / sec, 0.9); x = flow(n, r, U, shape, power, 0.85, 0.34, 2, 0.35); x = c.unit(x)
    if buffet:   # pressure thumps at the ear when a gust edge arrives
        for k in range(2):
            e = np.clip(lfo(n, r, 0.8, 5.0, 0.3) - 0.35, 0, None) * U ** 2.5; x[:, k] += buffet * c.unit(c.noise(n, curve([(18, -8), (30, 0), (60, 0), (100, -8), (200, -26), (400, -50)]), r)) * e / c.rms(e) * 0.6
    for (f0, a) in howls:
        p = 0.6 * lfo(n, r, 0.05, 0.4); y = howl(n, r, gust(n, r, ti * 0.9, 1.6 / sec, 0.8), f0, 2.3, 2.5, 0.6, ((1, 1),), 0.05, 0.6); x += a * c.unit(c.pan(y, np.clip(p, -0.9, 0.9)))
    if hiss:     # grass underfoot, only in the peaks
        g = np.clip(U - 0.8, 0, None) ** 1.5; x += hiss * c.unit(flow(n, r, U, curve([(700, -40), (1500, -14), (3000, -2), (5000, 0), (8000, -5), (14000, -18)]), 3.5, 0.3, 0.5, 2, 0.4)) * (0.15 + g / (np.mean(g) + 1e-9))[:, None] * 0.6
    return x


for _k, _a in {'light': (26, 0.17, 1.8, OPEN, [(260, 0.10)], 0.05, 0.0), 'medium': (28, 0.17, 2.3, OPEN, [(310, 0.20), (470, 0.10)], 0.055, 0.35), 'strong': (30, 0.16, 2.5, OPEN_STRONG, [(330, 0.26), (560, 0.18), (820, 0.08)], 0.07, 0.6)}.items():
    add('wind_open_' + _k, (lambda k=_k, a=_a: _open('wind_open_' + k, *a)), 'Weather', 'wind', {'light': 48, 'medium': 64, 'strong': 82}[_k], 0, loop=True, quality=0.35, speed={'light': 5, 'medium': 13, 'strong': 26}[_k], space='outdoors')


# ---------------------------------------------------------------- crops and leaves

def stalk_grains(r, count, f, t60, bright):
    """Dry stems and heads brushing: a scratch of a few milliseconds through a small stiff body."""
    out = []
    for _ in range(count):
        d = np.exp(r.uniform(np.log(0.012), np.log(0.13))); n = c.secs(d + 0.015); e = r.standard_normal(n) * (r.random(n) < np.exp(r.uniform(np.log(0.01), np.log(0.35)))) * c.adsr(n, [(0, 0), (d * r.uniform(0.1, 0.6), 1), (d, 0), (1, 0)])
        k = 3; ff = f * 2 ** r.uniform(-1, 1, k); y = ck.resbank(e, ff, 6.9 / (t60 * r.uniform(0.4, 1.6, k)), r.uniform(0.3, 1, k)) / 30 + bright * np.concatenate([[0], np.diff(e)])
        out.append(c.unit(y) * 1.0)
    return out


def rustle(n, r, U, grains, rate, power, pan_wave=0.7, near=1.0, waves=3, pace=0.5):
    """Many plants, several patches: each patch gets the gust a little later, so the wave can be heard running through the field."""
    out = np.zeros((n, 2))
    for w in range(waves):
        p = -pan_wave + 2 * pan_wave * w / max(1, waves - 1); u = np.roll(U, int((w - waves / 2) * pace * SR)) * np.exp(0.16 * lfo(n, r, 0.4, 4, 0.3)); lam = rate / waves * np.clip(u, 0.2, 3) ** power
        t = c.poisson_times(lam, n, r); a = np.clip(r.pareto(2.6, len(t)) + 0.25, 0, 4.0) * near * np.interp(t, np.arange(n), u) ** 1.2
        out += c.scatter(n, grains, t, r, a, 0.35, (0.8, 1.25), True, np.clip(p, -1, 1))
    return out


def _wheat(name, sec, ti, rate, power, air):
    r = rng(name); n = c.secs(sec); U = gust(n, r, ti, 2.0 / sec, 0.8, 1.2); G = stalk_grains(r, 90, 3300, 0.004, 0.10); y = c.unit(rustle(n, r, U, G, rate, power, 0.8, 1.0, 4, 0.55))
    sh = c.unit(flow(n, r, U, curve([(300, -34), (700, -18), (1300, -7), (2600, 0), (4500, -1), (7500, -6), (12000, -16), (17000, -30)]), power + 0.6, 0.25, 0.45, 2, 0.9)); lowb = c.unit(flow(n, r, U, OPEN, 2.2, 0.8, 0.3, 2, 0.5))
    y = c.filt(y, curve([(100, -30), (500, -12), (1200, -2), (2500, 0), (6000, 0), (11000, -5), (18000, -14)]))
    return 0.62 * y + 0.75 * sh + air * lowb


for _k, _a in {'light': (22, 0.24, 170, 1.8, 0.55), 'strong': (24, 0.20, 700, 2.0, 1.05)}.items():
    add('wind_wheat_' + _k, (lambda k=_k, a=_a: _wheat('wind_wheat_' + k, *a)), 'Weather', 'wind', {'light': 46, 'strong': 72}[_k], 0, loop=True, quality=0.35, speed={'light': 6, 'strong': 20}[_k], space='wheat')


def _trees(name, sec, ti, rate, body, limbs):
    r = rng(name); n = c.secs(sec); U = gust(n, r, ti, 2.0 / sec, 0.7, 1.4); G = stalk_grains(r, 80, 2100, 0.006, 0.05); x = np.zeros((n, 2))
    for k in range(6):   # separate crowns, each with leaf flutter
        p = r.uniform(-0.9, 0.9); u = np.roll(U, int(r.uniform(-1.2, 1.2) * SR)) * np.exp(0.18 * lfo(n, r, 0.2, 2)); fl = np.clip(1 + 0.30 * lfo(n, r, 3, 13, 0.1) * np.clip(u, 0, 1.5), 0.1, 3); tone = 2 ** r.uniform(-0.35, 0.35)
        s = flow(n, r, u, lambda f, t=tone: curve([(120, -30), (300, -14), (600, -5), (1200, 0), (2400, -1), (4500, -5), (8000, -14), (14000, -28)])(f / t), 2.6, 0.35, 0.35, 1); x += c.pan(c.unit(s) * fl * r.uniform(0.6, 1), p)
    x = c.unit(x); y = c.unit(rustle(n, r, U, G, rate, 1.8, 0.9, 1.0, 5, 0.4)); lowb = c.unit(flow(n, r, U, OPEN if not limbs else OPEN_STRONG, 2.3, 0.8, 0.3, 2, 0.5)); z = x + 0.30 * c.filt(y, curve([(300, -20), (900, 0), (5000, 0), (12000, -8)])) + body * lowb
    for (at, dur, f0, a, p) in limbs:   # boughs working against each other
        z += c.pan(np.roll(np.pad(_bough(r, dur, f0), (0, n - c.secs(dur))), c.secs(at)) * a, p)
    return z


def _bough(r, dur, f0):
    """A slow wooden groan: stick-slip pulses through the resonances of a limb."""
    n = c.secs(dur); t = np.arange(n) / SR; e = np.sin(np.pi * np.clip(t / dur, 0, 1)) ** 1.5; rate = f0 * (0.5 + 0.6 * e + 0.12 * lfo(n, r, 1, 9)); ph = np.cumsum(np.clip(rate, 4, None)) / SR; k = np.nonzero(np.diff(np.floor(ph)) > 0)[0]
    x = np.zeros(n); x[k] = r.uniform(0.5, 1, len(k)) * e[k]; m = 9; f = 210 * np.array([1, 1.52, 2.1, 2.9, 3.7, 4.8, 6.1, 7.7, 9.5]) * r.uniform(0.93, 1.07, m); y = ck.resbank(x, f, 6.9 / (0.09 * (f / 210) ** -0.6), (f / 210) ** -0.7)
    return c.fade(c.unit(y) * 0.7, 0.05, 0.1)


for _k, _a in {'light': (24, 0.22, 110, 0.5, ()), 'strong': (26, 0.20, 330, 1.15, ((5.5, 1.3, 46, 0.22, -0.5), (14.2, 1.0, 58, 0.16, 0.6), (20.6, 1.6, 40, 0.24, 0.1)))}.items():
    add('wind_trees_' + _k, (lambda k=_k, a=_a: _trees('wind_trees_' + k, *a)), 'Weather', 'wind', {'light': 50, 'strong': 78}[_k], 8, loop=True, quality=0.35, speed={'light': 7, 'strong': 24}[_k], space='trees')


# ---------------------------------------------------------------- wires, truck, openings

def aeolian(n, r, U, diam, wires, cells, ch=2, strouhal=0.2, speed=9.0, lock=0.6, second=0.22):
    """Vortex shedding from wires. A long span sheds in cells that each follow their own bit of wind, so the note is a slow-beating cluster, not an oscillator."""
    out = np.zeros((n, ch))
    for w in range(wires):
        base = strouhal * speed / (diam * (1, 1.31, 0.80, 1.62)[w % 4]) * r.uniform(0.96, 1.05); p = r.uniform(-0.8, 0.8); mood = np.clip(0.55 + 0.6 * lfo(n, r, 0.06, 0.45), 0.02, 2)
        for k in range(cells):
            u = np.roll(U, int(r.uniform(-2.5, 2.5) * SR)) * (1 + 0.05 * lfo(n, r, 0.1, 1.6)); f = base * u ** (1 - 0.35 * lock) * r.uniform(0.975, 1.025)
            cyc = np.sum(f) / SR; ph = 2 * np.pi * (np.cumsum(f) / SR * round(cyc) / cyc) + r.uniform(0, 6.28); a = np.clip(0.25 + 0.75 * lfo(n, r, 0.15, 1.6, 0.3), 0, None) * np.clip(u - 0.35, 0, None) ** 2.2 * mood
            s = a * (np.sin(ph + 0.25 * lfo(n, r, 4, 22, 0.1)) + second * np.sin(2 * ph + 1) + 0.07 * np.sin(3 * ph)); out += c.pan(s, np.clip(p + r.uniform(-0.25, 0.25), -1, 1)) if ch == 2 else s[:, None]
    return c.unit(out) if ch == 2 else c.unit(out[:, 0])


def _wires(name, sec, diam, speed, wires, ti, air):
    r = rng(name); n = c.secs(sec); U = gust(n, r, ti, 1.5 / sec, 0.8, 0.8); y = aeolian(n, r, U, diam, wires, 9, 2, 0.2, speed)
    # the pole is a sounding board: wood modes and the cross-arm hardware
    y = c.filt(y, curve([(50, -20), (90, -4), (140, 2), (230, 0), (420, 1), (700, -3), (1400, -10), (3000, -22), (8000, -45)])); rush = c.unit(flow(n, r, U, curve([(40, -10), (90, -2), (200, 0), (420, -3), (900, -9), (2000, -18), (5000, -30), (12000, -46)]), 2.6, 0.9, 0.3, 2, 0.3))
    return y + air * rush


add('wind_wires_low', lambda: _wires('wind_wires_low', 26, 0.0102, 9.5, 3, 0.16, 0.30), 'Weather', 'wind', 58, 10, loop=True, quality=0.35, speed=10, space='power line')
add('wind_wires_high', lambda: _wires('wind_wires_high', 26, 0.0086, 17.0, 4, 0.17, 0.50), 'Weather', 'wind', 72, 10, loop=True, quality=0.35, speed=22, space='power line')

CAB = ((82, 5.0, 1.0), (118, 6.0, 0.8), (141, 6.5, 0.7), (165, 7.0, 0.55), (205, 7.0, 0.5), (262, 7.0, 0.35))


def cab_modes(x, wrap=True, amount=1.0, detune=1.0):
    """Air in a closed cab: a handful of standing waves lift the low mids."""
    out = np.array(x, float); ff = np.fft.rfftfreq(16384, 1 / SR)

    def shape(f):
        g = np.ones(len(f))
        for (f0, q, a) in CAB:
            g = g + amount * a * 1.6 / (1 + (q * (f / (f0 * detune) - f0 * detune / np.maximum(f, 1e-3))) ** 2)
        return g
    return c.filt(out, shape, wrap)


def _truck(name, sec, ti, strong):
    r = rng(name); n = c.secs(sec); U = gust(n, r, ti, 1.7 / sec, 1.4); body = flow(n, r, U, curve([(20, -6), (35, 0), (70, 1), (130, 0), (260, -4), (500, -9), (900, -14), (1800, -20), (3500, -28), (8000, -42), (15000, -60)] if not strong else [(20, -5), (35, 0), (70, 1), (130, 1), (260, -1), (500, -5), (900, -9), (1800, -15), (3500, -22), (8000, -34), (15000, -50)]), 2.6, 0.9, 0.36, 2, 0.12)
    x = cab_modes(c.unit(body), True, 0.8); x = c.unit(x)
    for k, p in ((0, -0.75), (1, 0.75)):   # pillars and mirrors, one each side, taking turns as the wind swings
        u = np.clip(U * np.exp(0.22 * lfo(n, r, 0.1, 1.2)), 0.3, 3); m = c.unit(flow(n, r, u, curve([(200, -26), (450, -8), (900, 0), (1600, -2), (3000, -9), (6000, -22), (12000, -40)]), 3.2, 0.9, 0.4, 1)); x += c.pan(m * (0.24 if strong else 0.15), p)
    e = np.clip(lfo(n, r, 0.6, 3.5, 0.2) - 0.7, 0, None) * U ** 2; thump = c.unit(c.noise(n, curve([(18, -4), (28, 0), (55, 0), (85, -7), (160, -22), (400, -46)]), r)) * e / c.rms(e); x += (0.42 if strong else 0.28) * thump[:, None]
    if strong:
        w = howl(n, r, U, 1150, 26, 3.5, 0.75, ((1, 1), (1.5, 0.2)), 0.012, 0.1); x += c.pan(c.unit(w) * 0.05, 0.5); a = aeolian(n, r, U, 0.0034, 1, 6, 1, 0.2, 27, 0.5, 0.1); x += c.pan(a * 0.020, 0.35)
        d = np.clip(1 + lfo(n, r, 6, 26, 0.0) * 0.6, 0, None); p = ck.resbank(c.noise(n, curve([(60, 0), (400, -6), (2000, -30)]), r) * d * U ** 2, [63, 97, 131, 188, 243], np.array([26, 30, 36, 44, 50.0]), [1, .9, .7, .5, .4]); x += 0.24 * c.unit(p)[:, None]
    return x


add('wind_truck_low', lambda: _truck('wind_truck_low', 24, 0.16, False), 'Weather', 'wind', 56, 0, loop=True, quality=0.32, speed=14, space='closed cab')
add('wind_truck_high', lambda: _truck('wind_truck_high', 26, 0.17, True), 'Weather', 'wind', 78, 0, loop=True, quality=0.35, speed=32, space='closed cab')


def _buffet():
    r = rng('wind_window_buffet'); sec = 16.0; n = c.secs(sec); u = np.clip(1 + 0.16 * lfo(n, r, 0.1, 0.9), 0.6, 1.5); f = 19.5 * u ** 0.55 * (1 + 0.02 * lfo(n, r, 1, 6)); cyc = np.sum(f) / SR; ph = 2 * np.pi * np.cumsum(f) / SR * round(cyc) / cyc
    amp = np.clip(0.75 + 0.35 * lfo(n, r, 0.15, 1.5), 0.15, 1.6); puls = np.exp(2.2 * (np.cos(ph + 0.30 * lfo(n, r, 2, 9)) - 1)); lowp = c.filt(puls * amp, curve([(12, -20), (17, 0), (45, -2), (90, -8), (180, -20), (500, -50)])); x = np.zeros((n, 2))
    for k in range(2):
        g = 0.22 + 1.1 * np.roll(puls, int(k * 0.007 * SR)) * amp; a = c.unit(c.noise(n, curve([(80, -14), (160, -2), (300, 0), (620, -3), (1200, -9), (2600, -17), (6000, -30), (14000, -50)]), r)) * g; b = c.unit(c.noise(n, curve([(600, -30), (1400, -5), (2800, 0), (5000, -8), (10000, -26)]), r)) * g ** 1.6; x[:, k] = a + 0.14 * b
    x = cab_modes(c.unit(x), True, 0.5); return c.unit(x) + 0.75 * c.unit(lowp)[:, None]


add('wind_window_buffet', _buffet, 'Vehicle', 'wind', 92, 0, loop=True, quality=0.35, speed=22, space='open window')


def _whistle():
    r = rng('wind_door_whistle'); n = c.secs(18.0); U = gust(n, r, 0.24, 0.12, 1.6, 0.6); x = np.zeros((n, 2))
    for (f0, a, p, q) in ((1240, 1.0, -0.55, 55), (1235 * 1.335, 0.42, -0.4, 60), (760, 0.35, -0.6, 22)):
        u = U * np.exp(0.10 * lfo(n, r, 0.3, 3)); jump = 1 + 0.115 * (ck.asym((lfo(n, r, 0.2, 1.0) > 0.7) * 1.0, 0.012, 0.02))  # edge tones change stage
        y = howl(n, r, u, f0, q, 3.0, 0.5, ((1, 1), (2.0, 0.10), (3.01, 0.03)), 0.010, 0.0); y *= np.clip(0.5 + 0.6 * lfo(n, r, 0.25, 2.0, 0.3), 0.0, 2) * jump; x += c.pan(a * c.unit(y), p)
    leak = c.unit(flow(n, r, U, curve([(300, -30), (800, -8), (1800, 0), (3600, 0), (7000, -8), (13000, -24)]), 3.0, 0.4, 0.4, 1)); return x * 0.8 + c.pan(leak * 0.45, -0.5)


add('wind_door_whistle', _whistle, 'Vehicle', 'wind', 62, 0, loop=True, quality=0.35, speed=24, space='worn door seal')


# ---------------------------------------------------------------- indoors

def _house():
    r = rng('wind_inside_house'); n = c.secs(26.0); U = gust(n, r, 0.20, 0.07, 1.1, 1.3); x = c.unit(flow(n, r, U, curve([(20, -7), (32, 0), (60, 1), (110, 0), (200, -4), (350, -11), (600, -19), (1200, -30), (3000, -46), (8000, -70)]), 2.6, 0.9, 0.36, 2, 0.5))
    rm = lambda f: 1 + sum(1.4 / (1 + (9 * (f / a - a / np.maximum(f, 1))) ** 2) for a in (38, 47, 61, 76, 94, 113, 139)); x = c.unit(c.filt(x, rm))
    for (f0, a, p, q) in ((148, 0.42, -0.3, 11), (221, 0.24, 0.4, 13), (396, 0.09, 0.2, 15)):   # eaves and flue
        x += c.pan(a * c.unit(howl(n, r, U * np.exp(0.1 * lfo(n, r, 0.2, 1)), f0, q, 2.6, 0.32, ((1, 1), (2.01, 0.18)), 0.02, 0.35)), p)
    pane = c.poisson_times(np.clip(U - 1.15, 0, None) ** 1.5 * 90, n, r); G = [c.modal(0.09, np.array([410, 730, 1180, 1740, 2600]) * r.uniform(0.95, 1.05), [0.05, 0.04, 0.03, 0.02, 0.012], [1, .8, .6, .4, .3], r) for _ in range(10)]
    x += 0.10 * c.lowpass(c.unit(c.scatter(n, G, pane, r, r.uniform(0.2, 1, len(pane)), 0.1, (0.95, 1.05), True, 0.5) + 1e-9), 1900, 3, True)
    ir = c.ir_space(0.7, 0.5, 0.3, r, 2); return c.unit(x + 0.35 * c.unit(c.conv(x, ir, True)))


def _barn():
    r = rng('wind_inside_barn'); n = c.secs(28.0); U = gust(n, r, 0.20, 0.07, 1.3, 1.2); x = c.unit(flow(n, r, U, curve([(20, -5), (32, 0), (60, 0), (110, -1), (200, -2), (350, -5), (600, -10), (1200, -18), (3000, -30), (8000, -48)]), 2.6, 0.9, 0.36, 2, 0.6))
    for (f0, a, p, q) in ((182, 0.30, -0.6, 8), (305, 0.26, 0.5, 9), (640, 0.12, 0.7, 14), (905, 0.07, -0.7, 18)):
        x += c.pan(a * c.unit(howl(n, r, U * np.exp(0.12 * lfo(n, r, 0.2, 1.5)), f0, q, 3.0, 0.45, ((1, 1), (1.5, 0.2)), 0.025, 0.5)), p)
    # a loose roof sheet lifting and slapping
    f = np.array([96, 143, 212, 287, 371, 498, 640, 862, 1130, 1490, 1980, 2700]); G = [c.modal(0.55, f * r.uniform(0.97, 1.03, len(f)), 0.34 * (f / 96) ** -0.45, (f / 96) ** -0.35 * r.uniform(0.4, 1, len(f)), r) for _ in range(8)]
    t = c.poisson_times(np.clip(U - 1.05, 0, None) ** 1.4 * 26, n, r); tin = c.scatter(n, G, t, r, r.pareto(2.2, len(t)) * 0.4 + 0.15, 0.1, (0.96, 1.04), True, 0.3); x += 0.24 * c.unit(tin)
    for (at, dur, f0, a, p) in ((4.0, 1.8, 34, 0.12, -0.4), (12.5, 2.4, 29, 0.14, 0.2), (21.8, 1.4, 41, 0.10, 0.6)):
        x += c.pan(np.roll(np.pad(_bough(r, dur, f0), (0, n - c.secs(dur))), c.secs(at)) * a, p)
    ir = c.ir_space(1.6, 1.5, 0.7, r, 2, 0.012); return c.unit(x + 0.55 * c.unit(c.conv(x, ir, True)))


def _eaves():
    r = rng('wind_structure_howl'); n = c.secs(24.0); U = gust(n, r, 0.20, 0.08, 1.0, 1.0); x = np.zeros((n, 2))
    for (f0, a, p, q) in ((214, 1.0, -0.4, 10), (331, 0.8, 0.35, 12), (478, 0.5, 0.0, 12), (742, 0.25, 0.6, 14)):
        x += c.pan(a * c.unit(howl(n, r, gust(n, r, 0.20, 0.08, 1.0) * 0.4 + U * 0.6, f0, q, 2.8, 0.5, ((1, 1), (2.0, 0.22), (3.0, 0.06)), 0.03, 0.4)), p)
    return c.unit(x) + 0.55 * c.unit(flow(n, r, U, OPEN_STRONG, 2.5, 0.85, 0.32, 2, 0.4))


add('wind_inside_house', _house, 'Weather', 'wind', 52, 0, loop=True, quality=0.32, speed=22, space='house')
add('wind_inside_barn', _barn, 'Weather', 'wind', 62, 0, loop=True, quality=0.35, speed=22, space='barn or shed')
add('wind_structure_howl', _eaves, 'Weather', 'wind', 66, 6, loop=True, quality=0.35, speed=22, space='beside a building')


# ---------------------------------------------------------------- single gusts

def _swell(name, kind):
    r = rng(name); up, hold, down = r.uniform(0.9, 1.7), r.uniform(0.3, 0.9), r.uniform(2.2, 3.4); dur = up + hold + down; n = c.secs(dur); e = c.adsr(n, [(0, 0.05), (up * 0.6, 0.55), (up, 1), (up + hold, r.uniform(0.8, 1)), (up + hold + down * 0.45, 0.42), (dur, 0.03)])
    U = np.clip(0.35 + 1.05 * e * np.exp(0.13 * lfo(n, r, 0.7, 6, 0.3)), 0.2, 2.2); edge = c.adsr(n, [(0, 0), (up * 0.5, 0.3), (up, 1), (up + hold, 0.9), (dur, 0)]); z = np.zeros((n, 2)); way = r.choice([-1, 1]); p = way * np.linspace(-0.55, 0.55, n)
    if kind == 'truck':
        z = c.unit(_flow_once(n, r, U, curve([(20, -3), (35, 0), (70, 1), (130, 0), (260, -3), (500, -8), (900, -12), (1800, -18), (3500, -26), (8000, -42)]), 3.0)); z = cab_modes(z, False, 0.8); k = c.secs(up * 0.82)
        hit = c.unit(c.noise(n, curve([(20, 0), (50, 0), (80, -5), (180, -20), (500, -44)]), r)) * c.env_exp(n, 0.16, 0.02); z[k:] += 1.7 * hit[:n - k, None] * 0.8; rock = c.modal(0.9, [61, 88, 124, 171, 236, 318], [.3, .26, .2, .16, .12, .1], [1, .8, .7, .5, .4, .3], r); c.add(z, rock * 0.5, up * 0.85)
    else:
        z = c.unit(_flow_once(n, r, U, OPEN_STRONG, 2.9)); y = c.unit(howl(n, r, U, r.uniform(280, 460), 5, 2.6, 0.55, ((1, 1),), 0.04, 0.6)); z += 0.35 * c.pan(y, p)
        if kind == 'wheat':
            G = stalk_grains(r, 60, 3300, 0.004, 0.10); lam = 800 * np.clip(U, 0.1, 2.4) ** 2.2; t = c.poisson_times(lam, n, r); g = c.unit(c.scatter(n, G, t, r, r.pareto(2.6, len(t)) + 0.3, 0.6, (0.8, 1.25), False, 0.0)); sh = c.unit(_flow_once(n, r, U, curve([(400, -30), (900, -10), (2200, 0), (5000, -1), (9000, -9), (15000, -24)]), 3.4)); z = 0.55 * z + 0.45 * g + 0.75 * sh
    # the gust crosses the listener
    w = np.stack([np.interp(np.arange(n) - way * 0.16 * SR, np.arange(n), edge), np.interp(np.arange(n) + way * 0.16 * SR, np.arange(n), edge)], -1)
    return c.fade(z * (0.12 + 0.88 * w), 0.25, 0.7)


def _flow_once(n, r, U, shape, power):
    m = c.good(n + SR // 2); V = np.concatenate([U, np.linspace(U[-1], U[0], m - n)]); return flow(m, r, V, shape, power, 0.85, 0.30, 2, 0.12)[:n]


for _i in range(4):
    add('gust_swell_%02d' % (_i + 1), (lambda i=_i: _swell('gust_swell_%02d' % (i + 1), 'open')), 'Weather', 'wind', 76, 0, family='gust_swell', quality=0.35, lufs=-16.0)
for _i in range(3):
    add('gust_wheat_%02d' % (_i + 1), (lambda i=_i: _swell('gust_wheat_%02d' % (i + 1), 'wheat')), 'Weather', 'wind', 70, 0, family='gust_wheat', quality=0.35, lufs=-16.0)
    add('gust_truck_%02d' % (_i + 1), (lambda i=_i: _swell('gust_truck_%02d' % (i + 1), 'truck')), 'Weather', 'wind', 74, 0, family='gust_truck', quality=0.35, lufs=-16.0)
