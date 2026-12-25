"""Everything on the pickup that clicks, slams, squeaks or gets hit. Recorded latches and doors give the small irregular detail; modelled panels, seals and cab air
give this truck its weight."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, lfo, rng, undb
from .found import loop_from, pitch, rec
from .lib import add
from .rain import cab_ir
from .wind import cab_modes, flow

V = 'Vehicle'
CAB_EQ = curve([(35, -4), (80, 0), (400, 0), (1500, -3), (4000, -9), (9000, -18), (16000, -30)])


def cab(x, r):
    """Puts a dry sound inside the closed truck."""
    return c.conv(c.shape_t(x, CAB_EQ), cab_ir(r, 1)[:, 0])


def near(x, r, amount=0.16):
    """A control within arm's reach: mostly direct sound, a breath of cab around it."""
    ir = cab_ir(r, 1)[:, 0]; ir = np.concatenate([[1.0], ir[1:] * amount]); return c.conv(c.shape_t(x, curve([(60, -10), (130, -2), (300, 0), (6000, 0), (14000, -5)])), ir)


def short(x, tau):
    """Stops a recorded latch from ringing on."""
    return x * np.exp(-np.arange(len(x)) / SR / tau)


HEAVY = curve([(26, -14), (45, -5), (85, 0), (16000, 0)])


def layer(n, *parts):
    """parts: (signal, at seconds, gain)."""
    x = np.zeros(c.secs(n))
    for (y, at, g) in parts:
        c.add(x, y / (np.max(np.abs(y)) + 1e-9), at, g)
    return x


# ---------------------------------------------------------------- doors

def _air(r, f, d, dur=0.4):
    """The cab breathing as a door seals: one soft low pressure cycle."""
    n = c.secs(dur); t = np.arange(n) / SR; return np.sin(2 * np.pi * f * t) * np.exp(-t / d) * (1 - np.exp(-t / 0.004))


def door_close(r, force, inside):
    latch = short(rec('wyzowl/mechanical/mechanical-latch-heavy'), 0.022); slam = rec('earshot/car_door-slam'); p = mat.strike(mat.panel(r, 96, (0.13, 0.035), 0.35, 1.0, 0.25), 0.0012 if force < 0.7 else 0.0007); g = c.modal(0.25, np.array([128, 187, 255, 338, 452, 610, 830]) * r.uniform(0.96, 1.04, 7), [0.13, 0.11, 0.09, 0.075, 0.06, 0.05, 0.04], [1, 0.9, 0.9, 0.7, 0.6, 0.5, 0.35], r)
    x = layer(0.9, (c.shape_t(pitch(slam, 0.80 + 0.12 * r.random()), curve([(40, -3), (110, 0), (2500, 2), (7000, 2), (14000, -4)])), 0.0, 1.0), (p, 0.0025, 0.40 * force), (mat.strike(g, 0.0009), 0.003, 0.40), (_air(r, 46, 0.032), 0.004, 0.42 * force), (_air(r, 71, 0.024), 0.003, 0.28 * force), (pitch(latch, 0.9), 0.012, 0.30), (pitch(latch, 1.15), 0.036, 0.20))
    k = c.poisson_times(30, c.secs(0.16), r); G = [mat.strike(mat.panel(r, r.uniform(300, 700), (0.04, 0.015), 0.07, 0.7, 0.7), 0.0002) for _ in range(6)]
    for q in k:
        c.add(x, G[int(r.integers(6))], 0.03 + q / SR, 0.05 * force * r.uniform(0.3, 1))
    x = c.warm(c.shape_t(x, HEAVY), 0.9)
    return cab(c.shape_t(x, curve([(700, 0), (2500, 4), (8000, 8), (16000, 6)])), r) if inside else mat.outdoors(x, r, 0.12, 0.04, 0.35)


