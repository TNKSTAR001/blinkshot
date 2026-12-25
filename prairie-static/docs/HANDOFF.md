# Handover: first milestone, paused 25 December 2026, 20:30 UTC

**Nothing is playable yet.** Every part of "The Bridge at Dusk" has a first version under way, but no part was finished, reviewed or joined to the others when work paused. No APK of the
game exists. All 281 checklist items therefore still say "planned".

`PRODUCTION_SPEC.txt` stays the specification, `design/` the design. This page only says where the work stands; delete it and `handoff/` once the milestone is playable.

## What was measured at the pause

Every simulation module compiled together fails on two unfinished spots only: `ResidentSystem` has no `Save` and `Load` yet, and `World/CollisionWorld.cs` uses a class
`GroundSystem` that is not written. In the view code two more names are missing: `MirrorSet` (Actors) and `SoundCaptions` (Audio). `Ui` and `App` were not judged: the quick
compile check has no TextMeshPro.

| Module | Own tests (`tools/tests`, `dotnet test -p:Module=<name>`, one module per run) |
|---|---|
| Weather | 58 of 58 pass |
| Lightning and fire | 17 of 17 pass |
| Contract | 6 of 6 pass |
| Vehicles | 3 of 3 pass, but they only cover the old skeleton |
| Radar and instruments | 69 of 75 pass; the 6 failures are in the ground probe tests and were being looked into |
| World | 30 written, cannot run until `GroundSystem` exists |
| Vortices, Structures, Debris, Session | none written yet |

Presentation core (`tools/runner/GameTests`): 25 of 25 pass. `tools/dev/manifest.py`, `checklist.py --check` and `offline.py` pass.

## Where each part stands and what comes next

| Part | There | Next |
|---|---|---|
| Weather | complete by its own account | short module note |
| Vortices | life cycle, tube, suction vortices, satellite, gap, archive; plots look right in every special case | choose the bookmark moments, write tests for each special case |
| Structures | parts, joints, loads, solver, failure, shapes | damage survey, tests with the two houses of `wind_lab` |
| Debris | power lines, wires, arcs, poles | loose pieces and props (the system class itself), tests; a test line exists in `Tests/EditMode/Debris/LineDistrict.cs` |
| Lightning and fire | strikes, attachment, channels, spread, smoke; preheat bug found and fixed | cost of a tick inside a real house |
| Radar and instruments | radar, probe, tower, hand meter, radio link | the 6 failures |
| World | terrain, district, roads, test range, collision shapes | `GroundSystem`, crops, river and flood, player body, route finding |
| Session | world, registry, scenarios, saves, radio script, bulletins, reports, residents half done | residents' saving, mission, recorder, career, save store, scripted driver (decisions `stay`, `probe`, `bridge`), then `Simulation/Wiring/SystemRegistry.Modules.cs` |
| Vehicles | tyres, driveline, suspension, crash pulses; cabin fog, glass, wear and damage rules, all measured in benches | repeated airborne and landed events, rim strikes to the damage model, then the proof runs and real tests |
| Engine stand-in and renderer (`tools/runner`) | UnityShim, Gles, ShaderBaker, UnityShimUi (216 of 216 own checks), half of Pipeline | finish Pipeline, then `Headless` and `Android` (both empty) |
| Headless game (`GameHost`) | options, run loop, snapshots, summaries, pictures to PNG | waits for Pipeline; honour render scale, sRGB finish target, PNG holds encoded bytes |
| Unity project | packages, settings, editor setup and build scripts, meta generator, verification scripts | `.github/workflows/prairie-static-*.yml`, `docs/BUILDING.md`, one precision error in the shader check |
| People | movements (`Resources/Data/Animations`) | bodies and clothes: draping works in the bench `f_people/src`, nothing exported yet |
| Pickup | first model with draft textures | drawn textures (gauges, prints, seats), final bake, coarser models, second livery, `calder_sedan` |
| Materials and plants | ground, road, building, crop, water and effect sheets | leaf atlas, bark, `tree_*` models |
| Props | scripts for farmyard, power hardware, road furniture and signs in `tools/assetpipe/props` | export into `Resources/Models`, remaining props |
| Sound | 594 sounds and voices in `Resources/Audio` | remaining voices, the sound list the game reads (`tools/assetpipe/audio/build.py` writes it) |
| Storm picture | cloud, rain, tornado and dust in one marcher; convincing shape against the sun | far too yellow, a band of holes in the dust ring, flat top of the funnel, smoothing over time, cost on a phone |
| Light and finish | sky tables, bloom, exposure, near focus, reflections in puddles | review |
| Land and plants on screen | terrain shader, wind maps, wheat near and far | far patches of wheat, roads, water, grass, trees, `LandView` |
| Buildings, lines and props on screen | component meshes, state texture, wires, prop preparation | views themselves, first pictures |
| Vehicles and people on screen | paint, cockpit, tablet, wipers, damage; walking bench | `MirrorSet`, `CameraDirector`, people view |
| Rain, fire, sound on screen | glass water, rain, hail, splashes; flames, sparks, arcs, bolts; engine, tyre, wind, radio | joining them to the views, `SoundCaptions` |
| Application and interface | start to result flow, clock, worlds, saves, launch options; most pages of the interface | bind to the finished session, `GameViews.cs` still names placeholder classes |

