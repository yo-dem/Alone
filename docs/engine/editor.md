# Map editor (`Editor` branch, 16 October 2026)

The first experiment authors a layer over the existing procedural landscape. The terrain and
footpath are unchanged; sculpting and drawing paths are later work. `World/MapEditor.cs` owns
the document, immutable indexed snapshots, commands, 128 undo states and redo; it knows nothing
of input or GL. `EditorCamera.cs` owns free flight, screen rays, ray/box and ray/terrain tests.
`Game.Editor.cs` connects these to the game and draws a clickable HUD, using existing assets.

## Use

Esc → **Editor mappa** (arrows/Tab, Enter). The pointer stays free; hold the right mouse button
to look and fly with WASD, Q/E down/up, Shift faster, wheel to change speed (2–180 m/s, initially
24). Release the button to select with a left click. Picking uses oriented model bounds (the
tree's LOD-1 bounds, normalized stone bounds), within 180 m and before terrain; it is approximate
around gaps in a canopy or an irregular rock. Trees with trunks, including palms and shrubs,
and rocks can be selected; flowers are not editable in this first experiment.

The left panel selects, moves (G then click dry ground), duplicates (Ctrl/Cmd+D, then click to
place), deletes (Delete/Backspace), rotates (Q/E without right mouse, 15° per command), scales
(panel buttons, ×1.1 or /1.1), and frames an object (F). The library chooses among the 16 tree
styles and ten existing KayKit rocks: choose a model, then click dry terrain. Spawn placement
also requires dry terrain. Undo is Ctrl/Cmd+Z, redo Ctrl/Cmd+Y or Shift+Ctrl/Cmd+Z. A pale green
screen-space box marks the selected bounds. Framebuffer/window ratios are used for Retina
pointer picking; the editor HUD scales independently of the game's HUD.

**Salva** or Ctrl/Cmd+S saves the map (the game's screenshot shortcut is intercepted only in the
editor). Dirty maps autosave every 20 s, when entering a test, leaving the editor, and closing.
**Prova / F5** starts a disposable runtime from the authored spawn (otherwise the usual spawn).
F5 or Esc → Editor mappa returns to editing at the retained camera position. **Torna al gioco**
saves the map and restores the original player's runtime state. The player's save is captured
before entering the editor; tests do not write their damage, picked fruit, gathered trees,
health or equipment to it. Runtime trees, grass, blocks, fruit and creatures are reset between
modes; terrain chunks, rock models, tree meshes and the terrain maps stay allocated. A replacement
tree field invalidates the instance sorter even if the field's version happens to match.
The original runtime world is also captured independently of the disk-saving setting, so leaving
the editor restores it even when world saving was disabled.

## Persistence and composition

Each seed has a separate `ApplicationData/Alone/mappe/mappa-{seed}.json`. `ALONE_MAP=path` uses
a scratch file, `ALONE_MAP=none` disables persistence, and `ALONE_SAVE=none` also disables map
persistence unless an explicit `ALONE_MAP` path is supplied. `MapDocument` stores format 1,
generator revision 1, seed, hidden procedural sources (kind, exact position, variant), authored
instances with positive document-local IDs, and an optional spawn. JSON includes vector fields;
readonly conversion properties are excluded. Atomic temporary-file replacement retains the old
file on a failed write. Unknown versions, wrong seeds, duplicate/invalid IDs, invalid models or
nonfinite/invalid transforms are rejected; an unreadable map is reported and cannot be edited or
overwritten by the fallback world. The authored layer loads in normal play too, independently
of the setting for saving player changes.

A generated instance has ID zero only while being edited. Moving, rotating or scaling it hides
its original source and inserts an authored instance. Deleting that replacement keeps the original
source hidden. Undo/redo restores whole immutable snapshots; editing after undo clears redo.
Snapshots index additions in 32 m tree / 48 m rock cells, so generation does not scan all authored
objects. `TreeField` retains natural arrays separately, composes affected loaded cells on changes,
and composes worker results with the latest snapshot on arrival. Eviction removes only runtime
arrays. `Stones.In` applies removals and additions before `StoneRenderer` bakes a cell; edits evict
affected stone meshes and their immediate neighbours (natural clusters may cross a cell edge).

## Verification

The headless checks cover composition across negative coordinates and cell borders, stable
authored IDs, deletion after moving, immutable snapshots, undo/redo and saved-state tracking,
JSON round trips and seed/transform rejection, async tree arrival and fresh playtest state,
camera rays and terrain hits. `Game.Editor.Check.cs` adds an opt-in GPU smoke check:
`ALONE_EDITOR=1 ALONE_EDITOR_CHECK=1 ALONE_SAVE=none ALONE_MAP=/tmp/<fresh-name>.json`,
with four frames at 24/34/44/54 s (`ALONE_SHOT_AT=24 ALONE_SHOT_FRAMES=4 ALONE_SHOT_STEP=10`),
and a timeout. It inserts and transforms objects, rereads the saved document, picks through the
viewport, starts a test, gathers a tree only there, and verifies restoration of map and original
player. It never runs without its environment flag. Use a fresh scratch map for each run.
