"""Locomotion clips: captured cycles cleaned up (feet locked to the ground, elbows and fingers relaxed) and side steps built from foot paths."""
import numpy as np
import mocap
import posekit as pk
import rig
from xform import *

ix = rig.INDEX


def relax_hands(q, off, curl=0.30, thumb=0.25, wobble=0.03):
    F = len(q)
    for s, ph in (('Left', 0.0), ('Right', np.pi)):
        for f in range(F):
            c = curl + wobble * np.sin(2 * np.pi * f / max(1, F - 1) + ph)
            for b, v in pk.finger_quats(off, s, c, thumb, 3, -1).items(): q[f, b] = v
    return q


def scale_rot(q, k):
    """rotation taken k times as far (k in 0..2)"""
    q = np.where(q[..., 3:] < 0, -q, q); a = np.arccos(np.clip(q[..., 3], -1, 1)); s = np.sin(a); n = np.where(s[..., None] > 1e-6, q[..., :3] / np.maximum(s[..., None], 1e-6), 0); k = np.asarray(k)
    return np.concatenate([n * np.sin(a * k)[..., None], np.cos(a * k)[..., None]], -1)


def mean_rot(q):
    q = np.where((q * q[:1]).sum(-1, keepdims=True) < 0, -q, q); return norm(q.mean(0))


def swing(q, bone, k):
    """scale a bone's motion about its mean over the clip"""
    b = ix[bone]; m = mean_rot(q[:, b]); q[:, b] = qmul(np.broadcast_to(m, q[:, b].shape), scale_rot(qmul(np.broadcast_to(qinv(m), q[:, b].shape), q[:, b]), k))


def feet_of(off, q, hips):
    """sole contact points per frame: ankle, ball, heel positions of both feet"""
    W, P = rig.fk(off, q, hips_pos=hips); out = {}
    for s in rig.S:
        f = ix[s + 'Foot']; t = P[:, ix[s + 'Toes']]; tr = pk.Ref(off); heel = P[:, f] + qrot(W[:, f], np.array([0, -tr.ankle, tr.heel])); ball = P[:, f] + qrot(W[:, f], np.array([0, -tr.ankle, tr.ball])); toe = t + qrot(W[:, ix[s + 'Toes']], np.array([0, -tr.ball_y, 0.07])); out[s] = (P[:, f], ball, heel, toe)
    return out, W, P


def plant(off, q, hips, speed, dt, h_on=0.028, lead=2, pen=True):
    """Lock feet: find ground contact, make the planted foot travel straight back at `speed` (m/s, vector x,z), blend in and out, solve the legs.
    Returns q, contacts {side: bool per frame}. Clips are cyclic: last frame equals the first."""
    r = pk.Ref(off); F = len(q) - 1; q = q.copy(); feet, W, P = feet_of(off, q, hips); sp = np.array([speed[0], 0, speed[1]]); con = {}
    for s in rig.S:
        A, ball, heel, toe = (x[:F] for x in feet[s]); low = np.minimum(ball[:, 1], heel[:, 1]); low = low - low.min(); v = (np.roll(ball, -1, 0) - np.roll(ball, 1, 0)) / (2 * dt); v2 = (np.roll(heel, -1, 0) - np.roll(heel, 1, 0)) / (2 * dt)
        rel = np.minimum(np.linalg.norm((v + sp)[:, [0, 2]], axis=1), np.linalg.norm((v2 + sp)[:, [0, 2]], axis=1)); lim = max(0.5, 0.45 * np.linalg.norm(sp)); c = (low < h_on) & (rel < lim)
        for _ in range(2): c = c | (np.roll(c, 1) & np.roll(c, -1))
        n, best = 0, (0, 0)
        for i in range(2 * F):                       # keep the longest run (wraps round)
            n = n + 1 if c[i % F] else 0
            if n > best[0] and n <= F: best = (n, i)
        c2 = np.zeros(F, bool); c2[[(best[1] - k) % F for k in range(best[0])]] = True; con[s] = c2
        # planted path: straight line through the run's mean position
        L = best[0]; start = best[1] - L + 1; idx = (np.arange(L) + start) % F; t = np.arange(L) * dt; ref = 0.5 * (ball + heel); base = (ref[idx] + sp * t[:, None]).mean(0); want = base - sp * t[:, None]; d = np.zeros((F, 3)); d[idx] = want - ref[idx]
        # smooth the correction into the swing phase
        w = np.zeros(F); w[idx] = 1; e0, e1 = d[idx[0]], d[idx[-1]]; S = F - L
        for k in range(1, S + 1):
            u = k / (S + 1); m = u * u * (3 - 2 * u); d[(idx[-1] + k) % F] = e1 * (1 - m) + e0 * m
        d[:, 1] = 0
        # height: keep the lowest point of a planted foot on the floor
        lowest = np.minimum.reduce([ball[:, 1], heel[:, 1], toe[:, 1] + 0.004]); g = np.zeros(F); g[idx] = -lowest[idx]
        for k in range(1, S + 1):
            u = k / (S + 1); m = u * u * (3 - 2 * u); g[(idx[-1] + k) % F] = g[idx[-1]] * (1 - m) + g[idx[0]] * m
        g = np.maximum(g, -lowest); d[:, 1] = _soft(g); A2 = A + d
        for f in range(F): _leg(off, r, q, f, s, W, P, A2[f])
        q[F] = q[0]
    return rig.solve_twists(q), con


