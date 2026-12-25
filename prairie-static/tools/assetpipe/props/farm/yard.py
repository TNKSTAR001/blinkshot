"""Farmyard: grain bin, fuel tank on its stand, propane tank, mailbox, yard light."""
import numpy as np
from kit import *
from kit import cur
import paint
from field import chain
from power import shaft

def arcpts(r, a0, a1, n, y): t = np.radians(np.linspace(a0, a1, n)); return np.stack([r * np.sin(t), np.full(n, y), r * np.cos(t)], 1)

# ---------------------------------------------------------------- grain bin
@model('grain_bin', 'yard', far=.35)
def grain_bin(M):
    """21 ft bolted bin: four rings of corrugated sheet with hat-section stiffeners, thirty-degree ribbed roof with a cap, two vents and a hatch, door at the front (+Z), caged ladder
    towards the left rear, unloading auger at the front left corner and a drying fan at the right rear, all inside the footprint because they sit on the diagonals."""
    R, pad, eave, top = 3.18, .17, 4.86, 6.52; n = S(48, 16)
    with use('concrete_aged'): M.add('bin', lathe([(3.345, -.12), (3.345, pad - .02), (3.325, pad)], n), fan(np.stack([3.325 * np.sin(t := np.arange(n) * 2 * np.pi / n), 0 * t + pad, 3.325 * np.cos(t)], 1), (0, 1, 0)))
    ring = (eave - pad) / 4
    with use('corrugated_steel'):
        for i in range(4):
            y0, y1 = pad + i * ring, pad + (i + 1) * ring; r = R - .004 * i; ys = [y0 - (.03 if i else 0), y1] if D(0) or True else [y0, y1]; t = np.linspace(0, 2 * np.pi, n + 1); P = np.stack([np.stack([r * np.sin(t), 0 * t + y, r * np.cos(t)], 1) for y in ys], 1); u, v = np.meshgrid(t * r, np.array(ys), indexing='ij'); M.add('bin', grid(P, uv=np.stack([v + .035 * i, u + 1.13 * i], -1), angle=60)) if D(1) or i == 0 else None
            if not D(1): t = np.linspace(0, 2 * np.pi, n + 1); M.nodes['bin'].lods[cur.lod].pop(); P = np.stack([np.stack([R * np.sin(t), 0 * t + y, R * np.cos(t)], 1) for y in (pad, eave)], 1); u, v = np.meshgrid(t * R, np.array([pad, eave]), indexing='ij'); M.add('bin', grid(P, uv=np.stack([v, u], -1), angle=60)); break
    with use('farm_galvanised'):
        k = 20; hat = A((-.062, 0), (-.034, 0), (-.026, .040), (.026, .040), (.034, 0), (.062, 0)).reshape(-1, 2) if D(0) else A((-.04, 0), (0, .045), (.04, 0)).reshape(-1, 2)
        if D(1):
            s = sweep(A((0, pad + .01, 0), (0, eave - .03, 0)).reshape(-1, 3), hat, up=(0, 0, 1), csect=False, caps=False, angle=20)
            for i in range(k):
                a = 360 / k * i + 9
                M.add('bin', s.move(0, 0, R + .004).rot('y', a))
                if D(0) and i in (0, 1, 2, 3, 18, 19, 17, 16): M.add('bin', *[bolt(A(x, y, R + .0065), (0, 0, 1), .014, False).rot('y', a) for y in (pad + ring, pad + ring * 2) for x in (-.048, .048)])
    # roof
    m = 24; ro, rt, ye = 3.345, .36, eave - .035; slope = lambda r: ye + (ro - r) * (top - ye) / (ro - rt)
    with use('farm_galvanised'):
        M.add('bin', lathe([(ro - .012, ye - .045), (ro, ye - .040), (ro, ye), (2.0, slope(2.0)), (rt, top)] if D(0) else [(ro, ye - .04), (ro, ye), (rt, top)], m if D(1) else 12, angle=20, share=m if D(1) else None).rot('y', 180 / m)) if D(1) else M.add('bin', lathe([(ro, ye - .04), (ro, ye), (rt, top)], 12, angle=20))
        if D(1):
            for i in range(m):
                a, b = A(0, ye + .004, ro - .01), A(0, top - .01, rt + .02); w, h = .030, .042; X = A(1, 0, 0); N = norm(np.cross(b - a, X)) * -1; N = N if N[1] > 0 else -N; q = [a - X * w, a - X * w * .45 + N * h, a + X * w * .45 + N * h, a + X * w]; e = [p + (b - a) for p in q]; M.add('bin', grid(np.stack([np.array(q), np.array(e)], 1), angle=20, flip=False).rot('y', 360 / m * i))
        M.add('bin', lathe([(.43, top - .03), (.45, top + .02), (.43, top + .045), (.36, top + .16), (.16, top + .245), (.0, top + .262)] if D(1) else [(.44, top - .02), (.40, top + .1), (0, top + .26)], S(24, 8), angle=50))
        if D(1):
            for a in (52, 232): M.add('bin', gooseneck(1.35, slope).rot('y', a))
            hx = 1.95; h = box(.58, .055, .60, .01, (0, 0, 0)).rot('x', 29).move(0, slope(hx) + .055, hx); M.add('bin', h.rot('y', 142.5), (box(.60, .10, .62, .004, (0, 0, 0), 'Yy').rot('x', 29).move(0, slope(hx) + .02, hx)).rot('y', 142.5))
        ladder(M, R, pad, eave, slope, 142.5)
    door(M, R, pad); auger_stub(M, R, pad); fan_house(M, R, pad)
    with use('farm_yard', 'binsign', 1.0):
        t = np.radians(np.linspace(-15.4, 15.4, S(9, 3))) ; P = np.stack([np.stack([(R + .052) * np.sin(t), 0 * t + y, (R + .052) * np.cos(t)], 1) for y in (3.62, 4.24)], 1); M.add('bin', grid(P, angle=70), grid(np.stack([P[:, 1], P[:, 1] * [.99, 1, .99]], 1), angle=30) if D(1) else None, grid(np.stack([P[:, 0] * [.99, 1, .99], P[:, 0]], 1), angle=30) if D(0) else None)
    M.decal(paint.lettering([('KETTERMAN', .30, '#23344a')], 1.68, .60, 420, stretch=1.12, track=.05), (0, 3.93, R + .05), (0, 0, 1), (0, 1, 0), 1.62, .58, depth=.3, worn=.42, opacity=.92)
    M.source([[x, 3.62, (R + .05)] for x in (-.7, .1, .62)], kind='rust', length=.2, width=.02); M.dust = .9
