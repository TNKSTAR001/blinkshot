"""Seats, door cards, pillar trims, headliner, floor, console, belts and the things people leave in a truck."""
from kit import *
from surf_harrow import *
from body_harrow import SIDE_CAB, WIN_F, WIN_R, DOOR_F, DOOR_R, DOORS, BELT, corner_line
from chassis_harrow import bx, tb, rod, both, sm
from dash_harrow import at, quad, pr, look, knob, button, D, PL, TR, RU, CH, DK, AL, PR, VI, SI
from regions import *
SE, CP, HL, WB, PIN = 'veh_seat', 'veh_carpet', 'veh_headliner', 'veh_webbing', 'veh_paint_in'
def loft(P, region=None, mat=SE, angle=60, caps=(True, True), capreg='side', atlas=SEAT, turn=False):
    """Closed sections (n, k, 3) skinned along n; UVs run once round the section and once along the length, inside an atlas region."""
    P = np.asarray(P, float); n, k = P.shape[:2]; c = np.concatenate([P, P[:, :1]], 1); w = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(c, axis=1), axis=2).mean(0))]); l = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2).max(1))]); uv = np.stack(np.meshgrid(l / l[-1], focus(1 - w / w[-1] if turn else w / w[-1]), indexing='ij'), -1)[..., ::-1] if region else np.stack(np.meshgrid(l, w, indexing='ij'), -1)
    m = grid(P, closed_v=True, uv=uv, mat=mat, angle=angle); m = m if (m.fnorm() * (m.cent() - P.mean((0, 1)))).sum() > 0 else m.flip(); out = [put(m, atlas, region, 2) if region else m]
    for on, i, j in ((caps[0], 0, 1), (caps[1], -1, -2)):
        if not on: continue
        q = P[i]; o = q.mean(0); t = norm(o - P[j].mean(0)); a = norm(q[0] - o - t * ((q[0] - o) @ t)); b = np.cross(t, a); p2 = np.stack([(q - o) @ a, (q - o) @ b], 1); v, f = tri2d(p2 if area2(p2) > 0 else p2[::-1]); e = Mesh(o + np.outer(v[:, 0], a) + np.outer(v[:, 1], b), f, np.tile(t, (len(v), 1)), (v - v.min(0)) / np.ptp(v, 0).max() if region else v, mat); e = e if e.fnorm()[0] @ t > 0 else Mesh(e.v, e.f[:, ::-1], e.n, e.uv, mat); out.append(put(e, atlas, capreg, 2) if region else e)
    return join(out)
def ring(pts, n): p = rounded(pts, step=15); return resample_n(p, n)
def resample_n(p, n):
    q = np.vstack([p, p[:1]]); d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]); t = np.linspace(0, d[-1], n + 1)[:-1]; return np.stack([np.interp(t, d, q[:, i]) for i in range(2)], 1)
def cushion(w, L, hc, hb, nose=.050, n=30, bolster=.075):
    """Seat cushion pointing +Z: section with side bolsters, waterfall front edge."""
    a = w / 2; sec = ring([(0, 0, 0), (a - .02, 0, .02), (a, hb * .55, .05), (a - .012, hb, .030), (a - bolster * .6, hb, .030), (a - bolster - .020, hc, .035), (0, hc + .010, .3), (-(a - bolster - .020), hc, .035), (-(a - bolster * .6), hb, .030), (-(a - .012), hb, .030), (-a, hb * .55, .05), (-(a - .02), 0, .02)], n); rows = []
    for z, sx, ty, by in ((0, .93, .84, .10), (.012, .98, .95, .03), (.045, 1, 1.0, 0), (L * .32, 1, .97, 0), (L * .62, 1, .985, 0), (L - nose * 1.6, 1, 1.05, 0), (L - nose * .7, .995, 1.02, 0), (L - nose * .20, .985, .90, .02), (L, .95, .66, .10)): q = sec.copy(); q[:, 0] *= sx; y = q[:, 1] * ty; y = np.maximum(y, by * hb); rows.append(np.column_stack([q[:, 0], y, np.full(n, z)]))
    return np.array(rows)
