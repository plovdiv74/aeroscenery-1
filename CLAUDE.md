# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

AeroScenery is a WinForms app (C#, .NET Framework 4.8, **x64 only**) that downloads Bing/Google aerial imagery and
elevation data for grid squares picked on a map. It writes Aerofly FS 4 terrain tiles directly: `map_LL_XXXX_YYYY.ttc`
(images) and `maph_LL_XXXX_YYYY.tth` (elevation). No Aerofly SDK or GeoConvert is involved. `README.md` is the
user-facing spec: actions, elevation sources, sea/coastline behaviour, and approaches that were tried and dropped.
Read it before changing behaviour, and keep it up to date when behaviour changes.

## Build / run

- Solution: `AeroScenery/AeroScenery.sln` (Visual Studio 2026 / v18). Configurations: Debug and Release, platform
  **x64** only. Any CPU doesn't work because native SQLite (`e_sqlite3.dll`) needs a fixed platform.
- Command line: `msbuild AeroScenery.sln -restore -p:Configuration=Release -p:Platform=x64` (run from `AeroScenery/`).
  NuGet packages are `PackageReference` items in `AeroScenery.csproj`, and binding redirects are generated.
- Output: `AeroScenery/bin/<Config>/AeroScenery.exe`. Global exception handlers are only installed in RELEASE builds
  (`Program.cs`).
- There is **no test project**. You verify a change by running the app and checking its output. TTC/TTH output is
  checked with the separate `afsd` tool (`D:\Repos\afsd`): `afsd <tile>.ttc` renders a north-up PNG, and `afsd -dds`
  writes a DDS file with its mips. In-sim checks are done by the user.
- Unreferenced code: `dotnet run --project tools/unused -- AeroScenery/AeroScenery.sln [Debug|Release]` (Roslyn
  SymbolFinder). Check its hits by hand: code under `#if RELEASE` only counts in a Release run, and public settable
  properties may be used by reflection (XmlSerializer, Dapper).
- Close or reload the project in Visual Studio before changing `AeroScenery.csproj` from outside: a stale project in
  VS writes its old file list back on its next save.

## Architecture

- `AeroSceneryManager` (singleton, started from `Program.Main`) owns the settings, the data repository and the
  orthophoto sources, and creates `MainForm`. `StartSceneryGenerationProcessAsync` is the pipeline. For each selected
  grid square it runs whichever actions are enabled in settings, in this order: download image tiles → write TTC
  (with an optional sea fade from the OSM coastline) → write TTH → install into the Aerofly user folder. Each step
  checks `mainForm.ActionsRunning` so the run can be cancelled.
- `AFS4/` has all the tile generation code, which is new and self-contained:
  - `AfsGrid`: the Aerofly level-16 grid ↔ lon/lat conversion and tile names. `WebMercator`: the Bing/Google pixel
    scheme.
  - `SourceTiles` (an LRU cache of the downloaded JPEGs) → `TtcRenderer` → `TtcWriter`. `TtcRenderer` renders the
    finest level at `zoom - 3` and builds coarser levels by 2×2 box filtering down the quadtree. `TtcWriter` builds
    the mip chain, encodes BC1 (`Bc1Encoder`), and compresses with zlib.
  - `Coastline`: OSM land polygons → a per-tile sea-fade mask. `ToneCurves`: an optional brightness curve that matches
    GeoConvert.
  - `ElevationSources` (`Documents\AeroScenery\ElevationSources.json`, URL templates and fallbacks) → `DemCells`
    (GeoTIFF via LibTiff.NET, `.hgt`) → `TthRenderer` → `TthWriter`.
- `AFS2/`: the legacy grid-square model (`AFS2GridSquare`, `AFS2Grid`). The map UI and the database still use it as
  the selection unit, and the AFS4 code converts from it.
- `OrthophotoSources/` work out which image tiles cover a square. `Download/DownloadManager` downloads them
  (multi-threaded, and caches "no tile" answers as `.notile` files).
- `FileManagement/SceneryInstaller` copies tiles into `scenery\images\<level-9 tile>\` and `scenery\elevation\`.
- Persistence: settings are XML at `Documents\AeroScenery\settings.xml` (`Data/SettingsService`; old registry
  settings are migrated once). Grid squares are stored in SQLite through Dapper (`Data/SqlLiteDataRepository`), with
  schema migrations in `Data/SchemaUpgrader`.

### Adding a setting

The properties on `Common/Settings.cs` are nullable. A new setting also needs a default in
`SettingsService.SetDefaultSettingsWhereNull`, a line in `LogSettings`, and load/save code in `UI/SettingsForm.cs`
(plus a Designer control). `TtcSeaTransparent` is a complete example to copy.

## Tile format facts

The TTC/TTH binary format, grid formulas, pixel-centre convention and the verified facts behind them are recorded in
`tasks/todo.md` and in the comments in `AFS4/TtcWriter.cs` / `TthWriter.cs`. They were worked out with `afsd` and
confirmed in the sim. Two points are easy to get wrong:
- Aerofly reads a TTC mip chain as BC1 only, so its transparency is all-or-nothing per pixel.
- Rows are stored south first.

Don't change these without checking the result with afsd.

## Workflow Orchestration
### 1. Plan Mode Default
- Enter plan mode for ANY non-trivial task (3+ steps or architectural decisions)
- If something goes sideways, STOP and re-plan immediately - don't keep pushing
- Use plan mode for verification steps, not just building
- Write detailed specs upfront to reduce ambiguity
### 2. Subagent Strategy
- Use subagents liberally to keep main context window clean
- Offload research, exploration, and parallel analysis to subagents
- For complex problems, throw more compute at it via subagents
- One task per subagent for focused execution
### 3. Self-Improvement Loop
- After ANY correction from the user: update 'tasks/lessons.md' with the pattern
- Write rules for yourself that prevent the same mistake
- Ruthlessly iterate on these lessons until mistake rate drops
- Review lessons at session start for relevant project
### 4. Verification Before Done
- Never mark a task complete without proving it works
- Diff behavior between main and your changes when relevant
- Ask yourself: "Would a staff engineer approve this?"
- Run tests, check logs, demonstrate correctness
### 5. Demand Elegance (Balanced)
- For non-trivial changes: pause and ask "is there a more elegant way?"
- If a fix feels hacky: "Knowing everything I know now, implement the elegant solution"
- Skip this for simple, obvious fixes - don't over-engineer
- Challenge your own work before presenting it
### 6. Autonomous Bug Fixing
- When given a bug report: just fix it. Don't ask for hand-holding
- Point at logs, errors, failing tests - then resolve them
- Zero context switching required from the user
- Go fix failing CI tests without being told how
## Task Management
1. **Plan First**: Write plan to 'tasks/todo.md' with checkable items
2. **Verify Plan**: Check in before starting implementation
3. **Track Progress**: Mark items complete as you go
4. **Explain Changes**: High-level summary at each step
5. **Document Results**: Add review section to 'tasks/todo.md'
6. **Capture Lessons**: Update 'tasks/lessons.md' after corrections
## Core Principles
- **Simplicity First**: Make every change as simple as possible. Impact minimal code.
- **No Laziness**: Find root causes. No temporary fixes. Senior developer standards.
- **Minimal Impact**: Changes should only touch what's necessary. Avoid introducing bugs.
