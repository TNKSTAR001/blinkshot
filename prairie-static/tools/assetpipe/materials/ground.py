"""Roads, soils and grass seen from above."""
import numpy as np
from ptex import *
from sets import tset
import sources


def photo(key, size, m="a"):
    p = sources.path(key, m)
    return load_normal(p, size) if m == "n" else load(p, m == "a", size)


def pack_stones(h, w, metres, spec, *seed, kind=stones):
    """spec: list of (diameter_min, diameter_max, count per m2, sink). Returns height (m), stone index map (-1 none), random values per stone."""
    ppm = w / metres[0]
    L = Layers(h, w, 1)
    base = 0
    for n, (d0, d1, cnt, sink) in enumerate(spec):
        r = rng("pack", *seed, n)
        k = int(cnt * metres[0] * metres[1])
        t = r.random(k) ** 1.7
        rad = (d0 + (d1 - d0) * t) * 0.5 * ppm
        xy = np.stack([r.uniform(0, w, k), r.uniform(0, h, k)], -1)
        z = rad * r.uniform(-sink, 0.12, k) * 0.9
        S = Layers(h, w, 1)
        kind(S, xy, rad, z, *seed, n)
        zz, ids, hit = S.done(-1e9)
        better = hit & (zz > L.z.reshape(h, w))
        i = np.flatnonzero(better)
        L.z[i] = zz.ravel()[i]; L.a[i, 0] = ids.reshape(-1)[i] + base
        base += k
    z, ids, hit = L.done(0.0)
    idx = np.where(hit, ids[..., 0], -1).astype(np.int64)
    return z / ppm, idx, base


def quilt(key, h, w, cells, *seed, px=None, maps="an", drift=40):
    """A photograph as a repeat-free quilt. px = size the photograph is resized to first."""
    m = {k: photo(key, px or w, k) for k in maps}
    if "a" in m and drift:
        m["a"] = level(m["a"], drift)
    return mosaic(h, w, m, cells, key, *seed)


@tset("asphalt_aged", "road_asphalt_aged", "world", 2.0, smoothness=1.0, notes="Sun-bleached chip seal. Cracks, seams, patches and stains are decals (road_decals).")
def asphalt(h, w, metres):
    mx, my = metres
    q = quilt("concrete_floor_01", h, w, 5, "asph", px=640, drift=22)      # exposed aggregate: the binder has worn off this road the same way
    big = spectral(h, w, "a1", beta=1.6, lo=4, hi=18); mid = spectral(h, w, "a2", beta=1.4, lo=9, hi=110); fine = spectral(h, w, "a3", beta=0.7, lo=80)
    g = lum(q["a"]); g = g / g.mean()
    # pick real chips on top: broken 5-12 mm stone, half sunk in the binder
    z, idx, n = pack_stones(h, w, metres, [(0.004, 0.008, 6500, 1.0), (0.007, 0.013, 2600, 1.05)], "asph", kind=stones)
    r = rng("asph"); tone = r.lognormal(0, 0.26, n).astype(F); i = np.maximum(idx, 0)
    t = r.random(n)[:, None]
    pal = np.select([t < 0.62, t < 0.86], [hexlin("#8f8d89"), hexlin("#77777a")], hexlin("#8f8378")).astype(F) * tone[:, None]
    flush = sat(smooth(0.8, 2.0, big * 0.7 + mid * 0.5))                     # binder that has bled up over the chips
    Hb = height_from_normal(q["n"], 1.25, 1.25) * 0.5 + 0.00035 * mid
    zz = np.where(idx >= 0, z, -1) - 0.0009 - 0.0009 * flush
    vis = smooth(-0.0002, 0.0007, zz - Hb)
    H = np.where(zz > Hb, Hb + (zz - Hb) * 0.55, Hb)
    a = retone(q["a"], hexlin("#6f6d6b"), spread=0.62, sat_mul=0.35)
    a = mix(a, pal[i] * (1 + 0.10 * fine)[..., None] * (0.7 + 0.3 * g)[..., None], vis * 0.55 * (1 - 0.7 * flush))
    a = mix(a, hexlin("#4a4949"), flush * 0.5) * (1 + 0.05 * big + 0.04 * mid + 0.04 * fine)[..., None]
    a = mix(a, a * np.array([1.05, 1.0, 0.93], F), sat(0.5 + 0.5 * big) * 0.7)
    a *= 0.098 / lum(a).mean()
    n1 = blend_normals(normal_from_height(H, mx, my, 0.9), scale_normal(q["n"], 0.6))
    return dict(a=a, n=n1, h=H, ao=0.35 + 0.65 * occlusion(H, mx, my, 0.012), smooth=sat(0.20 + 0.10 * vis + 0.18 * flush + 0.03 * fine))


