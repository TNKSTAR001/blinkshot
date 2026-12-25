# Game layer: conventions and module briefs

Read [`PRESENTATION.md`](PRESENTATION.md) (art direction, shader rules, allowed engine API) and `Game/Core/*.cs` first. The core files are the contract between views in the way
`Simulation/Contract` is between systems: add to them if you must, never change meaning, and say so in your report.

## How a frame runs

`GameApp` owns the loop. Each `Update`: read input into `ControlState` → advance the simulation by real time (0 to a few fixed ticks, one `PlayerCommand` per tick) → `Lights.Begin` →
hand every new `SimEvent` to every view → `Frame` on each view in `Order` → `Lights.Upload` → interface. Then the camera renders, calling the registered `FramePasses`.

| Order | View | Folder | Sets |
|---|---|---|---|
| −12 | Vehicles | `Game/Actors` | vehicle models from interpolated state, headlamps, `GameContext.VehicleModels` |
| −10 | People | `Game/Actors` | player and residents, `GameContext.PeopleModels`, `GameContext.Stage` |
| 0 | CameraDirector | `Game/Actors` | the camera, `ViewState` results |
| 10 | EnvironmentFields | `Game/World` | wind, ground and damage textures, local weather |
| 20 | FrameLighting | `Game/Rendering/Frame` | sun light, clock, exposure, finish pass |
| 30 | Ground | `Game/World` | terrain, roads, water, land textures |
| 31 | Vegetation | `Game/World` | wheat, grass, trees |
| 40 | Structures | `Game/Structures` | buildings, bridge, elevator, pieces that came off them |
| 42 | LinesAndProps | `Game/Structures` | poles, wires, lamps, fences, props, other loose pieces |
| 50 | Weather effects | `Game/Effects` | rain, hail, splashes, spray, water on glass |
| 52 | Particles and fire | `Game/Effects` | dust, debris litter, sparks, arcs, smoke, flame, lightning channels and their light |
| 60 | StormRenderer | `Game/Rendering/Storm` | sky, clouds, precipitation, tornado, cloud shadow, environment light |
| 100 | AudioDirector | `Game/Audio` | everything heard |
| 110 | Interface | `Game/Ui` | everything read and touched, `GameContext.TabletPicture` |

`Game/App/GameViews.cs` holds the list the application really builds. Whoever adds or renames a view changes that list in the same step.

Rules:

- **Interpolate.** Draw at `FrameInfo.Time`. Bodies: `Conv.Between(PreviousBody, Body, Alpha)`. Weather and vortices: `GetCells(f.Time, …)`, `GetVortices(f.Time, …)`.
- **React to events, but survive without them.** Loading a save delivers no history, so every lasting visual (missing panel, dark house, burnt field, broken window) must be derivable from
  state. Events only trigger one-shots: a flash, a puff, a crack.
- **Copy, then draw.** Read the simulation only in `Build`, `OnEvent` and `Frame`. An `IFramePass` works from what its view copied during `Frame`: the simulation may already be running the next tick on
  another thread while the frame renders.
- **Never decide.** If a view needs a fact the simulation does not have, ask for it in the report; do not invent it.
- **Budget** at High on a Galaxy S25, 60 FPS: all views together 4 ms of main thread, no garbage per frame in steady state, under 350 draw calls and 1.2 M triangles in a typical driving view.
- **Same information at every quality level.** See `Quality`.
- One owner per shader global (`PsGlobals`). Linear colours only; use `SetVector`, not `SetGlobalColor`. A shader property declared `Color` is converted from sRGB by `Material.SetColor`; declare
  `[HDR]` when it is already linear.
- Everything a session creates hangs under `GameContext.Root` and is gone after `Teardown`. Two sessions in a row must look the same as one.

## Shared shader includes

| File | Owner | Gives |
|---|---|---|
| `Include/PsCore.hlsl` | runner core | engine matrices, macros, scene depth, main-light shadow map |
| `Include/PrairieAir.hlsl` | storm | `PsEnvUv(dir)`, `PsSky(dir)`, `PsEnvReflection(dir, smoothness)`, `PsIrradiance(normal)`, `PsCloudShadow(positionWS)`, `PsAirlight(color, positionWS)` (haze and rain between eye and surface, for transparent things) |
| `Include/PrairieLighting.hlsl` | frame | `PsSurface`, `PsShade`, `PsSun`, `PsLocalLights`, `PsFlashes`, `PsWet`, `PsDither` |
| `Include/PrairieWind.hlsl` | land | `PsWind(xz)`, `PsGround(xz)`, `PsDamage(xz)`, `PsSway` |

