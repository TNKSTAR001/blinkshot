#!/usr/bin/env python3
"""Checks how the files of the Unity project hang together. Needs no editor.

    python3 tools/verify/check_assets.py [--unity DIR] [--refresh]

- every file and folder has a .meta with a GUID of its own, and no .meta is left over
- references in scenes, assets and project settings lead somewhere: to a file of the project, an object in the same file, Unity's built-in resources or a package
- assembly definitions name assemblies that exist, and a script on an object holds a class of its file's name
- scenes in the build exist, every shader is on the list of shaders to include, JSON can be read, no two resources share a name

The files and assemblies of packages that the project refers to are listed in data/. With editor files at hand that list is compared with the packages, and
--refresh rewrites it."""
import argparse
import json
import os
import re
import sys

sys.dont_write_bytecode = True
import unityref as ref  # noqa: E402

try:
    import yaml
except ImportError:
    yaml = None

PACKAGE_NAMES = os.path.join(ref.HERE, 'data', 'package-names-%s.json' % ref.EDITOR_VERSION)
BUILT_IN = ('0000000000000000e000000000000000', '0000000000000000f000000000000000')
TEXT_ASSETS = ('.unity', '.asset', '.mat', '.prefab', '.controller', '.anim', '.mixer', '.lighting', '.physicMaterial', '.renderTexture')
REFERENCE = re.compile(r'\{\s*fileID:\s*(-?\d+)\s*(?:,\s*guid:\s*([0-9a-f]+)\s*,\s*type:\s*(\d+)\s*)?\}')
# The number of the object inside a file, by ending. Files of TEXT_ASSETS carry their own numbers.
MAIN_OBJECT = {'.cs': (11500000,), '.shader': (4800000,), '.png': (2800000, 21300000), '.jpg': (2800000, 21300000), '.ttf': (12800000,), '.json': (4900000,), '.bytes': (4900000,), '.txt': (4900000,), '.ogg': (8300000,), '.wav': (8300000,)}
RESOURCE_KINDS = {'picture': ('.png', '.jpg', '.jpeg', '.tga', '.exr'), 'text': ('.json', '.bytes', '.txt', '.xml', '.csv'), 'sound': ('.ogg', '.wav', '.mp3'), 'font': ('.ttf', '.otf')}


def read(path):
    with open(path, encoding='utf-8-sig') as f:
        return f.read()


