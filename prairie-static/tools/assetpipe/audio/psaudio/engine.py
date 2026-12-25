"""The truck's 5.3-litre cross-plane V8 and everything bolted to it.

Gas path: every cylinder releases a blowdown pulse when its exhaust valve opens, then pushes the rest out. The pulses travel down a real exhaust (log manifolds of
different lengths, two catalysts, a Y-pipe whose legs differ, silencer, tailpipe) solved as acoustic transmission lines, so the uneven 90-180-270-180 firing of
each bank survives as the burble that makes an American truck. Intake, combustion knock, valve gear, injectors, fan and gears are added from the same crank angle.
Loops hold a whole number of engine cycles and are convolved on the circle; starting, stopping and stalling run the same model on a changing speed."""
import numpy as np

from . import core as c, ck, mat
from .core import SR, curve, rng, undb
from .lib import add
from .wind import cab_modes

ORDER = [0, 7, 6, 1, 5, 4, 3, 2]     # firing order 1-8-7-2-6-5-4-3, cylinders numbered from 0
BANK = [0, 1, 0, 1, 0, 1, 0, 1]      # odd numbers left, even right
RHO = 0.52


# ---------------------------------------------------------------- exhaust as transmission lines

def _pipe(ZL, f, L, S, cc, loss):
    """Input impedance and flow transfer of a pipe loaded with ZL. loss in nepers per metre at 1 kHz, rising with the root of frequency."""
    zc = RHO * cc / S; g = (loss * np.sqrt(np.maximum(f, 1) / 1000.0) + 2j * np.pi * f / cc) * L; ch, sh = np.cosh(g), np.sinh(g); d = ch + ZL / zc * sh; return (ZL * ch + zc * sh) / d, 1.0 / d


def _closed(f, L, S, cc, loss):
    zc = RHO * cc / S; g = (loss * np.sqrt(np.maximum(f, 1) / 1000.0) + 2j * np.pi * f / cc) * L; return zc / np.tanh(g + 1e-6)


def exhaust(f, hot, open_muffler=0.0):
    """Transfer from flow at each exhaust valve to pressure at one metre from the tailpipe. hot 0..1: gas temperature from idle to full load."""
    f = np.maximum(f, 4.0); k = 1 + 0.10 * hot; cm, cd, cp, cs, ct = 560 * k, 530 * k, 490 * k, 450 * k, 415 * k; w = 2 * np.pi * f
    a = 0.036; S = np.pi * a * a; Z = RHO * ct / S * (0.25 * (w * a / ct) ** 2 + 0.6j * w * a / ct + 0.004); T = np.ones(len(f), complex)

    def seg(L, S, cc, loss):
        nonlocal Z, T
        Z, t = _pipe(Z, f, L, S, cc, loss); T = T * t
    seg(1.55, S, ct, 0.10); seg(0.10, 0.021, cs, 0.8); seg(0.09, 0.0052, cs, 0.4)               # over the axle; last chamber; baffle tube
    seg(0.24, 0.021, cs, 1.6 * (1 - 0.7 * open_muffler)); seg(0.12, 0.0050, cs, 0.4); seg(0.16, 0.021, cs, 1.8 * (1 - 0.7 * open_muffler))   # main chamber, baffle, entry chamber
    seg(1.45, 0.0040, cp, 0.10); ZY, TY = Z, T
    legs = (1.28, 0.74); manifold = []; Zside = []
    for b in range(2):   # what each leg looks like from the Y with nobody blowing into it
        prim = [0.46, 0.37, 0.28, 0.20]; Yb = sum(1 / _closed(f, q, 0.00115, cm, 0.25) for q in prim); z = 1 / Yb; z, _ = _pipe(z, f, 0.30, 0.0034, cd, 0.2); z, _ = _pipe(z, f, 0.17, 0.0095, cd, 1.8); z, _ = _pipe(z, f, legs[b], 0.0030, cp, 0.12); Zside.append(z)
    out = []
    for cyl in range(8):
        b = BANK[cyl]; other = Zside[1 - b]; Z = ZY * other / (ZY + other); T = TY * other / (ZY + other); seg(legs[b], 0.0030, cp, 0.12); seg(0.17, 0.0095, cd, 1.8); seg(0.30, 0.0034, cd, 0.2); prim = [0.46, 0.37, 0.28, 0.20]; me = cyl // 2
        Yo = sum(1 / _closed(f, q, 0.00115, cm, 0.25) for i, q in enumerate(prim) if i != me); T = T * (1 / Yo) / (Z + 1 / Yo); Z = 1 / (Yo + 1 / Z); Z, t = _pipe(Z, f, prim[me], 0.00115, cm, 0.25); T = T * t
        out.append(T * 1j * w * 1.2 / (4 * np.pi))
    return out


