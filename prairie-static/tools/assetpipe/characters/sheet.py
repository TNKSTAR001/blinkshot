"""Garment surfaces as patches of a regular grid with shared vertices, wrapped around a person and draped with the cloth solver.

Every patch has 4n+1 rows and columns, so the draped fine grid gives LOD0 (every 4th line) and LOD1 (every 8th) without a decimator, and the same
parameters carry folds from the fine grid into the normal map.
"""
import numpy as np
from scipy.spatial import ConvexHull
import scipy.sparse as sp
import native
import quick
import rig
from person import NB
from xform import *


class Sheet:
    def __init__(s): s.n = 0; s.patch = {}; s.K = 1

    def new(s, k): a = np.arange(s.n, s.n + k); s.n += k; return a

    def faces(s, step=1, names=None):
        out = []
        for k, p in s.patch.items():
            if names is None or k in names: a = p[::step, ::step]; out.append(np.stack([a[:-1, :-1], a[1:, :-1], a[1:, 1:], a[:-1, 1:]], -1).reshape(-1, 4))
        return np.concatenate(out)

    def pairs(s, dr, dc, names=None):
        """vertex pairs (r, c)-(r+dr, c+dc) inside patches; closed patches wrap around"""
        out = []
        for k, p in s.patch.items():
            if names is not None and k not in names: continue
            R, C = p.shape; closed = (p[:, 0] == p[:, -1]).all() and C > 2
            for sg in ((1,) if dr == 0 or dc == 0 else (1, -1)):
                d = dc * sg; a = p[:R - dr or None]; b = p[dr:]
                if closed: q = np.concatenate([b[:, :-1]] * 3, 1); i = np.arange(C - 1); out.append(np.stack([a[:, :-1], q[:, i + d + C - 1]], -1).reshape(-1, 2))
                elif d >= 0: out.append(np.stack([a[:, :C - d or None], b[:, d:]], -1).reshape(-1, 2))
                else: out.append(np.stack([a[:, -d:], b[:, :d]], -1).reshape(-1, 2))
        e = np.concatenate(out); e = e[e[:, 0] != e[:, 1]]; e = np.sort(e, 1); return np.unique(e, axis=0)

    def along(s, X, k, axis, ease):
        """pairs k steps apart along rows (axis 1) or columns (axis 0) with the length of the cloth between them"""
        E, L = [], []
        for p in s.patch.values():
            a = p if axis else p.T; closed = (a[:, 0] == a[:, -1]).all() and a.shape[1] > 2; d = np.linalg.norm(X[a[:, 1:]] - X[a[:, :-1]], axis=2) * (ease[a[:, 1:]] + ease[a[:, :-1]]) / 2; n = d.shape[1]
            if closed:
                if n < 3 * k: continue
                q = np.concatenate([a[:, :-1], a[:, :-1]], 1); c = np.concatenate([np.zeros((len(a), 1)), np.cumsum(np.concatenate([d, d], 1), 1)], 1); i = np.arange(n); E.append(np.stack([q[:, i], q[:, i + k]], -1).reshape(-1, 2)); L.append((c[:, i + k] - c[:, i]).ravel())
            else:
                if n < k: continue
                c = np.concatenate([np.zeros((len(a), 1)), np.cumsum(d, 1)], 1); E.append(np.stack([a[:, :-k], a[:, k:]], -1).reshape(-1, 2)); L.append((c[:, k:] - c[:, :-k]).ravel())
        if not E: return np.zeros((0, 2), int), np.zeros(0)
        E = np.sort(np.concatenate(E), 1); L = np.concatenate(L); k_ = E[:, 0] != E[:, 1]; E, L = E[k_], L[k_]; u, i = np.unique(E[:, 0].astype(np.int64) * (1 << 32) + E[:, 1], return_index=True); return E[i], L[i]

    def edges(s): return np.unique(np.concatenate([s.pairs(1, 0), s.pairs(0, 1)]), axis=0)


