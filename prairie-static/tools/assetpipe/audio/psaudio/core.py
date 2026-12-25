"""Signal building blocks. Loops are made on a circular time axis: noise, filters and grain scattering all wrap, so there is no seam to hide."""
import hashlib

import numpy as np
from scipy import fft as sfft
from scipy import signal as sig

from . import ck

SR = 48000


# ---------------------------------------------------------------- small helpers

def rng(*key):
    """Deterministic generator for a named purpose; the whole library rebuilds bit-identical on one machine."""
    h = hashlib.sha256('/'.join(str(k) for k in key).encode()).digest()
    return np.random.Generator(np.random.PCG64(int.from_bytes(h[:8], 'little')))


def undb(x):
    return 10.0 ** (np.asarray(x, float) / 20.0)


def todb(x):
    return 20.0 * np.log10(np.maximum(np.abs(x), 1e-12))


def secs(s):
    return int(round(s * SR))


def rms(x):
    return float(np.sqrt(np.mean(np.square(x)) + 1e-30))


def unit(x):
    return x / rms(x)


def peak1(x):
    return x / (np.max(np.abs(x)) + 1e-30)


def good(n):
    """Nearest length at or above n with a fast FFT."""
    return sfft.next_fast_len(int(n), real=True)


def env_exp(n, tau, attack=0.0):
    t = np.arange(n) / SR
    e = np.exp(-t / tau)
    if attack > 0:
        e *= 1 - np.exp(-t / attack)
    return e


def adsr(n, points):
    """Piecewise envelope through (seconds, level) points with cosine easing."""
    t = np.arange(n) / SR
    ts = np.array([p[0] for p in points]); v = np.array([p[1] for p in points], float)
    k = np.clip(np.searchsorted(ts, t, 'right') - 1, 0, len(ts) - 2)
    u = np.clip((t - ts[k]) / np.maximum(ts[k + 1] - ts[k], 1e-9), 0, 1)
    u = 0.5 - 0.5 * np.cos(np.pi * u)
    return v[k] + (v[k + 1] - v[k]) * u


