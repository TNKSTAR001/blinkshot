"""Writes kit models as .glb and reads any .glb back. Vertex colour: R occlusion, G dirt and wear, B where water gathers, A how much it flutters.
Tangents are left out on purpose: GlbLoader works them out from the uvs with the same rule, and they would be a third of the file."""
import json, struct
import numpy as np
import rays
from kit import MATS, Mesh, join, norm, fbm3, rotm

def quat(axis, deg): a = norm({'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}.get(axis, axis) if isinstance(axis, str) else axis); h = np.radians(deg) / 2; return [float(x) for x in (*(a * np.sin(h)), np.cos(h))]
def world_of(model, name):
    """Rest transform of a node as (R, t): model space -> posed model space."""
    n = model.nodes[name]; R, t = (np.eye(3), np.zeros(3)) if n.parent is None else world_of(model, n.parent)
    if n.rot is None: return R, t
    Q = rotm(*n.rot); return R @ Q, t + R @ (n.pivot - Q @ n.pivot)
def posed(model, lod=0):
    """[(node, mesh in the rest pose)] for one level; parts with fewer levels keep their last one."""
    out = []
    for k, n in model.nodes.items():
        if n.lods:
            m = n.lods[min(lod, max(n.lods))]; R, t = world_of(model, k); q = m.copy(); q.v = m.v @ R.T + t; q.n = m.n @ R.T; out.append((k, q))
    return out

def occlusion(bvh, m, reach, ground, rays_n=64):
    """Vertex occlusion from samples just inside each triangle corner; corners buried in another part take the value of their neighbours."""
    if not len(m.f): return np.zeros(0)
    P = m.v[m.f]; c = P.mean(1, keepdims=True); d = c - P; l = np.linalg.norm(d, axis=2, keepdims=True); q = P + d * np.minimum(0.25, 0.02 / np.maximum(l, 1e-9)); fn = norm(m.fnorm()); N = m.n[m.f]; N = norm(N * 0.6 + fn[:, None] * 0.4)
    ao, ins = bvh.ao(q.reshape(-1, 3), N.reshape(-1, 3), rays_n, reach, 0.0012, 1.0, ground); ao = ao.reshape(-1, 3); bad = (ins.reshape(-1, 3) > 0.45); good = np.where(bad, np.nan, ao)
    with np.errstate(all='ignore'):
        import warnings; warnings.simplefilter('ignore'); mean = np.nanmean(good, 1)
    mean = np.where(np.isnan(mean), 0.35, mean); ao = np.where(bad, mean[:, None] * 0.75, ao); ar = np.linalg.norm(m.fnorm(), axis=1); w = np.repeat(np.sqrt(ar) + 1e-6, 3); out = np.bincount(m.f.ravel(), ao.ravel() * w, len(m.v)) / np.bincount(m.f.ravel(), w, len(m.v)); return np.clip(out, 0, 1)

def colours(model, lod, seed=3):
    """{node: (n, 4)}. Dirt climbs from the ground, sits on ledges and in corners; m.g adds what a builder knows better."""
    parts = posed(model, lod); all_ = join([m for _, m in parts]); lo, hi = all_.size(); size = np.linalg.norm(hi - lo); reach = float(np.clip(0.30 * size, 0.12, 1.3)); b = rays.Bvh(all_.v, all_.f); out = {}
    for k, m in parts:
        ao = occlusion(b, m, reach, model.ground if model.ground is not None else -1e9); up = np.clip(m.n[:, 1], 0, 1); y = m.v[:, 1] - (model.ground or 0); noise = 0.5 + 0.5 * np.clip(fbm3(m.v * 3.1, seed, 3), -1, 1)
        g = model.dust * (0.62 * np.exp(-np.maximum(y, 0) / 0.42) + 0.30 * up ** 3 + 0.38 * (1 - ao)) * (0.55 + 0.9 * noise) + m.g; wet = np.clip(up ** 2 * (0.55 + 0.45 * (1 - ao)) + 0.15 * (1 - ao), 0, 1)
        out[k] = np.stack([0.10 + 0.90 * ao, np.clip(g, 0, 1), wet, m.w], 1)
    return out

# ---------------------------------------------------------------- writing
def _prims(m, col):
    """Per material: merged vertices and indices. Vertices split where the uv handedness changes, so tangents never cancel."""
    for k in np.unique(m.m):
        f = m.f[m.m == k]; a = m.uv[f]; s = ((a[:, 1, 0] - a[:, 0, 0]) * (a[:, 2, 1] - a[:, 0, 1]) - (a[:, 2, 0] - a[:, 0, 0]) * (a[:, 1, 1] - a[:, 0, 1])) >= 0; vi = f.ravel(); hand = np.repeat(s, 3)
        key = np.column_stack([np.round(m.v[vi] * 2e4), np.round(m.n[vi] * 500), np.round(m.uv[vi] * 2e4), np.round(col[vi] * 255), hand]).astype(np.int64); _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); inv = inv.reshape(-1); order = np.argsort(first); rank = np.empty(len(order), int); rank[order] = np.arange(len(order)); first = first[order]; inv = rank[inv]
        t = inv.reshape(-1, 3); ok = (t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 0] != t[:, 2]); t = t[ok]; u = np.unique(t); re = np.full(len(first), -1); re[u] = np.arange(len(u)); q = vi[first[u]]; yield MATS[k], m.v[q], norm(m.n[q]), m.uv[q], col[q], re[t]
