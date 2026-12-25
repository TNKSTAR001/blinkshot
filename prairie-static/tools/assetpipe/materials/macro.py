"""Large-scale variation: field colour, drainage, tyre tracks, road cross sections, silo and wall staining. Linear data unless a file ends in _a."""
import heapq, os
import numpy as np
from PIL import Image
from ptex import *

DOC = {}


def write(out, name, chans, notes, metres, ext="png", quality=92, srgb_=False):
    im = np.dstack([to8(c) for c in chans]) if isinstance(chans, (list, tuple)) else to8(srgb(chans) if srgb_ else chans)
    p = out._p(name + "." + ext); Image.fromarray(im).save(p, **({"optimize": True} if ext == "png" else {"quality": quality, "subsampling": 0, "optimize": True})); out._note(name, p); DOC[name] = dict(texture=name, size=[im.shape[1], im.shape[0]], metres=metres, linear=not srgb_, notes=notes); print(f"macro {name:28s} {os.path.getsize(p) / 1e6:5.2f} MB", flush=True)


def drainage(n, seed, outlets=5):
    """Priority flood from a few low points of a tiling plain, then flow accumulation up the resulting tree: swales that join the way water would."""
    z = spectral(n, n, seed, "z", beta=3.4, lo=1.5, hi=n / 6) + 0.10 * spectral(n, n, seed, "z2", beta=1.6, lo=6, hi=n / 5); Z = z.ravel().tolist(); low = blur(z, n / 20).copy(); seeds = []
    for _ in range(outlets):
        i = int(np.argmin(low)); seeds.append(i); yy, xx = grid(n, n); dy = (yy - i // n + n / 2) % n - n / 2; dx = (xx - i % n + n / 2) % n - n / 2; low = np.where(np.hypot(dy, dx) < n * 0.22, 9.0, low)
    to = [-1] * (n * n); seen = bytearray(n * n); heap = [(Z[i], i) for i in seeds]; order = []
    for i in seeds: seen[i] = 1
    heapq.heapify(heap)
    while heap:
        h, i = heapq.heappop(heap); order.append(i); y, x = divmod(i, n)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                j = (y + dy) % n * n + (x + dx) % n
                if not seen[j]:
                    seen[j] = 1; to[j] = i; heapq.heappush(heap, (max(h + 1e-5, Z[j] + 0.0004 * (abs(dy) + abs(dx) == 2)), j))
    a = [1.0] * (n * n)
    for i in reversed(order):
        if to[i] >= 0: a[to[i]] += a[i]
    return z, np.log(np.array(a, F).reshape(n, n))


def up(x, k):
    h, w = x.shape; y, xx = grid(h * k, w * k); return sample(x, (xx + 0.5) / k - 0.5, (y + 0.5) / k - 0.5)


def fields(out):
    n = 512; z, a = drainage(n, "drain"); wet = np.clip((a - 3.2) / 6.5, 0, 1); wet = norm01(0.55 * blur(wet, 1.0) + 0.9 * blur(wet, 3.0) + 1.0 * blur(wet, 9), 1, 99.7); zz = z / z.std()
    s1 = spectral(n, n, "mf1", beta=2.0, lo=2, hi=30); s2 = spectral(n, n, "mf2", beta=1.6, lo=8, hi=200); s3 = spectral(n, n, "mf3", beta=1.0, lo=40)
    R = u01(0.62 * s1 + 0.52 * s2 + 0.30 * s3); G = sat(0.80 * wet + 0.25 * u01(0.9 * -zz + 0.4 * s2) * (0.3 + 0.7 * wet)); B = u01(0.72 * spectral(n, n, "mf4", beta=2.4, lo=2, hi=24) + 0.45 * s2 + 0.35 * (wet - 0.3)); A = u01(0.8 * spectral(n, n, "mf5", beta=1.0, lo=20, hi=160) + 0.4 * s3)
    write(out, "ground_macro_fields", [R, G, B, A], "Tile over 512 m. R brightness, G drainage and green-up (dendritic swales), B crop vigour or ripeness, A fine mottling. All tile, all spread over 0..1 with mean near a half (G is mostly low).", [512, 512])


def tracks(out):
    n = 1024; m = 36.576; y, x = grid(n, n); X = (x + 0.5) / n * m; Y = (y + 0.5) / n * m; wob = lambda s, a, lo=1, hi=5: a * spectral(8, n, "tw", s, beta=2.4, lo=lo, hi=hi)[3][:, None]; s2 = spectral(n, n, "tr2", beta=1.5, lo=10, hi=250); wear = u01(spectral(n, n, "tr1", beta=2, lo=2, hi=14))
    per = lambda d: np.abs((d + m / 2) % m - m / 2); band = lambda c, hw, soft=0.06: smooth(hw + soft, hw - soft, per(X - c) + 0.05 * s2)
    w0 = wob(0, 0.10); tram = np.maximum(band(12.0 + w0, 0.24), band(14.1 + w0, 0.24)) * (0.65 + 0.35 * wear)
    pas = 9.144; t = (X + 0.05 * wob(1, 1.0)) / pas; ov = np.exp(-(np.abs(t - np.round(t)) * pas / 0.22) ** 2); r = rng("tr"); tone = r.normal(0, 1, 4)[np.floor(t).astype(int) % 4]; passes = sat(0.5 + 0.06 * tone + 0.30 * ov * (0.5 + 0.5 * wear))
    trail = np.zeros((n, n), F)
    for k in range(3):                                        # cattle and pickup trails wander right round the tile
        c = m * (0.2 + 0.3 * k) + 5.5 * spectral(8, n, "ct", k, beta=2.8, lo=1, hi=5)[3][:, None]; wd = 0.16 if k else 0.22
        for o in ((0,) if k else (-0.8, 0.8)):
            trail = np.maximum(trail, smooth(wd + 0.14, wd - 0.10, per(X - c - o) + 0.05 * s2) * (0.45 + 0.55 * wear) * (1.0 if k == 0 else 0.7))
    patch = smooth(0.9, 2.0, spectral(n, n, "tr3", beta=1.8, lo=6, hi=60)); write(out, "ground_macro_tracks", [tram, passes, trail, patch], "Tile over 36.6 m. R sprayer tramline pair along V, G drill passes 9.14 m wide with doubled seams (0.5 neutral), B two-track and cattle trails for pasture, A bare patches.", [m, m])


def road(out):
    h, w = 1024, 256; y, x = grid(h, w); u = (x + 0.5) / w * 7.4 - 3.7; ay = 0.25; iso = lambda *s, **k: spectral(h, w, *s, ay=w / h, **k); v1 = spectral(h, 8, "rd1", beta=1.8, lo=2, hi=60)[:, 3:4]; n1 = iso("rd2", beta=1.8, lo=2, hi=40); n2 = iso("rd3", beta=1.2, lo=8, hi=110); lane = np.abs(np.abs(u) - 1.85)
    wheel = np.exp(-((lane - 0.90) / 0.30) ** 2); oil = np.exp(-(lane / 0.26) ** 2) * (0.75 + 0.35 * v1); edge = smooth(3.15, 3.7, np.abs(u) + 0.10 * n1); seam = np.exp(-(np.abs(u - 0.02 * v1) / 0.05) ** 2)
    R = sat(0.52 + 0.10 * wheel - 0.17 * oil + 0.045 * n1 + 0.03 * n2 + 0.08 * edge); G = sat(0.75 * seam * smooth(-0.6, 0.6, v1) + 0.65 * smooth(1.7, 2.5, n2 + 0.7 * wheel) + 0.5 * smooth(0.8, 1.0, edge + 0.2 * n2)); B = sat(edge * (0.75 + 0.2 * n2) + 0.10 * smooth(0.6, 2.0, n1)); A = sat(0.80 * wheel * (0.7 + 0.3 * n1) + 0.25 * edge)
    write(out, "road_profile_blacktop", [R, G, B, A], "Cross section of CR14: U spans the 7.4 m between lane edges, V repeats every 29.6 m. R brightness (0.5 neutral; polished wheel paths, oil strip), G crack and ravel likelihood, B dust and grit from the shoulder, A rut depth for standing water.", [7.4, 29.6])
    u = (x + 0.5) / w * 6.6 - 3.3; p = np.exp(-((np.abs(u) - 0.85) / 0.30) ** 2); q = np.exp(-((np.abs(u) - 2.25) / 0.28) ** 2) * 0.35; pack = np.maximum(p, q) * (0.8 + 0.2 * n1); berm = np.exp(-((np.abs(u) - 2.95) / 0.22) ** 2) + 0.55 * np.exp(-(u / 0.28) ** 2) + 0.35 * np.exp(-((np.abs(u) - 1.55) / 0.20) ** 2)
    write(out, "road_profile_gravel", [sat(0.45 + 0.17 * pack - 0.05 * berm + 0.05 * n1 + 0.03 * n2), sat(berm * (0.75 + 0.25 * n2)), sat(smooth(2.9, 3.3, np.abs(u) + 0.12 * n1) * 0.9 + 0.20 * np.exp(-(u / 0.22) ** 2) * smooth(0.2, 1.4, n1)), sat(0.75 * pack + 0.1 * n1)], "Cross section of gravel or clay roads: U spans 6.6 m, V repeats every 26.4 m. R brightness, G loose rock windrows, B grass creeping in, A rut depth.", [6.6, 26.4])


def silo(out):
    h, w = 1024, 512; y, x = grid(h, w); v = (y + 0.5) / h; iso = lambda *s, ay=1.0, **k: spectral(h, w, *s, ay=ay * w / h, **k); big = iso("si0", beta=2, lo=2, hi=9); streak = iso("si1", beta=1.3, lo=6, hi=170, ay=26); mid = iso("si2", beta=1.6, lo=6, hi=80); r = rng("silo"); src = np.zeros((h, w), F); xs = r.integers(0, w, 70); src[2, xs] = r.uniform(0.3, 1, 70); src = blur(src, 0.8, 0.5) * 2.6
    L = 60 + 260 * r.random(w) ** 2; run = np.zeros((h, w), F); row = np.zeros(w, F); L = blur(np.tile(L[None], (8, 1)).astype(F), 1.2)[3]
    for i in range(h):
        row = np.maximum(row * np.exp(-1 / L), src[i]); run[i] = row
    run = blur(np.concatenate([run, run[::-1]]), 0.9, 2.5)[:h] * (0.75 + 0.25 * streak).clip(0.1, 1.4); top = np.exp(-v / 0.06) * (0.7 + 0.3 * mid); base = smooth(0.90, 1.0, v + 0.035 * mid + 0.02 * big); bands = np.zeros(h, F); k = 0
    while k < h:                                              # one pour a day, 5 to 9 m high
        s = int(r.uniform(5, 9) / 38 * h); bands[k:k + s] = r.normal(0, 1); k += s
    bands = blur(np.tile(bands[:, None], (1, 8)), 0.0001, 1.0)[:, 3:4]; t = 1 + 0.045 * bands + 0.035 * big + 0.045 * streak; c = np.ones((h, w, 3), F) * np.clip(t, 0.7, 1.15)[..., None]; c = mix(c, c * np.array([0.52, 0.49, 0.455], F), sat(run * 0.9 + 0.45 * top)); c = mix(c, c * np.array([0.60, 0.50, 0.40], F), base * 0.8); c = mix(c, c * np.array([1.08, 1.07, 1.03], F), smooth(0.8, 2, streak + 0.3 * big) * 0.6)
    write(out, "bld_silo_stain_a", np.clip(c * 0.8, 0, 1), "Multiply by 1.25 over concrete_silo. U wraps the shaft once (tiles), V is the full 38 m height, top of the image is the top of the shaft.", ["circumference", 38], ext="jpg", srgb_=True)


def grime_map(out):
    n = 512; run = spectral(n, n, "gm1", beta=1.3, lo=6, hi=200, ay=11); m = spectral(n, n, "gm2", beta=1.8, lo=3, hi=60); f = spectral(n, n, "gm3", beta=1.0, lo=30); src = smooth(2.3, 3.2, spectral(n, n, "gm4", beta=1.0, lo=12, hi=120)); d = blur(drips(src, 60 + 25 * m, 0.2 * f), 0.8, 2)
    write(out, "bld_grime", [u01(0.9 * run + 0.35 * m), sat(d), u01(0.9 * m + 0.4 * f), u01(0.55 * spectral(n, n, "gm5", beta=2.6, lo=1.5, hi=9) + 0.6 * m)], "Tile over 4 m on walls, V up. R rain streaking, G distinct drips, B blotch, A slow tone drift.", [4, 4])


def build(out):
    DOC.clear()
    for f in (fields, tracks, road, silo, grime_map):
        f(out)
    return dict(DOC)
