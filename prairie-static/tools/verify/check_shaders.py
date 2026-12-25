#!/usr/bin/env python3
"""Compiles every shader of the game against the shader library of the real URP, for Vulkan and for OpenGL ES 3.2.

    python3 tools/verify/check_shaders.py --work DIR [--unity DIR] [--only NAME] [--quick] [FILE ...]

Each pass goes through glslang's HLSL front end to SPIR-V, through the SPIR-V validator, and on to GLSL ES 3.20, which is compiled again. That finds what is
misspelled, has the wrong type, is missing from URP or cannot run on a phone. It is not Unity's own compiler: Unity may still refuse a loop it cannot unroll, or
accept something glslang rejects. Besides compiling it holds the project's own rules: vertex and fragment stages only, at most 12 textures per stage, one identical
UnityPerMaterial block in all passes (or the SRP batcher skips the shader), no derivative sampling inside loops.

FILE checks single shaders instead of all of them. --quick leaves out the keyword variants."""
import argparse
import array
import concurrent.futures
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time

sys.dont_write_bytecode = True
from unityref import ASSETS, EDITOR_VERSION, HERE, relative, unity_data  # noqa: E402

SHADERS = os.path.join(ASSETS, 'PrairieStatic', 'Shaders')
SAMPLES = os.path.join(HERE, 'samples')
LIBRARIES = ('com.unity.render-pipelines.core', 'com.unity.render-pipelines.universal', 'com.unity.render-pipelines.universal-config')
MOST_TEXTURES = 12
# What Unity defines for every shader it compiles for a phone. The last one switches off a fallback for a function glslang already has.
COMMON = ['SHADER_API_MOBILE=1', 'SHADER_TARGET=45', 'UNITY_VERSION=600030', 'UNITY_COMPILER_HLSLCC=1', 'UNITY_ENABLE_REFLECTION_BUFFERS=1', 'UNITY_NO_DXT5nm=1', 'UNITY_COLORSPACE_LINEAR=1', 'INTRINSIC_WAVEREADFIRSTLANE=1']
APIS = {'Vulkan': 'SHADER_API_VULKAN=1', 'GLES 3.2': 'SHADER_API_GLES3=1'}
STAGES = {'vertex': ('vert', 'SHADER_STAGE_VERTEX=1'), 'fragment': ('frag', 'SHADER_STAGE_FRAGMENT=1')}
FOREIGN_STAGES = ('geometry', 'hull', 'domain', 'surface', 'kernel', 'raytracing')
BUILT_IN_KEYWORDS = {'multi_compile_instancing': ['INSTANCING_ON'], 'multi_compile_fog': ['FOG_EXP2'], 'multi_compile_shadowcaster': ['SHADOWS_DEPTH']}


class ShaderError(Exception):
    pass


# --- reading ShaderLab

class Pass:
    def __init__(self, name, code, file, line):
        self.name, self.code, self.file, self.line = name, code, file, line
        self.pragmas = [m.group(1).split('//')[0].split() for m in re.finditer(r'^\s*#pragma\s+(.*)$', code, re.M)]

    def entry(self, stage):
        return next((p[1] for p in self.pragmas if p[0] == stage and len(p) > 1), None)

    def variants(self, stage):
        """The plain pass, then each keyword on its own. Combinations are left out: their number explodes and they rarely break alone."""
        keywords = []
        for p in self.pragmas:
            kind = p[0]
            for suffix, other in (('_vertex', 'fragment'), ('_fragment', 'vertex')):
                if kind.endswith(suffix):
                    kind = None if other == stage else kind[:-len(suffix)]
                    break
            if kind in BUILT_IN_KEYWORDS:
                keywords += BUILT_IN_KEYWORDS[kind]
            elif kind and re.fullmatch(r'(multi_compile|shader_feature)(_local)?', kind):
                keywords += [k for k in p[1:] if k.strip('_')]
        return [[]] + [[k] for k in dict.fromkeys(keywords)]


def without_comments(text):
    """Same length and lines, comments blanked, so that positions still fit the file."""
    blank = lambda m: re.sub(r'[^\n]', ' ', m.group(0)) if m.group(0)[0] == '/' else m.group(0)
    return re.sub(r'//[^\n]*|/\*.*?\*/|"[^"\n]*"', blank, text, flags=re.S)


