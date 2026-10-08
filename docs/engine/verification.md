# Verification log

What was measured and how, for changes whose numbers may matter again. Whole-frame observations on a MacBook Air M1 unless said otherwise; add an entry only when a later decision could depend on it.

## Grass rewrite

Verification on Apple M1, default spawn, `ALONE_SAVE=none ALONE_TIME=0.5 ALONE_NO_VSYNC=1`, 20-second bounded captures: previous implementation ~64-65 FPS / 131281 blades submitted, new implementation ~63-64 FPS / 112803 blades. These are whole-frame observations from one view, not isolated grass GPU timings. Day/night sequences and a scripted sideways camera traversal were inspected (sparse captures, not a manual keyboard test); Windows/Linux were not exercised. Headless checks cover deterministic generation, preservation of untouched blades after mowing, growth samples, precise grass/grouped tree events, stale revisions, tile identity and disposal.

## Ground fibre texture

Verification: clean build and isolated, bounded noon captures inspected for the tall meadow (-660,-549) and shore (-716,-258; height 4, yaw 4.15, pitch -0.45). Tall meadow ~73–74 FPS after warmup, shore ~46–47 FPS; different views and no matching baseline, so these do not establish a performance delta. World loading ~3.1–3.2 s. Removed toggle references were checked in source. Stills do not validate animation; Windows/Linux were not exercised.

## Grass variety

Grass variety verification: bounded matching noon captures on Apple M1 at the default spawn, pitch -0.85: 95007 leaves before and 104894 after (+10.4%), approximately 73-76 FPS before and 75 FPS after settling. The matching tall-meadow view (-660,-549, pitch -0.35) went from 126208 to 139519 submitted leaves, around 73-75 FPS before and 73 after settling. These are whole-frame comparisons, not isolated GPU benchmarks. Headless checks compare all original blade records against the previous generator (unchanged, ignoring ordering among equal thinning keys), confirm both additions and deterministic rebuilds, and exercise mowing, growth, revision rejection and disposal.
A four-frame night sequence (20.0-21.2 s, default spawn, pitch -0.35) was inspected for wind/contact with nearby chickens, around 60-63 FPS. Sparse captures do not establish full animation smoothness; manual player contact and Windows/Linux were not tested.

## Hay and green palette

Palette verification: a deterministic 1002001-point, 8 m grid over an 8 km square classified approximately 65.3% hay, 28.4% green and 6.2% strong cosmic accents by RGB dominance (including soft transitions, not actual vegetated-area coverage). Direct GPU ground-map readback compared 21609 texel centres against CPU `GrassColor`, with no colour-vector differences above 0.025. Three bounded noon captures were inspected: hay (-776,-347), green (-768,-339), and an elevated colour-island boundary (-752,-291). The scripted views measured roughly 71-75, 70-72 and 58-61 FPS respectively; they are different views, without an identical baseline, so no performance delta is established. Build passed; Windows/Linux and manual input were not tested for this palette change.

## Muted palette and flowers

Muted palette / flower verification: deterministic generation checked over 441 cells near the starting region. Of mild-meadow flowers outside colour islands, 9605/10261 (93.6%) were daisies or tulips; in full cosmic patch cores, 977/1030 (94.9%) were glowing kinds. GPU map vs CPU palette comparison passed at 21609 texel centres. Three noon captures were inspected: muted hay (-776,-347), olive green (-760,-331), and the cosmic boundary (-752,-291, height 12). Hay ~76-77 FPS, green ~73-77, boundary ~59-67. A bounded night capture at the same boundary (height 6, yaw 0, pitch -0.45, with the lake visible) was inspected, ~47 FPS. Different views and brief observations without identical baselines; these do not establish a performance delta. Windows/Linux and player input were not tested.

## Vitals trays

The new upper-corner health and hunger trays were inspected in a bounded Windows screenshot at 65 health and 45 hunger: the partial and empty icons remain legible, and the inventory sits below the left tray. Matching Release captures on an RTX 2060 at noon, `ALONE_NO_VSYNC=1`, measured the median of the last five half-second FPS samples before/after: spawn 343/342, woods 330/329, lake 299/297, shore 313/312, menu 303/303. These short whole-frame samples show no material performance change; they do not isolate the HUD's cost. `dotnet build` and `dotnet run --project tests/Alone.Checks` passed. Manual input and other platforms were not tested.

## Bottom hunger and health

A bounded Windows screenshot at 65 health and 45 hunger confirmed ten apples centred near the bottom, a partially filled apple, and a continuously filled ten-division health bar directly below, with no heart icons. Matching Release captures against the previous commit in a separate worktree on an RTX 2060 at noon, `ALONE_NO_VSYNC=1`, measured median FPS from the last five half-second samples before/after: spawn 336/339, woods 318/318, lake 297/297, shore 303/302, menu 302/302. These brief whole-frame measurements show no material performance change. `dotnet build` and `dotnet run --project tests/Alone.Checks` passed. Manual input and other platforms were not tested.