@tset("road_paint_white", "road_paint", "world", 1.0, size=512, smoothness=1.0, cutoff=0.5, color=[1, 1, 1, 1], notes="Traffic paint over chip seal. Alpha is what is left of it. Tint white or yellow with color.")
def paint(h, w, metres):
    mx, my = metres
    q = quilt("concrete_floor_01", h, w, 3, "asph", px=1280, drift=22)
    z, idx, n = pack_stones(h, w, metres, [(0.004, 0.008, 6500, 1.0), (0.007, 0.013, 2600, 1.05)], "rp", kind=stones)
    big = spectral(h, w, "p1", beta=1.8, lo=2, hi=12); mid = spectral(h, w, "p2", beta=1.4, lo=8, hi=120); fine = spectral(h, w, "p3", beta=0.7, lo=60)
    Hb = height_from_normal(q["n"], 1.25, 1.25) * 0.5; zz = np.where(idx >= 0, z, -1) - 0.0009
    H = np.maximum(Hb, zz); hi = norm01(H - blur(H, 9))
    # tyres scrub paint off the crowns of the chips first, then whole flakes let go
    keep = smooth(0.95, 0.35, hi + 0.16 * mid + 0.22 * big + 0.10 * fine)
    d, _, _ = worley(h, w, jitter_points(34, 34, "rpc"), mx, my, 2, 0.008 * mid, 0.008 * fine)
    crack = smooth(0.0018, 0.0004, d[..., 1] - d[..., 0])
    alpha = sat(keep * (1 - 0.8 * crack))
    a = hexlin("#cfccc4") * (1 + 0.05 * mid + 0.05 * fine)[..., None]
    a = mix(a, hexlin("#8d867c"), sat(0.22 + 0.22 * big + 0.15 * mid))
    H2 = blur(H, 1.2) * 0.6 + alpha * 0.0005
    return dict(a=a, alpha=alpha, n=normal_from_height(H2, mx, my, 0.9), h=H2, ao=1 - 0.35 * crack, smooth=sat(0.34 + 0.05 * mid))


def road_gravel(h, w, metres, seed, spec, clay=0.35, wash=None, loose=1.0, mean=0.27, fines="#a2968a", red="#967a68"):
    mx, my = metres
    big = spectral(h, w, seed, 1, beta=1.5, lo=3.5, hi=14); mid = spectral(h, w, seed, 2, beta=1.5, lo=7, hi=90); fine = spectral(h, w, seed, 3, beta=0.6, lo=90)
    z, idx, n = pack_stones(h, w, metres, spec, seed)
    # crushed fines: a dense worley crumb
    p = jitter_points(int(mx / 0.0068), int(my / 0.0060), seed, "crumb", jitter=0.6)
    d, ci, v = worley(h, w, p, mx, my, k=2)
    r = rng(seed, "attr")
    clift = r.random(len(p)).astype(F); ctone = r.lognormal(0, 0.16, len(p)).astype(F)
    crumb = smooth(0.0002, 0.0022, d[..., 1] - d[..., 0]) * clift[ci[..., 0]]
    Hb = 0.0011 * mid + 0.0016 * big + 0.0017 * crumb + 0.0003 * fine
    shape = 0.0
    if wash is not None:
        waves, amp = wash
        y, _ = grid(h, w)
        ph = y / h * waves * 2 * np.pi + 0.55 * spectral(h, w, seed, "ph", beta=2.2, lo=1.5, hi=6)
        s = np.sin(ph) + 0.22 * np.sin(2 * ph + 0.7)               # steeper on the side the tyres push toward
        s = s * (1 + 0.18 * spectral(h, w, seed, "amp", beta=2.2, lo=1, hi=6)) * smooth(-2.6, 0.6, big)
        shape = amp * s
        cover = smooth(0.9, -0.9, s + 0.35 * mid)
    else:
        cover = smooth(-1.4, 1.2, big + 0.5 * mid)
    cover = sat(0.18 + 0.82 * cover) * loose
    rs = rng(seed, "rs")
    keep = rs.random(n)
    present = idx >= 0
    cut = np.where(present, keep[np.maximum(idx, 0)], 1)
    # the cover threshold is read at each stone's own centre through a blurred map, so stones vanish whole rather than being sliced
    show = present & (cut < blur(cover, 6))
    Hs = np.where(show, z, -1) + 0.0007 * mid + 0.0016 * big
    on = Hs > Hb
    H = np.where(on, Hs, Hb)
    t = rs.random(n); tone = rs.lognormal(0, 0.24, n).astype(F)
    lime = np.select([t[:, None] < 0.5, t[:, None] < 0.74, t[:, None] < 0.9], [hexlin("#b3a996"), hexlin("#9d988f"), hexlin("#b09a80")], hexlin("#80766c")).astype(F) * tone[:, None]
    sc = lime[np.maximum(idx, 0)] * (1 + 0.10 * fine + 0.10 * mid)[..., None]
    dusty = sat(0.42 + 0.35 * mid + 0.2 * fine)                      # road dust on every upward face
    base = mix(hexlin(fines), hexlin(red), sat(clay + 0.13 * big + 0.16 * mid)) * (ctone[ci[..., 0]] * (0.86 + 0.24 * crumb) * (1 + 0.08 * fine))[..., None]
    sc = mix(sc, mix(hexlin(fines), hexlin(red), sat(clay + 0.12 * big)), dusty * 0.62)
    a = np.where(on[..., None], sc, base)
    H = H + shape
    cav = sat(1 + (H - blur(H, 5)) / 0.006 * 0.35)
    a = a * (0.55 + 0.45 * cav)[..., None] * (1 + 0.05 * big)[..., None]
    a *= mean / lum(a).mean()
    smo = np.where(on, 0.22, 0.13) + 0.03 * fine
    return dict(a=a, h=H, ao_radius=0.035, smooth=sat(smo), on=on)


GRAVEL = [(0.004, 0.009, 5200, 0.5), (0.008, 0.016, 1500, 0.6), (0.014, 0.024, 210, 0.7), (0.022, 0.036, 16, 0.75)]


@tset("gravel_road", "road_gravel", "world", 2.0, smoothness=1.0, notes="Crushed limestone with red clay fines, compacted.")
def gravel(h, w, metres):
    return road_gravel(h, w, metres, "gr", GRAVEL, clay=0.34, loose=0.72)


