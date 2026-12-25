"""Walls, roofs, floors, steel and the things that show when they break."""
import numpy as np
from ptex import *
from sets import tset
from ground import photo, quilt, level, crack_plates, pack_stones


# ---------------------------------------------------------------- shared shapes and wear

def courses(X, Y, w, metres, n, per, seed, bond=0.5, jitter=0.0, lone=None):
    """Splits a wall into n horizontal courses of pieces. X, Y are metre coordinates (Y down), possibly warped.
    per = pieces per course (regular, shifted by bond on odd courses) or (min, max) random butt joints.
    Returns course index, t (0 top .. 1 bottom), piece id, metres to the joint on the left and on the right."""
    mx, my = metres; r = rng("courses", *np.atleast_1d(seed))
    yy = (Y / my * n) % n; row = np.minimum(yy.astype(int), n - 1); t = (yy - row).astype(F)
    pid = np.zeros((n, w), int); left = np.zeros((n, w), F); right = np.zeros((n, w), F); base = 0; c = (np.arange(w) + 0.5) / w
    for i in range(n):
        if isinstance(per, tuple):
            k = int(r.integers(per[0], per[1] + 1)); j = np.sort((r.random() + (np.arange(k) + r.uniform(-0.28, 0.28, k)) / k) % 1)
        else:
            k = per; j = np.sort(((np.arange(k) + bond * (i % 2) + r.uniform(-jitter, jitter, k)) / k) % 1)
        q = np.searchsorted(j, c) - 1
        a = np.where(q < 0, j[-1] - 1, j[q]); b = np.where(q + 1 >= k, j[0] + 1, j[(q + 1) % k])
        pid[i] = base + q % k; left[i] = (c - a) * mx; right[i] = (b - c) * mx; base += k
    col = ((X / mx * w).astype(int)) % w
    return row, t, pid[row, col], left[row, col], right[row, col], base


def xy(h, w, metres, seed=None, amp=0.0, lo=20, hi=200):
    y, x = grid(h, w); X = (x + 0.5) / w * metres[0]; Y = (y + 0.5) / h * metres[1]
    if amp:
        X = X + amp * spectral(h, w, seed, "wx", beta=1.6, lo=lo, hi=hi); Y = Y + amp * spectral(h, w, seed, "wy", beta=1.6, lo=lo, hi=hi)
    return X, Y


def grain(key, X, Y, size, pid=None, seed="g", maps="a", px=None, turn=False, count=1):
    """Looks a photograph of wood up at metre coordinates; each piece starts somewhere else and may be mirrored. size = metres covered by the photograph along and across the grain."""
    r = rng("grain", key, seed); out = []
    if pid is None:
        ox = oy = 0.0; fx = fy = 1.0
    else:
        ox = r.random(count)[pid]; oy = r.random(count)[pid]; fx = np.where(r.random(count) < 0.5, -1, 1)[pid]; fy = np.where(r.random(count) < 0.5, -1, 1)[pid]
    a, b = (Y, X) if turn else (X, Y)
    for m in maps:
        im = photo(key, px, m); H, W = im.shape[:2]
        s = sample(im, (a / size[0] * fx + ox) * W, (b / size[1] * fy + oy) * H)
        if m == "n":
            nx, ny = s[..., 0] * fx, s[..., 1] * fy
            s = np.stack([-ny, nx, s[..., 2]], -1) if turn else np.stack([nx, ny, s[..., 2]], -1)
            s = s / np.linalg.norm(s, axis=-1, keepdims=True)
        out.append(s.astype(F))
    return out if len(out) > 1 else out[0]


def rust(h, w, seed, scale=1.0):
    """Iron oxide: brown scale, lighter bloom where it is fresh. Returns colour and a pitted height field in 0..1."""
    lo = spectral(h, w, seed, "r0", beta=1.9, lo=5 * scale, hi=60 * scale); mid = spectral(h, w, seed, "r1", beta=1.5, lo=20 * scale, hi=200 * scale); fine = spectral(h, w, seed, "r2", beta=0.7, lo=110)
    t = 0.10 + 0.80 * u01(0.75 * lo + 0.50 * mid + 0.22 * fine)
    c = ramp(t, [(0, "#3a2620"), (0.3, "#533326"), (0.55, "#69422e"), (0.8, "#7f5338"), (1, "#966a48")])
    return c * (1 + 0.05 * fine)[..., None], u01(0.5 * lo + 0.7 * mid + 0.4 * fine)


def flaked(h, w, metres, cell, aspect, seed, field, cover, own=0.45, wander=0.22):
    """Brittle paint. The film is crazed into cells about `cell` metres high and `aspect` times as long; cells let go where `field` is high until
    `cover` of them are gone. Returns bare mask (anti-aliased), distance to the edge of the bare patch in metres (inf inside sound paint far away) and distance to the nearest craze line."""
    mx, my = metres; nx = max(3, int(mx / (cell * aspect))); ny = max(4, int(round(my / (cell * 0.87) / 2) * 2)); p = jitter_points(nx, ny, seed, "flk", jitter=0.46)
    lo = min(max(4, nx / 2), 60); hi = min(nx * 5, 170)
    wx = wander * cell * spectral(h, w, seed, "fx", beta=1.9, lo=lo, hi=hi); wy = wander * cell * spectral(h, w, seed, "fy", beta=1.9, lo=lo, hi=hi)
    d, i, _ = worley(h, w, p, mx / aspect, my, 3, wx, wy); c = field[(p[:, 1] * h).astype(int) % h, (p[:, 0] * w).astype(int) % w] + rng(seed, "own").normal(0, own, len(p))
    gone = c > np.quantile(c, 1 - cover); g0 = gone[i[..., 0]]; e1 = (d[..., 1] - d[..., 0]) * 0.5; e2 = (d[..., 2] - d[..., 0]) * 0.5
    edge = np.where(gone[i[..., 1]] != g0, e1, np.where(gone[i[..., 2]] != g0, e2, 1e3)).astype(F); px = my / h
    return sat(np.where(g0, 0.5 + edge / px * 0.5, 0.5 - edge / px * 0.5)), edge, e1


def heads(h, w, metres, pts, radius, height, ring=1.0):
    """Domes (rivets, screws, nail heads) at metre positions. Returns height field and a soft footprint mask."""
    H = np.zeros((h, w), F); M = np.zeros((h, w), F); ppx, ppy = w / metres[0], h / metres[1]; s = int(np.ceil(radius * max(ppx, ppy) * 1.6)) + 1
    gy, gx = np.meshgrid(np.arange(-s, s + 1), np.arange(-s, s + 1), indexing="ij")
    for x, y in pts:
        cx, cy = x * ppx, y * ppy; ix, iy = int(np.floor(cx)), int(np.floor(cy))
        d = np.hypot((gx + ix + 0.5 - cx) / ppx, (gy + iy + 0.5 - cy) / ppy) / radius
        a = ((iy + gy) % h, (ix + gx) % w)
        H[a] = np.maximum(H[a], height * np.sqrt(np.maximum(1 - (d * 0.92) ** 2, 0)) * (d < 1.05)); M[a] = np.maximum(M[a], smooth(1.35, 0.8, d))
    return H, M


def grime(a, amount, colour="#5b5144"):
    return mix(a, a * hexlin(colour) / hexlin(colour).max() * 0.75, sat(amount))


# ---------------------------------------------------------------- concrete and masonry

@tset("concrete_aged", "bld_concrete_aged", "buildings", 2.0, smoothness=1.0, notes="Board-formed wall: form lines, tie holes, bug holes, runs. V up.")
def concrete_aged(h, w, metres):
    mx, my = metres; X, Y = xy(h, w, metres)
    q = quilt("plaster_grey_04", h, w, 3, "ca", px=1024, drift=120, maps="an")
    big = spectral(h, w, "ca1", beta=2.0, lo=2.5, hi=14); mid = spectral(h, w, "ca2", beta=1.5, lo=8, hi=120); fine = spectral(h, w, "ca3", beta=0.7, lo=80)
    row, t, pid, l, rr, n = courses(X, Y, w, metres, 5, (1, 2), "ca")         # 0.4 m form panels
    r = rng("ca"); edge = np.minimum(np.minimum(t, 1 - t) * my / 5, np.minimum(l, rr))
    fin = np.exp(-(edge / 0.0028) ** 2) * smooth(-1.4, 0.6, mid + big)
    step = r.normal(0, 0.0011, n)[pid]
    # bug holes and tie holes
    p = r.random((420, 2)) * metres; d, i, _ = worley(h, w, p / metres, mx, my, 1); rad = (0.0012 + 0.0042 * r.random(420) ** 3)[i[..., 0]]
    pit = smooth(1.0, 0.55, d[..., 0] / rad)
    ties = [((k + 0.5) * mx / 4, (j * 2 + 0.98) * my / 5) for k in range(4) for j in range(2)] + [((k + 0.5) * mx / 4, my * 4.96 / 5) for k in range(4)]
    dt, _, _ = worley(h, w, np.array(ties) / metres, mx, my, 1); hole = smooth(0.013, 0.010, dt[..., 0]); lip = smooth(0.021, 0.013, dt[..., 0])
    src = sat(smooth(0.6, 1.9, spectral(h, w, "ca4", beta=1.6, lo=8, hi=90)) * np.exp(-(t * my / 5 / 0.03) ** 2) + hole * 0.6)
    run = blur(drips(src, 260 + 90 * big, 0.5 * spectral(h, w, "ca5", beta=2, lo=4, hi=40)), 1.6, 5)
    e, e2, *_ = crack_plates(h, w, metres, 0.8, "cac", warp_m=0.012); ck = smooth(0.0016, 0.0004, e) * smooth(0.3, 1.2, spectral(h, w, "cak", beta=2, lo=2, hi=7))
    a = retone(q["a"], hexlin("#a39d93"), spread=0.85, sat_mul=0.7) * (r.lognormal(0, 0.045, n)[pid] * (1 + 0.05 * big + 0.035 * mid + 0.03 * fine))[..., None]
    a = mix(a, a * np.array([0.60, 0.585, 0.56], F), run * 0.62)
    a = mix(a, hexlin("#c9c3b7"), sat(blur(drips(src * (mid > 0.8), 120), 1.2, 3)) * 0.35)      # lime weeping from cracks
    a = a * (1 - 0.72 * pit - 0.30 * fin * (mid < 0.4) - 0.68 * ck)[..., None] * (1 - 0.75 * hole)[..., None]
    a *= 0.29 / lum(a).mean()
    H = step + 0.0016 * fin + height_from_normal(q["n"], 2, 2) * 0.55 + 0.0006 * mid + 0.00016 * fine - 0.0026 * pit - 0.02 * hole - 0.0015 * lip - 0.003 * ck
    return dict(a=a, h=H, ao_radius=0.02, smooth=sat(0.22 + 0.04 * fine - 0.05 * run))


