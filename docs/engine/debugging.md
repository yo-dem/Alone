# Running, checking and measuring

## Checks

- `radure` checks deterministic trail destinations, empty architecture, no invisible platforms and
  editor integration. `spada` checks charge saturation/proportionality, release, short taps,
  horizontal taps and overhead full charges, resets and exactly one impact per stroke at 144/60/20/10 Hz.
  `ritmo spada` checks hit-confirmed acceleration, expiry/misses and reset cancellation. Native
  stroke logs include the rate and copied renderer duration.
  `scintille` bursts sparks at the start and checks they fly up, never under ground, and die within
  2 s. `combattimento` also counts turn handovers (at least one in 15 s of clicks). `scheletri`
  checks groups of 1–3 rising 30–45 m from the player unaware, wandering near where they rose, and
  noticing only near and in front (not behind, not at 12 m) or when struck.
  `clic rapido` checks that a click past 80% of a stroke restarts it in the same update, an earlier
  one is kept for 80%, and clicking on and on gives a steady, assorted flow at 144/60/20/10 Hz;
  the bar shows only after half a second held, and a shorter hold is a light blow; a press during a stroke, early or late, and held, charges to the overhead cut.
  `colpi assortiti` checks that the light cuts are all four at random, never twice running, quick in a row and plain after a pause;
  `parata` checks that a blow struck throws the body back about 1 m (`Player.Shove`) and a parried
  one 0.45 m, that blows in front do no harm on guard, that one goes round behind after 1.5 s
  and strikes from there, and stops when the guard is lowered.
  `scheletri: parano` checks that their guard halves a blow from in front, holds against a light one,
  breaks under a heavy one and does nothing from behind, that a dodge moves it and cannot be struck,
  and that some attacks come from the side or back. `scheletri in difficolta'` checks that an unhurt skeleton mends slowly, that one
  thrown back under 40% health hides more than 9 m off and comes back mended, and only twice.
  `combattimento` checks animated enemy contact damage and normal-click survival; `aiuto` covers
  nearest-target-only assistance, recoil/walls, fall/get-up and interrupted/missed attacks.
  `carica` runs a held/released stroke through actual damage, flight, knockdown, recovery and chase.
  `scheletri` retains woodland generation, separation, loss-range and dawn checks.

`ALONE_COMBAT_START=1` is an interactive night/three-skeleton start at the first empty clearing.
Use `ALONE_HAND=sword`, saves/maps disabled and FPS logging. `ALONE_SHOT_KEEP_OPEN=1` captures
a bounded frame sequence and then stops writing without closing that same game window.

`ALONE_COMBAT_CHECK=1` summons one skeleton after the opening, waits 2 s for its rise, then drives
the normal handler: taps every 0.3 s for 3 s (each kept for 80% of the stroke: a blow every 0.36–0.57 s), a hold from 4–5.25 s,
the guard from 6–9.8 s, distinct taps every 2.5 s from 10 s, first person from 11–13 s. `ALONE_COMBAT_CHECK=preview` does the same but hands off at 14 s:
input automation ends, health and position reset, three fresh skeletons appear and normal play
continues. Enemy generation is restored. Logs include stroke style/power, renderer/impact clocks,
unchanged camera yaw, down/get-up transitions, enemy attacks and damage. This is scripted host
verification, not hardware mouse input. The discarded ALONE_DUEL_CHECK remains removed.

- The eight `editor` headless checks exercise map composition, history/gestures, sculpting,
  path paint/erase, mixed-patch quotas, animal groups, disk round trips, asynchronous
  tree generation, runtime isolation, picking math and the actual game camera-key handler without
  a window (WASD after mouse release, gestures, menu/focus changes, shortcut/Q-E conflicts), plus
  transient placement previews, Alt/Ctrl wheel transforms and matching placement templates.
  Cursor/eraser checks cover all five categories, horizontal-root radius, procedural-source hiding,
  no-op repeated dabs (including stale authored arrays), stroke undo/cancel and JSON persistence.
  Navigation-speed checks run the actual gesture/navigation entry point at simulated 60/10/5 Hz
  and irregular frame times, and route 600 editing/sidebar scrolls without changing flight speed.
  The map editor is its own program (`dotnet run --project editor`, see [editor.md](editor.md));
  `ALONE_EDITOR_CHECK=1` runs the timed smoke workflow in [editor.md](editor.md). Use a fresh scratch
  `ALONE_MAP=path`, or `none` to disable map writes. Screenshot sequence intervals now accept
  0.02–60 s; the full workflow captures four frames at 24/34/44/54 s in one launch.
  `ALONE_EDITOR_PREVIEW_CHECK=1` instead checks rock hover, modifier-wheel changes, exact placement
  and switching to a plant preview, with three frames at 24/34/44 s, a scratch/disabled map and
  a bounded launch. It uses shared handlers and a fixed viewport ray, not hardware mouse events.

