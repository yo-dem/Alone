using System.Numerics;
using Alone.World;

namespace Alone;

public sealed partial class Game
{
    // One bounded launch with frames at 24/34/44 s. Shared handlers, no hardware input injection.
    private static readonly bool EditorPreviewCheck = Environment.GetEnvironmentVariable("ALONE_EDITOR_PREVIEW_CHECK") == "1";
    private Vector2? _editorPreviewCheckPixel;

    private void RunEditorPreviewCheck()
    {
        if (!IntroOver) return;
        void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException("EDITOR PREVIEW CHECK: " + what); }
        if (_editorCheckStep == 0 && _shotClock >= 18)
        {
            Check(_editing, "editor non aperto");
            var spawn = _spawn ??= FindSpawn();
            var target = new Vector3(spawn.X + 8, _terrainField.Height(spawn.X + 8, spawn.Y), spawn.Y);
            _editorCamera.Yaw = 0f; _editorCamera.Pitch = -0.45f;
            _editorCamera.Position = target - _editorCamera.Look * 12f;
            _editorTab = EditorTab.Objects; _editorCategory = EditorCategory.Rocks;
            ChooseEditorAsset(MapObjectKind.Stone, 2);
            var size = _window.FramebufferSize;
            _editorPreviewCheckPixel = new(size.X * 0.58f, size.Y * 0.55f);
            Console.WriteLine("EDITOR PREVIEW CHECK: roccia provvisoria nel viewport, nessuna posa.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 1 && _shotClock >= 28)
        {
            Check(EditorPlacementPreview is { Kind: MapObjectKind.Stone }, "anteprima roccia assente");
            var before = _map.Snapshot;
            EditorObjectScroll(7f, true, false); EditorObjectScroll(3f, false, true);
            var preview = EditorPlacementPreview!;
            Check(preview.Scale.X > 2.7f && MathF.Abs(preview.Yaw - MathF.PI / 4f) < 0.001f, "scala o rotazione ignorata");
            Check(ReferenceEquals(_map.Snapshot, before), "la rotella ha alterato la mappa");
            Console.WriteLine("EDITOR PREVIEW CHECK: roccia ingrandita e ruotata di 45 gradi senza modificare la mappa.");
            _editorCheckStep++;
        }
        else if (_editorCheckStep == 2 && _shotClock >= 38)
        {
            var preview = EditorPlacementPreview!;
            Check(_brushPoint is not null, "puntatore non sul terreno");
            PlaceEditorObject(_brushPoint!.Value);
            Check(_selected is { } placed && placed with { Id = 0 } == preview, "posa diversa dall'anteprima");
            _brushPoint = null; Check(EditorPlacementPreview is null, "anteprima rimasta fuori dal canvas");
            _editorCategory = EditorCategory.Trees; ChooseEditorAsset(MapObjectKind.Tree, 0);
            _editorPreviewCheckPixel += new Vector2(_window.FramebufferSize.X * 0.15f, 0f);
            Console.WriteLine("EDITOR PREVIEW CHECK: posa identica confermata, uscita dal canvas e anteprima albero verificate.");
            _editorCheckStep++;
        }
    }
}
