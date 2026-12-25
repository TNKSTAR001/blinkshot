# Simulation module briefs

Read [`../ARCHITECTURE.md`](../ARCHITECTURE.md), [`DISTRICT.md`](DISTRICT.md), `Simulation/Contract/*.cs` and the parts of
[`../PRODUCTION_SPEC.txt`](../PRODUCTION_SPEC.txt) quoted for your module. Numbers here are starting points from published ranges; improve them
when you can justify it in a comment. The goal is believable cause and effect at 60 Hz on a phone, not a research model.

## Conventions between modules

- **EntityRef.** `StructureComponent(structureId, componentId)`, `StructureConnection(structureId, connectionId)`, `Pole(powerNodeId)`,
  `PowerSpan(spanId)`, `PowerNode(nodeId)`, `Feeder(feederId)`, `Tree(treeId)`, `Fence(fenceId, segment)`, `Prop(propId)`, `Vehicle(id, part)`,
  `Bridge(bridgeId)`, `Road(roadId)`, `Vortex(vortexId)`, `StormCell(cellId)`, `Lightning(flashId)`, `Debris(debrisId)`, `Player(0)`. Ids are the `Id`
  fields in `DistrictDef` or the runtime id; arrays in state lists are in definition order.
- **Wind damage** carries `Cause = Wind` and `Source = Vortex(id)` when `AtmosphereSample.DominantVortex` is set and contributes at least 60 % of the
  speed, otherwise `Source = StormCell(id)` (straight-line). `CauseId` = the touchdown event of that vortex when there is one.
- **Colliders.** The owner registers its shapes in `Init` (structures, poles, trees, anchored props, resting debris) and removes or moves them when they
  change. Vehicles, the player and flying debris are not registered: whoever needs them walks `ctx.Vehicles.All`, `ctx.Player.State`,
  `ctx.Debris.Bodies` and tests boxes itself.
- **Impacts.** The body that moves finds the hit and calls the owner once: `Structures.ApplyImpact`, `Vehicles.ApplyImpact`, `Power.HitSpan/DamagePole`,
  `Crops.DamageTree`. Kinetic energy in joules at the contact normal. Pass the event id that explains the mover's motion as `causeEvent`.
- **Ignition** always goes through `Fire.TryIgnite`. **Heat on members** always through `Structures.ApplyHeat`.
- **Roads** are closed only through `Roads.SetClosed` with a reason and a cause event.
- **Neighbours may be absent.** Handle a null or empty collaborator quietly; tests use stand-ins and early builds may lack a module.
- **Save** stores only what cannot be rebuilt from the scenario, district and seed.

Shared test doubles live in `Tests/EditMode/Doubles`: flat ground, uniform or scripted wind, simple collision, silent stand-ins for the rest.

---

## Weather (`Simulation/Weather`, class `WeatherSystem : IWeather`)  — brief sections 03, 09 (flash rates)

**Sounding.** Build the profile from `EnvironmentDef`: mixed layer (dry adiabatic, constant mixing ratio) up to the cap, a capping inversion,
steep mid-level lapse rate, tropopause. Lift surface and 100 hPa mixed-layer parcels with virtual temperature correction, moist adiabat by
stepping. Compute CAPE, CIN, LCL, LFC, EL, lifted index, lapse rate, precipitable water, Bunkers motion, SRH 0–1 and 0–3 km, bulk shear,
supercell and significant-tornado composites (published fixed-layer forms). Target for the hero day: T 28.5, Td 20.5, MLCAPE 2800–3800,
CIN 20–60, LCL 900–1100 m, SRH01 250–320, shear06 27–31 m/s.

**Cells.** Each `StormSeedDef` becomes a `StormCellState` advanced at 10 Hz (interpolated between steps). Phases follow internal quantities,
not a timeline: updraft strength (CAPE, entrainment, cold-pool undercutting), mesocyclone (tilting of streamwise vorticity by the updraft),
low-level vorticity (generated along the forward-flank boundary, tilted and stretched, cut off when RFD outflow is too cold), RFD surges,
occlusion and re-formation of a new low-level centre while the old one drifts rearward and left. `CyclePeak` biases when the first low-level
peak happens; seeded variation moves it. Rotation must sometimes tighten and then collapse (`RotationCollapsed`). Classic, low-precipitation
and high-precipitation modes change rain placement, wrap, base visibility and outflow temperature. Multiple cells may coexist; support simple
merging when updraft centres come within a radius. Tornadoes themselves belong to Vortices: read `ctx.Vortices.Live` (last tick) to drive
Tornadic/Occluding phases.

