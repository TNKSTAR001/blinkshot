"""Feeder 14: wood poles and what hangs on them. The line runs along Z, arms lie along X on the front (+Z) face of the pole. Hardware origins sit on the pole axis at the
height of the main bolt, so one Attach(y) places them. Pole radius at the top is taken as 0.105 m."""
import numpy as np
from kit import *
from kit import cur
import paint

RT = .105                                                       # pole radius where the hardware sits
def grain_uv(t, y): return np.stack(np.meshgrid(np.asarray(t) / (2 * np.pi), y, indexing='ij'), -1)
class Pole:
    """Outline of a pole: taper, sweep, ovality, two long drying checks."""
    def __init__(s, H, r0, r1, seed, bend=.03): r = rng('pole', seed); s.H, s.r0, s.r1, s.bend, s.ph = H, r0, r1, bend, r.uniform(0, 6, 4); s.seed = int(r.integers(1, 99)); s.checks = [(.75, .5, .46 * H, .020), (3.55, .30 * H, .80 * H, .016)]
    def angles(s):
        n = S(15, 6); t = np.linspace(0, 2 * np.pi, n, endpoint=False)
        if D(0):
            for a, *_ in s.checks: t = t[np.abs(t - a) > .16]; t = np.concatenate([t, [a - .055, a, a + .055]])
        return np.concatenate([np.sort(t), [2 * np.pi + np.sort(t)[0]]])
    def radius(s, t, y):
        t, y = np.broadcast_arrays(np.asarray(t, float), y); f = np.clip(y / s.H, -.05, 1); r = s.r0 + (s.r1 - s.r0) * f + .010 * np.exp(-np.maximum(y, 0) / .22); r = r * (1 + .016 * np.sin(2 * t + s.ph[0] + y * .25) + .008 * noise3(np.stack([np.cos(t) * 1.3, y * .8, np.sin(t) * 1.3], -1), s.seed))
        if D(0):
            for a, y0, y1, d in s.checks: r = r - d * (np.abs(((t - a + np.pi) % (2 * np.pi)) - np.pi) < .02) * np.sqrt(np.clip((y - y0) / .5, 0, 1) * np.clip((y1 - y) / .6, 0, 1))
        return r
    def axis(s, y): f = np.clip(np.asarray(y, float) / s.H, 0, 1); return np.stack([s.bend * np.sin(np.pi * f) + .25 * s.bend * np.sin(2.3 * np.pi * f), 0 * f, .5 * s.bend * np.sin(1.6 * np.pi * f)], -1)
    def at(s, t, y, k=1.0): t, y = np.broadcast_arrays(np.asarray(t, float), y); r = s.radius(t, y) * k; c = s.axis(y); return np.stack([c[..., 0] + r * np.sin(t), y, c[..., 2] + r * np.cos(t)], -1)
    def skin(s, ys): t = s.angles(); ys = np.asarray(ys, float); Y = np.broadcast_to(ys if ys.ndim == 2 else ys[None], (len(t), ys.shape[-1])); return grid(s.at(t[:, None], Y), uv=np.stack([np.broadcast_to((t / (2 * np.pi))[:, None], Y.shape), Y], -1), angle=70).paint('farm_pole_wood')
    def cap(s): t = s.angles()[:-1]; p = s.at(t, np.full(len(t), s.H)); return fan(p, (0, 1, 0), uv=(p - p.mean(0))[:, [0, 2]] * [1, -1]).paint('farm_yard', 'endgrain')
def shaft(M, node, H, r0, r1, seed, bend=.02, gaff=True, y0=-.3):
    p = Pole(H, r0, r1, seed, bend); ys = np.array([y0, 0, .5, 1.6, 3.0, 4.6, 6.2, 7.4, H]) if D(0) else np.array([y0, H * .33, H * .66, H]) if D(1) else np.array([y0, H]); ys = np.unique(np.minimum(ys, H)); M.add(node, p.skin(ys), p.cap()); return p

