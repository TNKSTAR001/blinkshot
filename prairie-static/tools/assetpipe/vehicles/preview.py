"""Cycles previews for the vehicle assets. Used as a library by the build scripts and on the command line against the shipped GLB:

    /opt/psvenv/bin/python preview.py <file.glb[.bytes]> <out.png> --view front34 --mode final|clay|zebra|ao|dirt --lod 0 --res 960x540 --spp 24
"""
import sys, os, json, math, time
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__)); UNITY = os.path.join(HERE, '..', '..', '..', 'unity', 'PrairieStatic', 'Assets', 'PrairieStatic', 'Resources')
TEX = os.path.join(UNITY, 'Textures'); MATJSON = os.path.join(UNITY, 'Data', 'Materials', 'vehicles.json')

# position (x left, y up, z forward), target, vertical field of view in degrees
VIEWS = {
    'front34': ((4.6, 1.55, 5.6), (0.05, 0.95, 0.25), 27), 'front34r': ((-4.4, 1.35, 5.8), (0.0, 0.95, 0.35), 27), 'rear34': ((4.7, 1.9, -5.9), (0.0, 0.95, -0.25), 27), 'rear34r': ((-4.8, 1.7, -5.8), (0.0, 0.95, -0.2), 27),
    'side': ((60, 1.0, -0.145), (0, 1.0, -0.145), None), 'front': ((0, 1.05, 60), (0, 1.05, 0), None), 'rear': ((0, 1.05, -60), (0, 1.05, 0), None), 'top': ((0, 60, -0.145), (0, 0, -0.145), None),
    'face': ((1.05, 1.18, 5.1), (0.12, 0.90, 2.5), 26), 'chase': ((0.0, 2.9, -8.2), (0, 1.35, 2.0), 45), 'hood': ((2.6, 1.9, 3.7), (0.35, 1.12, 1.9), 34),
    'eye': ((0.39, 1.575, 0.14), (0.36, 1.33, 1.6), 62), 'eyeright': ((0.39, 1.575, 0.14), (-0.55, 1.12, 0.9), 62), 'dash': ((0.40, 1.42, 0.30), (0.36, 1.13, 0.85), 50), 'cabin': ((-0.62, 1.62, -0.72), (0.25, 1.10, 0.75), 70),
    'wheel': ((2.05, 0.72, 2.75), (0.92, 0.42, 1.80), 30), 'bedview': ((1.7, 2.75, -4.4), (0, 1.0, -1.9), 36), 'low': ((3.2, 0.28, 3.3), (0.0, 0.52, 0.2), 34), 'under': ((1.9, 0.16, -4.6), (0, 0.50, -1.4), 40),
    'interior_rear': ((0.0, 1.62, 0.45), (0.0, 1.0, -0.8), 70), 'roofgear': ((1.7, 2.7, -1.9), (0.0, 1.98, -0.1), 34),
}

def V(p): return (p[0], -p[2], p[1])           # glTF axes to Blender

def new_scene(res, spp, threads=2):
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True); s = bpy.context.scene; s.render.engine = 'CYCLES'; s.render.threads_mode = 'FIXED'; s.render.threads = threads; s.cycles.samples = spp; s.cycles.use_denoising = True
    s.render.resolution_x, s.render.resolution_y = res; s.cycles.max_bounces = 6; s.cycles.diffuse_bounces = 2; s.cycles.glossy_bounces = 3; s.cycles.transmission_bounces = 6; s.cycles.transparent_max_bounces = 12; s.cycles.caustics_reflective = s.cycles.caustics_refractive = False
    s.render.film_transparent = False; s.view_settings.view_transform = 'AgX'; return s

def camera(view, res, ortho=None):
    import bpy, mathutils
    pos, tgt, fov = VIEWS[view] if isinstance(view, str) else view; c = bpy.data.cameras.new('c'); o = bpy.data.objects.new('c', c); bpy.context.scene.collection.objects.link(o); bpy.context.scene.camera = o
    p, t = mathutils.Vector(V(pos)), mathutils.Vector(V(tgt)); o.location = p; d = t - p; o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler() if abs(d.normalized().z) < 0.999 else (0, 0, math.pi)
    if fov is None: c.type = 'ORTHO'; c.ortho_scale = ortho or 6.3; c.clip_end = 200
    else: c.sensor_fit = 'VERTICAL'; c.angle = math.radians(fov); c.clip_start = 0.01
    return o