def refine(s, *arrays):
    """the same sheet with every grid step halved; arrays per vertex are carried over with a cubic through each grid line"""
    from scipy.interpolate import CubicSpline
    out = Sheet(); out.K = s.K * 2; out.n = s.n; mids = {}
    keys = []
    for p in s.patch.values(): keys += [np.stack([p[:, :-1].ravel(), p[:, 1:].ravel()], 1), np.stack([p[:-1].ravel(), p[1:].ravel()], 1)]
    k = np.sort(np.concatenate(keys), 1); code = np.unique(k[:, 0].astype(np.int64) * (1 << 32) + k[:, 1]); base = out.n; out.n += len(code)
    ident = lambda a, b: base + np.searchsorted(code, np.minimum(a, b).astype(np.int64) * (1 << 32) + np.maximum(a, b))
    for name, p in s.patch.items():
        R, C = p.shape; q = np.empty((2 * R - 1, 2 * C - 1), int); q[::2, ::2] = p; q[::2, 1::2] = ident(p[:, :-1], p[:, 1:]); q[1::2, ::2] = ident(p[:-1], p[1:]); q[1::2, 1::2] = out.new((R - 1) * (C - 1)).reshape(R - 1, C - 1); out.patch[name] = q
    res = []
    for x in arrays:
        y = np.zeros((out.n, *x.shape[1:])); y[:s.n] = x; done = np.zeros(out.n, bool); done[:s.n] = True
        for name, p in s.patch.items():
            q = out.patch[name]; R, C = p.shape; closed = (p[:, 0] == p[:, -1]).all(); z = x[p]; z = CubicSpline(np.arange(R), z, axis=0)(np.arange(2 * R - 1) / 2)
            if closed: z[:, -1] = z[:, 0]
            z = CubicSpline(np.arange(C), z, axis=1, bc_type='periodic' if closed else 'not-a-knot')(np.arange(2 * C - 1) / 2); k = ~done[q]; y[q[k]] = z[k]; done[q] = True
        res.append(y)
    return (out, *res)


def relax(s, x, iters=8, w=.5, fixed=None):
    """smooth a sheet without letting it shrink much (Taubin)"""
    e = s.edges(); n = s.n; A = sp.coo_matrix((np.ones(len(e) * 2), (np.r_[e[:, 0], e[:, 1]], np.r_[e[:, 1], e[:, 0]])), shape=(n, n)).tocsr(); A = sp.diags(1 / np.asarray(A.sum(1)).ravel()) @ A; k = np.ones(n) if fixed is None else 1.0 - fixed
    k = k[:, None] if x.ndim > 1 else k
    for _ in range(iters): x = x + w * k * (A @ x - x); x = x - (w + .03) * k * (A @ x - x)
    return x


def border(s):
    """vertices on open edges"""
    f = s.faces(); e = np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 3]], f[:, [3, 0]]]); e = np.sort(e, 1); u, c = np.unique(e, axis=0, return_counts=True); b = np.zeros(s.n, bool); b[u[c == 1]] = True; return b


def upsample(s, x, K0, K1, names=None):
    """values on every (K1/K0)-th line of the fine grid -> all lines, cubic along rows and columns"""
    from scipy.interpolate import CubicSpline
    f = K1 // K0; out = x.copy(); done = np.zeros(s.n, bool)
    for p in s.patch.values():
        a = p[::f, ::f]; R, C = p.shape; r, c = np.arange(0, R, f), np.arange(0, C, f); closed = (p[:, 0] == p[:, -1]).all(); y = x[a]; y = CubicSpline(r, y, axis=0)(np.arange(R)); y = CubicSpline(c, y, axis=1, bc_type='periodic' if closed else 'not-a-knot')(np.arange(C)); k = ~done[p]; out[p[k]] = y[k]; done[p] = True
    return out