## Blue daytime sky and health outline

Bounded Windows captures at about 08:15, 12:15, 16:45 and 18:15 showed a blue daytime sky returning to saturated violet at twilight; a 65%-filled health bar had a visible black outline over bright grass. On an RTX 2060, matching noon Release captures against the previous commit in a separate worktree with `ALONE_NO_VSYNC=1` yielded median FPS (last five half-second samples, before/after): spawn 315/317, woods 298/296, lake 271/272, shore 284/279, menu 261/248. The shore and menu results fluctuated, so reversed-order repeats gave shore 273/284 and menu 280/282. The opposite direction of those changes indicates run-to-run GPU variability; no consistent regression was observed. `dotnet build` and `dotnet run --project tests/Alone.Checks` passed. Manual input and other platforms were not tested.

## Thicker health outline

A bounded Windows screenshot at 65 health and 45 hunger confirmed the thicker black health-bar outline over bright grass; the pink fill and ten divisions remained visible. `dotnet build` and `dotnet run --project tests/Alone.Checks` passed. FPS comparison was omitted at the user's request.

## Health only

A bounded Windows screenshot with `ALONE_HEALTH=65` showed six full apples, one partly filled apple and three empty apples at the bottom centre, with no bar. Headless checks covered time without health drift, injury, fruit healing and its cap, death, revival, interaction consumption and loading an older save containing `Hunger`; all passed, as did `dotnet build`. FPS measurements were omitted at the user's request.

Voxel health apples (the inventory's fruit model at three quarters, replacing the front-facing relief): a bounded macOS screenshot with `ALONE_HEALTH=65` showed six full apples, one partly filled and three dark, each with an even black rim. Release, Apple M1, noon, `ALONE_NO_VSYNC=1`, median of the last five half-second samples against the previous commit in a separate worktree, before/after: spawn 63/62, lake 54/54, shore 46/46, menu 62/62 (woods not measured: no recorded view). The hop on a change of health and other platforms were not exercised.

Single health apple with percentage (replacing the row of ten): bounded macOS screenshots with `ALONE_HEALTH=65` and `20` showed the fruit model beside `65%` in white and `20%` in red at the bottom centre. FPS was not compared: another instance of the game was running during the measurement (29-31 FPS, the halving two instances cause); the change draws one icon where ten apples and ten outlines were drawn.

Fruit on the trees and eating (7 October 2026): bounded macOS screenshots of the pink tree at -657,-441 showed two fruits hanging against the underside of the crown (before: one floating beside it); five single frames 0.3 to 1.42 s after `ALONE_EAT=12` showed the fruit raised to the mouth, crumbs after each bite, the fruit smaller, then gone, and health going from 50% to 70% at the end. Release, Apple M1, noon, `ALONE_NO_VSYNC=1`, median of the last five half-second samples against the previous commit in a separate worktree, before/after: spawn 63/63, fruit tree 62/63, shore 46/46. Headless checks cover picking one fruit alone, aiming along a ray, the wind's bounds, shaking the rest down and the timed eating with its cancel. Not exercised: the sway in motion (only the formula was mirrored), picking a fruit with the mouse in the running game, other platforms.

Ghosts (7 October 2026, Windows, RTX-class GPU, Release, `ALONE_TIME=0.92 ALONE_NO_VSYNC=1`, default start, previous commit built in a worktree): two alternated runs each gave 297–305 then 286–291 FPS before and 291–297 then 262–288 FPS after; the machine drifted ~4% between runs, and the lowest figures (262–265) came once four ghosts crowded the player, their sheets covering much of the screen. Screenshot with `ALONE_GHOSTS=1` at 10.2 s: three pale blue veiled figures with hollow eyes over the meadow; at 11 s they had touched (health 90%, red flash).

Walkers (7 October 2026, replacing the ghosts): screenshots with `ALONE_WALKERS=1 ALONE_TIME=0.92` at 10.6 s showed three block figures walking up through the grass, arms out, magenta eyes glowing; by day they were gone. Frame rate not measured again: they add at most 84 cubes to a list drawn in one instanced call, and the ghosts' full-screen additive sheets are gone.

Slabs and stairs (8 October 2026, Windows, Release, `ALONE_NO_VSYNC=1 ALONE_TIME=0.45`, previous commit built in a worktree): screenshots of the demo house showed the hipped roof of stone stairs, the slab eaves and the doorstep, all casting shadows, the slab and the stair in hand (wood, glass), and a wooden stair placed on the meadow by a simulated click, rising away from the player. Demo house view (`ALONE_POS=-524,122 ALONE_HEIGHT=3`): 235–240 FPS before, 234–239 after (with 120 more shaped blocks in view). Default start: three alternated pairs gave 296–300 / 275–290, 249–258 / 281–284, 233–238 / 220–251 (before / after): the machine drifted more between runs than the two builds differ. Not tried by hand: the `Q` key, walking the stairs with the real controls (the headless check walks a flight of three and is stopped by one met from behind).
