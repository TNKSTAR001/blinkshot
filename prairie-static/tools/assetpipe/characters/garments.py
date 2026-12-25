"""Cut of the clothes: where each grid starts around the body, how much ease it has, where it is held."""
import numpy as np
import native
import quick
import rig
from person import NB, Person
from sheet import *
from xform import *


def _lerp_rows(a, b, n): t = np.linspace(0, 1, n + 1)[:, None, None]; return a[None] * (1 - t) + b[None] * t


def trousers(P, K=4, waist=.985, ease=.016, thigh=.02, knee=.215, hem=.215, rise=0.0, length=1.03, Nw=40, C=6, Rh=9, Rl=28, stack=1.035):
    """waist: height of the band as a share of the hip-bone line; knee / hem: half widths laid flat, metres"""
    F = Form(P); s = Sheet(); s.K = K; v = F.v; J = P.off  # rest-pose joints
    hipL = P.at_joint('LeftUpperLeg'); kn, an = P.at_joint('LeftLowerLeg'), P.at_joint('LeftFoot'); y_w = hipL[1] + .115 + rise
    # crotch: straight up between the thighs
    zz = np.linspace(-.04, .08, 25) + hipL[2]; t, u = F.all.cast(np.stack([0 * zz, 0 * zz + .55, zz], 1), (0, 1, 0), .8); yc = np.where(t >= 0, .55 + u[:, 2], 9).min(); y_c = yc - .022
    H = s.new((Rh * K + 1) * Nw * K).reshape(Rh * K + 1, Nw * K); H = np.concatenate([H, H[:, :1]], 1); cr = s.new(C * K - 1); X = np.zeros((s.n, 3)); up = np.array([0, 1.0, 0]); fw = np.array([0, 0, 1.0]); half = Nw * K // 2
    c0 = np.array([0, y_w, hipL[2]]); rings = []; hipmax = None
    for r in range(Rh * K + 1):
        y = y_w + (y_c + .012 - y_w) * r / (Rh * K); c = np.array([0, y, hipL[2] + .005]); rr, d = F.ring(F.trunk, c, up, fw); q, L = outline(rr + ease * smooth(-.1, .5, r / (Rh * K)) + .004, None, Nw * K); X[H[r, :-1]] = (c + q[:, :1] * fw + q[:, 1:] * np.cross(up, fw))[:-1]
    # the trunk ring at crotch level is one loop around both thighs; the crotch line joins its front and back middle
    a, b = X[H[-1, 0]], X[H[-1, half]]; w = np.linspace(0, 1, C * K + 1)[1:-1, None]; mid = np.array([0, y_c, (a[2] + b[2]) / 2]); X[cr] = (1 - w) ** 2 * a + 2 * w * (1 - w) * (mid * 2 - (a + b) / 2) + w * w * b; s.patch['hips'] = H
    for side, sg in ((0, 1), (1, -1)):
        top = np.r_[H[-1, :half + 1], cr[::-1], H[-1, 0]] if side == 0 else np.r_[H[-1, half:], cr, H[-1, half]]; n = len(top) - 1; L = s.new(Rl * K * n).reshape(Rl * K, n); L = np.concatenate([top[None], np.concatenate([L, L[:, :1]], 1)]); X = np.concatenate([X, np.zeros((s.n - len(X), 3))]); s.patch['leg' + 'LR'[side]] = L
        m = np.array([sg, 1, 1.0]); h, k_, a_ = hipL * m, kn * m, an * m; hemy = .045 / 1.0; lenA = np.linalg.norm(k_ - h) + np.linalg.norm(a_ - k_)
        for r in range(1, Rl * K + 1):
            t = r / (Rl * K); y = y_c + (hemy - y_c) * t; c = h + (k_ - h) * (h[1] - y) / (h[1] - k_[1]) if y > k_[1] else k_ + (a_ - k_) * min(1.35, (k_[1] - y) / (k_[1] - a_[1])); c = np.array([c[0], y, c[2]]); yb = max(y, an[1] + .035); cb = c if yb == y else np.array([k_[0] + (a_[0] - k_[0]) * (k_[1] - yb) / (k_[1] - a_[1]), yb, k_[2] + (a_[2] - k_[2]) * (k_[1] - yb) / (k_[1] - a_[1])]); rr, d = F.ring(F.leg[side], cb, up, fw); hw = np.interp(y, [an[1] - .05, an[1] + .05, kn[1], y_c - .05, y_c], [hem, hem, knee, 0, 0]); rt = hw * 2 / (2 * np.pi)
            rr = np.maximum(rr + ease * (1 - smooth(.1, .5, t) * .5), rt); q, _ = outline(rr, None, n); pts = c + q[:, :1] * fw + q[:, 1:] * np.cross(up, fw)
            # start column: left leg ring begins at its front middle seam, which lies toward the crotch
            pts = pts[:-1]; shift = 0; ta = top[:-1]; ang = np.arctan2(pts[:, 0] - c[0], pts[:, 2] - c[2]); want = np.arctan2(X[top[0], 0] - c[0], X[top[0], 2] - c[2]) if False else (-np.pi * C / (Nw + 2 * C) if side == 0 else np.pi - np.pi * C / (Nw + 2 * C) * 1.0)
            j = np.argmin(np.abs((ang - want + np.pi) % (2 * np.pi) - np.pi)); X[L[r, :-1]] = np.roll(pts, -j, 0)
    return s, X, dict(y_waist=y_w, y_crotch=y_c, form=F)