@paint.recipe('binsign')
def binsign(c): d = paint.enamel(c, '#c3bda9', gloss=.34, chalk=.7, wear=.9, chips=1.2, rust=.8, dust=.2); red = ((c.y < 3.70) | (c.y > 4.16)); d['a'] = paint.mix(d['a'], d['a'] * paint.hexlin('#c4584a') / .42, red * 1.0); return d
def gooseneck(r, slope):
    with use('farm_galvanised'): y = slope(r); return join([tube(round_path([A(0, y - .06, r), A(0, y + .34, r), A(0, y + .34, r + .30), A(0, y + .16, r + .30)], .13, 34), .125, 12, lo=6), lathe([(.20, 0), (.145, .02), (.128, .05)], S(12, 6)).rot('x', 29).move(0, y - .005, r)])
def ladder(M, R, pad, eave, slope, a):
    with use('farm_galvanised'):
        z = R + .20; y0, y1 = .55, eave + .30
        for s in (-1, 1): M.add('bin', box(.008, y1 - y0, .040, .001, (s * .205, (y0 + y1) / 2, z), '' if D(0) else 'yY').rot('y', a) if D(1) else box(.03, y1 - y0, .03, 0, (s * .205, (y0 + y1) / 2, z), 'yY').rot('y', a))
        if D(1):
            for y in np.arange(y0 + .12, y1, .305 if D(0) else .61): M.add('bin', tube(np.array([A(-.205, y, z), A(.205, y, z)]), .0105, 5, caps=False).rot('y', a))
            for y in (.8, 1.95, 3.1, 4.25): M.add('bin', *[box(.03, .035, .20, .002, (s * .205, y, R + .10), 'zZ').rot('y', a) for s in (-1, 1)])
            hoops = np.linspace(2.3, y1 - .08, 5 if D(0) else 3); t = np.radians(np.linspace(-118, 118, 11 if D(0) else 6)); c = z + .30; q = np.stack([.335 * np.sin(t), 0 * t, c + .335 * np.cos(t) * 1.0], 1); q = np.vstack([[-.205, 0, z], q, [.205, 0, z]])
            for y in hoops: M.add('bin', sweep(q + [0, y, 0], A((-.003, -.022), (.003, -.022), (.003, .022), (-.003, .022)).reshape(-1, 2), caps=False, angle=60).rot('y', a))
            for w in (-88, -44, 0, 44, 88): p = A(.330 * np.sin(np.radians(w)), 0, c + .330 * np.cos(np.radians(w))); M.add('bin', box(.034, y1 - .08 - 2.3, .005, .0005, (0, (2.3 + y1 - .08) / 2, 0), 'yY').rot('y', w).move(p[0], 0, p[2]).rot('y', a))
