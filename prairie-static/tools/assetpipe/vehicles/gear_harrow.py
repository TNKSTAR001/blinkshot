"""Chase equipment: roof rack with light bar and weather station, whip antennas, bed toolbox, spare, recovery strap and the two-slot probe rack."""
from kit import *
from surf_harrow import *
from chassis_harrow import bx, tb, rod, both, sm
from wheels_harrow import wheel, rim, tyre
TR, RU, CH, AL, ST, OR, BO = 'veh_trim', 'veh_rubber', 'veh_chrome', 'veh_alloy', 'veh_steel', 'veh_orange', 'veh_bone'
AMB, CLR, REF = 'veh_lens_amber', 'veh_lens_clear', 'veh_reflector'
def bolt(p, r=.006, axis='y', mat='veh_alloy'): return cyl(r, .005, 6, mat, axis, .0008, cap0=False, c=p)

def rack(s):
    """Two cross bars clamped to the drip rails."""
    m = []
    for z in (.235, -.560):
        yb = roof_y(0, z) + .062; e = roof_y(.655, z); m.append(sweep(sm([(-.665, yb - .012, z), (-.45, yb, z), (.45, yb, z), (.665, yb - .012, z)], 10), rrect(.034, .024, .008, step=45), mat=TR, angle=60))
        for sg in (1, -1): m += [sweep([(sg * .640, yb - .005, z), (sg * .668, e + .020, z), (sg * .692, e - .004, z)], rrect(.055, .016, .005, step=45), up=(sg, .3, 0), mat=TR, scale=[.8, 1, 1.25], angle=60), extrude(rrect(.075, .060, .012, step=45), .008, .002, (), RU, False).rot('x', -90).rot('z', -sg * 9).move(sg * .690, roof_y(.690, z) + .004, z), bolt((sg * .655, yb + .014, z), .007)]
    s.add('roof_rack', join(m), (0, 1.94, -.16), 'cab')
def light_bar(s):
    z, y = .235, roof_y(0, .235) + .080; L, D, H = 1.16, .190, .062; o = lambda k, dh: None; base = rounded([(-L / 2, -D / 2, .055), (L / 2, -D / 2, .055), (L / 2, D / 2, .055), (-L / 2, D / 2, .055)], step=30); b = extrude(base, .016, .004, (), TR, True).rot('x', -90).move(0, y + .008, z); m = [b] + [bx(.07, .014, .05, (sg * .40, y - .006, z), TR, .003) for sg in (1, -1)] + [bx(.010, .044, D - .034, (x, y + .036, z), TR, .003) for x in (-.205, .205)]
    m += [bx(.050, .004, .10, (sg * .553, y + .018, z), REF, .001) for sg in (1, -1)]
    for x0, x1 in ((-.555, -.215), (.215, .555), (-.195, .195)):                 # reflector troughs with lamp modules
        n = 5; xs = np.linspace(x0 + .02, x1 - .02, n + 1)
        for i in range(n): c = (xs[i] + xs[i + 1]) / 2; w = (xs[i + 1] - xs[i]) * .86; m += [sbox(w, .030, .010, REF, (c, y + .034, z + sg * .034), ('-y',)) for sg in (1, -1)] + [sbox(w * .42, .010, .008, 'veh_bulb', (c, y + .034, z + sg * .040), ('-y',)) for sg in (1, -1)]
    s.add('light_bar', join(m), (0, y, z), 'cab', {'part': 'LightBar'})
    def dome(x0, x1, ends):
        prof = [(0, 1.0), (.018, 1.0), (.034, .965), (.0425, .86), (.0445, .72)]; rows = []
        for h, k in prof:
            hw = (D / 2 - .012) - (1 - k) * .085; r = .042 * k; q = []
            for xx, zz, nr in ((x0, -hw, ends[0]), (x1, -hw, ends[1]), (x1, hw, ends[1]), (x0, hw, ends[0])): q.append((xx + (.012 * (1 - k) * 3 if xx == x0 else -.012 * (1 - k) * 3) * (nr > 0), zz, max(nr * k, .001)))
            c = rounded(q, step=22.5); rows.append(np.column_stack([c[:, 0], np.full(len(c), y + .016 + h), c[:, 1] + z]))
        n = min(len(r) for r in rows); rows = [r if len(r) == n else resample(r, 1, True)[:n] for r in rows]; P = np.stack(rows, 1); g = grid(P, closed_u=True, angle=60); c = g.cent() - [(x0 + x1) / 2, y, z]; g = g if (g.fnorm() * c).sum() > 0 else g.flip(); v, f = tri2d(ccw(P[:, -1][:, [0, 2]])); t = Mesh(np.column_stack([v[:, 0], np.full(len(v), P[0, -1, 1]), v[:, 1]]), f, np.tile([0, 1., 0], (len(v), 1)), None, 0); t = t if t.fnorm()[0, 1] > 0 else Mesh(t.v, t.f[:, ::-1], t.n, None, 0); g = join([g, t]); return boxuv(g)
    s.add('lens_beacon_l', dome(.210, .572, (0, .045)).setmat(AMB), (.39, y + .03, z), 'light_bar'); s.add('lens_beacon_r', dome(-.572, -.210, (.045, 0)).setmat(AMB), (-.39, y + .03, z), 'light_bar'); s.add('lens_beacon_c', dome(-.200, .200, (0, 0)).setmat(CLR), (0, y + .03, z), 'light_bar')