@tset("concrete_silo", "bld_concrete_silo", "buildings", 3.6576, smoothness=1.0, notes="Slip-form shaft: lift rings every 0.15 m, jack-rod runs, patched voids. Multiply with bld_silo_stain over the full height.")
def concrete_silo(h, w, metres):
    mx, my = metres; X, Y = xy(h, w, metres); yy = np.arange(h); r = rng("cs")
    q = quilt("plaster_grey_04", h, w, 4, "cs", px=820, drift=90, maps="an")
    big = spectral(h, w, "cs1", beta=2.0, lo=2, hi=12); mid = spectral(h, w, "cs2", beta=1.5, lo=8, hi=130); fine = spectral(h, w, "cs3", beta=0.7, lo=90)
    drag = spectral(h, w, "cs4", beta=1.2, lo=18, hi=300, ay=16.0)               # the steel form drags vertical scars
    Yw = Y + 0.010 * spectral(h, w, "cs5", beta=2.4, lo=1.5, hi=10)
    k = 24; lift = (Yw / my * k) % k; li = np.minimum(lift.astype(int), k - 1); lt = lift - li
    ring = np.exp(-(np.minimum(lt, 1 - lt) * my / k / 0.007) ** 2) * (0.35 + 0.65 * r.random(k)[li]) * smooth(-1.6, 0.8, mid + big)
    tone = r.normal(0, 0.055, k)[li]
    f = ((X / mx * 3) % 1); joint = np.exp(-(np.minimum(f, 1 - f) * mx / 3 / 0.006) ** 2) * smooth(-0.8, 0.8, drag)
    src = sat(ring * smooth(0.6, 1.6, spectral(h, w, "cs6", beta=1.5, lo=10, hi=120)) + joint * smooth(1.0, 2.0, mid) * 0.7)
    run = blur(drips(src, 300, 0.35 * spectral(h, w, "cs7", beta=2, lo=4, hi=40)), 1.4, 6)
    a = retone(q["a"], hexlin("#aaa69c"), spread=0.7, sat_mul=0.6) * (1 + tone + 0.05 * big + 0.05 * drag + 0.025 * mid + 0.025 * fine)[..., None]
    a = mix(a, a * np.array([0.62, 0.60, 0.575], F), run * 0.55 + ring * 0.24)
    pr = r.random((9, 2)); d, i, _ = worley(h, w, pr, mx, my, 1, 0.02 * mid, 0.02 * big); patch = smooth(0.12, 0.10, d[..., 0] / (0.5 + r.random(9))[i[..., 0]])
    a = mix(a, hexlin("#b9b5aa") * (1 + 0.04 * mid)[..., None], patch * 0.45)
    a *= 0.31 / lum(a).mean()
    H = 0.0022 * ring + 0.0012 * tone * 10 + 0.0007 * drag + 0.0016 * joint + height_from_normal(q["n"], 2, 2) * 0.5 + 0.0005 * mid + 0.0002 * fine + 0.001 * patch
    return dict(a=a, h=H, ao_radius=0.03, smooth=sat(0.22 + 0.03 * fine + 0.03 * tone * 10))


@tset("brick_veneer", "bld_brick_veneer", "buildings", 1.6256, smoothness=1.0, notes="Modular brick, 8 x 24 courses, running bond, raked joints.")
def brick(h, w, metres):
    X, Y = xy(h, w, metres, "br", 0.0009, 14, 160); my = metres[1]
    row, t, pid, l, rr, n = courses(X, Y, w, metres, 24, 8, "br", jitter=0.012); r = rng("br")
    ch = my / 24; e = np.minimum(np.minimum(t, 1 - t) * ch, np.minimum(l, rr)) - 0.0050
    mid = spectral(h, w, "br1", beta=1.5, lo=8, hi=120); fine = spectral(h, w, "br2", beta=0.7, lo=90); big = spectral(h, w, "br0", beta=2, lo=1.5, hi=9)
    chip = smooth(1.2, 2.4, spectral(h, w, "br3", beta=1.2, lo=30, hi=200)) * smooth(0.012, 0.0, e)
    face = smooth(-0.0004, 0.0026, e - 0.004 * chip)
    q = quilt("rock_05", h, w, 4, "br", px=1024, drift=40, maps="an"); g = lum(q["a"]); g = g / g.mean()
    fam = r.random(n)
    col = np.select([(fam < 0.60)[:, None], (fam < 0.80)[:, None], (fam < 0.92)[:, None]], [hexlin("#7e5145"), hexlin("#73483e"), hexlin("#8b6553")], hexlin("#5e4440")).astype(F) * r.lognormal(0, 0.09, n)[:, None]
    flash = np.exp(-np.minimum(l, rr) / 0.022) * (r.random(n) < 0.4)[pid] * 0.5       # kiln-darkened ends
    b = col[pid] * ((0.60 + 0.40 * g) * (1 + 0.07 * mid + 0.09 * fine) * (1 - 0.45 * flash))[..., None]
    wire = spectral(h, w, "br4", beta=0.8, lo=60, hi=300, ay=9.0)
    m = hexlin("#a39a8b") * ((0.75 + 0.25 * g) * (1 + 0.10 * fine + 0.05 * mid))[..., None]
    a = mix(m, b, face)
    bloom = smooth(0.6, 2.2, big + 0.5 * mid) * (0.5 + 0.5 * (1 - face))
    a = mix(a, hexlin("#c3bbb0"), bloom * 0.30)
    soot = sat(0.12 + 0.12 * mid) * (1 - t) * face; a = a * (1 - 0.35 * soot)[..., None]
    a *= 0.155 / lum(a).mean()
    H = face * (0.0036 + r.normal(0, 0.0006, n)[pid]) + face * (0.00035 * wire + 0.0005 * mid + 0.00025 * fine) + (1 - face) * (0.0007 * fine + 0.0006 * mid) + height_from_normal(q["n"], 1.6, 1.6) * 0.30 * face
    return dict(a=a, h=H, bump=0.9, ao_radius=0.016, smooth=sat(0.20 + 0.06 * face + 0.03 * fine))


@tset("cinder_block", "bld_cinder_block", "buildings", 1.6256, smoothness=1.0, notes="Concrete masonry, 4 x 8 courses, tooled joints, damp at the bed joints.")
def cinder(h, w, metres):
    X, Y = xy(h, w, metres, "cb", 0.0008, 10, 120); my = metres[1]
    row, t, pid, l, rr, n = courses(X, Y, w, metres, 8, 4, "cb", jitter=0.004); r = rng("cb"); ch = my / 8
    e = np.minimum(np.minimum(t, 1 - t) * ch, np.minimum(l, rr)) - 0.0048; face = smooth(-0.0006, 0.0030, e)
    q = quilt("concrete_floor_01", h, w, 4, "cb", px=512, drift=20)
    big = spectral(h, w, "cb0", beta=2, lo=2, hi=10); mid = spectral(h, w, "cb1", beta=1.5, lo=8, hi=100); fine = spectral(h, w, "cb2", beta=0.6, lo=110)
    pits = smooth(1.0, 2.6, spectral(h, w, "cb3", beta=0.9, lo=60, hi=330)) * face
    a = retone(q["a"], hexlin("#918d86"), spread=0.36, sat_mul=0.3) * (r.lognormal(0, 0.055, n)[pid] * (1 + 0.04 * mid + 0.06 * fine))[..., None]
    a = mix(hexlin("#a09b92") * (1 + 0.04 * mid + 0.05 * fine)[..., None], a, face)
    damp = smooth(0.4, 1.8, big + 0.3 * mid); run = blur(drips((1 - face) * smooth(1.0, 2.0, mid), 120), 1.5, 4)
    a = grime(a * (1 - 0.38 * pits)[..., None], damp * 0.35 + run * 0.4)
    a *= 0.255 / lum(a).mean()
    H = face * (0.0026 + r.normal(0, 0.0006, n)[pid]) - 0.0013 * pits + 0.0004 * fine + 0.0005 * mid
    return dict(a=a, h=H, ao_radius=0.018, smooth=sat(0.15 + 0.02 * fine))


# ---------------------------------------------------------------- sheet metal

