"""Finishes for the props and the atlases they are painted into.

A chart (see kit.py) is painted as a small picture that knows, per texel, where it sits on the prop: height above the ground, which way it
faces, how far the nearest outer edge is, how tucked in it is. So paint goes from edges, rust starts where water stands and runs down from
there, dust lies on ledges and dirt climbs from the ground, all without a painter. Drawings (lettering, seams, vents) come from a Canvas.
"""
import functools, json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(HERE, "..", "..", "materials"))
from ptex import F, blur, hexlin, lin, lum, mix, ramp, rng as prng, sample, sat, seed_of, smooth as sm, spectral, srgb, to8, worley, Layers, strands, quant
import fonts, kit, rt
from kit import CH, FINISH, MATS

ATLAS = {}           # name -> dict(size, px)
RUST = [(0, "#33211a"), (0.25, "#4d2d1f"), (0.5, "#6b3d25"), (0.75, "#87512d"), (0.93, "#a26a3a"), (1, "#b98049")]     # same oxide as the building pack
DUST = "#a08d72"; GRIME = "#4b4238"


# ---------------------------------------------------------------- noise tiles

@functools.lru_cache(None)
def tile(kind):
    n = 512; a = ("town", kind)
    if kind == "lo": return spectral(n, n, *a, beta=2.2, lo=2, hi=20)
    if kind == "mid": return spectral(n, n, *a, beta=1.7, lo=4, hi=120)
    if kind == "fine": return spectral(n, n, *a, beta=0.8, lo=40)
    if kind == "run": return spectral(n, n, *a, beta=1.5, lo=5, hi=220, ay=10)
    if kind == "grain": return spectral(n, n, *a, beta=1.3, lo=5, hi=250, ax=14)
    if kind == "brush": return spectral(n, n, *a, beta=0.9, lo=24, hi=250, ax=22)
    if kind in ("chip", "spangle", "cell"):
        r = prng(*a); k = dict(chip=900, spangle=1500, cell=260)[kind]; p = r.random((k, 2)); w = spectral(n, n, *a, "w", beta=1.4, lo=10, hi=160) * (0.006 if kind == "chip" else 0.0015); d, i, _ = worley(n, n, p, 1, 1, 2, w, w)
        if kind == "chip": s = r.random(k)[i[..., 0]] ** 6; return (s * sm(0, 0.012, d[..., 1] - d[..., 0])).astype(F)                      # a few flakes, each with its own size
        return (r.random(k)[i[..., 0]] * 2 - 1).astype(F)
    if kind == "scratch":
        r = prng(*a); L = Layers(n, n, 5); k = 330; c = r.uniform(0, n, (k, 2)); t = np.where(r.random(k) < 0.55, r.normal(0.15, 0.3, k), r.uniform(0, np.pi, k)); ln = 9 * r.lognormal(0.7, 0.8, k); d = np.stack([np.cos(t), np.sin(t)], -1)
        strands(L, np.stack([c - d * ln[:, None] / 2, c + r.normal(0, 1, (k, 2)), c + d * ln[:, None] / 2], 1), r.uniform(0.6, 1.5, k), np.zeros((k, 3)), np.repeat(r.uniform(0.15, 1, k)[:, None], 3, 1), profile=0.0, across=3); _, at, hit = L.done(); return (at[..., 0] * hit).astype(F)
    raise KeyError(kind)


class Bench:
    """One chart on the bench. Row 0 is up in the world wherever the surface stands upright (vert = 1)."""
    def __init__(s, P, N, edge, cav, px, seed, art=None, vert=1.0, info=None):
        s.P, s.N, s.edge, s.cav, s.px, s.art, s.vert, s.info = P, N, edge, cav, px, art, vert, info or {}; s.h, s.w = P.shape[:2]; s.y = P[..., 1]; s.up = np.clip(N[..., 1], 0, 1).astype(F); s.seed = seed; r = np.random.default_rng(seed_of("bench", seed)); s.o = r.uniform(0, 512, 128); s.r = r
        s.X, s.Y = np.meshgrid((np.arange(s.w, dtype=F) + 0.5) / px, (np.arange(s.h, dtype=F) + 0.5) / px)                                        # metres from the upper left corner
    def n(s, kind, size, k=0, warp=0.0):
        """Noise whose pattern repeats every `size` metres."""
        x, y = s.X, s.Y
        if warp: q = s.n("mid", size * 1.7, k + 9); x, y = x + q * warp, y - q * warp
        t = tile(kind); q = 512 / size; o = s.o if not s.info.get("periodic") else np.zeros(128); return sample(t, x * q + o[(k * 7 + 3) % 128], y * q + o[(k * 11 + 40) % 128])
    def drip(s, src, metres, wander=0.0):
        """Streaks below a mask, fading over `metres`."""
        if s.vert < 0.5: return np.zeros((s.h, s.w), F)
        k = np.exp(-1 / (np.maximum(metres, 1e-3) * s.px)); k = np.broadcast_to(np.asarray(k, F), (s.h, s.w)); out = np.zeros((s.h, s.w), F); row = np.zeros(s.w, F); c = np.arange(s.w); wv = s.n("mid", 0.4, 77) * wander if wander else None
        for y in range(s.h):
            if wv is not None and s.w > 3: row = np.interp(c + wv[y], c, row).astype(F)
            row = np.maximum(row * k[y], src[y]); out[y] = row
        return blur_(out, 0.8, 1.6)
    def soft(s, x, metres): return blur_(x, max(metres * s.px, 0.3))
def blur_(x, sx, sy=None): return ndi.gaussian_filter(x.astype(F), (sy or sx, sx), mode="nearest")
def ease(d, w): return np.exp(-np.maximum(d, 0) / w).astype(F)


# ---------------------------------------------------------------- weathering shared by several finishes

def rust_colour(T, k=30):
    t = 0.5 + 0.21 * T.n("mid", 0.22, k) + 0.16 * T.n("fine", 0.13, k + 1) + 0.08 * T.n("lo", 0.5, k + 2); return ramp(sat(t), RUST), T.n("fine", 0.09, k + 3)


