# CLAUDE.md

Guidance for Claude Code in this repository. Keep this file short: it is read in full at every session. It holds only what every task needs; how each part works is in `docs/engine/` (read the one file for the area you touch, and update it with your change).

The user's standing rules and tastes (reply in Italian, commit after every task but never push, how to test, what must not be proposed again) are in MEMORIA.md; the full record of their requests and verdicts is in `docs/decisioni/` (one file per area, not loaded: read the area's file before touching anything they have already seen):

@MEMORIA.md

## Project

Alone: an exploration and survival game with smooth, dreamlike, cosmic landscapes (violet/indigo/magenta, bioluminescence, a galaxy in the night sky; hay and olive meadows by day), in C# / .NET 10 with Silk.NET 2.23 (windowing, input, OpenGL). One procedural world from a seed, five biomes that blend (desert, prairie, hills, islands, snow), terrain of soft slopes (on the `TestPersona` branch; elsewhere 2 m tiles in 0.5 m steps), 1 m building blocks (none in the world on `TestPersona`: no rock spires), a 15-minute day (7.5 of daylight, 7.5 of night; 30 until 6 November 2026). Units are metres; Y is up. It targets Windows, Linux and macOS: keep the GL context at **3.3 core + forward-compatible** and avoid platform-specific APIs. In-game strings and `docs/CARATTERISTICHE.md` are in Italian; code, comments and these docs in English.

Where it is going (survival, creatures of light, ancient wrecks, co-op up to 8) is in `docs/DESIGN.md` (Italian). Stage 1 exists in a minimal form (health, fruit eaten off the ground, death; the kitten carries nothing) and stage 2 was tried and set aside (block walkers at night: out of the game since 8 October 2026, code kept, `ALONE_WALKERS=1` brings them back). The earlier history is in the repository yo-dem/Mine.

## Projects

`Alone.csproj` (root) is the game: the host round the world (`src/Game*.cs`, `Menu.cs`, `Program.cs`) and the world itself in `src/World/` (simulation, no GL, window or input) and `src/Rendering/` (drawing). `tests/Alone.Checks` references the game. A new file goes under `src/World` or `src/Rendering`.

## Commands

```
dotnet build                               # debug build
dotnet run -c Release                      # play
dotnet run --project tests/Alone.Checks    # headless checks (~6 s); run them before committing
ALONE_SAVE=none ALONE_CHECK=groundmap dotnet bin/Debug/net10.0/Alone.dll   # GPU ground map vs its C# mirror
dotnet publish -c Release -r <win-x64|linux-x64|osx-arm64> --self-contained -p:PublishSingleFile=true
```

To see a change: `ALONE_SAVE=none ALONE_SHOT=file.png ALONE_SHOT_AT=16` saves a frame and quits (the opening lasts ~8 s; earlier frames are black); `ALONE_FPS_LOG=1 ALONE_NO_VSYNC=1` to measure; `ALONE_POS=x,z ALONE_HEIGHT=m ALONE_YAW= ALONE_PITCH= ALONE_TIME=0.5` to place the view. Every debug variable, the test views and the reference frame rates: `docs/engine/debugging.md`.

## Where things are

