"""Builds vehicle_harrow_1500 (three detail levels) and its collision outline.

    python harrow_build.py            everything: about two minutes on two threads
    python harrow_build.py --draft    fewer occlusion rays

Model space is glTF: +X left (driver), +Y up, +Z forward, metres, origin on the ground midway between the axles. The game loader mirrors X.
"""
import sys, os, json, pickle, time, zlib
import numpy as np
from kit import *
import kit, bake
from export import *
from surf_harrow import *
import body_harrow, front_harrow, bed_harrow, wheels_harrow, chassis_harrow, details_harrow, gear_harrow, dash_harrow, cabin_harrow
from fastview import BUILD
NAME = 'vehicle_harrow_1500'; ATLAS = (4096, 2048)
MERGE = {'steps': 'frame', 'driveshafts': 'frame', 'exhaust': 'frame', 'cowl': 'cab', 'roof_rack': 'cab', 'floorpan': 'cab', 'dash': 'interior', 'interior_trim': 'interior', 'interior_floor': 'interior', 'floor_mats': 'interior', 'console': 'interior', 'radio_cb': 'interior', 'road_map': 'interior', 'log_book': 'interior', 'tablet_mount': 'interior', 'seat_fl': 'interior', 'seat_fr': 'interior', 'seat_rear': 'interior'}
BAY = ('engine', 'electrics', 'steering', 'engine_bay')
ANCHORS = dict(anchor_eye_driver=((.390, 1.575, .140), 'interior'), anchor_eye_passenger=((-.390, 1.575, .140), 'interior'), anchor_hip_driver=((.400, .960, .090), 'interior'), anchor_hip_passenger=((-.400, .960, .090), 'interior'), anchor_hip_rear_l=((.380, .945, -.740), 'interior'), anchor_hip_rear_r=((-.300, .945, -.740), 'interior'), anchor_foot_gas=((.250, .672, .955), 'interior'), anchor_foot_rest=((.560, .660, .930), 'interior'), anchor_exhaust=((-.985, .405, -2.55), 'frame'), anchor_hitch=((0, .52, -3.10), 'frame'), anchor_dome=((0, 1.80, -.12), 'interior'), anchor_beacon=((0, 2.04, .235), 'light_bar'))
def assemble():
    s = Scene()
    for f in (body_harrow.fenders, body_harrow.hood, body_harrow.doors, body_harrow.cab, front_harrow.face, bed_harrow.box, wheels_harrow.wheels, chassis_harrow.chassis, details_harrow.fittings, gear_harrow.gear): f(s)
    s.add('interior', None, (0, 0, 0)); dash_harrow.front_cabin(s); cabin_harrow.rear_cabin(s); s.add('bay', None, (0, .8, 1.7))
    for k in BAY: s.nodes[k].parent = 'bay'
    for a, b in MERGE.items():
        n = s.nodes.pop(a); s.nodes[b].mesh = n.mesh if s.nodes[b].mesh is None else join([s.nodes[b].mesh, n.mesh])
        for q in s.nodes.values():
            if q.parent == a: q.parent = b
    # all wheels share two meshes: the game sets the rolling angle
    for k in ('fl', 'rl'): s.nodes['wheel_' + k].mesh = wheels_harrow.wheel(0).move(*s.nodes['wheel_' + k].pivot)
    for k in ('fr', 'rr'): s.nodes['wheel_' + k].mesh = wheels_harrow.wheel(0).rot('y', 180).move(*s.nodes['wheel_' + k].pivot)
    for k, (p, par) in ANCHORS.items(): s.add(k, None, p, par)
    for sg, q in ((1, 'l'), (-1, 'r')): s.add('anchor_head_' + q, None, (sg * .735, .955, 2.62), 'headlamp_' + q); s.add('anchor_tail_' + q, None, (sg * .90, 1.05, -2.99), 'taillamp_' + q); c, R = dash_harrow.WO, s.nodes['steering_wheel'].rot; s.add('anchor_hand_' + q, None, c + R @ np.array([sg * .188, .030, .0]), 'steering_wheel', None, R)
    return s
