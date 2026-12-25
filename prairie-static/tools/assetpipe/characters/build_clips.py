"""Bakes every clip on the reference body and writes the pack. Usage: build_clips.py <output folder>. Prints key counts, foot slip and decode error."""
import json
import os
import sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import body
import clipio
import clips
import gait
import mhdata
import posekit as pk
import rig
from xform import *

ix = rig.INDEX
REFERENCE = dict(male=1, age=34, muscle=.55, weight=.55)


def reference():
    """offsets of the body the clips are authored on, standing on y = 0"""
    b = mhdata.Base(); v = body.shape(b, mhdata.Targets(), REFERENCE); P = rig.joints_from_base(b, v); R = rig.bind_frames(P); off = rig.offsets(P, R); W = rig.weights_from_base(b, v / 10, P)[:13380]; i, w = rig.top4(W)
    q = np.zeros((rig.N, 4)); q[:, 3] = 1; Wq, Pw = rig.fk(off, q); off[1, 1] -= rig.lbs(v[:13380] / 10, i, w, rig.skin_matrices(Wq, Pw, rig.bind_inverse(P, R)))[:, 1].min(); return off


def runs(mask, loop, n):
    """boolean frames -> [[start, end], ...] seconds; a run that wraps a loop has end > duration"""
    m = list(mask[:n]); out = []; i = 0
    if loop and all(m): return [[0.0, round(n / 30, 3)]]
    if loop:
        while m[i]: i += 1                                    # start in a gap
        m = m[i:] + m[:i]
    k = 0
    while k < n:
        if m[k]:
            a = k
            while k < n and m[k]: k += 1
            s, e = a + i, k - 1 + i
            if s >= n: s -= n; e -= n
            out.append([round(s / 30, 3), round(e / 30, 3)])
        else: k += 1
    return sorted(out)


def contacts(off, q, hips_m, root, loop, floor):
    """feet on the ground: low and not moving over the ground"""
    f, _, _ = gait.feet_of(off, q, hips_m); F = len(q); out = {}
    for s in rig.S:
        A, ball, heel, toe = f[s]; ok = np.zeros(F, bool)
        for p in (ball, heel):
            w = p.copy() if root is None else np.array([ry(root[i, 3]) @ p[i] + root[i, :3] for i in range(F)]); v = np.gradient(w, 1 / 30, axis=0); fl = np.interp(np.arange(F), np.arange(F), floor(w)) if callable(floor) else floor; ok |= (w[:, 1] - fl < .022) & (np.linalg.norm(v, axis=1) < .22)
        out[s] = ok
    return out


