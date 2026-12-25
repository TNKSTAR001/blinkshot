"""Tiled textures that only the farm props need: flat galvanised steel, net-wrapped hay, weathered pole wood, loose litter (paper, leaves, straw).
Uses the material artist's toolkit (tools/assetpipe/materials/ptex.py) read-only. Usage: textures.py <output folder> [names]"""
import os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(HERE, '../../materials'))
import numpy as np
from ptex import *
from buildings import rust, heads, grain, xy
F = np.float32; TEX = {}
def tex(name, metres, size=(1024, 1024), **kw):
    def deco(fn): TEX[name] = dict(fn=fn, metres=metres if isinstance(metres, tuple) else (metres, metres), size=size, **kw); return fn
    return deco

@tex('prop_farm_galv', .5, (512, 512))
def galv(h, w, metres):
    """Hot-dip galvanised sheet and angle: dull spangle, white rust in soft patches, a few rust freckles."""
    mx, my = metres; big, mid, fine = spectral(h, w, 'gv', 0, beta=2, lo=1.5, hi=10), spectral(h, w, 'gv', 1, beta=1.6, lo=6, hi=90), spectral(h, w, 'gv', 2, beta=.7, lo=90); r = rng('gv'); wx, wy = .002 * spectral(h, w, 'gv', 3, beta=1.5, lo=20, hi=200), .002 * spectral(h, w, 'gv', 4, beta=1.5, lo=20, hi=200); n = 44; d, i, _ = worley(h, w, jitter_points(n, n, 'gv', jitter=.5), mx, my, 2, wx, wy); k = i[..., 0]; tone = r.normal(0, 1, n * n)[k]; ang = r.uniform(0, np.pi, n * n)[k]; y, x = grid(h, w); feather = np.sin((x * np.cos(ang) + y * np.sin(ang)) * 1.15 + fine) ; edge = smooth(.0012, .0, d[..., 1] - d[..., 0])
    a = hexlin('#989c9d') * (1 + .10 * tone + .035 * feather + .05 * mid + .03 * fine)[..., None]; white = smooth(.35, 1.9, .8 * big + .7 * mid + .2 * fine); a = mix(a, hexlin('#c1c3bf'), white * .42); a = mix(a, hexlin('#7f7a70'), sat(.10 + .10 * mid + .08 * big)); fr = blur(smooth(1.75, 2.35, .95 * mid + .42 * fine + .45 * big), .8); rc, rh = rust(h, w, 'gv'); a = mix(a, a * hexlin('#a57c58') / .4, smooth(1.4, 2.7, .8 * mid + .6 * fine + .35 * big) * .45); a = mix(a, rc, fr * .8)
    return dict(a=a, h=.000012 * tone + .000010 * feather - .00003 * edge + .00003 * white * (1 + .4 * fine) + .00008 * fr + .00022 * big + .00005 * mid, metal=sat(.86 - .42 * white - .8 * fr), smooth=sat(.47 + .055 * tone - .17 * white - .22 * fr + .02 * fine), height=norm01(mid + white))