def closing(text, at):
    depth = 0
    for m in re.finditer(r'[{}]', text[at:]):
        depth += 1 if m.group(0) == '{' else -1
        if depth == 0:
            return at + m.end()
    raise ShaderError('a brace is never closed')


def parse(file):
    """Returns the shader's name, its non-texture properties and its passes, each with the shared HLSLINCLUDE blocks in front of its own code."""
    with open(file, encoding='utf-8-sig') as f:
        text = f.read().replace('\r\n', '\n')
    clean = without_comments(text)
    # Braces inside HLSL must not count while reading the ShaderLab around it.
    outer = re.sub(r'(HLSLPROGRAM|HLSLINCLUDE)(.*?)ENDHLSL', lambda m: m.group(1) + re.sub(r'[^\n]', ' ', m.group(2)) + 'ENDHLSL', clean, flags=re.S)
    if re.search(r'\bCGPROGRAM\b|\bCGINCLUDE\b', outer):
        raise ShaderError('CGPROGRAM brings in the old built-in pipeline; use HLSLPROGRAM')
    name = re.search(r'\bShader\s*"([^"]+)"', outer)
    if not name:
        raise ShaderError('no Shader "name"')
    if outer[closing(outer, outer.index('{', name.end())):].strip():
        raise ShaderError('there is something after the closing brace of the shader')
    properties = re.search(r'\bProperties\s*\{', outer)
    names = []
    if properties:
        block = outer[properties.start():closing(outer, properties.end() - 1)]
        names = [m.group(1) for m in re.finditer(r'(\w+)\s*\(\s*"[^"]*"\s*,\s*(?!2D|3D|Cube|2DArray)\w+', block)]

    def code(at):
        end = clean.index('ENDHLSL', at)
        start = clean.index('\n', at) + 1
        return '#line %d "%s"\n%s\n' % (clean.count('\n', 0, start) + 1, file, text[start:end])

    shared = [(m.start(), code(m.start())) for m in re.finditer(r'\bHLSLINCLUDE\b', outer)]
    subshaders = [(m.start(), closing(outer, m.end() - 1)) for m in re.finditer(r'\bSubShader\s*\{', outer)]
    passes = []
    for m in re.finditer(r'\bPass\s*\{', outer):
        end = closing(outer, m.end() - 1)
        block, line = outer[m.start():end], outer.count('\n', 0, m.start()) + 1
        program = re.search(r'\bHLSLPROGRAM\b', block)
        title = re.search(r'\bName\s*"([^"]*)"', block)
        title = title.group(1) if title else 'pass %d' % (len(passes) + 1)
        if not program:
            raise ShaderError('pass "%s" in line %d has no HLSLPROGRAM' % (title, line))
        inside = [s for s in subshaders if s[0] < m.start() < s[1]]
        includes = [c for at, c in shared if at < m.start() and (not any(a < at < b for a, b in subshaders) or any(a < at < b for a, b in inside))]
        passes.append(Pass(title, ''.join(includes) + code(m.start() + program.start()), file, line))
    if not passes and not re.search(r'\bUsePass\b', outer):
        raise ShaderError('no pass')
    return name.group(1), names, passes


# --- making URP digestible for glslang

FUNCTION = re.compile(r'((?:\b(?:static|inline|precise|noinline)\s+)*)\b(\w+)\s+(\w+)\s*\(([^(){};]*)\)\s*(?::\s*\w+\s*)?\{')


def drop_half_twins(text):
    """URP writes many functions twice, for float and for half. glslang has no type of its own for half, so the second is a redefinition to it. The later one is blanked."""
    seen, out, at = set(), [], 0
    scan = re.compile(r'^[ \t]*#[^\n]*|[{}]|' + FUNCTION.pattern, re.M)
    while True:
        m = scan.search(text, at)
        if not m:
            break
        if m.group(0).lstrip().startswith('#'):
            out.append(text[at:m.end()])
            at = m.end()
            continue
        start, opening = m.start(), m.end() - 1
        end = closing(text, opening) if text[opening] == '{' else m.end()
        name = m.group(3)
        if name:
            kinds = []
            for p in m.group(4).split(','):
                words = [w for w in p.split(':')[0].split('=')[0].split() if w not in ('in', 'const', 'precise', 'nointerpolation')]
                kinds.append(' '.join(words[:-1]).replace('min16float', 'float') + (re.search(r'\[.*', p).group(0) if '[' in p else ''))
            key = (name, tuple(kinds))
            if key in seen:
                out += [text[at:start], '\n' * text.count('\n', start, end)]
                at = end
                continue
            seen.add(key)
        out.append(text[at:end])
        at = end
    return ''.join(out) + text[at:]


