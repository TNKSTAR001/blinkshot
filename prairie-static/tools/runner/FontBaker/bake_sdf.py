"""Bakes the project's fonts into one signed-distance-field atlas with metrics and kerning for the preview runner.

    python -I bake_sdf.py <folder with the .ttf files> <output .psfont> [preview.png]

Distances are exact: every texel centre is measured against the glyph outline (curves flattened to 1/50 texel), not against a bitmap.
Where contours overlap, only the parts of the outline that separate inside from outside count, so crossing strokes leave no seam.

File layout, little endian, rows bottom up like every texture in the engine:
  'PSFN' u32 version  u16 atlasWidth u16 atlasHeight  f32 spread (texels from edge to full inside or outside)  u16 faceCount
  per face: str file, str family, str style, f32 x 16 metrics (see METRICS), u16 glyphCount,
            glyphCount x { u32 codepoint, u16 x y w h, f32 bearingX bearingY advance }   (w x h is the tight box without the spread border)
            u16 kernCount, kernCount x kernCount i16 (thousandths of an em, first glyph is the row; covers the first kernCount glyphs)
  u32 rawLength u32 packedLength, zlib data of the 8-bit atlas
"""
import multiprocessing as mp
import os
import struct
import sys
import zlib

import numpy as np
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.ttLib import TTFont

# Texels per em. SemiBold carries titles and big numerals, so it gets the most.
FACES = [('BarlowCondensed-Regular', 68), ('BarlowCondensed-Medium', 68), ('BarlowCondensed-SemiBold', 92), ('FieldbookMono-Regular', 64), ('FieldbookMono-Medium', 64)]
SPREAD = 8.0
GAP = 1
METRICS = 'size ascent descent lineHeight capHeight xHeight underlineOffset underlineThickness strikeOffset strikeThickness superOffset superSize subOffset subSize tabWidth spaceWidth'.split()


def segments(glyphset, name, k):
    """Outline as line segments in texels."""
    pen = DecomposingRecordingPen(glyphset)
    glyphset[name].draw(pen)
    out, cur, start = [], None, None

    def curve(p0, p1, p2):
        dx, dy = p0[0] - 2 * p1[0] + p2[0], p0[1] - 2 * p1[1] + p2[1]
        n = max(1, int(np.ceil(np.sqrt(np.hypot(dx, dy) * k / (4 * 0.02)))))
        t = np.linspace(0, 1, n + 1)[:, None]
        q = (1 - t) ** 2 * np.array(p0) + 2 * t * (1 - t) * np.array(p1) + t ** 2 * np.array(p2)
        for i in range(n):
            out.append((*q[i], *q[i + 1]))

    for op, a in pen.value:
        if op == 'moveTo':
            cur = start = a[0]
        elif op == 'lineTo':
            out.append((*cur, *a[0]))
            cur = a[0]
        elif op == 'qCurveTo':
            pts = list(a)
            if pts[-1] is None:  # contour without on-curve points
                pts = pts[:-1]
                first = ((pts[-1][0] + pts[0][0]) / 2, (pts[-1][1] + pts[0][1]) / 2)
                cur = start = first
                pts.append(first)
            for i in range(len(pts) - 1):
                end = pts[i + 1] if i == len(pts) - 2 else ((pts[i][0] + pts[i + 1][0]) / 2, (pts[i][1] + pts[i + 1][1]) / 2)
                curve(cur, pts[i], end)
                cur = end
        elif op in ('closePath', 'endPath'):
            if cur != start:
                out.append((*cur, *start))
            cur = start
    s = np.array(out, np.float64).reshape(-1, 4) * k
    return s[np.hypot(s[:, 2] - s[:, 0], s[:, 3] - s[:, 1]) > 1e-6]


