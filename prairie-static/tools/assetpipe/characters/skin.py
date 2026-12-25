"""Paints a person's skin: albedo, normal and mask at 2K, all from positions on the neutral base mesh, so nothing depends on UV seams.

Colour is a base tone under two filters, blood and melanin, driven by anatomy (lips, cheeks, nose, ears, eyelids, knuckles, nails, tan lines, freckles), plus the
medium-scale variation of a CC0 MakeHuman skin. Relief is a height field in millimetres: pores, fine lines, folds along hand-drawn curves, tendons, veins, nails.
Mask: R thinness (light through ears and nostrils), G cavity occlusion, B oil, A smoothness.
"""
import numpy as np
from PIL import Image, ImageFilter
import native
import quick
from xform import norm, smooth

HEM, MEL = np.array([.16, .95, .72]), np.array([.42, .80, 1.25])        # what blood and pigment take out of the light, per channel


def srgb(x): return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.clip(x, 1e-9, None) ** (1 / 2.4) - 0.055)
def lin(a): return np.where(a <= 0.04045, a / 12.92, ((np.clip(a, 0, None) + 0.055) / 1.055) ** 2.4)
def hexlin(h): h = h.lstrip('#'); return lin(np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)]) / 255)


def curve(pts, n=24):
    """smooth curve through a few points"""
    p = np.asarray(pts, float)
    if len(p) == 2: return p
    q = np.concatenate([[2 * p[0] - p[1]], p, [2 * p[-1] - p[-2]]]); out = []
    for i in range(1, len(q) - 2):
        u = np.linspace(0, 1, max(2, n // (len(p) - 1)), endpoint=False)[:, None]; a, b, c, d = q[i - 1:i + 3]; out.append(.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3))
    return np.concatenate(out + [p[-1:]])


class Canvas:
    """texels of the atlas with their place on the neutral body, on the person and in the source skin"""
    def __init__(self, base, atlas, person_dm, size=2048):
        self.b, self.A, self.S = base, atlas, size; v0 = base.verts; t = quick.tris(atlas.f); tu = quick.tris(atlas.fuv); g = np.concatenate([atlas.grp, atlas.grp]); draw = ~np.isin(g, ('hand_r', 'arm_r')); t, tu, g = t[draw], tu[draw], g[draw]
        i, z, ba = native.raster_uv(atlas.uv, tu, size, size); self.hit = i >= 0; ii = i[self.hit]; B = ba[self.hit][:, :, None]; T, U = t[ii], tu[ii]
        self.p = (v0[T] * B).sum(1).astype(np.float32); self.q = (person_dm[T] * B).sum(1).astype(np.float32); n0 = quick.normals(v0, quick.tris(base.faces)); self.n = norm((n0[T] * B).sum(1)); self.old = (atlas.old[U] * B).sum(1); self.g = g[ii]; self.ti = ii
        # millimetres per texel along u and v on the person
        P, Q = person_dm[t], atlas.uv[tu]; e1, e2 = P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]; d1, d2 = Q[:, 1] - Q[:, 0], Q[:, 2] - Q[:, 0]; det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]; det = np.where(np.abs(det) < 1e-12, 1e-12, det)[:, None]
        su = np.linalg.norm((e1 * d2[:, 1:] - e2 * d1[:, 1:]) / det, axis=1) * 100 / size; sv = np.linalg.norm((e2 * d1[:, :1] - e1 * d2[:, :1]) / det, axis=1) * 100 / size; self.mm = np.stack([su[ii], sv[ii]], 1).clip(.05, 4)
        self.head = np.isin(self.g, ('head', 'neck')); self.hand = self.g == 'hand_l'; self.arm = self.g == 'arm_l'
        self.surf = native.Bvh(v0, quick.tris(base.faces))

    def image(self, x, fill=0.0):
        x = np.asarray(x); o = np.full((self.S, self.S) + x.shape[1:], fill, np.float32); o[self.hit] = x; return o

    def front(self, pts, mirror=False):
        """(x, y) points on the face looked at from the front -> 3D points on the neutral mesh"""
        p = np.asarray(pts, float); o = np.stack([p[:, 0], p[:, 1], np.full(len(p), 4.0)], 1); t, u = self.surf.cast(o, (0, 0, -1), 8); r = o.copy(); r[:, 2] = 4 - u[:, 2]
        return r * [-1, 1, 1] if mirror else r

    def lines(self, L, maxd=.25):
        d = np.full(len(self.p), maxd, np.float32); t = np.zeros(len(self.p), np.float32); w = np.full(len(self.p), -1); lo, hi = np.min([l.min(0) for l in L], 0) - maxd, np.max([l.max(0) for l in L], 0) + maxd; k = np.all((self.p > lo) & (self.p < hi), 1); d[k], t[k], w[k] = native.polyline(self.p[k], L, maxd); return d, t, w