def station(s):
    z = -.560; x0 = .30; y0 = roof_y(0, z) + .062; top = y0 + .56; m = [extrude(rrect(.11, .085, .012, step=45), .008, .002, (), AL, True).rot('x', -90).move(x0, y0 + .018, z), rod((x0, y0 + .016, z), (x0, top, z), .0145, 12, AL), rod((x0, y0 + .02, z), (x0, y0 + .10, z), .021, 12, TR), rod((x0 - .195, top - .045, z), (x0 + .195, top - .045, z), .0095, 10, AL), bx(.045, .038, .045, (x0, top - .045, z), TR, .006), bx(.040, .030, .040, (x0, y0 + .335, z + .024), TR, .005), rod((x0, y0 + .335, z + .02), (x0, y0 + .335, z + .115), .0085, 8, AL)] + [bolt((x0 + a, y0 + .024, z + b)) for a in (-.043, .043) for b in (-.031, .031)]
    for sg in (1, -1): m += [rod((x0 + sg * .185, top - .050, z), (x0 + sg * .185, top + .012, z), .0085, 10, TR), rod((x0 + sg * .05, y0 + .01, z), (x0, y0 + .20, z), .005, 6, AL)]
    # louvred sensor shield
    c = np.array([x0, y0 + .335, z + .115]); m += [lathe([(.020, h + .003), (.052, h + .003), (.060, h - .007), (.058, h - .008), (.050, h), (.020, h)], 18, 'veh_bone', 50).move(*c) for h in np.linspace(-.052, .040, 7)] + [lathe([(.060, .046), (.058, .055), (.030, .060), (.0001, .061)], 18, BO, 50).move(*c), rod(c - [0, .06, 0], c + [0, .05, 0], .018, 10, TR)]
    m += [tb([(x0 + .012, top - .06, z - .012), (x0 + .020, y0 + .38, z - .018), (x0 + .016, y0 + .12, z - .020), (x0 + .05, y0 + .01, z - .05), (x0 + .16, y0 - .045, z - .22), (.40, 1.862, -.94)], .0045, 5, RU, 14), lathe([(.016, 0), (.014, .007), (.006, .010)], 10, RU, 60, cap1=True).move(.40, 1.856, -.945)] + [cyl(.0162, .010, 10, RU, 'y', .001, c=(x0, y0 + h, z)) for h in (.16, .28, .43)]
    s.add('roof_station', join(m), (x0, y0, z), 'cab', {'part': 'RoofStation'})
    # cup anemometer: three hollow cups on a spinning hub
    ax = np.array([x0 + .185, top + .012, z]); a = np.linspace(0, np.pi / 2, 5); cup = join([lathe(np.stack([.027 * np.sin(a) + 1e-4, -.027 * np.cos(a)], 1), 12, OR, 180), lathe(np.stack([.0255 * np.sin(a) + 1e-4, -.0255 * np.cos(a)], 1), 12, OR, 180).flip()]).rot('x', 90); arm = join([rod((.010, 0, 0), (.060, 0, 0), .0030, 6, AL), cup.move(.087, 0, 0)]); s.add('anemometer_cups', join([lathe([(.013, -.004), (.016, .004), (.016, .020), (.010, .030), (.0001, .032)], 12, TR, 40)] + [arm.rot('y', 120 * i).move(0, .012, 0) for i in range(3)]).move(*ax), ax, 'roof_station', {'spin': 'local y'})
    av = np.array([x0 - .185, top + .012, z]); fin = extrude(rounded([(-.035, -.004, .004), (.035, -.004, .004), (.022, .070, .010), (-.034, .080, .010)], step=45), .003, .0008, (), OR, True).rot('y', 90).move(0, .012, -.150); s.add('wind_vane', join([lathe([(.012, -.004), (.014, .004), (.014, .022), (.0001, .030)], 12, TR, 40), rod((0, .014, -.185), (0, .014, .130), .0042, 7, AL), lathe([(.0001, -.022), (.009, -.018), (.011, 0), (.007, .020), (.0001, .040)], 10, TR, 60, 'z').move(0, .014, .135), fin]).move(*av), av, 'roof_station', {'spin': 'local y', 'zero': '+z is upwind'})
