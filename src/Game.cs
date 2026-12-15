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
    // Through the eyes as from 14 October 2026 (85 degrees), "APPENA piu' zoomata" (31 October 2026). A 50 mm lens, 27 degrees,
    // was tried the same day: "sembra quasi sia zoomato".
    private const float EyesFieldOfView = 78f * MathF.PI / 180f;
    /// <summary>The vertical angle of the view now: wider through the eyes.</summary>
    private float ViewAngle => float.Lerp(float.Lerp(FieldOfView, EyesFieldOfView, FirstViewEased),
        2f * MathF.Atan(MathF.Tan(EyesFieldOfView / 2f) / _scopeZoom), ScopeEased);
    private const float NearPlane = WorldScene.NearPlane, FarPlane = WorldScene.FarPlane;

    private readonly IWindow _window;
    private GL _gl = null!;
    private IInputContext _input = null!;
    private IKeyboard _keyboard = null!;
    // The world and its drawing (WorldScene); the names below are its
    // parts, as the game has always called them.
    private WorldScene _scene = null!;
    private TerrainField _terrainField => _scene.TerrainField;
    private TreeField _treeField => _scene.TreeField;
    private TreeRenderer _trees => _scene.Trees;
    private GrassRenderer _grass => _scene.Grass;
    private SeaFloorMap _seaFloor => _scene.SeaFloor;
    private Ground _ground => _scene.Ground;
    private Pigs _pigs => _scene.Pigs;
    private Blocks _blocks => _scene.Blocks;
    private BlockRenderer _blockRenderer => _scene.BlockRenderer;
    private Debris _debris => _scene.Debris;
    private Fruits _fruits => _scene.Fruits;
    private Dropped _dropped => _scene.Dropped;
    private IndoorMap _indoor => _scene.Indoor;
    private PostProcess _post = null!; // (made first, for the opening's title; the scene keeps and disposes it)
    // The game being loaded a piece at a time under the opening's title (Loading); null once it is all made.
    private IEnumerator<float>? _loading;
    private float _loadedShare; // (how far Loading has gone, 0 to 1)
    private GpuProfiler _profiler => _scene.Profiler;
    private DayCycle _dayCycle => _scene.DayCycle;
    private Weather _weather => _scene.Weather;
    private SkinnedAnimalRenderer _cat = null!;
    // What the character carries, the sword's model, and the view: from behind or through its eyes.
    private readonly Carried _carried = new();
    // Free look: while the right button is held the mouse turns the camera round the character
    // (these angles, added to the player's own) and not the way it walks; let go, they ease back
    // to nothing and the camera is behind again in about half a second.
    private float _orbitYaw, _orbitPitch;
    private const float OrbitReturn = 8f; // (how fast the camera comes back, per second)
    // Only when chosen (Ctrl + wheel past the nearest) the view glides to the character's eyes in
    // FirstViewSeconds and it is seen as in Minecraft: the body is not drawn, what the hand holds
    // shows low on the right and swings quickly (MineSwing). Nothing takes it there by itself any
    // more (TestPersona, 15 October 2026: the pickaxe in the hand did for a while; before, cover,
    // a cavity or looking down at a block).
    // The game starts at the eyes until there is a character of ours, on the same skeleton and animations: then false, the
    // view behind again ("Per ora stiamo in prima", 31 October 2026). Ctrl + wheel still goes behind.
    private const bool EyesFirst = true;
    private static readonly bool TestBehind = Environment.GetEnvironmentVariable("ALONE_BEHIND") == "1"; // (test views: start behind the character)
    private static readonly float TestTurn = float.TryParse(Environment.GetEnvironmentVariable("ALONE_TURN"), System.Globalization.CultureInfo.InvariantCulture, out float turn) ? turn : 0f;
    private static bool StartsAtEyes => EyesFirst && !TestBehind;
    private float _firstView = StartsAtEyes ? 1f : 0f; // 0 behind the character, 1 at its eyes
    private float _inRoom; // 0 out, 1 in a room: the camera close behind (UpdateCamera)
    private float _cameraReach = 100f, _cameraLift; // how far out the camera may go and how far its boom is lifted, as the last updates left them (CatCameraEye)
    // With something that breaks in the hand, from behind, the view aims past the character (at a
    // point AimAhead in front of it and AimHeight over its feet) instead of at it: the character
    // sits under the middle of the screen, which is free for the cross and what it is on.
    private float _aiming; // 0 at the character, 1 past it
    private const float AimSeconds = 0.3f, AimAhead = 1.6f, AimHeight = 1.1f;
    private const float AimClearHead = 1.45f, AimClearAngle = 0.07f; // (the top of the head over the feet, and how far over it the middle of the screen stays: radians)
    private float AimingEased => _aiming * _aiming * (3f - 2f * _aiming);
    private bool _eyesChosen = StartsAtEyes; // (Ctrl + wheel past the nearest: the first person, under cover or not)
    // The bow's sight (22 October 2026, the user's wish, to aim better): with the bow in hand the right
    // button looks through the eyes (in ScopeSeconds), nearer: the view _scopeZoom times narrower,
    // ScopeZoomStart at first, the wheel bringing it nearer or farther (ScopeZoomStep a notch, kept for
    // the next time) between ScopeZoomLeast and ScopeZoomMost; the mouse turns the view ScopeSlow /
    // _scopeZoom as fast, for precision. The bow is not drawn meanwhile: only the world and the cross.
    // Going in, the sight keeps on the point the cross was on (the user's wish: "deve puntare esattamente il
    // punto della crocetta"): the player is turned to look at it from the eyes, and while the view glides
    // there it looks at that point, ScopeReach along the player's look from the eyes (the mouse still moves it).
    // Round the middle the view darkens to black and blurs outward (PostProcess.Scope).
    private float _scope, _scopeZoom = ScopeZoomStart, _scopeReach;
    private bool _wasScoping;
    private const float ScopeSeconds = 0.2f, ScopeZoomStart = 2f, ScopeZoomLeast = 1.5f, ScopeZoomMost = 6f, ScopeZoomStep = 0.2f, ScopeSlow = 0.5f;
    private float ScopeEased => _scope * _scope * (3f - 2f * _scope);
    private bool Scoping => (_mouseCaptured || TestBowSight) && !_menu.Open && IntroOver && !_vitals.Dead && _carried.Held == Weapon.Bow && !_player.Swimming
        && _hands.EatProgress is null && (RightHeld || TestBowSight);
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
    // Through the eyes the body is not drawn, so the view may not go so low that the screen's bottom edge
    // would show the ground under the feet (the user's wish, 24 October 2026: "quando in prima persona
    // guardo in basso non devo vedere che mancano i piedi"; showing the legs was offered and not chosen).
    // UnderfootClear: the angle off straight down the body takes, seen from the eyes (some 0.3 m at 1.5 m).
    private const float UnderfootClear = 12f * MathF.PI / 180f;
    private float LowestEyesPitch => -(MathF.PI / 2f - UnderfootClear - ViewAngle / 2f);
    private Vector3 EyesAt => _player.VisualPosition + new Vector3(0f, FirstViewEyes - _eyesDown, 0f);
    // The body stops 0.9 m over the feet and the eyes are at 1.5: jumping in a doorway's recess they went up into the stones over
    // the arch, and the room showed ("come se penetrassi nel muro", 31 October 2026). Under anything the view stays EyesClear below it.
    private const float EyesClear = 0.15f, EyesSpread = 0.2f, EyesBackRate = 10f;
    private float _eyesDown;
    // (With the sword in hand the right button guards instead: UpdateSword; with the bow it looks through the sight.)
    private bool FreeLook => _mouseCaptured && !_menu.Open && _carried.Held is not (Weapon.Sword or Weapon.Bow) && RightHeld;
    // The right button held for the view, the guard or the sight (from 26 to 28 October 2026 it also opened doors: now the action key, E).
    private bool RightHeld => _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Right));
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
            Vector3 feet = _player.VisualPosition;
            if (_afloat < 0.001f) return feet;
            float swell = WaterRenderer.SwellHeight(new Vector2(feet.X, feet.Z), (float)_time, TerrainField.WaterLevel - _terrainField.Height(feet.X, feet.Z));
            // (Diving, the swell and the lift that keeps the head out fade over the first SurfaceFade
            // metres under the floating depth: down by the floor the swimmer is where its feet are.)
            float surface = Math.Clamp(1f - (TerrainField.WaterLevel - Player.FloatDepth - feet.Y) / SurfaceFade, 0f, 1f);
            return feet + new Vector3(0f, _afloat * surface * (swell + _cat.SwimRise), 0f);
        }
    }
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
    // (The strike under way is that gesture: begun after the character's update, it outlasts Stowing by a
    // frame, which was taken for a blow and turned the character to the view or a tree, the user saw.)
    private bool _stowGesture;

    /// <summary>What is in the right hand: a tool, or another thing (an apple), or nothing.</summary>
    private readonly record struct Hand(Weapon? Tool, Item Thing = Item.None);

    /// <summary>What the player has chosen for the right hand (taking an apple or putting it away is the same gesture as a tool's, 25 October 2026).</summary>
    private Hand Chosen => new(_carried.Held, _carried.HeldItem);
    // What the right hand is to show: the chosen thing, or nothing while the map is held (8 November 2026: "se ho la mappa in mano non ho altri tool
    // concorrenti"): it is put away with the usual gesture and taken out again once the map is shut.
    private double _stowSince = double.NegativeInfinity;
    private bool Stowing => _time - _stowSince < StowSeconds;
    private StaticModel _sword = null!, _pickaxe = null!, _axe = null!, _lantern = null!, _lanternDark = null!, _bowModel = null!, _arrowModel = null!, _torchModel = null!;
    // A wheel sends one event a notch, of a size that grows with the speed of the roll (0.1 to ~9
    // on a smooth-scrolling mouse, never two within 12 ms): every event is a step, whatever its size.
    private const double ScrollMinInterval = 0.012; // seconds, on the real clock; nearer events are the same notch
    private double _lastScroll = double.NegativeInfinity;
    private float _cameraZoom = 1f; // the third-person camera's distance, as a multiple of the usual one (Ctrl + wheel); not kept: every game starts with the usual view (24 October 2026)
    private double _balkSeen = double.NegativeInfinity, _ateSeen = double.NegativeInfinity;
    private float _catHeading;
    private Hud _hud = null!;
    private IconRenderer _icons = null!;
    private MapRenderer _mapPicture = null!;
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
    private bool Paused => _menu.Open && IntroOver; // (the bag paused it too until 25 October 2026: "quando apro la sacca non deve mettersi in pausa il gioco")
    private string[] _info = [];
    private string _clock = "";

    public Game()
    {
        var options = WindowOptions.Default with
        {
            Size = WindowedSize,
            Title = "Alone",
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

        // The title shows from the first frame (15 December 2026: the window stayed black some three seconds while everything
        // was made here in one go): only what draws it is made now; the rest is Loading, stepped through a few pieces a frame.
        _hud = new Hud(_gl);
        _post = new PostProcess(_gl);
        // The saved game: the health now, each world's changes as it is built.
        if (SaveGame.Load() is { } save) _save = save;
        _gl.Enable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.CullFace);
        OnFramebufferResize(_window.FramebufferSize);
        SetFullscreen(Environment.GetEnvironmentVariable("ALONE_FULLSCREEN") == "1"); // windowed, for debugging
        _loading = Loading().GetEnumerator();
    }

    /// <summary>
    /// What the game makes before it can be played, a piece at a time, each yielding how far it has gone: the world is laid out on
    /// a worker thread (WorldScene.Lay) while the scene's shaders compile here, then built; the land, the grass and the trees round
    /// the start and the buildings' near meshes go on on worker threads, and the opening waits for them (WorldScene.Ready).
    /// </summary>
    private IEnumerable<float> Loading()
    {
        var laying = Task.Run(() => WorldScene.Lay(_save.Seed));
        _icons = new IconRenderer(_gl);
        _mapPicture = new MapRenderer(_gl);
        if (_save.Options.SaveWorld && _save.Vitals is { } vitals) _vitals.Load(vitals);
        _carried.Load(_save.Options.SaveWorld ? _save.Carried : null);
        if (TestBag || TestApple || TestSword is not null) _carried.Things.AllAtHand(); // (what those views need in the hand)
        _arrows.Store = _carried;
        _shown = Chosen;
        _scene = new WorldScene(_gl, _post);
        foreach (float done in _scene.Open()) yield return 0.25f * done;
        // The world is built on worker threads (terrain, grass, trees) at a lower priority, and the
        // main thread runs above normal: building the world around (the opening) used to take
        // every core, and the frames went down to a few a second.
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
        while (!laying.IsCompleted) yield return 0.25f;
        foreach (float done in _scene.Building(laying.Result)) yield return 0.25f + 0.3f * done;
        AfterBuild();
        Respawn();
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_TIME"), System.Globalization.CultureInfo.InvariantCulture, out float timeOfDay))
            _dayCycle.TimeOfDay = timeOfDay;
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_PITCH"), System.Globalization.CultureInfo.InvariantCulture, out float pitch))
            _player.Pitch = pitch;
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_YAW"), System.Globalization.CultureInfo.InvariantCulture, out float yaw))
            _player.Yaw = yaw;
        // From here the land, the grass and the trees round the start are asked for at every frame of the loading (StepLoading):
        // they are built on worker threads while the models load, not only once the game runs.
        _priming = true;
        yield return 0.58f;
        // The hooded wanderer: the character of the game.
        _cat = new SkinnedAnimalRenderer(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "adventurers"), SkinnedAnimalRenderer.Rogue) { RunFrom = 3.3f }; // (the run clip from 3.3 m/s, the old walk and a little: the walk at 5.5 shows a light run)
        yield return 0.6f;
        _sword = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "adventurers", "sword_1handed.gltf"));
        _pickaxe = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "tools", "pickaxe.gltf"));
        _axe = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "tools", "axe.gltf"));
        _lantern = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "tools", "lantern.gltf"), glow: "glass");
        _lanternDark = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "tools", "lantern.gltf")); // (the lamps put out: the glass does not shine)
        _bowModel = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "adventurers", "bow_withString.gltf"));
        _arrowModel = new StaticModel(_gl, Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "adventurers", "arrow_bow.gltf"));
        _torchModel = new StaticModel(_gl, TorchModel.Vertices());
        yield return 0.62f;
        LoadSkeletons();
        if (_save.Options.VSync is { } vsync && Environment.GetEnvironmentVariable("ALONE_NO_VSYNC") != "1") _window.VSync = vsync;

        yield return LoadedShare;
    }

    /// <summary>How much of the bar the pieces of <see cref="Loading"/> fill; the rest is the world round the start being built (WorldScene.Readiness).</summary>
    private const float LoadedShare = 0.65f;

    /// <summary>Steps <see cref="Loading"/> for at most LoadingSliceMs this frame (always one piece): true once it is all made.</summary>
    private bool StepLoading()
    {
        if (_loading is null) return true;
        if (_priming)
        {
            _treeField.Update(_player.Position);
            _scene.UpdateRenderers(_player.Eye);
        }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        do
        {
            if (!_loading.MoveNext())
            {
                _loading.Dispose();
                _loading = null;
                _loadedShare = LoadedShare;
                return true;
            }
            _loadedShare = _loading.Current;
        } while (System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds < LoadingSliceMs);
        return false;
    }
    private const double LoadingSliceMs = 40;
    private bool _priming; // (the world round the start is asked for while loading: StepLoading)

    private static readonly Vector2D<int> WindowedSize = new(1280, 720);

    // Debug environment variables are listed in docs/engine/debugging.md.
    // Where the game starts (ALONE_POS; else the scene's spawn, WorldScene.Spawn).
    private static readonly Vector2? SpawnAt = ParsePosition(Environment.GetEnvironmentVariable("ALONE_POS"));
    private static Vector2? ParsePosition(string? text)
    {
        var parts = text?.Split(',');
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return parts is { Length: 2 } && float.TryParse(parts[0], culture, out float x) && float.TryParse(parts[1], culture, out float z)
            ? new Vector2(x, z) : null;
    }
    private static readonly bool LogHud = Environment.GetEnvironmentVariable("ALONE_FPS_LOG") == "1";
    // Debug (ALONE_HEIGHT=metres): start flying that high above the ground, for a view over the land.
    private static readonly float SpawnHeight = float.TryParse(Environment.GetEnvironmentVariable("ALONE_HEIGHT"),
        System.Globalization.CultureInfo.InvariantCulture, out float height) ? height : 0f;

    private double _diedAt = -1d; // (when the player fell; negative while alive)
    private bool Dying => _diedAt >= 0d;
    private float DeathTime => Dying ? (float)(_time - _diedAt) : 0f;

    private const float LanternSwingAhead = 0.28f, LanternSwingAside = 0.16f;

    /// <summary>Whether the lantern shows in the left hand (taken with F; put away in the water, while eating and when dead).</summary>
    private float _lanternUp; // (through the eyes, how far up the lantern has come: 0 out of sight, 1 in the hand)
    // (Drawing the bow takes both hands: the lantern is put down while the arrow is nocked and taken back once it is loosed;
    // 8 November 2026, the user: "quando incocco la freccia, posa momentaneamente la lanterna per poi riprenderla appena lanciata".)
    private bool LanternShown => _carried.LanternLit && !_player.Swimming && _hands.EatProgress is null && !_vitals.Dead && _cat.HasArm
        && !(_shown.Tool == Weapon.Bow && _bow.Drawing);
    /// <summary>Whether the lantern in the hand gives its light (and its glass shines): only once it has come up, not while it is being taken out.</summary>
    private bool LanternGlows => LanternShown && _lanternUp >= 1f;

    // The lantern: its size beside the pack's own, where on its handle the hand holds it and
    // where its flame is (in the model's units, from its foot), and the light it gives.
    private const float LanternSize = 0.7f, LanternHandle = 1.06f, LanternFlame = 0.38f;
    private static readonly Vector3 LanternLight = new(3.0f, 1.9f, 1.0f);
    private const float LanternRadius = 12f;
    private const float LanternLeftLift = -0.85f; // how far the left arm holding it is raised from the shoulder (radians): running, the trunk leans and the lantern would dip into the ground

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

    private void Toast(string text, Vector4 color) => _toasts.Add((text, color, _time + 2.2));

    private bool Ctrl => _keyboard.IsKeyPressed(Key.ControlLeft) || _keyboard.IsKeyPressed(Key.ControlRight)
        || _keyboard.IsKeyPressed(Key.SuperLeft) || _keyboard.IsKeyPressed(Key.SuperRight); // (Cmd on the Mac)

    private void OnFramebufferResize(Vector2D<int> size)
    {
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        _post.Resize(size.X, size.Y);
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
            $"Temperatura: {(int)MathF.Round(Temperature)}°",
        ];
        _clock = $"Ore {hours:00}:{minutes:00}";
        string hint = _menu.Open
            ? (_menu.InputActive ? "" : " | clicca per usare il menu")
            : (_mouseCaptured ? "" : " | clicca per giocare");
        _window.Title = $"Alone | {string.Join(" | ", _info)} | {_clock}{hint}";
        if (LogHud) Console.WriteLine($"{_window.Title} | fili d'erba {_grass.DrawnBlades} | maiali {_pigs.All.Count} | salute {_vitals.Health:0} | alberi per livello " + string.Join(" ", _trees.Drawn.Select(d => $"{d.Instances}/{d.Vertices / 1000}k")));
        _titleTimer = 0;
        _frames = 0;
    }

    // GL resources must be freed here, while the context is still current:
    // Run() destroys the window (and its context) before Dispose is called.
    private void OnClosing()
    {
        if (_loading is null) SaveState(); // (closed while loading: nothing to keep yet)
        _scene?.Dispose();
        _hud?.Dispose();
        _icons?.Dispose();
        _mapPicture?.Dispose();
        _cat?.Dispose();
        _sword?.Dispose();
        _pickaxe?.Dispose();
        _axe?.Dispose();
        _lantern?.Dispose();
        _lanternDark?.Dispose();
        _torchModel?.Dispose();
        _bowModel?.Dispose();
        _arrowModel?.Dispose();
        DisposeSkeletons();
        _input?.Dispose();
    }

    public void Dispose() => _window.Dispose();
}
