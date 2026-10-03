# AGENTS.md

Repository instructions for Codex and other coding agents. These instructions apply throughout this repository.

## Read before working

- Read `MEMORIA.md` at the start of each session: it contains the user's standing preferences, approvals and project history. Read it explicitly; the `@MEMORIA.md` syntax in `CLAUDE.md` is not an automatic import for Codex.
- Read `CLAUDE.md` for the detailed architecture, rendering pipeline, debugging variables and previous experiments. This file adapts its guidance for Codex rather than duplicating that technical reference.
- Read `docs/DESIGN.md` when changing gameplay or planning features: it describes the survival game, progression, vehicles and planned co-op for up to eight players.
- Some historical descriptions disagree (notably the opening animation). Check the current implementation and the user's latest instructions before changing behavior; do not restore an old experiment just because it appears in the documentation.

## Working with the user and Git

- Always reply in Italian. Game UI strings and README are Italian; code, comments and agent instructions are English.
- Prefer simple, focused changes. Preserve approved visuals and other people's work.
- Before starting a task, inspect `git status`, run `git fetch` and, when the remote branch is ahead, `git pull --rebase`. Do not overwrite uncommitted work or unrelated commits.
- Commit at the end of each completed task without asking. Stage only the task's files. Use an Italian commit message matching the repository's style and include `Co-Authored-By: Codex <noreply@openai.com>`.
- Never push unless the user explicitly requests it for that occasion.
- When the user asks for a plan (for example, "come possiamo fare?"), give a plan before undertaking major changes or external actions. A direct implementation request authorizes the requested work.
- Report what changed, what was verified and any behavior that could not be tested. Do not claim rendering, animation or input works based only on a successful build.

## Project and commands

Alone is a procedural exploration game in C# / .NET 10 with Silk.NET 2.23 (windowing, input and OpenGL). Its visual direction is dreamlike and cosmic: violet, indigo and magenta, cyan accents, bioluminescence and dark silhouettes. Windows, Linux and macOS are targets.

```text
dotnet build
dotnet run -c Release
dotnet publish -c Release -r <win-x64|linux-x64|osx-arm64> --self-contained -p:PublishSingleFile=true
```

On Windows, if `dotnet` is not on PATH, use `C:\Program Files\dotnet\dotnet.exe` (PowerShell: `& 'C:\Program Files\dotnet\dotnet.exe' build`). There are currently no automated tests or linter. Documentation-only changes need content and diff checks; code changes need a build and verification appropriate to the affected behavior.

## Architecture and technical constraints

- `src/Game.cs` owns the window, input, inventory, world lifetime and render loop. `BuildWorld` recreates world-dependent resources; keep disposal and restart behavior correct.
- `src/World` contains procedural generation, biomes, day cycle, weather, player physics, inventory, blocks, creatures and saves. `src/Rendering` contains meshes, shaders, instanced vegetation, shadows, sky, water, HUD and post-processing.
- Keep OpenGL **3.3 core + forward-compatible**. Avoid platform-specific APIs in shared game code; macOS supports at most OpenGL 4.1.
- Distances are metres, Y is up, and `Player.Position` is the feet. Terrain uses 2 m tiles and 0.5 m height layers, with finer shoreline tiles. Building blocks are 1 m with bottoms aligned to 0.5 m steps.
- Preserve deterministic, thread-safe procedural generation. Build meshes on workers and upload GL resources on the main thread; preserve stale-result rejection and readiness checks.
- Keep C# and GLSL mirrors in sync, especially `GroundMaterials` and `TerrainShaders.Materials`, biome weights, grass thinning and shoreline rules.
- `System.Numerics` matrices use row vectors: combine as `view * projection`, upload untransposed and use `uViewProj * vec4(pos, 1)` in GLSL. Projection depth is [0, 1]; shadow bias accounts for GL's mapping to [0.5, 1].
- Outside `Alone.Rendering`, importing `Silk.NET.OpenGL` may require `using Shader = Alone.Rendering.Shader;`.
- Scene shaders output linear HDR; tone mapping belongs in the post-processing composite. Keep GLSL `pow` bases non-negative and retain NaN/inf handling in bloom and composite.
- Preserve render ordering and GL state restoration: shadow map, opaque scene, water snapshot, clouds, sky, water, transparent glass, motes and post-processing. Trees and grass precede terrain for early depth rejection; sky uses the far plane without depth writes. Consult `Game` for the exact current sequence.
- Texture units are shared across passes. Unit 0 is the shadow map; do not accidentally replace its binding. Consult existing allocations before adding textures (water snapshot 3/4, sea floor 6, indoor map 7, ground map 8, sky layers 9).
- Saves use the application-data `Alone/salvataggio.json` path and `ALONE_*` variables. Preserve saving options, inventory and world-state behavior. Old Mine saves do not require compatibility.