- `dotnet run --project tests/Alone.Checks` runs the headless checks (no window, no GPU, ~6 s): deterministic terrain and trees, biomes, meadow palette, day cycle, falls and automatic stair hops and drops, menu, save round trip (old saves with a bag included), eating fruit off the ground, the pig herds. Block shape checks still cover world geometry. `-- word` runs only matching checks; exit code 1 means failure.
- `ALONE_CHECK=groundmap` (in the game, needs the GPU): reads the ground map back and compares 21316 texels with its C# mirror (`GroundMap.CompareWithMirror`: `GroundMaterials.GrassColor`, desert minus snow), prints the largest difference and quits, exit code 1 over 0.025 (0.005 on the M1). Run it after touching `Materials` in `TerrainShaders` or `GroundMaterials`.
- There is no linter.

## Looking at the game

Always launch with a time limit (see MEMORIA.md). `ALONE_SHOT=file.png` (with `ALONE_SHOT_AT`, default 15 s) saves the finished frame as a PNG from the game's own framebuffer and quits (`Screenshot`; works where the screen cannot be captured, e.g. a locked Mac: the game starts windowed). Its clock runs in the menu too (`_shotClock`), so `ALONE_MENU=1` can be shot. Screenshots taken before the opening is over (~8 s) come out dark. For animation, `ALONE_SHOT_FRAMES=96 ALONE_SHOT_STEP=0.083333` extends it into numbered captures, then quits: counts are bounded (1–300), only one PNG writer is active, and the actual sample times are logged with `ALONE_FPS_LOG=1` (compression can limit the capture rate, so replay using the logged timestamps). Ctrl+S (or Cmd+S) in the game saves what is on screen, interface included, to the Pictures folder under Alone (`Screenshot.Capture` on the GL thread, `Screenshot.Write` on the thread pool). On Windows: launch `bin\Debug\net10.0\Alone.exe`, screenshot its window and kill the process (the game captures the mouse in raw mode while focused); the SDK lives at `C:\Program Files\dotnet\dotnet.exe` if `dotnet` is not on PATH. A window can be captured on macOS with `screencapture -l<window id>` (id from `CGWindowListCopyWindowInfo`). Shader compile errors throw at startup, so ~10 s of running catches them.

## Debug environment variables

| Variable | Effect |
|---|---|
| `ALONE_FPS_LOG=1` | prints the GPU name, the world's loading time, and every half second the HUD line: FPS, grass blades drawn, chickens, health, trees per level |
| `ALONE_CAT_WALK=1` | walks the kitten forward for animation screenshots after the opening |
| `ALONE_NO_VSYNC=1` | uncaps the frame rate (use it when measuring) |
| `ALONE_SKIP=sky,grass,...` | skips passes: shadow, terrain, grass, trees, sky, water, post, ripples |
| `ALONE_GPU_PROFILE=1` | GPU time of each pass (`GpuProfiler`; on Apple GPUs it overstates: compare FPS with passes skipped instead) |
| `ALONE_SAVE=path\|none` | picks the save file (always `none` or a scratch file when testing) |
| `ALONE_POS=600,840` | spawns exactly there (in water the player floats up); also where the player wakes after dying |
| `ALONE_HEIGHT=70` | starts flying that many metres above the ground (it counts from the ground: over a deep lake that is under water) |
| `ALONE_YAW=3.14`, `ALONE_PITCH=0.3` | the view's heading and pitch (radians) |
| `ALONE_TIME=0.9` | time of day (0 midnight, 0.5 noon) |
| `ALONE_RAIN=1`, `ALONE_STORM=1`, `ALONE_SNOW=1`, `ALONE_BLIZZARD=1` | start in that weather (snow already lying) |
| `ALONE_HEALTH=60` | starts at that health for checking the percentage or damage; 0 revives at half health |
| `ALONE_HOP=0.4,1.57,0.8` | the cat held at that phase of the hop up a step (negative: of the hop down; 10 to 12: in the air of a jump, from falling fast at 10 to rising fast at 12), turned by that many radians and lifted that many metres, to photograph the pose side on and clear of the grass; a fourth number is the speed at take-off (none: the jump from standing, feet together; `6`: the stride of a jump on the run) |
| `ALONE_HERO=mage` | another adventurer of the pack as the playable character: `hooded` (the default), `rogue`, `ranger`, `mage`, `knight`, `barbarian`, for this run only (the menu no longer offers them) |
| `ALONE_ZOOM=2` | the third-person camera's distance for this run, as a multiple of the usual one (0.65 to 3) |
| `ALONE_HAND=empty` (or `pickaxe`, `axe`, `lantern`) | start with the hand empty (or holding that), the list of what can be held showing for 30 s |
| `ALONE_POSE=PickUp,0.5` | the character held at that second of that clip, to look at a clip |
| `ALONE_FOX=1` | the fox as the playable character instead of the rogue |
| `ALONE_JUMP=10` | a press of the jump key at 10 s |
| `ALONE_STRIKE=10` | the left button held from 10 s on (blows of the sword, or of the axe with `ALONE_HAND=axe`; at `ALONE_POS=-12.6,-357.39 ALONE_YAW=3.1416` a tree stands in reach and falls in six blows) |
| `ALONE_ORBIT=1.57` | the camera held that far round the character (radians: 1.57 from its right side, 3.14 from the front) |
| `ALONE_CARRY_OUT=-0.9` | how far the arm holding the sword or the pickaxe is swung out to the side (radians; the game uses -0.6) |
| `ALONE_CARRY_LIFT=-0.9` | how far the arm holding the lantern is raised from the shoulder (radians, negative is up; the game uses -0.7) |
| `ALONE_WALK=1`, `ALONE_DASH=12` | W held all the time, and the sprint asked for from 12 s on (with `ALONE_FPS_LOG=1` the position each second gives the speeds) |
| `ALONE_RABBITS=1`, `ALONE_CHICKS=1` | a group of rabbits, a brood of chicks a few metres ahead at the start (like `ALONE_PIGS=1`) |
| `ALONE_KRAFT=1` | the kraft rooster and his hens back in the game (they are out of it since the chicks) |
| `ALONE_SWIM=2` | the swimming strokes at that speed (m/s) wherever the character stands, to see arms and legs out of the water |
| `ALONE_DIVE=1` | with `ALONE_SWIM`: the swimmer drawn as if that far under the surface (0 to 1), lying level |
| `ALONE_SWAP=10` | one notch of the wheel at 10 s (the gesture that puts away what is held and takes out the next) |
| `ALONE_EAT=10` | one press of the key to interact (E) at 10 s (with `ALONE_HEALTH=50`, standing by a fruit, to film eating) |
| `ALONE_EYES=1` | starts in the first person (as Ctrl + wheel past the nearest zoom does) |
| `ALONE_DEMO=1` | builds a small block house with glass windows ahead of the classic spawn (-517, 128), with slabs and stairs: a doorstep, a canopy, eaves and a hipped roof (seen well from `ALONE_POS=-524,122 ALONE_HEIGHT=3 ALONE_YAW=0.6 ALONE_PITCH=-0.1`, or from above with `ALONE_POS=-505,138 ALONE_HEIGHT=7 ALONE_YAW=3.9 ALONE_PITCH=-0.5`) |
| `ALONE_MENU=1` | starts with the menu open (the game paused) |
| `ALONE_WALKERS=1` | the walkers of the night back in the game (they are off without it), with three of them 6–7 m ahead of the player, whatever the hour (by day they sink away at once; with `ALONE_TIME=0.92 ALONE_SHOT_AT=10.6` they are caught on their way) |
| `ALONE_PIGS=1` | a herd of five pigs 5 m ahead of the player |
| `ALONE_CHICKENS=1` | a flock 5 m ahead of the player; `ALONE_CHICKEN_STYLE=blocks\|origami\|rooster\|krafthen` shows only one kind |
| `ALONE_WAKE_TEST=1` | something swims round a circle ahead of the player, to watch the wake |
| `ALONE_SCROLL_LOG=1` | prints every scroll event (what a wheel or trackpad sends) |
| `ALONE_FULLSCREEN=1` | starts full screen at the monitor's own resolution (F11 or Alt+Enter toggles, F10 next monitor) |
| `ALONE_CHECK=groundmap` | see Checks |

