"""Lettering. Road signs use Overpass, an open redrawing of the public-domain highway alphabets; painted and printed things use the others.
Fonts come from pinned npm packages (OFL 1.1 or Apache 2.0), are checked against their published hash and only read as data. Text ends up as
pixels; no font file is shipped by these scripts except Barlow Condensed, which the project already carries.

usage: python -I fonts.py --record     prints the licence record"""
import base64, hashlib, io, json, os, sys, tarfile, urllib.request

CACHE = os.environ.get("PS_TOWN_CACHE", os.path.expanduser("~/.cache/prairie-static/town"))
RES = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../../unity/PrairieStatic/Assets/PrairieStatic/Resources"))
NPM = {
    "overpass": ("@fontsource/overpass", "6.0.0", "The Overpass Project Authors (Delve Withrington and others)", "SIL Open Font License 1.1"),
    "yellowtail": ("@fontsource/yellowtail", "6.0.0", "Astigmatic (Brian J. Bonislawsky)", "Apache License 2.0"),
    "alfa-slab-one": ("@fontsource/alfa-slab-one", "6.0.0", "The Alfa Slab One Project Authors (JM Sole)", "SIL Open Font License 1.1"),
    "league-gothic": ("@fontsource/league-gothic", "6.0.0", "The League Gothic Project Authors", "SIL Open Font License 1.1"),
    "permanent-marker": ("@fontsource/permanent-marker", "6.0.0", "Font Diner", "Apache License 2.0"),
}
FACE = {  # name -> (package or None for a project font, file stem)
    "hwy": ("overpass", "overpass-latin-700-normal"), "hwyx": ("overpass", "overpass-latin-900-normal"), "hwyl": ("overpass", "overpass-latin-600-normal"),
    "script": ("yellowtail", "yellowtail-latin-400-normal"), "slab": ("alfa-slab-one", "alfa-slab-one-latin-400-normal"), "gothic": ("league-gothic", "league-gothic-latin-400-normal"), "pen": ("permanent-marker", "permanent-marker-latin-400-normal"),
    "cond": (None, "BarlowCondensed-SemiBold"), "condm": (None, "BarlowCondensed-Medium"), "mono": (None, "FieldbookMono-Medium"),
}


def path(face):
    pkg, stem = FACE[face]
    if pkg is None: return os.path.join(RES, "Fonts", stem + ".ttf")
    ttf = os.path.join(CACHE, "fonts", stem + ".ttf")
    if os.path.exists(ttf): return ttf
    from fontTools.ttLib import TTFont
    name, ver, _, _ = NPM[pkg]; url = f"https://registry.npmjs.org/{name}/-/{name.split('/')[-1]}-{ver}.tgz"
    data = urllib.request.urlopen(url).read(); got = "sha512-" + base64.b64encode(hashlib.sha512(data).digest()).decode(); want = PIN[pkg]
    if got != want: raise SystemExit(f"{name}@{ver} does not match the pinned hash")
    with tarfile.open(fileobj=io.BytesIO(data)) as t: raw = t.extractfile(f"package/files/{stem}.woff2").read()
    os.makedirs(os.path.dirname(ttf), exist_ok=True); f = TTFont(io.BytesIO(raw)); f.flavor = None; f.save(ttf + ".part"); os.replace(ttf + ".part", ttf); return ttf


PIN = {
    "overpass": "sha512-K0CtkuBzXJxYGEmWeZpX19cs7X8LV2fchN+XxpXSqLTvG8ZTG5lA9/c3KQ1uj/rMyeUV4nmHHkMneBFLOyp9YQ==",
    "yellowtail": "sha512-Pg0g10NYBpreaogFYZW3iOiWSlqcN1LanW0ZtTDqKhBiOdsvL+RjFUZBcvJFb0GgJkzcp37OS5gZrre/kpunFw==",
    "alfa-slab-one": "sha512-hnZ75hvtQDfxoog+kIUwdPJvtq0LH5+DtRpuG+ejvQnT8lOCjBnIfbYgl6J7WuZoZloS4zdikBR+SPECFpujIA==",
    "league-gothic": "sha512-2LLkS1A/oYo9zIloELY0lzsuIJ7mzPNIcsAge5xKodkQl96b665BmG1TgaLkXTIx7E5zjzqwogxJ8md1plNa1Q==",
    "permanent-marker": "sha512-2meK1nC2V1ibe1adZoaxQMtqJkQbJ/QdUjUEyq+l2vRwbm7jKfNUWmhqfjuiWgS0JPsiqZ7lZvdHG0aQPwQdFQ==",
}


def record():
    return [dict(asset=f"{n}@{v} (lettering only, rendered into textures)", creator=c, source=f"https://www.npmjs.com/package/{n}", licence=l) for n, v, c, l in NPM.values()]


if __name__ == "__main__":
    if "--record" in sys.argv: print(json.dumps(record(), indent=1))
    else: [print(k, path(k)) for k in FACE]
