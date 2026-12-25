"""ctypes front end of native.c; compiles it on first use into PS_CACHE (default: a folder in the temp directory)."""
import ctypes as C
import hashlib
import os
import subprocess
import tempfile
import numpy as np

os.environ.setdefault('OMP_WAIT_POLICY', 'passive'); os.environ.setdefault('GOMP_SPINCOUNT', '0')      # sleep, do not spin, on a shared machine
_here = os.path.dirname(os.path.abspath(__file__))
CACHE = os.environ.get('PS_CACHE', os.path.join(tempfile.gettempdir(), 'ps_characters'))
os.makedirs(CACHE, exist_ok=True)


def _build():
    src = os.path.join(_here, 'native.c'); key = hashlib.sha1(open(src, 'rb').read()).hexdigest()[:12]; so = os.path.join(CACHE, f'native_{key}.so')
    if not os.path.exists(so):
        tmp = so + f'.{os.getpid()}'
        subprocess.run(['gcc', '-O3', '-march=native', '-ffast-math', '-fno-finite-math-only', '-fopenmp', '-shared', '-fPIC', '-o', tmp, src, '-lm'], check=True); os.replace(tmp, so)
    return C.CDLL(so)


lib = _build()
_f, _i, _u8 = C.POINTER(C.c_float), C.POINTER(C.c_int), C.POINTER(C.c_uint8)
lib.ps_bvh.restype = C.c_void_p


def _F(a): return np.ascontiguousarray(a, np.float32)
def _I(a): return np.ascontiguousarray(a, np.int32)
def _p(a): return a.ctypes.data_as(_f if a.dtype == np.float32 else _u8 if a.dtype == np.uint8 else _i) if a is not None else None


def raster(v, tris, w, h, bufs=None, first=0, cull=0):
    """v: (n, 4) pixel x, y, depth, 1/w. Returns (id, z, bary) images; id -1 where empty."""
    v, tris = _F(v), _I(tris)
    if bufs is None:
        bufs = (np.full((h, w), -1, np.int32), np.full((h, w), 1e30, np.float32), np.zeros((h, w, 3), np.float32))
    lib.ps_raster(_p(v), _p(tris), len(tris), w, h, _p(bufs[0]), _p(bufs[1]), _p(bufs[2]), first, cull); return bufs


def raster_alpha(v, uv, tris, w, h, bufs, first, alpha, cut=0.35, jit=0.3):
    v, uv, tris, alpha = _F(v), _F(uv), _I(tris), _F(alpha); lib.ps_raster_alpha(_p(v), _p(uv), _p(tris), len(tris), w, h, _p(bufs[0]), _p(bufs[1]), _p(bufs[2]), first, _p(alpha), alpha.shape[1], alpha.shape[0], C.c_float(cut), C.c_float(jit)); return bufs


def raster_uv(uv, tris, w, h, bufs=None, first=0):
    """rasterise a UV layout (v up) into an image (row 0 at the top)"""
    uv = np.asarray(uv); v = np.ones((len(uv), 4), np.float32); v[:, 0] = uv[:, 0] * w; v[:, 1] = (1 - uv[:, 1]) * h; v[:, 2] = 0
    return raster(v, tris, w, h, bufs, first)


def dilate(img, mask, r=16):
    """extend the filled part of a texture into its surroundings"""
    h, w = mask.shape; src = np.empty((h, w), np.int32); m = _asu8(mask); lib.ps_dilate(_p(m), w, h, _p(src), r)
    ok = src >= 0; out = img.copy(); flat = img.reshape(h * w, -1); out.reshape(h * w, -1)[ok.ravel()] = flat[src[ok]]; return out


def _asu8(m): return np.ascontiguousarray(m, np.uint8)


