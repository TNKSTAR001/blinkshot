"""Original marks for the two typefaces: arrows, triangles, boxes, transport symbols and map signs.

Everything here is drawn from scratch with straight pen strokes and circles so it sits beside the lettering as if it came from the same
nib. Coordinates are font units (1000 per em), y up. `t` is the stroke weight of the face, `c` the optical centre line (half cap height).
Outer contours run clockwise and holes counter-clockwise, as TrueType expects.
"""
import math

K = math.sqrt(2)


def area(p):
    return sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p))) / 2


def solid(p):
    return list(p) if area(p) < 0 else list(reversed(p))


def hole(p):
    return list(p) if area(p) > 0 else list(reversed(p))


def rect(x0, y0, x1, y1):
    return solid([(x0, y0), (x0, y1), (x1, y1), (x1, y0)])


def _meet(p, d, q, e):
    """Intersection of the lines p + s d and q + u e."""
    k = d[0] * e[1] - d[1] * e[0]
    if abs(k) < 1e-9:
        return ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2)
    s = ((q[0] - p[0]) * e[1] - (q[1] - p[1]) * e[0]) / k
    return (p[0] + s * d[0], p[1] + s * d[1])


def inset(poly, t):
    """Convex polygon moved inwards by t with mitred corners."""
    a = area(poly)
    n = len(poly)
    out = []
    lines = []
    for i in range(n):
        (x0, y0), (x1, y1) = poly[i], poly[(i + 1) % n]
        l = math.hypot(x1 - x0, y1 - y0)
        d = ((x1 - x0) / l, (y1 - y0) / l)
        nx, ny = (-d[1], d[0]) if a > 0 else (d[1], -d[0])
        lines.append(((x0 + nx * t, y0 + ny * t), d))
    for i in range(n):
        out.append(_meet(*lines[i - 1], *lines[i]))
    return out


def outline(poly, t):
    return [solid(poly), hole(inset(poly, t))]


def stroke(points, t, closed=False, cap=0.0):
    """Mitred pen stroke along a polyline. Open strokes get square caps extended by `cap`."""
    pts = [tuple(map(float, p)) for p in points]
    h = t / 2
    n = len(pts)
    segs = []
    for i in range(n if closed else n - 1):
        (x0, y0), (x1, y1) = pts[i], pts[(i + 1) % n]
        l = math.hypot(x1 - x0, y1 - y0)
        segs.append((pts[i], pts[(i + 1) % n], ((x1 - x0) / l, (y1 - y0) / l)))

    def side(s):
        r = []
        m = len(segs)
        for i in range(m + (0 if closed else 1)):
            if not closed and i == 0:
                p, _, d = segs[0]
                r.append((p[0] - d[0] * cap - d[1] * h * s, p[1] - d[1] * cap + d[0] * h * s))
            elif not closed and i == m:
                _, p, d = segs[-1]
                r.append((p[0] + d[0] * cap - d[1] * h * s, p[1] + d[1] * cap + d[0] * h * s))
            else:
                a, b = segs[i - 1], segs[i]
                p = b[0]
                r.append(_meet((p[0] - a[2][1] * h * s, p[1] + a[2][0] * h * s), a[2], (p[0] - b[2][1] * h * s, p[1] + b[2][0] * h * s), b[2]))
        return r

    l, r = side(1), side(-1)
    if closed:
        return [solid(l), hole(r)] if abs(area(l)) > abs(area(r)) else [solid(r), hole(l)]
    return [solid(l + r[::-1])]


class Quad(list):
    """Contour of quadratic pieces: a list of (control, end) after a start point."""

    def __init__(self, start, pieces):
        super().__init__(pieces)
        self.start = start


def arc_points(cx, cy, r, a0, a1, n):
    """Quadratic pieces along an arc. Angles in degrees, counter-clockwise positive."""
    out = []
    step = math.radians((a1 - a0) / n)
    a = math.radians(a0)
    k = 1 / math.cos(step / 2)
    for i in range(n):
        m, e = a + step * (i + 0.5), a + step * (i + 1)
        out.append(((cx + r * k * math.cos(m), cy + r * k * math.sin(m)), (cx + r * math.cos(e), cy + r * math.sin(e))))
    return out


