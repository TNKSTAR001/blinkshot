"""Assembles the project's five TrueType fonts from the @fontsource npm packages.

    python -I build_fonts.py <folder with the unpacked barlow-condensed and ibm-plex-mono packages> <output folder>

The web packages split each face into subsets. This joins the Latin subset with the punctuation, arrow and box subsets, drops the
hinting programs (both hosts render distance fields), and adds the marks from marks.py that a face lacks. Letters, spacing and kerning are
untouched. IBM Plex reserves the name "Plex" for unmodified fonts, so the joined version is called Fieldbook Mono.
"""
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont

import marks

NAMES = {400: 'Regular', 500: 'Medium', 600: 'SemiBold'}
FACES = [('barlow-condensed', 'Barlow Condensed', 'BarlowCondensed', w, ('extra',)) for w in (400, 500, 600)] + \
        [('ibm-plex-mono', 'Fieldbook Mono', 'FieldbookMono', w, ('extra', 'symbols2')) for w in (400, 500)]

# What the game may print. Anything the source fonts lack comes from marks.py; the build fails if a character stays uncovered.
CHARSET = set(range(0x20, 0x7F)) | set(range(0xA0, 0x100)) | {
    0x131, 0x152, 0x153, 0x2C6, 0x2DA, 0x2DC, 0x394, 0x3BC, 0x3C0, 0x2013, 0x2014, 0x2018, 0x2019, 0x201A, 0x201C, 0x201D, 0x201E, 0x2021, 0x2022, 0x2026, 0x2030,
    0x2032, 0x2033, 0x2039, 0x203A, 0x2044, 0x20AC, 0x2122, 0x2074, 0x2075, 0x2076, 0x2077, 0x2078, 0x2079, 0x215B, 0x215C, 0x215D, 0x215E, 0x2202, 0x2206, 0x2211, 0x2212, 0x2215,
    0x221A, 0x221E, 0x2248, 0x2260, 0x2264, 0x2265, 0x25CA, 0x2080, 0x2081, 0x2082, 0x2083, 0x2084, 0x2085, 0x2086, 0x2087, 0x2088, 0x2089}


def draw(glyphset, name, glyf=None):
    pen = TTGlyphPen(None)
    rec = DecomposingRecordingPen(glyphset)
    glyphset[name].draw(rec)
    rec.replay(pen)
    return pen.glyph()


def mark_glyph(contours):
    pen = TTGlyphPen(None)
    r = lambda p: (round(p[0]), round(p[1]))
    for c in contours:
        if isinstance(c, marks.Quad):
            pen.moveTo(r(c.start))
            for ctrl, end in c:
                if ctrl is None:
                    pen.lineTo(r(end))
                elif r(end) != r(ctrl):
                    pen.qCurveTo(r(ctrl), r(end))
        else:
            pen.moveTo(r(c[0]))
            for p in c[1:]:
                pen.lineTo(r(p))
        pen.closePath()
    return pen.glyph()


def add(font, name, glyph, advance):
    if name in font['glyf'].glyphs:
        raise SystemExit(f'duplicate glyph {name}')
    font['glyf'][name] = glyph
    lsb = 0
    if glyph.numberOfContours:
        glyph.recalcBounds(font['glyf'])
        lsb = glyph.xMin
    font['hmtx'][name] = (advance, lsb)


