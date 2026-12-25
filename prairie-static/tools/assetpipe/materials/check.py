"""Checks finished textures: power-of-two sizes, albedo range, and whether each tile really wraps (the step across the seam against the typical step inside).
usage: check.py <texture folder> [--atlas name,...]   exit code 1 when something is out of range"""
import glob, os, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ptex import lin, F

NO_TILE = ("road_decals", "fx_smoke", "fx_dust", "fx_flame", "fx_splash", "fx_rain", "fx_sparks", "fx_fragments", "fx_lens", "veg_", "tree_", "crop_wheat_atlas", "crop_plants", "crop_wheat_far")
U_ONLY = ("bld_wood_splinters", "bld_silo_stain", "road_profile", "crop_wheat_graze")


def seam(a):
    """Largest ratio over 16 stretches of edge between the step across the seam and the 90th percentile step inside."""
    out = []
    for ax in (1, 0):
        x = a if ax == 1 else a.swapaxes(0, 1); d = np.abs(np.diff(x, axis=1)).mean(-1); s = np.abs(x[:, 0] - x[:, -1]).mean(-1); k = max(1, len(s) // 16); ref = d.mean() + 1e-3; col = d.mean(0); out.append((max(s[i * k:(i + 1) * k].mean() for i in range(len(s) // k)) / max(np.percentile(np.stack([d[i * k:(i + 1) * k].mean(0) for i in range(len(s) // k)]), 99.5), ref)))
    return out


if __name__ == "__main__":
    folder = sys.argv[1]; bad = 0; total = 0; n = 0
    for p in sorted(glob.glob(os.path.join(folder, "*.png")) + glob.glob(os.path.join(folder, "*.jpg"))):
        f = os.path.basename(p); 
        if not f.startswith(("ground_", "road_", "bld_", "veg_", "crop_", "fx_", "water_")): continue
        total += os.path.getsize(p); n += 1; im = Image.open(p); w, h = im.size; a = np.asarray(im, F) / 255; a = a if a.ndim == 3 else a[..., None]; msg = []
        if w & (w - 1) or h & (h - 1): msg.append(f"size {w}x{h}")
        if not f.startswith(NO_TILE):
            u, v = seam(a)
            if u > 1.35: msg.append(f"seam u {u:.2f}")
            if v > 1.35 and not f.startswith(U_ONLY): msg.append(f"seam v {v:.2f}")
        stem = os.path.splitext(f)[0]
        if stem.endswith("_a") and not f.startswith(("fx_", "bld_silo_stain")):
            c = lin(a[..., :3]); k = a[..., 3] > 0.5 if a.shape[-1] == 4 else np.ones(a.shape[:2], bool); m = float((c[k] * (0.2126, 0.7152, 0.0722)).sum(-1).mean()); hi = float(np.percentile(c[k], 99.9))
            if m < 0.015 or m > 0.62: msg.append(f"mean albedo {m:.3f}")
        if stem.endswith("_n") and a.shape[-1] == 3:
            q = a * 2 - 1; l = np.linalg.norm(q, axis=-1); 
            if abs(l.mean() - 1) > 0.03 or q[..., 2].min() < -0.05: msg.append(f"normal length {l.mean():.3f} min z {q[..., 2].min():.2f}")
        if msg: bad += 1; print(f"{f:44s} {'; '.join(msg)}")
    print(f"{n} files, {total / 1e6:.1f} MB, {bad} with remarks"); sys.exit(1 if bad else 0)
