"""Harrow 1500 pickup box: bed sides, liner, tailgate, tail lamps, rear step bumper."""
from kit import *
from surf_harrow import *
from body_harrow import *
from front_harrow import LENS_C, LENS_R, LENS_A, REFL, PLAS, lens_uv, mark

LIN = 'veh_liner'
BSR = WrapRays(0.795, -2.840, 1.285, 0.12, 0.09, -1); BSIDE = Patch(F_bed, BSR, 0, 1.58)
JAMB_X, IN_X, FLOOR_Y, IN_Z0, IN_Z1 = 0.766, 0.800, 0.852, -1.150, -2.880
TL_Y0, TL_Y1, TL_Z = 0.872, 1.262, -2.868                       # tail-lamp opening; forward edge on the body side
def ujamb(ys): P = Patch(F_bed, rear_rays(), 0, 1.6)(np.stack([np.full(len(ys), JAMB_X), ys], 1))[0]; return BSR.inv(P)
def tl_poly(m=0.0):
    ur = BSR.inv(Patch(F_bed, rear_rays(), 0, 1.6)(P2((0.787 + m, 1.0)))[0])[0, 0]; return rounded([(ur, TL_Y0 + m, .014), (TL_Z - m, TL_Y0 + m, .014), (TL_Z - m, TL_Y1 - m, .014), (ur, TL_Y1 - m, .014)], step=22)
FUEL = rrect(0.158, 0.158, 0.026, (-1.232, 0.972), 16)

