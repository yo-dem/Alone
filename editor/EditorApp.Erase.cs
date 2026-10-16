using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

// The eraser of each category of objects.
public sealed partial class EditorApp
{
    private float _objectEraseRadius = 4f;
    private int _erasedInGesture;
    private float EditorBrushRadius => _editorTool == EditorTool.EraseObjects ? _objectEraseRadius : PathTool ? _pathWidth * 0.5f : _brushRadius;
    private string EditorCategoryName => _editorCategory switch
    {
        EditorCategory.Trees => "alberi", EditorCategory.Flowers => "fiori", EditorCategory.Reeds => "canne",
        EditorCategory.Rocks => "rocce", _ => "gruppi animali",
    };

    private void ChooseEditorObjectTool(bool erase)
    {
        FinishEditorGesture();
        _selected = null;
        _editorTool = erase ? EditorTool.EraseObjects : EditorTool.Select;
        _editorStatus = erase ? $"Gomma: solo {EditorCategoryName}. Tieni premuto per cancellare." : "Mano libera: seleziona e trascina gli oggetti.";
    }

    private bool MatchesEditorCategory(MapObject item) => _editorCategory switch
    {
        EditorCategory.Rocks => item.Kind == MapObjectKind.Stone,
        EditorCategory.Animals => item.Kind == MapObjectKind.AnimalGroup,
        EditorCategory.Reeds => item.Kind == MapObjectKind.Tree && item.Variant == TreeModels.VariantOf(TreeModels.Decoration.Reeds),
        EditorCategory.Trees => item.Kind == MapObjectKind.Tree && TreeModels.TrunkRadius(item.Variant) > 0f,
        _ => item.Kind == MapObjectKind.Tree && TreeModels.TrunkRadius(item.Variant) == 0f
            && item.Variant != TreeModels.VariantOf(TreeModels.Decoration.Reeds),
    };

    private int EraseEditorObjects(Vector2 center)
    {
        bool Inside(MapObject item) => MatchesEditorCategory(item)
            && Vector2.DistanceSquared(new(item.Position.X, item.Position.Z), center) <= _objectEraseRadius * _objectEraseRadius;
        // Loaded arrays may still contain authored objects removed by an earlier dab this frame.
        MapObject IdentifyLoaded(MapObject item) => _stoneField.Map?.Identify(item) ?? item;
        var targets = _map.Snapshot.Objects.Where(Inside).ToList();
        if (_editorCategory is EditorCategory.Trees or EditorCategory.Flowers or EditorCategory.Reeds)
        {
            targets.AddRange(_treeField.InArea(MapArea.Around(center, _objectEraseRadius)).Select(MapObject.From).Select(IdentifyLoaded).Where(Inside));
        }
        else if (_editorCategory == EditorCategory.Rocks)
        {
            foreach (var cell in MapArea.Around(center, _objectEraseRadius + 8f).Cells(Stones.CellSize))
                targets.AddRange(_stoneField.In(cell.X, cell.Z).Select(MapObject.From).Select(IdentifyLoaded).Where(Inside));
        }
        else
        {
            // Erasing a visible member removes its authored group even when its home is outside the brush.
            var ids = Herds.SelectMany(h => h.Herds.All).Where(p => p.GroupId > 0
                && Vector2.DistanceSquared(new(p.Position.X, p.Position.Z), center) <= _objectEraseRadius * _objectEraseRadius)
                .Select(p => p.GroupId).ToHashSet();
            targets.AddRange(_map.Snapshot.AnimalGroups.Where(g => ids.Contains(g.Id)));
        }
        return _map.RemoveAll(targets);
    }
}
