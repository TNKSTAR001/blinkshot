"""Dashboard, instruments, steering, controls and the chase electronics in front of the driver."""
from kit import *
from surf_harrow import *
from chassis_harrow import bx, tb, rod, both, sm
from front_harrow import mark
from regions import *
D, PL, TR, RU, CH, DK, AL, PR, VI, SI = 'veh_dash', 'veh_plastic', 'veh_trim', 'veh_rubber', 'veh_chrome', 'veh_dark', 'veh_alloy', 'veh_print', 'veh_vinyl', 'veh_silver'
UP = np.array([0, 1., 0])
def at(m, o, n=(0, 0, -1.), roll=0.0):
    """Places a part drawn facing +Z (x to the viewer's right, y up) so that it faces along n."""
    n = norm(np.array(n, float)); y = norm(UP - n * n[1]); m = m if not roll else m.rot('z', roll); return m.basis(np.cross(y, n), y, n, np.array(o, float))
def quad(w, h, mat, c=(0, 0, 0)): a, b = w / 2, h / 2; return Mesh(np.array([(-a, -b, 0), (a, -b, 0), (a, b, 0), (-a, b, 0)], float) + c, [(0, 1, 2), (0, 2, 3)], np.tile([0, 0, 1.], (4, 1)), P2((0, 0), (1, 0), (1, 1), (0, 1)), mat)
def pr(w, h, name, c=(0, 0, 0), mat=PR): return put(quad(w, h, mat, c), PRINT, name)
def look(m, d): return m if (m.fnorm() @ np.array(d, float)).sum() > 0 else m.flip()
def knob(r, h, mat=TR, seg=14, tick=SI): return join([lathe([(r * 1.12, 0), (r * 1.08, h * .16), (r * .96, h * .22), (r * .88, h * .92), (r * .74, h), (.0001, h)], seg, mat, 40).rot('x', 90), sbox(r * .16, r * .62, .0012, tick, (0, r * .48, h), ('-z',))])
def button(w, h, d, mat=TR, c=(0, 0, 0)): return rbox(w, h, d, min(w, h) * .14, mat, (c[0], c[1], c[2] + d / 2))
def vent(w, h, n=5, mat=TR):
    m = [extrude(rrect(w, h, .012, step=45), .012, .003, [rrect(w - .016, h - .016, .006, step=90)], mat, False), quad(w - .014, h - .014, DK, (0, 0, -.016))]; hh = h - .018
    m += [sbox(w - .016, .0022, .014, mat).rot('x', 24).move(0, -hh / 2 + hh * (i + .5) / n, -.004) for i in range(n)] + [sbox(.0022, hh, .008, mat, (x * w, 0, -.012), ('-z',)) for x in (-.25, 0, .25)] + [sbox(.016, .006, .008, mat, (0, 0, .006), ('-z',))]; return join(m)

