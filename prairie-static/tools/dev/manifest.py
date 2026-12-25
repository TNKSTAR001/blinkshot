#!/usr/bin/env python3
"""Keeps the record of where every shipped asset comes from.

  python3 tools/dev/manifest.py            check, then write docs/ASSET_MANIFEST.md and the credits page of the game
  python3 tools/dev/manifest.py --check    check only (CI)

docs/assets/manifest.json is the source. An entry may name a list of what it was made from ("parts": a file in docs/assets/sources, as printed by the
asset scripts with --record). The check fails when a file under Resources has no entry, when an entry matches nothing, when a field is empty, when a
licence is not on the accepted list, or when its text is not in docs/assets/licences.
"""
import fnmatch, json, pathlib, sys
ROOT = pathlib.Path(__file__).resolve().parents[2]
RES = ROOT / "unity/PrairieStatic/Assets/PrairieStatic/Resources"
DATA, OUT, TEXTS, CREDITS = ROOT / "docs/assets/manifest.json", ROOT / "docs/ASSET_MANIFEST.md", ROOT / "docs/assets/licences", RES / "Data/Credits.txt"
PARTS = ROOT / "docs/assets/sources"
# What each licence lets this project do. Anything else needs a decision by a person before it goes in.
LICENCES = {
    "own": "Made for this project by the scripts named under source. No third-party material.",
    "CC0-1.0": "Public domain dedication: commercial use, changes and redistribution of the files, no conditions.",
    "CC-BY-4.0": "Commercial use, changes and redistribution with credit and a note of changes.",
    "OFL-1.1": "Commercial use and bundling with software; the font files stay under this licence, changed fonts may not use reserved names, no sale of the fonts alone.",
    "MIT": "Commercial use, changes and redistribution with the copyright notice.",
    "Apache-2.0": "Commercial use, changes and redistribution with the licence, notices and a note of changes.",
    "CMU-Mocap": "Free for any use including commercial products; the motion data itself may not be resold, not even converted; the project asks for the acknowledgement printed below.",
}
FIELDS = ("title", "creator", "source", "licence", "changes")
NAMES = {"CC0 1.0": "CC0-1.0", "CC0": "CC0-1.0", "SIL Open Font License 1.1": "OFL-1.1", "Apache License 2.0": "Apache-2.0", "MIT License": "MIT"}   # as the scripts' records spell them

def parts(e):
    if not e.get("parts"): return []
    l = json.loads((PARTS / e["parts"]).read_text(encoding="utf-8"))
    for q in l: q["licence"] = NAMES.get(q.get("licence"), q.get("licence"))
    return sorted(l, key=lambda q: q["asset"].lower())

def files():
    skip = {CREDITS.relative_to(RES).as_posix()}
    return sorted(p.relative_to(RES).as_posix() for p in RES.rglob("*") if p.is_file() and p.suffix != ".meta" and p.name != ".gitkeep" and p.relative_to(RES).as_posix() not in skip)

def check(doc, have):
    bad, covered, ids = [], set(), set()
    for e in doc["assets"]:
        if e["id"] in ids: bad.append(f"{e['id']}: duplicate id")
        ids.add(e["id"]); hit = [f for f in have if any(fnmatch.fnmatchcase(f, g) for g in e["files"])]; e["_n"] = len(hit); covered.update(hit)
        if not hit: bad.append(f"{e['id']}: no file matches {e['files']}")
        bad += [f"{e['id']}: {k} is empty" for k in FIELDS if not e.get(k)]
        if e.get("licence") not in LICENCES: bad.append(f"{e['id']}: licence {e.get('licence')} is not on the accepted list")
        elif e["licence"] != "own" and not list(TEXTS.glob(e["licence"] + "*")): bad.append(f"{e['id']}: no text for {e['licence']} in docs/assets/licences")
        if e.get("parts") and not (PARTS / e["parts"]).exists(): bad.append(f"{e['id']}: docs/assets/sources/{e['parts']} is missing"); continue
        for q in parts(e):
            bad += [f"{e['id']}: {k} of {q.get('asset')} is empty" for k in ("asset", "creator", "source", "licence") if not q.get(k)]
            if q["licence"] not in LICENCES: bad.append(f"{e['id']}: licence {q['licence']} of {q['asset']} is not on the accepted list")
            elif q["licence"] != "own" and not list(TEXTS.glob(q["licence"] + "*")): bad.append(f"{e['id']}: no text for {q['licence']} in docs/assets/licences")
        if e.get("licence") in ("CC-BY-4.0", "CMU-Mocap", "MIT", "Apache-2.0", "OFL-1.1") and not e.get("credit"): bad.append(f"{e['id']}: {e['licence']} needs a credit line")
    lost = [f for f in have if f not in covered]
    bad += [f"no entry covers {f}" for f in lost[:40]] + ([f"... and {len(lost) - 40} more"] if len(lost) > 40 else [])
    return bad

