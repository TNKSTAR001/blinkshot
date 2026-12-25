"""The material pack of these props: Resources/Data/Materials/props_town.json."""
import json, os
from paint import ATLAS, FINISH

ATLAS.update(signs=dict(size=2048, px=430, grow=1.3), metal=dict(size=2048, px=330, grow=1.3), home=dict(size=2048, px=330, grow=1.3))
PRE = "prop_town_"


def entry(albedo=None, shader="Lit", color=(1, 1, 1, 1), tile=None, maps=True, **k):
    e = dict(shader=shader)
    if albedo: e.update(albedo=albedo + "_a"); e.update(normal=albedo + "_n", mask=albedo + "_m") if maps else None
    if tuple(color) != (1, 1, 1, 1): e["color"] = [round(float(c), 4) for c in (tuple(color) + (1,))[:4]]
    if tile: t = tile if isinstance(tile, tuple) else (tile, tile); e["tiling"] = [round(1 / t[0], 6), round(1 / t[1], 6)]
    e.update(k); return e


def lin(h): h = h.lstrip("#"); return tuple(round(((c / 255 + 0.055) / 1.055) ** 2.4 if c > 10 else c / 255 / 12.92, 4) for c in (int(h[i:i + 2], 16) for i in (0, 2, 4)))


PACK = {
    # painted atlases, one per family
    "signs": entry(PRE + "signs", metallic=1.0, smoothness=1.0, wetness=0.5, occlusion=1.0, notes="Road signs, their posts and hardware. Atlas."),
    "metal": entry(PRE + "metal", metallic=1.0, smoothness=1.0, wetness=0.5, occlusion=1.0, notes="Painted steel, zinc and plastic of the yard, street and power props. Atlas."),
    "home": entry(PRE + "home", metallic=1.0, smoothness=1.0, wetness=0.8, occlusion=1.0, notes="Furniture and things behind windows. Atlas."),
    # tiles of this pack, uv in metres
    "wood": entry(PRE + "wood", tile=(1.6, 0.8), metallic=1.0, smoothness=1.0, wetness=1.0, notes="Grey weathered softwood, grain along u, 1.6 x 0.8 m."),
    "galv": entry(PRE + "galv", tile=1.0, metallic=1.0, smoothness=1.0, wetness=0.35, notes="Dull hot-dip galvanised steel, 1 m."),
    "chainlink": entry(PRE + "chainlink", tile=(0.254, 0.254), cutoff=0.42, doubleSided=True, metallic=1.0, smoothness=1.0, wetness=0.3, notes="Two-inch chain link, cut-out, 0.254 m a tile."),
    "net": entry(PRE + "net", tile=(0.16, 0.16), cutoff=0.42, doubleSided=True, metallic=1.0, smoothness=1.0, wetness=0.8, notes="Black safety netting, cut-out, 0.16 m a tile."),
    "chain": entry(PRE + "chain", tile=(0.030, 0.24), cutoff=0.42, doubleSided=True, metallic=1.0, smoothness=1.0, wetness=0.3, notes="Swing chain, cut-out, 30 mm wide, repeats every 0.24 m along v."),
    # tints of shared building textures, uv in metres
    "paint_barn": entry("bld_painted_wood", color=lin("#8d4a3c"), tile=1.0, metallic=1.0, smoothness=1.0, wetness=0.9, notes="Shared painted wood, faded red."),
    "paint_trim": entry("bld_painted_wood", color=lin("#e9e6dc"), tile=1.0, metallic=1.0, smoothness=1.0, wetness=0.9, notes="Shared painted wood, trim white."),
    # things that glow or are seen through: no textures
    "lens_amber": entry(shader="Emissive", color=(0.85, 0.36, 0.03, 1), metallic=0.0, smoothness=0.72, emission=[1.6, 0.62, 0.04], notes="Barricade lamps. Scale the emission to blink."),
    "lens_red": entry(shader="Emissive", color=(0.62, 0.03, 0.02, 1), metallic=0.0, smoothness=0.74, emission=[2.2, 0.10, 0.05], notes="Gate lamps. Scale the emission to flash."),
    "lens_green": entry(shader="Emissive", color=(0.05, 0.5, 0.12, 1), metallic=0.0, smoothness=0.7, emission=[0.12, 1.6, 0.30], notes="Running lamp of the generator. Zero emission when it stands still."),
    "bulb": entry(shader="Emissive", color=(0.95, 0.84, 0.62, 1), metallic=0.0, smoothness=0.5, emission=[5.5, 3.6, 1.7], notes="Warm bulbs and lamp shades lit from inside."),
    "shade": entry(shader="Emissive", color=(0.80, 0.66, 0.45, 1), metallic=0.0, smoothness=0.2, emission=[1.5, 0.86, 0.36], notes="Cloth or glass shade with a lamp in it."),
    "lamp_sodium": entry(shader="Emissive", color=(0.95, 0.80, 0.55, 1), metallic=0.0, smoothness=0.6, emission=[6.0, 3.3, 1.1], notes="Street lamp."),
    "neon_red": entry(shader="Emissive", color=(1.0, 0.25, 0.16, 1), metallic=0.0, smoothness=0.6, emission=[7.0, 0.85, 0.35], notes="Neon tube, red."),
    "neon_blue": entry(shader="Emissive", color=(0.35, 0.6, 1.0, 1), metallic=0.0, smoothness=0.6, emission=[0.7, 2.6, 6.5], notes="Neon tube, blue."),
    "glass": entry(shader="Glass", color=(0.62, 0.66, 0.64, 0.16), metallic=0.0, smoothness=0.93, notes="Clear covers and gauge glasses."),
}


def material_of(name):
    """Kit finish or tile name to the name in the packs."""
    if name in FINISH: return PRE + FINISH[name]["atlas"]
    return PRE + name if name in PACK else name


def write(path, only=None):
    d = dict(materials={PRE + k: v for k, v in PACK.items() if only is None or PRE + k in only}); os.makedirs(os.path.dirname(path), exist_ok=True)
    body = ",\n".join("    " + json.dumps(k) + ": " + json.dumps(v) for k, v in d["materials"].items()); open(path, "w").write('{\n  "materials": {\n' + body + "\n  }\n}\n")
