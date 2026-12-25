# Feature checklist

Generated from `checklist.json` by `tools/dev/checklist.py`; edit the json, not this file. Every requirement in
[`PRODUCTION_SPEC.txt`](PRODUCTION_SPEC.txt) has a row, and rows are never removed.

**281 items**: 0 tested, 0 implemented, 0 partial, 281 planned

- **tested**: built and checked here by an automated test or by looking at rendered output
- **implemented**: built, not yet checked end to end
- **partial**: some of it works; the note says what is missing
- **planned**: not started

Builds: **M1** The Bridge at Dusk; **A** Next build A: sky, tornado life cycle, rare vortices, replay; **B** Next build B: destruction, fire, grid, response, characters; **C** Next build C: region, vehicles, equipment, professions, economy; **D** Next build D: multiplayer, accessibility, optimisation, release

| Build | tested | implemented | partial | planned | total |
|---|---|---|---|---|---|
| M1 | 0 | 0 | 0 | 177 | 177 |
| A | 0 | 0 | 0 | 26 | 26 |
| B | 0 | 0 | 0 | 27 | 27 |
| C | 0 | 0 | 0 | 39 | 39 |
| D | 0 | 0 | 0 | 12 | 12 |


## The moment to build toward

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| MO-01 | Around 18:42 the player pulls off the blacktop near a grain elevator under an amber band beneath the cloud base | M1 | planned |  | Start The Bridge at Dusk, drive to the pull-off, look west-north-west |
| MO-02 | A low band of cloud feeds into a rotating lowering | M1 | planned |  | From the pull-off, watch the wall cloud for ten seconds |
| MO-03 | The field goes dark in strips as gusts bend the wheat | M1 | planned |  | Look across the wheat while the inflow strengthens |
| MO-04 | Dust starts turning under a gap in the funnel | M1 | planned |  | Watch the ground under the lowering before the funnel fills in |
| MO-05 | A probe left at a crossroads registers a pressure fall | M1 | planned |  | Place the probe, open its trace after the pass |
| MO-06 | The radio still carries the previous warning until someone updates it | M1 | planned |  | Listen before and after a report is relayed |
| MO-07 | For a few seconds the rain parts | M1 | planned |  | Watch the base of the tornado near 18:42 |
| MO-08 | Two small vortices sweep round the base and tear separate paths through the crop | M1 | planned |  | Watch the base, then walk or view the field afterwards |
| MO-09 | Player can stay for the shot, switch to the probe camera, or take the last open bridge to relay a report | M1 | planned |  | Play the default seed three times, one choice each |
| MO-10 | A roof panel cuts a power line, the elevator lights go out and the town camera freezes | M1 | planned |  | Watch the elevator yard lights and the camera feed |
| MO-11 | The crash is heard after the flash is seen | M1 | planned |  | Watch the power flash from the pull-off with sound on |
| MO-12 | On replay every consequence has a traceable cause | M1 | planned |  | Chase Review, tap the blackout, read the chain |
| MO-13 | Achieved by simulation and choice, with no forced camera cut | M1 | planned |  | No input is taken away at any point in the chase |

## Ownership and modes (brief section 01)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| OW-01 | One upfront purchase includes everything; no billing, ads, paid currency, boosts, passes, subscriptions, loot boxes, reminders or timers | M1 | planned |  | Search the project for store SDKs; open every menu |
| OW-02 | Career start kit: reliable used vehicle, roof weather station, camera, radio, two probes | M1 | planned |  | New profile, inspect the truck |
| OW-03 | Earn credits and reputation through observation, rescue, repairs, delivery and forecasting | C | planned |  |  |
| OW-04 | Every item has a gameplay path and the game shows how to earn it | C | planned |  |  |
| OW-05 | Loaner and emergency recovery so a wreck cannot end a save | M1 | planned |  | Wreck the truck, call for recovery, start another chase |
| OW-06 | Free Chase: whole garage and all tools available at once | C | planned |  |  |
| OW-07 | Free Chase: choose start town, season, hour, storm profile, seed and vehicle | C | planned |  |  |
| OW-08 | Instant action and quiet forecast days | B | planned |  |  |
| OW-09 | Share a scenario by seed | M1 | planned |  | Enter a seed on the outlook page and compare tracks |
| OW-10 | Optional infinite fuel, doubled earnings in custom careers, damage, traffic and collision toggles | C | planned |  |  |
| OW-11 | Assisted records kept separate from standard records | M1 | planned |  | Turn on an assist, finish, look at the record list |
| OW-12 | Field School teaches driving, radar, cloud identification, reporting, probes and surveys in short playable assignments | C | planned |  |  |
| OW-13 | Guided and expert interfaces | C | planned |  |  |
| OW-14 | All alerts are fictional and stay inside the game | M1 | planned |  | Listen to every bulletin; no system notifications are posted |
| OW-15 | Fully offline single player; a network outage never locks solo content | M1 | planned |  | Airplane mode, play a full chase |
| OW-16 | Public and private multiplayer | D | planned |  |  |

