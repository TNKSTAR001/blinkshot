"""Shared tools for plants: triangle lists, tubes and cards, a glTF writer, and an orthographic rasteriser that bakes modelled plants into atlases.

Space is the one of the files: right-handed, metres, +Y up, +Z forward. Image coordinates run right and down, texture v runs up.
Vertex colours follow Shaders/Foliage.shader: r occlusion, g phase of the branch, b how loosely it hangs (0 wood .. 1 leaf), a share of the sway."""
import json, os, struct, sys, zlib
import numpy as np
from scipy.spatial import cKDTree

HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.normpath(os.path.join(HERE, "..", "materials")))
RES = os.path.normpath(os.path.join(HERE, "../../../unity/PrairieStatic/Assets/PrairieStatic/Resources"))
F = np.float32


def rng(*k): return np.random.default_rng(zlib.crc32(repr(k).encode()))


def unit(v, axis=-1): v = np.asarray(v, float); return v / np.maximum(np.linalg.norm(v, axis=axis, keepdims=True), 1e-9)


def ease(a, b, x): t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def perp(d, hint=(0.0, 1.0, 0.0)):
    """Two unit vectors across d: the first as close to hint as it can be."""
    d = unit(d); h = np.broadcast_to(np.asarray(hint, float), d.shape); u = h - d * (h * d).sum(-1, keepdims=True); l = np.linalg.norm(u, axis=-1, keepdims=True); u = np.where(l < 1e-3, np.cross(d, (1.0, 0.0, 0.31)), u); u = unit(u); return u, np.cross(d, u)


def turn(v, axis, angle):
    """Rotates vectors round unit axes (Rodrigues)."""
    v, axis = np.asarray(v, float), np.asarray(axis, float); a = np.asarray(angle, float)[..., None]; return v * np.cos(a) + np.cross(axis, v) * np.sin(a) + axis * (axis * v).sum(-1, keepdims=True) * (1 - np.cos(a))