def shoulder(v): return v[:, 1] > ysh(v[:, 2]) - .0155
def finish(s, rays):
    """Material folding, atlas, occlusion and dirt masks on detail level 0."""
    P, PIN = MID('veh_paint'), MID('veh_paint_in'); nd = {k: n for k, n in s.nodes.items() if n.mesh is not None and n.mesh.tris}
    for k, n in nd.items():
        m = n.mesh
        if k == 'windshield': m = m.copy(); u = m.uv; lo = u.min(0); m.uv = (u - lo) * [1, 1.555]; m.m[m.m == MID('veh_glass')] = MID('veh_glass_front')
        elif k in ('rear_glass',) or k.startswith('glass_'): m = m.copy(); m.uv = m.uv - m.uv.min(0)
        m = fold(m); m.m[m.m == MID('veh_wrap')] = MID('veh_dash')
        for a in ('veh_lens_clear', 'veh_lens_red', 'veh_lens_amber', 'veh_lens_white'):
            q = m.m == MID(a)
            if q.any() and np.isnan(m.uv[np.unique(m.f[q])]).any(): pass
        n.mesh = fill_uv(m)
    ms = [n.mesh for n in nd.values()]
    big = lambda c: 1.0
    k, sw = atlas_charts(ms, 'veh_paint', *ATLAS, pad=3, extra=[(.05, .05), (.05, .05)], weight=big); sc = [np.array([(x + .025 * k) / ATLAS[0], 1 - (y + .025 * k) / ATLAS[1]]) for x, y, _ in sw]; print('atlas %.0f px/m' % k)
    for m in ms:                                                     # plain inner paint uses two flat swatches in the same map
        q = m.m == PIN
        if q.any(): i = np.unique(m.f[q]); up = shoulder(m.v[i]); m.uv[i] = np.where(up[:, None], sc[0], sc[1]); m.m[q] = P
        q = (m.m == P) & (m.ch < 0)
        if q.any(): i = np.unique(m.f[q]); up = shoulder(m.v[i]); m.uv[i] = np.where(up[:, None], sc[0], sc[1])
    # occlusion
    clear = {MID(x) for x in ('veh_glass', 'veh_glass_front', 'veh_lens_clear')}; solid = lambda m: m.v[m.f[~np.isin(m.m, list(clear))]]; free = ('wheel_', 'anemometer', 'wind_vane', 'whip_', 'steering_wheel'); alone = [k for k in nd if k.startswith(free)]; bay = [k for k in nd if k in BAY or k == 'radiator']
    static = np.concatenate([solid(nd[k].mesh) for k in nd if k not in alone]); nohood = np.concatenate([solid(nd[k].mesh) for k in nd if k not in alone and k != 'hood']); foot = (.80, 2.55)
    for k, n in nd.items():
        m = n.mesh; m.c = np.zeros((len(m.v), 4)); own = k in alone; soup = solid(m) if own else (nohood if k in bay else static); o = bake.occlusion(soup, m.v, m.n, rays, .45 if own else 1.1, .002, (0, 0) if own else foot); inside = s.nodes[k].parent == 'interior' or k in ('interior', 'mirror_glass_c')
        if k in ('fender_l', 'fender_r', 'hood', 'cab', 'bed', 'tailgate') or k.startswith('door_'): hid = np.zeros(len(m.v), bool); hid[np.unique(m.f[(m.ch < 0) & (m.m == P)])] = True; o = np.where(hid, np.maximum(o, .38), o)       # jambs get light once a door or the hood is open
        o = np.where(inside, np.clip(o, 0, 1) ** .80 * .94 + .06, np.clip(o, 0, 1) ** .9 * .95 + .05); y, z = m.v[:, 1], m.v[:, 2]; up = np.clip(m.n[:, 1], 0, 1)
        if inside or k.startswith(('steering_wheel', 'needle')): g = np.where(y < .70, .62, .16) + .20 * up + .20 * (1 - o)
        else: back = sum(np.exp(-(((z - a) / .34) ** 2 + ((y - .52) / .30) ** 2)) for a in (AX_F - .62, AX_R - .62)); g = .20 + .42 * sstep(1.0, .38, y) + .30 * back + .22 * up * (y > 1.1) + .25 * (1 - o)
        if k.startswith('wheel_'): r = np.hypot(y - n.pivot[1], z - n.pivot[2]); g = .45 + .35 * sstep(.24, .36, r)
        if own and k == 'steering_wheel': o = o * .82
        m.c[:, 0] = o; m.c[:, 1] = np.clip(g, 0, 1); m.c[:, 2] = np.clip(.55 * up + .45 * (1 - o), 0, 1); m.c[:, 3] = 0
        i = np.unique(m.f[(m.m == P) & (m.ch >= 0)]); m.c[i, 0] = 1.0                              # painted panels carry a finer occlusion map
    return k
