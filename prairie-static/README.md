# Prairie Static

A storm-chasing simulator for Android, set in an invented stretch of the Great Plains. One seeded atmosphere drives the sky, the instruments, the wheat, the
truck and the buildings, and nothing on screen is decided in advance: a power cut can be walked back to the panel that cut the line, the connection that let
go of the panel, and the vortex that loaded it.

- **Product**: Unity 6.3 LTS project in [`unity/PrairieStatic`](unity/PrairieStatic), C# and URP, ARM64, aimed at a Galaxy S25.
- **Brief**: [`docs/PRODUCTION_SPEC.txt`](docs/PRODUCTION_SPEC.txt), permanent and verbatim.
- **Progress**: [`docs/CHECKLIST.md`](docs/CHECKLIST.md), one row per requirement, each with its state, files and a way to check it by playing.
- **How it is built**: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md). **How to build it**: [`docs/BUILDING.md`](docs/BUILDING.md).

First milestone: **The Bridge at Dusk**, a complete 8 to 12 minute chase in one compact district. It is under construction: the checklist says what works
today, and anything not marked *tested* there has not been seen working.

## Two ways to run it

1. **Unity**: open `unity/PrairieStatic` with editor 6000.3.31f1, let it import, press Play in `Scenes/BridgeAtDusk`.
2. **Preview runner**: `tools/runner` runs the same game code and shaders on a small stand-in engine, headless on Linux or as a clearly labelled preview APK. It is a
   development tool for machines without a Unity licence, not the shipping build.

The simulation has no engine dependency and is tested with plain .NET:

```
cd tools/tests && dotnet test
```