**Storm-scale wind** as an analytic field evaluated from the cell state, smooth everywhere:
- Environment: hodograph wind with log-law profile below 60 m using local `Terrain.Roughness`; surface wind on the warm side about 7–9 m/s from
  150–160°, plus gusts.
- Inflow: converges toward the updraft base, accelerating to 15–22 m/s near its edge, warm and moist, strongest ahead (east and south-east).
- Rear-flank downdraft: 20–32 m/s gusty outflow wrapping around the south and east side of the meso behind a curved gust front.
- Forward-flank outflow and core: cool, 10–18 m/s diverging, downburst pulses in the hail core.
- Updraft and downdraft vertical motion at height.
- Resolved gusts: band-limited noise advected by the local mean wind, stretched along it (length about 3x width), two or three octaves from
  about 40 to 300 m, amplitude 14–25 % of mean speed depending on air mass, with sharper onset than decay. These are the moving dark
  strips in the wheat, so they must travel downwind coherently, not shimmer in place.
Combine with vortices as `background * BackgroundWeight + Wind` from `ctx.Vortices.Accumulate`.

**Scalars.** Temperature and dew point by air mass (inflow, RFD −2…−6 K, core −7…−10 K) with smooth boundaries; pressure hydrostatic plus meso-low
(−3 to −6 hPa), cold-pool high and vortex deficit; density from the gas law. Rain: forward-flank core with fine streaks, hook curling around the
meso, sharp gradient on the inflow side, occasional gap that opens and closes for seconds (`HookStrength` variation), hail inside. Turbulence,
dust from dry ploughed ground in outflow above about 14 m/s, cloud water inside the storm, debris load from `ctx.Debris` and vortices. Keep a
coarse rainfall accumulation grid (about 250 m) for `RainTotal`.

**Archive.** Store cells so any past time can be queried within tolerance (2 Hz with smooth interpolation is enough). `SampleAtmosphere` at a
past time must use archived cells and `IVortices.GetVortices(time)`.

Tests: sounding indices in range and self-consistent (more low-level moisture lowers LCL and raises CAPE); sampling is pure (same args, same
result, any order); continuity in space and time (no jumps above a stated bound between adjacent samples); phases emerge and both outcomes
(genesis-ready, collapse) occur across seeds; save/load equality; speed.

---

## Vortices (`Simulation/Vortices`, class `VortexSystem : IVortices`)  — brief section 04, the signature feature

Three separate things per vortex: circulation, condensation, lofted material. Never derive one from another by a fixed ratio.

**Genesis.** Each tick look at every cell's `LowLevelVorticity`, `MesoVmax`, stretching and RFD buoyancy. When favourable a ground
circulation spins up under the low-level centre over 30–90 s, possibly before any funnel; otherwise a funnel can lower and lift with no
surface contact. Failure is common for marginal cells.

**Centreline.** 20–24 nodes from foot to cloud base, denser near the ground. Each node has inertia (second-order, critically damped or
slightly under) and follows its own target: the parent low-level centre at that height, plus the wind aloft relative to storm motion for the
upper part, plus spatially correlated Ornstein–Uhlenbeck wander (relaxation 8–40 s, amplitude tens of metres at the foot). Neighbours couple
through a tension term. The foot lags in friction, hesitates, surges (forward speed 5–25 m/s around the 13 m/s mean) and arcs around the
occluding circulation. Position and velocity stay continuous through every transition, including handover to a new circulation. Bound
acceleration; no frame jitter, waypoints, repeating loops, or reference to the player.

