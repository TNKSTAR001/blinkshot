"""Tiling materials for the vehicles: plastics, rubber, metals, cloth-like surfaces, tyre, lenses, glass dirt."""
import sys
from texkit import *
from export import SOLID, SLOT, SOLID_N
def solid():
    n = 128; a, m = np.zeros((n, n, 3), np.float32), np.zeros((n, n, 4), np.float32); k = n // SOLID_N; m[..., 1] = 1
    for name, i in SLOT.items(): c, me, sm = SOLID[name]; y, x = (i // SOLID_N) * k, (i % SOLID_N) * k; a[y:y + k, x:x + k] = c; m[y:y + k, x:x + k] = (me, 1, .5, sm)
    save('veh_solid_a', np.concatenate([a, np.ones((n, n, 1), np.float32)], -1)); save('veh_solid_m', m, 'm')
def grain():
    """Moulded plastic grain, tile 0.20 m: leather-like cells with fine pores; the albedo is a near-white grunge that material colours multiply."""
    n = 1024; d1, d2, _ = cells(n, 150 ** 2, 1); g = step(0, .34, d2 - d1) * .7 + .3 * step(.1, .5, d1); g = gaussian_filter(g, .8, mode='wrap') + .10 * noise(n, n, 150, 500, .3, 2); h = g * 1.5e-4; save('veh_grain_n', normal(h, .20), 'n')
    s1, s2 = noise(n, n, 1, 14, 1.0, 3), noise(n, n, 8, 90, .8, 4); sc = np.clip(step(2.1, 3.2, aniso(n, n, 1, 6, 60, 300, 5)) + step(2.4, 3.4, aniso(n, n, 60, 300, 1, 5, 6)), 0, 1); lint = step(3.0, 3.8, noise(n, n, 120, 400, 0, 7))
    v = .93 + .035 * s1 + .018 * s2 + .05 * (g - .5) + .10 * sc + .16 * lint; save('veh_grain_a', np.clip(v, 0, 1.0)[..., None] * np.array([1, .992, .975], np.float32)); save('veh_grain_m', mask(0, .80 + .20 * step(.1, .7, g), g, np.clip(.80 + .10 * s1 - .10 * s2 * .5 - .25 * lint + .06 * sc, .3, 1.0)), 'm')
def rubber():
    n = 512; g = noise(n, n, 40, 250, .4, 11); s = noise(n, n, 1, 12, 1.1, 12); sp = step(2.2, 3.2, noise(n, n, 60, 220, .2, 13)); save('veh_rubber_n', normal(g * 2.2e-5, .16), 'n'); v = .86 + .07 * s + .05 * g * .5; a = np.clip(v, 0, 1)[..., None] * np.array([1, .985, .96], np.float32); save('veh_rubber_a', mix(a, np.array([1.0, .95, .86], np.float32), .6 * sp + .16 * step(.4, 2, s))); save('veh_rubber_m', mask(0, .88 + .12 * step(-1, 1, g), .5 + .2 * g, np.clip(.80 + .13 * s - .35 * sp, .2, 1)), 'm')
def rust(n, seed, amount):
    """Rust colour, height and cover on a tile."""
    c = noise(n, n, 2, 60, 1.25, seed) + .45 * noise(n, n, 40, 400, .5, seed + 1); cov = step(amount, amount + .5, c); t = noise(n, n, 6, 200, .8, seed + 2); col = mix(np.array([.235, .125, .075], np.float32), np.array([.46, .25, .12], np.float32), np.clip(.5 + .35 * t, 0, 1)); return col, cov, t
def metals():
    n = 1024; y = np.arange(n)
    # chassis black over road dirt and rust, tile 0.6 m
    for name, seed, amt, base, sm in (('veh_chassis', 21, .85, (.135, .130, .125), .42), ('veh_iron', 31, -.35, (.30, .265, .235), .30)):
        col, cov, t = rust(n, seed, amt); d = noise(n, n, 1, 30, 1.1, seed + 5); a = flat(n, n, base) * (1 + .10 * noise(n, n, 4, 200, .7, seed + 6))[..., None]; a = mix(a, col, cov * .92); dust = np.clip(.26 + .20 * d, 0, .75); a = mix(a, np.array([.50, .42, .32], np.float32), dust * .55); h = cov * (.6 + .3 * t) * 3.2e-4 + noise(n, n, 60, 400, .4, seed + 7) * 1.6e-5; save(name + '_a', a); save(name + '_n', normal(gaussian_filter(h, .7, mode='wrap'), .6), 'n'); save(name + '_m', mask(np.where(name == 'veh_iron', .25, .0) * (1 - cov), 1 - .25 * cov * step(0, 1, -t), .4 + .3 * cov, np.clip(sm * (1 - .75 * cov) * (1 - .7 * dust) + .04, .05, 1)), 'm')
    # aluminium: worn brushed sheet, tile 0.5 m
    br = aniso(n, n, 1, 10, 90, 500, 41); s = noise(n, n, 1, 20, 1.1, 42); ox = step(.9, 2.0, noise(n, n, 6, 120, .9, 43)); sc = step(2.6, 3.6, aniso(n, n, 1, 8, 40, 400, 44)) + step(2.8, 3.6, aniso(n, n, 40, 400, 1, 8, 45)); v = .80 + .03 * br + .04 * s - .12 * ox + .08 * sc; save('veh_alloy_a', np.clip(v, 0, 1)[..., None] * np.array([1, .995, .98], np.float32)); save('veh_alloy_n', normal((br * 2.2e-6 - ox * 1.0e-5 - np.clip(sc, 0, 1) * 1.2e-5), .5), 'n'); save('veh_alloy_m', mask(.95 - .45 * ox, 1 - .10 * ox, .5, np.clip(.62 + .05 * br + .08 * s - .30 * ox, .1, .9)), 'm')
    # chrome: tiny pits with haze round them, tile 0.5 m
    d1, _, i = cells(n, 46 ** 2, 51); r = rng(52).random(int(i.max()) + 1)[i]; on = rng(53).random(int(i.max()) + 1)[i] < np.clip(.10 + .22 * step(-.2, 1.6, noise(n, n, 1, 6, 1, 54)), 0, 1); pit = on * step(.06 + .09 * r, .02, d1); halo = on * step(.45, .05, d1) * (.35 + .5 * r); s = noise(n, n, 1, 16, 1.1, 55); hz = noise(n, n, 20, 200, .6, 56); a = mix(flat(n, n, (.86, .86, .85)), np.array([.33, .20, .12], np.float32), np.clip(pit + halo * .22, 0, 1)); a = mix(a, np.array([.60, .55, .47], np.float32), np.clip(.05 + .05 * s, 0, .3)); save('veh_chrome_a', a); save('veh_chrome_n', normal(-pit * 5e-5 + halo * 1.2e-5, .5), 'n'); save('veh_chrome_m', mask(np.clip(1 - pit * .9 - halo * .15, 0, 1), 1 - .4 * pit, .5, np.clip(.935 - .55 * pit - .32 * halo - .035 * np.maximum(s, 0) - .012 * hz, .1, .97)), 'm')
    # tread plate for the toolbox lid: raised lozenges, tile 0.12 m
    n2 = 512; yy, xx = np.mgrid[0:n2, 0:n2] / n2 * 4; h = np.zeros((n2, n2), np.float32)
    for ox_, oy_, an in ((0, 0, 45), (.5, .5, -45), (0, .5, -45), (.5, 0, 45)):
        u, v = (xx - ox_ * 1.0) % 1 - .5, (yy - oy_ * 1.0) % 1 - .5; c, s_ = math.cos(math.radians(an)), math.sin(math.radians(an)); a_, b_ = u * c + v * s_, -u * s_ + v * c; q = (np.abs(a_) / .245) ** 2 + (np.abs(b_) / .075) ** 2 * (1 + 0); h = np.maximum(h, step(1.0, .35, q)) if an else h
    h = gaussian_filter(h, 1.0, mode='wrap'); w = noise(n2, n2, 1, 10, 1, 61); save('veh_tread_n', normal(h * 1.1e-3 + aniso(n2, n2, 1, 8, 60, 250, 62) * 2e-6, .12), 'n'); save('veh_tread_a', np.clip(.72 + .14 * h + .05 * w, 0, 1)[..., None] * np.array([1, .992, .97], np.float32)); save('veh_tread_m', mask(.92, .75 + .25 * h, h, np.clip(.42 + .26 * h + .06 * w, .1, .9)), 'm')
def wheel():
    """Painted steel wheel: silver enamel, brake dust, chips; tile 0.5 m."""
    n = 1024; s = noise(n, n, 1, 18, 1.1, 71); f = noise(n, n, 100, 500, .1, 72); ch = step(2.35, 2.9, noise(n, n, 25, 160, .5, 73) + .5 * noise(n, n, 2, 8, 1, 74)); d = np.clip(.18 + .16 * s + .10 * noise(n, n, 10, 80, .8, 75), 0, .8); a = flat(n, n, (.63, .63, .62)) * (1 + .025 * f)[..., None]; a = mix(a, np.array([.27, .20, .15], np.float32), d); a = mix(a, np.array([.30, .17, .10], np.float32), ch); save('veh_wheel_a', a); save('veh_wheel_n', normal(noise(n, n, 60, 300, .3, 76) * 6e-6 - ch * 8e-5, .5), 'n'); save('veh_wheel_m', mask(.55 * (1 - d) * (1 - ch), 1 - .3 * ch, .5 - .3 * ch, np.clip(.66 - .50 * d - .4 * ch, .08, .8)), 'm')
def liner():
    """Drop-in bed liner: pebbled black polyethylene, scraped grey, with dirt and straw; tile 0.9 m."""
    n = 1024; p = noise(n, n, 120, 420, .2, 81); sc = np.zeros((n, n), np.float32)
    for k in range(5): q = step(2.5, 3.3, aniso(n, n, 1, 5, 80, 500, 82 + k)); q = np.roll(q, k * 137, 0); sc = np.maximum(sc, q * step(-.2, .8, noise(n, n, 1, 5, 1, 90 + k)))
    im = Image.new('L', (n, n), 0); d = ImageDraw.Draw(im); r = rng(95)
    for _ in range(90): x, y, a, l = r.random() * n, r.random() * n, r.random() * 6.3, 8 + r.random() * 34; [d.line((x + i, y + j, x + i + math.cos(a) * l, y + j + math.sin(a) * l), int(130 + r.random() * 125), 1 + int(r.random() * 1.6)) for i in (-n, 0, n) for j in (-n, 0, n)]
    st = np.asarray(im, np.float32) / 255; dirt = np.clip(.20 + .22 * noise(n, n, 1, 24, 1.1, 96) + .10 * noise(n, n, 30, 200, .5, 97), 0, .85); a = flat(n, n, (.125, .125, .128)) * (1 + .07 * p)[..., None]; a = mix(a, np.array([.33, .33, .325], np.float32), sc * .75); a = mix(a, np.array([.43, .355, .27], np.float32), dirt * .62); a = mix(a, np.array([.72, .60, .34], np.float32), st); save('veh_liner_a', a); save('veh_liner_n', normal(p * 3.0e-5 - sc * 4e-5 + gaussian_filter(st, .7) * 6e-4 + dirt * 1.2e-4, .9), 'n'); save('veh_liner_m', mask(0, .9 + .1 * step(-1, 1, p) - .1 * dirt, .4 + .3 * dirt, np.clip(.34 - .22 * dirt + .05 * sc, .06, .6)), 'm')
def soft():
    # carpet: looped pile, tile 0.25 m
    n = 1024; d1, d2, i = cells(n, 120 ** 2, 101); r = rng(102).random(int(i.max()) + 1)[i]; p = step(.75, .05, d1); f = noise(n, n, 200, 512, 0, 103); s = noise(n, n, 1, 10, 1.1, 104); v = .19 + .07 * p * (.7 + .6 * r) + .018 * f + .012 * s; a = np.clip(v, 0, 1)[..., None] * np.array([1.05, .985, .90], np.float32); dt = step(.7, 2.2, noise(n, n, 3, 80, 1.0, 105)); sp = step(2.6, 3.3, noise(n, n, 60, 260, .2, 106)); a = mix(a, np.array([.47, .39, .29], np.float32), .42 * dt + .5 * sp); save('veh_carpet_a', a); save('veh_carpet_n', normal((p * (.6 + .6 * r) + .12 * f) * 7e-4, .25), 'n'); save('veh_carpet_m', mask(0, .45 + .55 * p, p, .06), 'm')
    # headliner: brushed knit, tile 0.2 m
    n = 512; k = noise(n, n, 60, 250, .3, 111); s = noise(n, n, 1, 6, 1, 112); a = np.clip(.66 + .025 * k + .012 * s, 0, 1)[..., None] * np.array([1, .965, .90], np.float32); save('veh_headliner_a', a); save('veh_headliner_n', normal(k * 3.5e-5, .20), 'n')
    # bag canvas: plain weave nylon, tile 0.08 m
    n = 512; y, x = np.mgrid[0:n, 0:n] / n * 2 * np.pi * 40; w = np.where((np.sin(x) * np.sin(y)) > 0, np.abs(np.sin(x)), np.abs(np.sin(y))); s = noise(n, n, 1, 10, 1, 121); save('veh_canvas_a', np.clip(.235 + .07 * (w - .5) + .02 * s, 0, 1)[..., None] * np.array([1.0, .98, .83], np.float32)); save('veh_canvas_n', normal(gaussian_filter(w, .7, mode='wrap') * 1.6e-4, .08), 'n')
def tyre():
    """2048 x 512: v 0-0.55 is the sidewall from bead to shoulder, half the circumference (read twice round); the rest is tread rubber."""
    W, H = 2048, 512; side_h = int(H * .55); S = Sheet(W, H, 0, 2, 'L'); yy = lambda f: H - f * side_h             # f 0 bead .. 1 shoulder
    big = Sheet(W, H, 0, 2, 'L')
    for x0, t in ((512, 'PLAINSMAN'), (1536, 'PLAINSMAN')): big.text(x0, yy(.60), t, 'work', 74, 255, track=9)
    sm = Sheet(W, H, 0, 2, 'L'); sm.text(1024, yy(.60), 'A/T', 'work', 62, 255, track=5); sm.text(24, yy(.60), 'A/T', 'work', 62, 255, 'lm', track=5); 
    for x0, t in ((512, 'LT265/70R17   121/118S   M+S'), (1536, 'TUBELESS   RADIAL   LOAD RANGE E')): sm.text(x0, yy(.27), t, 'sansb', 21, 255, track=2)
    for x0, t in ((1024, 'FICTIONAL TYRE CO.  CALLOWAY'), (30, 'MAX LOAD 1450 KG AT 550 KPA')): sm.text(x0 if x0 > 99 else x0, yy(.20), t, 'sans', 13, 235, 'mm' if x0 > 99 else 'lm', track=1)
    L = gaussian_filter(big.array(), .6), gaussian_filter(sm.array(), .5); f = np.clip((H - (np.arange(H) + .5)) / side_h, 0, 2)[:, None] * np.ones((1, W)); x = (np.arange(W) + .5)[None] / W; r = np.zeros((H, W), np.float32)
    for c, w, h in ((.10, .014, .7), (.14, .010, .4), (.385, .006, .5), (.80, .010, .8), (.835, .010, .6), (.93, .012, .5)): r += h * np.exp(-((f - c) / w) ** 2)
    ribs = (step(.84, .855, f) * step(.925, .91, f)) * (.5 + .5 * np.sign(np.sin(x * 2 * np.pi * 110))); micro = noise(H, W, 60, 700, .3, 131); g = noise(H, W, 1, 24, 1.1, 132); tr = f > 1.0; ring = aniso(H, W, 0, 2, 20, 120, 133) * .4
    hgt = r * 3.5e-4 + ribs * 3.0e-4 + L[0] * 6.5e-4 + L[1] * 4.0e-4 + ring * 1.5e-5 + micro * 1.4e-5; scale = np.pi * .33 / W; nrm = normal(hgt, np.pi * .33, wrap=True); base = flat(H, W, (.118, .114, .110)) * (1 + .05 * micro + .07 * g + .05 * ring)[..., None]; dust = np.clip(.30 + .18 * g + .30 * step(.75, 1.0, f) - .22 * L[0] - .1 * L[1] + .22 * r + .30 * tr, 0, .9); a = mix(base, np.array([.47, .395, .30], np.float32), dust * .62); wl = L[0] * .30; a = mix(a, np.array([.60, .585, .55], np.float32), wl)
    stones = step(2.5, 3.2, noise(H, W, 80, 400, .2, 134)) * tr; a = mix(a, np.array([.52, .46, .38], np.float32), stones * .8); save('veh_tyre_a', a); save('veh_tyre_n', nrm, 'n'); save('veh_tyre_m', mask(0, np.clip(1 - .25 * r * 0 - .10 * dust, 0, 1), np.clip(.4 + .3 * dust, 0, 1), np.clip(.30 - .22 * dust + .10 * L[0], .06, .5)), 'm')
def lens():
    """Pressed lens optics: vertical flutes crossed by shallow rows, tile 0.04 m; reflector ribs share it."""
    n = 256; y, x = np.mgrid[0:n, 0:n] / n; fl = np.abs(np.sin(x * np.pi * 8)); rw = np.abs(np.sin(y * np.pi * 5)); h = (1 - fl ** 2) * -4.5e-4 + (rw ** .5) * 1.5e-4; save('veh_lens_n', normal(gaussian_filter(h, .8, mode='wrap'), .04), 'n')
def glass():
    # general pane dirt: thin dust, dried water spots; RGB colour, A cover, tile 1 m
    n = 1024; s = noise(n, n, 1, 20, 1.1, 141); f = noise(n, n, 60, 400, .4, 142); d1, _, i = cells(n, 34 ** 2, 143); q = rng(144).random(int(i.max()) + 1)[i]; ring = np.where(q < .30, np.exp(-((d1 - .10 - .10 * q) / .022) ** 2), 0); run = np.clip(aniso(n, n, 12, 120, 0, 3, 145), 0, 3); cov = np.clip(.055 + .035 * s + .012 * f + .13 * ring + .028 * run, 0, .5); save('veh_glass_a', np.concatenate([flat(n, n, (.62, .56, .47)), cov[..., None].astype(np.float32)], -1))
    # windshield 1.782 x 0.955 m: clean fans where the blades sweep, dust and bugs outside, stone chips
    W, H = 2048, 1024; X, Y = np.meshgrid((np.arange(W) + .5) / W * 1.782, (1 - (np.arange(H) + .5) / H) * .955); s, f = noise(H, W, 1, 24, 1.1, 151), noise(H, W, 60, 700, .4, 152); clean = np.zeros((H, W), np.float32); edge = clean.copy(); x0 = .891
    for px, L0, L1 in ((x0 + .505, .085, .585), (x0 - .125, .085, .585)): dx, dy = X - px, Y - .060; r = np.hypot(dx, dy); an = np.degrees(np.arctan2(dy, -dx)); w = step(L0 - .01, L0 + .01, r) * step(L1 + .008, L1 - .008, r) * step(1, 4, an) * step(109, 104, an); clean = np.maximum(clean, w); edge = np.maximum(edge, np.exp(-((r - L1 - .010) / .010) ** 2) * (an > 2) * (an < 108) + np.exp(-((an - 109) / 1.6) ** 2) * (r > L0) * (r < L1)); 
    arcs = sum(np.clip(np.sin(np.hypot(X - px, Y - .06) * 900 + 3 * s), .75, 1) - .75 for px in (x0 + .505, x0 - .125)); cov = np.clip(.17 + .06 * s + .02 * f, .03, .5) * (1 - .90 * clean) + .22 * edge + clean * (.010 + .035 * arcs) + .20 * step(.10, .0, Y) + .10 * step(.80, .95, Y); col = flat(H, W, (.60, .53, .43)); r = rng(153); spots = Image.new('L', (W, H), 0); d = ImageDraw.Draw(spots)
    for _ in range(70):
        x, y = r.random() * W, r.random() ** .8 * H
        if clean[int(min(y, H - 1)), int(min(x, W - 1))] > .5 and r.random() < .75: continue
        q = 2 + r.random() ** 3 * 10
        for _k in range(6): a_, l = r.random() * 6.3, q * r.random(); d.ellipse((x + math.cos(a_) * l - q * .35, y + math.sin(a_) * l - q * .35, x + math.cos(a_) * l + q * .35, y + math.sin(a_) * l + q * .35), fill=int(120 + r.random() * 120))
    b = gaussian_filter(np.asarray(spots, np.float32) / 255, .7); col = mix(col, np.array([.36, .30, .16], np.float32), b); cov = np.clip(cov + b * .55, 0, .75); save('veh_glass_front_a', np.concatenate([col, cov[..., None].astype(np.float32)], -1))
def lamps(): n = 256; y, x = np.mgrid[0:n, 0:n] / n; h = np.abs(np.sin(x * np.pi * 6)) * 2.5e-4; save('veh_reflector_n', normal(gaussian_filter(h.astype(np.float32), 1, mode='wrap'), .06), 'n')
if __name__ == '__main__':
    todo = sys.argv[1:] or ['solid', 'grain', 'rubber', 'metals', 'wheel', 'liner', 'soft', 'tyre', 'lens', 'glass', 'lamps']
    for t in todo: globals()[t]()
    print(len(WROTE), 'files', sum(os.path.getsize(p) for p in WROTE) // 1024, 'KB')
