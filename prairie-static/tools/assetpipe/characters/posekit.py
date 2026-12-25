"""Keyed animation on top of rig.py: channels with eased keys, two-bone limbs with hand and foot targets, finger curls, layered breathing and lag.

Units: metres and degrees on the reference body (Ref). Model space: +X left, +Y up, +Z forward, origin on the ground. A pose is a plain dict of channels:
  hips (x, y, z)              hips joint position
  hipr (pitch, yaw, roll)     +pitch leans forward, +yaw turns left, +roll leans right (towards -X)
  spine, neck (pitch, yaw, roll)   total bend, shared along the chain; relative to the hips / to the upper chest
  shL, shR (raise, forward)   shoulder girdle
  hL, hR (x, y, z)            wrist position; space chosen per clip ('model', 'chest', 'head', 'hips')
  oL, oR (pitch, yaw, roll)   hand orientation as euler from the T-pose hand in that space
  eL, eR (x, y, z)            direction the elbow points, model space
  fL, fR (x, z, lift, yaw, roll)   sole position; roll > 0 rises on the ball of the foot, < 0 on the heel
  kL, kR                      knee yaw offset, + outwards
  gL, gR (curl 0..1, thumb 0..1, spread, index)   fingers; index < 0 means same as curl
  jaw, lids, brow, eyes (pitch, yaw)
"""
import numpy as np
import rig
from xform import *

ix = rig.INDEX
SPINE = (('Spine', .30), ('Chest', .36), ('UpperChest', .34)); NECK = (('Neck', .34), ('NeckUpper', .26), ('Head', .40))


class Ref:
    """proportions the clips are authored on"""
    def __init__(self, off):
        self.off = off; self.hip = off[1, 1]; f = lambda n: off[ix[n]]
        self.thigh, self.shin = np.linalg.norm(f('LeftLowerLeg')), np.linalg.norm(f('LeftFoot')); self.uarm, self.farm = np.linalg.norm(f('LeftLowerArm')), np.linalg.norm(f('LeftHand'))
        t = f('LeftToes'); self.ankle = self.hip + f('LeftUpperLeg')[1] - self.thigh - self.shin; self.ball = t[2]; self.ball_y = self.ankle + t[1]; self.heel = -0.055; self.hipx = f('LeftUpperLeg')[0]


def S1(v): return float(np.ravel(v)[0])


def eul(v): return m2q(euler(v[0], v[1], v[2]))


def qeul(p, y, r):
    """vectorised euler (Ry Rx Rz) to quaternion"""
    return qmul(qmul(aa((0, 1, 0), y), aa((1, 0, 0), p)), aa((0, 0, 1), r))


def limb(S, T, a, b, pole, X, H):
    """two-bone solve: root S, target T, lengths a, b, bend towards pole. X rest direction, H rest hinge. Returns world rotations and mid joint."""
    d = T - S; L = np.linalg.norm(d); m = (a + b) * 0.9992; n = norm(d)
    if L > m: d = n * m; L = m
    lo = abs(a - b) * 1.02
    if L < lo: L = lo
    ca = (a * a + L * L - b * b) / (2 * a * L); h = a * np.sqrt(max(0, 1 - ca * ca)); p = pole - n * np.dot(pole, n); p = norm(p) if np.linalg.norm(p) > 1e-6 else norm(np.cross(n, (0.3, 0.1, 1)))
    E = S + n * a * ca + p * h; u, f = norm(E - S), norm(S + n * L - E); hinge = norm(np.cross(p, n))
    return frame_map(X, H, u, hinge), frame_map(X, H, f, hinge), E


# rest direction of each finger, thumb axes
def finger_quats(off, side, curl, thumb, spread, index=-1.0):
    out = {}; sg = 1.0 if side == 'Left' else -1.0
    amt = dict(Index=(62, 78, 46), Middle=(70, 84, 50), Ring=(74, 86, 52), Little=(76, 84, 52)); bias = dict(Index=-0.05, Middle=0.0, Ring=0.04, Little=0.07); fan = dict(Index=1.0, Middle=0.15, Ring=-0.6, Little=-1.35)
    for f in ('Index', 'Middle', 'Ring', 'Little'):
        c = off[ix[f'{side}{f}Intermediate']].copy(); c[1] = 0; c = norm(c); ax = np.cross(c, (0, -1, 0)); k = curl + bias[f] * (1 - abs(2 * curl - 1)) if index < 0 or f != 'Index' else index
        for j, a in zip(rig.JOINTS3, amt[f]):
            q = aa(ax, a * k)
            if j == 'Proximal': q = qmul(aa((0, 1, 0), -sg * fan[f] * spread), q)
            out[ix[f'{side}{f}{j}']] = q
    d = norm(off[ix[f'{side}ThumbIntermediate']]); to = norm(np.array([0.25 * sg, -0.45, -0.85])); ax = norm(np.cross(d, to))
    out[ix[f'{side}ThumbProximal']] = qmul(aa((1, 0, 0), 38 * thumb), aa((0, 1, 0), sg * 16 * thumb)); out[ix[f'{side}ThumbIntermediate']] = aa(ax, 4 + 34 * thumb); out[ix[f'{side}ThumbDistal']] = aa(ax, 6 + 48 * thumb)
    return out


