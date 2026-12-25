"""The one skeleton every character, outfit and clip shares.

Rest pose: T-pose, palms down, all local rotations identity, so a bone's local axes are the model axes (file frame: +X left, +Y up, +Z forward; the
engine mirrors X). Only the joint offsets differ between characters. The mesh is bound in a relaxed A-pose; the inverse bind matrices hold the
rotation between the two, so clips are plain absolute local rotations and play on everyone.

Bone names follow Unity's HumanBodyBones, which lets the Humanoid importer map them without a table. Extra helpers:
  *UpperArmTwist, *UpperLegTwist   undo the twist of their parent near the shoulder and hip
  *LowerArmTwist1/2                take 45 % and 88 % of the hand's twist along the forearm
  NeckUpper, Jaw, *Eye, *UpperLid, *LowerLid, *Brow
"""
import numpy as np
from xform import *

S = ('Left', 'Right')
FINGERS = ('Thumb', 'Index', 'Middle', 'Ring', 'Little')
JOINTS3 = ('Proximal', 'Intermediate', 'Distal')


def _bones():
    b = [('Root', None), ('Hips', 'Root'), ('Spine', 'Hips'), ('Chest', 'Spine'), ('UpperChest', 'Chest'), ('Neck', 'UpperChest'), ('NeckUpper', 'Neck'), ('Head', 'NeckUpper'), ('Jaw', 'Head')]
    for s in S:
        b += [(s + 'Eye', 'Head'), (s + 'UpperLid', 'Head'), (s + 'LowerLid', 'Head'), (s + 'Brow', 'Head')]
    for s in S:
        b += [(s + 'Shoulder', 'UpperChest'), (s + 'UpperArm', s + 'Shoulder'), (s + 'UpperArmTwist', s + 'UpperArm'), (s + 'LowerArm', s + 'UpperArm'), (s + 'LowerArmTwist1', s + 'LowerArm'),
              (s + 'LowerArmTwist2', s + 'LowerArm'), (s + 'Hand', s + 'LowerArm')]
        for f in FINGERS:
            p = s + 'Hand'
            for j in JOINTS3:
                b.append((s + f + j, p)); p = s + f + j
    for s in S:
        b += [(s + 'UpperLeg', 'Hips'), (s + 'UpperLegTwist', s + 'UpperLeg'), (s + 'LowerLeg', s + 'UpperLeg'), (s + 'Foot', s + 'LowerLeg'), (s + 'Toes', s + 'Foot')]
    return b


BONES = _bones()
NAMES = [n for n, _ in BONES]
INDEX = {n: i for i, n in enumerate(NAMES)}
PARENT = np.array([-1 if p is None else INDEX[p] for _, p in BONES])
N = len(NAMES)
TWIST1, TWIST2, TW1_AT, TW2_AT = 0.45, 0.88, 0.42, 0.86
# (helper, driver bone, axis in local space, factor, 'self' = undo the parent's own twist, 'child' = follow the driver's twist)
TWISTS = [(s + 'UpperArmTwist', s + 'UpperArm', (1, 0, 0), -1.0) for s in S] + [(s + 'UpperLegTwist', s + 'UpperLeg', (0, 1, 0), -1.0) for s in S] + \
         [(s + 'LowerArmTwist1', s + 'Hand', (1, 0, 0), TWIST1) for s in S] + [(s + 'LowerArmTwist2', s + 'Hand', (1, 0, 0), TWIST2) for s in S]
MIRROR = np.array([INDEX[n.replace('Left', '#').replace('Right', 'Left').replace('#', 'Right')] for n in NAMES])