@model('power_pole', 'yard')
def power_pole(M):
    """10.4 m above ground (12 m class). Two nodes share one jagged ring at 1.2 m: while both stand it cannot be seen, when pole_upper is turned away each side shows torn fibre."""
    H, yb = 10.4, 1.2; p = Pole(H, .170, RT, 'pp', .035); t = p.angles(); n = len(t) - 1; r = rng('break'); jag = r.normal(0, .055, n) + .13 * np.sin(t[:-1] * 1.0 + .6) + .06 * np.sin(3 * t[:-1]); jag += np.where(r.random(n) < .28, r.uniform(.05, .16, n), 0); jag = np.r_[jag, jag[0]] if D(1) else 0 * t; ring = yb + jag
    rows = lambda a, b, k: ring[:, None] * 0 + np.asarray(a)[..., None] + (np.asarray(b)[..., None] - np.asarray(a)[..., None]) * np.asarray(k)[None]; lo = rows(np.full(n + 1, -.3), ring, [0, .2, .55, 1] if D(0) else [0, .5, 1] if D(1) else [0, 1]); up = rows(ring, np.full(n + 1, H), [0, .07, .18, .32, .48, .64, .80, 1] if D(0) else [0, .3, .65, 1] if D(1) else [0, 1])
    M.node('pole_lower'); M.node('pole_upper', (0, yb, 0)); M.add('pole_lower', p.skin(lo)); M.add('pole_upper', p.skin(up), p.cap())
    with use('wood_broken'):
        for node, s in (('pole_lower', 1), ('pole_upper', -1)):
            ks = [1.0, .84, .62, .36, .0] if D(0) else [1.0, .5, 0]; q = rng('torn', node); Y = [ring]
            for k in ks[1:]: v = ring + s * (q.uniform(-.06, .16, n + 1) + (.10 if k < .7 else 0)) * (1 if D(0) else .5); v[-1] = v[0]; Y.append(v if k > 0 else np.full(n + 1, yb + s * .10))
            P = np.stack([p.at(t, y, max(k, .001)) for y, k in zip(Y, ks)], 1); uv = np.stack([np.stack([t * .17, y * .9], 1) for y in Y], 1); M.add(node, grid(P, uv=uv, angle=28, flip=s < 0))
            if D(1):
                for i in range(9 if D(0) else 3):
                    a = q.uniform(0, 2 * np.pi); k = q.uniform(.45, .80); l = q.uniform(.12, .42) * s; w = q.uniform(.012, .030); b = p.at(a, yb + np.interp(a, t, jag) - s * .06, k); lean = A(np.sin(a), 0, np.cos(a)) * -.05; tip = b + A(0, l, 0) + lean * abs(l) + q.normal(0, .010, 3) * [1, 0, 1]; m = lathe([(w, 0), (w * .8, .5), (w * .22, .93), (0, 1)] if D(0) else [(w, 0), (0, 1)], 4, angle=25, a0=q.uniform(0, 90)).scale(1, abs(l), .45); m = m.uvs(lambda u: u * [1, 1]); M.add(node, m.place(b, tip))
    with use('farm_yard', 'copper'):
        if D(1):
            a = 2.5
            for node, y0, y1 in (('pole_lower', -.05, 1.02), ('pole_upper', 1.45, H - .35)): ys = np.linspace(y0, y1, (2 if node == 'pole_lower' else 7) if D(0) else 2); M.add(node, tube(p.at(np.full(len(ys), a), ys) + A(np.sin(a), 0, np.cos(a)) * .005, .0050, 4, caps=False, lo=3))
    with use('farm_yard', 'galvold', 2.0):
        if D(0): M.add('pole_upper', *[box(.016, .004, .012, 0, tuple(p.at(2.5, y) + A(np.sin(2.5), 0, np.cos(2.5)) * .010)) for y in np.arange(1.7, 9.8, .9)])
    f = lambda y, w, h, a=0.0: _plate_on(p, y, w, h, a)
    with use('farm_yard', 'alu', 3.5): M.add('pole_upper', f(2.05, .085, .165) if D(1) else None)
    M.decal(paint.lettering([('F', .042, '#1c1c1a'), ('14', .042, '#1c1c1a')], .08, .16, 1500), tuple(p.at(0, 2.05) + A(0, 0, .004)), (0, 0, 1), (0, 1, 0), .08, .16, depth=.02, nodes=['pole_upper'], worn=.15)
    with use('farm_yard', 'reflector', 3.0): M.add('pole_upper', f(1.72, .075, .10) if D(1) else None)
    with use('farm_yard', 'alu', 3.0): M.add('pole_upper', f(3.05, .045, .045, .35) if D(0) else None)
    if D(0):
        with use('farm_yard', 'paperold', 2.0): M.add('pole_upper', f(1.62, .15, .20, -.95))
    M.dust = .7
paint.RECIPES['reflector'] = lambda c: paint.plain(c, '#c79a22', s=.62, dust=.25); paint.RECIPES['paperold'] = lambda c: paint.plain(c, '#b9ad93', s=.12, dust=.3, var=.12)
def _plate_on(p, y, w, h, a):
    """Small sheet nailed to the pole, curved with it."""
    r = float(p.radius(a, y)) + .003; t = a + np.linspace(-w / 2 / r, w / 2 / r, 4 if D(0) else 2); P = np.stack([np.stack([p.axis(np.full(len(t), yy))[:, 0] + r * np.sin(t), 0 * t + yy, p.axis(np.full(len(t), yy))[:, 2] + r * np.cos(t)], 1) for yy in (y - h / 2, y + h / 2)], 1); return grid(P, angle=70)

