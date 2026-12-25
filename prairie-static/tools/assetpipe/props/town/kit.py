"""Geometry for the town, road, power and household props.

Axes are those of the files: standing in front of a prop, +X is to the viewer's right, +Y is up and +Z comes out of the front towards him.
(The game mirrors X on loading, which turns this into Unity's left-handed frame without mirroring what is seen.) Metres everywhere.

Every primitive lays its uv out in metres and names a finish. A finish is either a material of the shared library, whose tiling turns metres
into repeats, or an entry of paint.FINISH, which gets its own patch of a family atlas: such a patch is a "chart". Charts are numbered by the
order in which a prop makes its parts, so the reduced versions of a prop, built by the same function with K.lod = 1 or 2, land on the same
patches. A part that is too small for the level is made and thrown away again, which keeps the numbering.

Parts of the mesh code follow tools/assetpipe/vehicles/kit.py.
"""
import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from scipy.spatial import Delaunay

EPS = 1e-9


class K:
    """What is being built right now."""
    lod = 0; prop = ""; seq = 0; size = 1.0; drop1 = 0.055; drop2 = 0.16


MATS, CH, CHKEY = [], [], {}


def begin(prop, lod, size=1.0, drop1=0.055, drop2=0.16):
    K.lod, K.prop, K.seq, K.size, K.drop1, K.drop2 = lod, prop, 0, size, drop1, drop2


def MID(name):
    if name not in MATS: MATS.append(name)
    return MATS.index(name)


def seg(n, lo=5):
    """Segments round a circle at this level of detail."""
    return max(3, int(n)) if K.lod == 0 else max(lo, int(round(n * 0.5))) if K.lod == 1 else max(min(lo, 5), 4, int(round(n * 0.28)))


def norm(a, eps=1e-12):
    a = np.asarray(a, float); return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), eps)


def rotm(axis, deg):
    a = norm({'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}[axis] if isinstance(axis, str) else axis); t = np.radians(deg)
    M = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]]); return np.eye(3) + np.sin(t) * M + (1 - np.cos(t)) * M @ M


class Mesh:
    """Triangles. Per vertex: position, normal, uv in metres, c = (dirt factor, paint mask or wind weight). Per face: material, chart, part."""
    def __init__(s, v=None, f=None, n=None, uv=None, c=None, m=0, ch=-1, p=0):
        s.v = np.zeros((0, 3)) if v is None else np.asarray(v, float).reshape(-1, 3); s.f = np.zeros((0, 3), int) if f is None else np.asarray(f, int).reshape(-1, 3); k, t = len(s.v), len(s.f)
        s.n = np.zeros((k, 3)) if n is None else np.asarray(n, float).reshape(-1, 3); s.uv = np.zeros((k, 2)) if uv is None else np.asarray(uv, float).reshape(-1, 2)
        s.c = np.tile([1.0, 0.0], (k, 1)) if c is None else np.asarray(c, float).reshape(-1, 2)
        full = lambda x: np.full(t, x, int) if np.isscalar(x) else np.asarray(x, int)
        s.m, s.ch, s.p = full(m), full(ch), full(p)
    tris = property(lambda s: len(s.f))
    def copy(s): return Mesh(s.v.copy(), s.f.copy(), s.n.copy(), s.uv.copy(), s.c.copy(), s.m.copy(), s.ch.copy(), s.p.copy())
    def __add__(s, o): return join([s, o])
    def at(s, x=0, y=0, z=0):
        r = s.copy(); r.v = r.v + np.array(x if np.ndim(x) else [x, y, z], float); return r
    def rot(s, axis, deg, about=(0, 0, 0)):
        R = rotm(axis, deg); a = np.asarray(about, float); r = s.copy(); r.v = (r.v - a) @ R.T + a; r.n = r.n @ R.T; return r
    def scale(s, x, y=None, z=None):
        k = np.array([x, x if y is None else y, x if z is None else z], float); r = s.copy(); r.v = r.v * k; r.n = norm(r.n / k)
        if np.prod(k) < 0: r.f = r.f[:, ::-1]
        return r
    def mirror(s, axis=0):
        k = [1, 1, 1]; k[axis] = -1; return s.scale(*k)
    def frame(s, X, Y, Z, o=(0, 0, 0)):
        """Puts a mesh built round the origin into a frame given by its three axes."""
        R = np.array([X, Y, Z], float).T; r = s.copy(); r.v = r.v @ R.T + np.asarray(o, float); r.n = norm(r.n @ np.linalg.inv(R))
        if np.linalg.det(R) < 0: r.f = r.f[:, ::-1]
        return r
    def flip(s):
        r = s.copy(); r.f = r.f[:, ::-1]; r.n = -r.n; return r
    def dirt(s, k):
        r = s.copy(); r.c[:, 0] = k; return r
    def mask(s, k):
        """Vertex alpha: a number or a function of the positions."""
        r = s.copy(); r.c[:, 1] = k(r.v) if callable(k) else k; return r
    def warp(s, fn, normals=True, angle=40):
        """Moves the vertices by a smooth function and works the normals out again."""
        r = s.copy(); r.v = np.asarray(fn(r.v), float); return smooth(r, angle) if normals else r
    def sub(s, keep):
        f = s.f[keep]; u = np.unique(f); re = np.full(len(s.v), -1); re[u] = np.arange(len(u)); return Mesh(s.v[u], re[f], s.n[u], s.uv[u], s.c[u], s.m[keep], s.ch[keep], s.p[keep])
    def cent(s): return s.v[s.f].mean(1)
    def fn(s): a = s.v[s.f]; return np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])
    def box(s): return s.v.min(0), s.v.max(0)
    def many(s, *places):
        """Copies that share their charts: (x, y, z) or (x, y, z, axis, degrees)."""
        return join([(s if len(q) < 5 else s.rot(q[3], q[4])).at(*q[:3]) for q in places])


