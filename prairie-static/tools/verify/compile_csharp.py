"""
Compiles the project's C# against Unity's own assemblies without starting Unity.

Works the way the editor does: one compiler call per assembly definition, with a response file that lists exactly what the assembly may
see. An assembly missing from "references", or an engine module missing from Packages/manifest.json, therefore fails here as it would in
the editor. Two passes: the editor with Android as its target, and the Android player, where UNITY_EDITOR is off and phone-only code is on.

    python3 compile_csharp.py --work /tmp/me [--unity <Editor/Data>] [--only PrairieStatic.Game.Urp] [--pass editor|android] [--warnings]

An assembly that does not compile still counts as an error, but the ones that need it are checked against its declarations (without the files
that are broken beyond that), so one unfinished file does not hide everything above it.
"""
import argparse
import os
import re
import subprocess
import sys
import time
from concurrent.futures import FIRST_COMPLETED, ThreadPoolExecutor, wait

import unityref as ref

VERSIONS = [(5, 3), (5, 4), (5, 5), (5, 6)] + [(y, n) for y in (2017, 2018, 2019, 2020, 2021, 2022, 2023) for n in (1, 2, 3)] + [(2017, 4), (2018, 4), (2019, 4), (6000, 0), (6000, 1), (6000, 2), (6000, 3)]
COMMON = ['TRACE', 'UNITY_6000_3_31', 'UNITY_6000_3', 'UNITY_6000', 'UNITY_64', 'UNITY_ANDROID', 'PLATFORM_ANDROID', 'ENABLE_INPUT_SYSTEM', 'ENABLE_AUDIO', 'ENABLE_UNITYEVENTS', 'CSHARP_7_OR_LATER',
          'CSHARP_7_3_OR_NEWER'] + [f'UNITY_{a}_{b}_OR_NEWER' for a, b in VERSIONS]
EDITOR = ['DEBUG', 'UNITY_ASSERTIONS', 'UNITY_EDITOR', 'UNITY_EDITOR_64', 'UNITY_EDITOR_LINUX', 'ENABLE_MONO', 'UNITY_INCLUDE_TESTS', 'ENABLE_PROFILER']
PLAYER = ['ENABLE_IL2CPP']
STANDARD = ['NET_STANDARD', 'NET_STANDARD_2_0', 'NET_STANDARD_2_1', 'NETSTANDARD', 'NETSTANDARD2_1']
FRAMEWORK = ['NET_4_6', 'NET_UNITY_4_8']
MESSAGE = re.compile(r'^(.*?)\((\d+),(\d+)\): (error|warning) (\w+): (.*)$')


def dlls(folder):
    return sorted(os.path.join(folder, n) for n in os.listdir(folder) if n.endswith('.dll'))


def find_compiler():
    dotnet = os.environ.get('DOTNET', 'dotnet')
    listing = subprocess.run([dotnet, '--list-sdks'], stdout=subprocess.PIPE, text=True, check=True).stdout
    for line in sorted(listing.splitlines(), key=lambda x: ref.as_number(x.split(' ')[0]), reverse=True):
        version, folder = re.fullmatch(r'(\S+) \[(.*)\]', line.strip()).groups()
        path = os.path.join(folder, version, 'Roslyn', 'bincore', 'csc.dll')
        if os.path.isfile(path):
            return [dotnet, 'exec', path]
    sys.exit('The .NET SDK is needed for this step and was not found.')


