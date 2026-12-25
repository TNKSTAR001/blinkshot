"""Synthetic radio voices.

Text -> phonemes (espeak-ng, plus our own pronunciations for local names) -> Kokoro-82M (Apache-2.0 weights, run with onnxruntime as plain
data) with style vectors blended from several stock voices, so nobody sounds like a stock voice -> pitch and formant shaping -> radio chain.

The weights are not kept in the repository. Point PS_KOKORO at a directory holding kokoro-v1.0.int8.onnx, voices-v1.0.bin and the vocabulary
config.json (PyPI packages vrp-kokoro-model, vrp-kokoro-voices and kokoro-onnx carry them).
"""
import json
import os
import re
import subprocess

import numpy as np
from scipy import signal as sig

from . import core as c
from .core import SR

VR = 24000
_net = _voices = _vocab = None

# ---------------------------------------------------------------- pronunciation

# whole-word overrides in the model's own phoneme set (stress marks ˈ ˌ; A=ay I=eye O=oh W=ow Y=oy)
NAMES = {
    'calloway': 'kˈæləwˌA', 'tolliver': 'tˈɑləvəɹ', 'vesper': 'vˈɛspəɹ', 'skywarden': 'skˈIwˌɔɹdᵊn', 'dahl': 'dˈɑl', 'hollis': 'hˈɑlɪs', 'reyes': 'ɹˈAəs',
    'marisol': 'mˌɑɹisˈOl', 'teo': 'tˈAO', 'ruth': 'ɹˈuθ', 'emmett': 'ˈɛmɪt', 'harrow': 'hˈæɹO', 'mesocyclone': 'mˌɛzOsˈIklˌOn', 'supercell': 'sˈupəɹsˌɛl', 'northeast': 'nˌɔɹθˈist',
    'southwest': 'sˌWθwˈɛst', 'northwest': 'nˌɔɹθwˈɛst', 'southeast': 'sˌWθˈist', 'co-op': 'kˈOˌɑp', 'coop': 'kˈOˌɑp', 'live': 'lˈIv', 'winds': 'wˈɪndz', 'wind': 'wˈɪnd', 'read': 'ɹˈid', 'sirens': 'sˈIɹənz', 'siren': 'sˈIɹən',
    'roger': 'ɹˈɑʤəɹ', 'mph': 'mˈIlz pəɹ ˈWəɹ', 'mobile': 'mˈObəl', 'wheat': 'wˈit', 'lowered': 'lˈOəɹd', 'rotating': 'ɹˈOtˌATɪŋ', 'relay': 'ɹˈilˌA',
}
_E2M = sorted({'ʔˌn\u0329': 'ʔn', 'ʔn\u0329': 'ʔn', 'a^ɪ': 'I', 'a^ʊ': 'W', 'd^ʒ': 'ʤ', 'e^ɪ': 'A', 'e': 'A', 't^ʃ': 'ʧ', 'ɔ^ɪ': 'Y', 'ə^l': 'ᵊl', 'ʲo': 'jo', 'ʲə': 'jə', 'ʲ': '', 'ɚ': 'əɹ', 'r': 'ɹ',
               'x': 'k', 'ç': 'k', 'ɐ': 'ə', 'ɬ': 'l', '\u0303': ''}.items(), key=lambda kv: -len(kv[0]))
_ONES = 'zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen'.split()
_TENS = '- - twenty thirty forty fifty sixty seventy eighty ninety'.split()


