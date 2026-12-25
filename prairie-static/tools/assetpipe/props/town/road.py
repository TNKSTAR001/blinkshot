"""Things the road department puts out: guardrail, barricades, the bridge gate, gravel, cones."""
import numpy as np
from kit import *
from paint import finish, painted, zinc, plastic, sheeting, cloth, alloy, rusted
from signs import holes, tube_post, WHITE, RED, BLK

A = "metal"
finish("mt_hw", A, zinc(0.44, 0.45, 0.4)); finish("mt_zinc", A, zinc(0.42, 0.35, 0.6, dirt=0.4), 0.55); finish("mt_alu", A, alloy("#b0b2b1", 0.45, dirt=0.4, dust=0.35, dull=0.5), 0.55); finish("mt_black", A, plastic("#26262a", 0.38, 0.5, 0.35, 0.45), 0.7); finish("mt_rubber", A, plastic("#2c2b2a", 0.22, 0.35, 0.5, 0.6, 1.0, 0.6), 0.6)
finish("bar_board", A, sheeting(0.55, 0.6, cells=True, splash=0.6, scuff=0.8, rim=0.0), 0.95); finish("bar_lampcase", A, plastic("#d6a21e", 0.45, 0.5, 0.45, 0.4)); finish("bar_bag", A, cloth("#8b7a5a", 0.0030, 0.1, 0.55, 0.5, sag=1.0), 0.65); finish("sg_onmetal", A, sheeting(0.35, 0.4), 1.05)
finish("gate_box", A, painted("#8e938f", 0.45, 0.45, 0.45, 0.5, 0.55, dirt=0.5), 0.95); finish("gate_arm", A, sheeting(0.40, 0.45, cells=False, splash=0.0, scuff=0.5, rim=0.0), 0.75); finish("gate_steel", A, painted("#5b625f", 0.40, 0.45, 0.7, 0.7, 0.7, dirt=0.5), 0.6); finish("gate_yellow", A, painted("#c79a25", 0.42, 0.5, 0.7, 0.6, 0.6, dirt=0.5), 0.6); finish("gate_black", A, painted("#1f2020", 0.35, 0.55, 0.5, 0.5, 0.4, dirt=0.4), 0.6)
finish("cone", A, plastic("#c8481a", 0.38, 0.55, 0.55, 0.45, 0.5, 0.9, splash=0.7), 1.0)


# ---------------------------------------------------------------- guardrail

def wbeam():
    """Half of the W from the valley up: (height, depth towards the traffic)."""
    q = rounded([(0, 0), (.020, 0, .020), (.080, .0803, .022), (.114, .0803, .022), (.1475, .014, .012), (.156, .007)], False, 26); return np.vstack([q[::-1] * [-1, 1], q[1:]])