@tex('prop_farm_netwrap', 1.0, (1024, 1024))
def netwrap(h, w, metres):
    """Outside of a round bale: straw wound along U, pressed flat under two layers of white polyethylene net that has gone chalky. Net lines run along U."""
    r = rng('net'); S = 2; L = Layers(h * S, w * S, 5); n = 15000; big, mid = spectral(h, w, 'nt', 0, beta=2, lo=1.5, hi=12), spectral(h, w, 'nt', 1, beta=1.6, lo=6, hi=70); c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); a = r.normal(0, .20, n) + .12 * big[c[:, 1].astype(int) % h, c[:, 0].astype(int) % w]; wild = r.random(n) < .10; a[wild] = r.normal(0, .9, wild.sum()); ln = r.uniform(40, 330, n); d = np.stack([np.cos(a), np.sin(a)], -1); s = np.stack([-d[:, 1], d[:, 0]], -1); z = np.sort(r.uniform(0, .010, n)); rk = z / .010
    pal = ramp(r.random(n), [(0, '#6a5a3a'), (.3, '#8d794c'), (.6, '#a9935f'), (.85, '#bfa977'), (1, '#8b8654')]) * (r.lognormal(0, .13, n) * (.45 + .55 * rk ** .7))[:, None]; p1 = c + s * (r.normal(0, .05, n) * ln)[:, None]; strands(L, np.stack([c - d * ln[:, None] / 2, p1, c + d * ln[:, None] / 2], 1) * S, r.uniform(2.4, 7.5, n), np.stack([z - .001, z + .0008, z - .001], -1), pal, profile=.0010); zz, at, hit = L.done(-.003); straw = shrink(np.where(hit[..., None], at[..., :3], hexlin('#33291a')), S); H = shrink(zz, S); dep = norm01(H); straw *= .235 / lum(straw).mean(); straw = straw * (1 + .06 * mid + .05 * big)[..., None]
    N = Layers(h * S, w * S, 5); rows = 40; layers = 2; lines, zig = [], []                                # warp lines every 25 mm, knitted zigzag between neighbours
    for q in range(layers):
        off = r.uniform(0, h / rows); yy = [(k + .5) * h / rows + off + r.normal(0, 1.6) for k in range(rows)]; wob = [r.normal(0, 1.2, 9) for _ in range(rows)]; xs = np.linspace(0, w, 33)
        def at_(k, x): v = np.interp(x, np.linspace(0, w, 9), np.r_[wob[k % rows][:-1], wob[k % rows][0]]); return yy[k % rows] + v + (h if k >= rows else 0)
        for k in range(rows):
            if r.random() < .05: continue
            for x0, x1 in zip(xs[:-1], xs[1:]): lines.append(((x0, at_(k, x0)), ((x0 + x1) / 2, at_(k, (x0 + x1) / 2)), (x1, at_(k, x1))))
            m = 14; ph = r.uniform(0, w / m); 
            for j in range(m):
                x0 = j * w / m + ph
                if r.random() < .16: continue
                for a0, a1, k0, k1 in ((x0, x0 + w / m / 2, k, k + 1), (x0 + w / m / 2, x0 + w / m, k + 1, k)): sag = r.normal(0, 2.2, 2); zig.append(((a0, at_(k0, a0 % w)), ((a0 + a1) / 2 + sag[0], (at_(k0, a0 % w) + at_(k1, a1 % w)) / 2 + sag[1]), (a1, at_(k1, a1 % w))))
    ln = np.array(lines); zg = np.array(zig); strands(N, ln * S, np.full(len(ln), 1.9), np.full((len(ln), 3), .004), np.repeat(r.uniform(.35, .95, (len(ln), 1)), 3, 1), profile=.0006); strands(N, zg * S, np.full(len(zg), 1.4), np.full((len(zg), 3), .003), np.repeat(r.uniform(.25, .75, (len(zg), 1)), 3, 1), profile=.0004); nz, nat, nh = N.done(0); cov = shrink(np.where(nh, nat[..., 0], 0), S); near = blur(cov, 5)
    film = sat(.10 + .06 * mid + .05 * big); a = mix(straw, hexlin('#cfcdbb') * (1 + .06 * mid)[..., None], sat(cov * .74 + near * .16 + film)); press = sat(near * 2); H = H * .55 - .0016 * press + .0010 * cov
    return dict(a=a, h=H, bump=.55, ao=.45 + .55 * sat(dep ** .8 + .3 * press), smooth=sat(.14 + .10 * dep + .16 * cov), height=dep)