**Life cycle.** Continuous parameters (Vmax, core radius, swirl, lean, moisture, contact) driven by the parent's supply with their own
time constants and slow seeded variation. Shapes (rope, cone, stovepipe, elephant trunk, wedge, irregular) are outcomes of core radius
profile, lean and condensation, never separate modes. Rapid intensification, narrowing, rope-out (top drags away with the occlusion, core
shrinks, tube stretches and contorts), dissipation, and a new circulation forming while the old one fades. Peak wind, damage width, visible
width and forward speed vary independently: a wide weak wedge and a narrow violent one must both occur across seeds.

**Radial profile.** Smooth modified Rankine: near solid-body inside, peak at `CoreRadius`, decay `r^-α` with α 0.6–1.0, tapered to zero at
`OuterRadius`; continuous first derivative; zero at the axis. Radial inflow concentrated in the lowest 100–150 m, peaking near 20–40 m
height; updraft annulus near the core radius; central downdraft and wider core when swirl passes about 1. Lowest 10–20 m reduced by
friction using local roughness and exposure. Velocity is relative to the moving centre: add translation once, and use `BackgroundWeight` to
fade the background out in the core so nothing is counted twice. All values bounded at the axis.

**Pressure and condensation.** Deficit from cyclostrophic balance on the profile. Condensation radius at height z is where the deficit
reaches about `ρ g (z_base − z) × m`, with moisture factor m 0.3–0.6 depending on how humid the ingested air is (rain-cooled RFD air lowers
it, dry air raises it). A funnel aloft over a ground circulation, a visible gap, partial condensation and an invisible damaging vortex all
fall out of this. Opacity follows how far past saturation the core is, plus lofted soil. `CondensationGapOpened/Closed` events come from it.

**Debris and dust.** Loft soil where surface wind exceeds a threshold by surface type, crops, rubble from `ctx.Debris` near the core; cloud
grows, widens and settles with its own time constants; it can outlive or precede the funnel.

**Multiple vortices.** When swirl is high spawn 2–5 subvortices near 0.6–1.0 core radii at irregular angles, with different radii (0.1–0.28
of parent), strengths (add 0.25–0.6 of parent Vmax locally), lifetimes 5–30 s. They orbit at a fraction of local tangential speed, drift
radially, merge when close, vanish, sometimes only as dust. Never evenly spaced or in step. Peak local wind adds sensibly to the parent and is
capped.

**Satellites.** Separate circulation 500–1500 m from the main one with its own centreline, strength, condensation, debris, lifetime and
`VortexTrack`; it arcs around the main tornado, may approach or die alone.

**Horizontal tubes.** Polyline 80–500 m long, 4–20 m core, formed in strong shear near the surface or the RFD edge; ends and middle advect with the
flow at their own height, roll, stretch, curl around the outer circulation, break into translucent sections and evaporate. Wind acts only within
a few core radii of the tube itself, so an elevated tube leaves the ground alone.

**Elevated funnels** and **gustnadoes** use the same machinery with `SurfaceContact` 0 or no cloud connection.

`Accumulate` handles tilted and bent centrelines by nearest-point on the polyline with a cheap bounding test first. It must be right for
queries at archived times. `Tracks` record 2 Hz ground points for survey. `ScenarioOptions.TornadoProfile` biases conditions toward a named
phenomenon through the same code. Provide `VortexBookmarks`: a static list of reproducible cases (kind, seed, start point, time) for tests and
replay.

Tests: acceptance tests 2 and 3; profile properties; no double counting (integrated flow far away equals background; centre moves at
translation speed); foot acceleration bounded and spectrum free of high-frequency jitter; tracks differ across seeds and do not correlate with
player position; wedge/drill-bit independence; same result when the same ticks are taken in different batches; save/load equality; speed.

---

## Vehicles (`Simulation/Vehicles`, class `VehicleSystem : IVehicles`)  — brief section 07, 08 vehicles

