"""Road decal atlas: one 2048 sheet at 512 px per metre. Strips marked tile_u repeat along U and fade out across V."""
import numpy as np
from PIL import Image
from scipy import ndimage as ndi
import ptex
from ptex import *
from ground import photo, quilt, crack_plates, STRAW, DEAD
import sources

PPM = 512
ITEMS = {}


def spectral(h, w, *seed, ay=1.0, **kw):
    """Same as ptex.spectral but isotropic in pixels on long strips; lo and hi are cycles per width."""
    return ptex.spectral(h, w, *seed, ay=ay * w / h, **kw)


def item(name, x, y, w, h, **kw):
    def deco(fn):
        ITEMS[name] = dict(px=(x, y, w, h), fn=fn, **kw); return fn
    return deco


def noise1(n, *seed, **kw):
    return spectral(8, n, *seed, **kw)[3]


def edge_dist(mask):
    """Distance in metres from each pixel to the mask, repeating along U."""
    h, w = mask.shape; t = np.concatenate([mask] * 3, 1); return (ndi.distance_transform_edt(~t)[:, w:2 * w] / PPM).astype(F)


def crack_path(h, w, seed, amp, thick, branches=0, y0=0.5):
    """Draws a wandering crack along U; returns distance to its centre line (metres) and local half width."""
    r = rng("cp", seed); y = h * y0 + amp * PPM * noise1(w, seed, "y", beta=2.0, lo=1, hi=w / 7); m = np.zeros((h, w), bool); k = np.clip(1 + 0.6 * noise1(w, seed, "w", beta=1.5, lo=2, hi=60), 0.2, 2.4)
    for a, b in zip(np.r_[0:w], np.r_[1:w, 0]):
        lo, hi = sorted((y[a], y[b])); m[int(np.clip(lo, 0, h - 1)):int(np.clip(hi, 0, h - 1)) + 1, a] = True
    d = edge_dist(m); t = np.broadcast_to(k * thick, (h, w)).copy()
    for _ in range(branches):
        x0 = r.integers(0, w); n = int(r.uniform(0.06, 0.30) * PPM); side = r.choice((-1, 1)); ang = r.uniform(0.35, 1.2); wob = np.cumsum(r.normal(0, 0.16, n)); wob = wob - wob[0]; px = x0 + np.cumsum(np.cos(ang + wob) * r.choice((-1, 1))); py = y[x0] + side * np.cumsum(np.sin(ang + wob * 0.7)); q = np.zeros((h, w), bool); ok = (py >= 1) & (py < h - 1); q[py[ok].astype(int), px[ok].astype(int) % w] = True
        if not ok.any(): continue
        dq = edge_dist(q); yy = np.arange(h)[:, None]; reach = np.abs(yy - y[x0]) / max(1.0, abs(py[ok][-1] - y[x0])); tq = np.broadcast_to(thick * 0.75 * np.clip(1 - reach, 0.08, 1), (h, w)); use = dq / tq < d / t; d = np.where(use, dq, d); t = np.where(use, tq, t)
    return d, t


def fade_v(h, w, seed, a=0.10, b=0.22, rough=0.05):
    """1 in the middle of the strip, 0 at its long edges, with a ragged falloff."""
    y, _ = grid(h, w); t = np.minimum(y + 0.5, h - y - 0.5) / h; return smooth(a, b, t + rough * spectral(h, w, seed, "fv", beta=1.6, lo=3, hi=60))


def blob(h, w, seed, r0=0.40, rough=0.12, soft=0.02, ax=1.0):
    y, x = grid(h, w); u = ((x + 0.5) / w - 0.5) * ax * 2; v = ((y + 0.5) / h - 0.5) * 2; e = np.maximum(np.abs(u) ** 2.4 + np.abs(v) ** 2.4, 1e-6) ** (1 / 2.4)
    rim = smooth(1.0, 0.90, np.maximum(np.abs(((x + 0.5) / w - 0.5) * 2), np.abs(v)))
    return smooth(r0 * 2 + soft, r0 * 2 - soft, e + rough * spectral(h, w, seed, "bl", beta=2.0, lo=1.5, hi=26)) * rim