def corrugated(h, w, metres, seed, rusty, cover, paint=None, chalk=0.0):
    """67.5 mm corrugations along V, sheets ten corrugations wide, one end lap and three fastener rows per tile."""
    mx, my = metres; X, Y = xy(h, w, metres); r = rng(seed); nc = 40; ppm = w / mx
    big = spectral(h, w, seed, 0, beta=2.0, lo=1.5, hi=10); mid = spectral(h, w, seed, 1, beta=1.6, lo=6, hi=90); fine = spectral(h, w, seed, 2, beta=0.7, lo=90); run_n = spectral(h, w, seed, 3, beta=1.6, lo=5, hi=200, ay=9.0)
    dent = spectral(h, w, seed, 4, beta=2.8, lo=2, hi=12)
    c = X / mx * nc; wave = np.cos(2 * np.pi * c)                                    # crest at integer c
    sheet = np.floor(c / 10).astype(int) % 4; st = (c / 10) % 1 * 0.675              # metres from the sheet edge
    ylap = (0.0045 * r.normal(0, 1, 4))[sheet] + my * 0.5; below = Y - ylap                # upper sheet laps over the lower one
    tilt = r.normal(0, 0.10, 4)[sheet]
    H = 0.0085 * wave + 0.0010 * dent + 0.0009 * np.where(st < 0.03, 1, 0) * 0 + 0.0011 * (below < 0)
    lapv = np.exp(-(st / 0.0028) ** 2); H = H + 0.0010 * smooth(0.0, 0.003, st) * smooth(0.10, 0.0, st)
    laph = np.exp(-(np.where(below > 0, below, 9) / 0.010) ** 2)
    # screws sit on crests, every second crest at the end lap, every fourth elsewhere
    pts = []; miss = []
    for v, every in ((0.0225, 4), (0.36, 4), (0.4915, 2), (0.70, 4)):
        for k in range(0, nc, every):
            pts.append(((k + 0.0) * mx / nc + r.normal(0, 0.002), v * my + r.normal(0, 0.006))); miss.append(r.random() < 0.05)
    pts = np.array(pts); miss = np.array(miss)
    wash, wm = heads(h, w, metres, pts[~miss], 0.0095, 0.0016); hd, hm = heads(h, w, metres, pts[~miss], 0.0052, 0.0050); hole, om = heads(h, w, metres, pts[miss], 0.0045, 1.0)
    # rust starts at laps, screws and edges, then runs
    hot = np.zeros((h, w), F); ix = (pts[:, 0] * ppm).astype(int) % w; iy = (pts[:, 1] / my * h).astype(int) % h
    for dx in (-2, -1, 0, 1, 2):
        for dy in (0, 1, 2, 3):
            hot[(iy + dy) % h, (ix + dx) % w] = r.random(len(pts)) ** (1.6 - rusty)
    seed_lap = laph * smooth(0.6 - rusty, 1.5 - rusty, mid + 0.3 * run_n) + lapv * smooth(0.7 - rusty, 1.7 - rusty, mid + 0.4 * run_n) * 0.8
    src = np.maximum(hot, seed_lap); L = 90 + 170 * rusty
    streak = drips(src, L * (1 + 0.3 * big).clip(0.3, 2), 0.18 * spectral(h, w, seed, 5, beta=2, lo=4, hi=40))
    streak = blur(streak, 0.9, 3) * (0.75 + 0.25 * run_n).clip(0.1, 1.3)
    field = 0.75 * big + 0.55 * mid + 0.55 * run_n + 0.08 * fine - 0.18 * wave + streak * 1.4 + r.normal(0, 0.45 * rusty, 4)[sheet]
    q0, q1 = np.quantile(field[::4, ::4], (1 - cover, 1 - min(0.97, cover * 2.2 + 0.03))); body = smooth(q0 - 0.10, q0 + 0.30, field)       # through-rusted areas
    stain = sat(streak * 0.80 + 0.75 * smooth(q1, q0, field))
    rc, rh = rust(h, w, seed)
    d, i, _ = worley(h, w, jitter_points(150, 150, seed, "sp"), mx, my, 1); sp = r.normal(0, 1, 22500)[i[..., 0]].astype(F)
    zinc = hexlin("#a3a7a8") * (1 + 0.035 * sp + 0.05 * mid + 0.05 * run_n + tilt * 0.6)[..., None]
    white = smooth(-0.6, 2.4, 0.6 * spectral(h, w, seed, 6, beta=2.0, lo=2, hi=40) + 0.8 * run_n + 0.25 * fine)
    zinc = mix(zinc, hexlin("#bcbebb"), white * 0.40)
    metal = 0.88 - 0.30 * white; sm = 0.46 - 0.12 * white + 0.02 * sp
    a = zinc
    if paint is not None:
        q = spectral(h, w, seed, 7, beta=1.5, lo=10, hi=200, ay=2.5)
        off, edge, _ = flaked(h, w, metres, 0.011, 1.0, seed, 0.75 * big + 0.55 * mid + 0.6 * q + 0.55 * wave + 1.2 * streak, 0.055)          # crests let go first
        pc = hexlin(paint) * (1 + 0.025 * mid + 0.035 * run_n + 0.02 * fine + tilt * 0.35)[..., None]
        pc = mix(pc, hexlin("#8b8374"), sat(0.10 + 0.13 * run_n + 0.09 * big + 0.12 * (wave < -0.6)))
        a = mix(pc, zinc * 0.82, off); metal = metal * off * 0.8; sm = 0.26 - 0.06 * chalk + (sm - 0.26) * off * 0.6; H = H - 0.00035 * off
        body = body * np.maximum(off, 0.15); stain = sat(stain * 0.8 + 0.5 * off * (mid > 0.2))
    a = mix(a, a * hexlin("#a87a56") / 0.42, stain * 0.62)
    a = mix(a, rc, body); metal = metal * (1 - body) * (1 - 0.6 * stain); sm = sm * (1 - 0.68 * body) - 0.10 * stain * (1 - body)
    dirt = sat(0.18 + 0.20 * run_n + 0.10 * mid) * smooth(0.2, -0.9, wave)              # dust lies in the valleys
    a = mix(a, hexlin("#7d6d57"), dirt * 0.45); metal = metal * (1 - 0.5 * dirt); sm = sm * (1 - 0.35 * dirt)
    a = a * (1 - 0.45 * laph - 0.35 * lapv * (st < 0.004))[..., None]
    a = mix(a, hexlin("#3a3633"), wm * (1 - hm) * 0.65); a = mix(a, mix(hexlin("#8a8b8a"), rc, smooth(0.2, 0.9, streak)), hm * 0.9)
    a = mix(a, hexlin("#0c0b0a"), om); metal = metal * (1 - wm * 0.7) * (1 - om); sm = sm * (1 - 0.4 * wm)
    H = H + wash * 0.6 + hd * 0.7 + body * (rh - 0.5) * 0.0010 - om * 0.004
    return dict(a=a, h=H, ao_radius=0.030, metal=sat(metal), smooth=sat(sm), height=norm01(wave), _body=body)


CORR = 2.7


@tset("corrugated_steel", "bld_corrugated_steel", "buildings", CORR, metallic=1.0, smoothness=1.0, notes="Galvanised, dull, 67.5 mm corrugations along V; rust at laps and screws.")
def corr_steel(h, w, metres):
    d = corrugated(h, w, metres, "c1", 0.16, 0.012); d["a"] = np.minimum(d["a"], 0.75); return d


@tset("corrugated_painted_white_chalked", "bld_corrugated_painted", "buildings", CORR, metallic=1.0, smoothness=1.0, notes="Old white barn paint, chalked and scuffed through to zinc on the crests. Tint with color.")
def corr_paint(h, w, metres):
    return corrugated(h, w, metres, "c2", 0.22, 0.02, paint="#cfcabd", chalk=1.0)


@tset("tin_roof_rusty", "bld_tin_roof_rusty", "buildings", CORR, metallic=1.0, smoothness=1.0, notes="Barn roof, about two thirds rust. V up the slope.")
def tin_roof(h, w, metres):
    return corrugated(h, w, metres, "c3", 0.72, 0.64)


# ---------------------------------------------------------------- siding

@tset("clapboard_white_peeling", "bld_clapboard_white", "buildings", 1.8288, smoothness=1.0, notes="Wood lap siding, 0.114 m exposure, paint letting go at butts, nails and lower edges.")
def clapboard(h, w, metres):
    mx, my = metres; nb = 16; ex = my / nb; X, Y = xy(h, w, metres, "cl", 0.0010, 1, 9)
    row, t, pid, l, rr, n = courses(X, Y, w, metres, nb, (1, 2), "cl"); r = rng("cl")
    joint = np.minimum(l, rr); big = spectral(h, w, "cl0", beta=2, lo=2, hi=9); mid = spectral(h, w, "cl1", beta=1.5, lo=8, hi=110); fine = spectral(h, w, "cl2", beta=0.7, lo=90); along = spectral(h, w, "cl3", beta=1.3, lo=10, hi=330, ax=9.0)
    wa, wn = grain("rough_wood", l, Y, (0.75, 0.62), pid, "cl", "an", count=n)
    wood = retone(wa, hexlin("#857b6f"), spread=0.75, sat_mul=0.6) * (r.lognormal(0, 0.09, n)[pid])[..., None]
    # nails 0.4 m apart, 25 mm above the butt
    pts = [((k + 0.5) * mx / 4.5 % mx + r.normal(0, 0.006), (i + 1) * ex - 0.026 + r.normal(0, 0.002)) for i in range(nb) for k in range(4)]
    nh, nm = heads(h, w, metres, pts, 0.0042, 0.0010); dn, _, _ = worley(h, w, np.array(pts) / metres % 1, mx, my, 1)
    lose = 0.62 * big + 0.42 * mid + 0.40 * along + 1.5 * np.exp(-joint / 0.040) + 1.1 * np.exp(-(1 - t) * ex / 0.012) + 0.9 * np.exp(-dn[..., 0] / 0.016) + r.normal(0, 0.45, n)[pid] - 0.45 * np.exp(-t * ex / 0.02)
    b1, e1, k1 = flaked(h, w, metres, 0.013, 2.6, "cl", lose, 0.085); b2, e2, k2 = flaked(h, w, metres, 0.0060, 1.8, "cl2", lose + 0.5 * along, 0.05)
    bare = np.maximum(b1, b2); edge = np.minimum(e1, e2); thin = smooth(*np.quantile(lose[::4, ::4], (0.55, 0.93)), lose)
    cr = np.maximum(smooth(0.0010, 0.0002, k1), 0.6 * smooth(0.0007, 0.0001, k2)) * thin * (1 - bare)
    tele = lum(wa); tele = tele / blur(tele, 14)                                        # the grain telegraphs through old paint
    paint = hexlin("#d3cfc3") * ((1 + 0.02 * mid + 0.02 * fine + 0.02 * along) * (0.86 + 0.14 * tele))[..., None]
    paint = mix(paint, hexlin("#aeaa9a"), sat(thin * 0.30 + 0.25 * np.exp(-edge / 0.004) * (1 - bare)))             # old undercoat grinning through
    src = np.exp(-(t * ex / 0.006) ** 2) * smooth(0.3, 1.6, spectral(h, w, "cl4", beta=1.4, lo=8, hi=200)); run = blur(drips(src, 46, 0.2 * along), 1.0, 2)
    paint = grime(paint, run * 0.40 + 0.16 * smooth(0.2, 1.0, t) * sat(0.5 + 0.5 * mid) + 0.10 * sat(big), "#6a604e")
    a = mix(paint, wood, bare) * (1 - 0.60 * cr)[..., None]
    lip = np.exp(-edge / 0.0022) * (1 - bare); a = a * (1 - 0.5 * np.exp(-edge / 0.0012) * bare)[..., None]
    rusty = blur(drips(nm * (r.random(len(pts)) < 0.5).mean(), 60), 0.8, 3); a = mix(a, a * hexlin("#a06a44") / 0.35, rusty * 0.5)
    a = mix(a, hexlin("#6b5a4c"), nm * 0.55)
    prof = 0.0105 * t ** 1.0; shade = smooth(0.0, 0.006, joint)
    H = prof - (1 - shade) * 0.004 + (1 - bare) * 0.00055 + 0.0002 * mid + 0.0006 * lip + nh * 0.8 - cr * 0.0005
    dark = np.exp(-(t * ex / 0.0045)); a = a * (1 - 0.62 * dark - 0.55 * (1 - shade))[..., None]
    n0 = blend_normals(normal_from_height(H, mx, my, 1.0), scale_normal(wn, 0.22) * (1 - bare[..., None]) + scale_normal(wn, 0.8) * bare[..., None])
    ao = sat(1 - 0.55 * np.exp(-t * ex / 0.011) - 0.4 * (1 - shade)); a = blur(a, 0.5)
    return dict(a=a, n=n0, h=H, ao=ao, smooth=sat(0.33 - 0.10 * thin - 0.18 * bare + 0.02 * fine - 0.08 * run))


