"""Preview renderer for the shipped files. It does what the game does to a .glb: mirrors X, turns the winding, flips v, works out tangents, culls back
faces, reads the material packs and follows Lit.shader (occlusion, dust, mud) under an evening sky. What reads correctly here reads correctly in the game.

    look.py <model|file.glb>[@x,y,z,yaw][+another...] <out.jpg> [views] [--lod 0] [--mode final|clay|ao|dirt|wet|wind|normal|wire|uv] [--res 960x540] [--ss 2] [--light dusk|day|flat] [--spread 1.3] [--hide a,b] [--only a,b] [--wet 0.6]

views: blank-separated "azimuth,elevation[,zoom[,x,y,z]]" in engine axes: azimuth 0 looks at the front (+Z), 90 at the right side (+X); zoom 1 fits the model."""
import json, os, sys
os.environ.setdefault('OMP_NUM_THREADS', '2'); os.environ.setdefault('OPENBLAS_NUM_THREADS', '2')
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import rays, glb
RES = os.path.normpath(os.path.join(HERE, '../../../../unity/PrairieStatic/Assets/PrairieStatic/Resources')); TEXDIRS = [d for d in os.environ.get('PS_TEX', '').split(':') if d] + [os.path.join(RES, 'Textures')]; PACKDIRS = [d for d in os.environ.get('PS_PACKS', '').split(':') if d] + [os.path.join(RES, 'Data', 'Materials')]
F = np.float32
def lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4).astype(F)
def srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)
def unit(a): return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), 1e-12)
def dot(a, b): return np.einsum('...i,...i->...', a, b)

