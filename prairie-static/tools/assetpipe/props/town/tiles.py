"""Small tiling textures that the shared library does not have: weathered lumber, dull zinc, chain link, safety net, chain.
The wood starts from a CC0 scan (Poly Haven, rough_wood, by Rob Tuytel, through materials/sources.py); the rest is drawn from noise and strands."""
import os, sys
import numpy as np
from scipy import ndimage as ndi
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(HERE, "..", "..", "materials"))
from ptex import F, Layers, Out, blend_normals, bleed, blur, hexlin, load, load_normal, lum, mix, normal_from_height, occlusion, ramp, retone, rng, sat, shrink, smooth, spectral, strands, u01, worley
import sources
from paint import RUST


def wood(o):
    """Two-by lumber after ten summers: silver over brown, raised grain, short checks, nail stains. 1.6 x 0.8 m, grain along u."""
    H, W = 512, 1024; wide = lambda x: ndi.zoom(np.concatenate([x, x[:, :8]], 1), (1, 2, 1), order=1)[:, :W]                    # the scan is drawn out along the grain
    a = wide(load(sources.path("rough_wood", "a"), size=512)[..., :3]); n = wide(load_normal(sources.path("rough_wood", "n"), 512)); n = n * np.array([0.5, 1, 1], F); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    big, mid = spectral(H, W, "tw", 0, beta=2, lo=1.5, hi=9, ax=3), spectral(H, W, "tw", 1, beta=1.5, lo=4, hi=90, ax=7); fib = spectral(H, W, "tw", 2, beta=0.8, lo=40, ax=16); g = lum(a); g = g / g.mean(); soft = np.clip(g, 0.45, 1.7) ** 0.75
    t = sat(0.52 + 0.06 * big + 0.10 * mid + 0.075 * fib + 0.42 * (soft - 1)); c = ramp(t, [(0, "#40362c"), (0.3, "#6d5f4f"), (0.55, "#8f8475"), (0.8, "#aaa194"), (1, "#bdb5a8")]); c = mix(c, hexlin("#8a6a45"), smooth(0.3, 2.0, mid + 0.6 * big) * 0.42)
    L = Layers(H * 2, W * 2, 5); r = rng("tw", "checks"); m = 210; p = np.stack([r.uniform(0, W, m), r.uniform(0, H, m)], -1); ln = np.clip(r.lognormal(3.5, 0.7, m), 12, 260)[:, None]; e = np.array([1.0, 0.0]); wob = r.normal(0, 0.012, (m, 3, 1)) * ln[:, None] * np.array([0.0, 1.0]); q = np.stack([p - e * ln / 2, p, p + e * ln / 2], 1) + wob
    strands(L, q * 2, r.uniform(1.2, 3.4, m), np.zeros((m, 3)), np.repeat(r.uniform(0.35, 1, (m, 1)), 3, 1), taper=(1.0, 0.4), profile=0.0); _, at, hit = L.done(); crack = blur(shrink(at[..., 0] * hit, 2), 0.35)
    c = mix(c, hexlin("#2b241d"), sat(crack * 0.85)); h = 0.0004 * mid + 0.00022 * fib - 0.0016 * crack; n = blend_normals(n * np.array([0.8, 0.8, 1], F), normal_from_height(h, 1.6, 0.8)); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    o.albedo("prop_town_wood", c); o.normal("prop_town_wood", n, 80); o.mask("prop_town_wood", 0.0, sat(1 - 0.7 * crack - 0.25 * sat(1.1 - soft)), u01(mid + fib * 0.6 - 3 * crack), sat(0.17 + 0.03 * mid - 0.05 * crack), scale=2, levels=20)


