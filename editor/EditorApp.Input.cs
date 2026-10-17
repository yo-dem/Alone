using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;

namespace Alone;

// The sidebar's settings, the mouse's gestures over the world and the brushes.
public sealed partial class EditorApp
{
    private const float EditorPanelWidth = 260f;
    private enum EditorTab { Terrain, Objects, Paths }
    private enum EditorCategory { Trees, Flowers, Reeds, Rocks, Animals }
    private EditorTab _editorTab = EditorTab.Objects;
    private EditorCategory _editorCategory;
    private MapObjectKind _libraryKind;
    private int _libraryVariant;
    private int _libraryScroll;
    private bool _patchMode, _mixedPatch;
    private int _patchCount = 8, _groupCount = 5;
    private float _brushRadius = 12f, _brushSoftness = 0.65f, _brushStrength = 4f;
    private float _pathWidth = 5f, _pathSoftness = 0.5f, _groupRoam = 10f, _scaleVariation = 0.2f;
    private float _flattenLevel;
    private bool _flattenFromClick = true;
    private readonly Dictionary<int, int> _mix = new() { [0] = 100 };
    private bool _mixInitialized;

    private void EnableMixedPatch()
    {
        if (!_mixInitialized) { _mix.Clear(); _mix[_libraryVariant] = 100; _mixInitialized = true; }
        _patchMode = _mixedPatch = true; _editorTool = EditorTool.Place;
        _editorStatus = "Mix al 100%: trascina una percentuale o usa +/- per regolarla.";
    }
    private readonly List<(Vector4 Box, Action<float> Change)> _editorSliders = [];
    private (Vector4 Box, Action<float> Change)? _activeEditorSlider;
    private Vector2 _editorPointer, _gestureStart;
    private Vector3? _brushPoint;
    private Vector2? _lastDab;
    private bool _leftGesture, _dragStarted;
    private MapObject? _dragOriginal;
    private Vector2 _dragGrab;
    private float _dragHeight;
    private float _dabClock;
    private readonly List<Vector2> _patchStrokeCenters = [];

    private bool EditorViewport(Vector2 pixel)
    {
        int s = EditorScale(_window.FramebufferSize.Y);
        return pixel.X >= EditorPanelWidth * s && pixel.X < _window.FramebufferSize.X
            && pixel.Y >= 43 * s && pixel.Y < _window.FramebufferSize.Y - 34 * s;
    }
    private Vector2 EditorPixel(Vector2 windowPixel)
    {
        var frame = _window.FramebufferSize; var window = _window.Size;
        return windowPixel * new Vector2(frame.X / (float)Math.Max(1, window.X), frame.Y / (float)Math.Max(1, window.Y));
    }
    private Vector3 EditorRay(Vector2 pixel) => _editorCamera.Ray(pixel, new(_window.FramebufferSize.X, _window.FramebufferSize.Y), FieldOfView);
    private Vector3? EditorGround(Vector2 pixel) => EditorCamera.GroundHit(_terrainField, _editorCamera.Position, EditorRay(pixel));
    private bool BrushTool => _editorTool is EditorTool.Raise or EditorTool.Lower or EditorTool.Flatten or EditorTool.Smooth or EditorTool.Path or EditorTool.ErasePath or EditorTool.EraseObjects;
    private bool PathTool => _editorTool is EditorTool.Path or EditorTool.ErasePath;

    private void ScrollEditor(float delta, bool overViewport, bool overLibrary)
    {
        if (!float.IsFinite(delta) || delta == 0f) return;
        bool alt = _keyboard.IsKeyPressed(Key.AltLeft) || _keyboard.IsKeyPressed(Key.AltRight);
        if (!_mouseCaptured)
        {
            if (_editorTab == EditorTab.Objects && overViewport && EditorObjectScroll(delta, alt, Ctrl)) return;
            if (overLibrary)
                _libraryScroll = Math.Clamp(_libraryScroll - Math.Sign(delta) * 2, 0, Math.Max(0, LibraryItems().Length - _catalogVisibleRows));
            return;
        }
        // Only an explicit look+wheel gesture changes flight speed, never editing/sidebar scrolls.
        if (!alt && !Ctrl) _editorCamera.Speed = Math.Clamp(_editorCamera.Speed * MathF.Exp(delta * 0.15f), 2f, 180f);
    }

    private void FinishEditorGesture(bool cancel = false)
    {
        _activeEditorSlider = null;
        _leftGesture = _dragStarted = false;
        _dragOriginal = null; _lastDab = null; _patchStrokeCenters.Clear();
        if (_map is null || !_map.InGesture) return;
        if (cancel) { _map.CancelGesture(); _selected = null; ApplyMap(); }
        else _map.EndGesture();
    }

    private void OnMouseUp(IMouse mouse, MouseButton button)
    {
        if (!_editing) return;
        if (button == MouseButton.Right) SetMouseCaptured(false);
        if (button == MouseButton.Left) FinishEditorGesture();
    }