## Visual and gameplay decisions

- Keep one procedural world with gradual Deserto, Prateria, Colline, Isole and Innevato transitions.
- Preserve the approved glowing bells and lupins. The kraft origami rooster is the user's preferred model; current flocks are a kraft rooster with kraft hens. Other chicken styles remain available for debugging.
- Do not reintroduce removed floating islands, waterfalls, breaking waves, collectible objects or giant crystal clusters without a user request. Glass and crystal are veins in stone spires; underwater glowstone gives no collectible resource.
- Do not add placement previews, block highlighting or on-screen hints.
- Preserve the large cubic seed jar held low in the view, the restrained shoreline foam and colorless rain. Avoid fine noise that reads as a grid.
- Preserve the current title opening and its input lock until `IntroOver`; consult the implementation and updated architecture notes rather than obsolete opening proposals in memory.
- Every new visual effect must be measured. Water is especially performance-sensitive. Retain existing culling, instancing, LOD and shader optimizations unless measurements justify a change.

## Rendering verification

- Launch the game with a bounded runtime and isolated saves (`ALONE_SAVE=none`). Stop the process if it does not exit; do not leave the raw-mouse capture active.
- Prefer the game's framebuffer capture: `ALONE_SHOT=<file.png>` with `ALONE_SHOT_AT=16` saves a frame and quits. Use a longer delay if necessary to get past the opening. The Windows debug executable is `bin\Debug\net10.0\Alone.exe`.
- Set environment variables individually in the current shell (PowerShell uses `$env:ALONE_SAVE = 'none'`); restore any temporary environment changes after verification.
- Inspect captured images for rendering changes. A still image does not validate animation or player input; state those limits explicitly. If capture is unavailable, run for about ten seconds to catch shader startup errors and inspect logs.
- Measure with `ALONE_FPS_LOG=1 ALONE_NO_VSYNC=1`; compare identical views and conditions. `ALONE_SKIP=water` or other passes helps isolate costs. `ALONE_GPU_PROFILE=1` gives pass timings, but Apple GPU queries are unreliable: prioritize FPS comparisons there.
- Useful reproducible views:
  - Lake performance: `ALONE_POS=-673,-188 ALONE_HEIGHT=35 ALONE_PITCH=-0.3 ALONE_YAW=0`.
  - Shore: `ALONE_POS=-716,-258 ALONE_HEIGHT=4 ALONE_YAW=4.15 ALONE_PITCH=-0.45`.
  - Default prairie: no position override; `ALONE_HEIGHT=6 ALONE_PITCH=-0.45` shows the shore.
- `ALONE_HEIGHT` is measured from the terrain, so a start above a deep lake can still be underwater. Use `ALONE_TIME`, weather overrides and `ALONE_CHICKENS=1` / `ALONE_CHICKEN_STYLE` as appropriate; see `CLAUDE.md` for the full debugging reference.
- On macOS, the existing bounded capture command is:

```sh
ALONE_SAVE=none ALONE_SHOT=file.png ALONE_SHOT_AT=16 perl -e 'alarm 50; exec @ARGV' dotnet bin/Debug/net10.0/Alone.dll
```

Temporary shader diagnostic colors must be reverted before committing.
