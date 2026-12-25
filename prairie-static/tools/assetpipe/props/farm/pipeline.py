"""Builds the farm props.

    pipeline.py [--out DIR] [--size 1024] [names...]     draft: only these models, atlas in DIR (default $PS_WORK/draft)
    pipeline.py --final                                  everything: models, atlases, tiled textures and props_farm.json into the Unity project

A draft of one model gets an atlas of its own, so it is quick; the final run packs each family into one shared atlas."""
import json, os, sys, time
os.environ.setdefault('OMP_NUM_THREADS', '2'); os.environ.setdefault('OPENBLAS_NUM_THREADS', '2'); HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import kit, glb, bake, look
FAMILIES = dict(machines=('farm_machines', 'prop_farm_machines', 2048), yard=('farm_yard', 'prop_farm_yard', 2048), debris=('farm_debris', 'prop_farm_debris', 1024))
MODULES = ('field', 'yard', 'power', 'tractor', 'truck', 'implements', 'debris')
def tiled(stem, metres, **k): return dict(dict(shader='Lit', albedo=stem + '_a', normal=stem + '_n', mask=stem + '_m', metallic=1.0, smoothness=1.0, tiling=[round(1 / m, 5) for m in (metres if isinstance(metres, tuple) else (metres, metres))]), **k)
def pack():
    """props_farm.json: atlases, own tiles, and tinted entries that point at the material artist's textures."""
    dust = {'_Dust': .12}
    m = dict(
        farm_machines=tiled('prop_farm_machines', 1.0, floats=dict(dust), notes='Atlas: tractor, truck, disc, auger. 0..1 uvs.'), farm_yard=tiled('prop_farm_yard', 1.0, floats=dict(dust), notes='Atlas: tanks, signs, windmill, pole hardware, lamp. 0..1 uvs.'), farm_debris=tiled('prop_farm_debris', 1.0, notes='Atlas: loose pieces and litter. 0..1 uvs.'),
        farm_litter=tiled('prop_farm_litter', 1.0, metallic=0.0, cutoff=.45, doubleSided=True, notes='Alpha-tested leaves, straw, paper and insulation wisps.'),
        farm_galvanised=tiled('prop_farm_galv', .5, floats=dict(dust), notes='Flat hot-dip galvanised steel: angle iron, tube gates, tanks.'), farm_netwrap=tiled('prop_farm_netwrap', 1.0, metallic=0.0, floats={'_Porosity': .8}, notes='Round bale skin, U round the bale.'), farm_pole_wood=tiled('prop_farm_pole', (1.0, 2.0), metallic=0.0, floats={'_Porosity': .6}, notes='Treated round timber, grain along V, U round the pole.'),
        farm_tank_water=dict(shader='Lit', color=[.045, .052, .040, 1], metallic=0.0, smoothness=.95, tiling=[1, 1], wetness=1.0, notes='Still stock water, dark and green.'), farm_lamp=dict(shader='Emissive', color=[.62, .70, .68, 1], emission=[2.2, 3.4, 3.1], smoothness=.7, tiling=[1, 1], floats={'_Falloff': .4}, notes='Mercury vapour: blue-green white. Drive _EmissionColor to zero when the feeder is dead.'),
        farm_glass=tiled('bld_glass_dirty', 1.0, shader='Glass', metallic=0.0, color=[.80, .86, .84, .20], notes='Cab glass, dusty.'))
    return m
def library(extra_dirs=()):
    lib = look.library()
    for k, v in pack().items(): lib[k] = v
    return lib
def load(names=None):
    import importlib
    for m in MODULES:
        if os.path.exists(os.path.join(HERE, m + '.py')): importlib.import_module(m)
    if not names: return list(kit.MODELS)
    out = [n for q in names for n in kit.MODELS if n == q or n.startswith(q + '*') or (q.endswith('*') and n.startswith(q[:-1]))]
    if len(out) < len(names): print('unknown name in', names, 'known:', *kit.MODELS)
    return out
def run(names, models_dir, tex_dir, size=None, quality=88):
    t = time.time(); built = {}; maps = {}; lib = library()
    for n in names: built[n] = kit.build(n)
    print(f'built {len(built)} in {time.time() - t:.1f}s', flush=True)
    for fam, (mat, stem, full) in FAMILIES.items():
        ms = [m for m in built.values() if m.atlas == fam]
        if ms and mat in kit.MATS and any((n.lods[l].m == kit.MATS.index(mat)).any() for m in ms for n in m.nodes.values() for l in n.lods): maps.update(bake.bake(ms, mat, stem, size or full, tex_dir, lib, quality=quality))
    os.makedirs(models_dir, exist_ok=True)
    for n, m in built.items(): p = os.path.join(models_dir, n + '.glb.bytes'); c = glb.write(p, m, maps.get(n)); print(f'  {n}: tris {c}, {os.path.getsize(p) / 1e3:.0f} kB', flush=True)
    print(f'all {time.time() - t:.1f}s')
def write_pack(folder): os.makedirs(folder, exist_ok=True); json.dump(dict(materials=pack()), open(os.path.join(folder, 'props_farm.json'), 'w'), indent=1)
if __name__ == '__main__':
    a = sys.argv[1:]
    if '--final' in a:
        import textures
        T = os.path.join(look.RES, 'Textures'); [textures.save(n, T) for n in textures.TEX]; write_pack(os.path.join(look.RES, 'Data', 'Materials')); run(load(), os.path.join(look.RES, 'Models'), T); sys.exit()
    out = os.path.join(os.environ.get('PS_WORK', '/tmp/ps_props'), 'draft'); size = 1024
    if '--out' in a: i = a.index('--out'); out = a[i + 1]; del a[i:i + 2]
    if '--size' in a: i = a.index('--size'); size = int(a[i + 1]); del a[i:i + 2]
    write_pack(os.path.join(out, 'packs')); run(load(a), os.path.join(out, 'models'), os.path.join(out, 'tex'), size, 92)
