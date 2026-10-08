# Running, checking and measuring

## Checks

- `dotnet run --project tests/Alone.Checks` runs the headless checks (no window, no GPU, ~6 s): the same seed gives the same terrain and trees, biome shares, the meadow palette's proportions, the sun's hours, inventory stacks, `Vitals`, falls (`Player.Impact`), the `Menu`, the save's round trip, fruit, and `Interaction` driven by hand (shaking fruit down, eating, placing and breaking a block, tearing up and sowing grass). `-- word` runs only the checks whose name contains it. Exit code 1 if any fails. Add a check there for every rule that needs no GPU; it is a plain console program (`tests/Alone.Checks/Program.cs`), no test framework. The game's project leaves `tests/**` out (`Compile Remove` in Alone.csproj).
- `ALONE_CHECK=groundmap` (in the game, needs the GPU): reads the ground map back and compares 21316 texels with its C# mirror (`GroundMap.CompareWithMirror`: `GroundMaterials.GrassColor`, desert minus snow), prints the largest difference and quits, exit code 1 over 0.025 (0.005 on the M1). Run it after touching `Materials` in `TerrainShaders` or `GroundMaterials`.
- There is no linter.

## Looking at the game

Always launch with a time limit (see MEMORIA.md). `ALONE_SHOT=file.png` (with `ALONE_SHOT_AT`, default 15 s) saves the finished frame as a PNG from the game's own framebuffer and quits (`Screenshot`; works where the screen cannot be captured, e.g. a locked Mac: the game starts windowed). Its clock runs in the menu too (`_shotClock`), so `ALONE_MENU=1` can be shot. Screenshots taken before the opening is over (~8 s) come out dark. For animation, `ALONE_SHOT_FRAMES=96 ALONE_SHOT_STEP=0.083333` extends it into numbered captures, then quits: counts are bounded (1–300), only one PNG writer is active, and the actual sample times are logged with `ALONE_FPS_LOG=1` (compression can limit the capture rate, so replay using the logged timestamps). Ctrl+S (or Cmd+S) in the game saves what is on screen, interface included, to the Pictures folder under Alone (`Screenshot.Capture` on the GL thread, `Screenshot.Write` on the thread pool). On Windows: launch `bin\Debug\net10.0\Alone.exe`, screenshot its window and kill the process (the game captures the mouse in raw mode while focused); the SDK lives at `C:\Program Files\dotnet\dotnet.exe` if `dotnet` is not on PATH. A window can be captured on macOS with `screencapture -l<window id>` (id from `CGWindowListCopyWindowInfo`). Shader compile errors throw at startup, so ~10 s of running catches them.

## Debug environment variables