def backrest(w, H, tc, tb_, n=30, bolster=.075, top=.86):
    """Backrest standing on y = 0, front face towards +Z."""
    a = w / 2; sec = ring([(0, -tc * .45, 0), (a - .03, -tc * .45, .04), (a, 0, .05), (a - .010, tb_, .030), (a - bolster * .6, tb_, .028), (a - bolster - .015, tc * .45, .035), (0, tc * .45 - .004, .3), (-(a - bolster - .015), tc * .45, .035), (-(a - bolster * .6), tb_, .028), (-(a - .010), tb_, .030), (-a, 0, .05), (-(a - .03), -tc * .45, .04)], n); rows = []
    for t, sx, sz, dz in ((0, .94, .60, 0), (.02, .99, .92, .004), (.10, 1, 1.05, .010), (.28, 1, 1.12, .018), (.50, .99, 1.0, .008), (.72, .965, .92, -.002), (.88, .925, .86, -.006), (.95, .885, .78, -.008), (.985, .84, .60, -.012), (1.0, .79, .36, -.016)): rows.append(np.column_stack([sec[:, 0] * sx, np.full(n, H * t), sec[:, 1] * sz + dz]))
    return np.array(rows)
def headrest(w, h, d, n=22):
    sec = ring([(-w / 2, -d / 2, .035), (w / 2, -d / 2, .035), (w / 2, d / 2, .035), (-w / 2, d / 2, .035)], n); return np.array([np.column_stack([sec[:, 0] * k, np.full(n, y * h), sec[:, 1] * j + .010 * (y - .5)]) for y, k, j in ((0, .86, .62), (.05, .95, .86), (.18, 1, 1), (.75, 1, 1), (.92, .95, .86), (1, .85, .58))])

def front_seats(s):
    for sx, nm in ((1, 'seat_fl'), (-1, 'seat_fr')):
        x0, m = sx * .400, []; C = loft(cushion(.530, .540, .128, .160), 'cushion', turn=sx < 0).rot('x', -5).move(0, .806, -.085); B = loft(backrest(.510, .620, .105, .098), 'back', turn=sx < 0).rot('x', -20).move(0, .900, -.105); Hd = loft(headrest(.275, .185, .105), 'head').rot('x', -14).move(0, 1.505, -.318); m = [C, B, Hd]
        m += [rod((q, 1.440, -.300), (q, 1.530, -.330), .0065, 8, CH) for q in (-.065, .065)] + [bx(.42, .07, .40, (0, .775, .170), TR, .012), bx(.018, .090, .10, (sx * .272, .838, -.110), TR, .008), rod((sx * .262, .872, -.135), (sx * .284, .872, -.135), .020, 12, TR), rbox(.014, .020, .105, .004, TR, (sx * .286, .885, -.095)), tb([(-.15, .722, .43), (-.15, .715, .475), (.15, .715, .475), (.15, .722, .43)], .006, 6, 'veh_steel', 9)] + [bx(.040, .030, .50, (q, .655, .15), 'veh_steel', .004) for q in (-.205, .205)] + [bx(.035, .10, .040, (q, .700, z), TR, .006) for q in (-.205, .205) for z in (-.04, .34)]
        s.add(nm, join(m).move(x0, 0, 0), (x0, .806, .1), 'interior')
        # belt: guide on the pillar, webbing down to the reel, stalk with buckle by the console
        w = [(.768, 1.500, .062), (.795, 1.30, .060), (.806, 1.05, .058), (.810, .760, .056)]; b = [sweep(sm(w, 8), P2((-.0010, -.024), (.0010, -.024), (.0010, .024), (-.0010, .024)), up=(0, 0, 1), mat=WB, angle=60), bx(.014, .055, .060, (.762, 1.515, .062), TR, .006), rod((.752, 1.525, .062), (.775, 1.525, .062), .010, 10, TR), bx(.006, .070, .052, (.804, 1.115, .058), SI, .002), bx(.050, .11, .09, (.835, .715, .056), TR, .010)]; b = join(b); b = b if sx > 0 else b.mirror()
        s.add('interior_trim', join([b, tb([(sx * .165, .74, -.02), (sx * .160, .84, .01), (sx * .158, .895, .03)], .008, 6, TR, 5), bx(.026, .070, .042, (sx * .158, .925, .042), TR, .006, ('x', 16)), sbox(.018, .003, .026, 'veh_red', (sx * .158, .962, .053)).rot('x', 0)]), None, 'interior')
