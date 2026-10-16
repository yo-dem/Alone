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
    private enum EditorTool { Select, Move, Tree, Stone, Spawn }
    private EditorTool _editorTool;
    private int _treeVariant, _stoneVariant;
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
        _treeField.SetMap(_map.Snapshot);
        _stoneField.Map = _map.Snapshot;
        _stones.MapChanged(previous, _map.Snapshot);
        _editorStatus = "Modifica applicata.";
    }

    private void UpdateEditor(float dt, double elapsed)
    {
        bool navigate = _windowFocused && IntroOver && !_menu.Open && _mouseCaptured;
        if (navigate)
        {
            float axis(Key positive, Key negative) => (_keyboard.IsKeyPressed(positive) ? 1f : 0f) - (_keyboard.IsKeyPressed(negative) ? 1f : 0f);
            _editorCamera.Move(new Vector3(axis(Key.D, Key.A), axis(Key.E, Key.Q), axis(Key.W, Key.S)), dt,
                _keyboard.IsKeyPressed(Key.ShiftLeft) || _keyboard.IsKeyPressed(Key.ShiftRight), _terrainField);
        }
        var eye = _editorCamera.Position;
        _treeField.Update(eye);
        _trees.Update(_treeField, eye);
        _terrain.Update(eye); _grass.Update(eye); _stones.Update(eye); _seaFloor.Update(eye);
        _blockRenderer.Update(_blocks);
        _indoor.Update(_blocks, eye, _time);
        if (double.IsNaN(_loadedAt) && ((_terrain.Ready && _grass.Ready && _treeField.Ready) || Opening > LoadingMaxSeconds)) _loadedAt = Opening;
        _mapSaveTimer += elapsed;
        if (_map.Dirty && _mapSaveTimer > AutosaveSeconds) { SaveMap(); _mapSaveTimer = 0; }
        UpdateTitle(elapsed);
    }

    private void OnMouseUp(IMouse mouse, MouseButton button)
    {
        if (_editing && button == MouseButton.Right) SetMouseCaptured(false);
    }

    private Vector2 EditorPixel(Vector2 windowPixel)
    {
        var frame = _window.FramebufferSize; var window = _window.Size;
        return windowPixel * new Vector2(frame.X / (float)Math.Max(1, window.X), frame.Y / (float)Math.Max(1, window.Y));
    }

    private void EditorClick(IMouse mouse, MouseButton button)
    {
        if (button == MouseButton.Right) { SetMouseCaptured(true); return; }
        if (button != MouseButton.Left || _mouseCaptured) return;
        Vector2 pixel = EditorPixel(mouse.Position);
        // Copy the callback first: switching mode can rebuild or redraw the interface.
        foreach (var b in _editorButtons)
            if (pixel.X >= b.Box.X && pixel.X <= b.Box.X + b.Box.Z && pixel.Y >= b.Box.Y && pixel.Y <= b.Box.Y + b.Box.W)
            { if (b.Enabled) b.Run(); return; }
        int s = EditorScale(_window.FramebufferSize.Y);
        if (pixel.X < 184 * s || pixel.Y < 43 * s || pixel.Y > _window.FramebufferSize.Y - 34 * s) return;
        var screen = new Vector2(_window.FramebufferSize.X, _window.FramebufferSize.Y);
        var ray = _editorCamera.Ray(pixel, screen, FieldOfView);
        var ground = EditorCamera.GroundHit(_terrainField, _editorCamera.Position, ray);
        if (_editorTool == EditorTool.Select)
        {
            _selected = PickEditorObject(ray, ground);
            _editorStatus = _selected is null ? "Nessun oggetto selezionato." : "Oggetto selezionato.";
            return;
        }
        if (ground is not { } at) { _editorStatus = "Punta un terreno piu' vicino."; return; }
        bool dry = at.Y >= TerrainField.WaterLevel + 0.25f;
        if (!dry) { _editorStatus = "Scegli un punto sulla terraferma."; return; }
        if (_editorTool == EditorTool.Spawn)
        {
            var safe = at;
            _treeField.ResolveCollision(ref safe, Player.BodyRadius);
            safe.Y = _terrainField.Height(safe.X, safe.Z);
            _map.SetSpawn(safe);
        }
        else if (_editorTool == EditorTool.Move && _selected is { } selected)
        {
            float offset = selected.Position.Y - _terrainField.Height(selected.Position.X, selected.Position.Z);
            _selected = _map.Replace(selected, selected with { Position = at + Vector3.UnitY * offset });
        }
        else if (_editorTool == EditorTool.Tree)
            _selected = _map.Add(new MapObject(0, MapObjectKind.Tree, _treeVariant, at - Vector3.UnitY * 0.05f, Vector3.One));
        else if (_editorTool == EditorTool.Stone)
            _selected = _map.Add(new MapObject(0, MapObjectKind.Stone, _stoneVariant, at + Vector3.UnitY * 0.1f, new Vector3(1.4f, 0.8f, 1.2f)));
        else return;
        ApplyMap();
        _editorTool = EditorTool.Select;
    }

    private (Vector3 Low, Vector3 High) EditorBounds(MapObject o)
    {
        if (o.Kind == MapObjectKind.Stone) return (new(-0.5f), new(0.5f));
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
            if (TreeModels.TrunkRadius(tree.Variant) > 0f) Test(MapObject.From(tree));
        int cx = Stones.Cell(eye.X), cz = Stones.Cell(eye.Z), reach = 4;
        for (int z = cz - reach; z <= cz + reach; z++)
        for (int x = cx - reach; x <= cx + reach; x++)
        {
            if (!_stones.Loaded(x, z)) continue;
            foreach (var stone in _stoneField.In(x, z)) Test(MapObject.From(stone));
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

    private void DrawEditor(int width, int height)
    {
        _hud.Begin(width, height);
        int s = EditorScale(height);
        var white = new Vector4(0.95f, 0.97f, 1f, 1f);
        var soft = new Vector4(0.65f, 0.72f, 0.80f, 1f);
        var accent = new Vector4(0.55f, 0.9f, 0.77f, 1f);
        var panel = new Vector4(0.035f, 0.055f, 0.075f, 0.94f);
        _editorButtons.Clear();
        void Text(string label, float x, float y, Vector4? color = null) => _hud.Text(label, x * s, y * s, s, color ?? white);
        void Button(string label, float x, float y, float w, Action run, bool enabled = true, bool chosen = false)
        {
            var box = new Vector4(x * s, y * s, w * s, 18 * s);
            _editorButtons.Add((box, run, enabled));
            _hud.Rect(box.X, box.Y, box.Z, box.W, chosen ? new(0.12f, 0.3f, 0.27f, 1f) : new(0.09f, 0.13f, 0.17f, 1f));
            _hud.Frame(box.X, box.Y, box.Z, box.W, s, chosen ? accent : new(0.2f, 0.28f, 0.34f, 1f));
            Text(label, x + 5, y + 6, enabled ? white : soft with { W = 0.35f });
        }
        _hud.Rect(0, 0, width, 40 * s, panel);
        Text("ALONE / EDITOR MAPPA", 10, 9, accent);
        Text($"Seme {_map.Seed} - {(_map.Dirty ? "da salvare" : "salvata")}", 10, 24, soft);
        float bx = width / (float)s - 265;
        Button("Salva", bx, 11, 50, () => SaveMap());
        Button("Prova F5", bx + 56, 11, 66, TestMap);
        Button("Torna al gioco", bx + 128, 11, 126, () => EndEditor());
        _hud.Rect(6 * s, 46 * s, 174 * s, height - 84 * s, panel);
        Text("STRUMENTI", 14, 56, accent);
        Button("Seleziona", 14, 72, 154, () => _editorTool = EditorTool.Select, chosen: _editorTool == EditorTool.Select);
        Button("Sposta G", 14, 94, 154, () => _editorTool = EditorTool.Move, _selected is not null, _editorTool == EditorTool.Move);
        Button("Duplica", 14, 116, 73, EditorDuplicate, _selected is not null);
        Button("Elimina", 93, 116, 75, EditorDelete, _selected is not null);
        Button("Ruota -", 14, 138, 73, () => EditorTransformSelection(-MathF.PI / 12f, 1f), _selected is not null);
        Button("Ruota +", 93, 138, 75, () => EditorTransformSelection(MathF.PI / 12f, 1f), _selected is not null);
        Button("Scala -", 14, 160, 73, () => EditorTransformSelection(0f, 1f / 1.1f), _selected is not null);
        Button("Scala +", 93, 160, 75, () => EditorTransformSelection(0f, 1.1f), _selected is not null);
        Button("Inquadra F", 14, 182, 154, FrameSelection);
        Text("LIBRERIA", 14, 213, accent);
        Button("<", 14, 230, 20, () => _treeVariant = (_treeVariant + 15) % 16);
        Button(TreeModels.NameOf(_treeVariant), 39, 230, 104, () => _editorTool = EditorTool.Tree, chosen: _editorTool == EditorTool.Tree);
        Button(">", 148, 230, 20, () => _treeVariant = (_treeVariant + 1) % 16);
        Button("<", 14, 252, 20, () => _stoneVariant = (_stoneVariant + 9) % 10);
        Button("Roccia " + (_stoneVariant + 1), 39, 252, 104, () => _editorTool = EditorTool.Stone, chosen: _editorTool == EditorTool.Stone);
        Button(">", 148, 252, 20, () => _stoneVariant = (_stoneVariant + 1) % 10);
        Button("Punto di partenza", 14, 280, 154, () => _editorTool = EditorTool.Spawn, chosen: _editorTool == EditorTool.Spawn);
        Button("Annulla", 14, 310, 73, () => EditorHistory(false), _map.CanUndo);
        Button("Ripeti", 93, 310, 75, () => EditorHistory(true), _map.CanRedo);
        if (_selected is { } selected)
        {
            Text(selected.Kind == MapObjectKind.Tree ? "ALBERO SELEZIONATO" : "ROCCIA SELEZIONATA", 14, 345, accent);
            Text($"X {selected.Position.X:0.0} Z {selected.Position.Z:0.0}", 14, 360, soft);
            Text($"Scala {selected.Scale.X:0.00}", 14, 375, soft);
            DrawEditorSelection(selected, width, height, s, accent);
        }
        else Text("Nessuna selezione", 14, 345, soft);
        Text($"{_map.Snapshot.ObjectCount} oggetti - {_map.Snapshot.HiddenCount} rimossi", 14, height / (float)s - 53, soft);
        _hud.Rect(0, height - 32 * s, width, 32 * s, panel);
        Text(_editorTool switch
        {
            EditorTool.Move => "Clicca sul terreno per spostare l'oggetto.",
            EditorTool.Tree => "Clicca sul terreno per piantare l'albero.",
            EditorTool.Stone => "Clicca sul terreno per posare la roccia.",
            EditorTool.Spawn => "Clicca sulla terraferma per scegliere la partenza.",
            _ => _editorStatus,
        }, 10, height / (float)s - 27, accent);
        Text("Destro + WASD: vola / Q-E: quota / Shift: rapido / Rotella: velocita'", 10, height / (float)s - 13, soft);
        if (_map.Snapshot.Spawn is { } spawn)
        {
            var clip = Vector4.Transform(new Vector4(spawn + Vector3.UnitY, 1f), _viewProjection);
            if (clip.W > 0.1f) _hud.TextCentered("+ PARTENZA", (clip.X / clip.W + 1f) * width / 2f, (1f - clip.Y / clip.W) * height / 2f, s, accent);
        }
        if (_menu.Open) _menu.Draw(_hud, width, _info, _clock, _time, _window.VSync, _window.WindowState == WindowState.Fullscreen, _save.Options.SaveWorld);
        _hud.End();
    }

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
        low = Vector2.Max(low, new Vector2(184 * s, 43 * s));
        high = Vector2.Min(high, new Vector2(width, height - 34 * s));
        if (high.X > low.X && high.Y > low.Y) _hud.Frame(low.X, low.Y, high.X - low.X, high.Y - low.Y, Math.Max(1, s), color);
    }
}
