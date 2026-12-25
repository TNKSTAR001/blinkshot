"""Body shape from a recipe: macro targets (sex, age, muscle, weight, height, proportions, ancestry, bust) plus named detail targets.

The macro weights follow MakeHuman's own definition, so a recipe can be copied from or to MakeHuman's sliders.
"""
import numpy as np


def _tri(v):
    """-> min, average, max weights of a 0..1 slider with 0.5 in the middle"""
    hi, lo = max(0.0, v * 2 - 1), max(0.0, 1 - v * 2)
    return {'min': lo, 'max': hi, 'average': 1 - hi - lo}


def age_weights(years):
    """child, young, old: young peaks at 25 years, old at 90"""
    if years < 25:
        a = 0.1875 + (years - 10) / 15 * 0.3125 if years >= 10 else 0.1875 * years / 10
        young = max(0.0, (a - 0.1875) * 3.2)
        return {'child': 1 - young, 'young': young, 'old': 0.0}
    old = min(1.0, (years - 25) / 65)
    return {'child': 0.0, 'young': 1 - old, 'old': old}


def macro_weights(r):
    male = r.get('male', 1.0)
    sex = {'male': male, 'female': 1 - male}
    age = age_weights(r.get('age', 30))
    muscle, weight = _tri(r.get('muscle', 0.5)), _tri(r.get('weight', 0.5))
    height, prop = _tri(r.get('height', 0.5)), _tri(r.get('proportions', 0.6))
    cup, firm = _tri(r.get('cup', 0.5)), _tri(r.get('firmness', 0.5))
    eth = r.get('ancestry', {'caucasian': 1.0})
    tot = sum(eth.values())
    out = {}

    def add(name, w):
        if w > 1e-5:
            out[name] = out.get(name, 0) + w
    for s, ws in sex.items():
        for a, wa in age.items():
            for e, we in eth.items():
                add(f'macrodetails/{e}-{s}-{a}', ws * wa * we / tot)
            for m, wm in muscle.items():
                for w, ww in weight.items():
                    k = ws * wa * wm * ww
                    base = f'{s}-{a}-{m}muscle-{w}weight'
                    add(f'macrodetails/universal-{base}', k)
                    add(f'macrodetails/height/{base}-maxheight', k * height['max'])
                    add(f'macrodetails/height/{base}-minheight', k * height['min'])
                    add(f'macrodetails/proportions/{base}-idealproportions', k * prop['max'])
                    add(f'macrodetails/proportions/{base}-uncommonproportions', k * prop['min'])
                    if s == 'female':
                        for c, wc in cup.items():
                            for f, wf in firm.items():
                                add(f'breast/{base}-{c}cup-{f}firmness', k * wc * wf)
    return out


_PAIRS = (('decr', 'incr'), ('down', 'up'), ('backward', 'forward'), ('in', 'out'), ('concave', 'convex'), ('compress', 'uncompress'))


def detail_weights(details, targets):
    """{'nose/nose-width1': 0.3} or a full target name. Signed names pick decr/incr, down/up ... halves; 'L|R' names expand to both sides."""
    out = {}
    for name, v in details.items():
        names = [name.replace('*', s) for s in 'lr'] if '*' in name else [name]
        for n in names:
            if n in targets:
                out[n] = out.get(n, 0) + v
                continue
            for lo, hi in _PAIRS:
                if f'{n}-{lo}' in targets and f'{n}-{hi}' in targets:
                    t = f'{n}-{hi}' if v > 0 else f'{n}-{lo}'
                    out[t] = out.get(t, 0) + abs(v)
                    break
            else:
                raise KeyError(f'no target {n}')
    return out


def shape(base, targets, recipe):
    v = base.verts.copy()
    w = macro_weights(recipe)
    for k, x in detail_weights(recipe.get('details', {}), targets).items():
        w[k] = w.get(k, 0) + x
    for name, k in w.items():
        if name in targets:
            i, d = targets.get(name)
            v[i] += d * k
        elif not name.startswith(('breast/', 'macrodetails/')):
            raise KeyError(name)
    return v