def build(src, out, pkg, family, file, weight, extras):
    path = lambda s: os.path.join(src, pkg, 'package', 'files', f'{pkg}-{s}-{weight}-normal.woff2')
    f = TTFont(path('latin'))
    f.flavor = None
    for t in ('cvt ', 'fpgm', 'prep', 'gasp', 'GlyphOrder'):
        if t in f:
            del f[t]
    for g in f['glyf'].glyphs.values():
        g.expand(f['glyf'])
        g.removeHinting()
    f['glyf'].glyphOrder = list(f.getGlyphOrder())
    cmap = dict(f.getBestCmap())
    base = set(cmap)
    taken = []
    for s in extras:
        x = TTFont(path(s))
        gs = x.getGlyphSet()
        for cp, gn in sorted(x.getBestCmap().items()):
            if cp in cmap or cp < 0x20 or (0x300 <= cp < 0x370) or cp >= 0xF000 or (0x2550 < cp < 0x2580) or (0x2588 < cp <= 0x259F):
                continue
            n = f'uni{cp:04X}'
            add(f, n, draw(gs, gn), x['hmtx'][gn][0])
            cmap[cp] = n
            taken.append(cp)
    for cp, same in ((0x394, 0x2206), (0x3BC, 0xB5)):
        if cp not in cmap and same in cmap:
            cmap[cp] = cmap[same]
    f.setGlyphOrder(list(f['glyf'].glyphOrder))
    gs = f.getGlyphSet()
    # Subscript digits: the superscripts lowered, so both faces have the full set.
    for i in range(10):
        lo, hi = 0x2080 + i, {0: 0x2070, 1: 0xB9, 2: 0xB2, 3: 0xB3}.get(i, 0x2070 + i)
        if lo in cmap:
            continue
        k, dy = (1, -430) if hi in cmap else (0.6, -130)
        source = cmap[hi if hi in cmap else 0x30 + i]
        pen, rec = TTGlyphPen(None), DecomposingRecordingPen(gs)
        gs[source].draw(rec)
        rec.replay(TransformPen(pen, (k, 0, 0, k, 0, dy)))
        adv = round(f['hmtx'][source][0] * k)
        n = f'uni{lo:04X}'
        add(f, n, pen.glyph(), adv)
        cmap[lo] = n
    b = BoundsPen(gs)
    gs[cmap[0x2212]].draw(b)
    thick = b.bounds[3] - b.bounds[1]
    cap = f['OS/2'].sCapHeight
    adv = 600 if 'Mono' in family else 620
    drawn = []
    for cp, (a, contours) in sorted(marks.build(thick, cap / 2, adv, cap).items()):
        if cp in cmap:
            continue
        n = f'uni{cp:04X}'
        add(f, n, mark_glyph(contours), a)
        cmap[cp] = n
        drawn.append(cp)
    f.setGlyphOrder(list(f['glyf'].glyphOrder))
    f['post'].extraNames = []
    f['post'].mapping = {}
    for t in f['cmap'].tables:
        if t.isUnicode():
            t.cmap = {k: v for k, v in cmap.items() if k <= 0xFFFF or t.format in (12, 13)}
    missing = sorted(CHARSET - set(cmap))
    if missing:
        raise SystemExit(f'{file} {weight}: no glyph for ' + ' '.join('%04X' % c for c in missing))
    style = NAMES[weight]
    n = f['name']
    n.names = [r for r in n.names if r.nameID in (0, 7, 8, 9, 11, 12, 13, 14)]
    plain = family if weight == 400 else f'{family} {style}'
    note = ('Subsets of the original font joined and symbol glyphs added for Prairie Static. ' + (
        'Based on IBM Plex Mono; renamed because the name "Plex" is reserved for the original.' if 'Mono' in family else 'Based on Barlow Condensed by The Barlow Project Authors.'))
    for i, s in ((1, plain), (2, 'Regular'), (3, f'PrairieStatic;{file}-{style};2'), (4, f'{family} {style}'), (5, 'Version 2.000'), (6, f'{file}-{style}'), (10, note),
                 (13, 'This Font Software is licensed under the SIL Open Font License, Version 1.1. This license is available with a FAQ at: https://openfontlicense.org'),
                 (14, 'https://openfontlicense.org'), (16, family), (17, style)):
        n.setName(s, i, 3, 1, 0x409)
        n.setName(s, i, 1, 0, 0)
    f['OS/2'].usWeightClass = weight
    f['OS/2'].recalcUnicodeRanges(f)
    f['OS/2'].recalcAvgCharWidth(f)
    os.makedirs(out, exist_ok=True)
    dst = os.path.join(out, f'{file}-{style}.ttf')
    f['head'].modified = f['head'].created
    f.recalcTimestamp = False
    f.save(dst)
    t = TTFont(dst)
    print(f'{os.path.basename(dst):32s} {os.path.getsize(dst):7d} bytes  {len(t.getBestCmap())} characters, {len(base)} from Latin, {len(taken)} from other subsets, {len(drawn)} drawn, stroke {thick:.0f}')
    print('   drawn:', ' '.join(chr(c) for c in drawn))
    return {'file': os.path.basename(dst), 'drawn': len(drawn)}


def main():
    src, out = sys.argv[1], sys.argv[2]
    for args in FACES:
        build(src, out, *args)
    for pkg, dst in (('barlow-condensed', 'OFL-BarlowCondensed.txt'), ('ibm-plex-mono', 'OFL-FieldbookMono.txt')):
        shutil.copyfile(os.path.join(src, pkg, 'package', 'LICENSE'), os.path.join(out, dst))


main()
