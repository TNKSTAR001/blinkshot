"""CC0 photo-scans used as raw material. Each comes out of a pinned npm package, checked against its published hash; only the listed image files are
read, nothing from a package is ever executed.

usage: sources.py            download whatever is missing into the cache ($PS_ASSET_CACHE, default ~/.cache/prairie-static)
       sources.py --record   print the licence record as json"""
import base64, hashlib, io, json, os, re, struct, sys, tarfile, urllib.request

CACHE = os.environ.get("PS_ASSET_CACHE", os.path.expanduser("~/.cache/prairie-static"))
PH, AC = "https://polyhaven.com/a/", "https://ambientcg.com/view?id="
CC0 = "CC0 1.0"

PACKAGES = {
    "enviro": ("aframe-enviropacks", "0.10.0", "sha512-H57XYEUktJr6TeqXJ0HYUiqrgudrK61s+UwVbYKlE1H6Qjc/bT5oW50StLSWmhGakkdyag47190HSAewMOfR2A=="),
    "fitout": ("fitout-assets", "1.2.0", "sha512-L8PdDqrgesFe1wKKMn2P0M0rNdhJ8g2U5COkHWEoV/QEGGmgnWuG/TgGDnc3Dmci3ywpj0datf1KLUAzWZI3pQ=="),
    "mavro": ("com.mavrodiev.asset-library", "1.4.0", "sha512-fcdgZoxoTmyNd8zBA8LQAS+RZ6FDGBuSK23RHPjiY/kL4fXNr0xlqX06kIf7t28FL5PY3NpjrBmyIj3LdUT7+A=="),
    "gd1": ("com.mavrodiev.gd1", "26.12.0", "sha512-ERmtzd0mVSCskF0mcEllCam/vnjCHSgopTYN8t3/41FOMn9QpPJBUCCG8XAbQDTIyVAj513E+TU+uRrCuVW+Zg=="),
    "kaca": ("kacaurajxz-skill", "1.0.1", "sha512-54BH53V3s0j6mvXHkT0Nqm9YTz3XV1S5NYQeGzQy0zGvIG2R/P973Z7Eo0k12gXlWLbwRdNvqTdWAuPXA/JlGw=="),
    "tnative": ("@threenative/procedural-environment", "0.1.29", "sha512-yyRd/G6ra7YR/308bgZCfJAOisThiAAOMAvmuM6QpNDh3CemBHdbMlYJSniInheMWQBtSOlkuuaUOgnT49P0Gg=="),
}


def _ph(pkg, name, author, stem, a="_diff_1k.jpg", n="_nor_gl_1k.jpg", r=None, ao=None, d=None, m=None):
    f = {"a": stem + a}
    for k, v in (("n", n), ("r", r), ("ao", ao), ("d", d), ("m", m)):
        if v:
            f[k] = stem + v
    return dict(pkg=pkg, asset=name, author=author, url=PH + name, licence=CC0, files=f)


def _env(name, folder, ao="_ao_2k.jpg", d=None):
    s = f"package/asset/{folder}/{name}"
    return _ph("enviro", name, "Poly Haven (then Texture Haven)", s, "_diff_2k.jpg", "_nor_2k.jpg", "_rough_2k.jpg", ao, d)


def _mv(name, author="Poly Haven", mask=True, extra=None):
    s = f"package/Textures/PolyHaven/{name}/{name}"
    e = dict(m="_mask_1k.png") if mask else dict(m="_MetallicSmoothness.png", ao="_ao_1k.jpg")
    return _ph("mavro", name, author, s, **e)


def _acg(name, ao=True):
    s = f"package/Textures/ambientCG/{name}/{name}"
    f = {"a": s + "_1K-JPG_Color.jpg", "n": s + "_1K-JPG_NormalGL.jpg", "m": s + "_MetallicSmoothness.png"}
    if ao:
        f["ao"] = s + "_1K-JPG_AmbientOcclusion.jpg"
    return dict(pkg="mavro", asset=name, author="ambientCG", url=AC + name, licence=CC0, files=f)


def _fit(key, name, author):
    return dict(pkg="fitout", asset=name, author=author, url=PH + name, licence=CC0, files={"glb": f"package/models/{key}.js"})