CX, CY, CZ = .390, 1.150, .815; CN = norm(np.array([0, .38, -.925]))              # cluster plate
WO, WN = np.array([.390, 1.150, .585]), norm(np.array([0, .407, -.914]))             # steering wheel
def dash(s):
    prof = P2((1.205, 1.200), (1.213, 1.05), (1.213, .86), (1.207, .765), (1.190, .728), (1.160, .720), (1.138, .727), (1.131, .741), (1.124, .741), (1.115, .733), (1.00, .738), (.945, .735), (.918, .744), (.800, .806), (.775, .830), (.765, .950)); pock = P2((1.205, 1.200), (1.213, 1.05), (1.213, .97), (1.212, .92), (1.205, .885), (1.150, .880), (1.105, .872), (1.092, .850), (1.084, .790), (1.080, .742), (1.00, .738), (.945, .735), (.918, .744), (.800, .806), (.775, .830), (.765, .950)); a, b = CX - .212, CX + .212
    xs = [-.842, -.835, -.70, -.52, -.34, -.18, 0, .10, a - .001, a, CX, b, b + .001, .70, .835, .842]; P = []
    for x in xs: q = (pock if a <= x <= b else prof).copy(); q[:, 1] += .030 * (abs(x) / .84) ** 2.2 * (q[:, 1] < 1.1); e = abs(x) > .84; q[:, 1] += e * .006 * (q[:, 1] < 1.1); q[:, 0] -= e * .004; P.append(np.column_stack([np.full(len(q), x), q]))
    P = np.array(P); wz = np.interp(np.abs(xs), [0, .8], [1.285, 1.175]); P[:, 0, 2] = wz; P[:, 0, 1] = 1.212; P[:, 1, 2] = np.minimum(P[:, 1, 2], wz - .06); top = look(grid(P[:, :8], mat=D, angle=50), (0, .6, -.8)); low = look(grid(P[:, 7:], mat=PL, angle=50), (0, 0, -1)); m = [top, low]
    for x, sg in ((-.842, -1), (.842, 1)): q = P[0 if sg < 0 else -1]; v, f = tri2d(ccw(q[:, [2, 1]])); m.append(look(Mesh(np.column_stack([np.full(len(v), x), v[:, 1], v[:, 0]]), f, None, None, D), (sg, 0, 0)))
    # defroster slots
    for x0 in (-.42, .30): m += [bx(.40, .004, .030, (x0, 1.2125, 1.10), TR, .0015)] + [sbox(.40, .0045, .003, DK, (x0, 1.2130, 1.090 + i * .010), ('-y',)) for i in range(3)]
    s.add('dash', join(m), (0, 1.1, .8), 'interior')
    # instrument hood: outer skin, lip and inner throat
    ang = np.linspace(0, np.pi, 19); sup = lambda w, y0, y1, k=.42: np.column_stack([CX - w * np.sign(np.cos(ang)) * np.abs(np.cos(ang)) ** k, y0 + (y1 - y0) * np.sin(ang) ** k]); R = [(.230, 1.080, 1.208, 1.000), (.232, 1.080, 1.248, .900), (.232, 1.080, 1.283, .780), (.230, 1.080, 1.291, .728), (.225, 1.082, 1.287, .717), (.217, 1.086, 1.280, .716), (.213, 1.088, 1.275, .724), (.200, 1.086, 1.232, .835), (.196, 1.082, 1.226, .860)]
    H = np.stack([np.column_stack([sup(w, y0, y1), np.full(19, z) + (.05 * np.clip((1.21 - sup(w, y0, y1)[:, 1]) / .13, 0, 1) if z < .8 and w > .2 else 0)]) for w, y0, y1, z in R], 0); h = grid(H, mat=D, angle=55); c = h.cent(); h = h if (h.fnorm()[:19 * 2] @ np.array([0, 1., 0])).sum() > 0 else h.flip(); s.add('dash', h)
    # cluster: printed plate, black mask with dial wells, clear lens, needles
    pw, ph = PLATE; s.add('dash', at(quad(pw, ph, 'veh_gauge'), (CX, CY, CZ), CN)); hole = [circle(DIALS[k][1] + .0010, 28 if DIALS[k][1] > .04 else 18, DIALS[k][0]) for k in DIALS] + [rrect(.030, .012, .003, (0, .046), 45), rrect(.030, .012, .003, (0, -.050), 45)]
    s.add('dash', at(join([extrude(rrect(pw + .044, ph + .040, .030, step=30), .010, .002, hole, TR, False)]).move(0, .004, .0052), (CX, CY, CZ), CN))
    lens = panel(Height(lambda uv: np.stack([uv[:, 0], uv[:, 1], .034 - .9 * uv[:, 1] ** 2 - .20 * uv[:, 1]], 1), 1), rrect(.398, .148, .028, (0, .004), 30), du=.1, dv=.03, r=0, depth=0, mat='veh_lens_clear', gap=0, chart=False); s.add('lens_cluster', at(look(lens, (0, 0, 1)), (CX, CY, CZ), CN), (CX, CY, CZ), 'interior')
    X = np.array([-1., 0, 0]); Y = norm(UP - CN * CN[1]); fr = np.stack([-X, Y, -CN], 1)
    for k, ((dx, dy), r, a0, a1, full) in DIALS.items():
        L = r * .80; o = np.array([CX, CY, CZ]) + X * dx + Y * dy + CN * .004; n = Mesh([(-.0012, -L * .20, 0), (.0012, -L * .20, 0), (.0016, 0, .0008), (.0005, L, 0), (-.0005, L, 0), (-.0016, 0, .0008)], [(0, 1, 2), (0, 2, 5), (5, 2, 3), (5, 3, 4)], None, None, 'veh_needle'); hub = lathe([(r * .13, -.002), (r * .13, .002), (r * .10, .0032), (.0001, .0034)], 14, TR, 40).rot('x', 90); s.add('needle_' + k, at(join([n, hub]), o, CN), o, 'interior', {'sweep': [a0, a1], 'range': list(full)}, fr)

