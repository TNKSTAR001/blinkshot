"""Master surfaces of the Harrow 1500. Low-order functions only, blended with rounded intersections, so reflections run clean.

Half-truck convention: every function takes signed x but the body is symmetric; panels are built on the left (+x) side and mirrored.
"""
import numpy as np
from kit import sp, sstep, smax, smin

AX_F, AX_R, TRACK, R_TYRE = 1.825, -1.825, 0.86, 0.40          # wheel centres, metres from the origin (contract with the physics)
CAB_REAR, BED_FRONT, BED_REAR = -1.075, -1.103, -2.925
BELT = 1.288                                                    # window sill at the doors
RAIL = 1.342                                                    # bed rail top

def ysh(z):
    """Height of the shoulder line: rises gently to the rear."""
    z = np.asarray(z, float); return 1.090 - 0.0200 * z - 0.0010 * z * z
def shoulder_h(z): return 0.027 + 0.010 * sstep(2.6, -2.6, z)   # width of the chamfer above it

# ---- wheel arches: a squircle, square in stance with soft corners
ARCH_A, ARCH_B, ARCH_N, ARCH_Y = 0.482, 0.522, 3.3, 0.40
def arch_d(z, y, zc):
    """First-order distance outside the arch opening."""
    a = np.abs((np.asarray(z, float) - zc) / ARCH_A) + 1e-9; b = np.abs((np.asarray(y, float) - ARCH_Y) / ARCH_B) + 1e-9; n = ARCH_N; s = a ** n + b ** n; g = s ** (1 / n)
    gx = g / s * a ** (n - 1) / ARCH_A; gy = g / s * b ** (n - 1) / ARCH_B; return (g - 1) / np.sqrt(gx * gx + gy * gy)
def arch_curve(zc, d=0.0, y0=0.30, n=48):
    """Arch outline grown by d, from the rear foot over the top to the front foot, in (z, y)."""
    t = np.linspace(0, np.pi, n); c, s = np.cos(t), np.sin(t); e = 2 / ARCH_N; z = -np.sign(c) * np.abs(c) ** e * ARCH_A; y = np.abs(s) ** e * ARCH_B; p = np.stack([z, y], 1)
    from kit import norm
    gz = np.sign(z) * np.abs(z / ARCH_A) ** (ARCH_N - 1) / ARCH_A; gy = np.abs(y / ARCH_B) ** (ARCH_N - 1) / ARCH_B; p = p + norm(np.stack([gz, gy], 1)) * d; p = p + [zc, ARCH_Y]
    lo0, lo1 = np.array([p[0, 0], y0]), np.array([p[-1, 0], y0]); return np.vstack([lo0, p, lo1])
def flare(d):
    """Stamped box flare: a flat lip, a crisp break, a soft run-out into the body side."""
    return 0.0262 * (1 - (sp(d - 0.032, 0.0032) - sp(d - 0.080, 0.0095)) / 0.048)

def side(z, y, green=True):
    """Half width of the body side. green adds the cab above the belt."""
    z = np.asarray(z, float); y = np.asarray(y, float); d = y - ysh(z); h = shoulder_h(z)
    yc = y - sp(y - BELT, 0.02)                                                                    # the crown stops at the belt
    x = 0.9965 - 0.0027 * z * z - 0.065 * (yc - 0.90) ** 2 - 0.24 * sp(0.592 - y, 0.012)         # plan bow, section crown, tuck-under
    x = x - 0.055 * sp(0.735 - y, 0.010) + 0.0                                                     # lower body turns under a touch
    x = x - 0.86 * sp(d, 0.0030) + 0.765 * sp(d - h, 0.0085)                                       # the shoulder
    f = np.maximum(flare(arch_d(z, y, AX_F)), flare(arch_d(z, y, AX_R))); x = x + np.where(f > 0, f, 0)
    if green:
        g = sp(y - (BELT + 0.004), 0.007); x = x - 0.190 * g - 0.135 * np.maximum(y - BELT, 0) ** 2 - 0.016 * z * z * sstep(BELT, BELT + 0.35, y)
    return x

# ---- hood, front
def hood_y(x, z):
    s = (np.asarray(z, float) - 1.30) / 1.38; ax = np.abs(x); yc = 1.284 - 0.020 * s - 0.078 * np.where(s > 0, s * s, 0)
    dome = 0.018 * sstep(2.60, 2.15, z); x0 = 0.430 - 0.075 * s
    return yc - (0.012 + 0.046 * s) * (ax / 0.8) ** 2.4 + dome * (1 - (sp(ax - x0, 0.006) - sp(ax - x0 - 0.045, 0.012)) / 0.045)
def nose_z(x, y):
    d = np.asarray(y, float) - 0.95; return 2.702 - 0.052 * (np.abs(x) / 0.8) ** 2.2 - 0.075 * d - 0.10 * d * d
def F_front(p):
    """Front clip: hood, fenders, face."""
    x, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]; a = smax(x - side(z, y, False), z - nose_z(x, y), 0.17); return smax(a, y - hood_y(x, z), 0.062)

# ---- cab
def wind_z(x, y):
    d = np.asarray(y, float) - 1.262; return 1.262 - 1.175 * d + 0.10 * d * (d - 0.59) - 0.205 * np.asarray(x, float) ** 2
def rear_z(x, y): return CAB_REAR + 0.135 * sp(np.asarray(y, float) - 1.33, 0.03) + 0.040 * (np.asarray(x, float) / 0.8) ** 2
def roof_y(x, z): return 1.920 - 0.056 * (np.abs(x) / 0.70) ** 2.2 - 0.036 * ((np.asarray(z, float) + 0.22) / 0.72) ** 2
def F_cab(p):
    x, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]
    a = smax(x - side(z, y), (z - wind_z(x, y)) * 0.65, 0.085); a = smax(a, rear_z(x, y) - z, 0.075); return smax(a, y - roof_y(x, z), 0.080)
def F_wind(p): return (p[:, 2] - wind_z(p[:, 0], p[:, 1])) * 0.65
def F_side(p): return np.abs(p[:, 0]) - side(p[:, 2], p[:, 1])

# ---- bed
def rail_y(z): return RAIL + 0.0 * np.asarray(z, float)
def F_bed(p):
    x, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]; a = smax(x - side(z, y, False), BED_REAR - z, 0.055); return smax(a, y - rail_y(z), 0.036)
def gate_z(x, y): return BED_REAR + 0.010 * (np.asarray(x, float) / 0.76) ** 2