def door(M, R, pad):
    with use('farm_yard', 'galvold', 1.0):
        w, h, z = .74, 1.62, R + .035; y = pad + .32
        M.add('bin', plate([(-w / 2 - .09, y - .09), (w / 2 + .09, y - .09), (w / 2 + .09, y + h + .09), (-w / 2 - .09, y + h + .09)], .09, .004, [[(-w / 2, y), (w / 2, y), (w / 2, y + h), (-w / 2, y + h)]] if D(1) else (), back=False).move(0, 0, z - .015))
    with use('farm_yard', 'offwhite', 1.0):
        if D(1):
            for k in (0, 1):
                hh = h / 2 - .008; yy = y + h * (k * .5 + .25); M.add('bin', plate([(-w / 2 + .004, yy - hh / 2), (w / 2 - .004, yy - hh / 2), (w / 2 - .004, yy + hh / 2), (-w / 2 + .004, yy + hh / 2)], .022, .004, back=False).move(0, 0, z + .012)); M.stamp([A(s * (w / 2 - .07), yy + q * (hh / 2 - .07), z + .024) for s, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))] , kind='bead', r=.016, closed=True)
    with use('farm_yard', 'rust'):
        if D(0):
            for k in (0, 1): yy = y + h * (k * .5 + .25); M.add('bin', *[box(.075, .055, .012, .002, (s * (w / 2 + .01), yy + q * .25, z + .032)) for q in (-1, 1) for s in (1,)], tube(round_path([A(-w / 2 + .10, yy - .07, z + .02), A(-w / 2 + .10, yy - .07, z + .07), A(-w / 2 + .10, yy + .07, z + .07), A(-w / 2 + .10, yy + .07, z + .02)], .02, 45), .0075, 5, caps=False), beam(A(-w / 2 - .045, yy, z + .040), A(-w / 2 + .08, yy, z + .040), .028, .010))
    M.decal(paint.lettering([('DANGER', .055, '#f1ece0', .03), ('GRAIN CAN BURY YOU', .030, '#1b1a18'), ('LOCK OUT POWER FIRST', .030, '#1b1a18')], .36, .22, 900, bg='#c9a63a', border=('#1b1a18', .004, .004)), (.12, y + h * .75 + .10, z + .02), (0, 0, 1), (0, 1, 0), .34, .21, depth=.03, worn=.3); M.source([[x, y + h - .02, z + .02] for x in (-.3, .28)] + [[.38, y + h * .25 + .25, z + .02]], length=.5, width=.012)
def auger_stub(M, R, pad):
    a = 45
    with use('farm_yard', 'galvold'):
        M.add('bin', tube(np.array([A(0, .40, R - .05), A(0, .47, R + .86)]), .102, 14, lo=6).rot('y', a), box(.34, .34, .05, .006, (0, .42, R + .01)).rot('y', a) if D(1) else None)
        if D(0): M.add('bin', *[cyl(.112, .03, 14, 'z', c=(0, .44, R + q)).rot('x', 0).rot('y', a) for q in (.40,)])
    with use('farm_yard', 'red2'):
        M.add('bin', box(.27, .30, .30, .02, (0, .485, R + .98)).rot('y', a), sweep(np.array([A(0, .40, R + .98), A(0, .12 + pad * 0, R + 1.04)]), rrect(.22, .22, .02), scale=[1, .85], up=(0, 0, 1)).rot('y', a) if D(1) else None)
        if D(1): M.add('bin', box(.12, .32, .26, .02, (.20, .60, R + 1.0)).rot('y', a))
    with use('farm_yard', 'grey'):
        if D(1): M.add('bin', cyl(.095, .27, 14, 'x', .012, c=(.08, .79, R + 1.0), lo=6).rot('y', a), box(.09, .09, .10, .008, (.08, .90, R + 1.0)).rot('y', a) if D(0) else None, box(.22, .015, .20, 0, (.08, .69, R + 1.0)).rot('y', a))
    with use('farm_yard', 'rust'):
        if D(1): M.add('bin', *[beam(A(s * .20, .02, R + .62), A(s * .06, .42, R + .60), .035, .006).rot('y', a) for s in (-1, 1)])
def fan_house(M, R, pad):
    a = 218
    with use('farm_yard', 'blue', 1.0):
        t = np.radians(np.linspace(-70, 250, S(18, 7))); rr = np.linspace(.30, .44, len(t)); scroll = np.stack([rr * np.cos(t) , rr * np.sin(t)], 1); out = np.vstack([scroll, [(-.20, -.42)] if False else np.zeros((0, 2))]); z0 = R + .62; W = .36
        side = ccw(np.vstack([scroll, [[-.62, -.42 + .0], [-.62, -.10]]]))                                                                    # discharge runs towards the bin
        M.add('bin', plate(side, W, .006, back=True).rot('y', -90).move(0, .62, z0).rot('y', a))
        M.add('bin', sweep(np.array([A(0, .46, R - .02), A(0, .46, R + .06)]), rrect(.60, .36, .01), up=(0, 1, 0), caps=False).rot('y', a) if D(1) else None)
    with use('farm_yard', 'dark'):
        for s in (1,): M.add('bin', lathe([(.17, 0), (.155, -.02), (.02, -.05)], S(14, 6), angle=30).rot('z', -90).move(W / 2 + .003, .62, z0).rot('y', a))
    with use('farm_yard', 'galvold'):
        if D(1): M.add('bin', lathe([(.205, 0), (.21, .02), (.175, .035), (.165, .0)], S(16, 7)).rot('z', -90).move(W / 2 + .001, .62, z0).rot('y', a)); M.add('bin', *([tube(np.stack([np.full(17, W / 2 + .035), .62 + q * np.sin(np.linspace(0, 2 * np.pi, 17)), z0 + q * np.cos(np.linspace(0, 2 * np.pi, 17))], 1), .003, 3, caps=False).rot('y', a) for q in (.06, .11, .16)] if D(0) else []))
    with use('farm_yard', 'grey'):
        if D(1): M.add('bin', cyl(.10, .30, 14, 'x', .012, c=(-W / 2 - .17, .62, z0), lo=6).rot('y', a), box(.10, .07, .12, .008, (-W / 2 - .17, .74, z0)).rot('y', a) if D(0) else None)
    with use('farm_yard', 'rust'):
        for s in (-1, 1): M.add('bin', box(.05, .20, .70, .004, (s * .14, .10, z0 + .02)).rot('y', a))
        if D(1): M.add('bin', box(.26, .02, .30, .002, (-W / 2 - .16, .51, z0)).rot('y', a), box(.04, .50, .04, .002, (-W / 2 - .24, .26, z0)).rot('y', a))