def joints_from_base(base, v):
    """joint positions (metres) from the MakeHuman helper cubes of a morphed base mesh"""
    J = lambda n, e='head': base.joint(v, f'{n}____{e}') / 10
    p = {}
    hipL, hipR = J('upperleg01.L'), J('upperleg01.R')
    p['Hips'] = np.array([0, (hipL[1] + hipR[1]) / 2 + 0.018, (hipL[2] + hipR[2]) / 2 - 0.004])
    p['Spine'], p['Chest'], p['UpperChest'] = J('spine04'), J('spine02'), J('spine01')
    p['Neck'], p['NeckUpper'], p['Head'], p['Jaw'] = J('neck01'), J('neck02', 'tail'), J('head'), J('jaw')
    for s, t in (('Left', 'L'), ('Right', 'R')):
        e = J('eye.' + t)
        for n in ('Eye', 'UpperLid', 'LowerLid'):
            p[s + n] = e
        p[s + 'Brow'] = J('oculi01.' + t)
        p[s + 'Shoulder'], p[s + 'UpperArm'], p[s + 'LowerArm'], p[s + 'Hand'] = J('clavicle.' + t), J('upperarm01.' + t), J('lowerarm01.' + t), J('wrist.' + t)
        p[s + 'UpperArmTwist'] = p[s + 'UpperArm']
        a, b = p[s + 'LowerArm'], p[s + 'Hand']
        p[s + 'LowerArmTwist1'], p[s + 'LowerArmTwist2'] = a + (b - a) * TW1_AT, a + (b - a) * TW2_AT
        for i, f in enumerate(FINGERS):
            for k, j in enumerate(JOINTS3):
                p[s + f + j] = J(f'finger{i + 1}-{k + 1}.{t}')
        p[s + 'UpperLeg'], p[s + 'LowerLeg'], p[s + 'Foot'] = J('upperleg01.' + t), J('lowerleg01.' + t), J('foot.' + t)
        p[s + 'UpperLegTwist'] = p[s + 'UpperLeg']
        p[s + 'Toes'] = np.mean([J(f'toe{k}-1.{t}') for k in range(1, 6)], 0) + [0, 0.012, -0.004]
    p['Root'] = np.zeros(3)
    return np.array([p[n] for n in NAMES])


def bind_frames(P):
    """R[b]: rotation from the canonical T-pose axes to the pose the joints P describe"""
    R = np.tile(np.eye(3), (N, 1, 1)); ix = INDEX
    for s, sg in (('Left', 1.0), ('Right', -1.0)):
        X = np.array([sg, 0, 0]); hinge = np.array([0, -sg, 0.0])
        u, f = norm(P[ix[s + 'LowerArm']] - P[ix[s + 'UpperArm']]), norm(P[ix[s + 'Hand']] - P[ix[s + 'LowerArm']])
        h = np.cross(u, f)
        if np.linalg.norm(h) < 0.05:
            h = between(X, u) @ hinge
        R[ix[s + 'UpperArm']] = frame_map(X, hinge, u, h); R[ix[s + 'LowerArm']] = frame_map(X, hinge, f, h)
        w = P[ix[s + 'Hand']]; idx, mid, lit = (P[ix[s + k + 'Proximal']] - w for k in ('Index', 'Middle', 'Little'))
        back = norm(np.cross(idx, lit)) * sg
        Rh = frame_map(X, (0, 1, 0), mid, back); R[ix[s + 'Hand']] = Rh
        for fi in FINGERS:
            for k, j in enumerate(JOINTS3):
                b = ix[s + fi + j]
                if fi == 'Thumb':
                    R[b] = Rh; continue
                if k < 2:
                    d = norm(P[ix[s + fi + JOINTS3[k + 1]]] - P[b])
                if k == 0:
                    c = Rh.T @ d; c[1] = 0; c = norm(c)
                R[b] = frame_map(c, np.cross(c, (0, -1, 0)), d, np.cross(d, -back))
        for a, c in (('UpperLeg', 'LowerLeg'), ('LowerLeg', 'Foot')):
            d = norm(P[ix[s + c]] - P[ix[s + a]]); R[ix[s + a]] = frame_map((0, -1, 0), (1, 0, 0), d, (1, 0, 0))
    q = m2q(R)
    for h, drv, ax, k in TWISTS:
        d, p = ix[drv], PARENT[ix[h]]
        if drv == NAMES[p]:                       # undo the parent's own twist
            loc = qmul(qinv(q[PARENT[d]]), q[d]); _, t = twist(loc, ax)
        else:                                      # follow the hand
            loc = qmul(qinv(q[p]), q[d]); _, t = twist(loc, ax)
        q[ix[h]] = qmul(q[p], aa(ax, t * k))
    return q2m(q)