def library(unity, work):
    """A copy of URP's includes in which every file ends with a line break, which glslang insists on."""
    target = os.path.join(work, 'urp-' + EDITOR_VERSION)
    source = os.path.join(unity, 'Resources', 'PackageManager', 'BuiltInPackages')
    if not os.path.exists(os.path.join(target, 'complete')):
        shutil.rmtree(target, ignore_errors=True)
        for package in LIBRARIES:
            if not os.path.isdir(os.path.join(source, package)):
                raise ShaderError('the editor files have no ' + package)
            for folder, folders, files in os.walk(os.path.join(source, package)):
                folders[:] = [d for d in folders if not d.endswith('~') and d not in ('Tests', 'Editor')]
                for name in files:
                    if name.endswith(('.hlsl', '.cginc')):
                        path = os.path.join(folder, name)
                        copy = os.path.join(target, 'Packages', os.path.relpath(path, source))
                        os.makedirs(os.path.dirname(copy), exist_ok=True)
                        with open(path, encoding='utf-8-sig', errors='replace') as f, open(copy, 'w', encoding='utf-8') as g:
                            g.write(f.read().rstrip('\n') + '\n')
        open(os.path.join(target, 'complete'), 'w').close()
    return target


# --- compiling

def run(*command, text=None):
    p = subprocess.run(command, input=text, capture_output=True, text=True, timeout=120)
    return p.returncode, p.stdout + p.stderr


def errors(output, include):
    """The first few distinct messages, with paths people can open and without the "Expected" that glslang adds after each real one."""
    lines, places = [], set()
    for line in output.splitlines():
        m = re.match(r'(?:ERROR: )?(/[^:]+|\S+):(\d+): (.*)', line.strip())
        if line.startswith('ERROR: ') and m and 'compilation errors' not in line:
            path = m.group(1)
            path = path[len(include) + 1:] if path.startswith(include) else relative(path) if path.startswith(ASSETS) else os.path.basename(path)
            place = '%s(%s): ' % (path, m.group(2))
            if place not in places or not re.search(r' : Expected\s*$', line):
                lines.append(place + m.group(3))
            places.add(place)
        elif not m and re.match(r'error|ERROR', line.strip()) and 'compilation errors' not in line:
            lines.append(line.strip())
    return list(dict.fromkeys(lines))[:4] or [output.strip()[:300] or 'failed without a message']


def without_precision(module):
    """The SPIR-V file without its mediump marks. This version of SPIRV-Cross can put the copies it makes for them into the wrong scope; Unity uses another translator."""
    words = array.array('I')
    with open(module, 'rb') as f:
        words.frombytes(f.read())
    out, at, decorate, member_decorate, function = words[:5], 5, 71, 72, 54
    while at < len(words):
        size, code = words[at] >> 16, words[at] & 0xffff
        if code == function:
            break
        if not (code == decorate and words[at + 2] == 0 or code == member_decorate and words[at + 3] == 0):
            out.extend(words[at:at + size])
        at += size
    with open(module, 'wb') as f:
        f.write(out.tobytes() + words[at:].tobytes())


def functions(text):
    for m in FUNCTION.finditer(text):
        yield m.group(3), text[m.end() - 1:closing(text, m.end() - 1)]


def sampling_in_loops(text, own):
    """Names of the game's functions that sample with derivatives inside a loop. Unity's compiler has to unroll such a loop and gives up when it cannot."""
    found = []
    for name, body in functions(text):
        if name not in own:
            continue
        for loop in re.finditer(r'\b(?:for|while)\s*\(', body):
            opening = body.find('{', loop.end())
            stop = body.find(';', body.find(')', loop.end())) if opening < 0 else closing(body, opening)
            if re.search(r'\.Sample(?:Bias)?\s*\(', body[loop.end():stop]):
                found.append(name)
                break
    return found