Rigid body with full inertia tensor, 4 substeps per tick. Per wheel: suspension ray through `ctx.Collision.ProbeGround`, spring, asymmetric damper,
bump stop, anti-roll bars, steering geometry with Ackermann, caster feel through a compliant steering column, brake torque with bias and ABS under
assist, spin dynamics. Tyre: combined-slip brush/Pacejka-style curve with load sensitivity, relaxation length, friction and stiffness by
surface and wetness: dry asphalt 0.95, wet asphalt 0.70, gravel 0.60 with ploughing at high slip, wet gravel 0.52, dirt 0.62, clay dry 0.68 → wet 0.18
with sinkage and rolling resistance, grass 0.50 → 0.32 wet, standing water and hydroplaning from speed, tread and depth (Horne: onset about
6.35·√p kPa km/h, partial below). Low-speed stiction so the truck holds on a slope. Powertrain: torque curve, idle governor, torque converter,
6 gears with shift hysteresis and kick-down, reverse, park, manual, 2H/4H/4L, driveline losses, engine braking. Fuel use, coolant and oil
temperature, wear. Hull points and `OverlapBox` contacts for bodywork against ground, posts, walls and debris: crash impulses, scraping friction,
rollover, landing.

**Wind.** Sample air at 9+ points relative to the body every tick, evaluate each `AeroPanelDef` by local incidence with stagnation and suction
coefficients, ride-height dependent underbody pressure, shielding on the lee side; apply at panel centres. Traction loss, sliding, rocking,
tipping, rolling and lofting come from these forces and suspension contact only. An unladen 2350 kg pickup should start to slide broadside on wet
pavement around 45–50 m/s and tip somewhere near 55–70 m/s.

**Damage.** Per `VehiclePart` from contact energy, debris impacts and hail; lost doors, glass, panels change drag and cabin exposure; punctures
deflate over seconds and pull the steering; a holed radiator leads to overheating minutes later; bent wheels wobble; electrics kill lamps and
wipers. Itemised repair costs with the event that caused them. Wiper, fog, glass water and dirt states. Doors open with inertia and can be
caught by the wind. Recovery to a safe pose.

Vehicle definitions: `harrow_1500` (the player's used 4x4 half-ton: length 5.85, width 2.03, height 1.92, wheelbase 3.65, track 1.72, wheels at
(±0.86, 0.40, ±1.825), radius 0.40, mass 2350 kg, centre of mass 0.72 m up, 5.3 L V8 440 N m at 4100 / 295 hp at 5600, six-speed), a loaner
sedan `calder_sedan`, and the interceptor `bulwark_6` with lowering suspension, side skirts and four ground anchors as simulated parts (needed by
acceptance test 5): deployment checks speed, slope, surface, support and time, every failure has a reason string, a lifted skirt lets air under.

Tests: straight-line braking distances by surface against μ; 0–100 km/h 7–10 s; steady cornering limits; no drift or creep at rest for 60 s;
hydroplaning onset; washboard/kerb stability at 60 Hz ticks; crosswind sweep and acceptance test 5; energy never grows in a free tumble;
damaged-radiator overheating; save/load equality.

---

## Structures and survey (`Simulation/Structures`, class `StructureSystem : IStructures`)  — brief section 08 buildings, survey

Archetypes are generated by code from framing rules, 120–320 components each, so meshes and physics share one description: `farmhouse_1948`,
`ranch_2012`, `postframe_barn_1978`, `postframe_shed_1969`, `grain_elevator_1955` (concrete silos barely care; tin annex, catwalk, headhouse
windows, spouts and scale office do), `bridge_pratt_1936`, `relay_station`, `water_tower`, `diner`, `small_house` for the town edge. See
`DISTRICT.md` for construction. Component names should read well in a review ("West garage door", "Truss 7", "North roof deck, panel C4").

**Loads.** For structures near significant wind evaluate at 10 Hz (stagger by id; coarse 1–2 Hz elsewhere): sample wind at eave height and at a few
points across the building, q = ½ρV² relative to a still building, external pressure coefficient by zone and wind angle (windward +0.8,
side −0.7, leeward −0.5, roof field −0.9, edges −1.8, corners −2.8, overhang adds from below; scale for gust averaging), internal pressure from a
mass balance across leakage and openings per room (windward opening → up to +0.8q within a fraction of a second), shielding from upwind buildings
and trees. Net force on each component goes to its connections in proportion to stiffness and position.

