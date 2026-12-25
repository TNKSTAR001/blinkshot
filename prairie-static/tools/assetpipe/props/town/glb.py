"""Writes props as .glb and reads them back the way the game does.

Vertex: position f32, normal i8 normalised, uv u16 normalised in an atlas and f32 on tiled materials, colour u8. Colour channels: R occlusion
baked against the whole prop and the ground, G dirt and wear, B how much rain reaches the place, A zero except on things that move in the wind
(net, curtain, cord), where it is the weight. No tangents: GlbLoader works them out from the uvs by the same rule.
"""
import json, struct
import numpy as np
import kit, rt
from kit import CH, MATS, Mesh, join, norm


def quat(R):
    """Rotation matrix to x y z w."""
    t = np.trace(R)
    if t > 0: s = np.sqrt(t + 1) * 2; q = [(R[2, 1] - R[1, 2]) / s, (R[0, 2] - R[2, 0]) / s, (R[1, 0] - R[0, 1]) / s, s / 4]
    else:
        i = int(np.argmax(np.diag(R))); j, k = (i + 1) % 3, (i + 2) % 3; s = np.sqrt(1 + R[i, i] - R[j, j] - R[k, k]) * 2; q = [0.0] * 4; q[i] = s / 4; q[j] = (R[j, i] + R[i, j]) / s; q[k] = (R[k, i] + R[i, k]) / s; q[3] = (R[k, j] - R[j, k]) / s
    return [float(x) for x in np.array(q) / np.linalg.norm(q)]


def unquat(q):
    x, y, z, w = q; return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


# ---------------------------------------------------------------- vertex colours

def corner(m, val):
    """Per-face-corner values to per-vertex, weighted by area."""
    w = np.repeat(np.sqrt(np.linalg.norm(m.fn(), axis=1)) + 1e-7, 3); i = m.f.ravel(); return np.bincount(i, val.ravel() * w, len(m.v)) / np.maximum(np.bincount(i, w, len(m.v)), 1e-12)


def colours(prop, ground=0.0, reach=None, dust=1.0, indoor=False, hidden=()):
    """{node: (n, 4) in 0..1}. hidden: nodes that must not shade the others (alternates)."""
    placed = {k: prop.placed(k) for k in prop.nodes}; solid = join([m for k, m in placed.items() if k not in hidden]); lo, hi = solid.box(); size = float(np.linalg.norm(hi - lo)); reach = reach or float(np.clip(0.30 * size, 0.15, 1.6)); out = {}
    for k, m in placed.items():
        if not len(m.f): continue
        bvh = rt.Bvh((join([solid, m]) if k in hidden else solid).v[(join([solid, m]) if k in hidden else solid).f]); P = m.v[m.f]; c = P.mean(1, keepdims=True); d = c - P; l = np.linalg.norm(d, axis=2, keepdims=True); q = P + d * np.minimum(0.25, 0.03 / np.maximum(l, 1e-9)); fn = np.repeat(norm(m.fn())[:, None], 3, 1); N = norm(m.n[m.f] * 0.5 + fn * 0.5); q = q.reshape(-1, 3); N = N.reshape(-1, 3)
        gw = 0.0 if ground is None else 0.55; ao = bvh.ao(q, N, 64, 0.002, reach, -1e3 if ground is None else ground, gw).reshape(-1, 3)
        rain = bvh.rain(q, N, 16, 38.0).reshape(-1, 3) if not indoor else np.zeros_like(ao); A, B = corner(m, ao), corner(m, rain); y = m.v[:, 1] - (ground or 0.0); up = np.clip(m.n[:, 1], 0, 1); noise = 0.5 + 0.5 * np.sin(m.v @ [7.1, 3.3, 5.7] + 1.3 * np.sin(m.v @ [2.9, 8.3, 4.1]))
        foot = 0 if ground is None else 0.60 * np.exp(-np.maximum(y, 0) / 0.35); G = np.clip(dust * m.c[:, 0] * (foot + 0.30 * up ** 2 + 0.40 * (1 - A)) * (0.65 + 0.6 * noise) + 0.06, 0, 1)
        out[k] = np.stack([0.06 + 0.94 * A, G, np.clip(B * (0.55 + 0.45 * up) + 0.10 * (1 - A), 0, 1), np.clip(m.c[:, 1], 0, 1)], 1)
    return out


# ---------------------------------------------------------------- writing

