"""Builds the runner's projects without MSBuild: reads the .csproj files, calls the C# compiler directly and keeps every result under a hash of what went into it.

Many people build this tree at the same time on one machine. A result that anybody has built before is taken from the shared store, a changed file rebuilds only what depends on it, and a module that does
not compile at the moment is replaced by the last one that did. dotnet build stays the reference: same project files, slower, no fallbacks.

    from quickbuild import Builder            see GameHost/gamehost
    python3 quickbuild.py GameHost/GameHost.csproj [Name=Value ...]     prints the folder with the program
"""
import fcntl, glob, hashlib, json, os, re, shutil, subprocess, sys, tempfile, time
import xml.etree.ElementTree as ET

RUNNER = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STORE = os.environ.get("PRAIRIE_BUILD_STORE", os.path.join(tempfile.gettempdir(), "prairie-static", "build"))
ERROR = re.compile(r"^(?P<file>[^(]+)\((?P<line>\d+),\d+\): error (?P<code>CS\d+): (?P<text>.*)$")


class BuildFailed(Exception):
    """errors: list of (file, line, code, text)."""
    def __init__(self, assembly, errors, output): super().__init__(assembly + " does not compile"); self.assembly, self.errors, self.output = assembly, errors, output


def digest(*parts):
    h = hashlib.sha256()
    for p in parts: h.update(p if isinstance(p, bytes) else str(p).encode()); h.update(b"\0")
    return h.hexdigest()


class Project:
    """The part of a project file this tool understands: properties, conditions, compile globs, resources, references, friends."""
    def __init__(self, path, given):
        self.path = os.path.abspath(path); self.dir = os.path.dirname(self.path); self.given = dict(given); self.props = dict(given)
        self.compile, self.resources, self.projects, self.friends, self.packages = [], [], [], [], []; self.default_items = True
        name = os.path.splitext(os.path.basename(self.path))[0]; self.props.setdefault("MSBuildProjectName", name); self.props["MSBuildProjectDirectory"] = self.dir; self.props["MSBuildThisFileDirectory"] = self.dir + "/"
        for props in reversed(self._above("Directory.Build.props")): self.props["MSBuildThisFileDirectory"] = os.path.dirname(props) + "/"; self._read(ET.parse(props).getroot())
        self.props["MSBuildThisFileDirectory"] = self.dir + "/"; root = ET.parse(self.path).getroot()
        for g in root: # the default glob comes before everything a project says about Compile
            if self._tag(g) == "PropertyGroup":
                for p in g:
                    if self._tag(p) == "EnableDefaultCompileItems" and (p.text or "").strip().lower() == "false": self.default_items = False
        if self.default_items: self.compile = [f for f in self._glob("**/*.cs") if not re.search(r"/(bin|obj|\.work)/", f)]
        self._read(root); self.name = self.props.get("AssemblyName", name); self.exe = self.props.get("OutputType", "Library").lower() == "exe"

    def _above(self, file):
        found, d = [], self.dir
        while True:
            p = os.path.join(d, file)
            if os.path.exists(p): found.append(p); break
            if d == os.path.dirname(d): break
            d = os.path.dirname(d)
        return found

    @staticmethod
    def _tag(e): return e.tag.split("}")[-1] if isinstance(e.tag, str) else ""

    def expand(self, text):
        text = text or ""
        def prop(m):
            body = m.group(1); call = re.match(r"^(\w+)\.Contains\('([^']*)'\)$", body)
            if call: return "true" if call.group(2) in self.props.get(call.group(1), "") else "false"
            return self.props.get(body, "")
        before = None
        while before != text: before = text; text = re.sub(r"\$\(((?:[^()]|\([^()]*\))*)\)", prop, text)
        return text

    def true(self, element):
        c = element.get("Condition")
        if not c: return True
        c = self.expand(c); out, i = [], 0
        for m in re.finditer(r"\s*(!?\s*Exists\('([^']*)'\)|'([^']*)'\s*(==|!=)\s*'([^']*)'|\(|\)|\bOr\b|\bAnd\b|\btrue\b|\bfalse\b|!)", c, re.I):
            if c[i:m.start()].strip(): raise ValueError("Condition not understood: " + c)
            i = m.end(); t = m.group(1); low = t.lower()
            if m.group(2) is not None: v = os.path.exists(os.path.join(self.dir, m.group(2).replace("\\", "/"))); out.append(str(not v if t.startswith("!") else v))
            elif m.group(4): same = m.group(3).lower() == m.group(5).lower(); out.append(str(same if m.group(4) == "==" else not same))
            else: out.append({"or": "or", "and": "and", "true": "True", "false": "False", "!": "not"}.get(low, t))
        if c[i:].strip(): raise ValueError("Condition not understood: " + c)
        return bool(eval(" ".join(out), {"__builtins__": {}}))

    def _glob(self, pattern):
        p = os.path.join(self.dir, pattern.replace("\\", "/"))
        return sorted(os.path.normpath(f) for f in glob.glob(p, recursive=True) if os.path.isfile(f)) if "*" in p else [os.path.normpath(p)]
    def _files(self, text): return [f for part in self.expand(text).split(";") if part.strip() for f in self._glob(part.strip())]

    def _read(self, root):
        for g in root:
            kind = self._tag(g)
            if kind not in ("PropertyGroup", "ItemGroup") or not self.true(g): continue
            for e in g:
                t = self._tag(e)
                if not t or not self.true(e): continue
                if kind == "PropertyGroup":
                    if t not in self.given: self.props[t] = self.expand(e.text).strip()
                elif t == "Compile":
                    if e.get("Remove"): gone = set(self._files(e.get("Remove"))); self.compile = [f for f in self.compile if f not in gone]
                    if e.get("Include"): out = set(self._files(e.get("Exclude"))) if e.get("Exclude") else set(); self.compile += [f for f in self._files(e.get("Include")) if f not in out and f not in self.compile]
                elif t == "EmbeddedResource" and e.get("Include"):
                    for f in self._files(e.get("Include")): self.resources.append((f, self.expand(e.get("LogicalName") or os.path.basename(f))))
                elif t == "ProjectReference": self.projects += [os.path.normpath(os.path.join(self.dir, self.expand(e.get("Include")).replace("\\", "/")))]
                elif t == "PackageReference": self.packages.append((e.get("Include"), e.get("Version")))
                elif t == "InternalsVisibleTo": self.friends.append(self.expand(e.get("Include")))


