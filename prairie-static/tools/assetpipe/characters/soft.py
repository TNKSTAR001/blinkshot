"""Software renderer that follows the game's Lit, Skin and Hair shaders closely enough to judge textures and shapes in seconds. Preview only.

A part is a dict: v, t (triangles), n, uv, tan (n, 4), col (n, 4) and mat; a material: kind 'lit' | 'skin' | 'hair', albedo, normal, mask (float arrays, albedo linear
with alpha), color, metallic, smoothness, curvature, coat, porosity. Mip levels are picked per triangle.
"""
import numpy as np
from PIL import Image
import native
from quick import camera, normals, sheet, tris
from xform import norm


def lin(a): return np.where(a <= 0.04045, a / 12.92, ((np.clip(a, 0, None) + 0.055) / 1.055) ** 2.4)


def load(path, srgb=True):
    a = np.asarray(Image.open(path)).astype(np.float32) / 255
    if a.ndim == 2: a = a[..., None].repeat(3, 2)
    if srgb: a = np.concatenate([lin(a[..., :3]), a[..., 3:]], 2).astype(np.float32)
    return a


def mips(a):
    out = [np.asarray(a, np.float32)]
    while min(out[-1].shape[:2]) > 8:
        x = out[-1]; out.append((x[0::2, 0::2] + x[1::2, 0::2] + x[0::2, 1::2] + x[1::2, 1::2]) * 0.25)
    return out


def sample(m, uv, lod):
    out = np.empty((len(uv), m[0].shape[2]), np.float32); L = np.clip(np.round(lod).astype(int), 0, len(m) - 1)
    for l in np.unique(L):
        q = L == l; a = m[l]; h, w = a.shape[:2]; x = uv[q, 0] * w - .5; y = (1 - uv[q, 1]) * h - .5; ix, iy = np.floor(x).astype(int), np.floor(y).astype(int); fx, fy = (x - ix)[:, None], (y - iy)[:, None]; x0, x1, y0, y1 = ix % w, (ix + 1) % w, iy % h, (iy + 1) % h
        out[q] = (a[y0, x0] * (1 - fx) + a[y0, x1] * fx) * (1 - fy) + (a[y1, x0] * (1 - fx) + a[y1, x1] * fx) * fy
    return out


def tangents(v, n, uv, t):
    e1, e2 = v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]; d1, d2 = uv[t[:, 1]] - uv[t[:, 0]], uv[t[:, 2]] - uv[t[:, 0]]; det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]; r = np.where(np.abs(det) > 1e-14, 1 / np.where(det == 0, 1, det), 0)[:, None]
    su, sv = (e1 * d2[:, 1:] - e2 * d1[:, 1:]) * r, (e2 * d1[:, :1] - e1 * d2[:, :1]) * r; U, V = np.zeros_like(v), np.zeros_like(v)
    for k in range(3): np.add.at(U, t[:, k], su); np.add.at(V, t[:, k], sv)
    T = U - n * (n * U).sum(1, keepdims=True); bad = np.linalg.norm(T, axis=1) < 1e-12; T[bad] = np.cross(n[bad], [0.3, 1, 0.2]); T = norm(T); w = np.where((np.cross(n, T) * V).sum(1) < 0, -1.0, 1.0); return np.concatenate([T, w[:, None]], 1)


class Light:
    def __init__(self, sun, sun_col, zenith, horizon, ground, softness=0.03, extra=()):
        self.d = norm(np.asarray(sun, float)); self.c = np.array(sun_col, float); self.z, self.h, self.g = (np.array(x, float) for x in (zenith, horizon, ground)); self.soft = softness; self.extra = extra

    def sky(self, d, blur=0.0):
        """radiance / pi-scaled: the light a card facing d gets when blur = 1, a mirror sees when 0"""
        y = d[..., 1:2]; k = 0.10 + 0.9 * blur; up = np.clip(y / k * 0.5 + 0.5, 0, 1); up = up * up * (3 - 2 * up); s = self.h + (self.z - self.h) * np.clip(y, 0, 1) ** 0.6; warm = np.clip((d @ self.d)[..., None], 0, 1) ** 6 * (1 - blur) * 0.10; return self.g * (1 - up) + s * up + warm * self.c


