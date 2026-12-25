"""Frame, suspension, driveline, exhaust, tank, wheelhouses and engine bay. What a low camera sees, and what is under the hood when it is opened or torn off.

Moving groups: hub_fl/fr (knuckle, rotor, caliper: steer with the wheel, do not spin), susp_fl/fr (arms: rotate about Z at the inner pivots),
axle_rear (translates and rolls with the rear wheels). Everything else is bolted to the frame.
"""
from kit import *
from surf_harrow import *
ST, CA, AL, RU, TR = 'veh_steel', 'veh_cast', 'veh_alloy', 'veh_rubber', 'veh_trim'
def bx(w, h, d, c, mat=ST, r=.005, rot=None): m = rbox(w, h, d, r, mat); m = m if rot is None else m.rot(*rot); return m.move(*c)
def sm(path, n):
    """n points spaced evenly along a smooth curve through the given ones."""
    p = spline(np.array(path, float), 12); d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]); t = np.linspace(0, d[-1], n); return np.stack([np.interp(t, d, p[:, i]) for i in range(p.shape[1])], 1)
def tb(path, r, segs=7, mat=ST, n=0, caps=False): return tube(sm(path, n) if n else np.array(path, float), r, segs, mat, caps=caps)
def both(m): return join([m, m.mirror()])
def rod(a, b, r, segs=8, mat=ST, caps=True): return tube([a, b], r, segs, mat, caps=caps, up=(.3, 1, .2))

def rail_y(z): return np.interp(z, RZ, RY)
RAIL = np.array([(.425, .585, 2.58), (.425, .578, 2.28), (.430, .565, 1.98), (.440, .545, 1.58), (.462, .492, 1.18), (.470, .470, .90), (.470, .470, -.82), (.470, .505, -1.12), (.470, .605, -1.42), (.470, .650, -1.66), (.470, .655, -1.98), (.470, .650, -2.35), (.470, .640, -2.875)])
RZ, RY = RAIL[::-1, 2], RAIL[::-1, 1]
def frame(s):
    p = sm(RAIL[::-1], 24); sec = rounded([(-.032, -.073, .010), (.032, -.073, .010), (.032, .073, .010), (-.032, .073, .010)], step=90); k = np.ones((len(p), 2)); k[:, 1] = np.interp(p[:, 2], [-2.9, -2.2, 1.4, 2.6], [.72, 1, 1, .78]); parts = [both(sweep(p, sec, mat=ST, scale=k, fixed_up=True, angle=50))]
    for z, y, h, d, r in ((2.44, .575, .10, .09, .01), (.12, .425, .06, .14, .01), (-2.83, .640, .10, .06, .008)): parts.append(bx(.86 if z < 2 else .80, h, d, (0, y, z), ST, r))
    parts.append(tb([(-.45, .50, 1.56), (-.34, .41, 1.56), (0, .39, 1.56), (.34, .41, 1.56), (.45, .50, 1.56)], .042, 8, ST, 9)); parts += [rod((-.45, y, z), (.45, y, z), r, 10) for y, z, r in ((.53, -1.13, .036), (.660, -2.12, .03))]
    parts.append(both(join([bx(.10, .012, .11, (.52, rail_y(z) + .055, z), ST, .003) for z in (.95, -.05, -.98)] + [cyl(.032, .048, 10, RU, 'y', .006, c=(.535, rail_y(z) + .086, z)) for z in (.95, -.05, -.98)])))
    # bed sills and floor
    hat = P2((-.055, 0), (-.038, .008), (-.030, .072), (.030, .072), (.038, .008), (.055, 0)) * [1, -1]
    for z in (-1.24, -1.44, -2.22, -2.50, -2.80): parts.append(sweep([(-.76, .842, z), (.76, .842, z)], hat, csect=False, mat=ST, angle=20))
    parts.append(both(join([bx(.05, max(.77 - rail_y(z) - .073, .01), .06, (.47, (.77 + rail_y(z) + .073) / 2, z), ST, .003) for z in (-1.24, -1.44, -2.22, -2.50, -2.80)]))); parts.append(Mesh([(-.79, .843, -1.12), (.79, .843, -1.12), (.79, .843, -2.90), (-.79, .843, -2.90)], [(0, 1, 2), (0, 2, 3)], None, None, ST).flip()); parts[-1] = parts[-1] if parts[-1].n[0, 1] < 0 else parts[-1].flip()
    # brake and fuel lines, wiring loom along the left rail
    for o, r in ((0, .0045), (.014, .0045), (.034, .009)): z = np.linspace(1.1, -1.35, 9); parts.append(tube(np.column_stack([0 * z + .428, rail_y(z) + .045 - o, z]), r, 5, ST if r < .006 else RU, caps=False))
    s.add('frame', join(parts), (0, 0, 0), extras={'part': 'Frame'})

