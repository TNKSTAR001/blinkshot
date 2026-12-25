"""Quick stills through rast.c: sub-second looks while modelling, with the material library when it exists.

    python fastview.py <file.glb[.bytes]> <out.png> --view front34 --mode lit|clay|zebra|vcol|normal --lod 0
"""
import ctypes as C, os, sys, json, math, struct, subprocess, hashlib, tempfile
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); BUILD = os.environ.get('PS_WORK', os.path.join(tempfile.gettempdir(), 'ps_vehicles')); os.makedirs(BUILD, exist_ok=True)
EW, EH, ENL = 256, 128, 7
class TexC(C.Structure): _fields_ = [('px', C.POINTER(C.c_uint8) * 14), ('w', C.c_int * 14), ('h', C.c_int * 14), ('n', C.c_int), ('srgb', C.c_int)]
class MatC(C.Structure): _fields_ = [('col', C.c_float * 4), ('emis', C.c_float * 4)] + [(k, C.c_float) for k in ('metallic', 'smooth', 'occl', 'nscale', 'cutoff', 'coat', 'coatSmooth', 'tu', 'tv', 'pad')] + [(k, C.c_int) for k in ('shader', 'a', 'n', 'm')]
class ViewC(C.Structure): _fields_ = [('env', C.c_void_p), ('sunDir', C.c_float * 3), ('sunCol', C.c_float * 3), ('eye', C.c_float * 3), ('vp', C.c_float * 16), ('svp', C.c_float * 16), ('ground', C.c_float), ('exposure', C.c_float), ('groundCol', C.c_float * 3), ('W', C.c_int), ('H', C.c_int), ('SM', C.c_int), ('mode', C.c_int), ('threads', C.c_int), ('bg', C.c_float)]
class GeoC(C.Structure): _fields_ = [(k, C.c_void_p) for k in ('pos', 'nor', 'uv', 'col', 'tan', 'tri', 'mat')] + [('nt', C.c_int), ('mats', C.c_void_p), ('tex', C.c_void_p)]
_lib = None
def lib():
    global _lib
    if _lib is None:
        src = os.path.join(HERE, 'rast.c'); h = hashlib.sha1(open(src, 'rb').read()).hexdigest()[:12]; so = os.path.join(BUILD, f'rast_{h}.so')
        if not os.path.exists(so): subprocess.check_call(['gcc', '-O3', '-march=native', '-ffast-math', '-fno-finite-math-only', '-fopenmp', '-shared', '-fPIC', '-o', so, src, '-lm'])
        _lib = C.CDLL(so)
    return _lib
def ptr(a): return a.ctypes.data_as(C.c_void_p)

def sky(kind, az, el):
    """Lat-long radiance; x = east (+X left of the vehicle in glTF axes), z = forward."""
    v = (np.arange(EH) + .5) / EH * np.pi; u = ((np.arange(EW) + .5) / EW - .5) * 2 * np.pi; U, V_ = np.meshgrid(u, v); D = np.stack([np.sin(V_) * np.sin(U), np.cos(V_), np.sin(V_) * np.cos(U)], -1); y = D[..., 1]; a = math.radians(az); s = np.array([-math.sin(a), 0, math.cos(a)]); f = .5 + .5 * (D @ s)
    if kind == 'studio': c = np.interp(y, [-1, -.05, 0, .4, 1], [.10, .13, .30, .55, 1.0])[..., None] * np.array([.98, 1, 1.03]); box = ((np.abs(D[..., 0] - .55) < .22) & (y > .35) & (y < .8)) | ((np.abs(D[..., 0] + .6) < .10) & (y > .1) & (y < .8)); return c + box[..., None] * 2.2
    if kind == 'overcast': return np.interp(y, [-1, -.02, .02, .3, 1], [.05, .06, .42, .55, .8])[..., None] * np.array([.93, .98, 1.05])
    t = np.array([-1, -.03, 0.0, .03, .09, .17, .30, .50, 1.0]); col = np.array([(.040, .036, .028), (.055, .049, .037), (.62, .40, .20), (.98, .60, .28), (.72, .52, .32), (.34, .335, .35), (.20, .22, .26), (.145, .17, .215), (.12, .145, .19)]); c = np.stack([np.interp(y, t, col[:, i]) for i in range(3)], -1); return c * (.40 + 1.15 * f[..., None] ** 1.5) * np.where(y[..., None] > 0, 1.15, 1)