class Form:
    """the body as a dress form: rings of points around trunk, arms and legs"""
    def __init__(s, person, v=None):
        s.p = person; s.v = (person.v_rest if v is None else v)[:NB].astype(np.float32); t = quick.tris(person.faces); s.t = t; arm = person.share('LeftShoulder*', 'RightShoulder*', '*Arm*', '*Hand') if False else sum(person.W[:NB, k] for k, n in enumerate(rig.NAMES) if any(m in n for m in ('Arm', 'Hand', 'Thumb', 'Index', 'Middle', 'Ring', 'Little')))
        leg = sum(person.W[:NB, k] for k, n in enumerate(rig.NAMES) if any(m in n for m in ('Leg', 'Foot', 'Toes'))); fa, fl = arm[t].mean(1), leg[t].mean(1); left = s.v[t].mean(1)[:, 0] > 0
        s.trunk = native.Bvh(s.v, t[fa < .55]); s.arm = [native.Bvh(s.v, t[(fa > .2) & (left == k)]) for k in (True, False)]; s.leg = [native.Bvh(s.v, t[(fl > .3) & (left == k)]) for k in (True, False)]; s.all = native.Bvh(s.v, t)

    def ring(s, bvh, c, ax, ref, n=96, reach=.6):
        """outline of a body part in the plane through c: points at n even angles, angle 0 toward ref, turning around ax"""
        ax = norm(ax); a = norm(ref - ax * np.dot(ref, ax)); b = np.cross(ax, a); th = np.arange(n) * 2 * np.pi / n; d = np.cos(th)[:, None] * a + np.sin(th)[:, None] * b; t, u = bvh.cast(c + d * reach, -d, reach); r = np.where(t >= 0, reach - u[:, 2], np.nan)
        if np.isnan(r).any(): ok = ~np.isnan(r); r = np.interp(th, th[ok], r[ok], period=2 * np.pi)
        return r, d


def outline(r, d, n, hull=True, extra=None):
    """radii along directions -> n+1 points evenly spaced along the (convex) outline, the first at direction 0"""
    m = len(r); th = np.arange(m) * 2 * np.pi / m; P = np.stack([r * np.cos(th), r * np.sin(th)], 1)
    if hull:
        h = ConvexHull(P if extra is None else np.concatenate([P, extra])); H = (P if extra is None else np.concatenate([P, extra]))[h.vertices]
        # radius of the hull along each of many directions
        th = np.arange(720) * 2 * np.pi / 720; D = np.stack([np.cos(th), np.sin(th)], 1); nx = h.equations[:, :2]; off = -h.equations[:, 2]; k = D @ nx.T; r = np.where(k > 1e-6, off / np.maximum(k, 1e-6), 1e9).min(1); P = D * r[:, None]
    Q = np.concatenate([P, P[:1]]); L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(Q, axis=0), axis=1))]); u = np.linspace(0, L[-1], n + 1); return np.stack([np.interp(u, L, Q[:, 0]), np.interp(u, L, Q[:, 1])], 1), L[-1]


def wrap(x, edges, bvh, gap, fixed, iters=60, pull=.5, hold=0.0, n=None):
    """let the sheet contract over the body like a stocking kept at a distance: a smooth start with evenly spread lines"""
    n = len(x); A = sp.coo_matrix((np.ones(len(edges) * 2), (np.r_[edges[:, 0], edges[:, 1]], np.r_[edges[:, 1], edges[:, 0]])), shape=(n, n)).tocsr(); deg = np.asarray(A.sum(1)).ravel(); D = sp.diags(1 / np.maximum(deg, 1)); A = D @ A; x0 = x.copy(); free = ~fixed; tri = bvh.t; v = bvh.v; fn = norm(np.cross(v[tri[:, 1]] - v[tri[:, 0]], v[tri[:, 2]] - v[tri[:, 0]]))
    gap = np.broadcast_to(gap, n)
    for it in range(iters):
        y = x + pull * (A @ x - x); y = y + hold * (x0 - y); y[fixed] = x0[fixed]; t, b, d = bvh.closest(y, .3); q = (v[tri[t]] * b[:, :, None]).sum(1); dirn = np.where((np.abs(d) > 1e-4)[:, None], (y - q) / np.where(np.abs(d) < 1e-9, 1e-9, d)[:, None], fn[t]); k = free & (d < gap); y[k] = q[k] + dirn[k] * gap[k, None]; x = y
    return x