def stack(s):
    n = norm(np.array([0, .13, -.99])); o = np.array([0, 1.030, .722]); A = lambda m, x=0, y=0, z=0: at(m.move(x, y, z), o, n); m = [A(extrude(rrect(.262, .330, .022, step=30), .034, .005, (), D, False), 0, 0, -.012)]
    m += [A(vent(.114, .064), x, .118, .004) for x in (-.062, .062)]
    # clock and hazard between and below the vents, radio head, climate panel, sockets
    m += [A(extrude(rrect(.192, .060, .005, step=45), .010, .002, (), TR, False), 0, .046, .005), A(pr(.182, .0533, 'radio'), 0, .046, .0102)] + [A(knob(.0105, .015), x, .046, .010) for x in (-.079, .079)] + [A(button(.0125, .0065, .0022, TR), -.0355 + i * .0142, .0278, .0102) for i in range(6)]
    m += [A(extrude(rrect(.206, .078, .010, step=45), .008, .002, (), TR, False), 0, -.032, .004), A(pr(.200, .0703, 'hvac'), 0, -.032, .0082)] + [A(knob(.0165, .018), x, -.032, .0082) for x in (-.066, 0, .066)]
    m += [A(extrude(rrect(.206, .040, .008, step=45), .008, .002, (), TR, False), 0, -.098, .004)] + [A(lathe([(.0145, 0), (.0145, .004), (.0115, .004), (.0110, -.012), (.0001, -.012)], 14, CH if i else TR, 30).rot('x', 90), -.070 + .045 * i, -.098, .008) for i in range(2)] + [A(button(.030, .018, .006, D), .020 + i * .038, -.098, .008) for i in range(3)] + [A(pr(.030, .009, 'switches'), .020 + i * .038, -.098, .0143) for i in ()]
    m.append(A(quad(.150, .004, DK), 0, .086, .0052)); s.add('dash', join(m)); d = A(quad(.083, .0195, 'veh_lcd'), 0, .0545, .0106); s.add('screen_radio', d, o, 'interior')
    # outboard vents, headlamp switch, dimmer, glove box with latch, passenger grab bar
    m = [at(vent(.112, .066), (sg * .738, 1.075, .752), (0, .05, -1)) for sg in (1, -1)] + [at(extrude(rrect(.070, .060, .008, step=45), .008, .002, (), TR, False), (.668, 1.02, .752), (0, .05, -1)), at(knob(.0155, .016), (.668, 1.02, .748), (0, .05, -1))]
    gn = norm(np.array([0, -.42, -.907])); go = np.array([-.455, .860, .772]); m += [at(extrude(rrect(.430, .128, .016, step=30), .016, .004, (), PL, False), go, gn), at(extrude(rrect(.438, .136, .018, step=30), .002, .0005, (), DK, False), go + gn * -.002, gn), at(join([extrude(rrect(.074, .030, .008, step=45), .006, .002, (), TR, False), rbox(.052, .014, .008, .003, TR, (0, -.002, .005))]).move(0, .040, .010), go, gn)]
    m += [sweep(sm([(-.250, 1.085, .738), (-.262, 1.080, .700), (-.300, 1.078, .692), (-.610, 1.078, .700), (-.648, 1.080, .708), (-.660, 1.085, .748)], 18), rrect(.030, .022, .009, step=45), up=(0, 1, 0), mat=D, angle=60)]
    m += [at(extrude(rrect(.40, .100, .014, step=30), .010, .003, (), PL, False), (.390, .862, .768), gn), at(button(.030, .012, .010, TR), (.62, .800, .800), gn)]; s.add('dash', join(m)); s.add('dash', at(mark(.0012, .85, SI), (-.455, 1.166, .719), (0, .20, -1)))

