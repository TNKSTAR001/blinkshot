"""Harrow 1500 face: visor frame, grille, lamps, bumper. The whole band wraps round the corners as one black mask with bright rims."""
from kit import *
from surf_harrow import *
from body_harrow import *

LENS_C, LENS_R, LENS_A, REFL, PLAS = 'veh_lens_clear', 'veh_lens_red', 'veh_lens_amber', 'veh_reflector', 'veh_trim'
GX, VY0, VY1 = 0.517, VIS_Y0 + 0.012, FACE_TOP - 0.018          # grille half width, visor opening top and bottom
LAMP_C, LAMP_W, LAMP_H = (0.670, 0.982), 0.214, 0.150            # sealed-beam lamp
PARK_C, PARK_H = (0.670, 0.856), 0.046
MARK_W0 = 0.806

def w_side(ys, z=LAMP_Z): return FV.inv(SIDE_FRONT(np.stack([np.full(len(ys), z), ys], 1))[0])[:, 0]
def fpos(w, y, off=0.0): return FACE.offset(off)(P2((w, y)))[0][0]
def fframe(w, y):
    """Local frame on the face: right (toward +x), up, outward normal."""
    P, N = FACE(P2((w, y))); X = norm(FACE(P2((w + 1e-3, y)))[0][0] - P[0]); Z = N[0]; X = norm(X - Z * (X @ Z)); return P[0], X, np.cross(Z, X), Z

def rimstrip(poly, mat=CHR, w=0.0075, h=0.0045):
    """Bright rolled bezel along an opening, sitting on the face."""
    return band(FACE, resample(ccw(poly), 0.09, True), [(-w, 0.0005), (-w * .82, -h * .75), (-w * .35, -h), (0.0, -h * .72), (0.0022, 0.001), (0.0022, 0.012)], mat, angle=75)

def visor(s):
    ys = np.linspace(VIS_Y0, FACE_TOP, 6); we = w_side(ys); top = np.stack([np.linspace(we[-1], -we[-1], 31), np.full(31, FACE_TOP)], 1); bot = np.stack([np.linspace(-we[0], we[0], 31), np.full(31, VIS_Y0)], 1)
    out = np.vstack([np.stack([we, ys], 1), top[1:-1], np.stack([-we[::-1], ys[::-1]], 1), bot[1:-1]])
    gh = rounded([(-GX, VY0, .016), (GX, VY0, .016), (GX, VY1, .016), (-GX, VY1, .016)], step=20); wo = float(w_side(np.array([0.95]), LAMP_Z + 0.0105)[0]); lh = rounded([(0.546, VY0, .016), (wo, VY0, .016), (wo, VY1, .016), (0.546, VY1, .016)], step=20)
    vl = [np.stack([np.full(2, sg * w), [0.80, 1.11]], 1) for sg in (1, -1) for w in (0.78, 0.83, 0.88, 0.93, 0.98, 1.02, 1.05)]
    s.add('grille', panel(FACE, out, [gh, lh, lh * [-1, 1]], vl, 0.16, 0.05, 0.0018, 0.012, PLAS, hole_depth=0.016, gap=GAP, edge=0.075, chart=False), (0, 0.95, 2.66), extras={'part': 'BumperF', 'note': 'mask, grille and badge; follows the hood latch panel'})
    s.add('grille', rimstrip(gh)); r = rimstrip(lh); s.add('grille', join([r, r.mirror()])); return gh, lh, wo

def grille(s, gh):
    # recess wall, dark back, vertical tines, one bar
    s.add('grille', band(FACE, resample(ccw(gh), .12, True), [(0.0015, 0.010), (0.006, 0.060)], PLAS)); parts = []
    for i in range(33):
        w = -0.496 + i * 0.031; o, X, Y, Z = fframe(w, 0.95); sec = [(-0.0032, -0.034), (-0.0022, 0.0), (0.0022, 0.0), (0.0032, -0.034)]
        P = np.array([[o + X * a + Z * (b - 0.016) + Y * (y - 0.95) for a, b in sec] for y in (VY0 - .004, VY1 + .004)]); parts.append(grid(P, mat=PLAS, angle=50, flip=False))
    m = join(parts); fn = m.fnorm(); c = m.cent(); s.add('grille', m if (fn[:, 2].sum() > 0) else m.flip())
    # cross brace behind the tines so the recess reads as built
    ws = np.linspace(-GX - .004, GX + .004, 15); P, N = FACE(np.stack([ws, 0 * ws + 0.948], 1)); hw = 0.0235
    sec = [(0.0, -hw), (0.012, -hw), (0.0195, -hw + 0.004), (0.0225, -hw + 0.011), (0.0235, 0.0), (0.0225, hw - 0.011), (0.0195, hw - 0.004), (0.012, hw), (0.0, hw)]
    B = np.array([[p + n * (a - 0.021) + [0, b, 0] for a, b in sec] for p, n in zip(P, N)]); bar = grid(B, mat=P_, angle=50); bar = bar if (bar.fnorm()[:, 2].sum() > 0) else bar.flip(); bar.ch[:] = new_chart(); s.add('grille', zone(bar, 'bone'))
    badge(s, fframe(0.0, 0.948), 0.0035, 'grille', 1.0)

