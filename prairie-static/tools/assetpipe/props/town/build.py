"""Builds the town, road, power and household props: models, atlases, tiles and the material pack.

python build.py                    everything into Resources (about ten minutes on a busy machine)
python build.py --solo a,b --out D  only these props with an atlas of their own into D/Models, D/Textures, D/props_town.json, for looking at
python build.py --tiles            only the tiling textures
Environment: PS_THREADS (2), PS_TOWN_CACHE.
"""
import argparse, importlib, json, os, sys, time
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import glb, kit, mats, paint
from kit import CH, FINISH, MATS, join
RES = os.path.normpath(os.path.join(HERE, "../../../../unity/PrairieStatic/Assets/PrairieStatic/Resources"))

# name: (module, longest side, options)
OUT = dict(); IN = dict(ground=0.0, indoor=True)
PROPS = {
    "sign_stop": ("signs", 2.7, {}), "sign_road_names": ("signs", 2.9, dict(scales={"blade_x_plain": 0.0, "blade_z_plain": 0.0})), "sign_speed_limit": ("signs", 2.8, dict(scales={"face_35": 0.0, "face_25": 0.0})), "sign_low_water": ("signs", 2.8, {}),
    "sign_bridge_limits": ("signs", 3.0, {}), "sign_town_limit": ("signs", 2.5, {}), "sign_coop": ("signs", 4.8, {}), "flood_gauge_post": ("signs", 2.1, {}),
    "guardrail_section": ("road", 3.8, dict(drop1=0.02)), "barricade_type3": ("road", 2.4, dict(scales={"panel_closed": 0.0})), "bridge_gate": ("road", 2.6, {}), "gravel_pile": ("road", 8.4, dict(drop1=0.0)), "traffic_cone": ("road", 0.71, {}),
}


def make(name):
    mod, size, opt = PROPS[name]; fn = getattr(importlib.import_module(mod), opt.get("fn", name)); lods = []
    for lod in range(opt.get("levels", 3)): kit.begin(name, lod, size, opt.get("drop1", 0.055), opt.get("drop2", 0.16)); lods.append(fn(*opt.get("args", ())))
    return lods


def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--solo"); ap.add_argument("--out"); ap.add_argument("--tiles", action="store_true"); ap.add_argument("--size", type=int); ap.add_argument("--px", type=float); ap.add_argument("--nobake", action="store_true"); a = ap.parse_args(); t0 = time.time()
    out = a.out or RES; md, td, pj = (os.path.join(out, "Models"), os.path.join(out, "Textures"), os.path.join(out, "props_town.json")) if a.out else (os.path.join(RES, "Models"), os.path.join(RES, "Textures"), os.path.join(RES, "Data", "Materials", "props_town.json"))
    [os.makedirs(d, exist_ok=True) for d in (md, td)]
    if a.tiles or not a.solo:
        import tiles; tiles.build(td)
        if a.tiles: return
    names = list(PROPS) if not a.solo else [n for n in PROPS if n in a.solo.split(",")]; built = {n: make(n) for n in names}; print(f"{len(names)} props made in {time.time() - t0:.1f} s", flush=True)
    whole = {}
    for n, L in built.items(): m = join([L[0].placed(k) for k in L[0].nodes]); whole[n] = (m, None if PROPS[n][2].get("ground", 0.0) is None else 0.0)
    for at in paint.ATLAS:
        if not any(FINISH[c["mat"]]["atlas"] == at for c in CH): continue
        if a.solo: paint.ATLAS[at].update(size=a.size or 1024, **(dict(px=a.px) if a.px else {}))
        paint.layout(at)
        if not a.nobake: t = time.time(); paint.bake(at, whole, td); print(f"baked {at} in {time.time() - t:.1f} s", flush=True)
    stats = {}
    for n, L in built.items():
        o = PROPS[n][2]; s = glb.write(os.path.join(md, n + ".glb.bytes"), n, L, paint.place_uv, mats.material_of, ground=o.get("ground", 0.0), indoor=o.get("indoor", False), dust=o.get("dust", 1.0), hidden=o.get("hidden", tuple(k for k, v in o.get("scales", {}).items() if v == 0)), scales=o.get("scales"), reach=o.get("reach")); lo, hi = whole[n][0].box(); stats[n] = dict(s, box=[round(float(x), 3) for x in hi - lo])
        print(f"{n:24s} {str(s['tris']):22s} slots {s['slots'][0]} {s['bytes'] / 1024:7.0f} KB  box {np.round(lo, 3)} {np.round(hi, 3)}", flush=True)
    mats.write(pj); print(f"done in {time.time() - t0:.1f} s; models {sum(s['bytes'] for s in stats.values()) / 1e6:.2f} MB"); return stats


if __name__ == "__main__": main()