# ---------------------------------------------------------------- fuel tank on its stand
@model('fuel_tank_stand', 'yard')
def fuel_tank(M):
    """300 gallon farm tank, axis along Z, on a bolted angle-iron stand. Valve, filter and hose at the front end (+Z); the nozzle hangs on the leg."""
    r, L, cy = .475, 1.62, 2.31; n = S(28, 10); e = .075
    with use('farm_yard', 'tanksilver', 1.0):
        prof = [(.02, -L / 2 - .010), (.24, -L / 2 - .008), (r - .05, -L / 2 + .012), (r - .012, -L / 2 + .03), (r, -L / 2 + .05), (r, 0), (r, L / 2 - .05), (r - .012, L / 2 - .03), (r - .05, L / 2 - .012), (.24, L / 2 + .008), (.02, L / 2 + .010)] if D(0) else [(.02, -L / 2), (r - .03, -L / 2 + .01), (r, -L / 2 + .06), (r, L / 2 - .06), (r - .03, L / 2 - .01), (.02, L / 2)]
        M.add('tank', lathe(prof, n, angle=60).rot('x', 90).move(0, cy, 0))
        M.stamp([A(r * np.sin(t), cy + r * np.cos(t), z) for t in np.linspace(0, 2 * np.pi, 60)] if False else [np.array([A(r * np.sin(t), cy + r * np.cos(t), z) for t in np.linspace(0, 2 * np.pi, 64)]) for z in (-L / 2 + .055, L / 2 - .055)], kind='weld', r=.007); M.stamp(np.array([A(r * np.sin(2.2), cy + r * np.cos(2.2), z) for z in (-L / 2 + .06, L / 2 - .06)]), kind='weld', r=.006)
    with use('farm_yard', 'galvold'):
        if D(1): M.add('tank', cyl(.036, .10, 10, c=(0, cy + r + .02, .42), lo=6), cyl(.050, .045, 10, c=(0, cy + r + .075, .42), bev=.006, lo=6), tube(np.array([A(0, cy + r - .02, -.46), A(0, cy + r + .055, -.46)]), .021, 8, lo=5), lathe([(.045, 0), (.048, .012), (.03, .038), (.0, .045)], S(10, 6)).move(0, cy + r + .045, -.46))
    # stand
    b, tz, y1 = .53, .62, cy - .30; bz = .84; leg = []
    with use('farm_yard', 'red2'):
        for sx in (-1, 1):
            for sz in (-1, 1):
                a_, b_ = A(sx * b, 0, sz * bz), A(sx * .37, y1 + .06, sz * tz); X, Z = A(-sx, 0, 0), A(0, 0, -sz); leg.append(angle_iron(a_, b_, .052, .006, X if sx * sz > 0 else Z)); leg.append(box(.11, .010, .11, .002, (sx * (b - .012), .006, sz * (bz - .012))) if D(1) else None)
        lerp_ = lambda y: (b + (.37 - b) * y / (y1 + .06), bz + (tz - bz) * y / (y1 + .06))
        for y in ((.42, 1.86) if D(1) else (1.86,)):
            x, z = lerp_(y)
            for s in (-1, 1): leg.append(beam(A(-x + .01, y, s * (z - .012)), A(x - .01, y, s * (z - .012)), .006, .045, .001)); leg.append(beam(A(s * (x - .012), y, -z + .01), A(s * (x - .012), y, z - .01), .006, .045, .001))
        if D(1):
            for s in (-1, 1):
                (x0, z0), (x1, z1) = lerp_(.45), lerp_(1.83)
                leg.append(beam(A(s * (x0 - .016), .45, -z0), A(s * (x1 - .016), 1.83, z1), .005, .034, 0)); leg.append(beam(A(s * (x0 - .022), .45, z0), A(s * (x1 - .022), 1.83, -z1), .005, .034, 0)); leg.append(beam(A(-x0, .45, s * (z0 - .016)), A(x1, 1.83, s * (z1 - .016)), .005, .034, 0)); leg.append(beam(A(x0, .45, s * (z0 - .022)), A(-x1, 1.83, s * (z1 - .022)), .005, .034, 0))
        t = np.radians(np.linspace(128, 232, S(9, 4)))
        for z in (-tz + .02, tz - .02): q = np.stack([(r + .006) * np.sin(t), cy + (r + .006) * np.cos(t), 0 * t + z], 1); leg.append(sweep(q, A((-.028, -.005), (.028, -.005), (.028, .005), (-.028, .005)).reshape(-1, 2), up=(0, -1, 0), caps=D(0), angle=60)); leg.append(beam(A(-.37, y1 + .05, z), A(.37, y1 + .05, z), .05, .05, .002)); leg += [box(.045, .13, .012, .002, (s * .33, y1 + .115, z)) for s in (-1, 1)] if D(0) else []
        if D(0):
            for sx in (-1, 1):
                for sz in (-1, 1):
                    for y in (.42, 1.86): x, z = lerp_(y); leg.append(bolt(A(sx * (x - .02), y, sz * (z - .007)), (0, 0, sz), .012)); leg.append(bolt(A(sx * (x - .007), y, sz * (z - .02)), (sx, 0, 0), .012))
    M.add('tank', *leg)
    zf = L / 2
    with use('farm_yard', 'galvold'):
        if D(1): M.add('tank', tube(round_path([A(0, cy - .36, zf - .02), A(0, cy - .36, zf + .055), A(0, cy - .60, zf + .055)], .03), .017, 7, lo=5), cyl(.034, .055, 8, c=(0, cy - .45, zf + .055)) if D(0) else None, box(.012, .012, .11, .002, (0, cy - .43, zf + .08)) if D(0) else None)
    with use('farm_yard', 'offwhite'):
        if D(1): M.add('tank', cyl(.046, .15, 12, c=(0, cy - .69, zf + .055), bev=.008, lo=6), cyl(.055, .035, 12, c=(0, cy - .60, zf + .055), lo=6) if D(0) else None)
    with use('farm_yard', 'hose'):
        if D(1): M.add('tank', tube(smooth_path([A(0, cy - .77, zf + .055), A(.03, cy - 1.0, zf + .075), A(.16, .72, zf + .10), A(.28, .30, zf + .105), A(.40, .45, zf + .10), A(.455, .95, zf + .07), A(.452, 1.21, zf + .05)], 5), .0145, 7, lo=4, caps=False))
    with use('farm_yard', 'alu'):
        if D(1): M.add('tank', tube(round_path([A(.452, 1.20, zf + .05), A(.452, 1.37, zf + .05), A(.40, 1.46, zf + .055), A(.36, 1.44, zf + .06)], .03, 30), .016 if D(0) else .016, 7, lo=4)); M.add('tank', beam(A(.455, 1.20, zf + .074), A(.455, 1.36, zf + .078), .012, .016) if D(0) else None, tube(round_path([A(.452, 1.21, zf + .062), A(.452, 1.20, zf + .098), A(.452, 1.35, zf + .098), A(.452, 1.36, zf + .06)], .02, 45), .004, 4) if D(0) else None)
    with use('farm_yard', 'rust'):
        if D(1): M.add('tank', beam(A(.40, 1.47, zf - .16), A(.40, 1.47, zf + .06), .03, .006))
    for s in (1, -1): M.decal(paint.lettering([('DIESEL', .20, '#8d2a20')], 1.0, .30, 600, stretch=1.25, track=.12), (s * r, cy + .02, 0), (s, 0, 0), (0, 1, 0), .98, .29, depth=.14, worn=.30)
    M.decal(paint.lettering([('FARM USE', .062, '#23211e'), ('ONLY', .062, '#23211e')], .36, .20, 800, stencil=True), (0, cy + .14, zf), (0, 0, 1), (0, 1, 0), .36, .20, depth=.05, worn=.35)
    M.decal(paint.lettering([('FLAMMABLE', .034, '#f2efe6')], .24, .08, 900, bg='#9c2a1e'), (0, cy - .08, zf), (0, 0, 1), (0, 1, 0), .24, .08, depth=.05, worn=.3)
    M.source([[.0, cy + r, .42]], kind='fuel', length=.9, width=.05, amount=.9); M.source([[s * x, cy + .30, z] for s in (-1, 1) for x in (.36,) for z in (-.6, -.1, .3, .62)], length=.5, width=.02); M.source([[0, cy - .33, zf + .05]], kind='fuel', length=.3, width=.05)
