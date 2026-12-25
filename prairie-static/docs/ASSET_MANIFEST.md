# Asset manifest

Generated from `assets/manifest.json` by `tools/dev/manifest.py`; edit the json, not this file. Every file under `Resources` belongs to an entry, and nothing is listed that is not in
the project. Third-party material marked CC0 needs no credit; it is credited anyway.

| Entry | Files | Creator | Source | Licence | What was changed |
|---|---|---|---|---|---|
| Barlow Condensed | 4: `Fonts/BarlowCondensed-*.ttf`, `Fonts/OFL-BarlowCondensed.txt` | Jeremy Tribby and the Barlow Project Authors | https://github.com/jpt/barlow, obtained as an npm package of the Google Fonts files | OFL-1.1 | none |
| Fieldbook Mono | 3: `Fonts/FieldbookMono-*.ttf`, `Fonts/OFL-FieldbookMono.txt` | Mike Abbink, Paul van der Laan and Pieter van Rosmalen for IBM Corp. (original: IBM Plex Mono) | https://github.com/IBM/plex | OFL-1.1 | Renamed, as the reserved font name requires, and reduced to the characters the game uses |
| Ground, road, building and crop surfaces | 147: `Textures/ground_*`, `Textures/road_*`, `Textures/bld_*`, `Textures/crop_*` | Made for this project from the scans listed below and from our own noise and drawing | tools/assetpipe/materials (build.py, ground.py, buildings.py, decals.py, macro.py) | CC0-1.0 | Scans recoloured, relit, combined, made seamless in new sizes, given wear, dirt and new detail; packed as base colour, normal and metallic-occlusion-height-smoothness maps |
| Smoke, dust, flame, spark, splash, windshield and water sheets | 16: `Textures/fx_*`, `Textures/water_*` | Made for this project | tools/assetpipe/materials/fx.py | own | none |
| Noise for clouds, wind and dither | 7: `Data/Noise/*` | Made for this project | tools/assetpipe/noise/build.py | own | none |
| Material descriptions | 2: `Data/Materials/*` | Made for this project | tools/assetpipe | own | none |
| Movements of the people | 2: `Data/Animations/people_*` | CMU Graphics Lab (recorded walks, runs and gestures); keyed and blended movements made for this project | http://mocap.cs.cmu.edu, obtained through the npm package ara3d-data 1.4.0; tools/assetpipe/characters (build_clips.py, clips.py, gait.py, mocap.py) | CMU-Mocap | Cut, looped, cleaned, retargeted to our own skeleton, blended with keyed poses, resampled and packed |

## Ground, road, building and crop surfaces: made from

| Material | Creator | Source | Licence | Obtained through |
|---|---|---|---|---|
| coast_sand_01 | Rob Tuytel | https://polyhaven.com/a/coast_sand_01 | CC0-1.0 | npm com.mavrodiev.asset-library@1.4.0 |
| concrete_floor_01 | Poly Haven | https://polyhaven.com/a/concrete_floor_01 | CC0-1.0 | npm kacaurajxz-skill@1.0.1 |
| forrest_ground_03 | Poly Haven (then Texture Haven) | https://polyhaven.com/a/forrest_ground_03 | CC0-1.0 | npm aframe-enviropacks@0.10.0 |
| grey_oak_veneer_01 | Jenelle van Heerden | https://polyhaven.com/a/grey_oak_veneer_01 | CC0-1.0 | npm fitout-assets@1.2.0 |
| island_tree_01 | Poly Haven | https://polyhaven.com/a/island_tree_01 | CC0-1.0 | npm @threenative/procedural-environment@0.1.29 |
| oak_wood_planks | Dimitrios Savva | https://polyhaven.com/a/oak_wood_planks | CC0-1.0 | npm fitout-assets@1.2.0 |
| old_linoleum_flooring_01 | Charlotte Baglioni | https://polyhaven.com/a/old_linoleum_flooring_01 | CC0-1.0 | npm com.mavrodiev.asset-library@1.4.0 |
| PaintedWood009C | ambientCG | https://ambientcg.com/view?id=PaintedWood009C | CC0-1.0 | npm com.mavrodiev.asset-library@1.4.0 |
| plaster_grey_04 | Poly Haven | https://polyhaven.com/a/plaster_grey_04 | CC0-1.0 | npm com.mavrodiev.asset-library@1.4.0 |
| rock_05 | Poly Haven (then Texture Haven) | https://polyhaven.com/a/rock_05 | CC0-1.0 | npm aframe-enviropacks@0.10.0 |
| rough_wood | Rob Tuytel | https://polyhaven.com/a/rough_wood | CC0-1.0 | npm @threenative/procedural-environment@0.1.29 |
| Rubber004 | ambientCG | https://ambientcg.com/view?id=Rubber004 | CC0-1.0 | npm com.mavrodiev.asset-library@1.4.0 |
| sandstone_cracks | Poly Haven (then Texture Haven) | https://polyhaven.com/a/sandstone_cracks | CC0-1.0 | npm aframe-enviropacks@0.10.0 |
| shrub_01 | Poly Haven | https://polyhaven.com/a/shrub_01 | CC0-1.0 | npm @threenative/procedural-environment@0.1.29 |
| Wood048 | ambientCG | https://ambientcg.com/view?id=Wood048 | CC0-1.0 | npm com.mavrodiev.asset-library@1.4.0 |

## What the licences allow

| Licence | Use |
|---|---|
| CC0-1.0 | Public domain dedication: commercial use, changes and redistribution of the files, no conditions. |
| CMU-Mocap | Free for any use including commercial products; the motion data itself may not be resold, not even converted; the project asks for the acknowledgement printed below. |
| OFL-1.1 | Commercial use and bundling with software; the font files stay under this licence, changed fonts may not use reserved names, no sale of the fonts alone. |
| own | Made for this project by the scripts named under source. No third-party material. |

## Credits shown in the game

- Barlow Condensed by Jeremy Tribby and the Barlow Project Authors, SIL Open Font License 1.1
- Fieldbook Mono is based on IBM Plex Mono, copyright IBM Corp., SIL Open Font License 1.1
- Surface scans (CC0): Charlotte Baglioni, Dimitrios Savva, Jenelle van Heerden, Poly Haven, Rob Tuytel, ambientCG
- The data used in this project was obtained from mocap.cs.cmu.edu. The database was created with funding from NSF EIA-0196217.

## Programs used to make them

| Program | Licence | Used for |
|---|---|---|
| Blender 5 as a Python module | GPL-3.0-or-later (does not extend to what is made with it) | modelling, baking, previews |
| NumPy, SciPy, Pillow, OpenSimplex, fontTools, soundfile | BSD, MIT, HPND | textures, noise, sound, fonts |
| espeak-ng | GPL-3.0-or-later (does not extend to what is made with it) | spelling out radio texts in sounds |
| Kokoro-82M voice model | Apache-2.0 | speaking the radio texts; style vectors are mixed so that no stock voice is heard |