## Landscape and chase loop (brief section 02)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| LA-01 | Fictional Great Plains region with its own history and landmarks | C | planned |  |  |
| LA-02 | A river splits open wheat country in the west from wooded ridges in the east | M1 | planned |  | Drive the bridge and look both ways |
| LA-03 | Central rail town with a water tower visible from either bank | M1 | planned |  | Find the tower from the crossroads and from River Road |
| LA-04 | Farms, trailer parks, subdivisions, downtown, shops, emergency stations, hospital, shelters, airfield, industry, substations, reservoir, broadcast tower | C | planned |  |  |
| LA-05 | Distinct road grids, interstates, ramps, gravel switchbacks, low crossings and dead ends | C | planned |  |  |
| LA-06 | A fast paved road leads away from the view; a clay shortcut can become impassable | M1 | planned |  | Drive Dahl Lane before and after the rain |
| LA-07 | Choose a character and home base, study the outlook, load gear, choose a target | C | planned |  |  |
| LA-08 | Drive, deploy, observe, report, recover equipment, assist, review the day | M1 | planned |  | Complete one chase |
| LA-09 | A good living is possible without ever driving into a tornado | C | planned |  |  |
| LA-10 | Several storms at once, storm-free days, overnight events, multi-day outbreaks | C | planned |  |  |
| LA-11 | Solo players can advance quiet time to the next development | B | planned |  |  |
| LA-12 | Garages and homes to buy, sell, lock, visit and spawn at | C | planned |  |  |
| LA-13 | Accessible interiors, basements and working doors | B | planned |  |  |
| LA-14 | Safe alternative spawns when a town is threatened | C | planned |  |  |
| LA-15 | Outages, damaged homes and blocked roads persist until crews repair them | B | planned |  |  |
| LA-16 | Seasonal scenarios (winter ice, spring drylines, summer night storms), replayable all year | C | planned |  |  |

## One weather simulation (brief section 03)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| WX-01 | One authoritative seeded state with SampleAtmosphere(position, height, time) returning wind, pressure, temperature, moisture, precipitation, hail, turbulence | M1 | planned |  | Developer overlay: compare a probe, the truck station and the overlay value |
| WX-02 | The same query drives sky, instruments, smoke, fire, dust, crops, lines, water, debris, vehicles, characters and buildings | M1 | planned |  | Watch wheat, smoke and the truck respond to the same gust |
| WX-03 | Measurement delay and sensor error are separate from the true state | M1 | planned |  | Chase Review, switch between known and recorded on the probe trace |
| WX-04 | Forecast soundings and a readable thermodynamics panel | M1 | planned |  | Outlook page before the chase |
| WX-05 | Instability, inhibition, moisture, lift, shear, helicity, cloud base and boundaries shape probabilities | M1 | planned |  | Compare outlooks and outcomes across seeds |
| WX-06 | Show CAPE, CIN, dew point, LCL, hodograph, storm motion and composite risk with short explanations | M1 | planned |  | Outlook page, tap each figure |
| WX-07 | Promising setups can fail and modest ones can surprise | M1 | planned |  | Play several seeds |
| WX-08 | Low-precipitation, classic and high-precipitation supercells | A | planned |  |  |
| WX-09 | Splitting and merging cells | A | planned |  |  |
| WX-10 | Squall lines | C | planned |  |  |
| WX-11 | Gust fronts | M1 | planned |  | Stand south of the storm as the rear flank arrives |
| WX-12 | Downbursts | A | planned |  |  |
| WX-13 | Hail | M1 | planned |  | Drive into the core north of the base |
| WX-14 | Flash flooding | M1 | planned |  | Watch the Quarry Road crossing during the first minutes |
| WX-15 | Fog | C | planned |  |  |
| WX-16 | Lightning from active storm regions | M1 | planned |  | Watch the storm for a minute |
| WX-17 | Clearing skies | A | planned |  |  |
| WX-18 | Growing towers, anvils shearing downstream, overshooting tops | M1 | planned |  | Look at the storm from the bridge at the start |
| WX-19 | Inflow bands, flanking lines and scud | M1 | planned |  | Look south-east and south-west of the base |
| WX-20 | Rotating wall clouds, tail clouds and clear slots | M1 | planned |  | From the pull-off, five minutes in |
| WX-21 | Rear-flank downdrafts and wrapping rain curtains | M1 | planned |  | Watch the south side of the circulation |
| WX-22 | Features evolve with the parent storm | M1 | planned |  | Scrub the storm in Chase Review |
| WX-23 | Rotation sometimes tightens and collapses without a tornado | M1 | planned |  | Play the seeds listed in the milestone report |