def prims(m, col, uvfn):
    """Per material: compact vertices and indices. m carries final uvs already."""
    m, src = uvfn(m); col = col[src]
    for k in np.unique(m.m):
        f = m.f[m.m == k]; uv = m.uv; a = uv[f]; hand = ((a[:, 1, 0] - a[:, 0, 0]) * (a[:, 2, 1] - a[:, 0, 1]) - (a[:, 2, 0] - a[:, 0, 0]) * (a[:, 1, 1] - a[:, 0, 1])) >= 0; vi = f.ravel(); atlas = bool((m.ch[m.m == k] >= 0).any())
        key = np.column_stack([np.round(m.v[vi] * 2e4), np.round(m.n[vi] * 127), np.round(uv[vi] * (65535 if atlas else 4096)), np.round(col[vi] * 255), np.repeat(hand, 3)]).astype(np.int64); _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); t = inv.reshape(-1, 3); t = t[(t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 0] != t[:, 2])]
        if not len(t): continue
        # order vertices by first use: better for the cache and for compression
        u, fst = np.unique(t.ravel(), return_index=True); order = u[np.argsort(fst)]; re = np.full(len(first), -1); re[order] = np.arange(len(order)); q = vi[first[order]]; yield MATS[k], m.v[q], m.n[q], uv[q], col[q], re[t], atlas


def write(path, name, lods, uvfn, material, ground=0.0, indoor=False, dust=1.0, hidden=(), scales=None, reach=None):
    """lods: [Prop, Prop, Prop]. uvfn(mesh) -> (mesh with final uv, source vertex of each vertex). material(finish or name) -> material name. scales: {node: number}. Returns statistics."""
    buf, views, acc, meshes, mats, nodes, idx = bytearray(), [], [], [], [], [], {}; P0 = lods[0]; scales = scales or {}
    def push(a, target, stride=None):
        while len(buf) % 4: buf.append(0)
        v = dict(buffer=0, byteOffset=len(buf), byteLength=a.nbytes, target=target); v.update(byteStride=stride) if stride else None; views.append(v); buf.extend(a.tobytes()); return len(views) - 1
    def access(view, comp, n, kind, **k): acc.append(dict(bufferView=view, componentType=comp, count=n, type=kind, **k)); return len(acc) - 1
    for k, n in P0.nodes.items():
        R, t = (np.eye(3), np.zeros(3)) if n.parent is None else P0.world(n.parent); d = dict(name=k); lr, lt = R.T @ n.rot, R.T @ (n.pivot - t)
        if np.abs(lt).max() > 1e-7: d["translation"] = [round(float(x), 6) for x in lt]
        if np.abs(lr - np.eye(3)).max() > 1e-9: d["rotation"] = [round(x, 8) for x in quat(lr)]
        if k in scales: d["scale"] = [scales[k]] * 3
        idx[k] = len(nodes); nodes.append(d)
    for k, n in P0.nodes.items():
        if n.parent is not None: nodes[idx[n.parent]].setdefault("children", []).append(idx[k])
    tris, slots = [], []
    for lod, prop in enumerate(lods):
        cols = colours(prop, ground, reach, dust, indoor, hidden); total = 0; used = set()
        for k, n in prop.nodes.items():
            m = join(n.parts)
            if not len(m.f): continue
            if not n.local: m = m.copy(); m.v = (m.v - n.pivot) @ n.rot; m.n = m.n @ n.rot
            out = []
            for mat, v, nn, uv, c, t, atlas in prims(m, cols[k], uvfn):
                mat = material(mat)
                if mat not in mats: mats.append(mat)
                used.add(mat); v = v.astype("<f4"); nq = np.zeros((len(v), 4), "i1"); nq[:, :3] = np.clip(np.round(norm(nn) * 127), -127, 127); cq = np.clip(np.round(c * 255), 0, 255).astype("u1"); at = dict(POSITION=access(push(v, 34962), 5126, len(v), "VEC3", min=[float(x) for x in v.min(0)], max=[float(x) for x in v.max(0)]), NORMAL=access(push(nq, 34962, 4), 5120, len(v), "VEC3", normalized=True))
                w = np.stack([uv[:, 0], 1 - uv[:, 1]], 1); at["TEXCOORD_0"] = access(push(np.clip(np.round(w * 65535), 0, 65535).astype("<u2"), 34962), 5123, len(v), "VEC2", normalized=True) if atlas else access(push(w.astype("<f4"), 34962), 5126, len(v), "VEC2"); at["COLOR_0"] = access(push(cq, 34962), 5121, len(v), "VEC4", normalized=True)
                big = len(v) > 65535; out.append(dict(attributes=at, indices=access(push(t.ravel().astype("<u4" if big else "<u2"), 34963), 5125 if big else 5123, t.size, "SCALAR"), material=mats.index(mat))); total += len(t)
            meshes.append(dict(name=f"{k}_{lod}", primitives=out)); nodes.append(dict(name=f"{k}_LOD{lod}", mesh=len(meshes) - 1)); nodes[idx[k]].setdefault("children", []).append(len(nodes) - 1)
        tris.append(total); slots.append(len(used))
    while len(buf) % 4: buf.append(0)
    roots = [idx[k] for k, n in P0.nodes.items() if n.parent is None]
    if len(roots) > 1: q = idx[P0.name]; nodes[q].setdefault("children", []).extend(r for r in roots if r != q); roots = [q]
    j = json.dumps(dict(asset=dict(version="2.0", generator="Prairie Static props/town"), scene=0, scenes=[dict(nodes=roots)], nodes=nodes, meshes=meshes, materials=[dict(name=x) for x in mats], accessors=acc, bufferViews=views, buffers=[dict(byteLength=len(buf))]), separators=(",", ":")).encode(); j += b" " * (-len(j) % 4)
    with open(path, "wb") as f: f.write(struct.pack("<III", 0x46546C67, 2, 28 + len(j) + len(buf)) + struct.pack("<II", len(j), 0x4E4F534A) + j + struct.pack("<II", len(buf), 0x004E4942) + bytes(buf))
    return dict(tris=tris, slots=slots, materials=mats, bytes=28 + len(j) + len(buf))


