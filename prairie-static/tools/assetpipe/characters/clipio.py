"""People clip pack: Resources/Data/Animations/people_clips.json (what each clip is) and people_tracks.bytes (the numbers). Engine axes: +X right, +Y up, +Z forward, left-handed.

people_tracks.bytes, little-endian. Header: 'PSAN', u16 version (2), u16 bone count, then clips back to back; the JSON gives each clip's byte offset. One clip:
  u16 frames, u16 tracks, u16 flags (1 = has root track), u16 zero
  hips   frames x 3 x i16   Hips joint position / hip height, scale 1/8192, one sample per frame
  root   frames x 4 x i16   only with flag 1: x, y, z metres scale 1/4096, yaw degrees (clockwise from above) scale 1/64
  tracks: u16 bone, u16 keys, keys x u16 frame number (ascending, first 0, last frames-1; a single key means constant), keys x 4 x i16 quaternion x y z w scale 1/32767
Rotations are absolute local rotations for bones whose bind-free rest rotation is identity (the T-pose). Between keys: shortest-arc nlerp. Bones without a track stay at identity.
"""
import json
import struct
import numpy as np
import rig
from xform import *

VERSION, FPS = 2, 30
TOL = {**{n: .30 for n in rig.NAMES}, 'Hips': .10, 'Spine': .14, 'Chest': .14, 'UpperChest': .14, 'Jaw': .4, 'Neck': .2, 'NeckUpper': .2, 'Head': .2}
for _s in rig.S:
    TOL.update({_s + 'UpperLeg': .10, _s + 'LowerLeg': .12, _s + 'Foot': .2, _s + 'Toes': .6, _s + 'Shoulder': .25, _s + 'UpperArm': .18, _s + 'LowerArm': .2, _s + 'Hand': .35, _s + 'Eye': .6, _s + 'UpperLid': .8, _s + 'LowerLid': .8, _s + 'Brow': .6, _s + 'UpperArmTwist': .5, _s + 'UpperLegTwist': .4, _s + 'LowerArmTwist1': .5, _s + 'LowerArmTwist2': .5})
    for _f in rig.FINGERS:
        for _j in rig.JOINTS3: TOL[_s + _f + _j] = 1.0


def nlerp(a, b, u):
    d = np.sign((a * b).sum(-1, keepdims=True)); d = np.where(d == 0, 1, d); u = np.asarray(u, float)[..., None]; return norm(a * (1 - u) + b * d * u)


def angle(a, b): return np.degrees(2 * np.arccos(np.clip(np.abs((a * b).sum(-1)), 0, 1)))


def reduce_keys(q, tol):
    n = len(q)
    if angle(q, np.broadcast_to(q[:1], q.shape)).max() <= tol * .6: return [0]
    keep = {0, n - 1}; stack = [(0, n - 1)]
    while stack:
        a, b = stack.pop()
        if b - a < 2: continue
        k = np.arange(a + 1, b); e = angle(q[k], nlerp(np.broadcast_to(q[a], (len(k), 4)), np.broadcast_to(q[b], (len(k), 4)), (k - a) / (b - a))); i = int(e.argmax())
        if e[i] > tol: keep.add(a + 1 + i); stack += [(a, a + 1 + i), (a + 1 + i, b)]
    return sorted(keep)


def to_engine_q(q): return q * np.array([1, -1, -1, 1.0])
def to_engine_p(p): return p * np.array([-1, 1, 1.0])


def pack(clips, bones_json, jpath, bpath):
    """clips: list of dicts (name, q, hips in hip heights, root or None, meta) in the file frame"""
    out = bytearray(struct.pack('<4sHH', b'PSAN', VERSION, rig.N)); meta = []
    for c in clips:
        q = to_engine_q(c['q']); h = to_engine_p(c['hips']); F = len(q); body = bytearray(); tracks = 0
        for b in range(rig.N):
            t = q[:, b]
            if angle(t, np.tile([0, 0, 0, 1.0], (F, 1))).max() < .02: continue
            k = reduce_keys(t, TOL[rig.NAMES[b]]); v = t[k].copy()
            for i in range(1, len(v)):
                if (v[i] * v[i - 1]).sum() < 0: v[i] = -v[i]
            body += struct.pack('<HH', b, len(k)) + np.array(k, '<u2').tobytes() + np.round(v * 32767).astype('<i2').tobytes(); tracks += 1
        r = c.get('root'); m = dict(name=c['name'], offset=len(out), frames=F, duration=round((F - 1) / FPS, 4), **c['meta']); out += struct.pack('<HHHH', F, tracks, 1 if r is not None else 0, 0) + np.round(h * 8192).clip(-32768, 32767).astype('<i2').tobytes()
        if r is not None:
            e = np.concatenate([to_engine_p(r[:, :3]) * 4096, -r[:, 3:] * 64], 1); assert np.abs(e).max() < 32767; out += np.round(e).astype('<i2').tobytes()
        out += body; m['bytes'] = len(out) - m['offset']; meta.append(m)
    open(bpath, 'wb').write(out)
    with open(jpath, 'w') as f:
        f.write('{\n "format": 2, "fps": 30, "tracks": "people_tracks",\n "notes": ' + json.dumps(bones_json['notes']) + ',\n "bones": ' + json.dumps(rig.NAMES) + ',\n "clips": [\n' + ',\n'.join('  ' + json.dumps(m) for m in meta) + '\n ]\n}\n')
    return meta, len(out)


def unpack(jpath, bpath):
    """reference reader: every clip back to dense arrays, engine axes"""
    d = open(bpath, 'rb').read(); j = json.load(open(jpath)); assert d[:4] == b'PSAN'; out = {}
    for m in j['clips']:
        o = m['offset']; F, T, fl, _ = struct.unpack_from('<HHHH', d, o); o += 8; h = np.frombuffer(d, '<i2', F * 3, o).reshape(F, 3) / 8192; o += F * 6; r = None
        if fl & 1: r = np.frombuffer(d, '<i2', F * 4, o).reshape(F, 4) / np.array([4096, 4096, 4096, 64.0]); o += F * 8
        q = np.tile([0, 0, 0, 1.0], (F, rig.N, 1))
        for _ in range(T):
            b, n = struct.unpack_from('<HH', d, o); o += 4; k = np.frombuffer(d, '<u2', n, o).astype(int); o += 2 * n; v = norm(np.frombuffer(d, '<i2', n * 4, o).reshape(n, 4) / 32767); o += 8 * n
            f = np.arange(F); i = np.clip(np.searchsorted(k, f, 'right') - 1, 0, max(0, n - 2)); j1 = np.minimum(i + 1, n - 1); u = np.where(j1 > i, (f - k[i]) / np.maximum(k[j1] - k[i], 1), 0); q[:, b] = nlerp(v[i], v[j1], u)
        assert o == m['offset'] + m['bytes']; out[m['name']] = dict(q=q, hips=h, root=r, meta=m)
    return out