def galv(o):
    """Zinc gone dull on steel sections, 1 m."""
    n = 512; big, mid, fine = spectral(n, n, "tg", 0, beta=2, lo=1.5, hi=8), spectral(n, n, "tg", 1, beta=1.6, lo=5, hi=80), spectral(n, n, "tg", 2, beta=0.7, lo=80); r = rng("tg"); w = 0.003 * spectral(n, n, "tg", 3, beta=1.5, lo=12, hi=150); d, i, _ = worley(n, n, r.random((900, 2)), 1, 1, 1, w, w); sp = (r.random(900) * 2 - 1)[i[..., 0]].astype(F)
    a = np.array([0.93, 0.985, 1.04], F) * (0.40 * (1 + 0.10 * big + 0.07 * mid + 0.04 * fine + 0.07 * sp))[..., None]; white = smooth(0.4, 2.2, 0.7 * big + 0.8 * mid + 0.2 * fine); a = mix(a, hexlin("#b9bab5"), white * 0.45); fr = blur(smooth(1.95, 2.45, mid + 0.42 * fine + 0.40 * big), 0.5); a = mix(a, a * hexlin("#a8805c") / 0.45, blur(fr, 5) * 0.8); a = mix(a, ramp(0.72 * u01(fine + mid), RUST), fr * 0.92)
    o.albedo("prop_town_galv", a); o.normal("prop_town_galv", normal_from_height(1.2e-5 * sp + 6e-5 * fr * (1 + 0.5 * fine) + 5e-5 * mid, 1, 1), 82); o.mask("prop_town_galv", sat(0.86 - 0.4 * white - 0.8 * fr), sat(1 - 0.2 * fr), u01(mid), sat(0.44 + 0.04 * sp - 0.14 * white - 0.2 * fr), scale=2, levels=20)


def wires(paths, n, S, colour, width, prof):
    """Draws polylines [(points in pixels, heights in metres)] as round wires; returns albedo weight, height, coverage at n x n."""
    L = Layers(n[0] * S, n[1] * S, 5); P, Z = [], []
    for p, z in paths:
        p, z = np.asarray(p, float) * S, np.asarray(z, float)
        for a in range(0, len(p) - 2, 2): P.append(p[a:a + 3]); Z.append(z[a:a + 3])
    P, Z = np.array(P), np.array(Z); P[:, 1] = 2 * P[:, 1] - 0.5 * (P[:, 0] + P[:, 2]); Z[:, 1] = 2 * Z[:, 1] - 0.5 * (Z[:, 0] + Z[:, 2])            # the middle point is passed through
    strands(L, P, width * S, Z, np.tile(colour, (len(P), 1)), across=max(7, int(width * S * 1.6)), profile=prof, step=0.6); z, at, hit = L.done(-0.004); return z, at, hit


def chainlink(o):
    """Two-inch mesh of nine-gauge wire: zigzag pickets hooked into each other at every bend."""
    N, S, cells = 512, 3, 4; T = 0.254; p = N / cells; m = T / N; paths = []; half = 0.0052 / 2 / m
    for i in range(-1, 2 * cells + 1):                                          # a picket is half a diamond wide; its neighbour starts half a turn later, so their bends meet
        q = np.linspace(-0.25, 1.25, 97); tri = 1 - np.abs(((q * 2) % 2) - 1); r = 0.10; s = np.where(tri < r, r / 2 + tri * tri / (2 * r), np.where(tri > 1 - r, 1 - r / 2 - (1 - tri) ** 2 / (2 * r), tri)); over = 0.17; x = (i + s * (1 + over) - over / 2) * p / 2; z = 0.0022 * np.sin(2 * np.pi * (q * 2 + 0.25)) * np.exp(-((tri - np.round(tri)) / 0.16) ** 2)
        for v in range(-1, cells + 1): paths.append((np.stack([x, (v + q + 0.5 * (i % 2)) * p], 1), z))
    z, at, hit = wires(paths, (N, N), S, (1, 1, 1), 2 * half, 0.0021); al = shrink(hit.astype(F), S); h = shrink(z, S); mid = spectral(N, N, "cl", 0, beta=1.5, lo=3, hi=80); a = np.array([0.94, 0.985, 1.03], F) * (0.36 * (1 + 0.10 * mid))[..., None]; fr = smooth(1.3, 2.2, mid + 0.4 * spectral(N, N, "cl", 1, beta=0.8, lo=60)); a = mix(a, hexlin("#7c5030"), fr * 0.8); sx = shrink(at[..., 3], S); sy = shrink(at[..., 4], S); al1 = np.maximum(al, 1e-3)
    nn = np.dstack([sx / al1, -sy / al1, np.ones_like(sx)]); nn = np.where(al[..., None] > 0.2, nn, [0, 0, 1]); nn /= np.linalg.norm(nn, axis=-1, keepdims=True); o.albedo("prop_town_chainlink", bleed(a, al, 0.5), al); o.normal("prop_town_chainlink", bleed(nn, al, 0.5), 80); o.mask("prop_town_chainlink", sat(0.8 - 0.7 * fr), sat(0.75 + h * 60), 0.5, sat(0.42 - 0.2 * fr), scale=2, levels=12)