# ---------------------------------------------------------------- shared bits
def insulator(c, h=.13, d=.140, rec='porcelain'):
    """Pin insulator, foot at c. Returns the mesh and the groove point where the wire lies."""
    r = d / 2; pr = [(.022, 0), (r * .82, .012), (r, .030), (r * .96, .042), (r * .66, .052), (r * .84, .066), (r * .80, .078), (r * .50, .086), (r * .46, .098), (r * .60, .108), (r * .58, .122), (r * .30, .132)] if D(0) else [(.02, 0), (r, .03), (r * .6, .055), (r * .82, .07), (r * .5, .09), (r * .58, .115), (r * .3, .132)] if D(1) else [(r, 0.0), (r * .8, .07), (r * .4, .132)]
    pr = [(x, y * h / .13) for x, y in pr]
    with use('farm_yard', rec, 1.5): m = lathe(pr, S(12, 5), cap1=True, angle=36).move(*c)
    return m, np.asarray(c, float) + A(0, h * .75, 0)
def bushing(c, h, core, shed, n=5, tilt=0.0, axis='x', rec='porcelaingrey', segs=10):
    """Porcelain with n thin sheds and a stud on top, foot at c."""
    p = h / n; pr = sum([[(core * 1.1, p * i), (shed * (1 - .05 * i), p * i + p * .20), (shed * (1 - .05 * i) * .97, p * i + p * .30), (core, p * i + p * .52)] for i in range(n)], []) + [(core, h)] if D(0) else [(core * 1.2, 0), (shed * .86, h * .25), (shed * .74, h * .8), (core * .9, h)] if D(1) else [(shed * .8, 0), (core, h)]
    with use('farm_yard', rec, 1.4): m = lathe(pr, S(segs, 5), cap1=True, angle=34)
    with use('farm_yard', 'alu'): m = join([m, cyl(.010, .05, 6, lo=4, cap0=False).move(0, h + .022, 0) if D(1) else None])
    return m.rot(axis, tilt).move(*c)
def pin(x, z, y0, y1):
    with use('farm_yard', 'galvold'): return join([cyl(.011, y1 - y0, 7, c=(x, (y0 + y1) / 2, z), lo=4, cap0=False, cap1=False), cyl(.030, .012, 8, c=(x, y0 + .006, z)) if D(0) else None])
def tie(p, r=.036):
    """Soft tie wire twisted round the conductor on both sides of the groove."""
    if cur.lod: return None
    with use('farm_yard', 'alu'): t = np.linspace(0, 2 * np.pi, 10); return join([tube(np.stack([p[0] + r * np.sin(t), p[1] + 0 * t, p[2] + r * np.cos(t)], 1), .0035, 3, caps=False)] + [tube(np.stack([p[0] + .008 * np.cos(q := np.linspace(0, 5 * np.pi, 11)), p[1] + .008 * np.sin(q), p[2] + s * (r + .13 * q / q[-1])], 1), .003, 3, caps=False) for s in (-1, 1)])
def through_bolt(y, z0, z1, d=.018):
    with use('farm_yard', 'galvold'): return join([box(.058, .058, .006, .001, (0, y, z1 + .003)), bolt(A(0, y, z1 + .006), (0, 0, 1), d, False), box(.058, .058, .006, .001, (0, y, z0 - .003)), bolt(A(0, y, z0 - .006), (0, 0, -1), d, False), cyl(d / 2, z1 - z0 + .06, 6, 'z', c=(0, y, (z0 + z1) / 2 - .01))]) if D(0) else None

@model('pole_crossarm', 'yard')
def crossarm(M):
    """2.4 m arm with flat braces. Origin: pole axis at the arm bolt. wire_a, wire_b, wire_c sit in the insulator grooves, left to right in engine X from low to high."""
    z = RT + .047; h, d = .115, .090
    with use('farm_yard', 'armwood', 1.0): M.add('arm', box(2.40, h, d, .007, (0, 0, z)).swap() if False else beam(A(-1.2, 0, z), A(1.2, 0, z), d, h, .007))
    M.add('arm', through_bolt(0, -RT, z + d / 2))
    with use('farm_yard', 'galvold'):
        for s in (-1, 1): M.add('arm', beam(A(s * .66, -.012, z - d / 2 - .006), A(s * .018, -.60, RT + .006), .006, .036, .001, up=(-s, 1, 0)) if D(1) else beam(A(s * .66, 0, z - d / 2), A(0, -.6, RT), .02, .04, 0, up=(-s, 1, 0)), bolt(A(s * .645, -.025, z + d / 2), (0, 0, 1), .012), tube(np.array([A(s * .645, -.025, z - d / 2 - .01), A(s * .645, -.025, z + d / 2)]), .006, 5, caps=False) if D(0) else None)
        M.add('arm', bolt(A(0, -.585, RT + .012), (0, 0, 1), .016))
    for k, x in zip('cba', (-1.10, .40, 1.10)):                                                                  # file X runs to the left, the engine mirrors it
        ins, g = insulator((x, h / 2 + .125, z)); M.add('arm', ins, pin(x, z, h / 2, h / 2 + .16), tie(g)); M.node('wire_' + k, g)
    M.ground = None; M.dust = .5