def fold(d, t, depth, width, lip=.35, taper=.18):
    """a crease seen from above: a narrow valley with soft raised sides, fading towards both ends. d in dm, depth in mm"""
    e = smooth(0, taper, t) * (1 - smooth(1 - taper, 1, t)); return e * depth * (-np.exp(-(d / width) ** 2) + lip * np.exp(-((d - 2.1 * width) / (1.3 * width)) ** 2))


BROW = [(.085, 7.440), (.19, 7.485), (.33, 7.515), (.45, 7.485), (.535, 7.425)]
LIP_UP = [(-.262, 6.612), (-.155, 6.672), (-.058, 6.704), (0, 6.688), (.058, 6.704), (.155, 6.672), (.262, 6.612)]
LIP_LO = [(-.262, 6.606), (-.17, 6.540), (-.07, 6.492), (0, 6.486), (.07, 6.492), (.17, 6.540), (.262, 6.606)]


def paint(cv, r, source=None):
    """r: skin recipe (see DEFAULT). Returns albedo (sRGB float), height mm, mask and the beard / brow density for hair pieces"""
    d = dict(DEFAULT); d.update(r); r = d; p, n = cv.p, cv.n; N = len(p); x, y, z = p.T; ax = np.abs(x); sd = np.sign(x); H = cv.head; seed = r['seed']; age = r['lines']
    G = lambda cx, cy, cz, s: np.exp(-(((ax - cx) ** 2 + (y - cy) ** 2 + (z - cz) ** 2) / (s * s)))
    n1 = native.noise(p, 2.2, 3, seed=seed); n2 = native.noise(p, 9.0, 3, seed=seed + 7); n3 = native.noise(p, 34.0, 2, seed=seed + 13)
    hem, mel, h, smo, oil, thin = (np.zeros(N, np.float32) for _ in range(6)); cav = np.ones(N, np.float32); face = H * smooth(6.05, 6.3, y + .35 * (z - 1.1))
    # ---- blood
    hem += H * (.34 * G(.42, 6.98, 1.22, .24) + .42 * G(0, 6.95, 1.68, .115) + .30 * G(.15, 6.90, 1.50, .06) + .20 * G(0, 6.30, 1.50, .15) + .12 * G(0, 7.66, 1.5, .4)) * r['flush']
    ear = H * smooth(.70, .77, ax) * smooth(6.75, 6.9, y) * (1 - smooth(7.38, 7.48, y)) * (z < .85); hem += ear * (.34 + .25 * n1) * r['flush']
    lidd = np.hypot((ax - .322) / .185, (y - 7.283) / .098); lid = H * np.exp(-np.clip(lidd - .62, 0, None) ** 2 / .12) * (z > .9); hem += lid * .20 + H * G(.175, 7.262, 1.42, .035) * .55
    hem += .10 * n1 * r['blotch'] + .06 * n2 * r['blotch']
    # fine red threads on nose and cheeks
    if r['threads'] > 0:
        w = p + .02 * np.stack([n2, n3, n1], 1); th = np.abs(native.noise(w, 21, 2, seed=seed + 3)); k = H * (G(.40, 7.0, 1.25, .17) + 1.1 * G(.13, 6.92, 1.55, .08)); hem += r['threads'] * .55 * k * (1 - smooth(.0, .055, th))
    # ---- pigment: what the sun reaches, less under chin and brow
    sun = H * (.10 * smooth(6.9, 7.2, y) * smooth(.5, 1.1, z) + .16 * G(0, 7.05, 1.6, .25) + .15 * G(.42, 7.08, 1.25, .22) + .10 * smooth(7.55, 7.75, y) * (z > .6)); under = H * smooth(-.15, -.75, n[:, 1]) * smooth(6.9, 6.5, y); mel += r['tan'] * (sun - .20 * under) + .055 * n1 * r['blotch'] + .035 * n2 * r['blotch']
    bagd = np.hypot((ax - .315) / .17, (y - 7.175) / .075); mel += r['tired'] * .26 * H * np.exp(-bagd ** 2) * (z > .9); hem += r['tired'] * .14 * H * np.exp(-(np.hypot((ax - .30) / .15, (y - 7.20) / .045)) ** 2) * (z > .9); mel += .10 * lid
    f1, f2, fi = native.cells(p, 13.0, 1.0, seed + 21); fr = r['freckles'] * (fi > .45) * (1 - smooth(.07 + .22 * fi ** 3, .13 + .30 * fi ** 3, f1)) * (.35 + .65 * fi); where = H * (G(.33, 7.02, 1.35, .25) + G(0, 7.0, 1.6, .2) + .5 * smooth(7.5, 7.7, y) * (z > .8) + .16) + .5 * (cv.hand | cv.arm) * smooth(.1, .5, (n @ np.array([.35, .6, -.7]))); mel += .55 * fr * where
    if r['spots'] > 0: f1, f2, fi = native.cells(p, 3.1, 1.0, seed + 33); mel += r['spots'] * .42 * (fi > .72) * (1 - smooth(.10, .10 + .16 * fi, f1 + .05 * n3)) * (.3 + H * smooth(7.2, 7.6, y) + .4 * cv.hand)
    mel += r['temple'] * .1 * H * G(.62, 7.45, .9, .25)
    # ---- lips
    A = (np.clip(np.interp(ax, [a for a, _ in LIP_UP[3:]], [b for _, b in LIP_UP[3:]]) - y, -1, 1)); B = np.clip(y - np.interp(ax, [a for a, _ in LIP_LO[3:]], [b for _, b in LIP_LO[3:]]), -1, 1); edge = np.minimum(A, B) + .004 * n3; lipm = H * smooth(-.012, .014, edge) * (ax < .30) * (z > 1.15); inner = (cv.g == 'mouth'); lipm = np.maximum(lipm, inner * smooth(.95, 1.25, z) * (np.abs(y - 6.62) < .16)); rimlight = H * np.exp(-((edge + .016) / .012) ** 2) * (ax < .27) * (z > 1.2)
    # ---- folds
    F = cv.front; both = lambda c: [curve(F(c)), curve(F(c, True))]; hf = np.zeros(N, np.float32); vary = 1 + .35 * n2 + .2 * n1
    def crease(L, depth, width, **k):
        nonlocal hf
        dd, tt, ww = cv.lines(L); ok = dd < .24; c = np.zeros(N); c[ok] = fold(dd[ok] + .004 * n3[ok], tt[ok], depth, width, **k); hf += c * vary; return dd, tt
    crease(both([(.185, 6.945), (.225, 6.86), (.275, 6.755), (.315, 6.64)]), .62 * age + .16, .017, lip=.5)
    if age > .15:
        crease(both([(.285, 6.575), (.305, 6.50), (.315, 6.42)]), .42 * age, .014)
        for k, yy in enumerate((7.615, 7.695, 7.775, 7.862)): crease([curve(F([(-.40 + .03 * k, yy - .012), (-.25, yy + .022 + .006 * k), (-.06, yy), (.12, yy + .010), (.28, yy + .024), (.42 - .04 * k, yy - .008)]))], (.34 - .05 * k) * age, .0125, taper=.3)
        for a in ([(.468, 7.300), (.53, 7.325), (.60, 7.372)], [(.470, 7.285), (.54, 7.280), (.615, 7.290)], [(.462, 7.262), (.525, 7.225), (.59, 7.205)], [(.445, 7.238), (.50, 7.175), (.555, 7.130)]): crease(both(a), .33 * age, .009, taper=.3)
        crease([curve(F([(.052, 7.355), (.048, 7.43), (.060, 7.51)]))], .42 * age, .011); crease([curve(F([(-.045, 7.36), (-.052, 7.44), (-.050, 7.50)]))], .34 * age, .011)
        crease([curve(F([(-.085, 7.27), (0, 7.262), (.085, 7.275)]))], .22 * age, .011)
    for k, a in enumerate(([(.185, 7.232), (.27, 7.165), (.38, 7.155), (.455, 7.205)], [(.20, 7.215), (.29, 7.115), (.40, 7.095), (.49, 7.15)])): crease(both(a), (.20 + .35 * r['tired']) * (1 - .35 * k), .014, lip=.7)
    crease(both([(.185, 7.302), (.24, 7.352), (.325, 7.375), (.41, 7.352), (.462, 7.312)]), .45, .008, lip=.2)                      # upper lid fold
    for yy, k in ((6.02, .8), (5.72, 1.0), (5.90, .45)): dy = y - (yy - .05 * ax + .012 * n1 * 2); q = H * (y < 6.3) * (z > -.2); hf += q * (-.30 * (.35 + age) * k * np.exp(-(dy / .012) ** 2) + .10 * (.35 + age) * k * np.exp(-((np.abs(dy) - .028) / .018) ** 2))
    h += hf; cav *= 1 - .55 * np.clip(-hf / .9, 0, 1)
    # ---- pores and fine lines
    st = np.array([1.0, 1.0, 1.0]); a1, a2, ai = native.cells(p * st, 118.0, .95, seed + 41); size = .55 + .75 * ai; por = (1 - smooth(.0, .46, a1 / size)); nose = H * (G(0, 6.98, 1.62, .20) + .8 * G(.16, 6.93, 1.5, .10) + .75 * G(.28, 6.99, 1.42, .16) + .35 * G(0, 6.33, 1.48, .2) + .30 * G(0, 7.65, 1.5, .35)); amt = H * (.30 + 1.15 * nose) * (1 - lipm) * (1 - .8 * lid); h -= r['pores'] * .055 * por * amt; cav *= 1 - .22 * por * amt * r['pores']
    b1, b2, bi = native.cells(p + .006 * np.stack([n3, n2, n3], 1), 62.0, 1.0, seed + 51); net = 1 - smooth(.0, .16, b2 - b1); rough = H * (.40 + .5 * age) * (1 - .6 * nose) + (cv.hand | cv.arm) * (.9 + .5 * age); h -= .030 * net * rough * (1 - lipm); h += .016 * n3 * (1 + age)
    c1, c2, ci = native.cells(p * np.array([1.0, .42, 1.0]) * 27, 1.0, 1.0, seed + 61); cn = 1 - smooth(0, .20, c2 - c1); h -= H * (y < 6.35) * (.022 + .05 * age) * cn + H * lid * (.018 + .05 * age) * cn
    # lips: soft vertical creases, moister in the middle
    lx = ax * 60 + 2.2 * native.noise(p, 14, 2, seed=seed + 71); h -= lipm * (.055 * (.5 + .5 * np.cos(lx * 2.1)) ** 3 + .035 * net) ; h += .10 * rimlight * (1 - .4 * age)
    # ---- hands
    if (cv.hand | cv.arm).any(): _hands(cv, r, h, hem, mel, cav, n1, n2, n3, seed, age)
    nail = cv.nail if hasattr(cv, 'nail') else np.zeros(N)
    # ---- colour
    base = lin(np.array(r['tone'], float)) if not isinstance(r['tone'], str) else hexlin(r['tone']); col = base * np.exp(-(HEM * hem[:, None] * r['blood'] + MEL * mel[:, None] * r['pigment']))
    lip = hexlin(r['lip']); lipc = lip * (1 + .10 * n2 + .06 * n3)[:, None] * (1 - .16 * smooth(.02, .0, np.abs(y - 6.609)))[:, None]; col = col * (1 - lipm[:, None] * r['lip_amount']) + lipc * lipm[:, None] * r['lip_amount']; col = col * (1 - .12 * (rimlight * (1 - lipm))[:, None] * np.array([-.6, .1, .1]))
    if source is not None and r['source'] > 0:
        s = _source(cv, source); k = (H * r['source'] * (1 - .7 * lipm) * (1 - .6 * lid) + (cv.hand | cv.arm) * r['source'] * .8)[:, None]; col = col * np.clip(s, .55, 1.5) ** k
    # ---- stubble: root dots and the blue-grey cast of hair under the skin
    beard = H * beard_area(ax, y, z, n) * (1 - smooth(-.02, .02, edge) * (ax < .28) * (z > 1.2)); cv.beard = beard
    if r['stubble'] > 0:
        s1, s2, si = native.cells(p, 88.0, .9, seed + 81); dot = (1 - smooth(.10, .30, s1)) * (.4 + .6 * si); g = np.clip(beard * (1 + .55 * n1 + .35 * n2), 0, 1); hc = hexlin(r['stubble_color']); cast = np.clip(.42 * r['stubble'] * g, 0, .8)[:, None]; col = col * (1 - cast) + (col * .45 + hc * .55) * np.array([.92, .98, 1.06]) * cast; k = np.clip(dot * g * r['stubble'], 0, .85)[:, None]; col = col * (1 - k) + hc * k; h += .045 * dot * g * r['stubble']
    # brow and scalp shadow, darker skin under the hair
    bd = brow_density(ax, y, z, H); cv.brow = bd; hc = hexlin(r['hair_color']); k = (.42 * bd * r['brow_shadow'])[:, None]; col = col * (1 - k) + (col * .35 + hc * .65) * k
    sc = H * scalp_area(ax, y, z, r.get('hairline', 0)); cv.scalp = sc
    if r['scalp'] > 0: s1, s2, si = native.cells(p, 60.0, 1.0, seed + 91); k = np.clip(sc * r['scalp'] * (.5 + .5 * n2 + .7 * (1 - smooth(.1, .4, s1))), 0, .92)[:, None]; col = col * (1 - k) + hc * k
    mouth = (cv.g == 'mouth') * (1 - lipm); col = np.where(mouth[:, None] > .01, col * (1 - mouth[:, None]) + hexlin('#7a3230') * mouth[:, None] * smooth(.3, 1.3, z)[:, None], col); soc = cv.g == 'socket'; col[soc] = hexlin('#a4604f') * smooth(.95, 1.42, z[soc])[:, None]
    if nail.any(): nk = nail[:, None]; col = col * (1 - nk * .75) + (base * .55 + hexlin('#d9a08e') * .45) * nk * .75 + (cv.nailtip * .45)[:, None] * hexlin('#e9dccb')
    # ---- mask
    smo += r['smooth'] + H * (.10 * G(0, 6.98, 1.62, .14) + .07 * G(0, 7.62, 1.5, .28) + .05 * G(.42, 7.10, 1.3, .15) - .05 * smooth(.3, .8, ax) * (z < 1)) * r['oil'] + lipm * .15 - .035 * por * amt - .06 * net * rough + .03 * n2 - (cv.hand | cv.arm) * .05 + nail * .24 - beard * .06 * min(1, r['stubble']) + lid * .02 + (cv.g == 'mouth') * .3 + soc * .25
    oil += H * (.55 * G(0, 7.3, 1.5, .5) + .3 * G(.42, 7.10, 1.3, .2)) * r['oil'] + .15
    thin += H * (ear * smooth(.79, .86, ax + .25 * np.abs(z - .47)) + .65 * G(.155, 6.885, 1.50, .035)) + .28 * lipm; thin += cv.hand * cv.fingers * .25 if cv.hand.any() else 0
    mask = np.stack([np.clip(thin, 0, 1), np.clip(cav, 0, 1), np.clip(oil, 0, 1), np.clip(smo, .05, .95)], 1); return srgb(np.clip(col, 0.002, .95)), h, mask