def bed(s):
    arch = arch_curve(AX_R, 0.0, 0.500, 40); fz = AX_R - ARCH_A; yj = np.linspace(0.556, 1.334, 8); uj = ujamb(yj); top = Patch(F_bed, top_rays(2.4), 0, 1.6)
    zt = np.linspace(-1.103, -2.895, 20); inner = BSR.inv(top(np.stack([np.full(20, IN_X), zt], 1))[0]); cor = BSR.inv(top(P2((0.782, -2.913), (0.771, -2.916)))[0])
    front = np.stack([np.full(6, -1.103), np.linspace(0.50, 1.285, 6)], 1); fr2 = BSR.inv(Patch(F_bed, side_rays(1.4), 0, 1.6)(P2((-1.103, 1.31), (-1.103, 1.328)))[0])
    a = arch[::-1]; a = a[(a[:, 0] >= AX_R) | (a[:, 1] > 0.553)]
    out = np.vstack([front[::-1][:-1], P2((-1.103, 0.500)), a, P2((fz, 0.553)), P2((-2.84, 0.553)), uj[:1] * [1, 0] + [0, 0.553], uj, cor[::-1], inner[::-1], BSR.inv(top(P2((0.88, -1.103)))[0]), fr2[::-1]])
    feats = shoulder_lines(-1.06, -3.12, step=.17) + flare_lines(AX_R, 0.56) + [np.stack([np.linspace(-1.05, -3.0, 11), np.full(11, v)], 1) for v in (1.290, 1.312, 1.334, 1.356, 1.378, 1.40)] + [np.stack([np.full(9, u), np.linspace(0.50, 1.45, 9)], 1) for u in (-2.862, -2.893, -2.924, -2.955, -2.986)]
    m = paint_split(panel(BSIDE, dedupe(out), [tl_poly(), FUEL], feats, .11, .06, .002, .016, P_, (1, 1.6), gap=GAP, edge=.08, hole_depth=.02))
    lid = paint_split(panel(BSIDE, inset(ccw(FUEL), -0.0), feats=shoulder_lines(-1.1, -1.35)[:0], du=.06, dv=.05, r=.0018, depth=.010, mat=P_, gap=.0026, edge=.05)); cup = band(BSIDE, resample(ccw(FUEL), .05, True), [(-.003, .018), (-.003, .034), (.02, .034), (.079, .034)], INP)
    s.add('bed', join([m, m.mirror(), lid, cup]), (0, 0.80, -1.10), extras={'part': 'Bed'})
    # -- drop-in liner: ribbed floor, corrugated walls, wheel tubs, front wall
    zf, zb = IN_Z0, IN_Z1 - .012; xs, ys = [], []
    n = 15; pitch = 2 * 0.70 / n
    for i in range(n):
        x0 = -0.70 + i * pitch; xs += [x0, x0 + pitch * .34, x0 + pitch * .44, x0 + pitch * .90]; ys += [0, 0, .011, .011]
    xs += [0.70]; ys += [0]; xs = np.array(xs); ys = np.array(ys) + FLOOR_Y; prof = np.concatenate([[[-IN_X + .012, FLOOR_Y]], np.stack([xs, ys], 1), [[IN_X - .012, FLOOR_Y]]])
    zz = np.linspace(zf + .03, zb, 3); fl = grid(np.stack([np.column_stack([prof[:, 0], prof[:, 1], np.full(len(prof), z)]) for z in zz], 0), mat=LIN, angle=25); s.add('bed', fl if fl.fnorm()[:, 1].sum() > 0 else fl.flip())
    # tubs
    tubz, tubh, tubx = 0.445, 1.085, 0.615
    def tub_profile(k): p = rounded([(-tubz - .02, FLOOR_Y - .004), (-tubz, FLOOR_Y + .004, .01), (-tubz + .055, tubh - .02, .11), (tubz - .055, tubh - .02, .11), (tubz, FLOOR_Y + .004, .01), (tubz + .02, FLOOR_Y - .004)], False, 18); return p
    tp = tub_profile(0); rows = []
    for x, sc in ((IN_X + .02, 1.0), (tubx + .030, 1.0), (tubx + .010, .985), (tubx, .955), (tubx, 0.0)):
        q = tp.copy(); q[:, 0] *= sc if sc > 0 else .9; q[:, 1] = FLOOR_Y - .004 + (q[:, 1] - FLOOR_Y + .004) * (sc if sc > 0 else 0.0); rows.append(np.column_stack([np.full(len(q), x), q[:, 1], q[:, 0] + AX_R]))
    tb = grid(np.stack(rows, 1), mat=LIN, angle=40); tb = tb if (tb.fnorm()[:, 1].sum() > 0) else tb.flip(); s.add('bed', join([tb, tb.mirror()]))
    # side wall: vertical corrugations between floor and rail
    zs, xo = [], []; k = 0; z = zf
    while z > zb + .02: zs += [z, z - .062, z - .072, z - .112]; xo += [0, 0, -.009, -.009]; z -= .122
    zs = np.array([a_ for a_ in zs if a_ > zb] + [zb]); xo = np.array(xo[:len(zs) - 1] + [0]); W = np.stack([np.column_stack([IN_X - .001 + xo * f, np.full(len(zs), y), zs]) for y, f in ((FLOOR_Y - .002, 1), (1.20, 1), (1.225, 0.2), (RAIL - .004, 0))], 1)
    wl = grid(W, mat=LIN, angle=25); wl = wl if wl.fnorm()[:, 0].sum() < 0 else wl.flip(); s.add('bed', join([wl, wl.mirror()]))
    xw = np.linspace(-IN_X, IN_X, 23); zo = np.where(np.arange(23) % 2 == 0, 0, .010); FW = np.stack([np.column_stack([xw, np.full(23, y), zf + .001 - zo * f]) for y, f in ((FLOOR_Y - .002, 1), (1.24, 1), (1.265, .2), (RAIL - .004, 0))], 1); fw = grid(FW, mat=LIN, angle=25); s.add('bed', fw if fw.fnorm()[:, 2].sum() < 0 else fw.flip())
    # painted outer front wall and rail caps with stake pockets
    s.add('bed', rbox(1.60, 0.52, .02, .004, INP, (0, 1.075, -1.118))); s.add('bed', rbox(1.92, .034, .045, .006, INP, (0, 1.318, -1.128)))
    for sg in (1, -1):
        pts = P2((0.7955, RAIL - .030), (0.7965, RAIL + .0035), (0.8015, RAIL + .0068), (0.880, RAIL + .0072), (0.9150, RAIL + .0050), (0.9330, RAIL - .0045), (0.9420, RAIL - .0190), (0.9440, RAIL - .0290)); zc = np.concatenate([[-1.106], np.linspace(-1.112, -2.900, 8), [-2.906]]); bow = lambda z: side(z, 1.31, False) - side(0 * z - 1.9, 1.31, False)
        C = np.stack([np.column_stack([pts[:, 0] + bow(np.full(len(pts), z)) * (pts[:, 0] > .86), pts[:, 1] - (.004 if i in (0, 9) else 0), np.full(len(pts), z)]) for i, z in enumerate(zc)], 0); cp = grid(C, mat=PLAS, angle=40); cp = cp if cp.fnorm()[:, 1].sum() > 0 else cp.flip(); cp = cp if sg > 0 else cp.mirror(); s.add('bed', cp)
        for z in (-1.30, -2.02, -2.70): s.add('bed', rbox(.052, .003, .088, .001, 'veh_dark', (sg * .846, RAIL + .0070, z))); s.add('bed', band(Height(lambda uv: np.column_stack([uv[:, 0], np.full(len(uv), RAIL + .0072), uv[:, 1]]), -1), rrect(.052, .088, .008, (sg * .846, z), 45), [(-.004, 0), (-.002, -.003), (.001, -.003), (.002, 0)], PLAS, angle=70))
        for z in (-1.24, -2.76): s.add('bed', tube([(sg * .792, 1.255, z - .038), (sg * .770, 1.250, z - .032), (sg * .764, 1.248, z), (sg * .770, 1.250, z + .032), (sg * .792, 1.255, z + .038)], .0055, 7, CHR)); s.add('bed', rbox(.006, .036, .10, .002, 'veh_steel', (sg * .793, 1.255, z)))
        # rear jamb post and tailgate striker
        s.add('bed', rbox(.030, .50, .040, .004, INP, (sg * .782, 1.075, -2.893))); s.add('bed', cyl(.009, .030, 8, CHR, 'x', .002, c=(sg * .757, 1.262, -2.890)))
    # outer bed floor edge and sill under the tailgate
    s.add('bed', rbox(1.54, .050, .050, .006, INP, (0, .790, -2.885)))

