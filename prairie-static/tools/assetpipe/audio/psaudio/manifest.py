"""Writes Resources/Audio/audio_manifest.json: every clip with its facts, the families, the engine and tyre crossfade points and the voice table."""
import glob
import json
import os

from . import lib


def write(out=lib.OUT):
    clips = []; gone = []
    for n in lib.REG:
        f = os.path.join(lib.WORK, 'meta', n + '.json'); p = os.path.join(out, n + '.ogg')
        if not (os.path.exists(f) and os.path.exists(p)):
            gone.append(n); continue
        clips.append(json.load(open(f)))
    extra = [os.path.basename(p) for p in glob.glob(os.path.join(out, '*.ogg')) if os.path.basename(p)[:-4] not in lib.REG]; clips.sort(key=lambda e: e['name']); fam = {}; voices = {}
    for e in clips:
        if e.get('family'):
            fam.setdefault(e['family'], []).append(e['name'])
        if e['category'] == 'voice':
            q = e['params']; voices[q['key']] = {'clip': e['name'], 'seconds': e['seconds'], 'voice': q['voice'], 'channel': q['channel'], 'part': q['part']}
    pick = lambda pre: sorted([[e['params'].get('rpm', e['params'].get('kmh')), e['name']] for e in clips if e['name'].startswith(pre) and (e.get('params') or {}).get('rpm', (e.get('params') or {}).get('kmh')) is not None and e['loop']])
    maps = {'engine': {k: pick_engine(clips, *k.split('_')) for k in ('on_in', 'on_out', 'off_in', 'off_out')}, 'tyres': {s: pick('tyre_%s_' % s) for s in ('asphalt_dry', 'asphalt_wet', 'gravel', 'dirt', 'mud', 'bridge')}}
    doc = {'format': 1, 'notes': 'loudness: LUFS (BS.1770, loops around the seam; one-shots under 3 s: loudest 400 ms). gainDb: suggested clip gain so that levels keep their real order on a phone. radius: metres of full level, 0 = heard in place, not positional.', 'clips': clips, 'families': {k: v for k, v in sorted(fam.items()) if len(v) > 1}, 'maps': maps, 'voices': dict(sorted(voices.items()))}
    path = os.path.join(out, 'audio_manifest.json'); tmp = path + '.tmp'
    with open(tmp, 'w', encoding='utf-8') as h:   # one clip per line keeps the file readable and the diff small
        h.write('{"format": 1,\n"notes": %s,\n"clips": [\n%s\n],\n"families": %s,\n"maps": %s,\n"voices": {\n%s\n}}\n' % (json.dumps(doc['notes']), ',\n'.join(json.dumps(e, ensure_ascii=False) for e in clips), json.dumps(doc['families']), json.dumps(maps), ',\n'.join('%s: %s' % (json.dumps(k), json.dumps(v)) for k, v in doc['voices'].items())))
    json.load(open(tmp, encoding='utf-8')); os.replace(tmp, path); size = sum(os.path.getsize(p) for p in glob.glob(os.path.join(out, '*.ogg'))); print('%d clips, %d families, %d voice lines, %.1f MB' % (len(clips), len(doc['families']), len(voices), size / 1e6))
    if gone:
        print('registered but not built (%d): %s' % (len(gone), ' '.join(gone[:20])))
    if extra:
        print('files nobody registers (%d): %s' % (len(extra), ' '.join(extra[:20])))
    return 1 if gone or extra else 0


def pick_engine(clips, load, heard):
    return sorted([[e['params']['rpm'], e['name']] for e in clips if e['name'].startswith('engine_') and e['loop'] and e['name'].endswith('_%s_%s' % (load, heard))])