def bench(s):
    S = [loft(cushion(.735, .490, .150, .152, bolster=.034), 'bench').rot('x', -5).move(sx * .3705, .772, -.945) for sx in (1, -1)] + [loft(backrest(.735, .500, .110, .052, bolster=.034), 'benchback').rot('x', -13).move(sx * .3705, .900, -.888) for sx in (1, -1)] + [loft(headrest(.250, .120, .080), 'head').rot('x', -13).move(sx * .40, 1.385, -.992) for sx in (1, -1)]
    S += [bx(1.46, .175, .42, (0, .690, -.735), PL, .012)]; S += [bx(.028, .012, .075, (x, .938, -.80), TR, .004, ('x', 10)) for x in (-.44, -.05, .08, .46)]
    for x0, x1 in ((.70, .52), (-.70, -.52)): S.append(sweep(sm([(x0, .945, -.86), ((x0 + x1) / 2, .943, -.74), (x1, .938, -.66), (x1 * .9, .936, -.60)], 7), P2((-.022, -.0010), (.022, -.0010), (.022, .0012), (-.022, .0012)), up=(0, 1, 0), mat=WB, angle=60))
    s.add('seat_rear', join(S), (0, .77, -.7), 'interior')

def inner(z, y, d): return side(np.asarray(z, float), np.asarray(y, float)) - d
def door_trim(s):
    for nm, win, out, z0, z1, hz, front in (('door_f', WIN_F, DOOR_F, .128, 1.168, 1.194, True), ('door_r', WIN_R, DOOR_R, -.772, .070, .088, False)):
        def top(z): return np.interp(z, [.93, 1.168], [1.300, 1.232]) if front else np.full_like(np.asarray(z, float), 1.300)
        zs = np.concatenate([[z0], np.linspace(z0 + .012, z1 - .012, 7), [z1]]); L = []; e = np.zeros(9); e[[0, -1]] = 1
        rows = [(lambda z: top(z) - .000, .032), (lambda z: top(z) + .008, .052), (lambda z: top(z) + .004, .078), (lambda z: top(z) - .012, .092), (lambda z: top(z) - .040, .100), (lambda z: 0 * z + 1.075, .096), (lambda z: 0 * z + .985, .100), (lambda z: 0 * z + .800, .102), (lambda z: 0 * z + .640, .096), (lambda z: 0 * z + .606, .074), (lambda z: 0 * z + .600, .040)]
        P = np.stack([np.column_stack([inner(zs, 1.0 if y(zs)[0] < 1.0 else y(zs), d) + e * min(.022, d * .3), y(zs), zs]) for y, d in rows], 1); T = lambda a, b, mat: look(grid(P[:, a:b], mat=mat, angle=45), (-1, 0, 0)); L += [T(0, 6, D), T(5, 7, VI), T(6, 11, PL)]
        X = lambda z, y: float(inner(z, min(max(y, 1.0), 1.22), .100)); zc = (z0 + z1) / 2
        # armrest, pull cup, inner release, window crank, lock pin, pocket with speaker
        za, zb = (.300, .840) if front else (-.600, -.090); az = np.array([za, za + .03, za + .10, (za + zb) / 2, zb - .10, zb - .03, zb]); k = np.array([.35, .8, 1, 1, .9, .7, .3]); sec = rounded([(.012, -.045, .010), (-.040, -.036, .016), (-.062, .004, .012), (-.058, .022, .010), (.012, .026, .010)], step=45); A = np.stack([np.column_stack([X(z, 1.0) + sec[:, 0] * q, .985 + sec[:, 1] * (.6 + .4 * q) + (.018 * (i / 6)), np.full(len(sec), z)]) for i, (z, q) in enumerate(zip(az, k))]); L.append(loft(A, None, VI, 60)); L.append(bx(.016, .004, .13, (X(zc, 1.0) - .030, 1.024, az[3] + .06), DK, .001))
        F = lambda m, z, y, o=0.0: m.rot('y', -90).move(X(z, y) - o, y, z); hz1 = zb - .02 if front else zb + .02; L += [F(extrude(rrect(.125, .052, .012, step=45), .010, .002, (), TR, False), hz1, 1.100, .004), F(extrude(rrect(.095, .032, .010, step=45), .002, .0005, (), DK, False), hz1, 1.100, .0095), F(rbox(.070, .020, .008, .004, CH), hz1 - .008, 1.100, .014)]
        cz, cy = (.735, .900) if front else (-.300, .900); L += [F(lathe([(.030, 0), (.029, .008), (.020, .012), (.0001, .013)], 14, TR, 40).rot('x', 90), cz, cy), F(sweep([(0, 0, .015), (.030, .026, .020), (.075, .068, .026)], rrect(.018, .009, .003, step=90), up=(0, 0, 1), mat=TR, angle=60), cz, cy), F(cyl(.0105, .030, 10, TR, 'z', .003, c=(.075, .068, .042)), cz, cy)]
        L.append(cyl(.0048, .040, 8, TR, 'y', .001, c=(float(inner(z0 + .075, 1.29, .062)), 1.322, z0 + .075)))
        pz0, pz1 = (.30, 1.02) if front else (-.62, -.02); pz = np.linspace(pz0, pz1, 5); pk = np.stack([np.column_stack([inner(pz, 1.0, .102) + dx, 0 * pz + y, pz]) for y, dx in ((.640, .004), (.650, -.030), (.745, -.040), (.752, -.036), (.750, -.032), (.690, -.024))], 1); L.append(look(grid(pk[:, :4], mat=PL, angle=45), (-1, 0, 0))); L.append(look(grid(pk[:, 3:], mat=PL, angle=45), (1, .3, 0)))
        for i, sg in ((0, -1), (-1, 1)): q = pk[i][:, [0, 1]]; v, f = tri2d(ccw(np.vstack([q[:4], [[q[0, 0] + .004, .752]]]))); L.append(look(Mesh(np.column_stack([v, np.full(len(v), pz[i])]), f, None, None, PL), (0, 0, sg)))
        sp_ = (.985, .800) if front else (.030, .800)
        if front: L += [F(lathe([(.082, 0), (.080, .006), (.072, .008), (.066, .004), (.040, .006), (.0001, .008)], 20, D, 30).rot('x', 90), 1.045, .820)]
        # window surround and door edge returns, seen when the door is open
        w = resample(ccw(win), .20, True, 18); L.append(band(SIDE_CAB, w, [(.0090, .0165), (.0070, .036), (-.004, .046), (-.034, .052), (-.044, .046)], D, angle=50)); o = resample(ccw(out), .22, True, 16); L += [band(SIDE_CAB, o, [(.0035, .013), (.0045, .040), (.010, .048)], PIN, angle=50), band(SIDE_CAB, o, [(.010, .048), (.014, .058), (.030, .060), (.046, .050)], RU, angle=70)]
        m = join(L); piv = (.945, .9, hz); s.add(nm + 'l', m, piv); s.add(nm + 'r', m.mirror(), (-.945, .9, hz))

