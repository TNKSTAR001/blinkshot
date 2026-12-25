"""Occlusion, atlas packing and UV rasterising (native code in bake.c)."""
import ctypes as C, os, hashlib, subprocess
import numpy as np
from fastview import BUILD, HERE, ptr
_l = None
def lib():
    global _l
    if _l is None:
        src = os.path.join(HERE, 'bake.c'); so = os.path.join(BUILD, 'bake_%s.so' % hashlib.sha1(open(src, 'rb').read()).hexdigest()[:12])
        if not os.path.exists(so): subprocess.check_call(['gcc', '-O3', '-march=native', '-ffast-math', '-fno-finite-math-only', '-fopenmp', '-shared', '-fPIC', '-o', so, src, '-lm'])
        _l = C.CDLL(so); _l.bvh_new.restype = C.c_void_p; _l.bvh_new.argtypes = [C.c_void_p, C.c_int]; _l.bvh_free.argtypes = [C.c_void_p]; _l.ao.argtypes = [C.c_void_p, C.c_void_p, C.c_void_p, C.c_int, C.c_int, C.c_float, C.c_float, C.c_void_p, C.c_void_p, C.c_int]; _l.uvraster.argtypes = [C.c_void_p, C.c_void_p, C.c_int, C.c_int, C.c_int, C.c_int, C.c_void_p, C.c_void_p, C.c_float]
    return _l
f32 = lambda a: np.ascontiguousarray(a, np.float32)
def occlusion(tri_soup, pos, nor, rays=64, reach=1.2, bias=.0015, ground=(0, 0), threads=2):
    """Openness 0..1 at each point: cosine-weighted rays against a (n, 3, 3) soup, squared falloff to reach."""
    t = f32(tri_soup).reshape(-1, 9); b = lib().bvh_new(ptr(t), len(t)); p, n, g, o = f32(pos), f32(nor), f32(ground), np.zeros(len(pos), np.float32); lib().ao(b, ptr(p), ptr(n), len(p), rays, reach, bias, ptr(g), ptr(o), threads); lib().bvh_free(b); return o
def raster(uv, tri, att, W, H, pad=0.0):
    """Interpolates per-vertex attributes into a W x H map; returns (map, id) with id -1 outside and -2 on the padding."""
    u, a = f32(uv[tri]).reshape(-1), f32(att[tri]).reshape(-1); na = att.shape[1]; out = np.zeros((H * W, na), np.float32); ids = np.full(H * W, -1, np.int32); lib().uvraster(ptr(u), ptr(a), na, len(tri), W, H, ptr(out), ptr(ids), pad); return out.reshape(H, W, na), ids.reshape(H, W)
def pack(sizes, W, H, pad):
    """Largest common scale (pixels per metre) at which all rectangles fit, by skyline packing. Returns scale, [(x, y, turned)]."""
    order = sorted(range(len(sizes)), key=lambda i: -max(sizes[i]))
    def fit(k):
        sky = [(0, 0, W)]; out = [None] * len(sizes)                 # (x, y, width) segments
        for i in order:
            best = None
            for turned in (0, 1):
                w, h = sizes[i][::-1] if turned else sizes[i]; w = int(np.ceil(w * k)) + 2 * pad; h = int(np.ceil(h * k)) + 2 * pad
                if w > W or h > H: continue
                for s in range(len(sky)):
                    x = sky[s][0]
                    if x + w > W: break
                    y, q, left = 0, s, w
                    while left > 0: y = max(y, sky[q][1]); left -= sky[q][2]; q += 1
                    if y + h <= H and (best is None or (y + h, x) < best[0]): best = ((y + h, x), x, y, w, h, turned)
            if best is None: return None
            _, x, y, w, h, turned = best; out[i] = (x, y, turned); new = []
            for a, b, c in sky:
                if a + c <= x or a >= x + w: new.append((a, b, c)); continue
                if a < x: new.append((a, b, x - a))
                if a + c > x + w: new.append((x + w, b, a + c - x - w))
            new.append((x, y + h, w)); new.sort(); sky = []
            for a, b, c in new:
                if sky and sky[-1][1] == b: sky[-1] = (sky[-1][0], b, sky[-1][2] + c)
                else: sky.append((a, b, c))
        return out
    lo, hi, res = 50.0, 4000.0, None
    for _ in range(18):
        m = (lo + hi) / 2; r = fit(m)
        if r: lo, res = m, (m, r)
        else: hi = m
    return res
