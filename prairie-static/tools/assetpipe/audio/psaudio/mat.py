"""Things that get hit, bent and broken. Each material gives impulse responses built from its own vibration physics; events are contact forces
and fracture sequences convolved with them, so a wall of sounds shares one family likeness without repeating."""
import numpy as np

from . import core as c, ck
from .core import SR, curve

BEAM = np.array([1.0, 2.757, 5.404, 8.933, 13.344, 18.637, 24.81, 31.9, 39.8])


# ---------------------------------------------------------------- impulse responses

def plank(r, length=1.2, thick=0.038, e=11e9, rho=500.0, eta=0.028, hold=0.35, dur=0.6, rough=0.25):
    """Sawn timber: bending modes (shear pulls the high ones down), twisting and cross-grain modes between them, damping growing with frequency."""
    f1 = 1.028 * thick / length ** 2 * np.sqrt(e / rho); f = f1 * BEAM / (1 + 0.012 * BEAM) ** 1.0; tw = f1 * np.array([1.9, 3.9, 6.0, 8.3, 10.8, 13.6, 16.8]) * r.uniform(0.92, 1.08, 7); x = f1 * np.exp(r.uniform(np.log(4), np.log(60), 14))
    ff = np.concatenate([f * r.uniform(0.98, 1.02, len(f)), tw, x]); a = np.concatenate([np.ones(len(f)), 0.6 * np.ones(7), 0.35 * np.ones(14)]) * np.abs(np.cos(r.uniform(0, 3.14, len(ff)))) * (ff / f1) ** -0.15; k = (ff > 40) & (ff < 9000)
    t60 = 1 / (1 / hold + eta * ff / 2.2); lo = 230.0 * (1.2 / max(length, 0.3)) ** 0.5; y = c.modal(dur, ff[k], t60[k], a[k] * (ff[k] / lo) / np.sqrt(1 + (ff[k] / lo) ** 2), r); n = len(y); y = c.highpass(y, 0.45 * lo, 1); y /= np.max(np.abs(y)) + 1e-9
    return y + rough * c.burst(dur, 900, 7000, 0.006, r)[:n]


def sheet(r, area=1.6, thick=0.0005, t60=(1.3, 0.35), dur=1.6, low=46.0, span=1.4, bright=0.0, spread=1.0, flex=0.5):
    """Thin steel: so many modes that the response is decaying noise, smeared by dispersion (treble runs ahead of bass), with a few low flexing modes."""
    n = c.secs(dur); t = np.arange(n) / SR; f0 = np.array([90, 180, 360, 720, 1440, 2880, 5760, 11520]); y = np.zeros(n)
    for f in f0:
        lo, hi = f / 1.45, min(f * 1.45, 20000); T = t60[0] * (t60[1] / t60[0]) ** (np.log2(f / 90) / 6.0); y += c.bandpass(r.standard_normal(n), lo, hi, 2) * np.sqrt(1.0 / f) * 9 * 10 ** (-3 * t / T) * (f / 700.0) ** (0.35 + bright)
    Y = np.fft.rfft(y, 2 * n); fr = np.maximum(np.fft.rfftfreq(2 * n, 1 / SR), 30); tau = spread * span / (2 * np.sqrt(1.8 * 5200 * thick * fr)); ph = 2 * np.pi * np.cumsum(tau) * (fr[2] - fr[1]) if len(fr) > 2 else 0; y = np.fft.irfft(Y * np.exp(-1j * ph), 2 * n)[:n]
    m = low * np.array([1, 1.62, 2.31, 3.17, 4.05, 5.2, 6.6]) * r.uniform(0.93, 1.07, 7); y = y / c.rms(y[:c.secs(0.2)]); return y * 0.25 + flex * c.modal(dur, m, t60[0] * 0.8 * (m / low) ** -0.4, (m / low) ** -0.6 * r.uniform(0.4, 1, 7), r)


def panel(r, low=74.0, t60=(0.34, 0.05), dur=0.6, body=0.8, tick=0.25):
    """Vehicle bodywork: sheet steel with stiffeners and damping mastic. Knocks more than it rings."""
    k = 26; f = low * np.sort(np.concatenate([[1, 1.47, 2.09, 2.56, 3.4], np.exp(r.uniform(np.log(3), np.log(60), k - 5))])) * r.uniform(0.96, 1.04, k); T = 1 / (1 / t60[0] + (1 / t60[1] - 1 / t60[0]) * np.clip((f - low) / 4000, 0, 3)); y = c.modal(dur, f, T, (f / low) ** -0.30 * r.uniform(0.3, 1, k), r)
    return body * c.peak1(y) + tick * c.burst(dur, 1500, 9000, 0.004, r) * 0.5


def beam_steel(r, length=2.0, dia=0.06, t60=2.4, dur=2.5):
    """Pipe, post or channel: long inharmonic ring."""
    f1 = 1.028 * dia * 0.9 / length ** 2 * 5100; f = f1 * BEAM / (1 + 0.006 * BEAM); f = np.concatenate([f, f * r.uniform(1.004, 1.02, len(f)), f1 * np.exp(r.uniform(np.log(6), np.log(70), 16))]); T = t60 / (1 + (f / 1800) ** 1.1); a = (f / f1) ** -0.25 * r.uniform(0.2, 1, len(f)); k = f < 15000
    return c.modal(dur, f[k], T[k], a[k], r)


