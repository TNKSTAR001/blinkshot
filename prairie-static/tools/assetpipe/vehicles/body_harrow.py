"""Harrow 1500 bodywork: panels, glass, lamps, grille and bumpers. Built on the left side (+x) and mirrored where the truck is symmetric."""
from kit import *
import surf_harrow as S
from surf_harrow import *

GAP = 0.0026                                    # half of a 5.2 mm shut line
P_, PIN, TRIM, RUB, CHR, GLS, INP = 'veh_paint', 'veh_pinstripe', 'veh_trim', 'veh_rubber', 'veh_chrome', 'veh_glass', 'veh_paint_in'

SIDE_CAB = Patch(F_side, side_rays(1.4), 0, 1.4)
FEN = WrapRays(0.74, 2.42, 1.10, 0.25, 0.22, 1); FENDER = Patch(F_front, FEN, 0, 1.58)
BSR = WrapRays(0.84, -2.84, 1.285, 0.12, 0.09, -1); BEDSIDE = Patch(F_bed, BSR, 0, 1.58)

# ---- feature lines that keep the triangulation honest across tight curvature
def crease(k, m0, m1, deg=12.0):
    """Offsets across a slope change m0 -> m1 (softplus width k) at equal steps of surface angle."""
    a0, a1 = np.degrees(np.arctan([m0, m1])); n = max(1, int(round(abs(a1 - a0) / deg))); t = (np.arange(n) + .5) / n; m = np.tan(np.radians(a0 + (a1 - a0) * t)); q = np.clip((m - m0) / (m1 - m0), 1e-3, 1 - 1e-3); return k * np.log(q / (1 - q))
SPLIT, STRIPE, FINE0, FINE1 = -0.0155, -0.0215, -0.0265, -0.0295       # paint break and pinstripes, below the shoulder line
def shoulder_lines(z0, z1, paint=True, step=0.10):
    z = np.linspace(z0, z1, max(2, int(abs(z1 - z0) / step) + 1)); L = [np.stack([z, ysh(z) + o], 1) for o in np.concatenate([[-0.0105], crease(0.0030, 0, 0.86)])]
    L += [np.stack([z, ysh(z) + shoulder_h(z) + o], 1) for o in np.concatenate([crease(0.0085, 0.86, 0.095, 11), [0.045]])]
    if paint: L += [np.stack([z, ysh(z) + o], 1) for o in (SPLIT, STRIPE, FINE0, FINE1)]
    return L
def flare_lines(zc, y0):
    return [arch_curve(zc, d, y0, 26)[(slice(1, -1) if False else slice(None))] for d in (0.0265, 0.0318, 0.0372, 0.0700, 0.0820, 0.0960)]
def low_lines(z0, z1): z = np.linspace(z0, z1, max(2, int(abs(z1 - z0) / 0.14) + 1)); return [np.stack([z, 0 * z + y], 1) for y in (0.565, 0.60, 0.72, 0.755)]
def paint_split(m):
    """Pinstripe faces by position; the two paint colours themselves live in the body texture."""
    c = m.cent(); d = c[:, 1] - ysh(c[:, 2]); on = ((d < SPLIT) & (d > STRIPE)) | ((d < FINE0) & (d > FINE1)); return m.setmat(PIN, on & (m.m == MID(P_)) & (np.abs(c[:, 0]) > 0.86))

# ---- shut lines in side view, (z, y)
DOOR_F = rounded([(0.100, 0.578, 0.028), (1.196, 0.578, 0.055), (1.206, 1.214, 0.045), (0.990, 1.264, 0.05), (0.452, 1.797, 0.070), (0.100, 1.820, 0.008)], step=11)
DOOR_R = rounded([(0.100, 0.578, 0.028), (0.100, 1.820, 0.008), (-0.722, 1.803, 0.075), (-0.803, 1.300, 0.10), (-0.800, 0.578, 0.055)], step=11)
WIN_F = rounded([(0.152, BELT + 0.006, 0.012), (0.930, BELT + 0.006, 0.012), (0.895, 1.322, 0.012), (0.437, 1.752, 0.035), (0.152, 1.768, 0.022)], step=14)
WIN_R = rounded([(0.048, BELT + 0.006, 0.012), (0.048, 1.768, 0.022), (-0.676, 1.752, 0.045), (-0.750, 1.300, 0.03), (-0.7505, BELT + 0.006, 0.008)], step=14)