def join(ms):
    ms = [m for m in ms if m is not None and len(m.f)]
    if not ms: return Mesh()
    o = np.cumsum([0] + [len(m.v) for m in ms]); cat = lambda k: np.concatenate([getattr(m, k) for m in ms])
    return Mesh(cat('v'), np.concatenate([m.f + q for m, q in zip(ms, o)]), cat('n'), cat('uv'), cat('c'), cat('m'), cat('ch'), cat('p'))


def smooth(m, angle=38.0, weighted=True):
    """Vertex normals, split where faces meet at more than `angle`, weighted by area so big flats stay flat next to small bevels."""
    if not len(m.f): return m
    fn = m.fn(); ar = np.linalg.norm(fn, axis=1); keep = ar > 1e-13
    if not keep.all(): m = Mesh(m.v, m.f[keep], m.n, m.uv, m.c, m.m[keep], m.ch[keep], m.p[keep]); fn, ar = fn[keep], ar[keep]
    fn = fn / ar[:, None]; _, pid = np.unique(np.round(m.v / 2e-6).astype(np.int64), axis=0, return_inverse=True); pid = pid.reshape(-1); pf = pid[m.f]; M = len(pf)
    a = pf[:, [0, 1, 2]].ravel(); b = pf[:, [1, 2, 0]].ravel(); fi = np.repeat(np.arange(M), 3); ka = np.tile([0, 1, 2], M); kb = np.tile([1, 2, 0], M)
    lo, hi = np.minimum(a, b), np.maximum(a, b); key = lo * (pid.max() + 1) + hi; o = np.argsort(key, kind='stable'); ks = key[o]; same = ks[1:] == ks[:-1]; i, j = o[:-1][same], o[1:][same]
    ok = np.einsum('ij,ij->i', fn[fi[i]], fn[fi[j]]) > np.cos(np.radians(angle)); i, j = i[ok], j[ok]; cor = lambda e, vert: fi[e] * 3 + np.where(a[e] == vert, ka[e], kb[e])
    r = np.concatenate([cor(i, w[i]) for w in (lo, hi)]); c = np.concatenate([cor(j, w[i]) for w in (lo, hi)])
    _, comp = connected_components(coo_matrix((np.ones(len(r)), (r, c)), shape=(3 * M, 3 * M)), directed=False)
    P = m.v[m.f]; e1 = norm(P[:, [1, 2, 0]] - P); e2 = norm(P[:, [2, 0, 1]] - P); an = np.arccos(np.clip(np.einsum('ijk,ijk->ij', e1, e2), -1, 1)).ravel()
    w = an * (np.repeat(ar, 3) if weighted else 1.0); N = np.zeros((comp.max() + 1, 3)); np.add.at(N, comp, np.repeat(fn, 3, 0) * w[:, None]); N = norm(N)
    vi = m.f.ravel(); _, first, inv = np.unique(vi.astype(np.int64) * (comp.max() + 1) + comp, return_index=True, return_inverse=True)
    return Mesh(m.v[vi[first]], inv.reshape(-1, 3), N[comp[first]], m.uv[vi[first]], m.c[vi[first]], m.m, m.ch, m.p)


# ---------------------------------------------------------------- finishes and charts

FINISH = {}          # filled by paint.py: name -> dict(atlas=..., dens=pixels per metre factor, ...)
SWATCH = 0.05        # parts whose patches are all smaller than this share one sample of their finish


def done(m, mat, sc=None, keep=None, art=None, dens=1.0, uvo=None, size=None):
    """Last step of every primitive: numbers the part, gives its faces charts, drops it when it is too small for the level."""
    K.seq += 1; part = K.seq
    if not len(m.f): return m
    lo, hi = m.box(); big = float(np.max(hi - lo)) if size is None else size
    if (keep is None and ((K.lod == 1 and big < K.drop1 * K.size) or (K.lod >= 2 and big < K.drop2 * K.size))) or (keep is not None and K.lod > keep):
        if K.lod: return Mesh()
    m.p[:] = part; m.m[:] = MID(mat); fin = FINISH.get(mat)
    if fin is None:
        if uvo is not None: m.uv = m.uv + np.asarray(uvo, float)
        return m
    sc = np.zeros(len(m.f), int) if sc is None else np.asarray(sc, int)
    # one uv per (vertex, sub chart)
    key = m.f.ravel().astype(np.int64) * 64 + np.repeat(sc, 3); _, first, inv = np.unique(key, return_index=True, return_inverse=True); vi = m.f.ravel()[first]
    m = Mesh(m.v[vi], inv.reshape(-1, 3), m.n[vi], m.uv[vi], m.c[vi], m.m, m.ch, m.p); vs = np.repeat(sc, 3)[first]; subs = np.unique(sc); ext = {}
    for q in subs: u = m.uv[vs == q]; ext[q] = (u.min(0), u.max(0))
    small = art is None and max(float(np.max(b - a)) for a, b in ext.values()) < SWATCH
    for q in subs:
        a, b = ext[q]
        if small:
            k = ('swatch', mat); m.uv[vs == q] -= a - 0.004; a, b = np.zeros(2), np.full(2, SWATCH + 0.008)
        else: k = (K.prop, part, int(q))
        if k not in CHKEY: CHKEY[k] = len(CH); CH.append(dict(key=k, mat=mat, lo=np.array(a), hi=np.array(b), dens=dens, art=(art if isinstance(art, dict) else {0: art}).get(int(q)) if art else None, prop=K.prop if not small else '', swatch=small))
        m.ch[sc == q] = CHKEY[k]
    return m