def antennas(s):
    def whip(p, L, mat, coil, lean):
        p = np.array(p, float); y = np.linspace(.075, L, 10); q = np.column_stack([0 * y, y, -lean * (y / L) ** 2]) + p; r = np.linspace(.0036, .0014, 10); m = [lathe([(.030, 0), (.031, .008), (.024, .016), (.013, .022), (.012, .040)], 14, TR, 40).move(*p), tube(q, r, 6, mat), sphere(.0042, 6, 4, mat, q[-1])]
        t = np.linspace(0, 5 * 2 * np.pi, 41); m.append(tube(np.column_stack([.0085 * np.cos(t), .040 + .036 * t / t[-1], .0085 * np.sin(t)]) + p, .0021, 4, CH, caps=False)); 
        if coil: m.append(cyl(.011, .10, 10, TR, 'y', .003, c=p + [0, coil, -lean * (coil / L) ** 2]))
        return join(m)
    y = roof_y(-.42, -.70); s.add('antenna', extrude(rrect(.07, .07, .012, step=45), .004, .001, (), TR, False).rot('x', -90).move(-.42, y + .003, -.70), (-.42, y, -.70), 'cab', {'part': 'Antenna'}); s.add('whip_1', whip((-.42, y + .004, -.70), 1.02, ST, .36, .05), (-.42, y, -.70), 'antenna', {'bend': 'root at pivot'}); s.add('whip_2', whip((-.915, RAIL + .010, -1.200), 1.34, BO, 0, .07), (-.915, RAIL + .010, -1.20), 'bed')