## Tornado motion (brief section 04)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| TO-01 | Circulation, visible condensation and lofted debris evolve separately | M1 | planned |  | Vortex lab: condensation gap case |
| TO-02 | A funnel can hang above an undisturbed field | M1 | planned |  | Vortex lab: elevated funnel case |
| TO-03 | Ground circulation can kick up dust below a visible gap | M1 | planned |  | Default seed before full condensation |
| TO-04 | Condensation can vanish in dry air while damaging wind continues | M1 | planned |  | Vortex lab: dry case |
| TO-05 | A broad wedge can be weaker than a narrow drill bit | M1 | planned |  | Vortex lab: wedge and drill-bit cases |
| TO-06 | Curved centreline of independently evolving points from ground to cloud base | M1 | planned |  | Watch the funnel lean and bend |
| TO-07 | Low-level centre has inertia, drift and local deviation within the parent circulation | M1 | planned |  | Track in Chase Review |
| TO-08 | Upper section responds differently to winds aloft | M1 | planned |  | Rope-out phase |
| TO-09 | Lean, bend, acceleration, narrowing and turns vary continuously; the foot hesitates, surges and arcs | M1 | planned |  | Watch the foot for a minute |
| TO-10 | Position and velocity survive transitions; no jitter, snapping, loops or paths aimed at the player | M1 | planned |  | Automated track tests; watch at half speed in review |
| TO-11 | Modified Rankine-style profile with finite core, changing radius of maximum wind and smooth falloff | M1 | planned |  | Developer overlay wind profile |
| TO-12 | Tangential, radial, vertical, downdraft, environment, terrain exposure and turbulence combined | M1 | planned |  | Developer overlay |
| TO-13 | Translation asymmetry counted once, background flow not double counted | M1 | planned |  | Automated test |
| TO-14 | Peak wind, damage width, visible width and forward speed vary independently | M1 | planned |  | Seed survey in the milestone report |
| TO-15 | Forces bounded at the axis | M1 | planned |  | Automated test; let the eye pass over the truck |
| TO-16 | Wisps and bands advect round and along the flow, inner texture faster than outer curtains | M1 | planned |  | Watch the funnel close up |
| TO-17 | Changing translucency, shadow, backlight, debris loading and moisture; sun briefly shows inner structure | M1 | planned |  | Watch as the funnel crosses the bright slot |
| TO-18 | Rope, cone, stovepipe, elephant trunk, wedge and irregular shapes blend continuously | M1 | planned |  | Watch a full life cycle |
| TO-19 | Partial condensation, rain wrap, rapid intensification, rope-out, dissipation, new circulation while the old fades | A | planned |  |  |
| TO-20 | Reproducible seed, start point, time and replay bookmark for each phenomenon | A | planned |  |  |
| TO-21 | Multiple-vortex tornado: irregular short-lived suction vortices, local peaks, streaks and curved scars | M1 | planned |  | Default seed near 18:42; vortex lab |
| TO-22 | Satellite tornado with its own track, strength, condensation, debris, lifetime and survey record | A | planned |  |  |
| TO-23 | Horizontal funnels that roll, trail, stretch and evaporate and never scar the ground from aloft | A | planned |  |  |
| TO-24 | Cyclic and simultaneous tornadoes on one storm and on different storms | A | planned |  |  |
| TO-25 | Outbreak extremes rare in Career, easy to find in Free Chase | C | planned |  |  |

