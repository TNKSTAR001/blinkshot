"""Registry shared by the material scripts. A generator returns linear maps; finish() derives whatever it left out."""
import numpy as np
from ptex import F, normal_from_height, occlusion, norm01, sat

SETS = {}


def tset(name, file, pack, metres, size=1024, **mat):
    """name = material name, file = texture stem, pack = json file, metres = size of one tile (u, v). Extra keywords go into the material entry."""
    def deco(fn):
        SETS[name] = dict(name=name, file=file, pack=pack, metres=metres if isinstance(metres, (tuple, list)) else (metres, metres), size=size, mat=mat, fn=fn)
        return fn
    return deco


def finish(d, metres):
    mx, my = metres
    h = d.get("h")
    if d.get("n") is None:
        d["n"] = normal_from_height(h, mx, my, d.get("bump", 1.0))
    if d.get("ao") is None:
        d["ao"] = occlusion(h, mx, my, d.get("ao_radius", 0.03)) if h is not None else np.ones(d["a"].shape[:2], F)
    if d.get("height") is None:
        d["height"] = norm01(h) if h is not None else np.full(d["a"].shape[:2], 0.5, F)
    d.setdefault("metal", 0.0); d.setdefault("smooth", 0.3)
    return d
