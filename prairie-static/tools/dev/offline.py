#!/usr/bin/env python3
"""Checks that the game cannot reach a network, a store, an advertiser or an analytics service: not in the code, not in the packages, not in what Android is asked for.

  python3 tools/dev/offline.py                  source, packages and Android manifests
  python3 tools/dev/offline.py --apk FILE.apk   also what a finished APK asks for (needs aapt2: --aapt2 PATH, $AAPT2, or one in the Android SDK)

Part of acceptance test 8. It proves that solo play has nothing to call; that the game is pleasant to play in airplane mode is still tried on a phone. When multiplayer is built, its
code goes into a folder of its own, which is then named here together with the reason.
"""
import json, os, pathlib, re, subprocess, sys
ROOT = pathlib.Path(__file__).resolve().parents[2]; PROJECT = ROOT / "unity/PrairieStatic"; GAME = PROJECT / "Assets/PrairieStatic"; RUNNER = ROOT / "tools/runner"
CODE = {
    r"\bSystem\.Net\b|\bHttpClient\b|\bWebClient\b|\bTcpClient\b|\bTcpListener\b|\bUdpClient\b|\bClientWebSocket\b": "talks to a network",
    r"\bUnityWebRequest\b|\bUnityEngine\.Networking\b|\bWWW\b\s*\(": "talks to a network",
    r"\bApplication\.OpenURL\b|Intent\.ActionView\b": "opens a web page or another app",
    r"\bUnityEngine\.(Purchasing|Advertisements|Analytics)\b|\bUnity\.Services\b|\bBillingClient\b|\bGoogleMobileAds\b|\bFirebase\b": "a store, an advertiser or an analytics service",
}
PACKAGES = r"purchasing|\bads\b|\.ads\.|advertisement|analytics|unitywebrequest|services\.|remote-config|cloud|firebase|admob|billing"
WORDS = r"in-app purchase|real money|premium currency|loot ?box|watch an ad\b|battle pass|season pass|subscri(be|ption)|rate (this|the) (app|game)|limited[- ]time offer"
ALLOWED = {"android.permission.VIBRATE": "haptics", "android.permission.WAKE_LOCK": "keeps the screen on during a chase"}

def text(p): return p.read_text(encoding="utf-8", errors="replace")
def strip(s): return re.sub(r'//[^\n]*|/\*.*?\*/', lambda m: "\n" * m.group(0).count("\n"), s, flags=re.S)
def line(s, at): return s.count("\n", 0, at) + 1

def source():
    bad = []; shipped = [p for p in GAME.rglob("*.cs") if "Editor" not in p.parts and "Tests" not in p.parts] + [p for d in ("Android", "Pipeline", "Gles", "UnityShim", "UnityShimUi", "Audio") for p in (RUNNER / d).rglob("*.cs") if "obj" not in p.parts and "bin" not in p.parts]
    for p in shipped:
        whole = text(p); s = strip(whole)
        for pattern, why in CODE.items(): bad += [f"{p.relative_to(ROOT)}:{line(s, m.start())}: {m.group(0)} {why}" for m in re.finditer(pattern, s)]
        bad += [f"{p.relative_to(ROOT)}:{line(s, m.start())}: text sounds like a store: {m.group(0)!r}" for m in re.finditer(WORDS, s, re.I)]
    for p in [q for q in (GAME / "Resources").rglob("*") if q.suffix in (".json", ".txt")]: bad += [f"{p.relative_to(ROOT)}: text sounds like a store: {m.group(0)!r}" for m in re.finditer(WORDS, text(p), re.I)]
    return bad, len(shipped)

def packages():
    p = PROJECT / "Packages/manifest.json"; names = json.loads(text(p))["dependencies"] if p.exists() else {}; bad = [f"{p.relative_to(ROOT)}: {n} is a network, store or analytics package" for n in names if re.search(PACKAGES, n)]
    lock = PROJECT / "Packages/packages-lock.json"
    if lock.exists(): bad += [f"{lock.relative_to(ROOT)}: {n} comes in through another package" for n in json.loads(text(lock))["dependencies"] if re.search(PACKAGES, n)]
    return bad, len(names)

def asked(names, where): return [f"{where}: asks for {n}" for n in names if n not in ALLOWED and not n.endswith(".DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION")]

def manifests():
    files = [p for r in (PROJECT / "Assets", RUNNER) for p in r.rglob("AndroidManifest*.xml") if "obj" not in p.parts and "bin" not in p.parts]; bad = []
    for p in files:
        s = re.sub(r"<!--.*?-->", "", text(p), flags=re.S); taken = set(re.findall(r'<uses-permission[^>]*android:name="([^"]+)"[^>]*tools:node="remove"', s))
        bad += asked([n for n in re.findall(r'<uses-permission[^>]*android:name="([^"]+)"', s) if n not in taken], p.relative_to(ROOT))
    for p in [q for q in RUNNER.rglob("*.cs") if "obj" not in q.parts and "bin" not in q.parts]: bad += asked([("android.permission." + n.upper()) for n in re.findall(r"UsesPermission\([^)]*Permission\.(\w+)", strip(text(p)))], p.relative_to(ROOT))
    return bad, len(files)

def aapt2(given):
    if given: return given
    if os.environ.get("AAPT2"): return os.environ["AAPT2"]
    for r in filter(None, (os.environ.get("ANDROID_HOME"), os.environ.get("ANDROID_SDK_ROOT"), "/opt/unity-ref/opt/unity/Editor/Data/PlaybackEngines/AndroidPlayer/SDK")):
        l = sorted(pathlib.Path(r).glob("build-tools/*/aapt2"))
        if l: return str(l[-1])
    sys.exit("aapt2 not found: pass --aapt2 PATH")

def apk(path, tool):
    out = subprocess.run([tool, "dump", "badging", path], capture_output=True, text=True)
    if out.returncode: return [f"{path}: aapt2 could not read it: {out.stderr.strip()[:300]}"], ""
    names = re.findall(r"uses-permission(?:-sdk-23)?: name='([^']+)'", out.stdout); own = re.search(r"package: name='([^']+)'.*?versionName='([^']*)'", out.stdout); abis = re.search(r"native-code: (.*)", out.stdout)
    return asked(names, path), f"{own.group(1)} {own.group(2)}, native code {abis.group(1) if abis else 'none'}, asks for {', '.join(names) or 'nothing'}"

def main(a):
    def option(name): return a[a.index(name) + 1] if name in a else None
    (s, ns), (p, np), (m, nm) = source(), packages(), manifests(); bad = s + p + m; print(f"{ns} source files, {np} packages, {nm} Android manifests read")
    if option("--apk"): b, about = apk(option("--apk"), aapt2(option("--aapt2"))); bad += b; print(about)
    print("\n".join(bad) if bad else "Nothing in it can reach a network, a store, an advertiser or an analytics service."); sys.exit(1 if bad else 0)

main(sys.argv[1:])