def door_open(r, inside):
    latch = short(rec('wyzowl/mechanical/mechanical-latch-light'), 0.02); h = short(rec('kenney/rpg-audio/metalLatch'), 0.05); hinge = mat.creak(r, 0.42, 34 + 22 * np.sin(np.pi * np.linspace(0, 1, c.secs(0.42))), [330, 610, 980, 1620, 2700], [0.03, 0.025, 0.02, 0.012, 0.008], c.adsr(c.secs(0.42), [(0, 0), (0.1, 0.6), (0.3, 1), (0.42, 0)]), 0.2, 0.0004, -0.4)
    seal = c.burst(0.14, 300, 3500, 0.03, r, 0.006); x = layer(1.0, (pitch(latch, 0.8), 0.0, 0.7), (pitch(h, 0.75), 0.03, 0.35), (mat.strike(mat.panel(r, 105, (0.09, 0.03), 0.2, 1.0, 0.3), 0.0015), 0.045, 0.45), (seal, 0.05, 0.18), (_air(r, 44, 0.03), 0.055, 0.14), (hinge, 0.14, 0.09), (mat.strike(mat.panel(r, 88, (0.08, 0.03), 0.2, 1.0, 0.1), 0.004), 0.62, 0.16)); return cab(x, r) if inside else mat.outdoors(x, r, 0.10, 0.03, 0.4)


for _i, _f in enumerate((0.55, 0.8, 1.0)):
    for _in in (True, False):
        add('door_close_%s_%02d' % ('in' if _in else 'out', _i + 1), (lambda i=_i, f=_f, q=_in: door_close(rng('door_close', i, q), f, q)), V, 'door', 74 + 12 * _f - (4 if _in else 0), 2.5, family='door_close_' + ('in' if _in else 'out'), force=_f)
for _i in range(2):
    for _in in (True, False):
        add('door_open_%s_%02d' % ('in' if _in else 'out', _i + 1), (lambda i=_i, q=_in: door_open(rng('door_open', i, q), q)), V, 'door', 62, 2, family='door_open_' + ('in' if _in else 'out'))


def _wind_slam():
    """A door torn out of the hand by the wind: hinge at full stretch, check strap, then metal."""
    r = rng('door_wind_slam'); x = door_close(r, 1.3, False); y = np.zeros(len(x) + c.secs(0.3)); h = mat.creak(r, 0.2, np.linspace(60, 160, c.secs(0.2)), [420, 800, 1350, 2300], [0.03, 0.02, 0.015, 0.01], None, 0.2); c.add(y, h, 0.0, 0.18); c.add(y, x / np.max(np.abs(x)), 0.19, 1.0); s = c.conv(mat.sheet(r, 1.0, 0.0008, (0.6, 0.15), 0.7, 70), c.force(0.0006)); c.add(y, s / np.max(np.abs(s)), 0.195, 0.4); return c.warm(y, 1.6)


add('door_wind_slam', _wind_slam, V, 'door', 98, 4, priority=5, caption='Door slams')


def _tailgate(close):
    r = rng('tailgate', close); s = c.conv(mat.sheet(r, 0.9, 0.0009, (0.55, 0.12), 0.7, 82, 0.8), c.force(0.0009)); ch = rec('kenney/impact-sounds/impactMetal_medium_000' if close else 'kenney/impact-sounds/impactMetal_light_002')
    parts = [(short(rec('wyzowl/mechanical/mechanical-latch-heavy'), 0.025), 0.0 if not close else 0.02, 0.55), (mat.strike(mat.panel(r, 84, (0.26, 0.06), 0.5, 1, 0.3), 0.0012), 0.0 if close else 0.34, 0.95), (s, 0.002 if close else 0.342, 0.45), (pitch(ch, 0.7), 0.004 if close else 0.345, 0.4), (_air(r, 58, 0.03), 0.003 if close else 0.345, 0.22)]
    if not close:
        parts += [(mat.creak(r, 0.26, np.linspace(26, 60, c.secs(0.26)), [380, 760, 1300, 2100], [0.03, 0.02, 0.02, 0.01]), 0.06, 0.12), (c.lowpass(rec('earshot/chain-rattle')[:c.secs(0.3)] * np.linspace(1, 0, c.secs(0.3)), 6000, 2), 0.36, 0.12), (mat.strike(mat.panel(r, 90, (0.16, 0.05), 0.35), 0.001), 0.47, 0.30)]
    else:
        parts += [(rec('kenney/rpg-audio/metalLatch'), 0.05, 0.28)]
    return mat.outdoors(c.warm(layer(1.2, *parts), 0.8), r, 0.14, 0.05, 0.6)


add('tailgate_open', lambda: _tailgate(False), V, 'door', 80, 3)
add('tailgate_close', lambda: _tailgate(True), V, 'door', 88, 3)