# ---------------------------------------------------------------- materials
_tex = {}
def texture(name, srgb_=False):
    """Mip chain, linear floats."""
    if name in _tex: return _tex[name]
    r = None
    for d in TEXDIRS:
        for e in ('.png', '.jpg'):
            p = os.path.join(d, name + e)
            if r is None and os.path.exists(p):
                im = Image.open(p); im = im if im.mode in ('RGB', 'RGBA') else im.convert('RGB'); a = np.asarray(im, F) / 255
                if srgb_: a = np.concatenate([lin(a[..., :3]), a[..., 3:]], -1)
                r = [a]
                while min(r[-1].shape[:2]) > 1: q = r[-1]; r.append(q.reshape(q.shape[0] // 2, 2, q.shape[1] // 2, 2, -1).mean((1, 3)))
    if r is None: print('missing texture', name)
    _tex[name] = r; return r
def fetch(mips, uv, lod):
    lod = np.clip(lod, 0, len(mips) - 1); l0 = np.floor(lod).astype(int); out = 0
    for k in (0, 1):
        l = np.minimum(l0 + k, len(mips) - 1); w = (lod - l0) if k else 1 - (lod - l0); acc = np.zeros((len(uv), mips[0].shape[2]), F)
        for q in np.unique(l):
            s = l == q; m = mips[q]; h, wd = m.shape[:2]; x = uv[s, 0] * wd - .5; y = (1 - uv[s, 1]) * h - .5; x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int); fx, fy = (x - x0)[:, None], (y - y0)[:, None]; acc[s] = (m[y0 % h, x0 % wd] * (1 - fx) + m[y0 % h, (x0 + 1) % wd] * fx) * (1 - fy) + (m[(y0 + 1) % h, x0 % wd] * (1 - fx) + m[(y0 + 1) % h, (x0 + 1) % wd] * fx) * fy
        out = out + acc * w[:, None]
    return out
def library():
    lib = {}
    for d in PACKDIRS:
        for f in sorted(os.listdir(d)) if os.path.isdir(d) else []:
            if f.endswith('.json'):
                for k, v in json.load(open(os.path.join(d, f)))['materials'].items(): lib.setdefault(k, v)
    return lib

# ---------------------------------------------------------------- light
class Light:
    def __init__(s, kind='dusk'):
        az, el = {'dusk': (286, 7), 'day': (240, 48), 'flat': (300, 60)}[kind]; a, e = np.radians(az), np.radians(el); s.kind = kind; s.dir = np.array([np.sin(a) * np.cos(e), np.sin(e), np.cos(a) * np.cos(e)], F); s.sun = np.array({'dusk': (2.6, 1.55, .80), 'day': (2.5, 2.35, 2.1), 'flat': (.9, .9, .9)}[kind], F)
        h, w = 64, 128; th = (np.arange(h) + .5) / h * np.pi; ph = (np.arange(w) + .5) / w * 2 * np.pi; t, p = np.meshgrid(th, ph, indexing='ij'); d = np.stack([np.sin(t) * np.sin(p), np.cos(t), np.sin(t) * np.cos(p)], -1); m = s.sky(d.reshape(-1, 3)).reshape(h, w, 3); wt = np.sin(t)[..., None] * (np.pi / h) * (2 * np.pi / w); s.sh = [(m * wt * b[..., None]).sum((0, 1)) for b in s._sh(d)]
        from scipy.ndimage import gaussian_filter
        s.env = [np.stack([gaussian_filter(m[..., c], (q, q * 1.3), mode=('nearest', 'wrap')) for c in range(3)], -1) if q else m for q in (0, 2, 4.5, 9, 16)]
    def sky(s, d):
        y = d[:, 1]
        if s.kind == 'dusk':
            toward = np.clip(dot(d, np.array([s.dir[0], 0, s.dir[2]], F) / np.hypot(s.dir[0], s.dir[2])), -1, 1) * .5 + .5; x = [-1, -.02, .0, .05, .13, .26, 1]; c = np.array([(.050, .044, .032), (.066, .058, .042), (.75, .47, .24), (.95, .60, .32), (.46, .38, .33), (.19, .205, .25), (.125, .15, .20)], F); r = np.stack([np.interp(y, x, c[:, i]) for i in range(3)], -1); return (r * (0.45 + 1.15 * toward ** 2)[:, None]).astype(F)
        c = np.array({'day': [(.16, .14, .11), (.17, .15, .115), (.62, .68, .75), (.34, .46, .66)], 'flat': [(.35, .34, .33), (.36, .35, .34), (.75, .75, .76), (.95, .95, .97)]}[s.kind], F); return np.stack([np.interp(y, [-1, -.02, .03, 1], c[:, i]) for i in range(3)], -1).astype(F)
    def _sh(s, d): x, y, z = d[..., 0], d[..., 1], d[..., 2]; return [0.282095 + 0 * x, .488603 * y, .488603 * z, .488603 * x, 1.092548 * x * y, 1.092548 * y * z, .315392 * (3 * z * z - 1), 1.092548 * x * z, .546274 * (x * x - y * y)]
    def irradiance(s, n): k = [1, 2 / 3, 2 / 3, 2 / 3] + [1 / 4] * 5; return np.maximum(sum((b * a)[:, None] * c for b, a, c in zip(s._sh(n), k, s.sh)), 0).astype(F)
    def mirror(s, d, rough):
        l = np.clip(rough ** 1.0 * 5.2, 0, 3.999); i = l.astype(int); f = (l - i)[:, None]; h, w = 64, 128; y = np.clip(np.arccos(np.clip(d[:, 1], -1, 1)) / np.pi * h - .5, 0, h - 1.001); x = (np.arctan2(d[:, 0], d[:, 2]) / (2 * np.pi) % 1) * w - .5; y0 = y.astype(int); x0 = np.floor(x).astype(int); fy, fx = (y - y0)[:, None], (x - x0)[:, None]; e = np.stack(s.env)
        g = lambda q: (e[q, y0, x0 % w] * (1 - fx) + e[q, y0, (x0 + 1) % w] * fx) * (1 - fy) + (e[q, y0 + 1, x0 % w] * (1 - fx) + e[q, y0 + 1, (x0 + 1) % w] * fx) * fy; return g(i) * (1 - f) + g(i + 1) * f

# ---------------------------------------------------------------- the model as the engine holds it
class Scene:
    def __init__(s, items, lod=0, hide=(), only=()):
        """items: [(path, offset, yaw)]; yaw in degrees as the engine turns it"""
        s.lib = library(); V, N, U, C, T, M, f0 = [], [], [], [], [], [], 0; F_ = []; s.mats = []; s.world = {}
        for path, off, yaw in items:
            prims, world, last = glb.read(path); cy_, sy_ = np.cos(np.radians(yaw)), np.sin(np.radians(yaw)); Ry = np.array([[cy_, 0, sy_], [0, 1, 0], [-sy_, 0, cy_]]); s.world.update({k: Ry @ (m[:3, 3] * [-1, 1, 1]) + off for k, m in world.items()})
            for p in glb.level(prims, last, lod):
                if any(h and any(h in q for q in p['path']) for h in hide) or (only and not any(any(h in q for q in p['path']) for h in only)): continue
                v = (p['v'] * [-1, 1, 1]) @ Ry.T + off; n = (p['n'] * [-1, 1, 1]) @ Ry.T; f = p['f'][:, [0, 2, 1]]
                if p['mat'] not in s.mats: s.mats.append(p['mat'])
                V.append(v); N.append(n); U.append(p['uv']); C.append(p['c']); T.append(tangents(v, n, p['uv'], f)); F_.append(f + f0); M.append(np.full(len(f), s.mats.index(p['mat']))); f0 += len(v)
        s.v, s.n, s.uv, s.c, s.t, s.f, s.m = np.concatenate(V), np.concatenate(N), np.concatenate(U), np.concatenate(C), np.concatenate(T), np.concatenate(F_), np.concatenate(M); s.lo, s.hi = s.v.min(0), s.v.max(0); s.entry = [s.lib.get(m) for m in s.mats]
        for m, e in zip(s.mats, s.entry):
            if e is None: print('no material', m)
        s.glass = np.array([bool(e) and e.get('shader') == 'Glass' for e in s.entry]); s.two = np.array([bool(e) and (bool(e.get('doubleSided')) or e.get('cutoff', 0) > 0) for e in s.entry]); s.cut = np.array([(e or {}).get('cutoff', 0) if (e or {}).get('shader', 'Lit') in ('Lit', 'Foliage') else 0 for e in s.entry], float)
        s.solid = np.where(~s.glass[s.m])[0]; s.clear = np.where(s.glass[s.m])[0]; s.bvh = rays.Bvh(s.v, s.f[s.solid]); s.bvg = rays.Bvh(s.v, s.f[s.clear]) if len(s.clear) else None
        e1, e2 = s.v[s.f[:, 1]] - s.v[s.f[:, 0]], s.v[s.f[:, 2]] - s.v[s.f[:, 0]]; s.fn = np.cross(e1, e2); s.area = np.linalg.norm(s.fn, axis=1); s.fn = s.fn / np.maximum(s.area, 1e-12)[:, None]; d1, d2 = s.uv[s.f[:, 1]] - s.uv[s.f[:, 0]], s.uv[s.f[:, 2]] - s.uv[s.f[:, 0]]; s.dens = np.sqrt(np.abs(d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]) / np.maximum(s.area, 1e-12))
    def cast(s, o, d, bvh, ids):
        """First visible hit: skips culled back faces and holes."""
        n = len(o); tri = np.full(n, -1); T = np.full(n, np.inf); B = np.zeros((n, 2)); live = np.arange(n); base = np.zeros(n)
        for _ in range(10):
            if not len(live): break
            h, t, uv = bvh.hit(o[live] + d[live] * base[live, None], d[live]); ok = h >= 0; live, h, t, uv = live[ok], ids[h[ok]], t[ok], uv[ok]; back = dot(s.fn[h], d[live]) > 0; skip = back & ~s.two[s.m[h]]
            for k in np.where(s.cut > 0)[0]:
                q = (s.m[h] == k) & ~skip
                if q.any():
                    e = s.entry[k]; mips = texture(e['albedo'], True); w = np.column_stack([1 - uv[q].sum(1), uv[q]]); st = np.einsum('ij,ijk->ik', w, s.uv[s.f[h[q]]]) * e.get('tiling', [1, 1]); a = fetch(mips, st, np.zeros(len(st))); skip[np.where(q)[0]] |= a[:, 3] < s.cut[k] if a.shape[1] > 3 else False
            fin = ~skip; g = live[fin]; tri[g] = h[fin]; T[g] = base[g] + t[fin]; B[g] = uv[fin]; live, t = live[skip], t[skip]; base[live] += t + 1e-4
        return tri, T, B
