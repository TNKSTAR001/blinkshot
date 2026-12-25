"""Road signs, gauge posts, the town's welcome board and the co-op's billboard. Shapes and plain wording follow United States practice (public
domain); every name, number and slogan is invented."""
import numpy as np
from kit import *
import kit
from paint import finish, sheeting, zinc, alloy, timber, painted, printed, rusted

A = "signs"
finish("sg_face", A, sheeting(0.32, 0.35)); finish("sg_face_old", A, sheeting(0.62, 0.5)); finish("sg_blade", A, sheeting(0.40, 0.4, rim=0.0015), 1.15)
finish("sg_back", A, alloy("#a4a6a6", 0.42, dirt=0.5, dust=0.4, dull=0.7), 0.32); finish("sg_tag", A, printed(0.35, 0.5, 0.35, "#d8d8d2"), 1.6)
finish("sg_post", A, zinc(0.42, 0.35, 0.6, dirt=0.4), 0.60); finish("sg_hw", A, zinc(0.46, 0.4, 0.4)); finish("sg_green", A, painted("#3d5141", 0.35, 0.5, 0.6, 0.6, 0.5), 0.40)
finish("sg_gauge", A, painted("#d9d6cb", 0.40, 0.45, 0.65, 0.8, 0.7, dirt=0.6, dust=0.4, splash=0.9), 0.95)
finish("sg_board", A, timber("#7d705d", 0.8, 0.25, 0.55, 0.35, 0.25, coat="#e2d9c0", left=0.97, fade=0.35), 0.80); finish("sg_boardg", A, timber("#7d705d", 0.8, 0.25, 0.6, 0.35, 0.25, coat="#24463a", left=0.96, fade=0.35), 0.85); finish("sg_trim", A, timber("#7d705d", 0.9, 0.25, 0.9, 0.4, 0.25, coat="#7a2f26", left=0.90, fade=0.4), 0.45)
finish("sg_coop", A, timber("#7d705d", 0.7, 0.28, 0.4, 0.4, 0.2, coat="#dedbd0", left=0.97, fade=0.42), 0.56); finish("sg_ply", A, timber("#8b7d69", 0.9, 0.18, 0.4, 0.6, 0.35), 0.16); finish("sg_steel", A, painted("#59605f", 0.35, 0.5, 0.75, 0.8, 0.7, dirt=0.5), 0.22); finish("sg_frame", A, timber("#75695a", 0.9, 0.25, 0.9, 0.4, 0.3, coat="#2c5a45", left=0.84, fade=0.4), 0.30)

RED, WHITE, YEL, GRN, BLK = "#9c2126", "#dcdcd6", "#d9a21c", "#1c6143", "#1d1c1b"


# ---------------------------------------------------------------- parts

def holes(y0, y1, pitch=0.0254, r=0.0056):
    def art(C):
        for y in np.arange(np.ceil(y0 / pitch) * pitch, y1, pitch): C.disc(0, y, r, "#141312", h=-0.0025, smooth=0.1, metal=0.0)
    return art


def tube_post(h, z=0.0, w=0.057, x=0.0, mat="sg_post", sunk=0.12, sleeve=True):
    """Two-and-a-quarter-inch perforated tube in an anchor sleeve with its corner bolt."""
    H = h + sunk; a = holes(-H / 2 + 0.02, H / 2 - 0.01); m = box(w, H, w, mat, 0.006, (1, 6, 1), skip="-y", art={"+z": a, "-z": a, "+x": a, "-x": a, "+y": lambda C: C.rect(-w / 2 + .006, -w / 2 + .006, w / 2 - .006, w / 2 - .006, "#0f0e0d", h=-0.004, metal=0.0)}, keep=2).at(x, h - H / 2, z)
    if sleeve: q = holes(-0.12, 0.05); m = join([m, box(w + .0075, 0.17, w + .0075, mat, 0.004, skip="-y", art={"+z": q, "-z": q, "+x": q, "-x": q}).at(x, 0.05 - .035, z), bolts([(0, 0, 0)], 0.011, "sg_hw", (0.7, 0, 0.7), stud=0.0).at(x + (w + .0075) / 2 - .004, 0.045, z + (w + .0075) / 2 - .004)])
    return m


