"""Thunder from the channel that makes it. A lightning channel is a crooked line kilometres long that is heated all at once; every metre of it sends out a
short N-shaped shock. What is heard is only geometry: near parts arrive first and sharp, far parts arrive for many seconds afterwards, straight stretches seen
side-on arrive together as claps. Air takes the top off with distance, ground and cloud give the tail."""
import numpy as np

from . import core as c, ck
from .core import SR, curve, rng, undb
from .lib import add

C0 = 343.0


def path(a, b, levels, rough, r):
    """Fractal crooked line from a to b by midpoint displacement; about 16 degrees of bend per step as measured on real channels."""
    p = np.array([a, b], float)
    for _ in range(levels):
        d = np.linalg.norm(p[1:] - p[:-1], axis=1); m = (p[1:] + p[:-1]) / 2 + rough * d[:, None] * r.standard_normal((len(d), 3)) * (1.0, 1.0, 0.6); q = np.empty((len(p) + len(m), 3)); q[0::2] = p; q[1::2] = m; q[:, 2] = np.maximum(q[:, 2], 0); p = q
    return p


def channel(dist, r, height=4200.0, cloud=5200.0, branches=9, limb=700.0):
    """Points of a whole flash with an energy weight: main channel, branches reaching down and out, and long flat channels inside the cloud. Listener at the origin."""
    top = np.array([dist + r.uniform(-900, 900) * min(1, 0.4 + dist / 3000), r.uniform(-900, 900), height]); main = path((dist, 0, 0), top, 11, 0.17, r); parts = [(main, 1.0, True)]
    for _ in range(branches):
        i = int(len(main) * r.uniform(0.12, 0.85)); s = main[i]; L = limb * r.uniform(0.4, 1.5); th = r.uniform(0, 6.28); e = s + np.array([np.cos(th) * L, np.sin(th) * L, -L * r.uniform(0.2, 0.9)]); e[2] = max(e[2], 40.0); parts.append((path(s, e, 7, 0.19, r), r.uniform(0.12, 0.40), False))
    for _ in range(3):
        th = r.uniform(0, 6.28); L = cloud * r.uniform(0.35, 1.0); e = top + np.array([np.cos(th) * L, np.sin(th) * L, r.uniform(-600, 900)]); parts.append((path(top, e, 9, 0.16, r), r.uniform(0.25, 0.60), False))
    return parts


def shocks(parts, r, strokes, t_main, seconds):
    """All N-waves: time (s), duration (s), strength, distance, side (-1..1), with the ground bounce at ear height."""
    T, D, A, R, P = [], [], [], [], []
    for (p, w, is_main) in parts:
        seg = p[1:] - p[:-1]; L = np.linalg.norm(seg, axis=1); m = (p[1:] + p[:-1]) / 2; d = np.linalg.norm(m - np.array([0, 0, 1.6]), axis=1); el = m[:, 2] / d; side = m[:, 1] / np.maximum(np.hypot(m[:, 0], m[:, 1]), 1.0)
        for (ts, g) in (strokes if is_main else strokes[:1]):
            e = w * g; dur = t_main * np.sqrt(e) * (1 + 0.10 * np.log(np.maximum(d, 30) / 30)) * np.exp(r.normal(0, 0.10, len(d))); a = e * L / d * np.exp(r.normal(0, 0.18, len(d)))
            for (dt, k) in ((0.0, 1.0), (3.2 * el / C0, 0.62)):
                T.append(ts + d / C0 + dt); D.append(dur); A.append(a * k); R.append(d); P.append(side)
    T, D, A, R, P = map(np.concatenate, (T, D, A, R, P)); T -= T.min(); k = T < seconds; return T[k], D[k], A[k], R[k], P[k]


def _echo(r, seconds, dark, near):
    """Cloud, tree lines and rolling ground: no single wall, so the echo builds, then dies over seconds, losing treble as it goes."""
    n = c.secs(seconds); t = np.arange(n) / SR; out = np.zeros((n, 2))
    for k in range(2):
        for (lo, hi, tau, g) in ((20, 90, seconds * 0.34, 1.0), (90, 260, seconds * 0.25, 0.85), (260, 700, seconds * 0.15, 0.5 * (1 - 0.6 * dark)), (700, 2000, seconds * 0.07, 0.30 * (1 - 0.85 * dark))):
            out[:, k] += c.unit(c.bandpass(r.standard_normal(n), lo, hi, 2)) * np.exp(-t / tau) * (1 - np.exp(-t / near)) * g * np.clip(1 + 0.6 * c.lfo(c.good(n), r, 0.4, 4, 0.2)[:n], 0.1, 3)
    return out / np.sqrt(np.sum(out ** 2) / 2)


