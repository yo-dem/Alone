# Running, checking and measuring

## Checks

- `radure` checks deterministic trail destinations, empty architecture, no invisible platforms.
  `spada` checks charge saturation/proportionality, release, short taps,
  horizontal taps and overhead full charges, resets and exactly one impact per stroke at 144/60/20/10 Hz.
  `ritmo spada` checks hit-confirmed acceleration, expiry/misses and reset cancellation. Native
  stroke logs include the rate and copied renderer duration.
  `scintille` bursts sparks at the start and checks they fly up, never under ground, and die within
  2 s. `combattimento` also counts turn handovers (at least one in 15 s of clicks). `scheletri`
  checks packs of 1–4 rising 24–64 m from the player unaware, wandering near where they rose, and
  noticing only near and in front (not behind, not at 12 m) or when struck; none by a light, by day
  only in the shade (staying there); gone past 64 m at once and, alone past 32 m, by chance after 30 s;
  none rises or goes in front of the view; by day one stands at the shade's edge without fleeing; and
  one walks round a thick trunk from 8 sides.
  `clic rapido` checks that a click past 80% of a stroke restarts it in the same update, an earlier
  one is kept for 80%, and clicking on and on gives a steady, assorted flow at 144/60/20/10 Hz;
  the bar shows only after half a second held, and a shorter hold is a light blow; a press during a stroke, early or late, and held, charges to the overhead cut.
  `colpi assortiti` checks that the light cuts are all four at random, never twice running, quick in a row and plain after a pause;
  `parata` checks that a blow struck throws the body back about 1 m (`Player.Shove`) and a parried
  one 0.45 m, that blows in front do no harm on guard, that one goes round behind after 1.5 s
  and strikes from there, and stops when the guard is lowered.
  `arco` checks drawing, loosing, the wait to nock, an arrow at either speed reaching a skeleton 20 m
  off where it was aimed, a guard halving it, and one stuck in the ground and then gone.
  `scheletri: parano` checks that their guard halves a blow from in front, holds against a light one,
  breaks under a heavy one and does nothing from behind, that a dodge moves it and cannot be struck,
  and that some attacks come from the side or back. `scheletri in difficolta'` checks that an unhurt skeleton mends slowly, that one
  thrown back under 40% health hides more than 9 m off and comes back mended, and only twice.
  `combattimento` checks animated enemy contact damage and normal-click survival; `aiuto` covers
  nearest-target-only assistance, recoil/walls, fall/get-up and interrupted/missed attacks.
  `carica` runs a held/released stroke through actual damage, flight, knockdown, recovery and chase.
  `scheletri` retains woodland generation, separation, loss-range and dawn checks.


- `dotnet run --project tests/Alone.Checks` runs the headless checks (no window, no GPU, ~6 s): deterministic terrain and trees, biomes, meadow palette, day cycle, falls and automatic stair hops and drops, menu, save round trip (old saves with a bag included), eating fruit off the ground, the pig herds. Block shape checks still cover world geometry. `-- word` runs only matching checks; exit code 1 means failure.
- `ALONE_CHECK=groundmap` (in the game, needs the GPU): reads the ground map back and compares 21316 texels with its C# mirror (`GroundMap.CompareWithMirror`: `GroundMaterials.GrassColor`, desert minus snow), prints the largest difference and quits, exit code 1 over 0.025 (0.005 on the M1). Run it after touching `Materials` in `TerrainShaders` or `GroundMaterials`.
- There is no linter.

## Looking at the game

