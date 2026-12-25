"""ctypes front end of rays.c. Compiled on first use into $PS_CACHE (default: a folder in the temp directory)."""
import ctypes as C, hashlib, os, subprocess, tempfile
import numpy as np

_here = os.path.dirname(os.path.abspath(__file__)); CACHE = os.environ.get('PS_CACHE', os.path.join(tempfile.gettempdir(), 'ps_props')); os.environ.setdefault('OMP_NUM_THREADS', '2')
def _build():
    src = os.path.join(_here, 'rays.c'); so = os.path.join(CACHE, 'rays_%s.so' % hashlib.sha1(open(src, 'rb').read()).hexdigest()[:12])
    if not os.path.exists(so):
        os.makedirs(CACHE, exist_ok=True); tmp = so + '.%d' % os.getpid(); subprocess.run(['gcc', '-O3', '-march=native', '-ffast-math', '-fno-finite-math-only', '-fopenmp', '-shared', '-fPIC', '-o', tmp, src, '-lm'], check=True); os.replace(tmp, so)
    return C.CDLL(so)
lib = _build(); lib.rt_build.restype = C.c_void_p
_F = lambda a: np.ascontiguousarray(a, np.float32); _I = lambda a: np.ascontiguousarray(a, np.int32); _p = lambda a: a.ctypes.data_as(C.c_void_p)

class Bvh:
    def __init__(s, v, f): s.v, s.f = _F(v).reshape(-1, 3), _I(f).reshape(-1, 3); s.h = C.c_void_p(lib.rt_build(_p(s.v), _p(s.f), len(s.f)))
    def __del__(s):
        if getattr(s, 'h', None): lib.rt_free(s.h); s.h = None
    def hit(s, o, d, tmax=1e9):
        o, d = _F(o).reshape(-1, 3), _F(d).reshape(-1, 3); n = len(o); t0 = _F(np.broadcast_to(np.float32(tmax), n)); tri = np.empty(n, np.int32); t = np.empty(n, np.float32); uv = np.empty((n, 2), np.float32); lib.rt_hit(s.h, _p(o), _p(d), _p(t0), n, _p(tri), _p(t), _p(uv)); return tri, t, uv
    def any(s, o, d, tmax=1e9):
        o, d = _F(o).reshape(-1, 3), _F(d).reshape(-1, 3); n = len(o); t0 = _F(np.broadcast_to(np.float32(tmax), n)); h = np.empty(n, np.uint8); lib.rt_any(s.h, _p(o), _p(d), _p(t0), n, _p(h)); return h.astype(bool)
    def ao(s, p, n, rays=64, reach=1.0, bias=1e-3, fall=1.0, ground=-1e9):
        p, n = _F(p).reshape(-1, 3), _F(n).reshape(-1, 3); out = np.empty(len(p), np.float32); ins = np.empty(len(p), np.float32); lib.rt_ao(s.h, _p(p), _p(n), len(p), rays, C.c_float(reach), C.c_float(bias), C.c_float(fall), C.c_float(ground), _p(out), _p(ins)); return out, ins
def raster(uvtri, w, h):
    """uvtri (n, 3, 2), v up. Returns (triangle id, barycentrics) images, id -1 where empty."""
    q = _F(uvtri).reshape(-1, 6); i = np.full((h, w), -1, np.int32); b = np.zeros((h, w, 3), np.float32); lib.rt_raster(_p(q), len(q), w, h, _p(i), _p(b)); return i, b
def dilate(mask, r=8):
    m = np.ascontiguousarray(mask, np.uint8); s = np.empty(m.shape, np.int32); lib.rt_dilate(_p(m), m.shape[1], m.shape[0], r, _p(s)); return s
def pack(w, h, W, H):
    """Skyline packing of rectangles in the given order. Returns (how many did not fit, x, y, turned)."""
    w, h = _I(w), _I(h); n = len(w); x, y, r = np.zeros(n, np.int32), np.zeros(n, np.int32), np.zeros(n, np.uint8); return lib.rt_pack(_p(w), _p(h), n, W, H, _p(x), _p(y), _p(r)), x, y, r.astype(bool)