@tset("gravel_road_washboard", "road_gravel_washboard", "world", 2.0, smoothness=1.0, notes="Same road with 0.67 m corrugations across V. Travel is along V.")
def washboard(h, w, metres):
    return road_gravel(h, w, metres, "gw", GRAVEL, clay=0.36, wash=(3, 0.010), loose=0.95)


@tset("gravel_shoulder", "road_gravel_shoulder", "world", 2.0, smoothness=1.0, notes="Loose shoulder rock with asphalt crumbs and dead grass.")
def shoulder(h, w, metres):
    spec = [(0.004, 0.010, 4200, 0.4), (0.010, 0.022, 1700, 0.45), (0.018, 0.034, 300, 0.5), (0.030, 0.048, 26, 0.6)]
    d = road_gravel(h, w, metres, "gs", spec, clay=0.20, loose=1.25, mean=0.235, fines="#8f8371", red="#84664f")
    r = rng("gs-straw"); n = 420
    L = Layers(h, w, 5); c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); an = r.uniform(0, 2 * np.pi, n); ln = r.uniform(12, 60, n)
    dr = np.stack([np.cos(an), np.sin(an)], -1) * ln[:, None]
    p = np.stack([c, c + dr * 0.5 + r.normal(0, 5, (n, 2)), c + dr], 1)
    col = ramp(r.random(n), [(0, "#8f7c55"), (0.6, "#b6a274"), (1, "#6e6046")])
    strands(L, p, r.uniform(1.0, 2.2, n), np.repeat(r.uniform(0, 0.004, n)[:, None], 3, 1), col, profile=0.001)
    z, at, hit = L.done()
    m = blur(hit.astype(F), 0.5)
    d["a"] = mix(d["a"], np.where(hit[..., None], at[..., :3], d["a"]), m)
    d["h"] = d["h"] + m * 0.0016
    d.pop("on")
    return d


# ---------------------------------------------------------------- soils

def level(a, px=48, amount=0.9):
    """Takes the slow colour drift out of a photograph so its tile does not read as a repeating stain."""
    b = blur(a, px)
    return (a * (b.mean((0, 1)) / np.maximum(b, 1e-3)) ** amount).astype(F)


@tset("dirt_dry", "ground_dirt_dry", "world", 2.0, smoothness=1.0, notes="Bare silt loam: yards, field entrances, two-track.")
def dirt(h, w, metres):
    a = level(photo("coast_sand_01", w)); n = photo("coast_sand_01", w, "n"); hh = height_from_normal(n, *metres) * 0.55
    b = level(photo("rock_05", w)); g = lum(b) / lum(b).mean()
    mid = spectral(h, w, "dd", beta=1.5, lo=4, hi=60)
    a = retone(a, hexlin("#85715c"), spread=0.85, sat_mul=0.6)
    a = a * (0.72 + 0.28 * g)[..., None] * (1 + 0.06 * mid)[..., None]
    r = rng("dd-clod"); L = Layers(h, w, 1); k = 900
    pebbles(L, np.stack([r.uniform(0, w, k), r.uniform(0, h, k)], -1), 1.6 + 5 * r.random(k) ** 3, np.full(k, -0.6, F), "dd", flat=(0.4, 0.8))
    z, ids, hit = L.done(); z = np.where(hit, np.maximum(z, 0), 0) * metres[0] / w
    tone = r.lognormal(0.03, 0.16, k)[np.maximum(ids[..., 0], 0).astype(int)]
    a = np.where((hit & (z > 0.0004))[..., None], hexlin("#8f7c66") * tone[..., None], a).astype(F)
    a *= 0.185 / lum(a).mean()
    return dict(a=a, h=hh + z * 1.1 + 0.0010 * mid, ao_radius=0.03, smooth=sat(0.12 + 0.05 * norm01(-hh)))


def crack_plates(h, w, metres, cell, seed, warp_m=0.012, k2=0.42, hi=60):
    """Drying cracks: big plates first, then smaller ones that stop at the first set. Returns crack distance (m) of both, plate ids."""
    mx, my = metres
    wx = spectral(h, w, seed, "wx", beta=2.2, lo=3, hi=hi) * warp_m; wy = spectral(h, w, seed, "wy", beta=2.2, lo=3, hi=hi) * warp_m
    nx = max(3, int(round(mx / cell)))
    p1 = jitter_points(nx, max(4, int(round(nx * my / mx * 1.15 / 2) * 2)), seed, 1, jitter=0.42)
    d1, i1, v1 = worley(h, w, p1, mx, my, 2, wx, wy)
    nx2 = int(nx / k2)
    p2 = jitter_points(nx2, int(round(nx2 * my / mx * 1.15 / 2) * 2), seed, 2, jitter=0.45)
    d2, i2, _ = worley(h, w, p2, mx, my, 2, wx * 1.3, wy * 1.3)
    return d1[..., 1] - d1[..., 0], d2[..., 1] - d2[..., 0], i1[..., 0], i2[..., 0], v1, len(p1), len(p2)