`Glass.shader` with `Include/SurfaceGlass.hlsl` (drops, cracks) serves every pane: windows, side glass, lamp lenses. Set `_Wetness`, `_Dust`, `_Fog` and up to four impacts `_Hit0.._Hit3` (place in metres on the pane,
reach of the cracks, seed) with a property block. The windscreen with running water and wipers belongs to Effects, which can use the same functions.

Opaque surfaces are lit without haze; the storm composite adds air, rain and cloud in front of them from depth. Transparent surfaces call `PsAirlight` themselves.

## Module briefs

### Storm and sky (`Game/Rendering/Storm`, `Shaders/Storm*`, `Shaders/Sky*`, `Include/PrairieAir.hlsl`, `Include/Storm*.hlsl`)

The picture the game is sold on. Driven only by `StormCellState`, `VortexState`, sun position and seeds.

*Sky.* Rayleigh, Mie (haze plus lofted dust) and ozone with transmittance, multiple-scattering and sky-view tables, small and cheap. Sun 5° to 3° up in the west-north-west: amber low, pale straw above, blue-grey
overhead where the anvil allows. Earth curvature matters at 60 km. The eastern sky under the anvil is steel blue. Sunlit rain opposite the sun shows a bow at 42° when the geometry allows, because it is physics, not
decoration.

*Cloud density.* One function `StormDensity(p, detail)` returning liquid, ice, rain, hail and dust, used by the view march, the shadow map and the panorama. Build it as shaped volumes with displaced edges, never as noise with
a threshold: updraft tower (leaning by `Tilt`, crisp cauliflower above, smooth striated barrel below, striations following `MesoPhase`), flared base with a dark, softly scalloped underside, anvil (crisp leading edge, long downstream shelf,
mammatus lobes underneath, overshooting dome), flanking line of younger towers, wall cloud (ragged, lower on the rain side, rotating at the actual meso rate), tail cloud, inflow bands with laminar layers, clear slot cutting a bright hook
round the back, scud rising into the base, shelf and roll cloud on the gust front. Shape noise is a tiled 3D texture (`Resources/Data/Noise`), sampled in coordinates that move with the local flow, two phases cross-faded, so detail is
carried round and up and never slides, stretches or visibly repeats.

*Precipitation.* A small texture of surface rain and hail around the cell, filled in slices from `SampleAtmosphere`, so the visible core is exactly the one that hits the truck. Curtains slope with fall speed and wind, streak vertically, have a hard edge
on the inflow side and holes that drift. Seen from inside, visibility follows rain rate.

*Tornado.* A height-indexed texture of centreline, core radius, condensation radius, opacity and twist per vortex, filled from `VortexNode`s; horizontal tubes use an arc-length version. Condensation is a displaced surface with real thickness: the core turns as a solid body at
`TwistPhase`, the outside shears past it at the profile's own rate, filaments climb. Strong vortices look laminar near the top and torn near the ground; low swirl smooth, high swirl broken into subvortices, each its own column with its own dust. The dust
cloud is a separate density with its own radius and height, bowl-shaped, streaked inward at the ground and outward aloft, coloured by soil and rubble. Gaps, dry vortices, rain wrap and rope-out fall out of the node data. The join to the wall cloud must be seamless. Reads right
from 15 km (a pencil line) to 200 m (a wall of moving detail).

*Light.* Sun through the same density (few steps plus analytic depth), dual-lobe phase, a multiple-scattering approximation, sky and ground ambient by height, amber bounce under the base, flashes lighting the cloud from inside at the flash's own position. Darkness under a supercell is
relative: keep detail in it.

*Frame.* Reduced-resolution march with per-frame jitter, temporal accumulation that follows camera and cloud motion and rejects ghosts round the fast-moving funnel, depth-aware upsampling with clean edges on poles and roofs, composite of sky, cloud, aerial perspective and rain over opaque
pixels. Works for a second camera without mixing histories.

*Proof.* A storm lab: fixed set of states, cameras and times rendered to a contact sheet; a rotation test that measures apparent angular speed against `MesoVmax`/`Vtan`; a silhouette test comparing quality levels (mask overlap above 0.97); an energy test (no NaN, no fireflies).