def world(kind='dusk', sun_az=286, sun_el=6.0, strength=1.0):
    """dusk: low amber band under a blue-grey ceiling. Azimuth is measured like a compass with +Z (vehicle forward) as north."""
    import bpy
    w = bpy.data.worlds.new('w'); bpy.context.scene.world = w; w.use_nodes = True; t = w.node_tree; nd = t.nodes; L = t.links.new; nd.clear(); out = nd.new('ShaderNodeOutputWorld'); bg = nd.new('ShaderNodeBackground'); L(bg.outputs[0], out.inputs[0]); bg.inputs[1].default_value = strength
    tc = nd.new('ShaderNodeTexCoord'); sep = nd.new('ShaderNodeSeparateXYZ'); L(tc.outputs['Generated'], sep.inputs[0])
    if kind == 'zebra':
        m = nd.new('ShaderNodeMath'); m.operation = 'MULTIPLY'; m.inputs[1].default_value = 34.0; a = nd.new('ShaderNodeMath'); a.operation = 'ARCSINE'; L(sep.outputs[2], a.inputs[0]); L(a.outputs[0], m.inputs[0]); s = nd.new('ShaderNodeMath'); s.operation = 'SINE'; L(m.outputs[0], s.inputs[0])
        g = nd.new('ShaderNodeMath'); g.operation = 'GREATER_THAN'; g.inputs[1].default_value = 0; L(s.outputs[0], g.inputs[0]); L(g.outputs[0], bg.inputs[0]); return
    if kind == 'studio':
        r = nd.new('ShaderNodeValToRGB'); mr = nd.new('ShaderNodeMapRange'); mr.inputs[1].default_value = -1; mr.inputs[2].default_value = 1; L(sep.outputs[2], mr.inputs[0]); L(mr.outputs[0], r.inputs[0]); e = r.color_ramp.elements; e[0].position = 0.45; e[0].color = (.18, .18, .19, 1); e[1].position = 1.0; e[1].color = (1.0, 1.02, 1.05, 1); L(r.outputs[0], bg.inputs[0]); sun((40, 38, 30), 2.2, (1, .97, .92), 4); return
    r = nd.new('ShaderNodeValToRGB'); mr = nd.new('ShaderNodeMapRange'); mr.inputs[1].default_value = -0.12; mr.inputs[2].default_value = 0.88; L(sep.outputs[2], mr.inputs[0]); L(mr.outputs[0], r.inputs[0]); cr = r.color_ramp; cr.elements[0].position = 0.0; cr.elements[0].color = (.045, .040, .030, 1)
    cr.elements[1].position = 1.0; cr.elements[1].color = (.13, .16, .21, 1)
    for p, c in ((.115, (.06, .053, .04)), (.125, (.95, .58, .27)), (.20, (.80, .56, .34)), (.29, (.33, .33, .36)), (.5, (.17, .195, .245))): e = cr.elements.new(p); e.color = (*c, 1)
    # brighter toward the sun's side of the sky
    az = math.radians(sun_az); sx, sz = math.sin(az), math.cos(az); dt = nd.new('ShaderNodeVectorMath'); dt.operation = 'DOT_PRODUCT'; dt.inputs[1].default_value = V((-sx, 0, sz)); L(tc.outputs['Generated'], dt.inputs[0]); mm = nd.new('ShaderNodeMapRange'); mm.inputs[1].default_value = -1; mm.inputs[2].default_value = 1; mm.inputs[3].default_value = 0.42; mm.inputs[4].default_value = 1.5
    L(dt.outputs['Value'], mm.inputs[0]); mx = nd.new('ShaderNodeVectorMath'); mx.operation = 'SCALE'; L(r.outputs[0], mx.inputs[0]); L(mm.outputs[0], mx.inputs['Scale']); L(mx.outputs[0], bg.inputs[0]); el = math.radians(sun_el); sun((-sx * math.cos(el), math.sin(el), sz * math.cos(el)), 3.4, (1.0, .66, .36), 1.2)