def beard_area(ax, y, z, n):
    """0..1 where a man's beard grows: jaw, chin, moustache, a little of the neck"""
    top = np.interp(ax, [0, .12, .24, .30, .38, .50, .60, .68, .74], [6.80, 6.82, 6.80, 6.70, 6.70, 6.80, 6.96, 7.16, 7.20]); a = smooth(-.03, .06, top - y) * smooth(.35, .62, z); lowz = smooth(6.02, 6.26, y - .30 * (1.1 - z)); a = a * lowz; soul = 1 - .8 * np.exp(-((ax - .13) / .06) ** 2 - ((y - 6.46) / .035) ** 2); philt = 1 - .5 * np.exp(-(ax / .022) ** 2) * (y > 6.68); return a * soul * philt


def brow_density(ax, y, z, H):
    xs = np.linspace(.08, .55, 24); c = curve([(a, b) for a, b in BROW], 40); cy = np.interp(ax, c[:, 0], c[:, 1]); w = np.interp(ax, [.07, .10, .22, .36, .46, .545], [.012, .036, .038, .030, .020, .006]); return H * np.exp(-((y - cy) / w) ** 2 * 1.1) * smooth(.06, .11, ax) * (1 - smooth(.52, .56, ax)) * (z > .9)


def scalp_area(ax, y, z, recede=0.0):
    """0..1 under the hair of the head; recede lifts the corners"""
    line = np.interp(z, [-.6, -.1, .22, .40, .52, .62, .74, .84, .95, 1.10, 1.25, 1.42], [6.30, 6.42, 6.62, 6.98, 7.18, 7.36, 7.28, 7.36, 7.62, 7.86, 7.98, 8.04 + .02]); line = line + recede * np.interp(z, [.8, 1.0, 1.2, 1.35, 1.5], [0, .12, .28, .22, .16]) * (1 - .35 * np.exp(-(ax / .16) ** 2)); return smooth(-.03, .10, y - line) * np.where((ax > .70) & (y < 7.42) & (z > .33) & (z < .68), 0, 1)