def offsets(P, R):
    """joint offsets in the parent's canonical axes: the T-pose node translations"""
    o = P.copy()
    for b in range(1, N):
        p = PARENT[b]; o[b] = R[p].T @ (P[b] - P[p])
    return o


def solve_twists(q):
    """fill the twist helpers of local rotations q[..., N, 4] in place from their drivers"""
    for h, drv, ax, k in TWISTS:
        _, t = twist(q[..., INDEX[drv], :], ax); q[..., INDEX[h], :] = aa(ax, t * k)
    return q


def fk(off, q, root_pos=None, hips_pos=None):
    """local rotations q[F, N, 4] -> world rotations and positions. hips_pos replaces the hips offset."""
    q = np.asarray(q, float); single = q.ndim == 2; q = q[None] if single else q; F = len(q)
    W, Pw = np.empty_like(q), np.empty((F, N, 3))
    W[:, 0] = q[:, 0]; Pw[:, 0] = 0 if root_pos is None else root_pos
    for b in range(1, N):
        p = PARENT[b]; o = np.broadcast_to(off[b], (F, 3)) if b != 1 or hips_pos is None else np.broadcast_to(hips_pos, (F, 3))
        W[:, b] = qmul(W[:, p], q[:, b]); Pw[:, b] = Pw[:, p] + qrot(W[:, p], o)
    return (W[0], Pw[0]) if single else (W, Pw)


def bind_inverse(P, R):
    m = np.tile(np.eye(4), (N, 1, 1)); m[:, :3, :3] = R.transpose(0, 2, 1); m[:, :3, 3] = -np.einsum('nij,nj->ni', m[:, :3, :3], P); return m


def skin_matrices(W, Pw, inv):
    m = np.tile(np.eye(4), (*W.shape[:-1], 1, 1)); m[..., :3, :3] = q2m(W); m[..., :3, 3] = Pw; return m @ inv


def lbs(v, idx, w, M, n=None):
    """linear blend skinning, 4 influences"""
    A = (M[idx] * w[:, :, None, None]).sum(1)
    out = np.einsum('nij,nj->ni', A[:, :3, :3], v) + A[:, :3, 3]
    if n is None:
        return out
    return out, norm(np.einsum('nij,nj->ni', A[:, :3, :3], n))


# ---------------------------------------------------------------- weights

def _along(v, a, b):
    d = b - a; return ((v - a) @ d) / (d @ d)


