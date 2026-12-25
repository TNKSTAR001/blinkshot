"""Reads the third-party motion sources as data and retargets them onto rig.py's skeleton. Nothing from the packages is executed.

A clip is a dict: fps, q (frames, bones, 4) local rotations, hips (frames, 3) hips position / hip height with travel removed, travel (3,) per cycle or
(frames, 3) path, yaw (frames,) degrees, loop.
"""
import base64
import json
import os
import re
import struct
import numpy as np
import rig
from xform import *

ARA = os.environ.get('MH_ARA', '/tmp/claude-0/s/995252868865/scratchpad/npmprobe/ara3d/package/dist/index.js')
UAL = os.environ.get('PS_UAL', '/tmp/claude-0/s/995252868865/scratchpad/f_people/dl/rigcheck/package/demo/moves.glb')
MAP = {'Hips': 'Hips', 'Spine': 'Spine', 'Spine1': 'Chest', 'Spine2': 'UpperChest', 'Neck': 'Neck', 'Head': 'Head'}
for _s in rig.S:
    MAP.update({f'{_s}Shoulder': f'{_s}Shoulder', f'{_s}Arm': f'{_s}UpperArm', f'{_s}ForeArm': f'{_s}LowerArm', f'{_s}Hand': f'{_s}Hand', f'{_s}UpLeg': f'{_s}UpperLeg', f'{_s}Leg': f'{_s}LowerLeg', f'{_s}Foot': f'{_s}Foot'})


def _literal(text, at):
    """slice of a balanced {...} starting at `at`, aware of quotes"""
    depth, i, q = 0, at, None
    while True:
        c = text[i]
        if q:
            if c == '\\': i += 1
            elif c == q: q = None
        elif c in '"\'`': q = c
        elif c in '{[': depth += 1
        elif c in '}]':
            depth -= 1
            if depth == 0: return text[at:i + 1]
        i += 1


def _json(js):
    js = js.replace('`', '"').replace('!0', 'true').replace('!1', 'false'); js = re.sub(r'([{,])([A-Za-z_$][\w$]*):', r'\1"\2":', js); return json.loads(re.sub(r'(?<![\w.])(-?)\.(\d)', r'\g<1>0.\2', js))


_cache = {}


def ara(name):
    """one CMU clip as stored: world-space rotation per bone relative to a T-pose"""
    if not _cache:
        t = open(ARA, encoding='utf8').read()
        for m in re.finditer(r'([a-z_0-9]+):(\{duration:[\d.]+,loop:(?:!0|!1)(?:,travel:\[[^\]]*\])?,frames:\d+,bones:\[)', t):
            _cache.setdefault(m.group(1), (t, m.start(2)))
    t, at = _cache[name]; return _json(_literal(t, at))


def from_ara(name, spread=0.0):
    c = ara(name); F, B = c['frames'], c['bones']; q = np.frombuffer(base64.b64decode(c['rot']), '<i2').astype(float).reshape(F, len(B), 4); q = norm(q); hips = np.frombuffer(base64.b64decode(c['hips']), '<i2').astype(float).reshape(F, 3) / 1e4
    W = np.tile(np.array([0, 0, 0, 1.0]), (F, rig.N, 1)); have = {}
    for i, b in enumerate(B):
        k = rig.INDEX[MAP[b]]; r = q[:, i]
        if b in c.get('bias', {}):
            r = qmul(r, norm(np.array(c['bias'][b], float)))
        if b in c.get('dir', {}):
            d = norm(np.array(c['dir'][b], float)); rest = np.array([0, -1.0, 0]) if 'Leg' in b else np.array([1.0 if 'Left' in b else -1.0, 0, 0])
            r = qmul(r, m2q(between(rest, d)))
        W[:, k] = r; have[k] = 1
    return dict(name=name, fps=(F - 1) / c['duration'], W=W, have=have, hips=hips, travel=np.array(c.get('travel', (0, 0, 0)), float), loop=c['loop'], raw=c)


