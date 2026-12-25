"""Geometry kit for the vehicle models.

Everything is built in glTF axes: +X is the vehicle's LEFT, +Y up, +Z forward, metres. The game's loader mirrors X, so the driver (left
seat) ends up at engine -X. Meshes are numpy arrays; Blender supplies the constrained triangulation, subdivision, baking and rendering.

The bodywork method: the truck is described by smooth implicit surfaces (surf_harrow.py). A panel is a 2D outline in some projection of
that surface, triangulated with feature lines as constraints and given exact normals from the surface gradient, then a hemmed edge and a
return flange. Neighbouring panels sample the same surface, so highlights run across the gaps without a kink.
"""
import json, struct
import bpy  # first: registers mathutils
import numpy as np

# ---------------------------------------------------------------- materials registry
MATS = []
def MID(name):
    if name not in MATS: MATS.append(name)
    return MATS.index(name)

def norm(a, eps=1e-12):
    a = np.asarray(a, float)
    return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), eps)

# ---------------------------------------------------------------- scalar shaping functions
def sp(d, k):
    """Softplus: 0 for d<<0, d for d>>0, rounded over about 4k. Adds a slope change along a feature line."""
    return k * np.logaddexp(0.0, np.asarray(d, float) / k)
def sstep(a, b, x):
    t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1); return t * t * t * (t * (t * 6 - 15) + 10)
def smax(a, b, k, p=2.5):
    """Rounded intersection of two half spaces. p = 2 is a circular fillet; 2.5 eases curvature in and out like a real body blend."""
    if np.isscalar(k) and k <= 0: return np.maximum(a, b)
    u = np.maximum(a + k, 0); v = np.maximum(b + k, 0)
    return np.minimum(-k, np.maximum(a, b)) + (u ** p + v ** p) ** (1 / p)
def smin(a, b, k, p=2.5): return -smax(-a, -b, k, p)

# ---------------------------------------------------------------- mesh container
class Mesh:
    """Triangles with per-vertex normal, uv and colour (R occlusion, G dirt, B wetness catch, A mask). ch: atlas chart id per face, -1 none."""
    def __init__(s, v=None, f=None, n=None, uv=None, mat=0, ch=-1, c=None):
        s.v = np.zeros((0, 3)) if v is None else np.asarray(v, float).reshape(-1, 3)
        s.f = np.zeros((0, 3), int) if f is None else np.asarray(f, int).reshape(-1, 3)
        k = len(s.v)
        s.n = np.zeros((k, 3)) if n is None else np.asarray(n, float).reshape(-1, 3)
        s.uv = np.full((k, 2), np.nan) if uv is None else np.asarray(uv, float).reshape(-1, 2)
        s.c = np.tile([1.0, 0, 0, 0], (k, 1)) if c is None else np.asarray(c, float)
        if isinstance(mat, str): mat = MID(mat)
        s.m = np.full(len(s.f), mat, int) if np.isscalar(mat) else np.asarray(mat, int)
        s.ch = np.full(len(s.f), ch, int) if np.isscalar(ch) else np.asarray(ch, int)
    @property
    def tris(s): return len(s.f)
    def copy(s): return Mesh(s.v.copy(), s.f.copy(), s.n.copy(), s.uv.copy(), s.m.copy(), s.ch.copy(), s.c.copy())
    def __add__(s, o): return join([s, o])
    def move(s, x=0, y=0, z=0):
        r = s.copy(); r.v = r.v + np.array([x, y, z], float); return r
    def scale(s, x, y=None, z=None):
        y = x if y is None else y; z = x if z is None else z
        r = s.copy(); r.v = r.v * [x, y, z]; r.n = norm(r.n / [x, y, z])
        if x * y * z < 0: r.f = r.f[:, ::-1]
        return r
    def rot(s, axis, deg, about=(0, 0, 0)):
        R = rotm(axis, deg); a = np.asarray(about, float); r = s.copy(); r.v = (r.v - a) @ R.T + a; r.n = r.n @ R.T; return r
    def basis(s, X, Y, Z, o=(0, 0, 0)):
        """Place a mesh built around the origin into a frame given by its three axes."""
        R = np.array([X, Y, Z], float).T; r = s.copy(); r.v = r.v @ R.T + np.asarray(o, float); r.n = norm(r.n @ np.linalg.inv(R))
        if np.linalg.det(R) < 0: r.f = r.f[:, ::-1]
        return r
    def mirror(s):
        """Mirror across the centre plane (left part to right part)."""
        r = s.copy(); r.v = r.v * [-1, 1, 1]; r.n = r.n * [-1, 1, 1]; r.f = r.f[:, ::-1]
        r.ch = np.where(r.ch >= 0, r.ch + 100000, r.ch); return r
    def setmat(s, mat, where=None):
        r = s.copy(); k = MID(mat)
        if where is None: r.m[:] = k
        else: r.m[where] = k
        return r
    def flip(s):
        r = s.copy(); r.f = r.f[:, ::-1]; r.n = -r.n; return r
    def cent(s): return s.v[s.f].mean(1)
    def fnorm(s):
        a = s.v[s.f]; return np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])
    def sub(s, mask):
        f = s.f[mask]; used = np.unique(f); re = np.full(len(s.v), -1); re[used] = np.arange(len(used))
        return Mesh(s.v[used], re[f], s.n[used], s.uv[used], s.m[mask], s.ch[mask], s.c[used])
    def bounds(s): return s.v.min(0), s.v.max(0)

def join(ms):
    ms = [m for m in ms if m is not None and len(m.f)]
    if not ms: return Mesh()
    off = np.cumsum([0] + [len(m.v) for m in ms])
    return Mesh(np.concatenate([m.v for m in ms]), np.concatenate([m.f + o for m, o in zip(ms, off)]), np.concatenate([m.n for m in ms]),
                np.concatenate([m.uv for m in ms]), np.concatenate([m.m for m in ms]), np.concatenate([m.ch for m in ms]), np.concatenate([m.c for m in ms]))