**Resistance.** Connection capacities with lognormal variability from the structure seed, workmanship and condition. Typical medians: toe-nailed
rafter uplift 1.2–1.8 kN, hurricane clip 4.5–6 kN, 8d common sheathing nail panel 2.5–3.5 kPa, ring-shank 5+ kPa, anchor bolt 25 kN, cut nails
into old block 5–8 kN, garage door (non-rated) 1.0–1.4 kPa, window 2–4 kPa pressure or impact, tin roof screws 1.5–2.5 kPa, brick
chimney 45–55 m/s. Integrity falls with sustained and repeated loading near capacity. When a joint fails its load moves to neighbours the same
step or the next, so failures run along an eave or down a row of trusses. Components with no support left are released to `ctx.Debris` as bodies
(or collapse in place if heavy), leaving the rest standing. Interiors stay partially intact. Impacts, hail, heat and water are separate
inputs with their own cause.

Never one health bar, one destruction speed, or a pre-chosen collapse. With median strength, failure order and wind should land near published
degree-of-damage expectations for one- and two-family homes: shingle loss ~65 mph, windows ~96, roof deck and garage doors ~97, roof structure
~122, exterior walls ~132, most walls ~152, slab swept ~200 (3 s gust), and weaker for the toe-nailed farmhouse and tin buildings.

**Survey.** Evidence is read from what broke: indicator, degree, low/expected/high wind adjusted for construction, cause, which vortex, whether it
counts. Exclude damage whose dominant cause was fire, flood, hail, straight-line wind or vehicle. Rate from the strongest reliable evidence;
EFU when there is none. Measured probe wind is reported separately.

Registers colliders for walls, floors, posts and bridge deck, removes or moves them as parts go. `IsSheltered`, openable doors.

Tests: acceptance test 4 (two identical ranch houses, one with a weaker garage door or one missing anchor: failure sequences diverge and the event
chain explains why); calibration sweep of peak gust versus degree of damage; internal pressure response; load redistribution; survey exclusions;
nothing fails below 25 m/s; save/load equality; time per building.

---

## Debris, crops, trees and power (`Simulation/Debris`, classes `DebrisSystem : IDebris`, `CropSystem : ICrops`, `PowerSystem : IPower`)  — brief sections 08 environment, 09 grid

**Debris.** Up to about 220 active bodies that carry collision energy, spawned by structures, trees, fences, props. Flat-plate, rod and compact
aerodynamics with autorotation lift, drag and moment from relative wind, gravity, ground bounce, slide and settle. Swept checks against
structures, vehicles, player, poles and conductors: impact energy and sharpness go to the owner's `ApplyImpact`, `HitSpan`, etc. with the
`CauseId` chain. Budget by importance: heavy or near-hazard bodies first; the rest settle or convert to cosmetic. Resting bodies remain as hazards
on roads and appear in saves. `AirborneLoad` for radar and visibility.

**Crops and ground.** `GroundDamageMap` 2048² over `District.GroundMap`. Near strong wind, march the affected area at about 2–4 Hz in tiles: lodging grows
with (speed − crop threshold) and time, direction follows the wind that did it (so convergent and curved patterns appear under vortices),
stripping and scour above about 50 m/s, straight-line outflow makes broad gentle lodging. Subvortices leave their own streaks. Tyre tracks and fire
write to the same map. Trees: leaves, limbs, trunk or root failure from drag on the remaining crown against trunk and soil capacity (wetter soil
uproots sooner), fall direction downwind, hits on wires and buildings. Fences and bales too.

**Power.** Poles as cantilevers loaded by wind on pole, wires and attachments, plus broken-span imbalance and tree or debris hits; conductors swing with
wind, break from impact, tension or a fallen pole. A failing energised conductor arcs (flash, energy, possible ignition through
`ctx.Fire.TryIgnite`), faults its feeder, the recloser tries twice then locks out, everything downstream loses supply, backups start after seconds
where present and healthy, tower cameras freeze. Crews restore after `RequestRepair`.

Tests: panel trajectories plausible (tin sheet in 60 m/s travels tens to hundreds of metres, no energy blow-up); impact chain; swath patterns
for a moving vortex (width tracks damage radius, streaks for subvortices, none for an elevated tube); acceptance test 7 grid part; conductor hit → arc
→ trip → elevator dark → camera frozen with an unbroken cause chain; map save size and equality; speed.

---

## Lightning and fire (`Simulation/Lightning`, classes `LightningSystem : ILightning`, `FireSystem : IFire`)  — brief section 09