def _soft(g):
    k = np.array([1, 2, 3, 2, 1.0]); k /= k.sum(); return sum(np.roll(g, i - 2) * k[i] for i in range(5))


def _leg(off, r, q, f, s, W, P, A):
    hb, kb, fb = (ix[s + n] for n in ('UpperLeg', 'LowerLeg', 'Foot')); S = P[f, hb]; knee = qrot(W[f, hb], np.array([0, 0, 1.0])) * 0.8 + qrot(W[f, kb], np.array([0, 0, 1.0])) * 0.4
    U, L, E = pk.limb(S, A, r.thigh, r.shin, knee, np.array([0, -1.0, 0]), np.array([1.0, 0, 0])); Uq, Lq = m2q(U), m2q(L); q[f, hb] = qmul(qinv(W[f, 1]), Uq); q[f, kb] = qmul(qinv(Uq), Lq); q[f, fb] = qmul(qinv(Lq), W[f, fb])


def toe_bend(off, q, hips):
    """toes flatten against the floor when the heel is up"""
    W, P = rig.fk(off, q, hips_pos=hips); r = pk.Ref(off)
    for s in rig.S:
        f, t = ix[s + 'Foot'], ix[s + 'Toes']; fw = qrot(W[:, f], np.array([0, 0, 1.0])); pitch = np.degrees(np.arcsin(np.clip(-fw[:, 1], -1, 1))); h = P[:, t][:, 1] - r.ball_y; k = 1 - smooth(0.01, 0.07, h); q[:, t] = aa((1, 0, 0), -np.clip(pitch, 0, 42) * k)
    return q


def cycle(q, hips, n=30):
    """close a loop exactly by spreading the end mismatch"""
    F = len(q) - 1; u = np.arange(F + 1) / F
    for b in range(rig.N):
        e = qmul(qinv(q[-1, b]), q[0, b]); q[:, b] = qmul(q[:, b], slerp(np.tile([0, 0, 0, 1.0], (F + 1, 1)), np.tile(e, (F + 1, 1)), u))
    hips = hips + (hips[0] - hips[-1]) * u[:, None]; q[-1], hips[-1] = q[0], hips[0]; return q, hips


def captured(off, name, src='ara', arm=0.8, elbow=0.0, stride=1.0, rate=1.0, bob=1.0, lean=0.0, reverse=False, curl=0.3, thumb=0.25, head=0.6, sway=1.0, back=0.0, close=True):
    H = off[1, 1]; c = mocap.from_ara(name) if src == 'ara' else mocap.from_ual(name); q = mocap.to_local(c['W'], c['have']); h = c['hips'].copy(); fps = c['fps'] * rate; tr = c['travel'].copy() * H
    if reverse: q, h, tr = q[::-1].copy(), h[::-1].copy(), -tr
    q, h, dur = mocap.resample(q, h, fps); h[:, 0] = (h[:, 0] - h[:, 0].mean()) * sway; h[:, 2] -= h[:, 2].mean(); h[:, 1] = h[:, 1].mean() + (h[:, 1] - h[:, 1].mean()) * bob; hips = h * H
    for s in rig.S:
        sg = 1 if s == 'Left' else -1; swing(q, s + 'UpperArm', arm); swing(q, s + 'LowerArm', 0.9); swing(q, s + 'Hand', 0.6)
        if elbow: q[:, ix[s + 'LowerArm']] = qmul(aa((0, -sg, 0), elbow), q[:, ix[s + 'LowerArm']])
        if back: q[:, ix[s + 'UpperArm']] = qmul(aa((1, 0, 0), back), q[:, ix[s + 'UpperArm']])
        if stride != 1: swing(q, s + 'UpperLeg', stride)
    swing(q, 'Head', head)
    if lean:
        for b, k in pk.SPINE: q[:, ix[b]] = qmul(q[:, ix[b]], aa((1, 0, 0), lean * k))
        q[:, ix['Head']] = qmul(q[:, ix['Head']], aa((1, 0, 0), -0.6 * lean))
    q = relax_hands(q, off, curl, thumb)
    if close: q, hips = cycle(q, hips)
    return rig.solve_twists(q), hips, tr, dur