def glb(path):
    d = open(path, 'rb').read(); n = struct.unpack_from('<I', d, 12)[0]; j = json.loads(d[20:20 + n]); b = d[20 + n + 8:]
    ty = {5126: ('<f4', 4), 5123: ('<u2', 2), 5121: ('u1', 1), 5125: ('<u4', 4), 5122: ('<i2', 2)}; co = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}

    def acc(i):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]; dt, sz = ty[a['componentType']]; k = co[a['type']]; o = v.get('byteOffset', 0) + a.get('byteOffset', 0); st = v.get('byteStride', sz * k)
        if st == sz * k:
            return np.frombuffer(b, dt, a['count'] * k, o).reshape(a['count'], k).astype(float)
        return np.stack([np.frombuffer(b, dt, k, o + st * r) for r in range(a['count'])]).astype(float)
    return j, acc


UMAP = {'DEF-hips': 'Hips', 'DEF-spine.001': 'Spine', 'DEF-spine.002': 'Chest', 'DEF-spine.003': 'UpperChest', 'DEF-neck': 'Neck', 'DEF-head': 'Head'}
for _s, _t in (('Left', 'L'), ('Right', 'R')):
    UMAP.update({f'DEF-shoulder.{_t}': _s + 'Shoulder', f'DEF-upper_arm.{_t}': _s + 'UpperArm', f'DEF-forearm.{_t}': _s + 'LowerArm', f'DEF-hand.{_t}': _s + 'Hand', f'DEF-thigh.{_t}': _s + 'UpperLeg', f'DEF-shin.{_t}': _s + 'LowerLeg', f'DEF-foot.{_t}': _s + 'Foot', f'DEF-toe.{_t}': _s + 'Toes'})
    for _a, _b in (('thumb', 'Thumb'), ('f_index', 'Index'), ('f_middle', 'Middle'), ('f_ring', 'Ring'), ('f_pinky', 'Little')):
        for _k in range(3):
            UMAP[f'DEF-{_a}.0{_k + 1}.{_t}'] = f'{_s}{_b}{rig.JOINTS3[_k]}'