def _tn(name, maps, url=None, author="Poly Haven"):
    return dict(pkg="tnative", asset=name, author=author, url=url or PH + name, licence=CC0, files={k: f"package/scans/{name}-{v}.webp" for k, v in maps.items()})


SOURCES = {
    "aerial_grass_rock": _env("aerial_grass_rock", "aerial_grass_rock_2k_jpg"),
    "sandstone_cracks": _env("sandstone_cracks", "sandstone_cracks_2k_jpg", ao="_AO_2k.jpg"),
    "forrest_ground_03": _env("forrest_ground_03", "forrest_ground_03_2k_jpg", ao="_AO_2k.jpg"),
    "brown_planks_04": _env("brown_planks_04", "brown_planks_04_2k_jpg"),
    "rock_05": _env("rock_05", "rock_05_2k_jpg", d="_disp_2k.jpg"),
    "bark_brown_02": _env("bark_brown_02", "bark_brown_02_2k_jpg", d="_disp_2k.jpg"),
    "clean_asphalt": _mv("clean_asphalt", mask=False),
    "leafy_grass": _mv("leafy_grass", "Charlotte Baglioni"),
    "forrest_ground_01": _mv("forrest_ground_01", "Rob Tuytel"),
    "brown_mud_leaves_01": _mv("brown_mud_leaves_01", "Rob Tuytel"),
    "rocky_trail": _mv("rocky_trail", "Amal Kumar"),
    "coast_sand_01": _mv("coast_sand_01", "Rob Tuytel"),
    "old_linoleum_flooring_01": _mv("old_linoleum_flooring_01", "Charlotte Baglioni", mask=False),
    "plaster_grey_04": _mv("plaster_grey_04", mask=False),
    "Concrete008": _acg("Concrete008"),
    "Concrete028": _acg("Concrete028"),
    "Concrete034": _acg("Concrete034", ao=False),
    "Rubber004": _acg("Rubber004", ao=False),
    "PaintedWood009C": _acg("PaintedWood009C"),
    "Wood048": _acg("Wood048", ao=False),
    "Bricks051": _acg("Bricks051", ao=False),
    "Metal032": _acg("Metal032", ao=False),
    "Metal041A": _acg("Metal041A", ao=False),
    "Fabric031": _acg("Fabric031", ao=False),
    "PaintedPlaster004": _acg("PaintedPlaster004", ao=False),
    "green_metal_rust": dict(pkg="gd1", asset="green_metal_rust", author="Rob Tuytel", url=PH + "green_metal_rust", licence=CC0, files={
        "a": "package/Samples~/Gas-Station/Textures/PolyHaven/green_metal_rust/green_metal_rust_albedo.jpg",
        "n": "package/Samples~/Gas-Station/Textures/PolyHaven/green_metal_rust/green_metal_rust_normal.jpg",
        "m": "package/Samples~/Gas-Station/Textures/PolyHaven/green_metal_rust/green_metal_rust_mask.png"}),
    "concrete_floor_01": _ph("kaca", "concrete_floor_01", "Poly Haven", "package/skill/assets/polyhaven/concrete_floor_01/concrete_floor_01", r="_rough_1k.jpg"),
    "wood_floor_deck": _ph("kaca", "wood_floor_deck", "Poly Haven", "package/skill/assets/polyhaven/wood_floor_deck/wood_floor_deck", r="_rough_1k.jpg"),
    "large_red_bricks": _fit("wall.brick-red", "large_red_bricks", "Rob Tuytel"),
    "concrete_slab_wall": _fit("wall.concrete", "concrete_slab_wall", "Dimitrios Savva"),
    "oak_wood_planks": _fit("floor.oak", "oak_wood_planks", "Dimitrios Savva"),
    "dark_wooden_planks": _fit("floor.walnut", "dark_wooden_planks", "Amal Kumar"),
    "grey_oak_veneer_01": _fit("timber.grey-oak", "grey_oak_veneer_01", "Jenelle van Heerden"),
    "rough_linen": _fit("fabric.linen", "rough_linen", "colormass, Rico Cilliers"),
    "white_plaster_02": _fit("wall.plaster-white", "white_plaster_02", "Rob Tuytel"),
    "bark_willow_02": _tn("bark_willow_02", {"a": "color", "n": "normal"}),
    "chinese_hackberry_bark": _tn("chinese_hackberry_bark", {"a": "color", "n": "normal"}),
    "japanese_cedar_bark": _tn("japanese_cedar_bark", {"a": "color", "n": "normal"}),
    "rough_wood": _tn("rough_wood", {"a": "color", "n": "normal"}, author="Rob Tuytel"),
    "shrub_01": _tn("shrub_01", {"a": "leaves"}),
    "island_tree_01": _tn("island_tree_01", {"a": "leaves"}),
}


