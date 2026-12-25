"""Checks the noise tables: file size against noise.json, wrap in every axis, spread of values, curl free of divergence, dither free of low frequencies.
usage: check.py [folder] [--png folder]   exit code 1 when a table fails"""
import json, os, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__)); a = sys.argv[1:]; png = None
if "--png" in a: i = a.index("--png"); png = a[i + 1]; del a[i:i + 2]
folder = a[0] if a else os.path.normpath(os.path.join(HERE, "../../../unity/PrairieStatic/Assets/PrairieStatic/Resources/Data/Noise")); doc = json.load(open(os.path.join(folder, "noise.json"))); bad = 0
for name, t in doc["tables"].items():
    raw = np.fromfile(os.path.join(folder, t["file"] + ".bytes"), np.uint8); shape = t["size"][::-1] + [t["components"]]; ok = raw.size == int(np.prod(shape)); msg = []
    if not ok: print(name, "wrong size", raw.size, shape); bad += 1; continue
    v = raw.reshape(shape).astype(np.float32); line = []
    for ax in range(len(shape) - 1):
        d = np.abs(np.diff(v, axis=ax)); inner = d.mean(axis=tuple(range(len(shape) - 1))); per = d.mean(axis=tuple(i for i in range(len(shape) - 1) if i != ax)).max(0); wrap = np.abs(np.take(v, 0, ax) - np.take(v, -1, ax)).mean(axis=tuple(range(len(shape) - 2))); r = float((wrap / np.maximum(per, 1e-3)).max()); line.append(f"{'xyz'[len(shape) - 2 - ax]} {float((wrap / inner).max()):.2f}")
        if r > 1.08: msg.append(f"seam along {'xyz'[len(shape) - 2 - ax]}: {r:.2f}")
    for c in range(shape[-1]):
        h = np.bincount(raw[c::shape[-1]], minlength=256) / (raw.size / shape[-1]); q = np.percentile(raw[c::shape[-1]], (1, 50, 99)); e = -(h[h > 0] * np.log2(h[h > 0])).sum(); clip = max(h[0], h[255]); line.append(f"{'RGBA'[c]} p1 {q[0]:.0f} p50 {q[1]:.0f} p99 {q[2]:.0f} H {e:.2f}")
        if q[2] - q[0] < 170 or e < 6.8 or clip > 0.02: msg.append(f"{'RGBA'[c]} badly spread (clip {clip:.3f})")
    if name == "curl":
        w = v / 127.5 - 1; div = (np.roll(w[..., 0], -1, 1) - np.roll(w[..., 0], 1, 1) + np.roll(w[..., 1], -1, 0) - np.roll(w[..., 1], 1, 0)) / 2; s = float(np.abs(div).mean() / np.abs(np.gradient(w[..., 0], axis=0)).mean()); line.append(f"divergence {s:.3f} of shear")
        if s > 0.1: msg.append("not free of divergence")
    if name == "dither":
        for c in range(4):
            f = np.abs(np.fft.fft2(v[..., c] - v[..., c].mean())) ** 2; k = np.hypot(np.fft.fftfreq(256)[:, None], np.fft.fftfreq(256)[None]); r = f[(k > 0) & (k < 0.15)].mean() / f[k > 0.35].mean(); line.append(f"low/high {r:.4f}")
            if r > 0.05: msg.append("low frequencies present")
    print(f"{'FAIL' if msg else 'ok  '} {name:13s} " + "  ".join(line) + ("   " + "; ".join(msg) if msg else "")); bad += bool(msg)
    if png:
        from PIL import Image
        s = v if v.ndim == 3 else v[shape[0] // 3]; s = np.concatenate([np.tile(s[..., c], (2, 2)) for c in range(shape[-1])], 1); im = Image.fromarray(s.astype(np.uint8)); k = max(1, round(256 / shape[1])); im.resize((im.width * k // 2, im.height * k // 2)).save(os.path.join(png, "noise_" + name + ".png"))
sys.exit(1 if bad else 0)