def _hood(close):
    r = rng('hood', close); s = c.conv(mat.sheet(r, 1.4, 0.0008, (0.4, 0.09), 0.5, 62, 1.0), c.force(0.0012)); x = layer(1.0, (short(rec('wyzowl/mechanical/mechanical-latch-heavy' if close else 'wyzowl/mechanical/mechanical-latch-light'), 0.022), 0.0, 0.5), (mat.strike(mat.panel(r, 70, (0.22, 0.05), 0.5), 0.0015), 0.004, 0.9 if close else 0.35), (s, 0.006, 0.45 if close else 0.2), (_air(r, 60, 0.03), 0.004, 0.22 if close else 0.08), (c.modal(0.3, np.array([140, 214, 305, 420, 590]) * r.uniform(0.96, 1.04, 5), [0.16, 0.12, 0.10, 0.07, 0.05], [1, 0.9, 0.7, 0.6, 0.4], r), 0.005, 0.45 if close else 0.2), (mat.creak(r, 0.5, np.linspace(24, 44, c.secs(0.5)), [300, 640, 1100, 1900], [0.04, 0.03, 0.02, 0.01]), 0.12, 0.0 if close else 0.14)); return mat.outdoors(x, r, 0.12, 0.04, 0.5)


add('hood_open', lambda: _hood(False), V, 'door', 66, 2)
add('hood_close', lambda: _hood(True), V, 'door', 84, 3)


# ---------------------------------------------------------------- cabin controls

def _belt(kind):
    r = rng('belt', kind); n = c.secs(0.62); web = c.shape_t(r.standard_normal(n), curve([(200, -20), (600, -6), (1600, 0), (5000, -3), (12000, -14)]))[:n] * c.adsr(n, [(0, 0), (0.07, 0.6), (0.30, 1), (0.54, 0.5), (0.62, 0)]) * np.clip(1 + 0.5 * lfo(c.good(n), r, 18, 60, 0.0)[:n], 0.1, 2.5); reel = mat.creak(r, 0.62, np.linspace(46, 74, n), [900, 1700, 2900, 4300], [0.012, 0.010, 0.008, 0.005], c.adsr(n, [(0, 0), (0.07, 0.6), (0.4, 1), (0.62, 0)]), 0.25)
    if kind == 'pull':
        return near(layer(0.9, (web, 0.0, 0.8), (reel, 0.0, 0.25), (rec('kenney/rpg-audio/clothBelt'), 0.02, 0.6)), r)
    if kind == 'latch':
        return near(layer(0.4, (rec('earshot/belt-buckle')[:c.secs(0.25)], 0.0, 0.35), (short(rec('wyzowl/mechanical/mechanical-lock-light'), 0.03), 0.0, 0.6), (rec('wyzowl/interface/click-latch-firm'), 0.012, 0.9), (mat.strike(mat.panel(r, 320, (0.03, 0.012), 0.08, 1, 0.5), 0.0004), 0.014, 0.3)), r)
    return near(layer(1.0, (rec('wyzowl/interface/click-latch-medium'), 0.0, 0.8), (web[::-1], 0.06, 0.6), (reel[::-1], 0.06, 0.2), (mat.strike(mat.plank(r, 0.10, 0.006, hold=0.03, dur=0.08), 0.0004), 0.70, 0.45), (mat.strike(mat.panel(r, 260, (0.03, 0.012), 0.08), 0.0004), 0.74, 0.2)), r)


add('belt_pull', lambda: _belt('pull'), V, 'cabin', 52, 1)
add('belt_latch', lambda: _belt('latch'), V, 'cabin', 58, 1)
add('belt_release', lambda: _belt('release'), V, 'cabin', 57, 1)


def _brake_lever(on):
    r = rng('handbrake', on); th = mat.strike(mat.panel(r, 150, (0.06, 0.022), 0.13, 1.0, 0.4), 0.0009)
    if on:   # pawl over the teeth, slower as the cable tightens
        G = [short(rec('wyzowl/mechanical/mechanical-ratchet-heavy'), 0.012), short(rec('earshot/toggle-latch'), 0.03), short(rec('kenney/rpg-audio/metalClick'), 0.03)]; parts = [(pitch(G[i % 3], 0.92 + 0.02 * i), 0.050 * i + 0.0016 * i * i, 0.45 + 0.05 * i) for i in range(7)] + [(mat.creak(r, 0.36, np.linspace(50, 80, c.secs(0.36)), [620, 1150, 1900, 3100], [0.02, 0.015, 0.01, 0.007]), 0.04, 0.07), (th, 0.42, 0.3)]
    else:
        parts = [(rec('wyzowl/interface/click-button-firm'), 0.0, 0.5), (short(rec('wyzowl/mechanical/mechanical-latch-heavy'), 0.02), 0.05, 0.5), (th, 0.10, 0.7), (short(rec('kenney/rpg-audio/metalLatch'), 0.04), 0.102, 0.35)]
    return near(layer(0.8, *parts), r)


