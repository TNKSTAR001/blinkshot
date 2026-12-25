"""The windmill: tower, head, wheel, tail."""
import numpy as np
from kit import *
import paint
from kit import cur

def windmill(M):
    B, Tp, Ht = 1.165, .165, 9.35; hub = A(0, 9.955, .40); at = lambda y: B + (Tp - B) * y / Ht                     # half width of the tower at height y
    with use('farm_galvanised'):
        corner = [(1, 1), (-1, 1), (-1, -1), (1, -1)]; levels = [0, 1.05, 2.75, 4.35, 5.85, 7.2, 8.35, Ht]
        for k, (sx, sz) in enumerate(corner):
            a, b = A(sx * at(-.02), -.02, sz * at(-.02)), A(sx * at(Ht), Ht, sz * at(Ht)); T = norm(b - a); X, Z = A(-sx, 0, 0), A(0, 0, -sz)
            side = X if sx * sz > 0 else Z; M.add('tower', angle_iron(a, b, .058, .006, side))
            if D(0): M.add('tower', *[box(.008, .20, .052, .001, tuple(A(sx * (at(y) + .004), y, sz * (at(y) - .030)))) for y in (3.6, 6.6)])
        for i, y in enumerate(levels[1:]):
            h = at(y); hw = h - .004
            if i == 6 and not D(1): continue
            for k in range(4):
                a, b = A(-hw, y, hw), A(hw, y, hw); g = angle_iron(a, b, .036, .0045, A(0, -1, 0)) if D(1) else box(2 * hw, .034, .006, 0, (0, y, hw), 'xX'); M.add('tower', g.rot('y', 90 * k))
                if D(0) and i in (0, 1): M.add('tower', *[bolt(A(s * (hw - .022), y - .016, hw + .002), (0, 0, 1), .010, False).rot('y', 90 * k) for s in (-1, 1)])
        for i in range(len(levels) - 1):
            y0, y1 = levels[i] + (.12 if i == 0 else 0), levels[i + 1]; h0, h1 = at(y0) - .012, at(y1) - .012
            if i == 0 or (cur.lod == 2 and i % 2 == 0): continue
            for k in range(4):
                for s in (-1, 1): M.add('tower', tube(np.array([A(-s * h0, y0, h0 - (.006 if s > 0 else -.003)), A(s * h1, y1, h1 - (.006 if s > 0 else -.003))]), .0058 if D(0) else .0075, 4 if D(0) else 3, caps=False).rot('y', 90 * k))
        # ladder up the leg at +x -z
        n = 20 if D(0) else 0
        for i in range(n): y = .75 + i * .385; h = at(y); M.add('tower', tube(np.array([A(h - .005, y, -h + .02), A(h - .005, y, -h + .30)]), .0085, 3, caps=False))
        if n: M.add('tower', tube(np.array([A(at(.75) - .005, .70, -at(.75) + .30), A(at(8.45) - .005, 8.45, -at(8.45) + .30)]), .009, 4, caps=False))
        # stub tower, mast pipe
        M.add('tower', tube(np.array([A(0, 8.35, 0), A(0, 9.78, 0)]), .036, 10, lo=5), box(.36, .012, .36, .002, (0, Ht + .004, 0)) if D(1) else None, box(.36, .012, .36, .002, (0, 8.36, 0), 'yY') if D(0) else None)
        # feet
    with use('concrete_aged'):
        for sx, sz in corner: M.add('tower', box(.30, .16, .30, .015, (sx * (B - .06), .02, sz * (B - .06)), 'y'))
    with use('farm_yard', 'oldboard', .8):
        y, w = 8.44, .50                                                                     # platform of four planks each way
        for i in range(4):
            for s in (-1, 1): x = s * (.20 + .15 * (i % 2)); z = i // 2; M.add('tower', (box(.135, .030, 1.02, .003, (x + s * .02, y, 0)) if z == 0 else box(.62 if False else 1.02, .030, .135, .003, (0, y - .032, x + s * .02))) if D(1) else (box(.29, .03, 1.02, 0, (s * .30, y, 0)) if i < 1 else None))
    with use('farm_yard', 'lumber'):
        M.add('tower', box(.045, 6.1, .040, .003, (0, 5.05, 0), 'yY') if D(1) else box(.045, 6.1, .04, 0, (0, 5.05, 0), 'yY'))                              # sucker rod
    with use('farm_yard', 'galvold'):
        M.add('tower', tube(np.array([A(0, 8.1, 0), A(0, 9.5, 0)]), .010, 5, caps=False) if D(0) else None, tube(np.array([A(0, 1.25, 0), A(0, 2.05, 0)]), .011, 5, caps=False))
        M.add('tower', lathe([(.085, 0), (.085, .30), (.095, .30), (.095, .33), (.045, .335), (.045, .42), (.036, .43), (.036, 1.18), (.047, 1.19), (.047, 1.27), (.013, 1.285)] if D(1) else [(.085, 0), (.085, .33), (.036, .34), (.036, 1.27), (.01, 1.28)], S(12, 6)), tube(round_path([A(0, .92, 0), A(0, .92, .20), A(0, .80, .24)], .05), .021, 7, lo=5) if D(1) else None)
        M.add('tower', tube(round_path([A(0, .56, 0), A(0, .56, -.95), A(0, .02, -.95)], .06), .017, 7, lo=4) if D(1) else None)
    head(M, hub)
    M.dust = .75