REST = dict(hips=(0, None, 0), hipr=(0, 0, 0), spine=(0, 0, 0), neck=(0, 0, 0), shL=(0, 0), shR=(0, 0), eL=(0.55, -0.35, -0.8), eR=(-0.55, -0.35, -0.8), kL=6.0, kR=6.0, gL=(0.30, 0.25, 3, -1), gR=(0.30, 0.25, 3, -1), jaw=0.0, lids=0.0, brow=0.0, eyes=(0, 0))


def solve(ref, p, space='model', spR=None):
    """pose dict -> local rotations (N, 4) and hips position"""
    off = ref.off; q = np.zeros((rig.N, 4)); q[:, 3] = 1; W = {0: q[0]}; Pw = {0: np.zeros(3)}; g = lambda k: p.get(k, REST.get(k))
    hips = np.array(g('hips'), float); q[1] = eul(g('hipr')); W[1] = q[1]; Pw[1] = hips

    def ext(b, loc):
        par = rig.PARENT[b]; q[b] = loc; W[b] = qmul(W[par], loc); Pw[b] = Pw[par] + qrot(W[par], off[b])
    s = np.array(g('spine'), float); n = np.array(g('neck'), float)
    for (b, k) in SPINE: ext(ix[b], eul(s * k))
    for (b, k) in NECK: ext(ix[b], eul(n * k))
    j = S1(g('jaw')); ext(ix['Jaw'], aa((1, 0, 0), j)); e = g('eyes'); l = S1(g('lids')); br = S1(g('brow'))
    for sd in rig.S:
        ext(ix[sd + 'Eye'], qeul(np.float64(e[0]), np.float64(e[1]), np.float64(0))); ext(ix[sd + 'UpperLid'], aa((1, 0, 0), l * 24 + 0.55 * e[0])); ext(ix[sd + 'LowerLid'], aa((1, 0, 0), -l * 7 + 0.25 * e[0])); ext(ix[sd + 'Brow'], aa((1, 0, 0), br))
    for sd, t, sg in (('Left', 'L', 1.0), ('Right', 'R', -1.0)):
        up, fw = g('sh' + t); ext(ix[sd + 'Shoulder'], qmul(aa((0, 1, 0), -sg * fw), aa((0, 0, 1), sg * up))); ub, lb, hb = ix[sd + 'UpperArm'], ix[sd + 'LowerArm'], ix[sd + 'Hand']; par = rig.PARENT[ub]; S = Pw[par] + qrot(W[par], off[ub]); X = np.array([sg, 0, 0]); H = np.array([0, -sg, 0.0])
        sp = (spR if t == 'R' and spR else space); fr = {'model': 0, 'chest': ix['UpperChest'], 'head': ix['Head'], 'hips': 1}[sp]; T = Pw[fr] + qrot(W[fr], np.array(p['h' + t], float)); Oh = qmul(W[fr], eul(p['o' + t]))
        U, F, E = limb(S, T, ref.uarm, ref.farm, np.array(g('e' + t), float), X, H); Uq, Fq = m2q(U), m2q(F)
        q[ub] = qmul(qinv(W[par]), Uq); W[ub] = Uq; Pw[ub] = S; q[lb] = qmul(qinv(Uq), Fq); W[lb] = Fq; Pw[lb] = E; q[hb] = qmul(qinv(Fq), Oh); W[hb] = Oh; Pw[hb] = T
        for b, v in finger_quats(off, sd, *g('g' + t)).items(): q[b] = v
        # legs
        x, z, lift, yaw, roll = p['f' + t]; A, Fo, To = foot(ref, x, z, lift, yaw, roll); hb, kb, fb, tb = (ix[sd + k] for k in ('UpperLeg', 'LowerLeg', 'Foot', 'Toes')); S = Pw[1] + qrot(W[1], off[hb])
        ky = np.radians(yaw * 0.7 + sg * S1(g('k' + t))); hy = W[1]; pole = np.array([np.sin(ky), 0.25, np.cos(ky)]); pole = 0.75 * norm(pole) + 0.25 * qrot(hy, np.array([sg * 0.1, 0, 1.0]))
        U, F, E = limb(S, A, ref.thigh, ref.shin, pole, np.array([0, -1.0, 0]), np.array([1.0, 0, 0])); Uq, Fq = m2q(U), m2q(F); q[hb] = qmul(qinv(W[1]), Uq); q[kb] = qmul(qinv(Uq), Fq); q[fb] = qmul(qinv(Fq), Fo); q[tb] = To
    rig.solve_twists(q); q *= np.where(q[:, 3:] < 0, -1, 1); return q, hips