add('handbrake_on', lambda: _brake_lever(True), V, 'cabin', 62, 1)
add('handbrake_off', lambda: _brake_lever(False), V, 'cabin', 62, 1)


def _lever(i):
    r = rng('gear_lever', i); return near(layer(0.5, (short(rec('wyzowl/mechanical/mechanical-lock-heavy'), 0.03), 0.0, 0.5), (short(rec(('earshot/toggle-rocker', 'earshot/switch-industrial', 'earshot/lock-latch')[i]), 0.05), 0.0, 0.4), (mat.strike(mat.panel(r, 170 + 20 * i, (0.05, 0.018), 0.12, 1, 0.4), 0.0009), 0.008, 0.42), (mat.strike(mat.panel(r, 110, (0.07, 0.025), 0.15, 1, 0.1), 0.002), 0.03, 0.22), (rec('wyzowl/interface/click-latch-soft'), 0.06, 0.3)), r)


for _i in range(3):
    add('gear_lever_%02d' % (_i + 1), (lambda i=_i: _lever(i)), V, 'cabin', 60, 1, family='gear_lever')

for _n, _k, _k2, _p, _s in (('switch_toggle_on', 'wyzowl/interface/click-toggle-on-firm', 'earshot/toggle-on', 0.95, 54), ('switch_toggle_off', 'wyzowl/interface/click-toggle-off-firm', 'earshot/toggle-off', 0.92, 53), ('switch_rocker', 'wyzowl/interface/click-rocker-firm', 'earshot/toggle-rocker_on', 0.95, 53), ('switch_knob', 'wyzowl/mechanical/mechanical-switch-light', 'earshot/dial-click', 1.0, 52), ('switch_heavy', 'wyzowl/mechanical/mechanical-switch-heavy', 'earshot/switch-heater', 0.9, 58), ('button_press', 'wyzowl/interface/click-button-medium', 'earshot/switch-push', 1.0, 50)):
    add(_n, (lambda k=_k, k2=_k2, p=_p, n=_n: near(layer(0.22, (short(pitch(rec(k), p), 0.035), 0.0, 0.8), (short(pitch(rec(k2)[:c.secs(0.2)], p), 0.04), 0.0, 0.5), (c.modal(0.06, np.array([310, 480, 760]) * rng(n).uniform(0.9, 1.1), [0.022, 0.016, 0.012], [1, 0.7, 0.4], rng(n)), 0.0004, 0.10)), rng(n))), V, 'cabin', _s, 0.8)


def _relay(tock):
    r = rng('indicator', tock); f = np.array([1450, 2300, 3350, 4800]) * (0.84 if tock else 1.0); y = c.modal(0.05, f, [0.012, 0.009, 0.007, 0.005], [0.9, 1, 0.7, 0.4], r); x = np.zeros(c.secs(0.07)); c.add(x, mat.strike(y, 0.00012), 0.0, 1.0); c.add(x, mat.strike(y, 0.0001), 0.0032, 0.35); c.add(x, c.modal(0.05, [420, 640], [0.02, 0.015], [1, 0.6], r), 0.0004, 0.22); return near(x, r)


add('indicator_tick', lambda: _relay(False), V, 'cabin', 48, 0.8)
add('indicator_tock', lambda: _relay(True), V, 'cabin', 47, 0.8)