## Radar, forecasting and field equipment (brief section 05)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| RA-01 | Touch weather workstation with a collapsible driving view | M1 | planned |  | Open the radar while driving and while parked |
| RA-02 | Several fixed Doppler sites with different coverage, beam height, resolution and scan time | C | planned |  |  |
| RA-03 | Deployable mobile Doppler truck: stabilisers, dish, sectors, operator seat, stow before driving | C | planned |  |  |
| RA-04 | A well-placed mobile unit gives a real advantage in local detail | C | planned |  |  |
| RA-05 | Base reflectivity from simulated rain, hail and debris | M1 | planned |  | Compare the hook on radar with the rain you see |
| RA-06 | Base velocity from motion projected on the beam | M1 | planned |  | Radar, velocity product |
| RA-07 | Storm-relative velocity | M1 | planned |  | Radar, storm-relative product |
| RA-08 | Correlation coefficient | M1 | planned |  | Radar, correlation product after damage begins |
| RA-09 | Simulated satellite imagery | C | planned |  |  |
| RA-10 | Lightning density | A | planned |  |  |
| RA-11 | Surface observations | A | planned |  |  |
| RA-12 | Rainfall totals | A | planned |  |  |
| RA-13 | Debris signature needs lofted material and suitable sampling | M1 | planned |  | Correlation product before and after the first building hit |
| RA-14 | Couplets, hail estimates and rotation markers stay uncertain | M1 | planned |  | Read marker confidence |
| RA-15 | Loop playback, timestamps and scan age | M1 | planned |  | Press loop |
| RA-16 | Range rings, distance and bearing, value picker | M1 | planned |  | Tap the scope |
| RA-17 | Selectable tilt | M1 | planned |  | Change tilt |
| RA-18 | Colour tables and legends | M1 | planned |  | Radar legend; high-contrast palette in settings |
| RA-19 | Route planning | A | planned |  |  |
| RA-20 | Projected motion with uncertainty, past tornado tracks | M1 | planned |  | Tap a storm marker |
| RA-21 | Toggle roads, rivers, storm markers, shelters, reports, warnings, sites, probes, teammates, closures, survey points | M1 | planned |  | Layers sheet |
| RA-22 | GPS position updates independently of radar sweeps | M1 | planned |  | Drive with the radar open |
| RA-23 | Pinch zoom, two-finger pan, north-up and heading-up | M1 | planned |  | Radar gestures |
| EQ-01 | Roof-mounted mobile weather station | M1 | planned |  | Read the cab display and the roof vane |
| EQ-02 | Handheld anemometer | M1 | planned |  | Equip it on foot |
| EQ-03 | Low-profile ground pods | M1 | planned |  | Place the probe |
| EQ-04 | Instrument towers | C | planned |  |  |
| EQ-05 | Video probes | M1 | planned |  | Switch to the probe camera |
| EQ-06 | Fictional airborne research probe | C | planned |  |  |
| EQ-07 | Vehicle camera turrets | C | planned |  |  |
| EQ-08 | Remote tower cameras | M1 | planned |  | Switch to the elevator camera |
| EQ-09 | Battery-limited camera drone with break-up in storms | C | planned |  |  |
| EQ-10 | Gear takes real space in the vehicle | M1 | planned |  | Look in the bed rack |
| EQ-11 | Load, carry, place, arm, retrieve, repair and replace gear | A | planned |  |  |
| EQ-12 | Placement limits shown before committing | M1 | planned |  | Try to place the probe in the ditch |
| EQ-13 | Log wind direction, peak gust, pressure minimum, location and sample time | M1 | planned |  | Probe trace |
| EQ-14 | Battery, signal range, obstruction, data loss and sensor failure | M1 | planned |  | Drive out of range with the trace open |
| EQ-15 | Last good reading kept with its timestamp | M1 | planned |  | Same |
| EQ-16 | Camera housings take hail damage | B | planned |  |  |
| EQ-17 | Switch between live feeds and review saved observations | M1 | planned |  | Feeds sheet |
| PH-01 | Handheld photography with zoom, exposure, focus, aperture, stabilisation | M1 | planned |  | Raise the camera |
| PH-02 | Video, tripods, dashcams and a clean cinematic view | B | planned |  |  |
| PH-03 | Score composition, visibility, rarity, scientific value and distinct moments | M1 | planned |  | Read the score breakdown |
| PH-04 | Near-identical photos earn less each time | M1 | planned |  | Take ten of the same thing |
| PH-05 | Photography, data science and public service equally viable | A | planned |  |  |

