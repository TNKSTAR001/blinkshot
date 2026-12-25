"""ctypes front end for kernels.c, compiled on first use into tools/assetpipe/audio/.work (ignored by git)."""
import ctypes as C
import hashlib
import os
import subprocess

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.path.join(os.path.dirname(HERE), '.work')
_lib = None

D = np.ctypeslib.ndpointer(np.float64, flags='C')
I64 = np.ctypeslib.ndpointer(np.int64, flags='C')
I32 = np.ctypeslib.ndpointer(np.int32, flags='C')
N, F, I = C.c_int64, C.c_double, C.c_int


def lib():
    global _lib
    if _lib is None:
        src = os.path.join(HERE, 'kernels.c')
        tag = hashlib.sha1(open(src, 'rb').read()).hexdigest()[:12]
        os.makedirs(WORK, exist_ok=True)
        so = os.path.join(WORK, 'kernels-%s.so' % tag)
        if not os.path.exists(so):
            tmp = so + '.%d' % os.getpid()
            subprocess.run([os.environ.get('CC', 'cc'), '-O3', '-ffast-math', '-march=x86-64-v2', '-shared', '-fPIC', '-o', tmp, src, '-lm'], check=True)
            os.replace(tmp, so)
        _lib = C.CDLL(so)
        for f in ('ps_scatter', 'ps_modes', 'ps_resbank', 'ps_svf', 'ps_asym', 'ps_limit', 'ps_nwaves', 'ps_friction', 'ps_varispeed', 'ps_upenv'):
            getattr(_lib, f).restype = None
    return _lib


def _d(a):
    return np.ascontiguousarray(a, dtype=np.float64)


def _p(a):
    return a.ctypes.data_as(C.c_void_p) if a is not None else None


def scatter(n, nch, grains, t, gi, rate, gl, gr, wrap):
    """Sum of grains (list of 1-D arrays) at times t (samples). Returns (n,) or (n, 2)."""
    L = np.array([len(g) for g in grains], np.int64)
    off = np.concatenate([[0], np.cumsum(L)[:-1]]).astype(np.int64)
    bank = _d(np.concatenate(grains))
    out = np.zeros(n * nch)
    t, rate, gl, gr = _d(t), _d(rate), _d(gl), _d(gr)
    gi = np.ascontiguousarray(gi, np.int32)
    lib().ps_scatter(_p(out), N(n), I(nch), _p(bank), _p(off), _p(L), _p(t), _p(gi), _p(rate), _p(gl), _p(gr), N(len(t)), I(int(wrap)))
    return out.reshape(n, nch) if nch == 2 else out


def modes(n, f, sigma, a, ph, glide=None, tau=0.05, sr=48000):
    out = np.zeros(n)
    f, sigma, a, ph = _d(f), _d(sigma), _d(a), _d(ph)
    g = _d(glide) if glide is not None else None
    lib().ps_modes(_p(out), N(n), _p(f), _p(sigma), _p(a), _p(ph), _p(g), F(tau), I(len(f)), F(sr))
    return out


def resbank(exc, f, sigma, a, pitch=None, damp=None, sr=48000):
    exc = _d(exc); out = np.zeros(len(exc))
    f, sigma, a = _d(f), _d(sigma), _d(a)
    pitch = _d(pitch) if pitch is not None else None
    damp = _d(damp) if damp is not None else None
    lib().ps_resbank(_p(exc), _p(out), N(len(exc)), _p(f), _p(sigma), _p(a), I(len(f)), _p(pitch), _p(damp), F(sr))
    return out


def svf(x, fc, q, mode, sr=48000, wrap=False):
    x = _d(x); n = len(x)
    fc = _d(np.broadcast_to(fc, n)); q = _d(np.broadcast_to(q, n)); y = np.zeros(n); st = np.zeros(2)
    m = {'low': 0, 'band': 1, 'high': 2, 'notch': 3}[mode]
    for _ in range(2 if wrap else 1):
        lib().ps_svf(_p(x), _p(y), N(n), _p(fc), _p(q), I(m), F(sr), _p(st))
    return y


def asym(x, up, down, sr=48000, wrap=True):
    x = _d(x); y = np.zeros(len(x))
    lib().ps_asym(_p(x), _p(y), N(len(x)), F(up), F(down), F(sr), I(int(wrap)))
    return y


def limit(x, ceiling, look=96, release=0.08, sr=48000, wrap=False):
    y = _d(x).copy(); nch = 1 if y.ndim == 1 else y.shape[1]
    lib().ps_limit(_p(y), N(y.shape[0]), I(nch), F(ceiling), N(look), F(release), F(sr), I(int(wrap)))
    return y


def nwaves(n, t0, dur, amp, rise):
    out = np.zeros(n); t0, dur, amp, rise = _d(t0), _d(dur), _d(amp), _d(rise)
    lib().ps_nwaves(_p(out), N(n), _p(t0), _p(dur), _p(amp), _p(rise), N(len(t0)))
    return out


def friction(vb, fn, f, zeta, mass, phi, mus=0.8, muc=0.4, vs=0.05, sig0=1e5, sig1=30.0, sig2=0.02, rough=None, sr=48000):
    vb = _d(vb); n = len(vb); fn = _d(np.broadcast_to(fn, n)); out = np.zeros(n)
    rough = _d(rough) if rough is not None else np.zeros(n)
    f, zeta, mass, phi = _d(f), _d(zeta), _d(mass), _d(phi)
    lib().ps_friction(_p(out), N(n), _p(vb), _p(fn), _p(f), _p(zeta), _p(mass), _p(phi), I(len(f)), F(mus), F(muc), F(vs), F(sig0), F(sig1), F(sig2), _p(rough), F(sr))
    return out


def varispeed(x, pos, wrap=False):
    x, pos = _d(x), _d(pos); y = np.zeros(len(pos))
    lib().ps_varispeed(_p(x), N(len(x)), _p(pos), _p(y), N(len(pos)), I(int(wrap)))
    return y


def upenv(env, n):
    env = _d(env); out = np.zeros(n); lib().ps_upenv(_p(env), N(len(env)), _p(out), N(n), None); return out


def addenv(out, x, env):
    """out += x * env, env a circular control curve of any length."""
    env, x = _d(env), _d(x); lib().ps_upenv(_p(env), N(len(env)), _p(out), N(len(x)), _p(x))