def tangents(p, n, uv, f):
    e1, e2 = p[f[:, 1]] - p[f[:, 0]], p[f[:, 2]] - p[f[:, 0]]; d1, d2 = uv[f[:, 1]] - uv[f[:, 0]], uv[f[:, 2]] - uv[f[:, 0]]; det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]; ok = np.abs(det) > 1e-14; r = np.where(ok, 1 / np.where(ok, det, 1), 0)[:, None]; su = (e1 * d2[:, 1:] - e2 * d1[:, 1:]) * r; sv = (e2 * d1[:, :1] - e1 * d2[:, :1]) * r; u, v = np.zeros_like(p), np.zeros_like(p)
    for k in range(3): np.add.at(u, f[:, k], su); np.add.at(v, f[:, k], sv)
    t = u - n * dot(n, u)[:, None]; l = np.linalg.norm(t, axis=1); bad = l < 1e-12; t[bad] = np.cross(np.where(np.abs(n[bad, 1:2]) < .99, [[0, 1.0, 0]], [[1.0, 0, 0]]), n[bad]); t = unit(t); return np.column_stack([t, np.where(dot(np.cross(n, t), v) < 0, -1.0, 1.0)])

def render(sc, cam, res, light, mode='final', ss=1, wet=0.0, ground=True, exposure=1.0):
    W, H = res[0] * ss, res[1] * ss; pos, tgt, fov = np.asarray(cam[0], float), np.asarray(cam[1], float), cam[2]; fw = unit(tgt - pos); right = unit(np.cross((0, 1.0, 0), fw)); up = np.cross(fw, right); k = np.tan(np.radians(fov) / 2); x, y = np.meshgrid((np.arange(W) + .5) / W * 2 - 1, 1 - (np.arange(H) + .5) / H * 2); d = unit(fw + (x[..., None] * right * k * W / H + y[..., None] * up * k)).reshape(-1, 3); o = np.broadcast_to(pos, d.shape); px = 2 * k / H
    tri, t, b = sc.cast(o, d, sc.bvh, sc.solid); img = light.sky(d) if mode == 'final' else np.full((len(d), 3), .22, F); tg = np.where(d[:, 1] < -1e-6, -pos[1] / np.minimum(d[:, 1], -1e-6), np.inf); g = ground & (tg < t) & (tg < 400) & (pos[1] > 0); tri[g] = -1; hit = np.where(tri >= 0)[0]
    if g.any() and mode in ('final', 'clay'): img[g] = floor(sc, o[g] + d[g] * tg[g, None], light, tg[g], g.reshape(H, W))
    if len(hit): img[hit] = shade(sc, tri[hit], b[hit], t[hit], o[hit], d[hit], light, mode, px, wet)
    if sc.bvg is not None and mode == 'final':
        tg2 = np.where(g, tg, t); gt, tt, gb = sc.cast(o, d, sc.bvg, sc.clear); q = np.where((gt >= 0) & (tt < tg2))[0]
        if len(q): img[q] = pane(sc, gt[q], gb[q], d[q], light, img[q], tt[q], px)
    img = img.reshape(H, W, 3) * (exposure if mode == 'final' else 1); img = img.reshape(res[1], ss, res[0], ss, 3).mean((1, 3)) if ss > 1 else img
    if mode in ('final', 'clay'): c = np.maximum(img, 0) * 1.05; img = c * (2.51 * c + .03) / (c * (2.43 * c + .59) + .14)
    return Image.fromarray((srgb(img) * 255 + .5).astype(np.uint8))