class Drape:
    """cloth constraints for a sheet and the loop that settles it"""
    def __init__(s, sh, x, rest_u=1.0, rest_v=1.0, stretch=1e-8, bend=(2e-5, 2e-5), shear=4e-7, mass=.35, rest_x=None, wrinkle=0.0, seed=1):
        X = x if rest_x is None else rest_x; s.sh = sh; L = lambda e: np.linalg.norm(X[e[:, 0]] - X[e[:, 1]], axis=1); ru, rv = np.broadcast_to(rest_u, sh.n), np.broadcast_to(rest_v, sh.n); m = lambda a, e: (a[e[:, 0]] + a[e[:, 1]]) / 2
        U, V = sh.pairs(0, 1), sh.pairs(1, 0); D = sh.pairs(1, 1); C, R, Cs, Cc = [], [], [], []

        def add(e, r, cs, cc): C.append(e); R.append(r); Cs.append(np.full(len(e), cs)); Cc.append(np.full(len(e), cc))
        add(U, L(U) * m(ru, U), stretch, stretch); add(V, L(V) * m(rv, V), stretch, stretch); r = L(D); add(D, r * (m(ru, D) + m(rv, D)) / 2, shear, shear)
        # pairs further apart: never longer than the cloth between them (keeps a long sleeve from stretching like rubber), and pushing back when it folds
        for k, cb in zip((2, 4, 8, 16), tuple(bend) + (None,) * (4 - len(bend))):
            for axis in (0, 1):
                e, r = sh.along(X, k, axis, ru if axis else rv)
                if len(e): add(e, r, stretch * k, -1.0 if cb is None else cb)
        s.c = np.ascontiguousarray(np.concatenate(C), np.int32); s.rest = np.concatenate(R).astype(np.float32); s.cs = np.concatenate(Cs).astype(np.float32); s.cc = np.concatenate(Cc).astype(np.float32); s.x = np.ascontiguousarray(x, np.float32).copy(); s.vel = np.zeros_like(s.x)
        area = np.zeros(sh.n); f = sh.faces(); a = np.linalg.norm(np.cross(X[f[:, 2]] - X[f[:, 0]], X[f[:, 3]] - X[f[:, 1]]), axis=1) / 2
        for k in range(4): np.add.at(area, f[:, k], a / 4)
        s.im = (1 / np.maximum(area * mass, 1e-9)).astype(np.float32); s.cache = np.full(sh.n, -1, np.int32); s.pin = s.x.copy(); s.pink = np.zeros(sh.n, np.float32); s.lay = np.zeros(sh.n, np.float32)
        sk = np.full((sh.n, 4), 0, np.int32)
        for b, p in enumerate(sh.patch.values()): r, c = np.indices(p.shape); sk[p] = np.stack([np.full(p.shape, b), r, c, np.full(p.shape, 6)], -1)
        s.skip = np.ascontiguousarray(sk, np.int32)
        if wrinkle: s.x += (native.noise(X, 14.0, 2, seed=seed)[:, None] * norm(X - X.mean(0)) * wrinkle).astype(np.float32)

    def run(s, bvh, frames=30, body1=None, **kw):
        """body1(f): body vertices at the end of frame share f (0..1), or None while the body stands still"""
        d = dict(substeps=16, damping=2.0, thickness=.0035, friction=.5, self_radius=0.0, self_every=4, collide_every=3); d.update(kw)
        for f in range(frames):
            b1 = None if body1 is None else body1((f + 1) / frames); b1 = None if b1 is None else np.ascontiguousarray(b1, np.float32)
            native.cloth(s.x, s.vel, s.im, s.c, s.rest, s.cs, s.cc, None, None, bvh, b1, s.lay, s.skip, s.pin if s.pink.any() else None, s.pink if s.pink.any() else None, s.cache, **d)
        return s.x