def circle(cx, cy, r, clockwise=True):
    s = -360 if clockwise else 360
    return Quad((cx + r, cy), arc_points(cx, cy, r, 0, s, 10))


def ring(cx, cy, r, t):
    return [circle(cx, cy, r), circle(cx, cy, r - t, False)]


def band(cx, cy, r, t, a0, a1):
    """Part of a ring from a0 to a1 (degrees), r measured to the middle of the stroke."""
    ro, ri = r + t / 2, r - t / 2
    n = max(2, int(abs(a1 - a0) / 30) + 1)
    lo, hi = (a1, a0) if a1 > a0 else (a0, a1)
    p = lambda rr, a: (cx + rr * math.cos(math.radians(a)), cy + rr * math.sin(math.radians(a)))
    pieces = arc_points(cx, cy, ro, lo, hi, n)
    pieces.append((None, p(ri, hi)))
    pieces += arc_points(cx, cy, ri, hi, lo, n)
    return Quad(p(ro, lo), pieces)


def rotate(contours, deg, cx, cy):
    s, k = math.sin(math.radians(deg)), math.cos(math.radians(deg))
    f = lambda p: None if p is None else (cx + (p[0] - cx) * k - (p[1] - cy) * s, cy + (p[0] - cx) * s + (p[1] - cy) * k)
    return [Quad(f(q.start), [(f(a), f(b)) for a, b in q]) if isinstance(q, Quad) else [f(p) for p in q] for q in contours]


def mirror(contours, cx):
    f = lambda p: None if p is None else (2 * cx - p[0], p[1])
    out = []
    for q in contours:
        if isinstance(q, Quad):
            ends = [q.start] + [e for _, e in q]
            ctrl = [a for a, _ in q]
            out.append(Quad(f(ends[-1]), [(f(ctrl[i]), f(ends[i])) for i in range(len(q) - 1, -1, -1)]))
        else:
            out.append([f(p) for p in reversed(q)])
    return out


def arrow(cx, c, half, h, t, double=False):
    """Horizontal arrow as one closed outline: straight shaft, open chevron head."""
    x1 = cx + half
    e = t / K
    neck = x1 - t * K - t / 2
    top = [(x1, c), (x1 - h, c + h), (x1 - h - e, c + h - e), (neck, c + t / 2)]
    if double:
        left = [(2 * cx - x, y) for x, y in top]
        up = left + top[::-1]
        down = [(x, 2 * c - y) for x, y in reversed(up[1:-1])]
        return [solid(up + down)]
    up = [(cx - half, c + t / 2)] + top[::-1]
    down = [(x, 2 * c - y) for x, y in reversed(up[:-1])]
    return [solid(up + down)]


def triangle(cx, c, w, h):
    return [(cx - w / 2, c - h / 2), (cx, c + h / 2), (cx + w / 2, c - h / 2)]