`GpuPreference` (src/GpuPreference.cs) sets the Windows per-app "High performance" GPU preference at startup and, the first time, restarts the game once so the discrete GPU is used.

## Test views and reference numbers

Views used often are listed in MEMORIA.md (lake filling the screen, near shore, start). Apples lie only round some trees with a crown (one stands at 33.4, 20.6: `ALONE_POS=29,16.5 ALONE_YAW=0.75 ALONE_PITCH=-0.25` shows its apples). The brighter block and the bar: `ALONE_DEMO=1 ALONE_POS=-505.0,126.5 ALONE_YAW=3.1416 ALONE_PITCH=0.25 ALONE_HAND=pickaxe ALONE_STRIKE=10.5 ALONE_SHOT_AT=11.3`. Inside the test spire (seed 1337: centre -756, -324): a save with a tunnel dug along z = -325 (blocks Y 48, 50, 52 for x from -772 to -754 in `World.Dug`) and `ALONE_POS=-760.5,-324.5 ALONE_YAW=0` (or 1.5708 to face a wall) `ALONE_HAND=pickaxe` shows the camera in the tunnel.

On a MacBook Air M1 (Retina, 2560×1440 rendered) the game runs at ~62–67 FPS uncapped in the open and ~55–57 in the thickest woods (tree pixels use the full lighting): the cloud ray march (~2.7 ms at half resolution), terrain and grass shading, point lights (~1.6 ms at night) and post (~2.5 ms) are the main costs; moving grass lighting to the vertex shader was tried and was much slower (millions of blade vertices). Water costs ~5 ms over a lake (see water.md). On the Windows laptop (RTX 2060 rendering, Intel UHD showing at 59 Hz) vsync stalls a frame for ~55 ms every 10–40 s inside the driver. Past measurements are in verification.md.
- `ALONE_SKELETON=1`: the four skeletons of the night rise 7 m ahead at the start (with `ALONE_TIME=0.8`, at night; `still`: they do not see the player, to be photographed, e.g. `ALONE_SHOT_AT=14`; the opening can last past 5 s); `ALONE_SKELETONS=0` leaves them out of the game.