def sun(direction, energy, color, size):
    import bpy, mathutils
    l = bpy.data.lights.new('s', 'SUN'); l.energy = energy; l.color = color; l.angle = math.radians(size); o = bpy.data.objects.new('s', l); bpy.context.scene.collection.objects.link(o); o.rotation_euler = mathutils.Vector(V(direction)).to_track_quat('Z', 'Y').to_euler()

def ground(color=(.075, .07, .062), y=0.0, rough=.9):
    import bpy
    me = bpy.data.meshes.new('g'); s = 60; me.from_pydata([(-s, -s, y), (s, -s, y), (s, s, y), (-s, s, y)], [], [(0, 1, 2, 3)]); o = bpy.data.objects.new('g', me); bpy.context.scene.collection.objects.link(o); m = bpy.data.materials.new('g'); m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*color, 1); b.inputs['Roughness'].default_value = rough
    nt = m.node_tree; n = nt.nodes.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = 90; n.inputs['Detail'].default_value = 6; bp = nt.nodes.new('ShaderNodeBump'); bp.inputs['Strength'].default_value = .35; bp.inputs['Distance'].default_value = .02; tc = nt.nodes.new('ShaderNodeTexCoord'); nt.links.new(tc.outputs['Object'], n.inputs['Vector']); nt.links.new(n.outputs[0], bp.inputs['Height']); nt.links.new(bp.outputs[0], b.inputs['Normal']); me.materials.append(m); return o

def bl_mesh(name, m, mats, colors=True):
    """Blender object from a kit mesh, custom normals kept."""
    import bpy
    me = bpy.data.meshes.new(name); n, k = len(m.v), len(m.f); me.vertices.add(n); me.vertices.foreach_set('co', np.stack([m.v[:, 0], -m.v[:, 2], m.v[:, 1]], 1).ravel()); me.loops.add(3 * k); me.loops.foreach_set('vertex_index', m.f.ravel().astype(np.int32)); me.polygons.add(k); me.polygons.foreach_set('loop_start', np.arange(0, 3 * k, 3, dtype=np.int32))
    me.update(); me.polygons.foreach_set('use_smooth', np.ones(k, bool)); uv = me.uv_layers.new(name='UVMap'); u = np.nan_to_num(m.uv)[m.f.ravel()]; uv.data.foreach_set('uv', u.astype(np.float32).ravel())
    if colors: ca = me.color_attributes.new('Color', 'FLOAT_COLOR', 'POINT'); ca.data.foreach_set('color', m.c.astype(np.float32).ravel())
    ids = np.unique(m.m); lut = np.zeros(int(ids.max()) + 1, np.int32) if len(ids) else np.zeros(1, np.int32)
    for i, j in enumerate(ids): lut[j] = i; me.materials.append(mats(int(j)))
    me.polygons.foreach_set('material_index', lut[m.m]); nn = np.stack([m.n[:, 0], -m.n[:, 2], m.n[:, 1]], 1); me.normals_split_custom_set_from_vertices([tuple(x) for x in nn]); ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob

_img = {}
def image(name, srgb):
    import bpy
    for e in ('.png', '.jpg'):
        p = os.path.join(TEX, name + e)
        if os.path.exists(p):
            if (p, srgb) not in _img: i = bpy.data.images.load(p, check_existing=False); i.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'; i.alpha_mode = 'CHANNEL_PACKED'; _img[(p, srgb)] = i
            return _img[(p, srgb)]
    return None