@tset("vinyl_siding", "bld_vinyl_siding", "buildings", 2.4384, smoothness=1.0, color=[1, 1, 1, 1], notes="Double 4 inch lap, sun-faded, tint with color. Lapped panel ends, algae at the drip edge.")
def vinyl(h, w, metres):
    mx, my = metres; nb = 24; ex = my / nb; X, Y = xy(h, w, metres, "vs", 0.0012, 1, 8)
    row, t, _, _, _, _ = courses(X, Y, w, metres, nb, 1, "vs"); r = rng("vs")
    pan = row // 2; pj = r.random(nb // 2)[pan] * mx; s = (X - pj) % mx                            # every 0.2 m panel ends once per tile
    big = spectral(h, w, "vs0", beta=2, lo=2, hi=9); mid = spectral(h, w, "vs1", beta=1.6, lo=6, hi=90); fine = spectral(h, w, "vs2", beta=0.5, lo=150); wob = spectral(h, w, "vs3", beta=2.4, lo=2, hi=14, ax=0.5)
    em = spectral(h, w, "vs4", beta=1.0, lo=20, hi=330, ax=12)                                       # embossed wood grain
    # each course bows out, rolls under at the lip
    H = 0.0100 * t - 0.0055 * smooth(0.90, 1.0, t) + 0.0009 * wob + 0.00012 * em
    H = H + 0.0011 * (s < 0.03); lap = np.exp(-((s - 0.030) / 0.0022) ** 2)
    tone = 1 + r.normal(0, 0.012, nb // 2)[pan] + 0.012 * mid + 0.012 * em
    a = hexlin("#cfcbc0") * tone[..., None]
    src = np.exp(-((1 - t) * ex / 0.008) ** 2) * smooth(0.2, 1.8, spectral(h, w, "vs5", beta=1.5, lo=6, hi=200)); run = blur(drips(src, 42, 0.15 * mid), 1.2, 3)
    a = mix(a, hexlin("#8f8c78"), sat(run * 0.42 + 0.10 * sat(big + 0.4 * mid) + 0.10 * smooth(0.75, 1.0, t)))
    dark = np.exp(-t * ex / 0.0050); a = a * (1 - 0.66 * dark - 0.45 * lap)[..., None]
    a = blur(a, 0.5); a *= 0.50 / lum(a).mean()
    return dict(a=a, h=blur(H, 0.5), ao=sat(1 - 0.55 * np.exp(-t * ex / 0.010)), smooth=sat(0.42 - 0.14 * run + 0.015 * fine - 0.04 * em * 0.5))


# ---------------------------------------------------------------- roofing

def shingles(h, w, metres, seed, cols, worn):
    mx, my = metres; nb = 14; ex = my / nb; X, Y = xy(h, w, metres, seed, 0.0011, 6, 90); r = rng(seed)
    row, t, pid, l, rr, n = courses(X, Y, w, metres, nb, 6, seed, bond=0.5, jitter=0.012)
    big = spectral(h, w, seed, 0, beta=2, lo=1.5, hi=9); mid = spectral(h, w, seed, 1, beta=1.5, lo=8, hi=100); fine = spectral(h, w, seed, 2, beta=0.1, lo=200)
    bot = (1 - t) * ex + 0.0022 * r.normal(0, 1, n)[pid] + 0.0012 * mid; key = np.minimum(l, rr) - 0.0032                # key slots between tabs
    slot = smooth(0.0015, -0.0005, key); curl = r.beta(1.3, 5, n)[pid]
    up = 0.0040 * smooth(0.0, 0.0030, bot) + curl * 0.006 * np.exp(-bot / 0.030) * np.exp(-np.minimum(l, rr) / 0.09)
    G = r.random((h, w)); gi = np.searchsorted(np.cumsum([0.34, 0.26, 0.20, 0.12, 0.08])[:-1], G); gc = np.array([hexlin(c) for c in cols], F)[gi]
    a = gc * (r.lognormal(0, 0.10, n)[pid] * (1 + 0.22 * (r.random((h, w), dtype=F) - 0.5) + 0.05 * mid))[..., None]
    a = blur(a, 0.55)
    lost = smooth(1.55, 1.95, 0.8 * mid + 0.55 * big + 0.9 * np.exp(-bot / 0.010) + r.normal(0, 0.35, n)[pid] + 0.35 * fine + worn)
    a = mix(a, hexlin("#3a3735") * (1 + 0.16 * fine)[..., None], lost * 0.8)
    alg = blur(drips(smooth(1.5, 2.4, spectral(h, w, seed, 3, beta=1.6, lo=5, hi=70)), 260, 0.3 * mid), 4, 10); a = mix(a, a * 0.55, alg * 0.7)
    a = mix(a, hexlin("#8d7f69"), sat(0.10 + 0.08 * mid) * smooth(0.5, 0.0, t))            # dust above the next butt
    a = a * (1 - 0.72 * slot - 0.60 * np.exp(-t * ex / 0.0035))[..., None]
    a *= 0.105 / lum(a).mean()
    H = up - 0.0030 * slot + 0.00055 * blur(G.astype(F) - 0.5, 0.6) * (1 - lost) * 1.6 + 0.0011 * t + 0.0005 * mid
    return dict(a=a, h=H, bump=0.9, ao=sat(1 - 0.5 * np.exp(-t * ex / 0.007) - 0.45 * slot), smooth=sat(0.11 + 0.10 * lost))


@tset("asphalt_shingle", "bld_shingle_grey", "buildings", 1.8288, smoothness=1.0, notes="Three-tab, weathered grey, granule loss and algae runs. V up the slope.")
def shingle_grey(h, w, metres):
    return shingles(h, w, metres, "sg", ("#7a7874", "#5d5c5b", "#8f8b84", "#464545", "#a39d92"), 0.10)


@tset("asphalt_shingle_brown", "bld_shingle_brown", "buildings", 1.8288, smoothness=1.0, notes="Same roof in faded brown blend.")
def shingle_brown(h, w, metres):
    return shingles(h, w, metres, "sb", ("#75604f", "#5a4a3f", "#8d7762", "#40372f", "#a08d78"), 0.02)


# ---------------------------------------------------------------- wood products

def knots(h, w, metres, n, seed, size=(0.006, 0.016), turn=False):
    """Knot positions as an elliptical distance field: 0 centre, 1 rim."""
    r = rng("knots", seed); p = r.random((n, 2)); d, i, v = worley(h, w, p, *metres, 1)
    s = (size[0] + (size[1] - size[0]) * r.random(n) ** 2)[i[..., 0]]; ax, ay = (1.0, 1.5) if turn else (1.5, 1.0)
    return np.hypot(v[..., 0] / ax, v[..., 1] / ay) / s, i[..., 0]


@tset("plywood", "bld_plywood", "buildings", 2.4384, smoothness=1.0, notes="Rotary-cut sheathing face, two 1.22 x 2.44 m sheets, face grain along U, plugs and nail lines.")
def plywood(h, w, metres):
    mx, my = metres; X, Y = xy(h, w, metres); r = rng("pw"); sh = (Y / my * 2).astype(int) % 2; sx = np.where(sh == 1, (X + mx / 2) % mx, X); sy = (Y / my * 2) % 1 * my / 2
    # peeled veneer: contour bands of a broad field stretched along the grain
    f = spectral(h, w, "pw0", beta=3.0, lo=1.2, hi=12, ax=3.6) + 0.12 * spectral(h, w, "pw1", beta=1.8, lo=6, hi=60, ax=7)
    f2 = np.where(sh == 1, np.roll(f, (311, 407), (0, 1)), f); ring = f2 * 5.5; b = ring - np.floor(ring); late = smooth(0.45, 0.92, b) * smooth(1.0, 0.94, b)
    pore = spectral(h, w, "pw2", beta=0.7, lo=60, hi=420, ax=16); mid = spectral(h, w, "pw3", beta=1.6, lo=4, hi=60); fine = spectral(h, w, "pw4", beta=0.5, lo=150)
    a = ramp(sat(0.62 * late + 0.14 + 0.05 * pore), [(0, "#c9a981"), (0.5, "#b48a5e"), (1, "#93663f")]) * (1 + 0.035 * mid + 0.03 * pore + r.normal(0, 0.03, 2)[sh])[..., None]
    k, ki = knots(h, w, metres, 26, "pw", (0.008, 0.022)); kn = smooth(1.0, 0.75, k)
    a = mix(a, ramp(sat(k), [(0, "#4b2f1d"), (0.7, "#6d472b"), (1, "#7c5535")]), kn * 0.85)
    pl, pi = knots(h, w, metres, 7, "pwp", (0.028, 0.034)); plug = smooth(1.0, 0.97, pl); rim = np.exp(-((pl - 1) / 0.05) ** 2)
    a = mix(a, hexlin("#bd9b73") * (1 + 0.05 * pore)[..., None], plug * 0.8) * (1 - 0.45 * rim)[..., None]
    e = np.minimum(np.minimum(sx, mx - sx), np.minimum(sy, my / 2 - sy)); gap = smooth(0.0032, 0.0012, e)
    pts = [((c * 0.4064 + 0.2032 * 0) % mx + r.normal(0, 0.003), (j * my / 2 + (q + 0.5) * my / 16) % my) for c in range(6) for j in range(2) for q in range(8)]
    nh, nm = heads(h, w, metres, pts, 0.0040, 0.0006); a = mix(a, hexlin("#5c5550"), nm * 0.8)
    grey = sat(0.22 + 0.20 * mid + 0.4 * np.exp(-e / 0.05)); a = mix(a, lum(a)[..., None] * hexlin("#a89c8c") / 0.34, grey * 0.55)
    st = smooth(0.8, 2.2, spectral(h, w, "pw5", beta=1.8, lo=3, hi=30)); a = grime(a, st * 0.35, "#6b563f")
    a = a * (1 - 0.86 * gap)[..., None]; a *= 0.33 / lum(a).mean()
    H = 0.0003 * late + 0.00012 * pore - 0.004 * gap - 0.0005 * kn + 0.0003 * plug - 0.0006 * rim - nh * 0.5 + 0.0006 * spectral(h, w, "pw6", beta=2.6, lo=1, hi=8)
    return dict(a=a, h=H, ao=sat(1 - 0.6 * gap - 0.2 * rim), smooth=sat(0.24 + 0.03 * fine))


def flakes(h, w, n, length, width, heading, spread, seed, z=(0.0, 1.0)):
    """Flat rectangular wafers (OSB strands, splinters, bark). Returns id, s across and t along (-1..1), z rank."""
    r = rng("flakes", seed); c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); a = heading + r.normal(0, spread, n); ln = r.uniform(*length, n); wd = r.uniform(*width, n); zz = np.sort(r.uniform(*z, n)); tl = r.normal(0, 0.012, (n, 2)); sk = r.normal(0, 0.12, (n, 4))
    L = Layers(h, w, 3); i = 0
    while i < n:
        j = min(n, i + 220); m = j - i; nt = int(ln[i:j].max() / 0.7) + 2; ns = int(wd[i:j].max() / 0.7) + 2
        t = np.linspace(-1, 1, nt)[None, :, None]; s = np.linspace(-1, 1, ns)[None, None]; g = lambda v: v[i:j][:, None, None]
        S = s * (1 + g(sk[:, 0]) * t); T = t + g(sk[:, 1]) * s * g(wd) / g(ln) * 3
        x = g(c[:, 0]) + np.cos(g(a)) * T * g(ln) / 2 - np.sin(g(a)) * S * g(wd) / 2; y = g(c[:, 1]) + np.sin(g(a)) * T * g(ln) / 2 + np.cos(g(a)) * S * g(wd) / 2
        Z = g(zz) + g(tl[:, 0]) * t + g(tl[:, 1]) * s; sh = x.shape
        L.add(x, y, Z, np.stack([np.broadcast_to(np.arange(i, j)[:, None, None], sh), np.broadcast_to(s, sh), np.broadcast_to(t, sh)], -1)); i = j
    z, at, hit = L.done(0.0)
    return at[..., 0].astype(int), at[..., 1], at[..., 2], z, hit, wd


