"""Shared back end for the vehicle and prop models: material folding, atlas UVs, detail levels and the GLB writer."""
import json, struct, os
import numpy as np
from scipy.spatial import cKDTree
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from kit import *
import kit, bake
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..')); RES = os.path.join(ROOT, 'unity/PrairieStatic/Assets/PrairieStatic/Resources'); TEXDIR, MODELS = os.path.join(RES, 'Textures'), os.path.join(RES, 'Models')

# ---- solid colours folded into one palette material: name -> (sRGB colour, metallic, smoothness)
SOLID = {'veh_silver': ((.62, .62, .61), .85, .62), 'veh_red': ((.62, .08, .06), 0, .50), 'veh_blue': ((.10, .24, .52), 0, .50), 'veh_orange': ((.86, .39, .10), 0, .46), 'veh_bone': ((.80, .77, .69), 0, .42), 'veh_dark': ((.035, .035, .037), 0, .18), 'veh_frit': ((.030, .030, .032), 0, .80), 'veh_bulb': ((.94, .93, .88), 0, .75), 'veh_needle': ((.95, .45, .12), 0, .35), 'veh_pinstripe': ((.115, .085, .070), 0, .72),
         'veh_strap': ((.78, .42, .07), 0, .16), 'veh_webbing': ((.115, .115, .120), 0, .24), 'veh_enamel': ((.42, .10, .085), 0, .88), 'veh_paper': ((.86, .84, .77), 0, .22), 'solid_trim': ((.135, .135, .140), 0, .34), 'solid_rubber': ((.105, .105, .108), 0, .22), 'solid_chrome': ((.78, .78, .77), .95, .82), 'solid_alloy': ((.60, .60, .60), .85, .50), 'solid_steel': ((.120, .118, .115), .2, .35), 'solid_cast': ((.26, .22, .19), .4, .28), 'solid_dash': ((.200, .190, .180), 0, .30), 'solid_plastic': ((.49, .455, .405), 0, .32),
         'solid_seat': ((.45, .425, .39), 0, .16), 'solid_carpet': ((.235, .222, .205), 0, .10), 'solid_canvas': ((.27, .265, .225), 0, .15), 'solid_lamp': ((.80, .80, .78), .6, .85), 'solid_amber': ((.80, .42, .06), 0, .88), 'solid_white': ((.85, .85, .82), 0, .70), 'solid_tyre': ((.125, .122, .118), 0, .16), 'solid_wheel': ((.56, .56, .555), .75, .52), 'solid_liner': ((.120, .120, .122), 0, .22), 'solid_redlens': ((.50, .045, .035), 0, .88), 'solid_mirror': ((.55, .58, .60), .9, .95)}
