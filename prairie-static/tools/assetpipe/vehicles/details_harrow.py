"""Exterior fittings: cowl, wipers, handles, mirrors, seals, mouldings, steps, badges and the high brake lamp."""
from kit import *
from surf_harrow import *
from body_harrow import SIDE_CAB, WIN_F, WIN_R, BEDSIDE, SIDE_FRONT, BELT
from bed_harrow import wordmark
from chassis_harrow import bx, tb, rod, both, sm
TR, RU, CH, AL, ST = 'veh_trim', 'veh_rubber', 'veh_chrome', 'veh_alloy', 'veh_steel'
WS = Patch(F_wind, front_rays(3.3), 0, 4.0)
def pair(s, l, m, pivot, parent=None, extras=None, rot=None):
    """Adds a left-hand part and its mirror image."""
    p = np.array(pivot, float); s.add(l + 'l', m, p, parent and parent + 'l', extras, rot); s.add(l + 'r', m.mirror(), p * [-1, 1, 1], parent and parent + 'r', extras, None if rot is None else np.diag([-1., 1, 1]) @ rot @ np.diag([-1., 1, 1]))
def strip(patch, us, vs, prof, mat, along='z', taper=0.0, caps=True):
    """A moulding laid on a surface: prof is (across, out) points; the ends sink into the panel when tapered."""
    us, vs = np.asarray(us, float), np.asarray(vs, float); rows = []; n = len(us); k = np.ones(n)
    if taper: k[[0, -1]] = taper
    for q, (a, o) in enumerate(prof): P, N = patch(np.stack([us, vs + a * (k if taper else 1)], 1)); rows.append(P + N * (o * k)[:, None])
    m = grid(np.stack(rows, 1), mat=mat, angle=50); P, N = patch(np.stack([us, vs], 1)); m = m if (m.fnorm() * N.mean(0)).sum() > 0 else m.flip(); return m
def facing(patch, u, v, m, off=0.0):
    """Moves a part modelled facing +Z onto a surface, local x running rearward on the left-hand side."""
    P, N = patch(P2((u, v))); n = N[0]; y = norm(np.array([0, 1, 0]) - n * n[1]); return m.basis(np.cross(y, n), y, n, P[0] + n * off)

def cowl(s):
    x = np.linspace(-.795, .795, 25); zh = 1.347 - .205 * x ** 2 + .006; yh = hood_y(x, zh); yg = np.full(25, 1.240); g, _ = WS(np.stack([x, yg], 1)); zg = g[:, 2]; edge = sstep(.80, .74, np.abs(x)); rows = [np.column_stack([x, yh - .030, zh - .001]), np.column_stack([x, yh - .012, zh - .004]), np.column_stack([x, yh - .012 - .012 * edge, zh - .014]), np.column_stack([x, yh - .034 * edge - .006, zh - .026 * edge - .006])]
    mid = np.column_stack([x, 1.224 + 0 * x, zg + .012]); rows += [rows[-1] * .45 + mid * .55, mid, np.column_stack([x, 1.236 + 0 * x, zg + .0035]), np.column_stack([x, 1.244 + 0 * x, zg - .008])]; m = grid(np.stack(rows, 1), mat=TR, angle=50); m = m if m.fnorm()[:, 1].sum() > 0 else m.flip(); s.add('cowl', m, (0, 1.24, 1.27), 'cab')
    B = []
    for sg in (1, -1):
        for i in range(13):
            xx = sg * (.20 + i * .032); z0 = 1.347 - .205 * xx ** 2 - .022; q = WS(P2((xx, 1.240)))[0][0, 2] + .020; y0 = hood_y(np.array([xx]), np.array([z0]))[0] - .030; a, b = np.array([xx, y0, z0]), np.array([xx, 1.232, q]); d = norm(b - a); B.append(sbox(.012, .009, np.linalg.norm(b - a), TR, skip=('-y',)).basis(np.array([1., 0, 0]), norm(np.cross(d, [1., 0, 0])), d, (a + b) / 2))
    B += [cyl(.009, .012, 8, TR, 'y', .002, c=(x0, 1.256, 1.30)) for x0 in (.30, -.30)]; s.add('cowl', join(B))