def material_block(text):
    m = re.search(r'\bcbuffer\s+UnityPerMaterial\b[^{]*\{(.*?)\}', text, re.S)
    return re.sub(r'\s+', ' ', re.sub(r'^\s*#.*$', '', m.group(1), flags=re.M)).strip() if m else None


def own_functions(file, seen=None):
    """Functions written in the shader and in the includes next to it, not in URP."""
    seen = seen if seen is not None else set()
    if file in seen or not os.path.isfile(file):
        return set()
    seen.add(file)
    with open(file, encoding='utf-8-sig') as f:
        text = without_comments(f.read())
    names = {m.group(3) for m in FUNCTION.finditer(text)}
    for m in re.finditer(r'#\s*include\s+"([^"]+)"', text):
        if not m.group(1).startswith('Packages/'):
            for base in (os.path.dirname(file), SHADERS):
                names |= own_functions(os.path.normpath(os.path.join(base, m.group(1))), seen)
    return names


def compile_stage(job):
    """One entry point for one graphics API and one variant. Returns (problems, textures, material block)."""
    file, p, stage, api, keywords, include, work, known = job
    short, stage_define = STAGES[stage]
    entry = p.entry(stage)
    defines = COMMON + [APIS[api], stage_define] + [k + '=1' for k in keywords]
    flags = ['-D' + d for d in defines]
    base = os.path.join(work, 'shaders', hashlib.sha1(repr((file, p.name, p.line, stage, api, keywords)).encode()).hexdigest()[:16])
    source = base + '.hlsl'
    with open(source, 'w', encoding='utf-8') as f:
        f.write(p.code)
    includes = ['-I' + os.path.dirname(file), '-I' + SHADERS, '-I' + include]
    code, text = run('glslangValidator', '-E', '-D', '-S', short, '-e', entry, *includes, *flags, source)
    if code or 'ERROR:' in text:
        return errors(text, include), 0, None, None
    block = material_block(text)
    key = hashlib.sha1((stage + entry + text).encode()).hexdigest()
    if key in known:
        return [], known[key], block, key
    problems = ['%s samples a texture inside a loop with the derivatives of the pixel; use a _LOD or _GRAD version' % n for n in (sampling_in_loops(text, own_functions(file)) if stage == 'fragment' else [])]
    with open(source, 'w', encoding='utf-8') as f:
        f.write(drop_half_twins(text))
    code, output = run('glslangValidator', '-D', '-V', '--target-env', 'vulkan1.1', '--auto-map-bindings', '--auto-map-locations', '-S', short, '-e', entry, '-o', base + '.spv', source)
    if code:
        return problems + errors(output, include), 0, block, None
    code, output = run('spirv-val', '--target-env', 'vulkan1.1', base + '.spv')
    if code:
        return problems + ['invalid SPIR-V: ' + output.strip()[:300]], 0, block, None
    without_precision(base + '.spv')
    code, glsl = run('spirv-cross', '--es', '--version', '320', base + '.spv')
    if code:
        return problems + ['no GLSL ES version: ' + glsl.strip()[:300]], 0, block, None
    with open(base + '.' + short, 'w', encoding='utf-8') as f:
        f.write(glsl)
    code, output = run('glslangValidator', base + '.' + short)
    if code:
        return problems + ['GLSL ES: ' + e for e in errors(output, include)], 0, block, None
    textures = len(re.findall(r'^\s*(?:layout\([^)]*\)\s*)?uniform\s+(?:\w+\s+)?[iu]?sampler\w+', glsl, re.M))
    if textures > MOST_TEXTURES:
        problems.append('%d textures; %d is the limit' % (textures, MOST_TEXTURES))
    return problems, textures, block, key if not problems else None