def _source(cv, path):
    """ratio of a MakeHuman skin to its own soft average: medium-scale colour variation without the baked light"""
    im = Image.open(path).convert('RGB'); lo = im.filter(ImageFilter.GaussianBlur(26)); me = im.filter(ImageFilter.GaussianBlur(1.2)); a, b = (lin(np.asarray(i).astype(np.float32) / 255) for i in (me, lo)); r = a / np.maximum(b, 1e-3); g = r.mean(2, keepdims=True); r = r / np.maximum(g, 1e-3) * g ** .7
    h, w = r.shape[:2]; u = cv.old; X = np.clip(u[:, 0] * w - .5, 0, w - 1.01); Y = np.clip((1 - u[:, 1]) * h - .5, 0, h - 1.01); i, j = X.astype(int), Y.astype(int); f, e = (X - i)[:, None], (Y - j)[:, None]; return (r[j, i] * (1 - f) + r[j, i + 1] * f) * (1 - e) + (r[j + 1, i] * (1 - f) + r[j + 1, i + 1] * f) * e


def _hands(cv, r, h, hem, mel, cav, n1, n2, n3, seed, age):
    b = cv.b; v = b.verts; J = lambda k, e='head': b.joint(v, f'{k}.L____{e}'); p, n = cv.p, cv.n; k = cv.hand | cv.arm; wr = J('wrist'); mid = J('finger3-1'); idx, lit = J('finger2-1'), J('finger5-1'); X = norm(mid - wr); bk = norm(np.cross(idx - wr, lit - wr)); bk = norm(bk - X * (bk @ X)); Z = np.cross(X, bk); Z = Z * np.sign((idx - wr) @ Z); dors = smooth(-.15, .45, n @ bk) * k; palm = (1 - dors) * k
    cv.nail, cv.nailtip, cv.fingers = np.zeros(len(p), np.float32), np.zeros(len(p), np.float32), np.zeros(len(p), np.float32); hd = np.zeros(len(p), np.float32); near = np.full(len(p), 9.0); own = np.zeros(len(p), int)
    for i in range(1, 6):
        a, c = J(f'finger{i}-1'), J(f'finger{i}-3', 'tail'); d = c - a; u = np.clip((p - a) @ d / (d @ d), 0, 1); q = np.linalg.norm(p - (a + u[:, None] * d), axis=1) + (np.clip((p - a) @ d / (d @ d), -9, 0) < -.02) * .3; w = q < near; near = np.where(w, q, near); own = np.where(w, i, own)
    for i in range(1, 6):
        m = cv.hand & (own == i); js = [J(f'finger{i}-1'), J(f'finger{i}-2'), J(f'finger{i}-3'), J(f'finger{i}-3', 'tail')]
        for j in range(3):
            a, e = js[j], norm(js[j + 1] - js[j]); prev = norm(js[j] - js[j - 1]) if j else e; ax = norm(e + prev); t = (p - a) @ ax; near_j = np.abs(t) < .16; m2 = m & near_j & (np.linalg.norm(p - a, axis=1) < .22)
            if j == 0 and i > 1: hem += m2 * dors * .34 * np.exp(-(t / .10) ** 2) * r['flush']; hd += m2 * dors * .25 * np.exp(-(t / .07) ** 2); continue
            wob = t + .006 * n2 * 2; amp = (.16 + .22 * age) * dors
            for o, s in ((-.030, .7), (-.014, 1), (.002, 1), (.018, .9), (.036, .6)): hd -= m2 * amp * s * np.exp(-((wob - o) / .0045) ** 2)
            hd -= m2 * palm * .28 * np.exp(-(t / .008) ** 2); hem += m2 * dors * .32 * np.exp(-(t / .06) ** 2) * r['flush']; mel += m2 * dors * .10 * np.exp(-(t / .05) ** 2)
        # nail on the last joint
        a, c = js[2], js[3]; e = norm(c - a); L = np.linalg.norm(c - a); fn = bk if i > 1 else norm(np.cross(e, norm(J('finger1-2') - J('finger2-1')))) ; fn = norm(fn - e * (fn @ e))
        if i == 1: fn = fn * np.sign(fn @ (Z * .8 + bk * .5))
        s = np.cross(e, fn); t = ((p - a) @ e) / L; w = (p - a) @ s; up = n @ fn; R = .058 if i > 1 else .078; R = R * (.82 if i == 5 else 1); q = np.maximum(np.abs(w) / R, np.where(t < .74, (.74 - t) / .30, 0) ** 1.0 + np.abs(w) / R * .35); nl = m * smooth(1.06, .94, q) * (t > .42) * (t < 1.35) * smooth(.15, .4, up); cv.nail = np.maximum(cv.nail, nl); cv.nailtip = np.maximum(cv.nailtip, nl * smooth(1.10, 1.16, t)); rim = m * np.exp(-((q - 1.04) / .06) ** 2) * (t > .40) * (t < 1.1) * smooth(.1, .3, up); hd -= .22 * rim; cav *= 1 - .35 * rim; hem += .25 * rim + m * .26 * smooth(.35, 1.0, t) * palm * r['flush']; cv.fingers = np.maximum(cv.fingers, m * smooth(.2, .8, t))
    # tendons and veins on the back of the hand
    ten = [curve([wr + bk * .06 + (J(f'finger{i}-1') - wr) * .25, wr + bk * .10 + (J(f'finger{i}-1') - wr) * .6, J(f'finger{i}-1') + bk * .07]) for i in range(2, 6)]; d, t, w = cv.lines(ten, .2); hd += cv.hand * dors * r['veins'] * .30 * np.exp(-(d / .035) ** 2) * smooth(0, .3, t)
    rg = np.random.default_rng(seed); ve = []
    for i in range(5):
        s = wr + X * (-.05 + .1 * rg.random()) + Z * (.18 - .10 * i) + bk * .10; pts = [s]
        for q in range(4): pts.append(pts[-1] + X * .19 + Z * rg.normal(0, .045) + bk * (.012 if q < 2 else -.02))
        ve.append(curve(pts))
    A, B = J('wrist'), J('lowerarm01'); e = norm(B - A)
    for i in range(4):
        s = A + norm(np.cross(e, bk)) * (-.16 + .12 * i) + bk * .16; pts = [s]
        for q in range(6): pts.append(pts[-1] + e * .42 + norm(np.cross(e, bk)) * rg.normal(0, .06) + bk * .015)
        ve.append(curve(pts))
    # veins lie on the skin: compare in the plane of the hand
    pr = lambda q: q - np.outer((q - wr) @ bk, bk) * .85; keep = cv.p; cv.p = pr(keep).astype(np.float32); d, t, w = cv.lines([pr(c) for c in ve], .12); cv.p = keep; vn = dors * smooth(.0, .15, t) * (1 - smooth(.85, 1, t)) * np.exp(-(d / (.016 + .006 * n1)) ** 2); hd += r['veins'] * .42 * vn; mel += .10 * vn * r['veins'] * np.array(1.0); hem -= .10 * vn * r['veins']
    # palm lines
    P = lambda a, c: wr + X * a + Z * c - bk * .10; pl = [curve([P(.80, .30), P(.62, .16), P(.40, .10), P(.12, .13)]), curve([P(.70, .33), P(.62, .05), P(.55, -.22)]), curve([P(.86, .12), P(.76, -.02), P(.72, -.30)])]; keep = cv.p; cv.p = pr(keep).astype(np.float32); d, t, w = cv.lines([pr(c) for c in pl], .08); cv.p = keep; hd -= cv.hand * palm * .35 * np.exp(-(d / .012) ** 2) * smooth(0, .1, t) * (1 - smooth(.85, 1, t)); hem += cv.hand * palm * .18 * r['flush']; mel -= cv.hand * palm * (.16 + .7 * r['palm']); mel += dors * r['tan'] * .20 + cv.arm * r['tan'] * .12
    for o in (-.10, -.03, .05): t = (p - wr) @ X - o; hd -= k * palm * .22 * np.exp(-((t + .008 * n1) / .008) ** 2)
    hem += .05 * n2 * k; h += hd; cav *= 1 - .5 * np.clip(-hd / .5, 0, 1)