@tset("clay_dry", "ground_clay_dry", "world", 2.0, smoothness=1.0, notes="Red clay, curled drying plates. Dahl Lane when dry.")
def clay_dry(h, w, metres):
    e1, e2, i1, i2, v, n1, n2 = crack_plates(h, w, metres, 0.155, "cd")
    r = rng("cd"); mid = spectral(h, w, "cd1", beta=1.6, lo=4, hi=50); fine = spectral(h, w, "cd2", beta=1.0, lo=50)
    w1 = 0.0048 * (1 + 0.45 * spectral(h, w, "cdw", beta=2, lo=3, hi=24)).clip(0.25, 2.2)
    c1 = smooth(w1 * 1.5, w1 * 0.35, e1)
    on2 = smooth(0.35, 0.75, r.random(n1)[i1].astype(F) + 0.25 * mid)
    c2 = smooth(0.0032, 0.0008, e2) * on2 * smooth(0.0, 0.010, e1)
    crack = np.maximum(c1, 0.75 * c2)
    tilt = r.normal(0, 0.03, (n1, 2)).astype(F)
    curl = 0.0052 * np.exp(-np.maximum(e1 - 0.003, 0) / 0.013) + 0.0016 * np.exp(-e2 / 0.007) * on2
    n = photo("sandstone_cracks", w, "n"); ph = height_from_normal(scale_normal(n, 0.5), *metres)
    H = curl + (tilt[i1] * v).sum(-1) + 0.0016 * mid + 0.0005 * fine + ph * 0.35
    H = H - c1 * 0.017 - c2 * 0.006
    a = retone(level(photo("rock_05", w)), hexlin("#a5795b"), spread=0.55, sat_mul=0.7)
    a = a * (r.lognormal(0, 0.055, n1)[i1] * r.lognormal(0, 0.035, n2)[i2])[..., None] * (1 + 0.05 * mid + 0.04 * fine)[..., None]
    a = mix(a, hexlin("#bd9676"), sat(curl / 0.0052) * 0.38)          # pale, dusted rims
    a = mix(a, a * np.array([0.30, 0.25, 0.22], F), crack * 0.9)
    a *= 0.215 / lum(a).mean()
    return dict(a=a, h=H, ao_radius=0.03, smooth=sat(0.17 + 0.04 * mid - 0.08 * crack))


@tset("clay_wet", "ground_clay_wet", "world", 2.0, smoothness=1.0, wetness=0.6, notes="Same clay slick with rain; water film in the low spots.")
def clay_wet(h, w, metres):
    mid = spectral(h, w, "cw1", beta=1.8, lo=6, hi=60); low = spectral(h, w, "cw0", beta=1.6, lo=4.5, hi=12); fine = spectral(h, w, "cw2", beta=1.2, lo=30)
    n = photo("coast_sand_01", w, "n"); ph = height_from_normal(n, *metres)
    e1, e2, i1, *_ = crack_plates(h, w, metres, 0.155, "cd")
    ghost = smooth(0.010, 0.0, e1)                                       # yesterday's cracks, swollen shut
    H = 0.0048 * low + 0.0013 * mid + 0.00030 * fine + ph * 0.30 - 0.0030 * blur(ghost, 1.5)
    film = smooth(0.0005, -0.0045, H)
    Hw = np.where(film > 0.5, blur(H, 3) * 0.35 - 0.002, H); Hw = H + (Hw - H) * film
    a = retone(level(photo("rock_05", w)), hexlin("#66493a"), spread=0.42, sat_mul=0.6) * (1 + 0.07 * mid)[..., None]
    a = mix(a, a * np.array([0.62, 0.56, 0.52], F), film * 0.75)
    a *= 0.072 / lum(a).mean()
    return dict(a=a, h=Hw, ao_radius=0.04, smooth=sat(0.60 + 0.30 * film + 0.05 * mid))


@tset("mud_ruts", "ground_mud_ruts", "world", 3.2, smoothness=1.0, wetness=0.8, notes="One vehicle wide: U spans 3.2 m with ruts 1.62 m apart, travel along V.")
def mud_ruts(h, w, metres):
    y, x = grid(h, w); xm = (x + 0.5) / w * 3.2; ym = (y + 0.5) / h * 3.2
    low = spectral(h, w, "mr0", beta=2.4, lo=2, hi=10); mid = spectral(h, w, "mr1", beta=2.0, lo=6, hi=70); fine = spectral(h, w, "mr2", beta=1.1, lo=40)
    wob = 0.030 * np.sin(2 * np.pi * ym / 3.2 + 0.4) + 0.012 * np.sin(4 * np.pi * ym / 3.2 + 2) + 0.010 * blur(mid, 18)
    n = photo("coast_sand_01", w, "n"); H = 0.008 * low + 0.0022 * mid + 0.0006 * fine + height_from_normal(n, 2.0, 2.0) * 0.75
    pool = np.zeros((h, w), F); lug = np.zeros((h, w), F)
    for cx, ph in ((0.79, 0.0), (2.41, 0.37)):
        for dx, dep, k in ((0.0, 0.062, 1.0), (0.085, 0.030, 0.75)):       # a second, shallower pass beside the first
            u = xm - (cx + dx + wob * k)
            half = 0.112
            bed = smooth(half + 0.030, half - 0.022, np.abs(u))
            berm = np.exp(-((np.abs(u) - half - 0.045) / 0.030) ** 2) * (0.8 + 0.35 * mid)
            H = H - dep * bed * (1 + 0.10 * low) + berm * dep * 0.48
            # all-terrain lugs: staggered blocks either side of a centre rib
            v = ym * 3.2 / 3.2 / 0.064 + ph + np.where(u > 0, 0.5, 0.0) + np.abs(u) / half * 1.15 + 0.22 * mid
            t = np.abs(v - np.floor(v) - 0.5) * 2
            tr = smooth(0.45, 0.72, t) * smooth(half * 1.0, half * 0.86, np.abs(u)) * smooth(0.004, 0.014, np.abs(u))
            tr = tr * smooth(-1.6, 0.4, mid + 0.6 * low) * (0.9 if dx == 0 else 0.5)
            lug = np.maximum(lug, tr * bed)
            H = H + tr * bed * 0.013
            if dx == 0:
                pool = np.maximum(pool, bed * smooth(0.15, 1.1, -low - 0.25 * mid))
    pool = pool * smooth(0.7, 0.2, lug)
    H = H * (1 - pool) + (blur(H, 14) - 0.006) * pool
    a = retone(level(photo("rock_05", w)), hexlin("#74584a"), spread=0.45, sat_mul=0.6) * (1 + 0.06 * mid + 0.04 * fine)[..., None]
    dry = smooth(-0.012, 0.030, H)
    a = mix(a * np.array([0.66, 0.62, 0.60], F), a * 1.28, dry)
    a = mix(a, a * np.array([0.55, 0.50, 0.47], F), pool)
    a *= 0.098 / lum(a).mean()
    return dict(a=a, h=H, bump=0.85, ao_radius=0.07, smooth=sat(0.62 - 0.32 * dry + 0.36 * pool + 0.05 * mid))