@tset("osb", "bld_osb", "buildings", 1.2192, smoothness=1.0, notes="Oriented strand board, strands mostly along U, weathered.")
def osb(h, w, metres):
    ppm = w / metres[0]; i, s, t, z, hit, wd = flakes(h, w, 6200, (0.06 * ppm, 0.15 * ppm), (0.006 * ppm, 0.034 * ppm), 0.0, 0.42, "osb"); r = rng("osb"); n = 6200
    X, Y = xy(h, w, metres); pore = spectral(h, w, "osb1", beta=0.8, lo=40, hi=420, ax=10); fine = spectral(h, w, "osb2", beta=0.4, lo=150); mid = spectral(h, w, "osb3", beta=1.7, lo=3, hi=30)
    gph = np.sin((s * wd[i] / ppm * r.uniform(300, 1100, n)[i] + r.uniform(0, 6, n)[i]) * 2 + 1.5 * t + 0.7 * pore)
    pal = ramp(r.random(n), [(0, "#a07a4e"), (0.3, "#bd9763"), (0.6, "#cfae7d"), (0.85, "#b28755"), (1, "#7d5836")]) * r.lognormal(0, 0.10, n)[:, None]
    e = np.minimum((1 - np.abs(s)) * wd[i] / 2, (1 - np.abs(t)) * 40)
    a = pal[i] * (1 + 0.075 * gph + 0.05 * pore + 0.03 * fine)[..., None]
    a = a * (0.62 + 0.38 * smooth(0.0, 2.2, e))[..., None]; resin = smooth(1.5, 2.3, spectral(h, w, "osb4", beta=1.2, lo=20, hi=120)); a = mix(a, a * np.array([0.62, 0.48, 0.36], F), resin * 0.6)
    a = mix(a, lum(a)[..., None] * hexlin("#a4957f") / 0.30, sat(0.18 + 0.18 * mid) * 0.7); a *= 0.29 / lum(a).mean()
    H = (z - blur(z, 26)) * 0.0024 + 0.00010 * gph * 0.6 + 0.0004 * mid - 0.0005 * smooth(1.4, 0.0, e)
    return dict(a=a, h=H, ao_radius=0.012, smooth=sat(0.27 + 0.18 * resin + 0.02 * fine))


@tset("plank_sheathing", "bld_plank_sheathing", "buildings", 1.4732, smoothness=1.0, notes="1 x 8 boards along U behind the siding and on old barns, gaps, nail pairs at 0.41 m.")
def planks(h, w, metres):
    mx, my = metres; nb = 8; ex = my / nb; X, Y = xy(h, w, metres, "ps", 0.0011, 3, 60); row, t, pid, l, rr, n = courses(X, Y, w, metres, nb, (1, 1), "ps"); r = rng("ps")
    e = np.minimum(np.minimum(t, 1 - t) * ex - 0.0026 - 0.0018 * r.random(nb)[row], np.minimum(l, rr) - 0.002)
    wa, wn = grain("rough_wood", l, Y, (0.95, 0.80), pid, "ps", "an", count=n); 
    mid = spectral(h, w, "ps1", beta=1.6, lo=5, hi=80); fine = spectral(h, w, "ps2", beta=0.6, lo=120); saw = spectral(h, w, "ps3", beta=0.4, lo=90, hi=240, ay=8)
    a = retone(wa, hexlin("#81705c"), spread=0.80, sat_mul=0.8) * (r.lognormal(0, 0.14, n)[pid] * (1 + 0.05 * mid + 0.03 * saw))[..., None]
    pts = [((k + 0.5) * mx / 3.63 % mx + r.normal(0, 0.004), (i + f) * ex) for i in range(nb) for k in range(4) for f in (0.2, 0.8)]; nh, nm = heads(h, w, metres, pts, 0.0042, 0.0010)
    st = blur(drips(nm, 40), 1.4, 5); a = mix(a, a * np.array([0.45, 0.38, 0.34], F), st * 0.7); a = mix(a, hexlin("#57473c"), nm * 0.7)
    gap = smooth(0.0, -0.0014, e); a = a * (1 - 0.93 * gap)[..., None] * (0.72 + 0.28 * smooth(0.0, 0.004, e))[..., None]; a *= 0.155 / lum(a).mean()
    H = height_from_normal(scale_normal(wn, 0.8), mx, my) - 0.013 * gap - 0.0012 * smooth(0.005, 0.0, e) + 0.0009 * np.cos((t - 0.5) * np.pi) * r.normal(0, 1, nb)[row] + r.normal(0, 0.0012, nb)[row] + 0.0001 * saw + nh * 0.6
    return dict(a=a, h=H, ao=sat(1 - 0.75 * gap - 0.2 * smooth(0.006, 0.0, e)), smooth=sat(0.17 + 0.03 * fine))


@tset("framing_lumber", "bld_framing_lumber", "buildings", (0.5, 1.0), size=(512, 1024), smoothness=1.0, notes="Planed softwood, grain along V. Studs, joists, rafters, crates.")
def lumber(h, w, metres):
    X, Y = xy(h, w, metres); wa, wn = grain("Wood048", X, Y, (1.0, 0.5), None, "fl", "an", turn=True); r = rng("fl")
    mid = spectral(h, w, "fl1", beta=1.8, lo=3, hi=30, ay=2); fine = spectral(h, w, "fl2", beta=0.5, lo=90, ay=3); mill = np.sin(Y * 2 * np.pi / 0.0125 + 0.6 * mid)
    k, ki = knots(h, w, metres, 5, "fl", (0.006, 0.014), True); a = retone(wa, hexlin("#c6a176"), spread=0.52, sat_mul=0.75) * (1 + 0.04 * mid + 0.02 * fine + 0.006 * mill)[..., None]
    halo = np.exp(-sat(k - 0.7) / 0.55); kn = smooth(1.0, 0.82, k); a = mix(a, a * np.array([0.74, 0.60, 0.47], F), halo * 0.7); a = mix(a, ramp(sat(k + 0.08 * fine), [(0, "#6a4026"), (0.55, "#84532f"), (1, "#54331f")]), kn * 0.85)
    a = mix(a, a * np.array([0.86, 0.84, 0.80], F), smooth(0.5, 2, spectral(h, w, "fl3", beta=1.8, lo=2, hi=18, ay=3))); a *= 0.36 / lum(a).mean()
    n0 = blend_normals(scale_normal(wn, 0.35), normal_from_height(0.00004 * mill - 0.0003 * kn + 0.00005 * fine, *metres))
    return dict(a=a, n=n0, height=norm01(-lum(wa)), ao=np.ones((h, w), F), smooth=sat(0.30 + 0.05 * kn + 0.02 * fine))


