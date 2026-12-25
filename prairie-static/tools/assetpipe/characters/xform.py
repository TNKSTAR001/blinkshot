"""Rotations used across the character tools. Quaternions are (x, y, z, w); matrices are column-vector (v' = R v). Right-handed file frame."""
import numpy as np


def norm(v, eps=1e-12):
    v = np.asarray(v, float)
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), eps)


def rot(axis, deg):
    a = norm(np.asarray(axis, float)); t = np.radians(deg)
    x, y, z = a; c, s = np.cos(t), np.sin(t); C = 1 - c
    return np.array([[c + x * x * C, x * y * C - z * s, x * z * C + y * s], [y * x * C + z * s, c + y * y * C, y * z * C - x * s], [z * x * C - y * s, z * y * C + x * s, c + z * z * C]])


def rx(d): return rot((1, 0, 0), d)
def ry(d): return rot((0, 1, 0), d)
def rz(d): return rot((0, 0, 1), d)


def euler(x=0, y=0, z=0):
    """yaw (y) then pitch (x) then roll (z), applied in the bone's own axes: R = Ry Rx Rz"""
    return ry(y) @ rx(x) @ rz(z)


def frame_map(a0, b0, a1, b1):
    """rotation taking direction a0 to a1 exactly and b0 as close as possible to b1"""
    def basis(a, b):
        a = norm(a); b = norm(b - a * np.dot(a, b)); return np.stack([a, b, np.cross(a, b)], 1)
    return basis(np.asarray(a1, float), np.asarray(b1, float)) @ basis(np.asarray(a0, float), np.asarray(b0, float)).T


def between(a, b):
    """smallest rotation from direction a to direction b"""
    a, b = norm(a), norm(b); v = np.cross(a, b); c = float(np.dot(a, b))
    if c < -0.999999:
        p = norm(np.cross(a, (1, 0, 0) if abs(a[0]) < 0.9 else (0, 1, 0))); return rot(p, 180)
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k / (1 + c)


def m2q(m):
    m = np.asarray(m, float); s = m.shape[:-2]; m = m.reshape(-1, 3, 3); q = np.empty((len(m), 4))
    t = m[:, 0, 0] + m[:, 1, 1] + m[:, 2, 2]
    c = np.stack([t, m[:, 0, 0], m[:, 1, 1], m[:, 2, 2]], 1).argmax(1)
    for i, (r, k) in enumerate(zip(m, c)):
        if k == 0:
            w = np.sqrt(max(0, 1 + t[i])) / 2; f = 0.25 / w; q[i] = ((r[2, 1] - r[1, 2]) * f, (r[0, 2] - r[2, 0]) * f, (r[1, 0] - r[0, 1]) * f, w)
        elif k == 1:
            x = np.sqrt(max(0, 1 + r[0, 0] - r[1, 1] - r[2, 2])) / 2; f = 0.25 / x; q[i] = (x, (r[0, 1] + r[1, 0]) * f, (r[0, 2] + r[2, 0]) * f, (r[2, 1] - r[1, 2]) * f)
        elif k == 2:
            y = np.sqrt(max(0, 1 + r[1, 1] - r[0, 0] - r[2, 2])) / 2; f = 0.25 / y; q[i] = ((r[0, 1] + r[1, 0]) * f, y, (r[1, 2] + r[2, 1]) * f, (r[0, 2] - r[2, 0]) * f)
        else:
            z = np.sqrt(max(0, 1 + r[2, 2] - r[0, 0] - r[1, 1])) / 2; f = 0.25 / z; q[i] = ((r[0, 2] + r[2, 0]) * f, (r[1, 2] + r[2, 1]) * f, z, (r[1, 0] - r[0, 1]) * f)
    return norm(q).reshape(*s, 4)


def q2m(q):
    q = norm(q); x, y, z, w = np.moveaxis(q, -1, 0)
    return np.stack([np.stack([1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], -1), np.stack([2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], -1),
                     np.stack([2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)], -1)], -2)


def qmul(a, b):
    ax, ay, az, aw = np.moveaxis(np.asarray(a, float), -1, 0); bx, by, bz, bw = np.moveaxis(np.asarray(b, float), -1, 0)
    return np.stack([aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz], -1)


def qinv(q): return np.asarray(q, float) * np.array([-1, -1, -1, 1.0])


def qrot(q, v):
    q = np.asarray(q, float); u = q[..., :3]; w = q[..., 3:]; t = 2 * np.cross(u, v)
    return v + w * t + np.cross(u, t)


def slerp(a, b, t):
    a, b = np.asarray(a, float), np.asarray(b, float); t = np.asarray(t, float)[..., None] if np.ndim(t) else t
    d = (a * b).sum(-1, keepdims=True); b = np.where(d < 0, -b, b); d = np.abs(d).clip(-1, 1)
    th = np.arccos(d); s = np.sin(th); small = s < 1e-5
    wa = np.where(small, 1 - t, np.sin((1 - t) * th) / np.where(small, 1, s)); wb = np.where(small, t, np.sin(t * th) / np.where(small, 1, s))
    return norm(a * wa + b * wb)


def twist(q, axis):
    """twist part of q about a unit axis, as (quaternion, signed degrees in -180..180)"""
    q = np.asarray(q, float); a = np.asarray(axis, float); p = (q[..., :3] * a).sum(-1); w = q[..., 3]
    n = np.sqrt(p * p + w * w); ok = n > 1e-9; p = np.where(ok, p / np.where(ok, n, 1), 0); w = np.where(ok, w / np.where(ok, n, 1), 1)
    ang = np.degrees(2 * np.arctan2(p, w)); ang = (ang + 180) % 360 - 180
    return np.concatenate([p[..., None] * a, w[..., None]], -1), ang


def aa(axis, deg):
    """axis-angle to quaternion, vectorised over deg"""
    a = norm(np.asarray(axis, float)); h = np.radians(np.asarray(deg, float)) / 2
    return np.concatenate([np.sin(h)[..., None] * a, np.cos(h)[..., None]], -1)


def smooth(e0, e1, x):
    t = np.clip((np.asarray(x, float) - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)