def wiper(s, nm, x0, y0, L, reach):
    P0, N = WS(P2((x0, y0))); P0, n = P0[0], N[0]; px = lambda x, y, o: WS(P2((x, y)))[0][0] + WS(P2((x, y)))[1][0] * o; hx = x0 - reach; ym = y0 + .038
    parts = [cyl(.013, .030, 10, TR, 'y', .003).basis(norm(np.cross(n, [0, 0, 1.])), n, np.cross(norm(np.cross(n, [0, 0, 1.])), n), P0 + n * .012), sweep([px(x0, y0, .026), px(x0 - .07, y0 + .012, .034), px(x0 - reach * .55, y0 + .026, .031), px(hx + .02, ym, .024)], rrect(.017, .007, .002, step=90), up=n, mat=TR, scale=[1.2, 1.1, .85, .65], angle=50)]
    xs = np.linspace(hx + L / 2, hx - L / 2, 9); ys = ym + (hx - xs) * .035; pts = lambda o: np.array([px(a, b, o) for a, b in zip(xs, ys)]); parts += [sweep(pts(.0065), P2((-.0030, -.0065), (.0010, -.0070), (.0040, .0060), (-.0040, .0060)), up=n, mat=RU, angle=30, fixed_up=False), sweep(pts(.0145), P2((-.005, -.0015), (.005, -.0015), (.004, .0020), (-.004, .0020)), up=n, mat=TR, angle=30)]
    br = [px(hx + L * .27, ym - L * .27 * .035, .015), px(hx, ym, .0245), px(hx - L * .27, ym + L * .27 * .035, .015)]; parts.append(sweep(br, P2((-.004, -.002), (.004, -.002), (.004, .002), (-.004, .002)), up=n, mat=TR, angle=60))
    zax = norm(np.cross(np.array([1., 0, 0]), n)); s.add(nm, join(parts), P0, 'cab', {'axis': 'local y'}, np.stack([np.cross(n, zax), n, zax], 1))
def wipers(s): wiper(s, 'wiper_l', .505, 1.262, .50, .335); wiper(s, 'wiper_r', -.125, 1.262, .50, .335)

def handles(s):
    m = [extrude(rrect(.172, .058, .014, step=30), .007, .002, (), TR, False).move(0, 0, .0025), extrude(rrect(.120, .036, .010, step=30), .002, .0005, (), 'veh_dark', False).move(-.012, 0, .0062), sweep([(-.074, .002, .004), (-.066, .002, .020), (-.014, .002, .026), (.038, .002, .020), (.046, .002, .004)], rrect(.026, .009, .003, step=45), up=(0, 0, 1), mat=TR, angle=60), cyl(.0095, .006, 12, CH, 'z', .0015, cap0=False, c=(.068, 0, .008)), bx(.0022, .009, .0012, (.068, 0, .0112), 'veh_dark', .0003)]; m = join(m)
    pair(s, 'door_f', facing(SIDE_CAB, .245, 1.012, m), (.945, .9, 1.194)); pair(s, 'door_r', facing(SIDE_CAB, -.660, 1.012, m), (.945, .9, .088))