def flash(name, dist, seconds, t_main=0.0052, strokes=3, echo=0.35, drive=1.6, rough_air=1.0, height=4200.0, cloud=5200.0, branches=9, crack=0.0, lift=0.0):
    r = rng(name); st = [(0.0, 1.0)]
    for k in range(strokes - 1):
        st.append((st[-1][0] + r.uniform(0.035, 0.11), r.uniform(0.35, 0.95)))
    parts = channel(dist, r, height, cloud, branches); T, D, A, R, P = shocks(parts, r, st, t_main, seconds); lead = 0.02 + (0.16 if crack else 0.0); n = c.secs(seconds + lead); x = np.zeros((n, 2)); edges = np.unique(np.concatenate([[0, 120, 260, 520], np.geomspace(1000, 24000, 8)]))
    for a, b in zip(edges[:-1], edges[1:]):
        k = (R >= a) & (R < b)
        if not k.any():
            continue
        mid = float(np.median(R[k])); rise = np.maximum(0.6, (0.000010 + 0.0000006 * R[k] ** 0.72) * SR)   # shock fronts thicken with distance
        absorb = lambda f, m=mid: c.air(m * rough_air)(f) * undb(-np.minimum(m * rough_air / 1000.0 * 0.55 * (f / 250.0) ** 0.7, 80))   # molecular loss, then scattering by gusty air
        for ch in range(2):
            pan = np.clip(P[k] * 0.75 + 0.15 * np.sin(R[k] / 97.0), -1, 1); g = np.cos((pan + 1) * np.pi / 4) if ch == 0 else np.sin((pan + 1) * np.pi / 4); shift = (1 if ch == 0 else -1) * pan * 0.00032
            y = ck.nwaves(n, (T[k] + lead + shift) * SR, D[k] * SR, A[k] * g, rise); x[:, ch] += c.shape_t(y, absorb) if mid > 150 else y
    x /= np.max(np.abs(x))
    if crack:   # streamers and leader steps tearing the air near the ground just before and with the bang
        m = 420; u = r.random(m); tc = lead - 0.15 * u ** 1.9 + r.normal(0, 0.003, m); a = r.pareto(1.5, m).clip(0, 14) * 0.012 * crack * (0.25 + (1 - u) ** 2); du = np.exp(r.uniform(np.log(0.00010), np.log(0.0007), m)); m2 = 700; u2 = r.random(m2); t2 = lead + 0.34 * u2 ** 1.6; a2 = r.pareto(1.6, m2).clip(0, 12) * 0.016 * crack * np.exp(-u2 * 3.5); d2 = np.exp(r.uniform(np.log(0.00012), np.log(0.0012), m2))
        for ch in range(2):
            j = r.uniform(0.7, 1.3, m); x[:, ch] += ck.nwaves(n, tc * SR, du * SR, a * j, np.full(m, 0.8)); j = r.uniform(0.5, 1.5, m2); x[:, ch] += ck.nwaves(n, t2 * SR, d2 * SR, a2 * j, np.full(m2, 0.8))
    x = c.shape_t(c.highpass(x, 17, 2), curve([(25, -9), (45, -5), (90, 0), (4000, 0)]))[:n]; e = _echo(r, min(seconds * 0.9, 9.0), min(1.0, dist / 6000), 0.05 + dist / 40000); w = c.conv(x, e, tail=False); x = x + echo * w / (np.max(np.abs(w)) + 1e-9) * 0.9
    # hearing and microphones both hold a bang down and bring the roll up
    if lift:
        m = np.max(np.abs(x), 1); ev = ck.asym(m, 0.004, 0.35, SR, False); g = (np.maximum(ev, 0.02) / 1.0) ** (-lift); x = x * (g / np.max(g * 0 + 1))[:, None]; x /= np.max(np.abs(x))
    x = c.shape_t(x, curve([(120, 0), (250, 2), (500, 5), (1000, 8), (2500, 13), (8000, 16)]))[:n] / 1.2 if dist > 1500 else x; x = c.warm(x * drive, 1.0, 0.08); x = np.stack([c.bass_hint(x[:, k], 22, 75, 0.35, 2.5, False) for k in range(2)], -1); t = np.arange(n) / SR; tail = np.clip((seconds + lead - t) / (0.30 * seconds), 0, 1); return x * (tail * tail * (3 - 2 * tail))[:, None], lead


