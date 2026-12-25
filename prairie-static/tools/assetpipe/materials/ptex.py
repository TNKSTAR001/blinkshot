"""Periodic texture toolkit. Everything here wraps in both axes, so anything built from it tiles by construction.

Conventions
  arrays are [row, column], row 0 is the top of the image; lengths are metres; colours are linear float32 unless a name says srgb.
  height maps are metres above an arbitrary datum. Normals are OpenGL style (+Y up the image).
  every random choice comes from a named seed so a set can be rebuilt bit for bit.
"""
import json, os, zlib
import numpy as np
from scipy import fft as sfft, ndimage as ndi
from scipy.special import erf
from scipy.spatial import cKDTree
from PIL import Image, ImageFile

F = np.float32
WORKERS = 2
Image.MAX_IMAGE_PIXELS = None
ImageFile.MAXBLOCK = 1 << 26      # room for optimised jpeg streams


def seed_of(*parts):
    return zlib.crc32("/".join(str(p) for p in parts).encode())


def rng(*parts):
    return np.random.default_rng(seed_of(*parts))


# ---------------------------------------------------------------- colour

def lin(c):
    c = np.asarray(c, F)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4).astype(F)


def srgb(c):
    c = np.clip(np.asarray(c, F), 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055).astype(F)


def hexlin(h):
    h = h.lstrip("#")
    return lin([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])


def lum(c):
    return (c[..., 0] * 0.2126 + c[..., 1] * 0.7152 + c[..., 2] * 0.0722).astype(F)


def ramp(t, stops):
    """Piecewise linear colour ramp. stops = [(t, linear rgb or '#hex')]."""
    xs = np.array([s[0] for s in stops], F)
    cs = np.array([hexlin(s[1]) if isinstance(s[1], str) else s[1] for s in stops], F)
    t = np.asarray(t, F)
    return np.stack([np.interp(t, xs, cs[:, i]).astype(F) for i in range(3)], -1)


def mix(a, b, t):
    a, b, t = np.asarray(a, F), np.asarray(b, F), np.asarray(t, F)
    if t.ndim and any(c.ndim in (1, t.ndim + 1) and c.shape[-1:] == (3,) for c in (a, b)):      # a or b is a colour, t one weight per pixel or item
        t = t[..., None]
    return (a + (b - a) * t).astype(F)


def sat(x):
    return np.clip(x, 0, 1).astype(F)


def smooth(a, b, x):
    t = np.clip((np.asarray(x, F) - a) / (b - a), 0, 1)
    return (t * t * (3 - 2 * t)).astype(F)


def retone(img, mean, spread=1.0, sat_mul=1.0, tint=None, tint_amt=0.0):
    """Moves a photographic albedo to a wanted mean colour while keeping its relative detail. spread scales contrast in log space."""
    m = np.exp(np.log(np.maximum(img, 1e-4)).mean((0, 1)))
    d = np.log(np.maximum(img, 1e-4)) - np.log(m)
    g = d.mean(-1, keepdims=True)
    d = g + (d - g) * sat_mul
    out = np.exp(d * spread) * np.asarray(mean, F)
    if tint is not None:
        out = mix(out, lum(out)[..., None] * np.asarray(tint, F) / max(1e-4, float(lum(np.asarray(tint, F)[None])[0])), tint_amt)
    return out.astype(F)


# ---------------------------------------------------------------- noise

def _k(h, w, ax, ay):
    fy = sfft.fftfreq(h, 1 / h).astype(F)[:, None] * ay
    fx = sfft.rfftfreq(w, 1 / w).astype(F)[None] * ax
    return fy, fx


