#!/usr/bin/env python3
"""Renders docs/CHECKLIST.md from docs/checklist.json and checks it.

  python3 tools/dev/checklist.py            check, then write CHECKLIST.md
  python3 tools/dev/checklist.py --check    check only (CI): fails on missing files, bad status or a stale CHECKLIST.md
  python3 tools/dev/checklist.py set TO-09 tested unity/.../VortexSystem.cs --note "..."   update one item

Statuses: tested, implemented, partial, planned. An item that is not planned must link at least one existing file, and a partial item
must say what is missing. Items are never deleted: the list mirrors the owner's brief.
"""
import json, pathlib, sys
ROOT = pathlib.Path(__file__).resolve().parents[2]
DATA, OUT = ROOT / "docs/checklist.json", ROOT / "docs/CHECKLIST.md"

def load(): return json.loads(DATA.read_text(encoding="utf-8"))

def problems(doc):
    bad, seen = [], set()
    for s in doc["sections"]:
        for i in s["items"]:
            if i["id"] in seen: bad.append(f"{i['id']}: duplicate id")
            seen.add(i["id"])
            if i["status"] not in doc["statuses"]: bad.append(f"{i['id']}: unknown status {i['status']}")
            if i["build"] not in doc["builds"]: bad.append(f"{i['id']}: unknown build {i['build']}")
            if i["status"] != "planned":
                if not i["where"]: bad.append(f"{i['id']}: {i['status']} without a file")
                bad += [f"{i['id']}: missing file {w}" for w in i["where"] if not (ROOT / w).exists()]
            if i["status"] == "partial" and not i["note"]: bad.append(f"{i['id']}: partial without a note")
    return bad

def render(doc):
    items = [i for s in doc["sections"] for i in s["items"]]
    n = {k: sum(i["status"] == k for i in items) for k in doc["statuses"]}
    o = ["# Feature checklist", "", "Generated from `checklist.json` by `tools/dev/checklist.py`; edit the json, not this file. Every requirement in",
         "[`PRODUCTION_SPEC.txt`](PRODUCTION_SPEC.txt) has a row, and rows are never removed.", "",
         f"**{len(items)} items**: " + ", ".join(f"{n[k]} {k}" for k in doc["statuses"]), ""]
    o += [f"- **{k}**: {v}" for k, v in doc["statuses"].items()] + ["", "Builds: " + "; ".join(f"**{k}** {v}" for k, v in doc["builds"].items()), "",
          "| Build | " + " | ".join(doc["statuses"]) + " | total |", "|---|" + "---|" * (len(doc["statuses"]) + 1)]
    for b in doc["builds"]:
        row = [i for i in items if i["build"] == b]
        o.append(f"| {b} | " + " | ".join(str(sum(i["status"] == k for i in row)) for k in doc["statuses"]) + f" | {len(row)} |")
    for s in doc["sections"]:
        o += ["", f"## {s['title']} (brief section {s['spec']})" if s["spec"].isdigit() else f"\n## {s['title']}", "", "| | Requirement | Build | Status | Where | Check by playing |", "|---|---|---|---|---|---|"]
        for i in s["items"]:
            where = "<br>".join(f"[{pathlib.PurePath(w).name}](../{w})" for w in i["where"])
            text = i["text"] + (f"<br>*{i['note']}*" if i["note"] else "")
            o.append("| " + " | ".join([i["id"], text, i["build"], i["status"], where, i["verify"]]).replace("\n", " ") + " |")
    return "\n".join(o) + "\n"

def main(a):
    doc = load()
    if a[:1] == ["set"]:
        item = next((i for s in doc["sections"] for i in s["items"] if i["id"] == a[1]), None)
        if not item: sys.exit(f"no item {a[1]}")
        rest = a[3:]; note = None
        if "--note" in rest: k = rest.index("--note"); note = rest[k + 1]; rest = rest[:k] + rest[k + 2:]
        item["status"] = a[2]
        if rest: item["where"] = rest
        if note is not None: item["note"] = note
        DATA.write_text(json.dumps(doc, indent=1, ensure_ascii=False), encoding="utf-8")
    bad = problems(doc); text = render(doc)
    if "--check" in a and (not OUT.exists() or OUT.read_text(encoding="utf-8") != text): bad.append("CHECKLIST.md is stale: run tools/dev/checklist.py")
    if "--check" not in a: OUT.write_text(text, encoding="utf-8")
    print("\n".join(bad) if bad else text.split("\n")[5]); sys.exit(1 if bad else 0)

main(sys.argv[1:])