@tex('prop_farm_pole', (1.0, 2.0), (512, 1024))
def pole(h, w, metres):
    """Treated pine pole after thirty summers: silver-brown, long checks, old gaff scars. Grain along V, U wraps the pole."""
    mx, my = metres; X, Y = xy(h, w, metres); big = spectral(h, w, 'pl', 0, beta=2, lo=1.5, hi=8); long_ = spectral(h, w, 'pl', 1, beta=1.5, lo=10, hi=230, ay=26); fib = spectral(h, w, 'pl', 2, beta=.7, lo=60, ay=20); mid = spectral(h, w, 'pl', 3, beta=1.6, lo=4, hi=60, ay=4); a0, n0 = grain('rough_wood', X, Y, (1.0, 1.0), maps='an', turn=True, seed='pl'); g = lum(a0) / lum(a0).mean(); r = rng('pl')
    L = Layers(h * 2, w * 2, 5); n = 420; c = np.stack([r.uniform(0, w, n), r.uniform(0, h, n)], -1); ln = np.clip(r.lognormal(4.1, .75, n), 20, 620); wob = r.normal(0, .010, (n, 2)) * ln[:, None]; q = np.stack([c - np.stack([wob[:, 0], ln / 2], -1), c + np.stack([wob[:, 1], 0 * ln], -1), c + np.stack([-wob[:, 0], ln / 2], -1)], 1); strands(L, q * 2, np.clip(ln / 95, .9, 5.0) * 2, np.full((n, 3), .01), np.ones((n, 3)), profile=0, taper=(0.0, 0.0)); _, at, hit = L.done(0); chk = shrink(np.where(hit, 1.0, 0.0), 2); soft = blur(chk, 1.4, 4)
    kn = [(r.uniform(0, w), r.uniform(0, h), r.uniform(7, 15)) for _ in range(5)]; knot = np.zeros((h, w), F); y, x = grid(h, w)
    for kx, ky, kr in kn: d = np.hypot((x - kx + w / 2) % w - w / 2, ((y - ky + h / 2) % h - h / 2) * .62) / kr; knot = np.maximum(knot, smooth(1.2, .8, d + .15 * long_) * (.75 + .25 * np.cos(d * 14)))
    gaff = np.zeros((h, w), F)
    for _ in range(26): gx, gy, gl = r.uniform(0, w), r.uniform(0, h), r.uniform(6, 15); dx, dy = (x - gx + w / 2) % w - w / 2, (y - gy + h / 2) % h - h / 2; gaff = np.maximum(gaff, smooth(1.1, .5, np.hypot(dx / 2.4, (dy) / gl)) * r.uniform(.5, 1))
    t = sat(.55 + .05 * big + .10 * long_ + .07 * fib + .45 * (g - 1)); a = ramp(t, [(0, '#3d342b'), (.3, '#655848'), (.55, '#85786a'), (.8, '#a19688'), (1, '#b5ab9c')]); a = mix(a, hexlin('#6b5437'), smooth(.2, 1.9, mid + .5 * big) * .34); a = mix(a, hexlin('#4a3a2a'), knot * .6); a = mix(a, hexlin('#9a7f58'), gaff * .30); a = a * (1 - .86 * sat(1.25 * chk + .30 * soft))[..., None]; a *= .175 / lum(a).mean()
    return dict(a=a, h=-.0045 * soft + .0007 * long_ + .0006 * fib + .0010 * knot - .0022 * gaff + .002 * (g - 1) * .5, bump=1.0, ao_radius=.012, smooth=sat(.16 + .04 * long_ - .05 * soft), height=norm01(long_ - 2 * soft))