# ---------------------------------------------------------------- outlines

def rounded(pts, closed=True, step=20.0):
    """Polyline from (x, y[, r]) corners with fillets of radius r."""
    if K.lod: step = max(step * (2.0 if K.lod == 1 else 4.0), 30.0)
    pts = [tuple(p) + ((0.0,) if len(p) == 2 else ()) for p in pts]; n = len(pts); out = []
    for i, (x, y, r) in enumerate(pts):
        p = np.array([x, y], float)
        if (not closed and i in (0, n - 1)) or r <= 0: out.append(p); continue
        a = np.array(pts[(i - 1) % n][:2]) - p; b = np.array(pts[(i + 1) % n][:2]) - p; la, lb = np.linalg.norm(a), np.linalg.norm(b); a /= la; b /= lb; th = np.arccos(np.clip(a @ b, -1, 1))
        if np.pi - th < 1e-3: out.append(p); continue
        t = min(r / np.tan(th / 2), 0.499 * la, 0.499 * lb); r = t * np.tan(th / 2); c = p + norm(a + b) * (r / np.sin(th / 2)); s = p + a * t - c; k = max(1, int(np.ceil(np.degrees(np.pi - th) / step))); sg = -np.sign(a[0] * b[1] - a[1] * b[0])
        for j in range(k + 1): w = sg * (np.pi - th) * j / k; cs, sn = np.cos(w), np.sin(w); out.append(c + [s[0] * cs - s[1] * sn, s[0] * sn + s[1] * cs])
    return np.array(out)


def rrect(w, h, r, c=(0, 0), step=22.5): w, h = w / 2, h / 2; return rounded([(c[0] - w, c[1] - h, r), (c[0] + w, c[1] - h, r), (c[0] + w, c[1] + h, r), (c[0] - w, c[1] + h, r)], True, step)
def circle(r, n, c=(0, 0), a0=0.0): t = np.radians(a0) + np.arange(n) * 2 * np.pi / n; return np.stack([c[0] + r * np.cos(t), c[1] + r * np.sin(t)], 1)
def area2(p): x, y = p[:, 0], p[:, 1]; return 0.5 * np.sum(x * np.roll(y, -1) - y * np.roll(x, -1))
def ccw(p): p = np.asarray(p, float); return p if area2(p) > 0 else p[::-1]


def inset(p, d, closed=True):
    """Offset to the left of travel (inward for a counter-clockwise loop), mitred and clamped."""
    p = np.asarray(p, float); e1 = norm(p - np.roll(p, 1, 0)); e2 = norm(np.roll(p, -1, 0) - p)
    if not closed: e1[0] = e2[0]; e2[-1] = e1[-1]
    n1 = np.stack([-e1[:, 1], e1[:, 0]], 1); n2 = np.stack([-e2[:, 1], e2[:, 0]], 1); m = norm(n1 + n2); return p + m * (d / np.maximum(np.einsum('ij,ij->i', m, n1), 0.35))[:, None]


def inpoly(poly, pts):
    x, y = pts[:, 0], pts[:, 1]; r = np.zeros(len(pts), bool)
    for (x0, y0), (x1, y1) in zip(poly, np.roll(poly, -1, 0)): c = (y0 > y) != (y1 > y); r ^= c & (x < (x1 - x0) * (y - y0) / (y1 - y0 if y1 != y0 else 1e-30) + x0)
    return r


def ear(poly):
    """Ear clipping, picking the fattest ear first."""
    p = np.asarray(poly, float); idx = list(range(len(p))); out = []
    def cr(a, b, c): return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    while len(idx) > 3:
        best, bi = -1e9, None
        for k in range(len(idx)):
            i, j, l = idx[k - 1], idx[k], idx[(k + 1) % len(idx)]; a, b, c = p[i], p[j], p[l]; q = cr(a, b, c)
            if q <= 1e-14: continue
            o = np.array([x for x in idx if x not in (i, j, l)])
            if len(o):
                w = p[o]; s1 = (b[0] - a[0]) * (w[:, 1] - a[1]) - (b[1] - a[1]) * (w[:, 0] - a[0]); s2 = (c[0] - b[0]) * (w[:, 1] - b[1]) - (c[1] - b[1]) * (w[:, 0] - b[0]); s3 = (a[0] - c[0]) * (w[:, 1] - c[1]) - (a[1] - c[1]) * (w[:, 0] - c[0])
                same = (np.abs(w - a).max(1) < 1e-12) | (np.abs(w - b).max(1) < 1e-12) | (np.abs(w - c).max(1) < 1e-12)
                if ((s1 >= -1e-13) & (s2 >= -1e-13) & (s3 >= -1e-13) & ~same).any(): continue
            L = max(np.sum((a - b) ** 2), np.sum((b - c) ** 2), np.sum((c - a) ** 2)); s = q / L
            if s > best: best, bi = s, k
        if bi is None: idx = [i for k, i in enumerate(idx) if abs(cr(p[idx[k - 1]], p[i], p[idx[(k + 1) % len(idx)]])) > 1e-14] or idx; 
        if bi is None and len(idx) > 3: bi = 0
        if len(idx) <= 3: break
        out.append((idx[bi - 1], idx[bi], idx[(bi + 1) % len(idx)])); idx.pop(bi)
    out.append(tuple(idx)); return np.array([t for t in out if len(t) == 3 and cr(p[t[0]], p[t[1]], p[t[2]]) > 1e-15], int).reshape(-1, 3)