def mark(depth=0.0025, size=1.0, mat=CHR):
    """The Harrow mark: a drag harrow seen side on, one beam and five raked tines."""
    k = size; pts = [(-0.040, 0.0175), (0.040, 0.0175), (0.0435, 0.0105), (0.0435, 0.0070)]
    for i in range(5):
        x = 0.036 - i * 0.018; pts += [(x + 0.0042, 0.0070), (x - 0.0025, -0.0185), (x - 0.0060, -0.0185), (x - 0.0042, 0.0070)]
    pts += [(-0.0435, 0.0070), (-0.0435, 0.0105)]; return extrude(np.array(pts) * k, depth, 0.0007 * k, mat=mat, back=False).move(z=depth / 2)
def badge(s, fr, lift, node, k=1.0, mirror=False):
    o, X, Y, Z = fr; plate = extrude(rrect(0.124 * k, 0.058 * k, 0.010 * k), 0.006, 0.0015, mat=CHR, back=False).move(z=0.003); face = extrude(rrect(0.114 * k, 0.048 * k, 0.007 * k), 0.0012, 0.0004, mat='veh_enamel', back=False).move(z=0.0064); m = join([plate, face, mark(0.0026, 0.93 * k).move(z=0.0068)]); s.add(node, m.basis(X, Y, Z, o + Z * lift))

def lamps(s, lh, wo):
    ho = resample(ccw(lh), 0.07, True); (cx, cy), (px, py) = LAMP_C, PARK_C
    lamp = rrect(LAMP_W, LAMP_H, 0.020, LAMP_C, 18); park = rrect(LAMP_W, PARK_H, 0.010, PARK_C, 22); mk = rounded([(MARK_W0, VY0 + .010, .010), (wo - .010, VY0 + .010, .010), (wo - .010, VY1 - .010, .010), (MARK_W0, VY1 - .010, .010)], step=22)
    B = FACE.offset(-0.013); H = [band(FACE, ho, [(0.0015, 0.012), (0.0055, 0.016)], PLAS)]
    H.append(panel(B, lh, [lamp, park, mk], [np.stack([np.full(2, w), [0.80, 1.11]], 1) for w in (0.83, 0.88, 0.93, 0.98, 1.02)], .12, .06, .0016, 0, PLAS, hole_depth=0.020, gap=0.004, chart=False, edge=.07))
    # chrome retaining ring and reflector bowl behind the sealed beam
    H.append(band(B, resample(lamp, .07, True), [(-0.0065, -0.0002), (-0.005, -0.0055), (0.0, -0.0065), (0.0045, -0.003), (0.006, 0.004)], CHR, angle=80)); o, X, Y, Z = fframe(*LAMP_C); Zf = norm(np.array([Z[0] * 0.25, 0, 1.0])); Xf = norm(np.cross([0, 1, 0], Zf)); Yf = np.cross(Zf, Xf); oL = o - Z * 0.010
    lp = resample(rrect(LAMP_W - .010, LAMP_H - .010, .016, (0, 0), 18), .045, True); n = len(lp); rows = []
    for t in np.linspace(0, 1, 6): k = np.cos(t * 1.42); q = lp * k; d = 0.080 * np.sin(t * 1.42) / np.sin(1.42); rows.append(oL + np.outer(q[:, 0], Xf) + np.outer(q[:, 1], Yf) - Zf * (d + 0.004))
    bowl = grid(np.stack(rows, 1), closed_u=True, mat=REFL, angle=180); bowl = bowl.flip() if (bowl.fnorm()[:, 2].sum() < 0) else bowl; H.append(bowl); H.append(cyl(0.013, 0.034, 10, CHR, 'z', 0.003).basis(Xf, Yf, Zf, oL - Zf * 0.045)); H.append(sphere(0.011, 8, 5, 'veh_bulb').basis(Xf, Yf, Zf, oL - Zf * 0.028))
    # lamp lens: gently domed, square shoulders
    dome = lambda c, w, h, a: (lambda uv: a * (1 - np.clip(np.abs((uv[:, 0] - c[0]) / (w / 2)), 0, 1) ** 4) * (1 - np.clip(np.abs((uv[:, 1] - c[1]) / (h / 2)), 0, 1) ** 4) - 0.012)
    lens = panel(Displace(FACE, dome(LAMP_C, LAMP_W, LAMP_H, .0095)), lamp, du=.035, dv=.03, r=0, depth=0, mat=LENS_C, gap=0.001, chart=False, edge=.05); lens = lens_uv(lens, LAMP_C)
    pk = lens_uv(panel(Displace(FACE, dome(PARK_C, LAMP_W, PARK_H, .004)), park, du=.05, dv=.015, r=0.002, depth=.012, mat=LENS_A, gap=0.0005, chart=False, edge=.06), PARK_C)
    mr = lens_uv(panel(FACE.offset(-0.0065), mk, feats=[np.stack([np.full(2, w), [0.80, 1.11]], 1) for w in np.linspace(.83, 1.06, 11)], du=.05, dv=.09, r=0.0022, depth=.012, mat=LENS_A, gap=0.0005, chart=False, edge=.06), (0.93, 0.95))
    for L in (park, mk): H.append(panel(FACE.offset(-0.030), L, du=.05, dv=.05, r=0, depth=0, mat=REFL, gap=0, chart=False, edge=.06))
    # adjuster screws: small, but they sell the lamp as a serviceable part
    for a, b in ((cx - .055, cy + LAMP_H / 2 + .012), (cx + LAMP_W / 2 + .010, cy - .03)): o2, X2, Y2, Z2 = fframe(a, b); H.append(cyl(0.0042, 0.004, 8, CHR, 'z', 0.001).basis(X2, Y2, Z2, o2 - Z2 * 0.0115))
    house = join(H); pv = (0.72, 0.95, 2.62)
    for sd, f in (('l', lambda m: m), ('r', lambda m: m.mirror())):
        q = np.array(pv) * [1 if sd == 'l' else -1, 1, 1]; pr = 'HeadlampL' if sd == 'l' else 'HeadlampR'; s.add('headlamp_' + sd, f(house), q, extras={'part': pr}); s.add('lens_head_' + sd, f(lens), q, 'headlamp_' + sd, {'light': 'head'}); s.add('lens_turn_f' + sd, f(pk), q, 'headlamp_' + sd, {'light': 'turn'}); s.add('lens_marker_f' + sd, f(mr), q, 'headlamp_' + sd, {'light': 'marker'})