def trims(s):
    L = []; F_ = lambda z, y, d: np.array([float(inner(z, y, d)), y, z])
    # windshield pillars, centre pillars, rear quarters
    ys = np.linspace(1.235, 1.800, 8); a = []
    for y in ys: c = corner_line(np.array([y]))[0]; zj = np.interp(y, [1.214, 1.264, 1.797], [1.196, .985, .447]); j0, j1 = F_(zj, y, .042), F_(zj + .004, y, .066); w1 = c + [-.050, 0, -.030]; w0 = c + [-.075, .004, -.016]; mid = (j1 + w1) / 2 + [-.014, 0, -.012]; a.append([j0, j1, mid, w1, w0])
    L.append(both(look(grid(np.array(a), mat=PL, angle=50), (-.6, 0, -.8)))); yb = np.array([.62, .85, 1.08, 1.24, 1.40, 1.60, 1.795]); L.append(both(look(grid(np.array([[F_(z, y, d) for z, d in ((.147, .044), (.150, .070), (.128, .084), (.066, .084), (.044, .070), (.047, .044))] for y in yb]), mat=PL, angle=50), (-1, 0, 0))))
    yq = np.array([.62, .85, 1.08, 1.29, 1.45, 1.62, 1.785]); q = []
    for y in yq: zj = np.interp(y, [.60, 1.30, 1.80], [-.800, -.803, -.722]); zr = float(rear_z(.7, y)) + .060; j = F_(zj, y, .044); q.append([j, F_(zj, y, .070), F_(zj - .040, y, .090), np.array([F_(zj, y, 0)[0] - .125, y, zr + .06]), np.array([F_(zj, y, 0)[0] - .185, y, zr])])
    L.append(both(look(grid(np.array(q), mat=PL, angle=50), (-1, 0, .3))))
    RW = Height(lambda uv: np.stack([uv[:, 0], uv[:, 1], rear_z(uv[:, 0], uv[:, 1]) + .058], 1), 1); win = rounded([(-.605, 1.352, .045), (.605, 1.352, .045), (.572, 1.742, .055), (-.572, 1.742, .055)], step=30); wall = panel(RW, rounded([(-.80, .62, 0), (.80, .62, 0), (.745, 1.40, .1), (.64, 1.815, .06), (-.64, 1.815, .06), (-.745, 1.40, .1)], step=30), [win], du=.25, dv=.2, r=.004, depth=0, hole_depth=.045, hole_r=.004, mat=PL, gap=0, edge=.2, chart=False); L.append(look(wall, (0, 0, 1)))
    # headliner with a turned-down edge, dome lamp, visors, mirror
    xs = np.array([-.722, -.690, -.60, -.42, -.21, 0, .21, .42, .60, .690, .722]); zs = [.560, .530, .40, .15, -.15, -.45, -.72, -.88, -.955]; hy = lambda x, z: roof_y(x, z) - .050 - .062 * sstep(.58, .735, abs(x)) - .030 * sstep(.44, .57, z) - .050 * sstep(-.80, -.97, z); H = np.array([[(x * (1 - .05 * sstep(.35, .56, z)), hy(x, z), z) for x in xs] for z in zs]); L.append(look(grid(H, mat=HL, angle=60), (0, -1, 0)))
    s.add('interior_trim', join(L), (0, 1, 0), 'interior'); y0 = hy(0, -.12); s.add('interior_trim', join([extrude(rrect(.150, .090, .014, step=45), .012, .003, (), PL, False).rot('x', 90).move(0, y0 - .003, -.12), rbox(.020, .010, .014, .002, TR, (.060, y0 - .012, -.12))])); s.add('lens_dome', extrude(rrect(.100, .070, .010, step=45), .012, .004, (), 'veh_lens_white', False).rot('x', 90).move(-.012, y0 - .012, -.12), (0, y0, -.12), 'interior')
    for sg, k in ((1, 'l'), (-1, 'r')):
        p = np.array([sg * .375, 1.800, .485]); v = loft(np.array([np.column_stack([rrect(.375 * q, .158 * q2, .030, step=30), np.full(16, z)]) for z, q, q2 in ((-.010, .95, .90), (-.007, 1, 1), (.007, 1, 1), (.010, .95, .90))]), None, HL).rot('x', 90).move(0, 0, -.070).rot('x', 9); label = pr(.120, .060, 'visor').rot('x', 90).move(-sg * .08, -.0112, -.070).rot('x', 9); r = [rod((-.17, 0, 0), (.17, 0, 0), .0055, 8, TR), rod((sg * .17, 0, 0), (sg * .185, .030, .012), .0065, 8, TR), rbox(.030, .010, .030, .003, TR, (sg * .188, .034, .012))]; s.add('visor_' + k, join([v, label] + r).move(*p), p, 'interior', {'axis': 'local x', 'down_deg': 80 })
    n = norm(np.array([.25, -.06, -.97])); o = np.array([0, 1.735, .490]); hs = loft(np.array([np.column_stack([ring([(-.122 * k, -.028 * k, .020), (.122 * k, -.030 * k, .020), (.126 * k, .024 * k, .022), (-.126 * k, .024 * k, .022)], 20), np.full(20, z)]) for z, k in ((-.026, .62), (-.020, .86), (-.006, 1), (.004, 1), (.0045, .955))]), None, TR); s.add('mirror_inner', join([at(hs, o, n), tb([(0, 1.745, .515), (0, 1.775, .545), (0, 1.800, .600)], .0075, 8, TR, 5), sphere(.012, 8, 5, TR, (0, 1.744, .513)), rbox(.030, .040, .008, .003, TR, (0, 1.803, .604)).rot('x', 0)]), o, 'interior')
    g = put_uv = at(quad(.232, .046, 'veh_mirror').move(0, -.002, .0052), o, n); s.add('mirror_glass_c', g, o, 'mirror_inner')
    for sg in (1, -1):                                               # assist handles
        G = [sweep(sm([(.660, 1.795, z0), (.635, 1.765, z0 + d * .02), (.625, 1.755, z0 + d * .09), (.635, 1.765, z0 + d * .16), (.660, 1.795, z0 + d * .18)], 9), rrect(.022, .012, .004, step=90), up=(1, 0, 0), mat=PL, angle=60) for z0, d in ((-.20, -1),) + (((.36, -1),) if sg < 0 else ())]; G.append(sweep(sm([tuple(corner_line(np.array([y]))[0] + [-.062 - .030 * b, 0, -.020 - .036 * b]) for y, b in ((1.40, 0), (1.425, 1), (1.52, 1.2), (1.615, 1), (1.64, 0))], 11), rrect(.030, .017, .006, step=90), up=(1, 0, 0), mat=D, angle=60, scale=[1.35, 1.2] + [1] * 7 + [1.2, 1.35])); g = join(G); s.add('interior_trim', g if sg > 0 else g.mirror())