class Compiler:
    def __init__(self, unity, work):
        self.unity, self.work, self.csc = unity, work, find_compiler()
        self.packages = ref.Packages()
        self.resolved, _ = self.packages.resolve(ref.read_json(os.path.join(ref.PROJECT, 'Packages', 'manifest.json'))['dependencies'])
        self.assemblies, self.homeless = ref.assemblies()
        cache = os.path.join(unity, 'Resources', 'PackageManager', 'ProjectTemplates', 'libcache')
        self.precompiled = {os.path.basename(path)[:-4]: path for template in sorted(os.listdir(cache)) for path in dlls(os.path.join(cache, template, 'ScriptAssemblies'))}
        self.nunit = os.path.join(unity, 'Resources', 'PackageManager', 'BuiltInPackages', 'com.unity.ext.nunit', 'net40', 'unity-custom', 'nunit.framework.dll')

    def modules(self, editor):
        """Engine modules the project can use. Optional ones count only when the manifest, or a package in it, asks for them."""
        prefix = 'com.unity.modules.'
        optional, enabled = {n[len(prefix):] for n in self.packages.manifest if n.startswith(prefix)}, {n[len(prefix):] for n in self.resolved if n.startswith(prefix)}
        for path in dlls(os.path.join(self.unity, 'Managed', 'UnityEngine')):
            name = os.path.basename(path)[:-4]
            if name.startswith('Unity.Cecil') or name.startswith('UnityEditor') and not editor:
                continue
            module = re.fullmatch(r'UnityEngine\.(\w+)Module', name)
            if module is None or module.group(1).lower() not in optional - enabled:
                yield path

    def framework(self, editor_only):
        """Editor assemblies are compiled for .NET Framework, everything else for .NET Standard 2.1."""
        if editor_only:
            api = os.path.join(self.unity, 'UnityReferenceAssemblies', 'unity-4.8-api')
            names = ('mscorlib', 'System', 'System.Core', 'System.Numerics', 'System.Runtime.Serialization', 'System.Xml', 'System.Xml.Linq', 'System.Net.Http', 'System.IO.Compression', 'System.IO.Compression.FileSystem',
                     'Microsoft.CSharp', 'System.Data')
            return [os.path.join(api, n + '.dll') for n in names if os.path.isfile(os.path.join(api, n + '.dll'))] + dlls(os.path.join(api, 'Facades'))
        base = os.path.join(self.unity, 'NetStandard')
        return dlls(os.path.join(base, 'ref', '2.1.0')) + dlls(os.path.join(base, 'compat', '2.1.0', 'shims', 'netfx')) + dlls(os.path.join(base, 'compat', '2.1.0', 'shims', 'netstandard'))

    def response_file(self, assembly, editor, folder):
        """Writes the compiler's arguments. Returns its path, the project assemblies it needs, and problems that need no compiler to see."""
        problems, needs, references = [], [], self.framework(assembly.editor_only)
        if not assembly.get('noEngineReferences', False):
            references += self.modules(editor)
            if editor:
                android = os.path.join(self.unity, 'PlaybackEngines', 'AndroidPlayer')
                references += [os.path.join(android, n) for n in ('UnityEditor.Android.Extensions.dll', 'Unity.Android.Types.dll', 'Unity.Android.Gradle.dll')]
        for name in assembly.get('references', []):
            if name in self.assemblies:
                if self.assemblies[name].scripts:
                    needs.append(name)
            elif name in self.precompiled:
                references.append(self.precompiled[name])
            else:
                problems.append(f'{ref.relative(assembly.path)}: reference {name} matches no assembly in the project or its packages')
        for name in assembly.get('precompiledReferences', []):
            if name == 'nunit.framework.dll':
                references.append(self.nunit)
            else:
                problems.append(f'{ref.relative(assembly.path)}: precompiled reference {name} is not known')
        defines = COMMON + (EDITOR if editor else PLAYER) + (FRAMEWORK if assembly.editor_only else STANDARD)
        for rule in assembly.get('versionDefines', []):
            version = ref.EDITOR_VERSION if rule['name'] == 'Unity' else self.resolved.get(rule['name'])
            if ref.satisfies(version, rule.get('expression', '')):
                defines.append(rule['define'])
        out = os.path.join(folder, assembly.name + '.dll')
        lines = ['/nostdlib+', '/target:library', '/langversion:9.0', '/deterministic+', '/optimize-', '/debug-', '/utf8output', '/preferreduilang:en-US', '/skipanalyzers+', '/nowarn:0169,0649,1701,1702',
                 '/unsafe' + ('+' if assembly.get('allowUnsafeCode', False) else '-'), '/define:' + ';'.join(dict.fromkeys(defines)), f'/out:"{out}"']
        lines += [f'/reference:"{r}"' for r in dict.fromkeys(references)] + [f'/reference:"{os.path.join(folder, n)}.dll"' for n in needs] + [f'"{s}"' for s in assembly.scripts]
        path = os.path.join(folder, assembly.name + '.rsp')
        with open(path, 'w', encoding='utf-8') as f:
            f.write('\n'.join(lines) + '\n')
        return path, needs, problems

    def call(self, name, folder, *extra):
        result = subprocess.run(self.csc + ['/noconfig', '@' + os.path.join(folder, name + '.rsp')] + list(extra), cwd=ref.PROJECT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding='utf-8')
        return result.returncode == 0, [x.strip() for x in result.stdout.splitlines() if x.strip() and not re.match(r'(Microsoft \(R\)|Copyright)', x)]

    def compile(self, name, folder):
        """Returns success, messages, and what the assemblies above get to see: None for everything, a set of files left out, or False for nothing."""
        good, lines = self.call(name, folder)
        if good:
            return True, lines, None
        response, left_out, output = os.path.join(folder, name + '.rsp'), set(), lines
        with open(response, encoding='utf-8') as f:
            arguments = f.read().splitlines()
        for _ in range(6):
            with open(os.path.join(folder, name + '.partial.rsp'), 'w', encoding='utf-8') as f:
                f.write('\n'.join(x for x in arguments if x.strip('"') not in left_out) + '\n')
            usable, output = self.call(name + '.partial', folder, '/refonly')
            if usable:
                return False, lines, left_out
            broken = {os.path.join(ref.PROJECT, m.group(1)) for m in map(MESSAGE.match, output) if m and m.group(4) == 'error'} - left_out
            if not broken:
                break
            left_out |= broken
        return False, lines, False

    def run(self, editor, only, show_warnings, jobs):
        label, started = 'editor' if editor else 'android', time.time()
        folder = os.path.join(self.work, 'csharp', label)
        os.makedirs(folder, exist_ok=True)
        wanted = {a.name for a in self.assemblies.values() if a.scripts and (editor or not (a.editor_only or a.is_test))}
        problems, needs = [f'{ref.relative(s)}: belongs to no assembly definition' for s in self.homeless], {}
        for name in sorted(wanted):
            _, needs[name], found = self.response_file(self.assemblies[name], editor, folder)
            problems += found
        if only:
            unknown = set(only) - {a.name for a in self.assemblies.values() if a.scripts}
            if unknown:
                sys.exit('No such assembly, or it has no scripts: ' + ', '.join(sorted(unknown)))
            keep, queue = set(), [n for n in only if n in wanted]
            while queue:
                name = queue.pop()
                if name not in keep:
                    keep.add(name)
                    queue += needs[name]
            wanted = keep
        # Kahn's order with a small pool: an assembly starts as soon as everything it refers to is finished.
        waiting, done, running, results, notes = set(wanted), set(), {}, {}, []
        with ThreadPoolExecutor(jobs) as pool:
            while waiting or running:
                ready = sorted(n for n in waiting if all(d in done for d in needs[n]))
                if not ready and not running:
                    sys.exit('Assembly definitions refer to each other in a circle: ' + ', '.join(sorted(waiting)))
                for name in ready:
                    waiting.discard(name)
                    blocked = [d for d in needs[name] if results[d][2] is False]
                    if blocked:
                        results[name] = (False, [], False)
                        notes.append(f'{name} was not compiled: {", ".join(blocked)} has to compile first')
                        done.add(name)
                    else:
                        running[pool.submit(self.compile, name, folder)] = name
                if running:
                    for future in wait(running, return_when=FIRST_COMPLETED)[0]:
                        name = running.pop(future)
                        results[name] = future.result()
                        done.add(name)
                        if results[name][2]:
                            notes.append(f'Assemblies that use {name} were checked without ' + ', '.join(sorted(os.path.basename(p) for p in results[name][2])))
        errors, warnings = [], []
        for name in sorted(results):
            for line in results[name][1]:
                line = line.replace(ref.PROJECT + os.sep, '')
                m = MESSAGE.match(line)
                (warnings if m and m.group(4) == 'warning' or ' warning ' in line and not m else errors).append(line)
        errors, warnings = list(dict.fromkeys(errors)), list(dict.fromkeys(warnings))
        good = all(r[0] for r in results.values()) and not problems
        print(f'C# {label}: {len(results)} assemblies, {sum(len(self.assemblies[n].scripts) for n in results)} scripts, {len(errors) + len(problems)} errors, {len(warnings)} warnings, {time.time() - started:.0f} s')
        for word, names in (('compiled', [n for n in sorted(results) if results[n][0]]), ('failed', [n for n in sorted(results) if not results[n][0]])):
            if names:
                print(f'  {word}: ' + ', '.join(names))
        for line in problems + errors[:60] + ([f'… and {len(errors) - 60} more errors'] if len(errors) > 60 else []) + notes:
            print('  ' + line)
        shown = warnings if show_warnings else [w for w in warnings if re.search(r'CS061[28]', w)][:20]
        for line in shown:
            print('  ' + line)
        if len(shown) < len(warnings):
            print('  (--warnings lists every warning)')
        return good


def main():
    parser = argparse.ArgumentParser(description=__doc__.strip().split('\n')[0])
    parser.add_argument('--work', required=True, help='private folder for build output')
    parser.add_argument('--unity', help='Editor/Data folder of Unity ' + ref.EDITOR_VERSION)
    parser.add_argument('--only', action='append', help='assembly to compile, with what it needs; may be repeated')
    parser.add_argument('--pass', dest='which', choices=('editor', 'android'))
    parser.add_argument('--warnings', action='store_true')
    parser.add_argument('--jobs', type=int, default=2)
    args = parser.parse_args()
    unity = ref.unity_data(args.unity)
    if unity is None:
        sys.exit('This step needs the files of a Unity editor. Pass --unity or set UNITY_DATA.')
    compiler = Compiler(unity, os.path.abspath(args.work))
    passes = [p for p in (True, False) if args.which in (None, 'editor' if p else 'android')]
    results = [compiler.run(p, args.only, args.warnings, args.jobs) for p in passes]
    sys.exit(0 if all(results) else 1)


if __name__ == '__main__':
    main()