TG = Displace(Height(lambda uv: np.column_stack([uv[:, 0], uv[:, 1], BED_REAR + .010 * (uv[:, 0] / .76) ** 2 - .10 * (uv[:, 1] - 1.07) ** 2 * -1 * .25]), -1), lambda uv: -.0065 * sstep(0, .024, np.minimum(np.minimum(.668 - np.abs(uv[:, 0]), uv[:, 1] - .868), 1.196 - uv[:, 1])))
def tailgate(s):
    o = rounded([(-.7625, .7985, .022), (.7625, .7985, .022), (.7625, 1.3345, .014), (-.7625, 1.3345, .014)], step=18); lines = []
    for d in (0.0, .006, .012, .018, .024): x, y0, y1 = .668 - d, .868 + d, 1.196 - d; q = P2((-x, y0), (x, y0), (x, y1), (-x, y1)); lines += [np.vstack([q, q[:1]])]
    lines += [np.stack([np.linspace(-.80, .80, 9), np.full(9, ysh(-2.92) + o_)], 1) for o_ in (SPLIT, STRIPE, FINE0, FINE1)] + [np.stack([np.linspace(-.8, .8, 9), np.full(9, y)], 1) for y in (1.31, 1.325)]
    hd = rrect(.212, .086, .014, (0, 1.248), 20); m = panel(TG, o, [hd], lines, .15, .09, .0025, .022, P_, gap=GAP, edge=.11, hole_depth=.004); c = m.cent(); d = c[:, 1] - ysh(-2.92); on = ((d < SPLIT) & (d > STRIPE)) | ((d < FINE0) & (d > FINE1)); m = m.setmat(PIN, on & (np.abs(m.fnorm()[:, 2]) > .8 * np.linalg.norm(m.fnorm(), axis=1)) & (np.abs(c[:, 0]) < .758))
    s.add('tailgate', m, (0, .806, -2.900), extras={'part': 'Tailgate', 'open_axis': 'x', 'open_deg': -90})
    # inner skin, edge band, top cap, latch and handle
    e = resample(ccw(o), .13, True); s.add('tailgate', band(TG, e, [(.0045, .024), (.0050, .052), (.012, .056)], INP, angle=40)); inn = Height(lambda uv: np.column_stack([uv[:, 0], uv[:, 1], np.full(len(uv), -2.868) - .009 * (np.abs(((uv[:, 0] + 2) % .13) / .13 - .5) < .24)]), 1)
    xs = [];  k = -.738
    while k < .738: xs += [k, k + .062, k + .070, k + .122]; k += .130
    xs = np.array([v for v in xs if v < .745] + [.745]); zo = np.array([(-.009 if (i % 4) in (2, 3) else 0) for i in range(len(xs) - 1)] + [0]); G = np.stack([np.column_stack([xs, np.full(len(xs), y), -2.869 + zo * f]) for y, f in ((.815, 0), (.835, 1), (1.285, 1), (1.310, 0))], 1); g = grid(G, mat=LIN, angle=25); s.add('tailgate', g if g.fnorm()[:, 2].sum() > 0 else g.flip())
    cap = P2((-2.9365, 1.318), (-2.9370, 1.3365), (-2.9290, 1.3420), (-2.8720, 1.3420), (-2.8640, 1.3365), (-2.8640, 1.318)); xs = np.linspace(-.758, .758, 9); C = np.stack([np.column_stack([np.full(len(cap), x), cap[:, 1], cap[:, 0] + .010 * (x / .76) ** 2]) for x in xs], 0); cp = grid(C, mat=PLAS, angle=40); s.add('tailgate', cp if cp.fnorm()[:, 1].sum() > 0 else cp.flip())
    z0 = -2.9265
    def rz(m): return m.rot('y', 180)
    bez = extrude(rrect(.216, .090, .015, step=20), .010, .003, [rrect(.176, .056, .010, step=22)], PLAS, back=False); s.add('tailgate', rz(bez).move(0, 1.248, z0 - .003)); s.add('tailgate', rz(rbox(.19, .07, .004, .001, PLAS)).move(0, 1.248, z0 + .020)); s.add('tailgate', band(Height(lambda uv: np.column_stack([-uv[:, 0], uv[:, 1] + 1.248, np.full(len(uv), z0 - .002)]), 1), rrect(.176, .056, .010, step=22), [(0, 0), (.004, .024)], PLAS)); s.add('tailgate', rz(rbox(.150, .030, .012, .004, PLAS)).move(0, 1.257, z0 + .004)); s.add('tailgate', cyl(.0085, .004, 12, CHR, 'z', .001, c=(.112, 1.247, z0 + .001)) if False else rz(cyl(.0075, .003, 12, CHR, 'z', .0008)).move(-.070, 1.2325, z0 + .006))
    for sg in (1, -1): s.add('tailgate', rbox(.010, .055, .036, .002, CHR, (sg * .7630, 1.262, -2.893))); s.add('tailgate', cyl(.012, .022, 10, 'veh_steel', 'x', .002, c=(sg * .7675, .806, -2.900)))
    # raised letters
    lt = wordmark(.098, .0050); w = lt.bounds()[1][0] - lt.bounds()[0][0]; s.add('tailgate', zone(rz(lt.move(-(lt.bounds()[1][0] + lt.bounds()[0][0]) / 2)).move(0, .955, 0), 'bone').__class__(*(lambda q: (q.v + np.column_stack([np.zeros(len(q.v)), np.zeros(len(q.v)), TG(np.stack([q.v[:, 0], np.full(len(q.v), 1.0)], 1))[0][:, 2]]), q.f, q.n, q.uv, q.m, q.ch, q.c))(rz(lt.move(-(lt.bounds()[1][0] + lt.bounds()[0][0]) / 2)).move(0, .955, 0))))

