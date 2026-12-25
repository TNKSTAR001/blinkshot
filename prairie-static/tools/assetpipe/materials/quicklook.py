"""Fast CPU look at a finished texture set: the same Lambert plus GGX response the game uses, a low sun, a sky dome approximated by two colours.
usage: quicklook.py <texture folder> <out.jpg> <set[:metres[:ground|wall]]> ..."""
import os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ptex import F, lin, srgb, sample, to8

SUN = np.array([1.0, 0.72, 0.42], F) * 5.2
SKY = np.array([0.42, 0.52, 0.68], F) * 1.15
BOUNCE = np.array([0.30, 0.24, 0.17], F) * 0.6


def read(folder, name):
    def f(s):
        for e in (".png", ".jpg"):
            p = os.path.join(folder, name + s + e)
            if os.path.exists(p):
                return np.asarray(Image.open(p), F) / 255
    a, n, m = f("_a"), f("_n"), f("_m")
    alpha = a[..., 3] if a.shape[-1] == 4 else None
    h, w = a.shape[:2]
    if n is None:
        n = np.zeros((h, w, 3), F) + (0.5, 0.5, 1)
    if m is None:
        m = np.zeros((h, w, 4), F) + (0, 1, 0.5, 0.4)
    def fit(x):
        return x if x.shape[:2] == (h, w) else np.asarray(np.stack([np.asarray(Image.fromarray(x[..., i]).resize((w, h), Image.BILINEAR)) for i in range(x.shape[-1])], -1), F)
    n = fit(n)[..., :3] * 2 - 1
    m = fit(m)
    return dict(a=lin(a[..., :3]), n=n / np.linalg.norm(n, axis=-1, keepdims=True), m=m, alpha=alpha)


def shade(alb, nrm, mask, V, L, sun=SUN, sky=SKY, bounce=BOUNCE, up=(0, 0, 1)):
    """All vectors in the same space as nrm."""
    L = np.asarray(L, F) / np.linalg.norm(L); up = np.asarray(up, F)
    ndl = np.clip((nrm * L).sum(-1), 0, 1)
    ndv = np.clip((nrm * V).sum(-1), 0.02, 1)
    H = V + L; H = H / np.linalg.norm(H, axis=-1, keepdims=True)
    ndh = np.clip((nrm * H).sum(-1), 0, 1); vdh = np.clip((V * H).sum(-1), 0, 1)
    metal, ao, smo = mask[..., 0], mask[..., 1], mask[..., 3]
    r = np.maximum((1 - smo) ** 2, 0.002); r2 = r * r
    D = r2 / (np.pi * ((ndh * ndh) * (r2 - 1) + 1) ** 2)
    k = 0.5 / (ndl * np.sqrt(ndv * ndv * (1 - r2) + r2) + ndv * np.sqrt(ndl * ndl * (1 - r2) + r2) + 1e-4)
    f0 = 0.04 * (1 - metal)[..., None] + alb * metal[..., None]
    Fr = f0 + (1 - f0) * ((1 - vdh) ** 5)[..., None]
    diff = alb * (1 - metal)[..., None] / np.pi
    direct = (diff + (D * k)[..., None] * Fr) * ndl[..., None] * sun * np.pi * 0.42
    t = np.clip((nrm * up).sum(-1) * 0.5 + 0.5, 0, 1)[..., None]
    amb = (bounce * (1 - t) + sky * t) * ao[..., None]
    R = 2 * (nrm * V).sum(-1, keepdims=True) * nrm - V
    rt = np.clip((R * up).sum(-1) * 0.5 + 0.5, 0, 1)[..., None]
    env = bounce * (1 - rt) + sky * rt * 1.2
    Fe = f0 + (np.maximum((1 - r)[..., None], f0) - f0) * ((1 - ndv) ** 5)[..., None]
    return direct + alb * (1 - metal)[..., None] * amb + env * Fe * (ao * (0.35 + 0.65 * smo))[..., None]


def tone(c, ev=0.0):
    c = np.maximum(c * 2 ** ev, 0)
    return srgb(c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14))


NEUTRAL = dict(sun=np.array([1.0, 0.96, 0.90], F) * 2.9, sky=np.array([0.80, 0.86, 1.0], F) * 0.55, bounce=np.array([0.3, 0.29, 0.27], F))


