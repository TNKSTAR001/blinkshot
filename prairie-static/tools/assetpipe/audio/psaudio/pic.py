"""Pictures of sound for review: log-frequency spectrogram, waveform and a long-term spectrum per row."""
import glob

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import signal as sig

from .core import SR

_KEYS = np.array([[0, 0, 4], [20, 14, 54], [59, 15, 112], [100, 26, 128], [140, 41, 129], [183, 55, 121], [222, 73, 104], [247, 112, 92], [254, 159, 109], [254, 207, 146], [252, 253, 191]], float)


def _lut(v):
    x = np.clip(v, 0, 1) * (len(_KEYS) - 1); i = np.minimum(x.astype(int), len(_KEYS) - 2); u = (x - i)[..., None]
    return (_KEYS[i] * (1 - u) + _KEYS[i + 1] * u).astype(np.uint8)


def _font(size):
    for p in glob.glob('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf') + glob.glob('/usr/share/fonts/**/*Sans*Regular*.ttf', recursive=True) + glob.glob('/usr/share/fonts/**/*.ttf', recursive=True):
        try:
            return ImageFont.truetype(p, size)
        except OSError:
            continue
    return ImageFont.load_default()


def spectro(x, w, h, lo=20.0, hi=20000.0, span=80.0, nfft=None):
    """Log-frequency magnitude image (h, w) in dB re the loudest cell. Long windows for the bottom octaves, short ones for the top."""
    x = x.mean(1) if x.ndim == 2 else x; n = len(x); fr = lo * (hi / lo) ** ((np.arange(h) + 0.5) / h); out = np.zeros((h, w)); wt = np.zeros(h)
    dur = n / SR; big = 8192 if dur > 1.2 else 4096 if dur > 0.35 else 2048
    for size, a, b in ((big, 0, 350), (big // 4, 250, 2400), (max(256, big // 16), 1800, 1e9)):
        if nfft:
            size = nfft
        pad = np.concatenate([np.zeros(size // 2), x, np.zeros(size)]); win = np.hanning(size); pos = ((np.arange(w) + 0.5) / w * n).astype(int)
        S = np.stack([np.abs(np.fft.rfft(pad[p:p + size] * win)) for p in pos], 1) / np.sqrt(np.sum(win ** 2)); f = np.fft.rfftfreq(size, 1 / SR)
        # constant energy per log band so pink noise looks flat
        g = np.clip(np.minimum((np.log2(fr) - np.log2(max(a, 1))) / 0.4 + 1, (np.log2(b) - np.log2(fr)) / 0.4 + 0) , 0, 1) if a else np.clip((np.log2(b) - np.log2(fr)) / 0.4, 0, 1)
        k = np.nonzero(g > 0)[0]
        for i in k:
            half = 2 ** (0.5 / h * np.log2(hi / lo)); lo_f, hi_f = fr[i] / half, fr[i] * half; j0 = int(np.searchsorted(f, lo_f)); j1 = int(np.searchsorted(f, hi_f))
            if j1 - j0 >= 1:
                e = np.mean(S[j0:j1] ** 2, 0)
            else:
                q = fr[i] / f[1]; j = min(int(q), len(f) - 2); u = q - j; e = (S[j] * (1 - u) + S[j + 1] * u) ** 2
            out[i] += g[i] * e * fr[i]
        wt += g
    out /= np.maximum(wt, 1e-9)[:, None]; d = 10 * np.log10(out + 1e-14); return (d - d.max()) / span + 1, fr


def sheet(items, path, width=1500, row=190, title=None, span=80.0):
    """items: list of (label, signal). One row each: waveform over spectrogram on the left, long-term spectrum on the right."""
    side = 250; gut = 44; W = width; H = row * len(items) + (26 if title else 0); im = Image.new('RGB', (W, H), (18, 19, 22)); dr = ImageDraw.Draw(im); fn = _font(12); y0 = 0
    if title:
        dr.text((8, 6), title, fill=(230, 228, 220), font=_font(14)); y0 = 26
    for i, (lab, x) in enumerate(items):
        top = y0 + i * row; sw = W - side - gut - 12; sh = row - 62; mono = x.mean(1) if x.ndim == 2 else x
        S, fr = spectro(x, sw, sh, span=span); im.paste(Image.fromarray(_lut(S[::-1])), (gut, top + 52))
        # waveform strip
        cols = np.array_split(np.arange(len(mono)), sw); mx = np.array([mono[c].max() if len(c) else 0 for c in cols]); mn = np.array([mono[c].min() if len(c) else 0 for c in cols]); pk = max(np.max(np.abs(mono)), 1e-9); mid = top + 34
        for k in range(sw):
            dr.line([(gut + k, mid - 15 * mx[k] / pk), (gut + k, mid - 15 * mn[k] / pk)], fill=(196, 190, 170))
        dr.text((gut, top + 2), '%s   %.2f s   pk %.1f dB   rms %.1f dB   crest %.1f' % (lab, len(mono) / SR, 20 * np.log10(pk), 20 * np.log10(np.sqrt(np.mean(mono ** 2)) + 1e-9), 20 * np.log10(pk / (np.sqrt(np.mean(mono ** 2)) + 1e-9))), fill=(230, 228, 220), font=fn)
        for f in (50, 100, 200, 500, 1000, 2000, 5000, 10000):
            yy = top + 52 + sh * (1 - np.log(f / 20) / np.log(1000)); dr.line([(gut - 4, yy), (gut, yy)], fill=(150, 150, 150)); dr.text((4, yy - 7), ('%dk' % (f // 1000)) if f >= 1000 else str(f), fill=(150, 150, 150), font=fn)
        nt = 5
        for k in range(nt + 1):
            xx = gut + sw * k / nt; dr.text((xx - (24 if k == nt else 0), top + 52 + sh - 0), '%.2f' % (len(mono) / SR * k / nt), fill=(140, 140, 140), font=_font(9))
        # long-term third-octave levels
        f, P = sig.welch(mono, SR, nperseg=min(8192, len(mono))); x0 = W - side; w2 = side - 10; dr.rectangle([x0, top + 52, x0 + w2, top + 52 + sh], outline=(70, 70, 74)); pts = []; c = 20 * 2 ** (np.arange(31) / 3); lv = []
        for fc in c:
            a, b = fc * 2 ** (-1 / 6), fc * 2 ** (1 / 6); k = (f >= a) & (f < b); e = np.sum(P[k]) * (f[1] - f[0]) if k.any() else np.interp(fc, f, P) * (b - a); lv.append(10 * np.log10(e + 1e-14))
        lv = np.array(lv); ref = lv.max()
        for q in range(1, 6):
            yy = top + 52 + sh * q / 6; dr.line([(x0, yy), (x0 + w2, yy)], fill=(44, 45, 50))
        for fc, l in zip(c, lv):
            pts.append((x0 + w2 * np.log(fc / 20) / np.log(1000), top + 52 + min(sh, sh * (ref - l) / 60)))
        for f1 in (100, 1000, 10000):
            xx = x0 + w2 * np.log(f1 / 20) / np.log(1000); dr.line([(xx, top + 52), (xx, top + 52 + sh)], fill=(44, 45, 50))
        dr.line(pts, fill=(255, 196, 92), width=2); dr.text((x0 + 4, top + 38), '1/3 oct, 10 dB/div', fill=(140, 140, 140), font=_font(9))
    im.save(path); return path