def main(out):
    off = reference(); r = pk.Ref(off); H = r.hip; baked = []; quiet = '-q' in sys.argv

    def emit(name, q, hips, loop, root=None, con=None, speed=None, floor=0.0, **meta):
        n = len(q) - 1 if loop else len(q)
        if con is None: con = contacts(off, q, hips, root, loop, floor)
        m = dict(loop=bool(loop)); m.update(meta)
        if speed is not None: m['speed'] = [round(-float(speed[0]), 3) + 0.0, round(float(speed[1]), 3)]
        m['contacts'] = {'left': runs(con['Left'], loop, n), 'right': runs(con['Right'], loop, n)}; baked.append(dict(name=name, q=q, hips=hips / H, root=root, meta=m))

    def loco(src, **k):
        yaw = k.pop('sg', 0); q, h, tr, d = gait.captured(off, src, **k); dt = d / (len(q) - 1); q = gait.toe_bend(off, q, h); h = gait.settle(off, q, h); sp = np.array([0, tr[2] / d * k.get('stride', 1.0)])
        if yaw:
            q, h = gait.sideways(off, q, h, yaw); h = gait.settle(off, q, h); sp = np.array([yaw * sp[1], 0])
        q, c = gait.plant(off, q, h, sp, dt, h_on=.045 if k.get('reverse') else .028); q = gait.toe_bend(off, q, h); return q, h, c, sp * d / ((len(q) - 1) / 30)
    walk = dict(arm=.72, elbow=9, stride=1.08, bob=.9, back=7)
    q, h, c, sp = loco('walk', **walk); emit('walk', q, h, True, con=c, speed=sp, source='CMU'); wq, wh = q, h
    cy = pk.Clip('x', 1, base={}); ql, hl, cc, sc = loco('walk', arm=.3, stride=.86, bob=.8, rate=.94); emit('carry_probe_walk', clips.torso_carry(off, r, ql, hl, cy, 1 / 30), hl, True, con=cc, speed=sc, source='CMU legs, keyed upper body')
    q, h, c, sp = loco('run', arm=.85, stride=.76, rate=.93, bob=.8, lean=-2, back=4); emit('jog', q, h, True, con=c, speed=sp, source='CMU')
    q, h, c, sp = loco('run', arm=1.0, lean=2); emit('run', q, h, True, con=c, speed=sp, source='CMU')
    q, h, c, sp = loco('walk', arm=.55, elbow=12, stride=.74, rate=.95, reverse=True, lean=5, back=4); emit('walk_back', q, h, True, con=c, speed=sp, source='CMU, reversed')
    for sg, n in ((1, 'strafe_left'), (-1, 'strafe_right')):
        q, h, c, sp = loco('walk', sg=sg, **{**walk, 'arm': .55}); emit(n, q, h, True, con=c, speed=sp, source='CMU legs turned sideways')
    for sg, n in ((1, 'left'), (-1, 'right')):
        q, h, _, d = gait.captured(off, f'turn_{n}_90', arm=.9, elbow=6, close=False, sway=1.0); h = gait.settle(off, q, h); W, P = rig.fk(off, q, hips_pos=h); f = qrot(W[:, 1], np.array([0, 0, 1.0])); y = np.unwrap(np.arctan2(f[:, 0], f[:, 2])); y = np.degrees(y); F = len(q)
        s = np.clip((y - y[0]) / (y[-1] - y[0]), 0, 1); k = np.ones(9) / 9
        for _ in range(3): s = np.convolve(np.pad(s, 4, 'edge'), k, 'valid')
        s = np.maximum.accumulate((s - s[0]) / (s[-1] - s[0])); yaw = 90 * sg * s; root = np.zeros((F, 4)); root[:, 3] = yaw; inv = aa((0, 1, 0), -yaw); q[:, 1] = qmul(inv, q[:, 1]); piv = h.copy(); piv[:, 1] = 0; h = qrot(inv, h); q = rig.solve_twists(q); emit(f'turn_{n}', q, h, False, root=root, source='CMU', next='idle')

    A = {}
    def C(n, *a, **k): A[n] = pk.Clip(n, *a, **k); return A[n]
    clips.idles(r, C); clips.wind_hits(r, C); clips.cab(r, C); clips.tools(r, C)
    nxt = dict(stagger='idle', fall_down='down_idle', get_up='idle', enter_cab_left='drive_idle', place_probe='idle', pick_up_probe='carry_probe_idle', raise_camera='hold_camera', lower_camera='idle')
    upper = ('shield_face', 'hold_camera', 'raise_camera', 'lower_camera', 'radio_talk', 'idle_look_up'); hands = dict(drive_idle='wheel', carry_probe_idle='probe', carry_probe_walk='probe', hold_camera='camera', radio_talk='radio')
    for n, c in A.items():
        q, h = c.bake(r); F = len(q); root = None; frame = getattr(c, 'frame', None); fl = 0.0
        if 'root' in c.ch and np.abs(np.array([k[1] for k in c.ch['root']])).max() > 0:
            root = np.array([c.value('root', i / 30) for i in range(F)]); inv = aa((0, 1, 0), -root[:, 3]); h = qrot(inv, h - root[:, :3]); q[:, 1] = qmul(inv, q[:, 1]); q = rig.solve_twists(q)
        if frame == 'seat_left': fl = lambda w: np.where(w[:, 0] > .62, -.55, 0.0)
        m = {}
        if n in upper: m['upper'] = True
        if n in nxt: m['next'] = nxt[n]
        if n in hands: m['hands'] = hands[n]
        if frame: m['frame'] = frame
        if c.events: m['events'] = [[e, t] for e, t in c.events]
        emit(n, q, h, c.loop, root=root, floor=fl, source='keyed', **m)
        if n == 'enter_cab_left':
            te = np.array([0, .42, .78, 1.24, 1.50, 1.66, 2.0, 2.6]); ti = np.array([2.9, 2.34, 2.10, 1.62, 1.30, 1.12, .84, 0]); F2 = 79; t = np.interp(np.arange(F2) / 30, te, ti); k3 = np.array([1, 2, 3, 2, 1]) / 9; t = np.convolve(np.pad(t, 2, 'edge'), k3, 'valid'); t[0], t[-1] = 2.9, 0; x = np.clip(t * 30, 0, F - 1); i0 = np.minimum(x.astype(int), F - 2); u = x - i0
            q2 = slerp(q[i0], q[i0 + 1], np.repeat(u[:, None], rig.N, 1)); h2 = h[i0] * (1 - u)[:, None] + h[i0 + 1] * u[:, None]; r2 = root[i0] * (1 - u)[:, None] + root[i0 + 1] * u[:, None]
            emit('exit_cab_left', q2, h2, False, root=r2, floor=fl, source='keyed', next='idle', frame=frame, events=[['hand_on_handle', .30], ['door_open', .38], ['door_open_done', .72], ['foot_down', 1.42], ['door_close', 2.02], ['door_shut', 2.26]])
    order = ['idle', 'idle_look_up', 'walk', 'jog', 'run', 'walk_back', 'strafe_left', 'strafe_right', 'turn_left', 'turn_right', 'crouch_idle', 'brace_wind', 'stagger', 'shield_face', 'fall_down', 'down_idle', 'get_up', 'drive_idle', 'passenger_idle', 'enter_cab_left', 'exit_cab_left', 'carry_probe_idle', 'carry_probe_walk', 'place_probe', 'pick_up_probe', 'raise_camera', 'hold_camera', 'lower_camera', 'radio_talk']
    baked.sort(key=lambda b: order.index(b['name'])); os.makedirs(out, exist_ok=True); jp, bp = os.path.join(out, 'people_clips.json'), os.path.join(out, 'people_tracks.bytes')
    notes = 'Written by tools/assetpipe/characters/build_clips.py; layout in clipio.py. speed = ground speed [right, forward] in m/s at normal playback for a 0.956 m hip height. contacts = seconds each foot stands still on the ground (an end past the duration wraps round). root = body motion to hand to the actor, metres and degrees.'
    meta, size = clipio.pack(baked, dict(notes=notes), jp, bp); back = clipio.unpack(jp, bp); tot = 0
    for b in baked:
        d = back[b['name']]; e = clipio.angle(clipio.to_engine_q(b['q']), d['q']); q2 = clipio.to_engine_q(d['q']); f0, W0, P0 = gait.feet_of(off, b['q'], b['hips'] * H); f1, W1, P1 = gait.feet_of(off, q2, clipio.to_engine_p(d['hips']) * H); slip = 0.0; m = d['meta']; sp = np.array([-m['speed'][0], 0, m['speed'][1]]) if 'speed' in m else np.zeros(3)
        if b['root'] is None:
            for s in rig.S:
                for a, z in m['contacts'][s.lower()]:
                    i = np.arange(int(round(a * 30)), int(round(z * 30)) + 1); t = i / 30; i = i % (len(q2) - 1) if m['loop'] else np.minimum(i, len(q2) - 1); x = .5 * (f1[s][1][i] + f1[s][2][i]) + sp * t[:, None]; slip = max(slip, np.ptp(x[:, [0, 2]], 0).max() if len(x) else 0)
        tot += 1
        if not quiet: print(f"{b['name']:18s} {m['duration']:5.2f}s {m['bytes']:6d} B  rot err {e.max():.2f} deg  joint err {np.linalg.norm(P0 - P1, axis=2).max() * 1000:4.1f} mm  slip {slip * 100:4.1f} cm  L{m['contacts']['left']} R{m['contacts']['right']}" + (f" speed {m['speed']}" if 'speed' in m else ''))
    print(tot, 'clips', size, 'bytes'); return off


if __name__ == '__main__':
    main(sys.argv[1])