def corner_line(y):
    """Where the windshield plane meets the body side, before blending."""
    y = np.asarray(y, float); z = 0 * y + 0.6
    for _ in range(60): x = side(z, y); z = 0.5 * z + 0.5 * wind_z(x, y)
    return np.stack([x, y, z], 1)

DOORS = rounded([(1.196, 0.578, 0.055), (1.206, 1.214, 0.045), (0.990, 1.264, 0.05), (0.452, 1.797, 0.070), (0.100, 1.820, 0.6), (-0.722, 1.803, 0.075), (-0.803, 1.300, 0.10), (-0.800, 0.578, 0.055)], step=11)
FV = NoseRays(0.70, 2.42, 0.25); FACE = Patch(F_front, FV, 0, 1.58)
SIDE_FRONT = Patch(F_front, side_rays(1.4), 0, 1.4)
LAMP_Z, FACE_TOP, VIS_Y0 = 2.470, 1.105, 0.808                 # rear edge of the marker lens; hood and fender lower edge; top of the painted valance

def fenders(s):
    z = np.linspace(1.206, 2.42, 12); hoodcut = lambda z: 0.800 + 0.012 * sstep(1.9, 2.5, z)
    top = Patch(F_front, top_rays(2.4), 0, 1.6)
    # boundary pieces as 3D points, then into the wrap domain
    zz = np.linspace(1.216, 2.585, 24); hc = top(np.stack([hoodcut(zz), zz], 1))[0]
    us = np.linspace(LAMP_Z, 2.42 + 0.25 * np.radians(83), 26); lamp_top = np.stack([us, 0 * us + FACE_TOP], 1); P, _ = FENDER(lamp_top); keep = P[:, 0] > 0.812; lamp_top = lamp_top[keep]; pc = FENDER(lamp_top[-1:])[0]
    hc_uv = FEN.inv(hc); hc_uv = hc_uv[hc[:, 2] < pc[0, 2] - 0.004]
    arch = arch_curve(AX_F, 0.0, 0.500, 40); arch = np.vstack([arch[arch[:, 0] < AX_F], arch[(arch[:, 0] >= AX_F) & (arch[:, 1] > 0.61)], [[AX_F + ARCH_A, 0.600]]])
    rear_top = FEN.inv(top(P2((0.800, 1.066)))[0]); dt = DOOR_F[(DOOR_F[:, 0] > 1.0) & (DOOR_F[:, 1] > 1.1)]; dt = dt[(dt[:, 0] > 1.07)]
    dt3 = Patch(F_front, side_rays(1.4), 0, 1.4)(dt)[0]; dt_uv = FEN.inv(dt3); last = FEN.inv(top(P2((0.925, 1.066)))[0])
    out = np.vstack([P2((1.206, 0.500)), arch, P2((LAMP_Z, 0.600)), lamp_top, hc_uv[::-1], rear_top, last, dt_uv[::-1]])
    feats = [FEN.inv(FENDER(np.stack([l[:, 0], l[:, 1]], 1))[0]) for l in shoulder_lines(1.15, 2.60)] + [l[l[:, 1] > 0.52] for l in flare_lines(AX_F, 0.52)]
    vr = [np.stack([np.linspace(1.05, 2.72, 22), np.full(22, v)], 1) for v in (1.13, 1.165, 1.20, 1.235)]
    m = panel(FENDER, dedupe(out), feats=feats + vr, du=0.10, dv=0.055, r=0.002, depth=0.016, mat=P_, gap=GAP, aniso=(1, 1.6), edge=0.07)
    m = paint_split(m)
    # Wheel-arch return: rolled lip, then the black liner that fills the wheel house.
    a = arch_curve(AX_F, -GAP - 0.002, 0.46, 40)
    s.add('fender_l', m, (0.90, 1.10, 1.45), extras={'part': 'FenderL'}); s.add('fender_r', m.mirror(), (-0.90, 1.10, 1.45), extras={'part': 'FenderR'})
    return m