# ---------------------------------------------------------------- vegetation litter

SS = 2


def sheet(h, w):
    return Layers(h * SS, w * SS, 5)


def draw(L, p, width, z, colour, **kw):
    strands(L, np.asarray(p) * SS, np.asarray(width) * SS, z, colour, **kw)


def litter(h, w, n, seed, length, width, z, colours, L=None, bend=0.25, profile=0.0008, root_tip=0.10, flat=0.0, xy=None):
    """Scatters n bent strands. length and width in pixels (min, max), z (min, max) metres, colours = ramp stops."""
    r = rng("litter", seed)
    c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1) if xy is None else xy
    a = r.uniform(0, 2 * np.pi, n); ln = r.uniform(*length, n)
    d = np.stack([np.cos(a), np.sin(a)], -1); s = np.stack([-d[:, 1], d[:, 0]], -1)
    p1 = c + s * (r.normal(0, bend, n) * ln)[:, None]
    zz = np.sort(r.uniform(*z, (n, 3)), 1)
    if flat:
        zz = zz.mean(1, keepdims=True) + (zz - zz.mean(1, keepdims=True)) * (1 - flat)
    col = ramp(r.random(n), colours) * r.lognormal(0, 0.12, n)[:, None]
    tip = col * r.lognormal(0, root_tip, n)[:, None]
    L = L or sheet(h, w)
    draw(L, np.stack([c - d * ln[:, None] * 0.5, p1, c + d * ln[:, None] * 0.5], 1), r.uniform(*width, n), zz, np.stack([col, tip], 1), profile=profile, taper=(1.0, 0.8))
    return L


def compose(base, H, L, seed):
    """Lays resolved strands over a ground colour and height, then filters down. Returns colour, height, coverage."""
    z, at, hit = L.done(-1.0)
    up = lambda x: np.repeat(np.repeat(x, SS, 0), SS, 1)
    Hu = up(H); m = hit & (z > Hu)
    shadow = blur(np.where(m, np.maximum(z - Hu, 0), 0), 3 * SS)            # litter settles dirt around itself; also a hint of contact
    a = np.where(m[..., None], at[..., :3], up(base) * (1 / (1 + 45 * shadow))[..., None])
    return shrink(a, SS), shrink(np.where(m, z, Hu), SS), shrink(m.astype(F), SS)


def soil(h, w, metres, seed, crumb=(0.004, 0.013), colour="#6d5641", mean=0.13, wet=0.0):
    """Tilled silt loam: aggregates of several sizes over a photographed grain."""
    ppm = w / metres[0]; r = rng("soil", seed)
    mid = spectral(h, w, seed, "s1", beta=1.6, lo=5, hi=60); fine = spectral(h, w, seed, "s2", beta=0.8, lo=70)
    L = Layers(h, w, 1); base = 0
    area = metres[0] * metres[1]; tones = []
    for (d0, d1, cnt) in ((crumb[0], crumb[0] * 2.2, 9000), (crumb[0] * 2, crumb[1] * 1.3, 1500), (crumb[1], crumb[1] * 2.6, 120)):
        k = int(cnt * area); rad = (d0 + (d1 - d0) * r.random(k) ** 1.6) * 0.5 * ppm
        S = Layers(h, w, 1)
        pebbles(S, np.stack([r.uniform(0, w, k), r.uniform(0, h, k)], -1), np.maximum(rad, 0.8), -rad * r.uniform(0.0, 0.6, k), seed, base, flat=(0.55, 0.95), aspect=(0.6, 1))
        z, ids, hit = S.done(-1e9); b = np.flatnonzero(hit & (z > L.z.reshape(h, w)))
        L.z[b] = z.ravel()[b]; L.a[b, 0] = ids.reshape(-1)[b] + base; base += k; tones.append(r.lognormal(0, 0.13, k))
    tones = np.concatenate(tones); z, ids, hit = L.done(0.0); z = np.maximum(z, -1.0) / ppm
    H = z + 0.0022 * mid + 0.0005 * fine
    g = lum(level(photo("rock_05", w))); g = g / g.mean()
    a = hexlin(colour) * (np.where(hit, tones[np.maximum(ids[..., 0], 0).astype(int)], 0.8) * (0.7 + 0.3 * g) * (1 + 0.06 * mid + 0.06 * fine))[..., None]
    a = a * (0.62 + 0.38 * norm01(H - blur(H, 7)))[..., None]
    return (a * mean / lum(a).mean()).astype(F), H.astype(F)