Always launch with a time limit (see MEMORIA.md). `ALONE_SHOT=file.png` (with `ALONE_SHOT_AT`, default 15 s) saves the finished frame as a PNG from the game's own framebuffer and quits (`Screenshot`; works where the screen cannot be captured, e.g. a locked Mac: the game starts windowed). Its clock runs in the menu too (`_shotClock`), so `ALONE_MENU=1` can be shot. Screenshots taken before the opening is over (~8 s) come out dark. For animation, `ALONE_SHOT_FRAMES=96 ALONE_SHOT_STEP=0.083333` extends it into numbered captures, then quits: counts are bounded (1–300), only one PNG writer is active, and the actual sample times are logged with `ALONE_FPS_LOG=1` (compression can limit the capture rate, so replay using the logged timestamps). Ctrl+S (or Cmd+S) in the game saves what is on screen, interface included, to the Pictures folder under Alone (`Screenshot.Capture` on the GL thread, `Screenshot.Write` on the thread pool). On Windows: launch `bin\Debug\net10.0\Alone.exe`, screenshot its window and kill the process (the game captures the mouse in raw mode while focused); the SDK lives at `C:\Program Files\dotnet\dotnet.exe` if `dotnet` is not on PATH. A window can be captured on macOS with `screencapture -l<window id>` (id from `CGWindowListCopyWindowInfo`). Shader compile errors throw at startup, so ~10 s of running catches them.

## Debug environment variables

