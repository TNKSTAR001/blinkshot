"""Packs the charts of a family of models into one atlas and paints it (paint.py). LOD1 and LOD2 get their own smaller charts, so every level samples
paint that was made for its own shape. Returns the uv mapping for glb.write."""
import os, time
import numpy as np
from scipy.spatial import cKDTree
import rays, paint
from kit import CHART, MATS, RECS, join, norm, sstep, rng
from paint import F, sat, mix, hexlin

LODK = (1.0, .5, .2, .15)
def tex_edges(m):
    """Sample points along convex sharp edges and free rims."""
    if not len(m.f): return np.zeros((0, 3))
    _, pid = np.unique(np.round(m.v / 1e-5).astype(np.int64), axis=0, return_inverse=True); pid = pid.reshape(-1); f = pid[m.f]; fn = m.fnorm(); ar = np.linalg.norm(fn, axis=1); fn = fn / np.maximum(ar, 1e-15)[:, None]; P = m.v[m.f]; n = len(f); a = f[:, [0, 1, 2]].ravel(); b = f[:, [1, 2, 0]].ravel(); fi = np.repeat(np.arange(n), 3); ka = np.tile([0, 1, 2], n); kb = np.tile([1, 2, 0], n)
    lo, hi = np.minimum(a, b), np.maximum(a, b); key = lo.astype(np.int64) * (pid.max() + 1) + hi; o = np.argsort(key, kind='stable'); ks = key[o]; st = np.concatenate([[True], ks[1:] != ks[:-1]]); idx = np.where(st)[0]; cnt = np.diff(np.concatenate([idx, [len(ks)]])); el = np.linalg.norm(P[fi, ka] - P[fi, kb], axis=1); h = ar[fi] / np.maximum(el, 1e-9); keep = []
    e1 = o[idx[cnt == 1]]; keep.append(e1); two = idx[cnt == 2]; i, j = o[two], o[two + 1]; c = np.einsum('ij,ij->i', fn[fi[i]], fn[fi[j]]); ang = np.arccos(np.clip(c, -1, 1)); cen = P.mean(1); convex = np.einsum('ij,ij->i', cen[fi[j]] - P[fi[i], ka[i]], fn[fi[i]]) < -1e-7
    na = m.n[m.f[fi[i], ka[i]]]; same = a[i] == a[j]; nb = m.n[m.f[fi[j], np.where(same, ka[j], kb[j])]]; hard = np.einsum('ij,ij->i', na, nb) < .985; ok = convex & (ang > np.radians(22)) & (hard | (ang / np.maximum(np.minimum(h[i], h[j]), 1e-5) > 60)); keep.append(i[ok]); e = np.concatenate(keep); A, B = P[fi[e], ka[e]], P[fi[e], kb[e]]; L = np.linalg.norm(B - A, axis=1); out = []
    k = np.maximum(1, np.ceil(L / .004)).astype(int); k = np.minimum(k, 1500); t = np.concatenate([np.linspace(0, 1, q + 1) for q in k]) if len(k) else np.zeros(0); r = np.repeat(np.arange(len(k)), k + 1); return A[r] + (B[r] - A[r]) * t[:, None] if len(k) else np.zeros((0, 3))

def layout(models, mat, size, pad=3):
    """{chart: (x, y, sx, sy, turned, u0, v0, u1)} in texels, and the density in texels per metre."""
    lo, hi, lod = {}, {}, {}
    for M in models:
        for k, n in M.nodes.items():
            for l, m in n.lods.items():
                q = np.where(m.m == MATS.index(mat))[0] if mat in MATS else []
                if not len(q): continue
                uv = m.uv[m.f[q]]; mn, mx = uv.min(1), uv.max(1); ch = m.ch[q]; o = np.argsort(ch, kind='stable'); u, s = np.unique(ch[o], return_index=True); a, b = np.minimum.reduceat(mn[o], s), np.maximum.reduceat(mx[o], s)
                for c, p, r in zip(u.tolist(), a, b): lo[c] = np.minimum(lo.get(c, p), p); hi[c] = np.maximum(hi.get(c, r), r); lod[c] = min(lod.get(c, 9), l)
    ids = np.array(sorted(lo)); A = np.array([lo[c] for c in ids]); B = np.array([hi[c] for c in ids]); w = np.array([CHART.get(int(c), 1.0) * LODK[lod[c]] for c in ids])[:, None]; D = B - A
    def fit(s):
        k = np.maximum(s * w, 1.6 / np.maximum(D, 1e-9)); k = np.minimum(k, (size - 2 * pad - 2) / np.maximum(D, 1e-9)); wh = np.ceil(D * k).astype(int) + 2 * pad; o = np.argsort(-wh.max(1) * 100000 - wh.min(1), kind='stable'); f, x, y, r = rays.pack(wh[o, 0], wh[o, 1], size, size); return f, o, x, y, r, k
    a, b = 1.0, 4000.0
    for _ in range(14):
        m = np.sqrt(a * b); a, b = (m, b) if fit(m)[0] == 0 else (a, m)
    f, o, x, y, r, k = fit(a); out = {}
    for i, q in enumerate(o): out[int(ids[q])] = (x[i] + pad, y[i] + pad, k[q, 0], k[q, 1], bool(r[i]), A[q, 0], A[q, 1], B[q, 0])
    return out, a

