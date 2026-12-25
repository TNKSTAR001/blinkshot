"""Builds texture sets, decals, macro maps and effect sheets, and writes the material packs that point at them.

usage: build.py [--out <texture folder>] [--json <materials folder>] [--list] [name | group ...]
Without --out it writes into the Unity project. Names are material names; groups are ground, buildings, decals, macro, fx. With no names it builds everything.
Packs are rewritten after every run (world.json and buildings.json; vegetation.json belongs to ../vegetation)."""
import json, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from ptex import Out
from sets import SETS, finish

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.normpath(os.path.join(HERE, "../../../unity/PrairieStatic/Assets/PrairieStatic/Resources"))
META = os.path.join(HERE, "atlases.json")          # rectangles and notes of the sheets, kept between partial builds
GROUPS = {}
for g in ("ground", "buildings"):
    before = set(SETS); __import__(g); GROUPS[g] = [k for k in SETS if k not in before]
SHEETS = ("decals", "macro", "fx")
POROUS = {"concrete_aged": 1.3, "concrete_silo": 1.3, "brick_veneer": 1.3, "cinder_block": 1.4, "asphalt_shingle": 1.2, "asphalt_shingle_brown": 1.2, "plywood": 1.3, "osb": 1.3, "plank_sheathing": 1.3, "framing_lumber": 1.3, "drywall": 1.3, "gypsum_core": 1.5,
          "insulation": 1.2, "fabric_canvas": 1.4, "hay": 1.2, "wood_broken": 1.4, "wood_splinters": 1.4, "dirt_dry": 1.5, "clay_dry": 1.6, "wheat_soil": 1.5, "stubble": 1.3, "gravel_road": 1.3, "gravel_road_washboard": 1.3, "gravel_shoulder": 1.3, "asphalt_aged": 1.2, "bridge_deck": 1.3,
          "corrugated_steel": 0.7, "corrugated_painted_white_chalked": 0.8, "vinyl_siding": 0.6, "painted_metal_worn": 0.6, "rubber": 0.8, "glass_dirty": 0.6}


def build(name, out):
    s = SETS[name]; t = time.time()
    w = h = s["size"]
    if isinstance(s["size"], (tuple, list)):
        w, h = s["size"]
    d = finish(s["fn"](h, w, s["metres"]), s["metres"])
    out.albedo(s["file"], np.clip(d["a"], 0.0, 1.0), d.get("alpha")); out.normal(s["file"], d["n"])
    out.mask(s["file"], d["metal"], d["ao"], d["height"], d["smooth"], scale=d.get("mask_scale", 2 if w >= 1024 else 1))
    e = out.log[s["file"]]
    print(f"{name:34s} {time.time() - t:5.1f}s  {sum(e['files'].values()) / 1e6:5.2f} MB  albedo {e['a']}  smooth {e['s']}  ao {e['ao']}", flush=True)


def num(x):
    return round(float(x), 5)


def entry(s):
    m = dict(s["mat"]); u, v = s["metres"]; f = s["file"]; e = {"shader": m.pop("shader", "Lit"), "albedo": f + "_a", "normal": f + "_n", "mask": f + "_m", "color": m.pop("color", [1, 1, 1, 1]), "metallic": 1.0, "smoothness": 1.0, "metres": [num(u), num(v)], "tiling": [num(1 / u), num(1 / v)]}
    m.pop("metallic", None); m.pop("smoothness", None); notes = m.pop("notes", ""); w = m.pop("wetness", POROUS.get(s["name"], 1.0)); e.update(m); e["wetness"] = w; e["notes"] = notes; return e


def packs(folder):
    meta = json.load(open(META)) if os.path.exists(META) else {}; out = {"world": {}, "buildings": {}}
    for k, s in SETS.items():
        out[s["pack"]][k] = entry(s)
    y = dict(out["world"]["road_paint_white"]); y["color"] = [0.93, 0.72, 0.30, 1]; y["notes"] = "Same paint, yellow centre line."; out["world"]["road_paint_yellow"] = y
    if "decals" in meta:
        out["world"]["road_decals"] = {"shader": "Lit", "albedo": "road_decals_a", "normal": "road_decals_n", "mask": "road_decals_m", "cutoff": 0.5, "tiling": [1, 1], "wetness": 1.0, "notes": "Atlas; rectangles in atlases.road_decals. Meant for alpha blending over the road; cutoff is the fallback."}
    out["world"]["fragments"] = {"shader": "Lit", "albedo": "fx_fragments_a", "normal": "fx_fragments_n", "cutoff": 0.4, "doubleSided": True, "metallic": 0.0, "smoothness": 0.25, "tiling": [1, 1], "wetness": 1.0, "notes": "8 x 4 cells of leaves, straw, chaff and splinters for debris particles."}
    os.makedirs(folder, exist_ok=True)
    for p, mats in out.items():
        doc = {"materials": mats}
        if p == "world":
            doc["atlases"] = {**meta.get("decals", {}), **meta.get("macro", {}), **meta.get("fx", {})}
        with open(os.path.join(folder, p + ".json"), "w") as f:
            f.write('{\n "materials": {\n' + ",\n".join(f"  {json.dumps(k)}: {json.dumps(v)}" for k, v in mats.items()) + "\n }" + (',\n "atlases": {\n' + ",\n".join(f"  {json.dumps(k)}: {json.dumps(v)}" for k, v in doc["atlases"].items()) + "\n }" if "atlases" in doc else "") + "\n}\n")
        print(f"pack {p}: {len(mats)} materials")


if __name__ == "__main__":
    a = sys.argv[1:]; opt = {}
    for k in ("--out", "--json"):
        if k in a:
            i = a.index(k); opt[k] = a[i + 1]; del a[i:i + 2]
    if "--list" in a:
        print("\n".join(f"{k:34s} {v['file']}" for k, v in SETS.items())); sys.exit()
    names = []
    for n in a or list(GROUPS) + list(SHEETS):
        names += GROUPS.get(n, [n])
    o = Out(opt.get("--out", os.path.join(PROJECT, "Textures")))
    for n in names:
        if n in SHEETS:
            meta = json.load(open(META)) if os.path.exists(META) else {}; meta[n] = __import__(n).build(o); json.dump(meta, open(META, "w"), indent=1)
        else:
            build(n, o)
    packs(opt.get("--json", os.path.join(PROJECT, "Data", "Materials")))
