using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

public sealed partial class Game : IDisposable
{
    private const float MouseSensitivity = 0.0025f;
    private const double AutosaveSeconds = 20;
    private const float FastTimeScale = 60f;     // hold T/R to advance/reverse the day
    private const float FieldOfView = 70f * MathF.PI / 180f;
    private const float EyesFieldOfView = 85f * MathF.PI / 180f; // (through the eyes a wider view: the user's wish, 14 October 2026)
    /// <summary>The vertical angle of the view now: wider through the eyes.</summary>
    private float ViewAngle => float.Lerp(FieldOfView, EyesFieldOfView, FirstViewEased);
    private const float NearPlane = WorldScene.NearPlane, FarPlane = WorldScene.FarPlane;

    private readonly IWindow _window;
    private GL _gl = null!;
    private IInputContext _input = null!;
    private IKeyboard _keyboard = null!;
    // The world and its drawing (WorldScene, shared with the map editor); the names below are its
    // parts, as the game has always called them.
    private WorldScene _scene = null!;
    private TerrainField _terrainField => _scene.TerrainField;
    private TreeField _treeField => _scene.TreeField;
    private TreeRenderer _trees => _scene.Trees;
    private GrassRenderer _grass => _scene.Grass;
    private TerrainRenderer _terrain => _scene.Terrain;
    private SeaFloorMap _seaFloor => _scene.SeaFloor;
    private Ground _ground => _scene.Ground;
    private Chickens _chickens => _scene.Chickens;
    private Pigs _pigs => _scene.Pigs;
    private Blocks _blocks => _scene.Blocks;
    private BlockRenderer _blockRenderer => _scene.BlockRenderer;
    private Debris _debris => _scene.Debris;
    private Fruits _fruits => _scene.Fruits;
    private Walkers _walkers => _scene.Walkers;
    private IndoorMap _indoor => _scene.Indoor;
    private PostProcess _post => _scene.Post;
    private GpuProfiler _profiler => _scene.Profiler;
    private DayCycle _dayCycle => _scene.DayCycle;
    private Weather _weather => _scene.Weather;
    private MapEditor _map => _scene.Map;
    private SkinnedAnimalRenderer _cat = null!;
    // What the character carries, the sword's model, and the view: from behind or through its eyes.
    private readonly Carried _carried = new();
    // Free look: while the right button is held the mouse turns the camera round the character
    // (these angles, added to the player's own) and not the way it walks; let go, they ease back
    // to nothing and the camera is behind again in about half a second.
    private float _orbitYaw, _orbitPitch;
    private const float OrbitReturn = 8f; // (how fast the camera comes back, per second)
    // Debug (ALONE_ORBIT=1.57): the camera held that far round the character (radians), to see it from the side.
    private static readonly float? HeldOrbit = float.TryParse(Environment.GetEnvironmentVariable("ALONE_ORBIT"),
        System.Globalization.CultureInfo.InvariantCulture, out float orbit) ? orbit : null;
    // Only when chosen (Ctrl + wheel past the nearest) the view glides to the character's eyes in
    // FirstViewSeconds and it is seen as in Minecraft: the body is not drawn, what the hand holds
    // shows low on the right and swings quickly (MineSwing). Nothing takes it there by itself any
    // more (TestPersona, 15 October 2026: the pickaxe in the hand did for a while; before, cover,
    // a cavity or looking down at a block).
    private float _firstView; // 0 behind the character, 1 at its eyes
    // With something that breaks in the hand, from behind, the view aims past the character (at a
    // point AimAhead in front of it and AimHeight over its feet) instead of at it: the character
    // sits under the middle of the screen, which is free for the cross and what it is on.
    private float _aiming; // 0 at the character, 1 past it
    private const float AimSeconds = 0.3f, AimAhead = 1.6f, AimHeight = 1.1f;
    private const float AimClearHead = 1.45f, AimClearAngle = 0.07f; // (the top of the head over the feet, and how far over it the middle of the screen stays: radians)
    private float AimingEased => _aiming * _aiming * (3f - 2f * _aiming);
    private bool _eyesChosen = Environment.GetEnvironmentVariable("ALONE_EYES") == "1"; // (Ctrl + wheel past the nearest: the first person, under cover or not; debug: ALONE_EYES=1)
    // Through the eyes what is held sways with the character: a bob with the steps (_bobPhase, as
    // much as it walks: _bobWeight), a slow breath, and a lag behind the turns of the view (_lagYaw,
    // _lagPitch follow the player's own a little late).
    private float _bobPhase, _bobWeight, _lagYaw, _lagPitch;
    private const float BobPerMetre = 2.6f, BobSide = 0.022f, BobUp = 0.016f, Breath = 0.006f, LagRate = 10f, LagReach = 0.25f, LagMost = 0.07f;
    private const float FirstViewSeconds = 0.5f;
    private const float FirstViewOutSeconds = 1.4f; // (going back behind is a slower glide: in half a second it seemed a jump, the user said)
    private const float FirstViewEyes = 1.5f; // (over the feet: higher than the adventurers' eyes, 1.02, which made the view seem to shrink on going in, the user said)
    private const float FirstViewBodyGone = 0.9f; // (how far along the glide the body stops being drawn: the camera is about to enter it)
    private const float MineSwing = 0.3f; // (seconds a swing through the eyes: six of Minecraft's ticks)
    private const float MineLandsAt = 0.5f; // (how far through a quick swing it lands)
    private float FirstViewEased => _firstView * _firstView * (3f - 2f * _firstView);
    private bool ThroughEyes => FirstViewEased >= FirstViewBodyGone;
    private Vector3 EyesAt => _player.VisualPosition + new Vector3(0f, FirstViewEyes, 0f);
    private Vector3 CameraRight
    {
        get
        {
            float yaw = _player.Yaw + _orbitYaw;
            return new(-MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        }
    }
    // (With the sword in hand the right button guards instead: UpdateSword.)
    private bool FreeLook => _mouseCaptured && !_menu.Open && _carried.Held != Weapon.Sword && _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Right));
    /// <summary>The way the camera looks: the player's own, turned by the free look.</summary>
    private Vector3 CameraLook
    {
        get
        {
            // (Up to CameraPitchStop: looking higher than that no longer moves the camera, it tilts the view.)
            float yaw = _player.Yaw + _orbitYaw, pitch = MathF.Min(CameraPitch, CameraPitchStop);
            return new(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Sin(pitch), MathF.Cos(pitch) * MathF.Sin(yaw));
        }
    }
    /// <summary>How high the player looks (radians), the free look counted in.</summary>
    private float CameraPitch => Math.Clamp(_player.Pitch + _orbitPitch, -OrbitPitchLimit, OrbitPitchLimit);
    private const float CameraPitchStop = 0.35f;
    private const float OrbitPitchLimit = 1.45f;
    // The path left in the grass: where the player walked (a place every TrailStep metres), each
    // lying flat for TrailHold seconds and then rising again until TrailSeconds have passed.
    private const float TrailStep = 0.7f, TrailHold = 1.5f, TrailSeconds = 7f;
    private readonly List<(Vector3 At, double Time)> _trail = new();
    private readonly List<Vector4> _trailNow = new();
    private List<Vector4> GrassTrail()
    {
        _trailNow.Clear();
        foreach (var (at, time) in _trail)
        {
            float rising = Math.Clamp(((float)(_time - time) - TrailHold) / (TrailSeconds - TrailHold), 0f, 1f);
            _trailNow.Add(new Vector4(at, 1f - rising * rising * (3f - 2f * rising)));
        }
        return _trailNow;
    }

    // Flowers and reeds pushed over rise again sooner than the grass: down for PlantHold seconds,
    // up by PlantSeconds; the newest places of the same trail, as many as TreeVertex's uPath holds.
    private const float PlantHold = 0.35f, PlantSeconds = 1.7f;
    // Flowers do not wait: let go, they spring back and sway about upright for a second, less and
    // less (PlantSwing at first, dying away at PlantSwingFade a second, PlantSwingRate radians a second).
    private const float PlantSwing = 0.8f, PlantSwingFade = 4f, PlantSwingRate = 12f;
    private readonly float[] _plantSwing = new float[16];
    private readonly Vector4[] _plantPath = new Vector4[16];
    private ReadOnlySpan<Vector4> PlantPath()
    {
        int count = 0;
        for (int i = _trail.Count - 1; i >= 0 && count < _plantPath.Length; i--)
        {
            float age = (float)(_time - _trail[i].Time);
            if (age >= PlantSeconds) break;
            float rising = Math.Clamp((age - PlantHold) / (PlantSeconds - PlantHold), 0f, 1f);
            _plantSwing[count] = PlantSwing * MathF.Exp(-PlantSwingFade * age) * MathF.Cos(PlantSwingRate * age);
            _plantPath[count++] = new Vector4(_trail[i].At, 1f - rising * rising * (3f - 2f * rising));
        }
        return _plantPath.AsSpan(0, count);
    }

    // The swimmer rides the swell like the lotus, and is drawn a little higher the more it leans
    // into the water (its head stays out); _afloat eases both in and out at the shore.
    private float _afloat;
    private const float SurfaceFade = 0.8f;
    private Vector3 CatFeet
    {
        get
        {
            Vector3 feet = _player.VisualPosition - new Vector3(0f, Skeletons.SinkDepth * DeathSink, 0f);
            if (_afloat < 0.001f) return feet;
            float swell = WaterRenderer.SwellHeight(new Vector2(feet.X, feet.Z), (float)_time, TerrainField.WaterLevel - _terrainField.Height(feet.X, feet.Z));
            // (Diving, the swell and the lift that keeps the head out fade over the first SurfaceFade
            // metres under the floating depth: down by the floor the swimmer is where its feet are.)
            float surface = Math.Clamp(1f - (TerrainField.WaterLevel - Player.FloatDepth - feet.Y) / SurfaceFade, 0f, 1f);
            return feet + new Vector3(0f, _afloat * surface * (swell + _cat.SwimRise), 0f);
        }
    }
    // Debug (ALONE_SWIM=2): the swimming strokes at that speed wherever the character is, to see them out of the water.
    private static readonly float? TestSwim = float.TryParse(Environment.GetEnvironmentVariable("ALONE_SWIM"),
        System.Globalization.CultureInfo.InvariantCulture, out float testSwim) ? testSwim : null;
    // Debug (ALONE_DIVE=1): the swimmer drawn as if that far under the surface (0 to 1), with ALONE_SWIM.
    private static readonly float? TestDive = float.TryParse(Environment.GetEnvironmentVariable("ALONE_DIVE"),
        System.Globalization.CultureInfo.InvariantCulture, out float testDive) ? testDive : null;
    private static readonly bool AutoWalk = Environment.GetEnvironmentVariable("ALONE_WALK") == "1";
    private static readonly double AutoDashAt = double.TryParse(Environment.GetEnvironmentVariable("ALONE_DASH"),
        System.Globalization.CultureInfo.InvariantCulture, out double dashAt) ? dashAt : double.PositiveInfinity;
    private const double DoubleTapWindow = 0.3; // seconds between two W presses to start sprinting
    private double _lastForwardTap = double.NegativeInfinity;
    private bool _dashing; // latched by double-tapping W, until W is released or the breath runs out
    private Matrix4x4 _viewProjection; // of the frame being drawn (the HUD places the tree's bar with it)
    private float _strikeWas = -1f; // how far the blow had got a step ago (to tell when it lands)
    // Changing what is held is a gesture: the hand goes back over the shoulder with the old thing,
    // which goes out of sight behind the back, and comes forward with the new one (StowSeconds in
    // all; the first half of the pack's throw, there and back). _shown is what the hand shows meanwhile.
    private const float StowSeconds = 0.6f;
    private static readonly SkinnedAnimalRenderer.Blow[] StowGesture = [new("Throw", 0f, StowReach, StowSeconds / 2f), new("Throw", StowReach, 0f, StowSeconds / 2f)];
    private const float StowReach = 0.55f; // (when in the clip the hand is farthest behind)
    private Hand _shown; // (what the right hand shows: it follows the choice half-way through the gesture)

    /// <summary>What is in the right hand: a tool, or nothing.</summary>
    private readonly record struct Hand(Weapon? Tool);

    /// <summary>What the player has chosen for the right hand.</summary>
    private Hand Chosen => new(_carried.Held);
    private double _stowSince = double.NegativeInfinity;
    private bool Stowing => _time - _stowSince < StowSeconds;
    // Debug (ALONE_SWAP=10): one notch of the wheel at 10 s, to photograph the change.
    private static readonly double AutoSwapAt = double.TryParse(Environment.GetEnvironmentVariable("ALONE_SWAP"),
        System.Globalization.CultureInfo.InvariantCulture, out double swapAt) ? swapAt : double.PositiveInfinity;
    private bool _autoSwapped;
    private StaticModel _sword = null!, _pickaxe = null!, _axe = null!, _lantern = null!;
    // A wheel sends one event a notch, of a size that grows with the speed of the roll (0.1 to ~9
    // on a smooth-scrolling mouse, never two within 12 ms): every event is a step, whatever its size.
    private const double ScrollMinInterval = 0.012; // seconds, on the real clock; nearer events are the same notch
    private double _lastScroll = double.NegativeInfinity;
    private float _cameraZoom = 1f; // the third-person camera's distance, as a multiple of the usual one (Ctrl + wheel)
    private double _balkSeen = double.NegativeInfinity, _ateSeen = double.NegativeInfinity;
    private float _catHeading;
    private static readonly bool CatAutoWalk = Environment.GetEnvironmentVariable("ALONE_CAT_WALK") == "1";
    private readonly List<Vector3> _walkerLights = new();
    private static readonly bool WalkersOn = Environment.GetEnvironmentVariable("ALONE_WALKERS") == "1";
    private Hud _hud = null!;
    private IconRenderer _icons = null!;
    private Player _player = new();

    // Eating fruit where it lies (left button).
    private Interaction _hands = null!;

    private readonly List<(string Text, Vector4 Color, double Until)> _toasts = new();
    // Health (kept from world to world, reset by a new game), and the fruit on this world's trees.
    private readonly Vitals _vitals = new();
    private double _wokeAt = double.NegativeInfinity; // when the player last woke up after dying (the screen comes back from black)
    private const float WakeSeconds = 2.5f;


    private SaveData _save = new();
    private bool _dirty;
    private double _sinceSave;

    private Vector2? _lastMouse;
    private bool _mouseCaptured;
    private double _titleTimer;
    private int _frames;
    private double _time;
    private const double WeatherDoubleTap = 0.4; // seconds between two presses of 2 or 3 for a storm or a blizzard
    private double _lastRainTap = double.NegativeInfinity, _lastSnowTap = double.NegativeInfinity;

    // The menu (Esc; ALONE_MENU=1: open from the start), and what its Info section shows.
    private readonly Menu _menu = new(open: Environment.GetEnvironmentVariable("ALONE_MENU") == "1");
    private bool _windowFocused = true;
    private bool Paused => _menu.Open && IntroOver;
    private string[] _info = [];
    private string _clock = "";

    // A map tried from the map editor (--map file.json, its "Prova"): the game starts in that map's
    // world, from its seed and spawn, and writes nothing of the player's save (a disposable run).
    private readonly string? _mapFile;
    private bool MapTest => _mapFile is not null;

    public Game(string[]? args = null)
    {
        int at = Array.IndexOf(args ?? [], "--map");
        if (at >= 0 && at + 1 < args!.Length) _mapFile = Path.GetFullPath(args[at + 1]);
        var options = WindowOptions.Default with
        {
            Size = WindowedSize,
            Title = _mapFile is null ? "Alone" : "Alone (prova della mappa)",
            VSync = Environment.GetEnvironmentVariable("ALONE_NO_VSYNC") != "1",
            // 3.3 core + forward compatible also runs on macOS (which caps at 4.1).
            API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3)),
        };

        _window = Window.Create(options);
        _window.Load += OnLoad;
        _window.Update += OnUpdate;
        _window.Render += OnRender;
        _window.FramebufferResize += OnFramebufferResize;
        _window.Closing += OnClosing;
        _window.FocusChanged += OnFocusChanged;
    }

    public void Run() => _window.Run();

    private void OnLoad()
    {
        _gl = GL.GetApi(_window);
        if (LogHud) Console.WriteLine($"GPU: {_gl.GetStringS(StringName.Renderer)}");
        _input = _window.CreateInput();
        _keyboard = _input.Keyboards[0];
        _keyboard.KeyDown += OnKeyDown;
        _keyboard.KeyChar += OnKeyChar;

        foreach (var mouse in _input.Mice)
        {
            mouse.MouseMove += OnMouseMove;
            mouse.MouseDown += OnMouseDown;
            mouse.Scroll += OnScroll;
        }
        SetMouseCaptured(!_menu.Open && _windowFocused);

        _hud = new Hud(_gl);
        _icons = new IconRenderer(_gl);
        // The saved game: the health now, each world's changes as it is built.
        if (MapTest) _save = new SaveData { Seed = LoadMap(0).Seed, Options = { SaveWorld = false } };
        else if (SaveGame.Load() is { } save) _save = save;
        if (_save.Vitals is { } vitals) _vitals.Load(vitals);
        _carried.Load(_save.Carried);
        _cameraZoom = Math.Clamp(_save.Options.CameraZoom, MinCameraZoom, MaxCameraZoom);
        // Debug (ALONE_HAND=empty, pickaxe, axe or lantern): the hand for this run, whatever was saved.
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_ZOOM"), System.Globalization.CultureInfo.InvariantCulture, out float zoom))
            _cameraZoom = Math.Clamp(zoom, MinCameraZoom, MaxCameraZoom);
        // (ALONE_HAND=lantern: the lantern in the left hand, the right as it was.)
        if (Enum.TryParse(Environment.GetEnvironmentVariable("ALONE_HAND"), ignoreCase: true, out Weapon tried))
        {
            if (tried == Weapon.Lantern) { if (!_carried.LanternLit) _carried.ToggleLantern(); }
            else _carried.Hold(tried);
        }
        if (Environment.GetEnvironmentVariable("ALONE_HAND") == "empty") _carried.Empty();
        _shown = Chosen;
        // Debug (ALONE_HEALTH=60): start injured, without changing the save.
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_HEALTH"), System.Globalization.CultureInfo.InvariantCulture, out float health))
            _vitals.Load(new VitalsSave(health));
        _scene = new WorldScene(_gl);
        // The world is built on worker threads (terrain, grass, trees) at a lower priority, and the
        // main thread runs above normal: building the world around (the opening) used to take
        // every core, and the frames went down to a few a second.
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
        BuildWorld();
        // The hooded wanderer (debug, ALONE_HERO: another of the pack for this run; ALONE_FOX=1: the fox tried before).
        _cat = Environment.GetEnvironmentVariable("ALONE_FOX") == "1"
            ? new SkinnedAnimalRenderer(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "quaternius", "animals"), SkinnedAnimalRenderer.Fox)
            : new SkinnedAnimalRenderer(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "adventurers"),
                SkinnedAnimalRenderer.Heroes[SkinnedAnimalRenderer.HeroIndex(Environment.GetEnvironmentVariable("ALONE_HERO"))].Profile);
        _sword = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "adventurers", "sword_1handed.gltf"));
        _pickaxe = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "tools", "pickaxe.gltf"));
        _axe = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "tools", "axe.gltf"));
        _lantern = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "tools", "lantern.gltf"), glow: "glass");
        LoadSkeletons();
        if (_save.Options.VSync is { } vsync && Environment.GetEnvironmentVariable("ALONE_NO_VSYNC") != "1") _window.VSync = vsync;

        Respawn();
        if (Environment.GetEnvironmentVariable("ALONE_DEMO") == "1") BuildDemoHouse();
        if (Environment.GetEnvironmentVariable("ALONE_RAIN") == "1") _weather.Toggle();
        if (Environment.GetEnvironmentVariable("ALONE_SNOW") == "1") _weather.StartSnowed();
        if (Environment.GetEnvironmentVariable("ALONE_STORM") == "1") _weather.StartStorm();
        if (Environment.GetEnvironmentVariable("ALONE_BLIZZARD") == "1") _weather.StartSnowed(blizzard: true);
        if (CombatStart) _dayCycle.TimeOfDay = 0.9f;
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_TIME"), System.Globalization.CultureInfo.InvariantCulture, out float timeOfDay))
            _dayCycle.TimeOfDay = timeOfDay;
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_PITCH"), System.Globalization.CultureInfo.InvariantCulture, out float pitch))
            _player.Pitch = pitch;
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_YAW"), System.Globalization.CultureInfo.InvariantCulture, out float yaw))
            _player.Yaw = yaw;
        // Debug (ALONE_WALKERS=1): the walkers are back for this run, with three of them a few metres
        // ahead, whatever the hour (by day they sink away).
        if (WalkersOn)
            for (int i = -1; i <= 1; i++)
            {
                float a = _player.Yaw + i * 0.35f, d = 6f + MathF.Abs(i);
                _walkers.Summon(_player.Position.X + MathF.Cos(a) * d, _player.Position.Z + MathF.Sin(a) * d);
            }
        // Debug (ALONE_CHICKENS=1): a flock 5 m ahead, wherever that is.
        if (Environment.GetEnvironmentVariable("ALONE_PIGS") == "1")
            _pigs.PlaceHerd(new Vector2(_player.Position.X, _player.Position.Z) + new Vector2(MathF.Cos(_player.Yaw), MathF.Sin(_player.Yaw)) * 5f);
        // (ALONE_RABBITS=1, ALONE_CHICKS=1: likewise, to either side.)
        if (Environment.GetEnvironmentVariable("ALONE_RABBITS") == "1")
            _scene.Rabbits.PlaceHerd(new Vector2(_player.Position.X, _player.Position.Z) + new Vector2(MathF.Cos(_player.Yaw - 0.6f), MathF.Sin(_player.Yaw - 0.6f)) * 6f);
        if (Environment.GetEnvironmentVariable("ALONE_CHICKS") == "1")
            _scene.Chicks.PlaceHerd(new Vector2(_player.Position.X, _player.Position.Z) + new Vector2(MathF.Cos(_player.Yaw + 0.6f), MathF.Sin(_player.Yaw + 0.6f)) * 6f);
        // Debug (ALONE_SKELETON=1): the four skeletons rise 7 m ahead, side by side, whatever the hour (by day they flee at once).
        if (Environment.GetEnvironmentVariable("ALONE_SKELETON") is "1" or "still")
            for (int i = 0; i < 4; i++)
            {
                float a = _player.Yaw + (i - 1.5f) * 0.3f;
                var at = new Vector2(_player.Position.X + MathF.Cos(a) * 7f, _player.Position.Z + MathF.Sin(a) * 7f);
                _skeletons.Summon((Skeletons.Kind)i, new Vector3(at.X, _terrainField.Height(at.X, at.Y), at.Y), at).Heading = _player.Yaw + MathF.PI;
            }
        if (Environment.GetEnvironmentVariable("ALONE_CHICKENS") == "1")
            _chickens.PlaceFlock(new Vector2(_player.Position.X, _player.Position.Z) + new Vector2(MathF.Cos(_player.Yaw), MathF.Sin(_player.Yaw)) * 5f);

        _gl.Enable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.CullFace);
        OnFramebufferResize(_window.FramebufferSize);
        SetFullscreen(Environment.GetEnvironmentVariable("ALONE_FULLSCREEN") == "1"); // windowed, for debugging
    }

    private static readonly Vector2D<int> WindowedSize = new(1280, 720);

    /// <summary>
    /// Full screen at the monitor's own resolution (so the display mode does not change and
    /// switching away is quick), or back to a centred window.
    /// </summary>
    private void SetFullscreen(bool fullscreen)
    {
        if (fullscreen)
        {
            // Going full screen lands on the primary monitor whatever the window is on, so move it
            // back to the window's monitor afterwards.
            var monitor = _window.Monitor;
            if (monitor?.VideoMode.Resolution is { } resolution) _window.Size = resolution;
            _window.WindowState = WindowState.Fullscreen;
            if (monitor is not null && _window.Monitor?.Index != monitor.Index) _window.Monitor = monitor;
        }
        else
        {
            _window.WindowState = WindowState.Normal;
            _window.Size = WindowedSize;
            if (_window.Monitor is { } monitor)
                _window.Position = monitor.Bounds.Origin + (monitor.Bounds.Size - WindowedSize) / 2;
        }
    }

    /// <summary>
    /// Moves the game to the next monitor, staying full screen (at that monitor's resolution) or
    /// windowed as it was: the window is centred on the next monitor, then made full screen there.
    /// </summary>
    private void NextMonitor()
    {
        var monitors = Silk.NET.Windowing.Monitor.GetMonitors(_window).ToList();
        if (monitors.Count < 2) return;
        int current = monitors.FindIndex(m => m.Index == _window.Monitor?.Index);
        var next = monitors[(current + 1) % monitors.Count];
        bool fullscreen = _window.WindowState == WindowState.Fullscreen;
        _window.WindowState = WindowState.Normal;
        _window.Size = WindowedSize;
        _window.Position = next.Bounds.Origin + (next.Bounds.Size - WindowedSize) / 2;
        if (fullscreen) SetFullscreen(true);
    }

    // Debug environment variables are listed in docs/engine/debugging.md.
    private static readonly string Skip = Environment.GetEnvironmentVariable("ALONE_SKIP") ?? "";
    private static bool On(string pass) => !Skip.Contains(pass);
    // Where the game starts: a meadow by a lake. ALONE_POS overrides it.
    private static readonly Vector2 Spawn = new(-517f, 128f);
    private static readonly Vector2? SpawnAt = ParsePosition(Environment.GetEnvironmentVariable("ALONE_POS"));
    private static Vector2? ParsePosition(string? text)
    {
        var parts = text?.Split(',');
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return parts is { Length: 2 } && float.TryParse(parts[0], culture, out float x) && float.TryParse(parts[1], culture, out float z)
            ? new Vector2(x, z) : null;
    }
    // Debug (ALONE_EAT=seconds): at that moment, one click of the left button (to film eating).
    private static readonly double AutoEatAt = double.TryParse(Environment.GetEnvironmentVariable("ALONE_EAT"),
        System.Globalization.CultureInfo.InvariantCulture, out double eatAt) ? eatAt : double.MaxValue;
    private bool _autoAte;
    // Debug (ALONE_STRIKE=10): the left button held from 10 s on, to photograph the blows.
    private static readonly double AutoStrikeAt = double.TryParse(Environment.GetEnvironmentVariable("ALONE_STRIKE"),
        System.Globalization.CultureInfo.InvariantCulture, out double strikeAt) ? strikeAt : double.PositiveInfinity;
    // Debug (ALONE_JUMP=seconds): at that moment, a press of the jump key (to film the jump).
    private static readonly double AutoJumpAt = double.TryParse(Environment.GetEnvironmentVariable("ALONE_JUMP"),
        System.Globalization.CultureInfo.InvariantCulture, out double jumpAt) ? jumpAt : double.MaxValue;
    // Debug (ALONE_HOP=phase,turn): the cat held at that phase of the hop up a step (negative: of
    // the hop down), turned by that many radians, to photograph the pose from the side.
    private static readonly float[]? HeldHop = Environment.GetEnvironmentVariable("ALONE_HOP")?.Split(',')
        .Select(part => float.Parse(part, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    private static readonly bool LogHud = Environment.GetEnvironmentVariable("ALONE_FPS_LOG") == "1";
    // Debug (ALONE_HEIGHT=metres): start flying that high above the ground, for a view over the land.
    private static readonly float SpawnHeight = float.TryParse(Environment.GetEnvironmentVariable("ALONE_HEIGHT"),
        System.Globalization.CultureInfo.InvariantCulture, out float height) ? height : 0f;

    private void Respawn(bool afterDeath = false)
    {
        if (_diedAt >= 0d) { _diedAt = -1d; _cat?.ReleasePose(); }
        _swordSwing.Reset(held: true); _swordPressed = false;
        if (_cat is not null) _cat.CancelStrike();
        var spawn = SpawnAt ?? _scene.Spawn;
        _player.Position = new Vector3(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y);
        if (CombatStart && _scene.Antiquities.First is { } temple)
        {
            _player.Position = new Vector3(temple.Center.X, _terrainField.Height(temple.Center.X, temple.Center.Y - 13f), temple.Center.Y - 13f);
            _player.Yaw = MathF.PI / 2f; _player.Pitch = -0.12f;
        }
        if (SpawnAt is null && _map.Snapshot.Spawn is { } authoredSpawn)
            _player.Position = authoredSpawn with { Y = _terrainField.Height(authoredSpawn.X, authoredSpawn.Z) };
        _player.Velocity = Vector3.Zero;
        _catHeading = _player.Yaw;
        _player.Flying = SpawnHeight > 0f && !afterDeath;
        if (_player.Flying) _player.Position += new Vector3(0, SpawnHeight, 0);
    }

    /// <summary>
    /// The damage flash fades; a hard landing hurts. Debug flight has no fall damage.
    /// </summary>
    private void UpdateVitals(float dt)
    {
        if (!IntroOver) return;
        _vitals.Update(dt);
        if (_player.Flying) return;
        float healthBefore = _vitals.Health;
        _vitals.Land(_player.Impact);
        if (_vitals.Health != healthBefore) _dirty = true;
        if (_vitals.Dead) Die();
    }

    /// <summary>
    /// The walkers of the night come for the player (not during the opening, nor in debug flight);
    /// the lit blocks around keep them away. Out of the game for now (the user's choice, while the
    /// direction of the nights is rethought): only ALONE_WALKERS=1 brings them back.
    /// </summary>
    private void UpdateWalkers(float dt)
    {
        if (!WalkersOn || !IntroOver || _player.Flying) return;
        _walkerLights.Clear();
        _blocks.LightsNear(_player.Position, Walkers.LostBeyond + Walkers.LightRadius, _walkerLights);
        float damage = _walkers.Update(_player.Position, _dayCycle.Dark, _blocks.Indoors(_player.Eye), _walkerLights, dt);
        if (damage <= 0f) return;
        _vitals.Damage(damage);
        _dirty = true;
        if (_vitals.Dead) Die();
    }

    /// <summary>
    /// Dying: the player wakes up where the game starts at half health, the screen coming back
    /// from black. Nothing is carried, so nothing is lost.
    /// </summary>
    private void Die()
    {
        if (Dying) return;
        if (LogHud || CombatStart) Console.WriteLine($"Morte a {_player.Position.X:0} {_player.Position.Y:0} {_player.Position.Z:0}");
        // As the skeletons die (the user's wish, 20 October 2026): the body falls on its back, lies
        // there, sinks into the ground; then the player wakes at the start (UpdateDeath).
        _diedAt = _time;
        _swordSwing.Reset(); _swordPressed = false; _guarding = false; _player.Guarding = false;
        _cat.CancelStrike();
        _player.Velocity = _player.Velocity with { X = 0f, Z = 0f };
    }

    private double _diedAt = -1d; // (when the player fell; negative while alive)
    private bool Dying => _diedAt >= 0d;
    private float DeathTime => Dying ? (float)(_time - _diedAt) : 0f;
    // (How far the dead body has sunk, 0 to 1, over the last Skeletons.SinkSeconds of its death.)
    private float DeathSink => Dying ? Math.Clamp((DeathTime - Skeletons.DeathSeconds + Skeletons.SinkSeconds) / Skeletons.SinkSeconds, 0f, 1f) : 0f;

    /// <summary>A step of dying: the fall's pose, and at its end waking at the start.</summary>
    private void UpdateDeath()
    {
        if (!Dying) return;
        _cat.PoseAt("Death_A", MathF.Min(DeathTime, Skeletons.FallSeconds));
        if (DeathTime < Skeletons.DeathSeconds) return;
        Respawn(afterDeath: true);
        _walkers.Clear();
        _vitals.Revive();
        _wokeAt = _time;
        _dirty = true;
    }

    /// <summary>
    /// Builds the world of the saved seed with its map (WorldScene.Build), then what the game adds:
    /// the hands that eat and break, and the player's changes to that world.
    /// </summary>
    private void BuildWorld()
    {
        _scene.Build(_save.Seed, LoadMap(_save.Seed));
        _hands = new Interaction(_terrainField, _blocks, _debris, _fruits, _treeField, _vitals);
        BuildSkeletons();
        LoadWorldState();
    }

    /// <summary>
    /// The map of the world of <paramref name="seed"/> (what the map editor authored over it), or
    /// none if it cannot be read (reported; the world is then as generated).
    /// </summary>
    private MapEditor LoadMap(int seed)
    {
        try
        {
            if (_mapFile is not null) return MapStorage.LoadFile(_mapFile);
            // The map chosen with Carica mappa (if it is still there and of this world), or the seed's own.
            if (_save.MapFile is { } chosen && File.Exists(chosen) && MapStorage.LoadFile(chosen) is { } map && map.Seed == seed) return map;
            return MapStorage.Load(seed, MapStorage.PathFor(seed));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"Mappa non caricata: {e.Message}");
            return new MapEditor(new MapDocument { Seed = seed });
        }
    }

    /// <summary>Restores what the player built and gathered in this world (before anything around is generated).</summary>
    private void LoadWorldState()
    {
        if (!_save.Options.SaveWorld || _save.World is not { } world) return;
        RestoreWorldState(world);
    }

    private void RestoreWorldState(WorldSave world)
    {
        _blocks.Load(world.Blocks);
        _blocks.LoadGrass(world.TornGrass, world.PlantedGrass);
        _treeField.LoadGathered(world.Gathered.Select(g => new Vector3(g.X, g.Y, g.Z)));
        _treeField.LoadPlantedReeds(world.PlantedReeds.Select(r => (new Vector3(r.X, r.Y, r.Z), r.At)));
        _fruits.Load(world.PickedFruit);
    }

    /// <summary>
    /// Debug (ALONE_DEMO=1): a small block house a few metres ahead of the classic spawn: a 6×6 stone
    /// floor, wooden walls three blocks high with a doorway and window openings, a wooden ceiling,
    /// and a crystal block for a lamp. Slabs and stairs make the rest: two stairs up to the doorway,
    /// a canopy of slabs over it, slab eaves all round and a hipped roof of stone stairs.
    /// </summary>
    private void BuildDemoHouse()
    {
        int x0 = (int)MathF.Floor(Spawn.X) + 4, z0 = (int)MathF.Floor(Spawn.Y) - 3;
        const int size = 6;
        int floor = 0;
        for (int x = x0; x < x0 + size; x++)
        for (int z = z0; z < z0 + size; z++)
            floor = Math.Max(floor, (int)MathF.Round(_terrainField.Height(x + 0.5f, z + 0.5f) / Blocks.Step));
        for (int x = x0; x < x0 + size; x++)
        for (int z = z0; z < z0 + size; z++)
        {
            _blocks.Add(new BlockPos(x, floor, z), Resource.Stone);
            bool edge = x == x0 || z == z0 || x == x0 + size - 1 || z == z0 + size - 1;
            for (int h = 1; h <= 3 && edge; h++)
            {
                bool door = x == x0 && (z == z0 + 2 || z == z0 + 3);
                bool window = h == 2 && (z == z0 + size - 1 || x == x0 + size - 1) && (x == x0 + 2 || x == x0 + 3 || z == z0 + 2 || z == z0 + 3);
                if (!door) _blocks.Add(new BlockPos(x, floor + h * Blocks.Tall, z), window ? Resource.Glass : Resource.Wood);
            }
            _blocks.Add(new BlockPos(x, floor + 4 * Blocks.Tall, z), Resource.Wood);
        }
        _blocks.Add(new BlockPos(x0 + 3, floor + Blocks.Tall, z0 + 3), Resource.Crystal);

        // The doorstep and the canopy over it (slabs in the upper half of their cells).
        for (int z = z0 + 2; z <= z0 + 3; z++) _blocks.Add(new BlockPos(x0 - 1, floor, z), Resource.Stone, new BlockForm(BlockShape.Stair, 0));
        for (int z = z0 + 1; z <= z0 + 4; z++) _blocks.Add(new BlockPos(x0 - 1, floor + 3 * Blocks.Tall + 1, z), Resource.Wood, new BlockForm(BlockShape.Slab));
        // Eaves: a ring of slabs round the ceiling, level with its top.
        for (int x = x0 - 1; x <= x0 + size; x++)
        for (int z = z0 - 1; z <= z0 + size; z++)
            if (x < x0 || z < z0 || x >= x0 + size || z >= z0 + size)
                _blocks.Add(new BlockPos(x, floor + 4 * Blocks.Tall + 1, z), Resource.Stone, new BlockForm(BlockShape.Slab));
        // The roof: rings of stairs rising toward the middle, where the last four meet in a ridge.
        for (int ring = 0; ring < size / 2; ring++)
        {
            int lo = ring, hi = size - 1 - ring, y = floor + (5 + ring) * Blocks.Tall;
            for (int i = lo; i <= hi; i++)
            for (int j = lo; j <= hi; j++)
            {
                if (i != lo && i != hi && j != lo && j != hi) continue;
                int facing = i == lo ? 0 : i == hi ? 2 : j == lo ? 1 : 3;
                _blocks.Add(new BlockPos(x0 + i, y, z0 + j), Resource.Stone, new BlockForm(BlockShape.Stair, facing));
            }
        }
    }

    /// <summary>Writes the health and the world's changes to the save file.</summary>
    private void SaveState()
    {
        if (MapTest) return; // (trying a map: nothing is kept)
        _save.Vitals = _vitals.Save();
        _save.Carried = _carried.Save();
        // With world saving off nothing of the world is kept: the next start finds it as it was generated.
        _save.World = !_save.Options.SaveWorld ? null : CaptureWorld();
        SaveGame.Write(_save);
        _dirty = false;
        _sinceSave = 0;
    }

    private WorldSave CaptureWorld() => new()
        {
            Blocks = _blocks.Save(),
            TornGrass = _blocks.SaveTorn(),
            PlantedGrass = _blocks.SavePlanted(),
            Gathered = _treeField.SaveGathered().Select(g => new GatheredSave(g.X, g.Y, g.Z)).ToList(),
            PlantedReeds = _treeField.SavePlantedReeds().Select(r => new PlantedReedSave(r.Position.X, r.Position.Y, r.Position.Z, r.At)).ToList(),
            PickedFruit = _fruits.Save(),
        };

    private void OnUpdate(double deltaTime)
    {
        if (Paused)
        {
            UpdateTitle(deltaTime); // keep menu statistics current while the world is frozen
            return;
        }
        _time += deltaTime;
        _opening += Math.Min(deltaTime, MaxOpeningStep);
        float dt = (float)Math.Min(deltaTime, 0.05); // avoid huge steps after a hitch

        var move = Vector2.Zero;
        bool playing = _mouseCaptured && IntroOver && !_menu.Open && !Dying; // nothing answers the player during the opening, in the menu or dying
        if (playing)
        {
            if (_keyboard.IsKeyPressed(Key.W)) move.Y += 1;
            if (_keyboard.IsKeyPressed(Key.S) && !Ctrl) move.Y -= 1; // (Ctrl+S takes a screenshot)
            if (_keyboard.IsKeyPressed(Key.D)) move.X += 1;
            if (_keyboard.IsKeyPressed(Key.A)) move.X -= 1;
            if (CatAutoWalk) move.Y = 1;
        }

        bool sneak = playing && !_player.Flying && _keyboard.IsKeyPressed(Key.ShiftLeft);
        // The sprint: two quick taps of W, kept while W is held. (For now it never runs out: the breath
        // in Vitals, its bar and the wait once spent were tried on 11 October 2026 and set aside.)
        // Debug (ALONE_WALK=1: W held all the time; ALONE_DASH=12: the sprint asked for from 12 s on), to measure the speeds.
        if (AutoWalk && playing) move.Y = 1;
        if (AutoWalk && _time > AutoDashAt) _dashing = true;
        if (move.Y <= 0 || sneak || !playing) _dashing = false;
        _player.Dash = _dashing && !_player.Swimming && !_player.Flying;

        bool atEyes = _eyesChosen && !_vitals.Dead;
        _firstView = Math.Clamp(_firstView + (atEyes ? dt / FirstViewSeconds : -dt / FirstViewOutSeconds), 0f, 1f);
        float stride = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        bool walking = !_player.Flying && !_player.Swimming && _player.OnGround && stride > 0.3f;
        _bobPhase += stride * dt * BobPerMetre;
        _bobWeight = float.Lerp(_bobWeight, walking ? 1f : 0f, 1f - MathF.Exp(-8f * dt));
        float follow = 1f - MathF.Exp(-LagRate * dt);
        _lagYaw += MathF.IEEERemainder(_player.Yaw - _lagYaw, MathF.Tau) * follow;
        _lagPitch += (_player.Pitch - _lagPitch) * follow;
        // (Whatever is in the hand: the framing changing with it, on taking the lantern, was a jolt;
        // and in the water too: going in and out of it changed the framing, the user said.)
        bool aiming = !_vitals.Dead;
        _aiming = Math.Clamp(_aiming + (aiming ? dt : -dt) / AimSeconds, 0f, 1f);
        if (HeldOrbit is { } heldOrbit) _orbitYaw = heldOrbit;
        else if (!FreeLook)
        {
            // (The shorter way round, for a camera turned more than half a circle.)
            float back = 1f - MathF.Exp(-OrbitReturn * dt);
            _orbitYaw = MathF.IEEERemainder(_orbitYaw, MathF.Tau) * (1f - back);
            _orbitPitch *= 1f - back;
        }
        // In the water the hands are empty: what was held is put away, and stays so on coming out
        // (the lantern too).
        if (_player.Swimming && _carried.HeldIndex >= 0) _carried.Empty();
        _player.EmptyHanded = _carried.HeldIndex < 0;
        _player.Update(_ground, dt, move,
            up: playing && (_keyboard.IsKeyPressed(Key.Space) || _time >= AutoJumpAt && _time < AutoJumpAt + 0.1),
            down: playing && _keyboard.IsKeyPressed(Key.ShiftLeft),
            // (On foot the character always runs, at its full speed; in the water and flying Left Ctrl hurries.)
            sprint: !_player.Swimming && !_player.Flying || _keyboard.IsKeyPressed(Key.ControlLeft));

        UpdateVitals(dt);
        UpdateDeath();

        bool fastTime = playing && _keyboard.IsKeyPressed(Key.T);
        bool reverseTime = playing && _keyboard.IsKeyPressed(Key.R);
        float timeScale = fastTime || reverseTime
            ? ((fastTime ? 1f : 0f) - (reverseTime ? 1f : 0f)) * FastTimeScale : 1f;
        _dayCycle.Update((float)deltaTime * timeScale);
        _scene.UpdateWeather(dt, _player.Position);

        _seaFloor.Update(_player.Eye);
        _treeField.Update(_player.Position);
        _treeField.ResolveCollision(ref _player.Position, Player.BodyRadius);
        _scene.Architecture.ResolveCollision(ref _player.Position, ref _player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
        _blocks.ResolveCollision(ref _player.Position, ref _player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
        var catMotion = new Vector2(_player.Velocity.X, _player.Velocity.Z);
        // Striking, the tree the blow will land on (the aim is helped to one near
        // by) is faced before anything else: also while walking, as when leaning on the keys to stay
        // against the trunk, which used to leave the character askew to it.
        bool swinging = _cat.StrikeProgress >= 0f && !Stowing;
        // (Or the block ahead: not one under the feet or over the head, which the character faces already.)
        // (With the sword, a skeleton near comes first.)
        Vector3? trunk = swinging && _carried.Held != Weapon.Sword && Interaction.Breaks(_carried.Held) ? _hands.AimedTree(HandsNow(playing))
            ?? (_aimedBlock is { } ahead && new Vector2(ahead.Point.X - _player.Position.X, ahead.Point.Z - _player.Position.Z).Length() > 0.4f ? ahead.Block.Center : null) : null;
        if (_swordSwing.Active && !_swordSwing.Impacted)
        {
            _catHeading += MathF.IEEERemainder(_swordHeading - _catHeading, MathF.Tau) * (1f - MathF.Exp(-20f * dt));
        }
        else if (_guarding)
        {
            // On guard, it faces where the player looks (and walks sideways and back so).
            float target = MathF.Atan2(_player.LookDirection.Z, _player.LookDirection.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-16f * dt));
        }
        else if (trunk is { } tree && new Vector2(tree.X - _player.Position.X, tree.Z - _player.Position.Z).LengthSquared() > 0.01f)
        {
            float target = MathF.Atan2(tree.Z - _player.Position.Z, tree.X - _player.Position.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-18f * dt));
        }
        else if (_player.MoveDirection.LengthSquared() > 0f && catMotion.LengthSquared() > 0.04f)
        {
            float target = MathF.Atan2(_player.MoveDirection.Z, _player.MoveDirection.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-12f * dt));
        }
        else if (swinging && _carried.Held != Weapon.Sword)
        {
            // Standing to strike at nothing in particular, it turns to where the player looks.
            float target = MathF.Atan2(_player.LookDirection.Z, _player.LookDirection.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-14f * dt));
        }
        else if (_hands.EatingAt is { } fruitAt && Vector2.DistanceSquared(new Vector2(fruitAt.X, fruitAt.Z), new Vector2(_player.Position.X, _player.Position.Z)) > 0.01f)
        {
            // Standing to eat, it turns its nose to the fruit.
            float target = MathF.Atan2(fruitAt.Z - _player.Position.Z, fruitAt.X - _player.Position.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-10f * dt));
        }
        if (HeldHop is { Length: > 0 })
        {
            _catHeading = _player.Yaw + (HeldHop.Length > 1 ? HeldHop[1] : 0f);
            bool jump = HeldHop[0] >= 10f;
            _cat.Update(dt, HeldHop.Length > 3 ? HeldHop[3] : 0f, !jump, jump, (HeldHop[0] - 11f) * Player.JumpSpeed, Player.JumpSpeed, !jump && HeldHop[0] >= 0f ? HeldHop[0] : -1f, HeldHop[0] < 0f ? -HeldHop[0] : -1f, -1f);
        }
        else
            _cat.Update(dt, catMotion.Length(), _player.OnGround, !_player.OnGround && !_player.Swimming && !_player.Flying, _player.Velocity.Y, Player.JumpSpeed,
                _player.StepHopPhase, _player.StepDropPhase, _hands.EatProgress ?? -1f);
        _scene.UpdateRenderers(_player.Eye);
        _scene.UpdateCreatures(_player.Position, dt);
        UpdateWalkers(dt);
        UpdateSword(dt, playing);
        UpdateSkeletons(dt);
        _scene.UpdateRipples(_player.Position, _time);
        // (A swimmer pushes the surface; one diving deep, the head well under, leaves it be.)
        _inWater = _player.Position.Y < TerrainField.WaterLevel - 0.1f && _player.Position.Y > TerrainField.WaterLevel - WakeDeepest;
        // The left button held keeps the blows coming; each blow lands at ToolLandsAt of its way
        // on what stands before the character. Sword presses are handled once in UpdateSword.
        if (!_autoSwapped && _time > AutoSwapAt)
        {
            _autoSwapped = true;
            _carried.Scroll(1);
        }
        // What the wheel chose is put away and taken out with a gesture, once the blow under way
        // is over: half-way through it, behind the back, the hand changes what it shows.
        bool changing = _shown != Chosen;
        if (changing && !Stowing && _cat.StrikeProgress < 0f && _hands.EatProgress is null)
        {
            _stowSince = _time;
            _cat.Strike(StowGesture, through: true);
        }
        if (changing && _time - _stowSince >= StowSeconds / 2f && Stowing) _shown = Chosen;
        // (Under the surface the pace counts the way down and up too: a dive is swum, not trodden.)
        _cat.Submerged = TestDive ?? Math.Clamp((TerrainField.WaterLevel - Player.FloatDepth - _player.VisualPosition.Y) / SurfaceFade, 0f, 1f);
        _cat.SwimSpeed = TestSwim ?? (_player.Swimming ? float.Lerp(new Vector2(_player.Velocity.X, _player.Velocity.Z).Length(), _player.Velocity.Length(), _cat.Submerged) : -1f);
        if (_player.OnGround && (_trail.Count == 0 || Vector3.DistanceSquared(_trail[^1].At, _player.Position) >= TrailStep * TrailStep))
            _trail.Add((_player.Position, _time));
        _trail.RemoveAll(p => _time - p.Time >= TrailSeconds || _time < p.Time);
        _afloat = float.Lerp(_afloat, _player.Swimming ? 1f : 0f, 1f - MathF.Exp(-6f * dt));
        _cat.CarryOut = _shown.Tool is null || _guarding ? 0f : HeldOut;
        // (The pack's own Melee_Blocking raises the left arm, a shield's, and leaves the sword down.)
        _cat.Carry = _guarding ? GuardPose : null;
        _cat.CarryAt = GuardPoseAt;
        _cat.CarryTurn = GuardTurn;
        _cat.Crouch = _guarding ? GuardCrouch : 0f;
        _cat.Lean = _guarding ? GuardLean : 0f;
        _guardShown = float.Lerp(_guardShown, _guarding ? 1f : 0f, 1f - MathF.Exp(-14f * dt));
        _cat.LeftLift = LanternShown ? LanternLeftLift : 0f; // (the lantern in the left hand: the arm raised, or running it would dip into the ground)
        // (Standing still with the pickaxe, the arm a little raised: hanging at rest its point went a hair into the ground.)
        bool still = new Vector2(_player.Velocity.X, _player.Velocity.Z).LengthSquared() < 0.09f && _cat.StrikeProgress < 0f;
        _cat.CarryLift = _shown.Tool is Weapon.Pickaxe ? (still ? PickaxeRestLift : PickaxeLift) : 0f;
        bool striking = playing && !changing && !Stowing && (_time > AutoStrikeAt || _mouseCaptured && _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left)));
        // (Axe and pickaxe are swung only at what they can break: a tree, a block. The sword is a gesture.)
        if (striking && _carried.Held is Weapon.Pickaxe or Weapon.Axe && !_hands.CanStrike(HandsNow(playing), _carried.Held.Value)) striking = false;
        _cat.StrikeHeld = striking && _carried.Held is Weapon.Pickaxe or Weapon.Axe && _hands.EatProgress is null;
        // (Through the eyes the swings are quick, each worth as much less: the time to break a thing stays what it was.
        // From behind the pickaxe and the axe keep the same pace, so digging goes as it does under cover: the user's wish,
        // 15 October 2026. The sword's slashes and the gesture of putting away keep their own.)
        float usual = PickaxeSeconds;
        bool quick = ThroughEyes || _carried.Held is Weapon.Pickaxe or Weapon.Axe && !changing && !Stowing;
        _cat.StrikeSpeed = _carried.Held == Weapon.Sword ? 1f : quick ? usual / MineSwing : 1f;
        if (striking && _carried.Held != Weapon.Sword) Strike();
        float strike = _cat.StrikeProgress;
        float lands = ThroughEyes ? MineLandsAt : ToolLandsAt;
        if (_carried.Held is Weapon.Pickaxe or Weapon.Axe && !Stowing && _strikeWas < lands && strike >= lands && _strikeWas >= 0f)
            _hands.Blow(HandsNow(playing), _carried.Held!.Value, 1f / _cat.StrikeSpeed);
        // The block a blow from here would land on, with something to break it in the hand: it shows a little brighter.
        _aimedBlock = playing && Interaction.Breaks(_carried.Held) && !changing && !Stowing && _hands.EatProgress is null ? _hands.AimedBlock(HandsNow(playing)) : null;
        _strikeReaches = _aimedBlock is not null || _hands.AimedTree(HandsNow(playing)) is not null;
        _strikeMark = playing && Interaction.Breaks(_carried.Held) && _hands.EatProgress is null && !_player.Swimming ? _hands.SightPoint(HandsNow(playing)) : null;
        _strikeWas = strike;
        if (!_autoAte && _time > AutoEatAt)
        {
            _autoAte = true;
            _hands.Interact(HandsNow(playing));
        }
        _hands.Update(HandsNow(playing));
        if (_hands.TakeChanged()) _dirty = true;
        // The cat speaks with its head: no to a fruit it has no need of, yes to one eaten up.
        if (_hands.BalkedAt != _balkSeen)
        {
            _balkSeen = _hands.BalkedAt;
            _cat.Gesture(positive: false);
        }
        if (_hands.AteAt != _ateSeen)
        {
            _ateSeen = _hands.AteAt;
            _cat.Gesture(positive: true);
        }
        _debris.Update(dt, _ground);
        _blockRenderer.Update(_blocks);
        _blocks.Update();
        _indoor.Update(_blocks, _player.Eye, _time);
        if (double.IsNaN(_loadedAt) && (_scene.Ready || Opening > LoadingMaxSeconds))
        {
            _loadedAt = Opening;
            if (LogHud) Console.WriteLine($"Mondo caricato in {Opening:0.0} s");
        }
        _toasts.RemoveAll(t => t.Until < _time);
        _sinceSave += deltaTime;
        if (_dirty && _sinceSave > AutosaveSeconds) SaveState();
        UpdateTitle(deltaTime);
    }

    /// <summary>Where the cat stands and whether the game is being played, for <see cref="Interaction"/>.</summary>
    private Hands HandsNow(bool playing)
    {
        var ahead = new Vector3(MathF.Cos(_catHeading), 0f, MathF.Sin(_catHeading));
        Vector3 hand = _cat.Bone("handslot.r", CatFeet, _catHeading).Translation;
        Vector3 mouth = _cat.Bone("head", CatFeet, _catHeading).Translation + new Vector3(0f, 0.16f, 0f) + ahead * 0.24f;
        // The blow goes along the view, where the cross is: through the eyes from the eyes; from
        // behind from the point the camera aims at (in the character: nothing between camera and
        // character counts), along the middle of the screen (the user's wish, 14 October 2026:
        // "anche da fuori in terza persona... devo vedere il + che si muove a seconda dello sguardo").
        if (ThroughEyes) return new(_player.Position, playing, _time, hand, mouth, EyesAt, _player.LookDirection, _player.Pitch, Sighted: true);
        // (From behind: along the middle of the screen, from the point of it abreast of the character.)
        Vector3 eye = ViewEye(), view = ViewLook(eye);
        return new(_player.Position, playing, _time, hand, mouth, eye + view * MathF.Max(0f, Vector3.Dot(CameraTarget - eye, view)), view, _player.Pitch, Sighted: true);
    }

    private const float PickaxeRestLift = -0.35f, PickaxeLift = -0.15f; // (moving too, a little: its point almost brushed the ground) // (radians, up: the arm with the pickaxe, standing still)
    private const float PickaxeGrip = 0.25f; // (the model's units: how much higher up the handle the hand holds the pickaxe)
    private const float HeldOut = -0.6f; // how far the arm with the sword or the pickaxe swings out to the side (radians)
    private const float StrikeHeight = 0.8f; // (over the feet: where a blow starts from, seen from behind)

    /// <summary>Where the tool in the right hand goes: on the bone of the hand (the pickaxe and the axe turned round, point and blade ahead).</summary>
    private Matrix4x4 HeldPlaced(Vector3 feet, bool shrink = true)
    {
        float size = shrink ? StowSize : 1f;
        // (The pickaxe held higher up its handle than its model has it: it seemed gripped by the very end.)
        var grip = _shown.Tool == Weapon.Pickaxe ? Matrix4x4.CreateTranslation(0f, -PickaxeGrip, 0f) : Matrix4x4.Identity;
        return grip * Matrix4x4.CreateScale(size) * (_shown.Tool is Weapon.Pickaxe or Weapon.Axe ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * _cat.Bone("handslot.r", feet, _catHeading);
    }

    /// <summary>
    /// The lantern in the left hand (F): it hangs from the hand by its handle, upright whatever the
    /// arm does, and swings with the steps (<see cref="LanternSwing"/>).
    /// </summary>
    private Matrix4x4 LanternPlaced(Vector3 feet)
    {
        var hand = _cat.Bone("handslot.l", feet, _catHeading);
        float scale = new Vector3(hand.M11, hand.M12, hand.M13).Length() * LanternSize;
        var swing = LanternSwing;
        return Matrix4x4.CreateTranslation(0f, -LanternHandle, 0f) * Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateRotationX(swing.X) * Matrix4x4.CreateRotationZ(swing.Y)
            * Matrix4x4.CreateRotationY(-_catHeading) * Matrix4x4.CreateTranslation(hand.Translation);
    }

    /// <summary>
    /// How far the lantern swings from upright, about its handle (radians: ahead and back, to the
    /// sides), with the steps while the character moves (the user's wish, 15 October 2026).
    /// </summary>
    private Vector2 LanternSwing => new Vector2(LanternSwingAhead * MathF.Sin(_bobPhase), LanternSwingAside * MathF.Sin(_bobPhase * 0.5f)) * _bobWeight;
    private const float LanternSwingAhead = 0.28f, LanternSwingAside = 0.16f;

    /// <summary>Whether the lantern shows in the left hand (taken with F; put away in the water, while eating and when dead).</summary>
    private bool LanternShown => _carried.LanternLit && !_player.Swimming && _hands.EatProgress is null && !_vitals.Dead && _cat.HasArm;

    // The lantern: its size beside the pack's own, where on its handle the hand holds it and
    // where its flame is (in the model's units, from its foot), and the light it gives.
    private const float LanternSize = 0.7f, LanternHandle = 1.06f, LanternFlame = 0.38f;
    private static readonly Vector3 LanternLight = new(3.0f, 1.9f, 1.0f);
    private const float LanternRadius = 12f;
    private const float LanternLeftLift = -0.85f; // how far the left arm holding it is raised from the shoulder (radians): running, the trunk leans and the lantern would dip into the ground

    /// <summary>The light of the lantern in the left hand, if it is there.</summary>
    private PointLight? LanternLit()
    {
        if (!LanternShown) return null;
        return new PointLight(Vector3.Transform(new Vector3(0f, LanternFlame, 0f), LanternPlaced(CatFeet)), LanternLight, LanternRadius);
    }

    /// <summary>Put away or taken out, what is held shrinks to nothing behind the back, where the hand is half-way through the gesture.</summary>
    private float StowSize
    {
        get
        {
            float stow = (float)(_time - _stowSince) / StowSeconds;
            return stow is >= 0f and < 1f ? Math.Clamp((MathF.Abs(stow - 0.5f) - 0.08f) / 0.25f, 0f, 1f) : 1f;
        }
    }

    /// <summary>The tool that shows in the right hand (the sword, the pickaxe, the axe), unless it holds none or is busy with food.</summary>
    private StaticModel? HeldModel => _hands.EatProgress is not null || !_cat.HasArm ? null : ToolModel(_shown.Tool);

    private StaticModel? ToolModel(Weapon? tool) => tool switch
    {
        Weapon.Sword => _sword,
        Weapon.Pickaxe => _pickaxe,
        Weapon.Axe => _axe,
        Weapon.Lantern => _lantern,
        _ => null,
    };


    /// <summary>
    /// Repeated axe/pickaxe blows while held, unless busy with food. Sword clicks use UpdateSword.
    /// </summary>
    private void Strike()
    {
        if (_hands.EatProgress is not null || _vitals.Dead) return;
        if (_carried.Held == Weapon.Pickaxe) _cat.Strike(AxeBlow); // (the axe's blow: the pickaxe's own clip looked unnatural beside it, the user said)
        else if (_carried.Held == Weapon.Axe) _cat.Strike(AxeBlow);
    }

    // Full gestures, including preparation and return, with impact clocks in SwordSwing.
    private static readonly SkinnedAnimalRenderer.Blow[][] SwordBlows =
    [
        [new("Melee_1H_Attack_Slice_Diagonal", 0f, 1f, SwordSwing.Seconds)],
        [new("Melee_1H_Attack_Slice_Horizontal", 0f, 1.3666667f, 1f, BroadSweep: true)],
        [new("Melee_1H_Attack_Chop", 0f, 1.0666667f, 1.05f)],
        [new("Melee_1H_Attack_Stab", 0f, 1.6f, 0.9f)],
        // (High right to low left, the user's wish: the pack has no such one-handed cut, so the
        // horizontal's pass is played back, from where it ends on the right to its lift on the left,
        // the arm raised high at the start and brought down to the left by the end; turns found by a
        // search over the rig, the chest turning from the right to the left with it: the hand from 1.18
        // high on the right, the point out to the right, up and back over the shoulder (pointing in
        // at the start, the user said, it was wrong), across to 0.85 low on the left, blade down-left.
        // A first try without the chest's turn read as almost upright.)
        [new("Melee_1H_Attack_Slice_Horizontal", 0.36f, 0.14f, 0.7f, TurnFrom: new(-1.5f, 0.6f, 0f, 0.6f), TurnTo: new(-0.6f, -0.3f, 0.3f, 1.2f),
            Twist: new(-0.45f, 0.6f))],
    ];
    // On guard the right arm holds the sword level before the chin, point to the left: the
    // horizontal's lift (0.13 s) with the arm raised, turned in and the elbow bent (measured on the
    // rig: the hand at 1.15 of the model's 2.17, 0.45 ahead, the blade level to the left); and it crouches.
    private const string GuardPose = "Melee_1H_Attack_Slice_Horizontal";
    private const float GuardPoseAt = 0.13f;
    private static readonly Vector3 GuardTurn = new(-1.1f, 0.3f, 0.8f);
    // (Crouched alone it looked stiff, the user said: knees bent and the trunk leaned ahead, wary;
    // 0.6 and 0.4 hardly showed, "accentua moltissimo": the knees fully bent, the trunk 0.75 rad ahead.)
    private const float GuardCrouch = 1f, GuardLean = 0.75f;
    private float _guardShown; // (0 to 1: how far the sword is raised on guard, through the eyes)
    // (The pack's own "Pickaxing" clip, from 1.2 s round to 0.27 s of its 1.8667, was the pickaxe's
    // blow until 14 October 2026: beside the axe's it looked unnatural, and the pickaxe now swings as the axe does.)
    private const float PickaxeSeconds = 0.7f; // (a blow of the pickaxe or the axe)
    // (The axe's clip is one chop every AxeLoop seconds: it comes down in the first 0.4 s and is
    // lifted again from 0.6 s on; a blow is the lift and the fall.)
    private static readonly SkinnedAnimalRenderer.Blow[] AxeBlow = [new("Chopping", 0.75f, 0.42f, PickaxeSeconds, AxeLoop)];
    private const float AxeLoop = 1.3333f;
    private const float ToolLandsAt = 0.9f; // how far through a blow the point (or the blade) comes down
    private BlockHit? _aimedBlock; // the block the next blow would land on
    private Vector3? _strikeMark; // where the small cross is drawn (DrawHud): where the view meets what a blow would reach
    private bool _strikeReaches; // (whether a blow would land on something: the cross is faint when not)

    private void Toast(string text, Vector4 color) => _toasts.Add((text, color, _time + 2.2));

    private bool Ctrl => _keyboard.IsKeyPressed(Key.ControlLeft) || _keyboard.IsKeyPressed(Key.ControlRight)
        || _keyboard.IsKeyPressed(Key.SuperLeft) || _keyboard.IsKeyPressed(Key.SuperRight); // (Cmd on the Mac)

    private void OnFramebufferResize(Vector2D<int> size)
    {
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        _post.Resize(size.X, size.Y);
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        if (!_windowFocused || (_menu.Open && !_menu.InputActive)) return;
        if (!IntroOver) return; // no keys during the opening (not even Esc)
        if (key == Key.Escape && !_menu.Open)
        {
            OpenMenu();
            return;
        }
        bool altEnter = key == Key.Enter && (keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight));
        if (_menu.Open && !altEnter && key is not (Key.F10 or Key.F11))
        {
            // While the menu is active the keys are its own; the world stays paused.
            MenuDo(_menu.Press(key, keyboard.IsKeyPressed(Key.ShiftLeft) || keyboard.IsKeyPressed(Key.ShiftRight)));
            return;
        }
        switch (key)
        {
            case Key.W when _mouseCaptured:
                if (_time - _lastForwardTap <= DoubleTapWindow) _dashing = true;
                _lastForwardTap = _time;
                break;
            case Key.Number1 or Key.Number2 or Key.Number3: // the tools in the right hand: the sword, the pickaxe, the axe
                if (!_mouseCaptured || _vitals.Dead) break;
                _carried.Hold(key - Key.Number1);
                CarriedChanged();
                break;
            case Key.Number4: // debug: a shooting star across the view
                SkyRenderer.LaunchShootingStar((float)_time, _player.LookDirection);
                break;
            case Key.Number5: // rain on / off; pressed twice quickly: a storm with lightning
                if (_time - _lastRainTap <= WeatherDoubleTap) _weather.StartStorm(); else _weather.Toggle();
                _lastRainTap = _time;
                break;
            case Key.Number6: // snow on / off; pressed twice quickly: a blizzard
                if (_time - _lastSnowTap <= WeatherDoubleTap) _weather.StartBlizzard(); else _weather.ToggleSnow();
                _lastSnowTap = _time;
                break;
            case Key.Number7: // flying on / off (it was on F, which now takes the lantern)
                _player.Flying = !_player.Flying;
                _player.Velocity = Vector3.Zero;
                break;
            case Key.F10:
                NextMonitor();
                break;
            case Key.F11:
            case Key.Enter when keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight):
                SetFullscreen(_window.WindowState != WindowState.Fullscreen);
                break;
            case Key.S when Ctrl:
                _shots.Wanted = true;
                break;
            case Key.E: // interact with what is within reach (a fruit: taken and eaten)
                if (!_mouseCaptured || !IntroOver || _vitals.Dead) break;
                _hands.Interact(HandsNow(playing: true));
                if (_hands.TakeChanged()) _dirty = true;
                break;
            case Key.F: // the lantern taken in the left hand, or put away
                if (!_mouseCaptured || _vitals.Dead) break;
                _carried.ToggleLantern();
                _dirty = true;
                break;
        }
    }

    private void OnMouseMove(IMouse mouse, Vector2 position)
    {
        if (!_mouseCaptured) return;
        // During the opening the view stays as it is (the position is still followed, so it does not jump after).
        if (_lastMouse is { } last && IntroOver && !_menu.Open)
        {
            var delta = position - last;
            if (FreeLook)
            {
                _orbitYaw += delta.X * MouseSensitivity;
                _orbitPitch = Math.Clamp(_orbitPitch - delta.Y * MouseSensitivity, -OrbitPitchLimit - _player.Pitch, OrbitPitchLimit - _player.Pitch);
            }
            else _player.Look(delta.X * MouseSensitivity, -delta.Y * MouseSensitivity);
        }
        _lastMouse = position;
    }

    private void OnMouseDown(IMouse mouse, MouseButton button)
    {
        if (!_windowFocused || !IntroOver) return;
        if (_menu.Open)
        {
            _menu.InputActive = true; // an explicit click reactivates navigation after leaving the app
            return; // keep the cursor free while the menu is open
        }
        if (!_mouseCaptured)
        {
            SetMouseCaptured(true);
            _swordSwing.Reset(held: true);
            return;
        }
        if (button == MouseButton.Left && _carried.Held == Weapon.Sword && _swordSwing.AcceptsPress && !Stowing
            && _shown == Chosen && !_vitals.Dead && _hands.EatProgress is null) _swordPressed = true;
    }

    // Debug (ALONE_SCROLL_LOG=1): every scroll event to the console (time, x, y), to see what a wheel or trackpad sends.
    private static readonly bool LogScroll = Environment.GetEnvironmentVariable("ALONE_SCROLL_LOG") == "1";

    private void OnScroll(IMouse mouse, ScrollWheel wheel)
    {
        if (LogScroll) Console.WriteLine($"SCROLL t={System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency:0.000} x={wheel.X:0.###} y={wheel.Y:0.###}");
        if (_menu.Open || !_mouseCaptured || !IntroOver || _vitals.Dead) return;
        if (Ctrl)
        {
            // With Ctrl the wheel moves the camera nearer (wheel up) or farther, an eighth a notch;
            // nearer still than the nearest, the view goes to the eyes (and farther, back behind).
            if (wheel.Y > 0f && _cameraZoom <= MinCameraZoom + 1e-4f) _eyesChosen = true;
            else if (wheel.Y < 0f && _eyesChosen)
            {
                _eyesChosen = false;
                return;
            }
            _cameraZoom = Math.Clamp(_cameraZoom * MathF.Exp(-CameraZoomStep * wheel.Y), MinCameraZoom, MaxCameraZoom);
            _save.Options.CameraZoom = _cameraZoom;
            _dirty = true;
            return;
        }
        // The wheel changes what is in the hand: every notch a step, at once.
        if (wheel.Y == 0f) return;
        double now = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        if (now - _lastScroll < ScrollMinInterval) return;
        _lastScroll = now;
        _carried.Scroll(Math.Sign(wheel.Y)); // (wheel up: the next one; the other way round until 11 October 2026)
        CarriedChanged();
    }

    /// <summary>What is held was chosen (wheel or number key).</summary>
    private void CarriedChanged() => _dirty = true;

    private void OpenMenu()
    {
        _mapFiles = MapStorage.All();
        _menu.Maps = _mapFiles.Select(Path.GetFileNameWithoutExtension).Select(name => name ?? "").ToList();
        _menu.Show();
        SetMouseCaptured(false);
    }

    private IReadOnlyList<string> _mapFiles = []; // (the maps listed in the menu, Carica mappa)

    /// <summary>What a choice in the menu does to the game.</summary>
    private void MenuDo(MenuAction action)
    {
        switch (action)
        {
            case MenuAction.Close:
                SetMouseCaptured(true);
                break;
            case MenuAction.Quit:
                _window.Close(); // the game is saved on closing
                break;
            case MenuAction.ToggleVSync:
                _window.VSync = !_window.VSync;
                _save.Options.VSync = _window.VSync;
                if (!MapTest) SaveGame.Write(_save);
                break;
            case MenuAction.ToggleFullscreen:
                SetFullscreen(_window.WindowState != WindowState.Fullscreen); // not saved: the game starts windowed (for now, debugging)
                break;
            case MenuAction.ToggleSaveWorld:
                // Saving the world back on writes this world at once; off, the file forgets every world.
                _save.Options.SaveWorld = !_save.Options.SaveWorld;
                SaveState();
                break;
            case MenuAction.NewGame:
                StartNewGame(_menu.Seed);
                break;
            case MenuAction.LoadMap:
                // A new game in the world of the map chosen, from its seed and spawn.
                string file = _mapFiles[_menu.MapIndex];
                try { StartNewGame(MapStorage.LoadFile(file).Seed, file); }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
                {
                    Toast("Mappa illeggibile: " + Path.GetFileName(file), new Vector4(1f, 0.5f, 0.5f, 1f));
                    SetMouseCaptured(true);
                }
                break;
        }
    }

    private void OnKeyChar(IKeyboard keyboard, char c)
    {
        if (_windowFocused) _menu.Char(c);
    }

    /// <summary>
    /// A new game in the world of <paramref name="seed"/>: everything built from the world is made
    /// anew with nothing of the old world's changes (the health is reset), the player starts
    /// over in a prairie, and the opening plays again over the building.
    /// </summary>
    private void StartNewGame(int seed, string? mapFile = null)
    {
        _save.Seed = seed;
        _save.MapFile = mapFile;
        _save.World = null;
        _vitals.Reset();
        _carried.Load(null);
        _shown = Chosen;
        BuildWorld();
        Respawn();
        _menu.Close();
        SetMouseCaptured(true);
        _opening = 0;
        _loadedAt = double.NaN;
        SaveState();
    }

    private void SetMouseCaptured(bool captured)
    {
        if (!captured)
        {
            _swordSwing.Reset(held: true); _swordPressed = false;
            if (_cat is not null) _cat.CancelStrike();
        }
        _mouseCaptured = captured;
        _lastMouse = null;
        foreach (var mouse in _input.Mice)
            mouse.Cursor.CursorMode = captured ? CursorMode.Raw : CursorMode.Normal;
    }

    private void OnFocusChanged(bool focused)
    {
        _windowFocused = focused;
        if (focused) return; // focus alone is insufficient: require a click to reactivate the menu
        _menu.InputActive = false;
        if (_input is not null) SetMouseCaptured(false);
    }

    private void UpdateTitle(double deltaTime)
    {
        _titleTimer += deltaTime;
        if (_titleTimer < 0.5) return;

        int fps = (int)(_frames / _titleTimer);
        var p = _player.Position;
        var (hours, minutes) = _dayCycle.Clock;
        string weather = _weather.Storm > 0.5f ? "temporale" : _weather.Blizzard > 0.5f ? "bufera di neve"
            : _weather.Rain > 0.5f ? "pioggia" : _weather.Snow > 0.5f ? "neve" : "sereno";
        _info =
        [
            $"Posizione: {p.X:0} {p.Y:0} {p.Z:0}",
            $"{fps} FPS",
            $"Bioma: {GroundMaterials.BiomeMix.Names[GroundMaterials.Biomes(p.X, p.Z).Dominant()]}",
            $"Tempo: {weather}",
        ];
        _clock = $"Ore {hours:00}:{minutes:00}";
        string hint = _menu.Open
            ? (_menu.InputActive ? "" : " | clicca per usare il menu")
            : (_mouseCaptured ? "" : " | clicca per giocare");
        _window.Title = $"Alone{(MapTest ? " (prova della mappa)" : "")} | {string.Join(" | ", _info)} | {_clock}{hint}";
        if (LogHud) Console.WriteLine($"{_window.Title} | fili d'erba {_grass.DrawnBlades} | polli {_chickens.All.Count} | maiali {_pigs.All.Count} | salute {_vitals.Health:0} | alberi per livello " + string.Join(" ", _trees.Drawn.Select(d => $"{d.Instances}/{d.Vertices / 1000}k")));
        _titleTimer = 0;
        _frames = 0;
    }

    // GL resources must be freed here, while the context is still current:
    // Run() destroys the window (and its context) before Dispose is called.
    private void OnClosing()
    {
        SaveState();
        _scene?.Dispose();
        _hud?.Dispose();
        _icons?.Dispose();
        _cat?.Dispose();
        _sword?.Dispose();
        _pickaxe?.Dispose();
        _axe?.Dispose();
        _lantern?.Dispose();
        DisposeSkeletons();
        _input?.Dispose();
    }

    public void Dispose() => _window.Dispose();
}