## People and professions (brief section 06)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| PE-01 | Character screen with rotating full-body preview under daylight, storm light and headlamps | M1 | planned |  | Character page |
| PE-02 | At least eight authored adult characters at release | B | planned |  |  |
| PE-03 | Creator: face, skin tone, build, hair, facial hair, eyes, glasses, voice, name and full wardrobe | B | planned |  |  |
| PE-04 | Save multiple outfits and profiles | M1 | planned |  | Change outfit, restart, check |
| PE-05 | Appearance carries into mirrors, seats, equipment handling, multiplayer and replays | B | planned |  |  |
| PE-06 | Everyone has the same gameplay capabilities | M1 | planned |  | Compare the two characters |
| PE-07 | MakeHuman or MPFB meshes, Blender-fitted clothing, licensed motion clips | M1 | planned |  | Asset manifest |
| PE-08 | Unity Humanoid, Animation Rigging and AI Navigation | B | planned |  |  |
| PE-09 | Poly Haven materials where suitable | M1 | planned |  | Asset manifest |
| PE-10 | Licence terms verified, manifest maintained, import recipe for anything that cannot ship | M1 | planned |  | docs/ASSET_MANIFEST.md |
| PE-11 | Authored motions: entering cabs, reaching, unloading probes, bracing, shielding, hose, carrying someone | B | planned |  |  |
| PE-12 | Hands meet handles and feet meet uneven ground | A | planned |  |  |
| PE-13 | Layered posture, eye direction, breathing, wet fabric, mud, hair movement, fatigue | B | planned |  |  |
| PE-14 | Simplified distant characters on compatible rigs | B | planned |  |  |
| NP-01 | Residents with schedules, destinations, shelter knowledge and delayed reactions | B | planned |  |  |
| NP-02 | Other chasers with their own preferences and equipment | C | planned |  |  |
| NP-03 | Traffic yields, reroutes and respects closures | B | planned |  |  |
| NP-04 | Navigation updates when debris, fire or flooding closes a street | B | planned |  |  |
| NP-05 | Occupancy persists for streamed-out buildings; a rescued resident stays rescued | B | planned |  |  |
| RO-01 | Chaser, photographer, reporter, spotter, probe technician, radar operator, armoured crew roles | C | planned |  |  |
| RO-02 | Geotagged reports with time, hail size, wind, funnel shape, damage and confidence | M1 | planned |  | Send a report from the pull-off |
| RO-03 | Forecast office: warning desk, tower cameras, draw and revise areas, sirens, bulletins, lead time and false alarms, no alert spam | C | planned |  |  |
| RO-04 | Survey team: photograph and map indicators, record construction and causes, assessed and pending sites | B | planned |  |  |
| RO-05 | Firefighter and EMS: dispatch, locate, extinguish, assist, transport, record outcomes | B | planned |  |  |
| RO-06 | Non-graphic player injury, impact-driven ragdolls, teammate recovery, respawn | B | planned |  |  |
| RO-07 | Road and utility crews: tow, chainsaw, mark roads, restore power, reopen routes | B | planned |  |  |
| RO-08 | Freight, grain and logging contracts with trailers; diner order preparation | C | planned |  |  |
| RO-09 | AI covers unfilled roles | C | planned |  |  |

## Vehicles (brief section 07)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| VE-01 | Sedans, wagons, pickups, SUVs, scouts, probe carriers, broadcast vans, radar trucks, interceptor generations, semis, tow trucks, fire engines, ambulances | C | planned |  |  |
| VE-02 | Dealership, research warehouse and repair garages with test drives, loadouts and comparisons | C | planned |  |  |
| VE-03 | Detailed cabins: gauges, wheel, mirrors, seats, doors, tailgates, wipers, lights, signals, hazards, horn, radio, locks, passenger permissions | A | planned |  |  |
| VE-04 | Passengers operate equipment while the driver moves | D | planned |  |  |
| VE-05 | Cockpit, hood and chase cameras (turret later) | M1 | planned |  | Cycle the view while driving |
| VE-06 | Cracked glass, fogging, defrost, wipers, spray and hail affect visibility | M1 | planned |  | Drive into the rain without wipers |
| VE-07 | Suspension travel, steering geometry and weight transfer | M1 | planned |  | Brake hard on gravel; watch the nose |
| VE-08 | Fuel, engine wear, automatic and manual shifting | M1 | planned |  | Gauges during a long climb |
| VE-09 | Tyre slip, braking distance and hydroplaning | M1 | planned |  | Brake on dry then flooded blacktop |
| VE-10 | Dry and wet pavement, gravel, mud, ice and standing water feel different | A | planned |  |  |
| VE-11 | Assisted driving | M1 | planned |  | Toggle assists in settings |
| VE-12 | Customise paint, trim, wheels, tyres, ride height, shocks, cooling, racks, armour, glazing, sensors; show effects | C | planned |  |  |
| VE-13 | Interceptor: lowering suspension, skirts, window protection, anchors, checks and visible failure reasons | C | planned |  |  |
| VE-14 | A lifted skirt can admit air, unload a wheel and pivot the vehicle; nothing is invulnerable | C | planned |  |  |

