"""Lace-up work boots lofted from two profile curves (instep and heel-to-sole) and a width curve, scaled to the wearer's foot. Centimetres for a 26.5 cm foot,
z from the back of the heel, y from the top of the sole."""
import numpy as np
from scipy.interpolate import CubicSpline, PchipInterpolator
from person import SOLE, NB
import rig
from xform import *

#        front z, y      back z, y     half width
RINGS = [(12.6, 15.8, 1.3, 15.8, 4.75), (12.2, 13.6, 1.0, 13.5, 4.55), (11.9, 11.6, .75, 11.2, 4.30), (12.3, 10.1, .45, 8.7, 4.10), (13.3, 9.15, 0, 5.7, 4.00), (14.5, 8.55, .1, 2.6, 3.95), (15.8, 8.05, 1.5, .1, 3.90), (17.1, 7.6, 7.0, 0, 4.10),
         (19.0, 6.95, 13.0, 0, 4.60), (21.2, 6.35, 18.0, 0, 5.10), (23.4, 5.9, 21.8, 0, 5.30), (25.4, 5.6, 24.7, 0, 5.15), (27.1, 5.15, 26.8, 0, 4.60), (28.4, 4.35, 28.3, .1, 3.75), (29.25, 3.3, 29.25, .4, 2.6), (29.6, 2.6, 29.6, .8, 1.5)]


def _mid(z): return -.75 * smooth(17, 30, z) + .25 * np.exp(-((z - 13) / 5) ** 2)                      # the last curves toward the big toe (negative = inner side)


def upper(nr=17, nc=20, bulge=1.0):
    """(nr, nc+1, 3) grid: ring by ring from the shaft top to the toe, starting at the back / bottom line, outer side first"""
    R = np.array(RINGS); t = np.arange(len(R)); u = np.linspace(0, len(R) - 1, nr); S = np.stack([PchipInterpolator(t, R[:, k])(u) for k in range(5)], 1); out = np.empty((nr, nc + 1, 3)); th = np.linspace(0, 2 * np.pi, nc + 1)
    for i, (fz, fy, bz, by, w) in enumerate(S):
        F, B = np.array([fy, fz]), np.array([by, bz]); c = (F + B) / 2; d = F - B; a = np.linalg.norm(d) / 2; d = d / (2 * a); flat = smooth(5.5, 8, u[i]) * (1 - .4 * smooth(13, 15, u[i])); ct, st = np.cos(th), np.sin(th)      # angle 0 = back / bottom
        pu = np.where(ct > 0, 1 - .55 * flat, 1 - .12 * flat); lat = np.sign(st) * np.abs(st) ** (np.where(ct > 0, 1 - .45 * flat, 1.06)) * w; lon = -np.sign(ct) * np.abs(ct) ** pu * a
        lat = lat * (1 - .14 * flat * np.clip(-ct, 0, 1) ** 2); q = c + lon[:, None] * d; out[i] = np.stack([lat + _mid(q[:, 1]), q[:, 0], q[:, 1]], 1)
    out[-1] = out[-1].mean(0) + (out[-1] - out[-1].mean(0)) * .12; return out


def outline(n=36, grow=0.0):
    """sole seen from above, starting at the heel, outer side first: (n, 2) x, z"""
    R = np.array(RINGS); z = np.r_[0.0, .6, 2.0, 5, 8.5, 12, 15.5, 19, 22, 25, 27.2, 28.8, 29.6]; w = np.r_[0.0, 2.1, 3.35, 3.85, 3.6, 3.65, 4.2, 4.85, 5.2, 4.95, 4.1, 2.6, 0.0]; zz = np.r_[z, z[-2:0:-1]]; ww = np.r_[w, -w[-2:0:-1]]; P = np.stack([ww + _mid(zz), zz], 1); Q = np.concatenate([P, P[:1]]); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(Q, axis=0), axis=1))]; cs = CubicSpline(L, Q, bc_type='periodic'); u = np.linspace(0, L[-1], n, endpoint=False); p, d = cs(u), cs(u, 1); nrm = norm(np.stack([-d[:, 1], d[:, 0]], 1)) * -1; c = p.mean(0); nrm *= np.sign(((p - c) * nrm).sum(1).mean()); return p + nrm * grow


