# Map editor (`Editor` branch, 16 October 2026)

**A program of its own (16 October 2026, the user's decision):** `editor/Alone.Editor.csproj`
(`dotnet run --project editor -- [--seed N | --map file.json]`), round the shared engine
(`engine/Alone.Engine.csproj`) and its `WorldScene` (see `rendering.md`); the editor inside the
game is gone (its menu entry, keys, in-process test and "Torna al gioco"). It opens the map given,
or that of the seed (standard 1337) in `Alone/maps`; its window has no menu (Esc cancels a gesture
or frees the pointer, F11 full screen). **Prova / F5** saves the map and starts the game as a
separate process with `--map <file>` (the game is copied next to the editor through a project
reference, used for nothing else): the game then plays that map's world from its seed and spawn
and writes nothing of the player's save (`Game.MapTest`); one test at a time, the editor stays
open. How it was done, in steps: 1) the engine library; 2) `WorldScene` out of `Game`, the editor
out of the game; 3) this program (`EditorApp`, the former `Game.Editor*` files as its partials,
the same field names so the headless checks drive it by reflection as before); 4) loading maps
in the game: the menu's **Carica mappa** lists `Alone/maps` (`MapStorage.All`, by file name) and
starts a new game in the world of the map chosen (its seed, spawn and edits); the save keeps
which (`SaveData.MapFile`), so the next start finds it again (if the file is gone or of another
seed, the seed's own map applies). A new game from a seed plays that seed's map, if any.

The editor authors a persistent layer over the procedural world. Untouched areas continue
procedurally; terrain sculpting, painted paths, plants and animal groups share this layer. `World/MapEditor.cs` owns
the document, immutable indexed snapshots, commands, 128 undo states and redo; it knows nothing
of input or GL. `EditorCamera.cs` owns free flight, screen rays, ray/box and ray/terrain tests.
`EditorApp.cs` is the program (window, map, frame, "Prova"), `.Tools.cs` the camera's flight,
picking and history, `.Input.cs` handles gestures and `.Hud.cs` draws the library with previews from existing meshes. `MapBrushes.cs`, `MapGrid.cs` and `MapPaths.cs`
provide brush commands, sparse immutable grids and combined natural/authored path masks.
The shared world now includes procedural temple destinations (world.md). Sculpt brushes use
`TerrainField.NaturalHeight`, including the clearing's flattening, before the authored deltas;
flatten/smooth therefore operate on the visible procedural surface. Temples are world geometry,
not library objects; sculpting under one can bury/expose its fixed seeded pieces. Erasing a
procedural path overrides its wear as before; it does not remove the temple or its tree clearing.
Path brush dabs receive `MapPaths.NaturalWear`, so erasing works on regional paths as well as
the introductory path, including before a cell has any authored path samples.
`EditorApp.Preview.cs` owns the transient placement template and modifier-wheel transforms;
`EditorPreviewRenderer` draws its mesh without inserting it into the world.
`EditorApp.Erase.cs` owns category-filtered erase strokes and cursor tool switching.

## Use

WASD flies even with the pointer free, Space rises; hold the right
mouse button to look (left and right were inverted for a moment on 16 October 2026 and put back, the user's wish), with Q/E down/up while holding it. Shift flies faster; right mouse + wheel changes speed
(2–180 m/s, initially 24). Wheel over the library scrolls its entries. Release the button to select with a left click. Picking uses oriented model bounds (the
tree's LOD-1 bounds, normalized stone bounds), within 180 m and before terrain; it is approximate
around gaps in a canopy or an irregular rock. Trees, flowers, reeds, rocks and authored animal groups can be selected. Animal labels also
select and drag the group home; individual animal picking resolves back to its group.

Three tabs occupy the left sidebar:

- **Terreno**: raise/lower, flatten and smooth. Radius (2–80 m), edge softness (0–100%) and
  strength are adjustable. Flatten samples the first click or uses a fixed elevation; basin
  and canal presets set it below the existing water. Keep left mouse down to brush continuously.
  The projected outer ring shows the radius and inner ring the solid core.
- **Oggetti**: all 16 tree styles, three palms, nine flowers including lotus, reeds, ten rocks
  and three animal groups (pigs, chicks, rabbits). Plants can be single, uniform patches or
  mixed patches. Controls set radius, count, softness and scale variation. Drag percentages or
  use +/-; other species redistribute to keep 100%. Mixes can include trees and flowers across
  categories. Largest remainders allocate exact species quotas where space/habitats permit;
  status reports incomplete patches. Lotus requires shallow water, reeds a dry shore, other
  plants dry ground. Animal groups have count and roaming-radius controls; selecting a group
  edits its settings. The editor previews their animation without frightening them.

  Patch count starts at 8 (previously 24). Root separation scales with instance size: 1.5 m for
  flower clumps, 2.5 m for reeds, 2.5–9 m for trees/shrubs from trunk size (6.48 m for Indaco at
  unit scale). A pair uses the mean of its two separations. Placement checks authored neighbours
  from earlier stamps too; already placed maps are not thinned. Continuous stamps must be at
  least 1.1 brush radii apart, measured from all previous stamp centres in the gesture; the old
  0.65-radius grid could stamp again after barely crossing a cell border. Requested count remains
  adjustable and limited by available space/habitat, so repeated passes cannot defeat spacing.
- **Sentieri**: continuous paint/erase with width (2–30 m) and softness. Erasing overrides the
  natural path too. Soil, grass and natural vegetation use the same combined mask; authored
  instances remain deliberate placements.

Choosing a library entry attaches a mesh preview to the terrain hit under the pointer, visible
only inside the game viewport, with a free pointer, focus and no menu. Leaving the viewport hides
it. **Alt + wheel** scales by ×1.1 per notch (reverse shrinks), **Ctrl/Cmd + wheel** rotates 15° per
notch; fractional wheel events work too. Alt wins if both modifiers are held. Placement scale is
bounded to 0.1–5 times the default model size and resets with yaw when the object kind changes.
Click commits exactly the preview transform. Hover/template transforms never change the document,
dirty flag, undo or autosave. Choosing an asset clears the previous world selection. The same
modifiers transform an existing selection in Select/Move mode through normal undoable commands.
Modifier wheels in the object viewport take precedence over camera speed; the library still scrolls.

Every object category has permanent **Cursore** and **Gomma** buttons with small drawn icons above
its library. Cursore clears the held preview and selection and enters Select mode, without a map
command. Cursor/eraser mode survives category switches; choosing a library asset equips it again.
Gomma shows a red ground ring and a separate radius slider (1–30 m, initially 4). Hold left mouse
and sweep to remove only the current category: Trees includes palms/shrubs, Flowers includes lotus
but excludes reeds, Reeds and Rocks are separate, Animals removes authored groups. Animal group
labels also erase their group; brushing any visible authored member erases its group even when
the home lies outside the radius. Procedural animal herds are not authored map objects.

Erase tests horizontal roots, so raised plants and floating lotus are included. It removes authored
objects plus loaded procedural plants and nearby generated rocks, preserving unrelated categories,
ground and paths. `MapEditor.RemoveAll` batches each dab into one immutable command; all dabs in a
gesture form one undo step, and Esc cancels it. Hidden procedural sources persist in the map and
retain XZ identity after terrain changes. Repeated dabs over already removed sources are no-ops;
stale loaded arrays retain their authored IDs from the applied snapshot to avoid recording them
as procedural removals before the frame's single recomposition.

Plant patches inherit the template scale, retaining random scale variation and orientations offset
by its yaw. Mixed patches preview the selected species as a sample beside the brush radius ring;
animal groups preview one adult. Rocks/plants use a transient static mesh with ordinary lighting
and depth; animals use their existing renderer. Meshes rebuild only on model/scale/rotation changes,
follow the pointer by translation, cast no shadow and are disposed on shutdown. Hover causes no
map/terrain invalidation.

Choose **Seleziona / trascina**, click and drag an object along the ground. Alt+drag changes its
height, Esc cancels the active gesture. One press-drag-release is one undo step, including
continuous patches and group sliders. Plants/rocks follow sculpted ground retaining deliberate
height offsets; lotus stays on the water. The sidebar also duplicates (Ctrl/Cmd+D), deletes
(Delete), rotates (Q/E without right mouse, 15°), scales and frames (F). G retains click-to-move.
It can set the player spawn on dry ground. Undo is Ctrl/Cmd+Z, redo Ctrl/Cmd+Y or
Shift+Ctrl/Cmd+Z. A pale green box marks selection; Retina picking uses framebuffer/window
ratios. Compact windows retain a scrollable library and essential selection controls.

Keyboard travel is independent of mouse capture: releasing right mouse, using the sidebar or
returning from a menu/focus change cannot disable WASD. Travel pauses during left-button gestures,
sliders, Ctrl/Cmd shortcuts, menus, intro and focus loss; it resumes after release. Gesture polling
ends a slider's command if the release event was missed. Q/E with a free pointer still rotate
selection rather than moving the camera vertically.

Flight speed changes only with look capture and an unmodified wheel (right mouse + wheel), never
from free-pointer scrolling over terrain, library, sliders or panel margins. Alt/Ctrl wheel input
cannot alter flight speed even during capture. The footer shows the current metres/second value.
`UpdateEditorNavigation` uses full real elapsed time for free-camera travel, while gestures and
animal/physics stepping retain the 50 ms cap. Previously, the shared capped delta reduced 24 m/s
to 12 m/s at 10 updates/second and 6 m/s at five, so heavier edits appeared to slow navigation.

**Salva** or Ctrl/Cmd+S saves the map. Dirty maps autosave every 20 s between gestures, before a
test and on closing. **Prova / F5**: see the top of this page. (Until 16 October 2026 the test ran
inside the game, swapping the player's runtime out and back, with **Torna al gioco**: gone with
the editor's move out.)

## Persistence and composition

Each seed has a separate `ApplicationData/Alone/maps/mappa-{seed}.json` (`MapStorage.Folder`; a map left in the old `Alone/mappe` is copied there the first time; `MapStorage.LoadFile` reads any map file with its own seed, `All` lists the folder). `ALONE_MAP=path` uses
a scratch file, `ALONE_MAP=none` disables persistence, and `ALONE_SAVE=none` also disables map
persistence unless an explicit `ALONE_MAP` path is supplied. `MapDocument` stores format 1,
generator revision 1, seed, hidden procedural sources (kind, XZ position, variant), authored
instances with positive document-local IDs, optional spawn, terrain deltas on a 2 m grid and
path overrides on a 1 m grid. Animal groups add count/roam settings. New arrays and group fields
have defaults, so initial-editor documents still load. Explicit path zero erases natural wear. JSON includes vector fields;
readonly conversion properties are excluded. Atomic temporary-file replacement retains the old
file on a failed write. Unknown versions, wrong seeds, duplicate/invalid IDs, invalid models or
nonfinite/invalid transforms, grids or group settings are rejected; an unreadable map is reported and cannot be edited or
overwritten by the fallback world. The authored layer loads in normal play too, independently
of the setting for saving player changes.

A generated instance has ID zero only while being edited. Moving, rotating or scaling it hides
its original source and inserts an authored instance. Deleting that replacement keeps the original
source hidden. Hidden identity ignores Y so sculpting does not resurrect deleted plants. Undo/redo restores whole immutable snapshots; editing after undo clears redo.
Snapshots index additions in 32 m tree / 48 m rock cells, so generation does not scan all authored
objects. `TreeField` retains natural arrays separately, composes affected loaded cells on changes,
and composes worker results with the latest snapshot on arrival. Eviction removes only runtime
arrays. `Stones.In` applies removals and additions before `StoneRenderer` bakes a cell; edits evict
affected stone meshes and their immediate neighbours (natural clusters may cross a cell edge).

## Terrain, paths and worker invalidation

`MapGrid` uses immutable copy-on-write 16×16 blocks. Untouched samples fall back to zero height
delta or natural path wear. `TerrainField.Capture` freezes edits for workers; `CaptureBase`
preserves seeded placement. Sculpting samples one immutable previous grid throughout each dab.
`ApplyMap` compares grids and invalidates affected terrain, grass, tree/stone cells and sea floor.
Terrain/floor/tree workers reject obsolete revisions; terrain retains its previous mesh during
rebuild. Disposed tree fields stop accepting batches. Natural trees are generated on base terrain
and reanchored at composition, preserving their seeded XZ identity; authored plants are reanchored
by brush commands. Existing shore stones follow the terrain delta since their initial bake.

`TrailMap` is a camera-centered 1024² R8 texture over 512 m on existing unit 14, recentered in 64 m
steps on a worker with revision checks. Painting uploads only the changed rectangle. Combined
masks are shared with grass/vegetation; natural path width and ground shader palette are unchanged.

Water retains the single `TerrainField.WaterLevel` (14.8 m). Lowering ground under it creates
visible basins/channels with refreshed floor depth/refraction. Raised lakes, sloping rivers,
local water levels and flow simulation are not implemented.

## Verification

Headless checks cover composition, stable IDs, rays, async arrivals, history/gesture cancel,
terrain falloff/flatten/smooth, immutable worker snapshots, deletion after sculpting, path
paint/erase including natural paths, deterministic exact patch quotas, ground anchoring,
all-layer JSON round trips/old defaults, herd counts/ranges and isolated runtime state.

`EditorApp.Check.cs` adds an opt-in single-launch GPU smoke check:
`ALONE_EDITOR_CHECK=1 ALONE_MAP=<fresh scratch file>.json dotnet editor/bin/Debug/net10.0/Alone.Editor.dll`,
four frames at 24/34/44/54 s (`ALONE_SHOT_AT=24 ALONE_SHOT_FRAMES=4 ALONE_SHOT_STEP=10`) and a timeout.
It sculpts a hill/basin, paints a path and 30/40/30 flower patch, selects/drags through the shared
viewport input handlers, checks undo/redo, places three animal groups, saves/reloads all layers
and checks the animal groups and that the map is kept. It does not drive hardware
mouse events and never runs without its environment flag. Use a fresh scratch map each run.