def settle(T, a, dirt, dust, splash=0.35):
    """Grime in corners, streaks from rain, dust where it can lie, earth thrown up from the ground. Returns colour and how much is covered."""
    mid, run = T.n("mid", 0.7, 50), T.n("run", 1.1, 51); tuck = sat(1 - T.cav)
    a = mix(a, a * hexlin(GRIME) / hexlin(GRIME).max() * 0.62, sat(dirt * (0.95 * tuck + 0.30 * T.vert * sat(0.2 + 0.5 * run) + 0.10 * sat(mid))))
    d = sat(dust * (0.85 * T.up ** 2 * (0.6 + 0.4 * tuck) + 0.35 * tuck + 0.12) * (0.75 + 0.35 * mid)) * 0.8
    g = sat(splash * ease(T.y, 0.16) * (0.75 + 0.5 * mid + 0.25 * T.n("fine", 0.3, 52))) * 0.75
    c = 1 - (1 - d) * (1 - g); return mix(a, hexlin(DUST) * (1 + 0.08 * mid)[..., None], c), c


def lay_art(T, a, wear=0.0, fade=0.0):
    """Paints the drawing over the base colour; wear eats flecks out of it."""
    q = T.art
    if q is None: return a, 0.0
    al = q["c"][..., 3]
    if wear: al = al * (1 - sm(1.35, 1.6, T.n("mid", 0.3, 60) * 0.75 + T.n("fine", 0.12, 61) * 0.35 + wear * (0.6 + ease(T.edge, 0.01))) * min(wear * 1.6, 1))
    c = q["c"][..., :3]; c = mix(c, c * 0.72 + 0.28 * np.maximum(lum(c), 0.16)[..., None] + 0.02, fade) if fade else c; return mix(a, c, al), al


def weeps(T, a, length=0.10, k=0.75):
    """Rusty runs below the places the drawing marks."""
    if T.art is None or not T.art["w"].max() > 0.01: return a
    w = T.art["w"]; d = np.maximum(T.drip(w, length, 0.35), 0.7 * T.soft(w, 0.003)) * (0.7 + 0.3 * T.n("run", 0.5, 70)); return mix(a, a * hexlin("#9a5f35") / 0.36, sat(d * k))


def art_relief(T, h, smo, met):
    q = T.art
    if q is None: return h, smo, met
    s, m = q["s"], q["m"]; return h + q["h"], np.where(np.isnan(s), smo, s), np.where(np.isnan(m), met, m)


def painted(color, gloss=0.44, chalk=0.35, chip=0.5, rust=0.5, run=0.5, dirt=0.4, dust=0.35, prime="#857a6b", bare="#8b8884", scratch=0.3, print_wear=0.25, dent=0.0, peel=1.0, splash=0.35, low=0.35, noise=1.0):
    """Sheet metal under paint. chip: how readily edges have gone, rust: how far bare spots have rotted, low: extra rust near the ground, chalk: sun bleaching."""
    base = hexlin(color)
    def fn(T):
        lo, mid, fine = T.n("lo", 1.9, 0), T.n("mid", 0.62, 1), T.n("fine", 0.17, 2); one = np.ones((T.h, T.w), F)
        a = base * (1 + noise * (0.045 * lo + 0.03 * mid + 0.012 * fine))[..., None]; a, al = lay_art(T, a, print_wear, 0.35 * chalk)
        ch = sat(chalk * (0.42 + 0.5 * T.up + 0.20 * lo + 0.12 * mid + 0.18 * T.vert * T.n("run", 1.4, 3))); g = lum(a)[..., None]; a = mix(a, (a * 0.55 + g * 0.45) * 0.80 + 0.075, ch * 0.75)
        # where paint lets go: outer edges first, then flakes anywhere; more of both close to the ground
        near = ease(T.edge, 0.0032) * 1.0 + 0.40 * ease(T.edge, 0.016); foot = low * ease(T.y, 0.20); flake = T.n("chip", 0.55, 4); w = near * (0.62 + 0.30 * T.n("mid", 0.19, 5)) * (0.4 + chip) + foot * (0.45 + 0.4 * mid) + 0.10 * T.n("mid", 0.16, 6) + 0.55 * flake * chip
        thr = 0.74 - 0.10 * chip; c = sm(thr, thr + 0.05, w); ring = sm(thr - 0.09, thr - 0.03, w) * (1 - c); core = sm(thr + 0.16 - 0.16 * rust, thr + 0.32 - 0.20 * rust, w + 0.09 * fine) * sat(rust * 1.8)
        sc = T.n("scratch", 0.9, 7) * scratch; hair = sat(sc * 1.4 - 0.25); a = mix(a, a * 1.18 + 0.02, hair * 0.6)
        rc, rh = rust_colour(T); stain = T.drip(core * (0.55 + 0.45 * sat(mid + 0.4)), 0.10 + 0.22 * run, 0.25) * run * (1 - c)
        a = mix(a, a * hexlin("#a5693d") / 0.42, sat(stain * 1.05)); a = weeps(T, a); a = mix(a, hexlin(prime) * (1 + 0.05 * mid)[..., None], ring * 0.7); a = mix(a, hexlin(bare) * (1 + 0.06 * fine)[..., None], c * (1 - core)); a = mix(a, rc, core)
        a, cov = settle(T, a, dirt, dust, splash)
        h = (1.6e-5 * peel * T.n("fine", 0.10, 8) + dent * 0.0022 * T.n("lo", 0.75, 9) + dent * 0.0006 * T.n("mid", 0.5, 10)) - 1.3e-4 * c + core * (rh * 0.9e-4 + 1.2e-4) + 0.8e-4 * ring - 0.3e-4 * hair
        smo = gloss * (1 - 0.55 * ch) + 0.02 * mid - 0.06 * hair; smo = mix(smo, 0.42 * one, c * (1 - core)); smo = mix(smo, 0.20 * one, core); smo = smo * (1 - 0.65 * cov); met = 0.85 * c * (1 - core) * (1 - cov); h, smo, met = art_relief(T, h, smo, met)
        return dict(a=a, h=h, metal=sat(met), smooth=sat(smo))
    return fn