SETUPS = dict(
    low_sun=Light((0.86, 0.30, 0.55), (3.3, 2.05, 1.12), (0.26, 0.36, 0.58), (0.62, 0.55, 0.50), (0.17, 0.14, 0.10), .02),
    day=Light((0.45, 0.80, 0.50), (2.6, 2.4, 2.1), (0.42, 0.58, 0.88), (0.75, 0.80, 0.85), (0.24, 0.20, 0.15), .01),
    overcast=Light((0.2, 0.95, 0.35), (0.25, 0.26, 0.27), (0.92, 0.96, 1.0), (0.66, 0.70, 0.74), (0.20, 0.18, 0.15), .5),
    storm=Light((-0.7, 0.35, 0.6), (0.42, 0.50, 0.46), (0.17, 0.22, 0.23), (0.38, 0.44, 0.42), (0.07, 0.07, 0.055), .4),
    lamps=Light((0.15, -0.08, 1.0), (2.6, 2.4, 2.0), (0.035, 0.045, 0.06), (0.05, 0.055, 0.06), (0.03, 0.028, 0.025), .015))


def ggx(noh, a): a2 = a * a; d = noh * noh * (a2 - 1) + 1; return a2 / np.maximum(d * d, 1e-7)          # already times pi / pi
def vis(nl, nv, a): a2 = a * a; return 0.5 / np.maximum(nl * np.sqrt(nv * nv * (1 - a2) + a2) + nv * np.sqrt(nl * nl * (1 - a2) + a2), 1e-5)
def alpha(s): r = np.clip(1 - s, 0.03, 1); return r * r