def guardrail_section():
    """Runs along z, traffic on file -x (engine +x). One sheet laps over the next at every 3.8 m: this section carries the end of its neighbour's sheet and its own runs out over the next."""
    P = Prop("guardrail_section"); t = .0027; s = wbeam(); x0 = -.0150; yb = .580
    zs = [-1.9, -1.745, -1.7449, -.95, 0, .95, 1.9] if K.lod < 2 else [-1.9, 1.9]; off = np.interp(zs, [-1.7449, 1.9], [0, t]) if K.lod < 2 else np.full(2, t); 
    if K.lod < 2: off[:2] = t
    g = np.array([[(x0 - d - o, yb + y, z) for y, d in s] for z, o in zip(zs, off)]); uv = np.stack(np.meshgrid(zs, np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(s, axis=0), axis=1))]), indexing="ij"), -1); P.add(surface(g, "galv", uv, angle=30, thick=t if K.lod == 0 else 0.0008, keep=2))
    dome = lathe([(.0165, 0), (.0150, .0045), (.0085, .0085), (0, .0100)], "galv", 9, angle=60, keep=0)
    for z in (-1.792, 1.792):                                                  # eight button heads round every splice
        for y in (.048, .131):
            for sg in (1, -1): i = np.argmin(np.abs(np.abs(s[:, 0]) - y) + (s[:, 0] * sg < 0) * 9); d = np.interp(y, s[s[:, 0] >= 0][:, 0], s[s[:, 0] >= 0][:, 1]); e = np.interp(y + .004, s[s[:, 0] >= 0][:, 0], s[s[:, 0] >= 0][:, 1]) - d; n = norm(np.array([-1.0, -(-e / .004) * -sg, 0])); P.add(dome.frame(np.array([0, 0, 1.0]), n, np.cross([0, 0, 1.0], n), (x0 - d - t * .9, yb + y * sg, z)) if len(dome.f) else Mesh())
    for z in (-.95, .95):
        h = .757; d, w, tf, tw = .076, .059, .0066, .0045; o = [(-d / 2, -w / 2), (-d / 2 + tf, -w / 2), (-d / 2 + tf, -tw / 2), (d / 2 - tf, -tw / 2), (d / 2 - tf, -w / 2), (d / 2, -w / 2), (d / 2, w / 2), (d / 2 - tf, w / 2), (d / 2 - tf, tw / 2), (-d / 2 + tf, tw / 2), (-d / 2 + tf, w / 2), (-d / 2, w / 2)] if K.lod < 2 else rrect(d, w, 0)
        P.add(sweep([(.043, -.15, z), (.043, .35, z), (.043, h, z)] if K.lod == 0 else [(.043, -.15, z), (.043, h, z)], o, "galv", (0, 0, 1), angle=25, miter=False, keep=2)); P.add(box(.018, .200, .066, "galv", .002).at(-.004, yb, z)); P.add(box(.004, .044, .078, "galv", .001).at(x0 - .0035, yb, z)); P.add(dome.scale(1.1).rot("z", 90).at(x0 - .005, yb, z) if len(dome.f) else Mesh()); P.add(bolts([(.081, yb, z)], .016, "galv", (1, 0, 0), stud=.006))
    tab = plate([(-.036, 0), (.036, 0), (.027, .082), (-.027, .082)], .0018, "mt_hw", 0, keep=0); lens = plate([(-.029, .010), (.029, .010), (.0225, .074), (-.0225, .074)], .0012, "sg_onmetal", 0, back=False, sides=False, art=lambda C: C.fill("#d8a02a"), keep=0)
    if len(tab.f): P.add(join([tab, lens.at(0, 0, .0014)]).at(x0 - .012, yb + .012, .95 - .012)); P.add(lens.rot("y", 180).at(x0 - .012, yb + .012, .95 - .0135))
    return P


# ---------------------------------------------------------------- barricade

def stripes(ca, cb, pitch=.152, lean=1.0, text=None):
    def art(C):
        a, b = C.w / 2 + .3, C.h / 2; C.fill(cb); p = pitch * np.sqrt(2)
        for i in range(-int(a / p) - 1, int(a / p) + 2):
            if i % 2 == 0: x = i * p; C.poly([(x - lean * b, -b), (x + p - lean * b, -b), (x + p + lean * b, b), (x + lean * b, b)], ca)
        for x in (-.88, .88): C.weep((x, .05), (x, -.05), r=.005, k=.7)
        if text: C.text(.16, 0, text, .032, "#2a2927", "gothic", track=.12)
    return art