def zinc(tone=0.50, rust=0.25, spangle=0.5, dirt=0.35, dust=0.3, smoothness=0.44, splash=0.35, stains=1.0):
    """Hot-dip galvanised steel gone dull: crystals, white bloom, brown at cut edges."""
    def fn(T):
        lo, mid, fine = T.n("lo", 2.0, 0), T.n("mid", 0.5, 1), T.n("fine", 0.25, 2); sp = T.n("spangle", 0.5, 3); a = (tone * np.array([0.93, 0.985, 1.04], F)) * (1 + 0.055 * lo + 0.05 * mid + 0.03 * fine + 0.085 * spangle * sp)[..., None]; a, al = lay_art(T, a)
        bloom = sat(0.25 + 0.30 * mid + 0.25 * T.vert * T.n("run", 1.0, 4) + 0.2 * lo); a = mix(a, hexlin("#b4b6b2"), bloom * 0.32)
        w = ease(T.edge, 0.0028) * (0.55 + 0.35 * T.n("mid", 0.25, 5)) + 0.13 * T.n("mid", 0.21, 6) + 0.25 * T.n("chip", 0.8, 7) * (0.5 + rust) + 0.35 * ease(T.y, 0.10) * rust; core = sm(0.80 - 0.34 * rust, 0.95 - 0.30 * rust, w) * sat(rust * 2.5); rc, rh = rust_colour(T)
        stain = T.drip(core, 0.16, 0.2) * (1 - core); a = mix(a, a * hexlin("#a87a55") / 0.44, sat(stain * 0.8 * stains)); a = mix(a, rc, core * 0.9); a, cov = settle(T, a, dirt, dust, splash)
        smo = smoothness + 0.03 * mid + 0.05 * spangle * sp - 0.12 * bloom; smo = mix(smo, np.full_like(smo, 0.2), core); h = 2.2e-5 * sp * spangle + 1.5e-5 * T.n("fine", 0.12, 8) + core * 1.1e-4 * (1 + rh); h, smo, met = art_relief(T, h, smo, 0.88 * (1 - 0.45 * bloom) * (1 - core))
        return dict(a=a, h=h, metal=sat(met * (1 - cov)), smooth=sat(smo * (1 - 0.6 * cov)))
    return fn


def alloy(tone="#b9bbba", smoothness=0.5, dirt=0.3, dust=0.25, brush=0.6, dull=0.35, splash=0.25):
    """Mill-finish aluminium, stainless or worn chrome: no rust, only haze and streaks."""
    base = hexlin(tone)
    def fn(T):
        lo, mid = T.n("lo", 1.6, 0), T.n("mid", 0.45, 1); br = T.n("brush", 0.5, 2); a = base * (1 + 0.03 * lo + 0.03 * mid + 0.02 * brush * br)[..., None]; a, al = lay_art(T, a, 0.2); haze = sat(dull * (0.5 + 0.4 * mid + 0.35 * T.vert * T.n("run", 0.9, 3) + 0.3 * T.up)); a = mix(a, hexlin("#a9a8a2"), haze * 0.5); a, cov = settle(T, a, dirt, dust, splash)
        sc = T.n("scratch", 0.8, 4); smo = smoothness * (1 - 0.5 * haze) - 0.05 * sc + 0.02 * br * brush; h = 1.0e-5 * brush * br - 1.5e-5 * sc + 1.0e-5 * mid; h, smo, met = art_relief(T, h, smo, np.where(al > 0.5, 0.0, 0.92) if not np.isscalar(al) else 0.92 + 0 * mid); return dict(a=a, h=h, metal=sat(met * (1 - 0.35 * haze) * (1 - cov)), smooth=sat(smo * (1 - 0.6 * cov)))
    return fn


def sheeting(fade=0.35, dirt=0.35, cells=True, splash=0.4, scuff=0.4, rim=0.0025):
    """Reflective film on aluminium: the drawing is everything; a fine cell pattern, sun, bugs and dust sit on it."""
    def fn(T):
        lo, mid, fine = T.n("lo", 1.3, 0), T.n("mid", 0.4, 1), T.n("fine", 0.16, 2); a = np.broadcast_to(hexlin("#c9cbc9"), (T.h, T.w, 3)).copy(); a, al = lay_art(T, a, 0.0, fade); a = a * (1 + 0.025 * lo + 0.02 * mid)[..., None]; f = sat(fade * (0.55 + 0.25 * lo + 0.2 * T.n("run", 1.2, 3))); a = mix(a, (a * 0.6 + 0.4 * lum(a)[..., None]) * 0.86 + 0.07, f * 0.6)
        crack = sm(0.75, 0.9, T.n("mid", 0.25, 4) * 0.35 + fade * ease(T.edge, 0.03) * 0.9) * sm(0.3, 0.9, np.abs(T.n("brush", 0.3, 5))) * fade; a = mix(a, a * 0.55 + 0.12, crack * 0.6)
        sc = T.n("scratch", 0.7, 6) * scuff; a = mix(a, a * 0.7 + 0.10, sat(sc - 0.2)); specks = sm(0.62, 0.72, T.n("chip", 0.35, 7)); a = mix(a, hexlin("#5c5143"), specks * 0.45 * dirt); run = T.drip(sat(T.n("mid", 0.12, 8) - 1.4) * (T.Y < 0.05 + 0.2 * T.r.random()), 0.5, 0.15); a = mix(a, a * 0.72, sat(run) * dirt)
        e = sm(rim * 1.25, rim * 0.75, T.edge) if rim > 0 else 0.0 * mid; a = weeps(T, a); a = mix(a, hexlin("#a8aaa9"), e); a, cov = settle(T, a, dirt * 0.6, dirt * 0.7, splash)
        h = 0.6e-5 * fine
        if cells:                      # sealed diamonds of high-intensity film, 6 mm across
            u = (T.X + T.Y) / 0.0085; v = (T.X - T.Y) / 0.0085; q = np.minimum(np.abs(u - np.round(u)), np.abs(v - np.round(v))); line = sm(0.11, 0.02, q) * min(1.0, T.px * 0.0085 / 4); h = h - 2.2e-5 * line; a = a * (1 - 0.05 * line)[..., None]
        smo = 0.62 - 0.22 * f - 0.25 * sat(sc) - 0.25 * crack; h, smo, met = art_relief(T, h, smo, 0.7 * e); return dict(a=a, h=h, metal=sat(met), smooth=sat(smo * (1 - 0.6 * cov)))
    return fn


