using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

// What the pointer carries before it is placed: its mesh at the pointer, scaled and turned by the wheel.
public sealed partial class EditorApp
{
    private float _placementScale = 1f, _placementYaw;
    private EditorPreviewRenderer? _editorPreviewRenderer;
    private MapObject? EditorPlacementPreview => _editing && _windowFocused && !_mouseCaptured
        && _editorTab == EditorTab.Objects && _editorTool == EditorTool.Place && _brushPoint is { } point
            ? CreateEditorPlacement(point) : null;

    private void ChooseEditorAsset(MapObjectKind kind, int variant)
    {
        if (_libraryKind != kind) { _placementScale = 1f; _placementYaw = 0f; }
        _libraryKind = kind; _libraryVariant = variant;
        _selected = null; _editorTool = EditorTool.Place;
    }

    private MapObject CreateEditorPlacement(Vector3 ground)
    {
        var scale = (_libraryKind == MapObjectKind.Stone ? new Vector3(1.4f, 0.8f, 1.2f) : Vector3.One) * _placementScale;
        if (_libraryKind == MapObjectKind.Tree)
            ground.Y = TreeModels.Floats(_libraryVariant) ? TerrainField.WaterLevel : ground.Y - 0.03f;
        else if (_libraryKind == MapObjectKind.Stone) ground.Y += 0.1f;
        return new(0, _libraryKind, _libraryVariant, ground, scale, _placementYaw, Count: _groupCount, Roam: _groupRoam);
    }

    private bool EditorObjectScroll(float delta, bool scale, bool rotate)
    {
        if (!scale && !rotate) return false;
        if (!float.IsFinite(delta) || delta == 0f) return true;
        delta = Math.Clamp(delta, -20f, 20f);
        float factor = scale ? MathF.Pow(1.1f, delta) : 1f;
        float yaw = !scale && rotate ? delta * MathF.PI / 12f : 0f;
        if (_editorTool == EditorTool.Place)
        {
            _placementScale = Math.Clamp(_placementScale * factor, 0.1f, 5f);
            _placementYaw = MathF.IEEERemainder(_placementYaw + yaw, MathF.Tau);
        }
        else if (_editorTool is EditorTool.Select or EditorTool.Move) EditorTransformSelection(yaw, factor);
        return true;
    }

    // Called with the ordinary object shader/world uniforms bound. No map or history mutation.
    private void DrawEditorPlacementPreview()
    {
        if (EditorPlacementPreview is not { } preview) return;
        if (preview.Kind == MapObjectKind.AnimalGroup)
        {
            var model = preview.Variant switch { 0 => _pigModel, 1 => _chickModel, _ => _rabbitModel };
            var kind = preview.Variant switch { 0 => Pigs.Pig, 1 => Pigs.Chick, _ => Pigs.Rabbit };
            model.DrawAt(_scene.ObjectShader, preview.Position, preview.Yaw, kind.GrownSize * preview.Scale.X, 0f, 0f, 0f, 0f, 0f);
            return;
        }
        _editorPreviewRenderer ??= new EditorPreviewRenderer(_gl);
        _editorPreviewRenderer.Draw(_scene.ObjectShader, preview, preview.Kind == MapObjectKind.Stone ? _stones.IconVertices(preview.Variant) : null);
    }
}