# ---------------------------------------------------------------- crank-angle events

class Crank:
    """Engine events for a speed record. phase counts four-stroke cycles."""

    def __init__(s, rpm, r, wrap, load, rough=0.03, jitter=0.6, uneven=0.05, dead=()):
        n = len(rpm); s.n, s.wrap, s.r = n, wrap, r; s.rpm = rpm; s.phase = np.concatenate([[0], np.cumsum(rpm / 120.0 / SR)]); tot = s.phase[-1]
        if wrap:
            s.phase *= round(tot) / tot; tot = round(tot)
        s.cycles = int(np.ceil(tot)); s.load = load; fixed = 1 + uneven * r.standard_normal(8); s.gain = np.clip(fixed * (1 + rough * r.standard_normal((s.cycles + 1, 8)) + 0.6 * rough * r.standard_normal((s.cycles + 1, 1))), 0.05, 2.5); s.jit = jitter * r.standard_normal((s.cycles + 1, 8)) / 720.0
        for q in dead:
            s.gain[:, q] = 0.04

    def events(s, offset_deg):
        """(time in samples, cylinder, gain, rpm there, load there) for something that happens offset degrees after each firing."""
        cyc = np.repeat(np.arange(-1, s.cycles + 1), 8); slot = np.tile(np.arange(8), s.cycles + 2); cy = np.array(ORDER)[slot]; ci = cyc % max(1, s.cycles); x = cyc + slot / 8.0 + offset_deg / 720.0 + s.jit[ci, cy]; tot = s.phase[-1]
        k = (x >= 0) & (x < tot); x, cy, ci = x[k], cy[k], ci[k]; t = np.interp(x, s.phase, np.arange(s.n + 1)); i = np.minimum(t.astype(int), s.n - 1); return t, cy, s.gain[ci, cy], s.rpm[i], s.load[i]

    def place(s, out, t, y):
        i = int(np.floor(t)); f = t - i; m = len(y)
        if s.wrap:
            idx = (i + np.arange(m)) % s.n; out[idx] += y * (1 - f); out[(idx + 1) % s.n] += y * f
        else:
            e = min(m, s.n - i - 1)
            if e > 0:
                out[i:i + e] += y[:e] * (1 - f); out[i + 1:i + 1 + e] += y[:e] * f


def blowdown(rpm, load):
    """Exhaust flow of one cylinder from valve opening, on a time axis. High load: a hard release; closed throttle: little more than the piston sweeping out thin gas."""
    d = rpm * 6.0; n = int(250.0 / d * SR); t = np.arange(n) / SR; deg = t * d; lift = np.clip(deg / 62.0, 0, 1) ** 1.6; tau = 0.0011 + 0.0016 * (1 - load) + 9.0 / d; q = lift * np.exp(-np.maximum(t - 22.0 / d, 0) / tau); sweep = np.sin(np.pi * np.clip(deg / 250.0, 0, 1)) ** 1.2 * (d / 9000.0) ** 0.8; rev = -0.35 * (1 - load) ** 2 * np.exp(-((deg - 26) / 12.0) ** 2)
    return (0.10 + 1.50 * load) * q + (0.10 + 0.22 * load) * sweep + rev * 0.4


def tick(r, f, dur=0.012, lo=1200, hi=9000):
    y = c.modal(dur, np.array(f) * r.uniform(0.97, 1.03, len(f)), 0.006, r.uniform(0.4, 1, len(f)), r); return y / np.max(np.abs(y)) + 0.35 * c.burst(dur, lo, hi, 0.0012, r)


