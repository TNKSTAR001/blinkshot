#!/usr/bin/env python3
"""Checks every model in Resources/Models against what the game expects. Standard library only.

    python3 tools/assetpipe/check_models.py                  every model
    python3 tools/assetpipe/check_models.py round_bale pole  models whose name starts with one of these words
    python3 tools/assetpipe/check_models.py --nodes ...      also print the node tree
    python3 tools/assetpipe/check_models.py --family farm    one artist's list, with its disk budget (see FAMILIES)
    python3 tools/assetpipe/check_models.py --quiet          only problems and the summary

Exit code 1 when anything fails. What fails:
  file      damaged or using something Game/Core/GlbLoader.cs refuses (matrix nodes, sparse data, extensions, embedded images)
  box       a prop from PropCatalog.cs whose LOD0 differs from its catalogue box by more than 3 percent (at least 5 mm) on any axis,
            is off centre, or does not touch the ground. Parts below y = 0 are roots and do not count. See OVERHANG for agreed exceptions
  material  a primitive without a material, a name no pack in Resources/Data/Materials defines, a name two packs define, a texture named by a
            pack that is not in Resources/Textures
  lod       a level missing from a chain, a level heavier than the one before it
  normals   normals or tangents that are missing, not finite or not of unit length; no vertex colour
  budget    more triangles or bytes than allowed (see BUDGETS)
Warnings do not fail: slivers, unused vertices, flat uv, many slots, LOD steps that save little."""
import array, json, math, os, re, struct, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "..", "unity", "PrairieStatic", "Assets", "PrairieStatic"))
MODELS, TEXTURES, PACKS = (os.path.join(ASSETS, "Resources", *p) for p in (("Models",), ("Textures",), ("Data", "Materials")))
CATALOG = os.path.join(ASSETS, "Simulation", "World", "Content", "PropCatalog.cs")
FIT = 0.03            # share of the box
FIT_MIN = 0.005       # metres, for very thin boxes
UNIT = 0.01           # allowed error in the length of a normal

# LOD0 triangles allowed: first pattern that matches the model name wins. "each" counts every root node on its own (debris variants).
BUDGETS = [
    (r"debris_", 250, "each"), (r"(tractor_row_crop|grain_truck_old)$", 22000, ""),
    (r"(harrow_1500|pickup)", 140000, ""), (r"(calder_sedan|car_|truck_|vehicle_)", 140000, ""), (r"(character|person|body|player|resident|head)_", 35000, ""),
    (r"tree_", 12000, ""), (r"(grass|wheat|weed|crop|shrub|bush)", 6000, ""),
]
PROP_BUDGET = 6000    # anything else, catalogue props included
# Parts that stand outside the catalogue box on purpose: {model: ({nodes}, why)}. The box is what the wind and the wheels meet.
OVERHANG = {
    "yard_light_pole": ({"arm", "lamp"}, "the box is the pole; the lamp arm reaches out over it"),
}
FAMILIES = {
    "farm": ("round_bale windmill_tower stock_tank_round hay_ring farm_gate culvert_pipe grain_bin fuel_tank_stand tractor_row_crop disc_harrow grain_truck_old grain_auger propane_tank "
             "mailbox_post yard_light_pole power_pole pole_crossarm pole_top_single pole_transformer pole_recloser pole_guy service_drop_mast debris_board debris_sheathing debris_siding "
             "debris_shingles debris_tin debris_insulation debris_brick debris_branch debris_straw_mat debris_fence debris_glass debris_drywall debris_paper").split(),
}
FAMILY_DISK = {"farm": ("prop_farm_", 14.0)}   # texture prefix, MB for models and textures together

SIZE = {5120: 1, 5121: 1, 5122: 2, 5123: 2, 5125: 4, 5126: 4}
CODE = {5120: "b", 5121: "B", 5122: "h", 5123: "H", 5125: "I", 5126: "f"}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