def exhaust(s):
    R = .029; parts = [tb([(-.26, .62, 1.52), (-.30, .52, 1.40), (-.30, .44, 1.20), (-.27, .415, .95), (-.24, .41, .82)], R, 9, CA, 12), tb([(.26, .62, 1.52), (.29, .50, 1.40), (.26, .42, 1.22), (.06, .385, 1.14), (-.16, .39, 1.08), (-.25, .41, .92)], R, 9, CA, 14), tb([(-.24, .41, .46), (-.25, .405, .10), (-.27, .405, -.18)], R, 9, CA, 5),
        tb([(-.29, .42, -.80), (-.30, .43, -1.00), (-.30, .52, -1.32), (-.31, .600, -1.62), (-.33, .610, -1.95), (-.42, .53, -2.20), (-.66, .455, -2.37), (-.86, .430, -2.46), (-.955, .420, -2.52)], R, 10, CA, 24)]
    ov = lambda L, a, b, c, m: lathe([(.35, -L / 2 - .05), (1, -L / 2), (1.03, -L / 2 + .012), (1, -L / 2 + .024), (1, L / 2 - .024), (1.03, L / 2 - .012), (1, L / 2), (.35, L / 2 + .05)], 16, m, 40, 'z').scale(a, b, 1).move(*c)
    parts += [ov(.28, .062, .046, (-.24, .41, .64), CA), ov(.50, .118, .066, (-.28, .415, -.48), CA)]; tip = lathe([(.029, 0), (.034, .002), (.034, .09), (.030, .088), (.030, .01)], 14, 'veh_chrome', 40, 'z').rot('y', 122).move(-.935, .422, -2.505); parts.append(tip)
    for z in (-.10, -.86, -2.02): parts.append(bx(.012, .10, .02, (-.30, .48 + (.11 if z < -1.5 else 0), z), RU, .003))
    s.add('exhaust', join(parts), (0, 0, 0))

def fuel_tank(s):
    o = rounded([(-.150, -.105, .035), (.150, -.105, .035), (.150, .085, .030), (-.150, .085, .030)], step=30); m = extrude(o, 1.02, .02, (), ST, True, segs=1).move(.275, .455, -.565); fl = bx(.325, .008, 1.05, (.275, .462, -.565), ST, .002); parts = [m, fl]
    for z in (-.28, -.86): q = np.vstack([o, o[:1]]) * 1.02; q = np.array([a for a in q if a[1] < .07]); q = q[np.argsort(np.arctan2(q[:, 1] - .3, q[:, 0]))]; parts.append(sweep(np.column_stack([q[:, 0] + .275, q[:, 1] + .455, 0 * q[:, 0] + z]), P2((-.02, -.002), (.02, -.002), (.02, .002), (-.02, .002)), up=(0, 1, 0), mat=ST, angle=50))
    parts.append(tb([(.40, .52, -1.02), (.56, .60, -1.10), (.74, .80, -1.18), (.90, .95, -1.23)], .024, 8, RU, 8)); s.add('fuel_tank', join(parts), (.275, .455, -.565), extras={'part': 'FuelTank'})