# ---------------------------------------------------------------- reading, as GlbLoader does

COMP = {5120: ("i1", 127), 5121: ("u1", 255), 5122: ("<i2", 32767), 5123: ("<u2", 65535), 5125: ("<u4", 1), 5126: ("<f4", 1)}; WIDTH = dict(SCALAR=1, VEC2=2, VEC3=3, VEC4=4)


def read(path, pose=None, lod=0, show=None):
    """The model as the engine holds it: x mirrored, winding turned, v up. pose: {node: (engine euler x, y, z in degrees) or a 3x3 in engine axes}, applied on top of the rest rotation. show: {node: scale}. Returns a list of dicts."""
    b = open(path, "rb").read(); n = struct.unpack_from("<I", b, 12)[0]; j = json.loads(b[20:20 + n]); base = 28 + n; pose = pose or {}; show = show or {}
    def get(i):
        a = j["accessors"][i]; v = j["bufferViews"][a["bufferView"]]; dt, mx = COMP[a["componentType"]]; w = WIDTH[a["type"]]; size = np.dtype(dt).itemsize; st = v.get("byteStride") or size * w; o = base + v.get("byteOffset", 0) + a.get("byteOffset", 0); raw = np.frombuffer(b, "u1", (a["count"] - 1) * st + size * w, o); k = np.arange(a["count"])[:, None] * st + np.arange(size * w); x = raw[k].copy().view(dt).reshape(-1, w); return np.maximum(x.astype(np.float64) / mx, -1) if a.get("normalized") else x
    last = {}
    for q in j["nodes"]:
        nm = q["name"]
        if nm[-5:-1] == "_LOD" and "mesh" in q: last[nm[:-5]] = max(last.get(nm[:-5], 0), int(nm[-1]))
    out = []; M = np.diag([-1.0, 1, 1])
    def walk(i, R, t):
        q = j["nodes"][i]; nm = q["name"]; lt = np.array(q.get("translation", (0, 0, 0)), float) * [-1, 1, 1]; lr = M @ unquat(q.get("rotation", (0, 0, 0, 1))) @ M; s = show.get(nm, q.get("scale", (1, 1, 1))[0])
        if nm in pose: e = pose[nm]; lr = lr @ (euler(*e) if np.ndim(e) == 1 else np.asarray(e))
        t2 = t + R @ lt; R2 = R @ lr * s
        if "mesh" in q and s != 0 and not (nm[-5:-1] == "_LOD" and int(nm[-1]) != min(lod, last[nm[:-5]])):
            for p in j["meshes"][q["mesh"]]["primitives"]:
                a = p["attributes"]; v = get(a["POSITION"]) * [-1, 1, 1]; nn = get(a["NORMAL"]) * [-1, 1, 1]; uv = get(a["TEXCOORD_0"]).astype(float).copy(); uv[:, 1] = 1 - uv[:, 1]; c = get(a["COLOR_0"]); f = get(p["indices"]).astype(np.int64).reshape(-1, 3)[:, [0, 2, 1]]; out.append(dict(node=nm, mat=j["materials"][p["material"]]["name"], v=v @ R2.T + t2, n=norm(nn @ R2.T), uv=uv, c=c, f=f))
        for c in q.get("children", []): walk(c, R2, t2)
    for r in j["scenes"][0]["nodes"]: walk(r, np.eye(3), np.zeros(3))
    return out


def euler(x, y, z):
    """Unity's Quaternion.Euler as a matrix acting on (x right, y up, z forward) columns: z, then x, then y, turning clockwise seen along the axis from its tip."""
    a, b, c = np.radians([x, y, z]); X = np.array([[1, 0, 0], [0, np.cos(a), -np.sin(a)], [0, np.sin(a), np.cos(a)]]); Y = np.array([[np.cos(b), 0, np.sin(b)], [0, 1, 0], [-np.sin(b), 0, np.cos(b)]]); Z = np.array([[np.cos(c), -np.sin(c), 0], [np.sin(c), np.cos(c), 0], [0, 0, 1]]); return Y @ X @ Z