def sandbag(seed, l=.46, w=.27, h=.105, drape=.052):
    """Woven bag lying over a foot, ends drooping to the ground, neck tied."""
    r = rng("bag", seed); n, m = (15, 12) if K.lod == 0 else (7, 7) if K.lod == 1 else (4, 5); s = np.linspace(-1, 1, n); t = np.linspace(0, 2 * np.pi, m + 1); P = []; ph = r.uniform(0, 6, 6)
    for a in s:
        k = max(1 - abs(a) ** 3.4, .03) ** .5; q = np.cos(t), np.sin(t); y = np.sign(q[1]) * np.abs(q[1]) ** .85 * h / 2 * (k ** .8); y = np.where(y < 0, y * .55, y); z = np.sign(q[0]) * np.abs(q[0]) ** .8 * w / 2 * (.62 + .38 * k); x = np.full(m + 1, a * l / 2); lump = .007 * np.sin(5.1 * a + ph[0] + 2 * t) + .005 * np.sin(9 * a + ph[1] + t * 3); yc = h * .30 + drape * np.exp(-(x / .11) ** 4) * .96; P.append(np.stack([x, yc + y + lump * k, z * (1 + lump * 3)], 1))
    g = np.array(P)[:, ::-1]; g[:, -1] = g[:, 0]; g[..., 1] = np.maximum(g[..., 1], .003); m1 = surface(g, "bar_bag", closed=(False, False), angle=80, keep=2, dens=.9); neck = lathe([(.012, 0), (.020, .010), (.030, .035), (.034, .046), (.020, .044), (0, .030)], "bar_bag", 8, "x", 50, at=(l / 2 - .012, h * .30, 0), keep=0); return join([m1, neck]).rot("y", r.uniform(-9, 9))


def barricade_type3():
    P = Prop("barricade_type3"); z = -.025; tw = .0505; O, Wt = "#cf5a1c", "#d9d8d0"
    for x in (-.88, .88):
        a = holes(-.70, .62); P.add(box(tw, 1.335, tw, "mt_zinc", .005, (1, 4, 1), skip="-y", art={"+z": a, "-z": a, "+x": a, "-x": a}, keep=2).at(x, .045 + 1.335 / 2, z)); b = holes(-.30, .30); side = lambda C: [C.disc(y, 0, .0056, "#141312", h=-.0025, smooth=.1, metal=0) for y in np.arange(-.29, .3, .0254)]
        P.add(box(tw, tw, .64, "mt_zinc", .005, (1, 1, 3), art={"+x": side, "-x": side}, keep=2).at(x, tw / 2 + .001, 0)); P.add(box(tw + .010, .135, tw + .010, "mt_zinc", .003, art={"+z": holes(-.06, .06), "-z": holes(-.06, .06)}).at(x, tw + .066, z)); P.add(bolts([(x + (tw + .010) / 2, .105, z)], .010, "mt_hw", (1, 0, 0))); P.add(bolts([(x - (tw + .010) / 2, .105, z)], .010, "mt_hw", (-1, 0, 0), stud=.010))
        for s in (-1, 1): P.add(plate([(0, 0), (.07, 0), (0, .07)], .004, "mt_zinc", 0, keep=0).rot("y", -90 * s).at(x, tw, z + s * (tw / 2 + .004)))                                                          # weld gussets
    for i, y in enumerate((.385, .785, 1.185)):
        P.add(box(2.4, .204, .022, "bar_board", .005, (6, 1, 1), art={"+z": stripes(O, Wt), "-z": stripes(O, Wt, text="CALLOWAY COUNTY ROAD DEPT." if i == 0 else None)}, keep=2).at(0, y, z + tw / 2 + .011))
        for x in (-.88, .88): P.add(bolts([(x, y + s * .05, z + tw / 2 + .022) for s in (-1, 1)], .0095, "mt_hw")); P.add(bolts([(x, y + s * .05, z - tw / 2) for s in (-1, 1)], .0095, "mt_hw", (0, 0, -1), stud=.012))
    for x, sd in ((-.88, "l"), (.88, "r")):                                                # warning lights: battery box behind the board, lens drum on top
        zc = z - tw / 2 - .046; yl = 1.4225; P.add(box(.118, .150, .088, "bar_lampcase", .010, keep=1).at(x, 1.255, zc)); P.add(box(.100, .012, .076, "bar_lampcase", .004).at(x, 1.336, zc)); P.add(bolts([(x, 1.255, zc - .044)], .012, "mt_hw", (0, 0, -1)))
        P.add(lathe([(.078, -.030), (.0955, -.026), (.0975, -.010), (.0975, .010), (.0955, .026), (.078, .030)], "bar_lampcase", 18, "z", 40, at=(x, yl, zc), keep=2)); P.add(box(.034, .035, .030, "bar_lampcase", .005).at(x, 1.348, zc))
        q = P.node("lamp_" + ("r" if sd == "l" else "l"), (x, yl, zc)); P.add(join([lathe([(.082, .024), (.078, .034), (.062, .043), (.036, .049), (0, .051)], "lens_amber", 16, "z", 60, at=(x, yl, zc), keep=2).rot("y", a, (x, yl, zc)) for a in (0, 180)]), q)
    for i, (x, zz) in enumerate(((-.88, .20), (.88, .20), (-.88, -.205), (.88, -.205))): P.add(sandbag(i, .44 - .02 * (i % 2), .21, .10).at(x + (.02 if i % 2 else -.03), 0, zz))
    def closed(C): a, b = C.w / 2, C.h / 2; C.fill(WHITE); C.frame(-a + .012, -b + .012, a - .012, b - .012, .018, BLK, r=.034); C.text(0, .155, "ROAD", .200, BLK, "hwy", fit=.80); C.text(0, -.145, "CLOSED", .200, BLK, "hwy", fit=1.02)
    P.node("panel_closed", (0, .985, z + tw / 2 + .024)); P.add(plate(rrect(1.22, .762, .038), .0024, "sg_onmetal", .0008, art=closed, back=False, keep=2).at(0, .985, z + tw / 2 + .0245), "panel_closed"); return P