def u_post(h, z=0.0, x=0.0, mat="sg_green", sunk=0.12, stub=True, d=0.044):
    """Flanged channel of rail steel: flanges against the sign, the U behind; a driven stub is lapped and bolted to it near the ground."""
    t = 0.0045; s = [(-.040, 0), (-.021, 0), (-.013, -d + t), (.013, -d + t), (.021, 0), (.040, 0), (.040, -t), (.0245, -t), (.0165, -d), (-.0165, -d), (-.0245, -t), (-.040, -t)] if K.lod < 2 else [(-.040, 0), (.040, 0), (.0165, -d), (-.0165, -d)]
    q = lambda y0, y1, z: sweep([(x, y0, z), (x, (y0 + y1) / 2, z), (x, y1, z)] if K.lod == 0 else [(x, y0, z), (x, y1, z)], [(-a, b) for a, b in s], mat, (0, 0, 1), angle=30, miter=False, keep=2); m = [q(-sunk, h, z)]
    if stub:                                                                    # the driven anchor stands back to back with the post
        a = q(-sunk, 0.46, z); a.v[:, 2] = 2 * (z - d) - a.v[:, 2]; a.n[:, 2] *= -1; a.f = a.f[:, ::-1]; m += [a, bolts([(x, .12, z - d + t), (x, .36, z - d + t)], 0.0095, "sg_hw"), bolts([(x, .12, z - d - t), (x, .36, z - d - t)], 0.0095, "sg_hw", (0, 0, -1), stud=0.012)]
    return join(m)


def tag(w=0.085, h=0.06, year="2019", n=1):
    """The sticker on the back of every county sign."""
    def art(C):
        a, b = C.w / 2, C.h / 2; C.fill("#d3d4cc"); C.rect(-a, b - .012, a, b, "#2a3b52"); C.text(0, b - .006, "CALLOWAY COUNTY ROAD DEPT.", .0045, "#e6e6e0", "cond", fit=w * .92); C.text(0, b - .020, "PROPERTY OF CALLOWAY COUNTY", .0044, "#1c1c1c", "cond", fit=w * .92); C.text(0, b - .029, "REMOVAL OR DAMAGE IS A MISDEMEANOR", .0034, "#7c1c1c", "cond", fit=w * .92)
        C.text(-a + .008, -b + .0145, "INSTALLED", .0035, "#1c1c1c", "cond", "lm"); [C.rect(-a + .034 + i * .0062, -b + .005, -a + .0385 + i * .0062, -b + .022, None if i != (n * 5) % 8 else "#1c1c1c") for i in range(8)]; C.text(a - .008, -b + .0135, year, .010, "#1c1c1c", "cond", "rm")
    return plate(rrect(w, h, .004), .0006, "sg_tag", 0, back=False, sides=False, art=art, keep=0)


def pock(C, x, y, r=0.0045, through=True):
    """What a small-bore rifle leaves on a country sign."""
    for k in range(6): q = r * (3.2 - k * 0.42); C.disc(x, y, q, None, h=-0.0006 * k, smooth=0.3)
    C.disc(x, y, r * 1.9, "#8b8a86", h=-0.0040, smooth=0.35, metal=0.6); C.disc(x, y, r * 1.25, "#5d3d28", h=-0.005, smooth=0.2, metal=0.1); through and C.disc(x, y, r * .8, "#0c0b0a", h=-0.008, smooth=0.1, metal=0.0)


def panel(w, h, art, r=0.038, mat="sg_face", t=0.0024, back=True, **k): return plate(rrect(w, h, r), t, mat, 0.0008, art=art, keep=2, small_holes=False, back=False, sides=True, **k) + (plate(rrect(w, h, r), .0002, "sg_back", 0, back=False, sides=False, keep=2).rot("y", 180).at(0, 0, -t / 2 - .0001) if back else Mesh())


def brace(w, mat="sg_back", h=0.05, d=0.024):
    """Aluminium stiffener behind the face: a shallow channel, open side to the sign."""
    return sweep([(-w / 2, 0, 0), (w / 2, 0, 0)], [(-h / 2, 0), (h / 2, 0), (h / 2 - .008, d), (h / 2 - .011, d), (h / 2 - .003, .003), (-h / 2 + .003, .003), (-h / 2 + .011, d), (-h / 2 + .008, d)] if K.lod == 0 else [(-h / 2, 0), (h / 2, 0), (h / 2 - .008, d), (-h / 2 + .008, d)], mat, (0, 0, 1), angle=30, miter=False)


