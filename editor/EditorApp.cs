using System.Diagnostics;
using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

/// <summary>
/// The map editor, a program of its own (16 October 2026: out of the game, the user's decision):
/// a window round the shared world (<see cref="WorldScene"/>), a free camera and the tools that
/// author a map over the world of a seed (<see cref="MapEditor"/>), saved in Alone/maps
/// (<see cref="MapStorage"/>). Its "Prova" starts the game, a separate process, in the map.
/// Which map: <c>--map file.json</c>, or the map of <c>--seed N</c> (by default the standard seed).
/// </summary>
public sealed partial class EditorApp : IDisposable
{
    private const float MouseSensitivity = 0.0025f;
    private const double AutosaveSeconds = 20;
    private const float FieldOfView = 70f * MathF.PI / 180f;
    private const float NearPlane = WorldScene.NearPlane, FarPlane = WorldScene.FarPlane;
    private static readonly Vector2D<int> WindowedSize = new(1280, 720);
    private static readonly bool LogHud = Environment.GetEnvironmentVariable("ALONE_FPS_LOG") == "1";

    private readonly IWindow _window;
    private GL _gl = null!;
    private IInputContext _input = null!;
    private IKeyboard _keyboard = null!;
    private Hud _hud = null!;
    private IconRenderer _icons = null!;
    private WorldScene _scene = null!;
    private readonly WorldScene.Frame _frame = new();
    private readonly FrameShots _shots = new("Alone Editor");

    // The map and the world it is drawn over. (Fields, not the scene's properties, so that the
    // headless checks can give an editor without a window the pieces it works on.)
    private readonly string? _mapPath;
    private readonly int _seed;
    private MapEditor _map = null!;
    private string? _mapLoadError;
    private TerrainField _terrainField = null!;
    private TreeField _treeField = null!;
    private Stones _stoneField = null!;
    private Pigs _pigs = null!, _rabbits = null!, _chicks = null!;
    private TreeRenderer _trees => _scene.Trees;
    private StoneRenderer _stones => _scene.Stones;
    private Trail _path => _scene.Path;
    private KenneyPetRenderer _pigModel => _scene.PigModel;
    private KenneyPetRenderer _rabbitModel => _scene.RabbitModel;
    private KenneyPetRenderer _chickModel => _scene.ChickModel;
    private IEnumerable<(Pigs Herds, KenneyPetRenderer? Model)> Herds => [(_pigs, _scene?.PigModel), (_rabbits, _scene?.RabbitModel), (_chicks, _scene?.ChickModel)];

    private bool _editing = true; // (always: kept for the parts written when the editor lived in the game)
    private readonly EditorCamera _editorCamera = new();
    private MapObject? _selected;
    private enum EditorTool { Select, Move, Place, Spawn, Raise, Lower, Flatten, Smooth, Path, ErasePath, EraseObjects }
    private EditorTool _editorTool;
    private string _editorStatus = "Scegli un oggetto o aggiungine uno dalla libreria.";
    private double _mapSaveTimer;
    private readonly List<(Vector4 Box, Action Run, bool Enabled)> _editorButtons = [];
    private readonly Dictionary<int, (Vector3 Low, Vector3 High)> _editorTreeBounds = new();

    private bool _mouseCaptured;
    private bool _windowFocused = true;
    private Vector2? _lastMouse;
    private double _time;
    private int _frames;
    private double _titleTimer;
    private Matrix4x4 _viewProjection;
    private Process? _test; // the game started by "Prova", while it runs