def top(s, L, size=None, tile=1, crop=None):
    st = np.concatenate([s["a"], s["n"], s["m"]], -1)
    if crop:
        y, x, c = crop; st = np.take(np.take(st, np.arange(y, y + c), 0, mode="wrap"), np.arange(x, x + c), 1, mode="wrap")
    V = np.array([0, 0, 1], F)
    c = shade(st[..., :3], st[..., 3:6], st[..., 6:10], V, L, **NEUTRAL)
    if tile > 1:
        c = np.tile(c, (tile, tile, 1))
    im = Image.fromarray(to8(tone(c)))
    return im.resize((size, size), Image.LANCZOS if im.size[0] > size else Image.BICUBIC) if size else im


def pyramid(st):
    out = [st]
    while min(out[-1].shape[:2]) > 2:
        x = out[-1]; h, w = x.shape[0] // 2 * 2, x.shape[1] // 2 * 2
        out.append(x[:h, :w].reshape(h // 2, 2, w // 2, 2, -1).mean((1, 3)))
    return out


def plane(s, metres, W=960, H=540, eye=1.65, pitch=-14, fov=52, sun_el=9, sun_az=55, wall=False, yaw=0, ev=0.0, dist=2.2):
    """Perspective look at an endless tiled plane. Ground: x right, y ahead. Wall: camera stands beside it and looks along at an angle."""
    st = np.concatenate([s["a"], s["n"], s["m"]], -1); py = pyramid(st)
    mx, my = metres if np.ndim(metres) else (metres, metres)
    yy, xx = np.meshgrid((np.arange(H) + 0.5) / H, (np.arange(W) + 0.5) / W, indexing="ij")
    tn = np.tan(np.radians(fov / 2)); dx = (xx * 2 - 1) * tn * W / H; dz = (1 - yy * 2) * tn
    d = np.stack([dx, np.ones_like(dx), dz], -1).astype(F); d /= np.linalg.norm(d, axis=-1, keepdims=True)
    p = np.radians(pitch); d = np.stack([d[..., 0], d[..., 1] * np.cos(p) - d[..., 2] * np.sin(p), d[..., 1] * np.sin(p) + d[..., 2] * np.cos(p)], -1)
    y = np.radians(yaw); d = np.stack([d[..., 0] * np.cos(y) + d[..., 1] * np.sin(y), -d[..., 0] * np.sin(y) + d[..., 1] * np.cos(y), d[..., 2]], -1)
    a, e = np.radians(sun_az), np.radians(sun_el)
    Lw = np.array([np.sin(a) * np.cos(e), np.cos(a) * np.cos(e), np.sin(e)], F)
    if wall:   # plane y = dist, u = x, v = z
        t = dist / np.maximum(d[..., 1], 1e-3); hit = d[..., 1] > 0.02
        u = d[..., 0] * t; v = d[..., 2] * t + eye
        basis = np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], F)       # tangent, bitangent, normal
    else:
        t = eye / np.maximum(-d[..., 2], 1e-4); hit = d[..., 2] < -0.004
        u = d[..., 0] * t; v = d[..., 1] * t
        basis = np.eye(3, dtype=F)
    n0 = np.abs((d * basis[2]).sum(-1))
    pix = t * 2 * tn / H                       # footprint across, metres; along the slope it is divided by the cosine
    minor = pix / mx * st.shape[1]; aniso = np.clip(1 / np.maximum(n0, 1e-3), 1, 24)
    lod = np.clip(np.log2(np.maximum(minor * 0.8, 1e-3)), 0, len(py) - 1.001)
    col = 0; taps = 12
    along = d[..., (0, 2)] if wall else d[..., (0, 1)]
    along = along / (np.linalg.norm(along, axis=-1, keepdims=True) + 1e-6)
    acc = np.zeros((H, W, 10), F)
    r = np.random.default_rng(1); 
    for i in range(taps):
        o = ((i + 0.5) / taps - 0.5) * pix * aniso
        uu = (u + along[..., 0] * o) / mx; vv = (v + along[..., 1] * o) / my
        l0 = lod.astype(int); fr = (lod - l0)[..., None]
        for lv, wt in ((l0, 1 - fr), (l0 + 1, fr)):
            for q in np.unique(lv[hit]):
                k = hit & (lv == q); im = py[min(q, len(py) - 1)]; h, w = im.shape[:2]
                acc[k] += sample(im, uu[k] * w - 0.5, (-vv[k]) * h - 0.5) * wt[k] / taps
    n = acc[..., 3:6]; ln = np.linalg.norm(n, axis=-1, keepdims=True); n = n / np.maximum(ln, 1e-3)
    m = acc[..., 6:10].copy(); m[..., 3] = 1 - np.clip(np.sqrt((1 - m[..., 3]) ** 2 + np.clip(1 - ln[..., 0], 0, 1) * 0.6), 0, 1)
    nw = n @ basis; V = -d
    c = shade(acc[..., :3], nw, m, V, Lw)
    T = np.clip(t, 0, 4000)[..., None]
    haze = np.array([0.62, 0.52, 0.42], F) * 0.9
    c = c * np.exp(-T / 900) + haze * (1 - np.exp(-T / 900))
    c[~hit] = haze
    return Image.fromarray(to8(tone(c, ev)))