def plastic(color, smoothness=0.42, fade=0.4, dirt=0.4, dust=0.4, grain=0.6, scuff=0.5, splash=0.35, edge=0.5):
    """Moulded plastic, foam sleeves, rubber feet: colour goes all through, edges whiten, the sun bleaches it."""
    base = hexlin(color)
    def fn(T):
        lo, mid, fine = T.n("lo", 1.2, 0), T.n("mid", 0.4, 1), T.n("fine", 0.12, 2); a = base * (1 + 0.04 * lo + 0.03 * mid)[..., None]; a, al = lay_art(T, a, 0.25, fade * 0.4); f = sat(fade * (0.35 + 0.65 * T.up + 0.2 * lo)); a = mix(a, a * 0.62 + 0.38 * lum(a)[..., None] + 0.05, f * 0.8); e = ease(T.edge, 0.003) * edge * (0.5 + 0.4 * mid); a = mix(a, a * 0.7 + 0.16, sat(e)); sc = T.n("scratch", 0.6, 3) * scuff; a = mix(a, a * 0.75 + 0.10, sat(sc - 0.15) * 0.8); a, cov = settle(T, a, dirt, dust, splash)
        smo = smoothness * (1 - 0.45 * f) - 0.1 * sat(sc) - 0.08 * e; h = 1.7e-5 * grain * fine - 2e-5 * sat(sc - 0.3); h, smo, met = art_relief(T, h, smo, 0 * mid); return dict(a=a, h=h, metal=sat(met), smooth=sat(smo * (1 - 0.6 * cov)))
    return fn


def rusted(tone=1.0, dirt=0.3, paint=None, left=0.3):
    """Bare steel that has been out for decades, with whatever paint is left on it."""
    def fn(T):
        rc, rh = rust_colour(T); lo, mid = T.n("lo", 1.1, 0), T.n("mid", 0.35, 1); a = rc * tone * (1 + 0.08 * lo)[..., None]; met = 0.12 + 0 * mid; smo = 0.26 + 0.04 * mid; h = 1.5e-4 * rh + 0.9e-4 * mid
        if paint is not None:
            k = sm(0.0, 0.10, left - 0.5 + 0.34 * mid + 0.25 * lo + 0.10 * T.n("fine", 0.14, 3) - 0.35 * ease(T.edge, 0.006)); p = hexlin(paint) * (1 + 0.05 * mid)[..., None]; p, _ = lay_art(T, p, 0.4, 0.3); a = mix(a, p, k); smo = smo + 0.12 * k; h = h * (1 - 0.8 * k) + 1.4e-4 * k; met = met * (1 - k)
        a, cov = settle(T, a, dirt, dirt); wear = sm(0.62, 0.8, ease(T.edge, 0.003) * (0.7 + 0.3 * mid)); a = mix(a, hexlin("#6d6561"), wear * 0.5); met = met + 0.5 * wear; h, smo, met = art_relief(T, h, smo, met); return dict(a=a, h=h, metal=sat(met * (1 - cov)), smooth=sat(smo * (1 - 0.5 * cov)))
    return fn


def printed(smoothness=0.3, wear=0.2, dirt=0.2, base="#d8d4c8", bump=0.5, grain="fine"):
    """Paper, card, enamelled faces, book spines: whatever the drawing says."""
    def fn(T):
        mid, fine = T.n("mid", 0.4, 1), T.n(grain, 0.12, 2); a = np.broadcast_to(hexlin(base), (T.h, T.w, 3)) * (1 + 0.02 * mid)[..., None]; a, al = lay_art(T, a.astype(F), wear * 0.6, wear * 0.5); a, cov = settle(T, a, dirt, dirt * 0.5, 0); e = ease(T.edge, 0.002) * wear; a = mix(a, a * 0.7 + 0.12, sat(e)); h = 1.2e-5 * bump * fine; h, smo, met = art_relief(T, h, smoothness + 0.02 * mid, 0 * mid); return dict(a=a, h=h, metal=sat(met), smooth=sat(smo * (1 - 0.5 * cov)))
    return fn


def cloth(color="#8c8474", weave=0.0016, smoothness=0.12, dirt=0.25, worn=0.4, pile=0.0, sag=0.0):
    """Woven or fuzzy stuff: threads, thin places on edges and laps."""
    base = hexlin(color)
    def fn(T):
        lo, mid, fine = T.n("lo", 0.9, 0), T.n("mid", 0.3, 1), T.n("fine", 0.08, 2); a = np.broadcast_to(base, (T.h, T.w, 3)) * (1 + 0.05 * lo + 0.04 * mid)[..., None]; a, al = lay_art(T, a.astype(F), 0, 0.2); w = max(weave, 2.2 / T.px); u, v = T.X / w, T.Y / w; z = np.where((np.floor(u) + np.floor(v)) % 2 == 0, np.abs(np.sin(np.pi * u)), np.abs(np.sin(np.pi * v))) * (1 - pile) + pile * (0.5 + 0.3 * fine)
        a = a * (0.80 + 0.24 * z + 0.05 * fine)[..., None]; e = sat(worn * (ease(T.edge, 0.02) * (0.5 + 0.4 * mid) + 0.25 * T.up * sat(mid))); a = mix(a, a * 0.8 + 0.2 * lum(a)[..., None] + 0.03, e); a, cov = settle(T, a, dirt, dirt, 0); h = z * w * 0.10 + sag * (0.004 * T.n("lo", 0.7, 3) + 0.0012 * T.n("mid", 0.5, 4)); h, smo, met = art_relief(T, h, smoothness + 0.02 * mid, 0 * mid); return dict(a=a, h=h, metal=sat(met), smooth=sat(smo))
    return fn


