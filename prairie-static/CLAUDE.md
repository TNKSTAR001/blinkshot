# Prairie Static: standing instructions

Everything under `prairie-static/` is one game: a premium Android storm-chasing simulator. The rest of the repository is an unrelated Next.js site;
do not change it for the game's sake and do not add TypeScript files here (its `tsconfig.json` would pick them up).

## The brief is permanent

[`docs/PRODUCTION_SPEC.txt`](docs/PRODUCTION_SPEC.txt) is the owner's production specification, verbatim. It never expires and is never trimmed to fit a session. Read it
before planning work. If another document here disagrees with it, the brief wins and the other document gets fixed.

- [`docs/checklist.json`](docs/checklist.json) holds every requirement. Update it in the same change as the feature
  (`python3 tools/dev/checklist.py set <ID> <status> <files…> --note "…"`), then run `python3 tools/dev/checklist.py`. Never delete a row.
- `tested` means someone ran it and saw it work. If you only wrote it, it is `implemented`. If part is missing, it is `partial` and the note says which part.
- Work in playable builds. Nothing that worked in the previous build may stop working. Run the whole test suite before handing anything over.
- Each milestone gets a report in `docs/MILESTONES/`: changed files, how to run, test results, remaining issues, next runnable task.

## Lines that are never crossed

- No in-app billing, ads, paid currency, boosts, passes, subscriptions, loot boxes, purchase reminders or timed paywalls. No store SDK in the project.
- Never choose an EF label, a tornado position or a damage result in advance. Causes produce outcomes; ratings come from surveying what is left.
- No stretched cone with a scrolling texture, camera-facing funnel or painted sky.
- All alerts are fictional and stay inside the game. Never create a real alert tone, attention signal or data burst. No system notification that looks like a warning.
- Invented geography, vehicles, agencies, badges and brands only.
- Every asset has a row in the manifest with creator, source, licence, permitted use and attribution. Never claim an external asset that is not in the project.
- Signing keys, passwords and licence files never enter the repository.
- Never present a mock menu, a placeholder or an unmeasured performance figure as finished. Say what ran in an editor, what ran in the preview runner and what was measured on
  a phone; they are different claims.

## Where to look

- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md): layers, simulation rules, code style, folder ownership, test commands. Read it before writing code.
- [`docs/design/`](docs/design): district, simulation, presentation, assets, sound.
- [`docs/BUILDING.md`](docs/BUILDING.md): Unity, preview APK, CI, signing.
- `unity/PrairieStatic` is the product. `tools/runner` is a stand-in for the engine that exists so the same C# and shaders can be seen and played without a Unity licence. Anything
  added to the game must work in both, and must stay inside the engine API list in `docs/design/PRESENTATION.md`.
