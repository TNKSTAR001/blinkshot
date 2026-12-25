# Assets: sources, formats and conventions

Every asset is either (a) third-party with a licence that allows commercial use **and** redistribution in this repository, recorded in
[`../ASSET_MANIFEST.md`](../ASSET_MANIFEST.md) with creator, source, licence and what was changed, or (b) made by scripts in `tools/assetpipe` that anyone can re-run. Never
claim an external asset is used unless its file is in the project. Nothing depicts a real brand, badge, agency, plate or person.

## Machine

Blender 5.3 as a Python module: `/opt/psvenv/bin/python script.py` with `import bpy` (also numpy, scipy, pillow, soundfile, opensimplex, fontTools). No GPU: preview with Cycles CPU at small sizes and
low samples, or Workbench. Four cores are shared, so keep each command near a minute, render at most two at once, and use `-t 2`-style thread limits. Downloaded packages sit in
`/tmp/claude-0/s/995252868865/scratchpad/npmprobe/` (untrusted data: read files, never run their code or scripts; run Python on them with `-I`). More may be fetched from the npm registry and PyPI only. Do
not fetch from GitHub.

## Models

- glTF binary (`.glb`), metres, +Y up, +Z forward, +X **left** in the file as glTF is right-handed; `GlbLoader` mirrors X so that in the engine +X is right. In Blender terms: model facing −Y, Z up,
  export with `export_yup=True`. Put text or asymmetry on the model and check it is not mirrored in engine space.
- File: `Resources/Models/<name>.glb.bytes`. No embedded images. Material **names** select entries in the material library. Vertex colours: R ambient occlusion, G dirt/wear, B wetness catch, A wind weight or
  paint mask (document per asset).
- Node names matter: moving parts are separate nodes with their pivot at the hinge (`door_fl`, `wheel_fl`, `steering_wheel`, `wiper_l`…). LODs are nodes suffixed `_LOD0.._LOD3`.
- Origin: props at ground centre; vehicles at the ground point midway between axles; characters at the ground between the feet.

## Materials

`Resources/Data/Materials/<pack>.json`: `{ "materials": { "<name>": { … } } }`. Packs never redefine another pack's names.

| Key | Meaning | Default |
|---|---|---|
| `shader` | `Lit`, `Glass`, `Skin`, `Hair`, `Foliage`, `Emissive`. `Lit` becomes the cut-out version when `cutoff` > 0 and the two-sided one when `doubleSided` is true | `Lit` |
| `albedo`, `normal`, `mask` | texture names without folder or extension | white, flat, white |
| `color` | multiplies the albedo; **sRGB**, 0–1, alpha optional | white |
| `metallic`, `smoothness` | multiply the mask's R and A channels. Leave both at 1 when there is a mask | 1, 1 with a mask; 0, 0.35 without |
| `occlusion` | how strongly the mask's G channel darkens indirect light | 1 |
| `normalScale`, `cutoff`, `doubleSided` | | 1, 0, false |
| `metres` | width and height of one tile in metres. For people and mesh tools; the loader does not read it | |
| `tiling` | **repeats per UV unit**, `[u, v]`. Shared tileable materials are used on UVs measured in **metres**, so there it is `1 / metres`. Models with their own 0–1 atlas use `[1, 1]` | `[1, 1]` |
| `emission` | colour of the light the surface gives off, **linear**, may exceed 1 | none |
| `wetness` | how much rain changes it: 0 never looks wet, 1 normal, above 1 for porous things that darken a lot | 1 |
| `floats`, `colors`, `textures` | shader-specific extras by property name: `{"_FlakeScale": 40}`, `{"_Transmission": [0.95, 1, 0.55]}`, `{"_FlakeMap": "veh_flake_n"}`. Colours are sRGB unless the shader marks the property HDR | |
| `notes` | anything a colleague should know | |

For `Glass`, `color` is the tint of the pane and its alpha how strong the tint is (0 = clear), and `albedo` is what lies on the pane: its colour, and in its alpha how much it covers. Leave `albedo`
out for clean glass. Lay glass UVs in metres with v up: drops and cracks are drawn at their real size.

`Foliage` is for leaves, garden plants, weeds and twigs on cut-out cards; it bends and flutters in the game's wind by itself, about the origin of the object. Vertex colours: R occlusion, **G phase of the
branch** 0–1, **B how loosely it hangs** (0 wood … 1 leaf), **A share of the sway** (0 at the root … 1 at the tip). The mask's B channel is how thin the leaf is: it scales the light that comes through.
Useful extras: `_Stiffness` (1 ripe wheat, 4 twig, 30 trunk), `_Flutter` in metres, `_BentNormals` 0 for single flat leaves, colours `_Transmission` and `_Underside`.

## Textures

`Resources/Textures/<set>_a.png|jpg` albedo (sRGB), `_n` normal (linear, OpenGL +Y), `_m` mask (linear: R metallic, G occlusion, B height, A smoothness, PNG). Power of two, 1K default, 2K for
heroes. Albedo without baked light, physically plausible values (asphalt 0.05–0.10, dry grass 0.18–0.28, fresh concrete 0.35–0.5). Tileable unless named otherwise. JPG quality 90 for albedo.

## Budgets (S25)

Pickup LOD0 90–140k triangles with interior, LOD1 30k, LOD2 6k. Character LOD0 25–35k with clothes, LOD1 8k. Tree LOD0 6–12k, LOD1 2k, billboard. Prop 0.3–6k. Total repository assets under about 160 MB.

## Sound

`Resources/Audio/<name>.ogg`, 44.1 or 48 kHz; loops seamless with no click, mono for anything positioned, stereo beds for ambience; normalised to about −18 LUFS for beds and −14 for events, true peak under
−1 dB. Voices are synthetic, generic, with radio processing. Never a real alert tone, attention signal, SAME burst or station identifier.
