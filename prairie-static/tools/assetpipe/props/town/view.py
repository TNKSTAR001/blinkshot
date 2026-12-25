"""Previews of the exported files, drawn in the game's own axes (x right, y up, z forward, left-handed), so lettering that reads here reads there.

A small ray tracer: sun or lamp with soft shadows, sky light with occlusion, one bounce of reflection off the sky, normal maps, masks, cut-outs
and glass. Not the game's renderer, but the same inputs, conventions and material fields.

usage: view.py <out.png> <model[:x,z,heading]>... [--cam yaw,pitch,dist[,target height]] [--eye x,y,z --at x,y,z] [--fov 30] [--size 960x540] [--spp 4] [--light dusk|noon|studio|night|room]
               [--lod 0] [--pose node=x,y,z] [--show node=1] [--sun yaw,height] [--ground dirt|asphalt|grass|floor|none] [--clay]
"""
import functools, json, os, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb, rt
from kit import norm

RES = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../../unity/PrairieStatic/Assets/PrairieStatic/Resources")); MODELS = os.environ.get("PS_TOWN_MODELS", os.path.join(RES, "Models"))
TEXDIRS = [q for q in (os.environ.get("PS_TOWN_TEX"), os.path.join(RES, "Textures"), os.environ.get("PS_TEX_EXTRA")) if q]
F = np.float32
lin = lambda c: np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4).astype(F)
srgb = lambda c: np.where(c <= 0.0031308, c * 12.92, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - 0.055)


@functools.lru_cache(None)
def packs():
    out = {}
    d = os.path.join(RES, "Data", "Materials"); fs = [os.path.join(d, f) for f in sorted(os.listdir(d))] if os.path.isdir(d) else []
    fs = [q for q in os.environ.get("PS_TOWN_PACK", "").split(":") if q] + fs if os.environ.get("PS_TOWN_PACK") else fs
    for f in fs:
        if f.endswith(".json"): out.update(json.load(open(f))["materials"])
    return out


