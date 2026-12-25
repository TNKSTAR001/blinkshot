"""Wheels: seventeen-inch steel disc wheels with a small bright cap, and an all-terrain tyre with modelled tread blocks (PLAINSMAN A/T, invented)."""
from kit import *
from surf_harrow import *
from front_harrow import mark

TY, WH = 'veh_tyre', 'veh_wheel'
RT, HW = 0.400, 0.1325
# sidewall from tread edge to bead, (axial offset from centre, radius)
SIDEWALL = [(0.1190, 0.3890), (0.1275, 0.3765), (0.1318, 0.3560), (0.1325, 0.3340), (0.1300, 0.3060), (0.1240, 0.2790), (0.1165, 0.2560), (0.1080, 0.2380), (0.1010, 0.2300)]
def tread_r(w): return RT - 0.0062 * (np.abs(w) / 0.118) ** 2.2

def tyre(pitches=25, seg=50, blocks=True, seg_in=25):
    parts = []; sw = np.array(SIDEWALL)
    def wall(sign, n, prof):
        t = np.linspace(0, 2 * np.pi, n + 1); P = np.stack([np.stack([np.full(n + 1, sign * a), r * np.cos(t), r * np.sin(t)], 1) for a, r in prof], 1); L = (prof[:, 1] - 0.2300) / (0.3890 - 0.2300) * 0.55; u = t / np.pi * (1 if sign > 0 else -1)
        m = grid(P, uv=np.stack(np.meshgrid(u, L, indexing='ij'), -1), mat=TY, angle=180); return m if np.einsum('ij,ij->i', m.fnorm(), m.cent() * [1, 0, 0]).sum() > 0 else m.flip()
    parts.append(wall(1, seg, sw)); parts.append(wall(-1, seg_in, sw[[0, 2, 4, 6, 8]]))
    # carcass under the blocks
    gd = 0.0105 if blocks else 0.0; ws = np.linspace(-0.119, 0.119, 5); t = np.linspace(0, 2 * np.pi, seg + 1); r = tread_r(ws) - gd; r[[0, -1]] = 0.3890; P = np.stack([np.stack([np.full(seg + 1, w), q * np.cos(t), q * np.sin(t)], 1) for w, q in zip(ws, r)], 1)
    uv = np.stack(np.meshgrid(t * RT / 0.36, 0.58 + (ws + 0.119) / 0.238 * 0.40, indexing='ij'), -1); m = grid(P, uv=uv, mat=TY, angle=180); parts.append(m if np.einsum('ij,ij->i', m.fnorm(), m.cent() * [0, 1, 1]).sum() > 0 else m.flip())
    if blocks:
        p = 2 * np.pi * RT / pitches; g = 0.0105; B = []           # polygons in (s along the roll, w across), one pitch
        def C(*q): return np.array(q)
        # staggered centre: two interlocking rows and a zig-zag middle rib
        B.append(C((0.06 * p, -0.0145), (0.52 * p, -0.0165), (0.62 * p, -0.0060), (0.94 * p, -0.0045), (0.86 * p, 0.0145), (0.40 * p, 0.0165), (0.30 * p, 0.0060), (-0.02 * p, 0.0045)))
        for s in (1, -1):
            q = C((0.00, 0.0255), (0.60, 0.0225), (0.82, 0.0310), (0.86, 0.0600), (0.36, 0.0660), (0.12, 0.0560)); q = q * [p, s]; q[:, 0] += (0.0 if s > 0 else 0.5) * p; B.append(q if s > 0 else q[::-1])
        out = []
        for q in B: out.append((q, False, 0))
        for s in (1, -1):
            for k, (a, b, reach) in enumerate(((0.02, 0.46, 0.0), (0.53, 0.94, 1.0))):
                q = C((a - .05, 0.0745), (b - .03, 0.0705), (b + .02, 0.1180), (a, 0.1180)) * [p, s]; q[:, 0] += (0.0 if s > 0 else 0.25) * p; out.append((q if s > 0 else q[::-1], True, reach))
        V, F, N, U = [], [], [], []; nv = 0
        def put(pts, nn, uv, f):
            nonlocal nv
            V.append(pts); N.append(nn); U.append(uv); F.append(np.asarray(f) + nv); nv += len(pts)
        def pos(q, dr): a = q[:, 0] / RT; r = tread_r(q[:, 1]) - dr; return np.stack([q[:, 1], r * np.cos(a), r * np.sin(a)], 1)
        def tuv(q): return np.stack([q[:, 0] / 0.36, 0.58 + (q[:, 1] + 0.119) / 0.238 * 0.40], 1)
        for q, shoulder, reach in out:
            n = len(q); a = q[:, 0] / RT; up = np.stack([0 * a, np.cos(a), np.sin(a)], 1); c = q.mean(0); top = c + (q - c) * 0.965; ar = area2(q); f = [(0, i, i + 1) for i in range(1, n - 1)]; put(pos(top, 0), up, tuv(top), f if ar > 0 else [x[::-1] for x in f]); bot = c + (q - c) * 1.05; T, Bm = pos(top, 0), pos(bot, g)
            for i in range(n):
                j = (i + 1) % n
                if shoulder and abs(q[i, 1]) > .117 and abs(q[j, 1]) > .117: continue
                quad = np.array([T[i], Bm[i], Bm[j], T[j]]); nn = norm(np.cross(quad[1] - quad[0], quad[2] - quad[0])); s = 1 if ar > 0 else -1; put(quad, np.tile(nn * s, (4, 1)), tuv(np.array([top[i], bot[i], bot[j], top[j]])), [(0, 1, 2), (0, 2, 3)] if s > 0 else [(0, 2, 1), (0, 3, 2)])
            if shoulder:                                               # the lug turns down the sidewall as a side biter
                e = [i for i in range(n) if abs(q[i, 1]) > .117]; i, j = (e[0], e[1]) if (e[1] - e[0]) == 1 else (e[1], e[0]); sg = np.sign(q[i, 1]); r1 = 0.3640 if reach else 0.3730; a0, a1 = top[i, 0] / RT, top[j, 0] / RT; x1 = sg * (0.1346 if reach else 0.1330)
                lo = np.array([[x1, r1 * np.cos(b), r1 * np.sin(b)] for b in (a0, a1)]); lo2 = np.array([[sg * .1295, (r1 - .003) * np.cos(b), (r1 - .003) * np.sin(b)] for b in (a0, a1)]); quad = np.array([T[i], lo[0], lo[1], T[j]]); nn = norm(np.cross(quad[1] - quad[0], quad[2] - quad[0])); s = 1 if nn[0] * sg > 0 else -1; put(quad, np.tile(nn * s, (4, 1)), tuv(np.array([top[i], top[i] + [0, sg * .02], top[j] + [0, sg * .02], top[j]])), [(0, 1, 2), (0, 2, 3)] if s > 0 else [(0, 2, 1), (0, 3, 2)])
                for (tt, l1, l2, bb) in ((T[i], lo[0], lo2[0], Bm[i]), (T[j], lo[1], lo2[1], Bm[j])): base = bb.copy(); tri = np.array([tt, l1, l2, base]); nn = norm(np.cross(l1 - tt, l2 - tt)); ctr = .5 * (T[i] + T[j]); s = 1 if nn @ (tt - ctr) > 0 else -1; put(tri, np.tile(nn * s, (4, 1)), np.tile(tuv(top[i:i + 1]), (4, 1)), [(0, 1, 2), (0, 2, 3)] if s > 0 else [(0, 2, 1), (0, 3, 2)])
        one = Mesh(np.concatenate(V), np.concatenate(F), np.concatenate(N), np.concatenate(U), TY)
        parts += [one.rot('x', 360 / pitches * i) for i in range(pitches)]
    return join(parts)