def _radial(r, hull=True, least=0.0, also=None, m=720):
    """radius table over a full turn -> convexified table with m entries"""
    th = np.arange(len(r)) * 2 * np.pi / len(r); r = np.maximum(r, least); f = np.arange(m) * 2 * np.pi / m
    if not hull: return np.interp(f, th, r, period=2 * np.pi)
    P = np.stack([r * np.cos(th), r * np.sin(th)], 1)
    if also is not None: g = np.arange(len(also)) * 2 * np.pi / len(also); P = np.concatenate([P, np.stack([also * np.cos(g), also * np.sin(g)], 1)])
    h = ConvexHull(P); D = np.stack([np.cos(f), np.sin(f)], 1); k = D @ h.equations[:, :2].T; return np.where(k > 1e-6, -h.equations[:, 2] / np.maximum(k, 1e-6), 1e9).min(1)


def _even(tab, n):
    """angles of n+1 points evenly spaced along the outline, from angle 0 round to 2 pi"""
    m = len(tab); f = np.arange(m + 1) * 2 * np.pi / m; r = np.r_[tab, tab[0]]; P = np.stack([r * np.cos(f), r * np.sin(f)], 1); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; return np.interp(np.linspace(0, L[-1], n + 1), L, f), L[-1]


def _at(tab, a): m = len(tab); return np.interp(np.asarray(a) % (2 * np.pi), np.arange(m) * 2 * np.pi / m, tab, period=2 * np.pi)