### Frame, lighting and surfaces (`Game/Rendering/Frame`, `Shaders/{Lit*,Skin,Hair,Emissive,Post*}`, `Include/PrairieLighting.hlsl`)

Physically based metallic-smoothness shading that behaves in low amber light: energy-compensated GGX, cloud shadow times cascaded shadow, irradiance from the panorama with occlusion and a cheap bent-normal style sky visibility, reflections from its mips with horizon fade, sixteen local lights, four flashes.
`PsWet` turns any surface wet: darker, more saturated, smoother, puddles filling the height map from below, rain ripples, drips on verticals, mud on what the vertex colours mark. Material shaders: `Lit`, `LitCutout`, `LitTwoSided`, `Skin` (pre-integrated or wrapped scattering, oil), `Hair` (two-lobe), `Emissive` (screens,
lamps, with a glow falloff). Exposure adapts like a camera operator, not an eye: slow, biased to protect the bright slot, different inside a cab, driven by photo settings in the viewfinder. Finish: bloom that only strong sources earn, a filmic curve with a long shoulder, restrained grade, lens water hook, anti-aliasing, sharpened
upscale from dynamic resolution, dither. `FlashIntensity`, `ReducedMotion` respected. Provides a look-development scene (spheres and panels in five lighting conditions).

### Land (`Game/World`, `Shaders/{Terrain,Road,Crop*,Grass,Tree*,Water}`, `Include/PrairieWind.hlsl`)

**EnvironmentFields**: near wind texture 128² at about 12 m round the camera, far 64² at about 100 m, refreshed in slices at 5 Hz or better and interpolated in time, sampled from `SampleAtmosphere` so a gust you see is the gust that hits you; ground state over the district; damage map uploads of dirty rectangles only; local weather. **Terrain**: chunked mesh from
`ITerrain` with levels of detail and no cracks, blended materials by `SurfaceType`, fields by crop with row direction, wheel ruts, ditches, macro colour so repetition never shows from the bridge; horizon beyond the district (low swells, tree lines, a far elevator). **Roads** as their own meshes: crown, chip seal, cracks, patches, tar, worn paint, gravel with windrows and washboard, clay
that darkens, ruts and shines, mud dragged onto blacktop, standing water. **Wheat** near geometry, mid cards, far canopy, one continuous height and colour; bends by wind vector with inertia and turbulence, flashes pale on the gust front, lodged flat and swirled where the map says, stripped to stalks, scoured to soil, burnt black. Grass, weeds, milo, stubble. **Trees** sway by species and size, lose leaves and limbs, lean, snap and
fall from `TreeState`. **Water**: river with flow, level from `RiverSurface`, silt, reflections, rain rings; flooded crossing. Fences and bales belong to structures and props.

### Structures and props (`Game/Structures`)

One mesh per component from `ComponentDef` (kind, material, style), good at 3 m: lapped siding, shingles, corrugated tin with laps and screws, window frames with glass, trusses, studs behind torn walls, insulation, plaster dust. Batch intact buildings per material; when `Version` changes, rebuild only what moved. `Offset`, `Status`, `Char`, `Wetness`, `Damage`
all visible. Interiors: rooms with plain furniture and a lamp behind the glass, enough for parallax. Lights in windows follow `Powered`. The Pratt truss bridge, elevator, water tower, diner, relay mast. Poles lean and snap, wires are catenaries through `WirePoint`, they swing, touch, arc. Props from the asset library by `PropDef.Model` with levels of detail. **DebrisBody** drawing: the same mesh the building lost, tumbling at the simulated pose; far or small bodies
instanced. Residents' houses should look lived in.

### Actors and cameras (`Game/Actors`)

Vehicles: `ModelInstance` driven by state: suspension, steering, wheel spin, doors, hood, wipers, lamps, needles, anemometer, damage swaps, missing parts, dirt and wetness, broken glass. People: clip player (blend, cross-fade, layers, root motion optional), foot planting on real ground, hands on the wheel, handle, probe and camera, look-at, lean into the wind from `WindLoad`, stagger, breathing, seated pose with
inertia. Third-person controller feel follows `PlayerState`. **CameraDirector**: cockpit (head with mass, looks into corners, settles), hood, chase (spring arm that never enters geometry, frames the storm when it can), first and third person, viewfinder (focal length, stabilisation, weight), probe and tower feeds (their own lens, noise and freeze), orbit for menus, review. Shake from real wind, road and impacts, scaled by `CameraShake`, off with
`ReducedMotion`. Changing view never jumps through a wall.