def write(path, model, uvmap=None):
    """uvmap(node, lod, mesh) -> mesh with final uvs (atlas materials). Returns triangle counts per level."""
    bin_, views, acc, meshes, mats, nodes, roots = bytearray(), [], [], [], [], [], []
    def push(arr, kind, comp, target, **kw):
        while len(bin_) % 4: bin_.append(0)
        views.append(dict(buffer=0, byteOffset=len(bin_), byteLength=arr.nbytes, target=target)); bin_.extend(arr.tobytes()); acc.append(dict(bufferView=len(views) - 1, componentType=comp, count=len(arr), type=kind, **kw)); return len(acc) - 1
    index = {}
    for k, n in model.nodes.items():
        p = n.pivot - (model.nodes[n.parent].pivot if n.parent else 0); d = dict(name=k)
        if np.abs(p).max() > 1e-7: d['translation'] = [round(float(x), 6) for x in p]
        if n.rot is not None: d['rotation'] = quat(*n.rot)
        index[k] = len(nodes); nodes.append(d)
    for k, n in model.nodes.items(): (roots if n.parent is None else nodes[index[n.parent]].setdefault('children', [])).append(index[k])
    counts = []
    for lod in range(model.levels):
        cols = colours(model, lod); counts.append(model.tris(lod))
        for k, n in model.nodes.items():
            if lod not in n.lods or not n.lods[lod].tris: continue
            m = n.lods[lod]; m = uvmap(k, lod, m) if uvmap else m; prims = []
            for mat, v, nn, uv, c, t in _prims(m, cols[k]):
                if mat not in mats: mats.append(mat)
                v = (v - n.pivot).astype('<f4'); at = dict(POSITION=push(v, 'VEC3', 5126, 34962, min=[float(x) for x in v.min(0)], max=[float(x) for x in v.max(0)]), NORMAL=push(nn.astype('<f4'), 'VEC3', 5126, 34962), TEXCOORD_0=push(np.column_stack([uv[:, 0], 1 - uv[:, 1]]).astype('<f4'), 'VEC2', 5126, 34962), COLOR_0=push(np.clip(np.rint(c * 255), 0, 255).astype('u1'), 'VEC4', 5121, 34962, normalized=True))
                big = len(v) > 65535; prims.append(dict(attributes=at, indices=push(t.ravel().astype('<u4' if big else '<u2'), 'SCALAR', 5125 if big else 5123, 34963), material=mats.index(mat)))
            meshes.append(dict(name=f'{model.name}_{k}_{lod}', primitives=prims)); single = max(n.lods) == 0
            if single: nodes[index[k]]['mesh'] = len(meshes) - 1
            else: nodes.append(dict(name=f'{k}_LOD{lod}', mesh=len(meshes) - 1)); nodes[index[k]].setdefault('children', []).append(len(nodes) - 1)
    while len(bin_) % 4: bin_.append(0)
    j = json.dumps(dict(asset=dict(version='2.0', generator='Prairie Static props/farm'), scene=0, scenes=[dict(nodes=roots)], nodes=nodes, meshes=meshes, materials=[dict(name=x) for x in mats], buffers=[dict(byteLength=len(bin_))], bufferViews=views, accessors=acc), separators=(',', ':')).encode(); j += b' ' * (-len(j) % 4)
    with open(path, 'wb') as f: f.write(struct.pack('<III', 0x46546C67, 2, 28 + len(j) + len(bin_)) + struct.pack('<II', len(j), 0x4E4F534A) + j + struct.pack('<II', len(bin_), 0x004E4942) + bytes(bin_))
    return counts