class Builder:
    def __init__(self, properties=None, say=None, fallbacks=True):
        self.properties = dict(properties or {}); self.say = say or (lambda s: print(s, file=sys.stderr)); self.fallbacks = fallbacks; self.done = {}; self._hashes = {}
        base = max(glob.glob("/usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll") + glob.glob("/usr/share/dotnet/sdk/*/Roslyn/bincore/csc.dll") + glob.glob(os.path.expanduser("~/.dotnet/sdk/*/Roslyn/bincore/csc.dll")), default=None)
        if not base: raise SystemExit("There is no .NET SDK on this machine.")
        self.csc = base; root = base.split("/sdk/")[0]; self.framework = max(glob.glob(root + "/packs/Microsoft.NETCore.App.Ref/10.*/ref/net10.0")); os.makedirs(STORE, exist_ok=True)

    def _hash(self, file):
        s = os.stat(file); k = (file, s.st_mtime_ns, s.st_size)
        if k not in self._hashes:
            with open(file, "rb") as f: self._hashes[k] = hashlib.sha256(f.read()).hexdigest()
        return self._hashes[k]

    def _package(self, name, version):
        home = os.path.expanduser(f"~/.nuget/packages/{name.lower()}/{version}/lib"); folders = [os.path.join(home, t) for t in ("net10.0", "net9.0", "net8.0", "net6.0", "netcoreapp3.1", "netstandard2.1", "netstandard2.0")]
        for f in folders:
            if os.path.isdir(f): return sorted(glob.glob(f + "/*.dll"))
        raise SystemExit(f"Package {name} {version} is not in the local cache; run dotnet restore once.")

    def build(self, path):
        """Returns {assembly name: path of the .dll} for a project and everything it needs."""
        path = os.path.abspath(path)
        if path in self.done: return self.done[path]
        project = Project(path, self.properties); needs = {}
        for p in project.projects: needs.update(self.build(p))
        extra = [d for n, v in project.packages for d in self._package(n, v)]; result = dict(needs)
        for d in extra: result[os.path.splitext(os.path.basename(d))[0]] = d
        try: result[project.name] = self._compile(project, needs, extra); self._remember(project.name, result[project.name])
        except BuildFailed as e:
            last = self._last(project.name) if self.fallbacks and project.name != "PrairieStatic.Game" else None
            if not last: raise
            f, line, code, text = e.errors[0] if e.errors else ("?", 0, "", e.output[:200]); self.say(f"{project.name} does not compile right now: {os.path.relpath(f, RUNNER)}({line}) {code} {text}\n  using the last one that did, from {time.strftime('%H:%M', time.localtime(os.path.getmtime(last)))}"); result[project.name] = last
        self.done[path] = result; return result

    def _remember(self, name, dll):
        try: tmp = os.path.join(STORE, name, f".last-{os.getpid()}"); open(tmp, "w").write(dll); os.replace(tmp, os.path.join(STORE, name, "last")); os.utime(dll)
        except OSError: pass
    def _last(self, name):
        try: dll = open(os.path.join(STORE, name, "last")).read().strip(); return dll if os.path.exists(dll) else None
        except OSError: return None

    def _compile(self, p, needs, extra):
        sources = [f for f in p.compile if os.path.exists(f)]; get = lambda k, d="": p.props.get(k, d); on = lambda k: get(k).lower() in ("true", "enable")
        versions = ["NET", "NET10_0", "NETCOREAPP", "TRACE", "RELEASE"] + [f"NET{v}_0_OR_GREATER" for v in range(5, 11)]; defines = [d for d in get("DefineConstants").split(";") if d] + versions
        flags = ["-nologo", "-nostdlib+", "-deterministic+", "-debug:portable", "-optimize+", "-utf8output", "-langversion:" + get("LangVersion", "latest"), "-nullable:" + ("enable" if on("Nullable") else "disable"), "-define:" + ";".join(defines), "-target:" + ("exe" if p.exe else "library"), "-warn:4", "-nowarn:" + ",".join(["1701", "1702"] + [w.replace("CS", "") for w in get("NoWarn").split(";") if w])]
        if on("AllowUnsafeBlocks"): flags.append("-unsafe+")
        made = '[assembly: System.Runtime.Versioning.TargetFramework(".NETCoreApp,Version=v10.0")]\n' + "".join(f'[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("{f}")]\n' for f in p.friends)
        if on("ImplicitUsings"): made = "".join(f"global using {u};\n" for u in ("System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks")) + made
        key = digest(self.csc, *flags, made, *[f + ":" + self._hash(f) for f in sorted(sources)], *[n + ":" + self._hash(f) for f, n in p.resources], *[os.path.basename(os.path.dirname(d)) for d in needs.values()], *extra)[:24]
        home = os.path.join(STORE, p.name, key); dll = os.path.join(home, p.name + ".dll")
        if os.path.exists(dll): return dll
        os.makedirs(os.path.join(STORE, p.name), exist_ok=True)
        with open(os.path.join(STORE, p.name, key + ".lock"), "w") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            if os.path.exists(dll): return dll
            work = tempfile.mkdtemp(prefix=".new-", dir=os.path.join(STORE, p.name))
            try:
                generated = os.path.join(work, "Generated.cs"); open(generated, "w").write(made); response = os.path.join(work, "build.rsp"); refs = sorted(glob.glob(self.framework + "/*.dll")) + list(needs.values()) + extra
                # The name of the store must not end up in the assembly: the same sources have to give the same identity in every folder, because remembered worlds are filed under it.
                open(response, "w").write("\n".join(flags + [f'-pathmap:"{work}"=/build', f'-out:"{os.path.join(work, p.name + ".dll")}"'] + [f'-r:"{r}"' for r in refs] + [f'-resource:"{f}",{n}' for f, n in p.resources] + [f'"{f}"' for f in sources + [generated]]))
                started = time.time(); run = subprocess.run(["dotnet", "exec", self.csc, "-noconfig", "@" + response], capture_output=True, text=True, cwd=work); output = run.stdout + run.stderr
                if run.returncode != 0:
                    errors = [(m["file"], int(m["line"]), m["code"], m["text"]) for m in map(ERROR.match, output.splitlines()) if m]; raise BuildFailed(p.name, errors, output)
                self.say(f"  built {p.name} in {time.time() - started:.1f} s"); os.remove(response)
                try: os.rename(work, home)
                except OSError: pass
            finally:
                if os.path.isdir(work): shutil.rmtree(work, ignore_errors=True)
        return dll

    def program(self, path):
        """Builds a program and gathers it with everything it needs in one folder. Returns the path of its .dll."""
        all_ = self.build(path); name = Project(os.path.abspath(path), self.properties).name; key = digest(*sorted(all_.values()))[:24]; home = os.path.join(STORE, "run", name + "-" + key); dll = os.path.join(home, name + ".dll")
        if not os.path.exists(dll):
            work = tempfile.mkdtemp(prefix=".new-", dir=(os.makedirs(os.path.join(STORE, "run"), exist_ok=True) or os.path.join(STORE, "run")))
            for f in all_.values():
                for e in (f, os.path.splitext(f)[0] + ".pdb"):
                    if os.path.exists(e): (os.link if os.stat(e).st_dev == os.stat(work).st_dev else shutil.copy)(e, os.path.join(work, os.path.basename(e)))
            json.dump({"runtimeOptions": {"tfm": "net10.0", "framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}, "configProperties": {"System.Globalization.Invariant": True, "System.GC.Server": False, "System.GC.Concurrent": False}}}, open(os.path.join(work, name + ".runtimeconfig.json"), "w"))
            try: os.rename(work, home)
            except OSError: shutil.rmtree(work, ignore_errors=True)
        os.utime(home); self._sweep(); return dll

    @staticmethod
    def _sweep():
        """Results nobody has used for a day go away."""
        mark = os.path.join(STORE, ".swept"); now = time.time()
        if os.path.exists(mark) and now - os.path.getmtime(mark) < 3600: return
        open(mark, "w").close()
        for d in glob.glob(os.path.join(STORE, "*", "*")):
            try:
                probe = d if os.path.isfile(d) or os.path.dirname(d).endswith("/run") else next(iter(glob.glob(d + "/*.dll")), d)
                if now - os.path.getmtime(probe) > 86400 and os.path.basename(d) != "last": shutil.rmtree(d) if os.path.isdir(d) else os.remove(d)
            except OSError: pass


if __name__ == "__main__":
    if len(sys.argv) < 2: raise SystemExit(__doc__)
    try: print(os.path.dirname(Builder(dict(a.split("=", 1) for a in sys.argv[2:])).program(sys.argv[1])))
    except BuildFailed as e:
        for f, line, code, text in e.errors[:40]: print(f"{f}({line}): {code} {text}", file=sys.stderr)
        raise SystemExit(str(e) if e.errors else e.output)