def spectral(h, w, *seed, beta=2.0, lo=1.0, hi=None, ax=1.0, ay=1.0, angle=0.0):
    """Gaussian noise with a power law spectrum between lo and hi cycles per tile. ax, ay > 1 stretch along that axis. Zero mean, unit variance."""
    g = rng("spectral", *seed).standard_normal((h, w), dtype=F)
    G = sfft.rfft2(g, workers=WORKERS)
    fy, fx = _k(h, w, 1, 1)
    if angle:
        c, s = np.cos(angle), np.sin(angle)
        fx, fy = fx * c + fy * s, -fx * s + fy * c
    k = np.sqrt((fx * ax) ** 2 + (fy * ay) ** 2)
    k[0, 0] = 1
    a = k ** (-beta / 2)
    a *= 1 / (1 + (lo * 0.7 / k) ** 6)
    if hi:
        a *= np.exp(-(k / hi) ** 4)
    a[0, 0] = 0
    out = sfft.irfft2(G * a, s=(h, w), workers=WORKERS).astype(F)
    return (out - out.mean()) / (out.std() + 1e-9)


def u01(x):
    """Unit normal noise to a flat 0..1 distribution."""
    return (0.5 * (1 + erf(np.asarray(x, F) * 0.70710678))).astype(F)


def blur(x, s, sy=None):
    s = (sy if sy is not None else s, s) + ((0,) if x.ndim == 3 else ())
    if max(s) < 12:
        return ndi.gaussian_filter(x.astype(F), s, mode="wrap")
    h, w = x.shape[:2]
    fy, fx = _k(h, w, 1 / w, 1 / h)
    g = np.exp(-2 * np.pi ** 2 * ((fx * s[1]) ** 2 + (fy * s[0]) ** 2)).astype(F)
    if x.ndim == 3:
        return np.stack([sfft.irfft2(sfft.rfft2(x[..., i], workers=WORKERS) * g, s=(h, w), workers=WORKERS) for i in range(x.shape[2])], -1).astype(F)
    return sfft.irfft2(sfft.rfft2(x, workers=WORKERS) * g, s=(h, w), workers=WORKERS).astype(F)


def grid(h, w):
    y, x = np.meshgrid(np.arange(h, dtype=F), np.arange(w, dtype=F), indexing="ij")
    return y, x


def sample(img, x, y):
    """Bilinear wrapped lookup at pixel coordinates (0 = centre of the first pixel)."""
    h, w = img.shape[:2]
    x0 = np.floor(x); y0 = np.floor(y)
    fx = (x - x0).astype(F); fy = (y - y0).astype(F)
    x0 = x0.astype(np.int64) % w; y0 = y0.astype(np.int64) % h
    x1 = (x0 + 1) % w; y1 = (y0 + 1) % h
    if img.ndim == 3:
        fx = fx[..., None]; fy = fy[..., None]
    a = img[y0, x0] * (1 - fx) + img[y0, x1] * fx
    b = img[y1, x0] * (1 - fx) + img[y1, x1] * fx
    return (a * (1 - fy) + b * fy).astype(F)


def warp(img, dx, dy):
    y, x = grid(*img.shape[:2])
    return sample(img, x + dx, y + dy)


def jitter_points(nx, ny, *seed, jitter=0.45, hexa=True):
    r = rng("jp", *seed)
    j, i = np.meshgrid(np.arange(ny), np.arange(nx), indexing="ij")
    x = i + (0.5 * (j % 2) if hexa else 0) + r.uniform(-jitter, jitter, i.shape)
    y = j + r.uniform(-jitter, jitter, i.shape)
    return np.stack([(x / nx).ravel() % 1, (y / ny).ravel() % 1], -1)


def worley(h, w, pts, mx=1.0, my=1.0, k=2, wx=None, wy=None):
    """Nearest feature points. pts in tile units; distances come back in the units of mx, my. wx, wy displace the lookup (same units)."""
    n = len(pts)
    P = np.concatenate([pts + (i, j) for j in (-1, 0, 1) for i in (-1, 0, 1)])
    idx = np.tile(np.arange(n), 9)
    pad = 6 / np.sqrt(n)
    keep = ((P > -pad) & (P < 1 + pad)).all(1)
    P = P[keep] * (mx, my); idx = idx[keep]
    t = cKDTree(P)
    y, x = grid(h, w)
    qx = (x + 0.5) / w * mx; qy = (y + 0.5) / h * my
    if wx is not None:
        qx = (qx + wx) % mx; qy = (qy + wy) % my
    d, i = t.query(np.stack([qx.ravel(), qy.ravel()], -1), k=k, workers=WORKERS)
    d = d.reshape(h, w, k).astype(F); i = i.reshape(h, w, k)
    v = np.stack([qx - P[i[..., 0], 0], qy - P[i[..., 0], 1]], -1).astype(F)
    return d, idx[i], v