@tset("painted_wood_white", "bld_painted_wood", "buildings", 1.0, smoothness=1.0, notes="Trim, doors, window frames, picket boards. Grain along U. Tint with color.")
def painted_wood(h, w, metres):
    X, Y = xy(h, w, metres); a0, n0 = grain("PaintedWood009C", X, Y, (1.0, 1.0), None, "pt", "an"); wa, wn = grain("rough_wood", X, Y, (1.0, 0.5), None, "pt2", "an")
    mid = spectral(h, w, "pt1", beta=1.5, lo=5, hi=90); along = spectral(h, w, "pt2", beta=1.3, lo=8, hi=300, ax=10); fine = spectral(h, w, "pt3", beta=0.7, lo=100)
    b1, e1, k1 = flaked(h, w, metres, 0.009, 3.0, "pt", 0.8 * mid + 0.5 * along, 0.07); b2, e2, _ = flaked(h, w, metres, 0.0045, 1.8, "ptb", 0.8 * mid + 0.8 * along, 0.035); bare = np.maximum(b1, b2); edge = np.minimum(e1, e2); lip = np.exp(-edge / 0.0014) * (1 - bare)
    a = mix(retone(level(a0, 90), hexlin("#cfcac0"), spread=0.40, sat_mul=0.5), retone(wa, hexlin("#8a7c6b"), spread=0.8, sat_mul=0.8), bare) * (1 - 0.35 * np.exp(-edge / 0.0008) * bare)[..., None]
    n1 = blend_normals(scale_normal(n0, 0.6), normal_from_height((1 - bare) * 0.0005 + lip * 0.0004, *metres), scale_normal(wn, 0.6) * bare[..., None] + np.array([0, 0, 1], F) * (1 - bare[..., None]))
    return dict(a=a, n=n1, height=norm01(1 - bare + 0.1 * mid), ao=1 - 0.2 * lip, smooth=sat(0.38 - 0.2 * bare + 0.03 * mid))


# ---------------------------------------------------------------- insides

@tset("insulation", "bld_insulation", "buildings", 0.8, size=512, smoothness=1.0, notes="Yellow-white glass fibre batt.")
def insulation(h, w, metres):
    H = np.zeros((h, w), F); r = rng("ins"); L = Layers(h * 2, w * 2, 5); ppm = w / metres[0]
    puff = spectral(h, w, "ins0", beta=2.2, lo=3, hi=40); mid = spectral(h, w, "ins1", beta=1.6, lo=10, hi=120); fine = spectral(h, w, "ins2", beta=0.6, lo=60)
    n = 42000; c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); a = r.normal(0, 0.9, n) + 1.2 * puff[c[:, 1].astype(int) % h, c[:, 0].astype(int) % w]; ln = r.uniform(8, 46, n); d = np.stack([np.cos(a), np.sin(a)], -1)
    z = 0.008 * puff[c[:, 1].astype(int) % h, c[:, 0].astype(int) % w] + r.uniform(0, 0.006, n)
    strands(L, np.stack([c - d * ln[:, None] / 2, c + r.normal(0, 4, (n, 2)), c + d * ln[:, None] / 2], 1) * 2, r.uniform(0.7, 1.5, n), np.stack([z - 0.002, z, z - 0.002], -1), ramp(r.random(n), [(0, "#c9b787"), (0.5, "#ddcfa3"), (1, "#efe6c8")]), profile=0.0006)
    zz, at, hit = L.done(-0.02); a = np.where(hit[..., None], at[..., :3], hexlin("#b7a26d")); a = shrink(a, 2); H = shrink(np.maximum(zz, -0.012), 2) + 0.004 * puff
    dep = norm01(H); a = a * (0.55 + 0.45 * dep)[..., None] * (1 + 0.04 * mid)[..., None]; a = grime(a, sat(0.1 + 0.2 * mid) * 0.4); a *= 0.50 / lum(a).mean()
    return dict(a=a, h=blur(H, 0.6), bump=0.30, height=dep, ao=0.45 + 0.55 * dep, smooth=sat(0.10 + 0.02 * fine), mask_scale=1)


@tset("drywall", "bld_drywall", "buildings", 2.4384, smoothness=1.0, notes="Painted wallboard: taped joints every 1.22 m along U, screw dimples, scuffs. Tint for room colours.")
def drywall(h, w, metres):
    mx, my = metres; X, Y = xy(h, w, metres); r = rng("dw"); f = np.abs(((X / mx * 2 + 0.5) % 1) - 0.5) * mx / 2; big = spectral(h, w, "dw0", beta=2, lo=1.5, hi=10); mid = spectral(h, w, "dw1", beta=1.5, lo=6, hi=90); peel = spectral(h, w, "dw2", beta=0.8, lo=70, hi=260); fine = spectral(h, w, "dw3", beta=0.2, lo=200)
    band = smooth(0.15, 0.03, f + 0.02 * mid); pts = [((c * 0.4064) % mx + r.normal(0, 0.004), (q + 0.5) * my / 8 + r.normal(0, 0.01)) for c in range(6) for q in range(8)]; sh, sm = heads(h, w, metres, pts, 0.014, 0.0006)
    a = hexlin("#d2cec4") * (1 + 0.018 * mid + 0.012 * fine + 0.02 * band)[..., None]; scuff = smooth(1.7, 2.4, spectral(h, w, "dw4", beta=1.2, lo=8, hi=300, ax=5)); a = mix(a, hexlin("#8d867b"), scuff * 0.35); a = grime(a, 0.22 * sat(big + 0.3 * mid) + sm * 0.10)
    H = 0.0007 * band + 0.00009 * peel + sh * 0.35 + 0.0009 * big
    return dict(a=a, h=H, ao=np.ones((h, w), F), smooth=sat(0.24 + 0.02 * fine - 0.05 * band + 0.1 * scuff))


@tset("gypsum_core", "bld_gypsum", "buildings", 0.5, size=512, smoothness=1.0, notes="Broken wallboard: chalk core, torn paper. Edges and rubble.")
def gypsum(h, w, metres):
    n0 = quilt("rock_05", h, w, 2, "gy", px=1024, maps="an", drift=40); mid = spectral(h, w, "gy1", beta=1.6, lo=3, hi=50); fine = spectral(h, w, "gy2", beta=0.7, lo=40); p = smooth(0.55, 0.62, spectral(h, w, "gy3", beta=2.4, lo=2, hi=30))
    H = height_from_normal(n0["n"], 0.8, 0.8) * 0.6 + 0.0012 * mid + 0.0003 * fine; a = retone(n0["a"], hexlin("#cdc9c1"), spread=0.35, sat_mul=0.3) * (1 + 0.04 * mid)[..., None]; a = mix(a, hexlin("#a39785") * (1 + 0.05 * fine)[..., None], p); H = H * (1 - 0.7 * p) + 0.0012 * p
    return dict(a=a, h=H, ao_radius=0.01, smooth=sat(0.12 + 0.08 * p), mask_scale=1)


@tset("wood_floor", "bld_wood_floor", "buildings", 1.8288, smoothness=1.0, notes="57 mm oak strip along U, varnish worn to grey in the walkways.")
def wood_floor(h, w, metres):
    mx, my = metres; nb = 32; ex = my / nb; X, Y = xy(h, w, metres); row, t, pid, l, rr, n = courses(X, Y, w, metres, nb, (1, 3), "wf"); r = rng("wf"); e = np.minimum(np.minimum(t, 1 - t) * ex, np.minimum(l, rr)); gap = smooth(0.0016, 0.0004, e)
    wa = grain("oak_wood_planks", l, (Y % ex) * 0.9, (1.25, 1.25), pid, "wf", "a", count=n); g2 = grain("grey_oak_veneer_01", l, Y, (0.6, 0.6), pid, "wf2", "a", count=n); big = spectral(h, w, "wf0", beta=2, lo=1.5, hi=7); mid = spectral(h, w, "wf1", beta=1.5, lo=6, hi=100); fine = spectral(h, w, "wf2", beta=0.7, lo=100); scr = smooth(1.9, 2.7, spectral(h, w, "wf3", beta=0.9, lo=20, hi=400, ax=9, angle=0.12))
    worn = smooth(0.1, 1.7, big + 0.45 * mid); g = lum(g2); g = g / g.mean()
    a = retone(wa, hexlin("#8d5f3a"), spread=0.9, sat_mul=0.8) * (r.lognormal(0, 0.11, n)[pid] * (0.4 + 0.6 * g))[..., None]; a = mix(a, lum(a)[..., None] * hexlin("#9b8468") / 0.24, worn * 0.65); a = mix(a, a * 1.4, scr * 0.5)
    a = a * (1 - 0.72 * gap)[..., None]; a *= 0.135 / lum(a).mean(); H = r.normal(0, 0.00035, n)[pid] - 0.0011 * gap + 0.00012 * mid - 0.0002 * scr + 0.0001 * (g - 1) * worn
    return dict(a=a, h=H, ao=sat(1 - 0.4 * gap), smooth=sat(0.62 - 0.36 * worn + 0.03 * fine - 0.2 * gap - 0.1 * scr))


@tset("linoleum", "bld_linoleum", "buildings", 1.8, smoothness=1.0, notes="Mid-century kitchen floor, sage and cream, worn at the traffic.")
def linoleum(h, w, metres):
    a0, n0 = photo("old_linoleum_flooring_01", w), photo("old_linoleum_flooring_01", w, "n"); g = lum(a0); t = norm01(blur(g, 0.6)); mid = spectral(h, w, "li1", beta=1.5, lo=5, hi=90); big = spectral(h, w, "li0", beta=2, lo=1.5, hi=7); fine = spectral(h, w, "li2", beta=0.6, lo=100)
    a = ramp(t, [(0, "#4a4f45"), (0.35, "#6f7565"), (0.62, "#a39f8a"), (1, "#beb69f")]) * (g / np.maximum(blur(g, 3), 1e-3))[..., None] ** 0.7; worn = smooth(0.4, 1.9, big + 0.4 * mid); a = mix(a, lum(a)[..., None] * hexlin("#b0a68f") / 0.38, worn * 0.5); a = grime(a, sat(0.12 + 0.14 * mid)); a *= 0.24 / lum(a).mean()
    return dict(a=a, n=scale_normal(n0, 0.7), height=t, ao=np.ones((h, w), F), smooth=sat(0.60 - 0.28 * worn + 0.04 * fine))