def shard(r, size=0.05, thick=0.003, dur=0.35, t60=0.16):
    """One piece of broken glass."""
    f1 = 0.55 * 5600 * thick / size ** 2; f = f1 * np.array([1, 1.73, 2.33, 3.91, 4.4, 6.3, 7.1]) * r.uniform(0.9, 1.12, 7); k = f < 17000
    if not k.any():
        f = np.array([r.uniform(9000, 15000)]); k = np.array([True])
    return c.modal(dur, f[k], t60 * r.uniform(0.5, 1.4) / (1 + f[k] / 9000), r.uniform(0.3, 1, k.sum()) * (f[k] / f[k][0]) ** -0.4, r)


def stone(r, size=0.02, dur=0.06):
    """Gravel, brick and concrete chips: a dry click, pitch from size."""
    f1 = 0.45 * 3400 / size * 0.35; f = f1 * np.array([1, 1.4, 1.9, 2.6, 3.4]) * r.uniform(0.85, 1.15, 5); k = f < 18000; y = c.modal(dur, f[k], np.clip(26.0 / f[k], 0.003, 0.05), r.uniform(0.4, 1, k.sum()), r) if k.any() else np.zeros(c.secs(dur)); return y + 0.35 * c.burst(dur, 1200, 12000, 0.0025, r)[:len(y)]


def earth(r, f0=62.0, dur=0.32, wet=0.0):
    """Dull ground: a few heavily damped bounces of soil and whatever lies on it, and a crumble. Heard mostly between 60 and 600 Hz."""
    n = c.secs(dur); t = np.arange(n) / SR; b = np.zeros(n); g = 1 + 0.7 * np.exp(-t / 0.016)
    for m, a, tau in ((1, 1.0, 0.055), (1.63, 0.95, 0.042), (2.41, 0.80, 0.032), (3.7, 0.62, 0.021), (5.3, 0.45, 0.014)):
        m *= r.uniform(0.95, 1.05); b += a * np.sin(2 * np.pi * np.cumsum(f0 * m * g) / SR + r.uniform(-0.4, 0.4)) * np.exp(-t / tau) * (1 - np.exp(-t / 0.0012))
    s = c.shape_t(r.standard_normal(n), curve([(50, -10), (140, 0), (500, 0), (1100, -7 if wet else -4), (2600, -22 if wet else -13), (8000, -44 if wet else -34)]))[:n] * c.env_exp(n, 0.040, 0.002); return c.highpass(0.62 * b + 0.8 * s / (np.max(np.abs(s)) + 1e-9), 34, 1)


# ---------------------------------------------------------------- making things happen

def strike(ir, tc, r=None, bounce=0, gap=0.05, keep=0.45):
    """Contact lasting tc seconds, optionally with a few settling bounces."""
    y = c.conv(ir, c.force(tc)); y = y / (np.max(np.abs(y)) + 1e-9)
    if not bounce or r is None:
        return y
    out = np.zeros(len(y) + c.secs(gap * bounce * 1.5)); t = 0.0; g = 1.0
    for _ in range(bounce + 1):
        c.add(out, y, t, g); t += gap * r.uniform(0.7, 1.2); gap *= keep ** 0.6; g *= keep * r.uniform(0.7, 1.2)
    return out


def snaps(dur, tc, r, before=60.0, after=90.0, p=0.9, b=1.0, floor=0.02):
    """Fracture sequence: micro-cracks speed up towards failure at tc and die away after it; sizes follow a power law. Returns times (s) and sizes."""
    t1 = tc - tc * r.random(int(before)) ** (1 / (1 - p + 1e-3)) if tc > 0 else np.zeros(0); t1 = t1[t1 > 0]; u = r.random(int(after)); t2 = tc + (dur - tc) * (np.exp(u * np.log(40)) - 1) / 39 * 1.0
    t = np.concatenate([t1, t2]); a = floor * np.minimum(r.random(len(t)) ** (-1 / (b * 1.5)), 1 / floor); near = np.exp(-np.abs(t - tc) / (0.25 * max(tc, dur - tc))); return t, np.clip(a * (0.35 + 1.2 * near), 0, 1)


def fracture(dur, tc, r, irs, before=60, after=90, main=1.0, contact=(0.00008, 0.0006), b=1.0, pitch=(0.8, 1.35)):
    """Micro-cracks and one main break through a set of impulse responses."""
    n = c.secs(dur); t, a = snaps(dur * 0.9, tc, r, before, after, b=b); G = [c.conv(q, c.force(float(np.exp(r.uniform(np.log(contact[0]), np.log(contact[1]))))))[:c.secs(0.5)] for q in irs]; G = [g / np.max(np.abs(g)) for g in G]
    y = c.scatter(n, G, t * SR, r, a, 0.0, pitch, False)
    if main:
        for k in range(3):
            c.add(y, G[int(r.integers(len(G)))], tc + r.uniform(0, 0.012) * k, main * (1.0 - 0.25 * k)); snap = c.burst(0.05, 700, 14000, 0.0035, r); c.add(y, snap, tc + 0.004 * k, 0.45 * main)
    return y


