"""Fast software preview for poses and garments: rasterised, one sun with ray-cast shadows, sky fill, vertex or texture colour. Not a beauty render."""
import numpy as np
from PIL import Image, ImageDraw
import native
from xform import norm


def normals(v, t):
    n = np.zeros_like(v); f = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    for k in range(3):
        np.add.at(n, t[:, k], f)
    return norm(n)


def tris(q):
    q = np.asarray(q); return q if q.shape[1] == 3 else np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]])


def camera(pos, target, fov, w, h):
    pos, target = np.asarray(pos, float), np.asarray(target, float); f = norm(target - pos); r = norm(np.cross(f, (0, 1, 0))); u = np.cross(r, f)
    return pos, np.stack([r, u, f]), (h / 2) / np.tan(np.radians(fov) / 2), w, h


def render(meshes, cam, ss=2, sun=(0.45, 0.75, 0.55), sun_col=(1.25, 1.16, 1.0), sky=(0.52, 0.58, 0.68), gnd=(0.30, 0.27, 0.24), bg=(0.42, 0.45, 0.48), ground=None, shadows=True, wire=False):
    """meshes: dicts with v, t and optional n, c (per vertex or one colour), uv + tex (float image 0..1 linear), spec"""
    pos, R, f, w, h = cam; w, h = w * ss, h * ss; f = f * ss; sun = norm(sun); vs, ts, ns, cs, uvs, ms = [], [], [], [], [], []; at = 0
    ms_all = list(meshes)
    if ground is not None:
        pass
        gx = np.linspace(-5, 5, 41); X, Z = np.meshgrid(gx, gx); gi = np.arange(1600).reshape(40, 40) + np.arange(40)[:, None]; gi = gi.ravel(); ms_all.append(dict(v=np.stack([X.ravel(), np.full(1681, ground), Z.ravel()], 1), t=np.stack([gi, gi + 41, gi + 42, gi + 1], 1), n=np.tile([[0, 1.0, 0]], (1681, 1)), c=(0.33, 0.31, 0.27)))
    for k, m in enumerate(ms_all):
        v = np.asarray(m['v'], np.float32); t = tris(m['t']); n = m.get('n'); n = normals(v, t) if n is None else n; c = np.asarray(m.get('c', (0.6, 0.6, 0.6)), float); c = np.tile(c, (len(v), 1)) if c.ndim == 1 else c[:, :3]
        vs.append(v); ts.append(t + at); ns.append(n); cs.append(c); uvs.append(m.get('uv', np.zeros((len(v), 2)))); ms.append(np.full(len(t), k)); at += len(v)
    v, t, n, c, uv, mi = np.concatenate(vs), np.concatenate(ts).astype(np.int32), np.concatenate(ns), np.concatenate(cs), np.concatenate(uvs), np.concatenate(ms)
    p = (v - pos) @ R.T; z = np.maximum(p[:, 2], 1e-4); s = np.empty((len(v), 4), np.float32); s[:, 0] = w / 2 + f * p[:, 0] / z; s[:, 1] = h / 2 - f * p[:, 1] / z; s[:, 2] = -1 / z; s[:, 3] = np.where(p[:, 2] > 0.03, 1 / z, -1)
    s[:, 2] = z  # depth interpolated linearly in screen space is close enough for previews
    ident, zb, ba = native.raster(s, t, w, h); hit = ident >= 0; img = np.tile(np.asarray(bg, float), (h, w, 1)); T = t[ident[hit]]; B = ba[hit][:, :, None]
    N = norm((n[T] * B).sum(1)); P = (v[T] * B).sum(1); C = (c[T] * B).sum(1); M = mi[ident[hit]]; view = norm(pos - P); N = np.where((N * view).sum(1, keepdims=True) < 0, -N, N); spec = np.zeros(len(P))
    U = (uv[T] * B).sum(1)
    for k, m in enumerate(ms_all):
        if 'tex' in m:
            q = M == k; tx = m['tex']; th, tw = tx.shape[:2]; C[q] *= tx[((1 - U[q, 1]) * th).astype(int) % th, (U[q, 0] * tw).astype(int) % tw][:, :3]
        if m.get('spec'):
            spec[M == k] = m['spec']
    d = np.clip(N @ sun, 0, 1)
    if shadows:
        fn = norm(np.cross(v[T[:, 1]] - v[T[:, 0]], v[T[:, 2]] - v[T[:, 0]])); fn = np.where((fn * view).sum(1, keepdims=True) < 0, -fn, fn)
        b = native.Bvh(v, t); q = d > 0; tr, _ = b.cast(P[q] + fn[q] * 0.004, sun, 6.0); d[q] *= tr < 0
    k = (N[:, 1:2] * 0.5 + 0.5); L = d[:, None] * np.asarray(sun_col) + np.asarray(sky) * k + np.asarray(gnd) * (1 - k); H = norm(view + sun); hl = np.clip((N * H).sum(1), 0, 1) ** 40 * spec * d
    img[hit] = C * L + hl[:, None]; img = img.reshape(h // ss, ss, w // ss, ss, 3).mean((1, 3)); return img


def to8(img, exposure=1.0):
    x = np.clip(np.asarray(img) * exposure, 0, None); x = x / (1 + 0.18 * x) * 1.08; return (np.clip(np.where(x <= 0.0031308, x * 12.92, 1.055 * np.clip(x, 1e-9, None) ** (1 / 2.4) - 0.055), 0, 1) * 255 + 0.5).astype(np.uint8)


def sheet(tiles, cols, labels=None, pad=2, bg=(30, 32, 34)):
    h, w = tiles[0].shape[:2]; rows = (len(tiles) + cols - 1) // cols; im = Image.new('RGB', (cols * (w + pad), rows * (h + pad)), bg); d = ImageDraw.Draw(im)
    for i, t in enumerate(tiles):
        x, y = (i % cols) * (w + pad), (i // cols) * (h + pad); im.paste(Image.fromarray(t), (x, y))
        if labels and i < len(labels) and labels[i]:
            d.text((x + 4, y + 3), labels[i], fill=(255, 255, 255), stroke_width=1, stroke_fill=(0, 0, 0))
    return im