def levels(s):
    nd = {k: n.mesh for k, n in s.nodes.items() if n.mesh is not None and n.mesh.tris}; L0 = nd; L1, L2 = {}, {}
    hide1 = tuple(BAY) + ('needle_', 'screen_radio', 'lens_dome', 'lens_cluster', 'radio_handset', 'cup', 'hub_', 'mirror_glass_c', 'console_lid'); hide2 = hide1 + ('antenna', 'whip_', 'wiper_', 'visor_', 'recovery_strap', 'probe_rack', 'toolbox_lid', 'spare', 'susp_', 'transmission', 'radiator', 'steering_wheel', 'mirror_inner', 'camera_bag', 'screen_radar', 'lens_fog', 'lens_brake_high', 'fuel_tank', 'license_plate', 'anemometer', 'wind_vane', 'lens_head', 'mirror_glass')
    keep = ('veh_glass', 'veh_glass_front', 'veh_paint')
    for k, m in nd.items():
        if k.startswith('wheel_'):
            for L, lv in ((L1, 1), (L2, 2)): w = fold(wheels_harrow.wheel(lv)); w = w if k[-1] == 'l' else w.rot('y', 180); w = fill_uv(w.move(*s.nodes[k].pivot)); w.c = np.tile([.8, .7, .2, 0], (len(w.v), 1)); L[k] = far(w) if lv == 2 else w
            continue
        if not k.startswith(hide1):
            r = {'interior': .165, 'cab': .30, 'hood': .32, 'bed': .30, 'roof': .30, 'grille': .22, 'bumper_f': .24, 'frame': .16, 'axle_rear': .16, 'light_bar': .20, 'bumper_r': .22, 'camera_bag': .12, 'mirror_inner': .3, 'steering_wheel': .30}.get(k, .27); q = drop_small(m, .030 if k in ('interior', 'frame', 'cab') else .022, keep); L1[k] = decimate(q, max(int(m.tris * r), 24))
        if not k.startswith(hide2):
            r = {'interior': .022, 'cab': .075, 'bed': .070, 'frame': .030, 'axle_rear': .05, 'grille': .030, 'bumper_f': .05, 'bumper_r': .05, 'light_bar': .03, 'roof_station': .05}.get(k, .085); q = drop_small(far(m), .16 if k in ('interior', 'frame') else .09, keep); L2[k] = decimate(q, max(int(m.tris * r), 10))
    return [L0, L1, L2]
def far(m):
    """Every small material becomes a palette colour, so a distant part draws in two or three calls."""
    m = split_mats(m); s = MID('veh_solid')
    for a, b in FAR.items():
        if a in MATS:
            q = m.m == MID(a)
            if q.any(): m.uv[np.unique(m.f[q])] = solid_uv(b); m.m[q] = s; m.ch[q] = -1
    for a, b in (('veh_tyre', 'solid_tyre'), ('veh_wheel', 'solid_wheel')):
        q = m.m == MID(a)
        if q.any(): m.uv[np.unique(m.f[q])] = solid_uv(b); m.m[q] = s; m.ch[q] = -1
    return m