def winding(px, py, s):
    """Non-zero winding number at each point."""
    x0, y0, x1, y1 = s.T
    a = (y0[None] <= py[:, None]) & (y1[None] > py[:, None])
    b = (y1[None] <= py[:, None]) & (y0[None] > py[:, None])
    left = (x1 - x0)[None] * (py[:, None] - y0[None]) - (px[:, None] - x0[None]) * (y1 - y0)[None]
    return (a & (left > 0)).sum(1) - (b & (left < 0)).sum(1)


def boundary(s):
    """Splits segments where they cross and drops the pieces that lie inside the shape."""
    n = len(s)
    p, d = s[:, :2], s[:, 2:] - s[:, :2]
    cuts = [[0.0, 1.0] for _ in range(n)]
    for i in range(n):
        q = p - p[i]
        det = d[i, 0] * d[:, 1] - d[i, 1] * d[:, 0]
        with np.errstate(divide='ignore', invalid='ignore'):
            t = (q[:, 0] * d[:, 1] - q[:, 1] * d[:, 0]) / det
            u = (q[:, 0] * d[i, 1] - q[:, 1] * d[i, 0]) / det
        ok = (np.abs(det) > 1e-9) & (t > 1e-6) & (t < 1 - 1e-6) & (u > -1e-6) & (u < 1 + 1e-6)
        cuts[i] += list(t[ok])
    parts = []
    for i in range(n):
        c = sorted(cuts[i])
        for a, b in zip(c, c[1:]):
            if b - a > 1e-7:
                parts.append((*(p[i] + d[i] * a), *(p[i] + d[i] * b)))
    r = np.array(parts)
    m = (r[:, :2] + r[:, 2:]) / 2
    e = r[:, 2:] - r[:, :2]
    nrm = np.stack([-e[:, 1], e[:, 0]], 1) / np.maximum(np.hypot(e[:, 0], e[:, 1]), 1e-12)[:, None] * 1e-3
    l = winding(m[:, 0] + nrm[:, 0], m[:, 1] + nrm[:, 1], s) != 0
    q = winding(m[:, 0] - nrm[:, 0], m[:, 1] - nrm[:, 1], s) != 0
    return r[l != q]


def field(s, x0, y0, w, h):
    """Signed distance in texels at the centre of each cell, positive inside."""
    gx, gy = np.meshgrid(x0 + np.arange(w) + 0.5, y0 + np.arange(h) + 0.5)
    px, py = gx.ravel(), gy.ravel()
    wind = winding(px, py, s)
    edges = boundary(s) if np.abs(wind).max(initial=0) > 1 else s
    a, d = edges[:, :2].astype(np.float32), (edges[:, 2:] - edges[:, :2]).astype(np.float32)
    ll = (d ** 2).sum(1)
    best = np.empty(len(px), np.float32)
    for i in range(0, len(px), 1024):
        qx, qy = px[i:i + 1024, None].astype(np.float32) - a[None, :, 0], py[i:i + 1024, None].astype(np.float32) - a[None, :, 1]
        t = np.clip((qx * d[None, :, 0] + qy * d[None, :, 1]) / ll, 0, 1)
        best[i:i + 1024] = ((qx - t * d[None, :, 0]) ** 2 + (qy - t * d[None, :, 1]) ** 2).min(1)
    r = np.sqrt(best)
    return np.where(wind != 0, r, -r).reshape(h, w)