W = 'Weather'
SET = {
    'thunder_close_01': dict(dist=48, seconds=7.0, t_main=0.0024, strokes=3, echo=0.32, drive=3.4, crack=1.0, lift=0.38, height=3600),
    'thunder_close_02': dict(dist=85, seconds=7.5, t_main=0.0027, strokes=4, echo=0.34, drive=3.2, crack=0.8, lift=0.38, height=4000),
    'thunder_close_03': dict(dist=130, seconds=8.0, t_main=0.0029, strokes=2, echo=0.36, drive=3.0, crack=0.55, lift=0.36, height=4400),
    'thunder_near_01': dict(dist=420, seconds=9.0, t_main=0.0033, strokes=4, echo=0.40, drive=2.4, lift=0.32, rough_air=0.55),
    'thunder_near_02': dict(dist=700, seconds=9.5, t_main=0.0036, strokes=3, echo=0.42, drive=2.3, lift=0.30, branches=12, rough_air=0.50),
    'thunder_near_03': dict(dist=1050, seconds=10.0, t_main=0.0038, strokes=5, echo=0.44, drive=2.2, lift=0.30, branches=7, rough_air=0.10),
    'thunder_mid_01': dict(dist=2100, seconds=12.0, t_main=0.0042, strokes=3, echo=0.50, drive=1.8, lift=0.28, cloud=6500, rough_air=0.30),
    'thunder_mid_02': dict(dist=3300, seconds=13.0, t_main=0.0045, strokes=4, echo=0.52, drive=1.8, lift=0.28, cloud=7000, rough_air=0.26),
    'thunder_mid_03': dict(dist=4700, seconds=13.5, t_main=0.0048, strokes=2, echo=0.55, drive=1.7, lift=0.26, cloud=7000, rough_air=0.22),
    'thunder_distant_01': dict(dist=7500, seconds=15.0, t_main=0.0056, strokes=3, echo=0.70, drive=1.4, lift=0.24, cloud=9000, rough_air=0.17),
    'thunder_distant_02': dict(dist=10500, seconds=17.0, t_main=0.0060, strokes=4, echo=0.75, drive=1.4, lift=0.24, cloud=11000, rough_air=0.14),
    'thunder_distant_03': dict(dist=14000, seconds=18.0, t_main=0.0066, strokes=2, echo=0.80, drive=1.3, lift=0.22, cloud=12000, rough_air=0.12),
    'thunder_distant_04': dict(dist=17000, seconds=16.0, t_main=0.0070, strokes=3, echo=0.80, drive=1.3, lift=0.22, cloud=9000, rough_air=0.10),
}
for _n, _p in SET.items():
    _k = _n.rsplit('_', 1)[0]; _spl = {'thunder_close': 122, 'thunder_near': 112, 'thunder_mid': 96, 'thunder_distant': 78}[_k]
    add(_n, (lambda nm=_n, p=_p: flash(nm, **p)[0]), W, 'thunder', _spl, 0, family=_k, quality=0.38, lufs={'thunder_close': -13.0, 'thunder_near': -14.0, 'thunder_mid': -15.0, 'thunder_distant': -17.0}[_k], priority=9 if 'close' in _n else 7,
        caption='Thunder, very close' if 'close' in _n else 'Thunder' if 'near' in _n else None, distanceMetres=_p['dist'], onset=0.18 if _p.get('crack') else 0.02)


def _snap():
    """The faint electric tick at the instant of a very close flash, before any thunder."""
    r = rng('lightning_snap'); n = c.secs(0.09); x = np.zeros(n); m = 60; t = 0.004 + 0.06 * r.random(m) ** 2.2; x += ck.nwaves(n, t * SR, np.exp(r.uniform(np.log(0.00006), np.log(0.0003), m)) * SR, r.pareto(1.5, m).clip(0, 9) * np.exp(-t * 40), np.full(m, 0.7)); return x


add('lightning_snap', _snap, 'Effects', 'thunder', 78, 20)