def top(P, K=4, hem=-.02, ease=.014, box=.7, neck=(-.035, .02), neck_gap=.006, sleeve=1.0, cuff=.25, bicep=.0, opened=None, flare=0.0, Nh=10, Nb=20, Ns=14, G=4, J=10, Rt=18, Rs=22, sleeves=True):
    """shirt, jacket or coat body with raglan-topology grid. hem: height of the hem relative to the hip joints; neck: front and back height of the neck line
    relative to the neck joint; sleeve: cuff position, 1 = wrist; cuff: circumference; opened: gap between the front edges at the hem"""
    F = Form(P); s = Sheet(); s.K = K; up, fw = np.array([0, 1.0, 0]), np.array([0, 0, 1.0]); N = 2 * Nh + 2 * Ns + Nb; Sh, El, Wr = (P.at_joint('Left' + n) for n in ('UpperArm', 'LowerArm', 'Hand')); nk = P.at_joint('Neck'); hip = P.at_joint('LeftUpperLeg'); mx = np.array([-1.0, 1, 1])
    # arm pit: the highest place a vertical line beside the trunk reaches
    xs = np.linspace(Sh[0] - .06, Sh[0] + .05, 45); best = None
    for zo in np.linspace(-.03, .03, 5):
        t, u = F.all.cast(np.stack([xs, 0 * xs + Sh[1] - .45, 0 * xs + Sh[2] + zo], 1), up, .5); y = np.where(t >= 0, Sh[1] - .45 + u[:, 2], 0); i = np.argmax(np.where(y < Sh[1] + .01, y, 0)); best = (y[i], xs[i], Sh[2] + zo) if best is None or y[i] > best[0] else best
    pit = np.array([best[1], best[0], best[2]]); y_s = pit[1] + .005

    def depth(x, y, front): o = np.array([[x, y, .6 if front else -.6]]); t, u = F.all.cast(o, (0, 0, -1.0 if front else 1.0), 1.2); assert t[0] >= 0, 'no body at the arm pit'; return .6 - u[0, 2] if front else -.6 + u[0, 2]
    A, B = np.array([pit[0] - .012, y_s + .012, depth(pit[0] - .02, y_s + .012, True) + ease]), np.array([pit[0] - .008, y_s + .012, depth(pit[0] - .02, y_s + .012, False) - ease])
    X = [];
    closed = opened is None
    # trunk rings by height
    c_t = np.array([0, 0, (depth(0, y_s, True) + depth(0, y_s, False)) / 2]); y_h = hip[1] + hem; ys = np.linspace(y_s + .03, min(y_h - .02, y_s - .1), 34); tabs = []
    chest = None
    for y in ys:
        r, _ = F.ring(F.trunk, np.array([0, y, c_t[2]]), up, fw); r = _radial(r) + ease
        if chest is None: chest = r
        tabs.append(_radial(np.maximum(r, (chest + flare * (ys[0] - y)) * box)))
    tabs = np.array(tabs); Nt = (2 * Nh + Nb + 2 * G) * K; ev = np.array([_even(t, Nt)[0] for t in tabs])

    def trunk_pt(c, y):
        """c: column 0..Nt (array), y: heights"""
        c = np.asarray(c); y = np.asarray(y, float); f = np.clip((ys[0] - y) / (ys[0] - ys[-1]) * (len(ys) - 1), 0, len(ys) - 1.001); i = f.astype(int); f = f - i; a = ev[i, c] * (1 - f) + ev[i + 1, c] * f; a = a if closed else np.pi + (a - np.pi) * (1 - np.interp(y, [y_h, y_s], [opened[2], opened[1]]) / (2 * np.pi * tabs.mean())); r = np.array([_at(tabs[k], q) * (1 - w) + _at(tabs[k + 1], q) * w for k, q, w in zip(i, a, f)]); return np.stack([r * np.sin(a), y, c_t[2] + r * np.cos(a)], 1)
    # neck line
    cn = nk + np.array([0, (neck[0] + neck[1]) / 2, .012]); half = .062; ax = norm(np.array([0, 1.0, (neck[1] - neck[0]) / (2 * half)])); r, _ = F.ring(F.trunk, cn, ax, fw); tb = _radial(r) + neck_gap; af = norm(fw - ax * (fw @ ax)); bf = np.cross(ax, af); ang, _ = _even(tb, 1000); fr = np.interp(np.arange(N * K + 1), np.array([0, Nh, Nh + Ns, Nh + Ns + Nb, N - Nh, N]) * K, [0, .185, .32, .68, .815, 1.0]); a = np.interp(fr, np.linspace(0, 1, 1001), ang); a = a if closed else np.pi + (a - np.pi) * (1 - opened[0] / (2 * np.pi * tb.mean())); rr = _at(tb, a)[:, None]; neckline = cn + rr * (np.cos(a)[:, None] * af + np.sin(a)[:, None] * bf)
    # split ring
    a1, a2 = Nh * K, (Nh + Ns) * K; ring = np.zeros((N * K + 1, 3)); cf = trunk_pt(np.arange(0, a1 + 1), np.linspace(y_s, A[1], a1 + 1)); w = np.linspace(0, 1, a1 + 1)[:, None] ** 3; cf = cf + (A - cf[-1]) * w; ring[:a1 + 1] = cf
    ad = norm(El - Sh); mAB = (A + B) / 2; pn = norm(ad - norm(B - A) * (ad @ norm(B - A))); lat = norm(np.cross(pn, B - A)); lat = lat * np.sign(lat @ np.array([1.0, .8, 0])); c0 = mAB + lat * .02; th = np.linspace(0, np.pi, a2 - a1 + 1); dA = norm(A - c0); da = np.arctan2((A - c0) @ lat, (A - c0) @ fw), np.arctan2((B - c0) @ lat, (B - c0) @ fw); th = np.linspace(da[0], da[1] if da[1] > 0 else da[1] + 2 * np.pi, a2 - a1 + 1); d = np.cos(th)[:, None] * norm(fw - pn * (fw @ pn)) + np.sin(th)[:, None] * lat; t, u = F.all.cast(c0 + d * .35, -d, .35); rad = np.where(t >= 0, .35 - u[:, 2], .06) + ease; arc = c0 + d * rad[:, None]; e = np.linspace(0, 1, a2 - a1 + 1)[:, None]; arc = arc + (A - arc[0]) * (1 - e) ** 4 + (B - arc[-1]) * e ** 4; ring[a1:a2 + 1] = arc
    hb = Nb * K // 2; cb = trunk_pt(Nt // 2 - np.arange(hb, -1, -1), np.linspace(B[1], y_s + .01, hb + 1)); w = np.linspace(1, 0, hb + 1)[:, None] ** 3; cb = cb + (B - cb[0]) * w; ring[a2:a2 + hb + 1] = cb; ring[a2 + hb:] = ring[:a2 + hb + 1][::-1] * mx
    Y = s.new((J * K + 1) * (N * K + (0 if closed else 1))).reshape(J * K + 1, -1); Y = np.concatenate([Y, Y[:, :1]], 1) if closed else Y; t = np.linspace(0, 1, J * K + 1)[:, None, None]; pts = neckline[None] * (1 - t) + ring[None] * t; X = np.zeros((s.n, 3)); X[Y] = pts; s.patch['yoke'] = Y
    gl, gr = s.new(G * K - 1), s.new(G * K - 1); w = np.linspace(0, 1, G * K + 1)[1:-1, None]; m = pit - np.array([-.004, .034, 0]); q = (1 - w) ** 2 * A + 2 * w * (1 - w) * (2 * m - (A + B) / 2) + w * w * B; X = np.concatenate([X, q, q[::-1] * mx]); b1, b2 = (Nh + Ns + Nb) * K, (N - Nh) * K
    row0 = np.r_[Y[-1, :a1 + 1], gl, Y[-1, a2:b1 + 1], gr, Y[-1, b2:]]; T = s.new(Rt * K * (Nt + (0 if closed else 1))).reshape(Rt * K, -1); T = np.concatenate([T, T[:, :1]], 1) if closed else T; T = np.concatenate([row0[None], T]); X = np.concatenate([X, np.zeros((s.n - len(X), 3))]); top0 = X[row0].copy(); base0 = trunk_pt(np.arange(Nt + 1), top0[:, 1]); s.patch['trunk'] = T
    for r in range(1, Rt * K + 1):
        f = r / (Rt * K); y = top0[:, 1] + (y_h - top0[:, 1]) * f; p = trunk_pt(np.arange(Nt + 1), y); p = p + (top0 - base0) * (1 - smooth(0, .22, f)) ** 1.5; X[T[r]] = p
    if sleeves:
        for side in (0, 1):
            m = np.array([1.0, 1, 1]) if side == 0 else mx; row0 = np.r_[Y[-1, a1:a2 + 1], gl[::-1], Y[-1, a1]] if side == 0 else np.r_[Y[-1, b1:b2 + 1], gr[::-1], Y[-1, b1]]; n = len(row0) - 1; S = s.new(Rs * K * n).reshape(Rs * K, n); S = np.concatenate([row0[None], np.concatenate([S, S[:, :1]], 1)]); X = np.concatenate([X, np.zeros((s.n - len(X), 3))]); s.patch['sleeve' + 'LR'[side]] = S
            p0 = X[row0[:-1]] * m; L1, L2 = np.linalg.norm(El - Sh), np.linalg.norm(Wr - El); s0 = np.mean((p0 - Sh) @ ad); s1 = (L1 + L2) * sleeve
            ref = norm(fw - ad * (fw @ ad)); sd = np.cross(ad, ref); a0 = np.unwrap(np.arctan2((p0 - Sh) @ sd, (p0 - Sh) @ ref)); dirn = np.sign(a0[-1] - a0[0]); ax0 = (p0 - Sh) @ ad
            for r in range(1, Rs * K + 1):
                f = r / (Rs * K); q = s0 + (s1 - s0) * f; bl = smooth(-.05, .05, q - L1); c = Sh + ad * q if q < L1 else El + norm(Wr - El) * (q - L1); axd = norm(ad * (1 - bl) + norm(Wr - El) * bl); rf = norm(fw - axd * (fw @ axd)); sdd = np.cross(axd, rf); rb, _ = F.ring(F.arm[0], c if q < L1 + L2 - .015 else El + (Wr - El) * (1 - .015 / L2), axd, rf); lim = max(cuff / (2 * np.pi), 0); want = bicep / (2 * np.pi) * (1 - f) + lim * f; tb = _radial(np.maximum(rb + ease * (1 - .45 * f), want)); ea, _ = _even(tb, n); st = a0[0]; k0 = np.searchsorted(ea, st % (2 * np.pi)); aa_ = np.interp(np.arange(n) * dirn + np.interp(st % (2 * np.pi), ea, np.arange(n + 1)), np.arange(-2 * n, 3 * n + 1), np.concatenate([ea[:-1] + 2 * np.pi * j for j in range(-2, 3)] + [[ea[-1] + 4 * np.pi]])); aa_ = aa_ + (a0[0] - aa_[0]); w = smooth(0, .30, f); an = a0 * (1 - w) + aa_ * w; rad = _at(tb, an); pr = c + rad[:, None] * (np.cos(an)[:, None] * rf + np.sin(an)[:, None] * sdd); sh0 = p0 - (Sh + ad * ax0.mean() + _at(tb, a0)[:, None] * (np.cos(a0)[:, None] * ref + np.sin(a0)[:, None] * sd)); X[S[r, :-1]] = (pr + sh0 * (1 - smooth(0, .30, f)) ** 1.5) * m
    # settle the shoulders over the body
    fixed = np.ones(s.n, bool); fixed[Y[1:]] = False; fixed[T[:int(.35 * Rt * K)]] = False; fixed[gl] = fixed[gr] = False
    if sleeves:
        for k in 'LR': fixed[s.patch['sleeve' + k][:int(.3 * Rs * K)]] = False
    fixed[Y[0]] = True
    if not closed: pass
    e = s.edges(); X = wrap(X, e, F.all, ease * .85, fixed, iters=50 * K, pull=.6); b = border(s); X = relax(s, X, 6 * K, .55, b.astype(float)); t, bc, dd = F.all.closest(X, .2); bad = dd < ease * .5; return s, X, dict(form=F, pit=pit, y_split=y_s, y_hem=y_h, counts=dict(Nh=Nh, Nb=Nb, Ns=Ns, G=G, J=J, Rt=Rt, Rs=Rs, N=N))


