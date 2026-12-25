"""The leaf atlas: short branches of every tree in the district, modelled leaf by leaf from photographed leaves and baked to cards.

veg_leaves_a.png (colour, cover), veg_leaves_n.jpg, veg_leaves_m.png (r 0, g occlusion, b light that comes through, a smoothness), 2048 x 2048,
4 x 4 cells. A cell shows a branch that starts in the middle of its lower edge and grows up; CELLS says which is which and how many metres it is wide."""
import numpy as np
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from vkit import *
from ptex import lin, srgb, lum, blur, bleed, Out, spectral
import decals

SS, PX = 3, 512
# name: (cell, metres across, builder kind, seed)
CELLS = {"cottonwood_a": (0, 0.92), "cottonwood_b": (1, 0.92), "cottonwood_c": (2, 0.92), "twig_a": (3, 1.0), "elm_a": (4, 0.74), "elm_b": (5, 0.74), "elm_c": (6, 0.74), "twig_b": (7, 1.0),
         "hackberry_a": (8, 0.80), "hackberry_b": (9, 0.80), "shrub_a": (10, 0.55), "shrub_b": (11, 0.55), "cedar_a": (12, 0.62), "cedar_b": (13, 0.62), "cedar_c": (14, 0.62), "cottonwood_torn": (15, 0.92)}