def bake_face(job):
    folder, name, size = job
    f = TTFont(os.path.join(folder, name + '.ttf'))
    upm = f['head'].unitsPerEm
    k = size / upm
    gs, cmap, hmtx = f.getGlyphSet(), f.getBestCmap(), f['hmtx']
    cps = sorted(c for c in cmap if c >= 0x20)
    # Letters first: the kerning table covers a leading block of the glyph list.
    latin = [c for c in cps if c < 0x2100 and not (0x2000 <= c < 0x2010)]
    order = latin + [c for c in cps if c not in set(latin)]
    glyphs, cache = [], {}
    for c in order:
        g = cmap[c]
        if g not in cache:
            s = segments(gs, g, k)
            if len(s) == 0:
                cache[g] = (0, 0, 0, 0, None)
            else:
                x0, y0 = np.floor(min(s[:, 0].min(), s[:, 2].min())), np.floor(min(s[:, 1].min(), s[:, 3].min()))
                x1, y1 = np.ceil(max(s[:, 0].max(), s[:, 2].max())), np.ceil(max(s[:, 1].max(), s[:, 3].max()))
                b = int(SPREAD)
                w, h = int(x1 - x0), int(y1 - y0)
                d = field(s, x0 - b, y0 - b, w + 2 * b, h + 2 * b)
                cache[g] = (x0, y0, w, h, np.clip(np.round((d / (2 * SPREAD) + 0.5) * 255), 0, 255).astype(np.uint8))
        glyphs.append((c, g, *cache[g], hmtx[g][0] * k))
    hh, o, po = f['hhea'], f['OS/2'], f['post']
    m = dict(size=size, ascent=hh.ascent * k, descent=hh.descent * k, lineHeight=(hh.ascent - hh.descent + hh.lineGap) * k, capHeight=o.sCapHeight * k, xHeight=o.sxHeight * k,
             underlineOffset=po.underlinePosition * k, underlineThickness=po.underlineThickness * k, strikeOffset=o.yStrikeoutPosition * k, strikeThickness=o.yStrikeoutSize * k,
             superOffset=o.ySuperscriptYOffset * k, superSize=o.ySuperscriptYSize / upm, subOffset=-o.ySubscriptYOffset * k, subSize=o.ySubscriptYSize / upm,
             tabWidth=hmtx[cmap[32]][0] * k * 10, spaceWidth=hmtx[cmap[32]][0] * k)
    kern = kerning(f, [cmap[c] for c in latin])
    names = f['name']
    return name, names.getDebugName(16) or names.getDebugName(1), names.getDebugName(17) or 'Regular', m, glyphs, kern


def kerning(font, names):
    """Flattens pair positioning to a square table of advance changes in thousandths of an em."""
    n = len(names)
    out = np.zeros((n, n), np.int16)
    if 'GPOS' not in font:
        return out[:0, :0]
    t = font['GPOS'].table
    lookups = sorted({i for r in t.FeatureList.FeatureRecord if r.FeatureTag == 'kern' for i in r.Feature.LookupListIndex})
    k = 1000 / font['head'].unitsPerEm
    done = np.zeros((n, n), bool)
    for li in lookups:
        for st in t.LookupList.Lookup[li].SubTable:
            if st.LookupType == 9:
                st = st.ExtSubTable
            if st.LookupType != 2:
                continue
            cov = {g: i for i, g in enumerate(st.Coverage.glyphs)}
            for i, a in enumerate(names):
                if a not in cov:
                    continue
                if st.Format == 1:
                    pairs = {p.SecondGlyph: p.Value1 for p in st.PairSet[cov[a]].PairValueRecord}
                    for j, b in enumerate(names):
                        if b in pairs and not done[i, j]:
                            out[i, j] = round((getattr(pairs[b], 'XAdvance', 0) or 0) * k) if pairs[b] else 0
                            done[i, j] = True
                else:
                    rec = st.Class1Record[st.ClassDef1.classDefs.get(a, 0)].Class2Record
                    for j, b in enumerate(names):
                        if not done[i, j]:
                            v = rec[st.ClassDef2.classDefs.get(b, 0)].Value1
                            v = (getattr(v, 'XAdvance', 0) or 0) if v else 0
                            if v:
                                out[i, j] = round(v * k)
                                done[i, j] = True
    return out if out.any() else out[:0, :0]