# ---------------------------------------------------------------- relief

def normal_from_height(h, mx, my, strength=1.0):
    """h, mx, my in metres. Returns a unit normal, x right, y up the image."""
    H, W = h.shape
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * (0.5 * W / mx)
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * (0.5 * H / my)
    n = np.stack([-dx * strength, dy * strength, np.ones_like(h)], -1)
    return (n / np.linalg.norm(n, axis=-1, keepdims=True)).astype(F)


def blend_normals(*ns):
    """Sums slopes, which is the right thing for overlaid relief."""
    s = sum(n[..., :2] / np.maximum(n[..., 2:3], 0.05) for n in ns)
    n = np.concatenate([s, np.ones_like(s[..., :1])], -1)
    return (n / np.linalg.norm(n, axis=-1, keepdims=True)).astype(F)


def scale_normal(n, k):
    s = n[..., :2] / np.maximum(n[..., 2:3], 0.05) * k
    n = np.concatenate([s, np.ones_like(s[..., :1])], -1)
    return (n / np.linalg.norm(n, axis=-1, keepdims=True)).astype(F)


def height_from_normal(n, mx, my):
    """Integrates a tangent-space normal map (Frankot-Chellappa), periodic. Metres."""
    h, w = n.shape[:2]
    p = -n[..., 0] / np.maximum(n[..., 2], 0.1); q = n[..., 1] / np.maximum(n[..., 2], 0.1)
    fy, fx = _k(h, w, 2 * np.pi / mx, 2 * np.pi / my)
    d = fx * fx + fy * fy; d[0, 0] = 1
    H = (-1j * fx * sfft.rfft2(p, workers=WORKERS) - 1j * fy * sfft.rfft2(q, workers=WORKERS)) / d
    H[0, 0] = 0
    return sfft.irfft2(H, s=(h, w), workers=WORKERS).astype(F)


def occlusion(h, mx, my, radius, dirs=8, steps=7, power=1.0):
    """Horizon based ambient occlusion of a wrapped height field. radius in metres. 1 = open."""
    H, W = h.shape
    acc = np.zeros_like(h)
    for d in range(dirs):
        a = 2 * np.pi * (d + 0.5) / dirs
        hz = np.zeros_like(h)
        last = None
        for s in range(1, steps + 1):
            r = radius * (s / steps) ** 1.7
            ix = int(round(np.cos(a) * r / mx * W)); iy = int(round(np.sin(a) * r / my * H))
            if (ix, iy) == (0, 0) or (ix, iy) == last:
                continue
            last = (ix, iy)
            dist = np.hypot(ix * mx / W, iy * my / H)
            fall = 1 - (dist / (radius * 1.15)) ** 2
            t = (np.roll(h, (-iy, -ix), (0, 1)) - h) / dist
            hz = np.maximum(hz, t * max(fall, 0.05))
        acc += hz / np.sqrt(1 + hz * hz)
    return np.clip(1 - acc / dirs, 0, 1).astype(F) ** power


def norm01(x, lo=0.5, hi=99.5):
    a, b = np.percentile(x[::3, ::3], (lo, hi))
    return np.clip((x - a) / max(b - a, 1e-9), 0, 1).astype(F)


# ---------------------------------------------------------------- point splatting: stones, straw, leaves