def build(t, c, adv, cap):
    """Returns {codepoint: (advance, contours)}. adv is the advance of a full-width mark."""
    m = {}
    cx = adv / 2
    half = min(270, adv / 2 - 32)
    h = half * 0.62
    f = half * 0.96

    def put(cp, contours, a=None):
        m[cp] = (round(a if a else adv), contours)

    # Arrows
    a = arrow(cx, c, half, h, t)
    for cp, deg in ((0x2192, 0), (0x2191, 90), (0x2190, 180), (0x2193, 270)):
        put(cp, rotate(a, deg, cx, c))
    d = arrow(cx, c, half * 1.12, h, t)
    for cp, deg in ((0x2197, 45), (0x2196, 135), (0x2199, 225), (0x2198, 315)):
        put(cp, rotate(d, deg, cx, c))
    both = arrow(cx, c, half, h * 0.86, t, True)
    put(0x2194, both)
    put(0x2195, rotate(both, 90, cx, c))

    # Turn arrows: three quarters of a circle and a solid head
    r = half * 0.8
    turn = [band(cx, c, r, t, 60, 330)]
    tip = math.radians(60)
    px, py = cx + r * math.cos(tip), c + r * math.sin(tip)
    dx, dy = math.sin(tip), -math.cos(tip)
    w = t * 1.55 + 18
    turn.append(solid([(px + dx * w * 1.55, py + dy * w * 1.55), (px + dy * w - dx * 6, py - dx * w - dy * 6), (px - dy * w - dx * 6, py + dx * w - dy * 6)]))
    put(0x21BB, turn)
    put(0x21BA, mirror(turn, cx))

    # Triangles: solid, open, small
    big = triangle(cx, c, f * 2, f * 1.78)
    small_adv = adv if adv == 600 else round(adv * 0.66)
    sx = small_adv / 2
    small = triangle(sx, c, f * 1.16, f * 1.04)
    for up, right, down, left, shape, x, a_ in ((0x25B2, 0x25B6, 0x25BC, 0x25C0, [solid(big)], cx, adv), (0x25B3, 0x25B7, 0x25BD, 0x25C1, outline(big, t * 0.86), cx, adv),
                                               (0x25B4, 0x25B8, 0x25BE, 0x25C2, [solid(small)], sx, small_adv), (0x25B5, 0x25B9, 0x25BF, 0x25C3, outline(small, t * 0.72), sx, small_adv)):
        for cp, deg in ((up, 0), (right, 270), (down, 180), (left, 90)):
            put(cp, rotate(shape, deg, x, c), a_)

    # Boxes
    s = half * 0.86
    sq = [(cx - s, c - s), (cx - s, c + s), (cx + s, c + s), (cx + s, c - s)]
    put(0x25A0, [solid(sq)])
    put(0x25A1, outline(sq, t * 0.86))
    q = s * 0.56
    ssq = [(sx - q, c - q), (sx - q, c + q), (sx + q, c + q), (sx + q, c - q)]
    put(0x25AA, [solid(ssq)], small_adv)
    put(0x25AB, outline(ssq, t * 0.72), small_adv)
    b = half
    box = [(cx - b, c - b), (cx - b, c + b), (cx + b, c + b), (cx + b, c - b)]
    frame = outline(box, t * 0.8)
    put(0x2610, frame)
    k = b * 0.5
    put(0x2611, frame + stroke([(cx - k, c + k * 0.02), (cx - k * 0.22, c - k * 0.78), (cx + k * 1.02, c + k * 0.86)], t))
    put(0x2612, frame + stroke([(cx - k, c - k), (cx + k, c + k)], t) + stroke([(cx - k, c + k), (cx + k, c - k)], t))

    # Circles and diamonds
    R = half * 0.92
    put(0x25CF, [circle(cx, c, R)])
    put(0x25CB, ring(cx, c, R, t * 0.86))
    put(0x25C9, ring(cx, c, R, t * 0.8) + [circle(cx, c, R * 0.46)])
    put(0x25D0, ring(cx, c, R, t * 0.8) + [Quad((cx, c + R - 4), arc_points(cx, c, R - 4, 90, 270, 5))])
    put(0x2299, ring(cx, c, R, t * 0.8) + [circle(cx, c, t * 0.78)])
    put(0x2295, ring(cx, c, R, t * 0.8) + [rect(cx - R + 4, c - t * 0.4, cx + R - 4, c + t * 0.4), rect(cx - t * 0.4, c - R + 4, cx + t * 0.4, c + R - 4)])
    put(0x2316, ring(cx, c, R * 0.66, t * 0.8) + [rect(cx + R * 0.36, c - t * 0.4, cx + R * 1.1, c + t * 0.4), rect(cx - R * 1.1, c - t * 0.4, cx - R * 0.36, c + t * 0.4),
                                                  rect(cx - t * 0.4, c + R * 0.36, cx + t * 0.4, c + R * 1.1), rect(cx - t * 0.4, c - R * 1.1, cx + t * 0.4, c - R * 0.36)])
    put(0x2300, ring(cx, c, R * 0.82, t * 0.9) + stroke([(cx - R * 0.92, c - R * 0.92), (cx + R * 0.92, c + R * 0.92)], t * 0.9))
    dm = [(cx - R * 1.08, c), (cx, c + R * 1.08), (cx + R * 1.08, c), (cx, c - R * 1.08)]
    put(0x25C6, [solid(dm)])
    put(0x25C7, outline(dm, t * 0.86))

    # Ticks and crosses
    v = half * 0.88
    put(0x2713, stroke([(cx - v, c + v * 0.02), (cx - v * 0.28, c - v * 0.74), (cx + v, c + v * 0.82)], t * 1.05))
    z = half * 0.7
    put(0x2715, stroke([(cx - z, c - z), (cx + z, c + z)], t * 1.05) + stroke([(cx - z, c + z), (cx + z, c - z)], t * 1.05))

    # Caution triangle and lightning bolt: warnings that do not rely on colour
    ty = [(cx - half * 1.08, c - half * 0.96), (cx, c + half * 0.98), (cx + half * 1.08, c - half * 0.96)]
    u = t * 0.5
    put(0x26A0, outline(ty, t * 0.8) + [solid([(cx - u, c + half * 0.36), (cx + u, c + half * 0.36), (cx + u * 0.76, c - half * 0.3), (cx - u * 0.76, c - half * 0.3)]), rect(cx - u, c - half * 0.6, cx + u, c - half * 0.6 + u * 2)])
    b_ = half
    put(0x26A1, [solid([(cx + b_ * 0.30, c + b_ * 1.16), (cx - b_ * 0.62, c - b_ * 0.16), (cx - b_ * 0.06, c - b_ * 0.16), (cx - b_ * 0.34, c - b_ * 1.16), (cx + b_ * 0.64, c + b_ * 0.26), (cx + b_ * 0.06, c + b_ * 0.26)])])

    # Transport controls for loops and replay
    g = half * 0.86
    play = [(cx - g * 0.72, c - g), (cx - g * 0.72, c + g), (cx + g, c)]
    put(0x23F5, [solid(play)])
    put(0x23F4, mirror([solid(play)], cx))
    put(0x23F8, [rect(cx - g * 0.8, c - g, cx - g * 0.22, c + g), rect(cx + g * 0.22, c - g, cx + g * 0.8, c + g)])
    put(0x23F9, [rect(cx - g, c - g, cx + g, c + g)])
    put(0x23FA, [circle(cx, c, g)])
    nxt = [solid([(cx - g, c - g), (cx - g, c + g), (cx + g * 0.52, c)]), rect(cx + g * 0.6, c - g, cx + g, c + g)]
    put(0x23ED, nxt)
    put(0x23EE, mirror(nxt, cx))
    ff = [solid([(cx - g * 1.04, c - g * 0.86), (cx - g * 1.04, c + g * 0.86), (cx, c)]), solid([(cx + 4, c - g * 0.86), (cx + 4, c + g * 0.86), (cx + g * 1.08, c)])]
    put(0x23E9, ff)
    put(0x23EA, mirror(ff, cx))

    # Menu bars, house, angle
    e = half * 0.94
    put(0x2630, [rect(cx - e, c + y - t / 2, cx + e, c + y + t / 2) for y in (-e * 0.72, 0, e * 0.72)])
    put(0x2302, stroke([(cx - e * 0.78, c - e * 0.9), (cx - e * 0.78, c + e * 0.12), (cx, c + e * 0.86), (cx + e * 0.78, c + e * 0.12), (cx + e * 0.78, c - e * 0.9)], t * 0.9, True))
    put(0x2220, stroke([(cx + e * 0.62, c + e * 0.96), (cx - e * 0.78, c - e * 0.86), (cx + e, c - e * 0.86)], t * 0.95))

    # Light box drawing and eighth blocks, joined edge to edge at the line height
    lo, hi, l = -200, 1000, t * 0.62
    if adv == 600:
        lo, hi = -275, 1025
    bw = 600 if adv == 600 else 500
    x, y = bw / 2, c
    H, V = (lambda a_, b_: rect(a_, y - l / 2, b_, y + l / 2)), (lambda a_, b_: rect(x - l / 2, a_, x + l / 2, b_))
    L, R_, U, D = H(0, x + l / 2), H(x - l / 2, bw), V(y - l / 2, hi), V(lo, y + l / 2)
    for cp, parts in ((0x2500, [H(0, bw)]), (0x2502, [V(lo, hi)]), (0x250C, [R_, D]), (0x2510, [L, D]), (0x2514, [R_, U]), (0x2518, [L, U]), (0x251C, [V(lo, hi), R_]), (0x2524, [V(lo, hi), L]),
                      (0x252C, [H(0, bw), D]), (0x2534, [H(0, bw), U]), (0x253C, [H(0, bw), V(lo, hi)])):
        put(cp, parts, bw)
    for i in range(1, 9):
        put(0x2580 + i, [rect(0, 0, bw, cap * i / 8)], bw)
    return m