def floor(s):
    x = np.array([-.842, -.800, -.62, -.44, -.26, -.200, -.145, 0, .145, .200, .26, .44, .62, .800, .842]); zz = [(-.985, .640), (-.960, .612), (-.55, .604), (0, .604), (.55, .604), (.93, .606), (1.075, .640), (1.175, .775), (1.225, .930), (1.240, 1.130)]; T = np.interp(np.abs(x), [0, .145, .200, .26, 5], [1, .96, .62, 0, 0]); P = []
    for z, y in zz: h = np.interp(z, [-1.0, -.5, .3, .9, 1.1, 1.25], [.04, .06, .11, .155, .15, 0]); P.append(np.column_stack([x, y + T * h + .045 * sstep(.79, .842, np.abs(x)) * (z < 1.0), z - T * np.interp(z, [.9, 1.1, 1.21, 1.29], [0, .03, .09, 0])]))
    m = [look(grid(np.array(P), mat=CP, angle=50), (0, 1, -.3))]
    for za, zb in ((.150, 1.165), (-.775, .062)): m.append(both(look(grid(np.array([[(.835, .650, z), (.842, .660, z), (.905, .660, z), (.925, .640, z)] for z in np.linspace(za, zb, 2)]), mat=TR, angle=30), (0, 1, 0))))
    kp = both(look(grid(np.array([[(.842, y, 1.150), (.838, y, 1.180), (.800, y, 1.245)] for y in (.62, .86, 1.10)]), mat=PL, angle=60), (-1, 0, -.2))); m.append(kp); s.add('interior_floor', join(m), (0, .6, 0), 'interior')
    def mat(x0, w, pts):
        p = sm(pts, 8); T_, S, U = frames(p); xs = np.array([-1, -.93, 0, .93, 1]) * w / 2; k = np.array([.002, .011, .008, .011, .002]); G = np.stack([np.column_stack([np.full(8, x0 + a), p[:, 1] + b, p[:, 2]]) for a, b in zip(xs, k)], 1); uv = np.stack(np.meshgrid(np.linspace(0, 1, 8), (xs / w + .5), indexing='ij'), -1)[..., ::-1]; return look(grid(G, uv=uv, mat='veh_mat', angle=60), (0, 1, 0))
    s.add('floor_mats', join([mat(sg * .455, .44, [(0, .608, .40), (0, .610, .80), (0, .616, .97), (0, .660, 1.085), (0, .770, 1.170)]) for sg in (1, -1)] + [mat(sg * .455, .46, [(0, .608, -.50), (0, .608, -.30), (0, .608, -.13)]) for sg in (1, -1)]), (0, .61, .5), 'interior')

