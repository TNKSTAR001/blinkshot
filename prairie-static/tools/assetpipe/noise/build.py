"""Noise tables for the sky, clouds and dust: raw bytes that tile in every axis, plus noise.json which says what each one holds.

usage: build.py [--out folder] [name ...]      names: cloud_shape cloud_detail storm_fields curl dither weather
Texels are stored x fastest, then y, then z, channels interleaved, 8 bits each: exactly what Texture2D/Texture3D.SetPixelData wants at mip 0.
check.py proves tiling and spread. Everything comes from fixed seeds, so a rebuild gives the same bytes."""
import json, os, sys, time, zlib
import numpy as np
from scipy import fft as sfft
from scipy.spatial import cKDTree

F = np.float32
HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.normpath(os.path.join(HERE, "../../../unity/PrairieStatic/Assets/PrairieStatic/Resources/Data/Noise"))


def rng(*k): return np.random.default_rng(zlib.crc32(repr(k).encode()))


def fade(t): return t * t * t * (t * (t * 6 - 15) + 10)


def perlin3(n, f, *seed):
    """Gradient noise with f cells per tile on an n^3 grid, about -1..1."""
    g = rng("grad", f, *seed).normal(size=(f, f, f, 3)).astype(F); g /= np.linalg.norm(g, axis=-1, keepdims=True)
    x = (np.arange(n, dtype=F) + 0.5) * f / n; i = np.floor(x).astype(int); t = x - i; w = fade(t); i0 = i % f; i1 = (i + 1) % f; out = np.zeros((n, n, n), F)
    for cz, iz, tz, wz in ((0, i0, t, 1 - w), (1, i1, t - 1, w)):
        for cy, iy, ty, wy in ((0, i0, t, 1 - w), (1, i1, t - 1, w)):
            for cx, ix, tx, wx in ((0, i0, t, 1 - w), (1, i1, t - 1, w)):
                h = g[iz[:, None, None], iy[None, :, None], ix[None, None, :]]
                out += (h[..., 0] * tx[None, None, :] + h[..., 1] * ty[None, :, None] + h[..., 2] * tz[:, None, None]) * (wz[:, None, None] * wy[None, :, None] * wx[None, None, :])
    return out * 1.6


def fbm3(n, f, octaves, *seed, gain=0.5):
    a, s, out = 1.0, 0.0, np.zeros((n, n, n), F)
    for o in range(octaves):
        if f << o > n // 2: break
        out += a * perlin3(n, f << o, o, *seed); s += a; a *= gain
    return out / s


def points(f, *seed):
    """One jittered point per cell of an f^3 lattice, in tile units."""
    g = np.stack(np.meshgrid(*[np.arange(f)] * 3, indexing="ij"), -1).reshape(-1, 3); return ((g + rng("pts", f, *seed).random(g.shape)) / f) % 1.0


def worley3(n, f, *seed, warp=None):
    """1 at the feature points, falling to 0 half way between them; f cells per tile."""
    c = (np.arange(n) + 0.5) / n; q = np.stack(np.meshgrid(c, c, c, indexing="ij"), -1).reshape(-1, 3)
    if warp is not None: q = (q + warp) % 1.0
    d = cKDTree(points(f, *seed), boxsize=1.0).query(q, workers=2)[0].reshape(n, n, n).astype(F); return np.clip(1.0 - d * f * 1.02, 0, 1)


def wfbm3(n, f, *seed, weights=(0.625, 0.25, 0.125), warp=None):
    out = np.zeros((n, n, n), F); s = 0.0
    for o, w in enumerate(weights):
        if f << o > n // 2: break
        out += w * worley3(n, f << o, o, *seed, warp=warp); s += w
    return out / s


def stretch(a, lo=0.15, hi=99.85, power=1.0):
    """Percentile stretch to 0..1 so the eight bits are used."""
    l, h = np.percentile(a[::2, ::2] if a.ndim == 2 else a[::2, ::2, ::2], (lo, hi)); return np.clip((a - l) / (h - l), 0, 1) ** power