def timber(color="#8a6a48", grain=1.0, smoothness=0.3, wear=0.4, dirt=0.3, dust=0.2, varnish=0.0, across=False, coat=None, left=0.7, fade=0.3):
    """Furniture wood, or painted wood when coat is given (left: share of the paint still on)."""
    base = hexlin(color)
    def fn(T):
        k = "run" if across else "grain"; g1, g2 = T.n(k, 0.55, 1, 0.004), T.n(k, 0.21, 2); lo, mid = T.n("lo", 0.8, 0), T.n("mid", 0.3, 3); v = 0.12 * g1 + 0.09 * g2 + 0.05 * lo; a = base * np.exp(grain * v)[..., None]; a = mix(a, a * np.array([0.75, 0.6, 0.5], F), sat(0.35 * g1 - 0.25) * grain); a = lay_art(T, a, 0.2)[0] if coat is None else a
        e = ease(T.edge, 0.004) * wear; smo = smoothness + varnish * 0.35; h = 3.5e-5 * grain * (g1 + 0.7 * g2) * (1 - 0.6 * varnish)
        if coat is not None: q = sm(0.0, 0.07, left + 0.13 * mid + 0.17 * g1 + 0.10 * g2 + 0.17 * lo - 0.85 * ease(T.edge, 0.004) * wear - 0.25 * wear * ease(T.edge, 0.03) - 0.42); c = lay_art(T, hexlin(coat) * (1 + 0.03 * mid + 0.02 * T.n("fine", 0.2, 5))[..., None], 0.0, fade)[0]; c = mix(c, (c * 0.6 + 0.4 * lum(c)[..., None]) * 0.86 + 0.05, sat(fade * (0.6 + 0.3 * lo + 0.2 * T.vert * T.n("run", 1.5, 6)))); a = weeps(T, mix(mix(a, a * 0.8 + 0.06, 0.6), c, q)); h = h * (1 - 0.5 * q) + 1.6e-4 * q; smo = smo + 0.08 * q
        else: a = mix(a, a * 1.25 + 0.03, sat(e * (0.7 + 0.3 * mid)))
        a, cov = settle(T, a, dirt, dust, 0.2); h, smo, met = art_relief(T, h, smo, 0 * mid); return dict(a=a, h=h, metal=sat(met), smooth=sat((smo + 0.02 * mid) * (1 - 0.5 * cov)))
    return fn


# ---------------------------------------------------------------- drawings