def mirrors(s):
    W, H = .172, .238; prof = [(0, 1.0), (.010, 1.03), (.036, 1.02), (.060, .93), (.076, .74), (.083, .40)]; sec = rrect(W, H, .034, step=22); P = np.stack([np.column_stack([-sec * k, np.full(len(sec), z)]) for z, k in prof], 1); m = grid(P, closed_u=True, mat=TR, angle=60); c = m.cent() - [0, 0, .03]; m = m if (m.fnorm() * c).sum() > 0 else m.flip(); e = P[:, -1]; v, f = tri2d(ccw(e[:, :2])); cap = Mesh(np.column_stack([v, np.full(len(v), .083)]), f, np.tile([0, 0, 1.], (len(v), 1)), None, TR); inn = np.stack([np.column_stack([-sec * k, np.full(len(sec), z)]) for z, k in ((0, 1.0), (-.003, .975), (.000, .945), (.011, .935))], 1); b = grid(inn, closed_u=True, mat=TR, angle=60); b = b if (b.fnorm()[:, 2] * -1).sum() > 0 else b.flip()
    gl = panel(Height(lambda uv: np.stack([uv[:, 0], uv[:, 1], .0085 + .010 * ((uv[:, 0] / W) ** 2 + (uv[:, 1] / H) ** 2)], 1), 1), rrect(W * .94, H * .94, .030, step=22), du=.06, dv=.06, r=0, depth=0, mat='veh_mirror', gap=0, chart=False); gl = gl if gl.n[:, 2].mean() < 0 else gl.flip(); gl.uv = np.stack([.5 + gl.v[:, 0] / W, .5 + gl.v[:, 1] / H], 1)
    tilt = lambda q: q.rot('y', -7).rot('x', -2).move(1.128, 1.398, .885); body = tilt(join([m, cap, b])); P0, N0 = SIDE_CAB(P2((.905, 1.242))); n = N0[0]; base = facing(SIDE_CAB, .905, 1.240, extrude(rrect(.115, .062, .018, step=30), .016, .004, (), TR, False).move(0, 0, .004)); arms = [tb([(.952, 1.246, .905 + dz), (1.000, 1.272, .900 + dz), (1.045, 1.318 + dy, .912 + dz * .6), (1.090, 1.345 + dy, .925 + dz * .5)], .0095, 8, TR, 7) for dz, dy in ((.032, .055), (-.030, -.012))]
    pair(s, 'mirror_', join([body, base] + arms), (1.045, 1.31, .905), None, {'part': 'MirrorL/R'}); pair(s, 'mirror_glass_', tilt(gl), (1.128, 1.398, .892), 'mirror_')
    for k in 'lr': s.nodes['mirror_' + k].parent = 'door_f' + k

def seals(s):
    for nm, win, hz in (('door_f', WIN_F, 1.194), ('door_r', WIN_R, .088)):
        w = resample(ccw(win), .17, True, 14); m = [band(SIDE_CAB, w, [(-.0010, .0035), (.0035, .0016), (.0090, .0050), (.0100, .0135)], RU, angle=70), band(SIDE_CAB, w, [(.0100, .0140), (.0085, .0220), (-.0010, .0250)], RU, angle=70)]; z0, z1 = win[:, 0].min(), win[:, 0].max(); zs = np.linspace(z0 - .006, z1 + .004, 8); m.append(strip(SIDE_CAB, zs, 0 * zs + BELT - .0015, [(-.0095, .0006), (-.0085, .0048), (.0030, .0062), (.0065, .0030), (.0075, -.0060)], RU))
        a, b = (.128, 1.186) if nm == 'door_f' else (-.782, .076); zs = np.concatenate([[a, a + .014], np.linspace(a + .15, b - .15, 5), [b - .014, b]]); m.append(strip(SIDE_CAB, zs, 0 * zs + .800, [(-.0255, .0002), (-.0215, .0075), (-.0110, .0105), (.0110, .0105), (.0215, .0075), (.0255, .0002)], TR, taper=.30)); m.append(strip(SIDE_CAB, zs[1:-1], 0 * zs[1:-1] + .800, [(-.0045, .0103), (-.0035, .0118), (.0035, .0118), (.0045, .0103)], CH)); pair(s, nm, join(m), (.945, .9, hz))