def even(a, share=0.6):
    """Part way to a flat histogram: keeps the shapes, spreads the values."""
    v = a.ravel(); s = np.sort(v[:: max(1, v.size // 200003)]); r = np.interp(v, s, np.linspace(0, 1, s.size)).reshape(a.shape); lo, hi = s[int(s.size * .001)], s[int(s.size * .999)]
    return (np.clip((a - lo) / (hi - lo), 0, 1) * (1 - share) + r * share).astype(F)


def spectral2(n, *seed, beta=2.0, lo=1, hi=64, ax=1.0, ay=1.0):
    r = rng("s2", n, *seed); fy = np.fft.fftfreq(n)[:, None] * n; fx = np.fft.rfftfreq(n)[None] * n; k = np.hypot(fx * ax, fy * ay); a = np.where((k >= lo) & (k <= hi), np.maximum(k, 1e-3) ** (-beta / 2), 0) * np.exp(-(k / hi) ** 4)
    s = sfft.irfft2(a * np.exp(2j * np.pi * r.random(k.shape)) * np.sqrt(-np.log(r.random(k.shape) + 1e-12)), s=(n, n)); return ((s - s.mean()) / s.std()).astype(F)


# ---------------------------------------------------------------- tables

def cloud_shape():
    """Perlin-Worley after Schneider and Vos 2015: gradient fbm whose lows are eaten by cells, so it is connected like fog and round like cauliflower."""
    n = 128; p = fbm3(n, 4, 5, "shape", gain=0.55); p = stretch(np.abs(p) * -0.45 + p * 0.75, 0.05, 99.95); w1, w2, w3 = (worley3(n, f, "shape") for f in (4, 8, 16)); w4 = worley3(n, 32, "shape")
    w = w1 * 0.62 + w2 * 0.26 + w3 * 0.12; r = np.clip((p - (w * 0.75 - 1.0) * 0 - (1 - w) * 0.62) / (1 - (1 - w) * 0.62), 0, 1) * 0.72 + w * 0.28
    g = w1 * 0.625 + w2 * 0.25 + w3 * 0.125; b = w2 * 0.625 + w3 * 0.25 + w4 * 0.125; a = w3 * 0.70 + w4 * 0.30
    return np.stack([even(stretch(c), 0.45) for c in (r, g, b, a)], -1), dict(channels="R Perlin-Worley, 4 cells per tile; G B A Worley fbm starting at 4, 8 and 16 cells per tile, 1 at the middle of a cell", use="density = remap(R, 1 - (G*.625 + B*.25 + A*.125), 1, 0, 1)")


def cloud_detail():
    n = 48; ch = [wfbm3(n, f, "detail", weights=w) for f, w in ((3, (0.6, 0.28, 0.12)), (6, (0.65, 0.35)), (12, (0.75, 0.25)))]
    return np.stack([even(stretch(c), 0.5) for c in ch], -1), dict(channels="R G B Worley fbm starting at 3, 6 and 12 cells per tile", use="erodes the edges of the shape volume; mix R*.625 + G*.25 + B*.125, invert near the base for wisps")


def storm_fields():
    """The four fields the storm surface shader reads as r billow, g soft, b torn wisps, a second soft field."""
    n = 128; soft = fbm3(n, 3, 5, "soft"); soft2 = fbm3(n, 3, 5, "soft2"); w1, w2, w3, w4 = (worley3(n, f, "billow") for f in (4, 9, 19, 37)); bill = w1 * 0.55 + w2 * 0.27 + w3 * 0.12 + w4 * 0.06
    # Torn wisps: cells looked up through a swirling displacement and pulled into strands, sharp on one side and trailing off on the other.
    q = np.stack([fbm3(n, 4, 3, "w", k) for k in range(3)], -1).reshape(-1, 3) * 0.085; t = wfbm3(n, 5, "torn", weights=(0.5, 0.3, 0.2), warp=q); ridge = 1 - np.sqrt(fbm3(n, 5, 4, "ridge", gain=0.55) ** 2 + 0.006) * 1.9; torn = np.clip(1 - t, 0, 1) * 0.62 + np.clip(ridge, 0, 1) ** 1.5 * 0.38
    return np.stack([even(stretch(bill), 0.45), even(stretch(soft), 0.35), even(stretch(torn), 0.45), even(stretch(soft2), 0.35)], -1), dict(channels="R billow: rounded cells, 4 per tile with three finer octaves, 1 on top of a dome; G soft gradient fbm, 3 per tile, mean 0.5; B torn wisps: ridges through swirled cells; A a second soft field unrelated to G", use="Shaders/Include/StormDensity.hlsl _PsStormNoise")


def curl():
    n = 256; psi = spectral2(n, "curl", beta=3.6, lo=2, hi=40); gy = (np.roll(psi, -1, 0) - np.roll(psi, 1, 0)) / 2; gx = (np.roll(psi, -1, 1) - np.roll(psi, 1, 1)) / 2; v = np.stack([gy, -gx], -1); v /= np.percentile(np.hypot(v[..., 0], v[..., 1]), 99.7)
    return np.clip(v * 0.5 + 0.5, 0, 1), dict(channels="R G swirling flow without divergence, 0.5 = still, +-1 at 0 and 1; U is x, V is y", use="advect dust, scud and rain curtains; two phases half a period apart hide the reset")


def dither():
    """Void and cluster (Ulichney 1993) on a torus, four independent ranks."""
    n = 256; s = 1.9; k = 8; o = np.arange(-k, k + 1); g = np.exp(-(o[:, None] ** 2 + o[None] ** 2) / (2 * s * s)).astype(F).ravel(); dy, dx = (np.repeat(o, 2 * k + 1), np.tile(o, 2 * k + 1)); out = np.empty((n, n, 4), F); N = n * n

    def around(i): return ((i // n + dy) % n) * n + (i % n + dx) % n
    for c in range(4):
        r = rng("vac", c); on = np.zeros(N, bool); e = (r.random(N) * 1e-4).astype(F)
        for i in r.choice(N, N // 10, replace=False): on[i] = True; e[around(i)] += g
        hi = np.where(on, e, -1e9); lo = np.where(on, 1e9, e)                       # tightest cluster among ones, largest void among zeros

        def flip(i, state):
            j = around(i); e[j] += g if state else -g; on[i] = state; b = on[j]; hi[j] = np.where(b, e[j], -1e9); lo[j] = np.where(b, 1e9, e[j])
        for _ in range(N):
            a = int(hi.argmax()); flip(a, False); b = int(lo.argmin()); flip(b, True)
            if a == b: break
        rank = np.empty(N, F); ones = int(on.sum()); keep = on.copy(), e.copy(), hi.copy(), lo.copy()
        for m in range(ones - 1, -1, -1): i = int(hi.argmax()); flip(i, False); rank[i] = m
        on[:], e[:], hi[:], lo[:] = keep
        for m in range(ones, N): i = int(lo.argmin()); flip(i, True); rank[i] = m
        out[..., c] = (rank / N).reshape(n, n)
        print(f"  dither channel {c} done", flush=True)
    return out, dict(channels="four independent blue-noise ranks, every level equally common", use="ray start offsets and dithering; add frame * 0.61803 and take the fraction to animate; sample with point filtering, one texel per pixel")


def weather():
    n = 512; broad = spectral2(n, "broad", beta=3.0, lo=2, hi=28); mid = spectral2(n, "mid", beta=2.3, lo=5, hi=120); st = spectral2(n, "st", beta=2.4, lo=3, hi=170, ax=5.5, ay=0.75)
    # Pouches: round domes of uneven size that swell into each other, lined up a little along U; the valleys between them stay soft.
    c = (np.arange(n) + 0.5) / n; w = np.stack([spectral2(n, "mw", i, beta=3, lo=2, hi=14) for i in (0, 1)], -1) * (0.016, 0.010); q = (np.stack(np.meshgrid(c, c), -1) + w) % 1.0; f = 10; r = rng("mam")
    g = np.stack(np.meshgrid(np.arange(f), np.arange(f)), -1).reshape(-1, 2); p = ((g + 0.5 + r.uniform(-0.46, 0.46, g.shape) * (1, 0.7)) / f) % 1.0; d, i = cKDTree(p, boxsize=1.0).query(q.reshape(-1, 2), k=6, workers=2); size = r.uniform(0.62, 1.25, len(p))[i]; high = r.uniform(0.6, 1.0, len(p))[i]
    dome = high * np.sqrt(np.clip(1.0 - (d * f / (0.86 * size)) ** 2, 0, 1) + 0.02); m = (np.log(np.exp(dome * 9.0).sum(1)) / 9.0).reshape(n, n) + 0.035 * spectral2(n, "ms", beta=3.2, lo=6, hi=60)
    return np.stack([even(stretch(broad), 0.7), even(stretch(mid + 0.35 * broad), 0.6), even(stretch(st), 0.6), even(stretch(m), 0.4)], -1), dict(channels="R broad mottling, G lumps of the cloud base, B streaks along U (striations, rain shafts), A pouches (mammatus), 1 at the bottom of a pouch", use="coverage and shade variation of the storm base, anvil and rain core; about 6 to 20 km per tile")


TABLES = dict(cloud_shape=cloud_shape, cloud_detail=cloud_detail, storm_fields=storm_fields, curl=curl, dither=dither, weather=weather)

if __name__ == "__main__":
    a = sys.argv[1:]; out = PROJECT
    if "--out" in a: i = a.index("--out"); out = a[i + 1]; del a[i:i + 2]
    os.makedirs(out, exist_ok=True); path = os.path.join(out, "noise.json"); doc = json.load(open(path)) if os.path.exists(path) else {"order": "x fastest, then y, then z; channels interleaved; unsigned 8 bit; tiles in every axis", "tables": {}}
    for k in a or TABLES:
        t = time.time(); v, d = TABLES[k](); b = np.clip(v * 255 + 0.5, 0, 255).astype(np.uint8) if k != "dither" else np.minimum(v * 256, 255).astype(np.uint8); name = f"{k}_{b.shape[1]}"
        b.tofile(os.path.join(out, name + ".bytes")); size = list(b.shape[-2::-1]); doc["tables"][k] = {"file": name, "size": size, "components": b.shape[-1], "format": {2: "RG16", 3: "RGB24", 4: "RGBA32"}[b.shape[-1]], **d}
        print(f"{name:18s} {size} x{b.shape[-1]}  {b.nbytes / 1e6:.2f} MB  {time.time() - t:.1f}s", flush=True)
    with open(path, "w") as f: f.write('{\n "order": ' + json.dumps(doc["order"]) + ',\n "tables": {\n' + ",\n".join(f"  {json.dumps(k)}: {json.dumps(doc['tables'][k])}" for k in TABLES if k in doc["tables"]) + "\n }\n}\n")
