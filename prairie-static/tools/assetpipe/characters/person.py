"""One person ready to be dressed: morphed body, joints, weights and the relaxed bind pose, in metres with the ground at y = 0 under the boot soles."""
import numpy as np
import body
import mhdata
import native
import quick
import rig
from xform import *

SOLE = 0.026          # every boot lifts the foot this much
NB = 13380            # body vertices of the base mesh
_shared = {}


def shared():
    if not _shared: _shared['base'], _shared['targets'] = mhdata.Base(), mhdata.Targets()
    return _shared['base'], _shared['targets']


def local_of(W):
    """world rotations -> local"""
    q = W.copy()
    for b in range(1, rig.N): q[b] = qmul(qinv(W[rig.PARENT[b]]), W[b])
    return q


def bind_pose(q_rest):
    """MakeHuman's rest pose with the arms lowered to 27 degrees off vertical and the elbows a little bent: between standing, driving and carrying"""
    q = q_rest.copy(); W, _ = rig.fk(np.zeros((rig.N, 3)), q); ix = rig.INDEX
    for s, sg in (('Left', 1.0), ('Right', -1.0)):
        a = np.radians(27); f = np.radians(5); d = np.array([sg * np.sin(a), -np.cos(a) * np.cos(f), np.cos(a) * np.sin(f)]); h = norm(np.cross(d, np.array([-sg * .25, 0, 1.0]))); X = np.array([sg, 0, 0]); hinge = np.array([0, -sg, 0.0])
        sh = q2m(W[ix[s + 'Shoulder']]); sh = rot((0, 0, 1), -sg * 3) @ sh; q[ix[s + 'Shoulder']] = m2q(q2m(qinv(W[ix['UpperChest']])) @ sh); U = frame_map(X, hinge, d, h); L = rot(h, 20) @ U; hand = rot(h, 24) @ U
        q[ix[s + 'UpperArm']] = m2q(sh.T @ U); q[ix[s + 'LowerArm']] = m2q(U.T @ L); q[ix[s + 'Hand']] = m2q(L.T @ hand)
    return rig.solve_twists(q)


class Person:
    def __init__(s, recipe):
        b, T = shared(); s.base = b; s.recipe = recipe; s.dm = body.shape(b, T, recipe['shape']); v = s.dm / 10; s.faces = b.faces
        P = rig.joints_from_base(b, s.dm); R = rig.bind_frames(P); s.off = rig.offsets(P, R); inv0 = rig.bind_inverse(P, R); s.W = rig.weights_from_base(b, v, P); s.i, s.w = rig.top4(s.W)
        q = np.zeros((rig.N, 4)); q[:, 3] = 1; Wq, Pw = rig.fk(s.off, q); s.off[1, 1] += SOLE - rig.lbs(v[:NB], s.i[:NB], s.w[:NB], rig.skin_matrices(Wq, Pw, inv0))[:, 1].min(); s.hip = s.off[1, 1]
        s.q_rest = local_of(m2q(R)); s.q_bind = bind_pose(s.q_rest); s._v, s._inv0 = v, inv0
        s.v = s.at(s.q_bind); W, Pw = rig.fk(s.off, s.q_bind); s.J = Pw; s.R = q2m(W); s.inv = rig.bind_inverse(Pw, s.R); s.n = quick.normals(s.v[:NB], quick.tris(s.faces)); s.v_rest = s.at(s.q_rest)

    def at(s, q, what=None):
        """the skin in another pose: what = (vertices in the bind pose, bone indices, weights), default the bare body"""
        W, Pw = rig.fk(s.off, q)
        if what is None: return rig.lbs(s._v, s.i, s.w, rig.skin_matrices(W, Pw, s._inv0))
        return rig.lbs(what[0], what[1], what[2], rig.skin_matrices(W, Pw, s.inv))

    def joint(s, name): return s.J[rig.INDEX[name]]

    def at_joint(s, name, q=None): return rig.fk(s.off, s.q_rest if q is None else q)[1][rig.INDEX[name]]

    def share(s, *names):
        """summed weight of some bones, name endings allowed: 'Arm*'"""
        k = [i for i, n in enumerate(rig.NAMES) if any(n == m or (m[-1] == '*' and m[:-1] in n) for m in names)]; return s.W[:NB, k].sum(1)