_env = {}
def environment(kind='dusk', az=286, el=6):
    k = (kind, az, el)
    if k not in _env:
        p = os.path.join(BUILD, f'env_{kind}_{az:g}_{el:g}.npy')
        if os.path.exists(p): _env[k] = np.load(p)
        else: s = np.ascontiguousarray(sky(kind, az, el), np.float32); d = np.zeros((ENL * EH, EW, 3), np.float32); lib().prefilter(ptr(s), ptr(d), 192); _env[k] = d; np.save(p, d)
    return _env[k]

class Textures:
    def __init__(s, folder): s.folder, s.names, s.list, s.keep = folder, {}, [], []
    def get(s, name, srgb):
        if not name: return -1
        if (name, srgb) in s.names: return s.names[(name, srgb)]
        p = next((os.path.join(s.folder, name + e) for e in ('.png', '.jpg') if os.path.exists(os.path.join(s.folder, name + e))), None)
        if p is None: print('missing texture', name); s.names[(name, srgb)] = -1; return -1
        im = Image.open(p).convert('RGBA'); return s.put((name, srgb), im, srgb)
    def put(s, key, im, srgb):
        t = TexC(); t.srgb = int(srgb); l = 0
        while l < 14:
            a = np.ascontiguousarray(np.asarray(im, np.uint8)).copy(); s.keep.append(a); t.px[l] = a.ctypes.data_as(C.POINTER(C.c_uint8)); t.w[l], t.h[l] = im.size; l += 1
            if max(im.size) == 1: break
            im = im.resize((max(1, im.size[0] // 2), max(1, im.size[1] // 2)), Image.BOX)
        t.n = l; s.list.append(t); s.names[key] = len(s.list) - 1; return s.names[key]

def look_at(eye, tgt, fov, W, H, ortho=None, up=(0, 1, 0), near=.02, far=300):
    e, t = np.array(eye, float), np.array(tgt, float); f = t - e; f /= np.linalg.norm(f); up = np.array(up, float); up = np.array([0, 0, 1.0]) if abs(f @ up) > .999 else up; s = np.cross(f, up); s /= np.linalg.norm(s); u = np.cross(s, f); M = np.eye(4); M[:3, :3] = [s, u, -f]; M[:3, 3] = -M[:3, :3] @ e
    if ortho: P = np.diag([2 / ortho, 2 / (ortho * H / W), -2 / (far - near) / 2, 1.0]); P[2, 3] = -near / (far - near)
    else: k = 1 / math.tan(math.radians(fov) / 2); P = np.array([[k * H / W, 0, 0, 0], [0, k, 0, 0], [0, 0, far / (near - far), near * far / (near - far)], [0, 0, -1, 0]])
    return P @ M
def tangents(pos, nor, uv, tri):
    p, w = pos[tri], uv[tri]; e1, e2 = p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]; d1, d2 = w[:, 1] - w[:, 0], w[:, 2] - w[:, 0]; det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]; r = np.where(np.abs(det) > 1e-14, 1 / np.where(np.abs(det) > 1e-14, det, 1), 0)[:, None]; su = (e1 * d2[:, 1:] - e2 * d1[:, 1:]) * r; sv = (e2 * d1[:, :1] - e1 * d2[:, :1]) * r; T = np.zeros_like(pos); B = np.zeros_like(pos)
    for k in range(3): np.add.at(T, tri[:, k], su); np.add.at(B, tri[:, k], sv)
    T -= nor * np.einsum('ij,ij->i', nor, T)[:, None]; l = np.linalg.norm(T, axis=1, keepdims=True); T = np.where(l > 1e-9, T / np.maximum(l, 1e-9), [1, 0, 0]); s = np.where(np.einsum('ij,ij->i', np.cross(nor, T), B) < 0, -1, 1); return np.column_stack([T, s])
def mat_of(d, T):
    m = MatC(); srgb = lambda c: c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4; col = list(d.get('color', [1, 1, 1, 1])); col += [1] * (4 - len(col)); masked = bool(d.get('mask'))
    for i in range(3): m.col[i] = srgb(col[i]) if not d.get('_linear') else col[i]
    m.col[3] = col[3]; e = d.get('emission') or [0, 0, 0]
    for i in range(3): m.emis[i] = e[i]
    fl = d.get('floats', {}); m.metallic = d.get('metallic', 1 if masked else 0); m.smooth = d.get('smoothness', 1 if masked else .35); m.occl = d.get('occlusion', 1); m.nscale = d.get('normalScale', 1); m.cutoff = d.get('cutoff', 0); m.coat = fl.get('_Coat', 0); m.coatSmooth = fl.get('_CoatSmoothness', .93); m.tu, m.tv = d.get('tiling', [1, 1]); m.shader = {'Glass': 1, 'Emissive': 2}.get(d.get('shader', 'Lit'), 0); m.a = T.get(d.get('albedo'), True); m.n = T.get(d.get('normal'), False); m.m = T.get(d.get('mask'), False); return m
def flat_mat(color, rough=.5, metal=0.0, shader='Lit', alpha=1.0): return {'color': [*color, alpha], '_linear': True, 'metallic': metal, 'smoothness': 1 - rough, 'shader': shader}

def shot(mesh, lib_, names, out, view, res=(960, 540), mode='lit', world='dusk', sun=(286, 6), ss=2, ground=0.0, expo=1.0, folder=None, threads=2, bg=0.0, ortho=None, T=None, gcol=(.085, .078, .066)):
    """mesh: kit.Mesh with everything in place. lib_: name -> material dict. names: material id -> name."""
    import preview
    pos, tgt, fov = preview.VIEWS[view] if isinstance(view, str) else view; W, H = res[0] * ss, res[1] * ss; T = T or Textures(folder or preview.TEX); mats = (MatC * max(1, len(names)))()
    for i, n in enumerate(names): mats[i] = mat_of(lib_.get(n, flat_mat((.8, 0, .8))), T)
    f32 = lambda a: np.ascontiguousarray(a, np.float32); P, N, U, Cc = f32(mesh.v), f32(mesh.n), f32(np.nan_to_num(mesh.uv)), f32(mesh.c); F, M = np.ascontiguousarray(mesh.f, np.int32), np.ascontiguousarray(mesh.m, np.int32); Tn = f32(tangents(mesh.v, mesh.n, np.nan_to_num(mesh.uv), mesh.f)); tex = (TexC * max(1, len(T.list)))(*T.list) if T.list else (TexC * 1)()
    vp = look_at(pos, tgt, fov, W, H, None if fov else (ortho or 6.3)); az, el = math.radians(sun[0]), math.radians(sun[1]); sd = np.array([-math.sin(az) * math.cos(el), math.sin(el), math.cos(az) * math.cos(el)]); svp = look_at(np.array([0, .9, 0]) + sd * 12, (0, .9, 0), None, 100, 100, 7.4, near=1, far=26); env = environment(world, *sun)
    v = ViewC(); v.env = env.ctypes.data; v.sunDir[:] = sd; sc = {'dusk': (6.4, 3.7, 1.75), 'studio': (2.6, 2.5, 2.4), 'overcast': (0, 0, 0)}[world]; v.sunCol[:] = sc; v.eye[:] = pos; v.vp[:] = vp.astype(np.float32).ravel(); v.svp[:] = svp.astype(np.float32).ravel(); v.ground = -100 if ground is None else ground; v.groundCol[:] = gcol; v.W, v.H, v.SM, v.threads = W, H, 2048, threads; v.mode = {'lit': 0, 'clay': 1, 'zebra': 2, 'vcol': 3, 'normal': 4}[mode]; v.bg = bg
    g = GeoC(); g.pos, g.nor, g.uv, g.col, g.tan, g.tri, g.mat = [a.ctypes.data for a in (P, N, U, Cc, Tn, F, M)]; g.nt = len(F); g.mats = C.addressof(mats); g.tex = C.addressof(tex); img = np.zeros((H, W, 3), np.float32)
    # soft contact shadow under the vehicle for the preview ground
    occ = np.ones((384, 256), np.float32)
    if ground is not None:
        from scipy.ndimage import gaussian_filter
        q = mesh.v[mesh.v[:, 1] < 1.2]; h = np.zeros((384, 256)); ix = ((q[:, 0] + 4) * 32).astype(int); iz = ((q[:, 2] + 6) * 32).astype(int); k = (ix >= 0) & (iz >= 0) & (ix < 256) & (iz < 384); h[iz[k], ix[k]] = 1; h = gaussian_filter(np.minimum(gaussian_filter(h, 3) * 6, 1), 5); occ = np.ascontiguousarray(1 - .82 * h, np.float32)
    lib().render(C.byref(v), C.byref(g), ptr(img), ptr(occ)); img = img.reshape(H // ss, ss, W // ss, ss, 3)
    img = np.minimum(img, 12).mean((1, 3)) * expo
    if mode in ('lit', 'clay'): a = img * 1.05; img = (a * (2.51 * a + .03)) / (a * (2.43 * a + .59) + .14)
    img = np.clip(img, 0, 1); img = np.where(img <= .0031308, img * 12.92, 1.055 * img ** (1 / 2.4) - .055) if mode != 'normal' else img; Image.fromarray((img * 255 + .5).astype(np.uint8)).save(out); return out

def read_glb(path, lod=0, hide=(), only=(), pose=None):
    """Flattens a GLB into one kit.Mesh for a detail level, following the game loader's rules. pose: {node: (axis, degrees)}."""
    from kit import Mesh, join, rotm
    b = open(path, 'rb').read(); n = struct.unpack_from('<I', b, 12)[0]; j = json.loads(b[20:20 + n]); bin_ = b[28 + n:]; mats = [m['name'] for m in j['materials']]
    def acc(i):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]; t = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8, 5122: np.int16, 5120: np.int8}[a['componentType']]; k = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]; o = v.get('byteOffset', 0) + a.get('byteOffset', 0); st = v.get('byteStride', 0) or k * np.dtype(t).itemsize; r = np.ndarray((a['count'], k), t, bin_, o, (st, np.dtype(t).itemsize)).astype(float)
        return r / {np.uint8: 255, np.uint16: 65535, np.int16: 32767, np.int8: 127}.get(t, 1) if a.get('normalized') else r
    last = {}
    for q in j['nodes']:
        s = q['name'].rsplit('_LOD', 1)
        if len(s) == 2: last[s[0]] = max(last.get(s[0], 0), int(s[1]))
    out = []
    def walk(i, R, t):
        q = j['nodes'][i]; nm = q['name']; s = nm.rsplit('_LOD', 1)
        if len(s) == 2 and int(s[1]) != min(lod, last[s[0]]): return
        if any(h and h in nm for h in hide): return
        x, y, z, w = q.get('rotation', [0, 0, 0, 1]); r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
        if pose and nm in pose: r = r @ rotm(*pose[nm])
        t2 = t + R @ np.array(q.get('translation', [0, 0, 0]), float); R2 = R @ r @ np.diag(q.get('scale', [1, 1, 1]))
        if 'mesh' in q and (not only or any(o in nm for o in only)):
            for p in j['meshes'][q['mesh']]['primitives']: a = p['attributes']; v = acc(a['POSITION']); uv = acc(a['TEXCOORD_0']) if 'TEXCOORD_0' in a else np.zeros((len(v), 2)); uv = uv * [1, -1] + [0, 1]; m = Mesh(v @ R2.T + t2, acc(p['indices']).astype(int).reshape(-1, 3), acc(a['NORMAL']) @ R2.T, uv, 0, -1, acc(a['COLOR_0']) if 'COLOR_0' in a else None); m.m[:] = p.get('material', 0); out.append(m)
        for c in q.get('children', []): walk(c, R2, t2)
    for r in j['scenes'][0]['nodes']: walk(r, np.eye(3), np.zeros(3))
    return join(out), mats