# ---------------------------------------------------------------- bridge gate

def bridge_gate():
    """Swing gate of the Vesper River bridge. Front (+z) looks at the oncoming car, the arm closes towards file -x (engine +x)."""
    P = Prop("bridge_gate"); yp, za = 1.030, -.213; grey = "gate_box"
    P.add(box(.60, .16, .60, "concrete_aged", .022, (2, 1, 2), skip="-y", keep=2).at(0, .005, 0)); P.add(box(.42, .012, .42, "gate_steel", .002).at(0, .091, 0)); P.add(bolts([(sx * .175, .097, sz * .175) for sx in (-1, 1) for sz in (-1, 1)], .019, "mt_hw", (0, 1, 0), stud=.022))
    def door(C):
        a, b = C.w / 2, C.h / 2; C.frame(-a + .020, -b + .050, a - .020, b - .030, .003, None, r=.012, h=-.0035); C.rect(-a + .020, -b + .050, a - .020, b - .030, None, r=.010, h=.0012)
        C.louvres(-.085, b - .150, .085, b - .075, 5, .006); C.louvres(-.085, -b + .085, .085, -b + .150, 4, .006)
        C.rect(-.086, .085, .086, .205, "#d8d6cc", r=.004, h=.0006, smooth=.45, metal=0); C.rect(-.086, .173, .086, .205, "#9c2126", smooth=.45); C.text(0, .189, "DANGER", .017, "#e8e6de", "cond"); C.text(0, .150, "GATE MOVES WITHOUT WARNING", .0085, "#1d1c1b", "cond", fit=.156); C.text(0, .130, "KEEP ARM PATH CLEAR", .0085, "#1d1c1b", "cond", fit=.156); C.text(0, .102, "CALLOWAY COUNTY ROAD DEPT.", .0075, "#1d1c1b", "cond", fit=.156)
        for y in (-.27, .02, .27): C.rect(-a + .008, y - .030, -a + .020, y + .030, "#7b807d", h=.004)
    P.add(box(.34, .92, .34, grey, .010, (1, 3, 1), art={"+z": door}, keep=2).at(0, .557, 0)); P.add(plate(rounded([(-.190, 0), (.190, 0), (.190, .022, .004), (.150, .046, .01), (-.150, .046, .01), (-.190, .022, .004)]), .38, grey, .003, keep=2).at(0, 1.017 - .012, 0))
    P.add(box(.030, .085, .014, "mt_hw", .004).at(.118, .56, .177)); P.add(box(.014, .014, .034, "mt_hw", .003).at(.118, .585, .187)); P.add(cyl(.013, .030, "mt_hw", 8, "y").at(.118, .520, .190)); P.add(tube(bent([(.104, .528, .190), (.104, .556, .190), (.132, .556, .190), (.132, .528, .190)], .012), .0028, "mt_hw", 5, keep=0))                                      # handle and padlock
    P.add(tube(bent([(.19, -.02, .10), (.19, .30, .10), (.19, .34, .06), (.165, .36, .06)], .03), .017, "mt_zinc", 7)); P.add(tube(bent([(.19, -.02, -.02), (.19, .22, -.02), (.165, .25, -.02)], .03), .012, "mt_zinc", 7))      # conduits
    # mast, sign and flashers
    P.add(box(.064, 1.10, .064, "mt_zinc", .005, (1, 3, 1), art={"+x": holes(-.5, .5), "-x": holes(-.5, .5)}, keep=2).at(0, 1.60, -.075)); P.add(box(.13, .010, .13, "gate_steel", .002).at(0, 1.056, -.075))
    def sgn(C): a, b = C.w / 2, C.h / 2; C.fill(WHITE); C.frame(-a + .009, -b + .009, a - .009, b - .009, .011, BLK, r=.022); C.text(0, .118, "BRIDGE CLOSED", .056, BLK, "hwy", fit=.50); C.text(0, .018, "WHEN LIGHTS", .050, BLK, "hwy", fit=.42); C.text(0, -.072, "ARE FLASHING", .050, BLK, "hwy", fit=.46); C.text(0, -.148, "HIGH WIND OR WATER", .026, "#9c2126", "hwy", fit=.42); C.weep((0, .13), (0, -.13))
    P.add(plate(rrect(.595, .40, .028), .0024, "sg_onmetal", .0008, art=sgn, keep=2).at(0, 1.455, -.038)); P.add(bolts([(0, 1.585, -.0365), (0, 1.325, -.0365)], .0085, "mt_hw")); P.add(bolts([(0, 1.585, -.107), (0, 1.325, -.107)], .0085, "mt_hw", (0, 0, -1), stud=.02))
    P.add(box(.50, .050, .050, "gate_black", .004, keep=1).at(0, 1.945, -.075)); P.add(box(.09, .09, .075, "gate_black", .006).at(0, 1.945, -.068))
    for x, nm in ((-.17, "flasher_r"), (.17, "flasher_l")):
        P.add(plate(circle(.150, 22 if K.lod == 0 else 12 if K.lod == 1 else 8, (0, 0)), .004, "gate_black", .001, keep=2).at(x, 2.000 + .149 - .150, -.030)); P.add(lathe([(.045, -.075), (.092, -.050), (.106, -.010), (.106, .010)], "gate_black", 14, "z", 40, caps=(1, 0), at=(x, 1.999, -.034), keep=1))
        g = lathe([(.104, 0), (.107, .150)], "gate_black", 14, "z", 60, arc=230, a0=180 - 25 - 90, at=(0, 0, 0), keep=1); P.add(g.rot("z", 0).at(x, 1.999, -.026)) if len(g.f) else None; P.add(g.flip().scale(.985, .985, 1).at(x, 1.999, -.026)) if len(g.f) else None
        q = P.node(nm, (x, 1.999, -.02)); P.add(lathe([(.100, -.006), (.097, .010), (.075, .026), (.040, .035), (0, .038)], "lens_red", 16, "z", 60, at=(x, 1.999, -.026), keep=2), q)
    P.add(box(.05, .20, .05, "mt_zinc", .004, keep=1).at(0, 2.195, -.075)); P.add(box(.056, .010, .056, "mt_hw", .003).at(0, 2.297, -.075))
    # drive shaft and hub on the bridge side of the cabinet
    P.add(cyl(.062, .020, "gate_steel", 14, "z", .003, at=(0, yp, -.179))); P.add(cyl(.030, .060, "mt_hw", 12, "z", at=(0, yp, -.200)))
    R = rotm("z", -88); P.node("arm", (0, yp, za), rot=R, local=True); L = 9.35; a = "arm"
    P.add(join([cyl(.088, .024, "gate_yellow", 16, "z", .004), bolts([(.056 * np.cos(t), .056 * np.sin(t), -.012) for t in np.arange(6) * np.pi / 3], .014, "mt_hw", (0, 0, -1)), cyl(.026, .040, "mt_hw", 10, "z", at=(0, 0, -.01))]), a)
    P.add(join([box(.92, .110, .010, "gate_yellow", .003, keep=2).at(-.10, 0, -.022), box(.92, .110, .010, "gate_yellow", .003, keep=2).at(-.10, 0, -.082)]), a); P.add(bolts([(x, y, -.087) for x in (-.50, -.34, -.18) for y in (-.03, .03)], .012, "mt_hw", (0, 0, -1)), a)
    n = 23; seg_ = box(L / n, 1, 1, "gate_arm", .0, skip="+x -x", keep=2)                       # one length of tube, repeated in red and white, thinner towards the tip
    band = {c: box(L / n, .10, .05, "gate_arm", .004, art={k: (lambda C, c=c: C.fill(c)) for k in ("+z", "-z", "+y", "-y")}, skip="+x -x", keep=2, dens=.8) for c in ("#a3262a", "#d9d8d0")}; parts = []
    for i in range(n):
        m = band[("#a3262a", "#d9d8d0")[i % 2]].copy(); u = (m.v[:, 0] + L / n / 2) / (L / n); x = -.16 - (i + u) * L / n; k = 1.10 - .55 * (i + u) / n; m.v = np.column_stack([x, m.v[:, 1] * k, m.v[:, 2] * k - .052]); m.n[:, 0] *= -1; m.f = m.f[:, ::-1]; parts.append(m)
    P.add(join(parts), a); P.add(box(.006, .056, .030, "mt_black", .002, keep=1).at(-.16 - L, 0, -.052), a)
    P.add(tube([(0, .055, -.052), (0, .60, -.052)], .015, "gate_yellow", 7, keep=1), a); [P.add(tube([(0, .585, -.052), (x, .045 if x < 0 else .06, -.052)], .0042, "mt_hw", 4, caps=(0, 0), keep=1), a) for x in (-2.35, -4.75, .52)]              # king post and stays
    for i in range(4): P.add(box(.055, .30, .20, "gate_steel", .006, keep=2 if i in (0,) else 1).at(.42 + i * .058, -.045, -.052), a)                                                            # cast weights
    P.add(tube([(.385, -.045, -.052), (.66, -.045, -.052)], .014, "mt_hw", 6), a)
    q = P.node("arm_lamps", R @ np.array([-3.0, .10, -.052]) + [0, yp, za], parent="arm", rot=R, local=True)
    for i, x in enumerate((-3.0, -6.1, -9.3)):
        P.add(join([box(.075, .035, .055, "gate_black", .005, keep=1).at(x, .066 - .008 * i, -.052), cyl(.012, .02, "gate_black", 6, at=(x, .09 - .008 * i, -.052))]), a); P.add(join([lathe([(.044, .006), (.042, .018), (.026, .030), (0, .034)], "lens_red", 12, "z", 60, keep=2).rot("y", s).at(x + 3.0, .022 - .008 * i, 0) for s in (0, 180)]), q); P.add(join([cyl(.050, .014, "gate_black", 12, "z", .002, at=(x, .122 - .008 * i, -.052), keep=1)]), a)
    return P


