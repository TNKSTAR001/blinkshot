"""Writes down what a speech recogniser hears in our radio voices (Whisper base, greedy). Checking only; weights are not in the repository: set PS_WHISPER."""
import json
import os
import sys

import numpy as np
from scipy import signal as sig


class Listener:
    def __init__(self, path=None):
        import onnxruntime as ort
        d = path or os.environ['PS_WHISPER']; o = ort.SessionOptions(); o.intra_op_num_threads = int(os.environ.get('PS_THREADS', '1')); o.add_session_config_entry('session.intra_op.allow_spinning', '0')
        self.enc = ort.InferenceSession(d + '/onnx/encoder_model_int8.onnx', o); self.dec = ort.InferenceSession(d + '/onnx/decoder_model_merged_int8.onnx', o)
        self.names = {v: k for k, v in json.load(open(d + '/tokenizer.json'))['model']['vocab'].items()}; self.supp = json.load(open(d + '/generation_config.json'))['suppress_tokens']
        bs = list(range(33, 127)) + list(range(161, 173)) + list(range(174, 256)); cs = bs[:]; n = 0
        for b in range(256):
            if b not in bs:
                bs.append(b); cs.append(256 + n); n += 1
        self.byte = {chr(q): b for b, q in zip(bs, cs)}
        # Slaney mel filters, 80 bands, 16 kHz, 400-point transform
        hz = np.arange(201) * 40.0; mel = lambda f: np.where(f < 1000, f / (200 / 3), 15 + np.log(np.maximum(f, 1e-9) / 1000) / (np.log(6.4) / 27)); inv = lambda m: np.where(m < 15, m * 200 / 3, 1000 * np.exp((m - 15) * np.log(6.4) / 27))
        e = inv(np.linspace(0, mel(np.array(8000.0)), 82)); self.mel = np.stack([np.maximum(0, np.minimum((hz - e[i]) / (e[i + 1] - e[i]), (e[i + 2] - hz) / (e[i + 2] - e[i + 1]))) * 2 / (e[i + 2] - e[i]) for i in range(80)])

    def hear(self, x, sr):
        x = x.mean(1) if x.ndim == 2 else x; x = sig.resample_poly(x, 16000, sr); x = x / (np.max(np.abs(x)) + 1e-9) * 0.8; x = np.concatenate([x[:480000], np.zeros(max(0, 480000 - len(x)))])
        p = np.pad(x, 200, 'reflect'); w = np.hanning(401)[:400]; S = np.abs(np.fft.rfft(np.lib.stride_tricks.sliding_window_view(p, 400)[::160][:3000] * w)) ** 2
        L = np.log10(np.maximum(self.mel @ S.T, 1e-10)); L = (np.maximum(L, L.max() - 8) + 4) / 4; h = self.enc.run(None, {'input_features': L[None].astype(np.float32)})[0]
        ids = [50258, 50259, 50359, 50363]; past = {i.name: np.zeros((1, 8, 0, 64), np.float32) for i in self.dec.get_inputs() if i.name.startswith('past')}; feed = np.array([ids], np.int64); use = False; out = []; lp = []
        onames = [o.name for o in self.dec.get_outputs()]
        for k in range(200):
            r = self.dec.run(None, {'input_ids': feed, 'encoder_hidden_states': h, 'use_cache_branch': np.array([use]), **past}); z = r[0][0, -1].astype(float); z[self.supp] = -1e9
            if k == 0:
                z[[220, 50257]] = -1e9
            z[50258:] = -1e9; q = int(np.argmax(z)); lp.append(z[q] - np.log(np.sum(np.exp(z - z.max()))) - z.max())
            if q == 50257:
                break
            out.append(q); new = {n.replace('present', 'past_key_values'): a for n, a in zip(onames[1:], r[1:])}; past = {n: (new[n] if (not use or '.decoder.' in n) else past[n]) for n in past}; use = True; feed = np.array([[q]], np.int64)
        return bytes(self.byte[ch] for t in out for ch in self.names.get(t, '')).decode('utf-8', 'replace').strip(), float(np.mean(lp))


def _norm(s):
    import re
    s = re.sub(r"[^a-z0-9 ]", ' ', s.lower().replace("'", '')); return s.split()


def word_errors(ref, hyp):
    a, b = _norm(ref), _norm(hyp); D = np.arange(len(b) + 1)
    for i, w in enumerate(a, 1):
        p = D.copy(); D[0] = i
        for j, v in enumerate(b, 1):
            D[j] = min(p[j] + 1, D[j - 1] + 1, p[j - 1] + (w != v))
    return D[-1] / max(1, len(a))


if __name__ == '__main__':
    import soundfile as sf
    L = Listener()
    for f in sys.argv[1:]:
        x, sr = sf.read(f); t, p = L.hear(x, sr); print('%-32s %.2f  %s' % (os.path.basename(f), p, t))