| Area | Code | Read first |
|---|---|---|
| Window, update order, input, saving (the game round the world) | `src/Game*.cs` | `docs/engine/gameplay.md` |
| The world built from the seed, and the frame's passes, glass, lights, uniforms | `Rendering/WorldScene.cs`, `WorldScene.Render.cs` | `docs/engine/rendering.md` |
| The game's camera and what it adds to a frame (character, held tools) | `src/Game.Render.cs` | `rendering.md` |
| Opening title and HUD | `src/Game.Hud.cs`, `Rendering/TitleCard.cs`, `Rendering/Hud.cs` | `gameplay.md` |
| The minimap top left (cells of the world from the seed on the thread pool, what was explored; the big map on M taken out on 7 November 2026) | `World/WorldMap.cs`, `src/Game.Map.cs`, `Rendering/MapRenderer.cs` | `gameplay.md` |
| Menu (state and keys; returns a `MenuAction`) | `src/Menu.cs` | `gameplay.md` |
| Eating ground food, breaking trees and blocks (axe, pickaxe, sword; the bar), chips | `src/Interaction.cs`, `World/Fruits.cs`, `World/Debris.cs` | `gameplay.md` |
| Movement, swimming, falls | `src/Player.cs` | `gameplay.md` |
| The playable character (branch `KayKit`: the hooded rogue of KayKit Adventurers, a model with a skeleton skinned on the CPU) and the third-person camera | `Rendering/SkinnedAnimalRenderer.cs`, `src/Game.Render.cs` | `rendering.md`, `gameplay.md` |
| What is held and collected: the column of 5 places on the left (keys 1-5, the wheel: any thing on any place: the bow alone at a new game, the other tools and an apple in the first tower's wardrobe, a torch in the bag: `Item.Torch`, lit when in the hand, held out with the left button it lights the torches of towers, houses and posts, the right button puts them out with anything in the hand, `Building.SetTorch`) and the bag of 20 (TAB, "BORSA" on screen; E is the action key: doors, lamps, the game going on; moved with clicks: halves and ones with the right button, heaps of 100, thrown to the ground out of the bag, `World/Dropped`); the lantern in the left hand (F); the left button strikes. Their models | `World/Carried.cs`, `World/Belongings.cs`, `src/Game.Bag.cs`, `Rendering/StaticModel.cs` | `gameplay.md` |
| The bow and its arrows | `World/BowDraw.cs`, `Arrows.cs`, `src/Game.Bow.cs` | `gameplay.md` |
| Health, fruit, death | `World/Vitals.cs`, `World/Fruits.cs` | `gameplay.md` |
| Material IDs, world blocks and shapes (`BlockShape`), chips and crumbs, save file | `World/Resources.cs`, `Blocks.cs`, `Debris.cs`, `SaveGame.cs` | `gameplay.md`, `world.md` |
| La Torre and the towers of the world (five kinds, variations from the seed, one per square of 800 m by the paths, drawn when near; their furniture KayKit models: `Building.Furniture`, `PropRenderer`) | `World/Tower.cs`, `World/TowerField.cs`, `World/Building.cs`, `Rendering/WorldScene.cs` (`StreamTowers`), `Rendering/PropRenderer.cs` | `docs/engine/world.md` |
| The houses in the tower's style (`DwellingPlan`: one or two storeys, veranda; `DwellingDetail`: chimney, shutters, canopy, woodpile, barrels) and the hamlet under La Torre along its lane and two alleys off it (`HamletRule.Alleys`), walled round (`Tower.Enclose`, `World/TowerWalls.cs`), a narrower footpath like the world's (`Dwelling.Hamlet`, `WorldScene.Homes`); a house or two by every tower of the world (`TowerField.Settlement`, `HamletRule`) | `World/Dwelling.cs`, `World/Cobbled.cs`, `World/Stones.cs` | `docs/engine/world.md` |
| Procedural trails to empty clearings; inactive architecture helpers | `World/AncientWorld.cs`, `Structures.cs`, `Rendering/StructureRenderer.cs`, `StonePictures.cs` | `docs/engine/world.md`, `rendering.md` |
| The buildings: "La Torre" near the start (from the user's photograph), "La Casa" and "La Casetta" (from his picture) beside it, out of the world for now (`WorldScene.HousesOn`); what they share (frame, door and lamp on the action key E, dim room, yard, site), their pieces, their pictures | `World/Building.cs`, `Tower.cs`, `House.cs`, `Cottage.cs`, `World/Structures.cs`, `Rendering/StructureRenderer.cs`, `StonePictures.cs` | `docs/engine/world.md` |
| Terrain shape, biomes, ground colours; the climate of the heights and the mountains that every living thing follows (`TerrainField.Cool`); the footpath; loose stones | `World/TerrainField.cs`, `GroundMaterials.cs`, `World/Trail.cs`, `Stones.cs`, `Rendering/TrailMap.cs`, `StoneRenderer.cs` | `docs/engine/world.md` |
| Inactive village test helpers/assets (houses removed from the world) | `World/Village.cs`, `Rendering/BuildingKit.cs`, `KitAtlas.cs`, `VillageRenderer.cs` | `docs/engine/world.md` |
| Blocks drawn: materials' pictures, the block shader | `Rendering/BlockRenderer.cs`, `BlockPatterns.cs`, `BlockAtlas.cs` | `rendering.md` |
| Terrain, shaders, sky, clouds, shadows, post | `Rendering/TerrainRenderer.cs`, `TerrainShaders.cs`, `SkyRenderer.cs`, `ShadowMap.cs`, `PostProcess.cs` | `rendering.md` |
| Water, ripples, sea floor map | `Rendering/WaterRenderer.cs`, `RippleSim.cs`, `SeaFloorMap.cs` (shader in `TerrainShaders`) | `docs/engine/water.md` |
| Grass, trees, flowers | `Rendering/GrassRenderer.cs`, `TreeModels.cs`, `TreeRenderer.cs`, `World/TreeField.cs` | `docs/engine/vegetation.md` |
| Butterflies, birds, fish, pigs, rabbits and chicks (herds: `Pigs` with a `Kind`); the kraft chickens, out of the game unless `WorldScene.KraftOn` is set | `World/Creatures.cs`, `Chickens.cs`, `Pigs.cs`, `Rendering/CreatureRenderer.cs`, `ChickenRenderer.cs`, `KenneyPetRenderer.cs` | `docs/engine/creatures.md` |
| La Torre's two skeletons at the door and their password (lines over the head, answers on 1-3) | `World/Gatekeepers.cs`, `src/Game.Skeletons.cs` | `gameplay.md` |
| Skeleton sword attacks, charged strokes, knockdown/get-up | `World/Skeletons.cs`, `SwordSwing.cs`, `src/Game.Skeletons.cs`, `Rendering/SkinnedAnimalRenderer.cs` | `docs/engine/creatures.md`, `gameplay.md` |
| Walkers of the night (block figures that attack; off unless the constant `Game.WalkersOn` is set) | `World/Walkers.cs` (drawn as cubes by `CubeRenderer`) | `docs/engine/creatures.md` |
| Rain, snow, storms, motes, day cycle; footprints in the snow; the smoke of hearths lit | `World/Weather.cs`, `DayCycle.cs`, `Footprints.cs`, `Rendering/RainRenderer.cs`, `SnowRenderer.cs`, `MoteRenderer.cs`, `FootprintRenderer.cs`, `SmokeRenderer.cs` | `docs/engine/weather.md`, `rendering.md` |
| Headless checks | `tests/Alone.Checks/Program.cs` | `debugging.md` |

(`src/` is implied for `World/` and `Rendering/`.) The docs' paragraphs are dense: grep them for the class or constant you need rather than reading a whole file. `docs/engine/verification.md` logs past measurements.

## The frame

Update (`Game.OnUpdate`, skipped while the menu is open): `Player.Update` → `UpdateVitals` → `DayCycle`, `Weather` → `TreeField.Update` and collisions → terrain, tree and grass renderers' `Update` → creatures, chickens, pigs, walkers → the blows of the left button (`Interaction.Blow` when a blow of the pickaxe lands) → `Interaction.Update` (eating fruit where it lies) → `Debris.Update` (chips) → blocks.

Render (`Game.OnRender` asks `WorldScene.Render` with a `WorldScene.Frame`: camera, and the host's own casters, actors and light): shadow map (terrain, trees, blocks, chickens, the host's casters, stones, pigs) → `PostProcess.BeginScene` (HDR) → trees → grass → terrain (last of the three, so what covers it saves its shading) → footprints in the snow → creatures, chickens, pigs, the host's actors (cat, tools), blocks, cubes, ground fruit and walkers → snapshot for the water → clouds (half resolution) → sky → water → glass → motes, rain, snow, chimney smoke → sword trail and sparks → opening title → `PostProcess.Finish` (bloom, tone map) → HUD. All scene shaders output linear HDR; tone mapping lives only in the composite pass.

## Rules that are easy to break

- **C# mirrors of GLSL must stay in sync**: `GroundMaterials` ↔ `Materials` in `TerrainShaders` (biomes, temperature, grass colour and its integer hashes, rock/sand, shore damp); the grass retention and LOD distances in `GrassRenderer` ↔ `GrassVertex`; the swell's height in `WaterSwell` ↔ `WaterRenderer.SwellHeight` (the swimmer rides it). After touching the first pair run `ALONE_CHECK=groundmap`.
- **Texture units are shared between passes**: 0 shadow map, 2 cloud noise, 3 and 4 the water's colour and depth snapshot, 5 clouds, 6 sea floor, 7 indoor map, 8 ground map, 9 sky layers, 10 ripples, 11 ground hay, 12 block pictures, 13 the tower's stone pictures (`StructureRenderer.Unit`), 14 path wear, 15 the buildings' furniture (`PropRenderer`, KayKit's; the inactive village's `KitAtlas` had it). None is free: a new texture takes a new unit (two on one unit has already caused bugs twice).
- **Procedural architecture is inactive** but for the buildings near the start (`Building`: `Tower`, 26 October 2026; `House`, 27 October): `AncientWorld` generates trails and empty clearings, with no temple pieces or platforms. `Structures`/`StructureRenderer` and the village helpers remain reusable; 
- **Simulation knows nothing of drawing or devices**: `Interaction`, `Menu`, `Vitals`, `Fruits`, and everything in `World/` take no GL, window, keyboard or mouse; world changes go through `Blocks`, `TreeField`, `Debris`, `Fruits` (what the save records, and one day the network's messages). No game state in renderers.
- **Deterministic generation**: anything placed in the world comes from the seed and the position, with the project's own hashes and noises (never `HashCode` or an unseeded `Random`); only the player's changes are stored.
- `System.Numerics` matrices are row-vector and uploaded untransposed: the combined matrix is `view * projection`, shaders compute `uViewProj * vec4(pos, 1)`. Projections map depth to [0, 1] in NDC (`ShadowMap.DepthBias` accounts for it).
- `Silk.NET.OpenGL` also defines `Shader`: files outside `Alone.Rendering` that import it need `using Shader = Alone.Rendering.Shader;`.
- Keep GLSL `pow` bases non-negative (some GPUs give NaN), and measure every new effect: performance matters, water most of all.
- **Every GLSL array index is bounded in the shader itself**: a loop over a uniform count runs to `min(count, SIZE)`, an index from `gl_VertexID`, `gl_InstanceID` or a computed value is clamped. NVIDIA cards stop on "Out Of Range Register" and the game crashes (`nvoglv64.dll`, six times from 29 October to 5 November 2026).
- Old save files do not matter, but new fields must load with defaults (the checks cover it).

## Keeping the docs

When a change alters how something works, update the matching file in `docs/engine/` in the same commit, and `docs/CARATTERISTICHE.md` (the numbered list of what the game has; the README was removed for it, 6 November 2026) when a feature is added, changed or removed (what it does, its constants, what was tried and rejected, in a sentence or two), and the area's file in `docs/decisioni/` when the user approves or rejects something (MEMORIA.md only for a permanent rule; it stays under 8 KB). Add to this file only a new area, command or rule that every session needs; never paste measurements or step-by-step history here.
