using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Windowing;

namespace Alone;

public sealed partial class Game
{
    private MapEditor _map = null!;
    private Stones _stoneField = null!;
    private string? _mapLoadError;
    private bool _editorSession, _editing;
    private readonly EditorCamera _editorCamera = new();
    private Player? _gamePlayer;
    private VitalsSave _gameVitals;
    private CarriedSave? _gameCarried;
    private WorldSave? _gameWorld;
    private float _gameTimeOfDay;
    private float _gameHeading;
    private MapObject? _selected;
    private enum EditorTool { Select, Move, Place, Spawn, Raise, Lower, Flatten, Smooth, Path, ErasePath, EraseObjects }
    private EditorTool _editorTool;
    private string _editorStatus = "Scegli un oggetto o aggiungine uno dalla libreria.";
    private double _mapSaveTimer;
    private readonly List<(Vector4 Box, Action Run, bool Enabled)> _editorButtons = [];
    private readonly Dictionary<int, (Vector3 Low, Vector3 High)> _editorTreeBounds = new();

    private void LoadMap()
    {
        if (_map is not null && _map.Seed == _save.Seed) return;
        _mapLoadError = null;
        try { _map = MapStorage.Load(_save.Seed, MapStorage.PathFor(_save.Seed)); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            _mapLoadError = e.Message;
            Console.Error.WriteLine($"Mappa non caricata: {e.Message}");
            _map = new MapEditor(new MapDocument { Seed = _save.Seed });
        }
    }

    private bool SaveMap()
    {
        if (_editing) FinishEditorGesture();
        if (_mapLoadError is not null) { _editorStatus = "Mappa illeggibile: file originale conservato."; return false; }
        if (!_map.Dirty) return true;
        try
        {
            bool written = MapStorage.Write(_map, MapStorage.PathFor(_map.Seed));
            _editorStatus = written ? "Mappa salvata." : "Sessione temporanea: salvataggio disattivato.";
            _mapSaveTimer = 0;
            return written || MapStorage.PathFor(_map.Seed) is null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Mappa non salvata: {e.Message}");
            _editorStatus = "Salvataggio fallito. Le modifiche restano in memoria.";
            return false;
        }
    }

    private void BeginEditor()
    {
        _menu.Close();
        if (_mapLoadError is not null)
        {
            Toast("Mappa illeggibile: " + _mapLoadError, new Vector4(1f, 0.5f, 0.5f, 1f));
            SetMouseCaptured(true);
            return;
        }
        if (_editorSession) { ReturnToEditor(); return; }
        _gameWorld = CaptureWorld();
        SaveState();
        _gamePlayer = _player;
        _gameVitals = _vitals.Save();
        _gameCarried = _carried.Save();
        _gameTimeOfDay = _dayCycle.TimeOfDay;
        _gameHeading = _catHeading;
        _editorCamera.Yaw = _player.Yaw;
        _editorCamera.Pitch = -0.55f;
        _editorCamera.Position = _player.Position - new Vector3(MathF.Cos(_player.Yaw), 0f, MathF.Sin(_player.Yaw)) * 14f + new Vector3(0f, 16f, 0f);
        _editorSession = _editing = true;
        _editorTool = EditorTool.Select;
        _selected = null;
        RebuildEditorWorld();
        SetMouseCaptured(false);
    }

    /// <summary>Discard only the runtime test, rebuilding the authored world without the player's save.</summary>
    private void RebuildEditorWorld(WorldSave? restore = null)
    {
        // Keep terrain chunks, loaded rock models and all tree meshes. Only state changed by a
        // playtest (and grass/block buffers depending on it) is replaced.
        _grass.Dispose(); _grass = new GrassRenderer(_gl, _terrainField);
        _blockRenderer.Dispose(); _blockRenderer = new BlockRenderer(_gl);
        BuildWorldState();
        if (restore is not null) RestoreWorldState(restore);
        _trees.Invalidate();
        _creatureRenderer.Update(_creatures);
        _chickenRenderer.Update(_chickens.All);
        _trail.Clear();
        _strikeMark = null; _aimedBlock = null;
        _strikeWas = -1f;
        _cat.StrikeHeld = false;
        _firstView = 0f; _orbitYaw = _orbitPitch = 0f;
        _ripplersAt = double.NegativeInfinity;
        _inWater = false;
        _dirty = false;
    }

