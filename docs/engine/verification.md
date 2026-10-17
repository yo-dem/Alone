# Verification log

What was measured and how, for changes whose numbers may matter again. Whole-frame observations on a MacBook Air M1 unless said otherwise; add an entry only when a later decision could depend on it.

## Temple destinations and sword duels (17 October 2026, Apple M1)

Debug and Release builds passed with zero warnings/errors. All 34 headless checks passed.
The new destination check verified 54 temples across seeds 1337/42/2026 (19/18/17), including
dry connecting trails, independent deterministic regional geometry, flat foundations, tree/grass
clearance, platform/column collision, concurrent readers and authored raise/flatten/path erase.
A 60 s three-enemy simulation kept at most one attack active, with 8/8/7 turns; it also caught
and fixed waiting enemies crossing the ring and premature return from retreat. Defense checks
cover distinct/buffered clicks, combo finisher, held guard versus timed parry, heavy guard break,
dodge invulnerability/cooldown, walls, committed headings, counter bonus and vertical range.

One bounded Release GPU launch only, `ALONE_SAVE=none ALONE_MAP=none ALONE_DUEL_CHECK=1
ALONE_HAND=sword ALONE_TIME=0.8 ALONE_NO_VSYNC=1`, captured 40 frames at 0.5 s intervals from
18 to 37.5 s. Inspected frames show the roofless colonnade, broken shafts, altar, surrounding
clearing, guard/counter poses, green parry exposure/feedback and the red heavy cue with its cross.
The scripted integration logged 8 parries, 3 evades and 2 damaging hits; every resolved impact
reported one active attack. The two hits happened after dodging shifted the player and an enemy
approached from outside the fixed view: directional guard still matters. Observed capture FPS:
median 60, range 57–61 (40 half-second samples); loading 1.6 s. This is not a GPU before/after
comparison. No player's save/map was written. Files: `/tmp/alone-temple-duel-000.png` through
`-039.png`, `/tmp/alone-temple-duel.log`. After capture, reaction-to-strike blending was refined
(`ReleasePose`, cancel a parried enemy's attack), and interrupting recovery now releases the
turn rather than letting that opponent monopolise it; build/headless checks were repeated, with no
second game launch. Physical input, final blend appearance, first-person guard and subjective
duel feel remain to be judged in play.

A separate Release CPU harness (`/tmp/alone-ruins-perf`) alternated six runs of 100,000 warmed
height queries over the same 634 m square, raw terrain versus procedural temple foundations.
Medians: 43.04 ms raw, 43.585 ms with destinations (about 0.55 ms/100k queries); introductory
route/site generation 19.92 ms. These are function timings, not frame times, and do not establish
rendering overhead. The last four raw runs were 42.97–43.09 ms, destinations 43.40–43.59 ms.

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

Village (8 October 2026, Windows, Release, `ALONE_NO_VSYNC=1 ALONE_TIME=0.45`, previous commit in a worktree): screenshots from above, from the square, at night and inside the hall showed the tower with its corbelled platform and belfry, the pitched and hipped roofs with eaves, the jettied house, the lanterns and windows glowing under the aurora, the long table and a lamp indoors. The headless check lays the village with no block in another's way and walks the player in at the tower's door, round the winding stair and out on the platform. Frame rate: at the default start 290–298 before and 289–290 after, then 237–245 and 233–234 (the machine drifting); looking at the whole village from above 282–287 before (the bare site) and 237–240 after, then 240–271 and 229–231: about 0.4–0.7 ms a frame for the village, its ~1,460 blocks being drawn as 4×4 little squares a face, in the scene and in the shadow map. Before the chunks out of view were skipped (added with this change) the start cost 3–10% too. Not tried by hand: walking it with the real controls, the look of each interior, the other seeds.

Pictures on the blocks, more shapes and materials, the village rebuilt (8 October 2026, Windows, Release, `ALONE_NO_VSYNC=1 ALONE_TIME=0.45`, previous commit in a worktree): screenshots showed the tiled and slated pitched roofs with their eaves and soffits, brick and dressed stone, plaster panes set back in the frame, teal shutters, the chequered floor, beams and board ceilings of the hall, the cottage's parquet, plaster and brick chimney, the village at night. Frame rate, looking at the whole village from above: 303–304 before and 315–318 after, then 263–279 and 282–285 (one square a face instead of sixteen, in the scene and in the shadow map); at the default start 282–305 / 291–309, then 291–292 / 263–287: no difference beyond the machine's drift. The headless checks cover the new shapes' boxes, that the village uses every shape and at least eleven materials, and that every material has its picture. Not tried by hand: the nine shapes with the real controls, the wedge and its corner in the hand.

The ruin (8 October 2026, Windows, Release, `ALONE_NO_VSYNC=1 ALONE_TIME=0.45`, previous commit in a worktree): screenshots from afar, from the side, between the columns and up at the great ring, by day and by night, showed the temple front with its fluted columns, arch, ring, towers and fallen drums, and the crystal at the end of the hall through three arches. The headless check walks the player from in front of the stair up it, between the columns, under the arch and down the hall onto the dais. Frame rate: in front of the ruin 280–284 before (the bare site) and 255–261 after, then 234–240 and 220–226: about 0.3 ms a frame, more from its eight lights and the screen it fills than from its 7,200 triangles; at the default start 280–288 / 275–282, then 249–250 / 235–239 (2–5%: it is in view from there). Not tried by hand: walking it with the real controls, flight through the arches (flying now takes as ground only what is at the feet: `Player.Move`).

The precinct (8 October 2026, Windows, Release, `ALONE_NO_VSYNC=1 ALONE_TIME=0.45`, previous commit in a worktree): screenshots showed the gate with the avenue and the temple through its arch, the whole precinct from above on its levelled ground, the keep outside, inside and from its roof, the archive's front and its hall with the great stair and the gallery, and the foot of the temple's stair meeting the ground cleanly (the flaw in the user's screenshot gone). The headless check walks the temple to its crystal, the keep from the door to the roof, the archive to the gallery and the wall from its stair to over the gate; it also checks the ground is flat all over the pad and unchanged 300 m away. Frame rate: outside the gate looking in 289–290 before (the bare place) and 238–253 after, then 228–232 and 218–221: 0.25 to 0.6 ms a frame for 21,700 triangles and 15 lights; at the default start 283–293 / 286–290, then 246–247 / 224–228. Not tried by hand: any of it with the real controls.

Flickering ceilings and closed stairwells in the keep (8 October 2026, reported by the user after walking it): the carved course at each floor was one unsolid box across the whole tower, lying in the plane of the floor slab above and below and across every stairwell. It is now four strips outside the walls. A new headless check found 39 more pairs of box faces in one plane (the temple's mouldings at the arch's jambs, pilaster feet and heads, the keep's parapet corners, the archive's gallery rails, the basin), all moved apart; it passes with none, and with no unsolid stone on any walk. Seen in two screenshots of the keep's ceiling from below (plain stone, no pattern fighting it); the flicker itself, being a matter of movement, was not seen before or after: only the cause was removed.
Kenney branch (10 October 2026): removed generated ruins and their terrain, vegetation, collision, lighting and render hooks. `dotnet build` completed with 0 warnings and 0 errors; all 14 headless checks passed, including the block material check separated from the former ruin check. No GPU screenshot or frame-rate comparison was taken for this cleanup.

Kenney kitten prototype (10 October 2026, Windows): the game loaded the official Cube Pets GLB and colour atlas and produced screenshots after the opening, standing and with `ALONE_CAT_WALK=1`. They show the third-person view, the cat's legs in a walking pose, and grass reacting around its body. These still frames do not verify the feel of live controls or motion continuity. The build and headless checks passed; no before/after frame-rate comparison was taken.

Ground forage and automatic steps (10 October 2026, Windows): the debug build and all 14 headless checks passed. Checks include food-only inventory migration, nearby ground food, pickup/regrowth, left-click leaving blocks and trees intact, eating, and walking a three-step staircase without Space. Screenshots after the opening showed the cat and ground forage in the meadow, including a fruit near the cat; tall grass can partly hide it. No manual controller session was performed. Sequential Release runs at the default spawn, noon, uncapped on the RTX 2060 gave about 375–390 FPS before / 360–377 after in the first pair, then 354–371 before / 333–352 after after the machine warmed up. The added ground-food pass costs a few percent in this view; system drift prevents a more precise estimate.

Kenney stair motion (10 October 2026, Windows): `dotnet build` completed without warnings and all 14 headless checks passed. The stair check now walks off a 0.5 m slab and verifies that the cat's visual height drops by at most 0.13 m per 1/60 s frame, never rebounds by more than 0.03 m, and reaches the lower deck; it also verifies that the requested heading remains fixed while crossing the edge. Model, shadow and third-person camera consume that same visual position. Live motion and frame rate were not measured in this pass.

Kenney step-hop pose (10 October 2026, Windows): `dotnet build` completed without warnings and all 14 headless checks passed. The stair traversal check reaches takeoff, airborne and landing pose phases on the 0.5 m steps. A bounded 60-frame GPU capture with `ALONE_DEMO=1`, auto-walk and the cat aimed at the house doorstep rendered the new pose, but the camera entered the doorstep/doorway after the first frames and hid most of the cat, so this capture cannot establish how the full animation reads during play. No before/after frame-rate comparison was taken.
The final debug build and headless run used `--artifacts-path` in the temp directory because an open `Alone.exe` held the normal output file; the running game was left alone.

Kenney step-hop arc and keyed legs (10 October 2026, Windows): `dotnet build` without warnings, all 14 headless checks passed; the shapes check now also walks onto a lone 0.5 m slab and requires one rise and one descent, a forward speed never under 2.5 m/s in flight, a peak between 0.5 and 0.7 m and a landing on top. Not seen in motion: the game was not launched (no way to drive the keys here), so how the leg poses read, and the signs of the tail and pitch keys, rest on the previous pose's conventions. No frame-rate comparison; the change adds a few curve lookups per cat part.

Kenney hop down a step (10 October 2026, Windows): `dotnet build` without warnings, all 14 headless checks passed; the slab descent check now also requires the seen cat to rise off the edge, pass through flight and settle on the deck with the landing phase, still within 13 cm down and 3 cm up per frame. Not seen in motion (game not launched), no frame-rate comparison.

Kenney eat clip (10 October 2026, Windows): `dotnet build` without warnings, all 14 headless checks passed. The clip's keys were read from the GLB (0.5 s, body pitched nose-down 0.69 rad at 0.25 s, tail lifted). Not seen in motion (game not launched, eating needs the right button), no frame-rate comparison. The whole Cube Pets 2.0 pack was inspected from its zip: 24 animals, all with the same eight clips and the root/body/leg naming (birds and the fish have wings instead of some legs).

Pig herds and cat gestures (10 October 2026, Windows): `dotnet build` without warnings, all 15 headless checks passed; the new one requires the same herds for the same seed over 625 squares, others for another seed, homes on dry snowless ground, a woken herd that after a minute is dry, on the ground and has moved, and a herd forgotten 400 m away. One Debug frame with `ALONE_PIGS=1 ALONE_TIME=0.5` showed five pink pigs upright in the grass ahead of the cat, lit and shadowed like it. Not seen in motion: the gaits, grazing and the trot aside, nor the cat's nod and shake. No frame-rate comparison was taken: each pig is six draw calls per pass with clips sampled on the CPU, a cost still to be measured where several herds are awake.

Pigs in the open (10 October 2026, Windows): the user could not find the first herds; for seed 1337 the nearest home was 35 m from the start in tall grass, where a frame taken 8 m away showed only two pink tips. With homes preferring open ground and larger pigs the nearest is 19 m from the start at -498,129 on short grass, and a frame from 8 m (`ALONE_POS=-498,121 ALONE_YAW=1.57 ALONE_TIME=0.5`) shows the pigs whole. All 15 checks pass.

Eating off the ground, no inventory (10 October 2026, Windows): `dotnet build` without warnings, all 14 headless checks passed (the inventory check is gone; the eating check now covers refusal at full health, reach, a meal left half way that leaves the apple whole and the health unchanged, and one eaten up that shrinks at every bite, vanishes and heals once). One Debug frame taken 0.8 s into a meal (`ALONE_POS=-500.3,125.9 ALONE_HEALTH=50 ALONE_EAT=19 ALONE_SHOT_AT=19.8`) shows the cat turned to the apple with its head down and tail up, the apple smaller and crumbs in the air. Not seen in motion; the click itself was the debug one, not the mouse. The same frame showed grown pigs at scale 0.64 to 0.72 towering over the cat: reduced to 0.56 to 0.62, not photographed again.

Pigs the user could not find (10 October 2026, Windows): my earlier figure of a herd 19 m from the start was measured from `Game.Spawn` (-517,128, the demo house), not from where games start (`FindSpawn`, -768,-339 for seed 1337), where `ALONE_FPS_LOG=1` (which now prints `maiali N`) reported 0 pigs awake and the nearest home was 120 m away. With 64 m squares, open ground only and herds of 3 to 6, a Release run on a copy of the user's save reports 20 pigs awake at the start (homes at 57, 58, 67 and 74 m) and a frame from 10 m of the herd at -823,-358 shows its six pigs whole. About 370 FPS uncapped at the start with them awake (no earlier figure on this machine to compare).

The hop's legs (10 October 2026, Windows): frames of the held pose (`ALONE_HOP`, side on, phases 0.15, 0.4, 0.66, 0.82 up and 0.2, 0.5, 0.74, 0.84 down) showed that the first curves left the four stubs all but parallel; with the wider swing, the slide and the reach the front legs stretch ahead and the hind ones trail at take-off, then gather under the body for the landing. Seen only as held frames, not in motion; build without warnings, 15 checks passed.

The jump's pose and the camp's removal (10 October 2026, Windows): a logged debug jump (`ALONE_JUMP`) lasts 0.47 s and rises 0.7 m, airborne all the way with no step hop, so `AirPose` is what shows. Held frames (`ALONE_HOP=12` and `10`, from the side and from behind) showed the stretch and the gathering; from behind, the rising cat shows its hind feet apart below the body and the falling one hides its legs. From behind the legs are still small: not seen in motion. The camp of the same day was removed (code in commit a3b2c4a). Build without warnings, 14 checks passed.

The fox (branch FOX, 10 October 2026, Windows): frames from behind standing and walking, and held from the side standing and at three points of a jump (`ALONE_HOP=12`, `11`, `10`), showed the fox whole, the right way round, on its paws, with the legs folding and stretching through the leap. Release, start, walking, no vsync, two runs each: fox 352 to 374 FPS, cat (branch Kenney in a worktree) 353 to 384. Not seen: motion, eating, the nod and the shake, the step hops. 14 checks passed.

The rogue (branch KayKit, 10 October 2026, Windows): frames from behind standing and walking, and held from the front, the side and three quarters standing and in the air, showed the figure whole with hood, cape, belt and face, the right way round and on its feet, in the colours of the pack's picture. Not seen: motion, eating, the nod and the shake, the step hops; no frame-rate figures (the same kind of work as the fox, which cost nothing measurable). 14 checks passed.

KayKit Adventurers 2.0 (10 October 2026, Windows): frames of the six characters held from three quarters showed each whole and in its colours (the hooded rogue with its mask, the ranger with scarf and quiver, hat, helmet and bear's head in place), the hooded one walking from behind and in the air. In the air the arms are spread wide (the pack's `Jump_Idle`), which also shows on every half-metre step hop. Not seen: motion, the menu page, eating, yes and no. 14 checks passed.

The sword, the fruit in the hand and the first person (10 October 2026, Windows): frames showed the sword in the right hand standing and walking (the pack's walk holds the arms out to the sides, so the blade points sideways), in the first person the sword low on the right and, with the hand empty, the fist coming up from below; by a fruit at -500.3,125.9 with `ALONE_EAT=12`, the character bent with the fruit by its hand 0.6 s on, holding it before the chest 1.5 s on, and in the first person the fruit on the fist with crumbs flying; with `ALONE_HAND=empty` the list Mano, Spada under the health. Not tried: the wheel and the V key themselves, the save of what is held and of the view between runs. No frame-rate figures (one small model more, one arm). 15 checks passed.

11 October 2026, jointed flowers and reeds (Windows, Release, `ALONE_NO_VSYNC=1`, standing in a reed bed at `ALONE_POS=216.3,-201.4`): before 160 and 154 FPS, after 153 and 159 in alternate runs, so no difference beyond the noise between runs (the same build read from 157 to 187 FPS over a few minutes). A first version that bent every flower and reed in view in the shader, not only the 46 jointed plants near the camera (204k vertices of 5.2M), read 163 against 187 in one pair of runs and was changed.

14 October 2026, the block before the character and the window in the rock (Windows, Release, no vsync, two alternating rounds before/after, mean FPS over 6 s): start 313/329 before, 334/313 after; lake view 340/290 before, 298/283 after; inside the test spire's tunnel (camera in the rock, the window drawn) 360/327 before (camera squeezed behind the character, nothing cut), 331/301 after. The rounds differ by up to 15% on this machine, so the start and the lake show no change beyond the noise; the tunnel costs some 8% (the cut shader, the blocks drawn without culling, the full-screen window). An earlier build with the cut in the one block shader (a discard always present) measured 345 → 320 at the lake: hence `BlockCutFragment`, used only in a dug spire.

14 October 2026, the land levelled under the spires and the first person's wider view, sway and hand (Windows, Release, no vsync, two rounds alternated): world loading 1.7/2.0 s before, 2.0/2.1 s after at the start, 2.9/2.2 against 2.2/2.3 s by the test spire; frame rates start 176 (a cold first run)/274 before, 296/269 after; by the spire 293/253 before, 275/241 after. Within this machine's noise (rounds differ by up to 15%).

## Smooth terrain, no spires (`TestPersona`, 15 October 2026, Windows laptop)

Release, `ALONE_NO_VSYNC=1`, median of three alternating runs, FPS before (layered terrain with spires, `2ec5103`) → after: start 119 → 129, lake 110 → 138, shore 109 → 135, 70 m over the start 119 → 142. Earlier runs the same hour swung between 130 and 330 for one view (the laptop's power state): only the alternating medians are comparable. `ALONE_CHECK=groundmap`: largest difference 0.0039.

## The footpath and the spinning tool icons (`TestPersona`, 15 October 2026, Windows laptop)

Release, `ALONE_NO_VSYNC=1`, median of three alternating runs, FPS before (`65d20e3`) → after: start 250 → 249 (runs 309/250/129 against 282/249/129: the laptop's power state), 45 m over the start looking down on the path 136 → 135. No cost to measure.

## Editor travel speed during editing (16 October 2026)

`dotnet build` passed with no warnings or errors; all 28 checks passed. The new headless
regression invokes the actual editor navigation and scroll handlers: 600 wheel events across
editor tabs, categories, viewport and sidebar preserve the default 24 m/s. Only captured look
with an unmodified wheel adjusts speed; Alt during capture leaves it unchanged.
Simulated update rates of 60, 10 and 5 Hz, and irregular frames totalling one second, all move
24 m laterally (tolerance 0.002 m); Shift moves 72 m. Menu and focus-loss guards prevent travel.
Previously, the 50 ms movement cap implied only 12 m/s at 10 Hz and 6 m/s at 5 Hz.
These are CPU navigation checks, not measured rendering rates. No game was launched and no
long editing session was reproduced manually; this change does not establish an FPS improvement.

## Category cursors and erasers (16 October 2026)

`dotnet build` passed without warnings; all 27 checks passed. The new category-erasure check
invokes the actual game erase handler with a controlled loaded field and authored layer, covering
trees/palms, flowers/lotus, reeds, rocks and authored animal groups at overlapping positions. Each
eraser removes its category only, preserves a flower 12 m outside the 4 m brush and leaves the
other types unchanged. Raised/floating procedural plants are tested by XZ roots. Repeated dabs
before recomposition do not mistake stale authored instances for procedural sources. One stroke
undo/redo, Esc cancellation, no-op source removal and JSON reload after a height change pass.
The preview check also covers clearing the held object via Cursore and retaining an empty hand
across all five category switches. The category check took 16 ms in this run (CPU fixture timing,
not a frame-time comparison). A Release build also passed without warnings. No game was launched
for visual/FPS verification: the user closed Alone for the checks, then reopened it before the
planned capture, so no second instance was started. Native input and the new HUD layout remain
to be judged in use.

## Object placement previews and modifier wheels (16 October 2026)

Builds passed without warnings and all 26 headless checks passed, including the actual private
placement-template/scroll handlers on a headless game. Checks cover preview visibility on terrain,
following the cursor position, hiding with no terrain hit/menu/focus loss/look capture, Alt scale
up/down, Ctrl yaw, unchanged document/history during hover, exact template/placement equality,
lotus water height, reset on object-kind changes and patch scale inheritance.

One bounded Release GPU launch, 1280×720, no vsync, saves disabled, produced an inspected frame
at 24 s (`/tmp/alone-editor-preview-000.png`): the selected catalog rock is visible at its terrain
hit with its preview frame, before the scripted placement. Median 140 FPS (133–141, 16 samples
after dropping four warm-up samples); this is an observation, not a baseline comparison.
The timed workflow stopped at 28 s with an assertion: it compared the snapshot taken ten seconds
earlier, while normal editing input was still enabled. The frame shows an authored rock and
dirty document already present alongside the separate preview. The assertion now compares
immediately before/after the wheel handler so intervening clicks do not affect it. This final
debug-check change was built/headless-checked, without another game launch. The enlarged/rotated
and plant-preview frames were not acquired; native modifier-wheel input was not tested by hand.
Log: `/tmp/alone-editor-preview.log`. No player save or authored map file was written.

## Sparser editor patches (16 October 2026)

The user found patches too dense. Default count is 8 instead of 24; continuous stamps use actual
centre distances of at least 1.1 radii rather than 0.65-radius grid cells. Plant separation now
depends on type/scale and includes neighbouring authored plants from previous commands.
`dotnet build` passed without warnings; all 25 checks passed. Extended landscape checks measure
at least 1.2 m between variable-scale flower clumps, including overlapping 100-plant patches,
and 6.48 m between unit-scale Indaco trees, including a subsequent 120-tree request on the same
area that correctly places fewer than requested. Deterministic 30/70 quotas still yield 100
flowers in the original 20 m test radius. Existing saved plants are unchanged. These are CPU
placement measurements; no graphical launch, manual visual judgement or FPS comparison was made.

## Editor keyboard travel fix (16 October 2026)

The user reported WASD disappearing after editing. Travel was gated by mouse capture, which
right-button release/menu/focus changes deliberately disable. WASD now travels with a free
pointer too; right mouse retains looking and Q/E elevation. Slider polling also closes a gesture
if its release event was missed. `dotnet build` passed without warnings and all 25 checks passed.
The new regression check invokes the actual `Game.MoveEditorCamera` handler on a headless game
with a controlled keyboard: twelve gesture/release cycles keep each WASD direction moving 2.4 m
per 0.1 s; menu/focus restoration resumes movement, Ctrl/Cmd shortcuts stay still, Q/E elevation
requires look capture, Shift gives 7.2 m per 0.1 s, and intro/active drags suppress travel.
No GPU launch, FPS comparison or hardware keyboard interaction was performed for this input fix.

## Landscape editor tools (`Editor`, 16 October 2026, Apple M1)

Debug/Release builds passed without warnings; all 24 headless checks passed, including four
editor checks for sculpting/gesture undo/cancel, immutable terrain snapshots, path paint/erase,
deterministic mixed quotas, ground anchoring, complete map persistence and authored herd ranges.
One bounded Release launch at 1280×720, no vsync, fresh scratch map, completed the six-stage
GPU workflow with exit code 0. Six PNGs at 24/34/44/54/64/74 s were inspected: sculpted hill and
water-filled basin; painted path and mixed-flower preview library; pig/chick groups with markers;
character playtest; restored landscape with all three group labels; original player restored.
The workflow selected and dragged an authored tree through shared viewport input handlers,
undid/redid the drag, saved/reloaded objects/terrain/paths, and discarded test-only gathering.
It also preserved the original gathered state with world saving disabled. No player save changed.

After discarding the first four half-second FPS samples in each phase: hill/basin overview median
145 (139–146), library/tree view 163 (156–164), animal view 149 (147–150), playtest 166 (165–167),
restored overview 144 (143–145), restored game 166 (163–167). These are observations across
different views, not a before/after regression comparison; the single-launch rule precluded a
second baseline launch. Files: `/tmp/alone-editor-landscape-000.png` through `-005.png`,
`/tmp/alone-editor-landscape-20261016.json`, `/tmp/alone-editor-landscape.log`.
Hardware mouse/keyboard interaction, every catalog entry, other window sizes/seeds and a live
continuous brush stroke were not tried by hand. The automated checks exercise brush commands
and shared drag handlers. A final selection-reference refresh after terrain changes was checked
by compilation/headless checks after this launch. Water still uses its existing global level;
no raised water or river flow is claimed.

## First map editor (`Editor`, 16 October 2026, Apple M1)

Release, 2560×1440, no vsync, seed 1337, noon. A bounded automated run inserted a tree and rock
near the actual prairie spawn, transformed the tree, saved/reloaded the map, selected the tree
through the viewport, started a disposable playtest, gathered the tree there, returned to editing
and verified the tree was restored, then restored the original player and world (also with world
saving disabled). Exit code 0, four captures at 24/34/44/54 s inspected. Map and log stayed in
`/tmp/alone-editor-cycle-map.json` and `/tmp/alone-editor-cycle.log`; no player's save was touched.
After discarding the first four half-second samples of each phase: editor median 64 FPS (60–66),
playtest 69 (62–69), restored editor 64 (63–65), restored game 69 (62–70). These are observations,
not a comparison with the previous commit: no matching baseline was run. Physical mouse clicks
and held-key navigation were not driven; menu/input logic and picking math have headless coverage,
and the GPU smoke check calls the editor commands directly.

The first graphical acquisition verified only the editor: `Screenshot.Step` still capped intervals
at 1 s, so it closed at 28 s before the playtest. Increased the explicit debug interval limit to
60 s and completed the workflow in the second run. No further game launches were made.

## Simple contact combat (`Editor`, 17 October 2026, Apple M1)

Replaced the rejected guard/dodge/combo system with contact damage and one complete sword
stroke per click. Final Debug/Release builds passed with no warnings/errors; all 34 headless
checks passed. Sword input was exercised at 144/60/20/10 Hz, with short taps, hold, spam,
disabled/reset input and long frames: 60 clicks over 3 s produced four complete 0.85 s strokes,
one impact per stroke at 0.34 s. The integrated 15 s three-enemy scenario produced 17 valid
sword impacts, one damaging touch, one death and engagement of the next enemy. Other checks
cover immediate contact, 1.25 s damage spacing, height separation, guaranteed forward hits,
recoil and ten-hit death. Temple generation and editor checks remain passing.

One bounded Release GPU launch (`ALONE_COMBAT_CHECK=1`, saves/maps disabled, no vsync)
completed with exit 0 and 96 frames at `/tmp/alone-simple-combat-000.png` through `-095.png`;
log `/tmp/alone-simple-combat.log`. Scripted rapid taps, one long hold and separate first-person
clicks exercised the normal host path. Minimum accepted start spacing was 0.876 s, the hold
produced one stroke, and renderer/timer progress agreed at every logged impact (three decimal
places). Ten hits killed the enemy; idle time during the hold also allowed it to kill the player,
with the usual fade/revival, rather than hiding incoming damage in the test. Capture-phase FPS
median 57 (49–62): no matched baseline, so no performance delta is claimed.

The captured horizontal clip revealed a poor visual match: it crossed early and then held the
blade to the side. Offline sampling of the actual GLB hand-slot transforms located its crossing
near 20% and the diagonal clip's near 40%. The final change uses the complete 1 s diagonal clip
over 0.85 s, with impact at 0.34 s, and passed the builds/checks above. This last clip substitution
was not recaptured in game, respecting the one-launch rule. Hardware mouse interaction, final
subjective feel, other heroes/platforms and low-FPS graphical animation were not manually tried.

## Animated skeleton strikes, recoil and automatic lock (`Editor`, 17 October 2026)

Debug/Release builds passed with no warnings/errors; all 35 headless checks passed. Contact now
starts an enemy sword stroke, with one damage event at 0.34 s. Checks cover interruption by a
player hit, walking out of range, height separation, cooldown and a single active attacker.
The 15 s integrated pressure check landed 12 player blows, killed one skeleton and engaged the
next without taking damage. Knockback travelled 2.4 m in 0.5 s at 144/60/10 Hz and with 0.3/1 s
frames, with a 0.65 m hop, no initial teleport and no residual lift. A fatal hit with a long frame
was stopped by a wall. Lock checks cover acquisition behind the player, persistence through
recoil, nearer competing enemies, release at distance/height/death, and target replacement.

One interactive Release launch on Apple M1 used `ALONE_COMBAT_START=1`, night, sword in hand,
saves/maps disabled, no vsync and a one-hour process bound. The same window was left available
for play after capture and later closed normally (exit 0) before the final response; no second
instance or subsequent build was started. `ALONE_SHOT_KEEP_OPEN=1` completed exactly
40 captures, `/tmp/alone-lock-combat-000.png` through `-039.png`, at game times 9.014–20.558 s,
then stopped writing while the same game continued. Frames 001/004/008 were inspected: night
temple clearing, three nearby skeletons, gold target brackets, sword follow-through and damage
flash. Nine enemy impacts followed their logged animation starts by 0.347–0.366 s. The stationary
player naturally died/revived during this idle capture; no debug invulnerability was added.
Capture-phase FPS: 23 samples, median 51, range 47–56. There is no matched baseline, so these
numbers do not establish a regression. Log: `/tmp/alone-lock-combat.log`.

The graphical run did not automate player attacks or movement: player recoil and target
switching were checked headlessly, not claimed as hardware-input verification. CUA could not
attach to this .NET window by either `Alone` or `dotnet`; framebuffer captures were used.
Other platforms, seeds and subjective play feel remain unverified.

## Charged varied strokes, soft aim and empty clearings (`Editor`, 17 October 2026)

Debug/Release builds passed with no warnings/errors; all 36 headless checks passed. Sword tests
cover hold/release, 0–100% saturation and proportional damage, three styles, cancelled/disabled
input, short taps and one impact at 144/60/20/10 Hz. Sixty taps over 3 s gave three complete
gestures without restarts or queued attacks. A 1.2 s hold through the real combat rules dealt
one three-damage impact, produced flight, face-up knockdown, get-up and renewed chase, with the
player still alive. Normal taps every 1.1 s over 15 s landed 14 hits, killed one foe and engaged
the next, with four incoming hits (20 health remaining). Assistance reselects the nearest foe
within 2.7 m on release only, with no retained target. Recoil/wall/long-frame and interrupted
attack checks remain passing. Three seeds retained 19/18/17 trail clearings with zero pieces
or invisible platforms; editor/terrain checks also pass.

One Release Apple M1 launch used night, disabled saves/maps, sword in hand, no vsync,
`ALONE_COMBAT_CHECK=preview`, `ALONE_SHOT_KEEP_OPEN=1`, and a one-hour process bound. It captured
56 frames at 9.010–24.863 s in `/tmp/alone-charged-combat-000.png` through `-055.png`;
log `/tmp/alone-charged-combat.log`. Frames 014/017/020/023 were inspected: empty clearing,
FORZA 80% bar, heavy impact, skeleton lying on its back, and getting upright with weapon/shield.
Native log: full-power overhead start 14.054 s, hit/KnockedDown 14.640, GettingUp 16.085,
renewed enemy attack 17.501. Diagonal/horizontal/overhead player impacts matched renderer and
logic progress at all logged landings. The idle/rapid-tap portion allowed normal death/revival;
the finite preview then restored full health, three fresh foes and manual control in the same
window. Further real input after the handoff was not automated or judged as a controlled test.

During capture, 31 FPS samples had median 54, range 39–58. No matched baseline (single-launch
rule), so no performance delta is claimed. No new shader/render pass was added; temple mesh,
atlas allocation and its visible/shadow passes were removed. No build or second game instance
was started after the interactive launch. Full hardware control, every first-person variant,
other platforms and subjective play feel were not exhaustively verified.

## Responsive hit-confirmed sword rhythm (`Editor`, 17 October 2026)

Debug/Release builds passed without warnings/errors; all 37 headless checks passed. Base player
rate 1.2x gives the first diagonal 0.708 s. A confirmed hit grants a nonstacking 1.6x next-stroke
rate for 1.25 s: the following horizontal takes 0.625 s instead of its base 0.833 s (25% shorter).
Checks cover misses/expiry/reset, a single recovery click, charging through recovery, input at
the buffer boundary at 144/60/20/10 Hz, 12 consecutive bounded strokes with one impact each,
and no current-gesture restart when hit confirmation arrives. The 15 s integrated normal-click
scenario landed 14 hits, killed one enemy, engaged the next and took one incoming hit. Charged
knockdown/get-up and all existing world/editor checks still pass.

One Apple M1 Release launch used the finite night practice preview, disabled saves/maps, no
vsync, a one-hour process bound and keep-open screenshots. Exactly 56 frames at 9.016–26.938 s
were written to `/tmp/alone-rhythm-combat-000.png` through `-055.png`; log
`/tmp/alone-rhythm-combat.log`. Frames 003/013 were inspected; charging shows only the bar,
without FORZA or percentage. Native log: first diagonal rate 1.2/duration 0.71 s at 8.758,
confirmed hit 9.073, next horizontal rate 1.6/duration 0.63 s at 9.497; subsequent successful
strokes stayed capped at 1.6. The charged strike after waiting returned to 1.2. Every logged
player impact had identical renderer/logic progress to three decimals. Knockdown/get-up and
manual-control handoff completed; the same instance was left open, with no subsequent build
or second game launch. No new render pass was added and charge-label text drawing was removed.

Capture FPS: 35 samples, median 55, range 43–59. No matching baseline, so no performance delta
is claimed. Scripted input and sampled frames do not certify subjective hardware-input feel;
other platforms and every first-person style were not exhaustively verified.