def tri2d(out, holes=()):
    """Triangulates a polygon with holes: holes are bridged to the outline, then ears are cut."""
    P = ccw(out); hs = sorted([ccw(h)[::-1] for h in holes], key=lambda h: -h[:, 0].max())
    for h in hs:
        a, b = P, np.roll(P, -1, 0); i = int(np.argmax(h[:, 0])); q = h[i]; best = None
        for j in np.argsort(np.sum((P - q) ** 2, 1)):
            d = P[j] - q; ok = True
            for s0, s1 in [(a, b)] + [(g, np.roll(g, -1, 0)) for g in hs]:
                e = s1 - s0; den = d[0] * e[:, 1] - d[1] * e[:, 0]; w = s0 - q
                with np.errstate(divide='ignore', invalid='ignore'): t = (w[:, 0] * e[:, 1] - w[:, 1] * e[:, 0]) / den; u = (w[:, 0] * d[1] - w[:, 1] * d[0]) / den
                if ((np.abs(den) > 1e-15) & (t > 1e-7) & (t < 1 - 1e-7) & (u > -1e-7) & (u < 1 + 1e-7)).any(): ok = False; break
            if ok: best = j; break
        j = int(np.argmin(np.sum((P - q) ** 2, 1))) if best is None else int(best)
        P = np.concatenate([P[:j + 1], np.roll(h, -i, 0), h[i:i + 1], P[j:]])
    return P, ear(P)


# ---------------------------------------------------------------- primitives

FACES = {'+z': (2, 1), '-z': (2, -1), '+x': (0, 1), '-x': (0, -1), '+y': (1, 1), '-y': (1, -1)}
FRAME = {(0, 1): ((2, -1), (1, 1)), (0, -1): ((2, 1), (1, 1)), (1, 1): ((0, 1), (2, -1)), (1, -1): ((0, 1), (2, 1)), (2, 1): ((0, 1), (1, 1)), (2, -1): ((0, -1), (1, 1))}


def box(w, h, d, mat, r=0.003, div=(1, 1, 1), at=(0, 0, 0), skip='', keep=None, art=None, dens=1.0, uvo=None, turn=False):
    """Box with one smooth-shaded chamfer that catches the light. Seen from outside, u runs right and v up on every side (on top, v runs to the back).
    skip: sides nobody sees, e.g. '-y -z'. art: a drawing for the front (+z), or {'+x': ...}. turn: swaps u and v, for grain along the other way."""
    H = np.array([w, h, d], float) / 2; r = min(r, H.min() * 0.9) if (K.lod == 0 or r >= 0.02) else 0.0; div = tuple(div) if K.lod == 0 else (1, 1, 1); skip = [FACES[q] for q in skip.split()]
    V, N, U, T, S = [], [], [], [], []; n0 = 0; uvof = lambda ax, s, P: np.stack([P[:, FRAME[(ax, s)][0][0]] * FRAME[(ax, s)][0][1], P[:, FRAME[(ax, s)][1][0]] * FRAME[(ax, s)][1][1]], 1); order = [(2, 1), (2, -1), (0, 1), (0, -1), (1, 1), (1, -1)]
    def put(P, nn, tri, face, want):
        nonlocal n0
        P = np.asarray(P, float); tri = np.asarray(tri, int); a = P[tri]; g = np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) @ np.asarray(want, float); tri = np.where((g < 0)[:, None], tri[:, ::-1], tri)
        V.append(P); N.append(np.asarray(nn, float)); U.append(uvof(*face, P)); T.append(tri + n0); S.append(np.full(len(tri), order.index(face))); n0 += len(P)
    for ax, s in order:
        if (ax, s) in skip: continue
        (iu, su), (iv, sv) = FRAME[(ax, s)]; a = np.linspace(-1, 1, div[iu] + 1) * (H[iu] - r); b = np.linspace(-1, 1, div[iv] + 1) * (H[iv] - r); A, B = np.meshgrid(a, b, indexing='ij'); P = np.zeros((A.size, 3)); P[:, iu] = A.ravel(); P[:, iv] = B.ravel(); P[:, ax] = s * H[ax]
        i, j = np.meshgrid(np.arange(div[iu]), np.arange(div[iv]), indexing='ij'); q = (i * (div[iv] + 1) + j).ravel(); m = div[iv] + 1; e = np.zeros(3); e[ax] = s; put(P, np.tile(e, (len(P), 1)), np.concatenate([np.stack([q, q + m, q + m + 1], 1), np.stack([q, q + m + 1, q + 1], 1)]), (ax, s), e)
    if r > 0:
        for a1, a2, ed in ((2, 0, 1), (2, 1, 0), (0, 1, 2)):          # the edge belongs to the first face: front and back own all four of theirs
            for s1 in (1, -1):
                for s2 in (1, -1):
                    if (a1, s1) in skip or (a2, s2) in skip: continue
                    t = np.linspace(-1, 1, div[ed] + 1) * (H[ed] - r); k = len(t); P = np.zeros((2 * k, 3)); NN = np.zeros((2 * k, 3)); P[:, ed] = np.tile(t, 2); P[:k, a1] = s1 * H[a1]; P[:k, a2] = s2 * (H[a2] - r); P[k:, a1] = s1 * (H[a1] - r); P[k:, a2] = s2 * H[a2]; NN[:k, a1] = s1; NN[k:, a2] = s2
                    i = np.arange(k - 1); e = np.zeros(3); e[a1] = s1; e[a2] = s2; put(P, NN, np.concatenate([np.stack([i, i + 1, i + k + 1], 1), np.stack([i, i + k + 1, i + k], 1)]), (a1, s1), e)
        for sx in (1, -1):
            for sy in (1, -1):
                for sz in (1, -1):
                    if (0, sx) in skip or (1, sy) in skip or (2, sz) in skip: continue
                    g = np.array([sx, sy, sz], float); P = np.array([g * (H - r * (np.arange(3) != a)) for a in range(3)]); put(P, np.eye(3) * g, [[0, 1, 2]], (2, sz), g)
    if not V: return done(Mesh(), mat)
    m = Mesh(np.concatenate(V) + np.asarray(at, float), np.concatenate(T), np.concatenate(N), np.concatenate(U)[:, ::-1] if turn else np.concatenate(U)); ar = None
    if art is not None: ar = {order.index(FACES[k]): a for k, a in art.items()} if isinstance(art, dict) else {0: art}
    return done(m, mat, np.concatenate(S), keep, ar, dens, uvo)