def sole(n=36):
    """rings (y, grow) from the welt down; the last ring is closed by a flat bottom"""
    prof = [(1.0, -.95), (0.36, .12), (0.30, .55), (-.15, .62), (-.22, .38), (-1.6, .40), (-2.45, .30), (-2.6, .12)]; out = []
    for y, g in prof: p = outline(n, g); yy = y + (.0 if y > -.2 else 0) + .9 * smooth(23, 30, p[:, 1]) ** 1.5 * (1 if y < -.2 else .55); out.append(np.stack([p[:, 0], yy, p[:, 1]], 1))
    return np.array(out)


def laces(up, nc):
    """flat cords crossing over the instep; list of (m, 3) centre lines with a width axis"""
    R = np.array(RINGS); t = np.arange(len(R)); f = lambda u: np.array([_mid(PchipInterpolator(t, R[:, 0])(u)), PchipInterpolator(t, R[:, 1])(u), PchipInterpolator(t, R[:, 0])(u)]); L = []; us = np.linspace(1.1, 8.6, 7)
    for i in range(len(us) - 1):
        for sg in (1, -1):
            a, b = f(us[i]), f(us[i + 1]); w0, w1 = 1.55 + .05 * i, 1.6 + .05 * i; k = np.linspace(-1, 1, 5); m = a + (b - a) * (k[:, None] + 1) / 2; tang = norm(b - a); out = norm(np.cross([1.0, 0, 0], tang)); out = out * np.sign(out @ np.array([0, .6, 1.0])); x = sg * k * (w0 + (w1 - w0) * (k + 1) / 2); lift = .42 + (.18 if sg > 0 else .0) * (1 - k * k) - .85 * np.abs(k) ** 2.2 * .55
            p = m + out * lift[:, None]; p[:, 0] += x; L.append((p, out))
    return L


class Fit:
    """places the last on a person's foot (bind pose = rest pose for legs)"""
    def __init__(s, P, side):
        n = 'Left' if side > 0 else 'Right'; a, t = P.at_joint(n + 'Foot', P.q_bind), P.at_joint(n + 'Toes', P.q_bind); k = (P.W[:NB, rig.INDEX[n + 'Foot']] + P.W[:NB, rig.INDEX[n + 'Toes']]) > .6; v = P.v[:NB][k]; f = norm((t - a) * [1, 0, 1]); rt = np.array([f[2], 0, -f[0]]) * side; z = (v - a) @ f; s.len = z.max() - z.min(); s.scale = s.len / 26.5; x = (v - a) @ rt; mid = np.median(x[z > z.min() + .55 * s.len]); s.f, s.r = f, rt; s.o = a + f * (z.min() - .9 * s.scale) + rt * (mid * .45); s.o[1] = SOLE; s.side = side; s.wide = np.clip(((x.max() - x.min()) + .012) / (10.4 * s.scale), .92, 1.12)

    def __call__(s, p):
        p = np.asarray(p, float); return s.o + s.r * (p[..., :1] * s.scale * s.wide) + np.array([0, 1.0, 0]) * (p[..., 1:2] * np.where(p[..., 1:2] < 0, SOLE / 2.6, s.scale)) + s.f * (p[..., 2:3] * s.scale)


def build(P, nr=17, nc=20, ns=30, lace=True):
    """parts for both feet: dict name -> (verts, quads / tris, grid info). 'upper' rows run shaft top to toe."""
    out = []
    for side in (1, -1):
        fit = Fit(P, side); U = fit(upper(nr, nc)); S = fit(sole(ns)); out.append(dict(side=side, fit=fit, upper=U, sole=S, laces=[(fit(p), fit(p + o) - fit(p)) for p, o in laces(None, nc)] if lace else []))
    return out


def grid_faces(R, C, closed=False, flip=False):
    a = np.arange(R * C).reshape(R, C); a = np.concatenate([a, a[:, :1]], 1) if closed else a; f = np.stack([a[:-1, :-1], a[1:, :-1], a[1:, 1:], a[:-1, 1:]], -1).reshape(-1, 4); return f[:, ::-1] if flip else f


def collider(b):
    """one closed-enough mesh per boot for the cloth"""
    V, Fc, at = [], [], 0
    for d in b:
        U = d['upper']; f = grid_faces(U.shape[0], U.shape[1], flip=d['side'] > 0); V.append(U.reshape(-1, 3)); Fc.append(f + at); at += U.shape[0] * U.shape[1]; S = d['sole']; f = grid_faces(S.shape[0], S.shape[1], True, flip=d['side'] > 0); V.append(S.reshape(-1, 3)); Fc.append(f + at); at += S.shape[0] * S.shape[1]
    return np.concatenate(V), np.concatenate(Fc)