STRAW = [(0, "#8d7552"), (0.45, "#b89d70"), (0.8, "#cdb68c"), (1, "#75634a")]
DEAD = [(0, "#6f5f4a"), (0.35, "#977f5c"), (0.7, "#b0966c"), (0.88, "#8a6248"), (1, "#5a4e40")]
GREEN = [(0, "#4c5830"), (0.4, "#636d3c"), (0.75, "#80814e"), (1, "#434c2d")]


@tset("prairie_grass_ground", "ground_prairie_grass", "world", 1.6, smoothness=1.0, notes="Thatch, last year's stems and new growth, seen from above. Under and between grass clumps.")
def prairie(h, w, metres):
    r = rng("pg"); ppm = w / metres[0]
    th = photo("forrest_ground_03", 2048)[:1024, 512:1536]; hw = 128                     # a needle mat stands in for thatch; crop, then cross-fade its edges
    f = np.minimum(1, np.minimum(np.arange(1024), np.arange(1024)[::-1]) / hw).astype(F); f = f * f * (3 - 2 * f)
    m = np.minimum(f[:, None], f[None]); th = mix(np.roll(th, (512, 512), (0, 1)), th, m)
    a = retone(level(th, 40), hexlin("#77664c"), spread=1.05, sat_mul=0.6); g = lum(a)
    H = 0.004 * norm01(g) + 0.002 * spectral(h, w, "pgh", beta=2, lo=4, hi=40)
    clump = 0.55 * spectral(h, w, "pgc", beta=1.0, lo=6, hi=20)
    L = litter(h, w, 5200, "pg1", (0.03 * ppm, 0.11 * ppm), (0.7, 1.5), (0.006, 0.014), DEAD, profile=0.0006)
    # blades radiate from crowns, so the mat has a grain that changes every hand's breadth
    nc = 420; cr = np.stack([r.uniform(0, w, nc), r.uniform(0, h, nc)], -1)
    dens = sat(0.5 + 0.5 * clump[cr[:, 1].astype(int) % h, cr[:, 0].astype(int) % w]) + 0.2
    lean = r.uniform(0, 2 * np.pi, nc); hue = r.normal(0, 0.18, nc)
    for pal, per, z0, z1, wd in ((DEAD, 30, 0.010, 0.030, (0.6, 1.3)), (GREEN, 34, 0.014, 0.040, (0.8, 1.7)), (DEAD, 7, 0.030, 0.050, (0.5, 1.1))):
        cnt = r.poisson(per * dens); k = int(cnt.sum()); who = np.repeat(np.arange(nc), cnt)
        an = np.where(r.random(k) < 0.5, lean[who] + r.normal(0, 0.6, k), r.uniform(0, 2 * np.pi, k)); ln = r.uniform(0.04, 0.17, k) * ppm
        p0 = cr[who] + r.normal(0, 0.014 * ppm, (k, 2)); d = np.stack([np.cos(an), np.sin(an)], -1)
        s = np.stack([-d[:, 1], d[:, 0]], -1); p1 = p0 + d * ln[:, None] * 0.55 + s * (r.normal(0, 0.12, k) * ln)[:, None]; p2 = p0 + d * ln[:, None] + s * (r.normal(0, 0.30, k) * ln)[:, None]
        t = r.uniform(z0, z1, k); zz = np.stack([t * 0.35, t, t * r.uniform(0.35, 0.9, k)], -1)
        c = ramp(sat(r.random(k) + hue[who]), pal) * (r.lognormal(0, 0.14, k) * r.lognormal(0, 0.12, nc)[who])[:, None]
        tip = mix(c, hexlin("#a4905f"), r.random(k) * 0.7)
        draw(L, np.stack([p0, p1, p2], 1), r.uniform(*wd, k), zz, np.stack([c * 0.8, tip], 1), profile=0.0006, taper=(1.0, 0.3))
    a, H, m = compose(a, H, L, "pg")
    n = normal_from_height(blur(H, 0.8), *metres, 0.20)
    depth = norm01(blur(H, 1.6), 2, 98)
    a = a * (0.45 + 0.55 * depth ** 0.7)[..., None]
    a *= 0.130 / lum(a).mean()
    return dict(a=a, n=n, height=depth, ao=sat(0.40 + 0.60 * depth ** 0.7), smooth=sat(0.14 + 0.12 * m * depth))


def drill_rows(h, w, metres, spacing, seed, per_m, wob=0.012):
    """Crown positions of a drilled crop, rows along V."""
    r = rng("rows", seed); rows = int(round(metres[0] / spacing)); out = []
    for i in range(rows):
        k = int(per_m * metres[1]); y = (np.arange(k) + r.uniform(-0.45, 0.45, k)) / k
        x = (i + 0.5) / rows + r.normal(0, wob, k) / metres[0]
        out.append(np.stack([x, y], -1)[r.random(k) > 0.06])
    p = np.concatenate(out)
    return p * (w, h), r


