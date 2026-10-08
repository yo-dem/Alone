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
    private const int TestStock = 20;
    private const double DoubleTapWindow = 0.3; // seconds between two W presses to start sprinting
    private const float FastTimeScale = 60f;     // hold T/R to advance/reverse the day
    private const float FieldOfView = 70f * MathF.PI / 180f;
    private const float NearPlane = 0.1f, FarPlane = 4000f;

    private readonly IWindow _window;
    private GL _gl = null!;
    private IInputContext _input = null!;
    private IKeyboard _keyboard = null!;
    private Shader _terrainShader = null!;
    private Shader _objectShader = null!;
    private Shader _blockShader = null!;
    private BlockAtlas _blockAtlas = null!;
    private Shader _cubeShader = null!;
    private Shader _grassShader = null!;
    private Shader _treeShader = null!;
    private GrassRenderer _grass = null!;
    private TreeField _treeField = null!;
    private TreeRenderer _trees = null!;
    private ObjectRenderer _objectRenderer = null!;
    private Crosshair _crosshair = null!;
    private SkyRenderer _sky = null!;
    private RippleSim _rippleSim = null!;
    private ShadowMap _shadowMap = null!;
    private TerrainField _terrainField = null!;
    private TerrainRenderer _terrain = null!;
    private SeaFloorMap _seaFloor = null!;
    private GroundMap _groundMap = null!;
    private Ground _ground = null!;
    private Creatures _creatures = null!;
    private CreatureRenderer _creatureRenderer = null!;
    private Shader _creatureShader = null!;
    private Chickens _chickens = null!;
    private ChickenRenderer _chickenRenderer = null!;
    private Shader _chickenShader = null!;
    private CloudNoise _cloudNoise = null!;
    private MoteRenderer _motes = null!;
    private Walkers _walkers = null!;
    private readonly List<Vector3> _walkerLights = new();
    private static readonly bool WalkersOn = Environment.GetEnvironmentVariable("ALONE_WALKERS") == "1";
    private RainRenderer _rain = null!;
    private SnowRenderer _snow = null!;
    private readonly Weather _weather = new();
    private PostProcess _post = null!;
    private GpuProfiler _profiler = null!;
    private Shader _waterShader = null!;
    private WaterRenderer _water = null!;
    private Blocks _blocks = null!;
    private BlockRenderer _blockRenderer = null!;
    private Hud _hud = null!;
    private IndoorMap _indoor = null!;
    private IconRenderer _icons = null!;
    private Debris _debris = null!;
    private CubeRenderer _cubes = null!;
    private readonly List<DebrisCube> _cubeList = new();
    private readonly Player _player = new();
    private readonly DayCycle _dayCycle = new();
    // The point lights sent this frame (CollectLights), as the shaders' uniform arrays.
    private readonly List<PointLight> _lightCandidates = new();
    private readonly Vector3[] _pointPos = new Vector3[TerrainShaders.MaxPointLights];
    private readonly Vector3[] _pointColor = new Vector3[TerrainShaders.MaxPointLights];
    private readonly float[] _pointRadius = new float[TerrainShaders.MaxPointLights];
    private int _lightCount;

    // Inventory: the slots of materials the player carries, and which slot is in hand.
    private readonly Inventory _inventory = new();
    private int _slot;
    // The wheel picks the slot one notch at a time: every scroll event is a step, at once (a wheel
    // sends one per notch, its size growing with the speed of the roll, so sizes count for nothing;
    // events closer than ScrollMinInterval are taken for the same notch).
    private const double ScrollMinInterval = 0.012;
    private double _lastScrollStepAt = double.NegativeInfinity;
    private Resource? Held => _inventory[_slot]?.Resource;
    // The shape the blocks are placed in (Q goes round them); the block in hand shows it.
    private BlockShape _shape;

    // What the player does with their hands (aiming, breaking, placing, sowing): made with each world.
    private Interaction _hands = null!;
    // Health (kept from world to world, reset by a new game), and the fruit on this world's trees.
    private readonly Vitals _vitals = new();
    private Fruits _fruits = null!;
    private Vector2? _spawn; // where this world's games start (FindSpawn, found once)
    private Ruin? _ruin;       // the ruin near it
    private Structures _structures = null!; // the architecture of the world, to walk through
    private StructureRenderer _structureRenderer = null!;
    private double _wokeAt = double.NegativeInfinity; // when the player last woke up after dying (the screen comes back from black)
    private const float WakeSeconds = 2.5f;

    // Short messages over the crosshair ("+4 Legno"), and the swing of the hand while walking.
    private readonly List<(string Text, Vector4 Color, double Until)> _toasts = new();
    private float _bobPhase;

    private SaveData _save = new();
    private bool _dirty;
    private double _sinceSave;

    private Vector2? _lastMouse;
    private bool _mouseCaptured;
    private double _titleTimer;
    private int _frames;
    private double _time;
    private double _lastForwardTap = double.NegativeInfinity;
    private const double WeatherDoubleTap = 0.4; // seconds between two presses of 2 or 3 for a storm or a blizzard
    private double _lastRainTap = double.NegativeInfinity, _lastSnowTap = double.NegativeInfinity;
    private bool _sprinting; // latched by double-tapping W, lasts until W is released

    // The inventory opens only when the wheel turns or something goes into the bag, stays in
    // place while the player stands still or potters about, and slides out
    // of the screen to the left (over InventoryOutSeconds) only once they have plainly been on the
    // run for InventoryRunDelay seconds without a break (faster than RunningSpeed: walking,
    // swimming, not sneaking). Opening it resets that delay, even while moving.
    // It comes in over InventoryInSeconds. _inventoryShown goes from 0
    // (out) to 1 (in place).
    // Coming in it springs past its place and settles with little bounces; going out it draws back
    // first (see DrawHud).
    private const float InventoryOutSeconds = 0.4f, InventoryInSeconds = 0.6f;
    private const float InventoryRunDelay = 2f, RunningSpeed = 3f;
    private double _notRunningAt; // when the player was last not running, or opened the inventory
    private bool _inventoryOpen;
    private float _inventoryShown;
    private bool _inventoryEntering;

    // The menu (Esc; ALONE_MENU=1: open from the start), and what its Info section shows.
    private readonly Menu _menu = new(open: Environment.GetEnvironmentVariable("ALONE_MENU") == "1");
    private GroundHayTexture _groundHay = null!;
    private bool _windowFocused = true;
    private bool Paused => _menu.Open && IntroOver;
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

        _terrainShader = new Shader(_gl, TerrainShaders.TerrainVertex, TerrainShaders.TerrainFragment);
        _groundHay = new GroundHayTexture(_gl);
        _objectShader = new Shader(_gl, TerrainShaders.ObjectVertex, TerrainShaders.ObjectFragment);
        _blockShader = new Shader(_gl, TerrainShaders.BlockVertex, TerrainShaders.BlockFragment);
        _blockAtlas = new BlockAtlas(_gl);
        _structureRenderer = new StructureRenderer(_gl);
        _cubeShader = new Shader(_gl, TerrainShaders.CubeVertex, TerrainShaders.ObjectFragment);
        _objectRenderer = new ObjectRenderer(_gl);
        _grassShader = new Shader(_gl, TerrainShaders.GrassVertex, TerrainShaders.GrassFragment);
        _treeShader = new Shader(_gl, TerrainShaders.TreeVertex, TerrainShaders.TreeFragment);
        _crosshair = new Crosshair(_gl);
        _hud = new Hud(_gl);
        _indoor = new IndoorMap(_gl);
        _icons = new IconRenderer(_gl);
        // The saved game: the inventory now, each world's changes as it is built.
        if (SaveGame.Load() is { } save) _save = save;
        if (_save.Slots is { } slots) _inventory.Load(slots);
        if (_save.Vitals is { } vitals) _vitals.Load(vitals);
        // Debug (ALONE_HEALTH=60): start injured, without changing the save.
        if (float.TryParse(Environment.GetEnvironmentVariable("ALONE_HEALTH"), System.Globalization.CultureInfo.InvariantCulture, out float health))
            _vitals.Load(new VitalsSave(health));
        // For now, while building is being tried out: exactly TestStock of everything at every start.
        foreach (var resource in Enum.GetValues<Resource>())
        {
            if (!resource.IsStarter()) continue; // (food is found, not given)
            int have = _inventory.Count(resource);
            if (have > TestStock) _inventory.Take(resource, have - TestStock);
            else _inventory.Add(resource, TestStock - have);
        }
        _sky = new SkyRenderer(_gl);
        _rippleSim = new RippleSim(_gl);
        _shadowMap = new ShadowMap(_gl);
        // The world is built on worker threads (terrain, grass, trees) at a lower priority, and the
        // main thread runs above normal: building the world around (the opening) used to take
        // every core, and the frames went down to a few a second.
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
        BuildWorld();
        _creatureRenderer = new CreatureRenderer(_gl);
        _creatureShader = new Shader(_gl, TerrainShaders.CreatureVertex, TerrainShaders.CreatureFragment);
        _chickenRenderer = new ChickenRenderer(_gl);
        _chickenShader = new Shader(_gl, TerrainShaders.ChickenVertex, TerrainShaders.ObjectFragment);
        _cloudNoise = new CloudNoise(_gl);
        _motes = new MoteRenderer(_gl);
        _rain = new RainRenderer(_gl);
        _snow = new SnowRenderer(_gl);
        _post = new PostProcess(_gl);
        _profiler = new GpuProfiler(_gl);
        _waterShader = new Shader(_gl, TerrainShaders.WaterVertex, TerrainShaders.WaterFragment);
        _water = new WaterRenderer(_gl);
        if (_save.Options.VSync is { } vsync && Environment.GetEnvironmentVariable("ALONE_NO_VSYNC") != "1") _window.VSync = vsync;

        Respawn();
        if (Environment.GetEnvironmentVariable("ALONE_GIVE") == "1")
            foreach (var resource in Enum.GetValues<Resource>()) _inventory.Add(resource, 99 - _inventory.Count(resource));
        // ALONE_SLOT=seeds (or wood, stone, crystal, fruit...): starts with that material in hand.
        if (Enum.TryParse<Resource>(Environment.GetEnvironmentVariable("ALONE_SLOT"), true, out var inHand))
            _slot = Math.Max(Enumerable.Range(0, Inventory.SlotCount).FirstOrDefault(i => _inventory[i]?.Resource == inHand, -1), 0);
        // ALONE_SHAPE=slab (or stair): starts placing blocks in that shape.
        if (Enum.TryParse<BlockShape>(Environment.GetEnvironmentVariable("ALONE_SHAPE"), true, out var shape)) _shape = shape;
        if (Environment.GetEnvironmentVariable("ALONE_DEMO") == "1") BuildDemoHouse();
        // ALONE_RUIN=1: starts in front of the ruin's stair, looking at it.
        if (Environment.GetEnvironmentVariable("ALONE_RUIN") == "1" && _ruin is { } ruin)
        {
            var from = ruin.Approach;
            _player.Position = new Vector3(from.X, _terrainField.Height(from.X, from.Y), from.Y);
            _player.Yaw = MathF.Atan2(ruin.Center.Y - from.Y, ruin.Center.X - from.X);
            _player.Pitch = 0.25f;
            Console.WriteLine($"Rovine: tempio in {ruin.Center.X:0} {ruin.Center.Y:0}, suolo a {ruin.Ground:0.0}, arrivo da {from.X:0} {from.Y:0}, {ruin.Pieces.Count} pezzi, {_structureRenderer.Triangles} triangoli, {ruin.Lights.Count} luci");
            foreach (var (name, points) in ruin.Walks) Console.WriteLine($"  {name}: da {points[0].X:0.0} {points[0].Z:0.0} a {points[^1].X:0.0} {points[^1].Y:0.0} {points[^1].Z:0.0}");
        }
        if (Environment.GetEnvironmentVariable("ALONE_RAIN") == "1") _weather.Toggle();
        if (Environment.GetEnvironmentVariable("ALONE_SNOW") == "1") _weather.StartSnowed();
        if (Environment.GetEnvironmentVariable("ALONE_STORM") == "1") _weather.StartStorm();
        if (Environment.GetEnvironmentVariable("ALONE_BLIZZARD") == "1") _weather.StartSnowed(blizzard: true);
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

    // Debugging aids, from environment variables: ALONE_FPS_LOG=1 prints the HUD line to the console,
    // ALONE_RAIN=1 starts with rain, ALONE_SNOW=1 starts snowing with the snow already lying, ALONE_STORM=1 / ALONE_BLIZZARD=1 start a storm / a blizzard, ALONE_TIME=0.45 sets the time of day, ALONE_PITCH=0.2 the view
    // pitch (radians), ALONE_YAW=1.5 the view heading, ALONE_POS=800,-300 spawns exactly there, ALONE_FULLSCREEN=1 starts full screen (windowed by default, for debugging), ALONE_GIVE=1 gives 99 of every material, ALONE_DEMO=1 builds a small block house ahead, ALONE_SHOT=file.png saves a frame and quits (Screenshot), ALONE_BREAK=10 holds the left button from 10 s on, ALONE_SAVE=path|none picks the save file, ALONE_GPU_PROFILE=1 prints the GPU time of each pass (GpuProfiler).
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
    // Debug (ALONE_BREAK=seconds): from then on, act as if the left button were held.
    private static readonly double AutoBreakAt = double.TryParse(Environment.GetEnvironmentVariable("ALONE_BREAK"),
        System.Globalization.CultureInfo.InvariantCulture, out double breakAt) ? breakAt : double.MaxValue;
    // Debug (ALONE_EAT=seconds): at that moment, one click of the right button (to film eating).
    private static readonly double AutoEatAt = double.TryParse(Environment.GetEnvironmentVariable("ALONE_EAT"),
        System.Globalization.CultureInfo.InvariantCulture, out double eatAt) ? eatAt : double.MaxValue;
    private bool _autoAte;
    private static readonly bool LogHud = Environment.GetEnvironmentVariable("ALONE_FPS_LOG") == "1";
    // Debug (ALONE_HEIGHT=metres): start flying that high above the ground, for a view over the land.
    private static readonly float SpawnHeight = float.TryParse(Environment.GetEnvironmentVariable("ALONE_HEIGHT"),
        System.Globalization.CultureInfo.InvariantCulture, out float height) ? height : 0f;

    private void Respawn(bool afterDeath = false)
    {
        var spawn = SpawnAt ?? (_spawn ??= FindSpawn());
        _player.Position = new Vector3(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y);
        _player.Velocity = Vector3.Zero;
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
    /// Dying: half of every material carried (at most <see cref="DeathDropMax"/> of each) is left
    /// where the player fell, as cubes to go back for, and the player wakes up where the game
    /// starts at half health, the screen coming back from black.
    /// </summary>
    private void Die()
    {
        foreach (var resource in Enum.GetValues<Resource>())
        {
            int lost = Math.Min(_inventory.Count(resource) / 2, DeathDropMax);
            if (lost == 0 || !_inventory.Take(resource, lost)) continue;
            _debris.Spill(resource, lost, _player.Position, 0.5f);
        }
        if (LogHud) Console.WriteLine($"Morte a {_player.Position.X:0} {_player.Position.Y:0} {_player.Position.Z:0}");
        Respawn(afterDeath: true);
        _walkers.Clear();
        _vitals.Revive();
        _wokeAt = _time;
        _sprinting = false;
        _dirty = true;
    }
    private const int DeathDropMax = 32;

    /// <summary>
    /// A place to start: the dry, gentle ground nearest the origin in the heart of a prairie (or
    /// failing that, any dry gentle ground).
    /// </summary>
    private Vector2 FindSpawn()
    {
        Vector2? fallback = null;
        for (float r = 0; r < 4000f; r += 24f)
        {
            int steps = Math.Max(1, (int)(r * MathF.Tau / 24f));
            for (int k = 0; k < steps; k++)
            {
                float a = k * MathF.Tau / steps;
                float x = MathF.Cos(a) * r, z = MathF.Sin(a) * r;
                if (_terrainField.Height(x, z) < TerrainField.WaterLevel + 2f || _terrainField.Normal(x, z).Y < 0.9f
                    || _terrainField.SpireHeight(x, z) > 0f) continue;
                if (GroundMaterials.Biomes(x, z).Prairie > 0.8f) return new Vector2(x, z);
                fallback ??= new Vector2(x, z);
            }
            if (fallback is { } dry && r > 1500f) return dry;
        }
        return fallback ?? Vector2.Zero;
    }

    /// <summary>Builds everything that depends on the shape of the world (terrain, grass, trees, blocks, creatures).</summary>
    private void BuildWorld()
    {
        _spawn = null;
        _terrainField = new TerrainField(_save.Seed);
        // The ruins near the start: architecture to walk through, neither broken nor built. The
        // ground under them is levelled before anything is made from the land's shape.
        _ruin = Ruin.Near(_terrainField, _spawn ??= FindSpawn());
        if (_ruin is not null) _terrainField.Level(_ruin.Pads);
        _terrain = new TerrainRenderer(_gl, _terrainField);
        _grass = new GrassRenderer(_gl, _terrainField);
        _treeField = new TreeField(_terrainField, _save.Seed);
        _trees = new TreeRenderer(_gl);
        _seaFloor = new SeaFloorMap(_gl, _terrainField);
        _groundMap = new GroundMap(_gl, TerrainShaders.GroundMapFragment);
        _blocks = new Blocks(_terrainField);
        _blockRenderer = new BlockRenderer(_gl);
        _debris = new Debris();
        _fruits = new Fruits();
        _cubes = new CubeRenderer(_gl);
        _structures = new Structures();
        if (_ruin is not null) _structures.Add(_ruin.Pieces);
        _structureRenderer.Build(_ruin?.Pieces ?? []);
        _ground = new Ground(_terrainField, _blocks, _structures);
        _creatures = new Creatures(_terrainField);
        _chickens = new Chickens(_terrainField, _ground);
        _walkers = new Walkers(_ground, _blocks);

        // Nothing grows under and around the buildings (the grass grows back slowly when they go),
        // and nothing from outside gets into the spaces walls close in.
        _grass.GrowthState = (x, z) => _ruin is { } ruin && ruin.Contains(x, z) ? (0f, 0f) : _blocks.GrassGrowthState(x, z);
        _grass.Planted = _blocks.Planted;
        _treeField.Covered = (x, z) => _blocks.GrassGrowth(x, z) < 1f;
        _treeField.Cleared = _ruin is { } standing ? standing.Contains : null;
        _creatures.Indoors = _blocks.Indoors;
        _creatures.NearBlock = _blocks.Near;
        _hands = new Interaction(_terrainField, _blocks, _treeField, _debris, _inventory, _fruits, _vitals, _grass.HasBlades, _structures);
        _creatures.GrassFor = (x, z) => _blocks.Planted(x, z) ? _blocks.GrassGrowth(x, z) >= Interaction.ButterflyGrass
            : _hands.GrassAt(new Vector3(x, _terrainField.Height(x, z), z));
        _chickens.GrassFor = _creatures.GrassFor;
        _chickens.TrunkIn = _treeField.TrunkIn;
        _blocks.GroundChanged += _treeField.Refresh;
        _blocks.GrassChanged += _grass.Invalidate;
        LoadWorldState();
    }

    /// <summary>Restores what the player built and gathered in this world (before anything around is generated).</summary>
    private void LoadWorldState()
    {
        if (!_save.Options.SaveWorld || _save.World is not { } world) return;
        _blocks.Load(world.Blocks);
        _blocks.LoadDug(world.Dug);
        _blocks.LoadGrass(world.TornGrass, world.PlantedGrass);
        _treeField.LoadGathered(world.Gathered.Select(g => new Vector3(g.X, g.Y, g.Z)));
        _treeField.LoadPlantedReeds(world.PlantedReeds.Select(r => (new Vector3(r.X, r.Y, r.Z), r.At)));
        _debris.Load(world.Drops);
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

    /// <summary>Writes the inventory and the world's changes to the save file.</summary>
    private void SaveState()
    {
        _save.Slots = _inventory.Save();
        _save.Vitals = _vitals.Save();
        // With world saving off nothing of the world is kept: the next start finds it as it was generated.
        _save.World = !_save.Options.SaveWorld ? null : new WorldSave
        {
            Blocks = _blocks.Save(),
            Dug = _blocks.SaveDug(),
            TornGrass = _blocks.SaveTorn(),
            PlantedGrass = _blocks.SavePlanted(),
            Gathered = _treeField.SaveGathered().Select(g => new GatheredSave(g.X, g.Y, g.Z)).ToList(),
            PlantedReeds = _treeField.SavePlantedReeds().Select(r => new PlantedReedSave(r.Position.X, r.Position.Y, r.Position.Z, r.At)).ToList(),
            Drops = _debris.Save(),
            PickedFruit = _fruits.Save(),
        };
        SaveGame.Write(_save);
        _dirty = false;
        _sinceSave = 0;
    }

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
        bool playing = _mouseCaptured && IntroOver && !_menu.Open; // nothing answers the player during the opening or in the menu
        if (playing)
        {
            if (_keyboard.IsKeyPressed(Key.W)) move.Y += 1;
            if (_keyboard.IsKeyPressed(Key.S) && !Ctrl) move.Y -= 1; // (Ctrl+S takes a screenshot)
            if (_keyboard.IsKeyPressed(Key.D)) move.X += 1;
            if (_keyboard.IsKeyPressed(Key.A)) move.X -= 1;
        }

        bool sneak = playing && !_player.Flying && _keyboard.IsKeyPressed(Key.ShiftLeft);
        if (move.Y <= 0 || sneak) _sprinting = false;

        _player.Update(_ground, dt, move,
            up: playing && _keyboard.IsKeyPressed(Key.Space),
            down: playing && _keyboard.IsKeyPressed(Key.ShiftLeft),
            sprint: _sprinting || _keyboard.IsKeyPressed(Key.ControlLeft));

        UpdateVitals(dt);

        bool fastTime = playing && _keyboard.IsKeyPressed(Key.T);
        bool reverseTime = playing && _keyboard.IsKeyPressed(Key.R);
        float timeScale = fastTime || reverseTime
            ? ((fastTime ? 1f : 0f) - (reverseTime ? 1f : 0f)) * FastTimeScale : 1f;
        _dayCycle.Update((float)deltaTime * timeScale);
        _weather.Update(dt, GroundMaterials.Snow(_player.Position.X, _player.Position.Z), GroundMaterials.Desert(_player.Position.X, _player.Position.Z));
        SkyRenderer.Rain = _weather.Rain;
        SkyRenderer.Snow = _weather.Snow;
        SkyRenderer.SnowCover = _weather.SnowCover;
        SkyRenderer.Storm = _weather.Storm;
        SkyRenderer.Blizzard = _weather.Blizzard;
        SkyRenderer.Lightning = _weather.Lightning;
        SkyRenderer.LightningBolt = new Vector2(_weather.LightningAzimuth, _weather.LightningSeed);

        _seaFloor.Update(_player.Eye);
        _treeField.Update(_player.Position);
        _treeField.ResolveCollision(ref _player.Position, 0.35f);
        _blocks.ResolveCollision(ref _player.Position, ref _player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
        _structures.ResolveCollision(ref _player.Position, ref _player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
        _terrain.Update(_player.Eye);
        _trees.Update(_treeField, _player.Eye);
        _grass.Update(_player.Eye);
        _creatures.Update(_player.Position, _dayCycle.Sample(), dt);
        _creatureRenderer.Update(_creatures);
        _chickens.Update(_player.Position, dt);
        _chickenRenderer.Update(_chickens.All);
        UpdateWalkers(dt);
        UpdateRipples();
        if (!_autoAte && _time > AutoEatAt)
        {
            _autoAte = true;
            _hands.RightClick(HandsNow(playing));
        }
        _hands.Update(HandsNow(playing, dt));
        if (_hands.TakeChanged()) _dirty = true;
        if (_debris.Update(dt, _ground, _player.Position, _inventory) > 0)
        {
            _dirty = true;
            ShowInventory();
        }
        _blocks.UpdateSpires(_player.Position);
        _blockRenderer.Update(_blocks);
        _blockRenderer.UpdateFar(_player.Eye, _blocks, _terrainField);
        _blocks.Update();
        _indoor.Update(_blocks, _player.Eye, _time);
        if (double.IsNaN(_loadedAt) && ((_terrain.Ready && _grass.Ready && _treeField.Ready) || Opening > LoadingMaxSeconds))
        {
            _loadedAt = Opening;
            if (LogHud) Console.WriteLine($"Mondo caricato in {Opening:0.0} s");
        }
        var walk = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        if (_player.OnGround) _bobPhase += walk * dt * 1.2f;
        UpdateHeldSwap(dt);
        _toasts.RemoveAll(t => t.Until < _time);
        float speed = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        if (speed < RunningSpeed) _notRunningAt = _time;
        if (_time - _notRunningAt >= InventoryRunDelay) _inventoryOpen = false;
        _inventoryEntering = _inventoryOpen;
        _inventoryShown = _inventoryOpen
            ? MathF.Min(1f, _inventoryShown + (float)deltaTime / InventoryInSeconds)
            : MathF.Max(0f, _inventoryShown - (float)deltaTime / InventoryOutSeconds);

        _sinceSave += deltaTime;
        if (_dirty && _sinceSave > AutosaveSeconds) SaveState();
        UpdateTitle(deltaTime);
    }

    /// <summary>Where the player looks and what they hold and press, for <see cref="Interaction"/>.</summary>
    private Hands HandsNow(bool playing, float dt = 0f) => new(_player.Eye, _player.LookDirection, _player.Position, Held, playing,
        Left: _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left)) || _time > AutoBreakAt,
        Right: _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Right)), _time, dt, _shape);

    private void Toast(string text, Vector4 color) => _toasts.Add((text, color, _time + 2.2));

    private bool Ctrl => _keyboard.IsKeyPressed(Key.ControlLeft) || _keyboard.IsKeyPressed(Key.ControlRight)
        || _keyboard.IsKeyPressed(Key.SuperLeft) || _keyboard.IsKeyPressed(Key.SuperRight); // (Cmd on the Mac)

    private void OnFramebufferResize(Vector2D<int> size)
    {
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        _crosshair.Resize(size.X, size.Y);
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
                if (_time - _lastForwardTap <= DoubleTapWindow) _sprinting = true;
                _lastForwardTap = _time;
                break;
            case Key.Number2: // rain on / off; pressed twice quickly: a storm with lightning
                if (_time - _lastRainTap <= WeatherDoubleTap) _weather.StartStorm(); else _weather.Toggle();
                _lastRainTap = _time;
                break;
            case Key.Number3: // snow on / off; pressed twice quickly: a blizzard
                if (_time - _lastSnowTap <= WeatherDoubleTap) _weather.StartBlizzard(); else _weather.ToggleSnow();
                _lastSnowTap = _time;
                break;
            case Key.Number1: // debug: a shooting star across the view
                SkyRenderer.LaunchShootingStar((float)_time, _player.LookDirection);
                break;
            case Key.F10:
                NextMonitor();
                break;
            case Key.F11:
            case Key.Enter when keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight):
                SetFullscreen(_window.WindowState != WindowState.Fullscreen);
                break;
            case Key.S when Ctrl:
                _shotWanted = true;
                break;
            case Key.Q: // the next shape to build with (BlockShape: whole block, slab, stair...)
                _shape = (BlockShape)(((int)_shape + 1) % Enum.GetValues<BlockShape>().Length);
                break;
            case Key.F:
                _player.Flying = !_player.Flying;
                _player.Velocity = Vector3.Zero;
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
            _player.Look(delta.X * MouseSensitivity, -delta.Y * MouseSensitivity);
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
            return;
        }

        if (button == MouseButton.Right && _hands.RightClick(HandsNow(playing: true)) is { } problem)
            Toast(problem, new Vector4(1f, 0.6f, 0.6f, 1f));
        if (_hands.TakeChanged()) _dirty = true;
    }

    // Debug (ALONE_SCROLL_LOG=1): every scroll event to the console (time, x, y), to see what a wheel or trackpad sends.
    private static readonly bool LogScroll = Environment.GetEnvironmentVariable("ALONE_SCROLL_LOG") == "1";

    private void OnScroll(IMouse mouse, ScrollWheel wheel)
    {
        if (LogScroll) Console.WriteLine($"SCROLL t={System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency:0.000} x={wheel.X:0.###} y={wheel.Y:0.###}");
        if (!_mouseCaptured || !IntroOver || _menu.Open || wheel.Y == 0) return;
        // (On the real clock: several events can come within one frame.)
        double now = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        if (now - _lastScrollStepAt < ScrollMinInterval) return;
        _lastScrollStepAt = now;
        int sign = Math.Sign(wheel.Y);
        int step = -sign;
        _slot = (_slot + step + Inventory.SlotCount) % Inventory.SlotCount;
        ShowInventory();
    }

    private void ShowInventory()
    {
        _inventoryOpen = true;
        _notRunningAt = _time;
    }

    private void OpenMenu()
    {
        _menu.Show();
        _sprinting = false;
        SetMouseCaptured(false);
    }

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
                SaveGame.Write(_save);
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
        }
    }

    private void OnKeyChar(IKeyboard keyboard, char c)
    {
        if (_windowFocused) _menu.Char(c);
    }

    /// <summary>
    /// A new game in the world of <paramref name="seed"/>: everything built from the world is made
    /// anew with nothing of the old world's changes (the inventory is kept), the player starts
    /// over in a prairie, and the opening plays again over the building.
    /// </summary>
    private void StartNewGame(int seed)
    {
        _terrain.Dispose();
        _grass.Dispose();
        _trees.Dispose();
        _seaFloor.Dispose();
        _groundMap.Dispose();
        _blockRenderer.Dispose();
        _cubes.Dispose();
        _save.Seed = seed;
        _save.World = null;
        _vitals.Reset();
        BuildWorld();
        Respawn();
        _menu.Close();
        SetMouseCaptured(true);
        _opening = 0;
        _loadedAt = double.NaN;
        _inventoryOpen = false;
        _inventoryShown = 0f;
        _inventoryEntering = false;
        SaveState();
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
        _window.Title = $"Alone | {string.Join(" | ", _info)} | {_clock}{hint}";
        if (LogHud) Console.WriteLine($"{_window.Title} | fili d'erba {_grass.DrawnBlades} | polli {_chickens.All.Count} | salute {_vitals.Health:0} | alberi per livello " + string.Join(" ", _trees.Drawn.Select(d => $"{d.Instances}/{d.Vertices / 1000}k")));
        _titleTimer = 0;
        _frames = 0;
    }

    // GL resources must be freed here, while the context is still current:
    // Run() destroys the window (and its context) before Dispose is called.
    private void OnClosing()
    {
        SaveState();
        _blockRenderer?.Dispose();
        _hud?.Dispose();
        _indoor?.Dispose();
        _icons?.Dispose();
        _cubes?.Dispose();
        _cubeShader?.Dispose();
        _terrain?.Dispose();
        _seaFloor?.Dispose();
        _groundMap?.Dispose();
        _cloudNoise?.Dispose();
        _motes?.Dispose();
        _rain?.Dispose();
        _snow?.Dispose();
        _post?.Dispose();
        _waterShader?.Dispose();
        _creatureShader?.Dispose();
        _chickenShader?.Dispose();
        _chickenRenderer?.Dispose();
        _creatureRenderer?.Dispose();
        _water?.Dispose();
        _crosshair?.Dispose();
        _sky?.Dispose();
        _rippleSim?.Dispose();
        _shadowMap?.Dispose();
        _terrainShader?.Dispose();
        _groundHay?.Dispose();
        _objectShader?.Dispose();
        _blockShader?.Dispose();
        _blockAtlas?.Dispose();
        _structureRenderer?.Dispose();
        _objectRenderer?.Dispose();
        _grassShader?.Dispose();
        _treeShader?.Dispose();
        _grass?.Dispose();
        _trees?.Dispose();
        _input?.Dispose();
    }

    public void Dispose() => _window.Dispose();
}