def driveline(s):
    c = (0, .52, 0); t = [lathe([(.205, 0), (.205, .02), (.185, .05), (.135, .20), (.125, .24)], 16, AL, 40, 'z').rot('y', 180).move(0, .53, 1.08), bx(.23, .24, .46, (0, .53, .62), AL, .03), bx(.27, .05, .34, (0, .392, .66), ST, .012), bx(.16, .18, .16, (0, .52, .34), AL, .02), bx(.34, .24, .15, (.05, .485, .17), AL, .035), cyl(.085, .19, 14, AL, 'z', .01, c=(0, .52, .16)), cyl(.070, .19, 14, AL, 'z', .01, c=(.17, .445, .17)), bx(.20, .04, .10, (0, .405, .13), RU, .01)]
    t += [bx(.012, .20, .012, (sx * .118, .53, z), AL, .003) for sx in (-1, 1) for z in (.50, .62, .74)]; s.add('transmission', join(t), (0, .52, .55), extras={'part': 'Transmission'})
    def shaft(a, b, r, m=ST):
        a, b = np.array(a, float), np.array(b, float); d = norm(b - a); return join([rod(a + d * .05, b - d * .05, r, 10, m), rod(a - d * .01, a + d * .05, r * .72, 6, CA), rod(b - d * .05, b + d * .01, r * .72, 6, CA), sphere(r * .95, 8, 5, CA, a + d * .02), sphere(r * .95, 8, 5, CA, b - d * .02)])
    s.add('driveshafts', join([shaft((0, .52, .05), (0, .425, -1.60), .036), shaft((.17, .445, .28), (.10, .445, 1.62), .025)]), (0, .5, 0))

def corner(s, sx, nm):
    m_ = lambda m: m if sx > 0 else m.mirror(); arms = [tb([(.44, .365, z0), (.60, .335, (z0 + 1.825) / 2 + (z0 - 1.825) * .10), (.755, .325, 1.825)], .020, 7, CA, 5) for z0 in (1.63, 2.02)]
    arms += [bx(.12, .014, .13, (.67, .331, 1.825), CA, .004), cyl(.026, .07, 10, CA, 'y', .006, c=(.762, .335, 1.825))] + [cyl(.028, .06, 10, RU, 'z', .006, c=(.44, .365, z0)) for z0 in (1.63, 2.02)] + [tb([(.475, .620, z0), (.60, .607, 1.80 + (z0 - 1.80) * .7), (.735, .585, 1.80)], .014, 6, CA, 4) for z0 in (1.70, 1.92)] + [cyl(.020, .05, 8, CA, 'y', .004, c=(.735, .580, 1.80))]
    arms += [tube([(.62, .345, 1.90), (.585, .50, 1.915)], .027, 10, ST), tube([(.585, .50, 1.915), (.545, .71, 1.93)], .031, 10, TR), rod((.56, .372, 1.62), (.470, .425, .22), .014, 6, ST), rod((.42, .405, 1.665), (.742, .400, 1.690), .0095, 6, CA)]
    s.add('susp_' + nm, m_(join(arms)), (sx * .45, .365, 1.825))
    hub = [lathe([(.052, .782), (.150, .782), (.156, .786), (.156, .790), (.150, .794), (.150, .800), (.156, .804), (.156, .808), (.150, .812), (.085, .812), (.080, .835), (.0635, .838), (.0635, .895)], 24, CA, 30).rot('z', -90).move(0, .40, 1.825), bx(.045, .24, .075, (.755, .455, 1.815), CA, .012), bx(.085, .13, .075, (.805, .475, 1.700), CA, .014, None), bx(.028, .16, .05, (.768, .47, 1.735), CA, .008)]
    pr = [(.018, 0), (.036, .012), (.028, .022), (.040, .034), (.031, .044), (.044, .056), (.046, .09)]; hub.append(tb([(.735, .52, 1.74), (.66, .60, 1.66), (.52, .60, 1.60)], .006, 5, RU, 6)); s.add('hub_' + nm, m_(join(hub)), (sx * TRACK, .40, 1.825))
    half = [rod((.30, .445, 1.80), (.74, .405, 1.825), .015, 7, ST, False), lathe(pr, 12, RU, 70).rot('z', 90).move(.375, .438, 1.806), lathe(pr, 12, RU, 70).rot('z', -90).move(.665, .412, 1.820)]; s.add('susp_' + nm, m_(join(half)), (sx * .45, .365, 1.825))