## How to go on

1. **Finish the simulation first**: World, Session, Debris, Structures, the 6 radar failures, vortex tests. Then the wiring file, then one evening played from start to end without pictures.
2. Move the drafts in `handoff/acceptance` to `Tests/EditMode/Acceptance`, make them compile, add test 8 (scripted driver: drive, deploy, photograph, save, close, reopen, finish, paid once).
3. Finish `Pipeline` until `GameHost` draws a frame. Then `tools/looks/render.py` takes the 58 fixed pictures; score them as `tools/looks/README.md` says.
4. Finish the views part by part against those pictures, then the interface, then the preview APK. Run `tools/dev/offline.py --apk` on it.
5. Checklist statuses, `docs/MILESTONES/01-bridge-at-dusk.md`, pull request text.
6. Only then ask for the Unity download sites and try the real Unity build. That needs the owner's own Unity sign-in, licence and consent to Unity's terms.

The task descriptions the authors worked from are in `handoff/briefs/*.js.txt`. They still hold; add to each: *a colleague began this, start from the files that exist, the row above and the
bench in `handoff/benches.tar.xz`*. Put fewer authors to work at once than last time (25 on four processor cores made every build and test several times slower) and commit after each finished part.

## Things that are easy to forget

- Unity builds need every `PrairieStatic/*` shader under "Always Included Shaders", because they are found by name.
- `Material.SetColor` converts sRGB to linear in Unity unless the property is `[HDR]`; the stand-in has to do the same, and texture rows start at the bottom.
- The district spawns a `calder_sedan` with livery `loaner_white`, a second `harrow_1500` with `county_roads`, and the player's in `faded_red`.
- A prop, tree or wall panel that became a loose piece is known by its `Origin` and must disappear where it came from.
- The interface should draw `GameContext.TabletPicture`.
- `Glass` is expensive (1152 operations, 10 texture reads per pixel): reduce it in the performance pass.
- The probe and tower pictures must freeze when their power or link fails.
- Recordings behind sounds, scans behind surfaces: `docs/assets/sources`. A new asset without an entry fails `tools/dev/manifest.py`.

## Setting up a new machine (Ubuntu 24.04 or later)

```
apt-get install -y --no-install-recommends dotnet-sdk-8.0 dotnet-sdk-10.0 glslang-tools spirv-cross spirv-tools libegl1 libegl-mesa0 libgles2 libgl1-mesa-dri libgbm1 zstd pigz espeak-ng ffmpeg
dotnet workload install android                                   # only for the preview APK
python3 -m venv /opt/psvenv && /opt/psvenv/bin/pip install bpy==5.3.1 numpy scipy pillow opensimplex fonttools brotli soundfile imageio onnxruntime
```

Checks against the real Unity assemblies need them under `/opt/unity-ref`. `handoff/machine/unity_fetch.py` and `unity_extract.sh` take them from the public container image
`unityci/editor:ubuntu-6000.3.31f1-android-4.0.0` (8 GB). They are reference material for this machine only and are never committed.
Body data comes from npm `ara3d-data` 1.4.0, surfaces are fetched by `tools/assetpipe/materials/sources.py`, voices need PyPI `vrp-kokoro-model`, `vrp-kokoro-voices` and `kokoro-onnx`.
