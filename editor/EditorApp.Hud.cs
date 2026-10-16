using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Windowing;

namespace Alone;

// The editor's interface: the bar on top, the sidebar with its tabs and library, the footer, labels and the brush's rings.
public sealed partial class EditorApp
{
    private Vector4 _catalogBox;
    private int _catalogVisibleRows;
    private readonly List<(MapObjectKind Kind, int Variant, float X, float Y, float Size)> _catalogIcons = [];

    private (MapObjectKind Kind, int Variant, string Name)[] LibraryItems()
    {
        int[] variants = _editorCategory switch
        {
            EditorCategory.Trees => [.. Enumerable.Range(0, 16), TreeModels.VariantOf(TreeModels.Decoration.Palm), TreeModels.VariantOf(TreeModels.Decoration.TallPalm), TreeModels.VariantOf(TreeModels.Decoration.ShortPalm)],
            EditorCategory.Flowers => [TreeModels.VariantOf(TreeModels.Decoration.GlowBells), TreeModels.VariantOf(TreeModels.Decoration.Daisies), TreeModels.VariantOf(TreeModels.Decoration.Tulips),
                TreeModels.VariantOf(TreeModels.Decoration.Starflowers), TreeModels.VariantOf(TreeModels.Decoration.Lupins), TreeModels.VariantOf(TreeModels.Decoration.Lotus),
                TreeModels.VariantOf(TreeModels.Decoration.Irises), TreeModels.VariantOf(TreeModels.Decoration.Poppies), TreeModels.VariantOf(TreeModels.Decoration.Lilies)],
            EditorCategory.Reeds => [TreeModels.VariantOf(TreeModels.Decoration.Reeds)],
            EditorCategory.Rocks => [.. Enumerable.Range(0, StoneRenderer.VariantCount)],
            _ => [0, 1, 2],
        };
        MapObjectKind kind = _editorCategory switch { EditorCategory.Rocks => MapObjectKind.Stone, EditorCategory.Animals => MapObjectKind.AnimalGroup, _ => MapObjectKind.Tree };
        return variants.Select(v => (kind, v, MapCatalog.Name(new(0, kind, v, Vector3.Zero, Vector3.One)))).ToArray();
    }

    private void EditorCategoryChoose(EditorCategory category)
    {
        var tool = _editorTool;
        _editorCategory = category; _libraryScroll = 0;
        var first = LibraryItems()[0];
        ChooseEditorAsset(first.Kind, first.Variant);
        if (tool is EditorTool.Select or EditorTool.EraseObjects) ChooseEditorObjectTool(tool == EditorTool.EraseObjects);
    }

    private void ChangeGroup(int count, float roam)
    {
        _groupCount = count; _groupRoam = roam;
        if (_selected is { Kind: MapObjectKind.AnimalGroup } selected && (selected.Count != count || MathF.Abs(selected.Roam - roam) > 0.01f))
        { _selected = _map.Replace(selected, selected with { Count = count, Roam = roam }); ApplyMap(); }
    }

    private void ShiftSelectedHeight(float amount)
    {
        if (_selected is not { } selected) return;
        _selected = _map.Replace(selected, selected with { Position = selected.Position + Vector3.UnitY * amount }); ApplyMap();
    }