def front(s):
    corner(s, 1, 'fl'); corner(s, -1, 'fr')
    d = [sphere(.10, 12, 7, CA, (.09, .445, 1.80), (1, .95, 1.05)), rod((.0, .445, 1.80), (.33, .445, 1.80), .045, 10, CA), rod((0, .445, 1.80), (-.33, .445, 1.80), .036, 10, CA), tb([(.70, .37, 1.98), (.64, .42, 2.16), (.52, .455, 2.26), (0, .455, 2.27), (-.52, .455, 2.26), (-.64, .42, 2.16), (-.70, .37, 1.98)], .013, 6, CA, 20)]
    d.append(sweep([(0, .52, 2.36), (0, .37, 2.18), (0, .33, 1.95), (0, .34, 1.60)], P2((-.27, 0), (.27, 0)), csect=False, mat=TR, angle=30)); d[-1] = d[-1] if d[-1].n[:, 1].mean() < 0 else d[-1].flip(); s.add('frame', join(d))
def rear(s):
    p = [lathe([(.040, -.755), (.040, -.15), (.052, -.12), (.052, .12), (.040, .15), (.040, .755)], 12, CA, 40, 'x').move(0, .40, AX_R), lathe([(.0001, -.135), (.075, -.130), (.112, -.110), (.128, -.075), (.140, -.072), (.140, -.055), (.128, -.050), (.120, .02), (.085, .10), (.050, .16), (.048, .21)], 18, CA, 35, 'z').move(0, .40, AX_R)]
    p += [cyl(.007, .012, 5, ST, 'z', cap1=False, c=(.134 * np.cos(a), .40 + .134 * np.sin(a), AX_R - .076)) for a in np.arange(10) * np.pi / 5]
    hub = lathe([(.050, .735), (.140, .738), (.153, .745), (.153, .800), (.148, .812), (.080, .816), (.0635, .820), (.0635, .895)], 24, CA, 35).rot('z', -90).move(0, .40, AX_R); side = [hub]
    for i, (a, b, y) in enumerate(((-1.17, -2.50, 0), (-1.36, -2.29, -.0105), (-1.50, -2.14, -.021), (-1.60, -2.03, -.032))):
        z = np.linspace(a, b, 13 if i == 0 else 9); h = .488 + .078 * ((z - AX_R) / .66) ** 2 + y; side.append(sweep(np.column_stack([0 * z + .545, h, z]), P2((-.032, -.0045), (.032, -.0045), (.032, .0045), (-.032, .0045)), mat=ST, angle=50))
    side += [cyl(.024, .072, 10, RU, 'x', .004, c=(.545, .578, z)) for z in (-1.16, -2.515)] + [bx(.05, .10, .035, (.530, .600, -1.16), ST, .006), bx(.09, .012, .10, (.545, .438, AX_R), CA, .003), bx(.09, .012, .13, (.545, .502, AX_R), CA, .003)] + [bx(.007, .12, .045, (.545 + q, .618, -2.52), ST, .002) for q in (-.040, .040)] + [rod((.545 + a, .36, AX_R + b), (.545 + a, .515, AX_R + b), .006, 6, ST) for a in (-.040, .040) for b in (-.045, .045)]
    side += [tube([(.43, .345, -1.90), (.405, .48, -1.83)], .026, 10, TR), tube([(.405, .48, -1.83), (.375, .67, -1.73)], .020, 8, ST), tb([(.12, .49, AX_R), (.40, .45, AX_R + .01), (.70, .45, AX_R + .03)], .0045, 5, ST, 5)]
    s.add('axle_rear', join(p + [both(join(side))]), (0, .40, AX_R))