    private void TestMap()
    {
        if (!SaveMap()) return;
        _editing = false;
        _selected = null;
        RebuildEditorWorld();
        _vitals.Reset();
        _carried.Load(_gameCarried);
        _shown = Chosen;
        _player = new Player { Yaw = _editorCamera.Yaw };
        Respawn();
        _catHeading = _player.Yaw;
        _wokeAt = double.NegativeInfinity;
        _dashing = false;
        _lastForwardTap = double.NegativeInfinity;
        SetMouseCaptured(true);
    }

    private void ReturnToEditor()
    {
        if (!_editorSession) return;
        _menu.Close();
        _editing = true;
        RebuildEditorWorld();
        _dayCycle.TimeOfDay = _gameTimeOfDay;
        _vitals.Load(_gameVitals);
        _carried.Load(_gameCarried);
        _shown = Chosen;
        _editorStatus = "Prova conclusa. La mappa originale e' intatta.";
        SetMouseCaptured(false);
    }

    private bool EndEditor()
    {
        if (!SaveMap()) return false;
        _editorSession = _editing = false;
        _menu.Close();
        RebuildEditorWorld(_gameWorld);
        _player = _gamePlayer!;
        _catHeading = _gameHeading;
        _vitals.Load(_gameVitals);
        _carried.Load(_gameCarried);
        _dayCycle.TimeOfDay = _gameTimeOfDay;
        _shown = Chosen;
        _selected = null;
        SetMouseCaptured(true);
        return true;
    }

    private void ApplyMap()
    {
        var previous = _stoneField.Map;
        var terrainArea = previous?.Terrain.Difference(_map.Snapshot.Terrain) ?? MapArea.Empty;
        var pathArea = previous?.Paths.Difference(_map.Snapshot.Paths) ?? MapArea.Empty;
        _terrainField.SetEdits(_map.Snapshot.Terrain);
        _mapPaths = new MapPaths(_path, _map.Snapshot.Paths);
        _treeField.SetMap(_map.Snapshot);
        _stoneField.Map = _map.Snapshot;
        _stoneField.Paths = _mapPaths;
        _stones.MapChanged(previous, _map.Snapshot);
        if (!terrainArea.IsEmpty)
        {
            _terrain.Invalidate(terrainArea);
            _seaFloor.Invalidate();
        }
        var surfaceArea = terrainArea.Union(pathArea);
        if (!surfaceArea.IsEmpty)
        {
            _grass.Invalidate(surfaceArea);
            _treeField.Invalidate(surfaceArea);
            _stones.Invalidate(surfaceArea);
        }
        if (!pathArea.IsEmpty) _trailMap.SetPaths(_mapPaths, pathArea.Expand(2f));
        ApplyAnimalGroups();
        if (_selected is { Id: > 0 } selected)
            _selected = _map.Snapshot.Objects.FirstOrDefault(o => o.Id == selected.Id);
        else if (_selected is { } natural && terrainArea.Contains(natural.Position.X, natural.Position.Z))
            _selected = null;
        if (_editorTool != EditorTool.EraseObjects && !(_editorTool == EditorTool.Place && _patchMode)) _editorStatus = "Modifica applicata.";
    }

    private void ApplyAnimalGroups()
    {
        var groups = _map.Snapshot.AnimalGroups.ToArray();
        _pigs.SetAuthored(groups.Where(g => g.Variant == 0));
        _chicks.SetAuthored(groups.Where(g => g.Variant == 1));
        _rabbits.SetAuthored(groups.Where(g => g.Variant == 2));
    }

    private void MoveEditorCamera(float dt)
    {
        // Keyboard travel must survive releasing look capture to use a brush or the sidebar.
        if (!_windowFocused || !IntroOver || _menu.Open || Ctrl || _leftGesture || _activeEditorSlider is not null) return;
        float axis(Key positive, Key negative) => (_keyboard.IsKeyPressed(positive) ? 1f : 0f) - (_keyboard.IsKeyPressed(negative) ? 1f : 0f);
        _editorCamera.Move(new Vector3(axis(Key.D, Key.A), _mouseCaptured ? axis(Key.E, Key.Q) : 0f, axis(Key.W, Key.S)), dt,
            _keyboard.IsKeyPressed(Key.ShiftLeft) || _keyboard.IsKeyPressed(Key.ShiftRight), _terrainField);
    }