# ---- the maker's lettering: squared, single-weight strokes with clipped corners, drawn for this truck
def letter_shapes(ch):
    """Outline and holes in a cell 1 high."""
    t, c = .235, .10
    if ch == 'H': w = .80; m = .5; h = t / 2 * .92; return w, [P2((0, 0), (t, 0), (t, m - h), (w - t, m - h), (w - t, 0), (w, 0), (w, 1), (w - t, 1), (w - t, m + h), (t, m + h), (t, 1), (0, 1))], []
    if ch == 'A': w = .84; return w, [P2((0, 0), (t, 0), (t, .24), (w - t, .24), (w - t, 0), (w, 0), (w, 1 - c * 1.6), (w - c * 1.6, 1), (c * 1.6, 1), (0, 1 - c * 1.6))], [P2((t, .24 + t * .9), (w - t, .24 + t * .9), (w - t, 1 - t * .95), (t, 1 - t * .95))]
    if ch == 'R': w = .82; return w, [P2((0, 0), (t, 0), (t, .36), (w - t - .10, .36), (w - t, .26), (w - t, 0), (w, 0), (w, .33), (w - .085, .43), (w, .52), (w, 1 - c), (w - c, 1), (0, 1))], [P2((t, .36 + t * .85), (w - t - .02, .36 + t * .85), (w - t - .02, 1 - t * .95), (t, 1 - t * .95))]
    if ch == 'O': w = .84; return w, [P2((c, 0), (w - c, 0), (w, c), (w, 1 - c), (w - c, 1), (c, 1), (0, 1 - c), (0, c))], [P2((t, t * .95), (w - t, t * .95), (w - t, 1 - t * .95), (t, 1 - t * .95))]
    if ch == 'W': w = 1.12; g = (w - 3 * t) / 2; return w, [P2((c, 0), (w - c, 0), (w, c), (w, 1), (w - t, 1), (w - t, t * .95), (2 * t + g, t * .95), (2 * t + g, .72), (t + g, .72), (t + g, t * .95), (t, t * .95), (t, 1), (0, 1), (0, c))], []
    if ch == '1': w = .46; return w, [P2((w - t - .02, 0), (w - .02, 0), (w - .02, 1), (w - t - .02, 1), (0, .80), (0, .64), (w - t - .02, .74))], []
    if ch == '5': w = .74; return w, [P2((c, 0), (w - c, 0), (w, c), (w, .62 - c), (w - c, .62), (t, .62), (t, 1 - t * .95), (w - .02, 1 - t * .95), (w - .02, 1), (0, 1), (0, .40), (w - t, .40), (w - t, t * .95), (0, t * .95), (0, c))], []
    if ch == '0': w = .76; return w, [P2((c, 0), (w - c, 0), (w, c), (w, 1 - c), (w - c, 1), (c, 1), (0, 1 - c), (0, c))], [P2((t, t * .95), (w - t, t * .95), (w - t, 1 - t * .95), (t, 1 - t * .95))]
    if ch == '4': w = .80; return w, [P2((w - t - .10, 0), (w - .10, 0), (w - .10, .22), (w, .22), (w, .22 + t * .9), (w - .10, .22 + t * .9), (w - .10, 1), (w - t - .22, 1), (0, .40), (0, .22), (w - t - .10, .22))], [P2((t * .95, .22 + t * .9), (w - t - .10, .22 + t * .9), (w - t - .10, .80))]
    if ch == 'x': w = .62; k = .17; return w, [P2((0, 0), (k * 1.3, 0), (w / 2, .21), (w - k * 1.3, 0), (w, 0), (w / 2 + k * .72, .33), (w, .66), (w - k * 1.3, .66), (w / 2, .45), (k * 1.3, .66), (0, .66), (w / 2 - k * .72, .33))], []