paint.PAINTS['tanksilver'] = dict(col='#b4b2a6', gloss=.40, chalk=.6, wear=.5, chips=1.1, rust=.9); paint.RECIPES['tanksilver'] = lambda c: paint.enamel(c, **paint.PAINTS['tanksilver'])

# ---------------------------------------------------------------- propane tank
@model('propane_tank', 'yard')
def propane(M):
    """500 gallon tank, axis along Z, dome over the valves, feet on concrete blocks. The regulator and riser are at the front end."""
    r, L, cy = .478, 2.97, .80; n = S(28, 10); k = 7 if D(0) else 3; a = np.radians(np.linspace(0, 90, k)); cap = [(r * np.sin(q), .245 * np.cos(q)) for q in a]; prof = [(x, -L / 2 + .245 - y) for x, y in cap] + ([(r, -.5), (r, .5)] if D(0) else []) + [(x, L / 2 - .245 + y) for x, y in cap[::-1]]
    with use('farm_yard', 'propanewhite', 1.1): M.add('tank', lathe(prof, n, angle=60).rot('x', 90).move(0, cy, 0))
    M.stamp([np.array([A((r + .001) * np.sin(t), cy + (r + .001) * np.cos(t), z) for t in np.linspace(0, 2 * np.pi, 64)]) for z in (-L / 2 + .25, L / 2 - .25)], kind='weld', r=.009); M.stamp(np.array([A(r * np.sin(-.55), cy + r * np.cos(-.55), z) for z in (-L / 2 + .26, L / 2 - .26)]), kind='weld', r=.007)
    with use('farm_yard', 'propanewhite', 1.0):
        M.add('tank', lathe([(.185, -.05), (.185, .13), (.172, .165), (.13, .195), (.0, .215)] if D(1) else [(.18, -.05), (.18, .15), (0, .21)], S(20, 8), angle=45).move(0, cy + r - .010, -.10), lathe([(.195, 0), (.195, .02), (.186, .022)], S(20, 8)).move(0, cy + r + .055, -.10) if D(0) else None, box(.05, .02, .03, .003, (0, cy + r + .09, -.10 + .192)) if D(0) else None)
    with use('farm_yard', 'greyfoot', .8):
        for z in (-.92, .92):
            for s in (-1, 1): M.add('tank', plate([(s * .10, .185), (s * .33, .185), (s * .36, cy - .28), (s * .20, cy - .405)][::1 if s > 0 else -1], .012, .002).move(0, 0, z)); M.add('tank', box(.24, .012, .10, .002, (s * .215, .180, z))) if D(1) else None
    with use('concrete_aged'):
        for z in (-.92, .92): M.add('tank', box(.92, .235, .40, .012, (0, .058, z), 'y'))
    with use('farm_yard', 'copper'):
        if D(1): M.add('tank', tube(smooth_path([A(.02, cy + r + .02, .10), A(.04, cy + r + .015, .4), A(.10, cy + r - .03, 1.0), A(.16, cy + .33, 1.36), A(.17, cy - .05, 1.47), A(.17, .42, 1.42), A(.17, -.02, 1.40)], 4), .0065, 5, lo=3, caps=False))
    with use('farm_yard', 'greyreg'):
        if D(1): M.add('tank', cyl(.052, .026, 12, 'z', c=(.17, cy - .02, 1.462), lo=6), cyl(.028, .05, 10, 'z', c=(.17, cy - .02, 1.475), lo=5))
    M.decal(paint.lettering([('PROPANE', .155, '#24405e'), ('FLAMMABLE GAS   NO SMOKING', .044, '#9a2b20')], 1.35, .36, 560, stretch=1.2, track=.08), (r, cy + .06, .0), (1, 0, 0), (0, 1, 0), 1.35, .36, depth=.12, worn=.32); M.decal(paint.lettering([('PROPANE', .155, '#24405e'), ('FLAMMABLE GAS   NO SMOKING', .044, '#9a2b20')], 1.35, .36, 560, stretch=1.2, track=.08), (-r, cy + .06, .0), (-1, 0, 0), (0, 1, 0), 1.35, .36, depth=.12, worn=.32)
    M.decal(paint.lettering([('SERIAL 41-0926', .012, '#26241f'), ('500 WG  250 PSI', .012, '#26241f')], .13, .07, 1400, font='mono', bg='#a9a79c'), (0, cy + .20, L / 2 - .05), (0, 0, 1), (0, 1, 0), .13, .07, depth=.10, worn=.2)
    M.source([[s * .184, cy + r + .05, -.10 + z] for s in (-1, 1) for z in (-.1, .02, .1)], length=.55, width=.028, amount=.85); M.source([[s * (r - .02), cy + .02, z] for s in (-1, 1) for z in (-1.2, 1.19)], length=.35, width=.02, amount=.6); M.dust = 1.0