def steering(s):
    fr = np.stack([[1., 0, 0], norm(UP - WN * WN[1]), -WN], 1); A = lambda m: at(m, WO, WN); W = []; R, r = .1905, .0155; a = np.linspace(0, 2 * np.pi, 41)[:-1]; W.append(tube(np.column_stack([R * np.sin(a), R * np.cos(a), 0 * a]), r, 10, 'veh_wrap', closed=True))
    hub = [(.075, .060, -.046), (.079, .064, -.030), (.079, .064, -.010), (.074, .059, .000), (.060, .046, .006)]; rq = lambda w, h: rounded([(-w, -h * 1.05, .024), (w, -h * 1.05, .024), (w * .92, h, .024), (-w * .92, h, .024)], step=30); P = np.stack([np.column_stack([rq(w, h), np.full(len(rq(w, h)), z)]) for w, h, z in hub], 1); g = grid(P, closed_u=True, mat=D, angle=50); g = g if (g.fnorm() * (g.cent() - [0, 0, -.03])).sum() > 0 else g.flip(); v, f = tri2d(P[:, -1, :2]); W += [g, look(Mesh(np.column_stack([v, np.full(len(v), .006)]), f, np.tile([0, 0, 1.], (len(v), 1)), v, D), (0, 0, 1)), mark(.0016, .95, SI).move(0, .004, .006)]
    for an, w0 in ((0, .046), (180, .046), (-52, .030), (232, .030)):
        c_, s_ = np.cos(np.radians(an)), np.sin(np.radians(an)); y0 = -.012 if an in (0, 180) else -.030; W.append(sweep([(c_ * .055, y0 + s_ * .04, -.018), (c_ * .110, y0 * .8 + s_ * .105, -.016), (c_ * .185, y0 * .6 + s_ * .185, -.003)], rrect(w0, .013, .005, step=45), up=(0, 0, 1), mat=D, scale=[1.05, .86, .82], angle=60))
        if an in (0, 180): W += [rbox(.030, .026, .005, .002, TR, (c_ * .100, -.010, -.006))] + [sbox(.020, .004, .001, SI, (c_ * .100, -.010 + q, -.0030), ('-z',)) for q in (-.006, .006)]
    s.add('steering_wheel', A(join(W)), WO, 'interior', {'axis': 'local z', 'turns': 1.6}, fr)
    ax = -WN; c0 = WO + ax * .046; sec = rrect(.120, .108, .034, step=30); C = sweep([c0, c0 + ax * .02, c0 + ax * .12, c0 + ax * .24], sec, up=(0, 1, 0), mat=D, scale=[.90, 1.0, 1.08, 1.20], angle=50); K = [C, bx(.126, .004, .16, tuple(c0 + ax * .10), DK, .001, ('x', 24))]
    q = c0 + ax * .045; K += [tb([q + [.050, .002, 0], q + [.100, .012, -.004], q + [.165, .022, -.012]], .0058, 8, TR, 4), tube([q + [.150, .020, -.010], q + [.200, .027, -.016]], .0088, 10, TR), tb([q + [-.052, .010, .01], q + [-.080, .040, .000], q + [-.135, .090, -.018], q + [-.185, .118, -.035]], .0068, 8, SI, 7), lathe([(.0001, -.034), (.010, -.030), (.0135, -.010), (.0125, .018), (.0080, .030)], 12, TR, 60).rot('z', 58).rot('y', 12).move(*(q + [-.200, .127, -.040]))]
    k = q + ax * .03 + np.array([-.058, -.018, 0]); K += [cyl(.0155, .016, 14, TR, 'x', .002, c=k), sbox(.022, .020, .0022, SI, k + [-.018, -.002, 0]), tube(np.column_stack([0 * a[::4] - .034, .011 * np.sin(a[::4]) - .016, .011 * np.cos(a[::4])]) + k, .0009, 4, SI, closed=True), rbox(.006, .040, .018, .002, 'veh_orange', k + [-.034, -.047, .002])]
    s.add('dash', join(K))
    # pedals and dead pedal
    p = [bx(.052, .012, .135, (.250, .690, 1.000), RU, .005, ('x', 52)), rod((.250, .720, 1.045), (.245, .90, 1.20), .006, 6, 'veh_steel'), bx(.092, .058, .012, (.372, .742, .985), RU, .005, ('x', -22)), rod((.372, .750, .995), (.375, .98, 1.10), .009, 6, 'veh_steel'), bx(.070, .045, .012, (.700, .775, 1.010), RU, .005, ('x', -20)), rod((.700, .780, 1.02), (.700, .95, 1.14), .008, 6, 'veh_steel')]; p += [sbox(.080, .004, .004, RU, (.372, .742 + dy, .977 - dy * .4), ('+z',)) for dy in (-.018, -.006, .006, .018)]
    s.add('dash', join(p))

def helix(path, turns, r, wire, per=7, seg=3, mat=RU):
    p = sm(path, 60); T, S, U = frames(p); L = np.linspace(0, 1, turns * per + 1); idx = L * 59; g = lambda A: np.stack([np.interp(idx, np.arange(60), A[:, i]) for i in range(3)], 1); t = 2 * np.pi * turns * L; return tube(g(p) + g(S) * (r * np.cos(t))[:, None] + g(U) * (r * np.sin(t))[:, None], wire, seg, mat, caps=False)