def hood(s):
    zc, yc, R = 2.47, 1.03, 0.16
    class HR:                                                     # vertical rays that swing forward around the nose
        def __call__(q, uv):
            x, t = uv[:, 0], uv[:, 1]; ph = np.maximum(t - zc, 0) / R; z = np.minimum(t, zc); d = np.stack([0 * x, np.cos(ph), np.sin(ph)], 1); return np.stack([x, 0 * x + yc, z], 1) + d * 0.9, -d
    H = Patch(F_front, HR(), 0, 0.88); xs = np.linspace(-0.812, 0.812, 33); vf = edge_at(H, xs, lambda P: P[:, 1] - FACE_TOP, 2.47, 2.47 + R * np.radians(120)); front = np.stack([xs, vf], 1)
    hx = lambda z: 0.800 + 0.012 * sstep(1.9, 2.5, z); zz = np.linspace(1.216, 2.56, 14); rear_x = np.linspace(0.80, -0.80, 17)
    # round the front corners a little in the domain
    out = np.vstack([np.stack([-hx(zz), zz], 1), front, np.stack([hx(zz[::-1]), zz[::-1]], 1), np.stack([rear_x, 1.347 - 0.205 * rear_x ** 2], 1)[1:-1]])
    dome = []
    for sg in (1, -1):
        for o in np.concatenate([crease(0.006, 0, 0.4, 7), 0.045 + crease(0.012, 0.4, 0, 7)]):
            z = np.linspace(1.28, 2.52, 12); dome.append(np.stack([sg * (0.430 - 0.075 * (z - 1.30) / 1.38 + o), z], 1))
    nose = [np.stack([np.linspace(-0.80, 0.80, 15), np.full(15, v)], 1) for v in (2.47, 2.505, 2.54, 2.575, 2.61, 2.645, 2.68)]
    m = panel(H, dedupe(out), feats=dome + nose, du=0.13, dv=0.13, r=0.0022, depth=0.020, mat=P_, gap=GAP, edge=0.08)
    s.add('hood', m, (0, 1.262, 1.262), extras={'part': 'Hood', 'open_axis': 'x', 'open_deg': -55})
    # inner panel: a pressed frame around four recesses, seen when the hood is up
    o2 = resample(inset(dedupe(out), .030), .11, True, 14); rec = [rounded([(sg * .06, 1.42, .05), (sg * .60, 1.44, .06), (sg * .62, 1.86, .06), (sg * .06, 1.86, .05)], step=30) for sg in (1, -1)] + [rounded([(sg * .06, 1.95, .05), (sg * .63, 1.95, .06), (sg * .64, 2.36, .08), (sg * .06, 2.40, .05)], step=30) for sg in (1, -1)]
    s.add('hood', panel(H.offset(-.034), o2, rec, du=.16, dv=.16, r=.004, depth=-.020, mat=PIN, gap=0, hole_r=.004, hole_depth=-.020, edge=.12, chart=False, flip=True)); s.add('hood', panel(H.offset(-.012), inset(dedupe(o2), .02), du=.2, dv=.2, r=0, depth=0, mat=PIN, gap=0, edge=.2, chart=False, flip=True)); return m

