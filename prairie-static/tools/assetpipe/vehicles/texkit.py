"""Procedural texture helpers: periodic noise, normals from height, colour handling, text. Everything here is generated; the only outside input is the OFL fonts named in FONTS."""
import os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy.ndimage import gaussian_filter, map_coordinates, zoom
from scipy.spatial import cKDTree
from export import TEXDIR
FONTDIR = os.environ.get('PS_FONTS', '/mnt/skills/examples/canvas-design/canvas-fonts')
FONTS = {'cond': 'BigShoulders-Bold.ttf', 'condr': 'BigShoulders-Regular.ttf', 'sans': 'InstrumentSans-Regular.ttf', 'sansb': 'InstrumentSans-Bold.ttf', 'mono': 'IBMPlexMono-Regular.ttf', 'monob': 'IBMPlexMono-Bold.ttf', 'hand': 'NothingYouCouldDo-Regular.ttf', 'work': 'WorkSans-Bold.ttf'}
def font(k, size): return ImageFont.truetype(os.path.join(FONTDIR, FONTS[k]), int(size))
def rng(s): return np.random.default_rng(s)
def noise(h, w, lo, hi, beta=1.0, seed=0):
    """Periodic band-limited noise, zero mean and unit deviation. lo..hi: cycles across the width; beta: spectral slope."""
    r = rng(seed); fy = np.fft.fftfreq(h)[:, None] * w; fx = np.fft.rfftfreq(w)[None] * w; f = np.hypot(fx, fy); a = np.where((f >= lo) & (f <= hi), 1 / np.maximum(f, 1e-6) ** beta, 0); s = np.fft.rfft2(r.standard_normal((h, w))) * a; n = np.fft.irfft2(s, (h, w)); return ((n - n.mean()) / (n.std() + 1e-12)).astype(np.float32)
def aniso(h, w, fx0, fx1, fy0, fy1, seed=0):
    """Periodic noise with separate bands along x and y (cycles per tile), for streaks, brushing and weave."""
    r = rng(seed); fy = np.abs(np.fft.fftfreq(h)[:, None] * h); fx = np.fft.rfftfreq(w)[None] * w; a = ((fx >= fx0) & (fx <= fx1) & (fy >= fy0) & (fy <= fy1)).astype(float); n = np.fft.irfft2(np.fft.rfft2(r.standard_normal((h, w))) * a, (h, w)); return ((n - n.mean()) / (n.std() + 1e-12)).astype(np.float32)
def cells(n, count, seed=0, jitter=1.0):
    """Periodic cellular noise: distance to the nearest and second nearest point in units of mean spacing, and the owner's id."""
    k = int(math.sqrt(count)); g = (np.stack(np.meshgrid(np.arange(k), np.arange(k)), -1).reshape(-1, 2) + .5 + (rng(seed).random((k * k, 2)) - .5) * jitter) / k; p = np.concatenate([g + [i, j] for i in (-1, 0, 1) for j in (-1, 0, 1)]); ids = np.tile(np.arange(k * k), 9); keep = ((p > -.2) & (p < 1.2)).all(1); p, ids = p[keep], ids[keep]; y, x = np.mgrid[0:n, 0:n]; d, i = cKDTree(p).query(np.stack([(x + .5) / n, (y + .5) / n], -1).reshape(-1, 2), k=2, workers=2); return (d[:, 0] * k).reshape(n, n).astype(np.float32), (d[:, 1] * k).reshape(n, n).astype(np.float32), ids[i[:, 0]].reshape(n, n)
def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, t): t = np.asarray(t)[..., None] if np.ndim(t) == 2 and (np.ndim(a) == 3 or np.ndim(b) == 3 or np.ndim(b) == 1 or np.ndim(a) == 1) else t; return a * (1 - t) + b * t
def lin(c): c = np.asarray(c, float); return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
def srgb(c): c = np.clip(c, 0, 1); return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)
def flat(h, w, c): return np.broadcast_to(np.asarray(c, np.float32), (h, w, len(c))).copy()
def normal(hgt, metres, depth=1.0, wrap=True):
    """OpenGL tangent normal map (+Y up) from a height field in metres over a tile metres wide."""
    h, w = hgt.shape; px = metres / w; H = hgt * depth
    if wrap: gx = (np.roll(H, -1, 1) - np.roll(H, 1, 1)) / (2 * px); gy = (np.roll(H, -1, 0) - np.roll(H, 1, 0)) / (2 * px)
    else: gy, gx = np.gradient(H, px)
    n = np.stack([-gx, gy, np.ones_like(H)], -1); return n / np.linalg.norm(n, axis=-1, keepdims=True)