## Destruction with physical causes (brief section 08)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| DE-01 | Load from air velocity relative to each exposed part, q = 1/2 rho V squared, area and directional coefficients | M1 | planned |  | Developer overlay on a house in wind |
| DE-02 | Forces applied at plausible points so torque follows | M1 | planned |  | Crosswind on the truck |
| DE-03 | Shielding, orientation, duration, connection strength, prior damage and impact energy accounted for | M1 | planned |  | Two-house demonstration |
| DE-04 | Separate models for wind, hail, water, fire and debris | M1 | planned |  | Cause shown per failure in review |
| DE-05 | Developer overlay showing the dominant cause of each failure | M1 | planned |  | Settings, developer overlay |
| DE-06 | Vehicles: traction loss, sliding, rocking, tipping, rolling, lofting, tumbling and landing emerge from forces | M1 | planned |  | Park the truck in the path |
| DE-07 | Local deformation, breakable glass, detachable panels, bent wheels and component damage | B | planned |  |  |
| DE-08 | Punctures pull the steering, a damaged radiator overheats later, a missing door changes drag and sound | A | planned |  |  |
| DE-09 | Repairs priced by actual component damage | M1 | planned |  | Result page repair lines |
| DE-10 | Buildings as linked components with materials and strengths by building and condition | M1 | planned |  | Tap a house in review |
| DE-11 | A garage door can fail first and change internal pressure and roof loads | M1 | planned |  | Two-house demonstration |
| DE-12 | Losing a truss redistributes load into its neighbours | M1 | planned |  | Two-house demonstration, failure order |
| DE-13 | Unsupported sections disconnect and gravity finishes; interiors partly survive | M1 | planned |  | Walk up to a damaged house |
| DE-14 | No single health bar, universal destruction speed or preselected collapse | M1 | planned |  | Compare two seeds |
| DE-15 | Stripped leaves, broken limbs, uprooted trees, bent poles, snapped conductors, downed fences, lodged crop, exposed soil | M1 | planned |  | Walk the track afterwards |
| DE-16 | Tornado debris comes from actual damaged surroundings | M1 | planned |  | Watch what is in the air before and after the shed |
| DE-17 | Cosmetic dust and leaves kept apart from bodies that carry collision energy | M1 | planned |  | Developer overlay: active bodies |
| DE-18 | A piece of roofing can break another window, and is gone from its source | M1 | planned |  | Review the chain on the second house |
| SU-01 | EF estimate from surveyed evidence, EF0 to EF5 and EFU | M1 | planned |  | Survey page after the chase |
| SU-02 | Measured probe wind shown separately | M1 | planned |  | Survey page |
| SU-03 | Damage by fire, flood, hail, straight-line wind or crash excluded | M1 | planned |  | Survey a tree hit by outflow only |
| SU-04 | No EF label is ever picked first | M1 | planned |  | Code review; automated test |

## Lightning, fire and the power grid (brief section 09)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| LI-01 | Branching cloud flashes and ground strikes from active storm regions | M1 | planned |  | Watch the anvil and the core |
| LI-02 | Lit clouds, strike point, reflections, thunder delay and interior occlusion match one event | M1 | planned |  | Count seconds from flash to thunder; shut the door |
| LI-03 | Close strikes crack; distant thunder rolls | M1 | planned |  | Same |
| FI-01 | Ignition judged from fuel, moisture, rain, shelter, material and strike energy: none, smoulder or flame | M1 | planned |  | Strike demonstration: dry grass, soaked grass, sheltered roof |
| FI-02 | Sparse grid outdoors, rooms and components indoors | M1 | planned |  | Same |
| FI-03 | Fuel, heat, moisture, oxygen, smoke and burn state tracked | M1 | planned |  | Developer overlay on a fire |
| FI-04 | Wind tilts flame and smoke, pushes embers and changes spread | M1 | planned |  | Watch a grass fire as the wind shifts |
| FI-05 | Rain cools exposed fuel while a sheltered attic keeps burning | M1 | planned |  | Strike demonstration |
| FI-06 | Heat weakens loaded members; a burnt-through roof lets rain in | B | planned |  |  |
| FI-07 | Fire crews contain, water, check hotspots and return after a rekindle | B | planned |  |  |
| FI-08 | Char, smoke staining, weakened structures, closures and restoration saved | B | planned |  |  |
| PO-01 | Generation, substations, feeders and buildings connected | M1 | planned |  | Trace the poles from the elevator to the bridge |
| PO-02 | A failing energised line can arc, flash, ignite and trip | M1 | planned |  | Default seed near 18:42 |
| PO-03 | Blackouts limited to affected areas | M1 | planned |  | East bank stays lit when Feeder 14 trips |
| PO-04 | Critical sites have backup power where appropriate | M1 | planned |  | Relay station generator |