def panel(folder, spec):
    q = spec.split(":"); name = q[0]; metres = float(q[1]) if len(q) > 1 and q[1] else 2.0; kind = q[2] if len(q) > 2 else "ground"
    s = read(folder, name)
    L = np.array([0.80, 0.35, 0.42], F) if kind == "ground" else np.array([-0.62, 0.62, 0.48], F)
    W = Image.new("RGB", (540 + 540 + 960 + 8, 540 + 18), (20, 20, 20)); d = ImageDraw.Draw(W)
    d.text((4, 3), f"{name}  {s['a'].shape[1]} px  {metres} m   mean albedo {float((s['a'] * (0.2126, 0.7152, 0.0722)).sum(-1).mean()):.3f}  smooth {float(s['m'][..., 3].mean()):.2f}", fill=(255, 255, 255))
    W.paste(top(s, L, 540, tile=2), (0, 18))
    W.paste(top(s, L, 540, crop=(100, 100, min(540, s["a"].shape[0]))), (544, 18))
    W.paste(plane(s, metres) if kind == "ground" else plane(s, metres, wall=True, eye=1.6, pitch=2, yaw=38, sun_az=235, sun_el=14, dist=1.9), (1088, 18))
    return W


def cell(folder, spec, c=460):
    """Contact-sheet entry: a 1:1 crop over a perspective look."""
    q = spec.split(":"); name = q[0]; mx = [float(v) for v in q[1].split("x")] if len(q) > 1 and q[1] else [2.0]; metres = (mx[0], mx[-1]); kind = q[2] if len(q) > 2 else "ground"
    s = read(folder, name); L = np.array([0.80, 0.35, 0.42], F) if kind == "ground" else np.array([-0.62, 0.62, 0.48], F)
    p = c * 9 // 16; W = Image.new("RGB", (c + 4, c + p + 20), (20, 20, 20)); d = ImageDraw.Draw(W); d.text((4, 3), f"{name} {metres[0]:g} m", fill=(255, 255, 255)); H, w = s["a"].shape[:2]
    W.paste(top(s, L, crop=(60, 60, c)), (0, 16)); W.paste(plane(s, metres, c, p) if kind == "ground" else plane(s, metres, c, p, wall=True, eye=1.6, pitch=2, yaw=38, sun_az=235, sun_el=14, dist=1.9), (0, 18 + c))
    return W


if __name__ == "__main__":
    folder, out = sys.argv[1:3]; specs = sys.argv[3:]
    if specs[0].startswith("--grid"):
        n = int(specs[0].split("=")[1]); ps = [cell(folder, s) for s in specs[1:]]; w, h = ps[0].size; W = Image.new("RGB", (w * n, h * ((len(ps) + n - 1) // n)), (20, 20, 20))
        for i, p in enumerate(ps):
            W.paste(p, (i % n * w, i // n * h))
        W.save(out, quality=88); sys.exit()
    ps = [panel(folder, s) for s in specs]
    W = Image.new("RGB", (ps[0].size[0], sum(p.size[1] for p in ps)))
    y = 0
    for p in ps:
        W.paste(p, (0, y)); y += p.size[1]
    W.save(out, quality=90)
