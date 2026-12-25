"""Paint recipes for the baked atlases. Every recipe sees texels as points on the model: position, normal, distance to the nearest sharp edge, openness
of the corner it sits in, metre uv. So chips follow edges, streaks run down, dust lies on ledges. Colours are linear inside, hex values are sRGB."""
import numpy as np
from kit import fbm3, noise3, sstep

F = np.float32
def lin(c): c = np.asarray(c, F); return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4).astype(F)
def hexlin(h): return lin([int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)])
def lum(a): return a @ np.array([.2126, .7152, .0722], F)
def sat(x): return np.clip(x, 0, 1)
def mix(a, b, t): t = np.asarray(t, F); return a + (b - a) * (t[:, None] if t.ndim == 1 and np.ndim(a) == 2 or (t.ndim == 1 and np.ndim(b) == 2) else t)
def ramp(t, stops): x = [s[0] for s in stops]; c = np.array([hexlin(s[1]) for s in stops]); return np.stack([np.interp(t, x, c[:, i]) for i in range(3)], -1).astype(F)
DUST = '#8d7759'

class Ctx:
    """n texels of one recipe on one model."""
    def __init__(s, **k): s.__dict__.update(k)
    def noise(s, f, k=0, octaves=3, stretch=(1, 1, 1)): return fbm3(s.p * np.array(stretch) * f + 7.31 * k + s.seed, 11 + k, octaves).astype(F)
    def along(s, f, k=0, octaves=3, ratio=.06):
        """Noise drawn out along the chart's v axis: grain, brushing, rolling marks."""
        q = np.column_stack([s.uv[:, 0] * f, s.uv[:, 1] * f * ratio, np.full(len(s.p), 3.7 * k + s.seed)]); return fbm3(q, 31 + k, octaves).astype(F)
    def runs(s, f=30, k=0): return s.noise(f, 40 + k, 3, (1, .05, 1))
    def tile(s, stem, metres, off=(0, 0), turn=False):
        from look import texture, fetch
        q = s.uv[:, ::-1] if turn else s.uv; q = q / np.asarray(metres, float) + off; out = []
        for e, srgb in (('_a', True), ('_n', False), ('_m', False)):
            t = texture(stem + e, srgb)
            if t is None: out.append(np.tile(np.array([.2, .2, .2, 1] if e == '_a' else [.5, .5, 1, 1] if e == '_n' else [0, 1, .5, .3], F), (len(s.p), 1))); continue
            l = np.log2(np.maximum(np.sqrt(t[0].shape[0] * t[0].shape[1] / np.prod(np.broadcast_to(metres, 2))) / s.dens, 1)); v = fetch(t, q, np.full(len(q), l)); out.append(v if v.shape[1] == 4 else np.column_stack([v, np.ones(len(v), F)]))
        n = out[1][:, :3] * 2 - 1
        if turn: n = np.column_stack([n[:, 1], n[:, 0], n[:, 2]])
        return out[0][:, :3], n, out[2]
    @property
    def up(s): return sat(s.n[:, 1])
    def fill(s, h): return np.tile(hexlin(h) if isinstance(h, str) else np.asarray(h, F), (len(s.p), 1))

RECIPES = {}
def recipe(*names):
    def deco(fn):
        for n in names: RECIPES[n] = fn
        return fn
    return deco

# ---------------------------------------------------------------- shared layers
def rust_colour(c, k=0): t = sat(.5 + .42 * c.noise(18, 60 + k) + .22 * c.noise(90, 61 + k, 2)); return ramp(t, [(0, '#2f1d14'), (.35, '#54301d'), (.62, '#7a4526'), (.85, '#94603a'), (1, '#a77a50')])
def dusted(c, d, amount=.35, tint=DUST):
    """Road and field dust: low, on ledges, in corners; wiped where hands and rain reach."""
    n = .5 + .33 * c.noise(5, 70) + .22 * c.noise(42, 71, 2); a = amount * (.75 * np.exp(-np.maximum(c.y, 0) / .45) + .55 * c.up ** 2 + .75 * (1 - c.ao) + .12) * np.clip(n * 1.5, 0, 1.6); a = sat(a) * c.dusty
    d['a'] = mix(d['a'], hexlin(tint) * (1 + .12 * c.noise(24, 72))[:, None], a * .85); d['s'] = d['s'] + (.10 - d['s']) * np.sqrt(a); d['m'] = d['m'] * (1 - a); return d