## Co-op, records and replay (brief section 10)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| CO-01 | Server browser, invites, convoy membership, crew chat, pings, seat permissions, shared routes and observations, income splitting | D | planned |  |  |
| CO-02 | Four-player convoys first; larger sessions profiled before committing | D | planned |  |  |
| CO-03 | Mute, block, report, reconnect and host moderation | D | planned |  |  |
| CO-04 | Private hosts control scenario, time, pause, collisions, weather and closure; no farming from paused or edited sessions | D | planned |  |  |
| CO-05 | Host or server authority over hazards, vehicles, probes, damage, rescues and credit | D | planned |  |  |
| CO-06 | Time-stamped storm parameters, snapshots and destruction events; only cosmetic motion local | D | planned |  |  |
| CO-07 | Late join synchronises damage and hazards before control; no duplicate rewards | D | planned |  |  |
| CO-08 | Local host option; service costs documented before any hosted infrastructure | D | planned |  |  |
| CR-01 | Chase Review timeline synchronising route, radar, photos, probe traces, warnings, tracks, fire and damage | M1 | planned |  | Open Chase Review after a run and scrub |
| CR-02 | Toggle between what the player knew and what the simulation recorded | M1 | planned |  | Known / Recorded switch |
| CR-03 | Tap a damaged house to see the sequence of failures | M1 | planned |  | Tap the Reyes house |
| CR-04 | Save a highlight, replay the seed, retry a missed forecast | M1 | planned |  | Buttons on the review page |
| CR-05 | Snapshots for physics events that may differ across devices | A | planned |  |  |
| RE-01 | Field journal, seasonal achievements, mileage, peak gusts, deployments, forecast accuracy, rescues, photos, earnings | B | planned |  |  |
| RE-02 | Manual saves, autosave, profiles, versioned migrations, recovery from an interrupted save | M1 | planned |  | Kill the app mid-chase and resume |

## Presentation on a phone (brief section 11)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| PR-01 | Natural plains colour, grounded exposure, convincing haze, layered cloud shadows | M1 | planned |  | Look round from the bridge |
| PR-02 | Wind-driven sheets of rain | M1 | planned |  | Watch the core and hook |
| PR-03 | Wet asphalt and physically based surfaces | M1 | planned |  | Drive the blacktop after rain |
| PR-04 | Storms with depth and parallax from every angle | M1 | planned |  | Drive round the storm |
| PR-05 | Same silhouette at every detail level | M1 | planned |  | Switch quality while looking at the storm |
| PR-06 | Moving density layers and volumetric sampling | M1 | planned |  | Same |
| PR-07 | No stretched cone with a scrolling texture, camera-facing funnel or painted sky | M1 | planned |  | Walk round the tornado in the vortex lab |
| AU-01 | Spatial wind, cab pressure, radio, rain on different roofs, gravel, engine load, stressed metal, lumber, impacts | M1 | planned |  | Play with headphones |
| AU-02 | The roar evolves with distance, local flow and shelter | M1 | planned |  | Stand outside, then get in and close the door |
| AU-03 | Closing a door audibly changes the scene | M1 | planned |  | Same |
| AU-04 | Separate audio sliders, captions for critical sounds | M1 | planned |  | Settings, sound |
| AU-05 | Motion reduction, camera shake and flash intensity controls | M1 | planned |  | Settings, comfort |
| UI-01 | Two-thumb landscape controls; sky and horizon stay clear | M1 | planned |  | Drive with both thumbs |
| UI-02 | Steer, brake and look at the same time | M1 | planned |  | Three fingers |
| UI-03 | Contextual equipment panel, large targets, movable controls, left-handed layout | M1 | planned |  | Settings, controls |
| UI-04 | Optional tilt steering and controller support | M1 | planned |  | Settings; pair a pad |
| UI-05 | Scalable text, high-contrast radar palettes, non-colour warning cues, haptics, metric or US units | M1 | planned |  | Settings, accessibility |
| UI-06 | Every action reachable without a keyboard | M1 | planned |  | Whole chase by touch |
| UI-07 | Cutouts, ultrawide displays, backgrounding and resuming | M1 | planned |  | Switch apps mid-chase |