class Canvas:
    """Drawing board for one chart, in the chart's own metres (a box front runs from -w/2 to w/2 and -h/2 to h/2, y up). Colours are '#rrggbb'."""
    def __init__(s, lo, hi, px, w, h, pad, ss=3):
        s.lo, s.hi, s.k, s.pad = np.asarray(lo, float), np.asarray(hi, float), px * ss, pad * ss; s.W, s.H, s.ss = w * ss, h * ss, ss
        s.img = Image.new("RGBA", (s.W, s.H), (0, 0, 0, 0)); s.d = ImageDraw.Draw(s.img); s.hi_ = Image.new("F", (s.W, s.H), 0.0); s.hd = ImageDraw.Draw(s.hi_); s.sm = Image.new("F", (s.W, s.H), -1.0); s.sd = ImageDraw.Draw(s.sm); s.mt = Image.new("F", (s.W, s.H), -1.0); s.md = ImageDraw.Draw(s.mt); s.st = Image.new("F", (s.W, s.H), 0.0); s.std = ImageDraw.Draw(s.st)
    w = property(lambda s: s.hi[0] - s.lo[0]); h = property(lambda s: s.hi[1] - s.lo[1])
    def p(s, x, y): return ((x - s.lo[0]) * s.k + s.pad, (s.hi[1] - y) * s.k + s.pad)
    def _c(s, c): return tuple(int(c.lstrip("#")[i:i + 2], 16) for i in (0, 2, 4)) + (255,)
    def _all(s, shape, col, h=None, smooth=None, metal=None):
        for d, v in ((s.d, s._c(col) if col else None), (s.hd, h), (s.sd, smooth), (s.md, metal)):
            if v is not None: shape(d, v)
    def fill(s, col): s.img.paste(s._c(col), (0, 0, s.W, s.H)); return s
    def poly(s, pts, col=None, **k): q = [s.p(*a) for a in pts]; s._all(lambda d, v: d.polygon(q, fill=v), col, **k); return s
    def rect(s, x0, y0, x1, y1, col=None, r=0.0, **k):
        a, b = s.p(min(x0, x1), max(y0, y1)), s.p(max(x0, x1), min(y0, y1)); s._all(lambda d, v: d.rounded_rectangle([*a, *b], r * s.k, fill=v) if r else d.rectangle([*a, *b], fill=v), col, **k); return s
    def frame(s, x0, y0, x1, y1, t, col=None, r=0.0, **k):
        a, b = s.p(min(x0, x1), max(y0, y1)), s.p(max(x0, x1), min(y0, y1)); s._all(lambda d, v: d.rounded_rectangle([*a, *b], r * s.k, outline=v, width=max(1, int(round(t * s.k)))), col, **k); return s
    def line(s, pts, t, col=None, **k): q = [s.p(*a) for a in pts]; s._all(lambda d, v: d.line(q, fill=v, width=max(1, int(round(t * s.k))), joint="curve"), col, **k); return s
    def disc(s, x, y, r, col=None, **k): a, b = s.p(x - r, y + r), s.p(x + r, y - r); s._all(lambda d, v: d.ellipse([*a, *b], fill=v), col, **k); return s
    def ring(s, x, y, r, t, col=None, **k): a, b = s.p(x - r, y + r), s.p(x + r, y - r); s._all(lambda d, v: d.ellipse([*a, *b], outline=v, width=max(1, int(round(t * s.k)))), col, **k); return s
    def arc(s, x, y, r, a0, a1, t, col=None, **k): a, b = s.p(x - r, y + r), s.p(x + r, y - r); s._all(lambda d, v: d.arc([*a, *b], -a1, -a0, fill=v, width=max(1, int(round(t * s.k)))), col, **k); return s
    def text(s, x, y, txt, cap, col, face="hwy", at="mm", track=0.0, wide=1.0, rot=0.0, fit=None, **k):
        """cap: height of the capitals in metres. track: extra space between letters in cap heights. fit: squeeze to this width. y is the middle of the capitals, or their foot with 'b'."""
        f = font(face, cap * s.k); up = f.getbbox("H"); ch = up[3] - up[1]; adv = [f.getlength(c) + track * ch for c in txt]; kern = [0.0] + [f.getlength(txt[i - 1:i + 1]) - f.getlength(txt[i - 1]) - f.getlength(txt[i]) for i in range(1, len(txt))]; W = sum(adv) + sum(kern) - track * ch; m = int(ch * 0.8) + 4; g = Image.new("L", (int(W) + 2 * m, int(ch * 2.6) + 2 * m), 0); d = ImageDraw.Draw(g); q = m; oy = m + int(ch * 0.8)
        for c, a, e in zip(txt, adv, kern): q += e; d.text((q, oy - up[1]), c, fill=255, font=f); q += a
        w = wide * (min(1.0, fit * s.k / (W * wide)) if fit else 1.0)
        if abs(w - 1) > 1e-3: g = g.resize((max(1, int(g.width * w)), g.height), Image.LANCZOS)
        cx = {"l": m * w, "m": g.width / 2, "r": g.width - m * w}[at[0]]; cy = {"m": oy + ch / 2, "b": oy + ch, "t": oy}[at[1]]; X, Y = s.p(x, y)
        if rot: big = Image.new("L", (2 * max(g.size), 2 * max(g.size)), 0); c0 = big.width // 2; big.paste(g, (int(c0 - cx), int(c0 - cy))); g = big.rotate(rot, Image.BICUBIC); cx = cy = c0
        o = (int(round(X - cx)), int(round(Y - cy))); s.img.paste(Image.new("RGBA", g.size, s._c(col)), o, g)
        for im, v in ((s.hi_, k.get("h")), (s.sm, k.get("smooth")), (s.mt, k.get("metal"))):
            if v is not None: im.paste(Image.new("F", g.size, v), o, g)
        return s
    def tilde(s, x0, y0, x1, y1, col, t, n=2, a=0.01): u = np.linspace(0, 1, 40); return s.line([(x0 + (x1 - x0) * q, y0 + (y1 - y0) * q + a * np.sin(q * n * 2 * np.pi)) for q in u], t, col)
    def picture(s, x0, y0, x1, y1, img): a, b = s.p(x0, y1), s.p(x1, y0); im = Image.fromarray(to8(srgb(img))).convert("RGBA").resize((max(1, int(b[0] - a[0])), max(1, int(b[1] - a[1]))), Image.LANCZOS); s.img.paste(im, (int(a[0]), int(a[1]))); return s
    def weep(s, *pts, r=0.004, k=0.8):
        """Places where rusty water runs from: bolts, screws, seams."""
        for x, y in pts: a, b = s.p(x - r, y + r * .6), s.p(x + r, y - r * .6); s.std.ellipse([*a, *b], fill=k)
        return s
    def louvres(s, x0, y0, x1, y1, n, depth=0.012, dark="#1c1b19", shade=0.55):
        """Pressed vents: each a slot in shadow under a lip that leans out."""
        p = (y1 - y0) / n
        for i in range(n):
            a = y0 + p * i
            for q in range(6): t = q / 6; s._all(lambda d, v: d.rectangle([*s.p(x0, a + p * (0.32 + 0.60 * (t + 1 / 6))), *s.p(x1, a + p * (0.32 + 0.60 * t))], fill=v), None, h=depth * (1 - t))
            s.rect(x0, a + p * 0.12, x1, a + p * 0.32, dark, h=-0.004, smooth=0.15, metal=0.0)
        return s
    def out(s):
        k = s.ss; a = np.asarray(s.img, F) / 255; al = a[..., 3:4]; box = lambda x: x.reshape(s.H // k, k, s.W // k, k, *x.shape[2:]).mean((1, 3)); c = box(lin(a[..., :3]) * al); q = box(al); c = np.where(q > 1e-4, c / np.maximum(q, 1e-4), 0)
        def layer(im): v = np.asarray(im, F); on = (v >= 0).astype(F); m = box(on); return np.where(m > 0.5, box(np.where(v >= 0, v, 0)) / np.maximum(m, 1e-3), np.nan).astype(F)
        return dict(c=np.concatenate([c, q], -1).astype(F), h=box(np.asarray(s.hi_, F)).astype(F), s=layer(s.sm), m=layer(s.mt), w=box(np.asarray(s.st, F)).astype(F))


@functools.lru_cache(400)
def _font(face, size): return ImageFont.truetype(fonts.path(face), size)
@functools.lru_cache(40)
def _cap(face): f = _font(face, 1000); b = f.getbbox("H"); return (b[3] - b[1]) / 1000
def font(face, cap): return _font(face, max(4, int(round(cap / _cap(face)))))


# ---------------------------------------------------------------- atlases

def pack(sizes, W, H):
    """Skyline packing, tallest first. Returns positions or None."""
    o = sorted(range(len(sizes)), key=lambda i: (-sizes[i][1], -sizes[i][0])); sky = [(0, 0, W)]; pos = [None] * len(sizes)
    for i in o:
        w, h = sizes[i]; best = None
        for k in range(len(sky)):
            x = sky[k][0]
            if x + w > W: break
            y, j, left = 0, k, w
            while left > 0: y = max(y, sky[j][1]); left -= sky[j][2] - (max(0, x - sky[j][0])); j += 1
            if y + h <= H and (best is None or (y + h, x) < best[0]): best = ((y + h, x), x, y)
        if best is None: return None
        _, x, y = best; pos[i] = (x, y); new = []
        for a, b, c in sky:
            if a + c <= x or a >= x + w: new.append((a, b, c)); continue
            if a < x: new.append((a, b, x - a))
            if a + c > x + w: new.append((x + w, b, a + c - x - w))
        new.append((x, y + h, w)); new.sort(); sky = [new[0]]
        for q in new[1:]:
            if q[1] == sky[-1][1]: sky[-1] = (sky[-1][0], q[1], sky[-1][2] + q[2])
            else: sky.append(q)
    return pos


PAD = 3
def layout(atlas, solo=None):
    """Gives every chart of an atlas its rectangle, all at the same share of their wished density."""
    A = ATLAS[atlas]; cs = [i for i, c in enumerate(CH) if FINISH[c["mat"]]["atlas"] == atlas and (solo is None or c["prop"] in solo or c["swatch"])]; W, H = A["size"] if isinstance(A["size"], tuple) else (A["size"],) * 2
    want = np.array([A["px"] * FINISH[CH[i]["mat"]].get("dens", 1.0) * CH[i]["dens"] for i in cs]); ext = np.array([CH[i]["hi"] - CH[i]["lo"] for i in cs]).reshape(-1, 2)
    def sizes(k): return [(int(np.ceil(e[0] * d * k)) + 2 * PAD, int(np.ceil(e[1] * d * k)) + 2 * PAD) for e, d in zip(ext, want)]
    lo, hi, best = 0.0, A.get("grow", 1.25), None
    for it in range(14):
        k = hi if it == 0 else 0.5 * (lo + hi); s = sizes(k); ok = max((a for a, _ in s), default=0) <= W and max((b for _, b in s), default=0) <= H and sum(a * b for a, b in s) <= W * H; p = pack(s, W, H) if ok else None
        if p is not None:
            best = (k, s, p); lo = k
            if it == 0: break
        else: hi = k
    k, s, p = best
    for i, sz, at, d in zip(cs, s, p, want): CH[i].update(rect=(*at, *sz), px=d * k, atlas=atlas)
    A["k"], A["W"], A["H"], A["charts"] = k, W, H, cs; use = sum(a * b for a, b in s) / (W * H); print(f"atlas {atlas}: {len(cs)} charts, {k * A['px']:.0f} px/m at weight 1 ({k:.2f} of wished), {100 * use:.0f} percent used", flush=True); return A


def place_uv(m):
    """Final uv (0..1, v up) for faces that live in an atlas; metres for the rest. Also returns the source of every vertex."""
    if not len(m.f): return m, np.zeros(0, int)
    vi = m.f.ravel(); key = vi.astype(np.int64) * (len(CH) + 2) + np.repeat(m.ch + 1, 3); _, first, inv = np.unique(key, return_index=True, return_inverse=True); q = vi[first]; ch = np.repeat(m.ch, 3)[first]; uv = m.uv[q].copy()
    for c in np.unique(ch[ch >= 0]):
        g = CH[c]; A = ATLAS[g["atlas"]]; x, y, w, h = g["rect"]; k = ch == c; t = np.clip(uv[k], g["lo"], g["hi"]); uv[k, 0] = (x + PAD + (t[:, 0] - g["lo"][0]) * g["px"]) / A["W"]; uv[k, 1] = 1 - (y + PAD + (g["hi"][1] - t[:, 1]) * g["px"]) / A["H"]
    return kit.Mesh(m.v[q], inv.reshape(-1, 3), m.n[q], uv, m.c[q], m.m, m.ch, m.p), q


def outer_edges(m, step=0.004, sharp=24.0):
    """Points along convex creases, with the part they belong to."""
    _, pid = np.unique(np.round(m.v / 1e-5).astype(np.int64), axis=0, return_inverse=True); pid = pid.reshape(-1); f = pid[m.f]; n = kit.norm(m.fn()); c = m.cent(); e = np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]]); fi = np.tile(np.arange(len(f)), 3); part = m.p[fi]; e = np.sort(e, 1); M = pid.max() + 1; key = (part.astype(np.int64) * M + e[:, 0]) * M + e[:, 1]; o = np.argsort(key, kind="stable"); ks = key[o]; same = np.where(ks[1:] == ks[:-1])[0]; a, b = fi[o[same]], fi[o[same + 1]]
    ang = np.einsum("ij,ij->i", n[a], n[b]) < np.cos(np.radians(sharp)); vex = np.einsum("ij,ij->i", c[b] - c[a], n[a]) < -1e-7; k = ang & vex; first = {}; pos = np.zeros((M, 3)); pos[pid] = m.v; ee = e[o[same[k]]]; pp = part[o[same[k]]]
    single = np.ones(len(ks), bool); single[same] = False; single[same + 1] = False; ee = np.concatenate([ee, e[o[single]]]); pp = np.concatenate([pp, part[o[single]]])               # open rims count as edges
    if not len(ee): return np.zeros((0, 3)), np.zeros(0, int)
    A, B = pos[ee[:, 0]], pos[ee[:, 1]]; k = np.maximum(1, np.ceil(np.linalg.norm(B - A, axis=1) / step).astype(int)); k = np.minimum(k, 600); i = np.repeat(np.arange(len(k)), k + 1); t = (np.arange(len(i)) - np.repeat(np.concatenate([[0], np.cumsum(k + 1)[:-1]]), k + 1)) / k[i]; return A[i] + (B - A)[i] * t[:, None], pp[i]