def arc_liner(zc, yc, r, x0, x1, a0, a1, n=16, mat=TR, wall=None):
    t = np.radians(np.linspace(a0, a1, n)); xs = np.array([x0, x0 + .012, (x0 + x1) / 2, x1 - .02, x1]); k = np.array([.012, 0, -.004, 0, .010]); P = np.stack([np.stack([xs, yc + (r - k) * np.sin(a), zc + (r - k) * np.cos(a)], 1) for a in t]); m = grid(P, mat=mat, angle=60); c = m.cent() - [0, yc, zc]; m = m if np.einsum('ij,ij->i', m.fnorm()[:, 1:], c[:, 1:]).sum() < 0 else m.flip(); out = [m]
    if wall:                                                        # inner cheek down to the frame
        o = np.array([(zc + r * np.cos(a), yc + r * np.sin(a)) for a in t]); v, f = tri2d(ccw(np.vstack([o, [(o[-1, 0], wall), (o[0, 0], wall)]]))); q = Mesh(np.column_stack([np.full(len(v), x0), v[:, 1], v[:, 0]]), f, None, None, mat); out.append(q if q.n[0, 0] > 0 else q.flip())
    return join(out)
def wheelhouse(s):
    s.add('frame', both(join([arc_liner(AX_F, .44, .492, .63, .975, -22, 196), arc_liner(AX_R, .47, .468, .52, .965, -20, 200, wall=.60)])))
    def flap(z, x0, x1, y0, y1):
        ys = np.linspace(y1, y0, 5); zz = z - .035 * ((y1 - ys) / (y1 - y0)) ** 2; m = sweep(np.column_stack([0 * ys + (x0 + x1) / 2, ys, zz]), rrect(x1 - x0, .007, .003, step=90), up=(0, 0, 1), mat=RU, angle=50); return join([m, bx(x1 - x0 - .02, .022, .006, ((x0 + x1) / 2, y1 - .02, z - .007), ST, .002)])
    s.add('frame', both(join([flap(1.312, .770, .985, .235, .560), flap(-2.342, .735, .985, .215, .590)])))

def floorpan(s):
    """Underside of the cab, transmission tunnel, toe board and firewall in one sheet, seen from below and from the engine bay."""
    x = np.array([-.800, -.62, -.44, -.30, -.200, -.165, -.13, 0, .13, .165, .200, .30, .44, .62, .800]); zz = [(-1.055, .80), (-1.040, .60)] + [(z, .586) for z in (-.86, -.70, -.60, -.30, 0, .30, .62, .92)] + [(1.075, .615), (1.200, .760), (1.262, .860), (1.285, 1.02), (1.290, 1.225)]; T = np.interp(np.abs(x), [0, .13, .165, .200, 5], [1, .97, .72, .0, 0]); P = []
    for z, y in zz: h = np.interp(z, [-1.1, -.95, -.5, .3, .9, 1.1, 1.29], [0, .04, .06, .10, .145, .14, .0]); back = np.interp(z, [.9, 1.1, 1.21, 1.29], [0, .03, .09, .0]); P.append(np.column_stack([x, y + T * h, z - T * back]))
    m = grid(np.array(P), mat=ST, angle=40); m = m if m.n[m.v[:, 1] < .60][:, 1].mean() < 0 else m.flip(); s.add('floorpan', m, (0, 0, 0), parent='cab')
    ribs = [bx(1.52, .018, .05, (0, .578, z), ST, .006) for z in (.70, -.18, -.74)] + [both(bx(.035, .03, 1.72, (.60, .574, .02), ST, .008))]; s.add('floorpan', join(ribs))
    fw = [bx(.26, .16, .10, (-.40, 1.02, 1.325), TR, .02), bx(.42, .08, .05, (0, 1.165, 1.31), RU, .015), cyl(.03, .02, 10, RU, 'z', .004, c=(.30, .84, 1.27)), bx(.16, .11, .022, (.12, 1.05, 1.300), 'veh_alloy', .004)]; s.add('floorpan', join(fw))