# ---------------------------------------------------------------- alpha sheet: leaves, straw, glass fibre
CELLS = dict(leaves=[(i / 4 + .004, .504, (i + 1) / 4 - .004, .996) for i in range(4)], straw=[(i / 4 + .004, .196, (i + 1) / 4 - .004, .496) for i in range(4)], wisp=[(i / 4 + .004, .004, (i + 1) / 4 - .004, .188) for i in range(4)])
@tex('prop_farm_litter', 1.0, (1024, 512), alpha=True)
def litter(h, w, metres):
    """Everything grows upward from the middle of the lower edge of its cell."""
    from PIL import Image, ImageDraw
    k = 4; W, H = w * k, h * k; r = rng('litter'); col = Image.new('RGB', (W, H), (92, 88, 48)); al = Image.new('L', (W, H), 0); hi = Image.new('L', (W, H), 90); dc, da, dh = ImageDraw.Draw(col), ImageDraw.Draw(al), ImageDraw.Draw(hi); C = lambda c, f: tuple(int(np.clip(x * f, 0, 255)) for x in c)
    def px(cell, x, y): u0, v0, u1, v1 = cell; return ((u0 + (u1 - u0) * (.5 + x)) * W, (1 - (v0 + (v1 - v0) * y)) * H)
    def poly(cell, pts, c, z): q = [px(cell, *p) for p in pts]; dc.polygon(q, fill=c); da.polygon(q, fill=255); dh.polygon(q, fill=z)
    def line(cell, pts, wd, c, z): q = [px(cell, *p) for p in pts]; dc.line(q, fill=c, width=wd, joint='curve'); da.line(q, fill=255, width=wd, joint='curve'); dh.line(q, fill=z, width=wd)
    def leaf(cell, p, a, l, wide, kind, c, z):
        t = np.linspace(0, 1, 15); half = (np.where(t < .28, np.sin(np.clip(t / .28, 0, 1) * np.pi / 2) ** .8, ((1 - t) / .72) ** .95) if kind == 'cotton' else np.sin(np.pi * t ** .8) ** .85) * wide * l * (1 + .06 * r.normal(0, 1, 15)); d, n = np.array([np.cos(a), np.sin(a)]), np.array([-np.sin(a), np.cos(a)]); cv = r.normal(0, .10); mid = [np.array(p) + d * l * q + n * cv * l * q * q for q in t]
        L_, R_ = [m + n * q for m, q in zip(mid, half)], [m - n * q for m, q in zip(mid, half)]; f = r.uniform(.82, 1.12); poly(cell, L_ + mid[::-1], C(c, f * 1.10), z); poly(cell, R_ + mid[::-1], C(c, f * .86), z - 14); line(cell, mid, 3, C(c, 1.35), z + 20)
        for q in (4, 6, 8, 10): line(cell, [mid[q - 1], L_[q + 1]], 1, C(c, 1.22), z + 8); line(cell, [mid[q - 1], R_[q + 1]], 1, C(c, 1.08), z - 4)
    greens = [(88, 104, 46), (76, 96, 44), (98, 106, 52), (112, 110, 58)]
    for i, cell in enumerate(CELLS['leaves']):
        kind = 'cotton' if i < 2 else 'elm'; bend = r.normal(0, .10); st = [np.array([bend * t * t, t * .72]) for t in np.linspace(0, 1, 9)]; line(cell, st, 16, (84, 70, 52), 120); tw = [(st, 1)]
        for t, s_ in ((.35, 1), (.52, -1), (.70, 1)): b = st[int(t * 8)]; e = b + np.array([s_ * .20, .17]); line(cell, [b, (b + e) / 2 + [0, .02], e], 9, (92, 77, 56), 110); tw.append(([b, (b + e) / 2 + [0, .02], e], .8))
        spots = [(st[k], a) for k, a in ((3, 2.7), (4, .3), (5, 2.5), (6, .55), (7, 2.2), (8, 1.25), (8, 1.9), (8, .7))] + [(t_[-1], (1.0 if t_[-1][0] > t_[0][0] else 2.1) + d_) for t_, _ in tw[1:] for d_ in (-.75, .0, .8)] + [(t_[1], (1.0 if t_[-1][0] > t_[0][0] else 2.1) + d_) for t_, _ in tw[1:] for d_ in (-1.3, 1.2)]
        r.shuffle(spots)
        for j, (p, a) in enumerate(spots): c = greens[r.integers(0, 4)]; c = c if r.random() > .10 else (150, 132, 62); l = r.uniform(.15, .22); a += r.normal(0, .25); q = np.array(p) + .035 * np.array([np.cos(a), np.sin(a)]); line(cell, [p, q], 4, C(c, .9), 120); leaf(cell, q, a, l, .42 if kind == 'cotton' else .26, kind, c, int(130 + 4 * j))
    def inside(q):
        out = []
        for p in q:
            if abs(p[0]) > .485 or p[1] > .985 or p[1] < 0: break
            out.append(p)
        return out if len(out) > 1 else [np.array([0, 0.0]), np.array([.01, .02])]
    for cell in CELLS['straw']:
        for j in range(70): a = np.pi / 2 + r.normal(0, .42); x = r.normal(0, .15); l = r.uniform(.35, 1.0); b = r.normal(0, .12); c = [(168, 146, 92), (190, 168, 112), (142, 121, 74), (204, 184, 130), (120, 104, 66)][r.integers(0, 5)]; d = np.array([np.cos(a), np.sin(a)]); n = np.array([-d[1], d[0]]); q = inside([np.array([x, 0]) + d * l * t + n * b * t * t for t in np.linspace(0, 1, 13)]); line(cell, q, int(r.integers(6, 15)), C(c, r.uniform(.6, 1.1) * (.7 + .3 * j / 70)), int(80 + 1.6 * j))
    for cell in CELLS['wisp']:
        for j in range(420): x = r.normal(0, .19); a = np.pi / 2 + r.normal(0, .8); l = r.gamma(2.2, .15); b = r.normal(0, .7); d = np.array([np.cos(a), np.sin(a)]); n = np.array([-d[1], d[0]]); f = r.uniform(.70, 1.02); y_ = r.uniform(0, .12); q = inside([np.array([x, y_]) + d * l * t + n * b * l * t * t for t in np.linspace(0, 1, 13)]); line(cell, q, int(r.integers(3, 8)), C((232, 226, 214), f), int(80 + .35 * j))
    g = lambda im: np.asarray(im, F).reshape(h, k, w, k, -1).mean((1, 3)) / 255
    a4, c4 = np.asarray(al, F) / 255, lin(np.asarray(col, F) / 255); aa = a4.reshape(h, k, w, k).mean((1, 3)); cc = (c4 * a4[..., None]).reshape(h, k, w, k, 3).mean((1, 3)) / np.maximum(aa, 1e-3)[..., None]; cc = bleed(cc, aa); hh = g(hi)[..., 0]; H_ = blur(hh, .8) * .004
    return dict(a=cc * (1 + .10 * spectral(h, w, 'lt', beta=1.2, lo=20, hi=200))[..., None], alpha=sat((aa - .5) * 1.5 + .5), h=H_, bump=.35, ao=.7 + .3 * hh, smooth=np.full((h, w), .22, F), height=hh)

def save(name, out):
    from ptex import Out
    s = TEX[name]; w, h = s['size']; d = s['fn'](h, w, s['metres'])
    if d.get('n') is None: d['n'] = normal_from_height(d['h'], *s['metres'], d.get('bump', 1.0))
    if d.get('ao') is None: d['ao'] = occlusion(d['h'], *s['metres'], d.get('ao_radius', .02))
    o = Out(out); o.albedo(name, np.clip(d['a'], 0, 1), d.get('alpha')); o.normal(name, d['n'], quality=80); o.mask(name, d.get('metal', 0.0), d['ao'], d['height'], d['smooth'], scale=2, levels=20); print(name, {k: f'{v / 1e3:.0f} kB' for k, v in o.log[name]['files'].items()}, o.log[name]['a'])
if __name__ == '__main__':
    out = sys.argv[1]; os.makedirs(out, exist_ok=True)
    for n in sys.argv[2:] or list(TEX): save(n, out)