def pack(items, width):
    """Skyline packer. items: (w, h, key). Returns positions and the height used."""
    sky = [(0, 0, width)]
    pos = {}
    for w, h, key in sorted(items, key=lambda i: (-i[1], -i[0], i[2])):
        best = None
        for i, (x, _, _) in enumerate(sky):
            if x + w > width:
                break
            y, left, j = 0, w, i
            while left > 0:
                y = max(y, sky[j][1])
                left -= sky[j][2]
                j += 1
            if best is None or (y + h, x) < best[:2]:
                best = (y + h, x, y, i)
        top, x, y, i = best
        pos[key] = (x, y)
        new, left = [(x, top, w)], w
        rest = sky[i:]
        sky = sky[:i]
        for sx, sy, sw in rest:
            if left <= 0:
                new.append((sx, sy, sw))
            elif sw > left:
                new.append((sx + left, sy, sw - left))
                left = 0
            else:
                left -= sw
        for s in new:
            if sky and sky[-1][1] == s[1]:
                sky[-1] = (sky[-1][0], s[1], sky[-1][2] + s[2])
            else:
                sky.append(s)
    return pos, max(s[1] for s in sky)


def main():
    folder, out = sys.argv[1], sys.argv[2]
    with mp.Pool(2) as pool:
        faces = pool.map(bake_face, [(folder, n, s) for n, s in FACES], chunksize=1)
    items, seen = [], {}
    for fi, face in enumerate(faces):
        for c, g, x0, y0, w, h, sdf, adv in face[4]:
            if sdf is not None and (fi, g) not in seen:
                seen[(fi, g)] = sdf
                items.append((sdf.shape[1] + GAP, sdf.shape[0] + GAP, (fi, g)))
    # A solid block first, so filled rectangles can come from the same texture as the letters.
    items.append((12, 4096, (-1, 'solid')))
    width = 2048
    items[-1] = (12, 12, (-1, 'solid'))
    pos, used = pack(items, width)
    height = (used + 3) // 4 * 4
    atlas = np.zeros((height, width), np.uint8)
    for key, sdf in seen.items():
        x, y = pos[key]
        atlas[y:y + sdf.shape[0], x:x + sdf.shape[1]] = sdf
    sx, sy = pos[(-1, 'solid')]
    atlas[sy:sy + 11, sx:sx + 11] = 255
    s = lambda t: struct.pack('<B', len(t.encode())) + t.encode()
    b = struct.pack('<4sIHHfHHH', b'PSFN', 2, width, height, SPREAD, sx + 5, sy + 5, len(faces))
    for fi, (name, family, style, m, glyphs, kern) in enumerate(faces):
        b += s(name) + s(family) + s(style) + struct.pack('<16f', *(m[i] for i in METRICS)) + struct.pack('<H', len(glyphs))
        for c, g, x0, y0, w, h, sdf, adv in glyphs:
            x, y = pos[(fi, g)] if sdf is not None else (0, 0)
            b += struct.pack('<IHHHHfff', c, x + int(SPREAD) if w else 0, y + int(SPREAD) if h else 0, w, h, x0, y0 + h, adv)
        b += struct.pack('<H', len(kern)) + kern.astype('<i2').tobytes()
    z = zlib.compress(atlas.tobytes(), 9)
    b += struct.pack('<II', atlas.size, len(z)) + z
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    with open(out, 'wb') as fh:
        fh.write(b)
    fill = sum(i[0] * i[1] for i in items) / atlas.size
    print(f'{out}: atlas {width} x {height}, {fill:.0%} used, {len(items) - 1} glyph images, {len(b) / 1024:.0f} KiB')
    for name, _, _, m, glyphs, kern in faces:
        print(f'  {name}: {m["size"]} px/em, {len(glyphs)} characters, {int((kern != 0).sum())} kerning pairs, ascent {m["ascent"]:.1f} descent {m["descent"]:.1f}')
    if len(sys.argv) > 3:
        from PIL import Image
        Image.fromarray(atlas[::-1]).save(sys.argv[3])


if __name__ == '__main__':
    main()
