"""Geometry kit for the farm props.

Axes are those of the file: +X is the model's LEFT, +Y up, +Z front, metres. The game mirrors X while loading. UVs are metres with v up; tiled
materials turn them into repeats, atlas materials get packed by bake.py. Each builder runs once per level of detail: S(n) thins out segments
and D(k) says whether a detail is still drawn. Copying a mesh keeps its atlas charts, so copies share paint; fresh() gives a copy its own.
The mesh and normal routines follow tools/assetpipe/vehicles/kit.py."""
import numpy as np

# ---------------------------------------------------------------- state
class _State: lod = 0; mat = 'painted_metal_worn'; rec = 'enamel'; chart = 0; dens = 1.0; far = None
cur = _State()
MATS, RECS, CHART = [], [], {}            # CHART[id] = density weight
def _id(reg, name):
    if name not in reg: reg.append(name)
    return reg.index(name)
class use:
    """with use('atlas', 'red'): sets the material slot and the paint recipe for new parts. dens scales their share of the atlas."""
    def __init__(s, mat=None, rec=None, dens=None): s.new = (mat, rec, dens)
    def __enter__(s): s.old = (cur.mat, cur.rec, cur.dens); cur.mat, cur.rec, cur.dens = (n if n is not None else o for n, o in zip(s.new, s.old)); cur.dens = s.old[2] if s.new[2] is None or cur.lod > 1 else s.new[2]; return s
    def __exit__(s, *a): cur.mat, cur.rec, cur.dens = s.old
KEEP = ('farm_glass', 'farm_lamp', 'farm_tank_water', 'farm_litter', 'glass_dirty', 'wood_splinters')
def slot(mat, rec):
    """From LOD2 on, tiled materials move into the model's atlas, so that far props draw with one material."""
    return (cur.far, 'tile:' + mat) if cur.lod >= 2 and cur.far and not is_atlas(mat) and mat not in KEEP else (mat, rec)
def new_chart(): cur.chart += 1; CHART[cur.chart] = cur.dens; return cur.chart
def S(n, lo=3): return int(n) if cur.lod == 0 else max(lo, int(round(n * (0.56, 0.34, 0.25)[min(cur.lod, 3) - 1])))
def D(k=0): return cur.lod <= k
def norm(a, eps=1e-12): a = np.asarray(a, float); return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), eps)
def A(*p): return np.array(p, float)
def lerp(a, b, t): return np.asarray(a, float) + (np.asarray(b, float) - np.asarray(a, float)) * t
def sstep(a, b, x): t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def rng(*seed):
    import zlib; return np.random.default_rng(zlib.crc32('/'.join(map(str, seed)).encode()))
def rotm(axis, deg):
    a = {'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}.get(axis, axis) if isinstance(axis, str) else axis
    a = norm(a); t = np.radians(deg); K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]]); return np.eye(3) + np.sin(t) * K + (1 - np.cos(t)) * K @ K

# ---------------------------------------------------------------- noise in space, for bent, dented and hand-made things
def _h(i, j, k, s): n = (i * 374761393 + j * 668265263 + k * 1274126177 + s * 974634777) & 0xffffffff; n = ((n ^ (n >> 13)) * 1103515245) & 0xffffffff; return ((n ^ (n >> 16)) & 0xffff) / 32767.5 - 1.0
def noise3(p, seed=0):
    p = np.asarray(p, float); i = np.floor(p).astype(np.int64); f = p - i; u = f * f * f * (f * (f * 6 - 15) + 10); r = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1): r = r + _h(i[..., 0] + a, i[..., 1] + b, i[..., 2] + c, seed) * (u[..., 0] if a else 1 - u[..., 0]) * (u[..., 1] if b else 1 - u[..., 1]) * (u[..., 2] if c else 1 - u[..., 2])
    return r
def fbm3(p, seed=0, octaves=3): p = np.asarray(p, float); return sum(noise3(p * 2 ** o, seed + o * 17) * 0.5 ** o for o in range(octaves))