def fade(x, a=0.002, b=0.01):
    x = np.array(x, float); n = len(x); na, nb = min(secs(a), n // 2), min(secs(b), n // 2)
    w = np.ones(n)
    if na > 0:
        w[:na] = 0.5 - 0.5 * np.cos(np.pi * np.arange(na) / na)
    if nb > 0:
        w[n - nb:] = 0.5 + 0.5 * np.cos(np.pi * (np.arange(nb) + 1) / nb)
    return x * (w if x.ndim == 1 else w[:, None])


def add(dst, src, at=0.0, gain=1.0):
    """Mixes src into dst at a time in seconds, clipped to dst."""
    i = secs(at); a = max(0, -i); b = min(len(src), len(dst) - i)
    if b > a:
        if dst.ndim == 2 and src.ndim == 1:
            dst[i + a:i + b] += gain * src[a:b, None]
        else:
            dst[i + a:i + b] += gain * src[a:b]
    return dst


def add_wrap(dst, src, at, gain=1.0):
    n = len(dst); i = secs(at) % n; k = 0
    while k < len(src):
        m = min(len(src) - k, n - i); dst[i:i + m] += gain * src[k:k + m]; k += m; i = 0
    return dst


def pan(x, p):
    """Equal-power pan of mono to stereo, p in -1..1 (scalar or per sample)."""
    a = (np.clip(p, -1, 1) + 1) * np.pi / 4
    return np.stack([x * np.cos(a), x * np.sin(a)], -1) * np.sqrt(2) * 0.7071


def trim(x, floor_db=-66, pre=0.001, post=0.03):
    m = np.abs(x) if x.ndim == 1 else np.max(np.abs(x), 1)
    k = np.nonzero(m > np.max(m) * undb(floor_db))[0]
    if not len(k):
        return x
    return x[max(0, k[0] - secs(pre)):min(len(x), k[-1] + secs(post))]


# ---------------------------------------------------------------- curves and spectra

def curve(points):
    """Amplitude response through (Hz, dB) points, straight lines on a log-frequency axis. A curve that is falling at either end keeps falling."""
    f = np.log2([max(p[0], 0.01) for p in points]); d = np.array([p[1] for p in points], float); f, d = f.copy(), d.copy(); a = (d[1] - d[0]) / (f[1] - f[0]) if len(f) > 1 else 0; b = (d[-1] - d[-2]) / (f[-1] - f[-2]) if len(f) > 1 else 0
    if a > 0:
        f = np.concatenate([[f[0] - 12], f]); d = np.concatenate([[d[0] - 12 * a], d])
    if b < 0:
        f = np.append(f, f[-1] + 12); d = np.append(d, d[-1] + 12 * b)
    return lambda x: undb(np.maximum(np.interp(np.log2(np.maximum(x, 0.01)), f, d), -180))


def noise(n, shape=None, r=None, ch=1):
    """Periodic Gaussian noise with amplitude spectrum shape(f); unit RMS per channel."""
    f = sfft.rfftfreq(n, 1 / SR); w = np.ones(len(f)) if shape is None else shape(f)
    w = np.where(f < 8, 0, w)
    out = []
    for _ in range(ch):
        X = (r.standard_normal(len(f)) + 1j * r.standard_normal(len(f))) * w
        out.append(unit(sfft.irfft(X, n)))
    return out[0] if ch == 1 else np.stack(out, -1)


def lfo(n, r, lo=0.05, hi=2.0, slope=0.5, sr=SR):
    """Periodic smooth random modulator, zero mean, unit variance. slope = fall-off exponent of amplitude with frequency. Made at a low rate and interpolated."""
    m = n if sr != SR else int(min(n, max(64, np.ceil(hi * 40 * n / sr)))); df = sr / n; k = np.arange(1, max(2, int(hi * 1.6 / df)) + 1); k = k[k < m // 2 + 1]; f = k * df
    a = (np.maximum(f, lo) / lo) ** (-slope) * (f >= lo * 0.49) / np.sqrt(1 + (f / hi) ** 8)
    if not np.any(a > 0):
        a[0] = 1
    X = np.zeros(m // 2 + 1, complex); X[k] = a * (r.standard_normal(len(k)) + 1j * r.standard_normal(len(k))); y = sfft.irfft(X, m); y = y / (np.std(y) + 1e-12)
    return y if m == n else ck.upenv(y, n)


def filt(x, shape, wrap=True):
    """Zero-phase amplitude shaping. wrap for loops; otherwise padded."""
    if x.ndim == 2:
        return np.stack([filt(x[:, c], shape, wrap) for c in range(x.shape[1])], -1)
    n = len(x); m = n if wrap else good(n + SR // 4)
    X = sfft.rfft(x, m); X *= shape(sfft.rfftfreq(m, 1 / SR))
    return sfft.irfft(X, m)[:n]


def minphase(shape, n=8192):
    """Minimum-phase impulse response with the given amplitude response: no pre-ringing on transients."""
    f = sfft.rfftfreq(n, 1 / SR); mag = np.maximum(shape(f), 1e-5)
    full = np.concatenate([mag, mag[-2:0:-1]]); c = sfft.ifft(np.log(full)).real
    w = np.zeros(n); w[0] = 1; w[1:n // 2] = 2; w[n // 2] = 1
    h = sfft.ifft(np.exp(sfft.fft(c * w))).real
    h = h[:n // 2]; k = len(h) // 4
    h[-k:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(k) / k)
    return h


def shape_t(x, shape, tail=0.0):
    """Minimum-phase shaping for one-shots; optionally keeps a tail."""
    h = minphase(shape); m = len(x) + secs(tail)
    if x.ndim == 2:
        return np.stack([sig.fftconvolve(x[:, c], h)[:m] for c in range(x.shape[1])], -1)
    return sig.fftconvolve(x, h)[:m]


def butter(x, kind, fc, order=2, wrap=False):
    sos = sig.butter(order, np.asarray(fc) / (SR / 2), kind, output='sos')
    if wrap:
        p = min(len(x), SR); y = sig.sosfilt(sos, np.concatenate([x[-p:], x]), axis=0)
        return y[p:]
    return sig.sosfilt(sos, x, axis=0)


def lowpass(x, fc, order=2, wrap=False):
    return butter(x, 'low', fc, order, wrap)


def highpass(x, fc, order=2, wrap=False):
    return butter(x, 'high', fc, order, wrap)


def bandpass(x, lo, hi, order=2, wrap=False):
    return butter(x, 'band', (lo, hi), order, wrap)


def conv(x, ir, wrap=False, tail=True):
    """Convolution; wrap = circular (loops)."""
    if x.ndim == 2 or ir.ndim == 2:
        a = [x[:, c] if x.ndim == 2 else x for c in range(2)]; b = [ir[:, c] if ir.ndim == 2 else ir for c in range(2)]
        return np.stack([conv(a[c], b[c], wrap, tail) for c in range(2)], -1)
    if wrap:
        n = len(x); h = np.zeros(n)
        for k in range(0, len(ir), n):
            p = ir[k:k + n]; h[:len(p)] += p
        return sfft.irfft(sfft.rfft(x) * sfft.rfft(h), n)
    y = sig.fftconvolve(x, ir)
    return y if tail else y[:len(x)]


# ---------------------------------------------------------------- time-varying spectra

def log_bands(lo, hi, per_oct):
    n = int(np.ceil(np.log2(hi / lo) * per_oct)) + 1
    return lo * 2 ** (np.arange(n) / per_oct)


def band_noise(n, centres, gains, r, ch=1, floor=1e-5):
    """Noise whose spectrum moves in time: bands on a log axis, cross-faded so they sum to one, each multiplied by its own envelope.
    gains(b, f, c) returns a scalar or a periodic control curve of any length: the amplitude density relative to unit white noise.
    Low bands are made at a fraction of the sample rate (the loop is periodic, so moving between rates is exact)."""
    f = sfft.rfftfreq(n, 1 / SR); lc = np.log2(centres); last = len(centres) - 1; out = np.zeros((n, ch)); df = SR / n
    for c in range(ch):
        X = (r.standard_normal(len(f)) + 1j * r.standard_normal(len(f))) * np.sqrt(n / 2); X[f < 8] = 0; tot = np.zeros(len(f), complex); acc = np.zeros(n); part = {}
        for b, fc in enumerate(centres):
            g = gains(b, fc, c)
            if np.max(np.abs(g)) < floor:
                continue
            i0 = 0 if b == 0 else int(centres[b - 1] / df); top = SR / 2 if b == last else centres[b + 1]; i1 = min(len(f), int(top / df) + 2); lf = np.log2(np.maximum(f[i0:i1], 1e-3)); w = np.ones(i1 - i0)
            if b:
                w = np.minimum(w, np.clip((lf - lc[b - 1]) / (lc[b] - lc[b - 1]), 0, 1))
            if b < last:
                w = np.minimum(w, np.clip((lc[b + 1] - lf) / (lc[b + 1] - lc[b]), 0, 1))
            m = n
            while m > 4096 and (m + 1) // 2 * df > 1.35 * top * 1.0 and (m + 1) // 2 * df / 2 > 1.35 * top:
                m = (m + 1) // 2
            Y = np.zeros(m // 2 + 1, complex); j = min(i1, len(Y)); Y[i0:j] = X[i0:j] * (np.sin(np.pi / 2 * w[:j - i0]) ** 2) * (m / n)
            y = sfft.irfft(Y, m); y = y * g if np.isscalar(g) else y * ck.upenv(g, m) if len(g) != m else y * g
            if m == n:
                acc += y
            else:
                part[m] = part.get(m, 0) + y
        for m, y in part.items():
            Y = sfft.rfft(y); k = len(Y) - (m % 2 == 0); tot[:k] += Y[:k] * (n / m)
        out[:, c] = acc + sfft.irfft(tot, n)
    return out[:, 0] if ch == 1 else out


# ---------------------------------------------------------------- impacts and grains

def modal(dur, f, t60, a, r=None, ph=None, glide=None, tau=0.05):
    """Free vibration: partials f (Hz) with 60 dB decay times t60 (s)."""
    f = np.asarray(f, float); s = 6.9078 / np.maximum(np.asarray(t60, float), 1e-4) * np.ones_like(f)
    if ph is None:
        ph = np.zeros(len(f)) if r is None else r.uniform(-0.6, 0.6, len(f))
    return ck.modes(secs(dur), f, s, np.asarray(a, float) * np.ones_like(f), ph, glide, tau)


def force(tc):
    """Contact force of a bounce lasting tc seconds: hard and short = bright."""
    n = max(3, secs(tc)); return np.sin(np.pi * (np.arange(n) + 0.5) / n) ** 1.5 / (n * 0.55)


def burst(dur, lo, hi, tau, r, attack=0.0002):
    n = secs(dur); x = r.standard_normal(n); x = bandpass(x, lo, min(hi, SR * 0.47), 2)
    return unit(x) * env_exp(n, tau, attack)


def poisson_times(rate, n, r):
    """Event times in samples for a rate (scalar or per-sample array, events per second)."""
    if np.isscalar(rate):
        k = r.poisson(rate * n / SR); return np.sort(r.uniform(0, n, k))
    c = np.cumsum(rate) / SR; k = r.poisson(c[-1]); u = np.sort(r.uniform(0, c[-1], k))
    return np.interp(u, c, np.arange(n))


def scatter(n, grains, times, r, gain=None, spread=0.0, rate=(1.0, 1.0), wrap=True, centre=0.0, index=None):
    """Drops random grains at the given times. spread > 0 gives stereo with random pans."""
    k = len(times); gi = r.integers(0, len(grains), k) if index is None else index
    g = np.ones(k) if gain is None else gain; rt = np.exp(r.uniform(np.log(rate[0]), np.log(rate[1]), k))
    if spread > 0 or not np.isscalar(centre):
        a = (np.clip(centre + spread * r.uniform(-1, 1, k), -1, 1) + 1) * np.pi / 4
        return ck.scatter(n, 2, grains, times, gi, rt, g * np.cos(a), g * np.sin(a), wrap)
    return ck.scatter(n, 1, grains, times, gi, rt, g, g, wrap)


# ---------------------------------------------------------------- spaces

def ir_space(dur, t60_low, t60_high, r, ch=2, pre=0.0, density=1.0, early=(), xover=1500.0):
    """Diffuse room or yard tail: exponential noise with frequency-dependent decay plus discrete early arrivals (seconds, gain)."""
    n = secs(dur); t = np.arange(n) / SR; out = []
    for c in range(ch):
        lo = lowpass(r.standard_normal(n), xover, 1) * 10 ** (-3 * t / t60_low)
        hi = highpass(r.standard_normal(n), xover, 1) * 10 ** (-3 * t / t60_high)
        x = lo + hi
        if density < 1:
            x *= r.random(n) < density + (1 - density) * np.clip(t / (0.3 * dur), 0, 1)
        y = np.zeros(n); p = secs(pre); y[p:] = x[:n - p] * (1 - np.exp(-np.arange(n - p) / SR / 0.004)); y /= np.sqrt(np.sum(y ** 2)) + 1e-12
        for (d, g) in early:
            k = secs(d * (1 + 0.03 * r.uniform(-1, 1)))
            if k < n:
                y[k] += g * r.choice([-1, 1]) * 0.6
        out.append(y)
    return out[0] if ch == 1 else np.stack(out, -1)


def wet(x, ir, amount, wrap=False):
    """Dry plus reverberant copy at a linear ratio, tail kept for one-shots."""
    y = conv(x, ir, wrap)
    if x.ndim == 1 and y.ndim == 2:
        x = np.stack([x, x], -1)
    z = amount * y; z[:len(x)] += x
    return z


def air_db_per_m(f, temp_c=26.0, rh=60.0, pa=0.955):
    """Atmospheric absorption (ISO 9613-1)."""
    f = np.asarray(f, float); T = temp_c + 273.15; T0 = 293.15; T01 = 273.16
    h = rh * 10 ** (-6.8346 * (T01 / T) ** 1.261 + 4.6151) / pa
    fo = pa * (24 + 4.04e4 * h * (0.02 + h) / (0.391 + h)); fn = pa * (T / T0) ** -0.5 * (9 + 280 * h * np.exp(-4.170 * ((T / T0) ** (-1 / 3) - 1)))
    return 8.686 * f ** 2 * (1.84e-11 / pa * (T / T0) ** 0.5 + (T / T0) ** -2.5 * (0.01275 * np.exp(-2239.1 / T) / (fo + f ** 2 / fo) + 0.1068 * np.exp(-3352 / T) / (fn + f ** 2 / fn)))


def air(metres):
    return lambda f: undb(-np.minimum(air_db_per_m(f) * metres, 90))


# ---------------------------------------------------------------- dynamics

def soft(x, drive=1.0):
    """Smooth saturation, unity slope at zero."""
    return np.tanh(x * drive) / drive


def warm(x, drive, asym=0.15):
    """Saturation with even harmonics: lets a small speaker suggest bass it cannot move."""
    y = np.tanh(drive * x + asym) - np.tanh(asym)
    return y / drive


def bass_hint(x, lo=20, hi=90, amount=0.7, drive=2.5, wrap=True):
    """Adds harmonics of the sub band (90..400 Hz) so rumble survives phone speakers."""
    b = bandpass(x, lo, hi, 2, wrap); s = b / (3 * rms(b)); h = np.abs(s) ** 1.2 * np.sign(s) * 0.5 + np.abs(s); h = bandpass(np.tanh(drive * h), 85, 420, 2, wrap)
    return x + amount * rms(b) * h / (rms(h) + 1e-12)
