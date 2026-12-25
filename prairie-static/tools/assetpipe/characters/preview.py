"""Small Cycles harness for looking at characters while they are being built. Not part of the shipped data.

Meshes come in as numpy arrays in the file frame (metres, +Y up, +Z forward, +X the character's left) and are turned into Blender's Z-up frame here.
"""
import math, os
import numpy as np
import bpy

THREADS = int(os.environ.get('PS_THREADS', '2'))


def to_blender(v):
    v = np.asarray(v, np.float64)
    return np.stack([v[..., 0], -v[..., 2], v[..., 1]], -1)


def reset(w=480, h=640, spp=24, transparent=False):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    s.render.engine = 'CYCLES'
    s.cycles.device = 'CPU'
    s.cycles.samples = spp
    s.cycles.use_denoising = True
    s.cycles.denoiser = 'OPENIMAGEDENOISE'
    s.cycles.use_adaptive_sampling = True
    s.cycles.adaptive_threshold = 0.03
    s.cycles.max_bounces = 5
    s.cycles.diffuse_bounces = 2
    s.cycles.glossy_bounces = 2
    s.cycles.transparent_max_bounces = 24
    s.cycles.transmission_bounces = 3
    s.cycles.caustics_reflective = False
    s.cycles.caustics_refractive = False
    s.render.threads_mode = 'FIXED'
    s.render.threads = THREADS
    s.render.resolution_x, s.render.resolution_y = w, h
    s.render.resolution_percentage = 100
    s.render.film_transparent = transparent
    s.render.use_persistent_data = True
    s.view_settings.view_transform = 'AgX'
    s.view_settings.look = 'None'
    s.world = bpy.data.worlds.new('w')
    return s


def mesh(name, verts, faces, uvs=None, mat=None, normals=None, colors=None, face_mats=None, smooth=True):
    """faces: (n,3) or (n,4) ints, uvs: per corner (n,k,2) or per vertex (v,2)"""
    faces = np.asarray(faces)
    me = bpy.data.meshes.new(name)
    k = faces.shape[1]
    me.vertices.add(len(verts)); me.vertices.foreach_set('co', to_blender(verts).astype(np.float32).ravel())
    me.loops.add(faces.size); me.loops.foreach_set('vertex_index', faces.astype(np.int32).ravel())
    me.polygons.add(len(faces)); me.polygons.foreach_set('loop_start', np.arange(0, faces.size, k, dtype=np.int32))
    if uvs is not None:
        uvs = np.asarray(uvs, np.float32)
        if uvs.ndim == 2:
            uvs = uvs[faces]
        me.uv_layers.new(name='UVMap').data.foreach_set('uv', uvs.reshape(-1))
    me.update(calc_edges=True)
    me.polygons.foreach_set('use_smooth', np.full(len(faces), smooth))
    if normals is not None:
        n = to_blender(normals).astype(np.float32)
        if len(n) == len(verts):
            n = n[faces.reshape(-1)]
        me.normals_split_custom_set(n.reshape(-1, 3).tolist())
    if colors is not None:
        a = me.color_attributes.new('Col', 'FLOAT_COLOR', 'POINT')
        a.data.foreach_set('color', np.asarray(colors, np.float32).ravel())
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if mat is not None:
        for m in (mat if isinstance(mat, (list, tuple)) else [mat]):
            me.materials.append(m)
        if face_mats is not None:
            me.polygons.foreach_set('material_index', np.asarray(face_mats, np.int32))
    return ob


def image(path_or_array, srgb=True, name=None):
    if isinstance(path_or_array, str):
        im = bpy.data.images.load(path_or_array, check_existing=True)
    else:
        a = np.asarray(path_or_array, np.float32)
        h, w = a.shape[:2]
        im = bpy.data.images.new(name or 'img', w, h, alpha=True, float_buffer=False)
        px = np.ones((h, w, 4), np.float32); px[..., :a.shape[2]] = a[::-1]
        im.pixels.foreach_set(px.ravel()); im.update(); im.pack()
    im.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    return im