def fixings(ys, front, rear, x=0.0, stud=0.02, d=0.0085):
    """Through bolts: heads with washers on the face, nuts and thread behind the post."""
    return join([bolts([(x, y, front) for y in ys], d, "sg_hw"), bolts([(x, y, rear) for y in ys], d, "sg_hw", (0, 0, -1), stud=stud)])


# ---------------------------------------------------------------- regulatory and warning signs

def sign_stop():
    P = Prop("sign_stop"); z = -0.0037; R = .381 / np.cos(np.radians(22.5)); yc = 2.339
    def face(C):
        C.fill(WHITE); q = circle((.381 - .017) / np.cos(np.radians(22.5)), 8, a0=22.5); C.poly(q, RED); C.text(0, -.002, "STOP", .254, WHITE, "hwy", fit=.62, track=.03); C.weep((0, .19), (0, -.19)); C.weep((.231, .083), (-.118, -.236), r=.006); pock(C, .231, .083); pock(C, -.118, -.236, .0035, False)
    P.add(tube_post(2.60, z)); o = circle(R, 8, a0=22.5); zf = z + .0285 + .024 + .0012
    P.add(plate(o, .0024, "sg_face", .0008, art=face, back=False, keep=2).at(0, yc, zf)); P.add(plate(o, .0002, "sg_back", 0, back=False, sides=False, keep=2).rot("y", 180).at(0, yc, zf - .0013))
    for y in (yc + .19, yc - .19): P.add(brace(.56).at(0, y, z + .0285))
    P.add(fixings((yc + .19, yc - .19), zf + .0012, z - .0285)); P.add(tag(n=3).rot("y", 180).at(-.17, yc - .035, zf - .0016)); return P


def blade(txt):
    """One extruded street-name blade, lettered on both faces."""
    def art(C):
        a, b = C.w / 2, C.h / 2; C.fill(GRN); C.frame(-a + .008, -b + .009, a - .008, b - .009, .0085, WHITE, r=.016)
        if txt: C.text(0, .001, txt, .094, WHITE, "hwy", fit=.80, track=.02)
    m = plate(rrect(.92, .2286, .018), .0026, "sg_blade", .0008, art={0: art, 1: art}, keep=2); return join([m] + [box(.90, .0055, .0085, "sg_back", .0015).at(0, s * .1125, 0) for s in (1, -1)])


def sign_road_names():
    P = Prop("sign_road_names"); y1, y2 = 2.500, 2.7857; r = .0302
    P.add(lathe([(r, -.12), (r, 1.0), (r, 2.335)], "sg_post", 14, keep=2)); P.add(lathe([(.046, -.1), (.046, .012), (.040, .022), (r, .026)], "sg_post", 14))                                     # a collar where it leaves the ground
    P.add(lathe([(.0365, 2.27), (.0385, 2.273), (.0385, 2.335), (.034, 2.343), (.012, 2.347)], "sg_hw", 14)); P.add(bolts([(.038, 2.305, 0)], .009, "sg_hw", (1, 0, 0), washer=False)); P.add(bolts([(-.019, 2.305, .033)], .009, "sg_hw", (-.5, 0, .866), washer=False))
    saddle = lambda: join([box(.215, .010, .032, "sg_hw", .002), box(.205, .052, .0085, "sg_hw", .002).at(0, .029, .0062), box(.205, .052, .0085, "sg_hw", .002).at(0, .029, -.0062), bolts([(-.075, .034, .0104), (.075, .034, .0104)], .0065, "sg_hw", washer=False), bolts([(-.075, .034, -.0104), (.075, .034, -.0104)], .0065, "sg_hw", (0, 0, -1), washer=False, stud=.004)])
    P.add(saddle().at(0, 2.352, 0)); P.add(box(.016, .046, .016, "sg_hw", .002).at(0, 2.366, 0)); P.add(saddle().rot("x", 180).at(0, y1 + .1155, 0)); P.add(saddle().rot("y", 90).at(0, y2 - .1430, 0)); P.add(cyl(.017, .020, "sg_hw", 12).at(0, y1 + .1285, 0))
    # box depth: the crossing blade stands out along z on purpose, the post and saddles fill the catalogue box
    P.node("blade_x", (0, y1, 0)); P.add(blade("COUNTY ROAD 14").at(0, y1, 0), "blade_x"); P.node("blade_z", (0, y2, 0)); P.add(blade("SECTION ROAD 31").rot("y", 90).at(0, y2, 0), "blade_z")
    P.node("blade_x_plain", (0, y1, 0)); P.node("blade_z_plain", (0, y2, 0)); b = blade(""); P.add(b.at(0, y1, 0), "blade_x_plain"); P.add(b.rot("y", 90).at(0, y2, 0), "blade_z_plain"); return P