def console(s):
    y0, y1 = .640, .868; m = [extrude(rounded([(-.300, y0, .02), (.420, y0, .03), (.455, y0 + .10, .05), (.430, y1 - .010, .03), (-.300, y1, .02)], step=30), .262, .010, (), PL, True).rot('y', -90)]; m = [q if q.bounds()[1][2] > .4 else q.rot('y', 180) for q in m]
    hole = [circle(.0415, 18, (sx * .050, .340)) for sx in (1, -1)] + [rrect(.190, .110, .020, (0, .210), 30)]; tray = panel(Height(lambda uv: np.stack([uv[:, 0], 0 * uv[:, 0] + y1 + .004, uv[:, 1]], 1), 1), rrect(.242, .270, .025, (0, .275), 30), hole, du=.2, dv=.2, r=.003, depth=.006, hole_depth=.055, hole_r=.003, mat=TR, gap=0, chart=False); m.append(look(tray, (0, 1, 0))); m += [Mesh(np.column_stack([c[:, 0], np.full(len(c), y1 - .050), c[:, 1]]), tri2d(c)[1], np.tile([0, 1., 0], (len(c), 1)), c, DK if i == 2 else RU) for i, c in enumerate(hole)]; m = [q if q.fnorm()[:, 1].sum() >= 0 or q.tris > 40 else Mesh(q.v, q.f[:, ::-1], q.n, q.uv, q.m) for q in m]
    lid = np.array([np.column_stack([rrect(.250 * k, .410 * k2, .030, step=30)[:, 0], np.full(16, y), rrect(.250 * k, .410 * k2, .030, step=30)[:, 1] - .080]) for y, k, k2 in ((y1 + .002, .97, .98), (y1 + .010, 1, 1), (y1 + .042, 1, 1), (y1 + .054, .95, .97), (y1 + .058, .82, .90))]); s.add('console', join(m), (0, .7, 0), 'interior'); s.add('console_lid', loft(lid, None, VI), (0, y1, -.28), 'console', {'open_axis': 'x', 'open_deg': 75}); s.add('console', join([bx(.050, .012, .016, (0, y1 + .010, .128), TR, .004), rod((.075, .72, .585), (.070, .93, .545), .0075, 8, CH), sphere(.0235, 12, 8, TR, (.070, .945, .542), (1, 1.15, 1)), lathe([(.055, 0), (.045, .02), (.050, .03), (.036, .05), (.040, .058), (.020, .085)], 14, RU, 70).move(.076, .735, .585)]))