class Bvh:
    def __init__(self, v, tris):
        self.v, self.t = _F(v), _I(tris); self.h = C.c_void_p(lib.ps_bvh(_p(self.v), len(self.v), _p(self.t), len(self.t)))

    def __del__(self):
        if getattr(self, 'h', None):
            lib.ps_bvh_free(self.h); self.h = None

    def refit(self, v): self.v = _F(v); lib.ps_bvh_refit(self.h, _p(self.v))

    def closest(self, p, maxd=1.0):
        """triangle index, barycentrics, signed distance (negative inside)"""
        p = _F(p); n = len(p); t, b, d = np.empty(n, np.int32), np.empty((n, 3), np.float32), np.empty(n, np.float32)
        lib.ps_closest(self.h, _p(p), n, C.c_float(maxd), _p(t), _p(b), _p(d)); return t, b, d

    def cast(self, o, d, maxd=10.0):
        """first hit: triangle (-1 none) and (u, v, t)"""
        o = _F(o); d = _F(np.broadcast_to(d, o.shape)); n = len(o); t, u = np.empty(n, np.int32), np.empty((n, 3), np.float32)
        lib.ps_cast(self.h, _p(o), _p(d), n, C.c_float(maxd), _p(t), _p(u)); return t, u

    def blocked(self, o, d, maxd=10.0):
        o, d = _F(o), _F(np.broadcast_to(d, np.shape(o))); out = np.empty(len(o), np.uint8); lib.ps_blocked(self.h, _p(o), _p(d), len(o), C.c_float(maxd), _p(out)); return out > 0

    def ao(self, p, n, rays=64, maxd=0.3, bias=0.0015):
        p, n = _F(p), _F(n); out = np.empty(len(p), np.float32); lib.ps_ao(self.h, _p(p), _p(n), len(p), rays, C.c_float(maxd), C.c_float(bias), _p(out)); return out


class ClothP(C.Structure):
    _fields_ = [(k, C.c_int) for k in ('n', 'nc', 'nsew', 'nground')] + [(k, C.c_float) for k in ('gravity', 'dt', 'damping', 'thickness', 'friction', 'self_radius', 'sew_rest', 'sew_compliance', 'air', 'ground')] + [(k, C.c_int) for k in ('substeps', 'self_every', 'collide_every')]


def cloth(x, vel, im, c, rest, cs, cc, sew, sewk, body, body1=None, lay=None, skip=None, pin=None, pink=None, cache=None, **kw):
    """advance one frame in place (x, vel, cache are modified). See ps_cloth."""
    d = dict(gravity=9.81, dt=1 / 30, damping=1.0, thickness=0.002, friction=0.4, self_radius=0.0, sew_rest=0.0, sew_compliance=0.0, air=0.0, ground=-9.0, substeps=12, self_every=2, collide_every=2); d.update(kw)
    P = ClothP(n=len(x), nc=len(c), nsew=0 if sew is None else len(sew), nground=1 if d['ground'] > -5 else 0, **d)
    lib.ps_cloth(C.byref(P), _p(x), _p(vel), _p(im), _p(c), _p(rest), _p(cs), _p(cc), _p(sew), _p(sewk), body.h if body is not None else None, _p(body1), _p(lay), _p(skip), _p(pin), _p(pink), _p(cache))


def noise(p, freq=1.0, octaves=1, gain=0.5, seed=0):
    p = _F(np.asarray(p) * freq); out = np.empty(len(p), np.float32); lib.ps_noise(_p(p), len(p), octaves, C.c_float(gain), seed, _p(out)); return out


def cells(p, freq=1.0, jitter=1.0, seed=0):
    """(nearest, second nearest, random value of the nearest cell); distances in cell units"""
    p = _F(np.asarray(p) * freq); n = len(p); a, b, c = (np.empty(n, np.float32) for _ in range(3)); lib.ps_cells(_p(p), n, C.c_float(jitter), seed, _p(a), _p(b), _p(c)); return a, b, c


def polyline(p, lines, maxd=1.0):
    """distance to a set of polylines, 0..1 position along the nearest one, its index"""
    A, B, ta, tb, own = [], [], [], [], []
    for k, l in enumerate(lines):
        l = np.asarray(l, float); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(l, axis=0), axis=1))]); s /= max(s[-1], 1e-9); A.append(l[:-1]); B.append(l[1:]); ta.append(s[:-1]); tb.append(s[1:]); own += [k] * (len(l) - 1)
    A, B, ta, tb = _F(np.concatenate(A)), _F(np.concatenate(B)), _F(np.concatenate(ta)), _F(np.concatenate(tb)); p = _F(p); n = len(p); d, t, w = np.empty(n, np.float32), np.empty(n, np.float32), np.empty(n, np.int32)
    lib.ps_segments(_p(p), n, _p(A), _p(B), _p(ta), _p(tb), len(A), C.c_float(maxd), _p(d), _p(t), _p(w)); return d, t, np.where(w >= 0, np.array(own + [0])[w], -1)


def strokes(seg, par, w, h):
    """seg (n, 8): x0 y0 x1 y1 half-widths, value, tint; par (n, 2): position along the strand at both ends. Returns coverage, value, tint, position"""
    seg, par = _F(seg), _F(par); o = [np.zeros((h, w), np.float32) for _ in range(4)]; lib.ps_strokes(_p(seg), _p(par), len(seg), w, h, *[_p(x) for x in o]); return o