paint.RECIPES['armwood'] = lambda c: paint.lumber(c, .85, '#c9b08c', .25)

@model('pole_top_single', 'yard')
def pole_top(M):
    """One phase on a ridge pin above the pole, neutral on a spool below. Origin: pole axis at the pole top. wire_a = phase, wire_n = neutral."""
    with use('farm_yard', 'galvold'):
        M.add('top', plate([(-.024, -.40), (.024, -.40), (.024, .085), (-.024, .085)], .010, .002).move(0, 0, RT + .008) if D(1) else box(.05, .5, .012, 0, (0, -.15, RT + .008)), box(.048, .010, RT + .030, .002, (0, .085, (RT + .03) / 2 - .006)) if D(1) else None, cyl(.012, .17, 7, c=(0, .165, 0), lo=4), *[bolt(A(0, y, RT + .013), (0, 0, 1), .015) for y in (-.34, -.12)])
        yn = -1.35; M.add('top', plate([(-.03, -.085), (.03, -.085), (.03, .085), (-.03, .085)], .006, .001).move(0, yn, RT + .004) if D(0) else None, *[box(.045, .006, .085, .001, (0, yn + s * .048, RT + .045)) for s in (-1, 1)] if D(1) else [], cyl(.008, .13, 6, c=(0, yn, RT + .062)) if D(0) else None)
    ins, g = insulator((0, .215, 0)); M.add('top', ins, tie(g)); M.node('wire_a', g)
    with use('farm_yard', 'porcelaingrey', 1.5): M.add('top', lathe([(.026, -.040), (.038, -.034), (.038, -.018), (.024, 0), (.038, .018), (.038, .034), (.026, .040)] if D(0) else [(.036, -.04), (.026, 0), (.036, .04)], S(12, 5), angle=45, cap0=True, cap1=True).move(0, yn, RT + .062))
    M.node('wire_n', (0, yn, RT + .090)); M.ground = None; M.dust = .5