@functools.lru_cache(None)
def tex(name, kind):
    """Pyramid of linear images, row 0 at the top."""
    for d in TEXDIRS:
        for e in (".png", ".jpg"):
            p = os.path.join(d, name + e)
            if os.path.exists(p):
                a = np.asarray(Image.open(p).convert("RGBA"), F) / 255
                if kind == "a": a = np.dstack([lin(a[..., :3]), a[..., 3]])
                pyr = [a.astype(F)]
                while min(pyr[-1].shape[:2]) > 1: q = pyr[-1]; h, w = q.shape[:2]; pyr.append(q[:h // 2 * 2, :w // 2 * 2].reshape(h // 2, 2, w // 2, 2, 4).mean((1, 3)))
                return pyr
    return None


def fetch(pyr, u, v, lod):
    """Trilinear, wrapping. v up."""
    out = np.zeros((len(u), 4), F); lod = np.clip(lod, 0, len(pyr) - 1); l0 = np.floor(lod).astype(int); fr = (lod - l0).astype(F)
    for add, w in ((0, 1 - fr), (1, fr)):
        L = np.minimum(l0 + add, len(pyr) - 1)
        for k in np.unique(L):
            s = np.where(L == k)[0]; a = pyr[k]; h, W = a.shape[:2]; x = u[s] * W - 0.5; y = (1 - v[s]) * h - 0.5; i, j = np.floor(x).astype(int), np.floor(y).astype(int); fx, fy = (x - i)[:, None].astype(F), (y - j)[:, None].astype(F); i0, i1, j0, j1 = i % W, (i + 1) % W, j % h, (j + 1) % h
            out[s] += ((a[j0, i0] * (1 - fx) + a[j0, i1] * fx) * (1 - fy) + (a[j1, i0] * (1 - fx) + a[j1, i1] * fx) * fy) * w[s, None]
    return out


LIGHTS = {  # sun as (degrees round from the camera's back towards its left, height in degrees), sun colour, zenith, horizon, horizon at the sun, ground bounce, exposure
    "dusk": ((52, 17), (4.6, 3.0, 1.75), (0.30, 0.42, 0.62), (0.80, 0.72, 0.66), (1.9, 1.2, 0.62), (0.20, 0.17, 0.12), 0.62), "noon": ((40, 52), (5.4, 5.0, 4.4), (0.34, 0.50, 0.80), (0.85, 0.92, 1.0), (1.0, 1.0, 1.0), (0.30, 0.27, 0.2), 0.46),
    "studio": ((38, 40), (3.2, 3.1, 3.0), (0.95, 0.97, 1.0), (0.75, 0.75, 0.76), (0.8, 0.8, 0.8), (0.35, 0.35, 0.35), 0.55), "night": ((-60, 35), (0.10, 0.13, 0.2), (0.025, 0.035, 0.06), (0.05, 0.06, 0.08), (0.05, 0.06, 0.08), (0.02, 0.02, 0.02), 2.2),
    "room": ((35, 48), (1.9, 1.45, 0.95), (0.55, 0.46, 0.36), (0.42, 0.36, 0.30), (0.5, 0.42, 0.33), (0.22, 0.17, 0.13), 0.9),
}


def sky(d, L, rough=None):
    s = np.array(L[0]) / np.linalg.norm(L[0]); y = d[:, 1]; t = np.clip(y, 0, 1)[:, None] ** 0.45; h = np.clip(d @ s, 0, 1)[:, None]; hor = np.array(L[3]) + (np.array(L[4]) - np.array(L[3])) * h ** 3; c = hor * (1 - t) + np.array(L[2]) * t; g = np.clip(-y * 6 + 0.1, 0, 1)[:, None]; return (c * (1 - g) + np.array(L[5]) * g).astype(F)


class Scene:
    def __init__(s): s.v, s.n, s.uv, s.c, s.f, s.m, s.t = [], [], [], [], [], [], []; s.k = 0; s.names = []
    def add(s, parts, at=(0, 0, 0), heading=0.0):
        a = np.radians(heading); R = np.array([[np.cos(a), 0, np.sin(a)], [0, 1, 0], [-np.sin(a), 0, np.cos(a)]])
        for p in parts:
            if p["mat"] not in s.names: s.names.append(p["mat"])
            s.v.append(p["v"] @ R.T + at); s.n.append(p["n"] @ R.T); s.uv.append(p["uv"]); s.c.append(p["c"] if p["c"].shape[1] == 4 else np.column_stack([p["c"], np.ones(len(p["c"]))])); s.f.append(p["f"] + s.k); s.m.append(np.full(len(p["f"]), s.names.index(p["mat"]))); s.k += len(p["v"])
        return s
    def ground(s, kind, half=30.0, y=0.0):
        n = 24; g = np.linspace(-1, 1, n + 1); g = np.sign(g) * np.abs(g) ** 2 * half; X, Z = np.meshgrid(g, g, indexing="ij"); v = np.stack([X, 0 * X + y, Z], -1).reshape(-1, 3); i, j = np.meshgrid(np.arange(n), np.arange(n), indexing="ij"); q = (i * (n + 1) + j).ravel(); f = np.concatenate([np.stack([q, q + 1, q + n + 2], 1), np.stack([q, q + n + 2, q + n + 1], 1)]); return s.add([dict(mat="@" + kind, v=v, n=np.tile([0, 1.0, 0], (len(v), 1)), uv=v[:, [0, 2]], c=np.ones((len(v), 4)), f=f)])
    def done(s):
        s.v, s.n, s.uv, s.c, s.f, s.m = [np.concatenate(a) for a in (s.v, s.n, s.uv, s.c, s.f, s.m)]; s.tri = s.v[s.f]; s.bvh = rt.Bvh(s.tri); e1, e2 = s.tri[:, 1] - s.tri[:, 0], s.tri[:, 2] - s.tri[:, 0]; u = s.uv[s.f]; d1, d2 = u[:, 1] - u[:, 0], u[:, 2] - u[:, 0]; det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]; ok = np.abs(det) > 1e-14; r = np.where(ok, 1 / np.where(ok, det, 1), 0)[:, None]; T = (e1 * d2[:, 1:] - e2 * d1[:, 1:]) * r; B = (e2 * d1[:, :1] - e1 * d2[:, :1]) * r
        i = s.f.ravel(); acc = lambda x: np.stack([np.bincount(i, np.repeat(x[:, k], 3), len(s.v)) for k in range(3)], 1); T, B = acc(T), acc(B); T = norm(T - s.n * np.einsum("ij,ij->i", T, s.n)[:, None]); s.T = T; s.W = np.where(np.einsum("ij,ij->i", np.cross(s.n, T), B) < 0, -1.0, 1.0); s.gn = norm(np.cross(e2, e1)); s.area = np.linalg.norm(np.cross(e1, e2), axis=1); s.uvarea = np.abs(det); return s


GROUND = {"dirt": ("road_gravel_shoulder", (0.30, 0.245, 0.18), 2.0), "asphalt": ("road_asphalt_aged", (0.13, 0.125, 0.12), 4.0), "grass": ("ground_pasture", (0.20, 0.19, 0.10), 3.0), "floor": ("bld_linoleum", (0.35, 0.30, 0.24), 2.0), "grey": (None, (0.32, 0.32, 0.32), 1.0)}


def surface(S, tid, uv2, dist, k, clay):
    """Material inputs at hits."""
    n = len(tid); w = np.stack([1 - uv2[:, 0] - uv2[:, 1], uv2[:, 0], uv2[:, 1]], 1); f = S.f[tid]; it = lambda a: (a[f] * w[..., None]).sum(1); N = norm(it(S.n)); uv = it(S.uv); c = it(S.c); T = norm(it(S.T)); W = S.W[f[:, 0]]; mat = S.m[tid]; alb = np.full((n, 3), 0.5, F); met = np.zeros(n, F); smo = np.full(n, 0.4, F); occ = c[:, 0].astype(F); al = np.ones(n, F); emi = np.zeros((n, 3), F); nm = np.zeros((n, 3), F); nm[:, 2] = 1; kind = np.zeros(n, int)
    texel = np.sqrt(S.uvarea[tid] / np.maximum(S.area[tid], 1e-12))                                           # uv per metre
    for i in np.unique(mat):
        s = np.where(mat == i)[0]; name = S.names[i]
        if name[0] == "@":
            q, col, tile = GROUND[name[1:]]; p = tex(q + "_a", "a") if q else None; alb[s] = col
            if p is not None: l = np.log2(np.maximum(dist[s] * k / tile * p[0].shape[0], 1e-6)); x = fetch(p, uv[s, 0] / tile, uv[s, 1] / tile, l); alb[s] = x[:, :3]
            smo[s] = 0.15; continue
        m = packs().get(name)
        if m is None: alb[s] = (0.8, 0.0, 0.8); continue
        col = np.array((m.get("color") or [1, 1, 1, 1]) + [1])[:4]; tl = m.get("tiling") or [1, 1]; U, V = uv[s, 0] * tl[0], uv[s, 1] * tl[1]; dens = texel[s] * max(tl); g = lambda p: np.log2(np.maximum(dist[s] * k * dens * p[0].shape[0], 1e-6)); a = tex(m["albedo"], "a") if m.get("albedo") else None; x = fetch(a, U, V, g(a)) if a else np.ones((len(s), 4), F); alb[s] = x[:, :3] * np.array(col[:3], F); al[s] = x[:, 3] * col[3]
        q = tex(m["mask"], "m") if m.get("mask") else None; y = fetch(q, U, V, g(q)) if q else np.ones((len(s), 4), F); y = np.where(q is None, [[1, 1, 0.5, 1]], y); met[s] = y[:, 0] * m.get("metallic", 0.0 if q is None else 1.0); smo[s] = y[:, 3] * m.get("smoothness", 0.5 if q is None else 1.0); occ[s] *= 1 + (y[:, 1] - 1) * m.get("occlusion", 1.0); z = tex(m["normal"], "n") if m.get("normal") else None
        if z: t = fetch(z, U, V, g(z))[:, :3] * 2 - 1; t[:, :2] *= m.get("normalScale", 1.0); nm[s] = t
        emi[s] = np.array(m.get("emission") or [0, 0, 0], F) * (x[:, :3] if a else 1.0); sh = m.get("shader", "Lit"); kind[s] = 1 if sh == "Glass" else 2 if m.get("cutoff", 0) > 0 else 0
        if m.get("cutoff", 0) > 0: al[s] = np.where(al[s] < m["cutoff"], 0.0, 1.0)
    if clay: g = S.names; k2 = np.array([q[0] != "@" for q in g])[mat]; alb[k2] = 0.55; met[k2] = 0; smo[k2] = 0.35; nm[k2] = (0, 0, 1); emi[k2] = 0
    B = np.cross(N, T) * W[:, None]; N2 = norm(T * nm[:, :1] + B * nm[:, 1:2] + N * nm[:, 2:3]); return N, N2, alb, met, smo, occ, al, emi, kind


def shade(S, o, d, L, k, clay, rng, depth=0):
    n = len(o); col = np.zeros((n, 3), F); thr = np.ones((n, 3), F); live = np.arange(n); org = o.copy(); t0 = np.full(n, 1e-4); sun = np.array(L[0]) / np.linalg.norm(L[0])
    for it in range(8):
        if not len(live): break
        t, tid, uv = S.bvh.trace(org[live], d[live], t0[live]); miss = tid < 0; q = live[miss]; col[q] += thr[q] * sky(d[q], L); live = live[~miss]; t, tid, uv = t[~miss], tid[~miss], uv[~miss]
        if not len(live): break
        P = org[live] + d[live] * t[:, None]; N0, N, alb, met, smo, occ, al, emi, kind = surface(S, tid, uv, t, k, clay); G = S.gn[tid]; v = -d[live]; back = np.einsum("ij,ij->i", G, v) < 0; G = np.where(back[:, None], -G, G); N0 = np.where((np.einsum("ij,ij->i", N0, G) < 0)[:, None], -N0, N0); N = np.where((np.einsum("ij,ij->i", N, G) < -0.2)[:, None], -N, N); hole = (kind == 2) & (al < 0.5)
        go = np.where(hole)[0]; do = np.where(~hole)[0]
        if len(do):
            p, g, nn, vv = P[do], G[do], N[do], v[do]; nv = np.maximum(np.einsum("ij,ij->i", nn, vv), 0.02); ps = p + g * 3e-4; a = np.maximum((1 - smo[do]) ** 2, 0.004); f0 = 0.04 + (alb[do] - 0.04) * met[do][:, None]; dif = alb[do] * (1 - met[do])[:, None]
            r = rng.normal(size=(len(do), 3)); l = norm(sun + 0.012 * r); nl = np.maximum(np.einsum("ij,ij->i", nn, l), 0) * (np.einsum("ij,ij->i", g, l) > 0); sh = np.zeros(len(do), F); w = np.where(nl > 0)[0]
            if len(w): sh[w] = S.bvh.trace(ps[w], l[w], 1e-4, 200.0, True)[1] < 0
            h = norm(l + vv); nh = np.clip(np.einsum("ij,ij->i", nn, h), 0, 1); vh = np.clip(np.einsum("ij,ij->i", vv, h), 0, 1); a2 = a * a; D = a2 / (np.pi * (nh * nh * (a2 - 1) + 1) ** 2); V = 0.5 / (nl * np.sqrt(nv * nv * (1 - a2) + a2) + nv * np.sqrt(nl * nl * (1 - a2) + a2) + 1e-6); Fr = f0 + (1 - f0) * ((1 - vh) ** 5)[:, None]; c = (dif / np.pi + (D * V)[:, None] * Fr) * (nl * sh)[:, None] * np.array(L[1]) * 1.15
            ao = S.bvh.ao(ps, nn, 12 if depth == 0 else 4, 1e-4, 3.0); amb = sky(nn, L) * 0.62 + sky(np.tile([[0, 1.0, 0]], (len(do), 1)), L) * 0.22 * np.clip(nn[:, 1:2], 0, 1) + np.array(L[5]) * 0.25; oc = (np.minimum(ao, 1) * (0.35 + 0.65 * occ[do]))[:, None]; c += dif * amb * oc
            rr = norm(2 * nv[:, None] * nn - vv + 0.5 * a[:, None] * rng.normal(size=(len(do), 3))); ds = np.einsum("ij,ij->i", rr, g); rr = np.where((ds < 0.02)[:, None], norm(rr + g * (0.03 - ds)[:, None]), rr); fr = f0 + (np.maximum(smo[do][:, None], f0) - f0) * ((1 - nv) ** 5)[:, None]
            if depth == 0 and len(do): rf = shade(S, ps, rr, L, k, clay, rng, 1)
            else: rf = sky(rr, L) * (0.3 + 0.7 * ao)[:, None]
            c += rf * fr * (0.4 + 0.6 * occ[do])[:, None] / (1 + 0.8 * a2)[:, None]; c += emi[do]; g1 = kind[do] == 1; o1 = np.where(g1, np.clip(al[do] + fr[:, 0] * 0.6, 0, 1), 1.0)[:, None]; sp = c - dif * amb * oc; c = np.where(g1[:, None], c * np.maximum(o1, 0.12), c); q = live[do]; col[q] += thr[q] * c; thr[q] *= 1 - o1; keep = np.where(o1[:, 0] < 0.98)[0]; go = np.concatenate([go, do[keep]])
        org[live[go]] = P[go] + d[live[go]] * 2e-4; live = live[go]
    return col


def aim(back, yaw, height):
    """Direction to the sun: yaw degrees from behind the camera, positive to the camera's left."""
    b = norm(np.array([back[0], 0, back[2]]) + [0, 0, 1e-9]); y, p = np.radians(yaw), np.radians(height); left = np.array([b[2], 0, -b[0]]); return tuple((b * np.cos(y) + left * np.sin(y)) * np.cos(p) + np.array([0, np.sin(p), 0]))


def render(S, eye, at, size=(960, 540), fov=30.0, spp=4, light="dusk", clay=False, seed=1, sun=None):
    L = LIGHTS[light]; w, h = size; eye, at = np.array(eye, float), np.array(at, float); L = (aim(eye - at, *(sun or L[0])),) + L[1:]; fwd = norm(at - eye); right = norm(np.cross([0, 1, 0], fwd)); up = np.cross(fwd, right); tn = np.tan(np.radians(fov) / 2); rng = np.random.default_rng(seed); acc = np.zeros((w * h, 3)); px = 2 * tn / h; X, Y = np.meshgrid(np.arange(w), np.arange(h)); n = int(np.ceil(np.sqrt(spp)))
    for q in range(spp):
        jx, jy = ((q % n) + rng.random()) / n, ((q // n) + rng.random()) / max(1, int(np.ceil(spp / n))); x = (X + jx - w / 2) * px; y = (h / 2 - Y - jy) * px; d = norm(fwd + x[..., None] * right + y[..., None] * up).reshape(-1, 3); c = shade(S, np.tile(eye, (len(d), 1)), d, L, px / n, clay, rng); acc += np.minimum(c, 12)
    c = acc.reshape(h, w, 3) / spp * L[6]; c = c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14); return Image.fromarray((np.clip(srgb(np.clip(c, 0, 1)), 0, 1) * 255 + 0.5).astype("u1"))


def orbit(yaw, pitch, dist, target):
    """Camera that looks at the front (+z) for yaw 0; a positive yaw walks to the viewer's right."""
    y, p = np.radians(yaw), np.radians(pitch); return np.array(target) + dist * np.array([-np.sin(y) * np.cos(p), np.sin(p), np.cos(y) * np.cos(p)])


def load(spec, lod=0, pose=None, show=None):
    name, _, at = spec.partition(":"); q = [float(x) for x in at.split(",")] if at else []; q += [0] * (4 - len(q)); p = name if name.endswith(".bytes") or name.endswith(".glb") else os.path.join(MODELS, name + ".glb.bytes"); return glb.read(p, pose, lod, show), (q[0], q[3], q[1]), q[2]


def shot(out, models, cam=(25, 12, None, None), eye=None, at=None, fov=30, size=(960, 540), spp=4, light="dusk", lod=0, pose=None, show=None, ground="dirt", clay=False, sun=None):
    S = Scene(); box = []
    for m in models: parts, pos, hd = load(m, lod, pose, show); S.add(parts, pos, hd)
    v = np.concatenate(S.v); lo, hi = v.min(0), v.max(0)
    if ground != "none": S.ground(ground, y=min(0.0, float(lo[1])) if ground == "grey" else 0.0)
    S.done(); c = (lo + hi) / 2
    if eye is None:
        y, p, dist, ty = (list(cam) + [None] * 4)[:4]; r = np.linalg.norm(hi - lo) / 2; dist = dist or 1.12 * r / np.sin(np.radians(min(fov, fov * size[0] / size[1])) / 2); at = np.array([c[0], c[1] if ty is None else ty, c[2]]); eye = orbit(y, p, dist, at)
    im = render(S, eye, at, size, fov, spp, light, clay, sun=sun); im.save(out) if out else None; return im


if __name__ == "__main__":
    a = sys.argv[1:]; out = a.pop(0); models = []; kw = {}
    while a:
        k = a.pop(0)
        if k == "--clay": kw["clay"] = True
        elif not k.startswith("--"): models.append(k)
        else:
            v = a.pop(0); k = k[2:]; nums = lambda: tuple(float(x) if x else None for x in v.split(","))
            if k in ("cam", "eye", "at", "sun"): kw[k] = nums()
            elif k in ("fov",): kw[k] = float(v)
            elif k in ("spp", "lod"): kw[k] = int(v)
            elif k == "size": kw[k] = tuple(int(x) for x in v.split("x"))
            elif k in ("pose", "show"): n, _, x = v.partition("="); q = [float(z) for z in x.split(",")]; kw.setdefault(k, {})[n] = q if k == "pose" else q[0]
            else: kw[k] = v
    shot(out, models, **kw)