paint.PAINTS['propanewhite'] = dict(col='#c9c6ba', gloss=.46, chalk=.5, wear=.4, chips=.22, rust=.8, dust=.45); paint.RECIPES['propanewhite'] = lambda c: paint.enamel(c, **paint.PAINTS['propanewhite']); paint.PAINTS['greyfoot'] = dict(col='#a9a79c', gloss=.35, chalk=.6, wear=1.1, chips=1.5, rust=.9, dust=.6); paint.RECIPES['greyfoot'] = lambda c: paint.enamel(c, **paint.PAINTS['greyfoot']); paint.PAINTS['greyreg'] = dict(col='#7f8580', gloss=.4); paint.RECIPES['greyreg'] = lambda c: paint.enamel(c, **paint.PAINTS['greyreg'])

# ---------------------------------------------------------------- mailbox
@model('mailbox_post', 'yard')
def mailbox(M):
    """Large rural box on a cedar post with a tube for the county weekly under it. The door is at the front (+Z), the flag on the side a carrier sees on the right (file +X); node flag turns about X, 0 = down, -90 = up."""
    w, h, L = .245, .165, .485; y0 = 1.022; zc = .012; k = S(14, 5); a = np.radians(np.linspace(0, 180, k + 1)); sec = np.vstack([[(w / 2, 0)], np.stack([w / 2 * np.cos(a), h + w / 2 * np.sin(a)], 1), [(-w / 2, 0)]])
    with use('farm_yard', 'mailgrey', 2.2):
        M.add('box', sweep(A((0, y0, zc - L / 2), (0, y0, zc + L / 2)).reshape(-1, 3), sec, up=(0, 1, 0), caps=False, angle=50), plate(sec, .004, .001 if D(0) else 0).move(0, y0, zc - L / 2 - .002)); door = plate(ccw(sec * [1.02, 1.012]), .012, .003 if D(0) else 0).move(0, y0 - .002, zc + L / 2 + .003)
        M.add('box', box(.022, .045, .012, .003, (0, y0 + h + w / 2 - .012, zc + L / 2 + .016)) if D(0) else None, tube(round_path([A(-.032, y0 + .215, zc + L / 2 + .008), A(-.032, y0 + .215, zc + L / 2 + .030), A(.032, y0 + .215, zc + L / 2 + .030), A(.032, y0 + .215, zc + L / 2 + .008)], .008, 45), .004, 5, caps=False) if D(0) else None, door)
    t = np.linspace(0, np.pi, 14); M.stamp(np.array([A(-w * .38, y0 + .03, zc + L / 2 + .009)] + [A(w * .38 * -np.cos(q), y0 + h + w * .36 * np.sin(q), zc + L / 2 + .009) for q in t] + [A(w * .38, y0 + .03, zc + L / 2 + .009)]), kind='bead', r=.009, depth=.003, closed=True)
    M.stamp([np.array([A(x * w / 2 * 1.002, y0 + y, z) for z in (zc - L / 2, zc + L / 2)]) for x in (-1, 1) for y in (.028, .145)], kind='bead', r=.008, depth=.0025); M.stamp([np.array([A(w / 2 * np.cos(q), y0 + h + w / 2 * np.sin(q), z) for q in np.linspace(0, np.pi, 20)]) for z in (zc - L / 2 + .03, zc + L / 2 - .02)], kind='seam', r=.004)
    with use('farm_yard', 'oldboard', 1.6): M.add('box', beam(A(0, y0 - .012, zc - .235), A(0, y0 - .012, zc + .225), .225, .022, .003), *([beam(A(x, y0 - .062, zc - .20), A(x, y0 - .062, zc + .19), .020, .080, .002) for x in (-.056, .056)] if D(0) else []), box(.092, 1.31, .092, .006, (0, .355, -.02), 'y'))
    if D(0):
        with use('farm_yard', 'galvold'): M.add('box', *[bolt(A(s * .067, y0 - .06, z), (s, 0, 0), .011) for s in (-1, 1) for z in (-.045, .010)])
    with use('farm_yard', 'mailtube', 1.6):
        if D(1): q = rrect(.140, .130, .03, step=30); yt = .815; M.add('box', sweep(A((0, yt, zc - .20), (0, yt, zc + .235)).reshape(-1, 3), q, up=(0, 1, 0), caps=False, angle=60), sweep(A((0, yt, zc - .19), (0, yt, zc + .235)).reshape(-1, 3), inset(ccw(q), .004), up=(0, 1, 0), caps=False, angle=60).flip(), fan(np.column_stack([q[:, 0], q[:, 1] + yt, np.full(len(q), zc - .19)]), (0, 0, 1)), fan(np.column_stack([q[:, 0], q[:, 1] + yt, np.full(len(q), zc - .20)]), (0, 0, -1)))
    fx, fy, fz = w / 2 + .011, y0 + .095, zc + .07; M.node('flag', (fx, fy, fz))
    with use('farm_yard', 'flagred', 2.5): M.add('flag', plate([(-.014, -.010), (.215, -.010), (.215, .064), (.140, .064), (.140, .010), (-.014, .010)], .003, .0006 if D(0) else 0).rot('y', 90).move(fx, fy, fz))
    with use('farm_yard', 'galvold', 1.6): M.add('box', bolt(A(fx + .0015, fy, fz), (1, 0, 0), .010))
    for s in (1, -1): M.decal(paint.lettering([('TOLLIVER', .024, '#f0ead8'), ('LEDGER', .040, '#f0ead8')], .30, .10, 1400, track=.08), (s * .06, .815, zc + .02), (s, 0, 0), (0, 1, 0), .30, .10, depth=.03, nodes=['box'], worn=.2)
    M.source([[s * w / 2, y0 + .165, z] for s in (-1, 1) for z in (-.15, .06, .2)], length=.14, width=.008, amount=.7)