def steps(s):
    p = [(.52, .475, 1.13), (.80, .470, 1.13), (.925, .462, 1.08), (.955, .458, .96), (.957, .458, .40), (.957, .458, -.60), (.955, .458, -.84), (.925, .462, -.955), (.80, .470, -1.00), (.52, .475, -1.00)]; m = [tube(sm(p, 26), .0375, 12, TR, caps=False)]
    for z in (.62, -.42): m.append(extrude(rrect(.40, .058, .020, step=30), .010, .003, (), RU, False).rot('x', -90).rot('y', 90).move(.957, .4935, z))
    m += [bx(.46, .045, .010, (.70, .468, z), ST, .003) for z in (.78, -.10, -.78)]; s.add('steps', both(join(m)), (0, .46, 0))

def badges(s):
    w = wordmark(.048, .0045, '1500', mat=CH, bevel=.0009, slant=.16); b = w.bounds(); w = w.move(*(-(b[0] + b[1]) / 2 * [1, 1, 0])); m = facing(SIDE_FRONT, 1.262, .985, w, .0006); pair(s, 'fender_', m, (.95, .95, 1.9))
    R = Patch(F_cab, rear_rays(), 0, 2.4); P, N = R(P2((0, 1.822))); n = N[0]; y = norm(np.array([0, 1, 0]) - n * n[1]); X = np.cross(y, n); put = lambda q, o: q.basis(X, y, n, P[0] + n * o); s.add('cab', put(join([extrude(rrect(.330, .036, .012, step=30), .020, .004, (), TR, False)]), .004)); s.add('lens_brake_high', put(extrude(rrect(.300, .020, .007, step=45), .004, .0015, (), 'veh_lens_red', False), .0155), P[0], 'cab')
    # drip rail feet and fuel-door finger notch are part of the panels; the tie of cab to bed gets its rubber bumper here
def decals(s):
    """Vinyl lettering laid over the paint; the picture is a cut-out atlas."""
    from regions import DECAL, put
    def lay(patch, u, v, w, h, name, turn):
        us, vs = np.linspace(u - w / 2, u + w / 2, 5), np.linspace(v - h / 2, v + h / 2, 4); g = np.stack(np.meshgrid(us, vs, indexing='ij'), -1).reshape(-1, 2); P, N = patch(g); q = np.stack([(g[:, 0] - us[0]) / w, (g[:, 1] - vs[0]) / h], 1); q[:, 0] = 1 - q[:, 0] if turn else q[:, 0]; i = np.arange(4)[:, None] * 4 + np.arange(3)[None]; f = np.concatenate([np.stack([a, b, c], -1).reshape(-1, 3) for a, b, c in ((i, i + 4, i + 5), (i, i + 5, i + 1))]); m = Mesh(P + N * .0009, f, N, q, 'veh_decal'); m = m if (m.fnorm() * N.mean(0)).sum() > 0 else Mesh(m.v, m.f[:, ::-1], N, q, 'veh_decal'); return put(m, DECAL, name)
    # on the left-hand side the viewer's right is towards the rear, so u runs against z; the right-hand copy is built from the mirrored shape with its text turned back
    for nm, patch, u, v, w, h, reg, piv in (('door_f', SIDE_CAB, .655, .915, .520, .183, 'door', (.945, .9, 1.194)), ('bed', BEDSIDE, 0, 0, .250, .0977, 'fourx4', (0, .8, -1.1))):
        c = (u, v) if nm != 'bed' else tuple(BEDSIDE_AT(-2.52, .985)); l = lay(patch, c[0], c[1], w, h, reg, True); r = lay(patch, c[0], c[1], w, h, reg, False).mirror()
        if nm == 'bed': s.add('bed', join([l, r]))
        else: s.add('door_fl', l); s.add('door_fr', r)
def BEDSIDE_AT(z, y): P, _ = Patch(F_bed, side_rays(1.4), 0, 1.6)(P2((z, y))); from body_harrow import BSR; return BSR.inv(P)[0]
def fittings(s): cowl(s); wipers(s); handles(s); mirrors(s); seals(s); steps(s); badges(s); decals(s)