def lathe(prof, mat, n=16, axis='y', angle=32, caps=(0, 0), arc=360.0, a0=0.0, at=(0, 0, 0), keep=None, dens=1.0, uvo=None, art=None):
    """Turns (radius, height) points about an axis; going up the profile, the outside is on the right."""
    pr = np.asarray(prof, float); n = seg(n) if arc > 359 else max(2, seg(n)); t = np.radians(a0) + np.linspace(0, np.radians(arc), n + 1); rm = max(pr[:, 0].max(), 1e-3); L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pr, axis=0), axis=1))]); k = len(pr)
    P = np.stack([np.outer(np.sin(t), pr[:, 0]), np.tile(pr[:, 1], (n + 1, 1)), np.outer(np.cos(t), pr[:, 0])], -1).reshape(-1, 3); U = np.stack([np.repeat((t - t.mean()) * rm, k), np.tile(L, n + 1)], 1)
    i, j = np.meshgrid(np.arange(n), np.arange(k - 1), indexing='ij'); q = (i * k + j).ravel(); f = np.concatenate([np.stack([q, q + k, q + k + 1], 1), np.stack([q, q + k + 1, q + 1], 1)]); m = smooth(Mesh(P, f, None, U), angle); S = [np.zeros(len(m.f), int)]; ms = [m]
    for on, i, s in ((caps[0], 0, -1), (caps[1], -1, 1)):
        if on and pr[i, 0] > 1e-6:
            c = np.stack([pr[i, 0] * np.sin(t[:n]), np.full(n, pr[i, 1]), pr[i, 0] * np.cos(t[:n])], 1); f = np.array([(0, j, j + 1) for j in range(1, n - 1)]).reshape(-1, 3); ms.append(Mesh(c, f if s > 0 else f[:, ::-1], np.tile([0, s, 0], (n, 1)), c[:, [0, 2]] * [1, -s])); S.append(np.full(len(f), 1 if s < 0 else 2))
    m = join(ms); m = m.rot('z', -90) if axis == 'x' else m.rot('x', 90) if axis == 'z' else m; return done(m.at(*at), mat, np.concatenate(S), keep, art, dens, uvo)


def cyl(r, h, mat, n=16, axis='y', bev=0.0, r2=None, caps=(1, 1), at=(0, 0, 0), keep=None, dens=1.0, uvo=None, art=None):
    """Centred cylinder or cone."""
    r2 = r if r2 is None else r2; b = bev if K.lod == 0 else 0
    pr = [(r, -h / 2), (r2, h / 2)] if b <= 0 else ([(r - b, -h / 2), (r, -h / 2 + b)] if caps[0] else [(r, -h / 2)]) + ([(r2, h / 2 - b), (r2 - b, h / 2)] if caps[1] else [(r2, h / 2)])
    return lathe(pr, mat, n, axis, 50 if b > 0 else 32, caps, at=at, keep=keep, dens=dens, uvo=uvo, art=art)