### Effects (`Game/Effects`, `Shaders/{Rain*,Particle*,Fire*,Bolt,GlassWater}`)

Rain as streak geometry in a camera-centred volume whose density, fall angle and speed come from the sample at the camera and ahead; hail that bounces; splashes on road, hood and water; spray from tyres and passing trucks; water, wipers, fog and cracks on the windshield; drops on camera lenses. Dust off gravel by wheel slip and speed, blowing dust sheets, straw, leaves and paper in gusts, plaster and insulation from failures, sparks, power arcs (blue-white flash,
falling metal), transformer flashes on the horizon, smoke and flame lit by the scene and tilted by the wind, embers. Lightning channels as thin bright geometry with glow, correct strokes, branches, and light through `SubmitFlash`. Pools with fixed budgets; overdraw is the enemy: big particles are few, soft and low resolution.

### Interface (`Game/Ui`)

`UiKit` first (type scale, colours, hairlines, ticks, buttons, sliders, sheets, press states, safe area, text scale), then pages. The look is in `PRESENTATION.md`: barograph and field notebook. In play: a strip along the top edge with time, heading, speed, gauges and the one line of guidance; steering and pedals low; one contextual action; small round-cornered-free buttons for view, radar, camera, radio, lights, wipers. Radar as a
collapsible tablet on the right third that also opens full. Everything within thumb reach, everything movable, left-handed mirror. Pages: title, outlook with sounding, hodograph and plain explanations, character and outfits with a live model, load, result, Chase Review (map, timeline, known and recorded, tap to explain, photos, probe trace), field journal, settings, licences. Captions with direction. Works at 2340×1080 and 1280×720, with a cutout, at text scale
1.6 and with a pad only.

### Sound (`Game/Audio`)

`AudioDirector : ISoundBus`. Listener is the camera's place, not its lens. Beds cross-fade on continuous state (wind speed and gust at the listener, shelter, cab openness, rain on the surface overhead, distance to and strength of each vortex with travel delay, engine rpm and load, tyre surface and speed). One-shots from events with sound travel time, air absorption, ground reflection. Radio voices through a small speaker with static from
nearby flashes and range. Ducking is gentle: weather dips a little under speech. Captions for warnings, sirens, breaking glass, close thunder, the roar. Never more than 48 voices.

### Application (`Game/App`)

`GameApp` is the only component in the scene; it creates everything else and implements `IGameFlow`.

- **Start**: settings, libraries, persistent views (interface, sound), then the title page over the living district: the default scenario is loaded once at start and runs quietly behind the title, so the first thing
  anyone sees is wind in the wheat and a storm on the horizon.
- **Session**: `GameSession` owns a `SimWorld`. The world is created on a worker thread, session views are built in time slices, the loading page shows honest progress. One `PlayerCommand` per tick from `ControlState`, or from the scripted driver.
  An option runs the ticks on a worker between the end of one `Update` and the start of the next; results are identical either way and a test proves it. Pause, focus loss, back gesture and calls release held controls and save.
- **Saves**: on phase changes, on pause and every 45 s of play; resume after the process is killed; retry with the same or a new seed without going back to the title; nothing is ever paid twice.
- **Input**: `InputRouter` maps pad, keyboard and tilt onto `ControlState`; touch controls are interface widgets that write to the same object. The device used last decides which hints are shown.
- **Demonstrations**: two houses, strike, vortex lab, all ordinary scenarios opened from one page.
- **Pictures**: the shutter renders the finished frame without interface into a texture, stores a JPEG and links it to the `PhotoRecord`.
- **Pace**: dynamic resolution holds the frame time, thermal state lowers it early, 30, 60 or 120 frames per second.
- **Developer overlay**: frame and tick times by system, wind and pressure at the camera, active bodies, dominant cause of the last failures, vortex readout. Off by default.
- **`LaunchOptions`** let a host open any state directly: scenario, seed, saved world, seconds to fast-forward, page, scripted driver and decision, view list, interface on or off, and a list of shots (simulation time, camera or pose, lens, name).
  Every automated picture and playthrough goes through these options, so what is tested is the game itself.