def _horn(loop):
    """Two electric diaphragm horns a major-ish third apart: a hammered diaphragm gives hard harmonics, the bell lifts 2 to 3.5 kHz."""
    r = rng('horn'); sec = 2.0 if loop else 0.42; n = c.secs(sec); t = np.arange(n) / SR; x = np.zeros(n); up = np.ones(n) if loop else (1 - 0.06 * np.exp(-t / 0.018))
    for (f, g, d) in ((393.0, 1.0, 0.24), (494.0, 0.85, 0.27)):
        ph = np.cumsum(f * up) / SR; q = ph % 1.0; w = np.where(q < d, np.sin(np.pi * q / d), -0.25 * np.sin(np.pi * (q - d) / (1 - d))); w = np.tanh(3.0 * w + 0.4); x += g * (w - np.mean(w)) * (1 + 0.02 * lfo(c.good(n) if not loop else n, r, 2, 14)[:n])
    y = c.filt(x, curve([(200, -16), (393, -4), (900, 0), (2100, 7), (2900, 8), (3800, 2), (6000, -8), (10000, -18), (16000, -32)]), loop)
    return y if loop else mat.outdoors(y * c.adsr(n, [(0, 0), (0.012, 1), (sec - 0.03, 1), (sec, 0)]), r, 0.10, 0.03, 0.5)


add('horn_loop', lambda: _horn(True), V, 'horn', 106, 8, loop=True, quality=0.40, priority=6)
add('horn_tap', lambda: _horn(False), V, 'horn', 104, 8, priority=6)


def _fan(level):
    r = rng('defrost', level); n = c.secs(5.0); hi = level == 'high'; x = c.unit(c.noise(n, curve([(60, -12), (140, -2), (300, 0), (700, -2 if hi else -6), (1500, -5 if hi else -13), (3500, -13 if hi else -24), (9000, -28 if hi else -42)]), r)); t = np.arange(n) / SR; b = 178.0 if hi else 96.0; tone = sum(np.sin(2 * np.pi * round(b * k * 5) / 5 * t + k) * a for k, a in ((1, 0.5), (2, 0.35), (5, 0.22), (10, 0.10))); return c.conv(x + 0.18 * tone * (1 + 0.1 * lfo(n, r, 0.5, 5)), cab_ir(r, 1)[:, 0], True)


add('cab_fan_low', lambda: _fan('low'), V, 'cabin', 46, 0, loop=True, quality=0.30)
add('cab_fan_high', lambda: _fan('high'), V, 'cabin', 58, 0, loop=True, quality=0.32)


def _window(up):
    """Small brushed motor and cable drum inside the door skin: a whirr whose pitch hunts, felt rubbing on glass."""
    r = rng('window', up); n = c.secs(2.0); hunt = 1 + 0.012 * lfo(n, r, 3, 18) + 0.010 * np.sin(2 * np.pi * 6.5 * np.arange(n) / SR); base = 138.0 if up else 156.0; ph = np.cumsum(base * hunt) / SR; ph *= round(ph[-1]) / ph[-1]; am = np.clip(1 + 0.25 * lfo(n, r, 6, 40, 0.2), 0.2, 2); x = sum(np.sin(2 * np.pi * k * ph + r.uniform(0, 6)) * a for k, a in ((1, 0.30), (2, 0.28), (3, 0.42), (5, 0.30), (8, 0.35), (11, 0.22), (16, 0.24), (24, 0.12), (27, 0.10))) * am
    brush = c.unit(c.noise(n, curve([(250, -16), (700, -4), (1600, 0), (3200, 0), (6500, -8), (13000, -22)]), r)) * np.clip(1 + 0.5 * np.sin(2 * np.pi * 8 * ph), 0.1, 2) * np.exp(0.25 * lfo(n, r, 4, 40)); felt = c.unit(c.noise(n, curve([(150, -8), (350, 0), (900, -4), (2500, -14), (8000, -30)]), r)) * np.exp(0.4 * lfo(n, r, 1, 9)); return c.conv(0.55 * c.unit(x) + 0.75 * brush + 0.45 * felt, np.concatenate([[1.0], cab_ir(r, 1)[1:, 0] * 0.2]), True)


add('window_motor_up', lambda: _window(True), V, 'cabin', 56, 1, loop=True, quality=0.34)
add('window_motor_down', lambda: _window(False), V, 'cabin', 56, 1, loop=True, quality=0.34)
add('window_stop', lambda: near(layer(0.4, (mat.strike(mat.panel(rng('ws'), 118, (0.09, 0.03), 0.2, 1, 0.2), 0.002), 0.0, 0.8), (c.burst(0.08, 300, 2600, 0.02, rng('ws2'), 0.003), 0.0, 0.25)), rng('ws3')), V, 'cabin', 58, 1)
add('key_turn', lambda: near(layer(0.6, (rec('earshot/keys-jingle')[:c.secs(0.3)], 0.0, 0.16), (short(rec('earshot/lock-key')[:c.secs(0.3)], 0.12), 0.06, 0.6), (short(rec('wyzowl/mechanical/mechanical-switch-light'), 0.04), 0.30, 0.8)), rng('key')), V, 'cabin', 52, 0.8)