def _tar(pkg):
    name, ver, digest = PACKAGES[pkg]
    p = os.path.join(CACHE, "packages", f"{name.replace('/', '_').replace('@', '')}-{ver}.tgz")
    if not os.path.exists(p):
        os.makedirs(os.path.dirname(p), exist_ok=True)
        url = f"https://registry.npmjs.org/{name}/-/{name.split('/')[-1]}-{ver}.tgz"
        print("fetching", url, file=sys.stderr)
        with urllib.request.urlopen(url) as r, open(p + ".part", "wb") as o:
            while True:
                b = r.read(1 << 20)
                if not b:
                    break
                o.write(b)
        os.replace(p + ".part", p)
    h = hashlib.sha512()
    with open(p, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    if "sha512-" + base64.b64encode(h.digest()).decode() != digest:
        raise SystemExit(f"{p} does not match the pinned hash")
    return p


def _glb_maps(js, out):
    """fitout-assets stores each material as a base64 glb with embedded WebP maps."""
    from PIL import Image
    b = base64.b64decode(re.search(rb'"([A-Za-z0-9+/=]+)"', js).group(1))
    jl = struct.unpack("<I", b[12:16])[0]
    j = json.loads(b[20:20 + jl]); bn = b[20 + jl + 8:]
    mat = j["materials"][0]; p = mat.get("pbrMetallicRoughness", {})
    for k, t in (("a", p.get("baseColorTexture")), ("orm", p.get("metallicRoughnessTexture")), ("n", mat.get("normalTexture"))):
        tx = j["textures"][t["index"]]
        im = j["images"][tx.get("source", tx.get("extensions", {}).get("EXT_texture_webp", {}).get("source"))]
        v = j["bufferViews"][im["bufferView"]]; o = v.get("byteOffset", 0)
        Image.open(io.BytesIO(bn[o:o + v["byteLength"]])).convert("RGB").save(f"{out}_{k}.png")


def fetch(keys=None):
    keys = list(keys or SOURCES)
    todo = {}
    for k in keys:
        s = SOURCES[k]
        if not os.path.exists(os.path.join(CACHE, "images", k + ".ok")):
            todo.setdefault(s["pkg"], []).append(k)
    os.makedirs(os.path.join(CACHE, "images"), exist_ok=True)
    for pkg, ks in todo.items():
        want = {f: (k, m) for k in ks for m, f in SOURCES[k]["files"].items()}
        with tarfile.open(_tar(pkg)) as t:
            for e in t:
                if e.isfile() and e.name in want:
                    k, m = want.pop(e.name); data = t.extractfile(e).read(); stem = os.path.join(CACHE, "images", k)
                    if m == "glb":
                        _glb_maps(data, stem)
                    else:
                        with open(f"{stem}_{m}{os.path.splitext(e.name)[1]}", "wb") as o:
                            o.write(data)
        if want:
            raise SystemExit(f"missing from {pkg}: {sorted(want)}")
        for k in ks:
            open(os.path.join(CACHE, "images", k + ".ok"), "w").close()


def path(key, m):
    if not os.path.exists(os.path.join(CACHE, "images", key + ".ok")):
        fetch([key])
    for e in (".jpg", ".png", ".webp"):
        p = os.path.join(CACHE, "images", f"{key}_{m}{e}")
        if os.path.exists(p):
            return p
    raise KeyError((key, m))


def record():
    out = []
    for k, s in SOURCES.items():
        n, v, _ = PACKAGES[s["pkg"]]
        out.append(dict(asset=s["asset"], creator=s["author"], source=s["url"], licence=s["licence"], obtained=f"npm {n}@{v}"))
    return out


if __name__ == "__main__":
    if "--record" in sys.argv:
        print(json.dumps(record(), indent=1))
    else:
        fetch(); print("ok", len(SOURCES))
