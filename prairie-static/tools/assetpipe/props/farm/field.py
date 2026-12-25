"""Out in the field: round bale, stock tank, hay ring, tube gate, culvert, windmill."""
import numpy as np
from kit import *
import kit, paint
from kit import cur

# ---------------------------------------------------------------- round bale
@model('round_bale')
def round_bale(M):
    """1.5 m bale on its side, axis along X. Flat where it sits, widest a little below the middle. The ends are wound: one long band of straw spirals out from the core, each turn standing a finger proud of the next."""
    R, W2, yc = .772, .742, .748; n = S(40, 12); turns = 7 if D(0) else 3; r0 = .966; pitch = r0 / turns; TAU = 2 * np.pi
    def outline(t, k, x):
        """Point at angle t from the top, share k of the radius, at x along the axis."""
        t, k, x = np.broadcast_arrays(np.asarray(t, float), k, x); s, c = np.sin(t), np.cos(t); lump = 1 + .010 * noise3(np.stack([s * 2, c * 2, 0 * t], -1), 4) + .007 * noise3(np.stack([x * 3, s * 2.4, c * 2.4], -1), 5); y = yc + .775 * c * (1 - .012 * c) * k * lump; z = R * s * (1 + .010 * np.cos(2 * t)) * (1 + .012 * np.sin(3 * t + .7)) * k * lump; low = .012 + .10 * (1 - k); return np.stack([x, np.maximum(np.where(y < low, low - (low - y) * .10, y), 0), z], -1)
    t = np.linspace(0, TAU, n + 1); xs = np.array([-W2, -W2 + .035, -.36, .36, W2 - .035, W2]) if D(0) else np.array([-W2, 0, W2]); P = outline(t[:, None], np.where(np.abs(xs) > W2 - .01, r0, 1.0)[None], xs[None]); q = P[:, len(xs) // 2]; arc = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]); M.add('bale', grid(P, uv=np.stack(np.meshgrid(arc * 5 / arc[-1], xs + .8, indexing='ij'), -1), angle=60).paint('farm_netwrap').dirt(lambda v: .30 * np.exp(-np.maximum(v[:, 1], 0) / .16)))
    m = S(34, 12)
    for sgn in (-1, 1):
        rg = rng('bale', sgn); ph = rg.uniform(0, 6)
        def face(r, phi, lift):
            """x of the end face: bulging core, steps between turns that come and go along the spiral."""
            fade = np.clip((r0 - r) / .05, 0, 1); return sgn * (W2 + (.026 * np.cos(np.minimum(r, 1) * np.pi / 2) + (.010 + .020 * np.clip(.5 + .8 * noise3(np.stack([phi * .55 + ph, 0 * phi, 0 * phi], -1), 8), 0, 1)) * lift + .010 * noise3(np.stack([phi * .8, r * 5, 0 * r + ph], -1), 9)) * fade)
        for k in range(turns):
            tt = np.linspace(0, TAU, m + 1); phi = TAU * k + tt; f = phi / TAU * pitch; ri, ro = np.minimum(f, r0), np.minimum(f + pitch, r0); w = ro - ri; rows = ((ri, .5, 0), (ri + .10 * w, -.8, 0), (ro, .5, TAU)) if D(0) else ((ri, 0, 0), (ro, 0, TAU))
            if k == 0: rows = ((0 * ri + 1e-3, 0.0, 0),) + rows[1:]
            P = np.stack([outline(tt, r, face(r, phi + dp, l)) for r, l, dp in rows], 1); c = P[:, -1]; u = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(c, axis=0), axis=1))]) + rg.uniform(0, 1); M.add('bale', grid(P, uv=np.stack([np.stack([u, r * R + k * .31], 1) for r, _, _ in rows], 1), angle=50, flip=sgn > 0).paint('hay').dirt(lambda v: .25 * np.exp(-np.maximum(v[:, 1], 0) / .14)))
    if D(1): M.add('bale', *straw_fringe())