def rotm(axis, deg):
    a = {'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}.get(axis, axis) if isinstance(axis, str) else axis
    a = norm(a); t = np.radians(deg); K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    return np.eye(3) + np.sin(t) * K + (1 - np.cos(t)) * K @ K

# ---------------------------------------------------------------- normals
def autosmooth(m, angle=38.0, weighted=True):
    """Vertex normals split where the crease is sharper than `angle`, weighted by face area so flats stay flat beside small bevels."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    if not len(m.f): return m
    fn = m.fnorm(); ar = np.linalg.norm(fn, axis=1); keep = ar > 1e-12
    if not keep.all(): m = Mesh(m.v, m.f[keep], m.n, m.uv, m.m[keep], m.ch[keep], m.c); fn = fn[keep]; ar = ar[keep]
    fn = fn / ar[:, None]
    _, pid = np.unique(np.round(m.v / 2e-6).astype(np.int64), axis=0, return_inverse=True); pid = pid.reshape(-1)
    pf = pid[m.f]; M = len(pf)
    a = pf[:, [0, 1, 2]].ravel(); b = pf[:, [1, 2, 0]].ravel(); fi = np.repeat(np.arange(M), 3); ka = np.tile([0, 1, 2], M); kb = np.tile([1, 2, 0], M)
    lo = np.minimum(a, b); hi = np.maximum(a, b); key = lo * (pid.max() + 1) + hi; o = np.argsort(key, kind='stable'); ks = key[o]
    same = ks[1:] == ks[:-1]; i, j = o[:-1][same], o[1:][same]
    cosang = np.einsum('ij,ij->i', fn[fi[i]], fn[fi[j]]); ok = cosang > np.cos(np.radians(angle)); i, j = i[ok], j[ok]
    cor = lambda e, vert: fi[e] * 3 + np.where(a[e] == vert, ka[e], kb[e])
    r, c = [], []
    for vert in (lo, hi): r.append(cor(i, vert[i])); c.append(cor(j, vert[j]))
    r = np.concatenate(r); c = np.concatenate(c)
    _, comp = connected_components(coo_matrix((np.ones(len(r)), (r, c)), shape=(3 * M, 3 * M)), directed=False)
    P = m.v[m.f]; e1 = norm(P[:, [1, 2, 0]] - P); e2 = norm(P[:, [2, 0, 1]] - P); an = np.arccos(np.clip(np.einsum('ijk,ijk->ij', e1, e2), -1, 1)).ravel()
    w = an * (np.repeat(ar, 3) if weighted else 1.0); N = np.zeros((comp.max() + 1, 3)); np.add.at(N, comp, np.repeat(fn, 3, 0) * w[:, None]); N = norm(N)
    vi = m.f.ravel(); key2 = vi.astype(np.int64) * (comp.max() + 1) + comp; uq, first, inv = np.unique(key2, return_index=True, return_inverse=True); inv = inv.reshape(-1)
    return Mesh(m.v[vi[first]], inv.reshape(-1, 3), N[comp[first]], m.uv[vi[first]], m.m, m.ch, m.c[vi[first]])

def boxuv(m, only=None, density=1.0):
    """World-scale planar uv by dominant face axis for faces whose vertices have none. Vertices are split between projections."""
    need = np.isnan(m.uv).any(1)[m.f].any(1)
    if only is not None: need &= only
    if not need.any(): return m
    fn = np.abs(m.fnorm()); ax = np.argmax(fn * [1.0, 1.02, 1.0], 1); g = np.where(need, ax, 3)
    key = m.f.ravel().astype(np.int64) * 4 + np.repeat(g, 3); uq, first, inv = np.unique(key, return_index=True, return_inverse=True); inv = inv.reshape(-1)
    vi = m.f.ravel()[first]; gi = np.repeat(g, 3)[first]; v = m.v[vi]; uv = m.uv[vi].copy()
    pr = np.stack([v[:, [2, 1]], v[:, [0, 2]], v[:, [0, 1]], uv], 0); q = pr[gi, np.arange(len(vi))]; q = np.where((gi < 3)[:, None], q * density, q)
    return Mesh(v, inv.reshape(-1, 3), m.n[vi], q, m.m, m.ch, m.c[vi])

# ---------------------------------------------------------------- 2D polylines
def P2(*pts): return np.array(pts, float)
def rounded(pts, closed=True, step=14.0, rmin=0.0):
    """Polyline from (x, y[, r]) corners with circular fillets of radius r."""
    pts = [tuple(p) + ((0.0,) if len(p) == 2 else ()) for p in pts]; n = len(pts); out = []
    for i, (x, y, r) in enumerate(pts):
        p = np.array([x, y]); r = max(r, rmin)
        if (not closed and i in (0, n - 1)) or r <= 0: out.append(p); continue
        a = np.array(pts[(i - 1) % n][:2]) - p; b = np.array(pts[(i + 1) % n][:2]) - p; la, lb = np.linalg.norm(a), np.linalg.norm(b); a /= la; b /= lb
        th = np.arccos(np.clip(a @ b, -1, 1))
        if np.pi - th < 1e-3: out.append(p); continue
        t = min(r / np.tan(th / 2), 0.499 * la, 0.499 * lb); r = t * np.tan(th / 2); c = p + norm(a + b) * (r / np.sin(th / 2))
        s = p + a * t - c; k = max(2, int(np.ceil(np.degrees(np.pi - th) / step))); sg = np.sign(a[0] * b[1] - a[1] * b[0]) * -1
        for j in range(k + 1):
            w = sg * (np.pi - th) * j / k; cs, sn = np.cos(w), np.sin(w); out.append(c + [s[0] * cs - s[1] * sn, s[0] * sn + s[1] * cs])
    return np.array(out)
def dedupe(p, closed=True, eps=1e-6):
    d = np.linalg.norm(np.diff(p, axis=0), axis=1); k = np.concatenate([[True], d > eps]); p = p[k]
    if closed and np.linalg.norm(p[0] - p[-1]) < eps: p = p[:-1]
    return p
def resample(p, step, closed=False, keep=6.0):
    """Subdivide long segments; drop points on nearly straight runs so edges stay cheap. keep: turn in degrees that must survive."""
    p = dedupe(np.asarray(p, float), closed); out = [p[0]]; n = len(p); idx = range(1, n + (1 if closed else 0)); last = p[0]; acc = 0.0
    for i in idx:
        q = p[i % n]; prev = p[(i - 1) % n]; nx = p[(i + 1) % n] if (closed or i < n - 1) else None
        if nx is not None and i % n != 0:
            a, b = norm(q - prev), norm(nx - q); acc += np.degrees(np.arccos(np.clip(a @ b, -1, 1)))
            if acc < keep and np.linalg.norm(nx - last) < step: continue
        L = np.linalg.norm(q - last); k = max(1, int(np.ceil(L / step - 1e-6)))
        for j in range(1, k + 1): out.append(last + (q - last) * j / k)
        last = q; acc = 0.0
    out = np.array(out); return out[:-1] if closed and np.linalg.norm(out[0] - out[-1]) < 1e-9 else out
def spline(pts, n=24, closed=False, tension=0.0):
    """Centripetal-ish cubic through points, n samples per span."""
    from scipy.interpolate import CubicSpline
    p = np.asarray(pts, float); q = np.vstack([p, p[:1]]) if closed else p
    t = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1) ** 0.5)]); cs = CubicSpline(t, q, bc_type='periodic' if closed else 'natural')
    u = np.concatenate([np.linspace(t[i], t[i + 1], n, endpoint=False) for i in range(len(t) - 1)] + ([] if closed else [[t[-1]]])); return cs(u)
def area2(p): x, y = p[:, 0], p[:, 1]; return 0.5 * np.sum(x * np.roll(y, -1) - y * np.roll(x, -1))
def ccw(p): return p if area2(p) > 0 else p[::-1]
def inset(p, d, closed=True):
    """Offset to the left of travel (inward for a counter-clockwise loop), mitred and clamped."""
    p = np.asarray(p, float); a = np.roll(p, 1, 0); b = np.roll(p, -1, 0)
    e1 = norm(p - a); e2 = norm(b - p)
    if not closed: e1[0] = e2[0]; e2[-1] = e1[-1]
    n1 = np.stack([-e1[:, 1], e1[:, 0]], 1); n2 = np.stack([-e2[:, 1], e2[:, 0]], 1); m = norm(n1 + n2); c = np.maximum(np.einsum('ij,ij->i', m, n1), 0.35)
    dd = d if np.isscalar(d) else np.asarray(d); return p + m * (dd / c)[:, None] if not np.isscalar(dd) else p + m * (d / c)[:, None]
def inset_edges(p, d):
    """Offset a closed counter-clockwise loop with a separate distance per edge i -> i+1."""
    p = np.asarray(p, float); e = norm(np.roll(p, -1, 0) - p); n = np.stack([-e[:, 1], e[:, 0]], 1); d = np.asarray(d, float); n0, d0, e0 = np.roll(n, 1, 0), np.roll(d, 1), np.roll(e, 1, 0)
    cr = e0[:, 0] * e[:, 1] - e0[:, 1] * e[:, 0]; out = p + n * np.maximum(d, d0)[:, None] * np.sign(np.maximum(d, d0))[:, None]
    # intersection of the two offset lines, except on nearly straight runs
    a = p + n0 * d0[:, None]; b = p + n * d[:, None]; w = b - a; ok = np.abs(cr) > 0.05; t = np.where(ok, (w[:, 0] * e[:, 1] - w[:, 1] * e[:, 0]) / np.where(ok, cr, 1), 0); x = a + e0 * t[:, None]; lim = np.linalg.norm(x - p, axis=1) < 4 * np.maximum(np.abs(d), np.abs(d0)) + 1e-9
    m = norm(n + n0); c = np.maximum(np.einsum('ij,ij->i', m, n), 0.35); y = p + m * (0.5 * (d + d0) / c)[:, None]; return np.where((ok & lim)[:, None], x, y)
def inpoly(poly, pts):
    x, y = pts[:, 0], pts[:, 1]; a = poly; b = np.roll(poly, -1, 0); r = np.zeros(len(pts), bool)
    for (x0, y0), (x1, y1) in zip(a, b):
        c = (y0 > y) != (y1 > y); r ^= c & (x < (x1 - x0) * (y - y0) / np.where(y1 == y0, 1e-30, y1 - y0) + x0)
    return r
def polydist(lines, pts, closed):
    """Distance from points to a set of polylines."""
    best = np.full(len(pts), 1e9)
    for p, c in zip(lines, closed):
        a = p if c else p[:-1]; b = np.roll(p, -1, 0) if c else p[1:]; d = b - a; L = np.maximum((d * d).sum(1), 1e-18)
        for i in range(len(a)):
            t = np.clip(((pts - a[i]) @ d[i]) / L[i], 0, 1); best = np.minimum(best, np.linalg.norm(pts - a[i] - t[:, None] * d[i], axis=1))
    return best
def circle(r, n, c=(0, 0), a0=0.0): t = np.radians(a0) + np.arange(n) * 2 * np.pi / n; return np.stack([c[0] + r * np.cos(t), c[1] + r * np.sin(t)], 1)
def rrect(w, h, r, c=(0, 0), step=18.0):
    w /= 2; h /= 2; return rounded([(c[0] - w, c[1] - h, r), (c[0] + w, c[1] - h, r), (c[0] + w, c[1] + h, r), (c[0] - w, c[1] + h, r)], True, step)

def cdt(points, segs, eps=1e-7):
    from mathutils.geometry import delaunay_2d_cdt
    from mathutils import Vector
    r = delaunay_2d_cdt([Vector((float(p[0]), float(p[1]))) for p in points], [(int(a), int(b)) for a, b in segs], [], 0, eps, False)
    return np.array([(v.x, v.y) for v in r[0]]), np.array([t for t in r[2] if len(t) == 3], int).reshape(-1, 3)
def tri2d(outline, holes=(), feats=(), pts=None, aniso=(1.0, 1.0)):
    """Triangulate a region. aniso stretches the metric so triangles run along the smooth direction."""
    sc = np.array(aniso, float); P = []; S = []; k = 0
    for l, c in [(outline, True)] + [(h, True) for h in holes] + [(g, False) for g in feats]:
        n = len(l); P.append(np.asarray(l, float)); S += [(k + i, k + (i + 1) % n) for i in range(n if c else n - 1)]; k += n
    if pts is not None and len(pts): P.append(pts)
    v, f = cdt(np.concatenate(P) * sc, S); v = v / sc; c = v[f].mean(1); ok = inpoly(outline, c)
    for h in holes: ok &= ~inpoly(h, c)
    f = f[ok]; a = v[f]; ar = (a[:, 1, 0] - a[:, 0, 0]) * (a[:, 2, 1] - a[:, 0, 1]) - (a[:, 1, 1] - a[:, 0, 1]) * (a[:, 2, 0] - a[:, 0, 0]); f = f[np.abs(ar) > 1e-11]; ar = ar[np.abs(ar) > 1e-11]
    f[ar < 0] = f[ar < 0][:, ::-1]; u = np.unique(f); re = np.full(len(v), -1); re[u] = np.arange(len(u)); return v[u], re[f]

# ---------------------------------------------------------------- implicit surface patches
def grad(F, p, h=4e-4):
    e = np.eye(3) * h; return norm(np.stack([F(p + e[i]) - F(p - e[i]) for i in range(3)], 1))
def solve(F, O, D, t0, t1, n=36, strict=True):
    """First root of F along each ray from outside (positive) to inside."""
    O = np.broadcast_to(np.asarray(O, float), (len(D), 3)) if np.ndim(O) == 1 else O; ts = np.linspace(t0, t1, n); prev = F(O + D * t0); lo = np.full(len(D), t0, float); hi = np.full(len(D), t1, float); found = np.zeros(len(D), bool)
    for a, b in zip(ts[:-1], ts[1:]):
        cur = F(O + D * b); hit = ~found & (prev > 0) & (cur <= 0); lo[hit] = a; hi[hit] = b; found |= hit; prev = cur
    if strict and not found.all(): raise ValueError(f'solve: {np.sum(~found)} of {len(D)} rays missed, e.g. origin {O[~found][0]} dir {D[~found][0]}')
    for _ in range(34): mid = 0.5 * (lo + hi); s = F(O + D * mid[:, None]) > 0; lo = np.where(s, mid, lo); hi = np.where(s, hi, mid)
    return np.where(found[:, None], O + D * (0.5 * (lo + hi))[:, None], np.nan)
class Patch:
    """Maps a 2D domain onto a surface by casting rays at an implicit function. off moves the result along the normal (negative = inward)."""
    def __init__(s, F, ray, t0=0.0, t1=1.0, off=0.0, strict=True): s.F, s.ray, s.t0, s.t1, s.off, s.strict = F, ray, t0, t1, off, strict
    def __call__(s, uv):
        O, D = s.ray(np.asarray(uv, float)); P = solve(s.F, O, norm(D), s.t0, s.t1, strict=s.strict); N = grad(s.F, P); return P + N * s.off, N
    def offset(s, d): return Patch(s.F, s.ray, s.t0, s.t1, s.off + d, s.strict)
class Height:
    """Explicit surface: fn(uv) -> positions; normals by differencing."""
    def __init__(s, fn, sign=1.0, off=0.0, h=2e-4): s.fn, s.sign, s.off, s.h = fn, sign, off, h
    def __call__(s, uv):
        uv = np.asarray(uv, float); P = s.fn(uv); h = s.h; du = s.fn(uv + [h, 0]) - s.fn(uv - [h, 0]); dv = s.fn(uv + [0, h]) - s.fn(uv - [0, h])
        N = norm(np.cross(du, dv)) * s.sign; return P + N * s.off, N
    def offset(s, d): return Height(s.fn, s.sign, s.off + d, s.h)
def side_rays(x0=1.4):
    """Domain (z, y): look inward from the left side."""
    return lambda uv: (np.stack([np.full(len(uv), x0), uv[:, 1], uv[:, 0]], 1), np.tile([-1.0, 0, 0], (len(uv), 1)))
def top_rays(y0=2.4): return lambda uv: (np.stack([uv[:, 0], np.full(len(uv), y0), uv[:, 1]], 1), np.tile([0, -1.0, 0], (len(uv), 1)))      # (x, z)
def front_rays(z0=3.3): return lambda uv: (np.stack([uv[:, 0], uv[:, 1], np.full(len(uv), z0)], 1), np.tile([0, 0, -1.0], (len(uv), 1)))    # (x, y)
def rear_rays(z0=-3.4): return lambda uv: (np.stack([uv[:, 0], uv[:, 1], np.full(len(uv), z0)], 1), np.tile([0, 0, 1.0], (len(uv), 1)))
def fan_rays(axis, reach=1.6):
    """Domain (z, a): rays toward an axis curve axis(z) -> (x, y), arriving from angle a (radians, 0 = from the left, pi/2 = from above)."""
    def ray(uv):
        x, y = axis(uv[:, 0]); c, s = np.cos(uv[:, 1]), np.sin(uv[:, 1]); d = np.stack([c, s, 0 * c], 1); o = np.stack([x + 0 * c, y + 0 * c, uv[:, 0]], 1); return o + d * reach, -d
    return ray

_chart = [0]
def new_chart(): _chart[0] += 1; return _chart[0]
def metric(patch, lo, hi, k=60):
    """Separable arc-length coordinates over a domain box, for even texture density."""
    out = []
    for ax in (0, 1):
        t = np.linspace(lo[ax], hi[ax], k); L = np.zeros(k); c = 0
        for q in (0.25, 0.5, 0.75):
            uv = np.zeros((k, 2)); uv[:, ax] = t; uv[:, 1 - ax] = lo[1 - ax] + q * (hi[1 - ax] - lo[1 - ax])
            try: p, _ = patch(uv)
            except ValueError: continue
            L += np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]); c += 1
        out.append((t, L / max(c, 1) if c else t - t[0]))
    return lambda uv: np.stack([np.interp(uv[:, 0], *out[0]), np.interp(uv[:, 1], *out[1])], 1)
def loops_of(f):
    """Boundary loops of a triangle set, oriented so the surface lies to the left."""
    e = np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]]); s = set(map(tuple, e)); nxt = {}
    for a, b in s:
        if (b, a) not in s: nxt.setdefault(a, []).append(b)
    L = []
    while nxt:
        a = next(iter(nxt)); l = [a]; c = a
        while True:
            b = nxt[c].pop();
            if not nxt[c]: del nxt[c]
            if b == a: break
            l.append(b); c = b
            if c not in nxt: break
        L.append(l)
    return L
def hem(P, N, r=0.0022, depth=0.014, closed=True, inward=None, segs=2, lip=0.0, uv=None):
    """Rounded edge and return flange around a boundary loop (surface to the left of travel). Returns rings of (positions, normals, uv)."""
    T = norm(np.roll(P, -1, 0) - np.roll(P, 1, 0)); B = norm(np.cross(T, N)); rings = [(P, N, uv)]; uo = None
    if uv is not None: t2 = norm(np.roll(uv, -1, 0) - np.roll(uv, 1, 0)); s2 = np.sign(area2(uv)) or 1; uo = np.stack([t2[:, 1], -t2[:, 0]], 1) * (1 if s2 > 0 else 1)
    dl = 0.0
    if r > 0:
        for i in range(1, segs + 1):
            a = np.pi / 2 * i / segs; q = P + B * (r * np.sin(a)) - N * (r * (1 - np.cos(a))); dl = r * a; rings.append((q, N * np.cos(a) + B * np.sin(a), None if uv is None else uv + uo * dl))
    if depth > 0:
        q0 = rings[-1][0]; d = -N if inward is None else norm(np.broadcast_to(inward, N.shape)); rings.append((q0 + d * depth, B, None if uv is None else uv + uo * (dl + min(depth, 0.006))))
        if lip > 0: rings.append((rings[-1][0].copy(), d, rings[-1][2])); rings.append((rings[-1][0] - B * lip, d, None if uv is None else uv + uo * (dl + min(depth, 0.006) + 0.002)))
    return rings
def rings_mesh(rings, closed=True, mat=0, ch=-1, skip=None):
    n = len(rings[0][0]); V, NN, U, F = [], [], [], []; k = 0
    for i, (p, nn, u) in enumerate(rings): V.append(p); NN.append(nn); U.append(np.full((n, 2), np.nan) if u is None else u)
    for r in range(len(rings) - 1):
        if skip and r in skip: continue
        i = np.arange(n if closed else n - 1); j = (i + 1) % n; a, b = r * n, (r + 1) * n
        F += [np.stack([a + i, b + i, b + j], 1), np.stack([a + i, b + j, a + j], 1)]
    return Mesh(np.concatenate(V), np.concatenate(F), np.concatenate(NN), np.concatenate(U), mat, ch)
def panel(patch, outline, holes=(), feats=(), du=0.12, dv=0.05, r=0.0022, depth=0.014, mat='veh_paint', aniso=(1, 1), hole_r=None, hole_depth=None, edge=0.10,
          inward=None, lip=0.0, flip=False, segs=1, gap=0.0025, chart=True, pts=None, edge_mat=None, uvw=None, resamp=True, seam=None):
    """A trimmed sheet: outline and holes in domain space. The sheet is pulled back so the finished hem stands `gap` inside the outline."""
    back = gap + r
    def mk(p, d):
        p = ccw(dedupe(np.asarray(p, float)))
        if seam is not None: mid = .5 * (p + np.roll(p, -1, 0)); q = inset_edges(p, np.where(seam(mid), 0.0, d))
        else: q = inset(p, d)
        return resample(q, edge, True) if resamp else q
    out = mk(outline, back); hr = r if hole_r is None else hole_r; hs = [mk(h, -hr) for h in holes]
    lo, hi = out.min(0), out.max(0); nu, nv = max(2, int(np.ceil((hi[0] - lo[0]) / du))), max(2, int(np.ceil((hi[1] - lo[1]) / dv)))
    gu, gv = np.meshgrid(lo[0] + (np.arange(nu) + .5) / nu * (hi[0] - lo[0]), lo[1] + (np.arange(nv) + .5) / nv * (hi[1] - lo[1]), indexing='ij'); g = np.stack([gu.ravel(), gv.ravel()], 1)
    if pts is not None: g = np.concatenate([g, pts])
    g = g[inpoly(out, g)]
    for h in hs: g = g[~inpoly(h, g)]
    sc = np.array(aniso, float); lines = [out * sc] + [h * sc for h in hs] + [np.asarray(l) * sc for l in feats]; cl = [True] * (1 + len(hs)) + [False] * len(feats)
    if len(g): g = g[polydist(lines, g * sc, cl) > 0.42 * min(du * sc[0], dv * sc[1])]
    uv2, f = tri2d(out, hs, feats, g, aniso); P, N = patch(uv2)
    fn = np.cross(P[f[:, 1]] - P[f[:, 0]], P[f[:, 2]] - P[f[:, 0]]); s = np.einsum('ij,ij->i', fn, N[f].mean(1)); rev = np.sum(s) < 0
    if rev: f = f[:, ::-1]
    U = (metric(patch, lo, hi) if uvw is None else uvw)(uv2); U = U * [-1, 1] if rev else U; ch = new_chart() if chart else -1; base = Mesh(P, f, N, U, mat, ch); parts = [base]
    for l in loops_of(f):
        l = np.array(l); hole = any(polydist([h], uv2[l[:1]], [True])[0] < 1e-6 for h in hs); rr, dd = (hr, depth if hole_depth is None else hole_depth) if hole else (r, depth)
        if rr <= 0 and dd <= 0: continue
        rm = rings_mesh(hem(P[l], N[l], rr, dd, True, inward, segs, lip, U[l]), True, edge_mat or mat, ch)
        if seam is not None and not hole:
            on = seam(uv2[l]); n = len(l); e = on & np.roll(on, -1) & seam(.5 * (uv2[l] + np.roll(uv2[l], -1, 0))); rm = rm.sub(~np.tile(e, len(rm.f) // n))
        parts.append(rm)
    m = join(parts); m = m.flip() if flip else m; return m if chart else Mesh(m.v, m.f, m.n, m.uv, m.m, -1, m.c)

# ---------------------------------------------------------------- solids
def grid(P, closed_u=False, closed_v=False, uv=None, mat=0, flip=False, angle=None):
    """Quad grid from an (nu, nv, 3) array. Winding: u x v points outward."""
    P = np.asarray(P, float); nu, nv = P.shape[:2]
    if closed_u: P = np.concatenate([P, P[:1]], 0)
    if closed_v: P = np.concatenate([P, P[:, :1]], 1)
    a, b = P.shape[:2]
    if uv is None:
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P[:, b // 2], axis=0), axis=1))]); W = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P[a // 2], axis=0), axis=1))])
        uv = np.stack(np.meshgrid(L, W, indexing='ij'), -1)
    i, j = np.meshgrid(np.arange(a - 1), np.arange(b - 1), indexing='ij'); q = (i * b + j).ravel(); f = np.concatenate([np.stack([q, q + b, q + b + 1], 1), np.stack([q, q + b + 1, q + 1], 1)])
    m = Mesh(P.reshape(-1, 3), f[:, ::-1] if flip else f, None, uv.reshape(-1, 2), mat); return autosmooth(m, 180 if angle is None else angle)
def lathe(prof, segs=24, mat=0, angle=30, axis='y', cap0=False, cap1=False, arc=360.0, a0=0.0):
    """Revolve (radius, height) points about an axis. Profile runs so that outside is to the right of travel going up."""
    pr = np.asarray(prof, float); full = arc >= 359.9; k = segs + 1; t = np.radians(a0) + np.linspace(0, np.radians(arc), k)
    P = np.stack([np.outer(np.sin(t), pr[:, 0]), np.tile(pr[:, 1], (k, 1)), np.outer(np.cos(t), pr[:, 0])], -1)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pr, axis=0), axis=1))]); U = np.stack(np.meshgrid(t * max(pr[:, 0].max(), 1e-3), L, indexing='ij'), -1)
    m = grid(P, uv=U, mat=mat, angle=angle); parts = [m]
    for on, i, s in ((cap0, 0, -1), (cap1, -1, 1)):
        if on and pr[i, 0] > 1e-6:
            c = np.stack([pr[i, 0] * np.sin(t[:-1]), np.full(segs, pr[i, 1]), pr[i, 0] * np.cos(t[:-1])], 1); f = np.array([(0, j, j + 1) for j in range(1, segs - 1)]); f = f if s > 0 else f[:, ::-1]
            parts.append(Mesh(c, f, np.tile([0, s, 0], (segs, 1)), c[:, [0, 2]], mat))
    m = join(parts)
    return m if axis == 'y' else (m.rot('z', -90) if axis == 'x' else m.rot('x', 90))
def frames(path, up=(0, 1, 0), closed=False):
    """Tangent, side and up vectors along a path by parallel transport."""
    p = np.asarray(path, float); T = norm((np.roll(p, -1, 0) - np.roll(p, 1, 0)) if closed else np.gradient(p, axis=0)); u = np.asarray(up, float); u = u - T[0] * (u @ T[0])
    if np.linalg.norm(u) < 1e-3: u = np.cross(T[0], [1, 0.3, 0.2])
    u = norm(u); U = [u]
    for i in range(1, len(p)):
        a, b = T[i - 1], T[i]; ax = np.cross(a, b); s = np.linalg.norm(ax)
        if s > 1e-9: u = rotm(ax / s, np.degrees(np.arctan2(s, a @ b))) @ u
        u = norm(u - b * (u @ b)); U.append(u)
    U = np.array(U); return T, np.cross(U, T), U
def sweep(path, sect, up=(0, 1, 0), closed=False, csect=True, mat=0, angle=40, scale=None, caps=True, fixed_up=False):
    """Sweep a 2D section (side, up) along a path. Section counter-clockwise when looking against the direction of travel."""
    p = np.asarray(path, float); s = np.asarray(sect, float); T, S, U = frames(p, up, closed)
    if fixed_up: U = norm(np.asarray(up, float) - T * (T @ np.asarray(up, float))[:, None]); S = np.cross(U, T)
    if closed and not fixed_up:                      # spread the closing twist
        T2, S2, U2 = frames(np.vstack([p, p[:1]]), up, False); tw = np.arctan2(U2[-1] @ S[0], U2[-1] @ U[0]); a = -tw * np.arange(len(p)) / len(p); c, d = np.cos(a)[:, None], np.sin(a)[:, None]; U, S = U * c + S * d, S * c - U * d
    k = np.ones(len(p)) if scale is None else np.asarray(scale, float); k = k if k.ndim == 2 else np.stack([k, k], 1)
    P = p[:, None] + S[:, None] * (s[None, :, :1] * k[:, None, :1]) + U[:, None] * (s[None, :, 1:] * k[:, None, 1:])
    m = grid(P, closed_u=closed, closed_v=csect, mat=mat, angle=angle)
    if caps and csect and not closed and len(s) > 2:
        v2, f = tri2d(ccw(s)); mm = [m]
        for i, sg in ((0, -1), (-1, 1)):
            q = p[i] + np.outer(v2[:, 0] * k[i, 0], S[i]) + np.outer(v2[:, 1] * k[i, 1], U[i]); n = T[i] * sg; fn = np.cross(q[f[0, 1]] - q[f[0, 0]], q[f[0, 2]] - q[f[0, 0]]); mm.append(Mesh(q, f if fn @ n > 0 else f[:, ::-1], np.tile(n, (len(q), 1)), v2, mat))
        m = join(mm)
    return m
def tube(path, r, segs=8, mat=0, closed=False, caps=True, up=(0, 1, 0)):
    p = np.asarray(path, float); rr = None if np.isscalar(r) else np.asarray(r, float); return sweep(p, circle(1.0 if rr is not None else r, segs), up, closed, True, mat, 60, rr, caps)
def rbox(w, h, d, r=0.003, mat=0, c=(0, 0, 0)):
    """Box with one smooth-shaded chamfer: 44 triangles, reads as a rounded edge."""
    H = np.array([w, h, d], float) / 2; r = min(r, H.min() * 0.95); V, N, idx = [], [], {}
    for ax in range(3):
        for s in (-1, 1):
            for a in (-1, 1):
                for b in (-1, 1):
                    p = np.zeros(3); o1, o2 = (ax + 1) % 3, (ax + 2) % 3; p[ax] = s * H[ax]; p[o1] = a * (H[o1] - r); p[o2] = b * (H[o2] - r); sg = [0, 0, 0]; sg[ax], sg[o1], sg[o2] = s, a, b; idx[(ax, tuple(sg))] = len(V); V.append(p); n = np.zeros(3); n[ax] = s; N.append(n)
    F = []
    def q(a, b, c_, d_, n):
        pa, pb, pc = V[a], V[b], V[c_]; t = np.cross(pb - pa, pc - pa) @ n > 0; F.extend([(a, b, c_), (a, c_, d_)] if t else [(a, c_, b), (a, d_, c_)])
    for ax in range(3):
        o1, o2 = (ax + 1) % 3, (ax + 2) % 3
        for s in (-1, 1):
            k = lambda a, b: idx[(ax, tuple(int(x) for x in (s if i == ax else (a if i == o1 else b) for i in range(3))))]; n = np.zeros(3); n[ax] = s; q(k(-1, -1), k(1, -1), k(1, 1), k(-1, 1), n)
        for s in (-1, 1):
            for t in (-1, 1):                      # edges parallel to o2 between faces ax and o1
                sg = lambda e: tuple(int(s if i == ax else (t if i == o1 else e)) for i in range(3)); n = np.zeros(3); n[ax] = s; n[o1] = t; q(idx[(ax, sg(-1))], idx[(ax, sg(1))], idx[(o1, sg(1))], idx[(o1, sg(-1))], n)
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                g = (sx, sy, sz); a, b, c_ = idx[(0, g)], idx[(1, g)], idx[(2, g)]; t = np.cross(V[b] - V[a], V[c_] - V[a]) @ np.array(g) > 0; F.append((a, b, c_) if t else (a, c_, b))
    return Mesh(np.array(V) + np.asarray(c, float), F, N, None, mat)
def sbox(w, h, d, mat=0, c=(0, 0, 0), skip=()):
    """Plain twelve-triangle box for small parts; skip drops hidden faces, e.g. ('-y',)."""
    H = np.array([w, h, d], float) / 2; V, N, F = [], [], []
    for ax in range(3):
        for s in (-1, 1):
            if ('-' if s < 0 else '+') + 'xyz'[ax] in skip: continue
            o1, o2 = (ax + 1) % 3, (ax + 2) % 3; b = len(V)
            for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1)): p = np.zeros(3); p[ax], p[o1], p[o2] = s * H[ax], i * H[o1], j * H[o2]; n = np.zeros(3); n[ax] = s; V.append(p); N.append(n)
            F += [(b, b + 1, b + 2), (b, b + 2, b + 3)] if s > 0 else [(b, b + 2, b + 1), (b, b + 3, b + 2)]
    return Mesh(np.array(V) + np.asarray(c, float), F, N, None, mat)
def extrude(outline, depth, r=0.0015, holes=(), mat=0, back=True, side_mat=None, segs=1, angle=40):
    """Plate in the XY plane, front face at z = +depth/2 with a chamfered, smooth-shaded rim."""
    out = ccw(dedupe(np.asarray(outline, float))); hs = [ccw(dedupe(np.asarray(h, float))) for h in holes]; h2 = depth / 2; parts = []
    def cap(z, s):
        v, f = tri2d(inset(out, r), [inset(h, -r) for h in hs]); p = np.column_stack([v, np.full(len(v), z)]); parts.append(Mesh(p, f if s > 0 else f[:, ::-1], np.tile([0, 0, s], (len(v), 1)), v, mat))
    cap(h2, 1)
    if back: cap(-h2, -1)
    sm = mat if side_mat is None else side_mat
    for l, sg in [(out, 1)] + [(h, -1) for h in hs]:
        l0 = inset(l, r * sg); T = norm(np.roll(l, -1, 0) - np.roll(l, 1, 0)); n2 = np.stack([T[:, 1], -T[:, 0]], 1) * sg
        # Split normals at sharp corners by building the wall per segment.
        n = len(l); j = (np.arange(n) + 1) % n; en = norm(np.stack([(l[j] - l)[:, 1], -(l[j] - l)[:, 0]], 1)) * sg; cosang = np.einsum('ij,ij->i', en, np.roll(en, 1, 0)); soft = cosang > np.cos(np.radians(angle))
        na = np.where(soft[:, None], n2, en); nb = np.where(soft[j][:, None], n2[j], en); z3 = np.zeros(n)
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(l[j] - l, axis=1))])
        def row(p, z, nn, w): return np.column_stack([p, np.full(n, z)]), np.column_stack([nn * np.sqrt(max(1 - w * w, 0)), np.full(n, w)])
        rows = [(l0, h2, 1.0), (l, h2 - r, 0.0), (l, -h2 + r if back else -h2, 0.0)] + ([(l0, -h2, -1.0)] if back else [])
        V, N, U = [], [], []
        for p, z, w in rows:
            for q, nn, uu in ((p, na, L[:-1]), (p[j], nb, L[1:])): a, b = row(q, z, nn, w); V.append(a); N.append(b); U.append(np.stack([uu, np.full(n, z)], 1))
        F = []
        for k in range(len(rows) - 1):
            a0, a1, b0, b1 = (2 * k) * n + np.arange(n), (2 * k + 1) * n + np.arange(n), (2 * k + 2) * n + np.arange(n), (2 * k + 3) * n + np.arange(n); t = [np.stack([a0, b0, b1], 1), np.stack([a0, b1, a1], 1)]; F += t if sg > 0 else [x[:, ::-1] for x in t]
        parts.append(Mesh(np.concatenate(V), np.concatenate(F), np.concatenate(N), np.concatenate(U), sm))
    return join(parts)
def cyl(r, h, segs=16, mat=0, axis='y', bev=0.0, r2=None, cap0=True, cap1=True, c=(0, 0, 0)):
    r2 = r if r2 is None else r2; pr = [(r, -h / 2), (r2, h / 2)] if bev <= 0 else [(r - bev, -h / 2), (r, -h / 2 + bev), (r2, h / 2 - bev), (r2 - bev, h / 2)]
    return lathe(pr, segs, mat, 50 if bev > 0 else 30, axis, cap0, cap1).move(*c)
def sphere(r, segs=12, rings=8, mat=0, c=(0, 0, 0), squash=(1, 1, 1)):
    a = np.linspace(-np.pi / 2, np.pi / 2, rings + 1); m = lathe(np.stack([r * np.cos(a), r * np.sin(a)], 1), segs, mat, 180); return m.scale(*squash).move(*c)
def subd(V, F, levels=2, crease=None, mat=0, uv=None):
    """Catmull-Clark through Blender. crease: {(a, b): 0..1}."""
    import bpy
    me = bpy.data.meshes.new('t'); me.from_pydata([tuple(map(float, v)) for v in V], [], [tuple(int(i) for i in f) for f in F]); me.update(); ob = bpy.data.objects.new('t', me); bpy.context.scene.collection.objects.link(ob)
    if crease:
        at = me.attributes.new('crease_edge', 'FLOAT', 'EDGE'); lut = {tuple(sorted(e.vertices)): e.index for e in me.edges}
        for k, w in crease.items():
            i = lut.get(tuple(sorted(k)))
            if i is not None: at.data[i].value = w
    md = ob.modifiers.new('s', 'SUBSURF'); md.levels = levels; md.render_levels = levels; md.use_limit_surface = True
    dg = bpy.context.evaluated_depsgraph_get(); ev = ob.evaluated_get(dg); m2 = ev.to_mesh(); m2.calc_loop_triangles(); n = len(m2.vertices); v = np.empty(n * 3); m2.vertices.foreach_get('co', v); t = np.empty(len(m2.loop_triangles) * 3, int); m2.loop_triangles.foreach_get('vertices', t)
    ev.to_mesh_clear(); bpy.data.objects.remove(ob); bpy.data.meshes.remove(me); return Mesh(v.reshape(-1, 3), t.reshape(-1, 3), None, None, mat)

# ---------------------------------------------------------------- scene nodes
class Node:
    def __init__(s, name, pivot=(0, 0, 0), parent=None, mesh=None, extras=None, rot=None):
        s.name, s.pivot, s.parent, s.mesh, s.extras, s.rot = name, np.asarray(pivot, float), parent, mesh, extras or {}, rot
class Scene:
    """Nodes with world-space pivots and world-space meshes; export converts to local space."""
    def __init__(s): s.nodes = {}
    def add(s, name, mesh=None, pivot=(0, 0, 0), parent=None, extras=None, rot=None):
        if name in s.nodes:
            if mesh is not None: s.nodes[name].mesh = mesh if s.nodes[name].mesh is None else join([s.nodes[name].mesh, mesh])
            return s.nodes[name]
        s.nodes[name] = Node(name, pivot, parent, mesh, extras, rot); return s.nodes[name]
    def update(s, o):
        for k, n in o.nodes.items(): s.nodes[k] = n
    def tris(s): return sum(n.mesh.tris for n in s.nodes.values() if n.mesh is not None)

# ---------------------------------------------------------------- invertible projections
class PlaneRays:
    """Parallel rays against a plane: domain (u, v) = coordinates along U and V, travelling along -N."""
    def __init__(s, o, U, V, reach=1.5): s.o, s.U, s.V = np.asarray(o, float), norm(U), norm(V); s.N = np.cross(s.U, s.V); s.reach = reach
    def __call__(s, uv): d = np.tile(s.N, (len(uv), 1)); return s.o + uv[:, :1] * s.U + uv[:, 1:] * s.V + d * s.reach, -d
    def inv(s, P): q = np.asarray(P, float) - s.o; return np.stack([q @ s.U, q @ s.V], 1)
class WrapRays:
    """Follows a side, optionally rounds a corner, and rolls over the top.

    u is z along the side up to zc, then continues around a vertical axis at (xc, zc) with radius ru per radian (corner = +1 front, -1 rear).
    v is height up to v0, then elevation over the horizontal with radius rv per radian. Side views map straight onto (u, v) below v0."""
    def __init__(s, xc, zc, v0, ru=0.25, rv=0.25, corner=1, reach=1.6): s.xc, s.zc, s.v0, s.ru, s.rv, s.k, s.reach = xc, zc, v0, ru, rv, corner, reach
    def __call__(s, uv):
        u, v = uv[:, 0], uv[:, 1]; e = np.maximum((u - s.zc) * s.k, 0); th = e / s.ru; z = np.where((u - s.zc) * s.k > 0, s.zc, u); ph = np.maximum(v - s.v0, 0) / s.rv
        d = np.stack([np.cos(th) * np.cos(ph), np.sin(ph), s.k * np.sin(th) * np.cos(ph)], 1); o = np.stack([np.full(len(u), s.xc), np.minimum(v, s.v0), z], 1); return o + d * s.reach, -d
    def inv(s, P):
        P = np.asarray(P, float); zz = np.where((P[:, 2] - s.zc) * s.k > 0, s.zc, P[:, 2]); dx, dz = P[:, 0] - s.xc, (P[:, 2] - zz) * s.k; th = np.arctan2(dz, dx); u = np.where((P[:, 2] - s.zc) * s.k > 0, s.zc + s.k * th * s.ru, P[:, 2])
        dy = P[:, 1] - s.v0; ph = np.arctan2(dy, np.hypot(dx, dz)); return np.stack([u, np.where(dy > 0, s.v0 + ph * s.rv, P[:, 1])], 1)
class PillowRays:
    """Looks down on a rectangle and rolls over its edges: domain (x, z) with the excess beyond the core turned into tilt."""
    def __init__(s, hx, z0, z1, y0, r=0.25, reach=1.2): s.hx, s.z0, s.z1, s.y0, s.r, s.reach = hx, z0, z1, y0, r, reach
    def __call__(s, uv):
        cx = np.clip(uv[:, 0], -s.hx, s.hx); cz = np.clip(uv[:, 1], s.z0, s.z1); ex, ez = uv[:, 0] - cx, uv[:, 1] - cz; e = np.hypot(ex, ez); ph = e / s.r; k = np.where(e > 1e-9, 1 / np.maximum(e, 1e-9), 0)
        d = np.stack([ex * k * np.sin(ph), np.cos(ph), ez * k * np.sin(ph)], 1); return np.stack([cx, np.full(len(cx), s.y0), cz], 1) + d * s.reach, -d
    def inv(s, P):
        P = np.asarray(P, float); cx = np.clip(P[:, 0], -s.hx, s.hx); cz = np.clip(P[:, 2], s.z0, s.z1); ex, ez = P[:, 0] - cx, P[:, 2] - cz; h = np.hypot(ex, ez); ph = np.arctan2(h, P[:, 1] - s.y0); k = np.where(h > 1e-9, 1 / np.maximum(h, 1e-9), 0); return np.stack([cx + ex * k * ph * s.r, cz + ez * k * ph * s.r], 1)

def band(patch, poly, prof, mat=0, closed=True, angle=35, off0=0.0, flip=False, uvscale=1.0, dirv=None):
    """Sweep a profile along an outline lying on a surface. prof: (inset, depth) pairs; depth is measured into the surface along its normal,
    or along dirv when given. The same outline points are used for every ring, so strips stay regular."""
    poly = np.asarray(poly, float); rows = []
    P0, N0 = patch(poly)
    for i, d in prof:
        q = inset(poly, i, closed) if i else poly; P, N = patch(q); rows.append(P - N * d if dirv is None else P + np.asarray(dirv, float) * d)
    P = np.stack(rows, 1); per = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P[:, 0], axis=0), axis=1))]); wid = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P[0], axis=0), axis=1))]); n = len(poly) + (1 if closed else 0)
    if closed: per = np.append(per, per[-1] + np.linalg.norm(P[0, 0] - P[-1, 0]))
    uv = np.stack(np.meshgrid(per, wid, indexing='ij'), -1) * uvscale; m = grid(P, closed_u=closed, uv=uv, mat=mat, angle=angle)
    # Orient: a profile that starts at the outer edge and goes inward should face the viewer of the patch or the opening.
    return m.flip() if flip else m
def edge_at(patch, us, g, v0, v1, n=40):
    """v for each u where g(P) crosses zero on the patch."""
    us = np.asarray(us, float); vs = np.linspace(v0, v1, n); G = np.stack([g(patch(np.stack([us, np.full(len(us), v)], 1))[0]) for v in vs]); out = np.full(len(us), np.nan)
    for i in range(n - 1):
        a, b = G[i], G[i + 1]; h = np.isnan(out) & (np.sign(a) != np.sign(b)); lo, hi = np.full(len(us), vs[i]), np.full(len(us), vs[i + 1])
        if h.any():
            for _ in range(24): m = .5 * (lo + hi); s = np.sign(g(patch(np.stack([us, m], 1))[0])) == np.sign(a); lo = np.where(s, m, lo); hi = np.where(s, hi, m)
            out[h] = (.5 * (lo + hi))[h]
    return out
class NoseRays:
    """Across the front (k = 1) or rear (k = -1) of a vehicle and round both corners: domain (w, y), w measured from the centre plane."""
    def __init__(s, xc, zc, ru, k=1, reach=1.6): s.xc, s.zc, s.ru, s.k, s.reach = xc, zc, ru, k, reach
    def __call__(s, uv):
        w = uv[:, 0]; a = np.abs(w); sg = np.where(w < 0, -1.0, 1.0); th = np.clip((a - s.xc) / s.ru, 0, np.pi / 2); ex = np.maximum(a - s.xc - s.ru * np.pi / 2, 0)
        o = np.stack([sg * np.minimum(a, s.xc), uv[:, 1], s.zc - s.k * ex], 1); d = np.stack([sg * np.sin(th), 0 * th, s.k * np.cos(th)], 1); return o + d * s.reach, -d
    def inv(s, P):
        P = np.asarray(P, float); a = np.abs(P[:, 0]); sg = np.where(P[:, 0] < 0, -1.0, 1.0); dz = (P[:, 2] - s.zc) * s.k; th = np.arctan2(a - s.xc, np.maximum(dz, 1e-9)); w = np.where(a <= s.xc, a, np.where(dz > 0, s.xc + s.ru * th, s.xc + s.ru * np.pi / 2 - dz)); return np.stack([sg * w, P[:, 1]], 1)
class AxisRays:
    """Around an inclined member: domain (t, a) with t along the axis from A to B and a = angle * r from e1 toward e2."""
    def __init__(s, A, B, e1, r=0.13, reach=0.6): s.A = np.asarray(A, float); s.T = norm(np.asarray(B, float) - s.A); e1 = np.asarray(e1, float); s.e1 = norm(e1 - s.T * (e1 @ s.T)); s.e2 = np.cross(s.T, s.e1); s.r, s.reach = r, reach
    def __call__(s, uv): a = uv[:, 1:] / s.r; d = np.cos(a) * s.e1 + np.sin(a) * s.e2; return s.A + uv[:, :1] * s.T + d * s.reach, -d
    def inv(s, P): q = np.asarray(P, float) - s.A; return np.stack([q @ s.T, np.arctan2(q @ s.e2, q @ s.e1) * s.r], 1)
class Displace:
    """Another patch pushed along its normal by f(uv); normals from differences."""
    def __init__(s, base, f, h=3e-4): s.b, s.f, s.h = base, f, h
    def pos(s, uv): P, N = s.b(uv); return P + N * np.asarray(s.f(uv))[:, None], N
    def __call__(s, uv):
        uv = np.asarray(uv, float); P, N0 = s.pos(uv); h = s.h; du = s.pos(uv + [h, 0])[0] - s.pos(uv - [h, 0])[0]; dv = s.pos(uv + [0, h])[0] - s.pos(uv - [0, h])[0]; N = norm(np.cross(du, dv)); return P, N * np.where(np.einsum('ij,ij->i', N, N0) < 0, -1, 1)[:, None]
    def offset(s, d): return Displace(s.b, lambda uv: np.asarray(s.f(uv)) + d, s.h)
CHART_ZONE = {}
def zone(m, z):
    """Forces a paint colour ('bone' or 'red') on a part's charts instead of the split by height."""
    for c in np.unique(m.ch[m.ch >= 0]): CHART_ZONE[int(c)] = z
    return m
def rectuv(m, U, V, o=(0, 0, 0), size=(1, 1), flipu=False):
    """Planar 0..1 uv over a rectangle: for plates, screens and decals."""
    r = m.copy(); q = r.v - np.asarray(o, float); r.uv = np.stack([q @ np.asarray(U, float) / size[0] + .5, q @ np.asarray(V, float) / size[1] + .5], 1); return r
