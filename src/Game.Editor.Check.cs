using System.Numerics;
using Alone.World;

namespace Alone;

public sealed partial class Game
{
    // Optional single-launch GPU smoke check: editor at 24 s, playtest at 34 s, restored editor
    // at 44 s, original game at 54 s. Use a scratch ALONE_MAP and ALONE_SAVE=none.
    private static readonly bool EditorCheck = Environment.GetEnvironmentVariable("ALONE_EDITOR_CHECK") == "1";
    private int _editorCheckStep;
    private MapObject? _editorCheckTree;

    private void RunEditorCheck()
    {
        if (!EditorCheck || !IntroOver) return;
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException("EDITOR CHECK: " + message); }
        if (_editorCheckStep == 0 && _shotClock >= 20)
        {
            Check(_editing, "l'editor non e' aperto");
            _gameTimeOfDay = _dayCycle.TimeOfDay;
            // Also prove restoration when disk saving is off: the in-memory game still matters.
            _save.Options.SaveWorld = false;
            _gameWorld!.Gathered.Add(new GatheredSave(424242f, 0f, 424242f));
            var spawn = _spawn ??= FindSpawn();
            var at = new Vector3(spawn.X + 12f, 0f, spawn.Y + 7f);
            at.Y = _terrainField.Height(at.X, at.Z);
            Check(at.Y > TerrainField.WaterLevel, "area di prova sommersa");
            _selected = _map.Add(new MapObject(0, MapObjectKind.Tree, 0, at, Vector3.One));
            _map.Add(new MapObject(0, MapObjectKind.Stone, 2, at + new Vector3(4f, 0.1f, 0f), new(1.5f, 0.8f, 1.2f)));
            ApplyMap();
            EditorTransformSelection(0.3f, 1.1f);
            _editorCheckTree = _selected;
            _map.SetSpawn(new Vector3(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y));
            ApplyMap();
            FrameSelection();
            Check(SaveMap(), "salvataggio fallito");
            var reload = MapStorage.Load(_map.Seed, MapStorage.PathFor(_map.Seed));
            Check(reload.Snapshot.Document(_map.Seed).Objects.SequenceEqual(_map.Snapshot.Document(_map.Seed).Objects), "file riletto diverso");
            Console.WriteLine("EDITOR CHECK: oggetti inseriti, trasformati, salvati e riletti.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 1 && _shotClock >= 30)
        {
            Check(_treeField.All.Contains(_editorCheckTree!.Tree), "albero non caricato");
            var center = Vector3.Transform((EditorBounds(_editorCheckTree).Low + EditorBounds(_editorCheckTree).High) / 2f, EditorTransform(_editorCheckTree));
            var picked = PickEditorObject(Vector3.Normalize(center - _editorCamera.Position), null);
            Check(picked?.Id == _editorCheckTree.Id, "selezione attraverso il viewport fallita");
            TestMap();
            Check(!_editing && _editorSession, "prova non avviata");
            Console.WriteLine("EDITOR CHECK: selezione dal viewport e avvio della prova riusciti.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 2 && _shotClock >= 40)
        {
            Check(_treeField.All.Contains(_editorCheckTree!.Tree), "albero mancante nella prova");
            _treeField.Gather(_editorCheckTree.Tree);
            Check(!_treeField.All.Contains(_editorCheckTree.Tree), "albero non abbattuto nella prova");
            ReturnToEditor();
            _selected = _editorCheckTree;
            Console.WriteLine("EDITOR CHECK: albero abbattuto solo nella prova, ritorno all'editor.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 3 && _shotClock >= 50)
        {
            Check(_treeField.All.Contains(_editorCheckTree!.Tree), "l'albero della mappa non e' stato ripristinato");
            Check(!_treeField.SaveGathered().Contains(_editorCheckTree.Position), "la prova ha contaminato le modifiche del giocatore");
            Check(EndEditor() && !_editorSession && ReferenceEquals(_player, _gamePlayer), "partita originale non ripristinata");
            Check(_treeField.SaveGathered().Contains(new Vector3(424242f, 0f, 424242f)), "stato originale perso con salvataggio disattivato");
            Console.WriteLine("EDITOR CHECK: mappa intatta e partita originale ripristinata. Tutto ok.");
            _editorCheckStep++;
        }
    }
}