    private void EditorClick(IMouse mouse, MouseButton button)
    {
        _editorPointer = mouse.Position;
        if (button == MouseButton.Right) { FinishEditorGesture(); SetMouseCaptured(true); return; }
        if (button != MouseButton.Left || _mouseCaptured) return;
        EditorLeftDown(EditorPixel(mouse.Position));
    }

    private void EditorLeftDown(Vector2 pixel)
    {
        foreach (var slider in _editorSliders)
            if (Inside(pixel, slider.Box)) { _map.BeginGesture(); _activeEditorSlider = slider; slider.Change(Math.Clamp((pixel.X - slider.Box.X) / slider.Box.Z, 0f, 1f)); return; }
        foreach (var b in _editorButtons)
            if (Inside(pixel, b.Box)) { if (b.Enabled) b.Run(); return; }
        if (!EditorViewport(pixel)) return;
        var at = EditorGround(pixel);
        if (_editorTool is EditorTool.Select or EditorTool.Move)
        {
            var picked = PickEditorObject(EditorRay(pixel), at);
            if (_editorTool == EditorTool.Select || _selected is null) _selected = picked;
            if (_selected is not { } selected) { _editorStatus = "Nessun oggetto selezionato."; return; }
            if (selected.Kind == MapObjectKind.AnimalGroup) { _groupCount = selected.Count; _groupRoam = selected.Roam; }
            if (_editorTool == EditorTool.Move && picked?.Id != selected.Id && at is { } destination)
            {
                _selected = _map.Replace(selected, selected with { Position = destination + Vector3.UnitY * (selected.Position.Y - _terrainField.Height(selected.Position.X, selected.Position.Z)) });
                ApplyMap(); _editorTool = EditorTool.Select; return;
            }
            StartEditorDrag(selected, pixel, at);
            return;
        }
        if (at is not { } point) { _editorStatus = "Punta un terreno piu' vicino."; return; }
        if (_editorTool == EditorTool.Spawn)
        {
            if (point.Y <= TerrainField.WaterLevel + 0.2f) { _editorStatus = "La partenza richiede terraferma."; return; }
            var safe = point; _treeField.ResolveCollision(ref safe, Player.BodyRadius);
            safe.Y = _terrainField.Height(safe.X, safe.Z);
            _map.SetSpawn(safe); ApplyMap(); return;
        }
        if (BrushTool || _editorTool == EditorTool.Place && _patchMode && _libraryKind == MapObjectKind.Tree)
        {
            _map.BeginGesture(); _leftGesture = true; _lastDab = null; _dabClock = 0;
            _patchStrokeCenters.Clear();
            _erasedInGesture = 0;
            if (_editorTool == EditorTool.Flatten && _flattenFromClick) _flattenLevel = point.Y;
            DabEditor(new(point.X, point.Z), 0.1f);
        }
        else if (_editorTool == EditorTool.Place) PlaceEditorObject(point);
    }

    private static bool Inside(Vector2 point, Vector4 box) => point.X >= box.X && point.X <= box.X + box.Z && point.Y >= box.Y && point.Y <= box.Y + box.W;

    private void StartEditorDrag(MapObject selected, Vector2 pixel, Vector3? ground)
    {
        _selected = selected; _editorTool = EditorTool.Select;
        _dragOriginal = selected; _gestureStart = pixel;
        _dragGrab = ground is { } at ? new(selected.Position.X - at.X, selected.Position.Z - at.Z) : Vector2.Zero;
        _dragHeight = selected.Position.Y - _terrainField.Height(selected.Position.X, selected.Position.Z);
        _leftGesture = true; _dragStarted = false;
        _map.BeginGesture();
        _editorStatus = "Trascina per spostare. Alt + trascina cambia la quota.";
    }

    private void UpdateEditorGesture(float dt)
    {
        var mouse = _input.Mice.FirstOrDefault();
        if (mouse is null) return;
        _editorPointer = mouse.Position;
        var pixel = EditorPixel(mouse.Position);
        if (_activeEditorSlider is { } slider)
        {
            if (mouse.IsButtonPressed(MouseButton.Left)) slider.Change(Math.Clamp((pixel.X - slider.Box.X) / slider.Box.Z, 0f, 1f));
            else FinishEditorGesture();
            return;
        }
        _brushPoint = !_mouseCaptured && EditorViewport(pixel) ? EditorGround(pixel) : null;
        if (!_leftGesture) return;
        if (!_windowFocused || !mouse.IsButtonPressed(MouseButton.Left)) { FinishEditorGesture(); return; }
        if (!EditorViewport(pixel)) { _lastDab = null; return; }
        if (_dragOriginal is not null)
        {
            DragEditorTo(pixel, _keyboard.IsKeyPressed(Key.AltLeft) || _keyboard.IsKeyPressed(Key.AltRight));
            return;
        }
        _dabClock += dt;
        if (_dabClock < 0.1f || _brushPoint is not { } at) return;
        var center = new Vector2(at.X, at.Z);
        float radius = EditorBrushRadius;
        int steps = _lastDab is { } previous ? Math.Clamp((int)MathF.Ceiling(Vector2.Distance(previous, center) / MathF.Max(0.5f, radius * 0.25f)), 1, 128) : 1;
        var start = _lastDab ?? center;
        float seconds = _dabClock / steps; _dabClock = 0;
        var before = _map.Snapshot;
        for (int i = 1; i <= steps; i++) DabEditor(Vector2.Lerp(start, center, i / (float)steps), seconds, apply: false);
        if (!ReferenceEquals(before, _map.Snapshot)) ApplyMap();
    }