def material(name, albedo=None, normal=None, mask=None, color=(0.8, 0.8, 0.8), rough=0.6, sss=0.0, sss_radius=(1.0, 0.35, 0.2), sss_scale=0.004, alpha=False, normal_scale=1.0,
             spec=0.5, aniso=0.0, sheen=0.0, use_vcol_ao=False, tint=None, coat=0.0, metallic=0.0, tiling=(1, 1), detail=None, detail_tiling=(1, 1), cutoff=None, emission=0.0, backface=False):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; nd, lk = nt.nodes, nt.links
    b = next(n for n in nd if n.type == 'BSDF_PRINCIPLED')
    b.inputs['Roughness'].default_value = rough
    b.inputs['Specular IOR Level'].default_value = spec
    b.inputs['Metallic'].default_value = metallic
    b.inputs['Coat Weight'].default_value = coat
    if sheen:
        b.inputs['Sheen Weight'].default_value = sheen
    if aniso:
        b.inputs['Anisotropic'].default_value = aniso
    if sss:
        b.inputs['Subsurface Weight'].default_value = sss
        b.inputs['Subsurface Radius'].default_value = sss_radius
        b.inputs['Subsurface Scale'].default_value = sss_scale
    uv = nd.new('ShaderNodeUVMap')
    mp = nd.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (tiling[0], tiling[1], 1); lk.new(uv.outputs[0], mp.inputs[0])

    def tex(p, srgb, vec=None):
        t = nd.new('ShaderNodeTexImage'); t.image = image(p, srgb) if not isinstance(p, bpy.types.Image) else p
        lk.new((vec or mp).outputs[0], t.inputs[0]); return t
    col = None
    if albedo is not None:
        t = tex(albedo, True); col = t.outputs[0]
        if alpha:
            if cutoff is not None:
                g = nd.new('ShaderNodeMath'); g.operation = 'GREATER_THAN'; g.inputs[1].default_value = cutoff; lk.new(t.outputs[1], g.inputs[0]); lk.new(g.outputs[0], b.inputs['Alpha'])
            else:
                lk.new(t.outputs[1], b.inputs['Alpha'])
    if tint is not None:
        if col is None:
            color = tuple(tint[:3])
        else:
            x = nd.new('ShaderNodeMix'); x.data_type = 'RGBA'; x.blend_type = 'MULTIPLY'; x.inputs[0].default_value = 1; lk.new(col, x.inputs[6]); x.inputs[7].default_value = (*tint[:3], 1); col = x.outputs[2]
    if use_vcol_ao:
        a = nd.new('ShaderNodeVertexColor'); a.layer_name = 'Col'; sp = nd.new('ShaderNodeSeparateColor'); lk.new(a.outputs[0], sp.inputs[0])
        x = nd.new('ShaderNodeMix'); x.data_type = 'RGBA'; x.blend_type = 'MULTIPLY'; x.inputs[0].default_value = 1
        if col is None:
            x.inputs[6].default_value = (*color[:3], 1)
        else:
            lk.new(col, x.inputs[6])
        cb = nd.new('ShaderNodeCombineColor'); [lk.new(sp.outputs[0], cb.inputs[i]) for i in range(3)]; lk.new(cb.outputs[0], x.inputs[7]); col = x.outputs[2]
    if col is not None:
        lk.new(col, b.inputs['Base Color'])
    else:
        b.inputs['Base Color'].default_value = (*color[:3], 1)
    if mask is not None:
        t = tex(mask, False); sm = nd.new('ShaderNodeMath'); sm.operation = 'SUBTRACT'; sm.inputs[0].default_value = 1; lk.new(t.outputs[1], sm.inputs[1]); lk.new(sm.outputs[0], b.inputs['Roughness'])
        sp = nd.new('ShaderNodeSeparateColor'); lk.new(t.outputs[0], sp.inputs[0]); lk.new(sp.outputs[0], b.inputs['Metallic'])
    if normal is not None:
        t = tex(normal, False); nm = nd.new('ShaderNodeNormalMap'); nm.inputs[0].default_value = normal_scale; lk.new(t.outputs[0], nm.inputs[1]); lk.new(nm.outputs[0], b.inputs['Normal'])
    if alpha:
        m.surface_render_method = 'BLENDED'
    return m