WROTE = []
def save(name, a, kind='a', q=90):
    """kind a: sRGB values 0-1; n: normal vectors; m: metallic, occlusion, height, smoothness."""
    if kind == 'n': im = Image.fromarray((np.clip(a * .5 + .5, 0, 1) * 255 + .5).astype(np.uint8)); ext = '.jpg'; q = 93
    else: im = Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)); ext = '.png' if a.shape[-1] == 4 else '.jpg'
    os.makedirs(TEXDIR, exist_ok=True); p = os.path.join(TEXDIR, name + ext); other = os.path.join(TEXDIR, name + ('.jpg' if ext == '.png' else '.png'))
    if os.path.exists(other): os.remove(other)
    im.save(p, quality=q, subsampling=0) if ext == '.jpg' else im.save(p, optimize=False, compress_level=6); WROTE.append(p); return p
def mask(metal, occ, hgt, smooth, shape=None): s = shape or np.broadcast(np.asarray(metal), np.asarray(occ), np.asarray(hgt), np.asarray(smooth)).shape; return np.stack([np.broadcast_to(np.asarray(x, np.float32), s) for x in (metal, occ, hgt, smooth)], -1)
class Sheet:
    """A drawing surface with supersampling; coordinates are final pixels."""
    def __init__(s, w, h, bg=(0, 0, 0), ss=2, mode='RGB'): s.w, s.h, s.k = w, h, ss; s.im = Image.new(mode, (w * ss, h * ss), bg); s.d = ImageDraw.Draw(s.im)
    def text(s, x, y, t, f, size, c, anchor='mm', rot=0, track=0):
        k = s.k; fo = font(f, size * k)
        if track:
            w = sum(fo.getlength(ch) for ch in t) + track * k * (len(t) - 1); x0 = x * k - (w / 2 if anchor[0] == 'm' else 0 if anchor[0] == 'l' else w)
            for ch in t: s.d.text((x0, y * k), ch, font=fo, fill=c, anchor='l' + anchor[1]); x0 += fo.getlength(ch) + track * k
            return
        if rot: w = int(fo.getlength(t) + 8 * k); h = int(size * k * 1.6); t_ = Image.new('L', (w, h), 0); ImageDraw.Draw(t_).text((w / 2, h / 2), t, font=fo, fill=255, anchor='mm'); t_ = t_.rotate(rot, expand=True, resample=Image.BICUBIC); s.im.paste(Image.new(s.im.mode, t_.size, c), (int(x * k - t_.width / 2), int(y * k - t_.height / 2)), t_); return
        s.d.text((x * k, y * k), t, font=fo, fill=c, anchor=anchor)
    def rect(s, x0, y0, x1, y1, fill=None, line=None, width=1, r=0): k = s.k; s.d.rounded_rectangle((x0 * k, y0 * k, x1 * k, y1 * k), r * k, fill, line, max(1, int(width * k)))
    def line(s, pts, c, width=1): s.d.line([(x * s.k, y * s.k) for x, y in pts], c, max(1, int(round(width * s.k))), joint='curve')
    def circle(s, x, y, r, fill=None, line=None, width=1): k = s.k; s.d.ellipse(((x - r) * k, (y - r) * k, (x + r) * k, (y + r) * k), fill, line, max(1, int(width * k)))
    def poly(s, pts, fill): s.d.polygon([(x * s.k, y * s.k) for x, y in pts], fill)
    def arc(s, x, y, r, a0, a1, c, width): k = s.k; s.d.arc(((x - r) * k, (y - r) * k, (x + r) * k, (y + r) * k), a0, a1, c, max(1, int(width * k)))
    def array(s): im = s.im.resize((s.w, s.h), Image.LANCZOS) if s.k > 1 else s.im; return np.asarray(im, np.float32) / 255
