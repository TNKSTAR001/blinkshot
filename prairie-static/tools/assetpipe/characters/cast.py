"""Who the people are: body and face recipes, colouring, hair, outfits. Face details are MakeHuman target names (signed; * = both sides), asymmetry goes in with l/r names."""

CAST = {
    # Two leads
    'lead_f': dict(
        shape=dict(male=0.0, age=33, muscle=.62, weight=.52, height=.60, proportions=.55, cup=.42, firmness=.6, ancestry=dict(caucasian=.52, asian=.33, african=.15), details={
            'head/head-square': .12, 'head/head-fat': -.05, 'head/head-scale-vert': -.10, '*-dummy': 0,
            'cheek/*-cheek-bones': .55, 'cheek/*-cheek-volume': -.10, 'cheek/*-cheek-inner': -.15,
            'nose/nose-hump': .28, 'nose/nose-width2': .18, 'nose/nose-width1': -.10, 'nose/nose-point-width': -.10, 'nose/nose-scale-depth': .12, 'nose/nose-nostrils-width': .10,
            'mouth/mouth-lowerlip-volume': .18, 'mouth/mouth-upperlip-volume': .05, 'mouth/mouth-scale-horiz': .16, 'mouth/mouth-angles': -.06,
            'chin/chin-width': .22, 'chin/chin-prominent': .10, 'chin/chin-jaw-drop': -.10,
            'eyebrows/eyebrows-trans-down': .25, 'eyes/*-eye-height2': -.18, 'eyes/*-eye-bag': .18, 'eyes/*-eye-scale': -.10,
            'eyes/l-eye-height1': -.10, 'eyes/r-eye-corner2': -.14, 'nose/nose-trans-out': .10, 'mouth/mouth-trans-in': .05, 'cheek/l-cheek-volume': .12, 'ears/l-ear-wing': .25, 'ears/r-ear-wing': .10}),
    ),
    'lead_m': dict(
        shape=dict(male=1.0, age=47, muscle=.58, weight=.62, height=.55, proportions=.48, ancestry=dict(caucasian=.92, african=.08), details={
            'head/head-rectangular': .25, 'head/head-fat': .10, 'forehead/forehead-scale-vert': .15, 'forehead/forehead-temple': -.20,
            'cheek/*-cheek-bones': .15, 'cheek/*-cheek-volume': -.22, 'cheek/*-cheek-inner': -.25,
            'nose/nose-hump': .40, 'nose/nose-width2': .30, 'nose/nose-point-width': .28, 'nose/nose-scale-vert': .12, 'nose/nose-volume': .15, 'nose/nose-point': -.12,
            'mouth/mouth-scale-horiz': .18, 'mouth/mouth-lowerlip-volume': -.20, 'mouth/mouth-upperlip-volume': -.40, 'mouth/mouth-angles': -.16, 'mouth/mouth-laugh-lines': -.35,
            'chin/chin-width': .25, 'chin/chin-prominent': .18, 'chin/chin-cleft': .15, 'neck/neck-double': .22, 'neck/neck-scale-horiz': .12,
            'eyebrows/eyebrows-trans-down': .42, 'eyebrows/eyebrows-trans-forward': .25, 'eyes/*-eye-height2': -.30, 'eyes/*-eye-height1': -.12, 'eyes/*-eye-bag': .45, 'eyes/*-eye-scale': -.16, 'eyes/*-eye-eyefold-angle': -.35,
            'eyes/r-eye-height2': -.10, 'eyes/l-eye-corner2': -.18, 'nose/nose-trans-in': .16, 'mouth/mouth-trans-out': .08, 'cheek/r-cheek-volume': -.12, 'ears/*-ear-scale': .18, 'ears/*-ear-lobe': .25, 'ears/l-ear-wing': .30, 'ears/r-ear-wing': .42}),
    ),
}
for _c in CAST.values():
    _c['shape']['details'].pop('*-dummy', None)
CAST['lead_f']['skin'] = dict(src='skin_young_caucasian_female_bare.jpg', tone='#c48f6c', lip='#96524a', tan=.9, tired=.55, freckles=.45, lines=.22, pores=.9, flush=.9, hair_color='#1f1512', seed=5, stubble=0.0, scalp=.75, veins=.35, smooth=.40)
CAST['lead_m']['skin'] = dict(src='skin_middleage_caucasian_male_bare.jpg', tone='#d4a083', lip='#a56a5e', tan=1.25, tired=.85, freckles=.18, spots=.5, threads=.8, lines=.85, pores=1.25, flush=1.35, stubble=.95, stubble_color='#5b5049', hair_color='#4a382a', seed=11, scalp=.45, hairline=.6, veins=.9, smooth=.40)