class Bad(Exception):
    pass


def catalogue(path=CATALOG):
    """{name: (hx, hy, hz)} read out of PropCatalog.cs, so the numbers live in one place."""
    if not os.path.exists(path):
        return {}
    num = r"\s*(-?[\d.]+)f?\s*"
    return {m[0]: tuple(float(v) for v in m[1:]) for m in re.findall(r'new PropKind\("(\w+)",' + num + "," + num + "," + num + ",", open(path, encoding="utf-8").read())}


def packs(folder=PACKS):
    """names -> (pack, entry), plus problems found in the packs themselves."""
    out, bad = {}, []
    for f in sorted(os.listdir(folder)) if os.path.isdir(folder) else []:
        if not f.endswith(".json"):
            continue
        try:
            entries = json.load(open(os.path.join(folder, f), encoding="utf-8"))["materials"]
        except (ValueError, KeyError) as e:
            bad.append((f, f"cannot be read: {e}")); continue
        for name, e in entries.items():
            if name in out:
                bad.append((f, f"material {name} is already defined by {out[name][0]}"))
            else:
                out[name] = (f, e)
    return out, bad


def textures_of(entry):
    return [entry[k] for k in ("albedo", "normal", "mask", "emissionMap") if entry.get(k)] + [t for t in (entry.get("textures") or {}).values() if t]


def texture_exists(name):
    return any(os.path.exists(os.path.join(TEXTURES, name + e)) for e in (".png", ".jpg", ".jpeg", ".tga", ".exr", ".bytes"))


# ---------------------------------------------------------------- glb

class Glb:
    def __init__(self, path):
        b = self.b = open(path, "rb").read(); self.size = len(b); self.j = None; self.bin = None
        if len(b) < 20 or b[:4] != b"glTF" or struct.unpack_from("<I", b, 4)[0] != 2:
            raise Bad("not a glTF 2 binary file")
        at = 12
        while at + 8 <= len(b):
            n, kind = struct.unpack_from("<II", b, at); at += 8
            if at + n > len(b):
                raise Bad("truncated")
            if kind == 0x4E4F534A:
                self.j = json.loads(b[at:at + n].decode("utf-8").rstrip("\0 \n"))
            elif kind == 0x004E4942 and self.bin is None:
                self.bin = (at, n)
            at += (n + 3) & ~3
        if self.j is None:
            raise Bad("no JSON chunk")
        self.nodes = self.j.get("nodes", []); self.meshes = self.j.get("meshes", []); self.materials = self.j.get("materials", []); self._cache = {}

    def data(self, i):
        """Flat array of numbers and the width of one element."""
        if i in self._cache:
            return self._cache[i]
        try:
            a = self.j["accessors"][i]
        except (KeyError, IndexError):
            raise Bad(f"missing accessor {i}")
        if "sparse" in a or "bufferView" not in a:
            raise Bad(f"accessor {i} is sparse or has no data")
        v = self.j["bufferViews"][a["bufferView"]]; t = a["componentType"]; w = WIDTH.get(a["type"])
        if v.get("buffer", 0) != 0 or w is None or t not in SIZE:
            raise Bad(f"accessor {i} uses an unsupported layout")
        packed = SIZE[t] * w; stride = v.get("byteStride") or packed; at = v.get("byteOffset", 0) + a.get("byteOffset", 0); n = a["count"]
        if self.bin is None or at + ((n - 1) * stride + packed if n else 0) > self.bin[1]:
            raise Bad(f"accessor {i} runs past the end of the data")
        at += self.bin[0]; raw = self.b[at:at + n * packed] if stride == packed else b"".join(self.b[at + k * stride:at + k * stride + packed] for k in range(n))
        out = array.array(CODE[t]); out.frombytes(raw)
        if sys.byteorder != "little":
            out.byteswap()
        if a.get("normalized"):
            k = {5120: 127.0, 5121: 255.0, 5122: 32767.0, 5123: 65535.0}[t]; out = array.array("f", (max(-1.0, x / k) for x in out))
        self._cache[i] = (out, w); return out, w