class Layers:
    """Collects depth-tagged samples and resolves the nearest per pixel. A painter's algorithm over millions of points, which draws strands,
    chips and small meshes quickly and tiles by wrapping coordinates. Attributes are free-form channels."""

    def __init__(self, h, w, channels, wrap=True):
        self.h, self.w, self.c, self.wrap = h, w, channels, wrap
        self.z = np.full(h * w, -np.inf, F)
        self.a = np.zeros((h * w, channels), F)

    def add(self, x, y, z, attr):
        x = np.floor(x).astype(np.int64).ravel(); y = np.floor(y).astype(np.int64).ravel(); z = np.asarray(z, F).ravel()
        attr = np.asarray(attr, F).reshape(len(z), self.c)
        if self.wrap:
            x %= self.w; y %= self.h
        else:
            k = (x >= 0) & (y >= 0) & (x < self.w) & (y < self.h)
            x, y, z, attr = x[k], y[k], z[k], attr[k]
        i = y * self.w + x
        k = z > self.z[i]
        i, z, attr = i[k], z[k], attr[k]
        o = np.argsort(z, kind="stable")
        i, z = i[o], z[o]
        self.z[i] = z                      # later (higher) writes win
        w = self.z[i] == z
        self.a[i[w]] = attr[o][w]

    def done(self, empty_z=0.0):
        z = self.z.reshape(self.h, self.w); a = self.a.reshape(self.h, self.w, self.c)
        hit = np.isfinite(z)
        return np.where(hit, z, empty_z).astype(F), a, hit


def strands(L, p, width, z, colour, extra=None, px=1.0, across=5, profile=0.5, step=0.8, taper=(1.0, 1.0), chunk=400000):
    """Draws n quadratic Bezier strands into L (channels: r, g, b, slope x, slope y, extra...).
    p [n,3,2] control points and width [n] in pixels, z [n,3] heights in metres, colour [n,3] or [n,2,3] (root, tip).
    profile is the cross-section height in metres added at the centre line, and gives the strand a rounded normal."""
    n = len(p)
    if n == 0:
        return
    colour = np.asarray(colour, F)
    if colour.ndim == 2:
        colour = np.stack([colour, colour], 1)
    width = np.broadcast_to(np.asarray(width, F), n); profile = np.broadcast_to(np.asarray(profile, F), n)
    length = np.linalg.norm(p[:, 1] - p[:, 0], axis=-1) + np.linalg.norm(p[:, 2] - p[:, 1], axis=-1)
    ms = np.maximum(3, np.ceil(length / step)).astype(int)
    order = np.argsort(ms)
    i = 0
    ch = 5 + (0 if extra is None else extra.shape[1])
    while i < n:
        m = ms[order[i]]
        j = i
        while j < n and ms[order[j]] <= m * 1.35 + 2 and (j - i) * ms[order[j]] * across < chunk:
            j += 1
        j = max(j, i + 1)
        s = order[i:j]; m = int(ms[order[j - 1]])
        t = (np.arange(m, dtype=F) + 0.5) / m
        b0, b1, b2 = (1 - t) ** 2, 2 * t * (1 - t), t * t
        c = p[s, 0][:, None] * b0[None, :, None] + p[s, 1][:, None] * b1[None, :, None] + p[s, 2][:, None] * b2[None, :, None]
        d = (p[s, 1] - p[s, 0])[:, None] * (1 - t)[None, :, None] + (p[s, 2] - p[s, 1])[:, None] * t[None, :, None]
        d = d / (np.linalg.norm(d, axis=-1, keepdims=True) + 1e-6)
        nrm = np.stack([-d[..., 1], d[..., 0]], -1)
        zc = z[s, 0][:, None] * b0 + z[s, 1][:, None] * b1 + z[s, 2][:, None] * b2
        tw = taper[0] + (taper[1] - taper[0]) * t
        k = max(2, across)
        u = np.linspace(-1, 1, k, dtype=F)
        half = (width[s][:, None] * tw[None] * 0.5)[..., None]
        off = half * u
        x = c[..., 0][..., None] + nrm[..., 0][..., None] * off
        y = c[..., 1][..., None] + nrm[..., 1][..., None] * off
        prof = np.sqrt(np.maximum(0, 1 - u * u * 0.9))
        zz = zc[..., None] + profile[s][:, None, None] * prof
        sl = -np.clip(u * 0.9, -0.9, 0.9) / np.sqrt(1 - np.clip(u * 0.9, -0.9, 0.9) ** 2) * -1.0
        sx = nrm[..., 0][..., None] * sl; sy = nrm[..., 1][..., None] * sl
        col = colour[s, 0][:, None] * (1 - t)[None, :, None] + colour[s, 1][:, None] * t[None, :, None]
        A = np.empty(x.shape + (ch,), F)
        A[..., 0:3] = col[:, :, None]
        A[..., 3] = sx; A[..., 4] = sy
        if extra is not None:
            A[..., 5:] = extra[s][:, None, None]
        L.add(x, y, zz, A)
        i = j