# ---------------------------------------------------------------- what each cloth is like
CLOTH = dict(                                    # bend: stiffness against folds over 2, 4, 8, 16 fine steps (smaller = stiffer), kg per m2, gap to the body
    jersey=dict(bend=(3e-5, 3e-4, None), mass=.19, gap=.0025), flannel=dict(bend=(1.2e-5, 9e-5, None), mass=.21, gap=.003), denim=dict(bend=(4e-6, 2.2e-5, 3e-4), mass=.42, gap=.0035),
    canvas=dict(bend=(2e-6, 9e-6, 9e-5), mass=.46, gap=.004), shell=dict(bend=(6e-6, 3.5e-5, None), mass=.16, gap=.004), knit=dict(bend=(4e-6, 2e-5, 1e-4), mass=.3, gap=.004))


def drape(P, s, x, cloth, ru, rv, hold=None, move=True, frames=(44, 14), extra=(), lay=0.0, rest=None, ground=None, self_r=.0045, wrinkle=.0025, seed=1, log=None):
    """settle at half the final density while the body moves from rest to bind pose, then again at full density. ru, rv, hold: per vertex of the
    first grid. extra: more things to rest on, as (vertices, triangles) in the bind pose"""
    c = CLOTH[cloth]; X0 = x if rest is None else rest
    t = quick.tris(P.faces); q0, q1 = P.q_rest, P.q_bind; body_rest, body_bind = P.v_rest[:NB].astype(np.float32), P.v[:NB].astype(np.float32); vo = [body_bind] + [np.asarray(e[0], np.float32) for e in extra]; to = [t]; at = NB
    for e in extra: to.append(np.asarray(e[1]) + at); at += len(e[0])
    tri = np.concatenate(to); rest_extra = np.concatenate(vo[1:]) if len(vo) > 1 else np.zeros((0, 3), np.float32); start = body_rest if move else body_bind; bvh = native.Bvh(np.concatenate([start, rest_extra]), tri); base = dict(thickness=c['gap'], friction=.55, substeps=14, self_every=5, collide_every=3)
    if ground is not None: base['ground'] = ground
    hold = np.zeros(s.n) if hold is None else hold
    while s.K < 2: s, x, X0, ru, rv, hold, layv = refine(s, x, X0, ru, rv, hold, np.full(s.n, lay) if np.ndim(lay) == 0 else lay); lay = layv
    for stage, fr in enumerate(frames):
        if stage: s, x, X0, ru, rv, hold, lay = refine(s, x, X0, ru, rv, hold, lay)
        k = 1.0 if stage == 0 else .5; b = tuple(None if q is None else q * (1 if stage == 0 else .7) for q in c['bend']); D = Drape(s, x, rest_u=ru, rest_v=rv, bend=b if stage == 0 else (c['bend'][0] * .04, c['bend'][0] * .5, c['bend'][1] * .7), mass=c['mass'], rest_x=X0, wrinkle=wrinkle * (1 if stage == 0 else .12), seed=seed + stage); D.pink[:] = np.clip(hold, 0, 1); D.lay[:] = lay
        body1 = (lambda f: np.concatenate([P.at(slerp(q0, q1, smooth(0, 1, min(1, f / .55))))[:NB], rest_extra]) if f <= .6 else None) if stage == 0 and move else None
        kw = dict(base); kw.update(self_radius=self_r if stage == 0 else self_r * .62, damping=2.0)
        n1 = int(fr * .65); D.run(bvh, n1, None if body1 is None else (lambda f: body1(f * n1 / fr)), **kw); kw['damping'] = 6.0; D.run(bvh, fr - n1, None, **kw); x = D.x.astype(float)
        if log: log(f'{stage} n {s.n} speed {np.linalg.norm(D.vel, axis=1).mean():.3f}')
    return s, x, X0