def from_ual(name, fps=60):
    """Quaternius clips: sampled node animation -> world rotation deltas from the file's own rest pose, re-aimed at our T-pose"""
    j, acc = glb(UAL); nodes = j['nodes']; par = {c: i for i, n in enumerate(nodes) for c in n.get('children', [])}; an = next(a for a in j['animations'] if a['name'] == name)
    dur = max(acc(s['input']).max() for s in an['samplers']); F = int(round(dur * fps)) + 1; ts = np.arange(F) / fps
    lr = {i: np.tile(np.array(n.get('rotation', (0, 0, 0, 1)), float), (F, 1)) for i, n in enumerate(nodes)}; lt = {i: np.tile(np.array(n.get('translation', (0, 0, 0)), float), (F, 1)) for i, n in enumerate(nodes)}
    for ch in an['channels']:
        s = an['samplers'][ch['sampler']]; i = ch['target'].get('node'); pth = ch['target']['path']
        if i is None or pth not in ('rotation', 'translation'): continue
        x, y = acc(s['input'])[:, 0], acc(s['output'])
        if s.get('interpolation') == 'CUBICSPLINE': y = y.reshape(len(x), 3, -1)[:, 1]
        k = np.clip(np.searchsorted(x, ts, 'right') - 1, 0, max(0, len(x) - 2)); n = np.minimum(k + 1, len(x) - 1); u = np.where(n > k, (ts - x[k]) / np.maximum(x[n] - x[k], 1e-9), 0).clip(0, 1)
        if pth == 'rotation': lr[i] = slerp(norm(y[k]), norm(y[n]), u)
        else: lt[i] = y[k] * (1 - u)[:, None] + y[n] * u[:, None]
    memo, rest = {}, {}

    def world(i, F_=True):
        m = memo if F_ else rest
        if i in m: return m[i]
        r, t = (lr[i], lt[i]) if F_ else (np.array(nodes[i].get('rotation', (0, 0, 0, 1)), float), np.array(nodes[i].get('translation', (0, 0, 0)), float))
        if i in par:
            pr, pt = world(par[i], F_); m[i] = (qmul(pr, r), pt + qrot(pr, t))
        else: m[i] = (r, t)
        return m[i]
    # the skin's inverse bind matrices are the mannequin's true rest pose
    sk = j['skins'][0]; ib = acc(sk['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1); bindq, bindp = {}, {}
    for k, i in enumerate(sk['joints']):
        m = np.linalg.inv(ib[k]); bindq[i] = m2q(m[:3, :3] / np.linalg.norm(m[:3, :3], axis=0)); bindp[i] = m[:3, 3]
    W = np.tile(np.array([0, 0, 0, 1.0]), (F, rig.N, 1)); have = {}; idx = {n.get('name'): i for i, n in enumerate(nodes)}; pos = {}
    for un, bn in UMAP.items():
        i = idx.get(un)
        if i is None: continue
        W[:, rig.INDEX[bn]] = qmul(world(i)[0], qinv(bindq[i])); have[rig.INDEX[bn]] = 1; pos[bn] = bindp[i]
    # delta from the bind pose -> delta from our T-pose: aim our rest directions at the source's
    P = np.array([pos.get(n, np.zeros(3)) for n in rig.NAMES]); fix = _aim(P, pos)
    for b, r in fix.items():
        W[:, b] = qmul(W[:, b], m2q(r))
    h = world(idx['DEF-hips'])[1]; H = bindp[idx['DEF-hips']][1]
    return dict(name=name, fps=fps, W=W, have=have, hips=h / H, travel=np.zeros(3), loop=name.endswith('Loop'), rest=pos)


def _aim(P, pos):
    ix = rig.INDEX; out = {}
    for s, sg in (('Left', 1.0), ('Right', -1.0)):
        X = np.array([sg, 0, 0]); hinge = np.array([0, -sg, 0.0]); u, f = norm(P[ix[s + 'LowerArm']] - P[ix[s + 'UpperArm']]), norm(P[ix[s + 'Hand']] - P[ix[s + 'LowerArm']])
        out[ix[s + 'UpperArm']] = between(X, u); out[ix[s + 'LowerArm']] = between(X, f)
        w = P[ix[s + 'Hand']]; m, i, l = (P[ix[s + k + 'Proximal']] - w for k in ('Middle', 'Index', 'Little')); back = norm(np.cross(i, l)) * sg; Rh = frame_map(X, (0, 1, 0), m, back); out[ix[s + 'Hand']] = Rh
        for k in rig.FINGERS:
            for a in rig.JOINTS3:
                b = ix[s + k + a]
                if k == 'Thumb': out[b] = Rh; continue
                n = {'Proximal': 'Intermediate', 'Intermediate': 'Distal'}.get(a)
                if n: d = norm(P[ix[s + k + n]] - P[b])
                if a == 'Proximal': c = Rh.T @ d; c[1] = 0; c = norm(c)
                out[b] = frame_map(c, np.cross(c, (0, -1, 0)), d, np.cross(d, -back))
        for a, c in (('UpperLeg', 'LowerLeg'), ('LowerLeg', 'Foot')):
            out[ix[s + a]] = frame_map((0, -1, 0), (1, 0, 0), P[ix[s + c]] - P[ix[s + a]], (1, 0, 0))
    return out


def to_local(W, have):
    """world rotations -> local, bones without data inherit their parent"""
    W = W.copy(); q = np.tile(np.array([0, 0, 0, 1.0]), W.shape[:-1] + (1,))
    for b in range(1, rig.N):
        p = rig.PARENT[b]
        if b not in have: W[:, b] = W[:, p]
        q[:, b] = qmul(qinv(W[:, p]), W[:, b])
    return q


def resample(q, hips, fps, out=30.0, loop=False):
    F = len(q); dur = (F - 1) / fps; n = max(2, int(round(dur * out)) + 1); x = np.linspace(0, F - 1, n); k = np.minimum(x.astype(int), F - 2); u = x - k
    return slerp(q[k], q[k + 1], np.repeat(u[:, None], q.shape[1], 1)), hips[k] * (1 - u)[:, None] + hips[k + 1] * u[:, None], dur