def doors(s):
    for nm, out, win, zr, part in (('door_fl', DOOR_F, WIN_F, (0.1, 1.206), 'DoorFL'), ('door_rl', DOOR_R, WIN_R, (-0.803, 0.1), 'DoorRL')):
        feats = shoulder_lines(zr[0] - .05, zr[1] + .05) + low_lines(zr[0] - .05, zr[1] + .05) + [P2((zr[0] - .05, BELT - 0.012), (zr[1] + .05, BELT - 0.012))]
        m = panel(SIDE_CAB, out, [win], feats, 0.15, 0.075, 0.0020, 0.014, P_, (1, 1.5), hole_depth=0.016, gap=GAP, edge=0.09); m = paint_split(m); hz = zr[1] - 0.012
        s.add(nm, m, (0.945, 0.9, hz), extras={'part': part}); s.add(nm[:-1] + 'r', m.mirror(), (-0.945, 0.9, hz), extras={'part': part[:-1] + 'R'})
        # glass sits 13 mm below the frame
        g = panel(SIDE_CAB.offset(-0.0135), inset(ccw(win), -0.012), du=0.14, dv=0.12, r=0, depth=0, mat=GLS, gap=0, chart=False, edge=0.1)
        gn = 'glass_' + nm[5:]; s.add(gn, g, (0.92, BELT, np.mean(zr)), nm, {'part': 'Glass' + part[4:]}); s.add(gn[:-1] + 'r', g.mirror(), (-0.92, BELT, np.mean(zr)), nm[:-1] + 'r', {'part': 'Glass' + part[4:-1] + 'R'})