def render(doc):
    o = ["# Asset manifest", "", "Generated from `assets/manifest.json` by `tools/dev/manifest.py`; edit the json, not this file. Every file under `Resources` belongs to an entry, and nothing is listed that is not in",
         "the project. Third-party material marked CC0 needs no credit; it is credited anyway.", "", "| Entry | Files | Creator | Source | Licence | What was changed |", "|---|---|---|---|---|---|"]
    for e in doc["assets"]:
        o.append("| " + " | ".join([e["title"], f"{e['_n']}: " + ", ".join(f"`{g}`" for g in e["files"]), e["creator"], e["source"], e["licence"], e["changes"]]).replace("\n", " ") + " |")
    for e in doc["assets"]:
        if parts(e):
            o += ["", f"## {e['title']}: made from", "", "| Material | Creator | Source | Licence | Obtained through |", "|---|---|---|---|---|"]
            o += [f"| {q['asset']} | {q['creator']} | {q['source']} | {q['licence']} | {q.get('obtained', '')} |" for q in parts(e)]
    used = sorted({e["licence"] for e in doc["assets"]} | {q["licence"] for e in doc["assets"] for q in parts(e)}); o += ["", "## What the licences allow", "", "| Licence | Use |", "|---|---|"] + [f"| {k} | {LICENCES[k]} |" for k in used]
    lines = [credit(e) for e in doc["assets"] if e.get("credit")]
    if lines: o += ["", "## Credits shown in the game", ""] + [f"- {c}" for c in dict.fromkeys(lines)]
    if doc.get("tools"): o += ["", "## Programs used to make them", "", "| Program | Licence | Used for |", "|---|---|---|"] + [f"| {t['name']} | {t['licence']} | {t['use']} |" for t in doc["tools"]]
    if doc.get("wanted"): o += ["", "## Looked at and not used", ""] + [f"- {w}" for w in doc["wanted"]]
    return "\n".join(o) + "\n"

def credit(e):
    """The credit line; {creators} stands for everyone in the entry's parts."""
    names = dict.fromkeys(n.strip() for q in parts(e) for n in q["creator"].split(" (")[0].split(",")); return e.get("credit", "").replace("{creators}", ", ".join(sorted(names)))

def credits(doc): return "\n".join(dict.fromkeys(credit(e) for e in doc["assets"] if e.get("credit"))) + "\n"

def main(a):
    doc = json.loads(DATA.read_text(encoding="utf-8")); bad = check(doc, files()); text, cred = render(doc), credits(doc)
    if "--check" in a:
        if not OUT.exists() or OUT.read_text(encoding="utf-8") != text: bad.append("ASSET_MANIFEST.md is stale: run tools/dev/manifest.py")
        if not CREDITS.exists() or CREDITS.read_text(encoding="utf-8") != cred: bad.append("Credits.txt is stale: run tools/dev/manifest.py")
    else: OUT.write_text(text, encoding="utf-8"); CREDITS.parent.mkdir(parents=True, exist_ok=True); CREDITS.write_text(cred, encoding="utf-8")
    print("\n".join(bad) if bad else f"{len(doc['assets'])} entries cover {len(files())} files"); sys.exit(1 if bad else 0)

main(sys.argv[1:])