# ---------------------------------------------------------------- bridge and machinery

def steel_paint(h, w, metres, seed, colour, amount, px=1024, photo_m=1.0):
    q = quilt("green_metal_rust", h, w, 3, seed, px=px, drift=60, maps="n"); X, Y = xy(h, w, metres)
    big = spectral(h, w, seed, 0, beta=2, lo=1.5, hi=10); mid = spectral(h, w, seed, 1, beta=1.6, lo=6, hi=90); fine = spectral(h, w, seed, 2, beta=0.7, lo=90); run_n = spectral(h, w, seed, 3, beta=1.4, lo=8, hi=260, ay=7)
    bloom = 0.62 * big + 0.62 * mid + 0.22 * fine
    return q, big, mid, fine, run_n, bloom


@tset("bridge_steel", "bld_bridge_steel", "buildings", 2.0, metallic=1.0, smoothness=1.0, notes="Truss members: grey-green lead paint, rust blooms with blistered rims, runs down V.")
def bridge_steel(h, w, metres, seed="bs", pts=None, amount=1.42, rad=0.013):
    mx, my = metres; q, big, mid, fine, run_n, bloom = steel_paint(h, w, metres, seed, None, amount); r = rng(seed); H0 = 0.0; near = 0.0; rm = 0.0
    if pts is not None:
        H0, rm = heads(h, w, metres, pts, rad, rad * 0.62); d, i, _ = worley(h, w, np.array(pts) / metres % 1, mx, my, 1); near = np.exp(-sat((d[..., 0] - rad) / 0.018)) * (0.9 * r.random(len(pts)) ** 0.8)[i[..., 0]]
    f = 0.75 * big + 0.62 * mid + 0.35 * run_n + 1.0 * near; b1, edge, k1 = flaked(h, w, metres, 0.012 if mx > 1 else 0.006, 1.0, seed, f, 0.10 if pts is None else 0.13, own=0.30); lost = b1; rc, rh = rust(h, w, seed)
    body = lost; blister = np.exp(-edge / (0.006 if mx > 1 else 0.003)) * (1 - lost); run = blur(drips(lost * smooth(0.2, 1.5, mid + run_n), 130, 0.2 * mid), 1.0, 4) * (1 - body); cz = smooth(0.0012, 0.0002, k1) * smooth(*np.quantile(f[::4, ::4], (0.6, 0.95)), f) * (1 - lost)
    a = hexlin("#777d70") * (1 + 0.03 * mid + 0.04 * run_n + 0.05 * big)[..., None]; a = mix(a, hexlin("#9a9c8e"), sat(0.18 + 0.16 * run_n + 0.12 * big))                   # chalking
    prim = blister * (mid > -0.4); a = mix(a, hexlin("#6e4a3b"), sat(prim * 0.45 + cz * 0.6))                                                       # red lead under the top coat
    a = mix(a, a * hexlin("#9a7050") / 0.36, run * 0.62); a = mix(a, rc, body); a = grime(a, sat(0.10 + 0.16 * run_n + 0.1 * mid) * 0.7); a *= 0.165 / lum(a).mean()
    H = H0 + body * (rh - 0.75) * 0.0014 + blister * 0.0011 * (0.6 + 0.4 * fine) + 0.00025 * mid + height_from_normal(q["n"], 1, 1) * 0.5
    return dict(a=a, h=H, ao_radius=0.02, metal=sat(0.10 * body), smooth=sat(0.36 - 0.22 * body - 0.08 * prim - 0.1 * run + 0.02 * fine), mask_scale=2)


@tset("bridge_steel_riveted", "bld_bridge_steel_riveted", "buildings", (0.4, 0.8), size=(512, 1024), metallic=1.0, smoothness=1.0, notes="Built-up member face: U spans a 0.4 m plate, rivet lines 50 mm in from each edge at 80 mm pitch along V.")
def bridge_riveted(h, w, metres):
    r = rng("rv"); pts = [(x + r.normal(0, 0.0012), (k + 0.5) * 0.08 + r.normal(0, 0.0012)) for x in (0.05, 0.35) for k in range(10)]
    d = bridge_steel.__wrapped__(h, w, metres, "br2", pts, 1.50) if hasattr(bridge_steel, "__wrapped__") else bridge_steel(h, w, metres, "br2", pts, 1.50)
    return d


@tset("painted_metal_worn", "bld_painted_metal", "buildings", 1.0, metallic=1.0, smoothness=1.0, notes="Implements, tanks, doors, signs. Neutral light grey, tint with color; chips keep their own steel and rust.")
def painted_metal(h, w, metres):
    q, big, mid, fine, run_n, bloom = steel_paint(h, w, metres, "pm", None, 0); r = rng("pm"); rc, rh = rust(h, w, "pm")
    # scratches: a few thousand fine strokes in favoured directions
    L = Layers(h, w, 5); n = 900; c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); a0 = np.where(r.random(n) < 0.6, r.normal(0.2, 0.25, n), r.uniform(0, np.pi, n)); ln = 12 * r.lognormal(0.6, 0.8, n); d = np.stack([np.cos(a0), np.sin(a0)], -1)
    strands(L, np.stack([c - d * ln[:, None] / 2, c, c + d * ln[:, None] / 2], 1), r.uniform(0.7, 1.7, n), np.zeros((n, 3)), np.repeat(r.uniform(0.2, 1, n)[:, None], 3, 1), profile=0.0, across=3); _, at, hit = L.done(); sc = at[..., 0] * hit
    pc = spectral(h, w, "pmc", beta=1.3, lo=20, hi=260); chip, edge, _ = flaked(h, w, metres, 0.0055, 1.0, "pm", 0.8 * mid + 0.55 * pc + 0.5 * big + 1.3 * (sc > 0.9), 0.055); core = chip * smooth(0.0010, 0.0032, np.where(chip > 0.5, edge, 0))
    a = hexlin("#c9c7c1") * (1 + 0.02 * mid + 0.02 * run_n)[..., None]; a = mix(a, hexlin("#8f8778"), sat(0.10 + 0.13 * run_n + 0.08 * big)); a = mix(a, a * 1.12, sc * 0.35); run = blur(drips(core, 70, 0.2 * mid), 1, 3) * (1 - chip)
    a = mix(a, a * hexlin("#a07a58") / 0.40, run * 0.5); a = mix(a, hexlin("#6f6a66"), chip * (1 - core)); a = mix(a, rc, core)
    H = -0.00022 * chip + core * (rh - 0.6) * 0.0005 - 0.00005 * sc + height_from_normal(q["n"], 1, 1) * 0.25
    return dict(a=a, h=H, ao=np.ones((h, w), F), metal=sat(0.75 * chip * (1 - core)), smooth=sat(0.50 - 0.20 * chip - 0.22 * core - 0.10 * run - 0.12 * sat(0.3 * run_n + 0.2) + 0.02 * fine))


@tset("rubber", "bld_rubber", "buildings", 0.5, size=512, smoothness=1.0, notes="Tyre sidewall, hose, mats. Dusty.")
def rubber(h, w, metres):
    a0, n0 = photo("Rubber004", w), photo("Rubber004", w, "n"); mid = spectral(h, w, "ru1", beta=1.6, lo=3, hi=60); fine = spectral(h, w, "ru2", beta=0.7, lo=60); a = retone(a0, hexlin("#383735"), spread=0.5, sat_mul=0.3); dust = sat(0.25 + 0.10 * mid + 0.05 * fine); a = mix(a, hexlin("#6f675c"), dust * 0.32)
    return dict(a=a, n=scale_normal(n0, 0.8), height=norm01(mid), ao=np.ones((h, w), F), smooth=sat(0.34 - 0.2 * dust + 0.02 * fine), mask_scale=1)


@tset("fabric_canvas", "bld_fabric_canvas", "buildings", 0.5, smoothness=1.0, doubleSided=True, notes="Cotton duck for tarps, awnings, work jackets, seats. Tint with color.")
def canvas(h, w, metres):
    X, Y = xy(h, w, metres); mid = spectral(h, w, "fc1", beta=1.6, lo=4, hi=60); fine = spectral(h, w, "fc2", beta=0.7, lo=120); slub = spectral(h, w, "fc3", beta=1.2, lo=20, hi=300, ax=14); slub2 = spectral(h, w, "fc4", beta=1.2, lo=20, hi=300, ay=14)
    n = 170; u = X / metres[0] * n + 0.05 * mid; v = Y / metres[1] * n + 0.05 * slub; iu = np.floor(u).astype(int); iv = np.floor(v).astype(int); over = ((iu + iv) % 2) == 0
    pu = np.sin(np.pi * (u - iu)); pv = np.sin(np.pi * (v - iv)); z = np.where(over, pv * (0.55 + 0.45 * pu), pu * (0.55 + 0.45 * pv)) * (1 + 0.12 * np.where(over, slub, slub2)); r = rng("fc"); th = np.where(over, r.normal(0, 0.05, n)[iv % n], r.normal(0, 0.05, n)[iu % n])
    a = hexlin("#a89a7f") * ((0.55 + 0.45 * z) * (1 + th + 0.05 * mid + 0.04 * fine))[..., None]; st = smooth(0.5, 2.2, spectral(h, w, "fc5", beta=2, lo=1.5, hi=20)); a = grime(a, st * 0.55); a *= 0.27 / lum(a).mean()
    H = z * 0.00055 + 0.0012 * spectral(h, w, "fc6", beta=2.6, lo=1.5, hi=9)
    return dict(a=a, h=H, bump=0.8, height=sat(z), ao=0.6 + 0.4 * sat(z * 1.3), smooth=sat(0.12 + 0.02 * mid))