def wordmark(h, depth, text='HARROW', gap=.17, mat=P_, bevel=None, slant=0.0):
    x = 0; ms = []
    for ch in text:
        if ch == ' ': x += .45; continue
        w, o, hs = letter_shapes(ch); f = lambda p: np.stack([(p[:, 0] + x + slant * p[:, 1]) * h, p[:, 1] * h], 1); ms.append(extrude(f(o[0]), depth, bevel or depth * .32, [f(q) for q in hs], mat, back=False).move(z=depth / 2)); x += w + gap
    m = join(ms); m.uv = m.v[:, :2].copy()
    if mat == P_: m.ch[:] = new_chart()
    return m

def tail_lamps(s):
    o = tl_poly(); H = [band(BSIDE, resample(ccw(o), .06, True), [(.0015, .016), (.004, .045)], PLAS), panel(BSIDE.offset(-.044), o, feats=[np.stack([np.full(2, u), [.8, 1.3]], 1) for u in (-2.885, -2.91, -2.935, -2.96, -2.985)], du=.05, dv=.1, r=0, depth=0, mat=REFL, gap=0, chart=False, edge=.08)]
    ur = o[:, 0].min(); cells = [('lens_brake_', LENS_R, 1.094, TL_Y1 - .0045, 'brake'), ('lens_turn_r', LENS_A, .990, 1.090, 'turn'), ('lens_reverse_', LENS_C, TL_Y0 + .0045, .986, 'reverse')]; pv = np.array([.88, 1.07, -2.90]); L = []
    for nm, mt, y0, y1, lg in cells:
        q = rounded([(ur + .0045, y0, .009), (TL_Z - .0045, y0, .009), (TL_Z - .0045, y1, .009), (ur + .0045, y1, .009)], step=25); m = panel(BSIDE.offset(.0010), q, feats=[np.stack([np.full(2, u), [.8, 1.3]], 1) for u in np.linspace(-2.88, -3.0, 9)], du=.05, dv=.07, r=.003, depth=.014, mat=mt, gap=0, chart=False, edge=.06); L.append((nm, lens_uv(m, (0, y0)), lg))
    h = join(H)
    for sd, f in (('l', lambda m: m), ('r', lambda m: m.mirror())):
        p = pv * [1 if sd == 'l' else -1, 1, 1]; s.add('taillamp_' + sd, f(h), p, 'bed', {'part': 'Taillamp' + sd.upper()})
        for nm, m, lg in L: s.add(nm + sd, f(m), p, 'taillamp_' + sd, {'light': lg})