class Geo:
    """Triangles that share a material."""

    def __init__(self): self.p, self.n, self.t, self.c, self.i, self.count = [], [], [], [], [], 0

    def add(self, p, n, t, c, tri):
        p = np.asarray(p, float).reshape(-1, 3); k = len(p); self.p.append(p); self.n.append(np.broadcast_to(np.asarray(n, float), (k, 3))); self.t.append(np.broadcast_to(np.asarray(t, float), (k, 2))); self.c.append(np.broadcast_to(np.asarray(c, float), (k, 4)))
        self.i.append(np.asarray(tri, int).reshape(-1, 3) + self.count); self.count += k; return self.count - k

    def merge(self, o, move=None, spin=None, scale=1.0):
        if o.count:
            p, n, t, c, i = o.arrays(); p = p * scale
            if spin is not None: p, n = p @ spin.T, n @ spin.T
            self.add(p + (0 if move is None else np.asarray(move)), n, t, c, i)
        return self

    def arrays(self):
        if not self.p: return (np.zeros((0, 3)), np.zeros((0, 3)), np.zeros((0, 2)), np.zeros((0, 4)), np.zeros((0, 3), int))
        if len(self.p) > 1: self.p, self.n, self.t, self.c, self.i = [np.concatenate(self.p)], [np.concatenate(self.n)], [np.concatenate(self.t)], [np.concatenate(self.c)], [np.concatenate(self.i)]
        return self.p[0], self.n[0], self.t[0], self.c[0], self.i[0]

    @property
    def triangles(self): return sum(len(i) for i in self.i)

    def tube(self, path, radius, sides, col, tile=(1.0, 1.0), tip=False, v0=0.0, shape=None, wind=None):
        """Bark tube along a path. col (n,4) or (4,). tile metres of one texture repeat round and along. tip closes the end in a point.
        shape(k, angles) -> factor on the radius of ring k, for flares and ribs."""
        path = np.asarray(path, float); n = len(path); radius = np.broadcast_to(np.asarray(radius, float), (n,)); d = np.gradient(path, axis=0); d = unit(d); up = np.empty((n, 3)); up[0] = perp(d[0], (0.13, 0.2, 1.0) if wind is None else wind)[0]
        for k in range(1, n): u = up[k - 1] - d[k] * (up[k - 1] @ d[k]); up[k] = u / max(np.linalg.norm(u), 1e-9)
        side = np.cross(d, up); a = np.arange(sides + 1) / sides * 2 * np.pi; ca, sa = np.cos(a), np.sin(a); r = radius[:, None] * (np.stack([shape(k, a) for k in range(n)]) if shape else 1.0) * np.ones((1, sides + 1))
        out = up[:, None] * ca[None, :, None] + side[:, None] * sa[None, :, None]; p = path[:, None] + out * r[..., None]; slope = np.gradient(radius) / np.maximum(np.linalg.norm(np.gradient(path, axis=0), axis=1), 1e-6); nr = unit(out - d[:, None] * np.clip(slope, -0.7, 0.7)[:, None, None])
        if shape: e1 = np.roll(p[:, :-1], -1, 1) - np.roll(p[:, :-1], 1, 1); e2 = np.gradient(p[:, :-1], axis=0); q = unit(np.cross(e1, e2)); q *= np.sign((q * out[:, :-1]).sum(-1, keepdims=True)) + 1e-9; nr = np.concatenate([q, q[:, :1]], 1)
        s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]) + v0; around = max(1, round(2 * np.pi * float(radius[: max(1, n // 2)].mean()) / tile[0])) * tile[0]; uv = np.stack(np.broadcast_arrays(-a[None] / (2 * np.pi) * around, s[:, None]), -1); c = np.broadcast_to(np.asarray(col, float).reshape(-1, 1, 4), (n, sides + 1, 4)); m = sides + 1
        rings = n - 1 if tip else n; k = np.arange(rings - 1)[:, None] * m + np.arange(sides)[None]; tri = np.stack([k, k + 1, k + m + 1, k, k + m + 1, k + m], -1).reshape(-1, 3); P, N, T, C = (x[:rings].reshape(-1, x.shape[-1]) for x in (p, nr, uv, c))
        if tip:
            z = (rings - 1) * m; j = np.arange(sides); e = len(P); P = np.concatenate([P, np.repeat(path[-1:], sides, 0)]); N = np.concatenate([N, unit(nr[-2, :-1] + d[-1] * 0.8)]); T = np.concatenate([T, np.stack([(uv[-2, :-1, 0] + uv[-2, 1:, 0]) / 2, np.full(sides, s[-1])], -1)]); C = np.concatenate([C, np.repeat(c[-1, :1], sides, 0)])
            tri = np.concatenate([tri, np.stack([z + j, z + j + 1, e + j], -1)])
        return self.add(P, N, T, C, tri)

    def cards(self, base, along, face, width, length, rect, col, normal=None, fold=0.0, bend=0.0, rows=1):
        """Many cards at once. base (n,3) middle of the lower edge; along, face unit vectors; rect (n,4) u0 v0 u1 v1 with v up. fold bends each card into a
        shallow roof along its middle, bend curls it over its length. normal (n,3) replaces the face normal when given."""
        base, along, face = (np.asarray(x, float) for x in (base, along, face)); n = len(base); width, length = (np.broadcast_to(np.asarray(x, float), (n,)) for x in (width, length)); rect = np.broadcast_to(np.asarray(rect, float), (n, 4)); col = np.broadcast_to(np.asarray(col, float), (n, 4)) if np.ndim(col) < 3 else np.asarray(col, float)
        face = unit(face - along * (face * along).sum(-1, keepdims=True)); side = np.cross(along, face); cols = 3 if fold else 2; U = np.linspace(0, 1, cols); V = np.linspace(0, 1, rows + 1); P, N, T = [], [], []
        for v in V:
            for u in U:
                x = (u - 0.5) * width; y = v * length; z = -abs(u - 0.5) * 2 * fold * width * 0.5 + -bend * length * v * v; P.append(base + side * x[:, None] + along * y[:, None] + face * z[:, None])
                N.append(unit(face + side * (np.sign(u - 0.5) * fold * 0.8) + along * (bend * 2 * v)) if normal is None else np.asarray(normal, float)); T.append(np.stack([rect[:, 0] + (rect[:, 2] - rect[:, 0]) * u, rect[:, 1] + (rect[:, 3] - rect[:, 1]) * v], -1))
        k = len(P); P, N, T = (np.stack(x, 1).reshape(-1, x[0].shape[-1]) for x in (P, N, T)); q = [(r * cols + c, r * cols + c + 1, (r + 1) * cols + c + 1, r * cols + c, (r + 1) * cols + c + 1, (r + 1) * cols + c) for r in range(rows) for c in range(cols - 1)]
        tri = (np.asarray(q).reshape(-1, 3)[None] + np.arange(n)[:, None, None] * k).reshape(-1, 3); C = np.repeat(col, k, 0) if col.ndim == 2 else col.reshape(-1, 4); return self.add(P, N, T, C, tri)

    def welded(self):
        """Drops exact duplicate vertices."""
        p, n, t, c, i = self.arrays(); key = np.concatenate([np.round(p * 2e4), np.round(n * 200), np.round(t * 2e4), np.round(c * 255)], 1).astype(np.int64); _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); order = np.argsort(first); rank = np.empty_like(order); rank[order] = np.arange(len(order)); f = first[order]
        g = Geo(); g.add(p[f], n[f], t[f], c[f], rank[inv.ravel()][i]); return g


def write_glb(path, nodes, note=""):
    """nodes: list of (name, parent index or -1, [(material, Geo), ...], translation or None). Meshes keep the name of their node."""
    blob, views, acc, meshes, out, mats = bytearray(), [], [], [], [], []

    def put(a, target):
        while len(blob) % 4: blob.append(0)
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": a.nbytes, "target": target}); blob.extend(a.tobytes()); return len(views) - 1

    def accessor(a, kind, ctype, target, **kw): acc.append({"bufferView": put(a, target), "componentType": ctype, "count": len(a), "type": kind, **kw}); return len(acc) - 1
    tris = 0
    for name, parent, prims, *rest in nodes:
        n = {"name": name}; prims = [(m, g) for m, g in prims if g.triangles]
        if prims:
            pl = []
            for m, g in prims:
                g = g.welded(); p, nr, t, c, i = g.arrays(); a, b, d = (p[i[:, k]] for k in range(3)); keep = np.linalg.norm(np.cross(b - a, d - a), axis=1) > 1e-10; i = i[keep]; tris += len(i)
                if m not in mats: mats.append(m)
                nr = unit(nr).astype(F); t = t.copy(); t[:, 1] = 1 - t[:, 1]; p = p.astype(F); big = len(p) > 65535
                pl.append({"attributes": {"POSITION": accessor(p, "VEC3", 5126, 34962, min=[float(x) for x in p.min(0)], max=[float(x) for x in p.max(0)]), "NORMAL": accessor(nr, "VEC3", 5126, 34962), "TEXCOORD_0": accessor(t.astype(F), "VEC2", 5126, 34962), "COLOR_0": accessor(np.clip(c * 255 + 0.5, 0, 255).astype(np.uint8), "VEC4", 5121, 34962, normalized=True)},
                           "indices": accessor(i.ravel().astype(np.uint32 if big else np.uint16), "SCALAR", 5125 if big else 5123, 34963), "material": mats.index(m)})
            n["mesh"] = len(meshes); meshes.append({"name": name, "primitives": pl})
        if rest and rest[0] is not None: n["translation"] = [float(x) for x in rest[0]]
        out.append(n)
    for k, (name, parent, *_) in enumerate(nodes):
        if parent >= 0: out[parent].setdefault("children", []).append(k)
    doc = {"asset": {"version": "2.0", "generator": "Prairie Static vegetation pipeline" + (": " + note if note else "")}, "scene": 0, "scenes": [{"nodes": [k for k, n in enumerate(nodes) if n[1] < 0]}], "nodes": out, "meshes": meshes, "materials": [{"name": m, "doubleSided": True} for m in mats], "accessors": acc, "bufferViews": views, "buffers": [{"byteLength": len(blob)}]}
    j = json.dumps(doc, separators=(",", ":")).encode(); j += b" " * (-len(j) % 4); blob += b"\0" * (-len(blob) % 4); os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f: f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(j) + len(blob)) + struct.pack("<II", len(j), 0x4E4F534A) + j + struct.pack("<II", len(blob), 0x004E4942) + bytes(blob))
    return tris, os.path.getsize(path)


def read_glb(path):
    """Back into {node name: [(material, positions, normals, uv v-up, colours, triangles)]}, for previews."""
    b = open(path, "rb").read(); n = struct.unpack_from("<I", b, 12)[0]; j = json.loads(b[20:20 + n]); at = 28 + n; T = {5126: F, 5121: np.uint8, 5123: np.uint16, 5125: np.uint32}; W = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}

    def get(i): a = j["accessors"][i]; v = j["bufferViews"][a["bufferView"]]; return np.frombuffer(b, T[a["componentType"]], a["count"] * W[a["type"]], at + v["byteOffset"]).reshape(a["count"], -1)
    out = {}; parent = {c: k for k, n in enumerate(j["nodes"]) for c in n.get("children", [])}
    for k, n in enumerate(j["nodes"]):
        if "mesh" not in n: continue
        move = np.zeros(3); q = k
        while q is not None: move = move + np.asarray(j["nodes"][q].get("translation", (0, 0, 0))); q = parent.get(q)
        prims = []
        for p in j["meshes"][n["mesh"]]["primitives"]:
            a = p["attributes"]; t = get(a["TEXCOORD_0"]).copy(); t[:, 1] = 1 - t[:, 1]; prims.append((j["materials"][p["material"]]["name"], get(a["POSITION"]) + move, get(a["NORMAL"]), t, get(a["COLOR_0"]) / 255.0, get(p["indices"]).reshape(-1, 3).astype(int)))
        out[n["name"]] = prims
    return out


# ---------------------------------------------------------------- rasteriser

class Raster:
    """Orthographic or pre-projected triangles into a depth buffer that remembers which triangle and where on it. Attributes are looked up afterwards."""

    def __init__(self, w, h): self.w, self.h = w, h; self.z = np.full(w * h, -np.inf, F); self.t = np.full(w * h, -1, np.int32); self.b = np.zeros((w * h, 2), F); self.n = None

    def draw(self, P, tri, first=0, keep=None, budget=2500000):
        """P (n,3): x right, y down in pixels, z larger = nearer. keep(ids, b1, b2) -> bool drops fragments (alpha test). ids start at first."""
        tri = np.asarray(tri); A, B, C = (P[tri[:, k]].astype(F) for k in range(3)); lo = np.floor(np.minimum(np.minimum(A, B), C)[:, :2] - 0.5).astype(int) + 0; hi = np.ceil(np.maximum(np.maximum(A, B), C)[:, :2] + 0.5).astype(int); lo = np.maximum(lo, 0); hi = np.minimum(hi, (self.w, self.h)); ext = (hi - lo).max(1)
        area = (B[:, 0] - A[:, 0]) * (C[:, 1] - A[:, 1]) - (B[:, 1] - A[:, 1]) * (C[:, 0] - A[:, 0]); ok = ((hi - lo).min(1) > 0) & (np.abs(area) > 1e-7); k = 2
        while True:
            ids = np.nonzero(ok & (ext <= k) & ((ext > k // 2) if k > 2 else True))[0]
            for s in range(0, len(ids), max(1, budget // (k * k))):
                q = ids[s:s + max(1, budget // (k * k))]; gx = (lo[q, 0, None, None] + np.arange(k)[None, None]).astype(F) + 0.5; gy = (lo[q, 1, None, None] + np.arange(k)[None, :, None]).astype(F) + 0.5; a, b, c = A[q][:, None, None], B[q][:, None, None], C[q][:, None, None]; inv = 1.0 / area[q][:, None, None]
                w1 = ((gx - a[..., 0]) * (c[..., 1] - a[..., 1]) - (gy - a[..., 1]) * (c[..., 0] - a[..., 0])) * inv; w2 = ((b[..., 0] - a[..., 0]) * (gy - a[..., 1]) - (b[..., 1] - a[..., 1]) * (gx - a[..., 0])) * inv
                n, j, i = np.nonzero((w1 >= 0) & (w2 >= 0) & (w1 + w2 <= 1) & (gx < self.w) & (gy < self.h))
                if not len(n): continue
                w1, w2 = w1[n, j, i], w2[n, j, i]; id_ = q[n]; pix = (lo[id_, 1] + j) * self.w + lo[id_, 0] + i; z = A[id_, 2] * (1 - w1 - w2) + B[id_, 2] * w1 + C[id_, 2] * w2; m = z > self.z[pix]
                if self.n is not None:                               # counts every layer, hidden ones too
                    if keep is not None: m &= (on := keep(id_, w1, w2)); np.add.at(self.n, pix[on], 1)
                    else: np.add.at(self.n, pix, 1)
                elif keep is not None and m.any(): m[m] = keep(id_[m], w1[m], w2[m])
                w1, w2, id_, pix, z = w1[m], w2[m], id_[m], pix[m], z[m]; o = np.argsort(z, kind="stable"); pix = pix[o]; self.z[pix] = z[o]; self.t[pix] = id_[o] + first; self.b[pix, 0] = w1[o]; self.b[pix, 1] = w2[o]
            if k >= max(self.w, self.h) * 2 or not (ok & (ext > k)).any(): break
            k *= 2

    @property
    def hit(self): return (self.t >= 0).reshape(self.h, self.w)

    def attribute(self, tri, v, empty=0.0):
        """v (n,k) per vertex, tri all triangles in the order they were drawn."""
        v = np.asarray(v, F); out = np.full((self.w * self.h, v.shape[1]), empty, F); m = self.t >= 0; t = tri[self.t[m]]; b1, b2 = self.b[m, 0:1], self.b[m, 1:2]; out[m] = v[t[:, 0]] * (1 - b1 - b2) + v[t[:, 1]] * b1 + v[t[:, 2]] * b2; return out.reshape(self.h, self.w, -1)

    def per_triangle(self, v, empty=0):
        v = np.asarray(v); out = np.full((self.w * self.h,) + v.shape[1:], empty, v.dtype); m = self.t >= 0; out[m] = v[self.t[m]]; return out.reshape((self.h, self.w) + v.shape[1:])

    def front(self, P, tri):
        """True where the triangle shows its counter-clockwise side (y runs down, so that is a negative area)."""
        a, b, c = (P[tri[:, k]] for k in range(3)); return self.per_triangle((b[:, 0] - a[:, 0]) * (c[:, 1] - a[:, 1]) - (b[:, 1] - a[:, 1]) * (c[:, 0] - a[:, 0]) < 0, False)


def texel(img, uv):
    """Bilinear lookup in (h,w,k) at uv (n,2) with v up; wraps."""
    h, w = img.shape[:2]; x = uv[..., 0] * w - 0.5; y = (1 - uv[..., 1]) * h - 0.5; x0 = np.floor(x).astype(int); y0 = np.floor(y).astype(int); fx = (x - x0)[..., None].astype(F); fy = (y - y0)[..., None].astype(F); a, b = x0 % w, (x0 + 1) % w; c, d = y0 % h, (y0 + 1) % h
    return (img[c, a] * (1 - fx) + img[c, b] * fx) * (1 - fy) + (img[d, a] * (1 - fx) + img[d, b] * fx) * fy


def shrink(x, k):
    """Box filter by a whole factor."""
    h, w = x.shape[0] // k, x.shape[1] // k; return x[:h * k, :w * k].reshape((h, k, w, k) + x.shape[2:]).mean((1, 3))