def props(s):
    c = np.array([.050, .822, .340]); s.add('cup', join([put_side(lathe([(.0290, 0), (.0310, .012), (.0385, .100)], 22, PR, 60)).move(*c), lathe([(.0385, .098), (.0412, .100), (.0415, .106), (.0385, .108), (.0375, .116), (.0355, .118), (.0345, .112), (.0001, .112)], 22, 'veh_lens_white', 35).move(*c), sbox(.010, .0012, .004, DK, c + [0, .1128, .022])]), c, 'interior', {'anchor': 'Cup'})
    # folded road map on the dash top, slightly sprung open along its creases
    zz = np.array([(-.150, .001), (-.075, .009), (0, .003), (.075, .012), (.150, .0015)]); G = np.stack([np.column_stack([np.full(5, x), zz[:, 1] + .003 * (x > 0), zz[:, 0]]) for x in (-.115, 0, .115)], 1); uv = np.stack(np.meshgrid(np.linspace(0, 1, 5), np.linspace(0, 1, 3), indexing='ij'), -1); t = put(look(grid(G, uv=uv, mat=PR, angle=12), (0, 1, 0)), PRINT, 'map'); b = put(look(grid(G - [0, .0035, 0], uv=uv, mat=PR, angle=12), (0, 1, 0)).flip(), PRINT, 'mapback'); s.add('road_map', join([t, b, sbox(.222, .003, .072, PR, (.002, .0015, -.112))]).rot('y', 17).move(-.430, 1.2150, .930), (-.43, 1.215, .93), 'interior')
    s.nodes['road_map'].mesh.uv[-24:] = np.array([(1832 / 2048, 1 - 1732 / 2048)])
    lg = join([extrude(rrect(.165, .230, .008, step=45), .012, .001, (), D, True), put(quad(.155, .218, PR, (0, 0, .0066)), PRINT, 'log')] + [rbox(.010, .012, .018, .002, SI, (-.082 + 0 * i, -.09 + i * .03, 0)) for i in range(7)] + [rod((-.05, -.06, .011), (.045, .030, .011), .0035, 7, 'veh_blue')]).rot('x', -90).rot('y', -28).move(.12, .945, -.665); s.add('log_book', lg, (.12, .945, -.665), 'interior')
    # camera bag on the rear bench: padded box, overlapping flap, pockets, sling
    BG = 'veh_canvas'; w, h, d = .310, .190, .195; body = np.array([np.column_stack([rrect(w * k, d * k2, .035, step=30)[:, 0], np.full(16, y), rrect(w * k, d * k2, .035, step=30)[:, 1]]) for y, k, k2 in ((0, .90, .88), (.012, .98, .97), (.06, 1.01, 1.02), (.13, 1.0, 1.0), (h, .97, .96))]); flap = np.array([np.column_stack([rrect(w * k, d * k2, .038, step=30)[:, 0], np.full(16, y) - drop * (rrect(w, d, .038, step=30)[:, 1] > .02), rrect(w * k, d * k2, .038, step=30)[:, 1]]) for y, k, k2, drop in ((h - .050, 1.035, 1.05, .055), (h - .004, 1.03, 1.045, .0), (h + .014, .97, .95, 0), (h + .020, .70, .66, 0))])
    g = [loft(body, None, BG, 50), loft(flap, None, BG, 50, (False, True)), rbox(.205, .100, .040, .014, BG, (0, .062, d / 2 + .014)), rbox(.030, .115, .110, .012, BG, (w / 2 + .010, .075, 0)), rbox(.030, .115, .110, .012, BG, (-w / 2 - .010, .075, 0)), pr(.055, .055, 'patch').move(.0, .070, d / 2 + .0345)]
    for x in (-.085, .085): g += [sweep(sm([(x, h + .022, -.06), (x, h + .020, .05), (x, h - .02, d / 2 + .013), (x, .100, d / 2 + .037)], 9), P2((-.0125, -.001), (.0125, -.001), (.0125, .001), (-.0125, .001)), up=(0, 1, .3), mat=WB, angle=60), rbox(.034, .022, .010, .003, TR, (x, .118, d / 2 + .038))]
    g += [sweep(sm([(-.06, h + .018, 0), (-.05, h + .045, 0), (.05, h + .045, 0), (.06, h + .018, 0)], 9), rrect(.026, .008, .003, step=90), up=(0, 1, 0), mat=WB, angle=60), sweep(sm([(w / 2 + .024, .13, 0), (w / 2 + .05, .06, .05), (w / 2 + .06, .012, .13), (.10, .006, .20), (-.06, .010, .19), (-.19, .06, .12), (-w / 2 - .024, .13, 0)], 22), P2((-.019, -.0012), (.019, -.0012), (.019, .0012), (-.019, .0012)), up=(0, 1, 0), mat=WB, angle=60)]
    s.add('camera_bag', join(g).rot('x', -5).rot('y', 12).move(-.40, .936, -.700), (-.40, .936, -.70), 'interior', {'anchor': 'CameraBag'})
def put_side(m): u = np.arctan2(m.v[:, 0], m.v[:, 2]) / (2 * np.pi) + .5; f = m.f; uu = u[f]; w = (uu.max(1) - uu.min(1)) > .5; V, F, N, U = m.v[f].reshape(-1, 3), np.arange(f.size).reshape(-1, 3), m.n[f].reshape(-1, 3), np.stack([np.where((uu < .5) & w[:, None], 1.0, uu), m.v[f][..., 1] / .100], -1).reshape(-1, 2); return put(Mesh(V, F, N, U, m.m[0]), PRINT, 'cup')
def rear_cabin(s): front_seats(s); bench(s); door_trim(s); trims(s); floor(s); console(s); props(s)
if __name__ == '__main__':
    from body_harrow import doors
    s = Scene(); s.add('interior', None)
    rear_cabin(s)
    for k, n in s.nodes.items(): print(k, n.mesh.tris if n.mesh is not None else 0, end='; ')
    print(s.tris())