@model('pole_transformer', 'yard')
def transformer(M):
    """25 kVA can with two high-voltage bushings, three low-voltage studs, arrester and fused cutout on a bracket. Origin: pole axis at the upper hanger bolt; the can hangs in front (+Z).
    fuse turns about X at its hinge: 0 closed, 110 blown and hanging. wire_hv is the tap from the line, wire_lv the start of the service drop."""
    r, zc, y0, y1 = .215, RT + .10 + .215, -.62, .12; n = S(22, 8)
    with use('farm_yard', 'can', 1.2):
        M.add('can', lathe([(r - .02, y0), (r, y0 + .006), (r, y0 + .02), (r, y1), (r + .012, y1), (r + .012, y1 + .035), (r - .01, y1 + .048), (.10, y1 + .085), (0, y1 + .092)] if D(1) else [(r, y0), (r, y1 + .03), (0, y1 + .09)], n, cap0=D(1), angle=32).move(0, 0, zc))
        if D(1): M.add('can', *[box(.13, .10, .11, .006, (0, y, RT + .055), 'zZ') for y in (0, -.46)], box(.030, .055, .03, .003, (0, y1 + .015, zc + r + .018)))
        if D(0): M.add('can', *[box(.006, .52, .035, .001, (q[0], -.28, zc + q[1])).rot('y', 0) for q in []], *[tube(round_path([A(s * (r + .0), y1 - .02, zc), A(s * (r + .055), y1 - .0, zc), A(s * (r + .055), y1 - .10, zc), A(s * r, y1 - .10, zc)], .02, 45), .008, 5) for s in (-1, 1)])
    M.stamp([np.array([A((r + .001) * np.sin(t), y, zc + (r + .001) * np.cos(t)) for t in np.linspace(0, 2 * np.pi, 40)]) for y in (y0 + .03,)], kind='weld', r=.006)
    M.add('can', through_bolt(0, -RT, RT + .008) if D(0) else None, through_bolt(-.46, -RT, RT + .008) if D(0) else None)
    for s in (-1, 1): M.add('can', bushing((s * .085, y1 + .060, zc - .02), .19, .024, .050, 4, -s * 14, 'z'))
    with use('farm_yard', 'porcelaingrey', 1.4):
        if D(1): M.add('can', *[lathe([(.030, 0), (.034, .012), (.022, .03), (.028, .038), (.018, .052)], S(9, 5), cap1=True).rot('x', 90).move(x, -.07, zc).move(0, 0, np.sqrt(r * r - x * x) - .004) for x in (-.09, 0, .09)])
    with use('farm_yard', 'copper'):
        if D(0): M.add('can', *[cyl(.007, .05, 6, 'z', c=(x, -.07, zc + np.sqrt(r * r - x * x) + .07)) for x in (-.09, 0, .09)])
    drop = A(.0, -.36, zc + r + .10)
    with use('farm_yard', 'hose'):
        if D(1): M.add('can', *[tube(smooth_path([A(x, -.07, zc + np.sqrt(r * r - x * x) + .08), A(x * 1.1, -.12, zc + r + .11), A(x * .6, -.24, zc + r + .13), drop + A(x * .15, 0, 0)], 4), .0085, 5, lo=3, caps=False) for x in (-.09, 0, .09)])
    M.node('wire_lv', drop)
    # bracket with arrester and cutout, to the right of the can as seen from the front
    bx = .46; by = .42
    with use('farm_yard', 'galvold'):
        M.add('can', beam(A(0, by, RT + .012), A(bx + .10, by, RT + .12), .012, .045, .001) if D(1) else beam(A(0, by, RT), A(bx + .1, by, RT + .12), .02, .05, 0), box(.10, .16, .012, .002, (0, by, RT + .006)) if D(1) else None)
    with use('farm_yard', 'polymer', 1.3):
        ax = bx - .16; M.add('can', lathe(sum([[(.026, .036 * i), (.048, .036 * i + .012), (.026, .036 * i + .020)] for i in range(6)], []) if D(0) else [(.03, 0), (.045, .1), (.03, .21)], S(10, 5), cap1=True, cap0=True, angle=30).move(ax, by - .20, RT + .12))
    hinge = A(bx + .04, by - .15, RT + .235); topc = A(bx + .04, by + .19, RT + .20)
    with use('farm_yard', 'porcelaingrey', 1.3): cz = RT + .150; M.add('can', lathe(sum([[(.024, .058 * i), (.047, .058 * i + .016), (.024, .058 * i + .030)] for i in range(5)], []) if D(0) else [(.03, 0), (.042, .14), (.03, .29)], S(10, 5), cap0=True, cap1=True, angle=30).move(0, -.145, 0).rot('x', 9).move(bx + .04, by + .01, cz))
    with use('farm_yard', 'galvold'):
        if D(1): M.add('can', box(.030, .012, .10, .002, (hinge[0], hinge[1] - .004, hinge[2] - .045)), box(.030, .012, .085, .002, (topc[0], topc[1] + .008, topc[2] - .030)), box(.028, .05, .006, .001, (topc[0], topc[1] - .012, topc[2] + .016)) if D(0) else None)
    M.node('fuse', hinge)
    with use('farm_yard', 'fusetube', 2.0): M.add('fuse', tube(np.array([hinge + A(0, .02, 0), topc + A(0, -.03, 0)]), .011, 8, lo=4))
    with use('farm_yard', 'copper'): M.add('fuse', cyl(.014, .035, 8, c=tuple(hinge + A(0, .015, 0))) if D(0) else None, box(.024, .030, .024, .003, tuple(topc + A(0, -.022, .002))) if D(1) else None, tube(np.stack([topc[0] + 0 * np.linspace(0, 1, 9), topc[1] - .02 + .018 * np.sin(np.linspace(0, 2 * np.pi, 9)), topc[2] + .034 + .018 * np.cos(np.linspace(0, 2 * np.pi, 9))], 1), .003, 4, caps=False) if D(0) else None)
    with use('farm_yard', 'alu'):
        hv = topc + A(0, .30, -.02); bus = A(.085 + .235 * np.sin(np.radians(14)), y1 + .06 + .235 * np.cos(np.radians(14)), zc - .02)
        if D(1): M.add('can', tube(smooth_path([hinge + A(0, -.005, -.05), hinge + A(-.03, -.08, .02), A(.30, by - .22, RT + .22), bus], 5), .0042, 4, lo=3, caps=False), tube(smooth_path([topc + A(0, .01, -.05), topc + A(-.05, .10, -.04), hv], 4), .0042, 4, lo=3, caps=False), tube(smooth_path([A(ax, by + .02, RT + .12), A(ax + .05, by + .12, RT + .13), topc + A(-.02, .05, -.045)], 4), .0035, 4, lo=3, caps=False))
    M.node('wire_hv', hv)
    M.decal(paint.lettering([('25', .115, '#23262a')], .20, .15, 700), (0, -.30, zc + r), (0, 0, 1), (0, 1, 0), .20, .15, depth=.05, nodes=['can'], worn=.3); M.decal(paint.lettering([('CAUTION', .022, '#f3efe4'), ('HIGH VOLTAGE', .015, '#f3efe4')], .13, .06, 1200, bg='#b3491d'), (.0, -.47, zc + r), (0, 0, 1), (0, 1, 0), .13, .06, depth=.05, nodes=['can'], worn=.2)
    M.source([A((r + .01) * np.sin(a), y1, zc + (r + .01) * np.cos(a)) for a in np.linspace(-2.4, 2.4, 11)], length=.28, width=.014); M.source([[x, -.08, zc + r - .02] for x in (-.09, .0)], kind='oil', length=.4, width=.022, amount=.8); M.ground = None; M.dust = .5