def speed_face(n):
    def art(C):
        a, b = C.w / 2, C.h / 2; C.fill(WHITE); C.frame(-a + .009, -b + .009, a - .009, b - .009, .0155, BLK, r=.030); C.text(0, .262, "SPEED", .098, BLK, "hwy", fit=.44); C.text(0, .127, "LIMIT", .098, BLK, "hwy", fit=.40); C.text(0, -.140, str(n), .255, BLK, "hwy", fit=.45, track=.02)
        C.weep((0, .30), (0, -.30))
        if n == 55: C.weep((.186, -.262), r=.006); pock(C, .186, -.262, .004)
    return art


def sign_speed_limit():
    P = Prop("sign_speed_limit"); z = .0388; yc = 2.419; P.add(u_post(2.72, z)); zf = z + .0012; W, H = .61, .762
    P.add(plate(rrect(W, H, .038), .0002, "sg_back", 0, back=False, sides=False, keep=2).rot("y", 180).at(0, yc, zf - .0013))
    for n in (55, 35, 25): P.node(f"face_{n}", (0, yc, zf)); P.add(panel(W, H, speed_face(n), back=False).at(0, yc, zf), f"face_{n}")
    P.add(bolts([(0, y, zf + .0012) for y in (yc + .30, yc - .30)], .0085, "sg_hw")); P.add(bolts([(0, y, z - .044) for y in (yc + .30, yc - .30)], .0085, "sg_hw", (0, 0, -1), stud=.018)); P.add(tag(n=1, year="2021").rot("y", 180).at(.14, yc - .22, zf - .0016)); return P


def sign_low_water():
    P = Prop("sign_low_water"); z = .0388; yc = 2.38; zf = z + .0012; s = .651; P.add(u_post(2.74, z, mat="sg_post"))
    def face(C):
        a = C.w / 2; C.fill(YEL); k = a - .013; C.poly([(-k, 0), (0, -k), (k, 0), (0, k)], BLK); k -= .022; C.poly([(-k, 0), (0, -k), (k, 0), (0, k)], YEL)
        C.text(0, .162, "ROAD", .094, BLK, "hwy", fit=.30); C.text(0, .008, "MAY", .094, BLK, "hwy", fit=.27); C.text(0, -.146, "FLOOD", .094, BLK, "hwy", fit=.34); C.weep((0, .30), (0, -.33)); C.weep((-.262, .052), (.085, .262), (.296, -.063), r=.006); pock(C, -.262, .052); pock(C, .085, .262, .004); pock(C, .296, -.063, .0035, False)
    def sub(C):
        a, b = C.w / 2, C.h / 2; C.fill(YEL); C.frame(-a + .009, -b + .009, a - .009, b - .009, .010, BLK, r=.026); C.text(0, .104, "WATER TO", .050, BLK, "hwy", fit=.36); C.text(0, .012, "6 FT DEEP", .078, BLK, "hwy", fit=.40); C.text(0, -.072, "READ GAUGE", .034, BLK, "hwy", fit=.34); C.text(0, -.124, "BEFORE CROSSING", .034, BLK, "hwy", fit=.38)
    d = rounded([(-.4603, 0, .035), (0, -.4603, .035), (.4603, 0, .035), (0, .4603, .035)]) * (.4603 / (.4603 - .035 * (np.sqrt(2) - 1))); P.add(plate(d, .0024, "sg_face_old", .0008, art=face, back=False, keep=2).at(0, yc, zf)); P.add(plate(d, .0002, "sg_back", 0, back=False, sides=False, keep=2).rot("y", 180).at(0, yc, zf - .0013)); P.add(panel(.46, .36, sub, .03, "sg_face_old").at(0, 1.700, zf))
    ys = (yc + .30, yc - .33, 1.70 + .145, 1.70 - .145); P.add(bolts([(0, y, zf + .0012) for y in ys], .0085, "sg_hw")); P.add(bolts([(0, y, z - .044) for y in ys], .0085, "sg_hw", (0, 0, -1), stud=.018)); P.add(tag(n=2, year="2014").rot("y", 180).at(-.15, yc - .05, zf - .0016)); return P