def render(parts, cam, light='low_sun', ss=2, ground=None, bg=None, shadow=True):
    L = SETUPS[light] if isinstance(light, str) else light; pos, R, f, w, h = cam; w, h, f = w * ss, h * ss, f * ss; parts = list(parts)
    if ground is not None:
        gx = np.linspace(-6, 6, 49); X, Z = np.meshgrid(gx, gx); gi = (np.arange(48 * 48).reshape(48, 48) + np.arange(48)[:, None]).ravel(); q = np.stack([gi, gi + 49, gi + 50, gi + 1], 1)
        parts.append(dict(v=np.stack([X.ravel(), np.full(X.size, ground), Z.ravel()], 1), t=tris(q), n=np.tile([0, 1.0, 0], (X.size, 1)), uv=np.stack([X.ravel(), Z.ravel()], 1), mat=dict(kind='lit', color=(0.20, 0.17, 0.12), smoothness=0.15)))
    bufs = (np.full((h, w), -1, np.int32), np.full((h, w), 1e30, np.float32), np.zeros((h, w, 3), np.float32)); at = 0; first = []; allv, allt = [], []; vo = 0
    for p in parts:
        v = np.asarray(p['v'], np.float32); c = (v - pos) @ R.T; z = np.maximum(c[:, 2], 1e-4); s = np.empty((len(v), 4), np.float32); s[:, 0] = w / 2 + f * c[:, 0] / z; s[:, 1] = h / 2 - f * c[:, 1] / z; s[:, 2] = 1 - 0.01 / z; s[:, 3] = np.where(c[:, 2] > 0.02, 1 / z, -1); p['_s'] = s; m = p['mat']
        if m['kind'] == 'hair' or m.get('cutoff'):
            a = m['_mip'] if '_mip' in m else m.setdefault('_mip', mips(m['albedo'])); lv = min(len(a) - 1, m.get('alpha_mip', 0)); native.raster_alpha(s, p['uv'], p['t'], w, h, bufs, at, a[lv][..., 3], m.get('cutoff', 0.35), m.get('jitter', 0.35))
        else: native.raster(s, p['t'], w, h, bufs, at)
        first.append(at); at += len(p['t']); allv.append(v); allt.append(p['t'] + vo); vo += len(v)
    ident, zb, ba = bufs; img = np.empty((h, w, 3), np.float32); yy, xx = np.mgrid[0:h, 0:w]; d = norm(np.stack([(xx + .5 - w / 2) / f, (h / 2 - yy - .5) / f, np.ones_like(xx, float)], -1) @ R)
    img[:] = L.sky(d, 0.25) if bg is None else np.asarray(bg); bvh = native.Bvh(np.concatenate(allv), np.concatenate(allt)) if shadow else None; rng = np.random.default_rng(1); hairs = [k for k, p in enumerate(parts) if p['mat']['kind'] == 'hair']
    for k, p in enumerate(parts):
        q = (ident >= first[k]) & (ident < first[k] + len(p['t']))
        if not q.any(): continue
        ti = ident[q] - first[k]; T = p['t'][ti]; B = ba[q][:, :, None]; m = p['mat']; g = lambda a: (np.asarray(a)[T] * B).sum(1); P = g(p['v']); Nv = norm(g(p['n'])); V = norm(pos - P); uv = g(p['uv']) if 'uv' in p else np.zeros((len(P), 2)); col = g(p['col']) if 'col' in p else np.ones((len(P), 4)); tv = p['v'][p['t']]; fn = norm(np.cross(tv[:, 1] - tv[:, 0], tv[:, 2] - tv[:, 0])); facing = (fn[ti] * V).sum(1) > 0
        if m['kind'] == 'hair' or m.get('sheet'): Nv = np.where(facing[:, None], Nv, -Nv) if not m.get('keep_normals') else Nv
        lod = np.zeros(len(P))
        if any(x in m for x in ('albedo', 'normal', 'mask')):
            us = p['uv'][p['t']]; tx = max(m[x].shape[0] for x in ('albedo', 'normal', 'mask') if x in m); u1, u2 = us[:, 1] - us[:, 0], us[:, 2] - us[:, 0]; au = np.abs(u1[:, 0] * u2[:, 1] - u1[:, 1] * u2[:, 0]) * tx * tx; s = p['_s'][p['t']][:, :, :2]; e1, e2 = s[:, 1] - s[:, 0], s[:, 2] - s[:, 0]; as_ = np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]); lod = np.clip(0.5 * np.log2(np.maximum(au, 1e-9) / np.maximum(as_, 1e-6)), 0, 12)[ti]
            for x in ('albedo', 'normal', 'mask'):
                if x in m and '_' + x not in m: m['_' + x] = mips(m[x])
        til = np.asarray(m.get('tiling', (1, 1)), float); uv = uv * til; lod = lod + np.log2(max(til.max(), 1e-6)); pick = lambda x: sample(m['_' + x], uv, lod - np.log2(max(m[x].shape[0] for x in ('albedo', 'normal', 'mask') if x in m) / m[x].shape[0]))
        A = pick('albedo')[:, :3] * np.asarray(m.get('color', (1, 1, 1))) if 'albedo' in m else np.tile(np.asarray(m.get('color', (0.6, 0.6, 0.6)), float), (len(P), 1)); K = pick('mask') if 'mask' in m else np.ones((len(P), 4)); metal, smo = K[:, 0] * m.get('metallic', 0.0), K[:, 3] * m.get('smoothness', 0.35 if 'mask' not in m else 1.0)
        N = Nv
        tan = g(p['tan']) if 'tan' in p else None
        if 'normal' in m and tan is not None:
            nm = pick('normal')[:, :3] * 2 - 1; nm[:, :2] *= m.get('normal_scale', 1.0); Tn = norm(tan[:, :3] - Nv * (Nv * tan[:, :3]).sum(1, keepdims=True)); Bt = np.cross(Nv, Tn) * np.sign(tan[:, 3:]); N = norm(Tn * nm[:, :1] + Bt * nm[:, 1:2] + Nv * nm[:, 2:3]); ln = np.clip(np.linalg.norm(nm, axis=1), 0.5, 1); smo = 1 - np.sqrt(np.clip((1 - smo) ** 2 + np.minimum(0.35, 0.5 * (1 - ln) / ln), 0, 1))
        occ = col[:, 0] * K[:, 1]; l = L.d; nl = N @ l; nvl = Nv @ l; sh = np.ones(len(P)); need = nvl > -0.45 if m['kind'] == 'skin' else np.ones(len(P), bool)
        if shadow:
            j = norm(l + L.soft * rng.normal(size=(int(need.sum()), 3))); o = P[need] + np.where((fn[ti][need] @ l)[:, None] > 0, 1, -1) * fn[ti][need] * 0.0012 + l * 0.0018; b = bvh.blocked(o, j, 6.0); sh[need] = 1.0 - b * (0.72 if m['kind'] == 'hair' else 1.0)
        Hv = norm(l + V); noh = np.clip((N * Hv).sum(1), 0, 1); nv = np.clip((N * V).sum(1), 1e-3, 1); lh = np.clip((V * Hv).sum(1), 0, 1); fz = (1 - lh) ** 5; rf = 2 * (N * V).sum(1, keepdims=True) * N - V; hor = np.clip(1 + 1.2 * (rf * Nv).sum(1), 0, 1) ** 2; pi = np.pi
        if m['kind'] == 'skin':
            soft = np.array([.55, .22, .08]); nl3 = nl[:, None] * (1 - soft) + nvl[:, None] * soft; cu = m.get('curvature', 0.25); w3 = np.clip(cu * np.array([.62, .21, .11]), 0, 1); dif = np.clip((nl3 + w3) / (1 + w3) ** 2, 0, 1) * np.clip(1 + nl3 * 0.15 * w3, 0, 1); s3 = sh[:, None] * (1 - soft * .6) + np.sqrt(np.maximum(sh, 1e-4))[:, None] * soft * .6; ao = np.maximum(occ, 1e-3)[:, None] ** np.array([.62, .85, .95]); en = norm(N * .6 + Nv * .4)
            c = A * (L.c * s3 * dif + L.sky(en, 1.0) * ao); rough = 1 - smo; oil = K[:, 2]; a1, a2 = alpha(np.clip(1 - rough * 1.25, 0, 1)), alpha(np.clip(1 - rough * (.75 - .2 * oil), 0, 1)); F = .028 + .972 * fz; nc = np.clip(nl, 0, 1); lobe = ggx(noh, a1) * vis(nc, nv, a1) * .7 + ggx(noh, a2) * vis(nc, nv, a2) * .3; c += L.c * (sh * F * lobe * nc)[:, None]
            thin = K[:, 0] * m.get('metallic', 1.0); dd = 1 / np.maximum(thin, .05) - .8; fl = thin[:, None] * np.exp(-dd[:, None] * np.array([.35, 1.7, 2.6])); bk = np.clip(-nvl * .7 + .3, 0, 1); it = np.clip(-(V @ l), 0, 1); c += A * fl * (L.c * (bk * (.6 + 1.6 * it * it))[:, None] + L.sky(-Nv, 1.0) * .5 * occ[:, None])
            mir = (.028 + (np.maximum(smo, .028) - .028) * (1 - nv) ** 5) * hor * np.clip(occ * 1.2 - .1, 0, 1); c += L.sky(rf, np.clip(rough, 0, 1)[:, None]) * mir[:, None]
        elif m['kind'] == 'hair':
            b = norm(np.cross(Nv, tan[:, :3]) * np.sign(tan[:, 3:])); shf = K[:, 0] - .5; th = K[:, 2]; tl = b @ l; body = np.sqrt(np.clip(1 - tl * tl, 0, 1)) * np.clip(nl * .65 + .35, 0, 1) * (1 - .45 * th); e = 2 ** (2 + 7 * smo)

            def st(sf, ex): bb = norm(b + N * sf[:, None]); t_ = (bb * Hv).sum(1); return np.clip(t_ + 1, 0, 1) * np.maximum(1 - t_ * t_, 1e-4) ** (ex * .5) * np.sqrt(ex * .16 + .32)
            f1, f2 = st(.10 + shf * .25, e), st(-.16 + shf * .35, e * .3); ed = .046 + .954 * fz; into = np.clip(-(V @ l), 0, 1); fc = np.clip(nl * .8 + .35, 0, 1); sl = (sh * (1 + (occ - 1) * .6))[:, None] * L.c; rt = np.sqrt(np.maximum(A, 0))
            c = sl * (A * body[:, None] * .8 + ((ed * f1)[:, None] + rt * A * f2[:, None] * .55) * fc[:, None]) + sl * rt * ((1 - np.clip((V @ -l), 0, 1) if False else into ** 7) * 2.6 * (1 - .85 * th))[:, None]; tw = norm(N + V * .35); ac = norm(tw - b * (tw * b).sum(1, keepdims=True)); c += A * L.sky(ac, 1.0) * occ[:, None]; mr = norm(ac * .5 + N * .5); r2 = 2 * (mr * V).sum(1, keepdims=True) * mr - V; c += L.sky(r2, (1 - smo * .75)[:, None]) * (.046 + .35 * A) * (.55 * occ * occ)[:, None]
        else:
            rough = 1 - smo; a = alpha(smo); nc = np.clip(nl, 0, 1); refl = m.get('reflectance', .04); F0 = refl * (1 - metal[:, None]) + A * metal[:, None]; dif = A * (1 - metal[:, None]); c = dif * (L.c * (sh * nc)[:, None] + L.sky(N, 1.0) * occ[:, None]); c += L.c * (sh * nc * ggx(noh, a) * vis(nc, nv, a))[:, None] * (F0 + (1 - F0) * fz[:, None]); fr = F0 + (np.maximum(smo[:, None], F0) - F0) * ((1 - nv) ** 5)[:, None]; c += L.sky(rf, rough[:, None]) * fr * (hor * np.clip(occ, 0, 1))[:, None]
            if m.get('coat'):
                ac = alpha(np.float64(m.get('coat_smoothness', .95))); n2 = np.clip((Nv * Hv).sum(1), 0, 1); nv2 = np.clip((Nv * V).sum(1), 1e-3, 1); nc2 = np.clip(nvl, 0, 1); r3 = 2 * (Nv * V).sum(1, keepdims=True) * Nv - V; c = c * (1 - (.04 + .96 * (1 - nv2) ** 5) * m['coat'])[:, None] + L.c * (sh * nc2 * ggx(n2, ac) * vis(nc2, nv2, ac) * (.04 + .96 * fz) * m['coat'])[:, None] + L.sky(r3, .03) * ((.04 + .96 * (1 - nv2) ** 5) * m['coat'] * np.clip(col[:, 0] * 1.1, 0, 1))[:, None]
        img[q] = c
    return img.reshape(h // ss, ss, w // ss, ss, 3).mean((1, 3))


def tonemap(x, ev=0.0):
    """filmic curve close to the game's grade"""
    x = np.maximum(np.asarray(x, float) * 2.0 ** ev * 0.62, 0); y = (x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14); return (np.clip(np.where(y <= 0.0031308, y * 12.92, 1.055 * np.clip(y, 1e-9, 1) ** (1 / 2.4) - 0.055), 0, 1) * 255 + .5).astype(np.uint8)


def part(v, f, uv, mat, n=None, col=None, fuv=None):
    """vertices with their own uv, or fuv = uv indices per corner (vertices are split where uv differs)"""
    f = np.asarray(f)
    if fuv is not None:
        key = f.ravel().astype(np.int64) * (len(uv) + 1) + np.asarray(fuv).ravel(); u, inv = np.unique(key, return_inverse=True); vi, ui = u // (len(uv) + 1), u % (len(uv) + 1); nn = normals(np.asarray(v, float), tris(f)) if n is None else n; t = tris(inv.reshape(f.shape)); p = dict(v=np.asarray(v, float)[vi], t=t.astype(np.int32), n=nn[vi], uv=np.asarray(uv)[ui], mat=mat, src=vi)
        if col is not None: p['col'] = col[vi]
    else:
        p = dict(v=np.asarray(v, float), t=tris(f).astype(np.int32), uv=np.asarray(uv, float), mat=mat); p['n'] = normals(p['v'], p['t']) if n is None else n
        if col is not None: p['col'] = col
    p['tan'] = tangents(p['v'], p['n'], p['uv'], p['t']); return p