def cab(s):
    """Cab shell around the doors: rocker, quarters, back panel, windshield pillars and the roof skin, joined without visible seams."""
    CABR = WrapRays(0.70, -0.90, 1.72, 0.22, 0.16, -1); Q = Patch(F_cab, CABR, 0, 1.58); parts = []; YS0, YS1, XB, Y0 = 1.735, 1.800, 0.700, 0.492
    d = DOORS; ub = -0.90 - 0.22 * np.pi / 2
    # -- quarter panel, from the rear door cut round to the back
    rear = d[(d[:, 0] < -0.70) & (d[:, 1] < YS0)]; rear = rear[np.argsort(rear[:, 1], kind='stable')]; rear = rear[rear[:, 0] < -0.795 + 0.2 * (rear[:, 1] > 1.2)]
    zt = np.interp(YS0, d[(d[:, 0] < -0.5) & (d[:, 1] > 1.2)][:, 1][::-1] if d[(d[:, 0] < -0.5) & (d[:, 1] > 1.2)][0, 1] > 1.5 else d[(d[:, 0] < -0.5) & (d[:, 1] > 1.2)][:, 1], d[(d[:, 0] < -0.5) & (d[:, 1] > 1.2)][:, 0][::-1] if d[(d[:, 0] < -0.5) & (d[:, 1] > 1.2)][0, 1] > 1.5 else d[(d[:, 0] < -0.5) & (d[:, 1] > 1.2)][:, 0])
    seam_top = np.stack([np.linspace(zt, ub, 14), YS0 + (YS1 - YS0) * sstep(zt, ub, np.linspace(zt, ub, 14))], 1); backv = np.linspace(YS1, 0.62, 16)
    q_out = np.vstack([P2((-0.800, Y0), (-0.800, 0.578)), resample(np.vstack([rear, [[zt, YS0]]]), 0.08), seam_top[1:], np.stack([0 * backv + ub, backv], 1)[1:], P2((ub, Y0))])
    sm = lambda uv: (np.abs(uv[:, 0] - ub) < 1e-6) | (np.abs(uv[:, 1] - np.interp(uv[:, 0], seam_top[::-1, 0], seam_top[::-1, 1])) < 1e-5) * (uv[:, 1] > 1.7) | ((np.abs(uv[:, 0] + 0.800) < 1e-6) & (uv[:, 1] < 0.5785))
    q = panel(Q, dedupe(q_out), feats=shoulder_lines(-0.79, ub - .02) + low_lines(-0.79, ub - .02) + [np.stack([np.full(12, u), np.linspace(0.45, 1.86, 12)], 1) for u in (-0.90, -0.955, -1.0, -1.045, -1.09, -1.135, -1.18)], du=0.12, dv=0.09, r=0.002, depth=0.014, mat=P_, gap=GAP, edge=0.09, seam=sm, resamp=False, aniso=(1.3, 1)); parts.append(paint_split(q))
    # -- rocker
    rk = np.vstack([P2((-0.800, Y0), (1.206, Y0), (1.206, 0.562)), d[(d[:, 1] < 0.60) & (d[:, 0] > 1.1)][:0], P2((1.190, 0.578), (-0.800, 0.578))]); rk = resample(rk, 0.16, True)
    parts.append(panel(SIDE_CAB, rk, feats=low_lines(-0.85, 1.25)[:1], du=0.2, dv=0.05, r=0.002, depth=0.014, mat=P_, gap=GAP, seam=lambda uv: np.abs(uv[:, 0] + 0.800) < 1e-6, resamp=False))
    # -- windshield pillars
    AR = AxisRays((0.812, 1.215, 0.965), (0.655, 1.800, 0.415), (1, 0, 0)); AP = Patch(F_cab, AR, 0, 0.58)
    al = d[(d[:, 0] > 0.3) & (d[:, 1] > 1.255) & (d[:, 0] < 1.02)]; al = al[np.argsort(al[:, 1])]; al = np.vstack([[[1.075, 1.238]], al[al[:, 1] < YS0], [[np.interp(YS0, al[:, 1], al[:, 0]), YS0]]]); A3 = SIDE_CAB(al)[0]
    yy = np.linspace(1.225, 1.80, 14); c = corner_line(yy); gx = c[:, 0] - 0.056; G3 = Patch(F_cab, PlaneRays((0, 1.262, 1.262), (1, 0, 0), (0, 0.6480, -0.7616)), 0, 2.4); wr = G3.ray; ge = np.stack([gx, yy, wind_z(gx, yy)], 1); GE = G3(wr.inv(ge))[0]
    a_uv, g_uv = AR.inv(A3), AR.inv(GE); ta, tg = a_uv[-1], g_uv[-1]; k = np.linspace(0, 1, 7)[1:-1, None]; top = ta + (tg - ta) * k; bot = g_uv[0] + (a_uv[0] - g_uv[0]) * k
    p_out = np.vstack([a_uv, top, g_uv[::-1], bot]); lt = lambda uv: np.abs((uv - ta)[:, 0] * (tg - ta)[1] - (uv - ta)[:, 1] * (tg - ta)[0]) < 1e-7
    parts.append(panel(AP, p_out, feats=[np.stack([np.linspace(-0.1, 0.9, 12), np.full(12, a * 0.13)], 1) for a in np.radians([5, 20, 35, 50, 65, 80, 95])], du=0.12, dv=0.03, r=0.002, depth=0.014, mat=P_, gap=GAP * .5, seam=lt, resamp=False, aniso=(1, 2)))
    # -- roof skin down to the door cuts, header and back seam
    R = ROOF; RI = PIL.inv
    dt = d[(d[:, 1] > YS0) & (d[:, 0] < 0.6) & (d[:, 0] > zt)]; dt = dt[np.argsort(dt[:, 0])]; dt = np.vstack([[[zt, YS0]], resample(dt, 0.12), [[al[-1, 0], YS0]]]); D3 = SIDE_CAB(dt)[0]
    seamA = AP(top)[0]; seamQ = Q(seam_top)[0]; hx = np.linspace(GE[-1, 0], -GE[-1, 0], 13)[1:-1]; yh = 1.843 - (1.843 - 1.80) * (np.abs(hx) / GE[-1, 0]) ** 2.6; H3 = G3(wr.inv(np.stack([hx, yh, wind_z(hx, yh)], 1)))[0]
    B3 = Patch(F_cab, rear_rays(), 0, 3.2)(np.stack([np.linspace(-XB, XB, 9)[1:-1], np.full(7, YS1)], 1))[0]; mx = lambda a: a * [-1, 1, 1]
    left = np.vstack([seamQ[::-1], D3[1:], seamA, GE[-1:]]); loop = np.vstack([B3, left, H3, mx(left)[::-1]]); r_uv = dedupe(RI(loop)); seamp = RI(np.vstack([seamQ, B3, mx(seamQ)])); s2 = [RI(np.vstack([D3[-1:], seamA, GE[-1:]])), RI(np.vstack([B3[-1:], seamQ[::-1]])), RI(np.vstack([mx(seamQ), B3[:1]])), RI(B3), RI(mx(np.vstack([D3[-1:], seamA, GE[-1:]])))]
    rs = lambda uv: polydist(s2, uv, [False] * 5) < 2e-4
    rings = [np.array([RI(R(np.stack([cx + (hw + e) * np.cos(t) if False else np.clip((hw + e) * np.cos(t) * 1.6, -(hw + e), hw + e), np.clip((hz + e) * np.sin(t) * 1.6, -(hz + e), hz + e) - 0.21], 1))[0]) for cx, hw, hz, t in [(0, 0.52, 0.51, np.linspace(0, 2 * np.pi, 49))]][0]) for e in (0.03, 0.075, 0.115, 0.155, 0.195)]
    parts.append(panel(R, r_uv, feats=rings, du=0.19, dv=0.19, r=0.002, depth=0.012, mat=P_, gap=GAP, seam=rs, resamp=False)); roof = parts.pop()
    # -- back panel with the rear window
    BK = Patch(F_cab, rear_rays(), 0, 3.2); bv = backv[::-1]; ex = np.linspace(-XB, XB, 9)
    bx = Q(np.stack([0 * bv + ub, bv], 1))[0]; bo = np.vstack([np.stack([bx[:, 0], bx[:, 1]], 1), np.stack([ex[::-1][1:-1], np.full(7, YS1)], 1), np.stack([-bx[::-1, 0], bx[::-1, 1]], 1), np.stack([ex[1:-1], np.full(7, 0.62)], 1)])
    REARWIN = rounded([(-0.618, 1.338, 0.05), (0.618, 1.338, 0.05), (0.582, 1.752, 0.06), (-0.582, 1.752, 0.06)], step=15)
    bs = lambda uv: (np.abs(np.abs(uv[:, 0]) - np.interp(uv[:, 1], bx[:, 1], bx[:, 0])) < 1e-5) | (np.abs(uv[:, 1] - YS1) < 1e-6)
    parts.append(panel(BK, bo, [REARWIN], [np.stack([np.linspace(-.8, .8, 9), np.full(9, y)], 1) for y in (0.70, 0.95, 1.20, 1.30, 1.335, 1.37)], du=0.16, dv=0.12, r=0.003, depth=0.012, mat=P_, gap=GAP, seam=bs, resamp=False, hole_depth=0.02))
    shell = join([parts[0], parts[0].mirror(), parts[1], parts[1].mirror(), parts[2], parts[2].mirror(), parts[3]]); s.add('cab', shell, (0, 0.6, 0), extras={'part': 'Frame'}); s.add('roof', roof, (0, 1.8, -0.2), 'cab', {'part': 'Roof'})
    # -- glass: windshield sits 7 mm under the pillar surface, with a black reveal moulding and a frit band
    yb = 1.228; xs = np.linspace(-1, 1, 21); top_e = np.stack([hx, yh], 1); L = np.stack([gx, yy], 1)
    edge3 = np.vstack([np.stack([L[:, 0], L[:, 1]], 1), top_e, np.stack([-L[::-1, 0], L[::-1, 1]], 1), np.stack([np.linspace(-L[0, 0], L[0, 0], 13)[1:-1], np.full(11, yb)], 1)]); W = Patch(F_wind, wr, 0, 2.4); wu = wr.inv(np.stack([edge3[:, 0], edge3[:, 1], wind_z(edge3[:, 0], edge3[:, 1])], 1)); wu = rounded([(p[0], p[1], 0.035 if i in (len(L) - 1, len(L) + len(top_e)) else 0) for i, p in enumerate(ccw(wu))], step=20)
    s.add('windshield', panel(W.offset(-0.007), wu, du=0.16, dv=0.12, r=0, depth=0, mat=GLS, gap=0.001, chart=False, edge=0.12), (0, 1.262, 1.262), 'cab', {'part': 'Windshield'})
    s.add('cab', band(W, ccw(wu), [(-0.004, 0.012), (-0.003, 0.0035), (0.002, 0.002), (0.009, 0.0035), (0.010, 0.0085)], RUB, angle=50))
    fr = ccw(resample(wu, 0.12, True)); s.add('cab', panel(W.offset(-0.0125), fr, [inset(rounded([(p[0], p[1], 0) for p in fr]), 0.030)], du=.2, dv=.2, r=0, depth=0, mat='veh_frit', gap=0.002, chart=False, edge=.12))
    s.add('rear_glass', panel(BK.offset(-0.010), inset(ccw(REARWIN), -0.012), du=0.16, dv=0.14, r=0, depth=0, mat=GLS, gap=0, chart=False), (0, 1.338, -1.05), 'cab', {'part': 'RearGlass'})
    s.add('cab', band(BK, ccw(REARWIN), [(-0.008, -0.0015), (-0.004, -0.0045), (0.004, -0.0035), (0.012, 0.004), (0.012, 0.011)], RUB, angle=50))
    # slider frame in the rear window
    for x in (-0.205, 0.205):
        q = P2((x - .009, 1.332), (x + .009, 1.332), (x + .009, 1.758), (x - .009, 1.758)); s.add('cab', panel(BK.offset(-0.0065), q, du=.1, dv=.12, r=0.002, depth=0.008, mat=TRIM, gap=0, chart=False))
    # drip mouldings on the roof
    for sg in (1, -1):
        z = np.linspace(-0.93, 0.42, 16); P, N = R(RI(Patch(F_cab, top_rays(2.4), 0, 1.4)(np.stack([sg * (0.648 + 0.012 * (z / 0.9)), z], 1))[0])); s.add('roof', sweep(P + N * 0.0006, P2((-0.008, -0.002), (0.008, -0.002), (0.006, 0.0035), (-0.006, 0.0035))[::1], (0, 1, 0), mat=RUB, angle=50))
    # door openings: outer wall, sealing land, inner wall, rubber bead
    for D in (DOOR_F, DOOR_R):
        p = resample(ccw(D), 0.17, True, 14); j = band(SIDE_CAB, p, [(-GAP, 0.013), (-GAP, 0.041), (0.021, 0.041), (0.022, 0.088)], INP, angle=40); c = j.cent(); j = j.sub(~((np.abs(c[:, 2] - 0.100) < 0.006) & (c[:, 1] > 0.61) & (c[:, 1] < 1.79) & (np.abs(j.fnorm()[:, 2]) > 0.7 * np.linalg.norm(j.fnorm(), axis=1)) & (side(c[:, 2], c[:, 1]) - c[:, 0] < 0.0405)))
        b = band(SIDE_CAB, p, [(0.0045, 0.0415), (0.0072, 0.0312), (0.0125, 0.0312), (0.0150, 0.0415)], RUB, angle=80); s.add('cab', join([j, j.mirror(), b, b.mirror()]))

PIL = PillowRays(0.52, -0.72, 0.30, 1.62, 0.24); ROOF = Patch(F_cab, PIL, 0, 1.18)
if __name__ == '__main__':
    sc = Scene(); fenders(sc); hood(sc); doors(sc); cab(sc); print({k: n.mesh.tris for k, n in sc.nodes.items()})