def matrix(n):
    x, y, z, w = n.get("rotation", (0, 0, 0, 1)); s = n.get("scale", (1, 1, 1)); t = n.get("translation", (0, 0, 0))
    r = ((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)), (2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)), (2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)))
    return tuple(tuple(r[i][k] * s[k] for k in range(3)) + (t[i],) for i in range(3))


def mul(a, b):
    return tuple(tuple(sum(a[i][k] * b[k][c] for k in range(3)) + (a[i][3] if c == 3 else 0) for c in range(4)) for i in range(3))


def lod_of(name):
    m = re.search(r"_LOD(\d)$", name); return int(m.group(1)) if m else -1


def lod_base(name):
    return re.sub(r"_LOD\d$", "", name)


# ---------------------------------------------------------------- one model

def check(path, cat, mats):
    name = os.path.basename(path).split(".glb")[0]; fail, warn = [], []; g = Glb(path)
    if g.j.get("extensionsRequired"):
        fail.append(("file", "needs extension " + ", ".join(g.j["extensionsRequired"])))
    if g.j.get("images"):
        fail.append(("file", "has embedded or linked images; textures belong to the material pack"))
    parent = {}
    for i, n in enumerate(g.nodes):
        if "matrix" in n:
            fail.append(("file", f"node {n.get('name', i)} uses a matrix"))
        for c in n.get("children", []):
            parent[c] = i
    world = {}
    def at(i):
        if i not in world:
            m = matrix(g.nodes[i]); world[i] = mul(at(parent[i]), m) if i in parent else m
        return world[i]
    label = lambda i: g.nodes[i].get("name", f"node{i}")
    names = [label(i) for i in range(len(g.nodes))]
    for n in sorted({n for n in names if names.count(n) > 1}):
        fail.append(("file", f"node name {n} is used {names.count(n)} times"))
    # levels of detail: a part with fewer levels keeps its last one, exactly like ModelInstance.SetLod
    chains = {}
    for i, n in enumerate(names):
        if lod_of(n) >= 0:
            chains.setdefault(lod_base(n), {})[lod_of(n)] = i
    last = max([l for c in chains.values() for l in c] + [0])
    for base, c in sorted(chains.items()):
        gap = [k for k in range(max(c) + 1) if k not in c]
        if gap:
            fail.append(("lod", f"{base} has LOD{max(c)} but no " + ", ".join(f"LOD{k}" for k in gap)))
    def shown(i, lod):
        while True:
            l = lod_of(names[i])
            if l >= 0 and l != min(lod, max(chains[lod_base(names[i])])):
                return False
            if i not in parent:
                return True
            i = parent[i]
    tris, used, slots = {}, {}, {}
    for i, n in enumerate(g.nodes):
        if n.get("mesh", -1) < 0:
            continue
        t = 0
        for p in g.meshes[n["mesh"]].get("primitives", []):
            if p.get("mode", 4) != 4:
                fail.append(("file", f"{names[i]} has a primitive that is not a triangle list")); continue
            m = p.get("material", -1); mat = g.materials[m].get("name", f"material{m}") if m >= 0 else None
            if mat is None:
                fail.append(("material", f"{names[i]} has a primitive without a material"))
            else:
                used.setdefault(mat, set()).add(names[i])
            a = p.get("attributes", {})
            if "POSITION" not in a:
                raise Bad(f"{names[i]} has no positions")
            count = g.j["accessors"][p["indices"]]["count"] if "indices" in p else g.j["accessors"][a["POSITION"]]["count"]; t += count // 3
        tris[i] = t; slots[i] = len(g.meshes[n["mesh"]].get("primitives", []))
    # geometry, once per mesh
    seen = {}
    for i, n in enumerate(g.nodes):
        m = n.get("mesh", -1)
        if m < 0 or m in seen:
            continue
        lo, hi = [math.inf] * 3, [-math.inf] * 3; seen[m] = None; sliver = 0
        for k, p in enumerate(g.meshes[m].get("primitives", [])):
            a = p["attributes"]; pos, w = g.data(a["POSITION"]); c = len(pos) // 3; where = names[i] + (f" slot {k}" if k else "")
            if any(not math.isfinite(x) for x in pos):
                fail.append(("file", f"{where} has a position that is not a number")); continue
            idx = g.data(p["indices"])[0] if "indices" in p else range(c)
            if len(idx) and max(idx) >= c:
                fail.append(("file", f"{where} has an index out of range")); continue
            for key, width in (("NORMAL", 3), ("TANGENT", 4)):
                if key not in a:
                    if key == "NORMAL":
                        fail.append(("normals", f"{where} has no normals"))
                    continue
                v, w = g.data(a[key])
                if w != width or len(v) // w != c:
                    fail.append(("normals", f"{where} {key} has the wrong size")); continue
                off = [q for q in range(c) if not abs(math.sqrt(v[q * w] ** 2 + v[q * w + 1] ** 2 + v[q * w + 2] ** 2) - 1) <= UNIT]
                if off:
                    fail.append(("normals", f"{where} has {len(off)} of {c} {key.lower()}s that are not of unit length"))
                if key == "TANGENT" and any(abs(abs(v[q * 4 + 3]) - 1) > UNIT for q in range(c)):
                    fail.append(("normals", f"{where} has a tangent w that is not 1 or -1"))
            if "COLOR_0" not in a:
                fail.append(("normals", f"{where} has no vertex colour (R occlusion, G dirt, B wetness catch)"))
            if "TEXCOORD_0" not in a:
                fail.append(("file", f"{where} has no uv"))
            elif c > 3:
                uv, w = g.data(a["TEXCOORD_0"])
                if any(not math.isfinite(x) for x in uv):
                    fail.append(("file", f"{where} has a uv that is not a number"))
            if len(set(idx)) < c:
                warn.append(f"{where}: {c - len(set(idx))} vertices belong to no triangle")
            for q in range(0, len(idx) - 2, 3):
                A, B, C = (idx[q + e] * 3 for e in range(3)); u = [pos[B + e] - pos[A + e] for e in range(3)]; v = [pos[C + e] - pos[A + e] for e in range(3)]
                x = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]); area = math.sqrt(x[0] ** 2 + x[1] ** 2 + x[2] ** 2)
                if area < 1e-9:
                    sliver += 1
            for e in range(3):
                col = pos[e::3]; lo[e], hi[e] = min(lo[e], min(col)), max(hi[e], max(col))
        if sliver:
            warn.append(f"{names[i]}: {sliver} triangles without area")
        seen[m] = (lo, hi)
    def bounds(ids):
        """World box over the real vertices of LOD0; floor is the lowest point, low and high ignore roots below the ground on x and z."""
        lo, hi, floor = [math.inf] * 3, [-math.inf] * 3, math.inf
        for i in ids:
            m = at(i)
            for p in g.meshes[g.nodes[i]["mesh"]]["primitives"]:
                pos = g.data(p["attributes"]["POSITION"])[0]
                for q in range(0, len(pos), 3):
                    x, y, z = pos[q], pos[q + 1], pos[q + 2]; wy = m[1][0] * x + m[1][1] * y + m[1][2] * z + m[1][3]
                    if wy < floor:
                        floor = wy
                    if wy < -FIT_MIN:
                        continue
                    wx = m[0][0] * x + m[0][1] * y + m[0][2] * z + m[0][3]; wz = m[2][0] * x + m[2][1] * y + m[2][2] * z + m[2][3]
                    for e, c in enumerate((wx, wy, wz)):
                        if c < lo[e]: lo[e] = c
                        if c > hi[e]: hi[e] = c
        return lo, hi, floor
    level = [sum(t for i, t in tris.items() if shown(i, l)) for l in range(last + 1)]
    draws = [sum(s for i, s in slots.items() if shown(i, l)) for l in range(last + 1)]
    top = [i for i in tris if shown(i, 0)]
    if not top:
        raise Bad("nothing to draw at LOD0")
    lo, hi, floor = bounds(top)
    for l in range(1, last + 1):
        if level[l] > level[l - 1]:
            fail.append(("lod", f"LOD{l} has {level[l]} triangles, more than LOD{l - 1} with {level[l - 1]}"))
        elif level[l] > 0.75 * level[l - 1] and level[l] > 60:
            warn.append(f"LOD{l} saves only {100 - 100 * level[l] // max(level[l - 1], 1)} percent")
    # catalogue box
    note = ""
    if name in cat:
        extra, why = OVERHANG.get(name, (set(), ""))
        def outside(i):
            while i is not None:
                if lod_base(names[i]) in extra:
                    return True
                i = parent.get(i)
            return False
        core = [i for i in top if not outside(i)]; note = f"  ({why})" if why else ""
        clo, chi, floor = bounds(core) if len(core) < len(top) else (lo, hi, floor); h = cat[name]; want = ((-h[0], h[0]), (0.0, 2 * h[1]), (-h[2], h[2]))
        for e, (w0, w1) in enumerate(want):
            tol = max(FIT * (w1 - w0), FIT_MIN); size = chi[e] - (min(clo[e], 0.0) if e == 1 else clo[e]); axis = "XYZ"[e]
            if e == 1:
                if abs(chi[1] - w1) > tol:
                    fail.append(("box", f"height is {chi[1]:.3f} m, the catalogue says {w1:.3f}"))
                if floor > FIT_MIN + 0.01:
                    fail.append(("box", f"floats {floor:.3f} m above the ground"))
                continue
            if abs(size - (w1 - w0)) > tol:
                fail.append(("box", f"size {axis} is {size:.3f} m, the catalogue says {w1 - w0:.3f}"))
            elif abs(0.5 * (clo[e] + chi[e])) > tol:
                fail.append(("box", f"off centre by {0.5 * (clo[e] + chi[e]):+.3f} m on {axis}"))
    # materials
    for m, where in sorted(used.items()):
        if m not in mats:
            fail.append(("material", f"{m} is in no pack (used by {', '.join(sorted(where)[:3])})"))
        else:
            for t in textures_of(mats[m][1]):
                if not texture_exists(t):
                    fail.append(("material", f"{m} in {mats[m][0]} names texture {t}, which is not in Resources/Textures"))
    # budget
    limit, mode = next(((n, k) for pat, n, k in BUDGETS if re.match(pat, name)), (PROP_BUDGET, ""))
    if mode == "each":
        def root(i):
            while i in parent:
                i = parent[i]
            return i
        per = {}
        for i in top:
            per[root(i)] = per.get(root(i), 0) + tris[i]
        for i, t in per.items():
            if t > limit:
                fail.append(("budget", f"variant {names[i]} has {t} triangles, {limit} allowed"))
            if t < 20:
                warn.append(f"variant {names[i]} has only {t} triangles")
    elif level[0] > limit:
        fail.append(("budget", f"{level[0]} triangles at LOD0, {limit} allowed"))
    if name in cat and level[0] > 1200 and last < 1:
        fail.append(("lod", "more than 1200 triangles and no lower level"))
    if draws[0] > 10 and limit <= 22000:
        warn.append(f"{draws[0]} material slots drawn at LOD0")
    tree = []
    def walk(i, d):
        t = g.nodes[i].get("translation", (0, 0, 0)); tree.append("      " + "  " * d + f"{names[i]}" + (f"  {tris[i]} tris" if i in tris else "") + ("  at (%.3f, %.3f, %.3f)" % tuple(t) if any(t) else ""))
        for c in g.nodes[i].get("children", []):
            walk(c, d + 1)
    for i in range(len(g.nodes)):
        if i not in parent:
            walk(i, 0)
    return dict(name=name, bytes=g.size, size=[hi[e] - lo[e] for e in range(3)], lod=level, draws=draws, nodes=[n for n in names if lod_of(n) < 0], materials=sorted(used), fail=fail, warn=warn, tree=tree, note=note)