def net(o):
    """Knotless polyethylene netting, 40 mm mesh."""
    N, S, c = 256, 3, 4; p = N / c; paths = []; r = rng("net", 1)
    for i in range(c):
        for d in (0, 1):
            t = np.linspace(0, N, 4 * c * 2 + 1); w = 2.6 * np.sin(t / p * np.pi * 2 + i * 1.9) + 1.5 * np.sin(t / N * 2 * np.pi + i * 2.3 + d); q = np.stack([t, (i + 0.5) * p + w], 1); paths.append((q if d == 0 else q[:, ::-1], 0.0008 * np.cos(t / p * np.pi + np.pi * (i + d))))
    z, at, hit = wires(paths, (N, N), S, (1, 1, 1), 5.4, 0.0012); al = shrink(hit.astype(F), S); mid = spectral(N, N, "nt", 0, beta=1.4, lo=3, hi=60); a = hexlin("#2a2b2b") * (1 + 0.2 * mid)[..., None]; a = mix(a, hexlin("#6e6a62"), sat(0.18 + 0.12 * mid)); o.albedo("prop_town_net", a, al); o.normal("prop_town_net", normal_from_height(shrink(z, S), 0.16, 0.16, 0.5), 78); o.mask("prop_town_net", 0.0, 1.0, 0.5, sat(0.28 + 0.04 * mid), scale=2, levels=12)


def chain(o):
    """Straight-link chain seen flat: a face-on link and an edge-on link per 60 mm, four pairs along v, 30 mm across u."""
    W, H, S = 64, 512, 4; L = Layers(H * S, W * S, 5, wrap=True); pitch = H / 8; wire = 0.0048; k = H / 0.24
    def loop(cy):
        a, b = 0.0085 * k, 0.0205 * k; t = np.linspace(0, np.pi, 24); q = np.concatenate([np.stack([a * np.cos(t), b - a + a * np.sin(t)], 1), np.stack([-a * np.cos(t), a - b - a * np.sin(t)], 1)]); q = np.vstack([q, q[:1]]); L_ = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]); u = np.linspace(0, L_[-1], 65); return np.stack([W / 2 + np.interp(u, L_, q[:, 0]), cy + np.interp(u, L_, q[:, 1])], 1), 0.0 * u
    paths = [loop(pitch * (2 * i + 0.5)) for i in range(4)]
    for i in range(4): cy = pitch * (2 * i + 1.5); y = np.linspace(-0.0205 * k, 0.0205 * k, 9); paths.append((np.stack([np.full(9, W / 2), cy + y], 1), 0.006 - 0.012 * (np.abs(y) / (0.0205 * k)) ** 6))
    z, at, hit = wires(paths, (H, W), S, (1, 1, 1), wire * k, 0.0024); al = shrink(hit.astype(F), S); mid = spectral(H, W, "ch", 0, beta=1.2, lo=3, hi=60); a = np.array([0.95, 0.98, 1.0], F) * (0.36 * (1 + 0.12 * mid))[..., None]; fr = smooth(0.0, 1.6, mid + 0.3); a = mix(a, hexlin("#6d432a"), fr * 0.75); al1 = np.maximum(al, 1e-3); nn = np.dstack([shrink(at[..., 3], S) / al1, -shrink(at[..., 4], S) / al1, np.ones_like(al)]); nn /= np.linalg.norm(nn, axis=-1, keepdims=True); o.albedo("prop_town_chain", bleed(a, al, 0.5), al); o.normal("prop_town_chain", bleed(nn.astype(F), al, 0.5), 80); o.mask("prop_town_chain", sat(0.8 - 0.75 * fr), sat(0.8 + shrink(z, S) * 40), 0.5, sat(0.45 - 0.25 * fr), scale=2, levels=12)


def build(folder):
    o = Out(folder, 88)
    for f in (wood, galv, chainlink, net, chain): f(o)
    print("tiles:", {k: round(sum(v["files"].values()) / 1024) for k, v in o.log.items()}, "KB", flush=True)


if __name__ == "__main__": build(sys.argv[1])