# ---------------------------------------------------------------- suspension and body

def _thump(i):
    """Wheel and body over a bump: tyre and spring give the weight, bushings and loose things the character. i rises with severity."""
    r = rng('susp_thump', i); s = (0.45, 0.55, 0.7, 0.8, 0.95, 1.1)[i]; x = layer(0.9, (mat.earth(r, 52 - 3 * i, 0.4), 0.0, 1.0), (c.modal(0.5, np.array([44, 67, 93, 128, 176]) * r.uniform(0.95, 1.05, 5), [0.22, 0.18, 0.13, 0.09, 0.07], [1, 0.8, 0.6, 0.4, 0.3], r), 0.004, 0.65), (mat.strike(mat.panel(r, r.uniform(120, 180), (0.09, 0.03), 0.2, 1, 0.3), 0.0018), 0.008, 0.28 * s), (mat.strike(mat.beam_steel(r, 0.5, 0.03, 0.12, 0.2), 0.0008), 0.012, 0.12 * s), (mat.earth(r, 58, 0.3), 0.11 + 0.02 * r.random(), 0.35))
    for _ in range(int(3 + 4 * s)):
        c.add(x, mat.strike(mat.panel(r, r.uniform(260, 800), (0.05, 0.015), 0.08, 0.8, 0.6), 0.0003), r.uniform(0.01, 0.22), 0.05 * s * r.uniform(0.3, 1))
    return c.warm(x, 0.9)


for _i in range(6):
    add('susp_thump_%02d' % (_i + 1), (lambda i=_i: _thump(i)), V, 'suspension', 64 + 4 * _i, 2, family='susp_thump', severity=round((_i + 1) / 6, 2))


def _bottom(i):
    r = rng('susp_bottom', i); x = layer(1.1, (mat.earth(r, 44, 0.5), 0.0, 1.0), (mat.strike(mat.panel(r, 64, (0.30, 0.07), 0.6, 1, 0.4), 0.0009), 0.003, 0.85), (mat.strike(mat.beam_steel(r, 0.9, 0.08, 0.35, 0.5), 0.0004), 0.004, 0.45), (c.conv(mat.sheet(r, 1.0, 0.0009, (0.35, 0.08), 0.5, 70), c.force(0.0008)), 0.006, 0.30), (pitch(rec('kenney/impact-sounds/impactMetal_heavy_00%d' % i), 0.62), 0.002, 0.45)); return c.warm(mat.outdoors(x, r, 0.08, 0.02, 0.4), 1.5)


for _i in range(2):
    add('susp_bottom_%02d' % (_i + 1), (lambda i=_i: _bottom(i)), V, 'suspension', 94, 3, family='susp_bottom', priority=4)


def _rattle(rough):
    """Tools in the box, tailgate chain, sun visor, dash: loose things each with their own beat, driven by the same road."""
    r = rng('body_rattle', rough); n = c.secs(6.0); road = np.clip(1 + 0.6 * lfo(n, r, 1.5, 9, 0.2), 0, 3); x = np.zeros(n)
    for k in range(7):
        q = k % 4; G = [[lambda: mat.strike(mat.panel(r, r.uniform(240, 520), (0.06, 0.02), 0.1, 0.8, 0.6), 0.0003), lambda: mat.strike(mat.beam_steel(r, r.uniform(0.10, 0.25), 0.012, 0.16, 0.2), 0.0002), lambda: mat.strike(mat.plank(r, r.uniform(0.08, 0.2), 0.006, hold=0.025, dur=0.06), 0.0003), lambda: c.burst(0.03, 1500, 8000, 0.004, r)][q]() for _ in range(6)]; G = [c.unit(g) for g in G]; t = c.poisson_times((6 + 22 * rough) * road ** 2 * r.uniform(0.3, 1.2), n, r); x += c.scatter(n, G, t, r, r.pareto(2.2, len(t)).clip(0, 4) * r.uniform(0.3, 1) + 0.1, 0, (0.93, 1.07))
    ch = c.lowpass(rec('earshot/chain-rattle'), 5500, 2); x += (0.5 if rough else 0.2) * c.unit(loop_from(ch, r, 6.0, 0.25)) * road * 0.5; return c.filt(x, CAB_EQ)