def asphalt_tone(h, w, seed, colour, spread=0.6):
    q = mosaic(h, w, {"a": photo("concrete_floor_01", 640), "n": photo("concrete_floor_01", 640, "n")}, max(2, w // 200), seed); a = retone(q["a"], hexlin(colour), spread=spread, sat_mul=0.3); return a, height_from_normal(q["n"], w / PPM, h / PPM)


@item("crack_long", 0, 0, 2048, 256, tile_u=True, notes="Open crack with spalled lips and a few branches. Lay along or across the lane.")
def crack_long(h, w):
    d, t = crack_path(h, w, "cl", 0.030, 0.0034, 15); n = spectral(h, w, "cl", beta=1.4, lo=10, hi=200); core = smooth(1.0, 0.35, d / t); lip = smooth(3.6, 1.2, d / t + 0.7 * n) * 0.55
    a, hh = asphalt_tone(h, w, "cl", "#57534e"); a = mix(a, hexlin("#8b8274"), smooth(5, 2, d / t + n) * 0.35); a = mix(a, hexlin("#0f0e0d"), core)
    return dict(a=a, alpha=np.maximum(core, lip) * fade_v(h, w, "cl", 0.0, 0.05), h=-0.010 * core - 0.0025 * lip + hh * lip, smooth=0.18 - 0.1 * core)


@item("tar_seam", 0, 256, 2048, 128, tile_u=True, notes="Crack sealer: glossy black band squeegeed over a crack.")
def tar_seam(h, w):
    d, t = crack_path(h, w, "ts", 0.022, 0.004); n = spectral(h, w, "ts", beta=1.8, lo=6, hi=90); hw = 0.030 * np.clip(1 + 0.22 * noise1(w, "tsw", beta=1.8, lo=3, hi=60), 0.5, 1.6) + 0.0016 * n; al = smooth(0.0035, -0.0015, d - hw); fine = spectral(h, w, "ts2", beta=0.8, lo=60)
    a = hexlin("#1d1c1b") * (1 + 0.10 * n + 0.10 * fine)[..., None]; dust = sat(0.16 + 0.16 * n) + 0.5 * smooth(0.0, 0.008, hw - d - 0.002) * 0; a = mix(a, hexlin("#75695a"), sat(dust) * 0.45)
    return dict(a=a, alpha=al * 0.97, h=al * 0.0022 * (0.7 + 0.3 * smooth(0.0, 0.012, hw - d)) - 0.0015 * smooth(1.2, 0.3, d / t), smooth=sat(0.62 - 0.35 * dust + 0.05 * fine))


@item("skid", 0, 384, 2048, 128, tile_u=True, notes="One locked tyre, 0.21 m wide. Travel along U. Fade its ends with vertex alpha.")
def skid(h, w):
    y, x = grid(h, w); v = (y + 0.5) / PPM - h / PPM / 2; n = spectral(h, w, "sk", beta=1.3, lo=8, hi=700, ax=22); m = noise1(w, "skm", beta=1.8, lo=2, hi=40); band = smooth(0.107, 0.097, np.abs(v) + 0.002 * n); rib = 0.55 + 0.45 * smooth(0.0022, 0.0060, np.abs(((v / 0.036 + 0.5) % 1) - 0.5) * 0.036); edge = 0.65 + 0.5 * smooth(0.05, 0.10, np.abs(v)); al = band * rib * edge * sat(0.62 + 0.16 * m + 0.18 * n + 0.05 * spectral(h, w, "sk2", beta=0.3, lo=100))
    return dict(a=np.broadcast_to(hexlin("#141313"), (h, w, 3)).copy(), alpha=sat(al * 0.82), h=np.zeros((h, w), F), smooth=np.full((h, w), 0.34, F))


def scatter(h, w, seed, n, sizes, density, colours, dust=0.0, kind=stones):
    """Loose stones with their own alpha. density(v 0..1) thins them across the strip."""
    r = rng("sc", seed); p = np.stack([r.uniform(0, w, n), r.random(n) * h], -1); keep = r.random(n) < density(p[:, 1] / h); p = p[keep]; n = len(p); rad = (sizes[0] + (sizes[1] - sizes[0]) * r.random(n) ** 2.2) * 0.5 * PPM; p[:, 1] = np.clip(p[:, 1], rad * 1.3 + 1, h - rad * 1.3 - 2); L = Layers(h, w, 1); kind(L, p, rad, -rad * 0.15, seed); z, i, hit = L.done(0); i = i[..., 0].astype(int); pal = ramp(r.random(n), colours) * r.lognormal(0, 0.18, n)[:, None]
    z = np.where(hit, np.maximum(z, 0) / PPM, 0).astype(F); return pal[i], hit.astype(F), z


@item("gravel_edge", 0, 512, 2048, 256, tile_u=True, notes="Shoulder rock and dust spilled onto blacktop. Dense at the bottom of the strip, gone at the top.")
def gravel_edge(h, w):
    y, _ = grid(h, w); v = (y + 0.5) / h; c, al, z = scatter(h, w, "ge", 5200, (0.004, 0.022), lambda t: np.clip(t - 0.06, 0, 1) ** 2.2 * 1.2, [(0, "#8d8474"), (0.5, "#a89d8a"), (1, "#726a60")]); n = spectral(h, w, "ge", beta=1.6, lo=4, hi=160); film = smooth(0.40, 1.02, v + 0.13 * n) * 0.72; a = np.where(al[..., None] > 0.5, c, hexlin("#8f826e") * (1 + 0.07 * n)[..., None])
    return dict(a=a, alpha=np.maximum(al, film) * smooth(0, 0.02, 1 - v + 0.0) ** 0, h=z + film * 0.001, smooth=np.full((h, w), 0.14, F))


@item("alligator", 0, 768, 768, 512, notes="Fatigue cracking in a wheel path.")
def alligator(h, w):
    m = (w / PPM, h / PPM); e, e2, *_ = crack_plates(h, w, m, 0.10, "al", warp_m=0.010, k2=0.55, hi=20); n = spectral(h, w, "al", beta=1.5, lo=4, hi=120); zone = blob(h, w, "al", 0.30, 0.16, 0.16, 1.0); t = 0.0030 * (1 + 0.4 * n).clip(0.3, 2); core = smooth(1.0, 0.3, e / t); core2 = smooth(0.0020, 0.0005, e2) * 0.6; c = np.maximum(core, core2) * smooth(0.12, 0.5, zone); a, hh = asphalt_tone(h, w, "al", "#5d5a57"); a = mix(a, hexlin("#7e7465"), smooth(0.012, 0.002, e) * 0.35); a = mix(a, hexlin("#100f0e"), c)
    return dict(a=a, alpha=np.maximum(c, 0.62 * zone * smooth(0.016, 0.003, e + 0.003 * n)), h=-0.008 * c + hh * zone - 0.002 * smooth(0.012, 0.0, e) * zone, smooth=sat(0.2 - 0.1 * c))


@item("patch", 768, 768, 768, 512, notes="Hot-mix patch: newer, darker, tar-sealed rim.")
def patch(h, w):
    y, x = grid(h, w); u = np.abs((x + 0.5) / PPM - w / PPM / 2) - 0.655; v = np.abs((y + 0.5) / PPM - h / PPM / 2) - 0.405; n = spectral(h, w, "pa", beta=2.0, lo=2, hi=60); d = np.maximum(u, v) + 0.0030 * n; al = smooth(0.003, -0.001, d); rim = smooth(0.045, 0.030, -d + 0.010 * spectral(h, w, "pa3", beta=1.8, lo=5, hi=60)); a, hh = asphalt_tone(h, w, "pa", "#4a4949", 0.5); fine = spectral(h, w, "pa2", beta=0.8, lo=40); a = a * (1 + 0.06 * n)[..., None]; a = mix(a, hexlin("#1f1e1d"), rim * 0.62); a = mix(a, hexlin("#6f6558"), sat(0.16 + 0.12 * n) * 0.6)
    return dict(a=a, alpha=al, h=al * 0.004 + hh * al + 0.0012 * rim, smooth=sat(0.24 + 0.24 * rim + 0.02 * fine))


@item("pothole", 1536, 768, 512, 512, notes="Broken through to base rock, 0.7 m.")
def pothole(h, w):
    n = spectral(h, w, "ph", beta=1.6, lo=4, hi=120); m = blob(h, w, "ph", 0.31, 0.11, 0.015); outer = blob(h, w, "ph", 0.39, 0.13, 0.10); dep = blur(m, 9); c, al, z = scatter(h, w, "ph", 2600, (0.006, 0.040), lambda t: np.ones_like(t), [(0, "#7c7262"), (0.5, "#9b8f7a"), (1, "#5f574c")]); base = np.where(al[..., None] > 0.5, c, hexlin("#75654f") * (1 + 0.1 * n)[..., None]); wall = np.clip(m - smooth(0.5, 0.95, dep), 0, 1)
    a, hh = asphalt_tone(h, w, "ph", "#57534e"); a = mix(a, base, m); a = mix(a, hexlin("#1b1a19"), wall * 0.75); a = a * (1 - 0.35 * smooth(0.5, 1.0, dep) * (n < 0))[..., None]
    return dict(a=a, alpha=np.maximum(m, outer * 0.55 * smooth(-0.5, 1.2, n)), h=-0.035 * smooth(0.2, 0.95, dep) + z * m + hh * (1 - m), smooth=sat(0.16 + 0.05 * n))


@item("mud_tracks", 0, 1280, 1024, 512, tile_u=True, notes="Red clay carried onto blacktop by a pair of dual tyres; lug prints, crumbs, smear. Travel along U.")
def mud_tracks(h, w):
    y, x = grid(h, w); xm = (x + 0.5) / PPM; v = (y + 0.5) / PPM - 0.5; n = spectral(h, w, "mt", beta=1.6, lo=4, hi=140); big = spectral(h, w, "mt0", beta=2, lo=1.5, hi=8); al = np.zeros((h, w), F); hh = np.zeros((h, w), F)
    for cy, k in ((-0.155, 1.0), (0.155, 0.85)):
        q = v - cy - 0.008 * noise1(w, "mtw", cy, beta=2, lo=1, hi=6); t = (xm / (2.0 / 26) + np.abs(q) / 0.12 * 0.8 + (q > 0) * 0.5) % 1; lug = smooth(0.42, 0.30, np.abs(t - 0.5)) * smooth(0.006, 0.014, np.abs(q)) * smooth(0.122, 0.108, np.abs(q)); smear = smooth(0.13, 0.09, np.abs(q) + 0.01 * n) * 0.32; s = np.maximum(lug, smear) * smooth(-0.9, 0.9, 0.8 * n + 0.8 * big) * k; al = np.maximum(al, s); hh = hh + 0.004 * lug * s
    c, sa, z = scatter(h, w, "mt", 420, (0.004, 0.026), lambda t: np.exp(-((t - 0.5) / 0.30) ** 2), [(0, "#66503f"), (0.5, "#7b6350"), (1, "#554537")], kind=pebbles); a = np.where(sa[..., None] > 0.5, c, hexlin("#75604f") * (1 + 0.10 * n)[..., None]); film = 0.30 * smooth(0.45, 0.10, np.abs(v) + 0.05 * n) * smooth(-1, 1, big)
    return dict(a=a, alpha=sat(np.maximum(np.maximum(al * 0.92, sa), film)) * fade_v(h, w, "mt", 0.0, 0.06, 0.02), h=hh + z, smooth=sat(0.18 + 0.03 * n))


def leaf_cutouts():
    """Photographic leaves on transparent ground, split into single leaves: list of (rgb linear, alpha)."""
    out = []
    for k in ("shrub_01", "island_tree_01"):
        im = np.asarray(Image.open(sources.path(k, "a")).convert("RGBA"), F) / 255; lab, m = ndi.label(im[..., 3] > 0.35)
        for i, sl in enumerate(ndi.find_objects(lab)):
            if sl and (lab[sl] == i + 1).sum() > 1200:
                a = im[sl].copy(); a[..., 3] *= lab[sl] == i + 1; a = np.pad(a, ((2, 2), (2, 2), (0, 0))); out.append((bleed(lin(a[..., :3]), a[..., 3], 0.5), a[..., 3]))
    return out


def scatter_leaves(L, h, w, n, size_px, seed, colours, z0=0.001, xy=None):
    """Splats leaf photographs, recoloured, turned and curled, into L (r, g, b, nx, ny, alpha source)."""
    lv = leaf_cutouts(); r = rng("lv", seed); xy = np.stack([r.uniform(0.08 * w, 0.92 * w, n), r.uniform(0.08 * h, 0.92 * h, n)], -1) if xy is None else xy; pal = ramp(r.random(n), colours) * r.lognormal(0, 0.15, n)[:, None]
    for i in range(n):
        c, al = lv[int(r.integers(len(lv)))]; H, W = al.shape; s = r.uniform(*size_px) / max(H, W); th = r.uniform(0, 2 * np.pi); sq = r.uniform(0.45, 1.0); k = int(np.ceil(max(H, W) * s * 2)) + 2; g = np.linspace(-0.5, 0.5, k * 2, dtype=F); v, u = np.meshgrid(g, g, indexing="ij"); m = al[np.clip(((v + 0.5) * H).astype(int), 0, H - 1), np.clip(((u + 0.5) * W).astype(int), 0, W - 1)] > 0.5
        t = c[np.clip(((v + 0.5) * H).astype(int), 0, H - 1), np.clip(((u + 0.5) * W).astype(int), 0, W - 1)][m]; g0 = lum(t); g0 = (g0 / max(g0.mean(), 1e-4))[:, None]; col = pal[i] * (0.45 + 0.55 * g0); U, V = (u * W * s)[m], (v * H * s * sq)[m]; curl = r.uniform(-1.4, 1.4); nn = v[m] * 2 * curl
        X = xy[i, 0] + U * np.cos(th) - V * np.sin(th); Y = xy[i, 1] + U * np.sin(th) + V * np.cos(th); sl = np.stack([-nn * np.sin(th) * -1, nn * np.cos(th)], -1)
        L.add(X, Y, z0 + 0.002 * i / n + 0.004 * np.abs(v[m]) * abs(curl), np.concatenate([col, sl, np.ones((len(col), 1), F)], -1))


DRY_LEAF = [(0, "#5a4530"), (0.25, "#77593a"), (0.38, "#8b7146"), (0.45, "#5c6440"), (0.75, "#4e5a38"), (1, "#73764c")]


@item("leaves", 1024, 1280, 512, 512, notes="Leaves the wind has just stripped, mixed with last year's.")
def leaves(h, w):
    k = 2; L = Layers(h * k, w * k, 6, wrap=False); r = rng("lv"); n = 95; p = np.stack([r.normal(0.5, 0.19, n).clip(0.09, 0.91) * w * k, r.normal(0.5, 0.19, n).clip(0.09, 0.91) * h * k], -1); scatter_leaves(L, h * k, w * k, n, (0.035 * PPM * k, 0.075 * PPM * k), "d1", DRY_LEAF, xy=p); z, at, hit = L.done(0)
    al = shrink(hit.astype(F), k); c = shrink(at[..., :3] * hit[..., None], k) / np.maximum(al, 1e-3)[..., None]; return dict(a=c, alpha=al, h=shrink(z, k), smooth=np.full((h, w), 0.25, F))


@item("straw", 1536, 1280, 512, 512, notes="Wheat straw and chaff off a passing truck.")
def straw(h, w):
    k = 2; r = rng("sw"); L = Layers(h * k, w * k, 5, wrap=False); n = 330; c = np.stack([r.normal(0.5, 0.17, n).clip(0.1, 0.9) * w, r.normal(0.5, 0.17, n).clip(0.1, 0.9) * h], -1); a = r.uniform(0, 2 * np.pi, n); ln = r.uniform(8, 70, n) * (r.random(n) < 0.5) + 8; d = np.stack([np.cos(a), np.sin(a)], -1); z = r.uniform(0.001, 0.006, n)
    strands(L, np.stack([c - d * ln[:, None] / 2, c + r.normal(0, 2, (n, 2)), c + d * ln[:, None] / 2], 1) * k, r.uniform(1.0, 2.4, n) * k, np.stack([z, z, z], -1), ramp(r.random(n), STRAW), profile=0.0012); zz, at, hit = L.done(0); al = shrink(hit.astype(F), k); return dict(a=shrink(at[..., :3] * hit[..., None], k) / np.maximum(al, 1e-3)[..., None], alpha=al, h=shrink(zz, k), smooth=np.full((h, w), 0.28, F))


def oil(h, w, seed, spots):
    r = rng("oil", seed); y, x = grid(h, w); n = spectral(h, w, seed, beta=1.6, lo=3, hi=70); al = np.zeros((h, w), F)
    for i in range(spots):
        s = r.uniform(0.02, 0.17) ** 1.2 * w; cx, cy = r.normal(0.5, 0.13, 2) * (w, h); d = np.hypot(x - cx, (y - cy) * r.uniform(0.8, 1.3)) / s + 0.16 * n; al = np.maximum(al, smooth(1.25, 0.55, d) * r.uniform(0.55, 1.0))
    rim = smooth(1.0, 0.86, np.maximum(np.abs(x / w - 0.5), np.abs(y / h - 0.5)) * 2); return dict(a=mix(np.broadcast_to(hexlin("#211e1b"), (h, w, 3)), hexlin("#3a332b"), sat(0.3 * n)), alpha=al * rim * 0.92, h=np.zeros((h, w), F), smooth=sat(0.22 + 0.42 * al))


@item("oil_a", 0, 1792, 256, 256, notes="Drips where trucks stop.")
def oil_a(h, w): return oil(h, w, "oa", 9)


@item("oil_b", 256, 1792, 256, 256, notes="One old spill.")
def oil_b(h, w): return oil(h, w, "ob", 3)


@item("rust_stain", 512, 1792, 256, 256, notes="Under a leaking implement or a plate.")
def rust_stain(h, w):
    n = spectral(h, w, "rs", beta=1.6, lo=3, hi=80); m = blob(h, w, "rs", 0.26, 0.17, 0.22); return dict(a=mix(np.broadcast_to(hexlin("#66493a"), (h, w, 3)), hexlin("#7d6149"), sat(0.5 + 0.4 * n)), alpha=m * sat(0.45 + 0.18 * n), h=np.zeros((h, w), F), smooth=np.full((h, w), 0.15, F))


@item("dust_drift", 768, 1792, 768, 256, tile_u=True, notes="Silt blown across the lane; soft tongues along U.")
def dust_drift(h, w):
    n = spectral(h, w, "dd", beta=2.0, lo=3, hi=90, ax=2.6); m = spectral(h, w, "dd2", beta=1.2, lo=10, hi=200); return dict(a=hexlin("#94836b") * (1 + 0.05 * m)[..., None], alpha=sat(smooth(-0.3, 2.0, n + 0.2 * m) * 0.85 * fade_v(h, w, "dd", 0.02, 0.30, 0.03)), h=0.002 * sat(n), smooth=np.full((h, w), 0.12, F))


@item("weeds_crack", 1536, 1792, 512, 256, tile_u=True, notes="Grass and grit in a joint, along U.")
def weeds_crack(h, w):
    k = 2; r = rng("wc"); L = Layers(h * k, w * k, 5); n = 420; x = r.uniform(0, w, n); dn = np.interp(x, np.arange(w), noise1(w, "wc", beta=1.4, lo=3, hi=30)); keep = dn > -0.2; x = x[keep]; n = len(x); a = r.uniform(0, 2 * np.pi, n); ln = r.uniform(8, 52, n); p0 = np.stack([x, h / 2 + r.normal(0, 3, n)], -1); d = np.stack([np.cos(a), np.sin(a)], -1); z = r.uniform(0.004, 0.02, n); c = ramp(r.random(n), [(0, "#565d3b"), (0.45, "#75734a"), (1, "#9a8860")])
    strands(L, np.stack([p0, p0 + d * ln[:, None] * 0.6 + r.normal(0, 3, (n, 2)), p0 + d * ln[:, None]], 1) * k, r.uniform(1.2, 3.0, n) * k, np.stack([z * 0.2, z, z * 0.6], -1), np.stack([c * 0.6, c], 1), profile=0.001, taper=(1, 0.2)); zz, at, hit = L.done(0); al = shrink(hit.astype(F), k); c = shrink(at[..., :3] * hit[..., None], k) / np.maximum(al, 1e-3)[..., None]
    dd, t = crack_path(h, w, "wc2", 0.004, 0.006); m = spectral(h, w, "wc3", beta=1.5, lo=5, hi=120); grit = smooth(0.030, 0.004, dd + 0.008 * m) * 0.8; a = mix(np.broadcast_to(hexlin("#5b4d3c"), (h, w, 3)) * (1 + 0.15 * m)[..., None], c, sat(al * 1.4)); return dict(a=a, alpha=np.maximum(al, grit), h=shrink(zz, k), smooth=np.full((h, w), 0.16, F))


def build(out):
    N = 2048; A = np.zeros((N, N, 3), F) + hexlin("#5a5650"); AL = np.zeros((N, N), F); NR = np.zeros((N, N, 3), F) + np.array([0, 0, 1], F); S = np.full((N, N), 0.2, F); HH = np.full((N, N), 0.5, F); AO = np.ones((N, N), F); rects = {}
    for name, it in ITEMS.items():
        x, y, w, h = it["px"]; d = it["fn"](h, w); sl = (slice(y, y + h), slice(x, x + w)); al = d["alpha"].copy()
        if not it.get("tile_u"):
            al[:, (0, -1)] = 0
        al[(0, -1), :] = 0; A[sl] = bleed(d["a"], al, 0.06); AL[sl] = al; hh = d["h"].astype(F); NR[sl] = normal_from_height(blur(hh, 0.6), w / PPM, h / PPM, 1.0); S[sl] = d["smooth"]; HH[sl] = sat(0.5 + hh / 0.04); AO[sl] = 0.4 + 0.6 * occlusion(hh, w / PPM, h / PPM, 0.02)
        rects[name] = dict(uv=[x / N, 1 - (y + h) / N, w / N, h / N], size=[w / PPM, h / PPM], tileU=bool(it.get("tile_u")), notes=it["notes"]); print("decal", name, flush=True)
    out.albedo("road_decals", A, AL); out.normal("road_decals", NR); out.mask("road_decals", 0.0, AO, HH, S, scale=2)
    return {"road_decals": dict(texture="road_decals", pixelsPerMetre=PPM, notes="uv = x, y, width, height with v up from the bottom of the sheet; size in metres.", items=rects)}


if __name__ == "__main__":
    import sys
    build(Out(sys.argv[1]))