def bake(atlas, props, folder, quality=90, preview=None):
    """props: {name: (merged LOD0 mesh in place, ground height or None)}. Writes <folder>/prop_town_<atlas>_a.jpg, _n.jpg, _m.png."""
    A = ATLAS[atlas]; W, H = A["W"], A["H"]; alb = np.zeros((H, W, 3), F) + 0.2; nor = np.zeros((H, W, 3), F) + np.array([0, 0, 1], F); msk = np.zeros((H, W, 4), F) + np.array([0, 1, 0.5, 0.4], F); by = {}
    for i in A["charts"]: by.setdefault(CH[i]["prop"], []).append(i)
    for prop, ids in by.items():
        if prop: m, ground = props[prop]; bvh = rt.Bvh(m.v[m.f]); ep, epart = outer_edges(m); part_of = {}; tree = cKDTree(np.column_stack([ep, epart * 50.0])) if len(ep) else None
        for i in ids:
            g = CH[i]; x, y, w, h = g["rect"]; px = g["px"]; seed = f"{prop}/{g['key']}"; art = None; info = {}
            f = np.where(m.ch == i)[0] if prop else []; plain = not len(f)
            if plain: P = np.zeros((h, w, 3), F); P[..., 1] = 1.0; N = np.zeros((h, w, 3), F) + np.array([0, 0.5, 0.86], F); T = Bench(P, N, np.full((h, w), 0.03, F), np.ones((h, w), F), px, seed)
            else:
                tri = m.f[f]; uv = m.uv[tri]; q = np.empty_like(uv); q[..., 0] = PAD + (uv[..., 0] - g["lo"][0]) * px; q[..., 1] = PAD + (g["hi"][1] - uv[..., 1]) * px; tid, bc = rt.uv_raster(q, w, h); hit = tid >= 0
                if not hit.any(): c = q.mean(1); tid[np.clip(c[:, 1].astype(int), 0, h - 1), np.clip(c[:, 0].astype(int), 0, w - 1)] = np.arange(len(f)); hit = tid >= 0; bc[hit] = 1 / 3
                if not hit.all(): _, (iy, ix) = ndi.distance_transform_edt(~hit, return_indices=True); tid, bc = tid[iy, ix], bc[iy, ix]
                t = tri[tid]; b = np.concatenate([1 - bc.sum(-1, keepdims=True), bc], -1)[..., None]; P = (m.v[t] * b).sum(-2); N = kit.norm((m.n[t] * b).sum(-2)); part = m.p[f][tid]
                s = max(1, int(round(px * 0.004)));                                                     # tucked-in-ness every few millimetres is plenty
                ps, ns = P[::s, ::s].reshape(-1, 3), N[::s, ::s].reshape(-1, 3); c = bvh.ao(ps, ns, 24, 1e-4, 0.05, ground if ground is not None else -1e3, 1.0 if ground is not None else 0.0).reshape(P[::s, ::s].shape[:2]); c = blur_(c, 0.8); cav = c if s == 1 else ndi.map_coordinates(c, np.meshgrid(np.arange(h) / s, np.arange(w) / s, indexing="ij"), order=1, mode="nearest")
                edge = tree.query(np.column_stack([P.reshape(-1, 3), part.ravel() * 50.0]), distance_upper_bound=0.12, workers=rt.THREADS)[0].reshape(h, w) if tree is not None else np.full((h, w), 0.12); edge = np.minimum(edge, 0.12).astype(F)
                if g["art"] is not None: C = Canvas(g["lo"], g["hi"], px, w, h, PAD); g["art"](C); art = C.out()
                # turn the picture so that up is up
                gy = np.gradient(P[..., 1].astype(float)) if min(h, w) > 1 else (np.zeros((h, w)),) * 2; dv, du = -np.median(gy[0][hit]) * px, np.median(gy[1][hit]) * px; turn = 0
                if abs(du) > 0.45 and abs(du) > abs(dv): turn = 1 if du > 0 else 3
                elif dv < -0.45: turn = 2
                if g["art"] is not None: turn = 0 if turn in (1, 3) else turn
                R = lambda z: np.ascontiguousarray(np.rot90(z, turn)) if turn else z; T = Bench(R(P).astype(F), R(N).astype(F), R(edge), R(cav.astype(F)), px, seed, None if art is None else {k: R(v) for k, v in art.items()}, 1.0 if max(abs(du), abs(dv)) > 0.45 else 0.0)
                inv = lambda z: np.ascontiguousarray(np.rot90(z, -turn)) if turn else z
            d = FINISH[g["mat"]]["fn"](T); hh = np.broadcast_to(d["h"], (T.h, T.w)); full = lambda z: np.broadcast_to(np.asarray(z, F), (T.h, T.w))
            if not plain: d["a"], hh, me, smo = inv(d["a"]), inv(hh), inv(full(d["metal"])), inv(full(d["smooth"]))
            else: me, smo = full(d["metal"]), full(d["smooth"])
            gy, gx = np.gradient(hh.astype(float) * px) if min(h, w) > 1 else (np.zeros((h, w)),) * 2; n = np.stack([-gx, gy, np.ones_like(gx)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
            alb[y:y + h, x:x + w] = d["a"]; nor[y:y + h, x:x + w] = n; msk[y:y + h, x:x + w] = np.stack([me, 0.35 + 0.65 * (cav if not plain else 1 + 0 * me), sat(0.5 + hh * 900), smo], -1)
    save(folder, f"prop_town_{atlas}", alb, nor, msk, quality); return alb, nor, msk


def save(folder, name, alb, nor, msk, quality=90, alpha=None, mscale=2, nq=88):
    os.makedirs(folder, exist_ok=True); p = lambda e: os.path.join(folder, name + e)
    if alpha is None: Image.fromarray(to8(srgb(alb))).save(p("_a.jpg"), quality=quality, subsampling=0, optimize=True)
    else: Image.fromarray(np.dstack([to8(srgb(alb)), to8(alpha)])).save(p("_a.png"), optimize=True)
    Image.fromarray(to8(nor * 0.5 + 0.5)).save(p("_n.jpg"), quality=nq, subsampling=0, optimize=True); h, w = msk.shape[:2]; k = mscale if min(h, w) >= 512 else 1; m = msk.reshape(h // k, k, w // k, k, 4).mean((1, 3)); Image.fromarray(to8(quant(m, 48))).save(p("_m.png"), optimize=True)


def finish(name, atlas, fn, dens=1.0): FINISH[name] = dict(atlas=atlas, fn=fn, dens=dens)