# ---------------------------------------------------------------- mesh
class Mesh:
    """Triangles with normal, uv, material slot, paint recipe and chart per face, and per vertex w: how much it flutters (vertex colour A), g: extra dirt."""
    def __init__(s, v=None, f=None, n=None, uv=None, ch=None, mat=None, rec=None):
        s.v = np.zeros((0, 3)) if v is None else np.asarray(v, float).reshape(-1, 3); s.f = np.zeros((0, 3), int) if f is None else np.asarray(f, int).reshape(-1, 3); k = len(s.v)
        s.n = np.zeros((k, 3)) if n is None else np.asarray(n, float).reshape(-1, 3); s.uv = np.full((k, 2), np.nan) if uv is None else np.asarray(uv, float).reshape(-1, 2); s.w = np.zeros(k); s.g = np.zeros(k)
        q = len(s.f); a, b = slot(mat or cur.mat, rec or cur.rec); s.m = np.full(q, _id(MATS, a), int); s.r = np.full(q, _id(RECS, b), int); s.ch = np.zeros(q, int) - 1 if ch is None else np.broadcast_to(np.asarray(ch, int), q).copy()
    @property
    def tris(s): return len(s.f)
    def copy(s):
        r = Mesh.__new__(Mesh)
        for k in ('v', 'f', 'n', 'uv', 'w', 'g', 'm', 'r', 'ch'): setattr(r, k, getattr(s, k).copy())
        return r
    def __add__(s, o): return join([s, o])
    def move(s, x=0, y=0, z=0): r = s.copy(); r.v = r.v + (np.asarray(x, float) if np.ndim(x) else np.array([x, y, z], float)); return r
    def scale(s, x, y=None, z=None):
        y = x if y is None else y; z = x if z is None else z; r = s.copy(); r.v = r.v * [x, y, z]; r.n = norm(r.n / [x, y, z])
        if x * y * z < 0: r.f = r.f[:, ::-1]
        return r
    def rot(s, axis, deg, about=(0, 0, 0)): R = rotm(axis, deg); a = np.asarray(about, float); r = s.copy(); r.v = (r.v - a) @ R.T + a; r.n = r.n @ R.T; return r
    def basis(s, X, Y, Z, o=(0, 0, 0)):
        R = np.array([X, Y, Z], float).T; r = s.copy(); r.v = r.v @ R.T + np.asarray(o, float); r.n = norm(r.n @ np.linalg.inv(R))
        if np.linalg.det(R) < 0: r.f = r.f[:, ::-1]
        return r
    def place(s, a, b, up=(0, 1, 0)):
        """Moves a part built along +Y from the origin so that it starts at a and points to b."""
        a, b = np.asarray(a, float), np.asarray(b, float); Y = norm(b - a); u = np.asarray(up, float); X = np.cross(Y, u)
        if np.linalg.norm(X) < 1e-4: X = np.cross(Y, (0.0, 0, 1) if abs(Y[2]) < .9 else (1.0, 0, 0))
        X = norm(X); return s.basis(X, Y, np.cross(X, Y), a)
    def mirror(s, axis=0): k = [1, 1, 1]; k[axis] = -1; return s.scale(*k)
    def flip(s): r = s.copy(); r.f = r.f[:, ::-1]; r.n = -r.n; return r
    def fresh(s):
        """Own atlas charts for this copy."""
        r = s.copy()
        for c in np.unique(r.ch[r.ch >= 0]): cur.chart += 1; CHART[cur.chart] = CHART.get(int(c), 1.0); r.ch[s.ch == c] = cur.chart
        return r
    def paint(s, mat=None, rec=None, where=None):
        r = s.copy(); k = slice(None) if where is None else where
        if mat is not None: a, b = slot(mat, rec or cur.rec); r.m[k] = _id(MATS, a); r.r[k] = _id(RECS, b)
        elif rec is not None: r.r[k] = _id(RECS, rec)
        return r
    def weight(s, fn): r = s.copy(); r.w = np.clip(np.broadcast_to(fn(r.v) if callable(fn) else fn, len(r.v)), 0, 1).astype(float); return r
    def dirt(s, fn): r = s.copy(); r.g = np.broadcast_to(fn(r.v) if callable(fn) else fn, len(r.v)).astype(float); return r
    def uvs(s, fn): r = s.copy(); r.uv = fn(r.uv); return r
    def swap(s): return s.uvs(lambda q: q[:, ::-1])
    def bend(s, fn, angle=None):
        """Moves every vertex by fn(points) -> new points and shades it again."""
        r = s.copy(); r.v = np.asarray(fn(r.v), float); return shade(r, 40 if angle is None else angle)
    def sub(s, mask):
        f = s.f[mask]; u = np.unique(f); re = np.full(len(s.v), -1); re[u] = np.arange(len(u)); r = s.copy(); r.f = re[f]
        for k in ('m', 'r', 'ch'): setattr(r, k, getattr(s, k)[mask])
        for k in ('v', 'n', 'uv', 'w', 'g'): setattr(r, k, getattr(s, k)[u])
        return r
    def cent(s): return s.v[s.f].mean(1)
    def fnorm(s): a = s.v[s.f]; return np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])
    def size(s): return s.v.min(0), s.v.max(0)

def join(ms):
    ms = [m for m in ms if m is not None and len(m.f)]
    if not ms: return Mesh()
    off = np.cumsum([0] + [len(m.v) for m in ms]); r = Mesh.__new__(Mesh); r.f = np.concatenate([m.f + o for m, o in zip(ms, off)])
    for k in ('v', 'n', 'uv', 'w', 'g', 'm', 'r', 'ch'): setattr(r, k, np.concatenate([getattr(m, k) for m in ms]))
    return r

