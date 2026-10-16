using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Windowing;

namespace Alone;

// The tools' work on the map: the camera's flight, picking, selection and history.
public sealed partial class EditorApp
{
    private void MoveEditorCamera(float dt)
    {
        // Keyboard travel must survive releasing look capture to use a brush or the sidebar.
        if (!_windowFocused || Ctrl || _leftGesture || _activeEditorSlider is not null) return;
        float axis(Key positive, Key negative) => (_keyboard.IsKeyPressed(positive) ? 1f : 0f) - (_keyboard.IsKeyPressed(negative) ? 1f : 0f);
        // Space rises, with the pointer free too (the user's wish); with the right button held E and Q still rise and sink.
        float vertical = Math.Clamp((_mouseCaptured ? axis(Key.E, Key.Q) : 0f) + (_keyboard.IsKeyPressed(Key.Space) ? 1f : 0f), -1f, 1f);
        _editorCamera.Move(new Vector3(axis(Key.D, Key.A), vertical, axis(Key.W, Key.S)), dt,
            _keyboard.IsKeyPressed(Key.ShiftLeft) || _keyboard.IsKeyPressed(Key.ShiftRight), _terrainField);
    }

    private void UpdateEditorNavigation(double elapsed)
    {
        UpdateEditorGesture((float)Math.Min(elapsed, 0.05));
        if (EditorPreviewCheck && _editorPreviewCheckPixel is { } pixel) _brushPoint = EditorGround(pixel);
        // Free flight has no physics integration: use real elapsed time so a slow frame loses no travel.
        MoveEditorCamera((float)elapsed);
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
        var spawn = _scene.Spawn;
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