def floor(sc, p, light, dist, mask):
    from kit import noise3
    n = np.tile([0, 1.0, 0], (len(p), 1)); near = np.linalg.norm(p - np.clip(p, sc.lo, sc.hi), axis=1) < 1.5 * np.linalg.norm(sc.hi - sc.lo); ao = np.ones(len(p)); i = np.where(near)[0]
    if len(i):
        r = float(np.clip(.35 * np.linalg.norm(sc.hi - sc.lo), .15, 1.6)); st = max(1, len(i) // 60000); s = i[::st]; a, _ = sc.bvh.ao(p[s], n[s], 24, r, 1e-3, 1.0)
        from scipy.spatial import cKDTree
        dd, j = cKDTree(p[s][:, [0, 2]]).query(p[i][:, [0, 2]], k=3 if len(s) > 3 else 1); ao[i] = a[j].mean(1) if j.ndim > 1 else a[j]
    sh = np.zeros(len(p), bool); sh[i] = sc.bvh.any(p[i] + [0, .002, 0], np.tile(light.dir, (len(i), 1))); base = np.array((.165, .140, .100), F) * (1 + .22 * noise3(p * 3.3, 1) + .22 * noise3(p * 19, 2) * np.exp(-dist / 25))[:, None]; e = light.irradiance(n) * ao[:, None] + light.sun * max(light.dir[1], 0) * (1 - sh)[:, None]; return base * e

def shade(sc, tri, b, t, o, d, light, mode, px, wet):
    f = sc.f[tri]; w = np.column_stack([1 - b.sum(1), b]); mixv = lambda a: np.einsum('ij,ijk->ik', w, a[f]); P = o + d * t[:, None]; N = unit(mixv(sc.n)); Tn = mixv(sc.t); C = mixv(sc.c); uv = mixv(sc.uv); mid = sc.m[tri]; back = dot(sc.fn[tri], d) > 0; N = np.where((back & sc.two[mid])[:, None], -N, N)
    if mode in ('ao', 'dirt', 'wet', 'wind'): return np.repeat(C[:, {'ao': 0, 'dirt': 1, 'wet': 2, 'wind': 3}[mode]][:, None], 3, 1).astype(F)
    if mode == 'normal': return (N * .5 + .5).astype(F) ** 2.2
    if mode == 'uv': q = np.floor(uv * (8 if True else 1)).astype(int); return np.where(((q[:, 0] + q[:, 1]) % 2)[:, None] > 0, [[.7, .3, .1]], [[.1, .3, .6]]).astype(F) * (.4 + .6 * np.abs(dot(N, d)))[:, None]
    n = len(P); alb = np.full((n, 3), .42, F); met = np.zeros(n, F); smo = np.full(n, .35, F); occ = C[:, 0].astype(F); em = np.zeros((n, 3), F); trans = np.zeros((n, 3), F); refl = np.full(n, .04, F); hmap = np.full(n, .5, F); Nn = N.copy(); dust, mud, por = np.zeros(n, F), np.zeros(n, F), np.full(n, .3, F); resp = np.ones(n, F)
    if mode not in ('clay', 'wire'):
        for k in np.unique(mid):
            e = sc.entry[k]; q = np.where(mid == k)[0]
            if e is None: alb[q] = (1, 0, 1); continue
            st = uv[q] * e.get('tiling', [1, 1]); col = np.array(e.get('color', [1, 1, 1, 1]), F); foot = t[q] * px / np.sqrt(np.clip(np.abs(dot(N[q], d[q])), .08, 1)) * sc.dens[tri[q]] * np.sqrt(np.prod(e.get('tiling', [1, 1]))); a = texture(e.get('albedo'), True) if e.get('albedo') else None; nm = texture(e['normal']) if e.get('normal') else None; mk = texture(e['mask']) if e.get('mask') else None
            lod = lambda mp: np.log2(np.maximum(foot * np.sqrt(mp[0].shape[0] * mp[0].shape[1]), 1e-6)); alb[q] = col[:3] * (fetch(a, st, lod(a))[:, :3] if a else 1); M = fetch(mk, st, lod(mk)) if mk else np.ones((len(q), 4), F); M = M if M.shape[1] == 4 else np.column_stack([M, np.ones(len(M))]); met[q] = M[:, 0] * e.get('metallic', 1.0 if mk else 0.0); smo[q] = M[:, 3] * e.get('smoothness', 1.0 if mk else .35); occ[q] *= 1 + (M[:, 1] - 1) * e.get('occlusion', 1.0); hmap[q] = M[:, 2]; fl = e.get('floats', {}); refl[q] = fl.get('_Reflectance', .04); dust[q] = fl.get('_Dust', 0); mud[q] = fl.get('_Mud', 0); por[q] = fl.get('_Porosity', .3); resp[q] = e.get('wetness', 1.0); em[q] = np.array(e.get('emission', [0, 0, 0]), F)[:3]
            if nm:
                m3 = fetch(nm, st, lod(nm))[:, :3] * 2 - 1; m3[:, :2] *= e.get('normalScale', 1.0); T3 = Tn[q, :3]; B3 = np.cross(N[q], T3) * Tn[q, 3:4]; Nn[q] = unit(m3[:, :1] * T3 + m3[:, 1:2] * B3 + np.maximum(m3[:, 2:3], .05) * N[q])
        a = np.clip(dust * (.6 + .8 * C[:, 1]) * (.55 + .6 * np.clip(N[:, 1], 0, 1) + .35 * (1 - occ)), 0, 1)[:, None]; alb = alb + (np.array((.55, .45, .34), F) - alb) * a; met = met * (1 - a[:, 0]); smo = smo + (.12 - smo) * np.sqrt(a[:, 0])
        a = np.clip((mud * (.4 + 1.2 * C[:, 1]) * 1.6 - (1 - hmap)) * 3, 0, 1)[:, None] * (mud > 0)[:, None]; alb = alb + (np.array((.32, .23, .16), F) - alb) * a; met = met * (1 - a[:, 0]); smo = smo + (.15 - smo) * a[:, 0]
        if wet > 0: film = wet * resp * (.85 + .3 * C[:, 2]); so = np.clip(film * 2.2, 0, 1) * (1 - met); wa = alb * .49 / (1 - .475 * alb) * (1 - .25 * por)[:, None]; alb = alb + (wa - alb) * (so * np.clip(por * 2, 0, 1))[:, None]; sh = np.clip((film - .25 + .35 * (.5 - hmap)) * 1.8, 0, 1); smo = smo + (np.maximum(smo, .86) - smo) * sh * (1 - .2 * por)
    V = -d; nov = np.clip(np.abs(dot(Nn, V)), .02, 1); rough = 1 - smo; al = np.maximum(rough ** 2, .0045); f0 = refl[:, None] * (1 - met[:, None]) + alb * met[:, None]; e5 = (1 - nov) ** 5 / (1 + 6 * rough ** 2); r2 = rough ** 2; allm = 1 - r2 * nov * (.35 + .75 * r2) / (nov + .12 + .12 * r2); mir = np.clip(f0 * (allm - e5)[:, None] + e5[:, None], 0, 1); dif = alb * (1 - met)[:, None] * (1 - mir.max(1))[:, None]
    col = dif * light.irradiance(Nn) * np.maximum(occ, (occ * .9 + .1 * alb.max(1)) * occ)[:, None]; R = 2 * dot(Nn, V)[:, None] * Nn - V; so = np.clip((nov + occ) ** np.exp2(-16 * rough - 1) - 1 + occ, 0, 1) * np.clip(1 + 1.2 * dot(R, N), 0, 1) ** 2; col = col + light.mirror(R, rough) * mir * so[:, None]
    L = np.tile(light.dir, (n, 1)); nl = np.clip(dot(Nn, L), 0, 1); lit = (nl > 0) & (dot(N, L) > -.05); sh = np.ones(n); i = np.where(lit)[0]
    if len(i): r = np.random.default_rng(1).normal(0, .009, (len(i), 3)); sh[i] = ~sc.bvh.any(P[i] + N[i] * .004, unit(L[i] + r))
    Hh = unit(L + V); nh, lh = np.clip(dot(Nn, Hh), 0, 1), np.clip(dot(L, Hh), 0, 1); a2 = al * al; D = a2 / ((nh * a2 - nh) * nh + 1) ** 2; vis = .5 / np.maximum((2 * nl * nov) * (1 - al) + (nl + nov) * al, 1e-4); Fr = f0 + (1 - f0) * (1 - lh)[:, None] ** 5; col = col + light.sun * (sh * nl)[:, None] * (dif + Fr * np.minimum(D * vis, 60)[:, None])
    if mode == 'wire': bw = np.min(w * (2 * sc.area[tri] / 1)[:, None] / np.maximum(np.stack([np.linalg.norm(sc.v[f[:, 2]] - sc.v[f[:, 1]], axis=1), np.linalg.norm(sc.v[f[:, 0]] - sc.v[f[:, 2]], axis=1), np.linalg.norm(sc.v[f[:, 1]] - sc.v[f[:, 0]], axis=1)], 1), 1e-9), axis=1) / (t * px); col = np.where((bw < 1.0)[:, None], [[.02, .05, .3]], col)
    return (col + em).astype(F)
def pane(sc, tri, b, d, light, behind, t, px):
    f = sc.f[tri]; w = np.column_stack([1 - b.sum(1), b]); N = unit(np.einsum('ij,ijk->ik', w, sc.n[f])); uv = np.einsum('ij,ijk->ik', w, sc.uv[f]); N = np.where((dot(N, d) > 0)[:, None], -N, N); nov = np.clip(-dot(N, d), .02, 1); fr = .04 + .96 * (1 - nov) ** 5; R = d + 2 * nov[:, None] * N; out = behind.copy()
    for k in np.unique(sc.m[tri]):
        e = sc.entry[k]; q = sc.m[tri] == k; c = np.array(e.get('color', [.8, .9, .9, .2]), F); a = np.full(q.sum(), c[3]); dc = np.zeros((q.sum(), 3), F)
        if e.get('albedo'): m = texture(e['albedo'], True); s = fetch(m, uv[q] * e.get('tiling', [1, 1]), np.zeros(q.sum())); dc = s[:, :3]; dirt = s[:, 3] if s.shape[1] > 3 else 0 * a; out[q] = behind[q] * c[:3] * (1 - dirt)[:, None] + dc * dirt[:, None] * light.irradiance(N[q])
        else: out[q] = behind[q] * (1 - a[:, None] * (1 - c[:3]))
        out[q] = out[q] * (1 - fr[q, None]) + light.mirror(R[q], np.full(q.sum(), .06)) * fr[q, None]
    return out

def camera(sc, spec, fov=28, aspect=16 / 9):
    q = [float(x) for x in spec.split(',')]; az, el = np.radians(q[0]), np.radians(q[1]); zoom = q[2] if len(q) > 2 else 1.0; c = np.array(q[3:6]) if len(q) > 5 else .5 * (sc.lo + sc.hi); dr = np.array([np.sin(az) * np.cos(el), np.sin(el), np.cos(az) * np.cos(el)]); fw = -dr; right = unit(np.cross((0, 1.0, 0), fw)) if abs(fw[1]) < .999 else np.array([1.0, 0, 0]); up = np.cross(fw, right); corners = np.array([[x, y, z] for x in (sc.lo[0], sc.hi[0]) for y in (sc.lo[1], sc.hi[1]) for z in (sc.lo[2], sc.hi[2])]) - .5 * (sc.lo + sc.hi); k = np.tan(np.radians(fov) / 2)
    dist = max(max(abs(p @ up) / k, abs(p @ right) / (k * aspect)) + p @ dr for p in corners) * 1.08 / zoom; pos = c + dr * dist; pos[1] = max(pos[1], .12); return pos, c, fov

def main(argv):
    import argparse, time
    argv = [' ' + q if q[:1] == '-' and q[1:2].isdigit() else q for q in argv]
    a = argparse.ArgumentParser(); a.add_argument('model'); a.add_argument('out'); a.add_argument('views', nargs='*', default=['30,12']); a.add_argument('--lod', type=int, default=0); a.add_argument('--mode', default='final'); a.add_argument('--res', default='960x540'); a.add_argument('--ss', type=int, default=1); a.add_argument('--light', default='dusk'); a.add_argument('--hide', default=''); a.add_argument('--only', default=''); a.add_argument('--wet', type=float, default=0); a.add_argument('--spread', type=float, default=0); a.add_argument('--cols', type=int, default=0); a.add_argument('--exposure', type=float, default=1.45); a.add_argument('--fov', type=float, default=28); a.add_argument('--noground', action='store_true')
    a = a.parse_intermixed_args(argv); res = tuple(int(x) for x in a.res.split('x')); paths = []; ats = []
    for m in a.model.split('+'):
        m, _, at = m.partition('@'); at = [float(q) for q in at.split(',')] if at else None; ats.append(at); paths.append(m if os.path.exists(m) else next((p for d in os.environ.get('PS_MODELS', '').split(':') + [os.path.join(RES, 'Models')] for p in [os.path.join(d, m + '.glb.bytes')] if d and os.path.exists(p)), m))
    t = time.time(); items = [(p, np.array([(i - (len(paths) - 1) / 2) * a.spread, 0, 0]) if q is None else np.array((q + [0, 0, 0])[:3]), q[3] if q and len(q) > 3 else 0.0) for i, (p, q) in enumerate(zip(paths, ats))]; tiles = []; sc = None; key = None
    for v in a.views:
        v, *opt = v.split(':'); lod, mode, light = a.lod, a.mode, a.light         # per view: "30,12:lod1:clay:day"
        for q in opt: lod, mode, light = (int(q[3:]) if q.startswith('lod') else lod), (q if not q.startswith('lod') and q not in ('dusk', 'day', 'flat') else mode), (q if q in ('dusk', 'day', 'flat') else light)
        if key != lod: sc = Scene(items, lod, [h for h in a.hide.split(',') if h], [h for h in a.only.split(',') if h]); key = lod
        tiles.append(render(sc, camera(sc, v, a.fov, res[0] / res[1]), res, Light(light), mode, a.ss, a.wet, not a.noground, a.exposure))
    n = len(tiles); c = a.cols or (1 if n == 1 else 2 if n <= 4 else 3); r = -(-n // c); im = Image.new('RGB', (res[0] * c, res[1] * r))
    for i, q in enumerate(tiles): im.paste(q, (i % c * res[0], i // c * res[1]))
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True); im.save(a.out, quality=90); print(f'{a.out} {im.size} {time.time() - t:.1f}s size', np.round(sc.hi - sc.lo, 3), 'tris', len(sc.f))
if __name__ == '__main__': main(sys.argv[1:])