def bed_gear(s):
    """Toolbox behind the cab, spare on the floor, strap on top of it, probe rack at the tailgate."""
    z0, z1, yt, yb = -1.150, -1.560, 1.415, RAIL + .008; F = []
    F += [bx(1.52, .40, z0 - z1 - .04, (0, 1.155, (z0 + z1) / 2), AL, .010), bx(1.795, .052, z0 - z1, (0, yb + .026, (z0 + z1) / 2), AL, .006)]; s.add('toolbox', join(F), (0, yb, z0), 'bed')
    lid = extrude(rounded([(-.8995, -.2075, .010), (.8995, -.2075, .010), (.8995, .2075, .010), (-.8995, .2075, .010)], step=45), .030, .010, (), AL, False).rot('x', -90).move(0, yt, (z0 + z1) / 2); L = [lid] + [bx(.30, .006, .33, (x, yt + .015, (z0 + z1) / 2), AL, .003) for x in (-.62, 0, .62)]
    for x in (-.48, .48): L += [extrude(rrect(.115, .055, .010, step=45), .006, .0015, (), ST, False).rot('y', 180).move(x, yb + .026, z1 - .002), extrude(rrect(.080, .034, .007, step=45), .005, .0015, (), CH, False).rot('y', 180).move(x - .008, yb + .026, z1 - .005), cyl(.007, .004, 8, CH, 'z', c=(x + .044, yb + .026, z1 - .006))]
    s.add('toolbox_lid', join(L), (0, yt, z0), 'toolbox', {'open_axis': 'x', 'open_deg': 70})
    # spare, face up, on a hold-down stud
    W = join([tyre(25, 34, False, 24), rim(26, detail=True, caps=False)]).rot('z', 90); lo = W.bounds()[0][1]; c = np.array([-.10, .862 - lo, -2.035]); s.add('spare', join([W.move(*c), rod(c - [0, .10, 0], c + [0, .105, 0], .008, 8, ST), extrude(rrect(.17, .05, .012, step=45), .008, .002, (), ST, True).rot('x', -90).move(*(c + [0, .062, 0])), lathe([(.012, 0), (.016, .004), (.016, .018), (.010, .024)], 8, ST, 40, cap1=True).move(*(c + [0, .072, 0]))]), c, 'bed')
    # recovery strap: a flat coil with its loop end lying over the tyre
    k = np.array([.235, .862 - lo * 0 + .1325 - lo * 0, -1.93]); k = np.array([.40, .862, -1.70]); rr = np.arange(.028, .112, .0115); roll = lathe([(.028, .002)] + [q for a in rr for q in ((a, .077), (a + .0085, .078), (a + .0100, .072))][:-1] + [(.106, .078), (.110, .075), (.110, .003)], 22, 'veh_strap', 35); tail = np.array([(.108, .040, .0), (.112, .040, -.05), (.06, .030, -.15), (-.06, .008, -.21), (-.20, .004, -.20), (-.30, .004, -.12)]); s.add('recovery_strap', join([roll, sweep(sm(tail, 11), P2((-.0022, -.036), (.0022, -.036), (.0022, .036), (-.0022, .036)), up=(0, 1, 0), mat='veh_strap', angle=60, scale=np.linspace(1, .9, 11))]).move(*k), k, 'bed')
    # probe rack: two cradles on cross rails, each with a padded ring, posts and a cam strap
    R, zc = .262, -2.605; m = []; fy = .864
    for z in (zc - .20, zc + .20): m.append(rod((-.62, fy + .014, z), (.62, fy + .014, z), .016, 8, ST))
    for x in (-.62, 0, .62): m.append(rod((x, fy + .014, zc - .20), (x, fy + .014, zc + .20), .014, 8, ST))
    for i, x in enumerate((.310, -.310)):
        a = np.linspace(0, 2 * np.pi, 25)[:-1]; ring = np.column_stack([x + R * np.cos(a), 0 * a + fy + .105, zc + R * np.sin(a)]); m.append(tube(ring, .0125, 7, ST, closed=True)); a2 = np.linspace(np.radians(20), np.radians(340), 20); m.append(tube(np.column_stack([x + (R - .001) * np.cos(a2), 0 * a2 + fy + .105, zc + (R - .001) * np.sin(a2)]), .0175, 7, RU)); m.append(extrude(circle(.235, 20), .006, .001, (), RU, False).rot('x', -90).move(x, fy + .034, zc))
        for q in (45, 135, 225, 315): c_, s_ = np.cos(np.radians(q)), np.sin(np.radians(q)); m.append(rod((x + R * c_, fy + .01, zc + R * s_ * .78), (x + R * c_, fy + .105, zc + R * s_), .010, 7, ST))
        m += [bx(.05, .020, .032, (x + (.0), fy + .118, zc - R - .012), 'veh_strap', .004), bx(.040, .012, .040, (x, fy + .126, zc - R - .018), ST, .003)]; s.add(f'slot_probe_{i + 1}', None, (x, fy + .040, zc), 'probe_rack')
        num = extrude(rrect(.06, .045, .006, step=45), .003, .0008, (), BO, True).rot('y', 180).move(x + .12, fy + .100, zc - R + .012)
        m.append(num)
    s.add('probe_rack', join(m), (0, fy, zc), 'bed', {'part': 'ProbeRack'})
def gear(s): rack(s); light_bar(s); station(s); antennas(s); bed_gear(s)