def sign_bridge_limits():
    P = Prop("sign_bridge_limits"); z = -.0037; xs = (-.215, .215); zf = z + .0285 + .024 + .0012
    for x in xs: P.add(tube_post(2.93, z, x=x))
    def top(C):
        a, b = C.w / 2, C.h / 2; C.fill(YEL); C.frame(-a + .012, -b + .012, a - .012, b - .012, .016, BLK, r=.034); C.text(0, .112, "CLEARANCE", .118, BLK, "hwy", fit=1.02, track=.03); C.text(-.02, -.098, "15 FT 2 IN", .160, BLK, "hwy", fit=1.06); C.weep(*[(x, y) for x in (-.215, .215) for y in (.16, -.16)], (.48, .195)); pock(C, .48, .195, .004, False)
    def low(C):
        a, b = C.w / 2, C.h / 2; C.fill(WHITE); C.frame(-a + .010, -b + .010, a - .010, b - .010, .015, BLK, r=.030); C.text(0, .282, "WEIGHT", .078, BLK, "hwy", fit=.45); C.text(0, .165, "LIMIT", .078, BLK, "hwy", fit=.36); C.text(0, -.045, "15", .205, BLK, "hwy", fit=.38); C.text(0, -.268, "TONS", .092, BLK, "hwy", fit=.38); C.weep(*[(x, y) for x in (-.215, .215) for y in (.27, -.27)])
    y1, y2 = 2.742, 2.085; P.add(panel(1.24, .508, top).at(0, y1, zf)); P.add(panel(.61, .762, low).at(0, y2, zf))
    for y, w in ((y1 + .16, 1.10), (y1 - .16, 1.10), (y2 + .27, .56), (y2 - .27, .56)): P.add(brace(w).at(0, y, z + .0285)); [P.add(fixings((y,), zf + .0012, z - .0285, x)) for x in xs]
    P.add(tag(n=4, year="2016").rot("y", 180).at(.02, y1, zf - .0016)); return P


# ---------------------------------------------------------------- flood gauge

def flood_gauge_post():
    P = Prop("flood_gauge_post"); ft = .3048; H = 2.1; bw = .139; bt = .0145; pw = .092
    def art(C):
        y0 = -H / 2; a = bw / 2
        for i in range(0, 69):
            y = y0 + i * ft / 10
            if i % 10 == 0: C.rect(-a, y - .0045, a, y + .0045, "#8f2320")
            elif i % 5 == 0: C.rect(-a, y - .0035, -a + .062, y + .0035, BLK)
            else: C.rect(-a, y - .0032, -a + .034, y + .0032, BLK)
        for f in range(1, 7): C.text(a - .040, y0 + f * ft + .064, str(f), .096, BLK, "hwyx", fit=.066); C.text(a - .040, y0 + f * ft - .030, "FT", .022, "#8f2320", "hwy")
        for y in (-.93, -.31, .31, .93): C.disc(0, y, .011, "#57412f", smooth=.3)
    P.add(box(pw, 2.092 + .15, pw, "wood", .008, (1, 5, 1), skip="-y", turn=True, uvo=(0.3, 0.1), keep=2).at(0, (2.092 - .15) / 2, 0))
    for s in (0, 180): P.add(box(bw, H, bt, "sg_gauge", .0022, (1, 8, 1), art={"+z": art}, skip="-y", keep=2).at(0, H / 2, pw / 2 + bt / 2).rot("y", s)); P.add(bolts([(0, H / 2 + y, pw / 2 + bt) for y in (-.93, -.31, .31, .93)], .0095, "sg_hw").rot("y", s))
    P.add(box(.105, .006, .105, "sg_hw", .001).at(0, 2.095, 0)); return P


# ---------------------------------------------------------------- the town's welcome board