    public EditorApp(string[] args)
    {
        string? Arg(string name) => Array.IndexOf(args, name) is int i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        _mapPath = Arg("--map") is { } path ? Path.GetFullPath(path) : null;
        _seed = int.TryParse(Arg("--seed"), out int seed) ? seed : SaveData.DefaultSeed;
        var options = WindowOptions.Default with
        {
            Size = WindowedSize,
            Title = "Alone - editor mappa",
            VSync = Environment.GetEnvironmentVariable("ALONE_NO_VSYNC") != "1",
            // 3.3 core + forward compatible also runs on macOS (which caps at 4.1), as the game.
            API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3)),
        };
        _window = Window.Create(options);
        _window.Load += OnLoad;
        _window.Update += OnUpdate;
        _window.Render += OnRender;
        _window.FramebufferResize += size => { _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y); _scene.Post.Resize(size.X, size.Y); };
        _window.Closing += OnClosing;
        _window.FocusChanged += OnFocusChanged;
    }

    public void Run() => _window.Run();

    /// <summary>The file this map is saved to: the one given, or that of its seed in Alone/maps (or none: ALONE_MAP=none, ALONE_SAVE=none).</summary>
    private string? MapPath => _mapPath ?? MapStorage.PathFor(_map?.Seed ?? _seed);

    private void OnLoad()
    {
        _gl = GL.GetApi(_window);
        _input = _window.CreateInput();
        _keyboard = _input.Keyboards[0];
        _keyboard.KeyDown += OnKeyDown;
        foreach (var mouse in _input.Mice)
        {
            mouse.MouseMove += OnMouseMove;
            mouse.MouseDown += OnMouseDown;
            mouse.MouseUp += OnMouseUp;
            mouse.Scroll += OnScroll;
        }
        _hud = new Hud(_gl);
        _icons = new IconRenderer(_gl);
        _scene = new WorldScene(_gl);
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_TIME"), System.Globalization.CultureInfo.InvariantCulture, out float timeOfDay))
            _scene.DayCycle.TimeOfDay = timeOfDay;
        // The world is built on worker threads at a lower priority, as in the game.
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
        LoadMap();
        _scene.Build(_map.Seed, _map);
        _terrainField = _scene.TerrainField;
        _treeField = _scene.TreeField;
        _stoneField = _scene.StoneField;
        (_pigs, _rabbits, _chicks) = (_scene.Pigs, _scene.Rabbits, _scene.Chicks);
        // The camera starts above and behind where the map's games start, looking down at it.
        var start = _map.Snapshot.Spawn ?? new Vector3(_scene.Spawn.X, _terrainField.Height(_scene.Spawn.X, _scene.Spawn.Y), _scene.Spawn.Y);
        _editorCamera.Yaw = 0f;
        _editorCamera.Pitch = -0.55f;
        _editorCamera.Position = start - new Vector3(14f, 0f, 0f) + new Vector3(0f, 16f, 0f);
        if (_mapLoadError is not null) _editorStatus = "Mappa illeggibile: " + _mapLoadError;
        _gl.Enable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.CullFace);
        _gl.Viewport(0, 0, (uint)_window.FramebufferSize.X, (uint)_window.FramebufferSize.Y);
        _scene.Post.Resize(_window.FramebufferSize.X, _window.FramebufferSize.Y);
        SetMouseCaptured(false);
    }

    private void LoadMap()
    {
        _mapLoadError = null;
        try { _map = _mapPath is not null && File.Exists(_mapPath) ? MapStorage.LoadFile(_mapPath) : MapStorage.Load(_seed, MapStorage.PathFor(_seed)); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            _mapLoadError = e.Message;
            Console.Error.WriteLine($"Mappa non caricata: {e.Message}");
            _map = new MapEditor(new MapDocument { Seed = _seed });
        }
    }

    private bool SaveMap()
    {
        FinishEditorGesture();
        if (_mapLoadError is not null) { _editorStatus = "Mappa illeggibile: file originale conservato."; return false; }
        if (!_map.Dirty) return true;
        try
        {
            bool written = MapStorage.Write(_map, MapPath);
            _editorStatus = written ? "Mappa salvata." : "Sessione temporanea: salvataggio disattivato.";
            _mapSaveTimer = 0;
            return written || MapPath is null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Mappa non salvata: {e.Message}");
            _editorStatus = "Salvataggio fallito. Le modifiche restano in memoria.";
            return false;
        }
    }

    /// <summary>
    /// "Prova" (F5): the map is saved and the game started on it, a separate process (from its
    /// spawn, writing nothing of the player's save). The editor stays open; one test at a time.
    /// </summary>
    private void TestMap()
    {
        if (!SaveMap()) return;
        if (MapPath is not { } path || !File.Exists(path)) { _editorStatus = "Prova: salva prima la mappa in un file."; return; }
        if (_test is { HasExited: false }) { _editorStatus = "La prova e' gia' aperta."; return; }
        string folder = AppContext.BaseDirectory;
        string game = Path.Combine(folder, OperatingSystem.IsWindows() ? "Alone.exe" : "Alone");
        var start = File.Exists(game) ? new ProcessStartInfo(game) : new ProcessStartInfo("dotnet") { ArgumentList = { Path.Combine(folder, "Alone.dll") } };
        start.ArgumentList.Add("--map");
        start.ArgumentList.Add(path);
        start.UseShellExecute = false;
        start.WorkingDirectory = folder;
        try
        {
            _test = Process.Start(start);
            _editorStatus = "Prova avviata in una finestra a parte. La mappa resta aperta qui.";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _editorStatus = "Prova non avviata: " + e.Message;
        }
    }

    private void ApplyMap()
    {
        var terrainArea = _scene.ApplyMap();
        if (_selected is { Id: > 0 } selected)
            _selected = _map.Snapshot.Objects.FirstOrDefault(o => o.Id == selected.Id);
        else if (_selected is { } natural && terrainArea.Contains(natural.Position.X, natural.Position.Z))
            _selected = null;
        if (_editorTool != EditorTool.EraseObjects && !(_editorTool == EditorTool.Place && _patchMode)) _editorStatus = "Modifica applicata.";
    }

    private bool Ctrl => _keyboard.IsKeyPressed(Key.ControlLeft) || _keyboard.IsKeyPressed(Key.ControlRight)
        || _keyboard.IsKeyPressed(Key.SuperLeft) || _keyboard.IsKeyPressed(Key.SuperRight); // (Cmd on the Mac)

    private void OnUpdate(double deltaTime)
    {
        _time += deltaTime;
        float dt = (float)Math.Min(deltaTime, 0.05);
        RunEditorCheck();
        UpdateEditor(dt, deltaTime);
    }

    private void UpdateEditor(float dt, double elapsed)
    {
        UpdateEditorNavigation(elapsed);
        var eye = _editorCamera.Position;
        _treeField.Update(eye);
        _scene.UpdateRenderers(eye);
        _scene.SeaFloor.Update(eye);
        _scene.BlockRenderer.Update(_scene.Blocks);
        _scene.Indoor.Update(_scene.Blocks, eye, _time);
        _pigs.Preview(eye, dt); _chicks.Preview(eye, dt); _rabbits.Preview(eye, dt);
        _mapSaveTimer += elapsed;
        if (!_map.InGesture && _map.Dirty && _mapSaveTimer > AutosaveSeconds) { SaveMap(); _mapSaveTimer = 0; }
        UpdateTitle(elapsed);
    }

    private void OnRender(double deltaTime)
    {
        _frames++;
        _shots.Clock += deltaTime;
        var size = _window.FramebufferSize;
        if (size.X == 0 || size.Y == 0) return; // minimised
        var eye = _editorCamera.Position;
        var look = _editorCamera.Look;
        var view = Matrix4x4.CreateLookAt(eye, eye + look, Vector3.UnitY);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)size.X / size.Y, NearPlane, FarPlane);
        _viewProjection = view * projection;
        _scene.Profiler.BeginFrame();
        if (_scene.PrepareFrame(eye)) { _window.Close(); return; }
        var f = _frame;
        (f.Eye, f.Look, f.View, f.Projection, f.FieldOfView, f.Width, f.Height) = (eye, look, view, projection, FieldOfView, size.X, size.Y);
        (f.Time, f.DeltaTime, f.Ripples, f.ShadowCenter) = (_time, deltaTime, false, eye);
        f.Actors = _ => DrawEditorPlacementPreview();
        _scene.Render(f);
        DrawEditor(size.X, size.Y);
        _scene.Profiler.EndFrame();
        var (close, _) = _shots.AfterFrame(_gl, size.X, size.Y, _time, LogHud);
        if (close) _window.Close();
    }

    private void UpdateTitle(double elapsed)
    {
        _titleTimer += elapsed;
        if (_titleTimer < 0.5) return;
        int fps = (int)(_frames / _titleTimer);
        var p = _editorCamera.Position;
        string file = MapPath is { } path ? Path.GetFileName(path) : "mappa temporanea";
        _window.Title = $"Alone - editor mappa | {file}{(_map.Dirty ? " *" : "")} | seme {_map.Seed} | {p.X:0} {p.Y:0} {p.Z:0} | {fps} FPS";
        if (LogHud) Console.WriteLine(_window.Title);
        _titleTimer = 0;
        _frames = 0;
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        if (!_windowFocused) return;
        if (key == Key.Escape)
        {
            if (_map.InGesture || _activeEditorSlider is not null) FinishEditorGesture(cancel: true);
            else if (_mouseCaptured) SetMouseCaptured(false);
            return;
        }
        if (key == Key.F5) { TestMap(); return; }
        if (key == Key.F11) { _window.WindowState = _window.WindowState == WindowState.Fullscreen ? WindowState.Normal : WindowState.Fullscreen; return; }
        EditorKey(key);
    }

    private void OnMouseMove(IMouse mouse, Vector2 position)
    {
        _editorPointer = position;
        if (!_mouseCaptured) return;
        if (_lastMouse is { } last)
        {
            var delta = position - last;
            // (Left and right the other way round from the game: the user's wish, 16 October 2026.)
            _editorCamera.Turn(new Vector2(-delta.X, -delta.Y) * MouseSensitivity);
        }
        _lastMouse = position;
    }

    private void OnMouseDown(IMouse mouse, MouseButton button)
    {
        if (!_windowFocused) return;
        EditorClick(mouse, button);
    }

    private void OnScroll(IMouse mouse, ScrollWheel wheel)
    {
        if (!_windowFocused) return;
        var pixel = EditorPixel(mouse.Position);
        ScrollEditor(wheel.Y, EditorViewport(pixel), Inside(pixel, _catalogBox));
    }

    private void SetMouseCaptured(bool captured)
    {
        _mouseCaptured = captured;
        _lastMouse = null;
        foreach (var mouse in _input.Mice)
            mouse.Cursor.CursorMode = captured ? CursorMode.Raw : CursorMode.Normal;
    }

    private void OnFocusChanged(bool focused)
    {
        _windowFocused = focused;
        if (focused) return;
        FinishEditorGesture();
        if (_input is not null) SetMouseCaptured(false);
    }

    // GL resources must be freed here, while the context is still current.
    private void OnClosing()
    {
        SaveMap();
        _scene?.Dispose();
        _editorPreviewRenderer?.Dispose();
        _hud?.Dispose();
        _icons?.Dispose();
        _input?.Dispose();
    }

    public void Dispose() => _window.Dispose();
}
