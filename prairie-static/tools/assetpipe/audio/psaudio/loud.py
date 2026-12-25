"""Loudness (ITU-R BS.1770-4), true peak and the levelling rules for the library."""
import numpy as np
from scipy import signal as sig

from . import ck
from .core import SR, undb

_B1, _A1 = [1.53512485958697, -2.69169618940638, 1.19839281085285], [1.0, -1.69065929318241, 0.73248077421585]
_B2, _A2 = [1.0, -2.0, 1.0], [1.0, -1.99004745483398, 0.99007225036621]


def _k(x):
    return sig.lfilter(_B2, _A2, sig.lfilter(_B1, _A1, x, axis=0), axis=0)


def _blocks(x, loop=False):
    x = x[:, None] if x.ndim == 1 else x
    if loop:
        x = np.concatenate([x[-SR // 2:], x]); z = _k(x)[SR // 2:]
    else:
        z = _k(np.concatenate([x, np.zeros((max(0, int(0.4 * SR) - len(x)) + 1, x.shape[1]))]))
    c = np.concatenate([[0.0], np.cumsum(np.sum(z ** 2, 1))]); w, h = int(0.4 * SR), int(0.1 * SR)
    i = np.arange(0, max(1, len(z) - w + 1), h)
    p = (c[np.minimum(i + w, len(z))] - c[i]) / w
    return p  # one channel counts once (BS.1770): a positioned mono source spreads that same power over the two speakers


def integrated(x, loop=False):
    p = _blocks(x, loop); g = p[p > 10 ** ((-70 + 0.691) / 10)]
    if not len(g):
        return -99.0
    t = 10 * np.log10(np.mean(g)) - 10; g = g[10 * np.log10(g) > t]
    return float(-0.691 + 10 * np.log10(np.mean(g)))


def momentary_max(x, loop=False):
    return float(-0.691 + 10 * np.log10(np.max(_blocks(x, loop)) + 1e-12))


def true_peak_db(x):
    x = x[:, None] if x.ndim == 1 else x
    y = sig.resample_poly(np.concatenate([np.zeros((64, x.shape[1])), x, np.zeros((64, x.shape[1]))]), 4, 1, axis=0)
    return float(20 * np.log10(np.max(np.abs(y)) + 1e-12))


def level(x, target, loop=False, ceiling_db=-1.5, max_limit_db=3.0):
    """Gain to a loudness target; the limiter may shave at most max_limit_db off the peaks, otherwise the file stays quieter than the target."""
    x = np.asarray(x, float); m = integrated(x, loop) if loop or len(x) > 3 * SR else momentary_max(x)
    g = target - m; pk = 20 * np.log10(np.max(np.abs(x)) + 1e-12) + g
    if pk > ceiling_db + max_limit_db:
        g -= pk - (ceiling_db + max_limit_db)
    y = x * undb(g)
    if np.max(np.abs(y)) > undb(ceiling_db):
        y = ck.limit(y, float(undb(ceiling_db)), 72, 0.06, SR, loop)
    tp = true_peak_db(y)
    if tp > -1.1:
        y = y * undb(-1.1 - tp)
    return y