# ---- rear step bumper with the plate
def F_br(p):
    x, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]; h = -.55 * (y - .640) ** 2 - 1.1 * sp(y - .741, .0025) - 1.1 * sp(.556 - y, .0025); return smax((-3.070 + .020 * (x / .95) ** 2.4 - z) - h, x - .998 - h, .075)
RV = NoseRays(0.86, -2.93, .14, -1); RBUMP = Patch(F_br, RV, 0, 1.58)
PLATE_C, PLATE_Z = (0.0, .650), -3.052
def bumper_rear(s):
    we = .86 + .14 * np.pi / 2 + .115; y0, y1 = .546, .752; pr = rounded([(-.186, .562, .016), (.186, .562, .016), (.186, .738, .016), (-.186, .738, .016)], step=22); wl = [np.stack([np.full(2, sg * w), [.5, .8]], 1) for sg in (1, -1) for w in (.80, .85, .885, .92, .955, .99, 1.03, 1.075)]; yl = [np.stack([np.linspace(-we, we, 26), np.full(26, y)], 1) for y in (.553, .559, .585, .710, .736, .7425)]
    s.add('bumper_r', panel(RBUMP, rounded([(-we, y0, .02), (we, y0, .02), (we, y1, .02), (-we, y1, .02)], step=25), [pr], yl + wl, .16, .06, .003, .05, CHR, gap=0, hole_depth=.026, chart=False, edge=.1), (0, .64, -2.98), extras={'part': 'BumperR'})
    s.add('bumper_r', panel(RBUMP.offset(-.026), pr, du=.2, dv=.1, r=0, depth=0, mat=PLAS, gap=-.004, chart=False))
    pl = extrude(rrect(.3048, .1524, .012, step=20), .0022, .0006, mat='veh_plate', back=False, side_mat='veh_alloy').rot('y', 180); f = pl.m == MID('veh_plate'); pl = rectuv(pl, (-1, 0, 0), (0, 1, 0), size=(.3048, .1524)); s.add('license_plate', pl.move(PLATE_C[0], PLATE_C[1], PLATE_Z), (0, PLATE_C[1], PLATE_Z), 'bumper_r')
    for x, y in ((-.133, .711), (.133, .711), (-.133, .589), (.133, .589)): s.add('bumper_r', cyl(.0062, .004, 6, CHR, 'z', .001, c=(x, y, PLATE_Z - .003)))
    for sg in (1, -1): s.add('bumper_r', rbox(.040, .014, .016, .003, PLAS, (sg * .115, .7315, -3.053)))
    # tread pads: three across, ribbed
    tp = lambda x: np.interp(np.abs(x), *(lambda w: (w[:, 0], w[:, 1]))(np.array([(0, -3.060), (.6, -3.052), (.86, -3.040), (.93, -3.015), (.965, -2.975), (.975, -2.93)]))); xs = np.concatenate([np.linspace(-.975, -.32, 10), np.linspace(-.30, .30, 7), np.linspace(.32, .975, 10)])
    prof = [(0, .7475), (.004, .7565), (.012, .7595)] + [(.020 + .013 * k + e, .7595 - d) for k in range(6) for e, d in ((0, 0), (.004, .0025), (.007, .0025), (.011, 0))] + [(.112, .7595), (.118, .752)]; pr2 = np.array(prof); T = np.stack([np.column_stack([np.full(len(pr2), x), pr2[:, 1] - (.010 if abs(x) < .31 else 0), np.minimum(tp(x) + pr2[:, 0], -2.935)]) for x in xs], 0); g = grid(T, mat=PLAS, angle=30); s.add('bumper_r', g if g.fnorm()[:, 1].sum() > 0 else g.flip())
    # receiver, ball mount and wiring socket
    s.add('frame', rbox(.076, .076, .30, .006, 'veh_steel', (0, .500, -2.90))); s.add('frame', rbox(.92, .060, .060, .006, 'veh_steel', (0, .505, -2.80))); s.add('frame', rbox(.050, .050, .16, .004, 'veh_cast', (0, .500, -3.085))); s.add('frame', rbox(.062, .018, .085, .004, 'veh_cast', (0, .520, -3.165))); s.add('frame', cyl(.012, .05, 10, CHR, c=(0, .548, -3.170))); s.add('frame', sphere(.0238, 14, 9, CHR, (0, .588, -3.170))); s.add('frame', tube([(-.06, .5, -3.02), (.055, .5, -3.02), (.068, .488, -3.02)], .0078, 7, 'veh_steel')); s.add('frame', rbox(.055, .055, .05, .006, PLAS, (-.20, .505, -3.0)))

def box(s): bed(s); tailgate(s); tail_lamps(s); bumper_rear(s)