def rect(name, pad=0.004):
    """u0 v0 u1 v1, v up, a little inside the cell."""
    c = CELLS[name][0]; x, y = c % 4 / 4, 1 - (c // 4 + 1) / 4; return np.array([x + pad / 4, y, x + 0.25 - pad / 4, y + 0.25 - pad / 4])


_LEAF = None


def photos():
    """One strip with the leaf blades: image (h,w,4) linear, and for each the u range and its width over length."""
    global _LEAF
    if _LEAF is None:
        out, info, x = [], [], 0; src = [l for l in decals.leaf_cutouts()]; src[4] = tuple(c[:, :int(c.shape[1] * 0.60)] for c in src[4])
        for rgb, a in src:
            wide = (a > 0.5).sum(1); k = np.nonzero(wide > wide.max() * 0.16)[0]; rgb, a = rgb[k[0]:k[-1] + 1], a[k[0]:k[-1] + 1]; c = np.nonzero((a > 0.5).sum(0) > 2)[0]; rgb, a = rgb[:, c[0]:c[-1] + 1], a[:, c[0]:c[-1] + 1]; h, w = a.shape
            from PIL import Image
            q = np.dstack([rgb, a]); W = 200; q = np.stack([np.asarray(Image.fromarray(q[..., i].astype(F)).resize((W, 256), Image.BICUBIC)) for i in range(4)], -1); m = lum(q[..., :3])[q[..., 3] > 0.6]; q[..., :3] = np.clip(q[..., :3] / m.mean(), 0.2, 2.5); mid = np.median(q[q[..., 3] > 0.6][:, :3], 0); q[..., :3] = q[..., :3] / mid
            out.append(q); info.append((x, x + W, w / h)); x += W
        _LEAF = (np.concatenate(out, 1), [(a / x, b / x, r) for a, b, r in info])
    return _LEAF


class Branch:
    """Collects wood and leaves of one cell. Wood carries its colour in the vertices, leaves an index into the photographs."""

    def __init__(self, *seed): self.r = rng("branch", *seed); self.leaf, self.wood = Geo(), Geo(); self.lc, self.wc = [], []

    def twig(self, path, r0, r1, colour, sides=5):
        path = np.asarray(path, float); g = np.linspace(0, 1, len(path)); before = self.wood.triangles; self.wood.tube(path, r0 + (r1 - r0) * g, sides, (1, 1, 1, 1)); self.wc.append(np.repeat(np.asarray(colour, float)[None], self.wood.triangles - before, 0))

    def leaves(self, at, along, face, length, width, colour, fold=0.35, curl=0.5, which=(0, 1, 2), rows=5):
        """Blades that start at 'at' and point along; colour (n,3) linear."""
        n = len(at); _, info = photos(); k = self.r.choice(which, n); u0, u1 = (np.array([info[j][i] for j in k]) for i in (0, 1)); length, width, fold, curl = (np.broadcast_to(np.asarray(x, float), (n,)) for x in (length, width, fold, curl)); along = unit(along); face = unit(face - along * (face * along).sum(-1, keepdims=True)); side = np.cross(along, face); P, N, T = [], [], []; p = np.asarray(at, float).copy(); d = along.copy(); f = face.copy()
        for i in range(rows):
            v = i / (rows - 1)
            for u in (-1, 0, 1): P.append(p + side * (u * width / 2 * np.cos(fold))[:, None] + f * (abs(u) * width / 2 * np.sin(fold))[:, None]); N.append(unit(f - side * (u * np.sin(fold))[:, None])); T.append(np.stack([u0 + (u1 - u0) * (0.5 + 0.485 * u), np.full(n, v)], -1))
            q = curl / (rows - 1); p = p + d * (length / (rows - 1))[:, None]; d, f = unit(d * np.cos(q)[:, None] - f * np.sin(q)[:, None]), unit(f * np.cos(q)[:, None] + d * np.sin(q)[:, None])
        m = len(P); P, N, T = (np.stack(x, 1).reshape(-1, x[0].shape[-1]) for x in (P, N, T)); q = np.array([(r * 3 + c, r * 3 + c + 1, (r + 1) * 3 + c + 1, r * 3 + c, (r + 1) * 3 + c + 1, (r + 1) * 3 + c) for r in range(rows - 1) for c in (0, 1)]).reshape(-1, 3)
        self.leaf.add(P, N, T, (1, 1, 1, 1), (q[None] + np.arange(n)[:, None, None] * m).reshape(-1, 3)); self.lc.append(np.repeat(np.asarray(colour, float), len(q), 0))

    def bake(self, metres, smooth=(0.4, 0.22), under=(1.12, 1.08, 1.2), through=0.85, px=PX):
        """To (rgb, alpha, normal, occlusion, translucency, smoothness), px square."""
        fit = np.concatenate([g.arrays()[0] for g in (self.wood, self.leaf)]); fit = min(0.485 * metres / np.percentile(np.abs(fit[:, 0]), 99.7), 0.975 * metres / np.percentile(fit[:, 1], 99.7)); fit = min(fit, 1.18)   # fills the cell without being cut
        n = px * SS; k = n / metres * fit; R = Raster(n, n); R.n = np.zeros(n * n, F); img, _ = photos(); parts = []; first = 0
        for g in (self.wood, self.leaf):
            p, nr, t, c, i = g.arrays(); q = np.stack([p[:, 0] * k + n / 2, n - 2 - p[:, 1] * k, p[:, 2] * k], -1); parts.append((q, nr, t, i, first)); first += len(i)
        leaf_from = parts[1][4]; q, nr, t, i, f = parts[0]
        if len(i): R.draw(q, i, f)
        q, nr, t, i, f = parts[1]
        if len(i): R.draw(q, i, f, keep=lambda id_, a, b: texel(img[..., 3:], t[i[id_, 0]] * (1 - a - b)[:, None] + t[i[id_, 1]] * a[:, None] + t[i[id_, 2]] * b[:, None])[:, 0] > 0.5)
        o = len(parts[0][0]); P = np.concatenate([parts[0][0], parts[1][0]]); tri = np.concatenate([parts[0][3], parts[1][3] + o]); N = np.concatenate([parts[0][1], parts[1][1]]); T = np.concatenate([parts[0][2], parts[1][2]]); hit = R.hit; ids = R.t.reshape(n, n); is_leaf = hit & (ids >= leaf_from); col = R.per_triangle(np.concatenate([np.concatenate(self.wc) if self.wc else np.zeros((0, 3)), np.concatenate(self.lc) if self.lc else np.zeros((0, 3))]).astype(F)); nn = R.attribute(tri, N); uv = R.attribute(tri, T); front = nn[..., 2] > 0; nn = np.where(front[..., None], nn, -nn)
        photo = texel(img[..., :3], uv.reshape(-1, 2)).reshape(n, n, 3); g = lum(photo)[..., None]; photo = photo * 0.35 + g * 0.65; back = is_leaf & ~front; rgb = np.where(is_leaf[..., None], col * photo ** 0.85, col * (0.75 + 0.5 * spectral(n, n, "tw", beta=1.2, lo=20, hi=400)[..., None].clip(-1, 1) * 0.5)); rgb = np.where(back[..., None], (rgb * 0.75 + col * 0.25) * np.asarray(under), rgb)
        if is_leaf.any(): dn = np.stack(np.gradient(blur(lum(photo), 1.2))[::-1], -1) * (-0.9, 0.9); nn[..., :2] += np.where(is_leaf[..., None], np.clip(dn * 3, -0.3, 0.3), 0)
        nn = nn / np.maximum(np.linalg.norm(nn, axis=-1, keepdims=True), 1e-6); nn[..., :2] *= 0.78; nn[..., 2] = np.sqrt(np.clip(1 - (nn[..., :2] ** 2).sum(-1), 0.12, 1))
        # Occlusion: how much of the neighbourhood stands in front, at three scales, in metres of depth.
        z = np.where(hit, R.z.reshape(n, n) / k, np.nan); zf = np.where(hit, z, 0); w = hit.astype(F); ao = np.ones((n, n), F)
        for m, amt in ((0.012, 0.35), (0.035, 0.42), (0.09, 0.34)): s = m * k / 2; lo = shrink(w, 2); a = blur(shrink(zf * w, 2), s / 2) / np.maximum(blur(lo, s / 2), 1e-3); cover = np.clip(blur(lo, s / 2) * 1.3, 0, 1); a, cover = (np.repeat(np.repeat(x, 2, 0), 2, 1) for x in (a, cover)); ao *= 1 - amt * np.clip((a - zf) / m, 0, 1) * cover
        layers = R.n.reshape(n, n); thick = np.where(is_leaf, through * 0.62 ** np.clip(layers - 1, 0, 4), 0.0); sm = np.where(is_leaf, smooth[0] * np.where(back, 0.7, 1.0), smooth[1]); A = shrink(w, SS); W = lambda x: shrink(x * (w[..., None] if x.ndim == 3 else w), SS) / np.maximum(A[..., None] if x.ndim == 3 else A, 1e-4)
        return dict(rgb=W(rgb), alpha=A, normal=W(nn), ao=W(ao), thin=W(thick), smooth=W(sm))


def curve(r, start, d0, length, n=9, droop=0.0, wander=0.1):
    p = [np.asarray(start, float)]; d = unit(d0)
    for i in range(n - 1): d = unit(d + r.normal(0, wander, 3) / np.sqrt(n) + np.array([0, -droop / n, 0])); p.append(p[-1] + d * length / (n - 1))
    return np.array(p)


def tint(r, n, base, light=0.18, warm=0.10, dead=0.03):
    """Leaf colours round a base: brightness, a drift between blue-green and yellow-green, now and then a yellow or brown one."""
    c = np.asarray(base, float)[None] * np.exp(r.normal(0, light, (n, 1))) * np.exp(r.normal(0, warm, (n, 1)) * np.array([[1.1, 0.25, -0.9]])); d = r.random(n); c[d < dead] = np.array([0.24, 0.17, 0.045]) * r.uniform(0.6, 1.2, ((d < dead).sum(), 1)); c[d < dead * 0.45] = np.array([0.12, 0.075, 0.035]) * r.uniform(0.6, 1.2, ((d < dead * 0.45).sum(), 1)); return c


def cottonwood(b, n=46, torn=0.0):
    """Coarse twig, leaves at the ends of long flat stalks that let them hang and turn every way."""
    r = b.r; bark = np.array([0.20, 0.165, 0.115]); main = curve(r, (0, 0, 0), (r.normal(0, .08), 1, 0), 0.72, 10, droop=0.12, wander=0.24); b.twig(main, 0.0042, 0.0018, bark); arms = [main]
    for i in range(10): t = 0.06 + 0.088 * i + r.uniform(-.03, .03); k = min(int(t * 9), 8); s = (1 if i % 2 else -1); d = unit(main[k + 1] - main[k]) * 0.75 + np.array([s * r.uniform(0.5, 0.95), 0.1, r.uniform(-0.6, 0.6)]); q = curve(r, main[k], d, r.uniform(0.24, 0.42) * (1 - 0.40 * t), 7, droop=0.22, wander=0.25); b.twig(q, 0.0024, 0.0013, bark * r.uniform(0.9, 1.2)); arms.append(q)
    at, al, fa = [], [], []; weights = np.array([len(a) * (1.5 if i == 0 else 1.0) for i, a in enumerate(arms)]); weights /= weights.sum()
    for _ in range(n):
        a = arms[r.choice(len(arms), p=weights)]; t = 1 - r.random() ** 1.25 * 0.86; x = t * (len(a) - 1); k = min(int(x), len(a) - 2); p = a[k] + (a[k + 1] - a[k]) * (x - k); d = unit(a[k + 1] - a[k]); o = unit(r.normal(size=3) + np.array([0, 0.25, 0.35])); st = r.uniform(0.045, 0.085); d1 = unit(d * 0.45 + o * 0.9 + np.array([0, -0.10, 0])); mid = p + d1 * st * 0.55; e = mid + unit(d1 + np.array([0, -0.75, 0])) * st * 0.5; b.twig([p, mid, e], 0.00085, 0.0007, (0.30, 0.27, 0.085), 3)
        if r.random() < torn: continue
        at.append(e); al.append(unit(d1 * 0.55 + np.array([0, -0.85, 0]) + r.normal(0, 0.42, 3))); fa.append(unit(r.normal(size=3) * 0.8 + np.array([0, 0.25, 1.1])))
    m = len(at); s = np.exp(r.normal(0, 0.17, m)) * 0.082; keep = np.ones(m)
    if torn: s = s * r.uniform(0.45, 1.0, m)
    b.leaves(np.array(at), np.array(al), np.array(fa), s, s * r.uniform(0.86, 1.02, m), tint(r, m, (0.078, 0.128, 0.034), 0.17, 0.12, 0.035 + torn * 0.1), fold=r.uniform(0.05, 0.42, m), curl=r.uniform(-0.2, 0.9, m), which=(0, 1, 2)); return b.bake(CELLS["cottonwood_a"][1], (0.50, 0.22), (1.25, 1.12, 1.55), 0.9)


def spray(b, metres, base, size, ratio, n_side, step, leaf_n, bark, which, smooth, angle=0.95, droop=0.25, spread=0.42, open_=0.5, through=0.85, dead=0.02, height=0.80):
    """Flat sprays: side twigs left and right, leaves in two rows along each (elm, hackberry, plum)."""
    r = b.r; H = metres * height; main = curve(r, (0, 0, 0), (r.normal(0, .1), 1, 0.05), H, 12, droop=droop, wander=0.24); b.twig(main, 0.0036, 0.0011, bark); arms = [(main, 0.25)]
    for i in range(n_side):
        t = 0.06 + 0.86 * (i + r.uniform(-.25, .25)) / n_side; x = np.clip(t, 0, .98) * 11; k = int(x); p = main[k] + (main[k + 1] - main[k]) * (x - k); s = 1 if i % 2 else -1; d0 = unit(main[k + 1] - main[k]); a = angle * r.uniform(0.75, 1.2); d = unit(d0 * np.cos(a) + np.array([s * np.sin(a), 0, r.uniform(-0.55, 0.55)])); L = metres * spread * (0.55 + 0.75 * np.sin(np.pi * (0.18 + 0.75 * t))) * r.uniform(0.7, 1.1); q = curve(r, p, d, L, 8, droop=droop * 1.2, wander=0.22); b.twig(q, 0.0019, 0.0007, bark * r.uniform(0.85, 1.2), 4); arms.append((q, 0.10))
        if r.random() < 0.75 and L > 0.1: j = int(r.integers(2, 5)); e = curve(r, q[j], unit(unit(q[j + 1] - q[j]) + np.array([r.uniform(-.8, .8), r.uniform(-.1, .7), r.uniform(-.6, .6)])), L * r.uniform(0.35, 0.6), 6, droop=droop, wander=0.2); b.twig(e, 0.0013, 0.0006, bark, 3); arms.append((e, 0.05))
    at, al, fa, sz = [], [], [], []
    for q, skip in arms:
        L = np.linalg.norm(np.diff(q, axis=0), axis=1).sum(); m = max(2, int(L * (1 - skip) / step)); up = unit(np.array([0, 0.35, 1.0]) + r.normal(0, 0.32, 3))
        for j in range(m):
            t = skip + (1 - skip) * (j + 1) / m; x = min(t, 0.999) * (len(q) - 1); k = int(x); p = q[k] + (q[k + 1] - q[k]) * (x - k); d = unit(q[k + 1] - q[k]); s = 1 if j % 2 else -1; side = unit(np.cross(d, up)) * s; w = open_ * r.uniform(0.7, 1.25) if j < m - 1 else 0.1; a = unit(d * np.cos(w) + side * np.sin(w) + np.array([0, -0.22, 0]) + r.normal(0, 0.16, 3)); at.append(p + a * 0.004); al.append(a); fa.append(unit(up + side * -0.15 + r.normal(0, 0.34, 3))); sz.append(np.exp(r.normal(0, 0.18)) * (0.72 + 0.4 * np.sin(np.pi * min(t, 0.8))))
    at, al, fa, sz = (np.array(x) for x in (at, al, fa, sz)); o = r.permutation(len(at))[:leaf_n]; m = len(o); s = sz[o] * size; b.leaves(at[o], al[o], fa[o], s, s / ratio * r.uniform(0.9, 1.1, m), tint(r, m, base, 0.18, 0.11, dead), fold=r.uniform(0.1, 0.5, m), curl=r.uniform(-0.1, 0.8, m), which=which, rows=4); return b.bake(metres, (smooth, 0.2), (1.35, 1.22, 1.6), through)


def cedar(b, metres, n1=16, colour=(0.047, 0.060, 0.022)):
    """Scale leaves: feathery sprigs of round green cords, brown and open inside, light at the tips."""
    r = b.r; P, D, L, K = [], [], [], []; main = curve(r, (0, 0, 0), (r.normal(0, .1), 1, 0), metres * 0.80, 12, droop=-0.1, wander=0.25); b.twig(main, 0.0045, 0.0014, (0.115, 0.070, 0.045)); level = [(main, 1.0)]
    for i in range(n1):
        t = 0.05 + 0.90 * (i + r.uniform(-.3, .3)) / n1; x = np.clip(t, 0, .98) * 11; k = int(x); s = 1 if i % 2 else -1; d0 = unit(main[k + 1] - main[k]); a = r.uniform(0.55, 0.95); q = curve(r, main[k] + (main[k + 1] - main[k]) * (x - k), d0 * np.cos(a) + np.array([s * np.sin(a) * r.uniform(0.3, 1.0), 0, r.uniform(-0.9, 1.0)]), metres * (0.16 + 0.24 * np.sin(np.pi * (0.2 + 0.7 * t))) * r.uniform(0.75, 1.1), 8, droop=-0.35, wander=0.3); b.twig(q, 0.0020, 0.0011, (0.10, 0.068, 0.04), 4); level.append((q, 0.5))
    for q, own in level:
        n = int(38 * np.linalg.norm(np.diff(q, axis=0), axis=1).sum() / metres * 4.4)
        for j in range(n):
            t = r.uniform(0.08, 1.0) ** 0.8; x = min(t, .999) * (len(q) - 1); k = int(x); d = unit(q[k + 1] - q[k]); o = unit(r.normal(size=3) + np.array([0, 0.2, 0.35])); l = r.uniform(0.018, 0.045) * (1.25 - 0.5 * t); s1 = curve(r, q[k] + (q[k + 1] - q[k]) * (x - k), d * 0.75 + o * 0.75, l, 4, wander=0.3, droop=-0.2); green = np.asarray(colour) * np.exp(r.normal(0, .2)) * np.exp(r.normal(0, .12) * np.array([1.2, 0.2, -0.8])); brown = r.random() < 0.06; green = np.array([0.135, 0.075, 0.035]) if brown else green
            tone = 0.72 + 0.55 * t; b.twig(s1, 0.00125, 0.0009, green * tone, 3)
            for m in range(int(r.integers(3, 7))): e = r.integers(0, 3); o2 = unit(r.normal(size=3) + np.array([0, .3, .3])); dd = unit(unit(s1[e + 1] - s1[e]) + o2 * 0.75); a = s1[e] + (s1[e + 1] - s1[e]) * r.random(); l2 = r.uniform(0.008, 0.020); b.twig([a, a + dd * l2 * 0.55, a + unit(dd + unit(s1[e + 1] - s1[e]) * 0.5) * l2], 0.0011, 0.0007, green * tone * r.uniform(1.0, 1.45), 3)
    out = b.bake(metres, (0.3, 0.3)); g = out["rgb"]; leafy = np.clip((g[..., 1] / np.maximum(g[..., 0], 1e-3) - 0.95) * 4, 0, 1); out["thin"] = 0.30 * leafy; return out


def twigs(b, metres, leaves=0):
    """Bare winter-like twigs that show when the leaves are gone."""
    r = b.r; bark = np.array([0.175, 0.145, 0.108]); main = curve(r, (0, 0, 0), (r.normal(0, .1), 1, 0), metres * 0.82, 12, droop=0.05, wander=0.3); b.twig(main, 0.0060, 0.0016, bark); ends = [main]
    for i in range(11):
        t = 0.08 + 0.86 * (i + r.uniform(-.3, .3)) / 11; k = int(np.clip(t, 0, .97) * 11); s = 1 if i % 2 else -1; a = r.uniform(0.5, 1.0); d0 = unit(main[k + 1] - main[k]); q = curve(r, main[k], d0 * np.cos(a) + np.array([s * np.sin(a), 0, r.uniform(-.5, .5)]), metres * r.uniform(0.18, 0.42) * (1.1 - 0.6 * t), 8, droop=-0.1, wander=0.35); b.twig(q, 0.0034, 0.0012, bark * r.uniform(.85, 1.15), 4); ends.append(q)
        for _ in range(3): j = int(r.integers(1, 6)); e = curve(r, q[j], unit(q[j + 1] - q[j]) + r.normal(0, .55, 3), metres * r.uniform(0.06, 0.17), 6, wander=0.3); b.twig(e, 0.0020, 0.0010, bark * r.uniform(.85, 1.2), 3); ends.append(e)
    if leaves: at = np.array([q[int(r.integers(1, len(q)))] for q in (ends[int(r.integers(len(ends)))] for _ in range(leaves))]); n = len(at); s = r.uniform(0.025, 0.05, n); b.leaves(at, unit(r.normal(size=(n, 3)) + (0, -0.8, 0)), unit(r.normal(size=(n, 3)) * 0.7 + (0, 0, 1)), s, s * 0.6, tint(r, n, (0.075, 0.105, 0.032), 0.2, 0.15, 0.3), which=(0, 1, 3))
    return b.bake(metres, (0.35, 0.18))


def make(name):
    m = CELLS[name][1]; b = Branch(name)
    if name == "cottonwood_torn": return cottonwood(b, 80, 0.5)
    if name.startswith("cottonwood"): return cottonwood(b, 150)
    if name.startswith("elm"): return spray(b, m, (0.056, 0.094, 0.028), 0.050, 2.05, 18, 0.0165, 430, np.array([0.165, 0.135, 0.105]), (0, 1, 2), 0.34, droop=0.35)
    if name.startswith("hackberry"): return spray(b, m, (0.064, 0.110, 0.030), 0.072, 1.85, 15, 0.027, 250, np.array([0.15, 0.115, 0.085]), (0, 1, 2, 4), 0.30, droop=0.30, angle=0.85)
    if name.startswith("shrub"): return spray(b, m, (0.062, 0.096, 0.036), 0.040, 1.9, 16, 0.0150, 380, np.array([0.13, 0.085, 0.065]), (0, 2, 3, 4), 0.42, droop=0.05, angle=0.72, spread=0.36)
    if name.startswith("cedar"): return cedar(b, m, 24)
    return twigs(b, m, 0 if name == "twig_a" else 16)


def build(out, names=None, cache=None):
    n = PX * 4; rgb = np.zeros((n, n, 3), F); al = np.zeros((n, n), F); nr = np.zeros((n, n, 3), F); nr[..., 2] = 1; ao = np.ones((n, n), F); th = np.zeros((n, n), F); sm = np.full((n, n), 0.3, F)
    for k in CELLS:
        f = cache and os.path.join(cache, f"leaf_{k}.npz")
        if f and os.path.exists(f) and not (names and k in names): d = dict(np.load(f))
        else:
            d = make(k)
            if f: np.savez(f, **{a: v.astype(np.float16) for a, v in d.items()})
        c = CELLS[k][0]; y, x = c // 4 * PX, c % 4 * PX; s = np.s_[y:y + PX, x:x + PX]; a = d["alpha"].astype(F); a[:3] = 0; a[:, :3] = 0; a[:, -3:] = 0; full = bleed(np.dstack([d["rgb"], d["normal"], d["ao"], d["thin"], d["smooth"]]).astype(F), a, 0.35); rgb[s] = full[..., :3]; nr[s] = full[..., 3:6]; ao[s], th[s], sm[s] = (full[..., i] for i in (6, 7, 8)); al[s] = a
    nr[..., 2] = np.maximum(nr[..., 2], 0.2); nr /= np.linalg.norm(nr, axis=-1, keepdims=True); al = np.clip(al * 1.15, 0, 1); out.albedo("veg_leaves", np.clip(rgb, 0, 1), al); out.normal("veg_leaves", nr, 88); out.mask("veg_leaves", np.zeros_like(ao), ao, th, sm, scale=2); return {k: {"uv": [round(float(v), 5) for v in rect(k)], "metres": CELLS[k][1]} for k in CELLS}


if __name__ == "__main__":
    import time; t = time.time(); cache = os.environ.get("PS_VEG_CACHE"); cache and os.makedirs(cache, exist_ok=True); o = Out(sys.argv[1]); build(o, sys.argv[2:], cache); print(o.log, round(time.time() - t, 1), "s")