def engine(s):
    E = []; cz = 1.735
    E += [bx(.36, .32, .52, (0, .665, cz), CA, .03), bx(.30, .10, .44, (0, .475, cz - .03), ST, .03)]
    for sx in (-1, 1):
        E += [bx(.17, .13, .50, (sx * .195, .845, cz), CA, .015, ('z', -sx * 40)), bx(.135, .075, .475, (sx * .262, .918, cz), AL, .022, ('z', -sx * 40)), bx(.10, .012, .30, (sx * .287, .952, cz), AL, .004, ('z', -sx * 40)), cyl(.022, .03, 10, TR, 'y', .004, c=(sx * .255, .975, cz + .16 * sx))]
        E.append(bx(.06, .07, .46, (sx * .315, .765, cz), CA, .02)); E += [cyl(.021, .10, 8, CA, 'x', c=(sx * .275, .772, cz + z)) for z in (-.17, -.06, .05, .16)]; E.append(tb([(sx * .30, .74, cz - .18), (sx * .29, .68, cz - .22), (sx * .26, .62, 1.52)], .028, 9, CA, 4))
        for i, z in enumerate((-.17, -.06, .05, .16)):
            E.append(tb([(sx * .045, 1.010, cz + z), (sx * .105, 1.022, cz + z), (sx * .150, .985, cz + z), (sx * .165, .930, cz + z)], .021, 8, AL, 6)); E.append(tb([(sx * .10, .955, cz - .29), (sx * .20, 1.000, cz - .22 + i * .02), (sx * .335, .960, cz + z), (sx * .325, .885, cz + z + .02)], .0042, 5, RU, 8))
    E += [bx(.15, .085, .46, (0, 1.012, cz), AL, .025), bx(.08, .010, .36, (0, 1.058, cz), AL, .003), cyl(.044, .07, 14, AL, 'z', .005, c=(0, 1.015, cz + .262)), cyl(.055, .10, 12, TR, 'y', .01, c=(0, .955, cz - .29))]
    # accessories and belt drive at the nose
    f = cz + .285; pul = {'crank': (0, .60, .082), 'wp': (0, .80, .070), 'alt': (.205, .925, .034), 'ps': (.215, .700, .060), 'ac': (-.215, .715, .062), 'idl': (-.13, .885, .036)}
    for k, (x, y, r) in pul.items(): E.append(lathe([(r, -.016), (r, -.011), (r * .92, -.006), (r * .92, .006), (r, .011), (r, .016), (r * .5, .013), (r * .3, .020)], 16, ST, 35, 'z', cap1=True).move(x, y, f + .03))
    E += [cyl(.068, .12, 14, AL, 'z', .012, c=(.205, .925, f - .045)), cyl(.058, .17, 14, AL, 'z', .012, c=(-.215, .715, f - .075)), cyl(.050, .11, 12, CA, 'z', .01, c=(.215, .700, f - .045)), bx(.30, .22, .035, (0, .72, f - .012), AL, .012)]
    def hull(names):
        pts = np.concatenate([circle(pul[n][2], 14, pul[n][:2]) for n in names]); from scipy.spatial import ConvexHull; h = ConvexHull(pts); return pts[h.vertices]
    b = resample(hull(['crank', 'ps', 'alt', 'idl', 'ac']), .06, True, 10); E.append(sweep(np.column_stack([b, np.full(len(b), f + .03)]), P2((-.011, -.0025), (.011, -.0025), (.011, .0025), (-.011, .0025)), up=(1, 0, 0), closed=True, mat=RU, angle=40))
    # fan: seven blades with a clutch hub
    hub = (0, .80, f + .085); E.append(lathe([(.03, -.05), (.055, -.03), (.055, .01), (.03, .018)], 12, AL, 35, 'z', cap1=True).move(*hub))
    for i in range(7): bl = grid(np.array([[[-.028, .05, .006], [.028, .05, -.010]], [[-.045, .13, .014], [.045, .13, -.016]], [[-.052, .205, .012], [.050, .205, -.012]]]), mat=TR, angle=60); E.append(join([bl, bl.flip()]).rot('z', 360 / 7 * i).move(*hub))
    s.add('engine', join(E), (0, .70, cz), extras={'part': 'Engine'})
    # intake: corrugated tube to the air box in the right front corner
    ab = (-.575, .930, 2.050); c = sm(P2((0, 1.015, cz + .30), (-.03, 1.045, cz + .40), (-.17, 1.060, cz + .42), (-.34, 1.045, cz + .36), (-.44, 1.02, 2.06)), 23); A = [tube(c, .040 + .0045 * (np.arange(23) % 2) * ((np.arange(23) > 4) & (np.arange(23) < 17)), 11, RU, caps=False), bx(.25, .15, .30, ab, TR, .02), bx(.262, .055, .312, (ab[0], ab[1] + .098, ab[2]), TR, .018), bx(.17, .010, .22, (ab[0], ab[1] + .128, ab[2]), TR, .004)]
    A += [bx(.018, .03, .012, (ab[0] + a, ab[1] + .072, ab[2] + b), ST, .002) for a, b in ((-.08, .157), (.08, .157), (.133, .08), (.133, -.08))]; s.add('engine', join(A))
    # radiator with tanks, shroud and hoses
    z = 2.325; R = [bx(.62, .40, .034, (0, .800, z), 'veh_alloy', .002), bx(.055, .42, .055, (.335, .80, z), TR, .012), bx(.055, .42, .055, (-.335, .80, z), TR, .012), bx(.78, .05, .06, (0, 1.032, z + .02), ST, .008), bx(.80, .05, .05, (0, .565, z), ST, .008), cyl(.026, .028, 10, TR, 'y', .004, c=(.335, 1.025, z))]
    o = rrect(.62, .42, .03, (0, .80), 45); h = circle(.228, 24, (0, .80)); R.append(extrude(o, .012, .002, [h], TR, True).move(0, 0, z - .055)); R.append(lathe([(.228, 0), (.232, .085), (.238, .085), (.235, 0)], 24, TR, 40, 'z').rot('y', 180).move(0, .80, z - .060))
    R += [tb([(.31, .96, z - .03), (.27, 1.00, z - .14), (.12, .985, z - .24), (.04, .93, cz + .28)], .020, 8, RU, 9), tb([(-.31, .64, z - .03), (-.27, .60, z - .13), (-.17, .64, cz + .34), (-.08, .74, cz + .29)], .021, 8, RU, 8)]; s.add('radiator', join(R), (0, .80, z), extras={'part': 'Radiator'})
    # condenser and cooler lines ahead of the radiator, seen through the grille
    s.add('radiator', join([bx(.60, .36, .016, (0, .80, z + .055), ST, .002)] + [rod((-.30, y, z + .075), (.30, y, z + .075), .006, 6, AL) for y in (.70, .74, .78)]))
    B = [bx(.175, .185, .245, (.590, .900, 2.045), TR, .010), bx(.180, .035, .250, (.590, .998, 2.045), TR, .008), bx(.21, .018, .28, (.590, .800, 2.045), ST, .004), bx(.20, .010, .022, (.590, 1.022, 2.045), ST, .003)]
    B += [cyl(.010, .022, 8, 'veh_alloy', 'y', .002, c=(.590 + a, 1.024, 2.135)) for a in (-.05, .05)] + [tb([(.64, 1.030, 2.135), (.60, 1.045, 2.05), (.50, .98, 1.93), (.42, .80, 1.85)], .007, 6, 'veh_red', 8), tb([(.54, 1.030, 2.135), (.47, 1.02, 2.12), (.42, .86, 2.05), (.37, .70, 1.95)], .007, 6, RU, 8), bx(.16, .085, .20, (.600, .985, 1.790), TR, .010), bx(.166, .03, .206, (.600, 1.040, 1.790), TR, .010), tb([(.60, .96, 1.69), (.58, .98, 1.55), (.50, 1.02, 1.42), (.38, .98, 1.31)], .012, 6, RU, 8)]
    s.add('electrics', join(B), (.59, .90, 1.95), extras={'part': 'Electrics'})
    W = [lathe([(.05, 0), (.112, .006), (.118, .018), (.116, .055), (.104, .080), (.040, .094), (.036, .11)], 20, TR, 35, 'z').move(.455, 1.015, 1.300), cyl(.021, .14, 10, AL, 'z', .003, c=(.455, 1.015, 1.475)), bx(.055, .045, .115, (.455, 1.062, 1.470), 'veh_bone', .010), cyl(.020, .014, 10, TR, 'y', .003, c=(.455, 1.090, 1.445)), cyl(.020, .014, 10, TR, 'y', .003, c=(.455, 1.090, 1.498))]
    W += [rod((.375, .90, 1.29), (.385, .63, 1.86), .011, 7, ST), bx(.10, .13, .13, (.385, .580, 1.90), CA, .02), tb([(.24, .74, f - .05), (.32, .72, f - .10), (.36, .64, 1.93)], .009, 6, RU, 5), tb([(.47, 1.0, 1.44), (.56, .93, 1.45), (.50, .72, 1.50), (.44, .60, 1.52)], .004, 5, ST, 7)]; s.add('steering', join(W), (.385, .63, 1.86), extras={'part': 'Steering'})
    # bottles, hoses, inner fenders, core support
    O = [bx(.13, .17, .16, (-.600, .940, 1.665), 'veh_bone', .025), cyl(.024, .02, 10, TR, 'y', .004, c=(-.600, 1.035, 1.665)), bx(.10, .13, .13, (-.62, .935, 1.480), 'veh_bone', .02), cyl(.022, .018, 10, 'veh_blue', 'y', .004, c=(-.62, 1.010, 1.480))] + [tb([(x, .93, 1.29), (x * .9, .99, 1.42), (x * .5, .97, 1.46), (x * .35, .92, 1.52)], .012, 7, RU, 8) for x in (-.20, -.26)]
    zs = np.linspace(1.29, 2.36, 9); P = []
    for a in zs: arch = .44 + np.sqrt(max(.50 ** 2 - (a - AX_F) ** 2, .02)); y0 = max(arch + .012, .70); P.append([(.50, .62, a), (.575, max(y0 - .06, .70), a), (.660, y0, a), (.760, max(y0 + .02, .955), a), (.820, 1.030, a), (.850, 1.085 - .06 * sstep(1.9, 2.4, a), a)])
    q = grid(np.array(P), mat=ST, angle=45); q = q if q.n[:, 1].mean() > 0 else q.flip(); O.append(both(q)); O += [bx(1.62, .05, .05, (0, 1.052, 2.372), ST, .006), both(bx(.36, .42, .012, (.58, .83, 2.375), ST, .004))]; s.add('engine_bay', join(O), (0, 0, 0))
def chassis(s): frame(s); exhaust(s); fuel_tank(s); driveline(s); front(s); rear(s); wheelhouse(s); floorpan(s); engine(s)
if __name__ == '__main__':
    s = Scene(); chassis(s)
    for k, n in s.nodes.items(): print(k, n.mesh.tris if n.mesh is not None else 0)
    print(s.tris())