def straw_fringe():
    """Loose straw where the net ends and where the bale meets the ground: alpha cards, drawn as far as LOD1."""
    rg = rng('fringe'); out = []
    with use('farm_litter'):
        for k in range(16 if D(0) else 7):
            a = rg.uniform(0, 2 * np.pi) if k % 3 else np.pi + rg.uniform(-.55, .55); s = -1 if k % 2 else 1; y, z = .748 + .74 * np.cos(a), .75 * np.sin(a); y = max(y, .02); c = A(s * .745, y, z); w, l = rg.uniform(.10, .17), rg.uniform(.10, .20); d = norm(A(s * rg.uniform(.6, 1.1), np.cos(a) * .5 - .1 + (.45 if y < .1 else 0), np.sin(a) * .5)); side = norm(np.cross(d, A(s, 0, 0)) + 1e-3); out.append(card(c - d * .03, d, side, w, l, 'straw', rg.integers(0, 4), normal=A(s * .5, np.cos(a), np.sin(a))))
    return out
LITTER = {}
def card(o, d, side, w, l, kind, i, curl=0.0, parts=1, normal=None):
    """Alpha card that grows from o along d. Cells of the litter sheet are defined in textures.py (LITTER)."""
    import textures
    u0, v0, u1, v1 = textures.CELLS[kind][int(i) % len(textures.CELLS[kind])]; d, side = norm(d), norm(side); up = np.cross(side, d); P, U = [], []
    for k in range(parts + 1): t = k / parts; c = np.asarray(o, float) + d * l * t + up * curl * t * t * l; P.append([c - side * w / 2, c + side * w / 2]); U.append([(u0, v0 + (v1 - v0) * t), (u1, v0 + (v1 - v0) * t)])
    m = grid(np.array(P).transpose(1, 0, 2), uv=np.array(U).transpose(1, 0, 2), angle=80); t = m.uv[:, 1]; m.w = np.clip((t - v0) / (v1 - v0), 0, 1)
    if normal is not None: m.n[:] = norm(normal)
    return m

# ---------------------------------------------------------------- stock tank
@model('stock_tank_round', 'yard')
def stock_tank(M):
    """Nine-foot galvanised tank: swaged side sheets with lock seams, rolled pipe rim, float valve on a riser. The water is its own node."""
    R = 1.366; n = S(40, 14); prof = [(R - .004, .012), (R + .004, .0), (R + .010, .010), (R, .022)]
    for y in (.145, .285, .425): prof += [(R, y - .030), (R + .0095, y - .010), (R + .0095, y + .010), (R, y + .030)] if D(0) else ([(R, y - .03), (R + .0095, y), (R, y + .03)] if D(1) else [])
    prof += [(R, .570)]; rim = [(R + .016 * np.cos(a) + .017, .6015 + .0165 * np.sin(a)) for a in np.radians(np.linspace(-120, 200, 9 if D(0) else 5))] if D(1) else [(1.399, .59), (1.383, .618), (1.35, .60)]
    with use('farm_galvanised'):
        dent = lambda v: v + norm(v * [1, 0, 1]) * (.007 * noise3(np.concatenate([norm(v[:, [0, 2]]) * 2.6, v[:, 1:2] * 2.2], 1), 3) - .012 * np.exp(-((np.arctan2(v[:, 0], v[:, 2]) - 2.1) / .16) ** 2 - ((v[:, 1] - .33) / .14) ** 2))[:, None]; M.add('tank', lathe(prof + rim, n, angle=50).bend(dent, 50))
        M.add('tank', grid(np.stack([np.stack([(R - .004) * np.sin(t), 0 * t + y, (R - .004) * np.cos(t)], 1) for t in [np.linspace(0, 2 * np.pi, n + 1)] for y in (.60, .44)], 1), angle=60).bend(dent, 60))
        if D(1):
            for a in (20, 140, 260): M.add('tank', lathe([(q + .0022, y) for q, y in prof[3:]], 1, arc=1.5, a0=a - .75).bend(dent, 50), *([rivet(A(0, y, R + .0015), (0, 0, 1), .005).rot('y', a).bend(dent, 80) for y in np.linspace(.05, .55, 9)] if D(0) else []))
    with use('farm_tank_water'): t = np.arange(n) * 2 * np.pi / n; M.add('water', fan(np.stack([(R - .006) * np.sin(t), 0 * t + .505, (R - .006) * np.cos(t)], 1), (0, 1, 0)))
    M.node('water').pivot = A(0, .505, 0)
    # float valve: riser at the rim, bracket, arm, float
    if D(1):
        with use('farm_yard', 'galvold'):
            bx = plate(rrect(.17, .20, .012), .003).rot('x', -18).move(0, .575, R - .055); M.add('tank', bx, box(.16, .003, .12, 0, (0, .612, R - .06)))
            M.add('tank', tube(round_path([A(.03, .30, R - .02), A(.03, .57, R - .02), A(.03, .57, R - .14)], .02), .011, 7)); M.add('tank', tube(A((.03, .565, R - .13), (.03, .53, R - .33)).reshape(-1, 3), .004, 5))
        with use('farm_yard', 'orange'): M.add('tank', kit.dome(.05, .045, 10, 3, (.03, .505, R - .36)), kit.dome(.05, .02, 10, 2).scale(1, -1, 1).move(.03, .505, R - .36))