add('body_rattle_light', lambda: _rattle(0.25), V, 'body', 50, 1, loop=True, quality=0.42)
add('body_rattle_heavy', lambda: _rattle(1.0), V, 'body', 66, 1, loop=True, quality=0.44)


def _creak(i):
    """Trim against trim and a door seal rubbing: dry, nervous, no bass."""
    r = rng('cab_creak', i); d = (0.32, 0.5, 0.26, 0.7)[i]; n = c.secs(d); e = np.sin(np.pi * np.linspace(0, 1, n)) ** 1.2 * np.clip(1 + 0.8 * lfo(c.good(n), r, 4, 18, 0.2)[:n], 0.05, 2.2); f = (64, 38, 92, 27)[i] * (0.7 + 0.6 * np.sin(np.pi * np.linspace(0, 1, n))); y = mat.creak(r, d, f, np.array([540, 860, 1370, 2050, 3100, 4500]) * r.uniform(0.85, 1.15), [0.022, 0.018, 0.013, 0.010, 0.008, 0.006], e, 0.32, 0.0002, -0.1, None, 0.5, 0.35); q = pitch(rec(('kenney/rpg-audio/creak1', 'earshot/bed-creak', 'kenney/rpg-audio/creak2', 'earshot/floor-creak')[i]), (0.8, 0.9, 1.0, 0.8)[i]); return near(layer(d + 0.12, (y, 0.0, 0.7), (q[:c.secs(d)], 0.03, 0.6)), r)


for _i in range(4):
    add('cab_creak_%02d' % (_i + 1), (lambda i=_i: _creak(i)), V, 'body', 52, 1, family='cab_creak')


# ---------------------------------------------------------------- collisions

def _crash(i, heavy):
    r = rng('crash', heavy, i); d = 2.2 if heavy else 1.1; x = np.zeros(c.secs(d)); hits = 3 if heavy else 1; at = 0.0
    for h in range(hits):
        g = 0.75 ** h; c.add(x, c.unit(mat.earth(r, 46 + 8 * h, 0.4)) * 0.25, at, 1.3 * g); c.add(x, mat.strike(mat.panel(r, r.uniform(58, 80), (0.32, 0.06), 0.7, 1, 0.5), 0.0006), at + 0.001, 0.9 * g); s = c.conv(mat.sheet(r, 1.5, 0.0008, (0.55, 0.12), 0.9, 66, 1.2), c.force(0.0005)); c.add(x, s / np.max(np.abs(s)), at + 0.002, (0.75 if heavy else 0.4) * g); c.add(x, pitch(rec('kenney/impact-sounds/impactMetal_heavy_00%d' % ((i + h) % 5)), r.uniform(0.6, 0.8)), at, 0.5 * g); c.add(x, mat.fracture(0.35, 0.02, r, [mat.panel(r, r.uniform(150, 420), (0.08, 0.02), 0.15, 0.7, 0.8) for _ in range(5)], 8, 46), at, 0.55 * g); at += r.uniform(0.10, 0.22)
    if heavy:   # panels folding, trim and glass coming off
        n = c.secs(0.8); b = mat.scrape(r, 0.8, c.adsr(n, [(0, 1), (0.3, 0.5), (0.8, 0)]), mat.sheet(r, 1.2, 0.0008, (0.3, 0.08), 0.4, 80), 900, None, (200, 6000)); c.add(x, b, 0.05, 0.35); c.add(x, mat.debris_fall(1.6, r, [mat.panel(r, r.uniform(200, 600), (0.12, 0.03), 0.2) for _ in range(6)] + [mat.shard(r, r.uniform(0.02, 0.05)) for _ in range(6)], 26, 0.15, 0.5), 0.05, 0.4)
    else:
        c.add(x, mat.debris_fall(0.9, r, [mat.panel(r, r.uniform(300, 800), (0.10, 0.03), 0.15) for _ in range(5)], 6, 0.08, 0.25), 0.03, 0.22)
    return mat.outdoors(c.warm(x, 1.8 if heavy else 1.2), r, 0.16, 0.06, 0.8)