if __name__ == '__main__':
    import argparse, preview
    a = argparse.ArgumentParser(); a.add_argument('glb'); a.add_argument('out'); a.add_argument('--view', default='front34'); a.add_argument('--mode', default='lit'); a.add_argument('--lod', type=int, default=0); a.add_argument('--res', default='960x540'); a.add_argument('--world', default='dusk'); a.add_argument('--sun', default='286,6'); a.add_argument('--hide', default=''); a.add_argument('--only', default=''); a.add_argument('--pose', default='', help='node:axis:deg,...'); a.add_argument('--cam', default='', help='px,py,pz,tx,ty,tz,fov'); a.add_argument('--expo', type=float, default=1.0); a.add_argument('--ss', type=int, default=2); a.add_argument('--noground', action='store_true'); a = a.parse_args()
    pose = {q.split(':')[0]: (q.split(':')[1], float(q.split(':')[2])) for q in filter(None, a.pose.split(','))}; m, names = read_glb(a.glb, a.lod, [x for x in a.hide.split(',') if x], [x for x in a.only.split(',') if x], pose); lb = json.load(open(preview.MATJSON))['materials'] if os.path.exists(preview.MATJSON) else {}
    v = a.view
    if a.cam: q = [float(x) for x in a.cam.split(',')]; v = (q[:3], q[3:6], q[6] or None)
    print(m.tris, 'triangles', m.bounds()); shot(m, lb, names, a.out, v, tuple(int(x) for x in a.res.split('x')), a.mode, a.world, tuple(float(x) for x in a.sun.split(',')), a.ss, None if a.noground else 0.0, a.expo)