def cavity(c, d, k=.5): d['a'] = d['a'] * (1 - k * (1 - c.ao) ** 1.4)[:, None]; return d
def stains(c, d):
    """Streaks below the points a builder listed as leaking or rusting."""
    for kind, a in c.streaks:
        col = {'rust': '#5d351f', 'oil': '#17130f', 'soot': '#131211', 'lime': '#b9b3a3', 'fuel': '#3a2f22'}[kind]; a = sat(a); k = {'rust': .75, 'oil': .85, 'soot': .8, 'lime': .5, 'fuel': .6}[kind]; d['a'] = mix(d['a'], hexlin(col), a * k); d['s'] = d['s'] + ({'oil': .5, 'fuel': .4}.get(kind, .2) - d['s']) * a * .7; d['m'] = d['m'] * (1 - a)
    return d

# ---------------------------------------------------------------- paint on steel
def enamel(c, col, gloss=.52, chalk=.4, wear=.5, chips=.35, under='#6d655c', dust=.35, rust=.6, peel=0.0, streak=1.0):
    big, mid, fine, run = c.noise(1.1, 1), c.noise(6.5, 2), c.noise(70, 3, 2), c.runs(26); a = c.fill(col) * (1 + .05 * mid + .05 * run * streak + .06 * big)[:, None]
    sun = sat(.35 + .65 * c.n[:, 1]); k = sat(chalk * (.35 + .9 * sun) * (.8 + .55 * big + .35 * mid)); g = lum(a)[:, None]; a = mix(a, (a * .62 + g * .38) * 1.28 + .035, k)
    d_ = c.e - .0042 * wear * (1.05 + 1.7 * mid + 1.1 * c.noise(33, 4, 2)); edge = sstep(.0016, -.0008, d_) * (wear > 0); spot = c.noise(19, 5) + .30 * fine + .35 * big; t = np.quantile(spot[::max(1, len(spot) // 20000)], 1 - .035 * chips) if chips > 0 else 9; loose = sstep(t, t + .10, spot); chip = np.maximum(edge, loose); core = sat(chip * 1.9 - .75 + .35 * fine) * (chip > 0)
    if peel > 0: q = c.noise(3.2, 6, 4) + .5 * run; u = np.quantile(q[::max(1, len(q) // 20000)], 1 - peel); f = sstep(u - .02, u + .05, q); chip = np.maximum(chip, f); core = np.maximum(core, f * sat(.55 + .6 * mid))
    rc = rust_colour(c); halo = sstep(.012, .0, d_) * .3 * rust * sat(.5 + mid) * (wear > 0); a = mix(a, a * hexlin('#8a5a3c') / .22, sat(halo + .16 * rust * sat(run - .55 + .3 * big))); a = mix(a, c.fill(under), chip * .8); a = mix(a, mix(c.fill('#7e7b76'), rc, sat(rust * 1.35 + .3 * mid)), core)
    s = gloss * (1 - .55 * k) + .03 * fine - .04 * run; s = s + (.30 - s) * chip; d = dict(a=a, m=.55 * core * (1 - sat(rust * 1.3)), s=s, h=-.00030 * chip + .000015 * fine + .0002 * core * fine); return dusted(c, stains(c, cavity(c, d)), dust)
PAINTS = dict(
    red=dict(col='#8f2620', gloss=.50, chalk=.55, wear=.8, chips=.6), red2=dict(col='#7d2a22', gloss=.42, chalk=.75, wear=1.0, chips=1.0, rust=.8), cream=dict(col='#cfc3a0', gloss=.50, chalk=.35, wear=.6, chips=.4), white=dict(col='#cdcbc4', gloss=.50, chalk=.3, wear=.5, chips=.35), offwhite=dict(col='#bdb8aa', gloss=.38, chalk=.5, wear=.8, chips=.8, rust=.8),
    teal=dict(col='#3f6a68', gloss=.45, chalk=.7, wear=.9, chips=.8, rust=.8), green=dict(col='#3a5a3c', gloss=.42, chalk=.6, wear=1.0, chips=.9, rust=.8), yellow=dict(col='#c69a2b', gloss=.48, chalk=.4, wear=.8, chips=.7), orange=dict(col='#b5571f', gloss=.45, chalk=.5, wear=.8, chips=.7), blue=dict(col='#35506f', gloss=.42, chalk=.65, wear=.9, chips=.8, rust=.7),
    grey=dict(col='#8d908c', gloss=.46, chalk=.25, wear=.4, chips=.3), silver=dict(col='#a9a99f', gloss=.42, chalk=.5, wear=.8, chips=.9, rust=.9), charcoal=dict(col='#33343a', gloss=.42, chalk=.45, wear=.9, chips=.6), black=dict(col='#1d1d1e', gloss=.42, chalk=.35, wear=.9, chips=.6), implement=dict(col='#83271f', gloss=.35, chalk=.8, wear=1.4, chips=1.8, rust=.9, dust=.55), signwhite=dict(col='#d8d7d0', gloss=.55, chalk=.2, wear=.4, chips=.2), brown=dict(col='#4e3b2f', gloss=.4, chalk=.5, wear=.6, chips=.4))
for _k, _v in PAINTS.items(): RECIPES[_k] = (lambda v: lambda c: enamel(c, **v))(_v)
RECIPES['enamel'] = RECIPES['grey']

@recipe('galv')
def galv(c, rust=.35, dust=.3):
    a, n, m = c.tile('prop_farm_galv', .5); run, mid = c.runs(30), c.noise(6, 2); a = a * (1 + .10 * mid + .10 * run)[:, None]; e = sstep(.004, .0, c.e - .004 * rust * (1 + 2 * mid)); r = sat(e * rust * 2 + rust * sstep(.7, 1.3, mid + .6 * run)); a = mix(a, rust_colour(c), r * .9)
    d = dict(a=a, m=m[:, 0] * (1 - r), s=m[:, 3] + (.2 - m[:, 3]) * r, h=.0002 * r, n=n); return dusted(c, stains(c, cavity(c, d)), dust)
RECIPES['galvold'] = lambda c: galv(c, .95, .45)
@recipe('rust')
def rusty(c, dark=0.0, dust=.4): a = rust_colour(c) * (1 - dark); f = c.noise(60, 3, 2); d = dict(a=a, m=.12 + 0 * f, s=.20 + .06 * f, h=.0004 * f + .0004 * c.noise(18, 4)); return dusted(c, stains(c, cavity(c, d)), dust)
@recipe('steel')
def steel(c, dust=.25): run = c.along(120, 1); mid = c.noise(7, 2); r = sstep(.35, 1.0, mid + .35 * run); a = mix(c.fill('#9b9892') * (1 + .08 * run)[:, None], rust_colour(c), r * .8); d = dict(a=a, m=.95 * (1 - r), s=.62 - .35 * r + .05 * run, h=.00003 * run); return dusted(c, stains(c, cavity(c, d)), dust)
@recipe('blade')
def blade(c):
    """Disc steel scoured bright by soil at the rim, rust and dried earth towards the hub. uv v is the distance from the hub."""
    q = c.uv[:, 1]; mid, fine = c.noise(9, 2), c.noise(70, 3, 2); rub = c.along(90, 1, 3, .1); bright = sstep(.45, .85, q + .10 * mid); a = mix(rust_colour(c), c.fill('#a5a29b') * (1 + .10 * rub)[:, None], bright); soil = sstep(.1, .9, mid + .4 * fine + .5 * (1 - bright)) * .7; a = mix(a, c.fill('#6e573e'), soil * (1 - .7 * bright)); d = dict(a=a, m=.92 * bright * (1 - .5 * soil), s=.22 + .42 * bright - .2 * soil, h=.00005 * rub + .0008 * soil * fine); return cavity(c, d)
@recipe('chrome')
def chrome(c, dust=.2): mid = c.noise(12, 2); pit = sstep(.8, 1.05, mid + .5 * c.noise(90, 3, 2)); a = mix(c.fill('#c6c6c4'), rust_colour(c), pit * .8); d = dict(a=a, m=1 - pit, s=.86 - .5 * pit + .02 * mid, h=.0001 * pit); return dusted(c, stains(c, cavity(c, d, .3)), dust)
@recipe('alu')
def alu(c, dust=.3): run = c.runs(30); mid = c.noise(6, 2); a = c.fill('#b1b3b2') * (1 + .06 * mid + .05 * run)[:, None]; d = dict(a=a, m=.9 + 0 * mid, s=.50 + .05 * mid, h=0 * mid); return dusted(c, stains(c, cavity(c, d)), dust)
@recipe('zinc')
def zinc(c): return alu(c, .3)
@recipe('cast')
def cast(c, col='#4b4a47', dust=.4): f, mid = c.noise(80, 3, 2), c.noise(7, 2); a = mix(c.fill(col) * (1 + .06 * f)[:, None], rust_colour(c), sat(.25 + .5 * mid) * .7); d = dict(a=a, m=.35 + 0 * f, s=.27 + .05 * f, h=.00025 * f); return dusted(c, stains(c, cavity(c, d)), dust)
@recipe('greasy')
def greasy(c): d = cast(c, '#26231f', .25); g = sat(.55 + .5 * c.noise(9, 8)); d['a'] = mix(d['a'], hexlin('#15120e'), g * .75); d['s'] = d['s'] + (.55 - d['s']) * g * .6; return d
def plain(c, col, s=.35, dust=.35, h=0.0, var=.05, metal=0.0): mid, fine = c.noise(8, 2), c.noise(70, 3, 2); a = c.fill(col) * (1 + var * mid + .5 * var * fine)[:, None]; d = dict(a=a, m=metal + 0 * mid, s=s + .03 * fine, h=h * fine); return dusted(c, stains(c, cavity(c, d)), dust)
for _k, _v in dict(plastic=dict(col='#232323', s=.34), vinyl=dict(col='#2c2a29', s=.36, h=.0002), hose=dict(col='#20201f', s=.30, h=.0001), porcelain=dict(col='#5a2f1d', s=.82, dust=.2), porcelaingrey=dict(col='#8f979b', s=.80, dust=.2), polymer=dict(col='#6f7376', s=.45, dust=.2), lensamber=dict(col='#c4660f', s=.80, dust=.3), lensred=dict(col='#8c120d', s=.80, dust=.3), lensclear=dict(col='#c9cbc6', s=.86, dust=.2), white_plastic=dict(col='#c8c5ba', s=.40), concrete=dict(col='#8d877b', s=.12, h=.0006, var=.14), dark=dict(col='#0c0b0a', s=.15, dust=.1), copper=dict(col='#5b7566', s=.30, dust=.2), foam=dict(col='#8a6a35', s=.15), straw=dict(col='#a18a57', s=.18, var=.25), canvas=dict(col='#6e6756', s=.12, var=.1)).items(): RECIPES[_k] = (lambda v: lambda c: plain(c, **v))(_v)
@recipe('rubber')
def rubber(c, dust=.55): a, n, m = c.tile('bld_rubber', .5); mid = c.noise(7, 2); a = a * (1 + .1 * mid)[:, None]; d = dict(a=a, m=0 * mid, s=m[:, 3], h=0 * mid, n=n); return dusted(c, cavity(c, d, .6), dust, '#86704f')
def lumber(c, grey=.6, tint='#ffffff', dust=.3, wear=.6, stem='bld_framing_lumber', metres=(.5, 1.0)):
    """Sawn wood, grain along v, silvered by weather."""
    off = (c.seed * .37 % 1, c.seed * .71 % 1); a, n, m = c.tile(stem, metres, off); a = a * hexlin(tint); g = sat(grey * (.8 + .5 * c.noise(4, 2) + .3 * c.along(60, 3))); check = sstep(.75, 1.15, c.along(110, 5, 3, .03) + .25 * c.noise(5, 6)); a = mix(a, lum(a)[:, None] * hexlin('#a39c8e') / .34 * 1.05, g); a = a * (1 - .62 * check)[:, None]; e = sstep(.006, 0, c.e - .003 * wear * (1 + 2 * c.noise(20, 7))); a = mix(a, a * 1.18, e * .6); d = dict(a=a, m=0 * g, s=.16 + .08 * (1 - g), h=-.0012 * check, n=n); return dusted(c, stains(c, cavity(c, d)), dust)
RECIPES['lumber'] = lumber; RECIPES['lumbernew'] = lambda c: lumber(c, .15); RECIPES['oldboard'] = lambda c: lumber(c, .9, '#cdb79b')
@recipe('endgrain')
def endgrain(c, col='#8f7a5a'): q = c.uv - np.round(c.uv); r = np.hypot(q[:, 0], q[:, 1]); ring = .5 + .5 * np.sin(r * 900 + 2.2 * c.noise(12, 2)); a = c.fill(col) * (.72 + .33 * ring + .08 * c.noise(60, 3))[:, None]; d = dict(a=mix(a, lum(a)[:, None] * hexlin('#99907f') / .3, .5), m=0 * r, s=.12 + 0 * r, h=.0004 * ring); return dusted(c, cavity(c, d), .3)

def recipe_for(name, lib=None):
    if name in RECIPES: return RECIPES[name]
    if name.startswith('tile:'):
        e = lib[name[5:]]; t = 1 / np.array(e.get('tiling', [1, 1]), float); stem = e['albedo'].rsplit('_', 1)[0]
        def fn(c):
            a, n, m = c.tile(stem, t); d = dict(a=a * np.array(e.get('color', [1, 1, 1])[:3], F), m=m[:, 0] * e.get('metallic', 1.0), s=m[:, 3] * e.get('smoothness', 1.0), h=0 * m[:, 0], n=n); return d
        return fn
    raise KeyError('no recipe ' + name)

# ---------------------------------------------------------------- lettering and signs, painted with PIL at 4x
def _font(name, px):
    import os; from PIL import ImageFont; from look import RES
    p = os.path.join(RES, 'Fonts', {'cond': 'BarlowCondensed-SemiBold.ttf', 'condm': 'BarlowCondensed-Medium.ttf', 'condr': 'BarlowCondensed-Regular.ttf', 'mono': 'FieldbookMono-Medium.ttf'}[name]); return ImageFont.truetype(p, px)
def lettering(lines, w, h, ppm=700, colour='#e8e4d8', font='cond', track=0.0, pad=0.0, bg=None, border=None, stretch=1.0, stencil=False, align='c', shadow=None):
    """RGBA picture w x h metres. lines: [(text, height in metres[, colour])]. stretch widens the letters; stencil cuts bridges."""
    from PIL import Image, ImageDraw
    k = 2; W, H = max(8, int(w * ppm * k)), max(8, int(h * ppm * k)); im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); dr = ImageDraw.Draw(im)
    if bg: dr.rectangle([0, 0, W, H], fill=bg)
    if border: b = max(1, int(border[1] * ppm * k)); dr.rectangle([b, b, W - b - 1, H - b - 1], outline=border[0], width=max(1, int(border[2] * ppm * k)) if len(border) > 2 else b)
    rows = []
    for l in lines:
        t, size = l[0], l[1]; col = l[2] if len(l) > 2 else colour; f = _font(font, max(6, int(size * ppm * k / .7))); tr = track * size * ppm * k; ws = [f.getlength(ch) + tr for ch in t]; tw = int(sum(ws) - tr) + 4; asc, desc = f.getmetrics(); r = Image.new('L', (max(tw, 4), asc + desc), 0); d2 = ImageDraw.Draw(r); x = 0.0
        for ch, cw in zip(t, ws): d2.text((x, 0), ch, fill=255, font=f); x += cw
        box = r.getbbox() or (0, 0, 4, 4); r = r.crop((0, box[1], r.width, box[3])); r = r.resize((max(1, int(r.width * stretch)), r.height), Image.LANCZOS)
        if stencil:
            g = ImageDraw.Draw(r); x = 0
            for ch, cw in zip(t, ws):
                if ch in 'ABDOPQR0468': g.rectangle([int((x + cw * .44) * stretch), 0, int((x + cw * .54) * stretch), r.height], fill=0)
                x += cw
        lim = W * (1 - 2 * pad / max(w, 1e-6))
        if r.width > lim: r = r.resize((int(lim), max(1, int(r.height * min(1, lim / r.width * 1.12)))), Image.LANCZOS)
        rows.append((r, col, int(size * ppm * k * .42) if len(l) < 4 else int(l[3] * ppm * k)))
    tot = sum(r.height for r, _, _ in rows) + sum(g for _, _, g in rows[:-1]); y = (H - tot) // 2
    for r, col, gap in rows:
        x = {'c': (W - r.width) // 2, 'l': int(pad * ppm * k), 'r': W - r.width - int(pad * ppm * k)}[align]
        if shadow: off = int(shadow[1] * ppm * k); im.paste(Image.new('RGBA', r.size, shadow[0]), (x + off, y + off), r)
        im.paste(Image.new('RGBA', r.size, col), (x, y), r); y += r.height + gap
    return im.resize((W // k, H // k), Image.LANCZOS)