# ---------------------------------------------------------------- hay ring
@model('hay_ring', 'yard')
def hay_ring(M):
    """Three bolted sections of steel tube with slanted bars that keep the cows' heads in, sheet skirt below. Paint is rubbed off at neck height."""
    R = 1.198; tr = .0195; k = 3; step = 2 * np.pi / k; seg = S(11, 4); gap = .022; parts = []; rec = 'hayring'
    with use('farm_yard', 'hayring'):
        t = np.linspace(gap, step - gap, seg + 1); arc = lambda y, r=R: np.stack([r * np.sin(t), 0 * t + y, r * np.cos(t)], 1)
        for y in ((1.178, .52, .022) if D(1) else (1.178, .5)): parts.append(tube(arc(y), tr if y < 1.1 else .0215, 7 if y > .4 else 6, caps=False, lo=4))
        at = lambda a, y, r=R: A(r * np.sin(a), y, r * np.cos(a))
        for a in (gap, step - gap): parts.append(tube(np.array([at(a, .02), at(a, 1.18)]), tr, 7, caps=D(0), lo=4))
        bars = 5
        for i in range(bars): a = gap + (i + .32) / bars * (step - 2 * gap); b = a + .20; pts = np.array([at(a, .52), at((a + b) / 2, .85, R * .998), at(b, 1.178)]) if D(0) else np.array([at(a, .52), at(b, 1.178)]); parts.append(tube(pts, .0165, 6, caps=False, lo=3))
        ys = [.03, .20, .23, .26, .50] if D(0) else [.03, .5]; pr = lambda y: R - .004 + (.010 if abs(y - .23) < .01 else 0); P = np.stack([np.stack([pr(y) * np.sin(t), 0 * t + y, pr(y) * np.cos(t)], 1) for y in ys], 1); P[..., [0, 2]] *= (1 + .006 * noise3(P.reshape(-1, 3) * 3.1, 9).reshape(P.shape[:2]))[..., None]; parts += [grid(P, angle=60), grid(P * [.997, 1, .997], angle=60, flip=True)]
        if D(0):
            for y in (.12, .62, 1.06): a = 0.0; parts.append(box(.030, .045, .008, .002, tuple(at(gap * .2, y)[[0]]) + (y, R + .0))); parts.append(tube(np.array([at(-gap * 1.9, y), at(gap * 1.9, y)]), .006, 5)); parts.append(bolt(at(gap * 1.55, y), A(1, 0, -.02), .012)); parts.append(bolt(at(-gap * 1.55, y), A(-1, 0, .02), .012))
        one = join(parts)
        for i in range(k): M.add('ring', (one if i == 0 else one).rot('y', 120 * i + 17).bend(lambda v: v + A(0, 0, 0) + (norm(v * [1, 0, 1]) * (.012 * noise3(v * 1.1, 21))[:, None]), 50))
    M.dust = 1.25
