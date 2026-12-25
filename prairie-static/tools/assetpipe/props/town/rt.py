"""ctypes front for rt.c (compiled on first use into the cache folder)."""
import ctypes as C, hashlib, os, subprocess
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
CACHE = os.environ.get("PS_TOWN_CACHE", os.path.expanduser("~/.cache/prairie-static/town"))
THREADS = int(os.environ.get("PS_THREADS", "2"))
F, I = np.float32, np.int32


def _lib():
    src = os.path.join(HERE, "rt.c"); tag = hashlib.sha1(open(src, "rb").read()).hexdigest()[:12]; so = os.path.join(CACHE, f"rt_{tag}.so")
    if not os.path.exists(so):
        os.makedirs(CACHE, exist_ok=True); tmp = so + f".{os.getpid()}"
        subprocess.run(["gcc", "-O3", "-march=native", "-ffast-math", "-fopenmp", "-shared", "-fPIC", "-o", tmp, src, "-lm"], check=True); os.replace(tmp, so)
    return C.CDLL(so)


L = _lib(); P = C.c_void_p
L.rt_build.restype = P; L.rt_build.argtypes = [C.c_int, P]; L.rt_free.argtypes = [P]
L.rt_trace.argtypes = [P, C.c_int, P, P, P, P, C.c_int, P, P, P, C.c_int]
L.rt_ao.argtypes = [P, C.c_int, P, P, C.c_int, C.c_float, C.c_float, C.c_float, C.c_float, P, C.c_int]
L.rt_rain.argtypes = [P, C.c_int, P, P, C.c_int, C.c_float, P, C.c_int]
L.uv_raster.argtypes = [C.c_int, P, C.c_int, C.c_int, P, P]
ptr = lambda a: a.ctypes.data_as(P)
f32 = lambda a: np.ascontiguousarray(a, F)


class Bvh:
    def __init__(s, tris):
        t = f32(tris).reshape(-1, 9); s.n = len(t); s.h = L.rt_build(s.n, ptr(t))
    def __del__(s):
        if getattr(s, "h", None): L.rt_free(s.h); s.h = None
    def trace(s, o, d, t0=1e-4, t1=1e9, any=False):
        o, d = f32(o), f32(d); n = len(o); a = f32(np.broadcast_to(t0, n)); b = f32(np.broadcast_to(t1, n)); t = np.empty(n, F); i = np.empty(n, I); uv = np.zeros((n, 2), F)
        L.rt_trace(s.h, n, ptr(o), ptr(d), ptr(a), ptr(b), int(any), ptr(t), ptr(i), ptr(uv), THREADS); return t, i, uv
    def ao(s, p, n, rays=48, t0=1e-4, t1=1.5, ground=0.0, gw=0.0):
        p, n = f32(p), f32(n); out = np.empty(len(p), F); L.rt_ao(s.h, len(p), ptr(p), ptr(n), rays, t0, t1, ground, gw, ptr(out), THREADS); return out
    def rain(s, p, n, rays=24, half=35.0):
        p, n = f32(p), f32(n); out = np.empty(len(p), F); L.rt_rain(s.h, len(p), ptr(p), ptr(n), rays, half, ptr(out), THREADS); return out


def uv_raster(xy, w, h):
    xy = f32(xy).reshape(-1, 6); i = np.full(w * h, -1, I); b = np.zeros((w * h, 2), F); L.uv_raster(len(xy), ptr(xy), w, h, ptr(i), ptr(b)); return i.reshape(h, w), b.reshape(h, w, 2)