| Variable | Effect |
|---|---|
| `ALONE_SAVE=path\|none` | picks the save file (always `none` or a scratch file when testing) |
| `ALONE_SHOT=file.png` | saves a frame as PNG and quits (see Looking at the game) |
| `ALONE_SHOT_AT=s` | the time of the frame, in seconds on the program's clock (default 15) |
| `ALONE_SHOT_FRAMES=n`, `ALONE_SHOT_STEP=s` | a sequence of `n` frames, `s` seconds apart |
| `ALONE_SHOT_KEEP_OPEN=1` | after the sequence, the window stays open |
| `ALONE_FPS_LOG=1` | prints the GPU name, the world's loading time, and every half second the HUD line: FPS, grass blades drawn, health, trees per level |
| `ALONE_NO_VSYNC=1` | uncaps the frame rate (use it when measuring) |
| `ALONE_SKIP=sky,grass,...` | skips passes: shadow, terrain, grass, trees, sky, water, post, ripples, tower |
| `ALONE_DOOR=open` | the tower's door starts open (the log prints where the tower is: "Torre a x, z") |
| `ALONE_GPU_PROFILE=1` | GPU time of each pass (`GpuProfiler`; on Apple GPUs it overstates: compare FPS with passes skipped instead) |
| `ALONE_TRACE=1` | to find a driver crash: before each pass the GPU finishes what was sent (glFinish) and the pass is written to `%APPDATA%/Alone/traccia.txt`, a file mapped in memory that survives the crash; after one it names the pass that failed and the eight before (`RenderTrace`; costs frames, added 7 November 2026 for the "Out Of Range Register" crashes near buildings) |
| `ALONE_POS=600,840` | spawns exactly there (in water the player floats up); also where the player wakes after dying |
| `ALONE_HEIGHT=70` | starts flying that many metres above the ground (it counts from the ground: over a deep lake that is under water) |
| `ALONE_YAW=3.14`, `ALONE_PITCH=0.3` | the view's heading and pitch (radians) |
| `ALONE_TIME=0.9` | time of day (0 midnight, 0.5 noon) |
| `ALONE_BOW=1` / `2` | once the opening is over: through the eyes with the bow in hand; 2 also drawn and held (the press waits for the bow in hand; `playing` forced, the window has no mouse); `1b`, `2b` from behind, `1s`, `2s` from the right side (the camera turned `TestBowSide` round the character); `1z`, `2z` in the bow's sight (as the right button held, `TestBowSight`) |
| `ALONE_SWORD=1` | once the opening is over: through the eyes with the sword in hand |
| `ALONE_TOWERS=1` / `=2` | the five kinds of tower (or four towers varied from seeds) in a row 34 m from the start toward +x, in place of the tower (`ALONE_POS=-772,-336 ALONE_HEIGHT=9 ALONE_YAW=0 ALONE_PITCH=-0.02` frames them at seed 1337) |
| `ALONE_APPLE=1` | once the opening is over: the apples in the hand (the arm bent) |
| `ALONE_BAG=1` | once the opening is over: the bag open (TAB) with the sword, the bow and the pickaxe in it, and the axe dragged over it |
| `ALONE_STORE=1` | once the opening is over: the wardrobe upstairs in the tower opened, its doors and the bag with the ARMADIO grid beside it (shoot from the upper room: `ALONE_POS=-755.4,-316 ALONE_HEIGHT=5.6` in the default world); its place written out ("Armadio a x y z"); with `ALONE_STORE_LID=1` only its doors open |
| `ALONE_STORE=chest` | the nearest chest opened with the bag and the BAULE grid; its place written out ("Baule a x y z"). With `ALONE_STORE_LID=1` the bag shut again, only the lid up (`ALONE_POS=-747.3,-336 ALONE_HEIGHT=1.4 ALONE_YAW=2.16 ALONE_PITCH=-0.4 ALONE_TIME=0.45`, in a house of the hamlet) |
| `ALONE_SKELETONS=1` / `2` | once the opening is over: four skeletons 9.5 m ahead, on fire at four stages of the burn (shoot by day or at dawn, ALONE_TIME=0.23); a pack of four walking the path nearest 14 m ahead (shoot at night). The opening can last ~12 s on Windows: shoot a sequence |
| `ALONE_GATE=1` / `2` / `open` | once the opening is over, 4.5 m out of La Torre's door: the warden spoken to (his lines over his head); the mage heard and the answers at the bottom; the password said long ago, the two aside. The opening takes ~37 s in Debug on Windows: shoot a sequence from 38 s |
| `ALONE_PRINTS=1` | once the opening is over: round footprints laid ahead by the distance walked (a straight line of the player's size, a pig's on the right, a rabbit's curving on the left: not by the feet, as the real ones are); shown only on snow (`ALONE_POS=-25,850` is snowy). The real steps: `ALONE_SKELETONS=1 ALONE_SKY=clear ALONE_TIME=0.5` there, the burning skeletons run in circles |
| `ALONE_SKY=clear` | the weather's clock starts in a break between the snowy lands' spells of snow: the sky is clear there for 80 s (`Weather.StartInBreak`) |
| `ALONE_SKY=rain` / `snow` | rain or snow falling from the start (as F6 and F7) |
| `ALONE_MENU=1` | starts with the menu open (the game paused) |
| `ALONE_FULLSCREEN=1` | starts full screen at the monitor's own resolution (F11 or Alt+Enter toggles, F10 next monitor) |
| `ALONE_CHECK=groundmap` | see Checks |

The scenario toggles (weather, herds, skeletons and walkers summoned at the start, scripted combat,
animation and camera tests, the logs of single checks) were removed on 20 October 2026, with the
code they drove. To look at one of those again, add the switch back where it is needed: nothing
about them is kept in the environment. Two feature flags remain as constants, off on purpose:
`WalkersOn` (Game.cs: the walkers of the night, out of the game since 8 October 2026) and
`WorldScene.KraftOn` (the kraft rooster and his hens, out since 12 October 2026). Set the constant
to `true` to bring a feature back.

`GpuPreference` (src/GpuPreference.cs) sets the Windows per-app "High performance" GPU preference at startup and, the first time, restarts the game once so the discrete GPU is used.

## Test views and reference numbers

Views used often are listed in MEMORIA.md (lake filling the screen, near shore, start). Apples lie only round some trees with a crown (one stands at 33.4, 20.6: `ALONE_POS=29,16.5 ALONE_YAW=0.75 ALONE_PITCH=-0.25` shows its apples). 
On a MacBook Air M1 (Retina, 2560×1440 rendered) the game runs at ~62–67 FPS uncapped in the open and ~55–57 in the thickest woods (tree pixels use the full lighting): the cloud ray march (~2.7 ms at half resolution), terrain and grass shading, point lights (~1.6 ms at night) and post (~2.5 ms) are the main costs; moving grass lighting to the vertex shader was tried and was much slower (millions of blade vertices). Water costs ~5 ms over a lake (see water.md). On the Windows laptop (RTX 2060 rendering, Intel UHD showing at 59 Hz) vsync stalls a frame for ~55 ms every 10–40 s inside the driver. Past measurements are in verification.md.
| `ALONE_HOME=1` | the first house of the hamlet with one storey and no veranda |
`ALONE_TORCHES=lit` lights every torch; `ALONE_HAND_TORCH=1` puts the torch in the hand; `ALONE_BEHIND=1` starts behind the character (third person) instead of at its eyes; `ALONE_TURN=<radians>` turns the character from the view at the start (1.2: three quarters from the right, the torch's side).