def collision(path):
    """Simple convex hulls and outlines, in engine space (+X right)."""
    def box(x0, x1, y0, y1, z0, z1): return [[x, y, z] for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    hood = [[sx * x, y, z] for sx in (-1, 1) for x, y, z in ((.98, .50, 1.20), (.98, .50, 2.70), (.96, 1.00, 2.62), (.86, 1.24, 1.30), (.80, 1.08, 2.60))]; cab = [[sx * x, y, z] for sx in (-1, 1) for x, y, z in ((.72, 1.90, .40), (.72, 1.90, -.85), (.95, 1.28, 1.02), (.95, 1.28, -1.07), (.99, 1.00, 1.20), (.99, 1.00, -1.07))]
    d = {'space': 'engine: +X right, +Y up, +Z forward, metres, origin on the ground midway between the axles', 'size': {'length': 5.856, 'width': 2.034, 'width_with_mirrors': 2.46, 'height': 1.919, 'height_with_mast': 2.53}, 'wheels': [{'name': 'wheel_' + k, 'centre': [x, .40, z], 'radius': .40, 'width': .265} for k, x, z in (('fl', -.86, 1.825), ('fr', .86, 1.825), ('rl', -.86, -1.825), ('rr', .86, -1.825))],
         'hulls': [{'name': 'front_clip', 'points': hood}, {'name': 'cab_lower', 'points': box(-.99, .99, .45, 1.02, -1.075, 1.20)}, {'name': 'cab_upper', 'points': cab}, {'name': 'bed_floor', 'points': box(-.98, .98, .60, .862, -2.92, -1.105)}, {'name': 'bed_left', 'points': box(-1.0, -.79, .56, 1.352, -2.92, -1.105)}, {'name': 'bed_right', 'points': box(.79, 1.0, .56, 1.352, -2.92, -1.105)}, {'name': 'tailgate', 'points': box(-.778, .778, .80, 1.342, -2.937, -2.855)}, {'name': 'toolbox', 'points': box(-.90, .90, .96, 1.43, -1.56, -1.15)}, {'name': 'bumper_front', 'points': box(-1.0, 1.0, .40, .761, 2.50, 2.786)}, {'name': 'bumper_rear', 'points': box(-.998, .998, .549, .759, -3.07, -2.815)}, {'name': 'frame', 'points': box(-.50, .50, .32, .60, -2.85, 2.60)}, {'name': 'light_bar', 'points': box(-.58, .58, 1.95, 2.055, .14, .33)}],
         'outline_top': [[-.80, 2.79], [-1.0, 2.52], [-1.017, 1.8], [-.996, .2], [-1.017, -1.8], [-.998, -2.90], [-.88, -3.07], [.88, -3.07], [.998, -2.90], [1.017, -1.8], [.996, .2], [1.017, 1.8], [1.0, 2.52], [.80, 2.79]], 'outline_side': [[2.79, .40], [2.79, .76], [2.68, 1.10], [1.30, 1.28], [.56, 1.84], [0, 1.919], [-.90, 1.86], [-1.09, 1.34], [-2.92, 1.35], [-3.07, .76], [-3.07, .55], [-2.30, .22], [-1.33, .24], [1.31, .24], [2.30, .40]]}
    json.dump(d, open(path, 'w'), indent=1)
if __name__ == '__main__':
    t = time.time(); draft = '--draft' in sys.argv; s = assemble(); print('assembled %.0fs' % (time.time() - t), s.tris()); finish(s, 24 if draft else 96); print('baked %.0fs' % (time.time() - t)); pickle.dump((s, MATS, kit.CHART_ZONE), open(os.path.join(BUILD, 'harrow.pkl'), 'wb')); L = levels(s)
    for i, l in enumerate(L): print('LOD%d' % i, sum(m.tris for m in l.values()), 'triangles', len(l), 'parts', sum(len(np.unique(m.m)) for m in l.values()), 'draws')
    print('bay', sum(L[0][k].tris for k in BAY)); n = write(L, s, os.path.join(MODELS, NAME + '.glb.bytes'), {'units': 'metres', 'left': '+X'}); collision(os.path.join(MODELS, NAME + '_collision.json')); print('%.1f MB' % (n / 1e6), '%.0fs' % (time.time() - t))