@tset("wheat_soil", "ground_wheat_soil", "world", 1.524, smoothness=1.0, notes="Loam between drilled rows: 8 rows at 0.1905 m, rows along V. Under standing wheat and where wind has scoured it.")
def wheat_soil(h, w, metres):
    a, H = soil(h, w, metres, "ws", colour="#6e5b48", mean=0.115)
    ppm = w / metres[0]; _, x = grid(h, w); u = (x + 0.5) / w * 8
    H = H + 0.0055 * np.cos((u - 0.5) * 2 * np.pi)
    p, r = drill_rows(h, w, metres, 0.1905, "ws", 26)
    L = litter(h, w, 620, "ws1", (0.02 * ppm, 0.12 * ppm), (1.0, 2.0), (0.006, 0.013), STRAW, profile=0.0011, bend=0.10)
    litter(h, w, 3000, "ws2", (0.004 * ppm, 0.018 * ppm), (0.8, 1.6), (0.003, 0.010), STRAW, L=L, profile=0.0006, bend=0.12)
    k = len(p); who = np.repeat(np.arange(k), 6); m = len(who); an = r.uniform(0, 2 * np.pi, m); ln = r.uniform(0.006, 0.040, m) * ppm
    d = np.stack([np.cos(an), np.sin(an)], -1); p0 = p[who] + r.normal(0, 0.005 * ppm, (m, 2)); t = r.uniform(0.010, 0.026, m)
    c = ramp(r.random(m), [(0, "#a48c62"), (0.6, "#bfa679"), (1, "#7d7350")])
    draw(L, np.stack([p0, p0 + d * ln[:, None] * 0.5, p0 + d * ln[:, None]], 1), r.uniform(1.3, 2.6, m), np.stack([t, t, t * 0.6], -1), np.stack([c * 1.02, c * 0.82], 1), profile=0.0010, taper=(1.0, 0.5))
    a, H, m = compose(a, H, L, "ws")
    return dict(a=a, n=normal_from_height(blur(H, 0.6), *metres, 0.55), ao=occlusion(H, *metres, 0.03) ** 0.8, height=norm01(H), smooth=sat(0.12 + 0.13 * m))


@tset("stubble", "ground_stubble", "world", 1.524, smoothness=1.0, notes="Cut wheat: chaff and straw over loam, stub rows 0.1905 m apart along V.")
def stubble(h, w, metres):
    a, H = soil(h, w, metres, "st", colour="#6e5b48", mean=0.115)
    ppm = w / metres[0]
    p, r = drill_rows(h, w, metres, 0.1905, "st", 34)
    L = litter(h, w, 9000, "st0", (0.004 * ppm, 0.026 * ppm), (0.8, 1.7), (0.002, 0.009), STRAW, profile=0.0006, bend=0.15)
    litter(h, w, 2300, "st1", (0.04 * ppm, 0.22 * ppm), (1.1, 2.3), (0.005, 0.022), STRAW, L=L, profile=0.0011, bend=0.05, flat=0.5)
    k = len(p); who = np.repeat(np.arange(k), 8); m = len(who); an = r.uniform(0, 2 * np.pi, m); ln = r.uniform(0.003, 0.036, m) * ppm
    d = np.stack([np.cos(an), np.sin(an)], -1); p0 = p[who] + r.normal(0, 0.009 * ppm, (m, 2)); t = r.uniform(0.018, 0.034, m)
    c = ramp(r.random(m), [(0, "#b69c6e"), (0.6, "#d0b98d"), (1, "#957f58")])
    draw(L, np.stack([p0, p0 + d * ln[:, None] * 0.5, p0 + d * ln[:, None]], 1), r.uniform(1.6, 2.8, m), np.stack([t * 0.4, t * 0.7, t], -1), np.stack([c * 0.62, c * 1.05], 1), profile=0.0012, taper=(1.0, 1.0))
    a, H, mm = compose(a, H, L, "st")
    depth = norm01(blur(H, 1.6), 2, 98); a = a * (0.58 + 0.42 * depth ** 0.7)[..., None]
    a *= 0.215 / lum(a).mean()
    return dict(a=a, n=normal_from_height(blur(H, 0.7), *metres, 0.34), height=depth, ao=sat(0.45 + 0.55 * depth ** 0.7), smooth=sat(0.13 + 0.15 * mm))


# ---------------------------------------------------------------- river

@tset("river_mud", "ground_river_mud", "world", 2.0, smoothness=1.0, wetness=0.7, notes="Silt bank with current ripples across V, damp in the troughs.")
def river_mud(h, w, metres):
    y, x = grid(h, w); v = (y + 0.5) / h
    low = spectral(h, w, "rm0", beta=1.8, lo=4, hi=12); mid = spectral(h, w, "rm1", beta=1.8, lo=8, hi=70); fine = spectral(h, w, "rm2", beta=1.0, lo=50)
    ph = 2 * np.pi * 21 * v + 2.6 * spectral(h, w, "rmp", beta=2.4, lo=2.5, hi=9, ax=0.8) + 0.9 * spectral(h, w, "rmq", beta=2, lo=9, hi=30)
    s = np.sin(ph); rip = 0.62 * s + 0.22 * np.sin(2 * ph + 1.1)                    # sharp crest, long back
    rip = rip * (0.75 + 0.25 * sat(0.5 + 0.5 * low))
    e1, *_ = crack_plates(h, w, metres, 0.075, "rmc", warp_m=0.008)
    ck = smooth(0.0028, 0.0006, e1) * smooth(0.25, 0.8, rip + 0.25 * low) * 0.8
    H = 0.0046 * rip + 0.0022 * low + 0.0008 * mid + 0.00020 * fine - ck * 0.005
    wet = smooth(0.25, -0.75, rip + 0.25 * low + 0.12 * mid)
    g = lum(level(photo("rock_05", w))); g = g / g.mean()
    a = hexlin("#7f6f5e") * ((1 + 0.05 * mid + 0.04 * fine) * (0.8 + 0.2 * g))[..., None]
    a = mix(a, a * np.array([0.60, 0.57, 0.54], F), wet)
    r = rng("rm"); k = 260; L = Layers(h, w, 1)
    pebbles(L, np.stack([r.uniform(0, w, k), r.uniform(0, h, k)], -1), 1.2 + 6 * r.random(k) ** 3, np.full(k, -0.6, F), "rm")
    z, ids, hit = L.done(); z = np.maximum(np.where(hit, z, 0), 0) * metres[0] / w
    a = np.where((z > 0.0006)[..., None], hexlin("#867a6c") * r.lognormal(-0.15, 0.25, k)[np.maximum(ids[..., 0], 0).astype(int)][..., None], a).astype(F)
    S = litter(h, w, 260, "rm-chaff", (4, 40), (0.7, 1.5), (0.004, 0.010), DEAD, profile=0.0006, bend=0.10)
    a, H, m = compose(a, H + z, S, "rm")
    a = a * (1 - 0.6 * ck)[..., None]
    a *= 0.105 / lum(a).mean()
    return dict(a=a, h=H, ao_radius=0.03, smooth=sat(0.36 + 0.36 * wet + 0.02 * fine - 0.2 * m))