# ---------------------------------------------------------------- gravel and cones

def rock(seed, r, n=7):
    """A broken stone: a squashed ball with a few planes struck off."""
    q = rng("rock", seed); m = ball(1.0, "river_gravel", 6 if K.lod == 0 else 5, 4 if K.lod == 0 else 3, keep=0 if r < .1 else 1)
    if not len(m.f): return m
    v = m.v * q.uniform(.6, 1.0, 3)
    for _ in range(n): d = norm(q.normal(size=3)); h = q.uniform(.45, .8); o = v @ d - h; v = v - np.outer(np.maximum(o, 0), d)
    m.v = v * r; m.uv = m.uv * r + q.uniform(0, 3, 2); return smooth(m, 28).rot("y", q.uniform(0, 360))


def gravel_pile():
    """Tipped road gravel at its angle of rest, with the bite the loader took last week on the front right."""
    P = Prop("gravel_pile"); q = rng("pile"); H = 3.1; nr, na = {0: (26, 56), 1: (12, 28), 2: (6, 14)}[K.lod]; ph = q.uniform(0, 6.28, 12)
    def height(x, z):
        w = .16 * np.sin(1.3 * x + ph[0] + .8 * np.sin(.9 * z)) + .12 * np.sin(1.7 * z + ph[1] + .7 * np.sin(1.1 * x)); r1 = np.hypot(x + .35 + w * .5, z + .25 - w * .4); r2 = np.hypot((x - 1.15) * 1.02, (z + 1.05) * 1.06); s = np.tan(np.radians(37.2)); a = 3.18 - s * r1; b = 2.30 - s * r2 * .98; k = .16; h = np.logaddexp(a / k, b / k) * k; h = np.minimum(h, 3.13 - .02 * (r1 ** 2))
        d = np.hypot(x - 2.65, (z - 2.35) * .92); bite = .10 + np.maximum(d - 1.15, 0) * 1.55; h = -np.logaddexp(-h / .07, -bite / .07) * .07                      # steeper face where the bucket went in
        h = h + .035 * np.sin(5.3 * x + ph[2] + 1.5 * np.sin(3.1 * z)) * np.sin(4.7 * z + ph[3]) * np.clip(h, 0, 1) + .018 * np.sin(11 * x + ph[4]) * np.sin(12.3 * z + ph[5]) * np.clip(h * 2, 0, 1); return h
    t = np.arange(na + 1) * 2 * np.pi / na; s = np.linspace(0, 1, nr + 1) ** .92; R = 4.2 * (1 + .0 * t); g = np.zeros((nr + 1, na + 1, 3))
    for i in range(nr + 1): x, z = R * s[i] * np.sin(t), R * s[i] * np.cos(t); y = np.maximum(height(x, z), .0) * (1 if i < nr else 0) - (.03 if i == nr else 0); g[i] = np.stack([x, y, z], 1)
    g[:, -1] = g[:, 0]; top = g[..., 1].max(); g[..., 1] *= np.where(g[..., 1] > 0, H / top, 1); uv = g[..., [0, 2]] * 1.12 * [1, -1]; m = surface(g, "gravel_road", uv, angle=70, keep=2); P.add(m)
    for i in range(64 if K.lod == 0 else 34 if K.lod == 1 else 0):                                             # strays round the foot and on the faces
        a, r = q.uniform(0, 2 * np.pi), 4.2 * q.uniform(.55, .985) ** .5; x, z, sz = r * np.sin(a), r * np.cos(a), .022 + .055 * q.random() ** 3; st = rock(i, sz); y = max(float(height(np.array(x), np.array(z))), 0) * H / top; P.add(st.at(x, y + sz * .30, z) if len(st.f) else st)
    return P


def traffic_cone():
    P = Prop("traffic_cone"); prof = [(.140, .034), (.132, .046), (.0275, .690), (.024, .704), (.017, .710), (.012, .706), (.011, .660)]
    def art(C):
        for y0, y1 in ((.395, .495), (.230, .335)): C.rect(-1, y0, 1, y1, "#cfcfc8", h=.0004, smooth=.5)
        C.text(0, .13, "CALLOWAY CO.", .022, "#1f1d1b", "gothic", track=.1)
    P.add(lathe(prof, "cone", 20, angle=40, art={0: art}, keep=2)); P.add(lathe([(.183, .0), (.1835, .012), (.176, .024), (.150, .030), (.139, .036)], "mt_rubber", 8, angle=30, a0=22.5).warp(lambda v: v) if False else box(.36, .030, .36, "mt_rubber", .006, skip="-y", keep=2).at(0, .016, 0)); P.add(lathe([(.158, .029), (.146, .040), (.137, .040)], "mt_rubber", 20, angle=40)); return P