# ---------------------------------------------------------------- reading
def read(path):
    """Primitives of a .glb with world matrices: list of dicts node, lod, mat, v, n, uv (v up), c, f. Coordinates as in the file."""
    b = open(path, 'rb').read(); n = struct.unpack_from('<I', b, 12)[0]; j = json.loads(b[20:20 + n]); base = 20 + n + 8; T = {5120: 'i1', 5121: 'u1', 5122: '<i2', 5123: '<u2', 5125: '<u4', 5126: '<f4'}; W = dict(SCALAR=1, VEC2=2, VEC3=3, VEC4=4, MAT4=16)
    def get(i):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]; dt = np.dtype(T[a['componentType']]); w = W[a['type']]; st = v.get('byteStride', dt.itemsize * w); o = base + v.get('byteOffset', 0) + a.get('byteOffset', 0); r = np.ndarray((a['count'], w), dt, b, o, (st, dt.itemsize)).copy(); return r / {1: 255.0 if dt.kind == 'u' else 127.0, 2: 65535.0 if dt.kind == 'u' else 32767.0}[dt.itemsize] if a.get('normalized') else r
    def mat(nd):
        x, y, z, w = nd.get('rotation', (0, 0, 0, 1)); R = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]); M = np.eye(4); M[:3, :3] = R * np.array(nd.get('scale', (1, 1, 1)), float); M[:3, 3] = nd.get('translation', (0, 0, 0)); return M
    out = []; nodes = j['nodes']; world = {}
    def walk(i, M, path_):
        nd = nodes[i]; M = M @ mat(nd); nm = nd.get('name', f'node{i}'); world[nm] = M; path2 = path_ + [nm]
        if 'mesh' in nd:
            for p in j['meshes'][nd['mesh']]['primitives']:
                a = p['attributes']; v = get(a['POSITION']); N = get(a['NORMAL']); uv = get(a['TEXCOORD_0']).astype(float) if 'TEXCOORD_0' in a else np.zeros((len(v), 2)); uv[:, 1] = 1 - uv[:, 1]; c = get(a['COLOR_0']) if 'COLOR_0' in a else np.tile([1.0, 0, 0, 0], (len(v), 1)); c = c if c.shape[1] == 4 else np.column_stack([c, np.ones(len(v))]); f = get(p['indices']).astype(int).reshape(-1, 3) if 'indices' in p else np.arange(len(v)).reshape(-1, 3)
                lod = int(nm[-1]) if len(nm) > 5 and nm[-5:-1] == '_LOD' else -1; out.append(dict(node=nm, path=path2, lod=lod, mat=j['materials'][p['material']]['name'] if 'material' in p else 'default', v=v @ M[:3, :3].T + M[:3, 3], n=norm(N @ np.linalg.inv(M[:3, :3])), uv=uv, c=c, f=f))
        for q in nd.get('children', []): walk(q, M, path2)
    for r in j['scenes'][j.get('scene', 0)]['nodes']: walk(r, np.eye(4), [])
    last = {}
    for p in out:
        if p['lod'] >= 0: last[p['node'][:-5]] = max(last.get(p['node'][:-5], 0), p['lod'])
    return out, world, last
def level(prims, last, lod): return [p for p in prims if p['lod'] < 0 or p['lod'] == min(lod, last[p['node'][:-5]])]