def creak(r, dur, rate, f, t60, amp=None, jitter=0.12, sharp=0.0004, slope=-0.6, q_pitch=None, double=0.35, grit=0.16):
    """Stick-slip: a train of tiny releases whose rate is the perceived pitch, ringing a body. rate: Hz (scalar or curve)."""
    n = c.secs(dur); rate = np.broadcast_to(np.asarray(rate, float), n) * np.exp(jitter * c.lfo(c.good(n), r, 2, 30, 0.2)[:n]); e = np.ones(n) if amp is None else amp; ph = np.cumsum(np.maximum(rate, 0.5)) / SR; k = np.nonzero(np.diff(np.floor(ph)) > 0)[0]
    g = r.uniform(0.45, 1.0, len(k)) * np.where(r.random(len(k)) < double, 0.45, 1.0) * e[k]; x = np.zeros(n); x[k] = g; x = c.conv(x, c.force(sharp), tail=False); f = np.asarray(f, float); y = ck.resbank(x, f, 6.9 / np.asarray(t60, float), (f / f[0]) ** slope * r.uniform(0.6, 1.0, len(f)), q_pitch); y = y / (np.max(np.abs(y)) + 1e-9); air = c.bandpass(r.standard_normal(n), 900, 7500) * c.conv(np.abs(x), c.env_exp(c.secs(0.01), 0.0016), tail=False); y = c.highpass(y, 0.6 * f[0], 2); return y / (np.max(np.abs(y)) + 1e-9) + grit * air / (np.max(np.abs(air)) + 1e-9)


def scrape(r, dur, speed, ir, grit=2500.0, amp=None, tone=(300, 6000)):
    """Something dragged: random asperities met at a rate set by speed, through the body's response."""
    n = c.secs(dur); v = np.broadcast_to(np.asarray(speed, float), n); lam = grit * v; e = (r.random(n) < lam / SR) * r.pareto(2.2, n).clip(0, 12) * r.choice([-1, 1], n) * v ** 0.5; e = c.bandpass(e, *tone) if tone else e; y = c.conv(e * (1 if amp is None else amp), ir, tail=False); return y / (np.max(np.abs(y)) + 1e-9)


def debris_fall(dur, r, irs, rate, start=0.0, spread=0.6, tc=0.0005, sizes=1.8, decay=None, pitch=(0.7, 1.5)):
    """Pieces landing: gamma-distributed arrivals, sizes with a heavy tail, each with a small second hit."""
    n = c.secs(dur); k = max(3, r.poisson(rate)); t = start + r.gamma(2.2, spread / 2.2, k); a = np.minimum(r.pareto(sizes, k) * 0.25 + 0.08, 1.0); t2 = t + r.uniform(0.04, 0.22, k); G = [q / np.max(np.abs(q)) for q in (c.conv(i, c.force(tc)) for i in irs)]
    return c.scatter(n, G, np.concatenate([t, t2]) * SR, r, np.concatenate([a, a * r.uniform(0.1, 0.5, k)]), 0.0, pitch, False)


def dust(dur, r, lo=500, hi=7000, rise=0.05, tau=0.5):
    """Grit and plaster running down after a break."""
    n = c.secs(dur); x = c.bandpass(r.standard_normal(n), lo, hi, 1); t = np.arange(n) / SR; g = np.clip(1 + 0.5 * c.lfo(c.good(n), r, 4, 40, 0.1)[:n], 0, 3); return c.unit(x) * (1 - np.exp(-t / rise)) * np.exp(-t / tau) * g * 0.3


# ---------------------------------------------------------------- outdoors

def outdoors(x, r, amount=0.16, late=0.05, tail=0.9, ground=0.5):
    """No event outdoors is anechoic: a dull ground bounce a few milliseconds late, then thin scatter from walls, trees and slopes."""
    n = len(x) + c.secs(tail); y = np.zeros(n); y[:len(x)] = x; g = c.lowpass(x, 2600, 1); c.add(y, g, r.uniform(0.0022, 0.0048), ground * 0.5)
    ir = np.zeros(c.secs(tail)); t = np.arange(len(ir)) / SR; ir += c.lowpass(r.standard_normal(len(ir)), 2200, 1) * 10 ** (-3 * t / (tail * 1.1)) * (1 - np.exp(-t / 0.05)); ir /= np.sqrt(np.sum(ir ** 2)); w = c.conv(x, ir)
    y[:min(n, len(w))] += amount * w[:n]
    for _ in range(3):
        c.add(y, c.lowpass(x, r.uniform(700, 1800), 1), r.uniform(0.08, tail * 0.7), late * r.uniform(0.4, 1.0))
    return y


def room(x, r, t60=0.5, amount=0.25, pre=0.004):
    ir = c.ir_space(t60 * 1.2, t60, t60 * 0.55, r, 1, pre); w = c.conv(x, ir); y = np.zeros(len(w)); y[:len(x)] = x; return y + amount * w