def _rows(s, x, patch):
    """length down the middle of every row of a patch, metres from its first row"""
    p = s.patch[patch]; d = np.linalg.norm(np.diff(x[p], axis=0), axis=2).mean(1); return np.r_[0, np.cumsum(d)]


def make(P, kind, boots=None, under=None, log=None, frames=(40, 10), **over):
    """cut and drape one garment of the wardrobe. Returns (fine sheet, draped x, rest x, info)"""
    W = dict(
        jacket=dict(cut=dict(ease=.034, cuff=.275, bicep=.47, hem=.015, box=.96, neck=(-.045, .02), neck_gap=.022, sleeve=1.03, opened=(.035, .085, .12)), cloth='canvas', u=1.0, v=1.015, sleeve=1.10, lay=.009, wrinkle=.005),
        parka=dict(cut=dict(ease=.036, cuff=.265, bicep=.49, hem=-.13, box=.98, neck=(-.03, .025), neck_gap=.022, sleeve=1.03), cloth='shell', u=1.0, v=1.03, sleeve=1.12, lay=.010, wrinkle=.005),
        flannel=dict(cut=dict(ease=.019, cuff=.30, bicep=.40, hem=-.075, box=.92, neck=(-.03, .02), neck_gap=.008, sleeve=.60), cloth='flannel', u=1.0, v=1.03, sleeve=1.08, wrinkle=.004),
        workshirt=dict(cut=dict(ease=.019, cuff=.235, bicep=.40, hem=-.075, box=.92, neck=(-.03, .02), neck_gap=.008, sleeve=.99), cloth='flannel', u=1.0, v=1.03, sleeve=1.10, wrinkle=.004),
        henley=dict(cut=dict(ease=.012, cuff=.185, bicep=.355, hem=-.06, box=.78), cloth='jersey', u=1.015, v=1.045, sleeve=1.10, wrinkle=.004),
        tee=dict(cut=dict(ease=.012, cuff=.36, bicep=.37, hem=-.06, box=.80, sleeve=.40), cloth='jersey', u=1.015, v=1.04, sleeve=1.02, wrinkle=.004),
        vest=dict(cut=dict(ease=.050, hem=-.02, box=1.0, neck=(-.085, .015), neck_gap=.045, sleeve=.12, cuff=.62, bicep=.62), cloth='knit', u=1.0, v=1.0, sleeve=1.0, lay=.014, wrinkle=.003),
        jeans=dict(cut=dict(ease=.012, knee=.212, hem=.198), cloth='denim', u=1.0, v=1.02, stack=1.06, wrinkle=.004), worktrousers=dict(cut=dict(ease=.018, knee=.235, hem=.215), cloth='canvas', u=1.0, v=1.03, stack=1.08, wrinkle=.005))[kind]
    W = {**W, **{k: v for k, v in over.items() if k != 'cut'}}; cut = {**W['cut'], **over.get('cut', {})}; pants = kind in ('jeans', 'worktrousers')
    if pants:
        s, x, info = trousers(P, 1, **cut); b = border(s); x = relax(s, x, 8, .55, b.astype(float)); ru, rv, hold = np.full(s.n, W['u']), np.full(s.n, W['v']), np.zeros(s.n); H = s.patch['hips']; hold[H[0]] = 1; hold[H[1]] = .25
        for k in 'LR': p = s.patch['leg' + k]; t = np.linspace(0, 1, len(p))[:, None]; rv[p] = W['v'] + (W['stack'] - 1) * (smooth(.62, .95, t) + .45 * np.exp(-((t - .42) / .12) ** 2))
        ru[H] = np.linspace(.985, W['u'], len(H))[:, None]; extra = [] if boots is None else [(boots[0], quick.tris(boots[1]))]
        out = drape(P, s, x, W['cloth'], ru, rv, hold, move=False, frames=frames, extra=extra, ground=.022, wrinkle=W['wrinkle'], log=log, self_r=.0045)
    else:
        s, x, info = top(P, 1, **cut); ru, rv, hold = np.full(s.n, W['u']), np.full(s.n, W['v']), np.zeros(s.n); hold[s.patch['yoke'][0]] = .3
        for k in 'LR':
            p = s.patch['sleeve' + k]; rv[p[2:]] = W['sleeve']; rv[p[1]] = (W['sleeve'] + W['v']) / 2
        out = drape(P, s, x, W['cloth'], ru, rv, hold, frames=frames, extra=[] if under is None else [under], lay=W.get('lay', 0.0), wrinkle=W['wrinkle'], log=log)
    info.pop('form', None); info.update(kind=kind, cloth=W['cloth'], sheet1=s, x1=x); return (*out, info)