SLOT = {k: i for i, k in enumerate(SOLID)}; SOLID_N = 8                  # 8 x 8 swatches
def solid_uv(name): i = SLOT[name]; return np.array([(i % SOLID_N + .5) / SOLID_N, 1 - (i // SOLID_N + .5) / SOLID_N])
FAR = {'veh_trim': 'solid_trim', 'veh_rubber': 'solid_rubber', 'veh_chrome': 'solid_chrome', 'veh_alloy': 'solid_alloy', 'veh_steel': 'solid_steel', 'veh_cast': 'solid_cast', 'veh_dash': 'solid_dash', 'veh_wrap': 'solid_dash', 'veh_plastic': 'solid_plastic', 'veh_vinyl': 'solid_plastic', 'veh_seat': 'solid_seat', 'veh_carpet': 'solid_carpet', 'veh_mat': 'solid_rubber', 'veh_headliner': 'solid_plastic', 'veh_canvas': 'solid_canvas', 'veh_reflector': 'solid_lamp', 'veh_lens_clear': 'solid_lamp', 'veh_lens_amber': 'solid_amber', 'veh_lens_white': 'solid_white', 'veh_lens_red': 'solid_redlens', 'veh_liner': 'solid_liner', 'veh_gauge': 'veh_dark', 'veh_lcd': 'veh_dark', 'veh_print': 'veh_dark', 'veh_mirror': 'solid_mirror', 'veh_tread': 'solid_alloy'}

def fold(m, names=None):
    """Moves solid-colour faces onto the palette material."""
    m = split_mats(m); s = MID('veh_solid')
    for k in SOLID:
        if k not in MATS: continue
        q = m.m == MID(k)
        if q.any(): m.uv[np.unique(m.f[q])] = solid_uv(k); m.m[q] = s
    return m
def split_mats(m):
    """Gives every (vertex, material, chart) its own vertex so UVs can differ."""
    if not m.tris: return m.copy()
    key = np.stack([m.f.ravel(), np.repeat(m.m, 3), np.repeat(m.ch, 3)], 1); u, inv = np.unique(key, axis=0, return_inverse=True); i = u[:, 0]; return Mesh(m.v[i], inv.reshape(-1, 3), m.n[i], m.uv[i], m.m.copy(), m.ch.copy(), m.c[i])
def fill_uv(m):
    """Box-projected metric UVs wherever a part came without any."""
    bad = np.isnan(m.uv).any(1); fb = bad[m.f].any(1)
    if not fb.any(): return m
    a, b = m.sub(~fb), boxuv(m.sub(fb)); return join([a, b]) if a.tris else b
def atlas_charts(meshes, mat, W, H, pad=3, extra=(), weight=None):
    """Packs all metric charts of one material; rewrites UVs to 0-1. extra: sizes in metres of reserved swatches. weight(chart) scales a chart's share of the map."""
    mi = MID(mat); box = {}
    for m in meshes:
        q = (m.m == mi) & (m.ch >= 0)
        for c in np.unique(m.ch[q]): u = m.uv[np.unique(m.f[q & (m.ch == c)])]; a, b = u.min(0), u.max(0); o = box.get(c); box[c] = (a, b) if o is None else (np.minimum(a, o[0]), np.maximum(b, o[1]))
    ks = list(box); w = {c: (weight(c) if weight else 1.0) for c in ks}; sizes = [tuple((box[c][1] - box[c][0]) * w[c]) for c in ks] + list(extra); k, pos = bake.pack(sizes, W, H, pad); out = {}
    for c, (x, y, t) in zip(ks, pos): out[c] = (x + pad, y + pad, t)
    for m in meshes:
        q = (m.m == mi) & (m.ch >= 0)
        for c in np.unique(m.ch[q]):
            i = np.unique(m.f[q & (m.ch == c)]); a, b = box[c]; x, y, t = out[c]; u = (m.uv[i] - a) * w[c] * k
            if t: u = np.stack([u[:, 1], (b[0] - a[0]) * w[c] * k - u[:, 0]], 1)
            m.uv[i] = np.stack([(x + u[:, 0]) / W, 1 - (y + u[:, 1]) / H], 1)
    return k, [(p[0] + pad, p[1] + pad, p[2]) for p in pos[len(ks):]]

# ---- detail levels
def weld(m, by_mat=True):
    q = np.round(m.v / 2e-5).astype(np.int64)
    if by_mat:                                                       # vertices of different materials or charts stay apart, so their borders are kept
        fm = np.zeros(len(m.v), int); fm[m.f.ravel()] = np.repeat(m.m * 200003 + m.ch, 3); q = np.column_stack([q, fm])
    _, inv = np.unique(q, axis=0, return_inverse=True); inv = inv.ravel(); f = inv[m.f]; first = np.zeros(inv.max() + 1, int); first[inv[::-1]] = np.arange(len(inv))[::-1]; ok = (f[:, 0] != f[:, 1]) & (f[:, 1] != f[:, 2]) & (f[:, 0] != f[:, 2]); return m.v[first], f, ok
def components(m):
    v, f, ok = weld(m); n = len(v); g = coo_matrix((np.ones(len(f) * 2), (np.concatenate([f[:, 0], f[:, 1]]), np.concatenate([f[:, 1], f[:, 2]]))), (n, n)); _, l = connected_components(g, False); return l[f[:, 0]]
def drop_small(m, size, keep=()):
    """Removes loose pieces whose largest extent is under size."""
    if not m.tris or size <= 0: return m
    l = components(m); lo = np.full((l.max() + 1, 3), 1e9); hi = -lo
    for k in range(3): np.minimum.at(lo, l, m.v[m.f[:, k]]); np.maximum.at(hi, l, m.v[m.f[:, k]])
    big = np.sort(hi - lo, 1); ok = (big[:, 2] >= size) & (big[:, 1] >= size * .22); fm = np.isin(m.m, [MID(k) for k in keep]) if keep else np.zeros(m.tris, bool); return m.sub(ok[l] | fm)
def decimate(m, target, planar=0.0):
    """Edge-collapse in Blender on a copy welded per material and chart; normals and colours are taken back from the source surface."""
    import bpy
    if m.tris <= max(target, 12): return m.copy()
    v, f, ok = weld(m); f, uvf, mf, cf = f[ok], m.uv[m.f[ok]], m.m[ok], m.ch[ok]; me = bpy.data.meshes.new('d'); me.vertices.add(len(v)); me.vertices.foreach_set('co', v.ravel()); n = len(f); me.loops.add(n * 3); me.loops.foreach_set('vertex_index', f.ravel().astype(np.int32)); me.polygons.add(n); me.polygons.foreach_set('loop_start', np.arange(0, n * 3, 3, dtype=np.int32)); me.polygons.foreach_set('loop_total', np.full(n, 3, np.int32))
    ids = np.unique(np.stack([mf, cf], 1), axis=0, return_inverse=True); me.polygons.foreach_set('material_index', np.zeros(n, np.int32)); a = me.attributes.new('tag', 'INT', 'FACE'); a.data.foreach_set('value', ids[1].ravel().astype(np.int32)); ul = me.uv_layers.new(name='u'); ul.data.foreach_set('uv', np.nan_to_num(uvf).reshape(-1).astype(np.float32)); me.update(calc_edges=True); me.validate(); ob = bpy.data.objects.new('d', me); bpy.context.scene.collection.objects.link(ob); md = ob.modifiers.new('d', 'DECIMATE'); md.ratio = max(target / n, .001); md.use_collapse_triangulate = True
    dg = bpy.context.evaluated_depsgraph_get(); ev = ob.evaluated_get(dg); r = ev.to_mesh(); r.calc_loop_triangles(); nt = len(r.loop_triangles); vv = np.empty(len(r.vertices) * 3); r.vertices.foreach_get('co', vv); tl = np.empty(nt * 3, int); r.loop_triangles.foreach_get('loops', tl); lv = np.empty(len(r.loops), int); r.loops.foreach_get('vertex_index', lv); pi = np.empty(nt, int); r.loop_triangles.foreach_get('polygon_index', pi); tg = np.empty(len(r.polygons), int); r.attributes['tag'].data.foreach_get('value', tg); uu = np.empty(len(r.loops) * 2); r.uv_layers['u'].data.foreach_get('uv', uu); ev.to_mesh_clear(); bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)
    vv = vv.reshape(-1, 3); T = lv[tl].reshape(-1, 3); U = uu.reshape(-1, 2)[tl].reshape(-1, 3, 2); tag = tg[pi]; mc = ids[0][tag]; P = vv[T]; fn = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); ar = np.linalg.norm(fn, axis=1); g = ar > 1e-10; P, U, mc, fn = P[g], U[g], mc[g], fn[g] / ar[g][:, None]
    sf = m.f; bc = np.array([(1, 0, 0), (0, 1, 0), (0, 0, 1), (1 / 3, 1 / 3, 1 / 3), (.5, .5, 0), (0, .5, .5), (.5, 0, .5)]); sp_ = np.einsum('kj,ijd->ikd', bc, m.v[sf]).reshape(-1, 3); sn = norm(np.einsum('kj,ijd->ikd', bc, m.n[sf])).reshape(-1, 3); sc = np.einsum('kj,ijd->ikd', bc, m.c[sf]).reshape(-1, 4); st = np.repeat(m.m * 200003 + m.ch, len(bc)); q = P.reshape(-1, 3); t_ = np.repeat(mc[:, 0] * 200003 + mc[:, 1], 3); fnr = np.repeat(fn, 3, 0); N = fnr.copy(); C_ = np.tile([1., .3, 0, 0], (len(q), 1))
    for t in np.unique(t_):
        i = np.where(t_ == t)[0]; j = np.where(st == t)[0]
        if not len(j): continue
        k = min(8, len(j)); d, w = cKDTree(sp_[j]).query(q[i], k=k); d, w = d.reshape(len(i), -1), w.reshape(len(i), -1); al = np.einsum('ikd,id->ik', sn[j][w], fnr[i]); score = np.where(al > .35, d - al * .002, d + 10); b = score.argmin(1); r_ = np.arange(len(i)); good = al[r_, b] > .35; N[i] = np.where(good[:, None], sn[j][w[r_, b]], fnr[i]); C_[i] = sc[j][w[r_, b]]
    return Mesh(q, np.arange(len(q)).reshape(-1, 3), N, U.reshape(-1, 2), mc[:, 0], mc[:, 1], C_)

# ---- writer
def quat(R):
    R = np.asarray(R, float); w = np.sqrt(max(0, 1 + R[0, 0] + R[1, 1] + R[2, 2])) / 2
    if w > 1e-3: q = np.array([(R[2, 1] - R[1, 2]) / (4 * w), (R[0, 2] - R[2, 0]) / (4 * w), (R[1, 0] - R[0, 1]) / (4 * w), w])
    else:
        i = int(np.argmax(np.diag(R))); j, k = (i + 1) % 3, (i + 2) % 3; t = np.sqrt(max(1e-12, 1 + R[i, i] - R[j, j] - R[k, k])); q = np.zeros(4); q[i] = t / 2; q[j] = (R[j, i] + R[i, j]) / (2 * t); q[k] = (R[k, i] + R[i, k]) / (2 * t); q[3] = (R[k, j] - R[j, k]) / (2 * t)
    return (q / np.linalg.norm(q)).tolist()
class Glb:
    def __init__(s): s.bin, s.views, s.acc, s.meshes, s.nodes, s.mats, s.cache = bytearray(), [], [], [], [], [], {}
    def data(s, a, comp, typ, target, norm_=False, bounds=False):
        while len(s.bin) % 4: s.bin.append(0)
        s.views.append({'buffer': 0, 'byteOffset': len(s.bin), 'byteLength': a.nbytes, 'target': target}); s.bin += a.tobytes(); d = {'bufferView': len(s.views) - 1, 'componentType': comp, 'count': len(a), 'type': typ}
        if norm_: d['normalized'] = True
        if bounds: d['min'], d['max'] = a.min(0).tolist(), a.max(0).tolist()
        s.acc.append(d); return len(s.acc) - 1
    def mat(s, name):
        if name not in s.mats: s.mats.append(name)
        return s.mats.index(name)
    def mesh(s, m, name):
        pr = []
        for mi in np.unique(m.m):
            q = m.sub(m.m == mi); f = q.f.ravel(); A = np.column_stack([np.round(q.v[f], 5), np.round(q.n[f], 3), np.round(q.uv[f], 5), np.round(np.clip(q.c[f], 0, 1) * 255)]).astype(np.float32); u, inv = np.unique(A, axis=0, return_inverse=True); inv = inv.ravel()
            order = np.full(len(u), -1); seq = np.unique(inv, return_index=True)[1].argsort(); order[seq] = np.arange(len(u)); u = u[seq]; idx = order[inv]      # keep the order of first use for the vertex cache
            tri = idx.reshape(-1, 3); ok = (tri[:, 0] != tri[:, 1]) & (tri[:, 1] != tri[:, 2]) & (tri[:, 0] != tri[:, 2]); tri = tri[ok]
            if not len(tri): continue
            n = norm(u[:, 3:6]).astype(np.float32); uv = u[:, 6:8].copy(); uv[:, 1] = 1 - uv[:, 1]; col = u[:, 8:12].astype(np.uint8); it = np.uint16 if len(u) < 65535 else np.uint32
            pr.append({'attributes': {'POSITION': s.data(np.ascontiguousarray(u[:, :3]), 5126, 'VEC3', 34962, bounds=True), 'NORMAL': s.data(n, 5126, 'VEC3', 34962), 'TEXCOORD_0': s.data(np.ascontiguousarray(uv), 5126, 'VEC2', 34962), 'COLOR_0': s.data(np.ascontiguousarray(col), 5121, 'VEC4', 34962, True)}, 'indices': s.data(tri.ravel().astype(it), 5123 if it is np.uint16 else 5125, 'SCALAR', 34963), 'material': s.mat(MATS[mi]), 'mode': 4})
        s.meshes.append({'name': name, 'primitives': pr}); return len(s.meshes) - 1
    def node(s, name, t=None, r=None, mesh=None, parent=None, extras=None):
        d = {'name': name}
        if t is not None and np.abs(t).max() > 1e-7: d['translation'] = [round(float(x), 6) for x in t]
        if r is not None: d['rotation'] = [round(x, 7) for x in quat(r)]
        if mesh is not None: d['mesh'] = mesh
        if extras: d['extras'] = extras
        s.nodes.append(d); i = len(s.nodes) - 1
        if parent is not None: s.nodes[parent].setdefault('children', []).append(i)
        return i
    def save(s, path, roots, extras=None, generator='Prairie Static vehicle pipeline'):
        while len(s.bin) % 4: s.bin.append(0)
        j = {'asset': {'version': '2.0', 'generator': generator, 'copyright': 'Prairie Static project, original work'}, 'scene': 0, 'scenes': [{'nodes': roots}], 'nodes': s.nodes, 'meshes': s.meshes, 'materials': [{'name': m, 'pbrMetallicRoughness': {'baseColorFactor': [.7, .7, .7, 1], 'metallicFactor': 0, 'roughnessFactor': .6}} for m in s.mats], 'accessors': s.acc, 'bufferViews': s.views, 'buffers': [{'byteLength': len(s.bin)}]}
        if extras: j['asset']['extras'] = extras
        b = json.dumps(j, separators=(',', ':')).encode(); b += b' ' * (-len(b) % 4); data = struct.pack('<III', 0x46546C67, 2, 12 + 8 + len(b) + 8 + len(s.bin)) + struct.pack('<II', len(b), 0x4E4F534A) + b + struct.pack('<II', len(s.bin), 0x004E4942) + bytes(s.bin); os.makedirs(os.path.dirname(path), exist_ok=True); open(path, 'wb').write(data); return len(data)
def write(scene_levels, order, path, extras=None):
    """scene_levels: list of {node name: Mesh in world space}; order: Scene whose nodes give pivots, parents and frames. Parents must come before children."""
    G = Glb(); idx = {}; frame = {}; roots = []; done = {}
    top = G.node(os.path.basename(path).split('.')[0]); roots.append(top)
    names = []
    def visit(k):
        if k in names: return
        p = order.nodes[k].parent
        if p: visit(p)
        names.append(k)
    for k in order.nodes: visit(k)
    for k in names:
        n = order.nodes[k]; R = np.eye(3) if n.rot is None else np.asarray(n.rot, float); pr, pp = frame.get(n.parent, (np.eye(3), np.zeros(3))); frame[k] = (R, n.pivot); idx[k] = G.node(k, pr.T @ (n.pivot - pp), pr.T @ R if (n.rot is not None or not np.allclose(pr, np.eye(3))) else None, None, idx[n.parent] if n.parent else top, n.extras or None)
        lv = [(i, L[k]) for i, L in enumerate(scene_levels) if k in L and L[k] is not None and L[k].tris]
        if len(scene_levels) > 1 and lv:                                # a level without a mesh is an empty node, so the part disappears there
            have = {i for i, _ in lv}
            for i in range(len(scene_levels)):
                if i not in have: G.node(f'{k}_LOD{i}', parent=idx[k])
        for i, m in lv:
            q = m.copy(); q.v = (q.v - n.pivot) @ R; q.n = q.n @ R; key = (np.round(q.v[q.f], 4).tobytes(), q.m.tobytes()); h = hash(key)
            if h not in done: done[h] = G.mesh(q, f'{k}_LOD{i}')
            G.node(f'{k}_LOD{i}' if len(scene_levels) > 1 else k + '_mesh', None, None, done[h], idx[k])
    return G.save(path, roots, extras)