def ball(r, mat, n=12, m=8, at=(0, 0, 0), squash=(1, 1, 1), a=(-90, 90), keep=None):
    m = m if K.lod == 0 else max(3, m // 2); t = np.radians(np.linspace(a[0], a[1], m + 1)); q = lathe(np.stack([np.maximum(r * np.cos(t), 0), r * np.sin(t)], 1), mat, n, 'y', 180, keep=keep); return q.scale(*squash).at(*at) if len(q.f) else q


def frames(p, up=(0, 1, 0), closed=False):
    """Tangent, side and up vectors along a path by parallel transport."""
    p = np.asarray(p, float); T = norm((np.roll(p, -1, 0) - np.roll(p, 1, 0)) if closed else np.concatenate([p[1:2] - p[:1], norm(p[1:-1] - p[:-2]) + norm(p[2:] - p[1:-1]), p[-1:] - p[-2:-1]])); u = np.asarray(up, float); u = u - T[0] * (u @ T[0])
    if np.linalg.norm(u) < 1e-3: u = np.cross(T[0], [1, 0.3, 0.2])
    u = norm(u); U = [u]
    for i in range(1, len(p)):
        a, b = T[i - 1], T[i]; x = np.cross(a, b); s = np.linalg.norm(x)
        if s > 1e-9: u = rotm(x / s, np.degrees(np.arctan2(s, a @ b))) @ u
        u = norm(u - b * (u @ b)); U.append(u)
    U = np.array(U); return T, np.cross(U, T), U


def sweep(path, sect, mat, up=(0, 1, 0), closed=False, csect=True, angle=40, scale=None, caps=(1, 1), miter=True, keep=None, dens=1.0, uvo=None, fixed=False, turn=False, twist=None):
    """Runs a section given in (side, up) along a path: u along the path, v round the section. fixed keeps `up` as given. An open section makes a sheet (outer side only)."""
    p = np.asarray(path, float); s = np.asarray(sect, float); T, S, U = frames(p, up, closed); n = len(p)
    if fixed: U = norm(np.asarray(up, float) - T * (T @ np.asarray(up, float))[:, None]); S = np.cross(U, T)
    if closed and not fixed: T2, S2, U2 = frames(np.vstack([p, p[:1]]), up); tw = np.arctan2(U2[-1] @ S[0], U2[-1] @ U[0]); a = -tw * np.arange(n) / n; c, d = np.cos(a)[:, None], np.sin(a)[:, None]; U, S = U * c + S * d, S * c - U * d
    if twist is not None: a = np.radians(np.asarray(twist, float))[:, None]; U, S = U * np.cos(a) + S * np.sin(a), S * np.cos(a) - U * np.sin(a)
    k = np.ones((n, 2)) if scale is None else np.asarray(scale, float).reshape(n, -1) * np.ones((1, 2))
    if csect: s = ccw(s)
    P = p[:, None] + S[:, None] * (s[None, :, :1] * k[:, None, :1]) + U[:, None] * (s[None, :, 1:] * k[:, None, 1:])
    if miter and n > 2:                       # stretch sections at bends so straight runs keep their width
        for i in range(0 if closed else 1, n if closed else n - 1):
            a, b = norm(p[i] - p[i - 1]), norm(p[(i + 1) % n] - p[i]); c = np.sqrt(max((1 + a @ b) / 2, 0.2)); x = norm(np.cross(a, b)) if np.linalg.norm(np.cross(a, b)) > 1e-6 else None
            if x is None: continue
            o = norm(np.cross(x, T[i])); q = P[i] - p[i]; P[i] = p[i] + q + np.outer(q @ o * (1 / c - 1), o)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.vstack([p, p[:1]]) if closed else p, axis=0), axis=1))]); W = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.vstack([s, s[:1]]) if csect else s, axis=0), axis=1))])
    if closed: P = np.concatenate([P, P[:1]], 0)
    if csect: P = np.concatenate([P, P[:, :1]], 1)
    a, b = P.shape[:2]; uv = np.stack(np.meshgrid(L, W, indexing='ij'), -1).reshape(-1, 2); i, j = np.meshgrid(np.arange(a - 1), np.arange(b - 1), indexing='ij'); q = (i * b + j).ravel(); f = np.concatenate([np.stack([q, q + b, q + b + 1], 1), np.stack([q, q + b + 1, q + 1], 1)])
    m = smooth(Mesh(P.reshape(-1, 3), f[:, ::-1], None, uv[:, ::-1] if turn else uv), angle); ms, sc = [m], [np.zeros(len(m.f), int)]
    if csect and not closed and len(s) > 2:
        v2, f2 = tri2d(s)
        for on, i, sg in ((caps[0], 0, -1), (caps[1], -1, 1)):
            if not on: continue
            q = p[i] + np.outer(v2[:, 0] * k[i, 0], S[i]) + np.outer(v2[:, 1] * k[i, 1], U[i]); nn = T[i] * sg; g = np.cross(q[f2[0, 1]] - q[f2[0, 0]], q[f2[0, 2]] - q[f2[0, 0]]) @ nn; ms.append(Mesh(q, f2 if g > 0 else f2[:, ::-1], np.tile(nn, (len(q), 1)), v2 * [sg * np.sign(g) * sg, 1])); sc.append(np.full(len(f2), 1 if sg < 0 else 2))
    return done(join(ms), mat, np.concatenate(sc), keep, None, dens, uvo)


def tube(path, r, mat, n=8, closed=False, caps=(1, 1), up=(0, 1, 0), keep=None, dens=1.0, scale=None, uvo=None):
    return sweep(path, circle(r, seg(n, 4), a0=180.0 / seg(n, 4)), mat, up, closed, True, 62 if seg(n, 4) > 4 else 100, scale, caps, True, keep, dens, uvo)


def bent(pts, r=0.05, step=22.5):
    """3D polyline with rounded corners: (x, y, z[, radius])."""
    step = step * (1 if K.lod == 0 else 2 if K.lod == 1 else 4); q = [np.array(p[:3], float) for p in pts]; out = [q[0]]
    for i in range(1, len(q) - 1):
        rr = pts[i][3] if len(pts[i]) > 3 else r; a, b = q[i - 1] - q[i], q[i + 1] - q[i]; la, lb = np.linalg.norm(a), np.linalg.norm(b); a, b = a / la, b / lb; th = np.arccos(np.clip(a @ b, -1, 1))
        if np.pi - th < 0.02 or rr <= 0: out.append(q[i]); continue
        t = min(rr / np.tan(th / 2), 0.49 * la, 0.49 * lb); k = max(1, int(np.ceil(np.degrees(np.pi - th) / step))); s, e = q[i] + a * t, q[i] + b * t; rr = t * np.tan(th / 2); c = q[i] + norm(a + b) * rr / np.sin(th / 2); x, y = norm(s - c), None; w = e - c; y = norm(w - x * (w @ x))
        for j in range(k + 1): g = (np.pi - th) * j / k; out.append(c + rr * (x * np.cos(g) + y * np.sin(g)))
    out.append(q[-1]); return np.array(out)