def place(lay, size, ch, uv):
    """Chart uvs (n, 2) with a chart per row -> atlas uvs."""
    t = np.array([lay[c] for c in ch.tolist()], float).reshape(-1, 8); u, v = (uv[:, 0] - t[:, 5]) * t[:, 2], (uv[:, 1] - t[:, 6]) * t[:, 3]; r = t[:, 4] > 0; x = np.where(r, v, u); y = np.where(r, (t[:, 7] - uv[:, 0]) * t[:, 2], v); return np.stack([(t[:, 0] + x) / size, (t[:, 1] + y) / size], 1)

def uvmapper(lay, mat, size):
    def fn(node, lod, m):
        if mat not in MATS: return m
        at = m.m == MATS.index(mat)
        if not at.any(): return m
        ch = np.where(at, m.ch, -1); key = m.f.ravel().astype(np.int64) * (ch.max() + 2) + np.repeat(ch + 1, 3); _, first, inv = np.unique(key, return_index=True, return_inverse=True); vi = m.f.ravel()[first]; c = np.repeat(ch, 3)[first]; q = m.copy(); q.f = inv.reshape(-1, 3)
        for k in ('v', 'n', 'uv', 'w', 'g'): setattr(q, k, getattr(m, k)[vi])
        s = c >= 0; q.uv[s] = place(lay, size, c[s], q.uv[s]); return q
    return fn

def streaks_of(M, p, n, seed):
    out = []; r = rng('st', M.name)
    for pts, k in M.sources:
        kind, ln, wd = k.get('kind', 'rust'), k.get('length', .35), k.get('width', .012); L = ln * r.uniform(.45, 1.3, len(pts)); W = wd * r.uniform(.6, 1.4, len(pts)); t = cKDTree(pts[:, [0, 2]]); dd, j = t.query(p[:, [0, 2]], k=min(4, len(pts)), distance_upper_bound=wd * 3.2); dd, j = dd.reshape(len(p), -1), j.reshape(len(p), -1); a = np.zeros(len(p), F)
        for c in range(j.shape[1]):
            ok = j[:, c] < len(pts); q = j[ok, c]; dy = pts[q, 1] - p[ok, 1]; f = np.clip(dy / L[q], 0, 1.2); a[ok] = np.maximum(a[ok], np.exp(-(dd[ok, c] / (W[q] * (1 + .8 * f))) ** 2) * sstep(-.006, .004, dy) * (1 - f).clip(0) ** .8 * k.get('amount', 1.0))
        out.append((kind, a * sat(.72 + .5 * paint.fbm3(p * (70, 5, 70), seed, 2)) * sat(1.3 - np.maximum(n[:, 1], 0) * 1.2)))
    return out

