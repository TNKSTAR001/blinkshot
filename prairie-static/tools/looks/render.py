#!/usr/bin/env python3
"""Renders the fixed pictures in shots.json with the headless game and lays them out for judging.

  python3 tools/looks/render.py --out DIR [--runs land,storm] [--size 1170x540] [--jobs 2] [--quality High] [--host "dotnet path/GameHost.dll"]
  python3 tools/looks/render.py --out DIR --against OLDER_DIR     adds sheets that show every picture beside the older one, with the share of changed pixels

Each run is one start of the game, so runs can go at the same time. Pictures come from a software renderer unless the host says otherwise: they show the look, not the speed on a phone.
"""
import argparse, concurrent.futures as cf, json, pathlib, shlex, subprocess, sys, time
HERE = pathlib.Path(__file__).resolve().parent; ROOT = HERE.parents[1]

def go(run, a):
    out = a.out / run["id"]; out.mkdir(parents=True, exist_ok=True); launch = dict(run["launch"])
    if a.quality: launch["quality"] = a.quality
    cmd = shlex.split(a.host) + ["--launch", json.dumps(launch), "--out", str(out), "--size", a.size] + (["--snapshots", str(a.snapshots)] if a.snapshots else []); t = time.time()
    try: r = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=a.timeout); code, text = r.returncode, r.stdout
    except subprocess.TimeoutExpired as e: code, text = "timed out", (e.stdout or b"").decode("utf8", "replace") if isinstance(e.stdout, bytes) else (e.stdout or "")
    (out / "log.txt").write_text(text, encoding="utf-8"); have = {p.stem for p in out.glob("*.png")}; missing = [s["name"] for s in launch["shots"] if s["name"] not in have]
    return run["id"], code, missing, time.time() - t

def sheet(files, titles, path, across=2, width=1170):
    from PIL import Image, ImageDraw
    if not files: return
    rows = (len(files) + across - 1) // across; first = Image.open(files[0]); w = width; h = round(w * first.height / first.width); page = Image.new("RGB", (across * w, rows * (h + 26)), (18, 20, 22)); d = ImageDraw.Draw(page)
    for i, (f, t) in enumerate(zip(files, titles)):
        x, y = i % across * w, i // across * (h + 26); page.paste(Image.open(f).convert("RGB").resize((w, h), Image.LANCZOS), (x, y + 26)); d.text((x + 8, y + 7), t, fill=(222, 214, 196))
    page.save(path, quality=90)

def changed(a, b):
    from PIL import Image, ImageChops
    x, y = Image.open(a).convert("RGB"), Image.open(b).convert("RGB")
    if x.size != y.size: y = y.resize(x.size)
    h = ImageChops.difference(x, y).convert("L").histogram(); return sum(h[12:]) / max(1, sum(h))

def main():
    p = argparse.ArgumentParser(); p.add_argument("--out", type=pathlib.Path, required=True); p.add_argument("--runs", default=""); p.add_argument("--size", default="1170x540"); p.add_argument("--jobs", type=int, default=2)
    p.add_argument("--quality"); p.add_argument("--snapshots", type=pathlib.Path); p.add_argument("--against", type=pathlib.Path); p.add_argument("--timeout", type=int, default=1500); p.add_argument("--sheets-only", action="store_true")
    p.add_argument("--host", default=f"dotnet run -c Release --project {ROOT / 'tools/runner/GameHost'} --"); a = p.parse_args(); a.out = a.out.resolve(); a.out.mkdir(parents=True, exist_ok=True)
    runs = json.loads((HERE / "shots.json").read_text(encoding="utf-8"))["runs"]; want = set(filter(None, a.runs.split(","))); bad = want - {r["id"] for r in runs}
    if bad: sys.exit("no run called " + ", ".join(sorted(bad)))
    runs = [r for r in runs if not want or r["id"] in want]; failed = False
    if not a.sheets_only:
        with cf.ThreadPoolExecutor(a.jobs) as pool:
            for f in cf.as_completed([pool.submit(go, r, a) for r in runs]):
                id, code, missing, s = f.result(); failed |= code != 0 or bool(missing); print(f"{id}: {'ok' if code == 0 else code}, {s:.0f} s" + (", missing " + ", ".join(missing) if missing else ""), flush=True)
    for r in runs:
        names = [s["name"] for s in r["launch"]["shots"] if (a.out / r["id"] / (s["name"] + ".png")).exists()]; files = [a.out / r["id"] / (n + ".png") for n in names]
        sheet(files, [n + ("   " + r["judge"][n] if n in r["judge"] else "") for n in names], a.out / (r["id"] + ".jpg"))
        if a.against:
            pairs, titles = [], []
            for n, f in zip(names, files):
                old = a.against / r["id"] / (n + ".png")
                if old.exists(): pairs += [old, f]; titles += [n + "  before", f"{n}  now, {changed(old, f):.0%} of the picture changed"]
            sheet(pairs, titles, a.out / (r["id"] + "_against.jpg"))
    sys.exit(1 if failed else 0)

main()