DEFAULT = dict(tone='#d3a183', lip='#a8625a', lip_amount=.8, flush=1.0, blood=1.0, pigment=1.0, tan=.8, tired=.5, freckles=.15, spots=0.0, blotch=1.0, threads=0.0, lines=.3, pores=1.0, oil=1.0, smooth=.40, stubble=0.0, stubble_color='#4a4038', hair_color='#3a2a20', brow_shadow=1.0, scalp=.0, source=.6, veins=.5, palm=0.0, temple=0.0, seed=1)


def normal_map(cv, h, strength=1.0):
    """height in mm -> tangent-space normals, +Y up the image; valid only inside islands, edges use one-sided differences"""
    S = cv.S; H = cv.image(h); m = cv.hit; H = native.dilate(H, m, 6); du = (np.roll(H, -1, 1) - np.roll(H, 1, 1)) * .5; dv = (np.roll(H, 1, 0) - np.roll(H, -1, 0)) * .5; gx, gy = du[m] / cv.mm[:, 0], dv[m] / cv.mm[:, 1]; n = np.stack([-gx * strength, -gy * strength, np.ones(len(gx))], 1); return norm(n)


def fine_ao(cv, person_m, faces, size=512, maxd=.022):
    """cavity occlusion of the person's own shape: nostrils, ears, eye corners, between fingers"""
    c = Canvas.__new__(Canvas); A = cv.A; t = quick.tris(A.f); tu = quick.tris(A.fuv); i, z, ba = native.raster_uv(A.uv, tu, size, size); hit = i >= 0; T = t[i[hit]]; B = ba[hit][:, :, None]; n = quick.normals(person_m, quick.tris(faces)); P = (person_m[T] * B).sum(1); Nn = norm((n[T] * B).sum(1)); bv = native.Bvh(person_m, quick.tris(faces)); a = bv.ao(P, Nn, 40, maxd, .0012); o = np.ones((size, size, 1), np.float32); o[hit, 0] = a; o = native.dilate(o, hit, 8)[..., 0]
    k = cv.S // size; im = Image.fromarray(o).resize((cv.S, cv.S), Image.BICUBIC); return np.asarray(im)[cv.hit].clip(0, 1)