| Variable | Effect |
|---|---|
| `ALONE_FPS_LOG=1` | prints the GPU name, the world's loading time, and every half second the HUD line: FPS, grass blades drawn, chickens, health, trees per level |
| `ALONE_NO_VSYNC=1` | uncaps the frame rate (use it when measuring) |
| `ALONE_SKIP=sky,grass,...` | skips passes: shadow, terrain, grass, trees, sky, water, post, ripples |
| `ALONE_GPU_PROFILE=1` | GPU time of each pass (`GpuProfiler`; on Apple GPUs it overstates: compare FPS with passes skipped instead) |
| `ALONE_SAVE=path\|none` | picks the save file (always `none` or a scratch file when testing) |
| `ALONE_POS=600,840` | spawns exactly there (in water the player floats up); also where the player wakes after dying |
| `ALONE_HEIGHT=70` | starts flying that many metres above the ground (it counts from the ground: over a deep lake that is under water) |
| `ALONE_YAW=3.14`, `ALONE_PITCH=0.3` | the view's heading and pitch (radians) |
| `ALONE_TIME=0.9` | time of day (0 midnight, 0.5 noon) |
| `ALONE_RAIN=1`, `ALONE_STORM=1`, `ALONE_SNOW=1`, `ALONE_BLIZZARD=1` | start in that weather (snow already lying) |
| `ALONE_GIVE=1` | 99 of every material (fruit too) |
| `ALONE_SLOT=seeds` | starts with that material in hand (wood, stone, crystal, seeds, glass, reedseeds, fruit) |
| `ALONE_HEALTH=60` | starts at that health for checking the percentage or damage; 0 revives at half health |
| `ALONE_BREAK=10` | acts as if the left button were held from 10 s on (to film breaking, shaking fruit) |
| `ALONE_EAT=10` | one click of the right button at 10 s (to film eating the fruit in hand: with `ALONE_SLOT=fruit ALONE_HEALTH=50`) |
| `ALONE_DEMO=1` | builds a small block house with glass windows ahead of the classic spawn (-517, 128), with slabs and stairs: a doorstep, a canopy, eaves and a hipped roof (seen well from `ALONE_POS=-524,122 ALONE_HEIGHT=3 ALONE_YAW=0.6 ALONE_PITCH=-0.1`, or from above with `ALONE_POS=-505,138 ALONE_HEIGHT=7 ALONE_YAW=3.9 ALONE_PITCH=-0.5`) |
| `ALONE_RUIN=1` | starts outside the ruins' gate, looking through it, and prints where the temple is and where each walk through the buildings starts and ends (seed 1337: temple at -793, -533, gate at z = -426 looking toward +z; all of it from above `ALONE_POS=-733,-391 ALONE_HEIGHT=30 ALONE_YAW=-2.158 ALONE_PITCH=-0.25`; the keep `ALONE_POS=-763,-475 ALONE_HEIGHT=1 ALONE_YAW=0 ALONE_PITCH=0.3`, from its roof `ALONE_POS=-741,-473 ALONE_HEIGHT=21 ALONE_YAW=-2.285`; the archive `ALONE_POS=-821,-481 ALONE_HEIGHT=1 ALONE_YAW=3.1416`, inside it `ALONE_POS=-841,-481 ALONE_YAW=3.1416 ALONE_PITCH=0.2` with no height; the foot of the temple's stair `ALONE_POS=-801,-502 ALONE_HEIGHT=1.2 ALONE_YAW=-0.56 ALONE_PITCH=-0.35`; at night add `ALONE_TIME=0.93`) |
| `ALONE_SHAPE=stair` | starts placing blocks in that shape (cube, slab, stair, corbel, post, pane, beam, wedge, wedgecorner); with `ALONE_GIVE=1 ALONE_SLOT=wood ALONE_EAT=9.5 ALONE_PITCH=-0.5` one is placed on the ground ahead before the shot |
| `ALONE_MENU=1` | starts with the menu open (the game paused) |
| `ALONE_WALKERS=1` | the walkers of the night back in the game (they are off without it), with three of them 6–7 m ahead of the player, whatever the hour (by day they sink away at once; with `ALONE_TIME=0.92 ALONE_SHOT_AT=10.6` they are caught on their way) |
| `ALONE_CHICKENS=1` | a flock 5 m ahead of the player; `ALONE_CHICKEN_STYLE=blocks\|origami\|rooster\|krafthen` shows only one kind |
| `ALONE_WAKE_TEST=1` | something swims round a circle ahead of the player, to watch the wake |
| `ALONE_SCROLL_LOG=1` | prints every scroll event (what a wheel or trackpad sends) |
| `ALONE_FULLSCREEN=1` | starts full screen at the monitor's own resolution (F11 or Alt+Enter toggles, F10 next monitor) |
| `ALONE_CHECK=groundmap` | see Checks |

`GpuPreference` (src/GpuPreference.cs) sets the Windows per-app "High performance" GPU preference at startup and, the first time, restarts the game once so the discrete GPU is used.

## Test views and reference numbers

Views used often are listed in MEMORIA.md (lake filling the screen, near shore, start). For fruit: `ALONE_POS=-657.2,-441.4 ALONE_YAW=3.1416 ALONE_PITCH=0.3` looks up at a pink tree bearing two fruits (seed 1337); the nearest fruit to the default start is about 145 m away.

On a MacBook Air M1 (Retina, 2560×1440 rendered) the game runs at ~62–67 FPS uncapped in the open and ~55–57 in the thickest woods (tree pixels use the full lighting): the cloud ray march (~2.7 ms at half resolution), terrain and grass shading, point lights (~1.6 ms at night) and post (~2.5 ms) are the main costs; moving grass lighting to the vertex shader was tried and was much slower (millions of blade vertices). Water costs ~5 ms over a lake (see water.md). On the Windows laptop (RTX 2060 rendering, Intel UHD showing at 59 Hz) vsync stalls a frame for ~55 ms every 10–40 s inside the driver. Past measurements are in verification.md.