def run(rpm, load, r, wrap=True, rough=0.03, jitter=0.6, uneven=0.05, open_muffler=0.0, dead=(), fuel=None):
    """All the parts of a running engine as separate signals: tail, intake, block, valve gear, fan, structure."""
    n = len(rpm); K = Crank(rpm, r, wrap, load, rough, jitter, uneven, dead); burn = np.ones(n) if fuel is None else fuel; m = n if wrap else c.good(n + SR); f = np.fft.rfftfreq(m, 1 / SR); mean_load = float(np.mean(load)); H = exhaust(f, 0.25 + 0.75 * mean_load, open_muffler); flow = np.zeros((8, n)); t, cy, g, rp, ld = K.events(128.0)
    for i in range(len(t)):
        fire = burn[min(int(t[i]), n - 1)]; K.place(flow[cy[i]], t[i], g[i] * blowdown(max(rp[i], 90.0), ld[i] * fire))
    tail = np.zeros(m // 2 + 1, complex); white = r.standard_normal(n); turb = 0.05 + 0.16 * mean_load
    for k in range(8):
        q = flow[k]; e = q + turb * white * np.abs(q) ** 1.3; tail += np.fft.rfft(e, m) * H[k]
    tail = np.fft.irfft(tail * (1 - np.exp(-(f / 22.0) ** 3)), m)[:n]; p = tail / (np.max(np.abs(tail)) + 1e-12)
    # strong waves steepen on the way: fronts sharpen, which is the rasp of an engine working hard
    eps = 0.00016 * mean_load ** 1.5 * SR; pos = np.arange(n) + eps * p; tail = ck.varispeed(tail, pos, wrap); out = {'tail': tail}

    def shaped(events, make, bankn=12):
        y = np.zeros(n); G = [make() for _ in range(bankn)]; t, cy, g, rp, ld = events
        for i in range(len(t)):
            K.place(y, t[i], G[int(r.integers(bankn))] * g[i] ** 0.5)
        return y
    # intake: suction pulses ring the plenum and duct, loud only when the throttle is open
    t, cy, g, rp, ld = K.events(372.0); suck = np.zeros(n)
    for i in range(len(t)):
        L = int(220.0 / (max(rp[i], 90.0) * 6.0) * SR); K.place(suck, t[i], np.sin(np.pi * np.arange(L) / L) ** 1.4 * (0.12 + ld[i]) * g[i] * (1 + 0.05 * r.standard_normal(L)))
    ih = lambda q: np.sqrt(sum((a / (1 + (Q * (q / f0 - f0 / np.maximum(q, 1))) ** 2)) for f0, Q, a in ((84, 3, 1.0), (205, 4, 0.9), (390, 4, 0.55), (640, 5, 0.25)))) * np.minimum(1, (q / 60.0)) / (1 + (q / 900.0) ** 2)
    out['intake'] = c.filt(np.gradient(suck) * 30, ih, wrap)
    # combustion heard through the iron: a knock per firing
    ev = K.events(9.0); y = np.zeros(n); G = [c.modal(0.03, np.array([410, 760, 1180, 1730, 2450, 3300]) * r.uniform(0.95, 1.05, 6), [0.02, 0.016, 0.013, 0.010, 0.008, 0.006], [0.8, 1, 0.9, 0.6, 0.35, 0.18], r) for _ in range(16)]
    for i in range(len(ev[0])):
        K.place(y, ev[0][i], G[int(r.integers(16))] * ev[2][i] * (0.18 + 0.82 * ev[4][i]) * burn[min(int(ev[0][i]), n - 1)])
    out['block'] = y
    # valves seating (sixteen a cycle), injectors, chain and belts
    valves = shaped(K.events(250.0), lambda: tick(r, [2100, 3400, 5200, 7100])) + 0.8 * shaped(K.events(598.0), lambda: tick(r, [1900, 3100, 4700, 6600])); inj = shaped(K.events(300.0), lambda: tick(r, [4300, 6900, 9300], 0.006, 4000, 14000)); out['valves'] = valves + 0.45 * inj
    turns = K.phase[:n] * 2 * np.pi * 2; wh = lambda o, a: a * np.sin(np.round(o * 2) / 2 * turns + r.uniform(0, 6.28))
    out['whine'] = wh(21.5, 0.5) + wh(43, 0.25) + wh(17, 0.35) + wh(32.5, 0.18) + wh(7, 0.3)
    fan = c.noise(n if wrap else c.good(n), curve([(80, -14), (200, -4), (500, 0), (1100, -2), (2600, -8), (6000, -20), (12000, -36)]), r)[:n]; out['fan'] = fan * (1 + 0.25 * np.sin(5 * turns * 0.9 * 0 + 5 * turns)) * (rpm / 2500.0) ** 2.2
    # through the mounts: firing order and its halves shaking the floor
    lo = lambda q: 1 / (1 + (q / 150.0) ** 3) * np.minimum(1, (q / 24.0) ** 2); shake = np.zeros(n); t, cy, g, rp, ld = K.events(22.0)
    for i in range(len(t)):
        L = int(95.0 / (max(rp[i], 90.0) * 6.0) * SR); K.place(shake, t[i], np.sin(np.pi * np.arange(L) / L) ** 2 * g[i] * (0.30 + 0.9 * ld[i]) * (1.0 if BANK[cy[i]] else 0.86))
    out['shake'] = c.filt(shake, lo, wrap); return out


OUT_EQ = curve([(24, -10), (45, 0), (160, 0), (400, 1), (900, 0), (2500, -2), (7000, -8), (15000, -20)])
IN_TL = curve([(24, 0), (60, 0), (110, -3), (220, -9), (450, -18), (900, -27), (2000, -36), (5000, -50), (12000, -70)])


def mix(p, rpm, load, inside, wrap):
    """Balance by ear position. rpm and load are the averages that set how much of each source there is."""
    u = {k: v / (c.rms(v) + 1e-12) for k, v in p.items()}; x = np.clip((rpm - 650) / 4550, 0, 1)
    if not inside:
        y = 1.0 * u['tail'] + (0.10 + 0.55 * load) * (0.6 + 0.6 * x) * u['intake'] * 0.55 + (0.12 + 0.16 * load + 0.08 * x) * u['block'] + (0.15 - 0.05 * load) * (0.7 + 0.5 * x) * u['valves'] + (0.05 + 0.22 * x) * u['fan'] + 0.025 * (0.4 + x) * u['whine']
        return c.filt(y, OUT_EQ, wrap)
    ex = c.filt(u['tail'], IN_TL, wrap); ex /= c.rms(ex); sh = cab_modes(u['shake'], wrap, 0.7); sh /= c.rms(sh); nt = c.filt(u['intake'], curve([(40, -4), (90, 0), (260, 0), (600, -6), (1500, -20), (4000, -40)]), wrap); nt /= c.rms(nt)
    bl = c.filt(u['block'] + 0.5 * u['valves'] + 0.3 * u['whine'], curve([(100, -10), (300, 0), (900, -3), (2200, -12), (5000, -28), (12000, -50)]), wrap); bl /= c.rms(bl); fn = c.filt(u['fan'], curve([(60, -4), (200, 0), (600, -5), (2000, -18), (6000, -40)]), wrap); fn /= c.rms(fn)
    return 0.85 * ex + (0.55 + 0.25 * (1 - x)) * sh + (0.10 + 0.55 * load) * nt + (0.13 + 0.10 * x + 0.06 * load) * bl + (0.05 + 0.20 * x) * fn


RPM = (650, 1000, 1500, 2200, 3000, 4200, 5200)


def loop(rpm, on, inside):
    r = rng('engine', rpm, on); cyc = max(16, int(round((3.7 if rpm < 1200 else 3.2) * rpm / 120.0))); n = int(round(cyc * 120.0 / rpm * SR)); x = (rpm - 650) / 4550.0; load = (0.30 if rpm == 650 else 0.72 + 0.28 * x) if on else (0.10 + 0.02 * x)
    p = run(np.full(n, float(rpm)), np.full(n, load), r, True, (0.035 if on else 0.10) + (0.07 if rpm < 900 else 0.02 if rpm < 1300 else 0), 1.4 if rpm < 900 else 0.7, 0.07, 0.25)
    y = mix(p, rpm, load, inside, True)
    if not on and 1400 <= rpm <= 3200:   # unburnt mixture lighting in the pipes on a closed throttle
        g = np.zeros(n)
        for _ in range(int(r.integers(9, 15))):
            k = c.secs(0.05); q = np.exp(-np.arange(k) / SR / 0.006) * (1 - np.exp(-np.arange(k) / SR / 0.0008)) * (1 + 0.5 * r.standard_normal(k)); c.add_wrap(g, q, r.uniform(0, n / SR), r.uniform(0.3, 1.0))
        pop = c.filt(g, curve([(40, -8), (90, 0), (300, 0), (800, -6), (2500, -18), (8000, -36)]) if not inside else curve([(40, -4), (90, 0), (200, -4), (500, -16), (2000, -40)]), True); y = y / c.rms(y) + 0.45 * pop / (np.max(np.abs(pop)) + 1e-9) * 2.2
    y = c.warm(c.unit(y), 0.30 if on else 0.15, 0.06); return y


for _rpm in RPM:
    for _on in (True, False):
        for _in in (True, False):
            add('engine_%d_%s_%s' % (_rpm, 'on' if _on else 'off', 'in' if _in else 'out'), (lambda q=_rpm, o=_on, i=_in: loop(q, o, i)), 'Vehicle', 'engine', (66 if _in else 78) + 14 * (_rpm - 650) / 4550 + (4 if _on else -3), 0 if _in else 5, loop=True, quality=0.42, priority=6, rpm=_rpm, load='on' if _on else 'off', heard='cab' if _in else 'outside')


# ---------------------------------------------------------------- starting, stopping, stalling

def _starter(n, on, off, r, crank, strain=1.0):
    """Starter motor through its ring gear, bogging on every compression."""
    t = np.arange(n) / SR; e = c.adsr(n, [(0, 0), (on, 0), (on + 0.02, 1), (off, 1), (off + 0.09, 0), (n / SR + 1, 0)]); sp = crank / 210.0; f = 620.0 * sp; ph = 2 * np.pi * np.cumsum(f) / SR; y = sum(a * np.sin(k * ph + 0.3 * np.sin(ph * 0.11)) for k, a in ((1, 1.0), (2, 0.75), (3, 0.35), (4, 0.3), (6, 0.12), (0.5, 0.35))); am = 1 + 0.45 * strain * np.sin(2 * np.pi * np.cumsum(crank / 15.0) / SR)
    brush = c.bandpass(r.standard_normal(n), 900, 4200) * 1.2; z = (y + brush) * e * am; cl = np.zeros(n); k = mat.strike(mat.panel(r, 260, (0.06, 0.02), 0.12, 1.0, 0.5), 0.0003); c.add(cl, k, on - 0.015, 1.8); c.add(cl, k, off + 0.05, 0.9); return z * 0.5 + cl


def transient(kind, inside):
    r = rng('engine', kind); dur = {'start': 3.0, 'stop': 1.7, 'stall': 2.2, 'crank': 2.6}[kind]; n = c.secs(dur); t = np.arange(n) / SR
    if kind == 'start':
        tc = 0.78; rpm = np.interp(t, [0, 0.10, 0.2, tc, tc + 0.10, tc + 0.42, tc + 0.8, tc + 1.4, dur], [5, 150, 215, 235, 620, 1380, 1150, 760, 700]); load = np.interp(t, [0, tc - 0.05, tc + 0.05, tc + 0.35, tc + 0.7, dur], [0.03, 0.03, 0.75, 0.6, 0.22, 0.28]); fuel = np.interp(t, [0, tc - 0.14, tc - 0.13, tc - 0.05, tc - 0.04, tc, tc + 0.01], [0, 0, 0.6, 0.6, 0, 0, 1])
    elif kind == 'crank':
        rpm = np.interp(t, [0, 0.1, 0.2, 2.15, 2.4, dur], [5, 150, 205, 190, 20, 5]) * (1 + 0.10 * np.sin(2 * np.pi * 13 * t)); load = np.full(n, 0.03); fuel = np.zeros(n); fuel[(t > 1.32) & (t < 1.40)] = 0.5
    elif kind == 'stop':
        rpm = np.interp(t, [0, 0.12, 0.5, 0.86, 0.95, dur], [680, 650, 330, 70, 5, 5]); load = np.interp(t, [0, 0.08, 0.12, dur], [0.28, 0.28, 0.03, 0.02]); fuel = (t < 0.10) * 1.0
    else:
        rpm = np.interp(t, [0, 0.5, 1.0, 1.35, 1.6, dur], [700, 520, 380, 260, 5, 5]) * (1 + 0.14 * np.sin(2 * np.pi * 7.5 * t) * (t < 1.6)); load = np.interp(t, [0, 0.3, 1.3, 1.5, dur], [0.5, 0.95, 0.9, 0.05, 0.02]); fuel = (t < 1.38) * 1.0
    p = run(np.maximum(rpm, 4.0), load, r, False, 0.16, 2.2, 0.08, 0.25, (), fuel); run_level = np.clip(rpm / 600.0, 0, 1.6) ** 0.8
    ref = {k: v / (np.percentile(np.abs(v), 99) + 1e-9) for k, v in p.items()}; y = ref['tail'] * 1.0 + 0.30 * ref['intake'] + 0.22 * ref['block'] + 0.14 * ref['valves'] * run_level + 0.02 * ref['fan']; comp = c.lowpass(ref['shake'], 160, 2)
    if inside:
        y = c.shape_t(y, IN_TL)[:n]; y = cab_modes(y / np.max(np.abs(y)) + 0.7 * comp / np.max(np.abs(comp)), False, 0.6)
    st = np.zeros(n)
    if kind == 'start':
        st = _starter(n, 0.08, tc + 0.07, r, rpm.clip(120, 420))
    elif kind == 'crank':
        st = _starter(n, 0.08, 2.15, r, rpm.clip(60, 300), 1.3)
    if inside:
        st = c.shape_t(st, curve([(100, -4), (300, 0), (700, -3), (1600, -12), (4000, -26), (10000, -48)]))[:n]
    y = y / np.max(np.abs(y)) + (0.42 if not inside else 0.50) * st / (np.max(np.abs(st)) + 1e-9) * (1 if st.any() else 0)
    if kind in ('stop', 'stall'):   # the last compression rocks the crank back and the whole truck settles
        at = 0.93 if kind == 'stop' else 1.56; th = c.modal(0.6, [21, 34, 52, 88, 131], [0.32, 0.26, 0.2, 0.12, 0.08], [1, 0.9, 0.7, 0.45, 0.3], r); c.add(y, th / np.max(np.abs(th)), at, 0.42 if kind == 'stop' else 0.8); c.add(y, mat.strike(mat.panel(r, 90, (0.16, 0.05), 0.3), 0.002), at + 0.02, 0.16)
    return c.fade(c.warm(y * 1.1, 0.8, 0.05), 0.003, 0.25)


for _kind, _s in (('start', 84), ('crank', 76), ('stop', 74), ('stall', 80)):
    for _in in (True, False):
        add('engine_%s_%s' % (_kind, 'in' if _in else 'out'), (lambda k=_kind, i=_in: transient(k, i)), 'Vehicle', 'engine', _s - (8 if _in else 0), 1 if _in else 5, priority=6, heard='cab' if _in else 'outside', **({'endsAtRpm': 700, 'handoverSeconds': 2.2} if _kind == 'start' else {}))


# ---------------------------------------------------------------- drivetrain

def whine(name, f0, sec, teeth, harm, noise_curve, amount):
    """Gear mesh with the sidebands of slightly eccentric gears, over bearing rush. Pitch follows road speed in the game."""
    r = rng(name); n = c.secs(sec); t = np.arange(n) / SR; f = round(f0 * sec) / sec; rot = round(f0 / teeth * sec) / sec; y = np.zeros(n)
    for h, a in harm:
        for sb, sa in ((0, 1.0), (1, 0.30), (-1, 0.26), (2, 0.10), (-2, 0.08)):
            y += a * sa * np.sin(2 * np.pi * (h * f + sb * rot) * t + r.uniform(0, 6.28))
    y *= 1 + 0.14 * c.lfo(n, r, 0.6, 5); nz = c.unit(c.noise(n, noise_curve, r)); return c.unit(y) * amount + nz * (1 - amount)


add('trans_whine', lambda: whine('trans_whine', 780, 4.0, 27, ((1, 1.0), (2, 0.40), (3, 0.16), (1.5, 0.22)), curve([(150, -14), (400, 0), (1200, -4), (3000, -16), (8000, -36)]), 0.55), 'Vehicle', 'drivetrain', 58, 2, loop=True, quality=0.38, referenceKmh=60)
add('diff_whine', lambda: whine('diff_whine', 455, 4.0, 11, ((1, 1.0), (2, 0.55), (3, 0.28), (4, 0.12)), curve([(80, -10), (220, 0), (700, -5), (2000, -18), (6000, -40)]), 0.6), 'Vehicle', 'drivetrain', 56, 2, loop=True, quality=0.38, referenceKmh=100)


def _shift(kind):
    r = rng('gear_shift', kind); n = c.secs(0.5); x = np.zeros(n); c.add(x, mat.strike(mat.panel(r, 74, (0.20, 0.05), 0.4, 1.0, 0.2), 0.003), 0.01, 0.9 if kind == 'd' else 0.55); c.add(x, c.modal(0.25, [148, 233, 377, 610], [0.09, 0.07, 0.05, 0.03], [1, 0.8, 0.5, 0.3], r), 0.03, 0.18); c.add(x, mat.strike(mat.panel(r, 104, (0.10, 0.03), 0.2, 1.0, 0.25), 0.0012), 0.085, 0.35); return c.shape_t(x, curve([(40, 0), (400, 0), (1200, -8), (4000, -24)]))


add('driveline_clunk_01', lambda: _shift('d'), 'Vehicle', 'drivetrain', 70, 2, family='driveline_clunk')
add('driveline_clunk_02', lambda: _shift('u'), 'Vehicle', 'drivetrain', 66, 2, family='driveline_clunk')