def head(M, hub):
    M.node('head', (0, 9.60, 0), None, ('y', 45)); M.node('wheel', hub, 'head'); M.node('tail', (0, 9.955, 0), 'head')
    with use('farm_yard', 'galvold'):
        body = rounded([(-.085, -.13, .02), (.085, -.13, .02), (.095, .10, .05), (.04, .175, .05), (-.04, .175, .05), (-.095, .10, .05)], True, 40)
        M.add('head', sweep(A((0, 9.955, -.17), (0, 9.955, -.15), (0, 9.955, .17), (0, 9.955, .19)).reshape(-1, 3), body, scale=[.84, 1, 1, .84], angle=45) if D(0) else box(.17, .29, .36, 0, (0, 9.97, 0)))
        M.add('head', cyl(.058, .24, 12, c=(0, 9.735, 0), lo=6), cyl(.042, .20, 10, 'z', c=(0, 9.955, .28), cap0=False, lo=5), cyl(.068, .03, 10, c=(0, 9.86, 0)) if D(0) else None)
        if D(1): M.add('head', beam(A(0, 9.90, -.10), A(0, 9.97, -.36), .05, .020), beam(A(.05, 10.03, .10), A(.22, 10.02, -.24), .022, .010) if D(0) else None)
    # wheel: hub, six pairs of arms, two rims, eighteen vanes in six sections
    R, r1, r2, z = 1.222, .56, 1.03, hub[2]; c = A(hub[0], hub[1], 0)
    with use('farm_yard', 'galvold'):
        M.add('wheel', cyl(.062, .20, 12, 'z', c=(0, hub[1], z), bev=.008, lo=6), cyl(.088, .022, 12, 'z', c=(0, hub[1], z + .055), lo=6) if D(1) else None, cyl(.088, .022, 12, 'z', c=(0, hub[1], z - .055)) if D(0) else None, dome(.03, .03, 8, 2).rot('x', 90).move(0, hub[1], z + .10) if D(0) else None)
    with use('farm_galvanised'):
        arm = lambda dz: tube(np.array([A(0, .05, z + dz), A(0, .80, z + dz * .55), A(0, r2 + .015, z + .005 + dz * .15)]) if D(0) else np.array([A(0, .05, z + dz), A(0, r2, z)]), .0085, 5, caps=False, lo=3)
        for k in range(6):
            for dz in ((.055, -.055) if D(1) else (0,)): M.add('wheel', arm(dz).rot('z', 60 * k + 10).move(*c))
        seg = S(36, 12)
        for rr, wd in ((r1, .024), (r2, .026)): t = np.linspace(0, 2 * np.pi, seg, endpoint=False); ring = np.stack([rr * np.cos(t), rr * np.sin(t) + hub[1], 0 * t + z - .030], 1); M.add('wheel', sweep(ring, circle(.5, 4, a0=45) * [.016, wd * 1.4] if D(1) else circle(.012, 3), closed=True, up=(0, 0, 1)))
        for k in range(18): M.add('wheel', vane(M, R, z).rot('z', 20 * k).move(*c))
    # tail: boom of two angles, truss rod, sheet with folded rim
    y = 9.955; z0, z1 = -.34, -1.725; hz, ht = .42, .60
    with use('farm_galvanised'):
        for dy in (.075, -.075): M.add('tail', angle_iron(A(.006 if dy > 0 else -.006, y + dy * .7, -.10), A(.0, y + dy * 1.6, -1.0), .026, .004, A(0, -np.sign(dy), 0)) if D(1) else (beam(A(0, y, -.1), A(0, y, -1.0), .03, .06) if dy > 0 else None))
        if D(0): M.add('tail', tube(np.array([A(0, y + .20, -.02), A(0, y + .26, -1.25)]), .005, 4, caps=False))
    with use('farm_yard', 'tailsheet', 1.5):
        out = A((z0 - .02, .165), (z0 - .30, .205), (z1, .315), (z1 - .0, -.315), (z0 - .30, -.205), (z0 - .02, -.165)).reshape(-1, 2) if False else np.array([(-.40, .150), (-.86, .185), (-1.70, .325), (-1.70, -.325), (-.86, -.185), (-.40, -.150)])
        s = plate(out, .003, .0005 if D(0) else 0).rot('y', -90)                                # plate x -> model z
        s = s.bend(lambda v: v + A(1, 0, 0) * (.012 * np.sin(v[:, 2:3] * 4.2) * (1 + 0 * v[:, 1:2]) + .010 * noise3(v * [0, 3, 3], 5)[:, None]), 40); M.add('tail', s.move(0, y, 0))
        if D(0):
            for a, b in ((A(0, y + .150, -.40), A(0, y + .325, -1.70)), (A(0, y - .150, -.40), A(0, y - .325, -1.70)), (A(0, y - .325, -1.70), A(0, y + .325, -1.70))): M.add('tail', beam(a, b, .012, .016, .002, A(1, 0, 0) * 0 + (0, 1, .1)).bend(lambda v: v + A(1, 0, 0) * (.012 * np.sin(v[:, 2:3] * 4.2) + .010 * noise3((v - A(0, y, 0)) * [0, 3, 3], 5)[:, None]), 30))
    for s in (1, -1): M.decal(paint.lettering([('VESPER', .185, '#8a2a20'), ('PUMP CO.', .092, '#2f3a42'), ('TOLLIVER', .060, '#2f3a42')], 1.06, .50, 420, stretch=1.15, track=.10), (0, y, -1.17), (s, 0, 0), (0, 1, 0), 1.06, .50, depth=.06, nodes=['tail'], worn=.62, opacity=.85)
