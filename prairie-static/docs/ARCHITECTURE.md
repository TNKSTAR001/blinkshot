# Prairie Static: architecture

The permanent production target is [`PRODUCTION_SPEC.txt`](PRODUCTION_SPEC.txt) (the owner's brief, verbatim). When this file and the
brief disagree, the brief wins and this file gets fixed.

## Three layers

| Layer | Where | Depends on | Runs |
|---|---|---|---|
| **Simulation** | `unity/PrairieStatic/Assets/PrairieStatic/Simulation` | nothing (plain C# 9, .NET Standard 2.1, `noEngineReferences`) | Unity, tests, the preview runner, a future co-op host |
| **Game** (views, camera, input, UI, audio) | `Assets/PrairieStatic/Game` | Simulation, UnityEngine, Input System, uGUI, TextMeshPro | Unity and the preview runner |
| **Render-pipeline glue** | `Assets/PrairieStatic/GameUrp` | Game, URP | Unity only |

`tools/runner` is **not** the product. It is a small stand-in for the engine (a clean-room implementation of the slice of the
UnityEngine API that Game uses, plus an OpenGL ES 3.2 renderer) so the same game code and the same shaders can run without a Unity
licence: headless for screenshots and automated playthroughs, and as a preview APK. The Unity project never references it.

## Simulation rules (the contract)

`Simulation/Contract/*.cs` is the interface between modules. Read it before writing anything. Do not change it without saying so in
your report; add rather than alter.

1. **One weather state.** Anything that reacts to air calls `ctx.Weather.SampleAtmosphere(position, heightAboveGround, time)`. Nobody
   invents wind, rain or pressure locally. Instruments add delay and error on top; they never feed back.
2. **Fixed clock.** 60 ticks per second. No simulation code reads frame time, wall-clock time, camera direction, graphics quality or
   screen size. Slower systems count ticks and start at a fixed phase offset. Views interpolate between the previous and current tick.
3. **Seeded and ordered.** Random numbers come only from `ctx.Rng("Module.purpose")` streams or `SimRandom.Value01(id, k)`. Never use
   `System.Random`, `DateTime`, `GetHashCode` ordering, `Dictionary` enumeration order, LINQ sorting on ties, threads that race, or
   static mutable state. Same seed + same commands = same result on the same platform, and within documented tolerances across
   platforms.
4. **No allocation per tick** in steady state. Pre-size buffers, pool, use structs. Logging and one-off events may allocate.
5. **Causes are recorded.** Every consequence goes into `ctx.Events` with `Subject`, `Source`, `Cause` and `CauseId` pointing at the
   event that led to it. A power cut must walk back to the roof panel, the connection that let go and the vortex that loaded it.
6. **State saves completely.** `Save` then `Load` then continue must equal an uninterrupted run. Values derived from the seed or
   definitions are rebuilt, not stored.
7. **Never scripted.** Scenarios describe starting conditions. They never list tornado positions, damage, or outcomes, and nothing
   steers toward the player.
8. Units are SI. +X east, +Y up, +Z north, left-handed like Unity. Compass headings: 0 north, 90 east. Angles in radians unless the
   name ends in `Deg`. `Vec3` is `UnityEngine.Vector3` with the same component order.

Tick order: Weather, Vortices, Ground, Crops, Vehicles, Player, Structures, Debris, Power, Lightning, Fire, Radar, Instruments, Photos,
Comms, Residents, Roads, Mission, Recorder. A system reading one that ticks later sees last tick's value; that is intended.

Budget: the whole simulation should average under 3 ms per tick on a desktop core during the tornado (S25 Mono AOT is roughly 1.5–2.5x
slower). `SampleWind` is the hot path: aim below 1 µs with two live vortices.

## Code style

C# 9 only (no file-scoped namespaces, global usings, record structs, collection expressions, raw strings, required members, `field`).
Everything must compile in Unity 6.3. Namespace `PrairieStatic.Sim` for the simulation (sub-namespaces are fine for internals),
`PrairieStatic.Game` for the game. One main type per file, named after it. Comments explain why, units, and where a constant comes
from; no filler, no banners. No TODOs left behind: put open work in your report so it reaches the checklist.

## Layout and ownership

```
prairie-static/
  docs/                      brief, checklist, architecture, design notes, milestone reports, asset manifest
  unity/PrairieStatic/       the Unity 6000.3 LTS project (the product)
    Assets/PrairieStatic/
      Simulation/Contract    shared types and interfaces
      Simulation/<Module>    Weather Vortices Vehicles Structures Debris Lightning Radar World Session
      Game, GameUrp, Editor  presentation, URP glue, editor scripts
      Shaders                .shader and .hlsl shared by Unity and the runner
      Resources              Models Textures Audio Fonts Data
      Tests/EditMode         NUnit tests (run by Unity Test Framework and by tools/tests)
  tools/tests                dotnet test project over the same sources
  tools/runner               engine stand-in, GLES renderer, headless and Android hosts, shader baker
  tools/assetpipe            Blender and Python scripts that make every generated asset
  tools/verify               compiles Game against the real Unity assemblies and shaders against real URP includes
  tools/dev                  .meta generator and small helpers
```

Work only inside your own module folder and its test folder unless your task says otherwise. Other people are editing the rest of the
tree at the same time. Never run `git checkout`, `git stash`, `git clean`, `git reset` or commit; the coordinator commits.

## Building and testing without Unity

```
cd prairie-static/tools/tests
dotnet test                                      # everything
dotnet test -p:Module=Weather -p:Work=/tmp/w     # contract + one module + its tests, with a private build folder
dotnet test -p:Module=Weather+Vortices -p:Work=/tmp/wv --filter "FullyQualifiedName~Sounding"
```

`Module` limits compilation to `Simulation/Contract`, `Simulation/<Module>` and `Tests/EditMode/<Module>` (plus the shared doubles), so
a half-written neighbour cannot break your build. Always pass your own `Work` folder. Tests are NUnit 3 (`[Test]`, `Assert.That`) and
must also run in Unity's Test Framework, so avoid anything newer than NUnit 3.5 features. Keep each test under a few seconds and a
module's suite under about a minute.