    private void UpdateEditorNavigation(double elapsed)
    {
        UpdateEditorGesture((float)Math.Min(elapsed, 0.05));
        if (EditorPreviewCheck && _editorPreviewCheckPixel is { } pixel) _brushPoint = EditorGround(pixel);
        // Free flight has no physics integration: use real elapsed time so a slow frame loses no travel.
        MoveEditorCamera((float)elapsed);
    }

    private void UpdateEditor(float dt, double elapsed)
    {
        UpdateEditorNavigation(elapsed);
        var eye = _editorCamera.Position;
        _treeField.Update(eye);
        _trees.Update(_treeField, eye);
        _terrain.Update(eye); _grass.Update(eye); _stones.Update(eye); _seaFloor.Update(eye);
        _blockRenderer.Update(_blocks);
        _indoor.Update(_blocks, eye, _time);
        _pigs.Preview(eye, dt); _chicks.Preview(eye, dt); _rabbits.Preview(eye, dt);
        if (double.IsNaN(_loadedAt) && ((_terrain.Ready && _grass.Ready && _treeField.Ready) || Opening > LoadingMaxSeconds)) _loadedAt = Opening;
        _mapSaveTimer += elapsed;
        if (!_map.InGesture && _map.Dirty && _mapSaveTimer > AutosaveSeconds) { SaveMap(); _mapSaveTimer = 0; }
        UpdateTitle(elapsed);
    }