    private void DrawEditor(int width, int height)
    {
        _hud.Begin(width, height);
        int s = EditorScale(height);
        float h = height / (float)s;
        var white = new Vector4(0.95f, 0.97f, 1f, 1f);
        var soft = new Vector4(0.65f, 0.72f, 0.80f, 1f);
        var accent = new Vector4(0.55f, 0.9f, 0.77f, 1f);
        var panel = new Vector4(0.035f, 0.055f, 0.075f, 0.96f);
        _editorButtons.Clear(); _editorSliders.Clear(); _catalogIcons.Clear();
        _catalogBox = Vector4.Zero;
        void Text(string label, float x, float y, Vector4? color = null) => _hud.Text(label, x * s, y * s, s, color ?? white);
        void Button(string label, float x, float y, float w, Action run, bool enabled = true, bool chosen = false, float tall = 18f)
        {
            var box = new Vector4(x * s, y * s, w * s, tall * s);
            _editorButtons.Add((box, run, enabled));
            _hud.Rect(box.X, box.Y, box.Z, box.W, chosen ? new(0.12f, 0.3f, 0.27f, 1f) : new(0.09f, 0.13f, 0.17f, 1f));
            _hud.Frame(box.X, box.Y, box.Z, box.W, s, chosen ? accent : new(0.2f, 0.28f, 0.34f, 1f));
            Text(label, x + 5, y + (tall - 7) / 2f, enabled ? white : soft with { W = 0.35f });
        }
        void Slider(string label, float y, float value, float min, float max, Action<float> change, string format = "0.0")
        {
            Text(label, 14, y, soft);
            var shown = value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
            _hud.Text(shown, 246 * s - Hud.TextWidth(shown, s), y * s, s, white);
            float t = Math.Clamp((value - min) / (max - min), 0f, 1f);
            _hud.Rect(16 * s, (y + 14) * s, 228 * s, 3 * s, new(0.16f, 0.23f, 0.28f, 1f));
            _hud.Rect(16 * s, (y + 14) * s, 228 * s * t, 3 * s, accent);
            _hud.Rect((14 + 228 * t) * s, (y + 11) * s, 4 * s, 9 * s, white);
            _editorSliders.Add((new(14 * s, (y + 8) * s, 232 * s, 16 * s), n => change(float.Lerp(min, max, n))));
        }
        void Radius(float y) => Slider("Raggio (m)", y, _brushRadius, 2f, 80f, n => _brushRadius = MathF.Round(n * 2f) / 2f);
        void Softness(float y) => Slider("Bordo morbido (%)", y, _brushSoftness * 100f, 0f, 100f, n => _brushSoftness = MathF.Round(n) / 100f, "0");

        _hud.Rect(0, 0, width, 40 * s, panel);
        Text("ALONE / EDITOR MAPPA", 10, 9, accent);
        string file = MapPath is { } path ? Path.GetFileName(path) : "mappa temporanea";
        Text($"{file} - seme {_map.Seed} - {(_map.Dirty ? "da salvare" : "salvata")}", 10, 24, soft);
        float bx = width / (float)s - 133;
        Button("Salva", bx, 11, 50, () => SaveMap());
        Button("Prova F5", bx + 56, 11, 66, TestMap);
        _hud.Rect(6 * s, 46 * s, (EditorPanelWidth - 12) * s, height - 84 * s, panel);
        Button("Terreno", 14, 54, 74, () => { FinishEditorGesture(); _editorTab = EditorTab.Terrain; _editorTool = EditorTool.Raise; }, chosen: _editorTab == EditorTab.Terrain);
        Button("Oggetti", 92, 54, 74, () => { FinishEditorGesture(); _editorTab = EditorTab.Objects; _editorTool = EditorTool.Select; }, chosen: _editorTab == EditorTab.Objects);
        Button("Sentieri", 170, 54, 76, () => { FinishEditorGesture(); _editorTab = EditorTab.Paths; _editorTool = EditorTool.Path; }, chosen: _editorTab == EditorTab.Paths);

        float footer = h - 216;
        bool paintingVegetation = _patchMode && _editorCategory is EditorCategory.Trees or EditorCategory.Flowers or EditorCategory.Reeds;
        if (_editorTab == EditorTab.Objects && paintingVegetation && h < 650) footer = h - 122;
        if (_editorTab == EditorTab.Terrain)
        {
            Text("MODELLA IL PAESAGGIO", 14, 84, accent);
            Button("Solleva", 14, 100, 112, () => _editorTool = EditorTool.Raise, chosen: _editorTool == EditorTool.Raise);
            Button("Abbassa", 132, 100, 114, () => _editorTool = EditorTool.Lower, chosen: _editorTool == EditorTool.Lower);
            Button("Spiana", 14, 122, 112, () => _editorTool = EditorTool.Flatten, chosen: _editorTool == EditorTool.Flatten);
            Button("Leviga", 132, 122, 114, () => _editorTool = EditorTool.Smooth, chosen: _editorTool == EditorTool.Smooth);
            Radius(156); Softness(191);
            Slider("Intensita'", 226, _brushStrength, 0.2f, 30f, n => _brushStrength = MathF.Round(n * 10f) / 10f);
            if (footer > 366)
            {
                Button(_flattenFromClick ? "Quota dal primo clic" : "Quota fissa", 14, 261, 232, () => _flattenFromClick = !_flattenFromClick, chosen: _flattenFromClick);
                Slider("Quota spianamento (m)", 289, _flattenLevel, -40f, 180f, n => { _flattenLevel = MathF.Round(n * 2f) / 2f; _flattenFromClick = false; });
                Button("- 0.5 m", 14, 316, 73, () => { _flattenLevel -= 0.5f; _flattenFromClick = false; });
                Button("+ 0.5 m", 93, 316, 73, () => { _flattenLevel += 0.5f; _flattenFromClick = false; });
                Button("Liv. acqua", 172, 316, 74, () => { _flattenLevel = TerrainField.WaterLevel; _flattenFromClick = false; });
                Button("Bacino", 14, 340, 112, () => { _editorTool = EditorTool.Flatten; _flattenFromClick = false; _flattenLevel = TerrainField.WaterLevel - 4f; _brushRadius = 24f; });
                Button("Canale", 132, 340, 114, () => { _editorTool = EditorTool.Flatten; _flattenFromClick = false; _flattenLevel = TerrainField.WaterLevel - 2.5f; _brushRadius = 4f; });
            }
            else
            {
                Button(_flattenFromClick ? "Quota: clic" : $"Quota: {_flattenLevel:0.0}", 14, 261, 116, () => _flattenFromClick = !_flattenFromClick);
                Button("-1", 136, 261, 50, () => { _flattenLevel -= 1f; _flattenFromClick = false; });
                Button("+1", 192, 261, 54, () => { _flattenLevel += 1f; _flattenFromClick = false; });
                Button("Bacino / acqua", 14, 285, 232, () => { _editorTool = EditorTool.Flatten; _flattenFromClick = false; _flattenLevel = TerrainField.WaterLevel - 4f; });
            }
        }
        else if (_editorTab == EditorTab.Paths)
        {
            Text("DISEGNA SUL TERRENO", 14, 84, accent);
            Button("Pennello", 14, 102, 112, () => _editorTool = EditorTool.Path, chosen: _editorTool == EditorTool.Path);
            Button("Gomma", 132, 102, 114, () => _editorTool = EditorTool.ErasePath, chosen: _editorTool == EditorTool.ErasePath);
            Slider("Larghezza (m)", 142, _pathWidth, 2f, 30f, n => _pathWidth = MathF.Round(n * 2f) / 2f);
            Slider("Sfumatura (%)", 183, _pathSoftness * 100f, 0f, 100f, n => _pathSoftness = MathF.Round(n) / 100f, "0");
            Text("Tieni premuto e disegna.", 14, 228, soft);
            Text("La gomma cancella anche", 14, 244, soft);
            Text("il sentiero procedurale.", 14, 260, soft);
        }
        else
        {
            Button("Alberi", 14, 84, 73, () => EditorCategoryChoose(EditorCategory.Trees), chosen: _editorCategory == EditorCategory.Trees);
            Button("Fiori", 93, 84, 73, () => EditorCategoryChoose(EditorCategory.Flowers), chosen: _editorCategory == EditorCategory.Flowers);
            Button("Canne", 172, 84, 74, () => EditorCategoryChoose(EditorCategory.Reeds), chosen: _editorCategory == EditorCategory.Reeds);
            Button("Rocce", 14, 106, 112, () => EditorCategoryChoose(EditorCategory.Rocks), chosen: _editorCategory == EditorCategory.Rocks);
            Button("Animali", 132, 106, 114, () => EditorCategoryChoose(EditorCategory.Animals), chosen: _editorCategory == EditorCategory.Animals);
            Button("   Cursore", 14, 133, 112, () => ChooseEditorObjectTool(false), chosen: _editorTool == EditorTool.Select);
            Button("   Gomma", 132, 133, 114, () => ChooseEditorObjectTool(true), chosen: _editorTool == EditorTool.EraseObjects);
            void IconLine(float x0, float y0, float x1, float y1) => _hud.Line(new(x0 * s, y0 * s), new(x1 * s, y1 * s), s, accent);
            IconLine(21, 137, 21, 146); IconLine(21, 137, 29, 143); IconLine(21, 146, 24, 143); IconLine(24, 143, 29, 143);
            IconLine(141, 145, 147, 137); IconLine(147, 137, 153, 141); IconLine(153, 141, 148, 147); IconLine(148, 147, 141, 145);
            bool vegetation = _editorCategory is EditorCategory.Trees or EditorCategory.Flowers or EditorCategory.Reeds;
            float listTop;
            if (_editorTool == EditorTool.EraseObjects)
            {
                Slider("Raggio gomma (m)", 164, _objectEraseRadius, 1f, 30f, n => _objectEraseRadius = MathF.Round(n * 2f) / 2f);
                Text($"Cancella solo {EditorCategoryName}.", 14, 197, accent);
                Text("Tieni premuto e passa sopra.", 14, 213, soft);
                listTop = 236;
            }
            else if (vegetation)
            {
                Button("Singolo", 14, 157, 73, () => { _patchMode = false; _mixedPatch = false; _editorTool = EditorTool.Place; }, chosen: !_patchMode && _editorTool == EditorTool.Place);
                Button("Macchia", 93, 157, 73, () => { _patchMode = true; _mixedPatch = false; _editorTool = EditorTool.Place; }, chosen: _patchMode && !_mixedPatch && _editorTool == EditorTool.Place);
                Button("Mista", 172, 157, 74, EnableMixedPatch, chosen: _patchMode && _mixedPatch && _editorTool == EditorTool.Place);
                if (_patchMode)
                {
                    Radius(184);
                    Slider("Piante per macchia", 215, _patchCount, 1, 120, n => _patchCount = (int)MathF.Round(n), "0");
                    Slider("Bordo morbido (%)", 246, _brushSoftness * 100f, 0f, 100f, n => _brushSoftness = MathF.Round(n) / 100f, "0");
                    Slider("Variazione scala (%)", 277, _scaleVariation * 100f, 0f, 60f, n => _scaleVariation = MathF.Round(n) / 100f, "0");
                    listTop = 310;
                }
                else listTop = 184;
            }
            else if (_editorCategory == EditorCategory.Animals)
            {
                Slider("Animali nel gruppo", 162, _groupCount, 1, 30, n => ChangeGroup((int)MathF.Round(n), _groupRoam), "0");
                Slider("Raggio di movimento (m)", 195, _groupRoam, 2f, 60f, n => ChangeGroup(_groupCount, MathF.Round(n)));
                listTop = 232;
            }
            else listTop = 162;

            var items = LibraryItems();
            // At small window sizes, compact the selection footer rather than hiding the library.
            float listBottom = MathF.Max(listTop + 25, footer - 32);
            _catalogVisibleRows = Math.Max(1, (int)((listBottom - listTop) / 25f));
            _libraryScroll = Math.Clamp(_libraryScroll, 0, Math.Max(0, items.Length - _catalogVisibleRows));
            _catalogBox = new(10 * s, listTop * s, 244 * s, (_catalogVisibleRows * 25 + 18) * s);
            for (int row = 0; row < _catalogVisibleRows && _libraryScroll + row < items.Length; row++)
            {
                var item = items[_libraryScroll + row]; float y = listTop + row * 25;
                bool mixed = vegetation && _patchMode && _mixedPatch && _editorTool != EditorTool.EraseObjects;
                Button("", 14, y, mixed ? 151 : 232, () => ChooseEditorAsset(item.Kind, item.Variant),
                    chosen: _libraryKind == item.Kind && _libraryVariant == item.Variant && _editorTool == EditorTool.Place, tall: 23);
                Text(item.Name, 43, y + 8);
                _catalogIcons.Add((item.Kind, item.Variant, 28 * s, (y + 12) * s, 21 * s));
                if (mixed)
                {
                    int percent = _mix.GetValueOrDefault(item.Variant);
                    Button("-", 170, y + 2, 18, () => SetMixPercent(item.Variant, _mix.GetValueOrDefault(item.Variant) - 1));
                    Text($"{percent}%", 192, y + 8, percent > 0 ? accent : soft);
                    _editorSliders.Add((new(190 * s, (y + 2) * s, 35 * s, 19 * s), value => SetMixPercent(item.Variant, (int)MathF.Round(value * 100f))));
                    Button("+", 229, y + 2, 18, () => SetMixPercent(item.Variant, _mix.GetValueOrDefault(item.Variant) + 1));
                }
            }
            if (items.Length > _catalogVisibleRows)
            {
                float y = listTop + _catalogVisibleRows * 25 + 1;
                Button("Su", 14, y, 45, () => _libraryScroll = Math.Max(0, _libraryScroll - _catalogVisibleRows));
                Text($"{_libraryScroll + 1}-{Math.Min(items.Length, _libraryScroll + _catalogVisibleRows)} / {items.Length}", 68, y + 6, soft);
                Button("Giu'", 201, y, 45, () => _libraryScroll = Math.Min(items.Length - _catalogVisibleRows, _libraryScroll + _catalogVisibleRows));
            }
            // A long brush panel gets a compact footer, below the last visible row.
            footer = MathF.Max(footer, listTop + _catalogVisibleRows * 25 + 24);
        }

        float selectionY = MathF.Min(footer, h - 216);
        // For the mixed-patch controls at compact sizes, use only essential selection actions.
        bool compact = _editorTab == EditorTab.Objects && paintingVegetation && h < 650;
        if (compact) selectionY = h - 122;
        _hud.Rect(10 * s, (selectionY - 4) * s, 242 * s, (h - 38 - selectionY) * s, panel);
        Text(_selected is { } selected ? MapCatalog.Name(selected) : "SELEZIONE", 14, selectionY, accent);
        if (_selected is { } o && !compact) Text($"X {o.Position.X:0.0} Y {o.Position.Y:0.0} Z {o.Position.Z:0.0}", 14, selectionY + 14, soft);
        float sy = selectionY + (compact ? 16 : 30);
        Button("Seleziona / trascina", 14, sy, 232, () => ChooseEditorObjectTool(false), chosen: _editorTool == EditorTool.Select);
        Button("Duplica", 14, sy + 23, 112, EditorDuplicate, _selected is not null);
        Button("Elimina", 132, sy + 23, 114, EditorDelete, _selected is not null);
        if (!compact)
        {
            Button("Ruota -", 14, sy + 46, 73, () => EditorTransformSelection(-MathF.PI / 12f, 1f), _selected is not null);
            Button("Ruota +", 93, sy + 46, 73, () => EditorTransformSelection(MathF.PI / 12f, 1f), _selected is not null);
            Button("Inquadra", 172, sy + 46, 74, FrameSelection);
            Button("Scala -", 14, sy + 69, 73, () => EditorTransformSelection(0f, 1f / 1.1f), _selected is not null);
            Button("Scala +", 93, sy + 69, 73, () => EditorTransformSelection(0f, 1.1f), _selected is not null);
            Button("Partenza", 172, sy + 69, 74, () => _editorTool = EditorTool.Spawn, chosen: _editorTool == EditorTool.Spawn);
            Button("Quota -", 14, sy + 92, 73, () => ShiftSelectedHeight(-0.25f), _selected is not null);
            Button("Quota +", 93, sy + 92, 73, () => ShiftSelectedHeight(0.25f), _selected is not null);
            Text("Alt + trascina: quota", 14, sy + 117, soft);
        }
        Button("Annulla", 14, h - 61, 112, () => EditorHistory(false), _map.CanUndo);
        Button("Ripristina", 132, h - 61, 114, () => EditorHistory(true), _map.CanRedo);

        if (EditorPlacementPreview is { } preview) DrawEditorSelection(preview, width, height, s, accent);
        else if (_selected is { } active) DrawEditorSelection(active, width, height, s, accent);
        DrawEditorBrush(width, height, s, accent);
        _hud.Rect(0, height - 32 * s, width, 32 * s, panel);
        string tool = _editorTool switch
        {
            EditorTool.Raise => "Solleva", EditorTool.Lower => "Abbassa", EditorTool.Flatten => $"Spiana a {_flattenLevel:0.0} m", EditorTool.Smooth => "Leviga",
            EditorTool.EraseObjects => $"Gomma: solo {EditorCategoryName} / Clic e trascina / Ctrl+Z: annulla",
            EditorTool.Path => "Disegna sentiero", EditorTool.ErasePath => "Cancella sentiero", EditorTool.Place => (_patchMode && _libraryKind == MapObjectKind.Tree ? "Dipingi macchie" : "Clic: piazza") + $" / Alt + rotella: scala {_placementScale:0.00} / Ctrl + rotella: ruota {_placementYaw * 180f / MathF.PI:0} gradi",
            EditorTool.Move => "Sposta oggetto", EditorTool.Spawn => "Imposta la partenza", _ => "Seleziona e trascina / Alt + rotella: scala / Ctrl + rotella: ruota / Esc: annulla",
        };
        Text(tool, 10, h - 27, accent);
        Text($"WASD: vola / Spazio: sali / Destro: guarda / Destro + Q-E: quota / Shift: rapido / Destro + rotella: {_editorCamera.Speed:0.#} m/s", 10, h - 13, soft);
        if (_brushPoint is { } hit && BrushTool)
        {
            string level = $"Terreno {hit.Y:0.0} m / Acqua {TerrainField.WaterLevel:0.0} m";
            _hud.Text(level, width - Hud.TextWidth(level, s) - 12 * s, 48 * s, s, white);
        }
        // Status lives above the view, so brush and library instructions never conceal save failures.
        Text(_editorStatus, EditorPanelWidth + 9, 47, soft);
        _hud.End();
        _icons.Begin(width, height);
        foreach (var icon in _catalogIcons)
        {
            if (icon.Kind == MapObjectKind.AnimalGroup)
                _icons.DrawAnimal(icon.Variant switch { 0 => _pigModel, 1 => _chickModel, _ => _rabbitModel }, icon.X, icon.Y, icon.Size);
            else _icons.DrawMapObject(icon.Kind, icon.Variant, icon.Kind == MapObjectKind.Stone ? _stones.IconVertices(icon.Variant) : null, icon.X, icon.Y, icon.Size);
        }
        _icons.End();
        _hud.Begin(width, height);
        if (_map.Snapshot.Spawn is { } spawn) EditorWorldLabel(spawn + Vector3.UnitY, "+ PARTENZA", width, height, s, accent);
        foreach (var group in _map.Snapshot.AnimalGroups)
        {
            if (Vector3.DistanceSquared(group.Position, _editorCamera.Position) > 200f * 200f) continue;
            var clip = Vector4.Transform(new Vector4(group.Position + Vector3.UnitY * 1.8f, 1f), _viewProjection);
            if (clip.W <= 0.1f) continue;
            var pixel = new Vector2((clip.X / clip.W + 1f) * width / 2f, (1f - clip.Y / clip.W) * height / 2f);
            if (!EditorViewport(pixel)) continue;
            string label = $"+ {MapCatalog.Name(group)} / {group.Count}";
            float w = Hud.TextWidth(label, s);
            var box = new Vector4(pixel.X - w / 2f - 2 * s, pixel.Y - 2 * s, w + 4 * s, 12 * s);
            _hud.Rect(box.X, box.Y, box.Z, box.W, panel);
            _hud.TextCentered(label, pixel.X, pixel.Y, s, accent);
            if (_editorTool != EditorTool.EraseObjects || _editorCategory == EditorCategory.Animals) _editorButtons.Add((box, () =>
            {
                if (_editorTool == EditorTool.EraseObjects)
                {
                    if (_editorCategory != EditorCategory.Animals) return;
                    _map.BeginGesture(); _leftGesture = true; _lastDab = null;
                    _erasedInGesture = _map.RemoveAll([group]);
                    _editorStatus = $"Gomma gruppi animali: {_erasedInGesture} rimossi.";
                    ApplyMap(); return;
                }
                _groupCount = group.Count; _groupRoam = group.Roam;
                var mouse = EditorPixel(_editorPointer);
                StartEditorDrag(group, mouse, EditorGround(mouse));
            }, true));
        }
        _hud.End();
    }

