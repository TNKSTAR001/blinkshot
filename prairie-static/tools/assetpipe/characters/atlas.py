"""The skin atlas: which faces of the base mesh are kept and where they lie in the 2K skin texture. Same for every character.

  head (face, scalp, ears)  u 0..1     v .36..1    enlarged towards the face, about 45 px/cm at 2048
  neck and collar           u 0..0.62  v .19..0.36 cylindrical, seam at the back
  forearm (both share it)   u 0..0.45  v 0..0.19   u along the arm from wrist to elbow
  hand (both share it)      u .62..1   v 0..0.36
  mouth lining, eye sockets u .45..0.62 v 0..0.19
"""
import numpy as np


def _islands(uv, fu):
    p = np.arange(len(uv))

    def find(a):
        while p[a] != a: p[a] = p[p[a]]; a = p[a]
        return a
    for q in fu:
        r = find(q[0])
        for k in q[1:]:
            s = find(k)
            if s != r: p[s] = r
    return np.array([find(q[0]) for q in fu])


GAP = 0.004


class Atlas:
    def __init__(self, base):
        f, fu, uv, v = base.faces, base.face_uvs, base.uvs, base.verts; lab = _islands(uv, fu); cen = v[f].mean(1); names, cnt = np.unique(lab, return_counts=True)
        info = {l: cen[lab == l].mean(0) for l in names}; size = dict(zip(names, cnt)); head = next(l for l in names if size[l] > 2000 and info[l][1] > 6.5); body = max(names, key=lambda l: size[l])
        hands = [l for l in names if abs(info[l][0]) > 3.5]; mouth = next(l for l in names if l not in (head, body) and abs(info[l][0]) < .1 and info[l][1] > 6); sock = [l for l in names if l not in (head, body, mouth) and info[l][1] > 7]
        self.f, self.fuv, self.uv, self.grp, self.src = [], [], [], [], []; self.old = []

        def put(sel, new, name):
            """sel: face indices, new: (n, 4, 2) uv per corner; identical (vertex, uv) pairs are merged"""
            at = len(self.uv); q = np.round(new.reshape(-1, 2) * 65536).astype(np.int64); key = f[sel].ravel().astype(np.int64) * (1 << 34) + q[:, 0] * (1 << 17) + q[:, 1]; u, first, inv = np.unique(key, return_index=True, return_inverse=True)
            base_n = sum(len(x) for x in self.uv); self.uv.append(new.reshape(-1, 2)[first]); self.old.append(uv[fu[sel]].reshape(-1, 2)[first]); self.f.append(f[sel]); self.fuv.append(inv.reshape(-1, 4) + base_n); self.grp += [name] * len(sel); self.src.append(sel)

        def fit(P, r): lo, hi = P.reshape(-1, 2).min(0), P.reshape(-1, 2).max(0); r = np.array(r, float); return (P - lo) / (hi - lo) * (r[1] - r[0] - 2 * GAP) + r[0] + GAP
        # head: turn the sheet upright and stretch it around the face
        s = np.where(lab == head)[0]; P = uv[fu[s]]; a = (P[..., 1] - 0.4844) / 0.334; b = (P[..., 0] - .641) / .353; g = 1.8 * a / (1 + .8 * np.abs(a)); x = np.linspace(-.02, 1.02, 400); rho = 1 + 1.7 * np.exp(-((x - .66) / .19) ** 2); H = np.cumsum(rho); H = (H - H[0]) / (H[-1] - H[0]); put(s, fit(np.stack([g, -np.interp(b, x, H)], -1), ((0, .36), (1, 1))), 'head')
        # neck: cylinder about a leaning axis, opening out over the shoulders
        s = np.where((lab == body) & (cen[:, 1] > 4.75) & (np.abs(cen[:, 0]) < 1.55))[0]; p = v[f[s]]; ax = np.array([0, 0, .12]) + np.maximum(p[..., 1:2] - 5.8, 0) * np.array([0, 0, .25]); d = p - ax; ang = np.arctan2(d[..., 0], d[..., 2]); cc = ang.mean(1, keepdims=True); ang = np.where((cen[s, 2] < 0)[:, None] & (ang * np.sign(cen[s, 0])[:, None] < -1.5), ang + 2 * np.pi * np.sign(cen[s, 0])[:, None], ang)
        r = np.hypot(d[..., 0], d[..., 2]); h = p[..., 1] - 1.15 * np.maximum(r - .62, 0); put(s, fit(np.stack([ang, h], -1), ((0, .19), (.62, .36))), 'neck')
        # hands: one sheet for both
        ref = None
        for l in hands:
            s = np.where(lab == l)[0]; P = uv[fu[s]].copy(); left = info[l][0] > 0
            if not left: P[..., 0] *= -1
            put(s, fit(P, ((.62, 0), (1, .36))), 'hand_l' if left else 'hand_r')
        # forearms: cylinder along the arm, seam under the ulna
        for sg, t in ((1, 'l'), (-1, 'r')):
            T = 'L' if sg > 0 else 'R'; A, B = base.joint(v, f'wrist.{T}____head'), base.joint(v, f'lowerarm01.{T}____head'); m = np.array([-1.0, 1, 1]) if sg < 0 else np.ones(3); w = (cen - A) @ (B - A) / ((B - A) @ (B - A)); s = np.where((lab == body) & (cen[:, 0] * sg > 2.4) & (w < 1.32) & (w > -.2))[0]; p = v[f[s]] * m; A2, B2 = A * m, B * m; e = (B2 - A2) / np.linalg.norm(B2 - A2); up = np.array([0, 0, -1.0]) + e * e[2]; up /= np.linalg.norm(up); sd = np.cross(e, up)
            d = p - A2; L = d @ e; an = np.arctan2(d @ sd, d @ up); c = np.arctan2((cen[s] * m - A2) @ sd, (cen[s] * m - A2) @ up)[:, None]; an = np.where(an - c > np.pi, an - 2 * np.pi, np.where(an - c < -np.pi, an + 2 * np.pi, an)); put(s, fit(np.stack([L, an], -1), ((0, 0), (.45, .19))), 'arm_' + t)
        s = np.where(lab == mouth)[0]; put(s, fit(uv[fu[s]], ((.45, 0), (.62, .10))), 'mouth')
        for i, l in enumerate(sorted(sock)): s = np.where(lab == l)[0]; put(s, fit(uv[fu[s]], ((.45 + .085 * i, .10), (.535 + .085 * i, .19))), 'socket')
        self.f, self.fuv, self.uv, self.old, self.src = (np.concatenate(x) for x in (self.f, self.fuv, self.uv, self.old, self.src)); self.grp = np.array(self.grp)

    def pick(self, *names): return np.isin(self.grp, names)