def settle(off, q, hips):
    """lower or raise the whole clip so the lowest sole touches the floor"""
    f, _, _ = feet_of(off, q, hips); lo = min(min(a[1][:, 1].min(), a[2][:, 1].min()) for a in f.values()); hips = hips.copy(); hips[:, 1] -= lo; return hips


def stance_speed(off, q, hips, dt):
    """how fast the planted foot moves backwards: the ground speed the cycle was walked at"""
    f, _, _ = feet_of(off, q, hips); F = len(q) - 1; v = []
    for s in rig.S:
        b, h = f[s][1][:F], f[s][2][:F]; lo = np.minimum(b[:, 1], h[:, 1]); k = lo < np.percentile(lo, 35); m = np.where((b[:, 1] < h[:, 1])[:, None], b, h); d = (np.roll(m, -1, 0) - np.roll(m, 1, 0)) / (2 * dt); v.append(np.median(-d[k][:, [0, 2]], 0))
    return np.mean(v, 0)


def sideways(off, q, hips, sg, pelvis=42.0, foot=58.0, twist_back=38.0, drop=0.02):
    """Turn a forward walk into a side step: feet keep the captured timing on a path to the left (sg = 1) or right, the pelvis turns half way, the chest stays forward."""
    r = pk.Ref(off); W, P = rig.fk(off, q, hips_pos=hips); q = q.copy(); h = hips.copy(); R = aa((0, 1, 0), 90.0 * sg); mir = q.copy()
    mid = h.mean(0); d = h - mid; h = mid + qrot(R, d * [1, 1, 1]); h[:, 1] -= drop
    base = qmul(aa((0, 1, 0), pelvis * sg), scale_rot(q[:, 1], 0.8)); q[:, 1] = base; back = aa((0, 1, 0), -twist_back * sg)
    for b, k in pk.SPINE: q[:, ix[b]] = qmul(slerp(np.array([0, 0, 0, 1.0]), back, k), scale_rot(q[:, ix[b]], 0.7))
    for b, k in pk.NECK: q[:, ix[b]] = qmul(slerp(np.array([0, 0, 0, 1.0]), aa((0, 1, 0), -(pelvis - twist_back) * sg), k), scale_rot(q[:, ix[b]], 0.7))
    W2, P2 = rig.fk(off, q, hips_pos=h)
    for s in rig.S:
        k = ix[s + 'Foot']; A = mid * [1, 0, 1] + qrot(R, P[:, k] - mid * [1, 0, 1]); fr = qmul(aa((0, 1, 0), foot * sg), W[:, k])
        # pitch of the captured foot is about its own cross axis, which now points along the new heading: blend towards it
        for f in range(len(q)):
            hb, kb = ix[s + 'UpperLeg'], ix[s + 'LowerLeg']; S = P2[f, hb]; a = np.radians((pelvis * 0.55 + foot * 0.45) * sg); pole = np.array([np.sin(a), 0.1, np.cos(a)])
            U, L, E = pk.limb(S, A[f], r.thigh, r.shin, pole, np.array([0, -1.0, 0]), np.array([1.0, 0, 0])); Uq, Lq = m2q(U), m2q(L); q[f, hb] = qmul(qinv(W2[f, 1]), Uq); q[f, kb] = qmul(qinv(Uq), Lq); q[f, k] = qmul(qinv(Lq), fr[f])
    q[-1] = q[0]; h[-1] = h[0]; return rig.solve_twists(q), h