def world(color=(0.5, 0.6, 0.75), strength=0.8, gradient=None):
    w = bpy.context.scene.world; w.use_nodes = True
    nt = w.node_tree; bg = next(n for n in nt.nodes if n.type == 'BACKGROUND')
    bg.inputs[1].default_value = strength; bg.inputs[0].default_value = (*color, 1)
    if gradient is not None:       # list of (elevation -1..1, rgb)
        tc = nt.nodes.new('ShaderNodeTexCoord'); sx = nt.nodes.new('ShaderNodeSeparateXYZ'); nt.links.new(tc.outputs['Generated'], sx.inputs[0])
        mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs[1].default_value = -1; mr.inputs[2].default_value = 1; nt.links.new(sx.outputs[2], mr.inputs[0])
        r = nt.nodes.new('ShaderNodeValToRGB'); e = r.color_ramp.elements
        while len(e) > 1:
            e.remove(e[-1])
        e[0].position = (gradient[0][0] + 1) / 2; e[0].color = (*gradient[0][1], 1)
        for p, c in gradient[1:]:
            q = e.new((p + 1) / 2); q.color = (*c, 1)
        nt.links.new(mr.outputs[0], r.inputs[0]); nt.links.new(r.outputs[0], bg.inputs[0])


def sun(direction, color, strength, angle=1.0):
    """direction the light comes from, in the file frame"""
    from mathutils import Vector
    l = bpy.data.lights.new('sun', 'SUN'); l.color = color; l.energy = strength; l.angle = math.radians(angle)
    o = bpy.data.objects.new('sun', l); bpy.context.scene.collection.objects.link(o)
    d = Vector(to_blender(np.array(direction, float)).tolist()).normalized(); o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = d.to_track_quat('Z', 'Y')
    return o


def area(pos, target, size, color, power):
    from mathutils import Vector
    l = bpy.data.lights.new('area', 'AREA'); l.color = color; l.energy = power; l.size = size
    o = bpy.data.objects.new('area', l); bpy.context.scene.collection.objects.link(o)
    p, t = Vector(to_blender(np.array(pos, float)).tolist()), Vector(to_blender(np.array(target, float)).tolist())
    o.location = p; o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = (p - t).to_track_quat('Z', 'Y')
    return o


def ground(size=30, color=(0.12, 0.10, 0.07), y=0.0):
    v = np.array([[-size, y, -size], [size, y, -size], [size, y, size], [-size, y, size]], float)
    return mesh('ground', v, np.array([[3, 2, 1, 0]]), mat=material('ground', color=color, rough=0.95))


def camera(pos, target, fov=30.0, dof=None):
    from mathutils import Vector
    c = bpy.data.cameras.new('cam'); c.sensor_fit = 'VERTICAL'; c.angle_y = math.radians(fov); c.clip_start = 0.01
    o = bpy.data.objects.new('cam', c); bpy.context.scene.collection.objects.link(o)
    p, t = Vector(to_blender(np.array(pos, float)).tolist()), Vector(to_blender(np.array(target, float)).tolist())
    o.location = p; o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = (p - t).to_track_quat('Z', 'Y')
    if dof:
        c.dof.use_dof = True; c.dof.aperture_fstop = dof; c.dof.focus_distance = (p - t).length
    bpy.context.scene.camera = o
    return o


def render(path):
    s = bpy.context.scene
    s.render.filepath = path; s.render.image_settings.file_format = 'PNG'
    bpy.ops.render.render(write_still=True)
    return path


def studio():
    """neutral look-dev light: soft key, cool sky, faint rim"""
    world(gradient=[(-1, (0.10, 0.09, 0.08)), (-0.05, (0.22, 0.21, 0.20)), (0.1, (0.45, 0.50, 0.58)), (1, (0.55, 0.65, 0.85))], strength=0.55)
    sun((0.55, 0.75, 0.8), (1.0, 0.95, 0.88), 2.6, 12)


def low_sun():
    """the game's hero light: 4 degree sun, warm, cool storm ceiling, dark ground"""
    world(gradient=[(-1, (0.05, 0.045, 0.035)), (-0.02, (0.10, 0.085, 0.06)), (0.0, (1.0, 0.55, 0.22)), (0.12, (0.62, 0.50, 0.38)), (0.3, (0.16, 0.20, 0.26)), (1, (0.09, 0.115, 0.15))], strength=0.9)
    sun((0.80, 0.10, 0.60), (1.0, 0.60, 0.30), 4.2, 1.2)


def overcast():
    world(gradient=[(-1, (0.10, 0.10, 0.09)), (-0.02, (0.20, 0.20, 0.19)), (0.05, (0.45, 0.50, 0.55)), (1, (0.85, 0.92, 1.0))], strength=0.85)
    sun((0.2, 1.0, 0.35), (0.95, 0.97, 1.0), 0.6, 90)