def number(n):
    if n < 20:
        return _ONES[n]
    if n < 100:
        return _TENS[n // 10] + ('' if n % 10 == 0 else ' ' + _ONES[n % 10])
    if n < 1000:
        return _ONES[n // 100] + ' hundred' + ('' if n % 100 == 0 else ' ' + number(n % 100))
    return number(n // 1000) + ' thousand' + ('' if n % 1000 == 0 else ' ' + number(n % 1000))


def spell(text):
    """Written radio text to speakable words."""
    t = text.replace('’', "'").replace('–', '-').replace('°', ' degrees').replace('%', ' percent').replace('…', '...')
    t = re.sub(r'\b(\d{1,2}):(\d\d)\b', lambda m: number(int(m[1])) + (" o'clock" if m[2] == '00' else ' ' + ('oh ' if m[2][0] == '0' else '') + number(int(m[2]))), t)
    t = re.sub(r'\b(\d+)\.(\d+)\b', lambda m: number(int(m[1])) + ' point ' + ' '.join(_ONES[int(d)] for d in m[2]), t)
    for a, b in ((r'\bNE\b', 'northeast'), (r'\bNW\b', 'northwest'), (r'\bSE\b', 'southeast'), (r'\bSW\b', 'southwest'), (r'\bCR\b', 'County Road'), (r'\bmph\b', 'miles an hour'), (r'\bft\b', 'feet'), (r'\bDr\.', 'Doctor'), (r'\bSt\.', 'Saint'), (r'\bEF-?(\d)', r'E F \1')):
        t = re.sub(a, b, t)
    t = re.sub(r'\b(\d{1,3}),(\d{3})\b', r'\1\2', t)
    return re.sub(r'\d+', lambda m: number(int(m[0])) if len(m[0]) < 6 else ' '.join(_ONES[int(d)] for d in m[0]), t)


def _espeak(chunk, british=False):
    out = subprocess.run(['espeak-ng', '-q', '--ipa', '--tie=^', '-v', 'en-gb' if british else 'en-us', '--', chunk], capture_output=True, text=True, check=True).stdout
    ps = ' '.join(out.split())
    for a, b in _E2M:
        ps = ps.replace(a, b)
    ps = re.sub('(\\S)\u0329', r'ᵊ\1', ps).replace('\u0329', '')
    for a, b in (('o^ʊ', 'O'), ('ɜːɹ', 'ɜɹ'), ('ɜː', 'ɜɹ'), ('ɪə', 'iə'), ('ː', ''), ('o', 'ɔ'), ('ɾ', 'T'), ('ʔ', 't'), ('^', '')):
        ps = ps.replace(a, b)
    return ps


def phonemes(text, extra=None):
    """Phoneme string with punctuation kept; punctuation shapes the model's phrasing."""
    names = dict(NAMES, **(extra or {})); out = ''
    for piece in re.findall(r"[.,;:!?—]+|[^.,;:!?—]+", spell(text)):
        if re.match(r'[.,;:!?—]', piece):
            out = out.rstrip() + ('...' if piece.startswith('..') else piece[0]) + ' '; continue
        words = piece.split(); run = []

        def flush():
            nonlocal out, run
            if run:
                out += _espeak(' '.join(run)) + ' '; run = []
        for w in words:
            key = w.lower().strip('"()'); poss = key.endswith("'s"); base = key[:-2] if poss else key
            if base in names:
                flush(); out += names[base] + (('ɪz' if names[base][-1] in 'szʃʧʤ' else 's' if names[base][-1] in 'ptkfθ' else 'z') if poss else '') + ' '
            else:
                run.append(w)
        flush()
    return re.sub(r' +', ' ', out).strip()


# ---------------------------------------------------------------- the model

def _load():
    global _net, _voices, _vocab
    if _net is None:
        import onnxruntime as ort
        d = os.environ['PS_KOKORO']; o = ort.SessionOptions(); o.intra_op_num_threads = int(os.environ.get('PS_THREADS', '1')); o.inter_op_num_threads = 1; o.add_session_config_entry('session.intra_op.allow_spinning', '0')
        _net = ort.InferenceSession(os.path.join(d, 'kokoro-v1.0.int8.onnx'), o, providers=['CPUExecutionProvider'])
        _voices = np.load(os.path.join(d, 'voices-v1.0.bin')); _vocab = json.load(open(os.path.join(d, 'config.json')))['vocab']


def style(timbre, manner=None):
    """Weighted blend of stock style tables. The first half of a style colours the voice, the second half drives melody and timing; they may differ."""
    _load(); mix = lambda w: sum(_voices[k].astype(np.float64) * v for k, v in w.items()) / sum(w.values())
    s = mix(timbre)
    if manner:
        s = np.concatenate([s[..., :128], mix(manner)[..., 128:]], -1)
    return s


def speak(ps, st, speed=1.0):
    """24 kHz mono speech for a phoneme string of at most 500 symbols."""
    _load(); ids = [_vocab[ch] for ch in ps if ch in _vocab][:509]
    a = _net.run(None, {'input_ids': np.array([[0, *ids, 0]], np.int64), 'style': st[len(ids)].astype(np.float32).reshape(1, 256), 'speed': np.array([speed], np.float32)})[0]
    return np.asarray(a, float).reshape(-1)


# ---------------------------------------------------------------- pitch and formants

def pitch_track(x, lo=65.0, hi=380.0, hop=120):
    """Normalised cross-correlation pitch with a light path search; 0 where unvoiced."""
    y = c.sig.sosfiltfilt(sig.butter(4, 1000 / (VR / 2), 'low', output='sos'), x); w = int(0.040 * VR); lags = np.arange(int(VR / hi), int(VR / lo)); n = max(1, (len(y)) // hop)
    p = np.concatenate([np.zeros(w), y, np.zeros(w + lags[-1] + 1)]); F = np.zeros((n, len(lags))); e = np.zeros(n)
    for i in range(n):
        a = p[w // 2 + i * hop: w // 2 + i * hop + w]; b = p[w // 2 + i * hop: w // 2 + i * hop + w + lags[-1]]; cc = sig.fftconvolve(b, a[::-1], 'valid')[lags[0]:lags[-1]]
        s = np.concatenate([[0], np.cumsum(b ** 2)]); eb = s[lags + w] - s[lags] if lags[-1] + w <= len(b) else np.array([s[min(l + w, len(b))] - s[l] for l in lags]); m = min(len(cc), len(lags))
        F[i, :m] = cc[:m] / np.sqrt((np.sum(a ** 2) + 1e-9) * (eb[:m] + 1e-9)); e[i] = np.sum(a ** 2)
    F -= 0.10 * np.log2(lags / lags[0]); ll = np.log2(lags); best = np.zeros((n, len(lags)), np.int32); S = F[0].copy()
    step = 12
    for i in range(1, n):
        T = np.full(len(lags), -9.0); B = np.zeros(len(lags), np.int32)
        for d in range(-step, step + 1):
            q = np.full(len(lags), -9.0); a0, a1 = max(0, d), min(len(lags), len(lags) + d); q[a0 - d if d < 0 else 0: (a0 - d if d < 0 else 0) + (a1 - a0)] = S[a0:a1] if d >= 0 else S[0:a1]
            q = q - 0.01 * abs(d); m = q > T; T = np.where(m, q, T); B[m] = d
        j = np.max(S) - 0.6; m = j > T; T = np.where(m, j, T); B[m] = 9999; best[i] = B; best[i][m] = -9999 - int(np.argmax(S)); S = T + F[i]
    k = int(np.argmax(S)); path = np.zeros(n, int)
    for i in range(n - 1, -1, -1):
        path[i] = k; b = best[i][k]; k = (-9999 - b) if b <= -9999 else int(np.clip(k + b, 0, len(lags) - 1))
    v = F[np.arange(n), path] + 0.10 * np.log2(lags[path] / lags[0]); f = VR / lags[path].astype(float); f[(v < 0.52) | (e < 1e-4 * np.max(e))] = 0
    return f, hop


def reshape_voice(x, ratio=1.0, flatten=0.0, formant=1.0, centre=None):
    """TD-PSOLA: pitch scaled by ratio and squeezed towards its centre by flatten (1 = monotone); formants moved by resampling the grains."""
    f, hop = pitch_track(x); v = f > 0
    if not v.any():
        return x
    med = float(np.exp(np.median(np.log(f[v])))) if centre is None else centre; t = np.arange(len(f)); lf = np.interp(t, t[v], np.log(f[v])); f0 = np.exp(lf)
    tgt = np.exp(np.log(med) + (lf - np.log(med)) * (1 - flatten)) * ratio; at = lambda p: min(int(p) // hop, len(f) - 1)
    marks = []; p = 0.0; s = c.sig.sosfiltfilt(sig.butter(2, 900 / (VR / 2), 'low', output='sos'), x)
    while p < len(x) - 1:
        T = VR / f0[at(p)]; a, b = int(max(0, p - 0.30 * T)), int(min(len(x), p + 0.30 * T))
        if v[at(p)] and b > a + 2 and marks:
            p = a + int(np.argmax(s[a:b]))
        marks.append(p); p += T if v[at(p)] else VR / 180.0
    marks = np.array(marks); out = np.zeros(len(x) + 4096); wsum = np.zeros(len(x) + 4096); p = 0.0
    while p < len(x) - 1:
        i = int(np.argmin(np.abs(marks - p))); T0 = VR / f0[at(marks[i])] if v[at(marks[i])] else VR / 180.0; T1 = VR / tgt[at(p)] if v[at(p)] else VR / 180.0; h = int(T0 * 1.05 / 1.0); m = int(marks[i]); u = np.arange(-h, h + 1)
        g = np.interp(m + u * formant, np.arange(len(x)), x, 0, 0) * (0.5 + 0.5 * np.cos(np.pi * u / (h + 1))); q = int(round(p)); a = max(0, q - h); out[a:q + h + 1] += g[a - (q - h):]; ww = (0.5 + 0.5 * np.cos(np.pi * u / (h + 1))); wsum[a:q + h + 1] += ww[a - (q - h):]; p += T1
    return (out / np.maximum(wsum, 0.35))[:len(x)]


# ---------------------------------------------------------------- radio

def to48(x):
    return sig.resample_poly(x, 2, 1)


def compress(x, thr_db, ratio, attack, release, makeup=True):
    e = c.ck.asym(np.abs(x), attack, release, SR, False); lv = c.todb(e + 1e-6); g = np.where(lv > thr_db, (thr_db - lv) * (1 - 1 / ratio), 0.0); y = x * c.undb(g)
    return y / (np.max(np.abs(y)) + 1e-9) * np.max(np.abs(x)) if makeup else y


SPEAKER = c.curve([(100, -42), (220, -20), (330, -6), (430, 0), (700, 1), (1000, 0), (1500, 2), (2100, 4), (2700, 3), (3100, 0), (3500, -9), (4200, -26), (6000, -48), (20000, -70)])
CLEAN = c.curve([(80, -44), (180, -18), (270, -5), (360, 0), (800, 0), (1600, 1.5), (2600, 2.5), (3300, 0), (3700, -10), (4500, -30), (7000, -52), (20000, -70)])


def radio(x, r, chain):
    """One received transmission: microphone, narrow-band path, discriminator noise, small loudspeaker, key-up and squelch tail."""
    k = dict(band=SPEAKER, noise=-34.0, drive=1.8, cab=None, tail=0.11, head=0.05, flutter=0.0, hum=None, buzz=0.0, squelch=True, open=True, close=True); k.update(chain)
    x = c.peak1(x); x = c.highpass(x, 180, 2); x = compress(x, -26, 3.5, 0.004, 0.12); x = c.peak1(x)
    pre = c.secs(0.10 + k['head']) if k['open'] else 0; post = c.secs(0.06 + k['tail']) if k['close'] else 0; n = pre + len(x) + post; y = np.zeros(n); y[pre:pre + len(x)] = x
    if k['cab'] is not None:
        bed = c.noise(n, c.curve([(60, 0), (150, 2), (400, 0), (900, -4), (2500, -12), (5000, -24), (12000, -40)]), r); y += bed * c.undb(k['cab']) * (1 + 0.3 * c.lfo(n, r, 0.3, 3))
    y = c.warm(y * 1.0, k['drive'], 0.12); y /= np.max(np.abs(y)) + 1e-9
    if k['flutter'] > 0:
        y *= np.clip(1 - k['flutter'] * np.clip(c.lfo(n, r, 1.0, 14.0, 0.2) - 0.4, 0, 2), 0.15, 1)
    hiss = c.noise(n, c.curve([(200, -12), (800, -4), (2000, 0), (3500, 2), (6000, 2)]), r); lvl = c.undb(k['noise']) * (1 + k['flutter'] * 2.0 * np.clip(c.lfo(n, r, 1.0, 14.0, 0.2) - 0.4, 0, 3)); z = y + hiss * lvl
    if k['hum']:
        t = np.arange(n) / SR; z += c.undb(k['hum']) * sum(np.sin(2 * np.pi * 120 * h * t + h) / h for h in range(3, 12, 1))
    # carrier gates the audio; when it drops the discriminator gives a short burst of open noise before squelch closes
    if k['open']:
        a = c.secs(0.10); z[:a] = 0; z[a:a + 192] *= np.linspace(0, 1, 192); clk = c.shape_t(np.concatenate([[1.0], np.zeros(400)]), c.curve([(200, -10), (900, 0), (2600, 2), (5000, -20)])); c.add(z, clk / np.max(np.abs(clk)) * 0.18, 0.10)
    if k['close']:
        b = n - c.secs(0.06 + k['tail'] * 0.72); z[b:] = 0
        if k['squelch']:
            m = c.secs(k['tail']); q = c.noise(max(m, 1024), c.curve([(200, -8), (900, -2), (2500, 0), (6000, 2)]), r)[:m] * 0.30; q *= np.minimum(1, np.arange(m) / 40.0) * np.clip((m - np.arange(m)) / 90.0, 0, 1); z[b:b + m] += q[:max(0, min(m, n - b))]
    z = c.shape_t(z, k['band'], 0.02); z = c.warm(z / (np.max(np.abs(z)) + 1e-9), 1.2, 0.05)
    return c.fade(z, 0.002, 0.006)
