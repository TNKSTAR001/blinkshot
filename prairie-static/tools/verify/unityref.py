"""What the verification steps share: where things are, which packages the project resolves to, and which scripts belong to which assembly."""
import json
import os
import re
import sys
import tarfile

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.normpath(os.path.join(HERE, '..', '..', 'unity', 'PrairieStatic'))
ASSETS = os.path.join(PROJECT, 'Assets')
EDITOR_VERSION = '6000.3.31f1'
DEFAULT_UNITY = '/opt/unity-ref/opt/unity/Editor/Data'
PACKAGE_LIST = os.path.join(HERE, 'data', f'editor-packages-{EDITOR_VERSION}.json')


def unity_data(argument=None):
    """Folder Editor/Data of an installed or unpacked editor, or None when there is none on this machine."""
    for path in (argument, os.environ.get('UNITY_DATA'), DEFAULT_UNITY):
        if path and os.path.isfile(os.path.join(path, 'Managed', 'UnityEngine', 'UnityEngine.CoreModule.dll')):
            return os.path.abspath(path)
    if argument:
        sys.exit(f'No Unity editor files in {argument} (expected Managed/UnityEngine/UnityEngine.CoreModule.dll)')
    return None


def read_json(path):
    with open(path, encoding='utf-8-sig') as f:
        return json.load(f)


def relative(path):
    return os.path.relpath(path, PROJECT).replace(os.sep, '/')


def ignored(name):
    """Unity skips these files and folders."""
    return name.startswith('.') or name.endswith('~') or name.lower() == 'cvs' or name.lower().endswith('.tmp')


def walk(root):
    """Files and folders Unity would import below root, in a stable order. Yields (path, is_folder). Folders without files are left out: version control loses them."""
    for name in sorted(os.listdir(root)):
        if ignored(name) or name.endswith('.meta'):
            continue
        path = os.path.join(root, name)
        if os.path.isdir(path):
            inside = list(walk(path))
            if any(not folder for _, folder in inside):
                yield path, True
                yield from inside
        else:
            yield path, False


class Packages:
    """
    The editor's own packages: the versions it recommends or carries, and what they depend on. Read from a short extract kept in data/, so it
    works where no editor is installed; check_packages.py compares that extract with a real editor and can rewrite it.
    """

    def __init__(self, known=None):
        known = known or read_json(PACKAGE_LIST)
        self.manifest = known['manifest']    # name -> what the editor's package manifest says
        self.info = known['packages']        # name -> version and dependencies from the package itself

    @staticmethod
    def read_editor(unity):
        """The same data straight from the files of an editor. Takes a minute, because the packages are archives."""
        base = os.path.join(unity, 'Resources', 'PackageManager')
        manifest = {}
        for name, entry in sorted(read_json(os.path.join(base, 'Editor', 'manifest.json'))['packages'].items()):
            kept = {k: entry[k] for k in ('version', 'minimumVersion', 'mustBeBundled', 'deprecated') if k in entry}
            if kept:
                manifest[name] = kept
        packages, built_in = {}, os.path.join(base, 'BuiltInPackages')
        found = [read_json(os.path.join(built_in, n, 'package.json')) for n in sorted(os.listdir(built_in)) if os.path.isfile(os.path.join(built_in, n, 'package.json'))]
        for name in sorted(os.listdir(os.path.join(base, 'Editor'))):
            if name.endswith('.tgz'):
                with tarfile.open(os.path.join(base, 'Editor', name), 'r|gz') as tar:
                    found.append(next(json.load(tar.extractfile(m)) for m in tar if m.name == 'package/package.json'))
        for package in found:
            packages.setdefault(package['name'], {'version': package['version'], 'dependencies': package.get('dependencies', {})})
        return {'editor': EDITOR_VERSION, 'manifest': manifest, 'packages': dict(sorted(packages.items()))}

    def version(self, name):
        entry = self.manifest.get(name, {})
        return entry.get('version') or self.info.get(name, {}).get('version')

    def resolve(self, wanted):
        """Name -> version for the project's dependencies and everything they pull in. Unity picks the highest version asked for."""
        chosen, unknown = {}, set()
        queue = [(name, version, 'the project') for name, version in wanted.items()]
        while queue:
            name, version, _ = queue.pop(0)
            if name in chosen and as_number(chosen[name]) >= as_number(version):
                continue
            # Packages that come with the editor always use the editor's version, whatever is asked for.
            if self.manifest.get(name, {}).get('mustBeBundled') or name.startswith('com.unity.modules.'):
                version = self.version(name) or version
            chosen[name] = version
            package = self.info.get(name)
            if package is None:
                if not name.startswith('com.unity.modules.'):
                    unknown.add(name)
                continue
            queue += [(n, v, name) for n, v in package.get('dependencies', {}).items() if n not in chosen or as_number(v) > as_number(chosen[n])]
        return chosen, unknown


def as_number(version):
    """Sort key for 1.20.2 and 1.0.0-pre.4 alike."""
    main, _, pre = version.partition('-')
    numbers = tuple(int(x) for x in re.findall(r'\d+', main))
    return numbers + (0,) * (4 - len(numbers)), pre == '', tuple(int(x) for x in re.findall(r'\d+', pre))


def satisfies(version, expression):
    """Version ranges as assembly definitions write them: 1.2.3 means at least, brackets mean an interval."""
    if version is None:
        return False
    if not expression:
        return True
    v = as_number(version)
    m = re.fullmatch(r'([\[(])\s*([^,\])]*)\s*(?:,\s*([^\])]*))?\s*([\])])', expression)
    if not m:
        return v >= as_number(expression)
    low, high = m.group(2), m.group(3)
    if high is None:
        return v == as_number(low)
    if low and not (v >= as_number(low) if m.group(1) == '[' else v > as_number(low)):
        return False
    return not high or (v <= as_number(high) if m.group(4) == ']' else v < as_number(high))


class Assembly:
    """One assembly definition and the scripts under it."""

    def __init__(self, path):
        self.path = path
        self.data = read_json(path)
        self.name = self.data['name']
        self.scripts = []

    def get(self, key, default):
        return self.data.get(key, default)

    @property
    def editor_only(self):
        return self.get('includePlatforms', []) == ['Editor']

    @property
    def is_test(self):
        return 'UNITY_INCLUDE_TESTS' in self.get('defineConstraints', [])


def assemblies():
    """Finds every assembly definition and gives each script to the nearest one above it. Also returns scripts that belong to none."""
    root, found, folders, references, scripts = ASSETS, {}, {}, {}, []
    for path, is_folder in walk(root):
        if is_folder:
            continue
        if path.endswith('.asmdef'):
            assembly = Assembly(path)
            if assembly.name in found:
                sys.exit(f'Two assembly definitions are called {assembly.name}: {relative(found[assembly.name].path)} and {relative(path)}')
            found[assembly.name] = assembly
            folders[os.path.dirname(path)] = assembly
        elif path.endswith('.asmref'):
            references[os.path.dirname(path)] = read_json(path)['reference']
        elif path.endswith('.cs'):
            scripts.append(path)
    for folder, name in references.items():
        if name not in found:
            sys.exit(f'{relative(folder)} refers to the assembly definition {name}, which does not exist')
        folders[folder] = found[name]
    homeless = []
    for script in scripts:
        folder = os.path.dirname(script)
        while folder not in folders and len(folder) > len(root):
            folder = os.path.dirname(folder)
        if folder in folders:
            folders[folder].scripts.append(script)
        else:
            homeless.append(script)
    return found, homeless