paint.PAINTS['can'] = dict(col='#7e8684', gloss=.42, chalk=.55, wear=.8, chips=.9, rust=.9); paint.RECIPES['can'] = lambda c: paint.enamel(c, **paint.PAINTS['can']); paint.RECIPES['fusetube'] = lambda c: paint.plain(c, '#6b2f24', s=.42, dust=.2)

@model('pole_recloser', 'yard')
def recloser(M):
    """Three-phase recloser: oil tank under a bushing head on a two-bolt frame, control cabinet at working height with its conduit. Origin: pole axis at the frame bolt; the cabinet is 4.6 m lower.
    lever is the yellow handle under the hood: 0 closed, -60 about X locked out. wire_a1..wire_c2 are the six bushing tops (1 = source side, -Z)."""
    zc = RT + .42; w, h, d = .62, .52, .40
    with use('farm_yard', 'galvold'):
        for s in (-1, 1): M.add('tank', beam(A(s * .20, .0, RT - .02), A(s * .20, .0, zc + .16), .008, .060, .001)); M.add('tank', beam(A(s * .20, -.34, RT + .01), A(s * .20, -.02, zc + .10), .006, .040, .001) if D(1) else None)
        M.add('tank', box(.50, .10, .010, .002, (0, .0, RT + .006)), box(.50, .06, .010, .002, (0, -.34, RT + .006)) if D(1) else None, through_bolt(0, -RT, RT + .012), through_bolt(-.34, -RT, RT + .012) if D(0) else None)
    with use('farm_yard', 'can', 1.0):
        M.add('tank', sweep(A((0, -.50, zc), (0, -.485, zc), (0, .03, zc)).reshape(-1, 3), rrect(w, d, .08, step=26), up=(0, 0, 1), scale=[.94, 1, 1], angle=38), sweep(A((0, .03, zc), (0, .05, zc), (0, .13, zc), (0, .16, zc)).reshape(-1, 3), rrect(w + .05, d + .05, .09, step=26), up=(0, 0, 1), scale=[1, 1, 1, .93], angle=38))
        if D(0): M.add('tank', *[box(.03, .055, .03, .004, (sx * (w / 2 + .035), .055, zc + sz * .12)) for sx in (-1, 1) for sz in (-1, 1)])
        M.add('tank', sweep(A((0, -.26, zc + d / 2 - .01), (0, -.26, zc + d / 2 + .10)).reshape(-1, 3), rrect(.26, .20, .03), up=(0, 1, 0), scale=[1, .86]) if D(1) else None)
    names = 'cba'
    for i, x in enumerate((-.20, 0, .20)):
        for j, s in enumerate((-1, 1)):
            c = A(x, .135, zc + s * .10); M.add('tank', bushing(c, .34, .026, .054, 6, s * 24, 'x', segs=9)); top = c + A(0, .385 * np.cos(np.radians(24)), s * .385 * np.sin(np.radians(24)))
            M.node(f'wire_{names[i]}{j + 1}', top)
    M.node('lever', (0, -.37, zc + d / 2 + .045))
    with use('farm_yard', 'yellow', 1.6): M.add('lever', beam(A(0, -.365, zc + d / 2 + .045), A(0, -.50, zc + d / 2 + .10), .022, .008, .002), tube(np.stack([.026 * np.cos(np.linspace(0, 2 * np.pi, 11)), -.525 + .026 * np.sin(np.linspace(0, 2 * np.pi, 11)), 0 * np.linspace(0, 1, 11) + zc + d / 2 + .110], 1), .006, 5, caps=False) if D(0) else box(.05, .05, .01, 0, (0, -.525, zc + d / 2 + .11)))
    yb = -4.6
    with use('farm_yard', 'greyreg', 1.0):
        M.add('tank', box(.42, .56, .24, .010, (0, yb, RT + .14)), box(.45, .018, .28, .003, (0, yb + .287, RT + .145)) if D(1) else None, box(.385, .51, .012, .003, (0, yb - .005, RT + .264)) if D(0) else None)
    with use('farm_yard', 'galvold'):
        if D(1): M.add('tank', tube(round_path([A(.10, -.50, zc - .05), A(.10, -.66, zc - .05), A(.10, -.80, RT + .022), A(.10, yb + .25, RT + .022)], .10, 30), .021, 7, lo=4, caps=False), *([box(.075, .022, .012, .002, (.10, y, RT + .012)) for y in (-1.6, -2.6, -3.6)] if D(0) else []))
        if D(0): M.add('tank', box(.022, .085, .022, .004, (-.15, yb, RT + .276)), *[cyl(.009, .05, 6, c=(.186, yb + q, RT + .268)) for q in (-.19, .19)])
    M.decal(paint.lettering([('RECLOSER', .034, '#23262a'), ('FEEDER 14', .026, '#23262a')], .28, .10, 1100), (0, yb + .15, RT + .27), (0, 0, 1), (0, 1, 0), .28, .10, depth=.03, worn=.2); M.decal(paint.lettering([('CAUTION', .036, '#1b1a18'), ('STARTS WITHOUT WARNING', .017, '#1b1a18')], .24, .09, 1100, bg='#c9a63a'), (0, yb + .01, RT + .27), (0, 0, 1), (0, 1, 0), .24, .09, depth=.03, worn=.25)
    M.source([A(x, .03, zc + d / 2 + .02) for x in np.linspace(-.28, .28, 7)], length=.3, width=.014); M.source([[.2, .14, zc + .18]], kind='oil', length=.5, width=.03); M.ground = None; M.dust = .5