def shade(m, angle=38.0):
    """Area-weighted normals, split where the crease is sharper than angle, so flats stay flat beside small bevels."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    if not len(m.f): return m
    fn = m.fnorm(); ar = np.linalg.norm(fn, axis=1); keep = ar > 1e-11
    if not keep.all(): m = m.sub(keep); fn = fn[keep]; ar = ar[keep]
    if not len(m.f): return m
    fn = fn / ar[:, None]; _, pid = np.unique(np.round(m.v / 2e-6).astype(np.int64), axis=0, return_inverse=True); pid = pid.reshape(-1); pf = pid[m.f]; M = len(pf)
    a = pf[:, [0, 1, 2]].ravel(); b = pf[:, [1, 2, 0]].ravel(); fi = np.repeat(np.arange(M), 3); ka = np.tile([0, 1, 2], M); kb = np.tile([1, 2, 0], M)
    lo = np.minimum(a, b); hi = np.maximum(a, b); key = lo * (pid.max() + 1) + hi; o = np.argsort(key, kind='stable'); ks = key[o]; same = ks[1:] == ks[:-1]; i, j = o[:-1][same], o[1:][same]
    ok = np.einsum('ij,ij->i', fn[fi[i]], fn[fi[j]]) > np.cos(np.radians(angle)); i, j = i[ok], j[ok]; cor = lambda e, vert: fi[e] * 3 + np.where(a[e] == vert, ka[e], kb[e])
    r = np.concatenate([cor(i, q[i]) for q in (lo, hi)]); c = np.concatenate([cor(j, q[j]) for q in (lo, hi)])
    _, comp = connected_components(coo_matrix((np.ones(len(r)), (r, c)), shape=(3 * M, 3 * M)), directed=False)
    P = m.v[m.f]; e1 = norm(P[:, [1, 2, 0]] - P); e2 = norm(P[:, [2, 0, 1]] - P); w = np.arccos(np.clip(np.einsum('ijk,ijk->ij', e1, e2), -1, 1)).ravel() * np.repeat(ar, 3)
    N = np.zeros((comp.max() + 1, 3)); np.add.at(N, comp, np.repeat(fn, 3, 0) * w[:, None]); N = norm(N); vi = m.f.ravel(); k2 = vi.astype(np.int64) * (comp.max() + 1) + comp
    _, first, inv = np.unique(k2, return_index=True, return_inverse=True); q = m.copy(); q.f = inv.reshape(-1, 3); s = vi[first]; q.v, q.uv, q.w, q.g = m.v[s], m.uv[s], m.w[s], m.g[s]; q.n = N[comp[first]]; return q

# ---------------------------------------------------------------- 2D outlines
def rounded(pts, closed=True, step=30.0, rmin=0.0):
    """Polyline from (x, y[, r]) corners with fillets of radius r."""
    pts = [tuple(p) + ((0.0,) if len(p) == 2 else ()) for p in pts]; n = len(pts); out = []; step = step * (1, 1.8, 3, 4)[min(cur.lod, 3)]
    for i, (x, y, r) in enumerate(pts):
        p = np.array([x, y]); r = max(r, rmin)
        if (not closed and i in (0, n - 1)) or r <= 0: out.append(p); continue
        a = np.array(pts[(i - 1) % n][:2]) - p; b = np.array(pts[(i + 1) % n][:2]) - p; la, lb = np.linalg.norm(a), np.linalg.norm(b); a /= la; b /= lb; th = np.arccos(np.clip(a @ b, -1, 1))
        if np.pi - th < 1e-3: out.append(p); continue
        t = min(r / np.tan(th / 2), 0.499 * la, 0.499 * lb); r = t * np.tan(th / 2); c = p + norm(a + b) * (r / np.sin(th / 2)); s = p + a * t - c; k = max(1, int(np.ceil(np.degrees(np.pi - th) / step))); sg = -np.sign(a[0] * b[1] - a[1] * b[0])
        for j in range(k + 1): w = sg * (np.pi - th) * j / k; cs, sn = np.cos(w), np.sin(w); out.append(c + [s[0] * cs - s[1] * sn, s[0] * sn + s[1] * cs])
    return np.array(out)
def area2(p): x, y = p[:, 0], p[:, 1]; return 0.5 * np.sum(x * np.roll(y, -1) - y * np.roll(x, -1))
def ccw(p): p = np.asarray(p, float); return p if area2(p) > 0 else p[::-1]
def circle(r, n, c=(0, 0), a0=0.0): t = np.radians(a0) + np.arange(n) * 2 * np.pi / n; return np.stack([c[0] + r * np.cos(t), c[1] + r * np.sin(t)], 1)
def rrect(w, h, r, c=(0, 0), step=30.0): w /= 2; h /= 2; return rounded([(c[0] - w, c[1] - h, r), (c[0] + w, c[1] - h, r), (c[0] + w, c[1] + h, r), (c[0] - w, c[1] + h, r)], True, step)
def inset(p, d):
    """Offset inward for a counter-clockwise loop, mitred."""
    p = np.asarray(p, float); a, b = np.roll(p, 1, 0), np.roll(p, -1, 0); e1, e2 = norm(p - a), norm(b - p); n1 = np.stack([-e1[:, 1], e1[:, 0]], 1); n2 = np.stack([-e2[:, 1], e2[:, 0]], 1); m = norm(n1 + n2); return p + m * (d / np.maximum(np.einsum('ij,ij->i', m, n1), 0.4))[:, None]
def inpoly(poly, pts):
    x, y = pts[:, 0], pts[:, 1]; r = np.zeros(len(pts), bool)
    for (x0, y0), (x1, y1) in zip(poly, np.roll(poly, -1, 0)): r ^= ((y0 > y) != (y1 > y)) & (x < (x1 - x0) * (y - y0) / (y1 - y0 if y1 != y0 else 1e-30) + x0)
    return r
def tri2d(outline, holes=(), pts=None):
    """Triangles of a flat region with holes, counter-clockwise."""
    import bpy  # noqa: F401  registers mathutils
    from mathutils.geometry import delaunay_2d_cdt
    from mathutils import Vector
    P, E, k = [], [], 0
    for l in [outline] + list(holes): n = len(l); P.append(np.asarray(l, float)); E += [(k + i, k + (i + 1) % n) for i in range(n)]; k += n
    if pts is not None and len(pts): P.append(np.asarray(pts, float))
    r = delaunay_2d_cdt([Vector((float(p[0]), float(p[1]))) for p in np.concatenate(P)], E, [], 0, 1e-7, False); v = np.array([(q.x, q.y) for q in r[0]]); f = np.array([t for t in r[2] if len(t) == 3], int).reshape(-1, 3); c = v[f].mean(1); ok = inpoly(np.asarray(outline, float), c)
    for h in holes: ok &= ~inpoly(np.asarray(h, float), c)
    f = f[ok]; a = v[f]; ar = (a[:, 1, 0] - a[:, 0, 0]) * (a[:, 2, 1] - a[:, 0, 1]) - (a[:, 1, 1] - a[:, 0, 1]) * (a[:, 2, 0] - a[:, 0, 0]); ok = np.abs(ar) > 1e-10; f, ar = f[ok], ar[ok]; f[ar < 0] = f[ar < 0][:, ::-1]
    u = np.unique(f); re = np.full(len(v), -1); re[u] = np.arange(len(u)); return v[u], re[f]

# ---------------------------------------------------------------- 3D paths
def smooth_path(pts, n=6, closed=False):
    """Cubic through the points, n pieces per span at full detail."""
    from scipy.interpolate import CubicSpline
    p = np.asarray(pts, float); q = np.vstack([p, p[:1]]) if closed else p; t = np.concatenate([[0], np.cumsum(np.maximum(np.linalg.norm(np.diff(q, axis=0), axis=1), 1e-9) ** 0.5)]); cs = CubicSpline(t, q, bc_type='periodic' if closed else 'natural'); n = S(n, 1)
    return cs(np.concatenate([np.linspace(t[i], t[i + 1], n, endpoint=False) for i in range(len(t) - 1)] + ([] if closed else [[t[-1]]])))
def round_path(pts, r, step=30.0):
    """Straight runs joined by bends of radius r, like bent pipe."""
    p = [np.asarray(q, float) for q in pts]; out = [p[0]]; step = step * (1, 1.8, 3, 4)[min(cur.lod, 3)]
    for i in range(1, len(p) - 1):
        a, b = p[i - 1] - p[i], p[i + 1] - p[i]; la, lb = np.linalg.norm(a), np.linalg.norm(b); a, b = a / la, b / lb; th = np.arccos(np.clip(a @ b, -1, 1)); rr = r[i - 1] if np.ndim(r) else r
        if np.pi - th < 1e-3 or rr <= 0: out.append(p[i]); continue
        t = min(rr / np.tan(th / 2), 0.49 * la, 0.49 * lb); rr = t * np.tan(th / 2); c = p[i] + norm(a + b) * rr / np.sin(th / 2); s = p[i] + a * t - c; ax = norm(np.cross(b, a)); k = max(1, int(np.ceil(np.degrees(np.pi - th) / step)))
        for j in range(k + 1): out.append(c + rotm(ax, np.degrees(np.pi - th) * j / k * -1) @ s if np.linalg.norm(c + rotm(ax, -np.degrees(np.pi - th)) @ s - (p[i] + b * t)) < 1e-6 else c + rotm(ax, np.degrees(np.pi - th) * j / k) @ s)
    out.append(p[-1]); return np.array(out)
def hang(a, b, sag, n=8, out=(0, 0, 0)):
    """Slack hose or wire from a to b; sag metres below the chord at the middle."""
    a, b = np.asarray(a, float), np.asarray(b, float); t = np.linspace(0, 1, S(n, 2) + 1)[:, None]; k = 4 * t * (1 - t); return a + (b - a) * t - A(0, sag, 0) * k + np.asarray(out, float) * k
def frames(path, up=(0, 1, 0), closed=False):
    p = np.asarray(path, float); T = norm((np.roll(p, -1, 0) - np.roll(p, 1, 0)) if closed else np.vstack([p[1] - p[0], norm(p[1:-1] - p[:-2]) + norm(p[2:] - p[1:-1]), p[-1] - p[-2]]) if len(p) > 2 else np.gradient(p, axis=0)); u = np.asarray(up, float); u = u - T[0] * (u @ T[0])
    if np.linalg.norm(u) < 1e-3: u = np.cross(T[0], [1, 0.3, 0.2])
    u = norm(u); U = [u]
    for i in range(1, len(p)):
        a, b = T[i - 1], T[i]; ax = np.cross(a, b); s = np.linalg.norm(ax)
        if s > 1e-9: u = rotm(ax / s, np.degrees(np.arctan2(s, a @ b))) @ u
        u = norm(u - b * (u @ b)); U.append(u)
    U = np.array(U); return T, np.cross(U, T), U

# ---------------------------------------------------------------- surfaces and solids
def grid(P, closed_u=False, closed_v=False, uv=None, flip=False, angle=40):
    """Quad grid from an (nu, nv, 3) array; u x v points outward. One chart."""
    P = np.asarray(P, float)
    if closed_u: P = np.concatenate([P, P[:1]], 0)
    if closed_v: P = np.concatenate([P, P[:, :1]], 1)
    a, b = P.shape[:2]
    if uv is None:
        du = np.linalg.norm(np.diff(P, axis=0), axis=2).max(1); dv = np.linalg.norm(np.diff(P, axis=1), axis=2).max(0); uv = np.stack(np.meshgrid(np.concatenate([[0], np.cumsum(du)]), np.concatenate([[0], np.cumsum(dv)]), indexing='ij'), -1)
    i, j = np.meshgrid(np.arange(a - 1), np.arange(b - 1), indexing='ij'); q = (i * b + j).ravel(); f = np.concatenate([np.stack([q, q + b, q + b + 1], 1), np.stack([q, q + b + 1, q + 1], 1)])
    return shade(Mesh(P.reshape(-1, 3), f[:, ::-1] if flip else f, None, np.asarray(uv, float).reshape(-1, 2), new_chart()), angle)
def fan(ring, normal, uv=None, center=None):
    """Flat or slightly domed cap over a closed ring of points."""
    p = np.asarray(ring, float); n = len(p); nn = norm(normal); f = [(0, j, j + 1) for j in range(1, n - 1)]; v = p
    if center is not None: v = np.vstack([p, center]); f = [(n, j, (j + 1) % n) for j in range(n)]
    f = np.array(f); t = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]).sum(0)
    if t @ nn < 0: f = f[:, ::-1]
    if uv is None: x = norm(np.cross((0, 1, 0) if abs(nn[1]) < .9 else (0, 0, -1.0), nn)); y = np.cross(nn, x); uv = np.stack([v @ x, v @ y], 1)
    return shade(Mesh(v, f, None, uv, new_chart()), 60 if center is not None else 30)
def lathe(prof, segs=24, axis='y', cap0=False, cap1=False, arc=360.0, a0=0.0, angle=35, share=None):
    """Revolves (radius, height) points about an axis, outside to the right going up. share: the pattern repeats this many times around."""
    pr = np.asarray(prof, float); full = arc >= 359.9; k = segs + 1; t = np.radians(a0) + np.linspace(0, np.radians(arc), k); P = np.stack([np.outer(np.sin(t), pr[:, 0]), np.tile(pr[:, 1], (k, 1)), np.outer(np.cos(t), pr[:, 0])], -1)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pr, axis=0), axis=1))]); rm = max(np.abs(pr[:, 0]).max(), 1e-3)
    if share:
        s = segs // share; tt = np.linspace(0, np.radians(arc) / share, s + 1); one = grid(P[:s + 1], uv=np.stack(np.meshgrid(tt * rm, L, indexing='ij'), -1), angle=angle); m = join([one.rot('y', arc / share * i) for i in range(share)]); m = shade(m, angle)
    else: m = grid(P, uv=np.stack(np.meshgrid((t - t[0]) * rm, L, indexing='ij'), -1), angle=angle)
    parts = [m]
    for on, i, s in ((cap0, 0, -1), (cap1, -1, 1)):
        if on and pr[i, 0] > 1e-6: parts.append(fan(np.stack([pr[i, 0] * np.sin(t[:-1] if full else t), np.full(segs if full else k, pr[i, 1]), pr[i, 0] * np.cos(t[:-1] if full else t)], 1), (0, s, 0)))
    m = join(parts); return m if axis == 'y' else (m.rot('z', -90) if axis == 'x' else m.rot('x', 90))
def sweep(path, sect, up=(0, 1, 0), closed=False, csect=True, angle=40, scale=None, caps=True, fixed_up=False, uv0=(0, 0)):
    """Sweeps a 2D section (side, up) along a path. u runs round the section, v along the path."""
    p = np.asarray(path, float); s = np.asarray(sect, float); T, B, U = frames(p, up, closed)
    if fixed_up: U = norm(np.asarray(up, float) - T * (T @ np.asarray(up, float))[:, None]); B = np.cross(U, T)
    k = np.ones(len(p)) if scale is None else np.asarray(scale, float); k = k if k.ndim == 2 else np.stack([k, k], 1); mit = np.ones(len(p))
    if len(p) > 2:
        d = norm(np.diff(p, axis=0)); q = T[1:-1] if not closed else T; c = np.einsum('ij,ij->i', d[:-1], q) if not closed else np.ones(len(p)); mit[1:-1] = (1 / np.clip(c, 0.5, 1)) if not closed else 1
    P = p[:, None] + B[:, None] * (s[None, :, :1] * k[:, None, :1] * mit[:, None, None]) + U[:, None] * (s[None, :, 1:] * k[:, None, 1:] * mit[:, None, None]); per = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.vstack([s, s[:1]]) if csect else s, axis=0), axis=1))]) * k.max(); al = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.vstack([p, p[:1]]) if closed else p, axis=0), axis=1))])
    uv = np.stack(np.meshgrid(per + uv0[0], al + uv0[1], indexing='xy'), -1); m = grid(P, closed_u=closed, closed_v=csect, uv=uv, angle=angle)
    if csect and area2(s) > 0: m = m.flip()                              # open sections run from -side to +side and face up
    if caps and csect and not closed:
        mm = [m]
        for i, sg in ((0, -1), (-1, 1)):
            q = P[i]
            if len(s) <= 12 and _convex(s): mm.append(fan(q, T[i] * sg)); continue
            v2, f = tri2d(ccw(s)); q = p[i] + np.outer(v2[:, 0] * k[i, 0], B[i]) + np.outer(v2[:, 1] * k[i, 1], U[i]); fn = np.cross(q[f[0, 1]] - q[f[0, 0]], q[f[0, 2]] - q[f[0, 0]]); mm.append(Mesh(q, f if fn @ (T[i] * sg) > 0 else f[:, ::-1], np.tile(T[i] * sg, (len(q), 1)), v2, new_chart()))
        m = join(mm)
    return m
def _convex(s): e = np.roll(s, -1, 0) - s; g = np.roll(e, -1, 0); c = e[:, 0] * g[:, 1] - e[:, 1] * g[:, 0]; return (c >= -1e-9).all() or (c <= 1e-9).all()
def tube(path, r, segs=8, closed=False, caps=True, up=(0, 1, 0), lo=3):
    """Round bar, pipe or wire along a path. r may vary along it."""
    p = np.asarray(path, float); s = S(segs, lo); return sweep(p, circle(1.0 if np.ndim(r) else r, s, a0=180 / s), up, closed, True, 75, None if not np.ndim(r) else np.asarray(r, float), caps)
def cyl(r, h, segs=16, axis='y', bev=0.0, r2=None, cap0=True, cap1=True, c=(0, 0, 0), lo=5):
    r2 = r if r2 is None else r2; bev = bev if cur.lod == 0 else 0; pr = [(r, -h / 2), (r2, h / 2)] if bev <= 0 else [(r - bev, -h / 2), (r, -h / 2 + bev), (r2, h / 2 - bev), (r2 - bev, h / 2)]; return lathe(pr, S(segs, lo), axis, cap0, cap1, angle=50 if bev > 0 else 30).move(*c)
def dome(r, h, segs=16, rings=4, c=(0, 0, 0), lo=6, arc=90): a = np.radians(np.linspace(90 - arc, 90, S(rings, 1) + 1)); return lathe(np.stack([r * np.cos(a), h * np.sin(a)], 1), S(segs, lo), angle=60).move(*c)
def box(w, h, d, r=0.0, c=(0, 0, 0), skip=''):
    """Box with one smooth-shaded chamfer. skip: letters of faces nobody can see, from 'xXyYzZ' (capital = positive side)."""
    H = np.array([w, h, d], float) / 2; r = min(r, H.min() * 0.9) if cur.lod == 0 else 0.0; atlas = is_atlas(cur.mat); V, N, T, F, C = [], [], [], [], []; idx = {}
    names = {(0, -1): 'x', (0, 1): 'X', (1, -1): 'y', (1, 1): 'Y', (2, -1): 'z', (2, 1): 'Z'}; have = [k for k in names if names[k] not in skip]; ax_uv = {0: (2, 1), 1: (0, 2), 2: (0, 1)}
    def uv_of(ax, s, p): u, v = ax_uv[ax]; su = {0: -s, 1: 1, 2: s}[ax]; sv = -s if ax == 1 else 1; return (p[u] * su, p[v] * sv)
    def add(p, n, t): V.append(p); N.append(n); T.append(t); return len(V) - 1
    def tri(a, b, c_, n, ch):
        if np.cross(V[b] - V[a], V[c_] - V[a]) @ n < 0: b, c_ = c_, b
        F.append((a, b, c_)); C.append(ch)
    chart = {}
    for ax, s in have:
        o1, o2 = (ax + 1) % 3, (ax + 2) % 3; n = np.zeros(3); n[ax] = s; q = []; chart[(ax, s)] = new_chart()
        for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1)): p = np.zeros(3); p[ax] = s * H[ax]; p[o1] = a * (H[o1] - r); p[o2] = b * (H[o2] - r); g = [0, 0, 0]; g[ax], g[o1], g[o2] = s, a, b; idx[(ax, tuple(g))] = add(p, n, uv_of(ax, s, p)); q.append(idx[(ax, tuple(g))])
        tri(q[0], q[1], q[2], n, chart[(ax, s)]); tri(q[0], q[2], q[3], n, chart[(ax, s)])
    if r > 0:
        def corner(own, ax, g):
            """Vertex of face ax at corner g, for a chamfer drawn on the chart of face own."""
            i = idx[(ax, g)]
            if ax == own[0] or not atlas: return i
            p = V[i]; return add(p, N[i], uv_of(own[0], own[1], p))
        for ax in range(3):
            o1, o2 = (ax + 1) % 3, (ax + 2) % 3
            for s in (-1, 1):
                for t in (-1, 1):
                    if (ax, s) not in chart or (o1, t) not in chart: continue
                    g = lambda e: tuple(int(s if i == ax else t if i == o1 else e) for i in range(3)); own = (ax, s); n = np.zeros(3); n[ax] = s; n[o1] = t; a, b, c_, d_ = idx[(ax, g(-1))], idx[(ax, g(1))], corner(own, o1, g(1)), corner(own, o1, g(-1)); tri(a, b, c_, n, chart[own]); tri(a, c_, d_, n, chart[own])
        for g in [(x, y, z) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]:
            if all((i, g[i]) in chart for i in range(3)): own = (0, g[0]); tri(idx[(0, g)], corner(own, 1, g), corner(own, 2, g), np.array(g, float), chart[own])
    m = Mesh(np.array(V) + np.asarray(c, float), F, N, T, C); return m
def is_atlas(mat): return mat in ('farm_machines', 'farm_yard', 'farm_debris', 'farm_litter')
def beam(a, b, w, h, r=0.003, up=(0, 1, 0), skip=''):
    """Straight bar or board from a to b, w across and h along up. Grain (v) runs along it."""
    a, b = np.asarray(a, float), np.asarray(b, float); l = np.linalg.norm(b - a); m = box(w, l, h, r, (0, l / 2, 0), skip); return m.place(a, b, up)
def plate(outline, depth, r=0.0015, holes=(), back=True, angle=40, grain=False):
    """Flat piece in the XY plane, centred on z = 0, with a chamfered rim. Front face at +Z."""
    out = ccw(_dedupe(np.asarray(outline, float))); hs = [ccw(_dedupe(np.asarray(h, float))) for h in holes]; h2 = depth / 2; r = r if cur.lod == 0 else 0.0; parts = []; v, f = tri2d(inset(out, r) if r else out, [inset(h, -r) if r else h for h in hs])
    for z, s in ((h2, 1),) + (((-h2, -1),) if back else ()): parts.append(Mesh(np.column_stack([v, np.full(len(v), z)]), f if s > 0 else f[:, ::-1], np.tile([0, 0, s], (len(v), 1)), v * [s, 1], new_chart()))
    for l, sg in [(out, 1)] + [(h, -1) for h in hs]:
        l0 = inset(l, r * sg) if r else l; n = len(l); j = (np.arange(n) + 1) % n; en = norm(np.stack([(l[j] - l)[:, 1], -(l[j] - l)[:, 0]], 1)) * sg; soft = np.einsum('ij,ij->i', en, np.roll(en, 1, 0)) > np.cos(np.radians(angle)); n2 = norm(en + np.roll(en, 1, 0)); na = np.where(soft[:, None], n2, en); nb = np.where(soft[j][:, None], n2[j], en); L = np.concatenate([[0], np.cumsum(np.linalg.norm(l[j] - l, axis=1))])
        rows = ([(l0, h2, 1.0), (l, h2 - r, 0.0), (l, -h2 + r, 0.0), (l0, -h2, -1.0)] if r else [(l, h2, 0.0), (l, -h2, 0.0)]); V, N, U, F = [], [], [], []
        for p, z, w in rows:
            for q, nn, uu in ((p, na, L[:-1]), (p[j], nb, L[1:])): V.append(np.column_stack([q, np.full(n, z)])); N.append(np.column_stack([nn * np.sqrt(max(1 - w * w, 0)), np.full(n, w)])); U.append(np.stack([uu, np.full(n, z)], 1))
        for k in range(len(rows) - 1): a0, a1, b0, b1 = ((2 * k + e) * n + np.arange(n) for e in range(4)); t = [np.stack([a0, b0, b1], 1), np.stack([a0, b1, a1], 1)]; F += t if sg > 0 else [x[:, ::-1] for x in t]
        parts.append(Mesh(np.concatenate(V), np.concatenate(F), np.concatenate(N), np.concatenate(U), new_chart()))
    return join(parts)
def _dedupe(p, eps=1e-6): k = np.concatenate([[True], np.linalg.norm(np.diff(p, axis=0), axis=1) > eps]); p = p[k]; return p[:-1] if np.linalg.norm(p[0] - p[-1]) < eps else p
def sheet(P, t=0.002, uv=None, angle=40, rim=True):
    """Curved sheet of thickness t from an (nu, nv, 3) grid: both faces and a rim, so torn and folded edges show metal."""
    P = np.asarray(P, float); m = grid(P, uv=uv, angle=angle); n = np.zeros_like(P); g = grid(P, uv=uv, angle=180); lut = {tuple(np.round(p, 7)): q for p, q in zip(g.v, g.n)}; n = np.array([lut[tuple(np.round(p, 7))] for p in P.reshape(-1, 3)]).reshape(P.shape); Q = P - n * t; b = grid(Q, uv=uv, angle=angle, flip=True); out = [m, b]
    if rim:
        for a, c in ((P[:, 0], Q[:, 0]), (Q[:, -1], P[:, -1]), (Q[0], P[0]), (P[-1], Q[-1])): out.append(grid(np.stack([a, c], 1), angle=angle))
    return join(out)
def section(kind, a, b=None, t=0.005):
    """Outlines of rolled steel, corner or web at the origin: angle, channel, tee."""
    b = a if b is None else b
    if kind == 'angle': return A((0, 0), (a, 0), (a, t), (t, t), (t, b), (0, b)).reshape(-1, 2)
    if kind == 'channel': return A((0, 0), (b, 0), (b, t), (t, t), (t, a - t), (b, a - t), (b, a), (0, a)).reshape(-1, 2) - [0, a / 2]
    if kind == 'tee': return A((-a / 2, 0), (a / 2, 0), (a / 2, t), (t / 2, t), (t / 2, b), (-t / 2, b), (-t / 2, t), (-a / 2, t)).reshape(-1, 2)
def angle_iron(a, b, leg=0.05, t=0.005, side=(1, 0, 0), leg2=None):
    """Angle iron from a to b, heel on the line, one leg along side and the other along b x side."""
    a, b = np.asarray(a, float), np.asarray(b, float); T = norm(b - a); X = np.asarray(side, float); X = norm(X - T * (X @ T)); Y = np.cross(T, X); s = section('angle', leg, leg2, t) if cur.lod < 2 else A((0, 0), (leg, 0), (0, leg2 or leg)).reshape(3, 2); return sweep([a, b], s, up=Y, angle=20, caps=cur.lod == 0)
def bolt(p, axis, d=0.012, washer=True, h=None):
    """Hex head on a washer; only drawn at full detail."""
    if cur.lod: return None
    r = d * 0.92; h = d * 0.65 if h is None else h; m = lathe([(r, 0), (r, h * .8), (r * .8, h)], 6, cap1=True, angle=25)
    if washer: m = join([lathe([(d * 1.35, -.0001), (d * 1.35, h * .22)], 8, cap1=True), m])
    p = np.asarray(p, float); return m.place(p, p + np.asarray(axis, float))
def rivet(p, axis, d=0.01):
    if cur.lod: return None
    p = np.asarray(p, float); return lathe([(d, 0), (d * .7, d * .45), (0, d * .6)], 6, angle=80).place(p, p + np.asarray(axis, float))
def bolts(pts, axis, d=0.012, washer=True): return None if cur.lod else join([bolt(p, axis, d, washer) for p in pts])
def weld(path, r=0.004, segs=5): return None if cur.lod else tube(path, r, segs, caps=False)
def boxuv(m, density=1.0):
    """Planar metre uv by dominant axis for faces without any, one chart per connected side."""
    need = np.isnan(m.uv).any(1)[m.f].any(1)
    if not need.any(): return m
    fn = m.fnorm(); ax = np.argmax(np.abs(fn) * [1.0, 1.02, 1.0], 1); g = np.where(need, ax * 2 + (np.take_along_axis(fn, ax[:, None], 1)[:, 0] > 0), 9); key = m.f.ravel().astype(np.int64) * 10 + np.repeat(g, 3); _, first, inv = np.unique(key, return_index=True, return_inverse=True); vi = m.f.ravel()[first]; gi = np.repeat(g, 3)[first]; r = m.copy(); r.f = inv.reshape(-1, 3)
    for k in ('v', 'n', 'uv', 'w', 'g'): setattr(r, k, getattr(m, k)[vi])
    for q in range(6):
        k = gi == q; s = 1 if q % 2 else -1
        if k.any(): v = r.v[k]; r.uv[k] = ({0: np.stack([-s * v[:, 2], v[:, 1]], 1), 1: np.stack([v[:, 0], -s * v[:, 2]], 1), 2: np.stack([s * v[:, 0], v[:, 1]], 1)}[q // 2]) * density
        if (need & (g == q)).any(): r.ch[need & (g == q)] = new_chart()
    return r

# ---------------------------------------------------------------- models
class Node:
    def __init__(s, name, pivot, parent, rot): s.name, s.pivot, s.parent, s.rot, s.lods = name, np.asarray(pivot, float), parent, rot, {}
class Model:
    """Nodes with pivots given in model space and meshes given in model space; the writer converts to local space. rot = (axis, degrees) turns the
    node in the shipped rest pose without changing its local axes, so an unposed node is always square to the model."""
    def __init__(s, name, atlas=None, lods=3): s.name, s.atlas, s.levels, s.nodes, s.decals, s.sources, s.stamps, s.ground, s.dust = name, atlas, lods, {}, [], [], [], 0.0, 1.0
    def node(s, name, pivot=(0, 0, 0), parent=None, rot=None):
        if name not in s.nodes: s.nodes[name] = Node(name, pivot, parent, rot)
        return s.nodes[name]
    def add(s, name, *meshes):
        n = s.node(name); l = n.lods.setdefault(cur.lod, []); l += [m for m in meshes if m is not None and len(m.f)]; return n
    def decal(s, *a, **k):
        if cur.lod == 0: s.decals.append((a, k))
    def source(s, pts, **k):
        if cur.lod == 0: s.sources.append((np.asarray(pts, float).reshape(-1, 3), k))
    def stamp(s, *a, **k):
        if cur.lod == 0: s.stamps.append((a, k))
    def finish(s):
        """Joins the parts of every node and level and fills in missing uvs."""
        for n in s.nodes.values():
            for l, ms in n.lods.items():
                if isinstance(ms, list): n.lods[l] = boxuv(join(ms))
        return s
    def tris(s, lod=0): return sum((n.lods[min(lod, max(n.lods))]).tris for n in s.nodes.values() if n.lods)
MODELS = {}
def model(name, atlas=None, lods=3, far=1.0):
    """far: share of the usual atlas density for LOD2, below 1 for very large things."""
    def deco(fn): MODELS[name] = (fn, atlas, lods, far); return fn
    return deco
def build(name):
    fn, atlas, lods, far = MODELS[name]; m = Model(name, atlas, lods)
    for l in range(lods): cur.lod = l; cur.far = {'machines': 'farm_machines', 'yard': 'farm_yard'}.get(atlas); cur.mat = cur.far or ('farm_debris' if atlas == 'debris' else 'painted_metal_worn'); cur.rec = 'enamel'; cur.dens = 1.0 if l < 2 else far; fn(m)
    cur.lod = 0; return m.finish()