class Project:
    def __init__(self):
        self.problems = []
        self.references = 0
        self.guids, self.paths = {}, {}  # GUID to path and back; paths are relative to the project
        self.wanted_guids, self.wanted_assemblies = {}, {}  # what only a package can provide, with one file that wants it
        self.files = [ref.relative(p) for p, folder in ref.walk(ref.ASSETS) if not folder]
        self.folders = [ref.relative(p) for p, folder in ref.walk(ref.ASSETS) if folder]

    def problem(self, path, text):
        self.problems.append('%s: %s' % (path, text))

    def text(self, path):
        return read(os.path.join(ref.PROJECT, path))

    def check_metas(self):
        folders, seen = set(self.folders), {}
        for path in sorted(self.files + self.folders):
            if seen.setdefault(path.lower(), path) != path:
                self.problem(path, 'differs from %s only in upper and lower case, which Windows and macOS cannot hold' % seen[path.lower()])
            if not os.path.isfile(os.path.join(ref.PROJECT, path + '.meta')):
                self.problem(path, 'has no .meta; run tools/dev/gen_meta.py')
                continue
            meta = self.text(path + '.meta')
            guid = re.search(r'^guid: ([0-9a-f]{32})$', meta, re.M)
            if not guid or not meta.startswith('fileFormatVersion: 2\n'):
                self.problem(path + '.meta', 'is not a valid meta file')
            elif guid.group(1) in self.guids:
                self.problem(path, 'has the same GUID as ' + self.guids[guid.group(1)])
            else:
                self.guids[guid.group(1)], self.paths[path] = path, guid.group(1)
            if ('\nfolderAsset: yes\n' in meta) != (path in folders):
                self.problem(path + '.meta', 'was written for a %s' % ('file' if path in folders else 'folder'))
        known = set(self.files) | folders
        for folder, folders, names in os.walk(ref.ASSETS):
            folders[:] = [d for d in folders if not ref.ignored(d)]
            for name in names:
                path = ref.relative(os.path.join(folder, name))
                if name.endswith('.meta') and not ref.ignored(name) and path[:-5] not in known:
                    self.problem(path, 'belongs to nothing')

    def check_references(self):
        texts = {p: self.text(p) for p in self.files if p.endswith(TEXT_ASSETS)}
        settings = os.path.join(ref.PROJECT, 'ProjectSettings')
        texts.update({'ProjectSettings/' + n: self.text('ProjectSettings/' + n) for n in sorted(os.listdir(settings)) if n.endswith('.asset')})
        objects = {p: set(re.findall(r'^--- !u!\d+ &(-?\d+)', t, re.M)) for p, t in texts.items()}
        for path, text in texts.items():
            self.check_syntax(path, text)
            for m in REFERENCE.finditer(text):
                number, guid, kind = m.group(1), m.group(2), m.group(3)
                line = text.count('\n', 0, m.start()) + 1
                if number == '0':
                    continue
                self.references += 1
                if guid is None:
                    if number not in objects[path]:
                        self.problem(path, 'line %d refers to object %s, which is not in this file' % (line, number))
                elif guid in BUILT_IN:
                    if kind != '0':
                        self.problem(path, 'line %d refers to a built-in resource with type %s instead of 0' % (line, kind))
                elif guid not in self.guids:
                    self.wanted_guids.setdefault(guid, '%s, line %d' % (path, line))
                else:
                    target = self.guids[guid]
                    ending = os.path.splitext(target)[1]
                    if target in objects and number not in objects[target] or ending in MAIN_OBJECT and int(number) not in MAIN_OBJECT[ending]:
                        self.problem(path, 'line %d refers to object %s of %s, which does not exist' % (line, number, target))
                    if kind != ('2' if ending in TEXT_ASSETS else '3'):
                        self.problem(path, 'line %d refers to %s with type %s' % (line, target, kind))
                    if ending == '.cs' and not re.search(r'\bclass\s+%s\b' % re.escape(os.path.basename(target)[:-3]), self.text(target)):
                        self.problem(path, 'line %d uses %s, which has no class of that name' % (line, target))

    def check_syntax(self, path, text):
        if not text.startswith('%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- '):
            self.problem(path, 'does not start like a Unity text file')
        elif yaml:
            try:  # PyYAML forgets the tag declaration after the first object; Unity does not
                plain = re.sub(r'^--- !u!\d+ (&-?\d+)(?: stripped)?$', r'--- \1', text, flags=re.M)
                for node in yaml.compose_all(plain, Loader=getattr(yaml, 'CSafeLoader', yaml.SafeLoader)):
                    if not isinstance(node, yaml.MappingNode) or len(node.value) != 1:
                        self.problem(path, 'line %d: an object must hold exactly one block' % (node.start_mark.line + 1))
            except yaml.YAMLError as e:
                self.problem(path, 'is not valid YAML: ' + ' '.join(str(e).split()))

    def check_assemblies(self):
        found = {}
        for path in self.files:
            if path.endswith('.asmdef'):
                found[json.loads(self.text(path))['name']] = path
        for path in self.files:
            if path.endswith(('.asmdef', '.asmref')):
                data = json.loads(self.text(path))
                for name in data.get('references', []) + ([data['reference']] if 'reference' in data else []):
                    self.references += 1
                    if name.startswith('GUID:'):
                        if name[5:] not in self.guids:
                            self.wanted_guids.setdefault(name[5:], path)
                    elif name not in found:
                        self.wanted_assemblies.setdefault(name, path)

    def check_settings(self):
        text = self.text('ProjectSettings/EditorBuildSettings.asset')
        scenes = re.findall(r'  - enabled: 1\n    path: (.*)\n    guid: ([0-9a-f]{32})', text)
        if not scenes:
            self.problem('ProjectSettings/EditorBuildSettings.asset', 'has no scene to build')
        for path, guid in scenes:
            if self.paths.get(path) != guid:
                self.problem('ProjectSettings/EditorBuildSettings.asset', '%s does not exist or has another GUID' % path)
        included = self.text('ProjectSettings/GraphicsSettings.asset')
        for path in self.files:
            if path.endswith('.shader') and self.paths.get(path, '') not in included:
                self.problem(path, 'is not on the list of shaders to include, so a build would lack it; run tools/dev/gen_meta.py')

    def check_resources(self):
        seen = {}
        for path in self.files:
            stem, ending = os.path.splitext(path)
            if '/Resources/' in path:
                for kind, endings in RESOURCE_KINDS.items():
                    if ending.lower() in endings and seen.setdefault((kind, stem.lower()), path) != path:
                        self.problem(path, 'cannot be told from %s by Resources.Load' % seen[kind, stem.lower()])
            if ending in ('.json', '.asmdef', '.asmref'):
                try:
                    json.loads(self.text(path))
                except ValueError as e:
                    self.problem(path, 'is not valid JSON: %s' % e)


