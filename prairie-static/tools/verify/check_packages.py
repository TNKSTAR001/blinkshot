"""
Compares Packages/manifest.json with the package versions that belong to the project's editor.

    python3 check_packages.py [--unity <Editor/Data>] [--refresh]

Without editor files the comparison uses the extract in data/. With them, the extract itself is checked first; --refresh rewrites it.
"""
import argparse
import json
import os
import sys

import unityref as ref


def write_extract(data):
    """One line per package keeps changes readable."""
    def block(entries):
        return '{\n' + ',\n'.join(f'    {json.dumps(k)}: {json.dumps(v, sort_keys=True)}' for k, v in sorted(entries.items())) + '\n  }'
    with open(ref.PACKAGE_LIST, 'w', encoding='utf-8') as f:
        f.write('{\n  "editor": ' + json.dumps(data['editor']) + ',\n  "manifest": ' + block(data['manifest']) + ',\n  "packages": ' + block(data['packages']) + '\n}\n')


def check(packages):
    problems, notes = [], []
    folder = os.path.join(ref.PROJECT, 'Packages')
    wanted = ref.read_json(os.path.join(folder, 'manifest.json'))['dependencies']
    for name, version in sorted(wanted.items()):
        expected = packages.version(name)
        if expected is None:
            problems.append(f'{name}: not known to editor {ref.EDITOR_VERSION}')
        elif version != expected:
            problems.append(f'{name}: the project asks for {version}, the editor has {expected}')
        if 'deprecated' in packages.manifest.get(name, {}):
            problems.append(f'{name}: {packages.manifest[name]["deprecated"]}')
    chosen, unknown = packages.resolve(wanted)
    for name in sorted(chosen):
        for need, version in packages.info.get(name, {}).get('dependencies', {}).items():
            if ref.as_number(version) > ref.as_number(chosen[need]):
                problems.append(f'{name} {chosen[name]} needs {need} {version}, but {chosen[need]} is chosen')
    for name in sorted(unknown):
        notes.append(f'{name} {chosen[name]}: comes with the editor, but its files are not in the reference, so what it depends on is unchecked')
    lock = os.path.join(folder, 'packages-lock.json')
    if os.path.isfile(lock):
        locked = {n: e['version'] for n, e in ref.read_json(lock)['dependencies'].items()}
        for name, version in sorted(chosen.items()):
            if name in locked and locked[name] != version:
                problems.append(f'packages-lock.json has {name} {locked[name]}, expected {version}')
            elif name not in locked and name not in unknown:
                problems.append(f'packages-lock.json does not list {name} {version}')
    else:
        notes.append('no packages-lock.json: the editor writes it when it first opens the project')
    with open(os.path.join(ref.PROJECT, 'ProjectSettings', 'ProjectVersion.txt'), encoding='utf-8') as f:
        if f'm_EditorVersion: {ref.EDITOR_VERSION}\n' not in f.read() + '\n':
            problems.append(f'ProjectVersion.txt does not name {ref.EDITOR_VERSION}')
    print(f'Packages: {len(wanted)} in the manifest, {len(chosen)} with everything they pull in, {len(problems)} problems')
    return problems, notes


def main():
    parser = argparse.ArgumentParser(description=__doc__.strip().split('\n')[0])
    parser.add_argument('--unity', help='Editor/Data folder of Unity ' + ref.EDITOR_VERSION)
    parser.add_argument('--refresh', action='store_true', help='rewrite the extract in data/ from the editor')
    args = parser.parse_args()
    unity, problems = ref.unity_data(args.unity), []
    if args.refresh and unity is None:
        sys.exit('--refresh needs the files of a Unity editor. Pass --unity or set UNITY_DATA.')
    if unity:
        real = ref.Packages.read_editor(unity)
        if args.refresh:
            write_extract(real)
        elif real != ref.read_json(ref.PACKAGE_LIST):
            problems.append('data/' + os.path.basename(ref.PACKAGE_LIST) + ' does not match the editor; run check_packages.py --refresh')
    found, notes = check(ref.Packages())
    problems += found
    for line in problems:
        print('  ' + line)
    for line in notes:
        print('  note: ' + line)
    sys.exit(1 if problems else 0)


if __name__ == '__main__':
    main()