def plate(outline, depth, mat, r=0.0015, holes=(), back=True, at=(0, 0, 0), keep=None, art=None, dens=1.0, uvo=None, angle=40, sides=True, turn=False, small_holes=True):
    """Flat piece cut from sheet or board: outline in x, y, thickness along z, front at +depth / 2."""
    out = ccw(outline); r = min(r, depth * 0.45) if K.lod == 0 else 0.0; hs = [ccw(h) for h in holes] if K.lod == 0 or not small_holes else [ccw(h) for h in holes if K.lod < 2 and np.ptp(np.asarray(h), axis=0).max() > 0.12 * K.size]; h2 = depth / 2; ms, sc = [], []
    v, f = tri2d(inset(out, r) if r else out, [inset(h, -r) if r else h for h in hs])
    for on, z, s in ((True, h2, 1), (back, -h2, -1)):
        if on: ms.append(Mesh(np.column_stack([v, np.full(len(v), z)]), f if s > 0 else f[:, ::-1], np.tile([0, 0, s], (len(v), 1)), (v * [s, 1])[:, ::-1] if turn else v * [s, 1])); sc.append(np.full(len(f), 0 if s > 0 else 1))
    for l, sg in ([(out, 1)] + [(h, -1) for h in hs]) if sides else []:
        n = len(l); j = (np.arange(n) + 1) % n; T = norm(np.roll(l, -1, 0) - np.roll(l, 1, 0)); n2 = np.stack([T[:, 1], -T[:, 0]], 1) * sg; en = norm(np.stack([(l[j] - l)[:, 1], -(l[j] - l)[:, 0]], 1)) * sg; soft = np.einsum('ij,ij->i', en, np.roll(en, 1, 0)) > np.cos(np.radians(angle))
        na = np.where(soft[:, None], n2, en); nb = np.where(soft[j][:, None], n2[j], en); l0 = inset(l, r * sg) if r else l; L = np.concatenate([[0], np.cumsum(np.linalg.norm(l[j] - l, axis=1))]); rows = ([(l0, h2, 1.0)] if r else []) + [(l, h2 - r, 0.0), (l, -h2 + (r if back else 0), 0.0)] + ([(l0, -h2, -1.0)] if r and back else [])
        V, N, U, F = [], [], [], []
        for p, z, w in rows:
            for q, nn, uu in ((p, na, L[:-1]), (p[j], nb, L[1:])): V.append(np.column_stack([q, np.full(n, z)])); N.append(np.column_stack([nn * np.sqrt(max(1 - w * w, 0)), np.full(n, w)])); U.append(np.stack([uu, np.full(n, z)], 1))
        for k in range(len(rows) - 1): a0, a1, b0, b1 = [(2 * k + e) * n + np.arange(n) for e in range(4)]; t = [np.stack([a0, b0, b1], 1), np.stack([a0, b1, a1], 1)]; F += t if sg > 0 else [x[:, ::-1] for x in t]
        F = np.concatenate(F); ms.append(Mesh(np.concatenate(V), F, np.concatenate(N), np.concatenate(U))); sc.append(np.full(len(F), 2))
    return done(join(ms).at(*at), mat, np.concatenate(sc), keep, art, dens, uvo)


def surface(P, mat, uv=None, closed=(False, False), angle=40, thick=0.0, rim=True, keep=None, dens=1.0, uvo=None, back=None, art=None):
    """Sheet from an (nu, nv, 3) grid, seen from the side where u x v points. thick > 0 adds the back and the edge of the sheet."""
    P = np.asarray(P, float); Q = np.concatenate([P, P[:1]], 0) if closed[0] else P; Q = np.concatenate([Q, Q[:, :1]], 1) if closed[1] else Q; a, b = Q.shape[:2]
    if uv is None: L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(Q, axis=0), axis=-1).mean(1))]); W = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(Q, axis=1), axis=-1).mean(0))]); uv = np.stack(np.meshgrid(L, W, indexing='ij'), -1)
    i, j = np.meshgrid(np.arange(a - 1), np.arange(b - 1), indexing='ij'); q = (i * b + j).ravel(); f = np.concatenate([np.stack([q, q + b, q + b + 1], 1), np.stack([q, q + b + 1, q + 1], 1)]); m = smooth(Mesh(Q.reshape(-1, 3), f, None, np.asarray(uv).reshape(-1, 2)), angle); ms, sc = [m], [np.zeros(len(m.f), int)]
    if thick > 0:
        g = smooth(Mesh(Q.reshape(-1, 3), f, None, None), 180); N = np.zeros((a * b, 3)); np.add.at(N, g.f.ravel(), g.n[g.f.ravel()]) if len(g.v) == a * b else None
        if len(g.v) != a * b: e = np.cross(np.gradient(Q, axis=0), np.gradient(Q, axis=1)); N = e.reshape(-1, 3)
        N = norm(N); B = Q.reshape(-1, 3) - N * thick; k = smooth(Mesh(B, f[:, ::-1], None, np.asarray(uv).reshape(-1, 2) * [-1, 1]), angle); ms.append(k); sc.append(np.full(len(k.f), 1))
        if rim and K.lod == 0:
            idx = np.arange(a * b).reshape(a, b); loops = ([idx[0, ::-1], idx[-1, :]] if not closed[0] else []) + ([idx[:, 0], idx[::-1, -1]] if not closed[1] else [])
            for l in loops: A = Q.reshape(-1, 3)[l]; C = B[l]; n = len(l); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(A, axis=0), axis=1))]); e = np.arange(n - 1); t = np.concatenate([np.stack([e, e + n, e + n + 1], 1), np.stack([e, e + n + 1, e + 1], 1)]); k = smooth(Mesh(np.concatenate([A, C]), t, None, np.concatenate([np.stack([s, 0 * s], 1), np.stack([s, 0 * s + thick], 1)])), angle); ms.append(k); sc.append(np.full(len(k.f), 2))
    return done(join(ms), mat, np.concatenate(sc), keep, art, dens, uvo)