def look_up(unity, guids, assemblies):
    """What the packages of an editor say about these GUIDs and assembly names: {'guids': {guid: file}, 'assemblies': [name]}."""
    base = os.path.join(unity, 'Resources', 'PackageManager', 'BuiltInPackages')
    libraries = os.path.join(unity, 'Resources', 'PackageManager', 'ProjectTemplates', 'libcache')
    names = {n[:-4] for t in os.listdir(libraries) for n in os.listdir(os.path.join(libraries, t, 'ScriptAssemblies')) if n.endswith('.dll')}
    files = {}
    for folder, _, found in os.walk(base):
        for name in found:
            if name.endswith('.meta') and len(files) < len(guids):
                with open(os.path.join(folder, name), encoding='utf-8-sig', errors='replace') as f:
                    m = re.search(r'^guid: ([0-9a-f]{32})', f.read(200), re.M)
                if m and m.group(1) in guids:
                    files[m.group(1)] = os.path.relpath(os.path.join(folder, name[:-5]), base).replace(os.sep, '/')
    return {'guids': dict(sorted(files.items(), key=lambda x: x[1])), 'assemblies': sorted(n for n in assemblies if n in names)}


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--unity', help='Editor/Data folder of Unity ' + ref.EDITOR_VERSION)
    p.add_argument('--refresh', action='store_true')
    a = p.parse_args()
    project = Project()
    project.check_resources()
    if not any('is not valid JSON' in x for x in project.problems):
        project.check_assemblies()
    project.check_metas()
    project.check_references()
    project.check_settings()
    unity = ref.unity_data(a.unity)
    known = ref.read_json(PACKAGE_NAMES) if os.path.isfile(PACKAGE_NAMES) else {'guids': {}, 'assemblies': []}
    if unity:
        real = look_up(unity, set(project.wanted_guids), set(project.wanted_assemblies))
        if a.refresh:
            with open(PACKAGE_NAMES, 'w', encoding='utf-8') as f:
                f.write(json.dumps({'editor': ref.EDITOR_VERSION, **real}, indent=2) + '\n')
        elif {k: known[k] for k in real} != real:
            project.problems.append('data/%s is out of date; run this with --refresh and commit the file' % os.path.basename(PACKAGE_NAMES))
        known = real
    elif a.refresh:
        sys.exit('--refresh needs the files of a Unity editor. Pass --unity or set UNITY_DATA.')
    for guid, where in project.wanted_guids.items():
        if guid not in known['guids']:
            project.problems.append('%s: nothing in the project or its packages has the GUID %s' % (where, guid))
    for name, where in project.wanted_assemblies.items():
        if name not in known['assemblies']:
            project.problems.append('%s: there is no assembly called %s in the project or its packages' % (where, name))
    count = len(project.problems)
    print('Assets: %d files, %d references, %s%s' % (len(project.files), project.references, '%d problem%s' % (count, '' if count == 1 else 's') if count else 'no problems', '' if yaml else ' (YAML syntax not checked: no PyYAML)'))
    for text in project.problems[:60]:
        print('  ' + text)
    if count > 60:
        print('  … and %d more' % (count - 60))
    return 1 if count else 0


if __name__ == '__main__':
    sys.exit(main())