for _i in range(3):
    add('crash_light_%02d' % (_i + 1), (lambda i=_i: _crash(i, False)), V, 'collision', 96, 5, family='crash_light', priority=6)
for _i in range(2):
    add('crash_heavy_%02d' % (_i + 1), (lambda i=_i: _crash(i, True)), V, 'collision', 114, 10, family='crash_heavy', priority=9, caption='Heavy impact')


def _scrape_loop():
    r = rng('metal_scrape'); n = c.secs(4.0); v = np.exp(0.35 * lfo(n, r, 0.5, 7)); ir = mat.sheet(r, 1.2, 0.0008, (0.30, 0.09), 0.45, 95, 0.6, 0.2); m = c.secs(0.5); vv = np.concatenate([v[-m:], v]); y = mat.scrape(r, len(vv) / SR, vv, ir, 2600, None, (180, 8000))
    y = y[m:] ; k = c.secs(0.25); y[-k:] = y[-k:] * np.linspace(1, 0, k) ** 0.5 + (mat.scrape(r, 0.75, 1.0, ir, 2600, None, (180, 8000))[-k:]) * np.linspace(0, 1, k) ** 0.5; f = np.array([870, 1340, 2050]); sq = ck.resbank(np.concatenate([y, y]), f, 6.9 / np.array([0.12, 0.09, 0.06]), [1, 0.7, 0.4], np.exp(0.06 * np.concatenate([lfo(n, r, 1, 8)] * 2)))[n:]; x = c.unit(y) + 0.5 * c.unit(sq); w = c.secs(0.06); x2 = np.concatenate([x, x[:w]]); x2[:w] = x[:w] * np.linspace(0, 1, w) ** 0.5 + 0 * x[:w]; e = np.ones(n); e[:w] = np.linspace(0, 1, w) ** 0.5; e[-w:] = np.linspace(1, 0, w) ** 0.5; q = x * e; q[:w] += (np.roll(x, n // 2) * 1.0)[:w] * np.linspace(1, 0, w) ** 0.5; q[-w:] += (np.roll(x, n // 2))[-w:] * np.linspace(0, 1, w) ** 0.5; return q


add('metal_scrape', _scrape_loop, V, 'collision', 92, 4, loop=True, quality=0.44)


def _roll(i):
    r = rng('rollover_hit', i); x = layer(1.6, (mat.earth(r, 40, 0.6), 0.0, 1.2), (mat.strike(mat.panel(r, 55, (0.45, 0.08), 0.9, 1, 0.4), 0.0012), 0.004, 1.0), (c.conv(mat.sheet(r, 1.9, 0.0008, (0.8, 0.16), 1.2, 58, 1.6), c.force(0.0009)), 0.008, 0.7), (pitch(rec('kenney/impact-sounds/impactMetal_heavy_00%d' % (i + 2)), 0.5), 0.0, 0.5), (mat.debris_fall(1.4, r, [mat.panel(r, r.uniform(250, 700), (0.10, 0.03), 0.15) for _ in range(6)], 18, 0.04, 0.4), 0.05, 0.35), (mat.dust(0.9, r, 300, 4000, 0.03, 0.25), 0.02, 0.25)); return mat.outdoors(c.warm(x, 1.8), r, 0.14, 0.05, 0.8)


for _i in range(3):
    add('rollover_hit_%02d' % (_i + 1), (lambda i=_i: _roll(i)), V, 'collision', 108, 8, family='rollover_hit', priority=8)


def _pop(i):
    """Ears and door seals when the outside pressure falls away."""
    r = rng('pressure_pop', i); x = layer(0.6, (_air(r, 27, 0.10, 0.5), 0.0, 1.0), (mat.strike(mat.panel(r, 72, (0.18, 0.04), 0.35, 1, 0.1), 0.004), 0.01, 0.4), (c.burst(0.05, 400, 2500, 0.01, r, 0.002), 0.03, 0.10), (mat.creak(r, 0.3, 70.0, [310, 560, 930], [0.03, 0.02, 0.015]), 0.05, 0.07)); return cab(x, r)


for _i in range(2):
    add('pressure_pop_%02d' % (_i + 1), (lambda i=_i: _pop(i)), V, 'body', 80, 1, family='pressure_pop')