**Lightning.** Flashes drawn from each cell's rates with clustered timing. Origins inside charge regions; CG attachment prefers height (elevator, mast,
trees, poles) within the leader's reach; positive bolts from the anvil occasionally strike far from the core. Channel geometry is a
deterministic branching fractal from the seed: stepped leader tortuosity, 2–4 generations, branch angles 20–60°, tapering; intracloud and anvil crawlers
spread horizontally. Strokes 1–5 with flicker, continuing current. Thunder: delay from the nearest channel point, sharp crack when close, long roll when the
channel spans distance; inaudible past about 20 km.

**Ignition.** One function for strikes, arcs and embers: fuel type and load, fine-fuel moisture from rain, humidity and wetness, shelter, material, energy,
continuing current. Outcomes none, smoulder (minutes to transition), flame. The event records the numbers.

**Fire.** Sparse 4 m cells outdoors and structure components indoors. Heat release, fuel, moisture boil-off, oxygen by opening area, smoke, char. Spread
by contact, radiation and tilt with wind (head fire in dry grass at 6 m/s wind about 1–2 m/s, wheat stubble faster, green wheat slow), spotting by embers
advected by the real wind. Rain and hose water cool exposed fuel; sheltered attic keeps burning until the roof opens. Heat weakens members via
`Structures.ApplyHeat`. Rekindle from hot cells. Smoke density for visibility.

Tests: acceptance test 6 (same strike on dry grass, soaked grass, sheltered roof; wind shift changes smoke and spread direction); rain extinguishes grass
but not a closed attic; channel determinism and bounds; flash statistics against rates; thunder timing; save/load equality.

---

## Radar, instruments, photography (`Simulation/Radar`, classes `RadarSystem : IRadar`, `InstrumentSystem : IInstruments`, `PhotoSystem : IPhotos`)  — brief section 05

**Radar.** Sweeps in simulated time, a few rays per tick, sampling the atmosphere along the beam at beam height with several quadrature points across the
beam, at the time each ray is taken. Reflectivity from rain, hail and debris (Z–R 300R^1.4, hail contamination, debris), attenuation-free S band, range-dependent
sensitivity and noise floor; velocity as power-weighted projection on the beam with spread, Nyquist folding, noise; correlation coefficient about 0.98 in rain,
lower in hail, 0.3–0.8 in lofted debris. Beam overshoots the low levels with range, so weak tornadoes may never appear. Detection of rotation, debris
signature and hail core from the scan arrays only, with confidence and mistakes. Scans publish when complete. Scans must be cheap enough to
spread (budget 0.4 ms per tick): coarse far from storms, fine near them.

**Instruments.** Probe: 3 s and 1 s gust at 1.2 m height, response lag, noise, quantisation, pressure with dynamic error, thermistor lag; battery; link quality
from distance, terrain, rain and structures; log at 1 Hz (10 Hz near an event); tumbles if drag beats weight and friction (weight 22 kg, low cone
profile) and then its position and orientation change; sensors fail from debris. Placement checks with reasons. Pressure-fall and peak events. Roof
station corrects for vehicle motion imperfectly. Handheld. Tower cameras: feed freezes when power is lost.

**Photography.** Score from true geometry: subject visible (line of sight through terrain, buildings, rain, dust), size in frame, thirds and horizon placement, foreground
interest, backlight, exposure against metered scene, sharpness (shutter × subject and camera motion, focus and depth of field, tripod, gusts on a handheld
long lens), rarity (kind, multiple vortices, satellite, lightning in frame), scientific value (whole funnel and ground contact, known scale, paired with
probe data), novelty versus earlier photos. Titles in plain words. Dollar value.

Tests: beam height; couplet appears for a strong near-range vortex and not for a weak far one; debris signature needs lofted debris; probe error statistics;
last good reading survives signal loss; photo ordering (well-framed backlit cone beats a blurred wall of rain; ten near-identical shots earn little);
save/load equality; speed.

---

## World and player (`Simulation/World`, classes `Terrain`, `GroundSystem`, `CollisionWorld`, `RoadSystem`, `PlayerController`, content `Districts`)  — brief section 02, 13