def bake(models, mat, stem, size, out, lib, seed=1, quiet=False, mask_div=2, quality=88):
    """Paints one atlas. Returns {model name: uvmap}."""
    t0 = time.time(); lay, dens = layout(models, mat, size); mid = MATS.index(mat) if mat in MATS else -1; H = W = size; tri_uv, tri_p, tri_n, tri_c, tri_r, tri_m, tri_l, tri_k, tri_u = [], [], [], [], [], [], [], [], []
    for i, M in enumerate(models):
        for k, n in M.nodes.items():
            for l, m in n.lods.items():
                q = np.where(m.m == mid)[0]
                if not len(q): continue
                f = m.f[q]; ch = np.repeat(m.ch[q], 3); uv = m.uv[f].reshape(-1, 2); tri_uv.append(place(lay, size, ch, uv).reshape(-1, 3, 2)); tri_u.append(uv.reshape(-1, 3, 2)); tri_p.append(m.v[f]); tri_n.append(m.n[f]); tri_c.append(m.ch[q]); tri_r.append(m.r[q]); tri_m.append(np.full(len(q), i)); tri_l.append(np.full(len(q), l)); tri_k.append(np.full(len(q), list(M.nodes).index(k)))
    tri_uv, tri_u, tri_p, tri_n = map(np.concatenate, (tri_uv, tri_u, tri_p, tri_n)); tri_c, tri_r, tri_m, tri_l, tri_k = map(np.concatenate, (tri_c, tri_r, tri_m, tri_l, tri_k)); o = np.argsort(tri_l, kind='stable'); tri_uv, tri_u, tri_p, tri_n, tri_c, tri_r, tri_m, tri_l, tri_k = (q[o] for q in (tri_uv, tri_u, tri_p, tri_n, tri_c, tri_r, tri_m, tri_l, tri_k))
    # half a texel of overhang so that thin charts are covered
    cen = tri_uv.mean(1, keepdims=True); d = tri_uv - cen; g = tri_uv + d / np.maximum(np.linalg.norm(d, axis=2, keepdims=True), 1e-9) * (.75 / size); ida, ba = rays.raster(tri_uv, W, H); idb, bb = rays.raster(g, W, H); use = ida < 0; ida[use] = idb[use]; ba[use] = bb[use]; flat = np.where(ida.ravel() >= 0)[0]; t = ida.ravel()[flat]; b = ba.reshape(-1, 3)[flat].astype(F)
    p = np.einsum('ij,ijk->ik', b, tri_p[t]).astype(F); n = norm(np.einsum('ij,ijk->ik', b, tri_n[t])).astype(F); uv = np.einsum('ij,ijk->ik', b, tri_u[t]).astype(F); N = len(flat); alb, nor, met, smo, hgt, occ = np.full((N, 3), .5, F), np.tile(np.array([0, 0, 1], F), (N, 1)), np.zeros(N, F), np.full(N, .3, F), np.zeros(N, F), np.ones(N, F); lodk = np.array(LODK)[tri_l[t]]; wgt = np.array([CHART.get(int(c), 1.0) for c in tri_c])[t]; px = dens * lodk * wgt
    if not quiet: print(f'  {stem}: {len(lay)} charts, {dens:.0f} px/m, {N / size / size:.0%} used, {time.time() - t0:.1f}s', flush=True)
    for i, M in enumerate(models):
        for l in range(M.levels):
            s = np.where((tri_m[t] == i) & (tri_l[t] == l))[0]
            if not len(s): continue
            whole = join([n_.lods[min(l, max(n_.lods))] for n_ in M.nodes.values() if n_.lods]); E = tex_edges(whole.sub(whole.m == mid)); e = np.full(len(s), .5, F)
            if len(E): e = np.minimum(cKDTree(E).query(p[s], distance_upper_bound=.03, workers=2)[0], .5).astype(F)
            bv = rays.Bvh(whole.v, whole.f); step = max(1, len(s) // (90000 if l == 0 else 12000)); q = s[::step]; ao, ins = bv.ao(p[q], n[q], 28 if l == 0 else 16, .10, .0008, 1.0, -1e9); ao = np.where(ins > .5, .35, ao); sm = min(3, len(q)); dd, j = cKDTree(np.column_stack([p[q], n[q] * .03])).query(np.column_stack([p[s], n[s] * .03]), k=sm, workers=2); dd, j = dd.reshape(len(s), -1), j.reshape(len(s), -1); w = 1 / (dd + 1e-4); a = (ao[j] * w).sum(1) / w.sum(1); sd = float(rng(M.name, seed).uniform(0, 50)); streak = streaks_of(M, p[s], n[s], seed)
            for r in np.unique(tri_r[t[s]]):
                z = np.where(tri_r[t[s]] == r)[0]; k = s[z]
                for dq in np.unique(px[k]):
                    z2 = z[px[k] == dq]; k2 = s[z2]; c = paint.Ctx(p=p[k2].astype(float), n=n[k2], uv=uv[k2].astype(float), e=e[z2], ao=a[z2].astype(F), y=p[k2, 1] - (M.ground or 0), seed=sd + 3.1 * r, dens=dq, dusty=M.dust, streaks=[(kk, v[z2]) for kk, v in streak], node=tri_k[t[k2]]); q = paint.recipe_for(RECS[r], lib)(c); alb[k2], met[k2], smo[k2], hgt[k2] = q['a'], q['m'], q['s'], q['h']; occ[k2] = .35 + .65 * c.ao
                    if 'n' in q: nor[k2] = q['n']
            for a_, kw in M.stamps: stamp(M, s, p, n, alb, smo, met, hgt, occ, *a_, **kw)
            for a_, kw in M.decals: decal(M, s, p, n, e, alb, smo, met, hgt, tri_k[t], *a_, **kw)
        if not quiet: print(f'    {M.name} {time.time() - t0:.1f}s', flush=True)
    # height to normal, never across charts
    full = lambda v, w=None: _full(v, flat, H, W, w); hm, cm, sx = full(hgt), np.full(H * W, -1, np.int64), full(px); cm[flat] = tri_c[t]; cm = cm.reshape(H, W); gx, gy = np.zeros((H, W), F), np.zeros((H, W), F)
    for ax, g in ((1, gx), (0, gy)):
        for s_ in (-1, 1): nb = np.roll(hm, -s_, ax); ok = np.roll(cm, -s_, ax) == cm; g += np.where(ok, (nb - hm) * s_, 0) * .5
    sl = np.stack([-gx.ravel()[flat] * px, gy.ravel()[flat] * px, np.ones(N, F)], 1); turn = np.array([lay[int(c)][4] for c in tri_c])[t]; nr = np.where(turn[:, None], np.stack([nor[:, 1], -nor[:, 0], nor[:, 2]], 1), nor); nn = norm(np.stack([sl[:, 0] + nr[:, 0] / np.maximum(nr[:, 2], .3), sl[:, 1] + nr[:, 1] / np.maximum(nr[:, 2], .3), np.ones(N, F)], 1))
    from PIL import Image
    src = rays.dilate((ida >= 0), 24).ravel(); src[src < 0] = flat[0]; put = lambda v, c: _full(v, flat, H, W, c).reshape(H * W, -1)[src].reshape(H, W, -1); os.makedirs(out, exist_ok=True); S = lambda a: np.clip(np.where(a <= .0031308, a * 12.92, 1.055 * np.maximum(a, 1e-9) ** (1 / 2.4) - .055), 0, 1)
    Image.fromarray((S(put(alb, 3)) * 255 + .5).astype(np.uint8)).save(f'{out}/{stem}_a.jpg', quality=quality, subsampling=1); Image.fromarray(((put(nn, 3) * .5 + .5) * 255 + .5).clip(0, 255).astype(np.uint8)).save(f'{out}/{stem}_n.jpg', quality=quality - 2, subsampling=0); hh = hgt - hgt.min(); mk = put(np.stack([sat(met), sat(occ), sat(.5 + hgt / .0016), sat(smo)], 1), 4); q = size // mask_div; mk = mk.reshape(q, mask_div, q, mask_div, 4).mean((1, 3)); lv = np.array([15, 31, 15, 63]); mk = np.rint(mk * lv) / lv; Image.fromarray((mk * 255 + .5).astype(np.uint8)).save(f'{out}/{stem}_m.png', optimize=True)
    if not quiet: print(f'  {stem}: done {time.time() - t0:.1f}s, ' + ', '.join(f"{e} {os.path.getsize(f'{out}/{stem}_{e}') / 1e6:.2f} MB" for e in ('a.jpg', 'n.jpg', 'm.png')), flush=True)
    m_ = uvmapper(lay, mat, size); return {M.name: m_ for M in models}
def _full(v, flat, H, W, c=None):
    r = np.zeros((H * W,) + ((c,) if c else ()), F); r[flat] = v; return r.reshape((H, W, c) if c else (H, W))

def decal(M, s, p, n, e, alb, smo, met, hgt, node, picture, c, nrm, up, w, h, depth=.04, nodes=None, opacity=1.0, worn=.35, gloss=None, height=0.0, metal=0.0, facing=.35, seed=0):
    """Projects an RGBA picture (PIL) onto the paint. Reads left to right for someone looking at it from outside."""
    nrm = norm(np.asarray(nrm, float)); up = np.asarray(up, float); up = norm(up - nrm * (up @ nrm)); right = np.cross(up, nrm); d = p[s] - np.asarray(c, F); x, y, z = d @ right.astype(F) / w + .5, d @ up.astype(F) / h + .5, d @ nrm.astype(F); ok = (x > 0) & (x < 1) & (y > 0) & (y < 1) & (np.abs(z) < depth) & (n[s] @ nrm.astype(F) > facing)
    if nodes is not None: ids = [list(M.nodes).index(k) for k in nodes]; ok &= np.isin(node[s], ids)
    k = np.where(ok)[0]
    if not len(k): return
    from look import fetch
    im = np.asarray(picture.convert('RGBA'), F) / 255; im = np.concatenate([paint.lin(im[..., :3]), im[..., 3:]], -1); im[..., :3] *= im[..., 3:]; mips = [im]
    while min(mips[-1].shape[:2]) > 3: q = mips[-1]; q = q[:q.shape[0] // 2 * 2, :q.shape[1] // 2 * 2]; mips.append(q.reshape(q.shape[0] // 2, 2, q.shape[1] // 2, 2, 4).mean((1, 3)))
    ar = np.sqrt(w * h / len(k)); ppm = im.shape[1] / w; lod = np.full(len(k), max(0, np.log2(max(ar * ppm, 1e-3)))); v = fetch(mips, np.column_stack([np.clip(x[k], .002, .998), np.clip(y[k], .002, .998)]), lod); a = v[:, 3] * opacity; rgb = v[:, :3] / np.maximum(v[:, 3:], 1e-4); i = s[k]
    if worn > 0: q = paint.fbm3(p[i].astype(float) * 38 + seed, 5, 3) + .45 * paint.fbm3(p[i].astype(float) * 5 + seed, 6, 2); a = a * (1 - sstep(1.0 - 1.1 * worn, 1.25 - 1.1 * worn, q) * .9) * sstep(0, .004 + .004 * worn, e[k] + .003)
    alb[i] = mix(alb[i], rgb * (.86 + .14 * np.clip(alb[i].mean(1, keepdims=True) * 4, 0, 1)), a * .93); hgt[i] += height * a
    if gloss is not None: smo[i] = mix(smo[i], np.full(len(i), gloss, F), a * .8)
    met[i] = met[i] * (1 - a) + metal * a

def stamp(M, s, p, n, alb, smo, met, hgt, occ, pts, kind='seam', r=.004, depth=None, colour=None, facing=None, amount=1.0, closed=False):
    """Lines pressed into or laid on the surface: seam, weld, groove, dent, bead, scuff. pts is a polyline, or a list of them."""
    lines = pts if isinstance(pts, list) else [pts]; q = []
    for l in lines:
        l = np.asarray(l, float).reshape(-1, 3); l = np.vstack([l, l[:1]]) if closed else l
        if len(l) == 1: q.append(l); continue
        for a, b in zip(l[:-1], l[1:]): k = max(1, int(np.ceil(np.linalg.norm(b - a) / max(r * .5, .002)))); q.append(a + (b - a) * np.linspace(0, 1, k, endpoint=False)[:, None])
        q.append(l[-1:])
    q = np.concatenate(q); d, _ = cKDTree(q).query(p[s], distance_upper_bound=r * 2.2, workers=2); k = np.where(np.isfinite(d))[0]
    if facing is not None: k = k[n[s[k]] @ np.asarray(facing, F) > .3]
    if not len(k): return
    i = s[k]; x = d[k] / r; dp = depth if depth is not None else dict(seam=-.002, groove=-.003, weld=.0025, dent=-.01, bead=.004, scuff=-.0001, shadow=0)[kind]; prof = np.sqrt(np.clip(1 - x * x, 0, 1)) if kind in ('weld', 'bead') else np.clip(1 - x, 0, 1) if kind != 'dent' else np.clip(1 - x * x, 0, 1) ** 2; hgt[i] += dp * prof
    if kind == 'weld': hgt[i] += .0006 * prof * np.sin(p[i] @ np.array([1.0, .8, 1.1], F) * 700)
    if kind in ('seam', 'groove', 'shadow'): a = np.clip(1.15 - x, 0, 1) * (.75 if kind == 'seam' else .5) * amount; alb[i] = alb[i] * (1 - a)[:, None]; occ[i] *= 1 - .6 * a; smo[i] *= 1 - .5 * a
    if kind == 'scuff': a = np.clip(1.2 - x, 0, 1) * amount * sat(.6 + .8 * paint.fbm3(p[i].astype(float) * 60, 9, 2)); alb[i] = mix(alb[i], hexlin(colour or '#8c8a85'), a)
    elif colour: a = np.clip((1 - x) * 3, 0, 1) * amount; alb[i] = mix(alb[i], hexlin(colour), a)