def electronics(s):
    # weather tablet on a ball arm, right of the wheel, turned to the driver
    c = np.array([.045, 1.285, .672]); n = norm(np.array([.42, .20, -.88])); A = lambda m: at(m, c, n); T = [A(extrude(rrect(.262, .184, .020, step=30), .018, .004, (), RU, True)), A(extrude(rrect(.242, .164, .008, step=45), .004, .001, (), TR, False).move(0, 0, .0095))]
    for sx in (-1, 1):
        for sy in (-1, 1): T.append(A(rbox(.030, .030, .025, .008, RU, (sx * .118, sy * .079, 0))))
    T += [A(button(.012, .006, .0018, TR).move(x, -.0755, .0115)) for x in (-.05, -.025, 0, .025, .05)] + [A(pr(.050, .0125, 'tablet').move(0, .0757, .0117))]
    b0, b1, b2 = np.array([.060, 1.222, .840]), np.array([.060, 1.242, .815]), c - n * .030; T += [cyl(.032, .012, 16, TR, 'y', .003, c=(.060, 1.218, .845)), sphere(.0125, 10, 6, RU, b1), sphere(.0125, 10, 6, RU, b2), A(cyl(.028, .010, 14, TR, 'z', .002, c=(0, 0, -.014)))]; d = norm(b2 - b1); T += [tube([b1 - d * .012, b1 + d * .010, (b1 + b2) / 2, b2 - d * .010, b2 + d * .012], [.0165, .0180, .0125, .0180, .0165], 10, TR), rod((b1 + b2) / 2 + [-.030, .0, 0], (b1 + b2) / 2 + [.012, 0, 0], .0045, 6, SI), rbox(.030, .010, .012, .003, TR, (b1 + b2) / 2 + [-.036, 0, 0])]
    T.append(tb([c - n * .012 + [-.118, -.04, 0], c + [-.150, -.075, .04], (-.110, 1.215, .80), (-.085, 1.120, .760), (-.070, .955, .725)], .0022, 4, RU, 14)); s.add('tablet_mount', join(T), c, 'interior', {'anchor': 'Tablet'})
    s.add('screen_radar', A(quad(.2160, .1350, 'veh_screen').move(0, 0, .0121)), c, 'tablet_mount', {'anchor': 'Tablet', 'uv': '0-1'})
    # two-way radio on a bracket under the dash with its hand microphone and coiled cord
    o = np.array([-.005, .792, .770]); nn = norm(np.array([0, .22, -.975])); B = lambda m: at(m, o, nn); C = [B(rbox(.158, .052, .165, .004, TR, (0, 0, -.083))), B(pr(.154, .0503, 'cb').move(0, 0, .0004)), B(knob(.0095, .012).move(-.060, -.004, .0006)), B(knob(.0095, .012).move(.060, -.004, .0006)), B(knob(.0065, .010).move(.060, .0165, .0006)), B(cyl(.0085, .010, 10, SI, 'z', .002, c=(-.040, -.013, .005)))] + [B(sbox(.0025, .060, .10, 'veh_steel', (sx * .083, .012, -.08))) for sx in (-1, 1)] + [B(sbox(.168, .0025, .10, 'veh_steel', (0, .041, -.08))), B(cyl(.0085, .008, 8, TR, 'x', .002, c=(-.088, 0, -.08))), B(cyl(.0085, .008, 8, TR, 'x', .002, c=(.088, 0, -.08)))]
    h0 = np.array([-.158, .985, .716]); hn = norm(np.array([.10, .15, -.98])); H = lambda m: at(m, h0, hn); q = [rounded([(-.026 * k, -.040, .012), (.026 * k, -.040, .012), (.031 * k, .030, .014), (.0 * k, .042, .05), (-.031 * k, .030, .014)], step=30) for k in (1,)][0]; mic = [H(extrude(q, .030, .007, (), TR, True)), H(rbox(.008, .034, .016, .003, TR, (-.0300, .006, 0))), H(pr(.040, .030, 'handset').move(0, .012, .0152)), H(cyl(.0055, .018, 8, RU, 'y', .001, c=(0, -.046, 0)))]; C += [at(rbox(.034, .034, .012, .003, 'veh_steel'), h0 - hn * .020, hn)]
    s.add('radio_cb', join(C), o, 'interior'); s.add('radio_handset', join(mic), h0, 'interior', {'anchor': 'RadioHandset'}); s.add('radio_cb', helix([o + [.040, -.012, -.012], (-.010, .700, .700), (-.105, .665, .690), (-.185, .760, .700), (-.165, .890, .708), (-.158, .930, .716)], 24, .0065, .0017))
def front_cabin(s): dash(s); stack(s); steering(s); electronics(s)
if __name__ == '__main__':
    s = Scene(); s.add('interior', None); front_cabin(s)
    for k, n in s.nodes.items(): print(k, n.mesh.tris if n.mesh is not None else 0, end='; ')
    print(s.tris())