def stones(L, xy, size, z, *seed, flat=(0.45, 0.8), aspect=(0.6, 1.0), facets=11, rough=0.18, chunk=3000000, attr=None):
    """Convex crushed stones: each is the intersection of random half-spaces around an ellipsoid. xy pixels, size radius in pixels (scalar per stone),
    z base height in *pixels* (same unit as size so relief stays isotropic). Attribute channels: id then attr columns."""
    r = rng("stones", *seed)
    n = len(xy)
    size = np.asarray(size, F)
    ids = np.arange(n)
    order = np.argsort(size)
    i = 0
    na = 0 if attr is None else attr.shape[1]
    while i < n:
        s = int(np.ceil(size[order[i]] * 1.25)) + 1
        j = i
        while j < n and size[order[j]] * 1.25 + 1 <= s * 1.3 + 1 and (j - i) * (2 * s + 1) ** 2 * facets < chunk * 4:
            j += 1
        j = max(j, i + 1)
        q = order[i:j]; m = len(q)
        s = int(np.ceil(size[q].max() * 1.25)) + 1
        gy, gx = np.meshgrid(np.arange(-s, s + 1, dtype=F), np.arange(-s, s + 1, dtype=F), indexing="ij")
        # facet normals: a ring of steep sides, a few sloping shoulders, a near-flat top
        a = r.uniform(0, 2 * np.pi, (m, facets)).astype(F)
        el = np.concatenate([r.uniform(0.05, 0.45, (m, facets // 2)), r.uniform(0.6, 1.25, (m, facets - facets // 2 - 1)), r.uniform(1.3, 1.55, (m, 1))], 1).astype(F)
        nx, ny, nz = np.cos(a) * np.cos(el), np.sin(a) * np.cos(el), np.sin(el)
        asp = r.uniform(*aspect, m).astype(F); fl = r.uniform(*flat, m).astype(F); rot = r.uniform(0, np.pi, m).astype(F)
        d = r.uniform(1 - rough, 1 + rough * 0.4, (m, facets)).astype(F)
        cx = xy[q, 0] % 1; cy = xy[q, 1] % 1
        px = gx[None] - cx[:, None, None]; py = gy[None] - cy[:, None, None]
        c, sn = np.cos(rot)[:, None, None], np.sin(rot)[:, None, None]
        sz = size[q][:, None, None]
        lx = (px * c + py * sn) / sz; ly = (-px * sn + py * c) / (sz * asp[:, None, None])
        top = np.full(lx.shape, np.inf, F)
        for f in range(facets):
            top = np.minimum(top, (d[:, f][:, None, None] - lx * nx[:, f][:, None, None] - ly * ny[:, f][:, None, None]) / nz[:, f][:, None, None])
        inside = top > 0
        zz = top * sz * fl[:, None, None] + z[q][:, None, None]
        X = np.floor(xy[q, 0])[:, None, None] + gx[None]; Y = np.floor(xy[q, 1])[:, None, None] + gy[None]
        A = np.empty((int(inside.sum()), 1 + na), F)
        A[:, 0] = np.broadcast_to(ids[q][:, None, None], lx.shape)[inside]
        if na:
            for k in range(na):
                A[:, 1 + k] = np.broadcast_to(attr[q, k][:, None, None], lx.shape)[inside]
        L.add(np.broadcast_to(X, lx.shape)[inside], np.broadcast_to(Y, lx.shape)[inside], zz[inside], A)
        i = j


def pebbles(L, xy, size, z, *seed, aspect=(0.55, 1.0), flat=(0.35, 0.65), chunk=6000000):
    """Water-worn stones: slightly squared ellipsoids. Same units as stones(); the single channel is the stone index."""
    r = rng("pebbles", *seed)
    n = len(xy); size = np.asarray(size, F); order = np.argsort(size); i = 0
    while i < n:
        s = int(np.ceil(size[order[i]] * 1.1)) + 1; j = i
        while j < n and size[order[j]] * 1.1 + 1 <= s * 1.3 + 1 and (j - i) * (2 * s + 1) ** 2 < chunk:
            j += 1
        j = max(j, i + 1); q = order[i:j]; m = len(q); s = int(np.ceil(size[q].max() * 1.1)) + 1
        gy, gx = np.meshgrid(np.arange(-s, s + 1, dtype=F), np.arange(-s, s + 1, dtype=F), indexing="ij")
        asp = r.uniform(*aspect, m).astype(F)[:, None, None]; fl = r.uniform(*flat, m).astype(F)[:, None, None]; rot = r.uniform(0, np.pi, m).astype(F)[:, None, None]
        e = r.uniform(1.9, 2.8, m).astype(F)[:, None, None]; sk = r.uniform(-0.25, 0.25, (2, m)).astype(F)[..., None, None]
        px = gx[None] - (xy[q, 0] % 1)[:, None, None]; py = gy[None] - (xy[q, 1] % 1)[:, None, None]; sz = size[q][:, None, None]
        lx = (px * np.cos(rot) + py * np.sin(rot)) / sz; ly = (-px * np.sin(rot) + py * np.cos(rot)) / (sz * asp)
        ly = ly * (1 + sk[0] * lx); lx = lx * (1 + sk[1] * ly)
        rr = np.abs(lx) ** e + np.abs(ly) ** e
        k = rr < 1
        zz = np.sqrt(np.maximum(1 - rr, 0)) * sz * fl + z[q][:, None, None]
        X = np.broadcast_to(np.floor(xy[q, 0])[:, None, None] + gx[None], lx.shape); Y = np.broadcast_to(np.floor(xy[q, 1])[:, None, None] + gy[None], lx.shape)
        L.add(X[k], Y[k], zz[k], np.broadcast_to(q[:, None, None], lx.shape)[k][:, None])
        i = j


def mosaic(h, w, maps, cells, *seed, soft=3.0, ragged=0.35):
    """Breaks the repeat of a photograph: every cell of a ragged Voronoi quilt looks at another place of it, turned by a random quarter.
    maps = {name: image}; keys starting with 'n' are normals and get turned with the picture. Pixels are read 1:1, so resize the photograph first."""
    r = rng("mosaic", *seed)
    p = jitter_points(cells, cells, "mosaic", *seed, jitter=0.4, hexa=False)
    k = ragged / cells
    d, i, _ = worley(h, w, p, 1, 1, 2, spectral(h, w, *seed, "mx", beta=1.8, lo=cells * 2, hi=cells * 40) * k * 0.4, spectral(h, w, *seed, "my", beta=1.8, lo=cells * 2, hi=cells * 40) * k * 0.4)
    t = sat(0.5 + (d[..., 1] - d[..., 0]) * w / (4 * soft))
    q = r.integers(0, 4, len(p)); ox = r.integers(0, 4096, len(p)); oy = r.integers(0, 4096, len(p))
    y, x = np.meshgrid(np.arange(h), np.arange(w), indexing="ij")
    out = {}
    for name, m in maps.items():
        H, W = m.shape[:2]; acc = 0
        for j, wt in ((0, t), (1, 1 - t)):
            c = i[..., j]; a = q[c]
            u = np.choose(a, (x, y, -x, -y)) + ox[c]; v = np.choose(a, (y, -x, -y, x)) + oy[c]
            s = m[v % H, u % W]
            if name[0] == "n":              # picture (u,v) = turn(x,y): bring the slope back into output axes; image y runs down, normal y up
                nx, ny = s[..., 0], -s[..., 1]
                s = np.stack([np.choose(a, (nx, -ny, -nx, ny)), -np.choose(a, (ny, nx, -ny, -nx)), s[..., 2]], -1)
            acc = acc + s * (wt[..., None] if s.ndim == 3 else wt)
        if name[0] == "n":
            acc = acc / np.linalg.norm(acc, axis=-1, keepdims=True)
        out[name] = acc.astype(F)
    return out


def drips(src, decay, wander=None, *, down=True):
    """Runs a source mask down the image (or up). decay = length in pixels over which a streak fades to 1/e; may be an image. Wraps."""
    h, w = src.shape; k = np.exp(-1 / np.maximum(np.broadcast_to(np.asarray(decay, F), (h, w)), 1e-3)); out = np.zeros_like(src); row = np.zeros(w, F)
    cols = np.arange(w)
    for n in range(2 * h):
        y = n % h if down else (h - 1 - n) % h
        if wander is not None:
            row = np.interp(cols + wander[y], cols, row, period=w).astype(F)
        row = np.maximum(row * k[y], src[y]); out[y] = np.maximum(out[y], row)
    return out


def shrink(x, k):
    """Box filter by an integer factor."""
    h, w = x.shape[:2]
    return x.reshape(h // k, k, w // k, k, *x.shape[2:]).mean((1, 3)).astype(F)


def bleed(rgb, alpha, thresh=0.02):
    """Fills transparent texels with the nearest visible colour so filtering and mips never pull in a dark fringe."""
    hole = alpha <= thresh
    if not hole.any() or hole.all():
        return rgb
    _, (iy, ix) = ndi.distance_transform_edt(hole, return_indices=True)
    return rgb[iy, ix]


# ---------------------------------------------------------------- files

def load(path, linear=True, size=None):
    im = Image.open(path)
    if im.mode not in ("RGB", "RGBA", "L"):
        im = im.convert("RGB")
    if size and im.size != (size, size):
        im = im.resize((size, size), Image.LANCZOS)
    a = np.asarray(im, F) / 255
    return lin(a) if linear else a


def load_normal(path, size=None):
    n = load(path, False, size)[..., :3] * 2 - 1
    return (n / np.linalg.norm(n, axis=-1, keepdims=True)).astype(F)


def to8(x, dither=None):
    x = np.clip(x, 0, 1) * 255
    if dither is not None:
        x = x + dither
    return np.clip(np.rint(x), 0, 255).astype(np.uint8)


def quant(x, levels):
    return np.rint(np.clip(x, 0, 1) * (levels - 1)) / (levels - 1)


class Out:
    """Writes the three maps of one set and remembers what was written."""

    def __init__(self, folder, quality=90):
        self.folder, self.quality, self.log = folder, quality, {}

    def _p(self, name):
        os.makedirs(self.folder, exist_ok=True)
        return os.path.join(self.folder, name)

    def albedo(self, name, c, alpha=None):
        s = srgb(c)
        if alpha is None:
            p = self._p(name + "_a.jpg")
            Image.fromarray(to8(s)).save(p, quality=self.quality, subsampling=0 if self.quality > 91 else 2, optimize=True)
        else:
            p = self._p(name + "_a.png")
            Image.fromarray(np.dstack([to8(s), to8(alpha)])).save(p, optimize=True)
        self._note(name, p, a=[round(float(v), 4) for v in c.mean((0, 1))])

    def normal(self, name, n, quality=86):
        p = self._p(name + "_n.jpg")
        Image.fromarray(to8(n * 0.5 + 0.5)).save(p, quality=quality, subsampling=0, optimize=True)
        self._note(name, p)

    def mask(self, name, metallic, ao, height, smoothness, scale=1, levels=40):
        shape = np.broadcast_shapes(np.shape(metallic), np.shape(ao), np.shape(height), np.shape(smoothness))
        ch = [np.broadcast_to(np.asarray(x, F), shape) for x in (metallic, ao, height, smoothness)]
        if scale > 1:
            ch = [shrink(x, scale) for x in ch]
        p = self._p(name + "_m.png")
        Image.fromarray(np.dstack([to8(quant(x, levels)) for x in ch])).save(p, optimize=True)
        self._note(name, p, s=round(float(ch[3].mean()), 3), ao=round(float(ch[1].mean()), 3), metal=round(float(ch[0].mean()), 3))

    def _note(self, name, p, **kw):
        e = self.log.setdefault(name, {"files": {}})
        e["files"][os.path.basename(p)] = os.path.getsize(p)
        e.update(kw)