    private void EditorWorldLabel(Vector3 at, string text, int width, int height, int scale, Vector4 color)
    {
        var clip = Vector4.Transform(new Vector4(at, 1f), _viewProjection);
        if (clip.W > 0.1f) _hud.TextCentered(text, (clip.X / clip.W + 1f) * width / 2f, (1f - clip.Y / clip.W) * height / 2f, scale, color);
    }

    private void DrawEditorBrush(int width, int height, int scale, Vector4 color)
    {
        bool patch = _editorTool == EditorTool.Place && _patchMode && _libraryKind == MapObjectKind.Tree;
        if (_brushPoint is not { } at || !BrushTool && !patch || _mouseCaptured) return;
        float radius = EditorBrushRadius;
        float soft = _editorTool == EditorTool.EraseObjects ? 0f : PathTool ? _pathSoftness : _brushSoftness;
        if (_editorTool == EditorTool.EraseObjects) color = new(1f, 0.48f, 0.42f, 1f);
        void Ring(float r, Vector4 tint)
        {
            Vector2? previous = null;
            for (int i = 0; i <= 72; i++)
            {
                float a = MathF.Tau * i / 72f;
                var point = at + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
                point.Y = _terrainField.Height(point.X, point.Z) + 0.15f;
                var clip = Vector4.Transform(new Vector4(point, 1f), _viewProjection);
                Vector2? pixel = clip.W > 0.1f ? new Vector2((clip.X / clip.W + 1f) * width / 2f, (1f - clip.Y / clip.W) * height / 2f) : null;
                if (pixel is { } p && previous is { } q && EditorViewport(p) && EditorViewport(q) && p.X < width && q.X < width)
                    _hud.Line(p, q, Math.Max(1, scale), tint);
                previous = pixel;
            }
        }
        Ring(radius, color);
        if (soft > 0.05f && soft < 0.95f) Ring(radius * (1f - soft), color with { W = 0.4f });
    }
}