def wheat(C, x, y, h, col, lean=0.0, n=9):
    """An ear of wheat with its stalk, foot at x, y."""
    t = np.linspace(0, 1, 16); px = x + lean * h * t ** 2; py = y + h * t; C.line(np.stack([px, py], 1), h * .022, col)
    for i in range(n):
        s = .52 + .46 * i / n; q = np.array([x + lean * h * s ** 2, y + h * s]); d = norm(np.array([2 * lean * s, 1.0])); r = np.array([d[1], -d[0]])
        for sg in (-1, 1): a = norm(d * .86 + r * sg * .5); c = q + a * h * .062 + r * sg * h * .012; b = np.array([a[1], -a[0]]); C.poly([c + a * h * .062 * np.cos(u) + b * h * .021 * np.sin(u) for u in np.linspace(0, 2 * np.pi, 14)[:-1]], col); C.line([c + a * h * .05, c + a * h * .20 + r * sg * h * .02], h * .004, col)
    e = np.array([x + lean * h, y + h]); C.poly([e + d * h * .05 * np.cos(u) + r * h * .018 * np.sin(u) for u in np.linspace(0, 2 * np.pi, 14)[:-1]], col)


def star(C, x, y, r, col, n=5, k=.42): C.poly([(x + (r if i % 2 == 0 else r * k) * np.sin(i * np.pi / n), y + (r if i % 2 == 0 else r * k) * np.cos(i * np.pi / n)) for i in range(2 * n)], col)


def sign_town_limit():
    P = Prop("sign_town_limit"); W = 2.2; zb = .0605; cream, green, red, gold, blue = "#e2d9c0", "#24463a", "#7a2f26", "#c08e35", "#54717c"
    for x in (-.86, .86): P.add(box(.140, 2.20 + .2, .140, "wood", .010, (1, 5, 1), skip="-y", turn=True, uvo=(x * 1.7, x), keep=2).at(x, 1.0, -.010)); P.add(lathe([(.105, 0), (.105, .012), (0.0, .060)], "sg_hw", 4, a0=45, angle=10).at(x, 2.20, -.010))
    top = lambda w, y0, y1, arch, n=25: np.array([(-w / 2, y0), (w / 2, y0)] + [(x, y1 + arch * (1 - (2 * x / w) ** 2)) for x in np.linspace(w / 2, -w / 2, n)])
    o = top(W - .03, 1.10, 2.235, .25, 17 if K.lod == 0 else 7 if K.lod == 1 else 4)
    def face(C):
        C.fill(cream); w = W - .03; inn = lambda d: [(x, y) for x, y in top(w - 2 * d, 1.10 + d, 2.235 - d, .25)]
        for a, b, col in ((.052, .062, red), (.070, .073, gold)): C.line(inn(a) + inn(a)[:2], b - a, col)
        # the river, and the rails that run down to it
        x = np.linspace(-1.0, 1.0, 60)
        for k, (y, t, col) in enumerate(((1.255, .030, blue), (1.215, .024, "#6d8a92"), (1.285, .010, "#8aa3a6"))): C.line([(q, y + .012 * np.sin(q * 7 + k)) for q in x], t, col)
        for s in (-1, 1): C.line([(s * .030, 1.655), (s * .200, 1.290)], .012, "#3b3a36")
        for i in range(9): t = (i / 8) ** 1.6; y = 1.650 - .355 * t; h = .040 + .195 * t; C.line([(-h, y), (h, y)], .006 + .012 * t, "#6a4b33")
        C.weep((-.86, 1.33), (.86, 1.33), (-.86, 2.02), (.86, 2.02), r=.006); C.text(0, 2.292, "Welcome to", .085, red, "script"); C.text(.010, 1.982, "TOLLIVER", .268, gold, "slab", fit=1.80, track=.03); C.text(0, 1.992, "TOLLIVER", .268, green, "slab", fit=1.80, track=.03)
        C.text(0, 1.742, "Where the Rails Meet the River", .098, red, "script", fit=1.86)
        for s in (-1, 1): [wheat(C, s * (.42 + .115 * i), 1.290, .345 - .02 * abs(i - 2), gold, s * .12 * (i - 1.5) / 1.5) for i in range(4)]
    P.add(plate(o, .019, "sg_board", .002, art=face, back=False, keep=2, uvo=None).at(0, 0, zb + .0095)); P.add(plate(o, .0004, "sg_ply", 0, back=False, sides=False, keep=2).rot("y", 180).at(0, 0, zb))
    # moulding round the arched board, two rails behind it
    q = np.column_stack([o, np.full(len(o), zb + .0185)]); P.add(sweep(np.vstack([q, q[:1]])[::1], [(-.0165, -.019), (.0165, -.019), (.0165, .0), (.008, .0015), (-.0165, .0015)] if K.lod == 0 else [(-.0165, -.019), (.0165, -.019), (.0165, .001), (-.0165, .001)], "sg_trim", (0, 0, 1), angle=30, fixed=True, caps=(0, 0), keep=2))
    def pop(C): a, b = C.w / 2, C.h / 2; C.fill(green); C.frame(-a + .008, -b + .008, a - .008, b - .008, .005, cream, r=.008); C.text(-.072, .001, "POP.", .058, cream, "hwy", fit=.17); C.text(.110, .001, "412", .078, cream, "hwy", fit=.17)
    P.add(box(.47, .125, .012, "sg_boardg", .0015, art=pop, keep=1).at(.70, 1.180, zb + .019 + .0065)); P.add(bolts([(.70 + s * .215, 1.180, zb + .0315) for s in (-1, 1)], .0055, "sg_hw", washer=False))
    def rider(C):
        a, b = C.w / 2, C.h / 2; C.frame(-a + .016, -b + .016, a - .016, b - .016, .006, gold, r=.01); C.text(0, .058, "HOME OF THE HIGHBALLERS", .078, cream, "slab", fit=1.50); C.text(0, -.066, "8-MAN STATE CHAMPIONS 1996", .056, gold, "hwy", fit=1.45, track=.04); star(C, -.845, -.004, .062, gold); star(C, .845, -.004, .062, gold); C.weep(*[(x, y) for x in (-.86, .86) for y in (.085, -.085)], r=.006)
    P.add(box(1.92, .285, .019, "sg_boardg", .002, (4, 1, 1), art=rider, keep=2).at(0, .885, zb + .0095)); P.add(plate(rrect(1.90, .27, 0), .0004, "sg_ply", 0, back=False, sides=False, keep=2).rot("y", 180).at(0, .885, zb - .0002))
    P.add(bolts([(s * .86, y, zb + .019) for s in (-1, 1) for y in (.80, .97, 1.33, 2.02)], .011, "sg_hw")); P.add(bolts([(s * .86, y, -.080) for s in (-1, 1) for y in (.80, .97, 1.33, 2.02)], .011, "sg_hw", (0, 0, -1), stud=0.0, washer=True)); return P