**District content** exactly as `DISTRICT.md`, complete enough to look lived-in: fields, fences, culverts, mailboxes, signs, bales, windmill, stock tank, propane tanks, yard
lights, hay rings, machinery (as props), shelterbelt and draws with 250–450 trees, poles every 45–60 m with services to consumers.

**Terrain.** Deterministic height from low-frequency noise plus river valley and bluffs, road grading with crown, shoulders and ditches, flattened pads. Smooth normals.
Heights must agree everywhere: cache a grid if it helps speed, but queries are the truth. **Ground**: wetness, soil moisture by type, puddles in ruts and ditches,
river stage responding to rainfall upstream, low-water crossing depth. **Collision**: broadphase grid, box, cylinder and sphere tests, bridge deck and floors as
walkable, rays. **Roads**: graph, closures from flooding, debris, downed wires, mud and the crew; shortest path by time; county crew logic for the bridge with a clear
stated limit.

**Player.** Third-person or first-person body: capsule with step-up, slopes, wading, acceleration that feels weighted, sprint and fatigue, crouch and brace. Wind acts on
the body from the real sample: walking slows into 20 m/s, staggering near 30, knocked down 38–45 unless braced or sheltered, tumbling beyond. Non-graphic injury,
debris hits, recovery. Timed actions: enter and exit cab, take, carry, place, retrieve and stow the probe, raise the camera. Context prompt picks the nearest sensible
action. Speeds: walk 1.6, jog 3.4, sprint 5.6 m/s.

Tests: terrain continuity and road grade; every road drivable end to end (no spikes); collision queries against brute force; route finding around a closed bridge;
crossing floods then clears; knock-down thresholds; place-probe flow; save/load equality.

---

## Session (`Simulation/Session`, classes `SimWorld`, `MissionSystem`, `CommsSystem`, `ResidentSystem`, `RecorderSystem`, `Career`, `SaveStore`, `ScriptedDriver`)  — brief sections 01, 06, 10, 13

**SimWorld** builds the context, owns tick order and the fixed-step accumulator (`Advance(realSeconds) → alpha`, with a cap so a long stall does not spiral), pause, whole-world
save and load (`SaveNode` root with version, scenario, tick, every system), and migrations. Scenarios: `bridge_at_dusk`; `wind_lab` (two identical houses, one changed
connection, a repeatable pass) and `strike_lab` (same strike on dry, soaked and sheltered fuel) which use the ordinary systems; `quiet_evening` where nothing forms.
Systems are created through a small registry so tests can substitute stand-ins.

**Mission.** 8–12 minutes: briefing, drive, deploy, observe, decision, resolve, debrief. Objectives complete from real state only. The decision is never forced: staying, using the
probe camera and crossing the bridge are recognised by what the player does. Payout lines (photos, probe data by measured quality and proximity, reports by accuracy and lead
time, relay restored, retrieved equipment, less fuel, repairs, recovery) each point at an event. Failures still pay for what was achieved. Loaner and recovery mean no dead end.

**Comms.** Bulletins, dispatch and chaser net in original wording with believable radio brevity; previous warning keeps repeating until someone updates it; warnings are
issued from radar markers and reports with human delay; sirens with power; rate limits. Relay state decides whether reports get through.
**Residents** notice by radio, siren, sight or neighbour, hesitate, gather, shelter in the right room or cellar; outcomes from structure state, non-graphic.

**Recorder.** Commands, 4 Hz route, bookmarks, explanations in plain language from the cause chain ("The west garage door gave way at 98 mph → pressure inside jumped → …"), known
versus recorded separation. **Career and saves**: profiles, manual and auto saves, write-to-temp then swap with a backup, checksum, recover from truncation, versioned migration,
no duplicate payout for the same result id.

**ScriptedDriver**: a headless bot that produces `PlayerCommand`s to complete the chase (drive a route with a pure-pursuit controller, place the probe, photograph, choose each of the
three decisions). It is a test instrument and an attract mode, and it uses only information a player has.

Tests: acceptance tests 1, 7, 8 (headless parts); all three decisions finish in 8–12 minutes with sensible, different payouts; retry gives a fresh world; interrupted save recovers;
replaying recorded commands reproduces the event log exactly.
