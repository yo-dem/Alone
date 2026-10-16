using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

public sealed partial class Game
{
    // Optional single-launch GPU check; six captures at 24/34/44/54/64/74 seconds.
    // Use fresh scratch files, ALONE_EDITOR=1, ALONE_EDITOR_CHECK=1 and a bounded runtime.
    private static readonly bool EditorCheck = Environment.GetEnvironmentVariable("ALONE_EDITOR_CHECK") == "1";
    private int _editorCheckStep;
    private MapObject? _editorCheckTree;
    private MapSnapshot? _editorCheckMap;
    private Vector2 _editorCheckHill, _editorCheckBasin;

    private void EditorCheckOverview()
    {
        var spawn = _spawn ??= FindSpawn();
        _editorCamera.Yaw = 0f; _editorCamera.Pitch = -0.6f;
        _editorCamera.Position = new Vector3(spawn.X - 32f, _terrainField.Height(spawn.X, spawn.Y) + 47f, spawn.Y);
    }

    private void RunEditorCheck()
    {
        if (EditorPreviewCheck) { RunEditorPreviewCheck(); return; }
        if (!EditorCheck || !IntroOver) return;
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException("EDITOR CHECK: " + message); }
        if (_editorCheckStep == 0 && _shotClock >= 18)
        {
            Check(_editing, "editor chiuso");
            _gameTimeOfDay = _dayCycle.TimeOfDay;
            _save.Options.SaveWorld = false;
            _gameWorld!.Gathered.Add(new GatheredSave(424242f, 0f, 424242f));
            var spawn = _spawn ??= FindSpawn();
            _editorCheckHill = spawn + new Vector2(18, -20);
            _editorCheckBasin = spawn + new Vector2(40, 5);
            float before = _terrainField.Height(_editorCheckHill.X, _editorCheckHill.Y);
            _map.BeginGesture();
            for (int i = 0; i < 10; i++) _map.Sculpt(_terrainField, _editorCheckHill, new(18, 0.85f, 3), TerrainBrush.Raise, 1f, 0);
            for (int i = 0; i < 10; i++) _map.Sculpt(_terrainField, _editorCheckBasin, new(12, 0.7f, 8), TerrainBrush.Flatten, 0.2f, TerrainField.WaterLevel - 4);
            _map.EndGesture(); ApplyMap();
            Check(_terrainField.Height(_editorCheckHill.X, _editorCheckHill.Y) > before + 20, "collina non sollevata");
            Check(_terrainField.Height(_editorCheckBasin.X, _editorCheckBasin.Y) < TerrainField.WaterLevel, "bacino non scavato");
            _editorTab = EditorTab.Terrain; _editorTool = EditorTool.Flatten;
            _flattenFromClick = false; _flattenLevel = TerrainField.WaterLevel - 4;
            EditorCheckOverview();
            Console.WriteLine("EDITOR CHECK: collina e bacino scavati, geometria/fondale invalidati localmente.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 1 && _shotClock >= 28)
        {
            var spawn = _spawn!.Value;
            _map.BeginGesture();
            for (int i = 0; i < 54; i++) _map.PaintPath(spawn + new Vector2(i + 2, 18), new(2.5f, 0.6f, 1), false, _path.Wear);
            _map.EndGesture();
            var patchCenter = spawn + new Vector2(10, -30);
            var flowers = new[] { new MapPaletteEntry(TreeModels.VariantOf(TreeModels.Decoration.Daisies), 30), new MapPaletteEntry(TreeModels.VariantOf(TreeModels.Decoration.Tulips), 40), new MapPaletteEntry(TreeModels.VariantOf(TreeModels.Decoration.Lupins), 30) };
            var planted = _map.AddPatch(_terrainField, patchCenter, new(11, 0.5f, 1), flowers, 60);
            Check(planted.Count == 60, "macchia incompleta");
            var at = spawn + new Vector2(12, 7);
            _selected = _map.Add(new(0, MapObjectKind.Tree, 0, new(at.X, _terrainField.Height(at.X, at.Y), at.Y), Vector3.One));
            _map.Add(new(0, MapObjectKind.Stone, 2, _selected.Position + new Vector3(4f, 0.1f, 0f), new(1.5f, 0.8f, 1.2f)));
            _editorCheckTree = _selected;
            ApplyMap();
            _editorTab = EditorTab.Objects; _editorCategory = EditorCategory.Flowers;
            _patchMode = _mixedPatch = _mixInitialized = true;
            _mix.Clear(); foreach (var entry in flowers) _mix[entry.Variant] = entry.Percent;
            _libraryKind = MapObjectKind.Tree; _libraryVariant = flowers[0].Variant;
            _editorTool = EditorTool.Place;
            FrameSelection();
            Console.WriteLine("EDITOR CHECK: sentiero dipinto e macchia 30/40/30 inserita; libreria con anteprime.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 2 && _shotClock >= 38)
        {
            Check(_treeField.All.Contains(_editorCheckTree!.Tree), "albero non caricato");
            var bounds = EditorBounds(_editorCheckTree);
            var center = Vector3.Transform((bounds.Low + bounds.High) / 2f, EditorTransform(_editorCheckTree));
            var clip = Vector4.Transform(new Vector4(center, 1f), _viewProjection);
            var pixel = new Vector2((clip.X / clip.W + 1) * _window.FramebufferSize.X / 2f, (1 - clip.Y / clip.W) * _window.FramebufferSize.Y / 2f);
            _editorTool = EditorTool.Select;
            EditorLeftDown(pixel);
            Check(_selected?.Id == _editorCheckTree.Id && _map.InGesture, "selezione nel viewport fallita");
            DragEditorTo(pixel + new Vector2(170, 10), false);
            FinishEditorGesture();
            var moved = _selected!;
            Check(Vector3.Distance(moved.Position, _editorCheckTree.Position) > 0.5f, "trascinamento non sposta l'oggetto");
            Check(_map.Undo(), "undo del trascinamento fallito"); ApplyMap();
            Check(_map.Redo(), "redo del trascinamento fallito"); ApplyMap();
            _editorCheckTree = moved;
            var spawn = _spawn!.Value;
            for (int kind = 0; kind < 3; kind++)
            {
                var at = spawn + new Vector2(-5, (kind - 1) * 9);
                _map.Add(new(0, MapObjectKind.AnimalGroup, kind, new(at.X, _terrainField.Height(at.X, at.Y), at.Y), Vector3.One, Count: 5, Roam: 8));
            }
            _map.SetSpawn(new(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y));
            ApplyMap();
            _editorCheckMap = _map.Snapshot;
            _editorTab = EditorTab.Objects; _editorCategory = EditorCategory.Animals;
            _patchMode = false; _libraryKind = MapObjectKind.AnimalGroup; _libraryVariant = 0;
            _selected = _map.Snapshot.AnimalGroups.First(); FrameSelection();
            Check(SaveMap(), "salvataggio fallito");
            var loaded = MapStorage.Load(_map.Seed, MapStorage.PathFor(_map.Seed));
            var expected = _map.Snapshot.Document(_map.Seed); var actual = loaded.Snapshot.Document(_map.Seed);
            Check(expected.Objects.SequenceEqual(actual.Objects) && expected.Terrain.SequenceEqual(actual.Terrain) && expected.Paths.SequenceEqual(actual.Paths), "mappa ricaricata diversa");
            Console.WriteLine("EDITOR CHECK: selezione/trascinamento/undo/redo, tre gruppi e salvataggio completo riusciti.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 3 && _shotClock >= 48)
        {
            Check(_pigs.All.Any(p => p.GroupId > 0) && _chicks.All.Any(p => p.GroupId > 0) && _rabbits.All.Any(p => p.GroupId > 0), "gruppo animale assente");
            TestMap();
            Check(!_editing && _editorSession, "prova non avviata");
            Console.WriteLine("EDITOR CHECK: prova col personaggio avviata, animali presenti.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 4 && _shotClock >= 58)
        {
            Check(_treeField.All.Contains(_editorCheckTree!.Tree), "albero perso nella prova");
            _treeField.Gather(_editorCheckTree.Tree);
            ReturnToEditor();
            _editorTab = EditorTab.Terrain; _editorTool = EditorTool.Flatten;
            EditorCheckOverview();
            Check(ReferenceEquals(_map.Snapshot, _editorCheckMap), "la prova ha alterato la mappa");
            Console.WriteLine("EDITOR CHECK: prova scartata, collina/bacino/sentiero/gruppi conservati.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 5 && _shotClock >= 68)
        {
            Check(_treeField.All.Contains(_editorCheckTree!.Tree), "albero non ripristinato nell'editor");
            Check(EndEditor() && !_editorSession && ReferenceEquals(_player, _gamePlayer), "partita originale non ripristinata");
            Check(_treeField.SaveGathered().Contains(new Vector3(424242f, 0f, 424242f)), "modifiche del giocatore perse");
            Console.WriteLine("EDITOR CHECK: partita originale ripristinata, tutti gli strumenti verificati.");
            _editorCheckStep++;
        }
    }
}