def lib_material(name, lib):
    """Approximates the game's Lit and Glass shaders from the material library entry."""
    import bpy
    d = lib.get(name); m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree; L = t.links.new; b = t.nodes['Principled BSDF']
    if d is None: b.inputs['Base Color'].default_value = (1, 0, 1, 1); print('no material entry for', name); return m
    col = list(d.get('color', [1, 1, 1, 1])); sh = d.get('shader', 'Lit'); til = d.get('tiling', [1, 1]); N = t.nodes.new
    uv = N('ShaderNodeTexCoord'); mp = N('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (til[0], til[1], 1); L(uv.outputs['UV'], mp.inputs[0]); vc = N('ShaderNodeVertexColor'); vc.layer_name = 'Color'; sp_ = N('ShaderNodeSeparateColor'); L(vc.outputs[0], sp_.inputs[0])
    def tex(key, srgb):
        i = image(d[key], srgb) if d.get(key) else None
        if d.get(key) and i is None: print('missing texture', d[key])
        if i is None: return None
        n = N('ShaderNodeTexImage'); n.image = i; L(mp.outputs[0], n.inputs[0]); return n
    a = tex('albedo', True); mx = N('ShaderNodeVectorMath'); mx.operation = 'MULTIPLY'; mx.inputs[1].default_value = col[:3]
    if a: L(a.outputs[0], mx.inputs[0])
    else: mx.inputs[0].default_value = (1, 1, 1)
    ao = N('ShaderNodeVectorMath'); ao.operation = 'SCALE'; L(mx.outputs[0], ao.inputs[0]); am = N('ShaderNodeMapRange'); am.inputs[3].default_value = 0.25; am.inputs[4].default_value = 1.0; L(sp_.outputs[0], am.inputs[0]); L(am.outputs[0], ao.inputs['Scale']); L(ao.outputs[0], b.inputs['Base Color'])
    k = tex('mask', False); met, smo = d.get('metallic', 0), d.get('smoothness', 0.5)
    if k:
        s2 = N('ShaderNodeSeparateColor'); L(k.outputs[0], s2.inputs[0]); L(s2.outputs[0], b.inputs['Metallic']); r = N('ShaderNodeMath'); r.operation = 'MULTIPLY_ADD'; r.inputs[1].default_value = -smo if smo > 0 else -1; r.inputs[2].default_value = 1; L(k.outputs[1], r.inputs[0]); L(r.outputs[0], b.inputs['Roughness'])
        if met <= 0: b.inputs['Metallic'].default_value = 0
    else: b.inputs['Metallic'].default_value = met; b.inputs['Roughness'].default_value = 1 - smo
    n = tex('normal', False)
    if n: nm = N('ShaderNodeNormalMap'); nm.inputs[0].default_value = d.get('normalScale', 1); L(n.outputs[0], nm.inputs[1]); L(nm.outputs[0], b.inputs['Normal'])
    em = d.get('emission')
    if em and max(em) > 0:
        e = N('ShaderNodeVectorMath'); e.operation = 'MULTIPLY'; e.inputs[1].default_value = em
        if a: L(a.outputs[0], e.inputs[0])
        else: e.inputs[0].default_value = (1, 1, 1)
        L(e.outputs[0], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = 1
    if sh == 'Glass':
        o = t.nodes['Material Output']; tr = N('ShaderNodeBsdfTransparent'); al = col[3] if len(col) > 3 else .2; tr.inputs[0].default_value = (*[1 - al * (1 - c) for c in col[:3]], 1); gl = N('ShaderNodeBsdfGlossy'); gl.inputs['Roughness'].default_value = 1 - smo; mxs = N('ShaderNodeMixShader'); fr = N('ShaderNodeFresnel'); fr.inputs[0].default_value = 1.5
        if a:                                            # textured glass (frit, dirt) covers with alpha
            mb = N('ShaderNodeMixShader'); L(a.outputs[1], mb.inputs[0]); L(tr.outputs[0], mb.inputs[1]); df = N('ShaderNodeBsdfDiffuse'); L(a.outputs[0], df.inputs[0]); L(df.outputs[0], mb.inputs[2]); L(mb.outputs[0], mxs.inputs[1])
        else: L(tr.outputs[0], mxs.inputs[1])
        L(fr.outputs[0], mxs.inputs[0]); L(gl.outputs[0], mxs.inputs[2]); L(mxs.outputs[0], o.inputs[0])
    elif d.get('cutoff', 0) > 0 and a:
        g = N('ShaderNodeMath'); g.operation = 'GREATER_THAN'; g.inputs[1].default_value = d['cutoff']; L(a.outputs[1], g.inputs[0]); L(g.outputs[0], b.inputs['Alpha'])
    return m

def flat(name, color, rough=.5, metal=0.0, emit=0.0, glass=False):
    import bpy
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*color, 1); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    if emit: b.inputs['Emission Color'].default_value = (*color, 1); b.inputs['Emission Strength'].default_value = emit
    if glass:
        t = m.node_tree; o = t.nodes['Material Output']; tr = t.nodes.new('ShaderNodeBsdfTransparent'); tr.inputs[0].default_value = (*color, 1); gl = t.nodes.new('ShaderNodeBsdfGlossy'); gl.inputs['Roughness'].default_value = .02; mx = t.nodes.new('ShaderNodeMixShader'); fr = t.nodes.new('ShaderNodeFresnel'); t.links.new(fr.outputs[0], mx.inputs[0]); t.links.new(tr.outputs[0], mx.inputs[1]); t.links.new(gl.outputs[0], mx.inputs[2]); t.links.new(mx.outputs[0], o.inputs[0])
    return m

def render(out):
    import bpy
    s = bpy.context.scene; s.render.filepath = out; t = time.time(); bpy.ops.render.render(write_still=True); print(f'rendered {out} in {time.time()-t:.1f}s')

def main(argv):
    import argparse, bpy
    a = argparse.ArgumentParser(); a.add_argument('glb'); a.add_argument('out'); a.add_argument('--view', default='front34'); a.add_argument('--mode', default='final'); a.add_argument('--lod', type=int, default=0); a.add_argument('--res', default='960x540'); a.add_argument('--spp', type=int, default=24); a.add_argument('--world', default='dusk'); a.add_argument('--hide', default=''); a.add_argument('--only', default=''); a.add_argument('--open', default=''); a.add_argument('--exposure', type=float, default=0.0); a.add_argument('--sun', default='286,6')
    a.add_argument('--cam', default=''); a = a.parse_args(argv); res = tuple(int(x) for x in a.res.split('x')); s = new_scene(res, a.spp); s.view_settings.exposure = a.exposure
    import shutil, tempfile
    p = a.glb
    if p.endswith('.bytes'): d = tempfile.mkdtemp(); p = os.path.join(d, 'm.glb'); shutil.copy(a.glb, p)
    bpy.ops.import_scene.gltf(filepath=p); lib = json.load(open(MATJSON))['materials']
    for o in list(bpy.data.objects):
        n = o.name
        if '_LOD' in n and not n.split('_LOD')[1].startswith(str(a.lod)): o.hide_render = True
        if any(h and h in n for h in a.hide.split(',')): o.hide_render = True
        if a.only and o.type == 'MESH' and not any(h in n for h in a.only.split(',')): o.hide_render = True
    for q in filter(None, a.open.split(',')):                     # e.g. door_fl:y:60
        n, ax, dg = q.split(':'); o = bpy.data.objects[n]; o.rotation_mode = 'XYZ'; i, sg = {'x': (0, 1), 'y': (2, 1), 'z': (1, -1)}[ax]; o.rotation_euler[i] += math.radians(float(dg)) * sg
    clay = flat('clay', (.42, .42, .42), .45); chrome = flat('zebra', (.9, .9, .9), .0, 1.0); cache = {}
    for o in bpy.data.objects:
        if o.type != 'MESH': continue
        for sl in o.material_slots:
            n = sl.material.name.split('.')[0]
            if n not in cache: cache[n] = clay if a.mode == 'clay' else chrome if a.mode == 'zebra' else lib_material(n, lib)
            sl.material = cache[n]
    az, el = [float(x) for x in a.sun.split(',')]; world('zebra' if a.mode == 'zebra' else a.world, az, el); ground(); v = a.view
    if a.cam: q = [float(x) for x in a.cam.split(',')]; v = (q[:3], q[3:6], q[6] if q[6] > 0 else None)
    camera(v, res); render(a.out)
if __name__ == '__main__': main(sys.argv[1:])