def check(files, unity, work, quick):
    """Returns (problems, notes). A problem is (shader file, text)."""
    for tool in ('glslangValidator', 'spirv-val', 'spirv-cross'):
        if not shutil.which(tool):
            raise ShaderError(tool + ' is missing (Ubuntu: glslang-tools, spirv-tools, spirv-cross)')
    include = library(unity, work)
    os.makedirs(os.path.join(work, 'shaders'), exist_ok=True)
    cache = os.path.join(work, 'shaders-passed.json')
    known = json.load(open(cache, encoding='utf-8')) if os.path.exists(cache) else {}
    problems, jobs, names = [], [], {}
    for file in files:
        try:
            name, properties, passes = parse(file)
        except (ShaderError, ValueError) as e:
            problems.append((file, str(e)))
            continue
        if name in names:
            problems.append((file, '"%s" is also the name of %s' % (name, relative(names[name]))))
        names[name] = file
        for p in passes:
            for pragma in p.pragmas:
                if pragma[0] in FOREIGN_STAGES:
                    problems.append((file, 'pass "%s": a %s stage is not allowed' % (p.name, pragma[0])))
            for stage in STAGES:
                if not p.entry(stage):
                    problems.append((file, 'pass "%s" has no #pragma %s' % (p.name, stage)))
                    continue
                for keywords in p.variants(stage)[:1 if quick else None]:
                    jobs += [(file, p, stage, api, keywords, include, work, known) for api in APIS]
    said, blocks, passed, most = {}, {}, {}, 0
    with concurrent.futures.ThreadPoolExecutor(2) as pool:
        for job, (found, textures, block, key) in zip(jobs, pool.map(compile_stage, jobs)):
            file, p, stage, api, keywords = job[:5]
            most = max(most, textures)
            if key:
                passed[key] = textures
            if block is not None:
                blocks.setdefault(file, {}).setdefault(block, p.name)
            for text in found:
                said.setdefault((file, text), []).append(('pass "%s", %s' % (p.name, stage), api, ' '.join(keywords)))
    for (file, text), places in said.items():
        where = list(dict.fromkeys(place for place, _, _ in places))
        text = where[0] + (' and %d more' % (len(where) - 1) if len(where) > 1 else '') + ': ' + text
        limits = [api for api in APIS if all(a == api for _, a, _ in places)] + ([places[0][2]] if all(k for _, _, k in places) else [])
        problems.append((file, text + (' [only with %s]' % ', '.join(limits) if limits else '')))
    for file, found in blocks.items():
        if len(found) > 1:
            problems.append((file, 'UnityPerMaterial differs between the passes %s, so the SRP batcher skips this shader' % ' and '.join('"%s"' % n for n in list(found.values())[:2])))
    with open(cache, 'w', encoding='utf-8') as f:
        json.dump(passed if set(files) >= set(all_shaders()) else {**known, **passed}, f)
    return problems, '%d shaders, %d entry points and variants, up to %d textures' % (len(names), len(jobs), most)


def all_shaders():
    found = [os.path.join(SAMPLES, f) for f in sorted(os.listdir(SAMPLES)) if f.endswith('.shader')]
    for folder, folders, names in os.walk(SHADERS):
        folders.sort()
        found += [os.path.join(folder, n) for n in sorted(names) if n.endswith('.shader')]
    return found


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('files', nargs='*', metavar='FILE')
    p.add_argument('--work', required=True, help='folder for intermediate files; keep it between runs and unchanged shaders are skipped')
    p.add_argument('--unity', help='Editor/Data folder of Unity ' + EDITOR_VERSION)
    p.add_argument('--only', help='only shader files whose name contains this')
    p.add_argument('--quick', action='store_true')
    a = p.parse_args()
    unity = unity_data(a.unity)
    if not unity:
        print('Shaders: skipped, there are no editor files here (set UNITY_DATA)')
        return 0
    started = time.time()
    files = [os.path.abspath(f) for f in a.files] or [f for f in all_shaders() if not a.only or a.only.lower() in os.path.basename(f).lower()]
    os.makedirs(a.work, exist_ok=True)
    try:
        problems, summary = check(files, unity, os.path.abspath(a.work), a.quick)
    except ShaderError as e:
        sys.exit('Shaders: ' + str(e))
    print('Shaders: %s, %s, %.0f s' % (summary, 'no problems' if not problems else '%d problem%s' % (len(problems), 's' if len(problems) > 1 else ''), time.time() - started))
    for file, text in problems:
        print('  %s: %s' % (relative(file) if file.startswith(ASSETS) else os.path.basename(file), text))
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