paint.PAINTS['mailgrey'] = dict(col='#9fa19c', gloss=.44, chalk=.5, wear=.7, chips=.9, rust=.9); paint.PAINTS['flagred'] = dict(col='#a3281e', gloss=.42, chalk=.55, wear=.5, chips=.8); paint.RECIPES['mailgrey'] = lambda c: paint.enamel(c, **paint.PAINTS['mailgrey']); paint.RECIPES['flagred'] = lambda c: paint.enamel(c, **paint.PAINTS['flagred']); paint.RECIPES['mailtube'] = lambda c: paint.plain(c, '#28507a', s=.36, dust=.45, var=.08)

# ---------------------------------------------------------------- yard light
@model('yard_light_pole', 'yard')
def yard_light(M):
    """Eight-metre pole with a mercury-vapour head on a curved arm (+Z). Nodes: arm carries the housing, lamp is the glowing refractor (material farm_lamp)."""
    H = 8.19; shaft(M, 'pole', H, .138, .098, seed='yl', bend=.0, gaff=False)
    top = 7.72; r = .102; zl = 1.02
    with use('farm_yard', 'galvold'):
        M.add('arm', tube(round_path([A(0, top - .34, r - .01), A(0, top - .30, r + .10), A(0, top + .02, .55), A(0, top + .05, zl - .06)], .30, 14), .0245, 9, lo=5), box(.09, .30, .010, .002, (0, top - .26, r + .004)))
        if D(0): M.add('arm', *[bolt(A(0, top - .26 + q, r + .010), (0, 0, 1), .016) for q in (-.11, .11)], tube(np.array([A(0, top - .19, r + .02), A(0, top - .06, .42)]), .008, 5))
    with use('farm_yard', 'alu', 1.5):
        prof = [(.050, .155), (.078, .150), (.088, .135), (.090, .02), (.112, .0), (.150, -.020), (.152, -.034), (.140, -.034)]; M.add('arm', lathe([(x, y) for x, y in prof][::-1] if False else sorted(prof, key=lambda q: 0) if False else [(x, y) for x, y in prof[::-1]], S(18, 8), angle=40, cap1=True).move(0, top + .02, zl))
        if D(0): M.add('arm', box(.07, .055, .09, .006, (0, top + .075, zl - .10)))
    with use('farm_yard', 'polymer', 1.5):
        if D(1): M.add('arm', lathe([(.034, 0), (.036, .035), (.030, .055), (0, .060)], S(12, 6), angle=50).move(0, top + .172, zl))
    with use('farm_yard', 'dark'):
        M.add('arm', lathe([(.02, -.036), (.140, -.034)][::-1], S(18, 8)).flip().move(0, top + .02, zl)) if D(1) else None
    with use('farm_lamp'):
        rows = [(.0, -.155), (.045, -.152), (.078, -.135), (.100, -.095), (.108, -.040)] if D(0) else [(0, -.155), (.085, -.12), (.108, -.040)]; M.add('lamp', lathe(rows, S(18, 7), angle=60).move(0, top + .02, zl)); M.node('lamp').pivot = A(0, top - .06, zl)
    M.node('arm').pivot = A(0, top - .26, r)
    with use('farm_yard', 'greyfoot', 1.2):
        if D(1): M.add('pole', box(.20, .30, .105, .008, (0, 1.62, .138 + .045)), box(.215, .02, .12, .002, (0, 1.775, .138 + .050)) if D(0) else None, box(.02, .09, .03, .004, (.108, 1.60, .138 + .055)) if D(0) else None)
    with use('farm_yard', 'galvold'):
        if D(1):
            M.add('pole', tube(np.array([A(.0, 1.76, .150), A(.0, 7.20, .1255)]), .0155, 6, caps=False, lo=4)); M.add('pole', tube(np.array([A(.0, 1.48, .158), A(.0, -.05, .160)]), .0155, 6, caps=False, lo=4))
            if D(0): M.add('pole', *[box(.060, .018, .010, .001, (0, y, .150 + (y - 1.76) * -.0045 + .012)) for y in (2.4, 3.9, 5.4, 6.7)], lathe([(.020, 0), (.030, .03), (.030, .07), (.0, .10)], 8).move(0, 7.19, .127))
    with use('farm_yard', 'hose'):
        if D(0): M.add('pole', tube(smooth_path([A(0, 7.24, .15), A(.02, 7.18, .22), A(.01, 7.42, .19), A(0, top - .27, r + .05)], 4), .0065, 4, caps=False), tube(smooth_path([A(-.02, 7.22, .15), A(-.10, 7.20, .16), A(-.17, 7.42, .03), A(-.12, 7.62, -.06)], 4), .006, 4, caps=False), lathe([(.018, 0), (.030, .012), (.030, .026), (.018, .036), (.018, .046), (.030, .058), (.024, .072)], 8).rot('z', 90).move(-.09, 7.62, -.03))
    M.dust = .8