@paint.recipe('tailsheet')
def tailsheet(c):
    """White paint that has mostly gone, bare zinc and a red border left near the folds."""
    import paint as P
    z = P.galv(c, .5, .2); e = P.enamel(c, '#c9c5b6', gloss=.3, chalk=.6, wear=.8, chips=0, dust=.2, peel=.42); keep = 1 - sstep(.45, .55, .5 + .5 * c.noise(4.2, 33, 4) + .18 * c.runs(24, 5)); d = {k: (P.mix(z[k], e[k], keep) if k != 'n' else z['n']) for k in z}; return d
def vane(M, R, z):
    """One sail: tapered sheet, curved across, pitched, clipped to both rims. Both faces, no rim."""
    ns, nl = (3, 2) if D(0) else (1, 1); rad = np.linspace(.40, R - .004, nl + 1); P = []
    for q in np.linspace(-1, 1, ns + 1):
        row = []
        for r in rad: f = (r - rad[0]) / (rad[-1] - rad[0]); w = .062 + .118 * f; pitch = np.radians(44 - 16 * f); u = q * w; camber = .030 * (1 - q * q) * (.5 + .5 * f); row.append(A(u * np.cos(pitch) + camber * np.sin(pitch), r, z - .015 + u * np.sin(pitch) - camber * np.cos(pitch)))
        P.append(row)
    P = np.array(P); g = grid(P, angle=70); return join([g, grid((g.v - g.n * .0014).reshape(P.shape) if len(g.v) == P.shape[0] * P.shape[1] else P, angle=70, flip=True)])