def weights_from_base(base, v, P):
    """MakeHuman's 163-bone default weights folded onto this skeleton. v and P in metres, in the MakeHuman rest pose. Dense (verts, N)."""
    src = {x['name']: i for i, x in enumerate(base.bones)}; W = np.zeros((len(v), N))
    g = lambda *n: sum(base.weights[:, src[k]].astype(np.float64) for k in n)

    def add(bone, w):
        W[:, INDEX[bone]] += w
    add('Hips', g('root', 'pelvis.L', 'pelvis.R') + 0.65 * g('spine05')); add('Spine', 0.35 * g('spine05') + g('spine04') + 0.45 * g('spine03'))
    add('Chest', 0.55 * g('spine03') + g('spine02')); add('UpperChest', g('spine01') + 0.6 * g('breast.L', 'breast.R')); add('Chest', 0.4 * g('breast.L', 'breast.R'))
    add('Neck', g('neck01') + 0.5 * g('neck02')); add('NeckUpper', 0.5 * g('neck02') + g('neck03'))
    face = ['head', 'special01', 'special03', 'special04', 'oris02', 'oris04.L', 'oris04.R', 'oris06', 'oris03.L', 'oris03.R', 'oris05', 'levator06.L', 'levator06.R', 'special06.L', 'special06.R', 'special05.L', 'special05.R',
            'temporalis01.L', 'temporalis01.R', 'temporalis02.L', 'temporalis02.R', 'levator02.L', 'levator02.R', 'levator03.L', 'levator03.R', 'levator04.L', 'levator04.R', 'risorius02.L', 'risorius02.R', 'oculi02.L', 'oculi02.R']
    add('Head', g(*face)); add('Jaw', g('jaw', 'oris01', 'oris07.L', 'oris07.R', 'oris06.L', 'oris06.R', *[f'tongue0{k}' for k in range(5)], *[f'tongue0{k}.{s}' for k in (5, 6, 7) for s in 'LR']))
    cor = g('levator05.L', 'levator05.R'); add('Head', 0.55 * cor); add('Jaw', 0.45 * cor)
    ris = g('risorius03.L', 'risorius03.R'); add('Head', 0.72 * ris); add('Jaw', 0.28 * ris)
    for s, t in (('Left', 'L'), ('Right', 'R')):
        add(s + 'Eye', g('eye.' + t)); add(s + 'UpperLid', g('orbicularis03.' + t)); add(s + 'LowerLid', g('orbicularis04.' + t)); add(s + 'Brow', g('oculi01.' + t))
        add(s + 'Shoulder', g('clavicle.' + t) + 0.6 * g('shoulder01.' + t)); sh = 0.4 * g('shoulder01.' + t)
        a, b, c = P[INDEX[s + 'UpperArm']], P[INDEX[s + 'LowerArm']], P[INDEX[s + 'Hand']]
        ua = g('upperarm01.' + t, 'upperarm02.' + t); k = 1 - smooth(0.05, 0.85, _along(v, a, b)); add(s + 'UpperArmTwist', ua * k + sh); add(s + 'UpperArm', ua * (1 - k))
        la = g('lowerarm01.' + t, 'lowerarm02.' + t); x = _along(v, b, c).clip(0, 1)
        k2 = smooth(TW1_AT, TW2_AT, x); k1 = smooth(0.12, TW1_AT, x) * (1 - k2); add(s + 'LowerArmTwist2', la * k2); add(s + 'LowerArmTwist1', la * k1); add(s + 'LowerArm', la * (1 - k1 - k2))
        add(s + 'Hand', g('wrist.' + t, *[f'metacarpal{i}.{t}' for i in range(1, 5)]))
        for i, f in enumerate(FINGERS):
            for j, n in enumerate(JOINTS3):
                add(s + f + n, g(f'finger{i + 1}-{j + 1}.{t}'))
        h, kn = P[INDEX[s + 'UpperLeg']], P[INDEX[s + 'LowerLeg']]
        ul = g('upperleg01.' + t, 'upperleg02.' + t); k = 1 - smooth(0.0, 0.75, _along(v, h, kn)); add(s + 'UpperLegTwist', ul * k); add(s + 'UpperLeg', ul * (1 - k))
        add(s + 'LowerLeg', g('lowerleg01.' + t, 'lowerleg02.' + t)); add(s + 'Foot', g('foot.' + t))
        add(s + 'Toes', g(*[f'toe{i}-{j}.{t}' for i in range(1, 6) for j in range(1, 4) if f'toe{i}-{j}.{t}' in src]))
    t = W.sum(1, keepdims=True); W[t[:, 0] < 1e-6, INDEX['Hips']] = 1
    return W / W.sum(1, keepdims=True)


def top4(W):
    """dense weights -> (indices, weights) with four influences, normalised"""
    i = np.argsort(-W, 1, kind='stable')[:, :4]; w = np.take_along_axis(W, i, 1); w[w < 0.004] = 0
    w /= w.sum(1, keepdims=True); i = np.where(w > 0, i, 0); return i, w