    private (Vector3 Low, Vector3 High) EditorBounds(MapObject o)
    {
        if (o.Kind == MapObjectKind.Stone) return (new(-0.5f), new(0.5f));
        if (o.Kind == MapObjectKind.AnimalGroup) return (new(-3f, 0f, -3f), new(3f, 2f, 3f));
        if (_editorTreeBounds.TryGetValue(o.Variant, out var bounds)) return bounds;
        var vertices = TreeModels.Build(o.Variant, 1);
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < vertices.Length; i += TreeModels.FloatsPerVertex)
        {
            var p = new Vector3(vertices[i], vertices[i + 1], vertices[i + 2]);
            low = Vector3.Min(low, p); high = Vector3.Max(high, p);
        }
        return _editorTreeBounds[o.Variant] = (low - new Vector3(0.12f), high + new Vector3(0.12f));
    }

    private static Matrix4x4 EditorTransform(MapObject o) => Matrix4x4.CreateScale(o.Scale) * Matrix4x4.CreateRotationY(o.Yaw)
        * Matrix4x4.CreateRotationX(o.Tilt) * Matrix4x4.CreateTranslation(o.Position);

    private MapObject? PickEditorObject(Vector3 ray, Vector3? ground)
    {
        Vector3 eye = _editorCamera.Position;
        float nearest = ground is { } g ? MathF.Min(180f, Vector3.Distance(eye, g) + 0.15f) : 180f;
        MapObject? best = null;
        void Test(MapObject o)
        {
            Matrix4x4.Invert(EditorTransform(o), out var inverse);
            var b = EditorBounds(o);
            if (EditorCamera.BoxHit(Vector3.Transform(eye, inverse), Vector3.TransformNormal(ray, inverse), b.Low, b.High) is not { } hit || hit > nearest) return;
            nearest = hit; best = _map.Snapshot.Identify(o);
        }
        var nearby = new List<TreeInstance>();
        _treeField.Near(eye, 200f, nearby);
        foreach (var tree in nearby)
            Test(MapObject.From(tree));
        int cx = Stones.Cell(eye.X), cz = Stones.Cell(eye.Z), reach = 4;
        for (int z = cz - reach; z <= cz + reach; z++)
        for (int x = cx - reach; x <= cx + reach; x++)
        {
            if (!_stones.Loaded(x, z)) continue;
            foreach (var stone in _stoneField.In(x, z)) Test(MapObject.From(stone));
        }
        foreach (var (herds, _) in Herds)
        foreach (var animal in herds.All)
        {
            if (animal.GroupId <= 0) continue;
            var low = animal.Position - new Vector3(animal.Scale * 0.8f, 0f, animal.Scale * 0.8f);
            var high = animal.Position + new Vector3(animal.Scale * 0.8f, animal.Scale * 2.5f, animal.Scale * 0.8f);
            if (EditorCamera.BoxHit(eye, ray, low, high) is { } hit && hit < nearest)
            {
                nearest = hit;
                best = _map.Snapshot.AnimalGroups.FirstOrDefault(g => g.Id == animal.GroupId);
            }
        }
        return best;
    }

    private void EditorDelete()
    {
        if (_selected is not { } selected) return;
        _map.Replace(selected, null); _selected = null; ApplyMap();
    }

    private void EditorDuplicate()
    {
        if (_selected is not { } selected) return;
        float offset = selected.Position.Y - _terrainField.Height(selected.Position.X, selected.Position.Z);
        var at = selected.Position + _editorCamera.Right * 3f;
        at.Y = _terrainField.Height(at.X, at.Z) + offset;
        _selected = _map.Add(selected with { Position = at });
        ApplyMap(); _editorTool = EditorTool.Move;
        _editorStatus = "Copia creata: clicca sul terreno per posarla.";
    }

    private void EditorTransformSelection(float yaw, float factor)
    {
        if (_selected is not { } selected) return;
        var scale = selected.Scale * factor;
        if (scale.X is < 0.05f or > 8f || scale.Y is < 0.05f or > 8f || scale.Z is < 0.05f or > 8f) return;
        _selected = _map.Replace(selected, selected with { Yaw = selected.Yaw + yaw, Scale = scale });
        ApplyMap();
    }

    private void EditorHistory(bool redo)
    {
        FinishEditorGesture();
        if (!(redo ? _map.Redo() : _map.Undo())) return;
        _selected = null; _editorTool = EditorTool.Select; ApplyMap();
    }

    private void EditorKey(Key key)
    {
        if (Ctrl)
        {
            if (key == Key.S) SaveMap();
            if (key == Key.Z) EditorHistory(_keyboard.IsKeyPressed(Key.ShiftLeft) || _keyboard.IsKeyPressed(Key.ShiftRight));
            if (key == Key.Y) EditorHistory(true);
            if (key == Key.D) EditorDuplicate();
            return;
        }
        if (_mouseCaptured) return;
        switch (key)
        {
            case Key.Delete: case Key.Backspace: EditorDelete(); break;
            case Key.G: if (_selected is not null) _editorTool = EditorTool.Move; break;
            case Key.Q: EditorTransformSelection(-MathF.PI / 12f, 1f); break;
            case Key.E: EditorTransformSelection(MathF.PI / 12f, 1f); break;
            case Key.F: FrameSelection(); break;
        }
    }

    private void FrameSelection()
    {
        var spawn = _spawn ??= FindSpawn();
        var target = _selected?.Position ?? _map.Snapshot.Spawn ?? new Vector3(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y);
        float reach = _selected is { } o ? MathF.Max(12f, (EditorBounds(o).High - EditorBounds(o).Low).Length() * o.Scale.X * 1.3f) : 22f;
        if (_selected is { } selected)
        {
            var bounds = EditorBounds(selected);
            target = Vector3.Transform((bounds.Low + bounds.High) * 0.5f, EditorTransform(selected));
        }
        else target += Vector3.UnitY * 2f;
        _editorCamera.Position = target - _editorCamera.Look * reach;
    }

    private static int EditorScale(int height) => Math.Max(1, (int)MathF.Round(height / 650f));

    private void DrawEditorSelection(MapObject selected, int width, int height, int s, Vector4 color)
    {
        var b = EditorBounds(selected);
        var transform = EditorTransform(selected) * _viewProjection;
        Vector2 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var p = new Vector3((i & 1) == 0 ? b.Low.X : b.High.X, (i & 2) == 0 ? b.Low.Y : b.High.Y, (i & 4) == 0 ? b.Low.Z : b.High.Z);
            var clip = Vector4.Transform(new Vector4(p, 1f), transform);
            if (clip.W <= NearPlane) return;
            var pixel = new Vector2((clip.X / clip.W + 1f) * width / 2f, (1f - clip.Y / clip.W) * height / 2f);
            low = Vector2.Min(low, pixel); high = Vector2.Max(high, pixel);
        }
        low = Vector2.Max(low, new Vector2(EditorPanelWidth * s, 43 * s));
        high = Vector2.Min(high, new Vector2(width, height - 34 * s));
        if (high.X > low.X && high.Y > low.Y) _hud.Frame(low.X, low.Y, high.X - low.X, high.Y - low.Y, Math.Max(1, s), color);
    }
}