def foot(ref, x, z, lift, yaw, roll):
    """ankle position, foot rotation, local toe rotation for a sole target"""
    Y = aa((0, 1, 0), yaw); a = np.array([0, ref.ankle, 0.0])
    if roll > 0:
        piv = np.array([0, ref.ball_y * 0.4, ref.ball]); R = aa((1, 0, 0), roll); toe = -min(roll, 38 + 0.25 * max(0, roll - 38))
    else:
        piv = np.array([0, 0, ref.heel]); R = aa((1, 0, 0), roll); toe = 0
    A = piv + qrot(R, a - piv); return np.array([x, lift, z]) + qrot(Y, A), qmul(Y, R), aa((1, 0, 0), toe)


# ---------------------------------------------------------------- keys

def ease(u, k):
    if k == 'lin': return u
    if k == 'in': return u * u * (1.6 - 0.6 * u)
    if k == 'out': v = 1 - u; return 1 - v * v * (1.6 - 0.6 * v)
    if k == 'hit': return 1 - (1 - u) ** 3
    if k == 'fall': return u * u
    return u * u * (3 - 2 * u)


class Clip:
    """keys: channel -> [(time, value[, ease into this key])]. Ease None gives a smooth curve through the keys (Catmull-Rom with clamped ends)."""
    def __init__(self, name, dur, loop=False, space='model', base=None, spR=None):
        self.name, self.dur, self.loop, self.space, self.spR = name, dur, loop, space, spR; self.ch = {}; self.layers = []; self.base = dict(base or {}); self.events = []; self.travel = None; self.yaw = None

    def k(self, name, *keys):
        self.ch[name] = [(k[0], np.atleast_1d(np.array(k[1], float)), k[2] if len(k) > 2 else None) for k in keys]; return self

    def add(self, name, fn): self.layers.append((name, fn)); return self

    def value(self, name, t):
        ks = self.ch.get(name)
        if ks is None: return np.atleast_1d(np.array(self.base.get(name, REST.get(name)), float))
        if t <= ks[0][0]: return ks[0][1]
        if t >= ks[-1][0]: return ks[-1][1]
        i = next(j for j in range(len(ks) - 1) if ks[j + 1][0] >= t); t0, a, _ = ks[i]; t1, b, e = ks[i + 1]; u = (t - t0) / (t1 - t0)
        if e is not None: return a + (b - a) * ease(u, e)
        def slope(j):
            if j == 0 or j == len(ks) - 1:
                if not self.loop: return np.zeros_like(ks[j][1])
                a_, b_ = ks[-2], ks[1]; return (b_[1] - a_[1]) / ((b_[0] - ks[0][0]) + (ks[-1][0] - a_[0]))
            p_, n_ = ks[j - 1], ks[j + 1]; m = (n_[1] - p_[1]) / (n_[0] - p_[0]); d0, d1 = (ks[j][1] - p_[1]) / (ks[j][0] - p_[0]), (n_[1] - ks[j][1]) / (n_[0] - ks[j][0])
            return np.where(d0 * d1 <= 0, 0, np.sign(m) * np.minimum(np.abs(m), 3 * np.minimum(np.abs(d0), np.abs(d1))))
        h = t1 - t0; m0, m1 = slope(i) * h, slope(i + 1) * h; u2, u3 = u * u, u * u * u
        return (2 * u3 - 3 * u2 + 1) * a + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * b + (u3 - u2) * m1

    def pose(self, t):
        p = {}
        for n in set(self.ch) | set(self.base) | {l[0] for l in self.layers}:
            v = self.value(n, t); p[n] = v
        for n, fn in self.layers: p[n] = p[n] + np.atleast_1d(fn(t))
        return p

    def bake(self, ref, fps=30):
        n = int(round(self.dur * fps)) + 1; q = np.empty((n, rig.N, 4)); h = np.empty((n, 3))
        for i in range(n):
            q[i], h[i] = solve(ref, self.pose(i / fps), self.space, self.spR)
        if self.loop: q[-1], h[-1] = q[0], h[0]
        return q, h


def wave(dur, amps, seed=0, cycles=(1, 2, 3)):
    """seamless slow drift: a few sines with whole cycles over the loop"""
    r = np.random.RandomState(seed); ph = r.uniform(0, 2 * np.pi, (len(cycles), len(amps))); w = np.array([1 / c ** 0.8 for c in cycles]); w = w / w.sum(); amps = np.array(amps, float)
    return lambda t: (np.sin(2 * np.pi * np.array(cycles)[:, None] * t / dur + ph) * w[:, None]).sum(0) * amps


def breath(dur, n, amp):
    """n whole breaths; a quicker rise than fall"""
    amp = np.array(amp, float)
    return lambda t: amp * (0.5 - 0.5 * np.cos(2 * np.pi * ((t * n / dur) % 1) ** 0.82))