def card(p0, p1, p2, p3, mat, uv=None, two=True, keep=None, div=(1, 1)):
    """Quad p0 (lower left) p1 (lower right) p2 (upper right) p3 (upper left); uv in metres unless given as four corners. two adds the back with its own normals."""
    p = [np.asarray(q, float) for q in (p0, p1, p2, p3)]; div = div if K.lod == 0 else (1, 1); s, t = np.meshgrid(np.linspace(0, 1, div[0] + 1), np.linspace(0, 1, div[1] + 1), indexing='ij'); B = lambda q: (1 - s)[..., None] * (1 - t)[..., None] * q[0] + s[..., None] * (1 - t)[..., None] * q[1] + s[..., None] * t[..., None] * q[2] + (1 - s)[..., None] * t[..., None] * q[3]
    w, h = np.linalg.norm(p[1] - p[0]), np.linalg.norm(p[3] - p[0]); U = B([np.array(q, float) for q in (uv or ((0, 0), (w, 0), (w, h), (0, h)))]); m = surface(B(p), mat, U, keep=keep); 
    if two and len(m.f): b = m.flip(); m = join([m, b])
    return m


def bolt(d=0.019, mat='hw_galv', washer=True, stud=0.0, n=6, keep=0):
    """Hex head on a washer, pointing along +z, seat at z = 0."""
    h = 0.65 * d; m = lathe([(0.98 * d, 0), (0.98 * d, 0.0025)], mat, 10, 'y', 30, (0, 1), keep=keep) if washer else Mesh(); z = 0.0025 if washer else 0
    b = lathe([(0.87 * d, 0), (0.87 * d, h * .86), (0.74 * d, h)], mat, n, 'y', 25, (0, 1), at=(0, z, 0), keep=keep); s = cyl(d * .5, stud, mat, 6, at=(0, z + h + stud / 2, 0), caps=(0, 1), keep=keep) if stud else Mesh(); return join([m, b, s]).rot('x', 90)


def bolts(places, d=0.019, mat='hw_galv', out=(0, 0, 1), **kw):
    """The same bolt at many points, heads along `out`."""
    b = bolt(d, mat, **kw)
    if not len(b.f): return b
    Z = norm(np.asarray(out, float)); X = norm(np.cross([0, 1, 0], Z)) if abs(Z[1]) < 0.9 else np.array([1.0, 0, 0]); b = b.frame(X, np.cross(Z, X), Z); return join([b.at(*p) for p in places])


def angle_iron(a, b, w, t, mat, up=(0, 1, 0), keep=None, w2=None):
    """L profile from a to b; the two legs point along +side and +up from the corner line."""
    w2 = w2 or w; s = [(0, 0), (w, 0), (w, t), (t, t), (t, w2), (0, w2)] if K.lod < 2 else [(0, 0), (w, 0), (t, t), (0, w2)]; return sweep([a, b], s, mat, up, angle=25, keep=keep, miter=False)


def ubar(a, b, w, h, t, mat, up=(0, 1, 0), keep=None):
    """Channel from a to b, web at the bottom, flanges along +up."""
    s = [(-w / 2, 0), (w / 2, 0), (w / 2, h), (w / 2 - t, h), (w / 2 - t, t), (-w / 2 + t, t), (-w / 2 + t, h), (-w / 2, h)] if K.lod < 2 else [(-w / 2, 0), (w / 2, 0), (w / 2, h), (-w / 2, h)]; return sweep([a, b], s, mat, up, angle=25, keep=keep, miter=False)


def board(l, w, t, mat, r=0.004, div=1, seed=0, keep=None, ends=True, dens=1.0):
    """Lumber along x, wide face up, grain along u; every board reads another stretch of the wood."""
    q = np.random.default_rng(abs(hash(('board', seed))) % (1 << 32)) if not isinstance(seed, int) else np.random.default_rng(seed + 77); return box(l, t, w, mat, r, (div, 1, 1), keep=keep, uvo=q.uniform(0, 7, 2), dens=dens)


def rng(*k):
    import zlib; return np.random.default_rng(zlib.crc32("/".join(map(str, k)).encode()))


# ---------------------------------------------------------------- props

class Node:
    def __init__(s, name, pivot, parent, rot, local): s.name, s.pivot, s.parent, s.local = name, np.asarray(pivot, float), parent, local; s.rot = np.eye(3) if rot is None else np.asarray(rot, float); s.parts = []


class Prop:
    """One level of detail of a prop. The first node carries the prop's own name; others are moving parts with their pivot at the hinge."""
    def __init__(s, name): s.name = name; s.nodes = {}; s.node(name)
    def node(s, name, pivot=(0, 0, 0), parent=None, rot=None, local=False):
        """local: meshes are given in the node's own frame, turned by rot at rest. Otherwise they are given in place."""
        if name not in s.nodes: s.nodes[name] = Node(name, pivot, parent, rot, local)
        return name
    def add(s, mesh, node=None):
        s.nodes[node or s.name].parts.append(mesh); return mesh
    def world(s, name):
        """Rotation and origin of a node in the prop."""
        n = s.nodes[name]; return n.rot, n.pivot
    def placed(s, name):
        n = s.nodes[name]; m = join(n.parts)
        if not len(m.f) or not n.local: return m
        m = m.copy(); m.v = m.v @ n.rot.T + n.pivot; m.n = m.n @ n.rot.T; return m