@tset("river_gravel", "ground_river_gravel", "world", 2.0, smoothness=1.0, wetness=0.5, notes="Rounded bar gravel: chert, limestone, quartzite.")
def river_gravel(h, w, metres):
    spec = [(0.006, 0.014, 3600, 0.4), (0.012, 0.030, 1100, 0.3), (0.026, 0.060, 170, 0.25), (0.055, 0.105, 13, 0.3)]
    z, idx, n = pack_stones(h, w, metres, spec, "rg", kind=pebbles)
    mid = spectral(h, w, "rg1", beta=1.6, lo=5, hi=60); fine = spectral(h, w, "rg2", beta=0.7, lo=60); big = spectral(h, w, "rg0", beta=2, lo=3, hi=12)
    r = rng("rg"); sand = 0.0018 * mid + 0.003 * big + 0.0008 * fine - 0.001
    H = np.maximum(np.where(idx >= 0, z, -1), sand); on = H > sand
    t = r.random(n); pal = ramp(r.random(n), [(0, "#6f665c"), (0.25, "#8f8577"), (0.5, "#a69a87"), (0.7, "#7f7061"), (0.85, "#94735f"), (1, "#5b5752")]) * r.lognormal(0, 0.20, n)[:, None]
    i = np.maximum(idx, 0)
    band = np.sin((spectral(h, w, "rgb", beta=2, lo=6, hi=40) * 2 + r.uniform(0, 6, n)[i]) * r.uniform(1, 5, n)[i]) * (r.random(n) < 0.3)[i]
    a = pal[i] * (1 + 0.07 * fine + 0.12 * band)[..., None]
    silt = sat(0.25 + 0.3 * mid + smooth(0.004, 0.0, H - sand) * 0.8)
    a = np.where(on[..., None], mix(a, hexlin("#8b7a64"), silt * 0.6), hexlin("#7f6e58") * (1 + 0.10 * fine + 0.05 * mid)[..., None]).astype(F)
    cav = norm01(H - blur(H, 8)); a = a * (0.45 + 0.55 * cav)[..., None]
    a *= 0.17 / lum(a).mean()
    return dict(a=a, h=H, ao_radius=0.05, smooth=sat(np.where(on, 0.38 + 0.04 * fine, 0.16)))


@tset("bridge_deck", "road_bridge_deck", "world", 2.0, smoothness=1.0, notes="1936 concrete deck: broom finish long gone, aggregate showing, salt and rust stains.")
def bridge_deck(h, w, metres):
    mx, my = metres
    q = quilt("concrete_floor_01", h, w, 4, "deck", px=1024, drift=26); p = quilt("plaster_grey_04", h, w, 3, "deck", px=1024, drift=90, maps="a")
    big = spectral(h, w, "bd1", beta=1.7, lo=3.5, hi=14); mid = spectral(h, w, "bd2", beta=1.4, lo=8, hi=100); fine = spectral(h, w, "bd3", beta=0.8, lo=60)
    tine = spectral(h, w, "bd4", beta=0.4, lo=60, hi=170, ax=14.0)            # what is left of the transverse broom marks
    skin = smooth(-0.35, 0.85, big + 0.45 * mid + 0.25 * tine)                 # laitance still on, aggregate elsewhere
    e, _, i1, *_ = crack_plates(h, w, metres, 0.9, "bdc", warp_m=0.02, k2=0.5, hi=16)
    ck = smooth(0.0022, 0.0006, e) * smooth(-0.2, 0.9, spectral(h, w, "bdk", beta=2, lo=2, hi=8))
    a1 = retone(q["a"], hexlin("#8c867d"), spread=0.60, sat_mul=0.45); a2 = retone(p["a"], hexlin("#a29c92"), spread=0.7, sat_mul=0.6) * (1 + 0.05 * tine + 0.04 * fine)[..., None]
    a = mix(a1, a2, skin * 0.8)
    a = mix(a, hexlin("#5f574d"), sat(0.20 * mid + 0.18 * big - 0.1))
    a = a * (1 - 0.62 * ck)[..., None]
    a *= 0.235 / lum(a).mean()
    H = height_from_normal(q["n"], 2, 2) * (1 - 0.7 * skin) + 0.0006 * skin + 0.00016 * tine * skin + 0.0009 * big - 0.004 * ck
    return dict(a=a, h=H, bump=1.0, ao_radius=0.02, smooth=sat(0.22 + 0.05 * skin + 0.03 * fine))
