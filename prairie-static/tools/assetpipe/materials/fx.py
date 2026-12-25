"""Effect sheets: lit smoke puffs, a flame flipbook from a small fluid solver, rain, splashes, windscreen water, sparks, fragments, lens dirt, water normals."""
import os
import numpy as np
from PIL import Image
from scipy import fft as sfft, ndimage as ndi
from ptex import *
from ground import photo, STRAW
from decals import leaf_cutouts, scatter_leaves
import macro

DOC = {}


def save(out, name, im, notes, ext="png", quality=92, **kw):
    p = out._p(name + "." + ext); im = np.asarray(im); Image.fromarray(im).save(p, **({"optimize": True} if ext == "png" else {"quality": quality, "subsampling": 0, "optimize": True})); out._note(name, p); DOC[name] = dict(texture=name, size=[im.shape[1], im.shape[0]], notes=notes, **kw); print(f"fx {name:28s} {os.path.getsize(p) / 1e6:5.2f} MB", flush=True)


def sheet(tiles, cols):
    h, w = tiles[0].shape[:2]; rows = (len(tiles) + cols - 1) // cols; o = np.zeros((rows * h, cols * w) + tiles[0].shape[2:], tiles[0].dtype)
    for i, t in enumerate(tiles):
        o[i // cols * h:(i // cols + 1) * h, i % cols * w:(i % cols + 1) * w] = t
    return o


# ---------------------------------------------------------------- smoke and dust

def noise3(n, *seed, beta=3.4, lo=1.5, hi=None):
    g = rng("n3", *seed).standard_normal((n, n, n), dtype=F); G = sfft.rfftn(g, workers=2); f = sfft.fftfreq(n, 1 / n).astype(F); fr = sfft.rfftfreq(n, 1 / n).astype(F); k = np.sqrt(f[:, None, None] ** 2 + f[None, :, None] ** 2 + fr[None, None] ** 2); k[0, 0, 0] = 1; a = k ** (-beta / 2) / (1 + (lo * 0.7 / k) ** 6)
    if hi: a *= np.exp(-(k / hi) ** 4)
    a[0, 0, 0] = 0; x = sfft.irfftn(G * a, s=(n, n, n), workers=2).astype(F); return x / x.std()


def puff(n, seed, density, billow, soft):
    """One cauliflower of smoke as a density cube [z toward viewer, y down, x]."""
    r = rng("puff", seed); g = (np.arange(n, dtype=F) + 0.5) / n * 2 - 1; z, y, x = np.meshgrid(g, g, g, indexing="ij"); big = noise3(n, seed, "a", beta=4.2, lo=1.2, hi=6); mid = noise3(n, seed, "b", beta=3.6, lo=4, hi=n / 3); d = np.full((n, n, n), 9.0, F)
    for _ in range(9):
        c = r.normal(0, 0.24, 3); s = r.uniform(0.24, 0.48); d = np.minimum(d, np.sqrt((x - c[0]) ** 2 + (y - c[1]) ** 2 + (z - c[2]) ** 2) - s)
    rr = np.sqrt(x * x + y * y + z * z); d = d + 0.10 * big * billow - 0.085 * np.abs(mid) * billow + 0.04 + 2.2 * np.maximum(rr - 0.58, 0) ** 1.5; return smooth(soft, -soft, d) * smooth(0.99, 0.90, rr) * density


def light(d, axis, flip, k):
    """Transmittance toward a light along one axis, with a wide soft second lobe standing in for multiple scattering."""
    x = np.flip(d, axis) if flip else d; t = np.cumsum(x, axis=axis) - 0.5 * x; t = np.exp(-t * k) * 0.62 + 0.38 * np.exp(-t * k * 0.22); return np.flip(t, axis) if flip else t


def puffs(out, name, n, size, count, cols, density, billow, soft, notes, seed):
    A, B = [], []
    for i in range(count):
        d = puff(n, (seed, i), density, billow, soft); k = 2.0 / n * 26; tau = np.cumsum(d[::-1], 0)[::-1] - 0.5 * d; T = np.exp(-tau * k); w = T * (1 - np.exp(-d * k)); al = 1 - np.exp(-d.sum(0) * k); al0 = np.maximum(al, 1e-3)
        L = [((light(d, ax, fl, k)) * w).sum(0) / al0 for ax, fl in ((2, True), (2, False), (1, False), (1, True), (0, False), (0, True))]        # right, left, top, bottom, back, front
        thick = d.sum(0) * k; im = [np.asarray(Image.fromarray(v.astype(F)).resize((size, size), Image.BICUBIC)) for v in L + [al, thick / 6]]; al = np.clip(im[6], 0, 1); fade = lambda v: np.clip(v, 0, 1)
        A.append(np.dstack([to8(fade(im[0])), to8(fade(im[1])), to8(fade(im[2])), to8(al)])); B.append(np.dstack([to8(fade(im[3])), to8(fade(im[4])), to8(fade(im[5])), to8(np.clip(im[7], 0, 1))]))
    save(out, name + "_rlt", sheet(A, cols), notes + " RGB = light from right, left, top; A = opacity.", frames=[cols, -(-count // cols)]); save(out, name + "_bbf", sheet(B, cols), "Companion: RGB = light from bottom, back, front; A = thickness.", frames=[cols, -(-count // cols)])


# ---------------------------------------------------------------- flame

def flame(out, n=96, size=128, frames=64):
    """Buoyant hot gas on a small grid: semi-Lagrangian advection, FFT pressure solve, vorticity confinement, cooling. The last frames cross-fade into the first so it loops."""
    H, W = n * 2, n * 2; ss = 2; r = rng("flame"); T = np.zeros((H, W), F); S = np.zeros((H, W), F); u = np.zeros((H, W), F); v = np.zeros((H, W), F); y, x = grid(H, W); ky = sfft.fftfreq(H)[:, None] * 2 * np.pi; kx = sfft.rfftfreq(W)[None] * 2 * np.pi; k2 = kx * kx + ky * ky; k2[0, 0] = 1; fr = []; blend = 12; warm = 70; cx = W / 2
    adv = lambda q, dt: ndi.map_coordinates(q, [y - v * dt, x - u * dt], order=1, mode="constant")
    base = np.exp(-((x - cx) / (W * 0.13)) ** 4) * np.exp(-((y - H * 0.90) / (H * 0.030)) ** 2); nz = [spectral(64, W, "fl", i, beta=1.4, lo=2, hi=24) for i in range(3)]
    for it in range((warm + frames + blend) * ss):
        t = it / ss; j = lambda k, sp: nz[k][int(t * sp) % 64] * (1 - (t * sp) % 1) + nz[k][int(t * sp + 1) % 64] * ((t * sp) % 1); fuel = base * np.clip(0.75 + 0.55 * j(0, 0.9)[None] + 0.35 * j(1, 2.3)[None], 0, 2); T = np.maximum(T, fuel * 1.1); u = u + base * 0.35 * j(2, 1.1)[None]
        w = (np.roll(v, -1, 1) - np.roll(v, 1, 1) - np.roll(u, -1, 0) + np.roll(u, 1, 0)) * 0.5; aw = np.abs(w); gx = np.roll(aw, -1, 1) - np.roll(aw, 1, 1); gy = np.roll(aw, -1, 0) - np.roll(aw, 1, 0); m = np.sqrt(gx * gx + gy * gy) + 1e-4; e = 0.42; u = u + e * gy / m * w; v = v - e * gx / m * w - 0.17 * T + 0.02 * S
        u = u + 0.0022 * (cx - x) * smooth(H * 0.95, H * 0.3, y) * (T > 0.05) * 0.4
        div = (np.roll(u, -1, 1) - np.roll(u, 1, 1) + np.roll(v, -1, 0) - np.roll(v, 1, 0)) * 0.5 - 0.030 * T * (T > 0.4); P = -sfft.rfft2(div) / k2; P[0, 0] = 0; p = sfft.irfft2(P, s=(H, W)).astype(F); u = (u - (np.roll(p, -1, 1) - np.roll(p, 1, 1)) * 0.5) * 0.992; v = (v - (np.roll(p, -1, 0) - np.roll(p, 1, 0)) * 0.5) * 0.992
        sp = np.sqrt(u * u + v * v); lim = np.minimum(1, 5.5 / np.maximum(sp, 1e-3)); u, v = u * lim, v * lim; u2, v2, T2 = adv(u, 1.0), adv(v, 1.0), adv(T, 1.0); S = adv(S, 1.0); u, v = u2, v2; T = np.maximum(0, T2 - 0.0125 - 0.022 * T2 ** 3 * 0.5); S = np.maximum(0, S * 0.985 + 0.02 * smooth(0.45, 0.15, T2) * smooth(0.02, 0.12, T2))
        if it % ss == ss - 1 and t >= warm: fr.append((T.copy(), S.copy()))
    seq = [tuple(a * (1 - max(0, 1 - i / blend)) + b * max(0, 1 - i / blend) for a, b in zip(fr[i], fr[(i + frames)] if i < blend else fr[i])) for i in range(frames)]; tiles = []
    for T, S in seq:
        T = np.asarray(Image.fromarray(T).resize((size, size), Image.LANCZOS)); q = np.clip(T, 0, 1.2); c = ramp(q, [(0, "#000000"), (0.10, "#1a0400"), (0.28, "#7a1c02"), (0.48, "#d8560a"), (0.68, "#ffa030"), (0.9, "#ffe08a"), (1.2, "#fff6d8")]); yy = np.linspace(0, 1, size)[:, None]; side = smooth(1.0, 0.86, np.abs(np.linspace(-1, 1, size))[None]) * smooth(0, 0.06, yy); tiles.append(np.dstack([to8(srgb(c * side[..., None])), to8(smooth(0.06, 0.5, q) * side)]))
    save(out, "fx_flame", sheet(tiles, 8), "8 x 8 looping flame, 64 frames, about 24 per second, base at the bottom centre of each cell. RGB sRGB emission colour, A cover. Use additive or premultiplied.", frames=[8, 8], fps=24)


# ---------------------------------------------------------------- water

def droplet_field(n, seed, count, size, elong=1.0, cull=True):
    r = rng("drop", seed); p = r.random((count, 2)); rad = size[0] + (size[1] - size[0]) * r.random(count) ** 3.2; o = np.argsort(-rad); p, rad = p[o], rad[o]; H = np.zeros((n, n), F); ID = np.zeros((n, n), F); keep = []
    for i in range(count):
        if cull and keep:
            q = np.array(keep); d = (p[i] - q[:, :2] + 0.5) % 1 - 0.5
            if (np.hypot(*d.T) < (q[:, 2] + rad[i]) * 1.08).any(): continue
        keep.append((*p[i], rad[i])); s = int(np.ceil(rad[i] * n * 1.5 * elong)) + 1; cx, cy = p[i] * n; g = np.arange(-s, s + 1); yy, xx = np.meshgrid(g, g, indexing="ij"); a = r.uniform(0, 6.28); X, Y = xx + int(cx) + 0.5 - cx, (yy + int(cy) + 0.5 - cy) / elong; th = np.arctan2(Y, X); R = rad[i] * n * (1 + 0.10 * np.sin(2 * th + a) + 0.06 * np.sin(3 * th + a * 2)); q = np.hypot(X, Y) / R; h = np.sqrt(np.maximum(1 - q ** 2.6, 0)) * rad[i] * 0.42; I = ((yy + int(cy)) % n, (xx + int(cx)) % n); b = h > H[I]; H[I] = np.where(b, h, H[I]); ID[I] = np.where(b, r.random(), ID[I])
    return H, ID


def windscreen(out):
    n = 1024; H, I = droplet_field(n, "wd", 2600, (0.0016, 0.0115), 1.12); h2, i2 = droplet_field(n, "wd2", 5200, (0.0007, 0.0016), 1.0, False); I = np.where(H > 0, I, i2); H = np.maximum(H, h2); nr = normal_from_height(blur(H, 0.7), 1, 1, 1.35)
    save(out, "fx_windshield_drops", np.dstack([to8(nr[..., 0] * 0.5 + 0.5), to8(nr[..., 1] * 0.5 + 0.5), to8(norm01(H, 0, 99.8)), to8(I * (H > 0))]), "Tiling, 0.35 m. RG normal, B water thickness, A one random value per drop (threshold it with rain amount to let drops appear and be wiped one by one).", metres=0.35)
    r = rng("rv"); h = np.zeros((n, n), F); ph = np.zeros((n, n), F); y = np.arange(n)
    for k in range(26):
        x = r.uniform(0, n) + 9 * spectral(8, n, "rv", k, beta=2.0, lo=2, hi=26)[3] + 3.0 * spectral(8, n, "rvb", k, beta=1.4, lo=8, hi=80)[3]; wd = r.uniform(2.6, 6.5) * np.clip(1 + 0.45 * spectral(8, n, "rvw", k, beta=1.6, lo=3, hi=50)[3], 0.3, 2.0); beads = np.clip(spectral(8, n, "rvd", k, beta=1.5, lo=4, hi=40)[3], 0, 3)
        for dx in range(-22, 23):
            xi = np.floor(x).astype(int) + dx; q = (xi + 0.5 - x) / (wd * (1 + 0.5 * beads)); v = np.sqrt(np.maximum(0, 1 - q * q)) * wd / n * 0.45 * (0.55 + 0.6 * beads); xi %= n; b = v > h[y, xi]; h[y[b], xi[b]] = v[b]; ph[y[b], xi[b]] = r.random()
    nr = normal_from_height(blur(h, 1.0), 1, 1, 1.5); save(out, "fx_windshield_rivulets", np.dstack([to8(nr[..., 0] * 0.5 + 0.5), to8(nr[..., 1] * 0.5 + 0.5), to8(norm01(h, 0, 99.8)), to8(ph * (h > 0))]), "Tiling, 0.35 m, runs along V: scroll V down (or up with airspeed). RG normal, B thickness, A random value per run.", metres=0.35)


def waves(out):
    n = 512
    for name, comps, notes in (("water_ripple_n", ((14, 60, 0.55, 1.0, 0.0), (30, 140, 0.35, 1.0, 0.6)), "Tiling, 4 m. Wind ripple and small chop."), ("water_flow_n", ((5, 40, 0.8, 2.4, 0.0), (16, 110, 0.4, 1.7, 0.15)), "Tiling, 6 m. River surface drawn out along V, the direction of flow.")):
        h = sum(a * spectral(n, n, name, i, beta=2.6, lo=lo, hi=hi, ay=st, angle=an) for i, (lo, hi, a, st, an) in enumerate(comps)); h = h + 0.18 * np.abs(h); nr = normal_from_height(h * 0.010, 4, 4, 1.0); save(out, name, to8(nr * 0.5 + 0.5), notes, "jpg", 90)
    p = jitter_points(16, 18, "foam"); wx = 0.02 * spectral(n, n, "fo1", beta=2, lo=2, hi=20); d, i, _ = worley(n, n, p, 1, 1, 3, wx, wx.T); web = smooth(0.016, 0.002, d[..., 1] - d[..., 0]); d2, _, _ = worley(n, n, jitter_points(48, 54, "foam2"), 1, 1, 2, wx * 0.5, wx.T * 0.5); web2 = smooth(0.006, 0.001, d2[..., 1] - d2[..., 0]); m = u01(spectral(n, n, "fo2", beta=2, lo=2, hi=30)); b = sat(0.85 * web * (0.4 + m) + 0.5 * web2 * m); save(out, "water_foam", np.dstack([to8(b), to8(sat(b * smooth(0.35, 0.8, m))), to8(m)]), "Tiling, 3 m. R foam web, G broken foam, B patchiness.", "jpg", 88, metres=3)


def splash(out):
    n = 128; N = n * 2; fr = []; r = rng("spl"); k = 34; ang = r.uniform(0, 2 * np.pi, k); v0 = r.uniform(0.6, 1.3, k); vz = r.uniform(0.8, 1.7, k); sz = r.uniform(0.7, 2.4, k); y, x = grid(N, N); x = (x + 0.5) / N * 2 - 1; y = (0.80 - (y + 0.5) / N) * 2; th = np.linspace(0, 2 * np.pi, 900, endpoint=False); jag = np.interp(th, np.linspace(0, 2 * np.pi, 512), spectral(8, 512, "sp", beta=0.9, lo=7, hi=60)[3])
    for f in range(16):
        t = (f + 0.6) / 16; a = np.zeros((N, N), F); R = 0.12 + 0.60 * t ** 0.6; e = np.hypot(x / R, (y + 0.01) / (R * 0.28)); a = np.maximum(a, (smooth(0.16, 0.02, np.abs(e - 1)) * 0.55 + 0.12 * (e < 1)) * (1 - t) ** 1.1); hc = 0.62 * np.sin(np.pi * min(1.0, t * 1.15 + 0.08)) * (1 - 0.35 * t); acc = np.zeros((N, N), F)
        for q in np.linspace(0, 1, 70):                       # the crown: a flaring sheet, torn into fingers at the rim
            hh = q * hc * (0.72 + 0.34 * jag); on = q < 0.62 + 0.38 * smooth(0.2, 1.4, jag); fl = R * (0.62 + 0.34 * q ** 1.4); px = np.cos(th) * fl; py = np.sin(th) * fl * 0.28 + hh; ix = ((px + 1) / 2 * N).astype(int); iy = ((0.80 - py / 2) * N).astype(int); ok = on & (ix >= 0) & (ix < N) & (iy >= 0) & (iy < N); np.add.at(acc, (iy[ok], ix[ok]), (0.10 + 0.32 * q ** 3))
        a = np.maximum(a, 1 - np.exp(-blur(acc, 0.8) * (1 - t) ** 0.8))
        for j in range(k):
            px = np.cos(ang[j]) * v0[j] * (0.10 + t * 0.78); py = np.sin(ang[j]) * 0.25 * v0[j] * t + vz[j] * t * 1.5 - 1.95 * t * t; s = sz[j] * 0.011 * (1.15 - 0.5 * t)
            if py > -0.12: a = np.maximum(a, smooth(1.0, 0.45, np.hypot((x - px) / s, (y - py) / (s * (1 + 0.35 * abs(1.5 * vz[j] - 3.9 * t))))) * 0.95)
        fr.append(np.dstack([np.full((n, n, 3), 255, np.uint8), to8(shrink(a.astype(F), 2))]))
    save(out, "fx_splash", sheet(fr, 4), "4 x 4 raindrop splash seen from the side, 16 frames, about 0.25 s. White with alpha; the water surface is 20% above the bottom of the cell.", frames=[4, 4], fps=60)


def rain(out):
    n = 512; r = rng("rain"); t = []
    for i in range(8):
        h, w = n, n // 8; y, x = grid(h, w); u = (x + 0.5) / w - 0.5; v = (y + 0.5) / h; cx = 0.03 * np.sin(v * 5 + i) * (i % 3 == 0); wd = r.uniform(0.045, 0.12); a = np.exp(-((u - cx) / wd) ** 2) * smooth(0.0, r.uniform(0.15, 0.5), v) * smooth(1.0, r.uniform(0.80, 0.93), v); nn = spectral(8, h, "rn", i, beta=1.0, lo=2, hi=20)[3][:, None]; a = a * np.clip(0.75 + 0.25 * nn, 0.2, 1.3); sx = np.clip((u - cx) / wd, -1, 1); t.append(np.dstack([to8(sx * 0.5 + 0.5), np.full((h, w), 128, np.uint8), to8(np.exp(-((u - cx) / (wd * 0.35)) ** 2)), to8(a)]))
    save(out, "fx_rain_streaks", np.concatenate(t, 1), "8 streaks side by side (64 x 512 each). RG normal across the streak, B core highlight, A opacity.", frames=[8, 1])


def sparks(out):
    t = []; r = rng("sparks")
    for i in range(8):
        n = 128; y, x = grid(n, n); u = (x + 0.5) / n * 2 - 1; v = (y + 0.5) / n * 2 - 1
        if i < 4: c = 0.12 * (i - 1.5) * (v * v - 0.4); a = np.exp(-((u - c) / (0.030 + 0.03 * (1 - v) / 2)) ** 2) * smooth(-0.95, 0.75, v) * smooth(0.98, 0.86, v)
        else: d = np.hypot(u, v); th = np.arctan2(v, u); a = np.exp(-(d / 0.10) ** 2) + 0.35 * np.exp(-d / 0.16) * sum(np.exp(-((((th - r.uniform(0, 6.28)) + np.pi) % (2 * np.pi) - np.pi) / 0.05) ** 2) for _ in range(3 + i)) * smooth(0.9, 0.3, d)
        q = np.clip(a, 0, 1.2); t.append(np.dstack([to8(srgb(ramp(q, [(0, "#000000"), (0.25, "#6b1d04"), (0.55, "#e8781a"), (0.85, "#ffd27a"), (1.2, "#ffffff")]))), to8(q)]))
    save(out, "fx_sparks", sheet(t, 4), "4 x 2: four flying sparks (head at the bottom), four pops. sRGB emission, additive.", frames=[4, 2])


# ---------------------------------------------------------------- fragments and lens

def fragments(out):
    n = 128; k = 3; A = np.zeros((n * 4, n * 8, 3), F); AL = np.zeros((n * 4, n * 8), F); HH = np.zeros((n * 4, n * 8), F); r = rng("frag"); green = [(0, "#4e5c33"), (0.5, "#63703d"), (1, "#7f8450")]; kinds = []
    for i in range(32):
        N = n * k; c0 = np.array([[N / 2, N / 2]])
        if i < 8: L = Layers(N, N, 6, wrap=False); scatter_leaves(L, N, N, 1, (N * 0.86, N * 0.9), ("f", i), green if i < 5 else [(0, "#6d5436"), (1, "#8d7448")], xy=c0); kinds.append("leaf")
        else:
            L = Layers(N, N, 5, wrap=False); kinds.append("straw" if i < 20 else "chaff" if i < 26 else "splinter"); sp = i >= 26; m = 1 if i < 20 else int(r.integers(5, 11)) if i < 26 else 11; ln = (N * (0.9 if m == 1 else 0.40)) if not sp else N * r.uniform(0.45, 0.92, (m, 1)); a = np.pi / 2 + r.normal(0, 0.035, m) if m == 1 or sp else r.uniform(0, np.pi, m); c = c0 + (np.stack([r.normal(0, N * 0.040, m), r.normal(0, N * 0.05, m)], -1) if sp else r.normal(0, N * 0.15, (m, 2)) if m > 1 else 0); d = np.stack([np.cos(a), np.sin(a)], -1); bend = r.normal(0, 0.10 if i < 20 else 0.05, (m, 1)) * ln; s = np.stack([-d[:, 1], d[:, 0]], -1); wd = np.full(m, N * (r.uniform(0.045, 0.085) if i < 20 else 0.04 if i < 26 else r.uniform(0.05, 0.085))); col = ramp(r.random(m), STRAW if i < 26 else [(0, "#a97c4e"), (0.5, "#c99e6b"), (1, "#8a5f3a")])
            strands(L, np.stack([c - d * ln / 2, c + s * bend, c + d * ln / 2], 1), wd, np.zeros((m, 3)) + r.random((m, 1)) * 0.001, np.stack([col, col * 0.85], 1), profile=wd / 8, across=int(wd.max() * 1.5), taper=(1.0, 0.75 if i < 26 else 0.08))
        z, at, hit = L.done(0); al = shrink(hit.astype(F), k); c = shrink(at[..., :3] * hit[..., None], k) / np.maximum(al, 1e-3)[..., None]; y, x = i // 8 * n, i % 8 * n; g = spectral(n, n, "fg", i, beta=0.8, lo=6, ay=6); A[y:y + n, x:x + n] = bleed(c, al, 0.2) * (1 + 0.08 * g)[..., None]; AL[y:y + n, x:x + n] = al; z = shrink(z, k); HH[y:y + n, x:x + n] = z / max(z.max(), 1e-6) * 0.05 if i >= 8 else z * 6
    s = srgb(A); save(out, "fx_fragments_a", np.dstack([to8(s), to8(AL)]), "8 x 4 cells: 8 torn leaves, 12 straws (long axis V), 6 chaff clusters, 6 wood splinters. sRGB albedo and alpha, two-sided.", frames=[8, 4], kinds=kinds); save(out, "fx_fragments_n", to8(normal_from_height(HH, 8, 4, 1.0) * 0.5 + 0.5), "Normals for fx_fragments_a.", "jpg", 88, frames=[8, 4])


def lens(out):
    h, w = 512, 1024; r = rng("lens"); y, x = grid(h, w); a = np.zeros((h, w), F); iso = lambda *s, ay=1.0, **k: spectral(h, w, *s, ay=ay * w / h, **k); film = u01(iso("ln1", beta=2.4, lo=1.5, hi=20)) * 0.10; smear = smooth(0.4, 2.2, iso("ln2", beta=1.2, lo=5, hi=200, ay=0.12, angle=0.5) + 0.8 * iso("ln3", beta=2.2, lo=1.5, hi=6)) * 0.28
    for i in range(240):
        cx, cy = r.uniform(0, w), r.uniform(0, h); R = 1.5 + 26 * r.random() ** 3.5; s = int(R * 1.4) + 2; x0, x1, y0, y1 = max(0, int(cx - s)), min(w, int(cx + s)), max(0, int(cy - s)), min(h, int(cy + s)); q = np.hypot(x[y0:y1, x0:x1] - cx, y[y0:y1, x0:x1] - cy) / R; v = r.uniform(0.10, 0.6) * (0.55 * smooth(1.05, 0.85, q) + 0.45 * np.exp(-((q - 0.92) / 0.10) ** 2)); a[y0:y1, x0:x1] = np.maximum(a[y0:y1, x0:x1], v)
    L = Layers(h, w, 5, wrap=False); n = 26; c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); p1 = c + r.normal(0, 22, (n, 2)); strands(L, np.stack([c, p1, p1 + r.normal(0, 26, (n, 2))], 1), r.uniform(0.8, 1.8, n), np.zeros((n, 3)), np.ones((n, 3), F), across=3); _, at, hit = L.done(); a = np.maximum(a, blur(hit.astype(F), 0.9) * 0.4); v = np.hypot(x / w - 0.5, y / h - 0.5) * 1.5; o = (film + smear + a * 0.8) * (0.45 + 0.75 * v); save(out, "fx_lens_dirt", to8(np.clip(o, 0, 1)[..., None] * np.array([1.0, 0.97, 0.90])), "Multiply bloom or sun glare by this; stretch over the screen.", "jpg", 86)


def build(out):
    DOC.clear(); puffs(out, "fx_smoke", 96, 256, 16, 4, 1.0, 1.0, 0.055, "Sixteen dense smoke puffs, 4 x 4.", "s"); puffs(out, "fx_dust", 96, 256, 16, 4, 0.30, 1.45, 0.24, "Sixteen thin, ragged dust puffs, 4 x 4.", "d")
    flame(out); windscreen(out); waves(out); splash(out); rain(out); sparks(out); fragments(out); lens(out); return dict(DOC)