## Engine and performance (brief section 12)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| EN-01 | Unity 6 LTS, C#, URP, Input System, pinned compatible packages | M1 | planned |  | Packages/manifest.json; open the project |
| EN-02 | Native ARM64 Android with IL2CPP | M1 | planned |  | Unity build |
| EN-03 | Vulkan with an OpenGL ES 3 fallback and compatible shaders | M1 | planned |  | Unity build on each API |
| EN-04 | Installable development APK | M1 | planned |  | Install it |
| EN-05 | Release Android App Bundle when signing is available | D | planned |  |  |
| EN-06 | Signing credentials stay outside the project | M1 | planned |  | Search the repository |
| EN-07 | 60 FPS on Galaxy S25 class, 30 FPS on midrange, measured on hardware | A | planned |  |  |
| EN-08 | Report phone, settings, peak memory, frame percentiles, battery and thermals over a 20-minute chase | D | planned |  |  |
| EN-09 | Fixed simulation clock, interpolated rendering, separate update rates | M1 | planned |  | Automated test at 30, 60 and 144 Hz |
| EN-10 | Streamed world cells with compact state; distant tornado visible beyond streaming | C | planned |  |  |
| EN-11 | Instancing, occlusion, levels of detail, compressed atlases, pooling, low-resolution clouds, temporal filtering, dynamic resolution | A | planned |  |  |
| EN-12 | Transparent layers budgeted; no rain overdraw problem | A | planned |  |  |
| EN-13 | Active rigid bodies capped, coarse damage far away, critical debris preserved | M1 | planned |  | Developer overlay |
| EN-14 | Quality settings never change tracks, detection, visibility through rain, damage or payouts | M1 | planned |  | Automated test; compare two quality levels |
| EN-15 | Stress scene: hail, large vortex, traffic, fire, debris and an active radar | A | planned |  |  |

## Acceptance tests (brief section 14)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| AC-1 | Seeded storm agrees at different frame rates; camera direction has no effect | M1 | planned |  | Automated |
| AC-2 | Subvortices scar inside a swath, a satellite leaves its own track, a horizontal tube leaves none | A | planned |  | Vortex lab |
| AC-3 | Ground circulation through a condensation gap stays coherent; an elevated funnel leaves the surface alone | A | planned |  | Vortex lab |
| AC-4 | Identical houses, one changed connection: failure sequences diverge and review explains why | M1 | planned |  | Two-house demonstration |
| AC-5 | Crosswind on pickup, deployed interceptor and interceptor with a failed anchor | C | planned |  |  |
| AC-6 | Same strike on dry grass, soaked grass and a sheltered roof; wind shift changes smoke, embers and routes | M1 | planned |  | Strike demonstration |
| AC-7 | Damage a feeder, close a bridge, save and reload: lights, rerouting, alternate route, restoration; no duplicate payout | B | planned |  |  |
| AC-8 | Airplane mode: create, drive, deploy, photograph, save, close, reopen, finish; no store prompt | M1 | planned |  | On the phone |

## Delivery (brief section 13)

| | Requirement | Build | Status | Where | Check by playing |
|---|---|---|---|---|---|
| DL-01 | Compact district: road loop, bridge, elevator, two different houses, barn, working pickup | M1 | planned |  | Drive the loop |
| DL-02 | Two characters, outfit change, walking, enter and exit, touch driving, radar site, probe, camera, evolving supercell | M1 | planned |  | Play the first chase |
| DL-03 | Complete 8 to 12 minute chase with a decision, recorded data, payout, saved result and retry | M1 | planned |  | Play the first chase |
| DL-04 | Repeatable wind-damage demonstration using ordinary systems | M1 | planned |  | Demonstrations page: two houses |
| DL-05 | A strike that can start a fire, using ordinary systems | M1 | planned |  | Demonstrations page: strike |
| DL-06 | Milestone report: changed files, run instructions, test results, remaining issues, next task | M1 | planned |  | docs/MILESTONES |
| DL-07 | This checklist, with implementing files and playable checks | M1 | planned |  | tools/dev/checklist.py |