def disc_h(r):
    """Axial height of the pressed steel centre (outward positive) against radius."""
    return np.interp(r, *spl)
_c = spline(np.array([(0.0, .0440), (.060, .0440), (.083, .0450), (.100, .0490), (.122, .0610), (.146, .0715), (.165, .0730), (.182, .0660), (.196, .0480), (.203, .0360)]), 12); spl = (_c[:, 0], _c[:, 1])
RIM = [(0.0360, .2025), (0.0560, .2030), (0.0720, .2065), (0.0820, .2140), (0.0905, .2205), (0.0985, .2225), (0.1035, .2255), (0.1045, .2310), (0.1015, .2348), (0.0960, .2340), (0.0945, .2300)]
def rim(seg=40, slots=8, detail=True, caps=True):
    parts = [lathe([(r, x) for x, r in RIM], seg, WH, 40, 'y').rot('z', -90)]; m = parts[0]; c = m.cent(); parts[0] = m
    H = Height(lambda uv: np.stack([disc_h(np.hypot(uv[:, 0], uv[:, 1])), uv[:, 1], -uv[:, 0]], 1), 1); H2 = H(P2((.1, 0)))[1]; H = Height(H.fn, 1 if H2[0, 0] > 0 else -1)
    if detail:
        holes = []
        for i in range(slots):
            a = 2 * np.pi * i / slots; r0, r1, w0, w1 = .134, .178, .0195, .0290; q = rounded([(r0, -w0, .010), (r1, -w1, .012), (r1 + .004, 0, .05), (r1, w1, .012), (r0, w0, .010)], step=45); cs, sn = np.cos(a), np.sin(a); holes.append(q @ np.array([[cs, sn], [-sn, cs]]))
        parts.append(panel(H, circle(.2028, seg), holes, [np.vstack([circle(r, k), circle(r, k)[:1]]) for r, k in ((.070, 14), (.100, 20), (.126, 24), (.1905, 40))], .03, .03, .0022, 0, WH, gap=0, hole_depth=.006, chart=False, edge=.035, resamp=True))
    else: parts.append(lathe([(r, disc_h(np.array([r]))[0]) for r in (.203, .182, .165, .146, .110, .06, .0001)], seg, WH, 60).rot('z', -90))
    # barrel behind the disc
    b = lathe([(.2345, -.1000), (.2250, -.0960), (.2150, -.0850), (.2060, -.0500), (.2050, .0360)], seg // 2, WH, 60).rot('z', -90); parts.append(b.flip())
    if caps:
        for i in range(6): a = 2 * np.pi * (i + .5) / 6; o = (0.0450, .0698 * np.cos(a), .0698 * np.sin(a)); parts.append(lathe([(.0106, 0), (.0106, .0125), (.0082, .0185), (.0030, .0205)], 6, 'veh_chrome', 30, 'y', cap1=True).rot('z', -90).move(o[0] + .002, o[1], o[2]))
        parts.append(lathe([(.0530, .0440), (.0530, .0760), (.0505, .0860), (.0430, .0905), (.0400, .0890), (.0005, .0900)], 22, 'veh_chrome', 45).rot('z', -90)); parts.append(mark(.0012, .78, 'veh_enamel').rot('y', 90).move(.0898, 0, 0))
        parts.append(tube([(.074, .1935, 0), (.090, .1880, 0), (.103, .1860, 0)], [.0048, .0042, .0036], 7, 'veh_rubber', up=(0, 0, 1)))
    return join(parts)
def wheel(lod=0):
    if lod == 0: return join([tyre(), rim()])
    if lod == 1: return join([tyre(28, 28, False, 14), rim(24, detail=False, caps=False), lathe([(.0530, .0440), (.0530, .0800), (.0430, .0905), (.0005, .0900)], 12, 'veh_chrome', 45).rot('z', -90)])
    return tyre_simple(16)
def tyre_simple(seg):
    pr = [(0.0800, .2000), (0.1010, .2300), (0.1320, .3400), (0.1150, .3920), (-0.1150, .3920), (-0.1320, .3400), (-0.1010, .2300)]; t = np.linspace(0, 2 * np.pi, seg + 1); P = np.stack([np.stack([np.full(seg + 1, a), r * np.cos(t), r * np.sin(t)], 1) for a, r in pr], 1); L = np.array([0, 0, .4, .55, .95, .4, 0]); m = grid(P, uv=np.stack(np.meshgrid(t / np.pi, L, indexing='ij'), -1), mat=TY, angle=50); m = m if np.einsum('ij,ij->i', m.fnorm(), m.cent() * [0, 1, 1]).sum() > 0 else m.flip(); d = lathe([(.215, .080), (.165, .070), (.10, .05), (.0001, .06)], seg, WH, 60).rot('z', -90); return join([m, d])
def wheels(s, spare=True):
    w = wheel(0); pos = {'wheel_fl': (TRACK, R_TYRE, AX_F), 'wheel_fr': (-TRACK, R_TYRE, AX_F), 'wheel_rl': (TRACK, R_TYRE, AX_R), 'wheel_rr': (-TRACK, R_TYRE, AX_R)}
    for k, p in pos.items(): s.add(k, (w if p[0] > 0 else w.rot('y', 180)).rot('x', {'wheel_fl': 11, 'wheel_fr': 40, 'wheel_rl': 73, 'wheel_rr': 25}[k]).move(*p), p, extras={'part': 'Wheel' + k[-2:].upper()})
if __name__ == '__main__':
    print('tyre', tyre().tris, 'rim', rim().tris, 'lod1', wheel(1).tris, 'lod2', wheel(2).tris, 'bounds', wheel(0).bounds())