@tset("glass_dirty", "bld_glass_dirty", "buildings", 1.0, shader="Glass", smoothness=1.0, color=[0.86, 0.90, 0.88, 0.18], notes="Alpha of the albedo is dirt cover (dust film, dried drops, wiped arcs). Smoothness drops where it is dirty.")
def glass(h, w, metres):
    X, Y = xy(h, w, metres); r = rng("gl"); big = spectral(h, w, "gl0", beta=2, lo=1.5, hi=8); mid = spectral(h, w, "gl1", beta=1.6, lo=6, hi=80); fine = spectral(h, w, "gl2", beta=0.6, lo=100); film = sat(0.20 + 0.06 * big + 0.05 * mid + 0.04 * fine)
    n = 1500; p = r.random((n, 2)); d, i, _ = worley(h, w, p, 1, 1, 1, 0.0012 * mid, 0.0012 * mid); rad = (0.0012 + 0.007 * r.random(n) ** 3)[i[..., 0]]; q = d[..., 0] / rad; ring = np.exp(-((q - 0.9) / 0.13) ** 2) * r.uniform(0.3, 1, n)[i[..., 0]]; inner = smooth(1, 0.8, q)
    run = blur(drips((d[..., 0] < 0.0016) * (r.random(n) < 0.25)[i[..., 0]] * 1.0, 180, 0.5 * spectral(h, w, "gl3", beta=2, lo=5, hi=60)), 1.0, 2); film = film * (1 - 0.65 * run) * (1 - 0.35 * inner)
    arc = 0; cx, cy = 0.5, 1.25; R = np.hypot(((X - cx + 0.5) % 1) - 0.5, Y - cy); streak = spectral(h, w, "gl4", beta=0.9, lo=30, hi=300, ax=8, angle=0.35); dirt = sat(film + 0.32 * ring * 0.7 + 0.05 * streak * film * 4)
    a = np.broadcast_to(hexlin("#9b8c74"), (h, w, 3)) * (1 + 0.05 * mid)[..., None]; H = 0.0010 * spectral(h, w, "gl5", beta=3, lo=1.5, hi=6) + 0.00002 * ring
    return dict(a=a.astype(F), alpha=dirt, h=H, bump=1.0, height=dirt, ao=np.ones((h, w), F), smooth=sat(0.97 - 0.75 * dirt), levels=64)


@tset("hay", "crop_hay", "buildings", 1.0, smoothness=1.0, notes="Bale face: brome and wheat straw wound along U.")
def hay(h, w, metres):
    r = rng("hay"); L = Layers(h * 2, w * 2, 5); n = 15000; big = spectral(h, w, "hay0", beta=2, lo=2, hi=14); mid = spectral(h, w, "hay1", beta=1.6, lo=6, hi=70); c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); a = r.normal(0, 0.34, n) + 0.22 * big[c[:, 1].astype(int) % h, c[:, 0].astype(int) % w]
    wild = r.random(n) < 0.12; a[wild] = r.uniform(0, np.pi, wild.sum()); ln = r.uniform(40, 330, n); ln[wild] *= 0.5; d = np.stack([np.cos(a), np.sin(a)], -1); s = np.stack([-d[:, 1], d[:, 0]], -1); z = np.sort(r.uniform(0, 0.030, n)); rk = z / 0.030
    p1 = c + s * (r.normal(0, 0.06, n) * ln)[:, None]; pal = ramp(r.random(n), [(0, "#6d5c3c"), (0.3, "#8f7b4e"), (0.6, "#ab9561"), (0.85, "#c2ad7c"), (1, "#7d7f4c")]) * (r.lognormal(0, 0.13, n) * (0.35 + 0.65 * rk ** 0.7))[:, None]
    strands(L, np.stack([c - d * ln[:, None] / 2, p1, c + d * ln[:, None] / 2], 1) * 2, r.uniform(2.4, 8.5, n), np.stack([z - 0.0015, z + 0.001, z - 0.0015], -1), pal, profile=0.0012); zz, at, hit = L.done(-0.004); a = shrink(np.where(hit[..., None], at[..., :3], hexlin("#33291a")), 2); H = shrink(zz, 2)
    dep = norm01(H); a = a * (1 + 0.05 * mid)[..., None]; a *= 0.215 / lum(a).mean()
    return dict(a=a, h=H, bump=0.26, height=dep, ao=0.35 + 0.65 * dep ** 0.8, smooth=sat(0.12 + 0.12 * dep))


@tset("wood_broken", "bld_wood_broken", "buildings", 0.5, size=512, smoothness=1.0, notes="Snapped end grain and torn fibre for broken boards, poles and studs. Fibres along V.")
def wood_broken(h, w, metres):
    r = rng("wb"); L = Layers(h * 2, w * 2, 5); n = 9000; c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); a = np.pi / 2 + r.normal(0, 0.09, n); ln = r.uniform(16, 130, n); d = np.stack([np.cos(a), np.sin(a)], -1); z = np.sort(r.uniform(0, 0.010, n)); rk = z / 0.010; pal = ramp(r.random(n), [(0, "#a97c4e"), (0.4, "#c99e6b"), (0.8, "#dfbd8d"), (1, "#8a5f3a")]) * (r.lognormal(0, 0.10, n) * (0.45 + 0.55 * rk))[:, None]
    strands(L, np.stack([c - d * ln[:, None] / 2, c + r.normal(0, 1.2, (n, 2)), c + d * ln[:, None] / 2], 1) * 2, r.uniform(1.6, 7, n), np.stack([z - 0.0010, z, z + 0.0012], -1), pal, profile=0.0009, taper=(1, 0.15)); zz, at, hit = L.done(-0.003); a = shrink(np.where(hit[..., None], at[..., :3], hexlin("#5a3c22")), 2); H = shrink(zz, 2); dep = norm01(H); a *= 0.30 / lum(a).mean()
    return dict(a=a, h=H, bump=0.5, height=dep, ao=0.4 + 0.6 * dep, smooth=np.full((h, w), 0.14, F), mask_scale=1)


@tset("wood_splinters", "bld_wood_splinters", "buildings", 0.5, size=(512, 256), shader="Lit", cutoff=0.4, doubleSided=True, smoothness=1.0, notes="Alpha strip 0.5 x 0.25 m: teeth of a snapped board, points up V. Tiles along U only.")
def splinters(h, w, metres):
    r = rng("wsp"); k = 4; hh = 256; L = Layers(hh * k, w * k, 5, wrap=True); n = 520; x = r.uniform(0, w, n); env = 60 + 120 * sat(0.5 + 0.4 * np.interp(x, np.arange(w), spectral(1 * 8, w, "wsp", beta=1.6, lo=2, hi=30)[0])); top = env * r.beta(1.4, 1.6, n) * 1.35; lean = r.normal(0, 0.07, n); z = r.uniform(0, 0.004, n)
    p0 = np.stack([x, np.full(n, hh + 4.0)], -1); p2 = np.stack([x + lean * top, hh - top], -1); p2[:, 1] = np.maximum(p2[:, 1], 4); p1 = (p0 + p2) / 2 + r.normal(0, 2, (n, 2)); pal = ramp(r.random(n), [(0, "#a97c4e"), (0.4, "#c99e6b"), (0.8, "#dfbd8d"), (1, "#8a5f3a")]) * r.lognormal(0, 0.12, n)[:, None]
    m = p0[:, 1] < hh + 9
    strands(L, np.stack([p0, p1, p2], 1)[m] * k, r.uniform(8, 44, n)[m], np.stack([z, z, z], -1)[m], pal[m], profile=0.0009, taper=(1, 0.04)); zz, at, hit = L.done(0.0); hit[: k] = False
    al = shrink(hit.astype(F), k); c = shrink(at[..., :3] * hit[..., None], k) / np.maximum(al, 1e-3)[..., None]; c = bleed(c, al, 0.1); H = shrink(zz, k); gr = spectral(hh, w, "wsg", beta=0.8, lo=30, ay=8); c = c * (1 + 0.08 * gr)[..., None]
    if h != hh:
        rep = lambda q: np.repeat(q, h // hh, 0)
        al, c, H = rep(al), rep(c), rep(H)
    return dict(a=c, alpha=al, h=H, bump=0.5, height=norm01(H), ao=np.ones((h, w), F), smooth=np.full((h, w), 0.15, F), mask_scale=1)


@tset("char", "bld_char", "buildings", 1.0, smoothness=1.0, notes="Alligatored charcoal, grain along V, ash in the checks. For burned timber and ground scars. Mask B is height: glow embers where it is low.")
def char(h, w, metres):
    mid = spectral(h, w, "ch1", beta=1.6, lo=4, hi=60); fine = spectral(h, w, "ch2", beta=0.7, lo=80); fib = spectral(h, w, "ch3", beta=0.9, lo=30, hi=320, ay=12); wv = 0.008 * spectral(h, w, "ch4", beta=2, lo=3, hi=40); p = jitter_points(24, 26, "ch", jitter=0.30, hexa=True); d, i, v = worley(h, w, p, 1.0, 0.62, 2, wv * 0.7, wv * 0.35); e = d[..., 1] - d[..., 0]; r = rng("ch"); ck = smooth(0.0052, 0.0008, e)
    H = 0.0046 * smooth(0, 0.014, e) ** 0.6 + (r.normal(0, 0.10, (len(p), 2))[i[..., 0]] * v).sum(-1) * 0.6 + 0.0005 * mid + 0.00035 * fib + 0.0002 * fine; a = hexlin("#2a2827") * (r.lognormal(0, 0.16, len(p))[i[..., 0]] * (1 + 0.12 * fib + 0.1 * fine))[..., None]
    ash = smooth(0.7, 2.0, spectral(h, w, "ch5", beta=1.5, lo=6, hi=90) + 0.6 * ck); a = mix(a, hexlin("#77736e"), ash * 0.22); a = a * (1 - 0.6 * ck * (1 - ash))[..., None]
    return dict(a=a, h=H, bump=0.9, ao_radius=0.02, smooth=sat(0.30 + 0.07 * fib - 0.2 * ck - 0.15 * ash))