def lens_uv(m, c, k=1.0): r = m.copy(); r.uv = np.stack([np.nan_to_num(r.uv[:, 0]) * k, (r.v[:, 1] - c[1]) * k], 1); return r

# ---- valance and bumper
def F_bf(p):
    x, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]; h = -0.85 * (y - 0.640) ** 2 - 1.1 * sp(y - 0.742, 0.0028) - 1.1 * sp(0.533 - y, 0.0028) - 0.16 * (sp(y - 0.697, 0.002) - sp(y - 0.722, 0.002)); return smax(z - (2.782 - 0.074 * (x / 0.9) ** 2.2) - h, x - (1.010 - 0.035 * np.clip(2.70 - z, 0, 1)) - h, 0.150)
BV = NoseRays(0.78, 2.50, 0.25); BUMP = Patch(F_bf, BV, 0, 1.45)
def bumper_front(s):
    ys = np.linspace(0.600, VIS_Y0, 5); we = w_side(ys); n = 27
    out = np.vstack([np.stack([we, ys], 1), np.stack([np.linspace(we[-1], -we[-1], n), np.full(n, VIS_Y0)], 1)[1:-1], np.stack([-we[::-1], ys[::-1]], 1), np.stack([np.linspace(-we[0], we[0], n), np.full(n, 0.600)], 1)[1:-1]])
    s.add('grille', zone(panel(FACE, out, feats=[np.stack([np.full(2, sg * w), [0.55, 0.9]], 1) for sg in (1, -1) for w in (0.80, 0.88, 0.96, 1.03)], du=.2, dv=.09, r=.002, depth=.014, mat=P_, gap=GAP, edge=.09), 'red'))
    y0, y1 = 0.522, 0.7555; wend = float(BV.inv(np.array([[1.0, 0.64, 2.345]]))[0, 0]); fog = [rrect(0.128, 0.078, 0.016, (sg * 0.600, 0.606), 20) for sg in (1, -1)]; slot = rounded([(-0.300, 0.574, .018), (0.300, 0.574, .018), (0.318, 0.648, .018), (-0.318, 0.648, .018)], step=20)
    o = rounded([(-wend, y0, .03), (wend, y0, .03), (wend, y1, .03), (-wend, y1, .03)], step=20); yl = [np.stack([np.linspace(-wend, wend, 24), np.full(24, y)], 1) for y in (0.531, 0.537, 0.560, 0.690, 0.6955, 0.6985, 0.7205, 0.7235, 0.738, 0.7455)]; wl = [np.stack([np.full(2, sg * w), [0.5, 0.78]], 1) for sg in (1, -1) for w in (0.81, 0.86, 0.91, 0.96, 1.01, 1.06, 1.11, 1.16)]
    s.add('bumper_f', panel(BUMP, o, fog + [slot], yl + wl, .15, .05, .003, .045, CHR, gap=0, hole_depth=.03, edge=.09, chart=False, inward=None), (0, 0.64, 2.70), extras={'part': 'BumperF'})
    # rubber strip in the step, black top pad
    q = rounded([(-wend + .03, 0.6985, .006), (wend - .03, 0.6985, .006), (wend - .03, 0.7205, .006), (-wend + .03, 0.7205, .006)], step=40); s.add('bumper_f', panel(BUMP, q, feats=wl, du=.2, dv=.02, r=.0025, depth=.002, mat=RUB, gap=0, chart=False, edge=.12) if False else panel(BUMP.offset(0.0045), q, feats=wl, du=.2, dv=.02, r=.0025, depth=.006, mat=RUB, gap=0, chart=False, edge=.12))
    s.add('bumper_f', panel(BUMP.offset(-0.030), slot, du=.2, dv=.08, r=0, depth=0, mat=PLAS, gap=-.004, chart=False))
    for i in range(4): ws = np.linspace(-.312, .312, 9); P, N = BUMP(np.stack([ws, 0 * ws + 0.583 + i * .0185], 1)); s.add('bumper_f', sweep(P - N * .014, P2((-.010, -.0025), (.010, -.0025), (.010, .0025), (-.010, .0025)), (0, 1, 0), mat=PLAS, angle=30, caps=False))
    for sg in (1, -1):
        c = (sg * .600, .606); s.add('bumper_f', panel(BUMP.offset(-0.020), rrect(.134, .084, .016, c), [rrect(.112, .062, .010, c)], du=.1, dv=.1, r=.0015, depth=0, mat=PLAS, gap=0, hole_depth=.02, chart=False)); s.add('bumper_f', panel(BUMP.offset(-0.045), rrect(.120, .070, .010, c), du=.1, dv=.1, r=0, depth=0, mat=REFL, gap=0, chart=False)); s.add('lens_fog_' + ('l' if sg > 0 else 'r'), lens_uv(panel(BUMP.offset(-0.0215), rrect(.114, .064, .010, c), du=.05, dv=.04, r=0, depth=0, mat=LENS_C, gap=0, chart=False), c), (sg * .6, .606, 2.73), 'bumper_f', {'light': 'fog'})
        # tow hooks
        x = sg * 0.435; path = spline(np.array([(x, .492, 2.60), (x, .490, 2.735), (x, .470, 2.772), (x, .436, 2.762), (x, .424, 2.728), (x, .432, 2.700)]), 4); s.add('bumper_f', tube(path, np.interp(np.linspace(0, 1, len(path)), [0, .7, 1], [.0135, .0125, .009]), 8, 'veh_cast'))
    # top pad between bumper and body, and the lower air dam
    ws = np.linspace(-wend + .02, wend - .02, 41); P, N = BUMP(np.stack([ws, 0 * ws + 0.7535], 1)); nb = N * [1, 0, 1]; G = np.stack([P + [0, .001, 0], P + [0, .0065, 0] - nb * .004, P + [0, .0075, 0] - nb * .012, P + [0, .0070, 0] - nb * .060, P + [0, -.010, 0] - nb * .064], 1); m = grid(G, mat=PLAS, angle=50); s.add('bumper_f', m if m.fnorm()[:, 1].sum() > 0 else m.flip())
    F_ad = lambda p: smax(p[:, 2] - (2.700 - 0.085 * (np.abs(p[:, 0]) / 0.8) ** 2.2 - 0.12 * (0.52 - p[:, 1])), np.abs(p[:, 0]) - 0.925, 0.12); AD = Patch(F_ad, NoseRays(0.74, 2.46, .2), 0, 1.45); we2 = 0.74 + .2 * np.radians(75)
    s.add('bumper_f', panel(AD, rounded([(-we2, .400, .05), (we2, .400, .05), (we2, .535, 0), (-we2, .535, 0)], step=20), [rrect(.30, .055, .012, (sg * .0 + sg * .38, .462), 25) for sg in ()], [np.stack([np.linspace(-we2, we2, 13), np.full(13, y)], 1) for y in (.425, .440, .455)], .15, .06, .003, .010, PLAS, gap=0, chart=False, edge=.12), (0, .64, 2.7))

def face(s): gh, lh, wo = visor(s); grille(s, gh); lamps(s, lh, wo); bumper_front(s)