@model('pole_guy', 'yard')
def pole_guy(M):
    """Down guy. Origin: where the anchor rod leaves the ground; +Z is towards the pole. Node strand (pivot at the rod eye) points its local Z at the pole; wire is a child whose mesh is WIRE metres long and may be
    scaled in Z, guard is the yellow sleeve and keeps its size, band is the pole band (pivot on the pole axis). As shipped it fits a pole 4.0 m away with the band at 8.9 m."""
    eye = A(0, .30, .134); to = A(0, 8.9, 4.0 - RT - .06); L = np.linalg.norm(to - eye); el = np.degrees(np.arctan2(to[1] - eye[1], to[2] - eye[2])); d = norm(to - eye)
    with use('farm_yard', 'galvold'):
        M.add('rod', tube(np.array([eye - d * .55, eye - d * .02]), .0095, 7, lo=4, caps=False)); t = np.linspace(0, 2 * np.pi, S(12, 6) + 1)[:-1]; M.add('rod', tube(np.stack([.0 * t + .020 * np.cos(t), .034 * np.sin(t), 0 * t], 1), .0085, 5, closed=True, lo=4).place(eye - d * .02, eye + d) if D(1) else None)
    M.node('strand', eye, None, ('x', -el)); M.node('wire', eye, 'strand'); M.node('guard', eye, 'strand'); z = lambda q: eye + A(0, 0, q)
    with use('farm_yard', 'galv'):
        M.add('wire', tube(np.array([z(.02), z(L)]), .0055, 5, lo=3, caps=False))
        if D(1): M.add('guard', *[tube(np.stack([eye[0] + .009 * np.cos(q := np.linspace(0, 14 * np.pi, 40 if D(0) else 12)) + 0, eye[1] + .009 * np.sin(q), eye[2] + .04 + .62 * q / q[-1]], 1), .0032, 3, caps=False)])
    with use('farm_yard', 'guardyellow', 1.6):
        a = np.radians(np.linspace(-155, 155, S(10, 5))); q = np.stack([.030 * np.sin(a), .030 * np.cos(a)], 1); g0, g1 = z(.30), z(2.42); s = sweep(np.array([g0, g1]), q, csect=False, caps=False, angle=60); M.add('guard', s, sweep(np.array([g0, g1]), q * .93, csect=False, caps=False, angle=60).flip() if D(0) else None)
    M.node('band', (0, 8.9, 4.0), None)
    with use('farm_yard', 'galvold'):
        M.add('band', lathe([(RT + .006, -.022), (RT + .006, .022)], S(16, 7)).move(0, 8.9, 4.0)); M.add('band', box(.030, .044, .06, .003, (0, 8.9, 4.0 - RT - .030)), bolt(A(.015, 8.9, 4.0 - RT - .04), (1, 0, 0), .014))
    with use('farm_yard', 'porcelain', 1.5):
        if D(0): M.add('guard', sphere_(z(L * .0 + .0) * 0 + eye + A(0, 0, 0), .0) if False else None)
    M.dust = 1.2