# ---------------------------------------------------------------- the co-op's billboard

def sign_coop():
    P = Prop("sign_coop"); W, y0, y1 = 4.8, 1.86, 4.6; H = y1 - y0; yc = (y0 + y1) / 2; green, gold, white, black = "#2c5a45", "#c0902f", "#dedbd0", "#23241f"; zp = .115
    d, bf, tf, tw = .200, .134, .011, .0075
    for x in (-1.52, 1.52):                                                    # wide-flange posts set in concrete
        s = [(-bf / 2, -d / 2), (bf / 2, -d / 2), (bf / 2, -d / 2 + tf), (tw / 2, -d / 2 + tf), (tw / 2, d / 2 - tf), (bf / 2, d / 2 - tf), (bf / 2, d / 2), (-bf / 2, d / 2), (-bf / 2, d / 2 - tf), (-tw / 2, d / 2 - tf), (-tw / 2, -d / 2 + tf), (-bf / 2, -d / 2 + tf)] if K.lod < 2 else rrect(bf, d, 0)
        P.add(sweep([(x, q, -.05) for q in ((-.15, .5, 1.3, 2.4, 3.5, 4.48) if K.lod == 0 else (-.15, 4.48))], s, "sg_steel", (0, 0, -1), angle=25, miter=False, keep=2)); P.add(box(.36, .16, .285, "concrete_aged", .02, skip="-y").at(x, -.045, -.0025))
    for y in (y0 + .28, yc, y1 - .28): P.add(ubar((-2.34, y, zp - .0665), (2.34, y, zp - .0665), .080, .040, .005, "sg_steel", (0, 0, 1), keep=1)); P.add(bolts([(x + s * .045, y, zp - .0615) for x in (-1.52, 1.52) for s in (-1, 1)], .014, "sg_hw", (0, 0, 1)))
    def face(C):
        a, b = W / 2 - .01, H / 2 - .01; band = -b + .66; C.rect(-a, -b, a, band, green); C.rect(-a, band, a, band + .022, gold)
        ex, ey, R = -1.51, .36, .79; C.disc(ex, ey, R, green); C.ring(ex, ey, R - .035, .022, gold); C.disc(ex, ey, R - .13, "#d9cfae"); C.disc(ex, ey, R - .15, "#8fa7a4")
        C.poly([(ex + (R - .15) * np.cos(t), ey + (R - .15) * np.sin(t)) for t in np.linspace(np.radians(-158), np.radians(-22), 40)], "#b98a35"); C.poly([(ex + (R - .15) * np.cos(t), ey + (R - .15) * np.sin(t)) for t in np.linspace(np.radians(-142), np.radians(-38), 40)], "#8d6a2a"); star(C, ex, ey + .39, .17, "#f0e6c4", 4, .22); star(C, ex, ey + .39, .085, "#f0e6c4", 4, .5)
        for i, l in enumerate((-.34, -.17, 0, .17, .34)): wheat(C, ex + l * .30, ey - .56, .86 - .5 * abs(l) * .5, "#e2b552", l * .8, 10)
        C.rect(ex - .17, ey - .40, ex + .17, ey - .345, green)
        tx = .82; C.text(tx, 1.005, "VESPER VALLEY", .285, green, "slab", fit=2.88, track=.03); C.text(tx + .026, .388, "CO-OP", .640, gold, "slab", fit=2.86, track=.02); C.text(tx, .412, "CO-OP", .640, green, "slab", fit=2.86, track=.02)
        [C.text(tx - 1.05 + .70 * i, -.165, w, .118, black, "hwy") for i, w in enumerate(("GRAIN", "FEED", "SEED", "FUEL"))]; [C.disc(tx - .70 + .70 * i, -.165, .020, gold) for i in range(3)]; C.text(tx, -.375, "Farmer owned since 1919", .125, "#7a2f26", "script", fit=2.3)
        C.text(-1.56, -.905, "ELEVATOR No. 4", .160, "#e6e0c8", "slab", fit=1.40); C.text(-1.56, -1.150, "TRUCKS CHECK IN AT SCALE", .066, gold, "hwy", fit=1.30); C.rect(-.70, -b + .09, -.688, band - .08, gold)
        C.text(-.52, -.835, "SCALE HOURS", .088, gold, "hwy", "lm"); C.text(-.52, -1.005, "MON - FRI  7 TO 6", .088, "#e6e0c8", "hwy", "lm"); C.text(-.52, -1.165, "SATURDAY  7 TO NOON", .088, "#e6e0c8", "hwy", "lm", fit=1.42)
        C.text(1.12, -.905, "HARVEST", .125, "#e6e0c8", "slab", "lm", fit=1.08); C.text(1.12, -1.120, "TILL THE LAST TRUCK", .070, gold, "hwy", "lm", fit=1.08)
        for x in (-1.2, 1.2): C.line([(x, -b), (x, b)], .004, "#77736a", h=-.0025, smooth=.2)                                          # three sheets of plywood
        C.line([(-a, .0), (a, .0)], .0025, "#a19c90", h=-.0015)
        for x in np.arange(-2.3, 2.31, .4):
            for y in (-b + .04, 0.02, b - .04): C.disc(x, y, .007, "#8c887c", h=.0006); C.weep((x, y), r=.006, k=.55)
    P.add(box(W - .02, H - .02, .019, "sg_coop", .002, (12, 7, 1), skip="-z", art=face, keep=2).at(0, yc, zp - .0095)); P.add(plate(rrect(W - .02, H - .02, 0), .0004, "sg_ply", 0, back=False, sides=False, keep=2).rot("y", 180).at(0, yc, zp - .0192))
    t = .055
    for s in (1, -1): P.add(box(W, t, .062, "sg_frame", .004, (6, 1, 1), keep=2).at(0, yc + s * (H - t) / 2, .150 - .031)); P.add(box(t, H - 2 * t, .062, "sg_frame", .004, (1, 4, 1), keep=2).at(s * (W - t) / 2, yc, .150 - .031))
    return P
