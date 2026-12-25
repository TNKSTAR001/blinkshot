"""What the player wears, carries and handles: cloth, breath, camera, probes, the two-way radio."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .field import cut, pk
from .found import pitch, rec
from .lib import add

E, R = 'Effects', 'Radio'
S, KR, WM = 'earshot/', 'kenney/rpg-audio/', 'wyzowl/mechanical/'


def near(x, r, amount=0.03):
    return mat.outdoors(x, r, amount, 0.0, 0.18, 0.1)


def layer(seconds, *parts):
    x = np.zeros(c.secs(seconds))
    for (y, at, g) in parts:
        c.add(x, pk(y), at, g)
    return x


# ---------------------------------------------------------------- cloth and straps

def _cloth(i):
    r = rng('cloth', i); d = r.uniform(0.28, 0.5); n = c.secs(d); w = c.shape_t(r.standard_normal(n), curve([(250, -20), (800, -6), (2500, 0), (6000, -3), (13000, -14)]))[:n] * c.adsr(n, [(0, 0), (d * r.uniform(0.2, 0.5), 1), (d, 0)]) * np.clip(1 + 0.8 * lfo(c.good(n), r, 12, 70, 0.1)[:n], 0, 3); k = (KR + 'cloth1', KR + 'cloth2', S + 'cloth-rustle', KR + 'cloth3', KR + 'cloth4', KR + 'handleSmallLeather')[i]
    return c.lowpass(near(layer(d + 0.1, (pitch(rec(k), r.uniform(0.88, 1.05)), 0.0, 0.85), (w, 0.0, 0.35)), r), 9000, 1)


for _i in range(6):
    add('cloth_%02d' % (_i + 1), (lambda i=_i: _cloth(i)), E, 'foley', 40, 0.8, family='cloth', quality=0.34)


def _gear(i):
    """Buckles, a carabiner, a strap end, things in a pocket."""
    r = rng('gear_rattle', i); x = np.zeros(c.secs(0.5)); G = [lambda: mat.strike(mat.beam_steel(r, r.uniform(0.05, 0.09), 0.008, 0.10, 0.12), 0.0001), lambda: mat.strike(mat.plank(r, 0.06, 0.004, hold=0.02, dur=0.05), 0.0003), lambda: mat.strike(mat.panel(r, r.uniform(700, 1400), (0.02, 0.008), 0.05, 0.6, 1.0), 0.0001)]
    for k in range(int(r.integers(5, 11))):
        c.add(x, pk(G[int(r.integers(3))]()), 0.02 + r.gamma(2, 0.06), r.uniform(0.1, 0.8))
    c.add(x, pk(rec(KR + ('beltHandle1' if i % 2 else 'handleSmallLeather2'))), 0.0, 0.5); return near(c.lowpass(x, 10000, 1), r)


for _i in range(4):
    add('gear_rattle_%02d' % (_i + 1), (lambda i=_i: _gear(i)), E, 'foley', 46, 0.8, family='gear_rattle', quality=0.34)
add('jacket_zip', lambda: near(pitch(rec(S + 'zipper-jacket'), 0.95), rng('jz')), E, 'foley', 48, 0.8)
add('bag_set_down', lambda: near(layer(0.9, (rec(S + 'bag-drop'), 0.0, 0.8), (mat.earth(rng('bag'), 82, 0.2, 1), 0.26, 0.5), (_gear(1), 0.24, 0.3)), rng('bag2')), E, 'foley', 58, 1.2)
add('pickup_item', lambda: near(layer(0.5, (rec(S + 'leather-grab'), 0.0, 0.8), (_gear(2)[:c.secs(0.3)], 0.12, 0.25)), rng('pi')), E, 'foley', 48, 0.8)
add('flashlight_click', lambda: near(layer(0.2, (rec('wyzowl/interface/click-button-firm'), 0.0, 0.8), (mat.strike(mat.panel(rng('fl'), 900, (0.02, 0.01), 0.05), 0.0002), 0.001, 0.4)), rng('fl2')), E, 'foley', 48, 0.8)


# ---------------------------------------------------------------- breath

def breath(kind, effort, i):
    """Turbulence at the lips and glottis shaped by an open throat. In: narrow and bright. Out: lower, longer, a little voice under real effort."""
    r = rng('breath', kind, effort, i); hard = effort == 'hard'; d = {('in', True): 0.52, ('out', True): 0.60, ('in', False): 0.95, ('out', False): 1.15}[(kind, hard)] * r.uniform(0.9, 1.1); n = c.secs(d); u = np.linspace(0, 1, n)
    env = (np.sin(np.pi * u ** (0.75 if kind == 'in' else 0.55)) ** (1.1 if hard else 1.5)) * np.clip(1 + 0.18 * lfo(c.good(n), r, 4, 30, 0.2)[:n], 0.1, 2); src = r.standard_normal(n); F = ((640, 1500, 2700, 3900), (520, 1250, 2450, 3500))[kind == 'out']; drift = (1 + 0.16 * u) if kind == 'in' else (1.05 - 0.12 * u); y = np.zeros(n)
    for f, q, g in zip(F, (5, 7, 8, 7), ((0.5, 1.0, 0.8, 0.45) if kind == 'in' else (1.0, 0.8, 0.45, 0.22))):
        y += g * c.unit(ck.svf(src, f * drift * r.uniform(0.95, 1.05), q, 'band'))
    y = y + 0.25 * c.unit(c.bandpass(src, 2500, 9000, 1)); y = y * env
    if hard and kind == 'out':   # effort lets the folds touch
        f0 = 118 * r.uniform(0.9, 1.1) * (1.1 - 0.35 * u); ph = np.cumsum(f0 * (1 + 0.03 * lfo(c.good(n), r, 5, 30)[:n])) / SR; g = np.clip(np.sin(2 * np.pi * ph), 0, None) ** 3; gg = c.bandpass(g, 300, 1800, 1); y += 0.22 * c.rms(y) / c.rms(gg) * gg * env ** 2
    rr = rec(S + 'breath-pant'); a = (0.95, 2.18, 3.62)[i % 3] if kind == 'in' else (0.06, 1.42, 2.88)[i % 3]; q = rr[c.secs(a):c.secs(a + d * 0.9)]; q = q * np.sin(np.pi * np.linspace(0, 1, len(q))) ** 0.6; return c.shape_t(layer(d + 0.03, (y, 0.0, 0.75), (pitch(q, 0.9), 0.02, 0.45)), curve([(150, -14), (350, 0), (3500, 0), (7000, -7), (14000, -20)]))


for _k in ('in', 'out'):
    for _e, _l in (('light', 38), ('hard', 50)):
        for _i in range(3):
            add('breath_%s_%s_%02d' % (_k, _e, _i + 1), (lambda k=_k, e=_e, i=_i: breath(k, e, i)), E, 'breath', _l, 0.6, family='breath_%s_%s' % (_k, _e), quality=0.36)
add('breath_gasp', lambda: layer(0.8, (pitch(rec(S + 'gasp-breath'), 0.88), 0.0, 0.8), (breath('in', 'hard', 1), 0.0, 0.5)), E, 'breath', 56, 0.6)


# ---------------------------------------------------------------- camera

def _shutter(i):
    r = rng('camera_shutter', i); k = ('earshot/shutter-dslr', 'earshot/shutter-mirror', 'earshot/camera-shutter')[i]; m = mat.strike(mat.panel(r, 420, (0.025, 0.010), 0.06, 0.8, 0.5), 0.0003); return near(layer(0.45, (pitch(rec(k), r.uniform(0.94, 1.02)), 0.0, 1.0), (m, 0.004, 0.30), (m, 0.088 + 0.012 * i, 0.22), (rec('wyzowl/mechanical/mechanical-shutter-light')[:c.secs(0.2)], 0.0, 0.25)), r)


for _i in range(3):
    add('camera_shutter_%02d' % (_i + 1), (lambda i=_i: _shutter(i)), E, 'camera', 62, 0.8, family='camera_shutter')


def _burst():
    r = rng('camera_burst'); x = np.zeros(c.secs(1.25)); s = [_shutter(0)[:c.secs(0.11)], _shutter(1)[:c.secs(0.11)]]
    for k in range(9):
        y = s[k % 2].copy(); y[-300:] *= np.linspace(1, 0, 300); c.add(x, y, 0.118 * k + r.normal(0, 0.0012), r.uniform(0.85, 1.0))
    return x


add('camera_burst', _burst, E, 'camera', 64, 0.8, framesPerSecond=8.5)


def _af(d, up):
    """Ring motor: a faint rush of teeth and a stop. No beep."""
    r = rng('camera_focus', d, up); n = c.secs(d); u = np.linspace(0, 1, n); v = np.sin(np.pi * u) ** 0.6; ph = np.cumsum(310 * (0.7 + 0.6 * v) * (1.0 if up else 0.9)) / SR; w = sum(np.sin(2 * np.pi * h * ph + h) / h ** 0.8 for h in (1, 2, 3, 5, 7, 11)); z = c.bandpass(r.standard_normal(n), 1800, 9000, 1) * (1 + 0.6 * np.sin(2 * np.pi * 2 * ph)); return near(layer(d + 0.08, ((0.35 * c.unit(w) + 0.8 * c.unit(z)) * v, 0.0, 0.7), (rec('wyzowl/interface/click-tap-soft'), d * 0.98, 0.35)), r)


add('camera_focus_01', lambda: _af(0.26, True), E, 'camera', 40, 0.6, family='camera_focus')
add('camera_focus_02', lambda: _af(0.38, False), E, 'camera', 40, 0.6, family='camera_focus')
for _i, _k in enumerate(('earshot/dial-click', 'wyzowl/interface/click-rocker-soft', 'wyzowl/interface/click-rocker-medium')):
    add('camera_dial_%02d' % (_i + 1), (lambda k=_k, i=_i: near(layer(0.12, (cut(pitch(rec(k), 1.0 + 0.05 * i), 0.1, 0.03), 0.0, 1.0), (mat.strike(mat.panel(rng('cd', i), 1300, (0.012, 0.006), 0.03), 0.0001), 0.0, 0.3)), rng('cd2', i))), E, 'camera', 44, 0.6, family='camera_dial')


def _zoom():
    r = rng('camera_zoom'); n = c.secs(0.55); v = c.adsr(n, [(0, 0), (0.12, 1), (0.42, 0.7), (0.55, 0)]); x = c.shape_t(r.standard_normal(n), curve([(200, -14), (600, -2), (1500, 0), (3500, -6), (9000, -20)]))[:n] * v * np.clip(1 + 0.4 * lfo(c.good(n), r, 20, 90, 0)[:n], 0, 2); return near(x, r)


add('camera_zoom', _zoom, E, 'camera', 40, 0.6)
add('camera_raise', lambda: near(layer(0.6, (rec(KR + 'cloth2'), 0.0, 0.6), (rec(KR + 'handleSmallLeather'), 0.10, 0.6), (mat.strike(mat.panel(rng('cr'), 380, (0.03, 0.012), 0.08), 0.0006), 0.30, 0.3)), rng('cr2')), E, 'camera', 46, 0.7)
add('camera_lower', lambda: near(layer(0.6, (rec(KR + 'cloth4'), 0.0, 0.7), (mat.strike(mat.panel(rng('cl'), 330, (0.03, 0.012), 0.08), 0.0009), 0.26, 0.35)), rng('cl2')), E, 'camera', 44, 0.7)
add('tripod_open', lambda: near(layer(1.1, (rec(WM + 'mechanical-slider-heavy'), 0.0, 0.7), (rec(WM + 'mechanical-lock-light'), 0.34, 0.7), (rec(WM + 'mechanical-slider-light'), 0.45, 0.6), (rec(WM + 'mechanical-lock-light'), 0.74, 0.7), (mat.earth(rng('tri'), 110, 0.15, 1), 0.92, 0.35)), rng('tri2')), E, 'camera', 58, 1.2)


# ---------------------------------------------------------------- pressure probe: a heavy squat instrument

def _probe(kind):
    r = rng('probe', kind)
    if kind.startswith('place'):
        i = int(kind[-1]); return near(layer(0.9, (mat.earth(r, 64 - 4 * i, 0.4, 1), 0.0, 0.85), (mat.strike(mat.panel(r, 118, (0.16, 0.05), 0.35, 1, 0.3), 0.0016), 0.002, 0.55), (mat.strike(mat.beam_steel(r, 0.4, 0.05, 0.3, 0.45), 0.0006), 0.004, 0.18), (mat.dust(0.4, r, 500, 5000, 0.01, 0.07), 0.0, 0.25), (mat.strike(mat.panel(r, 125, (0.12, 0.04), 0.3), 0.002), 0.14, 0.22), (rec(KR + 'dropLeather'), 0.0, 0.25)), r, 0.05)
    if kind == 'lift':
        return near(layer(0.9, (rec(KR + 'handleSmallLeather2'), 0.0, 0.5), (mat.strike(mat.beam_steel(r, 0.18, 0.012, 0.25, 0.3), 0.0003), 0.10, 0.3), (mat.creak(r, 0.3, np.linspace(44, 70, c.secs(0.3)), [560, 1020, 1800], [0.02, 0.015, 0.01]), 0.12, 0.18), (rec(KR + 'cloth1'), 0.2, 0.45)), r)
    if kind == 'latch':
        return near(layer(0.5, (rec(WM + 'mechanical-lock-heavy'), 0.0, 0.8), (rec(KR + 'metalLatch'), 0.02, 0.5), (mat.strike(mat.panel(r, 210, (0.06, 0.02), 0.15), 0.0008), 0.02, 0.4)), r)
    if kind == 'unlatch':
        return near(layer(0.5, (rec(WM + 'mechanical-latch-light'), 0.0, 0.8), (rec(KR + 'metalClick'), 0.03, 0.5), (mat.strike(mat.panel(r, 230, (0.05, 0.02), 0.12), 0.0008), 0.035, 0.3)), r)
    if kind == 'anchor':   # three blows on a ground stake
        x = np.zeros(c.secs(1.6))
        for k in range(3):
            c.add(x, layer(0.6, (mat.strike(mat.beam_steel(r, 0.42 - 0.06 * k, 0.02, 0.25, 0.4), 0.00025), 0.0, 0.8), (mat.earth(r, 96, 0.15, 1), 0.001, 0.45), (pitch(rec('kenney/impact-sounds/impactMetal_medium_00%d' % (k + 1)), 0.95), 0.0, 0.4)), 0.42 * k + r.uniform(0, 0.02), 0.85 + 0.1 * k)
        return near(x, r, 0.06)
    if kind == 'collect':
        return near(layer(1.0, (_probe('unlatch'), 0.0, 0.6), (_probe('lift'), 0.22, 0.8), (mat.dust(0.4, r, 700, 5000, 0.03, 0.12), 0.30, 0.2)), r)
    raise KeyError(kind)


def _chirp(done):
    """Instrument acknowledging: two soft reed-like pips that bend, over a relay click. Far from any alert: 70 ms each, quiet, sliding."""
    r = rng('probe_chirp', done); x = np.zeros(c.secs(0.42)); c.add(x, pk(rec(WM + 'mechanical-switch-light')), 0.0, 0.35)
    for k, (fa, fb) in enumerate((((620, 700), (830, 990)) if done else ((700, 560),))):
        n = c.secs(0.075); u = np.linspace(0, 1, n); ph = 2 * np.pi * np.cumsum(fa * (fb / fa) ** u) / SR; y = (np.sin(ph) + 0.30 * np.sin(2 * ph + 0.4) + 0.12 * np.sin(3 * ph)) * np.sin(np.pi * u) ** 0.8; c.add(x, y, 0.045 + 0.115 * k, 0.6)
    return c.conv(x, np.concatenate([[1.0], np.zeros(60), 0.3 * c.modal(0.03, [900, 1700, 2600], [0.012, 0.01, 0.008], [1, 0.7, 0.4], r)]))


for _k, _l, _rd in (('place_1', 72, 2), ('place_2', 72, 2), ('lift', 54, 1.2), ('latch', 60, 1.2), ('unlatch', 58, 1.2), ('anchor', 82, 3), ('collect', 58, 1.2)):
    add('probe_' + (_k if 'place' not in _k else 'place_0' + _k[-1]), (lambda k=_k: _probe(k)), E, 'probe', _l, _rd, **({'family': 'probe_place'} if 'place' in _k else {}))
add('probe_arm_chirp', lambda: _chirp(True), E, 'probe', 56, 1.2, note='armed and sending')
add('probe_disarm_chirp', lambda: _chirp(False), E, 'probe', 54, 1.2)


def _servo():
    r = rng('probe_servo'); n = c.secs(0.7); u = np.linspace(0, 1, n); v = c.adsr(n, [(0, 0), (0.08, 1), (0.6, 0.95), (0.7, 0)]); ph = np.cumsum(96 * v) / SR; w = sum(np.sin(2 * np.pi * h * ph + h) * a for h, a in ((2, 0.5), (6, 0.7), (11, 0.5), (18, 0.35), (33, 0.15))); z = c.bandpass(r.standard_normal(n), 900, 6500, 1) * (1 + 0.5 * np.sin(2 * np.pi * 6 * ph)); return near(layer(0.8, ((0.5 * c.unit(w) + 0.8 * c.unit(z)) * v, 0.0, 0.6), (rec('wyzowl/interface/click-latch-soft'), 0.68, 0.5)), r)


add('probe_servo', _servo, E, 'probe', 50, 1)


# ---------------------------------------------------------------- two-way radio

BAND = curve([(120, -40), (260, -18), (380, -4), (520, 0), (1200, 1), (2100, 4), (2800, 3), (3200, -2), (3700, -16), (4600, -36), (8000, -60)])


def _carrier(kind):
    """Received noise with nobody talking. desk: a clean broadcast carrier. net: an open channel. weak: signal fighting the noise at the edge of range."""
    r = rng('radio_carrier', kind); n = c.secs(10.0); h = c.noise(n, curve([(200, -10), (700, -3), (2000, 0), (3500, 2), (8000, 2)]), r); t = np.arange(n) / SR; hum = sum(np.sin(2 * np.pi * 120 * k * t + k) / k for k in (2, 3, 4, 5, 6, 9)); x = h.copy()
    if kind == 'desk':
        x = h + 0.10 * c.unit(hum) * (1 + 0.1 * lfo(n, r, 0.1, 1))
    if kind == 'weak':   # picket-fencing and little drop-outs
        x = h * np.exp(0.65 * lfo(n, r, 0.6, 11, 0.3)); G = [c.burst(0.02, 400, 6000, r.uniform(0.001, 0.005), r) for _ in range(12)]; k = c.poisson_times(16, n, r); x += c.scatter(n, G, k, r, r.pareto(1.9, len(k)).clip(0, 5) * 1.5 + 0.3, 0, (0.7, 1.4))
    return c.filt(x, BAND, True)


for _k, _l in (('desk', 36), ('net', 42), ('weak', 52)):
    add('radio_carrier_' + _k, (lambda k=_k: _carrier(k)), R, 'carrier', _l, 0.8, loop=True, quality=0.30, rate=24000, note={'desk': 'under every Weather Desk line', 'net': 'under a message on the two-way channels', 'weak': 'cross-fade in as RelaySignal falls or range grows'}[_k])


def _sferic(i):
    """A flash heard on the radio the instant it happens: strokes and leader steps as a tearing rattle of clicks, long before the thunder."""
    r = rng('radio_crackle', i); d = (0.18, 0.30, 0.45, 0.6, 0.85, 1.2)[i]; n = c.secs(d); x = np.zeros(n); strokes = np.cumsum(np.concatenate([[0.01], r.uniform(0.04, 0.16, 1 + i)])); strokes = strokes[strokes < d - 0.03]; t = np.arange(n) / SR; lam = np.full(n, 25.0)
    for s in strokes:
        lam += 2600 * np.exp(-np.maximum(t - s, 0) / 0.018) * (t >= s) * r.uniform(0.4, 1.0)
    G = [c.burst(0.010, 300, 9000, float(np.exp(r.uniform(np.log(0.0002), np.log(0.0025)))), r) for _ in range(20)]; k = c.poisson_times(lam, n, r); x = c.scatter(n, G, k, r, r.pareto(1.5, len(k)).clip(0, 9) * 0.12 + 0.03, 0, (0.6, 1.5), False)
    for s in strokes:
        c.add(x, pk(c.burst(0.05, 250, 7000, 0.006, r, 0.0004)), s, r.uniform(0.5, 1.0))
    return c.shape_t(c.warm(x, 1.2), BAND, 0.02)


for _i in range(6):
    add('radio_crackle_%02d' % (_i + 1), (lambda i=_i: _sferic(i)), R, 'static', 60, 0.8, family='radio_crackle', rate=24000, quality=0.36, note='play at the time of the flash, level by distance')


def _squelch(opening):
    r = rng('radio_squelch', opening); m = c.secs(0.05 if opening else 0.17); q = c.noise(max(m, 2048), curve([(200, -8), (900, -2), (2500, 0), (6000, 2)]), r)[:m] * np.minimum(1, np.arange(m) / 30.0) * np.clip((m - np.arange(m)) / 80.0, 0, 1); x = np.zeros(m + 400); x[:m] = 0.5 * q; k = c.shape_t(np.concatenate([[1.0], np.zeros(300)]), curve([(200, -8), (900, 0), (2600, 2), (5000, -18)])); c.add(x, pk(k), 0.0 if opening else (m - 60) / SR, 0.6); return c.shape_t(x, BAND, 0.01)


add('radio_squelch_open', lambda: _squelch(True), R, 'static', 52, 0.8, rate=24000)
add('radio_squelch_close', lambda: _squelch(False), R, 'static', 54, 0.8, rate=24000)
add('radio_ptt_down', lambda: near(layer(0.2, (rec('wyzowl/interface/click-button-firm'), 0.0, 0.8), (mat.strike(mat.panel(rng('ptt'), 520, (0.02, 0.01), 0.05), 0.0005), 0.001, 0.5)), rng('ptt2')), R, 'handling', 46, 0.6)
add('radio_ptt_up', lambda: near(layer(0.2, (pitch(rec('wyzowl/interface/click-button-medium'), 1.08), 0.0, 0.8), (mat.strike(mat.panel(rng('ptu'), 600, (0.018, 0.008), 0.04), 0.0004), 0.001, 0.35)), rng('ptu2')), R, 'handling', 44, 0.6)
add('radio_pick_up', lambda: near(layer(0.6, (rec(WM + 'mechanical-latch-light'), 0.0, 0.5), (rec(KR + 'handleSmallLeather'), 0.03, 0.5), (mat.creak(rng('coil'), 0.25, 55.0, [900, 1700, 2900], [0.02, 0.012, 0.008]), 0.10, 0.10)), rng('rpu')), R, 'handling', 48, 0.7)
add('radio_hang_up', lambda: near(layer(0.4, (rec(WM + 'mechanical-lock-light'), 0.02, 0.8), (mat.strike(mat.panel(rng('rhu'), 340, (0.03, 0.012), 0.08), 0.0005), 0.02, 0.5)), rng('rhu2')), R, 'handling', 50, 0.7)
add('radio_channel_click', lambda: near(layer(0.15, (rec('earshot/dial-click'), 0.0, 0.8), (rec(WM + 'mechanical-switch-light'), 0.004, 0.6)), rng('rcc')), R, 'handling', 46, 0.6)