paint.RECIPES['hayring'] = lambda c: hayring_paint(c)
def hayring_paint(c):
    d = paint.enamel(c, '#4f6f5b', gloss=.44, chalk=.7, wear=1.1, chips=1.2, rust=.8, dust=.4); rub = paint.sat(np.exp(-((c.y - 1.16) / .055) ** 2) * 1.0 + .85 * np.exp(-((c.y - .55) / .04) ** 2) + .35 * ((c.y > .56) & (c.y < 1.1))) * paint.sat(.62 + .9 * c.noise(6, 21) + .3 * c.noise(40, 22)); a = paint.mix(c.fill('#8c857b') * (1 + .08 * c.along(80, 2))[:, None], paint.rust_colour(c), paint.sat(.35 + .6 * c.noise(9, 23))); d['a'] = paint.mix(d['a'], a, rub); d['m'] = d['m'] * (1 - rub) + .55 * rub; d['s'] = d['s'] * (1 - rub) + .48 * rub; low = paint.sat(1.25 * np.exp(-c.y / .07) * (.8 + .7 * c.noise(8, 24))); d['a'] = paint.mix(d['a'], paint.rust_colour(c, 3), low); d['m'] *= 1 - low; return d

# ---------------------------------------------------------------- tube gate
@model('farm_gate', 'yard')
def farm_gate(M):
    """Sixteen-foot tube gate between two pipe posts. Node leaf turns about the hinge pins at the post on the left (file +X). The latch end has sagged a little and a lower rail was once hit by a bumper."""
    px, pr = 2.392, .0565; hx = px - pr - .030; lx = -px + pr + .040; y0, y1 = .215, 1.292
    with use('farm_galvanised'):
        for s in (1, -1): M.add('posts', tube(np.array([A(s * px, -.25, 0), A(s * px, 1.338, 0)]), pr, 14, caps=False, lo=6), dome(pr + .003, .020, S(14, 6), 2, (s * px, 1.336, 0)))
    with use('farm_yard', 'rust'):
        for y in (.42, 1.10):
            M.add('posts', cyl(pr + .005, .055, 14, c=(px, y - .035, 0), cap0=D(0), cap1=D(0)), beam(A(px - pr, y - .035, 0), A(hx - .014, y - .035, 0), .030, .012) if D(0) else None, cyl(.0095, .085, 7, c=(hx, y - .005, 0)) if D(1) else None)
        if D(0): M.add('posts', *[bolt(A(px + pr + .004, y - .035, 0), (1, 0, 0), .014) for y in (.42, 1.10)])
    sag = lambda x: -.024 * np.clip((hx - x) / (hx - lx), 0, 1) ** 1.3
    def rail(y, bow=0.0):
        xs = np.linspace(hx - .062, lx + .03, S(9, 2) if bow or D(0) else 2); d = np.exp(-((xs - .55) / .42) ** 2); return np.stack([xs, y + sag(xs) - .35 * bow * d, -bow * d], 1)
    leaf = []
    with use('farm_galvanised'):
        c = .11; frame = round_path([A(hx - .06, y0 + sag(hx), 0), A(lx, y0 + sag(lx), 0), A(lx, y1 + sag(lx), 0), A(hx - .06, y1 + sag(hx), 0)], c, 22); frame[:, 1] += 0
        leaf.append(tube(frame, .0225, 8, caps=False, lo=5, up=(0, 0, 1))); leaf.append(tube(np.array([A(hx - .06, y0 - .02, 0), A(hx - .06, y1 + .02, 0)]), .0235, 8, lo=5))
        for y, b in ((.375, .034), (.535, .012), (.715, 0), (.905, 0)) + (((1.095, 0),) if D(1) else ()): leaf.append(tube(rail(y, b), .0205, 7, caps=False, lo=4))
        for i, x in enumerate(np.linspace(hx - .06, lx, 6)[1:-1]): leaf.append(box(.036, y1 - y0, .0045, .001, (x, (y0 + y1) / 2 + sag(x), .0225)) if D(1) else box(.036, y1 - y0, .004, 0, (x, (y0 + y1) / 2 + sag(x), .0225), 'yY'))
    with use('farm_yard', 'rust'):
        for y in (.42, 1.10): leaf.append(tube(np.stack([hx + .0185 * np.cos(np.linspace(0, 2 * np.pi, S(9, 5) + 1)[:-1]), np.full(S(9, 5), y + .012), .0185 * np.sin(np.linspace(0, 2 * np.pi, S(9, 5) + 1)[:-1])], 1), .007, 5, closed=True, lo=3)) if D(1) else None; leaf.append(tube(np.array([A(hx - .016, y + .012, 0), A(hx - .10, y + .012, 0)]), .009, 6, lo=3) if D(1) else None)
        if D(1): leaf.append(chain(hang(A(lx + .02, 1.02 + sag(lx), .02), A(lx - .035, .93, .030), .10, 8), .017)); M.add('posts', tube(np.stack([-px + (pr + .008) * np.cos(np.linspace(0, 2 * np.pi, S(11, 6) + 1)[:-1]), .93 + .01 * np.sin(np.linspace(0, 2 * np.pi, S(11, 6) + 1)[:-1]), (pr + .003) * np.sin(np.linspace(0, 2 * np.pi, S(11, 6) + 1)[:-1])], 1), .0055, 5, closed=True, lo=3))
    if D(1):
        with use('farm_yard', 'signwhite', 3.0): leaf.append(box(.36, .235, .0025, .0008, (.92, .982 + sag(.92), .0275)))
        with use('farm_yard', 'galvold'): leaf += [bolt(A(.92 + sx * .155, .982 + sag(.92) + sy * .095, .0287), (0, 0, 1), .007) for sx in (-1, 1) for sy in (-1, 1)]
        M.decal(paint.lettering([('PLEASE', .040), ('CLOSE GATE', .062)], .35, .225, 1400, '#7d1f18', pad=.022, border=('#7d1f18', .006, .004)), (.92, .982 + sag(.92), .0287), (0, 0, 1), (0, 1, 0), .35, .225, depth=.004, nodes=['leaf'], worn=.25)
    M.node('posts'); M.node('leaf', (hx, 0, 0)); M.add('leaf', *leaf); M.dust = 1.1