    private void DragEditorTo(Vector2 pixel, bool altitude)
    {
        if (_dragOriginal is { } original && _selected is { } selected)
        {
            if (!_dragStarted && Vector2.DistanceSquared(pixel, _gestureStart) < 9f) return;
            _dragStarted = true;
            Vector3 position;
            if (altitude) position = original.Position + Vector3.UnitY * (_gestureStart.Y - pixel.Y) * 0.035f;
            else
            {
                if (EditorGround(pixel) is not { } ground) return;
                var xz = new Vector2(ground.X, ground.Z) + _dragGrab;
                position = new(xz.X, TreeModelsFloat(selected) ? TerrainField.WaterLevel : _terrainField.Height(xz.X, xz.Y) + _dragHeight, xz.Y);
            }
            if (Vector3.DistanceSquared(position, selected.Position) < 0.0001f) return;
            _selected = _map.Replace(selected, selected with { Position = position });
            ApplyMap();
            return;
        }
    }

    private static bool TreeModelsFloat(MapObject o) => o.Kind == MapObjectKind.Tree && TreeModels.Floats(o.Variant);

    private void DabEditor(Vector2 at, float seconds, bool apply = true)
    {
        var before = _map.Snapshot;
        if (_editorTool == EditorTool.EraseObjects)
        {
            _erasedInGesture += EraseEditorObjects(at);
            _editorStatus = $"Gomma {EditorCategoryName}: {_erasedInGesture} rimossi. Ctrl+Z per annullare.";
        }
        else if (PathTool)
            _map.PaintPath(at, new(MathF.Max(1f, _pathWidth * 0.5f), _pathSoftness, 1f), _editorTool == EditorTool.ErasePath, _scene.MapPaths.NaturalWear);
        else if (_editorTool == EditorTool.Place)
        {
            float spacing = MathF.Max(1f, _brushRadius * 1.1f);
            if (_patchStrokeCenters.Any(center => Vector2.DistanceSquared(center, at) < spacing * spacing)) return;
            _patchStrokeCenters.Add(at);
            var palette = _mixedPatch ? _mix.Select(p => new MapPaletteEntry(p.Key, p.Value)).ToArray() : [new MapPaletteEntry(_libraryVariant, 100)];
            var placed = _map.AddPatch(_terrainField, at, new(_brushRadius, _brushSoftness, 1f), palette, _patchCount, _scaleVariation, _placementScale, _placementYaw);
            _selected = placed.LastOrDefault();
            _editorStatus = $"Macchia: {placed.Count}/{_patchCount} piante in posizioni adatte.";
        }
        else
        {
            var mode = _editorTool switch { EditorTool.Lower => TerrainBrush.Lower, EditorTool.Flatten => TerrainBrush.Flatten, EditorTool.Smooth => TerrainBrush.Smooth, _ => TerrainBrush.Raise };
            _map.Sculpt(_terrainField, at, new(_brushRadius, _brushSoftness, _brushStrength), mode, seconds, _flattenLevel);
        }
        _lastDab = at;
        if (apply && !ReferenceEquals(before, _map.Snapshot)) ApplyMap();
    }

    private void PlaceEditorObject(Vector3 at)
    {
        if (_libraryKind == MapObjectKind.Tree)
        {
            if (!MapCatalog.CanPlace(_terrainField, _libraryVariant, new(at.X, at.Z)))
            { _editorStatus = "Posizione inadatta: loti in acqua, canne sulla riva, altre piante all'asciutto."; return; }
        }
        else if (at.Y <= TerrainField.WaterLevel + 0.2f) { _editorStatus = "Scegli un punto sulla terraferma."; return; }
        _selected = _map.Add(CreateEditorPlacement(at));
        ApplyMap();
        _editorStatus = MapCatalog.Name(_selected) + ": oggetto inserito.";
    }

    private void SetMixPercent(int variant, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (_mix.GetValueOrDefault(variant) == percent && _mix.Values.Sum() == 100) return;
        var others = _mix.Where(p => p.Key != variant && p.Value > 0).ToArray();
        if (others.Length == 0) { _mix[variant] = 100; return; }
        int total = others.Sum(p => p.Value), remaining = 100 - percent;
        var counts = others.Select(p => p.Value * remaining / total).ToArray();
        foreach (int i in Enumerable.Range(0, others.Length).OrderByDescending(i => others[i].Value * remaining % total).Take(remaining - counts.Sum())) counts[i]++;
        foreach (int key in _mix.Keys.ToArray()) _mix[key] = 0;
        for (int i = 0; i < others.Length; i++) _mix[others[i].Key] = counts[i];
        _mix[variant] = percent;
    }
}