paint.RECIPES['guardyellow'] = lambda c: paint.plain(c, '#c9a02a', s=.38, dust=.55, var=.10)
def sphere_(c, r): return dome(r, r, 8, 3).move(*c)

@model('service_drop_mast', 'yard')
def service_mast(M):
    """Where the feeder enters a house: meter socket on the wall, conduit, weatherhead, spool for the service drop. Origin: wall face at ground level, +Z out of the wall. mast is conduit from the meter top (pivot, y 1.86) to the
    head and may be scaled in Y; head carries the weatherhead and node wire_a, move it to the mast end (as shipped 4.55 m)."""
    y0, y1, z = 1.86, 4.55, .085
    with use('farm_yard', 'greyreg', 1.3): M.add('meter', box(.20, .42, .105, .008, (0, 1.64, .055), 'z')); M.add('meter', cyl(.098, .03, 18, 'z', .004, c=(0, 1.72, .118), lo=7))
    with use('farm_yard', 'alu', 1.5):
        if D(0): M.add('meter', lathe([(.094, 0), (.097, .012), (.090, .018)], 18).rot('x', 90).move(0, 1.72, .130))
    with use('farm_yard', 'meterface', 2.0): M.add('meter', cyl(.070, .05, 14, 'z', c=(0, 1.72, .150), lo=6))
    M.decal(paint.lettering([('4 1 7 0 9', .017, '#1d1d1b'), ('kWh', .010, '#1d1d1b')], .10, .055, 1800, font='mono', bg='#d9d6c8'), (0, 1.735, .176), (0, 0, 1), (0, 1, 0), .092, .046, depth=.01, worn=0)
    with use('farm_glass'): M.add('glass', lathe([(.086, 0), (.086, .045), (.078, .062), (0, .066)] if D(0) else [(.086, 0), (.08, .06), (0, .066)], S(18, 7), angle=50).rot('x', 90).move(0, 1.72, .133))
    with use('farm_yard', 'galvold'):
        M.add('meter', tube(np.array([A(0, 1.44, .06), A(0, -.05, .06)]), .0135, 7, lo=4, caps=False), box(.07, .016, .02, .002, (0, .75, .012)) if D(0) else None)
        M.node('mast', (0, y0, z)); M.add('mast', tube(np.array([A(0, y0 - .01, z), A(0, y1, z)]), .0305, 10, lo=5, caps=False)); M.add('meter', cyl(.038, .05, 10, c=(0, y0 + .01, z), lo=5))
        if D(0): M.add('mast', *[box(.13, .026, .055, .002, (0, y, z - .035)) for y in (2.35, 3.0)])
    M.node('head', (0, y1, z)); M.node('wire_a', (0, y1 - .42, z + .112), 'head')
    with use('farm_yard', 'alu', 1.4): M.add('head', lathe([(.038, -.05), (.040, .03), (.058, .045), (.060, .075), (.045, .115), (0, .135)] if D(0) else [(.036, -.05), (.058, .06), (0, .13)], S(12, 6), angle=50).move(0, y1, z), box(.075, .055, .07, .010, (0, y1 + .055, z + .055)) if D(1) else None)
    with use('farm_yard', 'galvold'): M.add('head', cyl(.036, .05, 10, c=(0, y1 - .42, z), lo=5) if D(1) else None, *([box(.038, .005, .075, .001, (0, y1 - .42 + s * .042, z + .070)) for s in (-1, 1)] if D(1) else []), cyl(.006, .11, 6, c=(0, y1 - .42, z + .085)) if D(0) else None)
    with use('farm_yard', 'porcelaingrey', 1.4): M.add('head', lathe([(.022, -.036), (.034, -.030), (.034, -.014), (.022, 0), (.034, .014), (.034, .030), (.022, .036)] if D(0) else [(.032, -.035), (.024, 0), (.032, .035)], S(10, 5), cap0=True, cap1=True, angle=45).move(0, y1 - .42, z + .085))
    with use('farm_yard', 'hose'):
        if D(1): M.add('head', *[tube(smooth_path([A(x, y1 + .045, z + .085), A(x * 1.5, y1 + .015, z + .15), A(x * 1.8, y1 - .16, z + .20), A(x * .8, y1 - .33, z + .155), A(0, y1 - .42, z + .118)], 4), .006, 5, lo=3, caps=False) for x in (-.022, 0, .022)])
    M.source([[x, 1.85, .11] for x in (-.08, .07)], length=.25, width=.01); M.dust = .7
paint.RECIPES['meterface'] = lambda c: paint.plain(c, '#b9b6a8', s=.3, dust=.0)