def chain(path, link=.02, r=None):
    """Welded chain along a path: every second link turned a quarter. A plain bar further away."""
    p = np.asarray(path, float); L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]); r = r or link * .16
    if cur.lod: return tube(p[:: max(1, len(p) // 3)] if len(p) > 4 else p, r * 1.7, 4, caps=False)
    n = max(2, int(L[-1] / (link * 1.35))); q = np.stack([np.interp(np.linspace(0, L[-1], n + 1), L, p[:, i]) for i in range(3)], 1); out = []; o = np.array([(link * .42 * sx, link * (.42 * sy)) for sx, sy in ((-1, -1), (0, -1.9), (1, -1), (1, 1), (0, 1.9), (-1, 1))])
    for i in range(n): a, b = q[i], q[i + 1]; ring = tube(np.column_stack([o[:, 0], o[:, 1] + np.linalg.norm(b - a) / 2, 0 * o[:, 0]]), r, 4, closed=True, lo=4); out.append(ring.rot('y', 90 * (i % 2) + 12).place(a, b))
    return join(out)

# ---------------------------------------------------------------- culvert
@model('culvert_pipe', 'yard')
def culvert(M):
    """Corrugated steel pipe under a field entrance. The +Z end carries the flared mouth, the other one is cut square and was bent by a grader. Silt lies in the bottom."""
    r, d, pitch = .322, .0062, .0675; L0, L1 = -1.095, .86; n = S(20, 10); k = int((L1 - L0) / pitch); cy = .378
    z = L0 + np.arange(k * 2 + 1) * pitch / 2 if D(0) else np.linspace(L0, L1, 5 if D(1) else 3); rr = r + d * np.cos(np.arange(len(z)) * np.pi) if D(0) else np.full(len(z), r + .002); t = np.linspace(0, 2 * np.pi, n + 1)
    def bent(v): q = v.copy(); a = np.arctan2(v[:, 0], v[:, 1] - cy); f = np.clip((-v[:, 2] - .66) / .43, 0, 1) ** 1.6; q[:, 1] -= f * .075 * np.exp(-((a - .5) / .55) ** 2); q[:, 0] -= f * .03 * np.exp(-((a - .6) / .5) ** 2); return q
    def pipe(rad, zz, out=True, angle=80, along=False): P = np.stack([np.stack([ra * np.sin(t), cy + ra * np.cos(t), 0 * t + q], 1) for ra, q in zip(rad, zz)], 1); q = np.broadcast_to((np.asarray(zz) - L0)[None], P.shape[:2]); v = np.broadcast_to((t * r)[:, None], P.shape[:2]); return grid(P, uv=np.stack([q, v], -1), angle=angle, flip=out)
    with use('corrugated_steel'):
        M.add('pipe', pipe(rr, z).bend(bent, 80)); st = 2 if D(0) else 1; M.add('pipe', pipe((rr - .004)[::st], z[::st], False).bend(bent, 80).dirt(.45))
    with use('farm_galvanised'):
        if D(1): e = [rr[0], rr[0] - .004]; M.add('pipe', pipe(e, [z[0], z[0] - .0002], False, 30).bend(bent, 30))
        zf, rf = ([L1 - .05, L1 - .035, L1 + .02, L1 + .045, 1.02, 1.075, 1.092, 1.099, 1.09, 1.07], [r + .0075, r + .012, r + .012, r + .006, .357, .3655, .372, .378, .3795, .374]) if D(0) else ([L1 - .05, L1 + .045, 1.085, 1.099, 1.085], [r + .008, r + .008, .366, .379, .366])
        M.add('pipe', pipe(rf, zf, True, 50), pipe([r - .004, r + .002, .362, .374], [L1 - .05, L1 + .04, 1.06, 1.07], False, 60) if D(1) else pipe([r, .37], [L1 - .05, 1.085], False, 60))
        if D(0): M.add('pipe', box(.055, .045, .055, .003, (r + .026, cy + .10, L1 - .008)), bolt(A(r + .036, cy + .124, L1 - .008), (0, 1, 0), .016))
    with use('dirt_dry'):
        w = np.linspace(-1, 1, 7 if D(0) else 3); zz = np.linspace(L0 + .015, 1.06, 9 if D(0) else 3); X, Z = np.meshgrid(w, zz, indexing='ij'); Y = .135 + .018 * noise3(np.stack([X * 3, Z * 2.2, 0 * Z], -1).reshape(-1, 3), 2).reshape(X.shape) - .020 * (1 - X * X); half = np.sqrt(np.maximum((r - .001) ** 2 - (cy - Y) ** 2, 0)) + np.interp(Z, [L1, 1.06], [0, .03]); M.add('pipe', grid(np.stack([X * half, Y, Z], -1), uv=np.stack([X * half, Z], -1), flip=True, angle=80).dirt(.6)) if D(1) else None
    M.dust = 1.3

# ---------------------------------------------------------------- windmill
@model('windmill_tower', 'yard', far=.5)
def windmill(M):
    """Water-pumping mill: 9.6 m four-leg angle tower, 2.4 m wheel of eighteen curved vanes, tail with a faded name. Node head turns about the mast (yaw), wheel spins
    about the shaft (local Z, faces +Z at yaw 0), tail hangs on the head. It rests turned by 45 degrees so that wheel and tail stay inside the footprint."""
    import tower as T; T.windmill(M)
