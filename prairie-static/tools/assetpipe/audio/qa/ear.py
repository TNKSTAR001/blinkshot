"""A second pair of ears: scores sounds against the 521 AudioSet classes with Google's YAMNet, run here in plain numpy.

Only used for checking. The weights (yamnet.tflite, Apache-2.0) are not in the repository; pass their path or set PS_YAMNET. The class
list comes from the csv next to them. Scores are not calibrated between classes: read them as "what would a stranger call this?".
"""
import csv
import os
import sys

os.environ.setdefault('OPENBLAS_NUM_THREADS', '2')

import numpy as np
from flatbuffers import encode, number_types as NT, packer
from flatbuffers.table import Table
from scipy import signal as sig


class _T:
    """Read-only flatbuffer table addressed by field number."""

    def __init__(self, buf, pos):
        self.t = Table(buf, pos)

    def _o(self, i):
        return self.t.Offset(4 + 2 * i)

    def num(self, i, flag, d=0):
        o = self._o(i); return self.t.Get(flag, self.t.Pos + o) if o else d

    def sub(self, i):
        o = self._o(i); return _T(self.t.Bytes, self.t.Indirect(self.t.Pos + o)) if o else None

    def count(self, i):
        o = self._o(i); return self.t.VectorLen(o) if o else 0

    def item(self, i, k):
        return _T(self.t.Bytes, self.t.Indirect(self.t.Vector(self._o(i)) + 4 * k))

    def vec(self, i, dt):
        o = self._o(i)
        return np.frombuffer(self.t.Bytes, dt, self.t.VectorLen(o), self.t.Vector(o)) if o else np.zeros(0, dt)


class Yamnet:
    def __init__(self, path=None):
        path = path or os.environ.get('PS_YAMNET')
        buf = bytearray(open(path, 'rb').read()); m = _T(buf, encode.Get(packer.uoffset, buf, 0)); g = m.item(2, 0); T = []
        codes = [max(m.item(1, k).num(0, NT.Int8Flags), m.item(1, k).num(3, NT.Int32Flags)) for k in range(m.count(1))]; kinds = {0: np.float32, 2: np.int32, 9: np.int8}
        for k in range(g.count(0)):
            t = g.item(0, k); q = t.sub(4); raw = m.item(4, t.num(2, NT.Uint32Flags)).vec(0, np.uint8); ty = t.num(1, NT.Int8Flags); shp = t.vec(0, np.int32)
            a = np.frombuffer(raw.tobytes(), kinds[ty]).reshape(shp) if len(raw) and ty in kinds else None; s = q.vec(2, np.float32) if q else np.zeros(0)
            if a is not None and len(s):
                z = q.vec(3, np.int64); d = q.num(6, NT.Int32Flags); sh = [1] * a.ndim
                if len(s) > 1:
                    sh[d] = -1
                a = ((a.astype(np.float64) - z.reshape(sh)) * s.reshape(sh)).astype(np.float32)
            T.append((a, s, q.vec(3, np.int64) if q else None))
        self.layers = []
        for k in range(g.count(3)):
            o = g.item(3, k); c = codes[o.num(0, NT.Uint32Flags)]; i = o.vec(1, np.int32); p = o.sub(4)
            if c in (3, 4):
                hi = (127 - T[o.vec(2, np.int32)[0]][2][0]) * T[o.vec(2, np.int32)[0]][1][0]
                self.layers.append((c, T[i[1]][0], T[i[2]][0], p.num(1, NT.Int32Flags), hi))
            elif c == 9 and T[i[1]][0].shape == (64, 257):
                self.mel, self.melb = T[i[1]][0], T[i[2]][0]
            elif c == 9:
                self.dense, self.denseb = T[i[1]][0], T[i[2]][0]
            elif c == 18:
                self.win = T[i[1]][0]
        self.names = [r['display_name'] for r in csv.DictReader(open(os.path.join(os.path.dirname(path), 'yamnet_class_map.csv')))]

    def _net(self, x):
        for c, w, b, s, hi in self.layers:
            H, W = x.shape[1:3]
            if c == 3 and w.shape[1] == 1:
                x = (x.reshape(-1, x.shape[3]) @ w[:, 0, 0, :].T + b).reshape(x.shape[0], H, W, -1)
            else:
                oh, ow = -(-H // s), -(-W // s); ph, pw = max((oh - 1) * s + 3 - H, 0), max((ow - 1) * s + 3 - W, 0)
                p = np.pad(x, ((0, 0), (ph // 2, ph - ph // 2), (pw // 2, pw - pw // 2), (0, 0))); y = 0
                for i in range(3):
                    for j in range(3):
                        v = p[:, i:i + (oh - 1) * s + 1:s, j:j + (ow - 1) * s + 1:s]; y = y + (v * w[0, i, j] if c == 4 else (v.reshape(-1, v.shape[3]) @ w[:, i, j, :].T).reshape(*v.shape[:3], -1))
                x = y + b
            x = np.clip(x, 0, hi)
        z = x.mean((1, 2)) @ self.dense.T + self.denseb
        return 1 / (1 + np.exp(-z))

    def frames(self, x, sr, hop=0.48):
        x = x.mean(1) if x.ndim == 2 else x; x = sig.resample_poly(x, 16000, sr) if sr != 16000 else x
        h = int(hop * 16000); n = 1 + max(0, -(-(len(x) - 15600) // h)); x = np.concatenate([x, np.zeros(15600 + n * h)]).astype(np.float32)
        P = np.stack([x[k * h:k * h + 15600] for k in range(n)]); idx = np.arange(96)[:, None] * 160 + np.arange(400)
        S = np.abs(np.fft.rfft(P[:, idx] * self.win, 512)); L = np.log(S @ self.mel.T + self.melb).astype(np.float32)
        return np.concatenate([self._net(L[k:k + 16, ..., None]) for k in range(0, n, 16)])

    def tag(self, x, sr, top=5, how='mean'):
        x = np.asarray(x, float); x = x / (np.sqrt(np.mean(x ** 2)) + 1e-9) * 0.08; x = np.clip(x, -1, 1)
        s = self.frames(x, sr); s = s.mean(0) if how == 'mean' else s.max(0); k = np.argsort(-s)[:top]
        return [(self.names[i], round(float(s[i]), 2)) for i in k]


if __name__ == '__main__':
    import soundfile as sf
    y = Yamnet(); mode = 'mean'
    for f in sys.argv[1:]:
        if f == '--max':
            mode = 'max'; continue
        x, sr = sf.read(f); print('%-34s %5.1fs  %s' % (os.path.basename(f)[:34], len(x) / sr, ', '.join('%s %.2f' % t for t in y.tag(x, sr, 6, mode))))