def main(argv):
    flags = {a for a in argv if a.startswith("--")}; words = [a for a in argv if not a.startswith("--")]; family = None
    if "--family" in flags:
        family = words.pop(0) if words else ""
        if family not in FAMILIES:
            sys.exit("families: " + ", ".join(FAMILIES))
    if "--help" in flags:
        print(__doc__); return 0
    cat = catalogue(); mats, packbad = packs(); quiet = "--quiet" in flags; failures = 0; total = 0; rows = []
    files = sorted(f for f in os.listdir(MODELS) if ".glb" in f and not f.endswith(".meta")) if os.path.isdir(MODELS) else []
    if words:
        files = [f for f in files if any(f.startswith(w) for w in words)]
    if family:
        files = [f for f in files if f.split(".glb")[0] in FAMILIES[family]]
    for f in files:
        try:
            r = check(os.path.join(MODELS, f), cat, mats)
        except (Bad, KeyError, IndexError, ValueError, struct.error) as e:
            print(f"{f}\n  FAIL file: {e.__class__.__name__ if not isinstance(e, Bad) else ''} {e}"); failures += 1; continue
        rows.append(r); total += r["bytes"]; failures += len(r["fail"])
        if quiet and not r["fail"]:
            continue
        print(f"{r['name']:<20} {r['bytes'] / 1024:7.0f} KB  " + "%.2f x %.2f x %.2f m" % tuple(r["size"]) + "  tris " + " / ".join(map(str, r["lod"])) + "  slots " + "/".join(map(str, r["draws"])) + r["note"])
        if not quiet:
            print("    nodes      " + ", ".join(r["nodes"][:28]) + (f" ... {len(r['nodes'])} in all" if len(r["nodes"]) > 28 else "")); print("    materials  " + ", ".join(r["materials"]))
            if "--nodes" in flags:
                print("\n".join(r["tree"]))
        for k, t in r["fail"]:
            print(f"    FAIL {k}: {t}")
        if not quiet:
            for t in r["warn"]:
                print(f"    note: {t}")
    if not words and not family:
        for f, t in packbad:
            print(f"FAIL material: pack {f}: {t}"); failures += 1
        for n, (f, e) in sorted(mats.items()):
            for t in textures_of(e):
                if not texture_exists(t):
                    print(f"FAIL material: {n} in {f} names texture {t}, which is not in Resources/Textures"); failures += 1
        missing = [n for n in cat if not any(f.split(".glb")[0] == n for f in files)]
        if missing:
            print("not modelled yet: " + ", ".join(missing))
    if family:
        have = {r["name"] for r in rows}; missing = [n for n in FAMILIES[family] if n not in have]
        if missing:
            print("not modelled yet: " + ", ".join(missing))
        if family in FAMILY_DISK:
            prefix, limit = FAMILY_DISK[family]; tex = sum(os.path.getsize(os.path.join(TEXTURES, t)) for t in os.listdir(TEXTURES) if t.startswith(prefix) and not t.endswith(".meta")); mb = (total + tex) / 1e6
            print(f"{family}: models {total / 1e6:.2f} MB + textures {tex / 1e6:.2f} MB = {mb:.2f} MB of {limit:g}")
            if mb > limit:
                print("FAIL budget: over the disk budget"); failures += 1
    print(f"{len(rows)} models, {total / 1e6:.2f} MB, {sum(r['lod'][0] for r in rows)} triangles at LOD0, " + (f"{failures} problems" if failures else "no problems"))
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
