using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

public sealed class Game : IDisposable
{
    private const float MouseSensitivity = 0.0025f;
    private const float ReachDistance = 6f;
    private const float BuildReach = 8f;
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

    // Gathering: what is aimed at, and how long the button has been held on it.
    private (TreeInstance Tree, TreeModels.Yield Yield, float Distance)? _gatherTarget;
    private object? _gathering; // the tree, rock or block being hit
    private float _gatherProgress;
    private float _chipTimer; // chips fly off the thing being hit at a steady rate

    // Building: where the right button would put a block of the material in hand (one per click), and
    // the block under the crosshair (the left button breaks it).
    private BlockPlan? _plan;
    private BlockHit? _aimedBlock;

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

    // The menu (Esc): the game's state (what the window title shows) over pages of entries, chosen
    // with the arrows or Tab and Enter; Esc goes back a page, and from the first closes the menu.
    private enum MenuPage { Main, NewGame, Graphics, Settings }
    private static readonly string[] MainEntries = ["Nuova partita", "Carica partita", "Grafica", "Settings", "Esci dal gioco"];
    private const int NewGameEntry = 0, LoadEntry = 1, GraphicsEntry = 2, SettingsEntry = 3, QuitEntry = 4;
    private static readonly string[] GraphicsEntries = ["Sincronizzazione verticale", "Schermo intero", "Trama fieno sul terreno"];
    private bool _groundHayEnabled = Environment.GetEnvironmentVariable("ALONE_GROUND_HAY") != "0";
    private GroundHayTexture _groundHay = null!;
    private static readonly string[] SettingsEntries = ["Salvataggio del mondo"];
    private const int SeedDigits = 9; // (any nine digits fit an int)
    private bool _panelOpen = Environment.GetEnvironmentVariable("ALONE_MENU") == "1"; // ALONE_MENU=1: open from the start
    private bool _windowFocused = true, _menuInputActive = true;
    private bool Paused => _panelOpen && IntroOver;
    private MenuPage _menuPage;
    private int _menuIndex; // the entry chosen on the page (on Nuova partita: 0 the seed, 1 Vai)
    private string _seedText = "";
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
        SetMouseCaptured(!_panelOpen && _windowFocused);

        _terrainShader = new Shader(_gl, TerrainShaders.TerrainVertex, TerrainShaders.TerrainFragment);
        _groundHay = new GroundHayTexture(_gl);
        _objectShader = new Shader(_gl, TerrainShaders.ObjectVertex, TerrainShaders.ObjectFragment);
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
        // For now, while building is being tried out: exactly TestStock of everything at every start.
        foreach (var resource in Enum.GetValues<Resource>())
        {
            int have = _inventory.Count(resource);
            if (have > TestStock) _inventory.Take(resource, have - TestStock);
            else _inventory.Add(resource, TestStock - have);
        }
        // ALONE_SLOT=seeds (or wood, stone, crystal): starts with that material in hand.
        if (Enum.TryParse<Resource>(Environment.GetEnvironmentVariable("ALONE_SLOT"), true, out var inHand))
            _slot = Math.Max(Enumerable.Range(0, Inventory.SlotCount).FirstOrDefault(i => _inventory[i]?.Resource == inHand, -1), 0);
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
            foreach (var resource in Enum.GetValues<Resource>()) _inventory.Add(resource, 99);
        if (Environment.GetEnvironmentVariable("ALONE_DEMO") == "1") BuildDemoHouse();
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
    private static readonly bool LogHud = Environment.GetEnvironmentVariable("ALONE_FPS_LOG") == "1";
    // Debug (ALONE_HEIGHT=metres): start flying that high above the ground, for a view over the land.
    private static readonly float SpawnHeight = float.TryParse(Environment.GetEnvironmentVariable("ALONE_HEIGHT"),
        System.Globalization.CultureInfo.InvariantCulture, out float height) ? height : 0f;

    private void Respawn()
    {
        var spawn = SpawnAt ?? FindSpawn();
        _player.Position = new Vector3(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y);
        _player.Velocity = Vector3.Zero;
        _player.Flying = SpawnHeight > 0f;
        _player.Position += new Vector3(0, SpawnHeight, 0);
    }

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
        _terrainField = new TerrainField(_save.Seed);
        _terrain = new TerrainRenderer(_gl, _terrainField);
        _grass = new GrassRenderer(_gl, _terrainField);
        _treeField = new TreeField(_terrainField, _save.Seed);
        _trees = new TreeRenderer(_gl);
        _seaFloor = new SeaFloorMap(_gl, _terrainField);
        _groundMap = new GroundMap(_gl, TerrainShaders.GroundMapFragment);
        _blocks = new Blocks(_terrainField);
        _blockRenderer = new BlockRenderer(_gl);
        _debris = new Debris();
        _cubes = new CubeRenderer(_gl);
        _ground = new Ground(_terrainField, _blocks);
        _creatures = new Creatures(_terrainField);
        _chickens = new Chickens(_terrainField, _ground);

        // Nothing grows under and around the buildings (the grass grows back slowly when they go),
        // and nothing from outside gets into the spaces walls close in.
        _grass.GrowthState = _blocks.GrassGrowthState;
        _grass.Planted = _blocks.Planted;
        _treeField.Covered = (x, z) => _blocks.GrassGrowth(x, z) < 1f;
        _creatures.Indoors = _blocks.Indoors;
        _creatures.NearBlock = _blocks.Near;
        _creatures.GrassFor = (x, z) => _blocks.Planted(x, z) ? _blocks.GrassGrowth(x, z) >= ButterflyGrass
            : GrassAt(new Vector3(x, _terrainField.Height(x, z), z));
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
    }

    /// <summary>
    /// Debug (ALONE_DEMO=1): a small block house a few metres ahead of the classic spawn: a 6×6 stone
    /// floor, wooden walls three blocks high with a doorway and window openings, a flat wooden roof,
    /// and a crystal block for a lamp.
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
    }

    /// <summary>Writes the inventory and the world's changes to the save file.</summary>
    private void SaveState()
    {
        _save.Slots = _inventory.Save();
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
        bool playing = _mouseCaptured && IntroOver && !_panelOpen; // nothing answers the player during the opening or in the menu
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
        _terrain.Update(_player.Eye);
        _trees.Update(_treeField, _player.Eye);
        _grass.Update(_player.Eye);
        _creatures.Update(_player.Position, _dayCycle.Sample(), dt);
        _creatureRenderer.Update(_creatures);
        _chickens.Update(_player.Position, dt);
        _chickenRenderer.Update(_chickens.All);
        UpdateRipples();
        Aim();
        Gather(dt);
        Sow(dt);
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

    /// <summary>
    /// What is under the crosshair: where a block of the material in hand would go, and the block,
    /// tree or grassy tile in reach that would be broken (not through the ground or a wall).
    /// </summary>
    private void Aim()
    {
        _gatherTarget = null;
        _plan = null;
        _aimedBlock = null;
        _mowTarget = null;
        if (!_mouseCaptured) return;
        var eye = _player.Eye;
        var look = _player.LookDirection;
        if (Held is { } material && !material.IsSeeds()) _plan = _blocks.Plan(eye, look, BuildReach, _treeField.TrunkIn, _player.Position, Player.BodyRadius, Player.Height);
        float limit = ReachDistance;
        bool groundHit = _terrainField.Raycast(eye, look, ReachDistance, out var ground);
        if (groundHit) limit = Vector3.Distance(eye, ground) + 0.3f;
        if (_blocks.Raycast(eye, look, limit) is { } block)
        {
            limit = block.Distance;
            _aimedBlock = block;
        }
        _gatherTarget = _treeField.Pick(eye, look, limit);
        if (_gatherTarget is not null) _aimedBlock = null;
        // Nothing else aimed at: the tile under the crosshair can be mown if any of it holds grass
        // or reed clumps stand on it (as far as seeds can be thrown, and not past a tree).
        if (_gatherTarget is null && _aimedBlock is null && AimedTile() is { } tile
            && _treeField.Pick(eye, look, tile.Distance) is null
            && (TileHasGrass(tile.Center) || ReedsOn(tile.Center).Count > 0))
            _mowTarget = tile.Center;
        // A reed clump is aimed at as a whole (its stems, its base, the ground under them; they
        // spread over the tiles around its own), nearer than the ground or anything else aimed at:
        // then its own tile is the one torn up.
        if (_gatherTarget is null && _aimedBlock is null && _treeField.PickReed(eye, look, BuildReach) is var (reed, reedDistance)
            && (!groundHit || reedDistance <= Vector3.Distance(eye, ground) + 0.5f) && _treeField.Pick(eye, look, reedDistance) is null
            && (_blocks.Raycast(eye, look, reedDistance) is null))
            _mowTarget = _terrainField.TileCenter(reed.Position.X, reed.Position.Z);
    }

    private void PlaceBlock(BlockPlan plan)
    {
        if (Held is not { } material) return;
        if (!_inventory.Take(material, 1))
        {
            Toast("Mancano materiali", new Vector4(1f, 0.6f, 0.6f, 1f));
            return;
        }
        _blocks.Add(plan.Position, material);
        _dirty = true;
    }

    // How long a block takes to break, and the colours of the chips.
    private static readonly (Vector3, Vector3) WoodChips = (new(0.42f, 0.29f, 0.26f), new(0.27f, 0.18f, 0.19f));
    private static readonly (Vector3, Vector3) StoneChips = (new(0.52f, 0.48f, 0.56f), new(0.40f, 0.37f, 0.46f));
    private static readonly (Vector3, Vector3) CrystalChips = (new(0.75f, 0.55f, 1.0f), new(0.45f, 0.85f, 1.0f));
    private static float BreakSeconds(Resource r) => r switch { Resource.Wood => 0.45f, Resource.Stone => 0.6f, _ => 0.35f };
    private static (Vector3, Vector3) ChipsOf(Resource r) => r switch
    {
        Resource.Wood => WoodChips, Resource.Stone => StoneChips, Resource.Glass => (TreeModels.GlassChip, TreeModels.GlassChip2), _ => CrystalChips,
    };

    // Tearing up grass: the whole terrain tile aimed at is torn up almost at once, for good
    // (Blocks.TearUp), giving one seed. Sowing a seed (right button) greens the tile where it lands,
    // SowFlight seconds after it is thrown; holding the button sows a strip, a seed every
    // SowInterval seconds wherever the aim has moved on to another tile.
    private const float MowSeconds = 0.12f, SowFlight = 0.55f, SowInterval = 0.3f;
    private static readonly (Vector3, Vector3) SeedGlow = (new(0.45f, 1.0f, 0.85f), new(0.8f, 0.6f, 1.0f));
    private static readonly (Vector3, Vector3) ReedSeedGlow = (new(1.0f, 0.6f, 0.35f), new(1.0f, 0.85f, 0.5f));
    private readonly List<(Vector3 At, double LandsAt, Resource Seeds)> _sown = new(); // seeds in the air
    private Vector3? _lastSown;
    private double _thrownAt = double.NegativeInfinity; // when seeds were last thrown (the jar's flick, see DrawHeldItem)
    private const float FlickSeconds = 0.35f;
    private double _balkedAt = double.NegativeInfinity; // when a throw was cut short (nothing can be sown there)
    private const float BalkSeconds = 0.22f;
    private double _nextSowAt;
    private const float ButterflyGrass = 0.6f; // how grown planted grass must be for butterflies
    private Vector3? _mowTarget; // the centre of the grassy tile under the crosshair, when nothing else is aimed at
    private readonly record struct MowKey(int X, int Z); // what is being mown (for the progress of the blow)

    /// <summary>
    /// Whether grass grows at a point of the ground (so it can be torn up): a meadow not torn up
    /// (growing back counts), or grass planted. The tests follow GrassRenderer's (a little more
    /// generous: it tests each clump, this one point), so no visible grass is left out.
    /// </summary>
    private bool GrassAt(Vector3 p)
    {
        float growth = _blocks.GrassGrowth(p.X, p.Z);
        if (_blocks.Planted(p.X, p.Z)) return growth > 0f; // even just sown (it gives its seed back)
        if (growth <= 0.2f) return false;
        return p.Y >= TerrainField.WaterLevel + 1f && GroundMaterials.GrassCover(p.X, p.Z) > 0.1f
            && GroundMaterials.GrassWeight(p, _terrainField.Normal(p.X, p.Z).Y) >= 0.3f;
    }

    /// <summary>
    /// The terrain tile under the crosshair within BuildReach, with no block in the way: its centre
    /// (at its height) and how far along the view it was hit. A wall counts for the tile it belongs to.
    /// </summary>
    private (Vector3 Center, float Distance)? AimedTile()
    {
        var eye = _player.Eye;
        var look = _player.LookDirection;
        if (!_terrainField.Raycast(eye, look, BuildReach, out var ground)) return null;
        float distance = Vector3.Distance(eye, ground);
        if (_blocks.Raycast(eye, look, distance) is not null) return null;
        return (_terrainField.TileCenter(ground.X + look.X * 0.05f, ground.Z + look.Z * 0.05f), distance);
    }

    /// <summary>
    /// Whether grass grows in a column, to be mown: wherever the grass renderer put blades (so all
    /// the grass seen can be torn up), and not already torn up meanwhile; beyond the grass it
    /// draws, as <see cref="GrassAt(Vector3)"/> says.
    /// </summary>
    private bool GrassAt(int x, int z) =>
        (_grass.HasBlades(x, z) ?? GrassAt(new Vector3(x + 0.5f, _terrainField.Height(x + 0.5f, z + 0.5f), z + 0.5f)))
        && _blocks.GrassGrowth(x + 0.5f, z + 0.5f) > 0f;

    private bool TileHasGrass(Vector3 center) => Blocks.TileColumns(center.X, center.Z).Any(c => GrassAt(c.X, c.Z));

    /// <summary>The reed clumps standing on the 2 m tile of a point (torn up with its grass).</summary>
    private List<TreeInstance> ReedsOn(Vector3 p)
    {
        const float t = TerrainField.TileSize;
        var min = new Vector2(MathF.Floor(p.X / t) * t, MathF.Floor(p.Z / t) * t);
        return _treeField.ReedsIn(min, min + new Vector2(t));
    }

    private static readonly Vector3 ReedChip = new(0.55f, 0.33f, 0.30f), ReedChip2 = new(0.22f, 0.10f, 0.18f);

    /// <summary>Whether grass can be planted in a column: bare ground above the water, not under blocks or rock.</summary>
    private bool Plantable(int x, int z)
    {
        float cx = x + 0.5f, cz = z + 0.5f, y = _terrainField.Height(cx, cz);
        return y > TerrainField.WaterLevel + 0.3f && _terrainField.SpireHeight(cx, cz) <= 0f
            && !GrassAt(x, z);
    }

    /// <summary>
    /// Whether a reed clump can be planted on the 2 m tile of a point: none stands there yet, nor
    /// any block, the ground is no deeper under the water than the wild reeds grow, and not rock.
    /// </summary>
    private bool ReedsPlantable(Vector3 ground) =>
        ground.Y >= TerrainField.WaterLevel - 1.2f && _terrainField.SpireHeight(ground.X, ground.Z) <= 0f
        && ReedsOn(ground).Count == 0 && Blocks.TileColumns(ground.X, ground.Z).All(c => _blocks.Column(c.X, c.Z) is null);

    /// <summary>
    /// Throws a seed of the kind in hand at the ground aimed at: a glowing handful arcs from the
    /// hand, and grass (or a reed clump) starts growing where it lands (see <see cref="Sow(float)"/>).
    /// Where nothing can grow, no seed goes; while the button is held, a seed goes only where the
    /// aim has moved on.
    /// </summary>
    private void Sow(bool click)
    {
        if (Held is not { } seeds || !seeds.IsSeeds()) return;
        var eye = _player.Eye;
        var look = _player.LookDirection;
        if (AimedTile() is not { Center: var ground }) return;
        if (!click && _lastSown == ground) return;
        bool reeds = seeds == Resource.ReedSeeds;
        bool free = reeds
            ? ReedsPlantable(ground) && !_sown.Any(s => s.Seeds == seeds && ReedsTile(s.At) == ReedsTile(ground))
            : !_sown.Any(s => s.At == ground) && _blocks.CanPlant(Blocks.TileColumns(ground.X, ground.Z), Plantable);
        if (!free)
        {
            if (click) _balkedAt = _time; // no seed thrown: the jar's flick starts and stops short
            return;
        }
        _inventory.Take(seeds, 1);
        _lastSown = ground;
        var right = Vector3.Normalize(Vector3.Cross(look, Vector3.UnitY));
        var hand = eye + look * 0.5f + right * 0.35f - Vector3.UnitY * 0.35f;
        var (glow, glow2) = reeds ? ReedSeedGlow : SeedGlow;
        _debris.Throw(hand, ground, SowFlight, 16, glow, glow2);
        _thrownAt = _time;
        _sown.Add((ground, _time + SowFlight, seeds));
    }

    // The 2 m tile a point is on (reeds grow one clump to a tile).
    private static (int, int) ReedsTile(Vector3 p) => ((int)MathF.Floor(p.X / TerrainField.TileSize), (int)MathF.Floor(p.Z / TerrainField.TileSize));

    /// <summary>Keeps sowing while the right button is held, and plants the seeds that have landed.</summary>
    private void Sow(float dt)
    {
        bool holding = _mouseCaptured && IntroOver && !_panelOpen && Held is { } seeds && seeds.IsSeeds() && _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Right));
        if (!holding) _lastSown = null;
        else if (_time >= _nextSowAt)
        {
            Sow(click: false);
            _nextSowAt = _time + SowInterval;
        }
        for (int i = _sown.Count - 1; i >= 0; i--)
        {
            if (_sown[i].LandsAt > _time) continue;
            var (at, _, kind) = _sown[i];
            _sown.RemoveAt(i);
            if (kind == Resource.ReedSeeds)
            {
                if (!ReedsPlantable(at)) continue;
                _treeField.PlantReeds(at);
                _blocks.Water(Blocks.TileColumns(at.X, at.Z)); // the ground looks watered, as for grass
                _dirty = true;
            }
            else if (_blocks.Plant(Blocks.TileColumns(at.X, at.Z), Plantable) > 0) _dirty = true;
        }
    }

    /// <summary>
    /// Holding the left button on a tree, a palm, a block or a grassy tile hits it: chips fly off
    /// where the blow lands, and after a moment it breaks, bursting into chips and cubes of its
    /// material (a block gives itself back) that fall around and wait to be picked up (see
    /// <see cref="Debris"/>). Trees never come back.
    /// </summary>
    private void Gather(float dt)
    {
        bool holding = _mouseCaptured && IntroOver && !_panelOpen && (_input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left)) || _time > AutoBreakAt);
        object? key = _gatherTarget?.Tree ?? (object?)_aimedBlock?.Block
            ?? (_mowTarget is { } aimedGrass ? new MowKey((int)MathF.Floor(aimedGrass.X), (int)MathF.Floor(aimedGrass.Z)) : null);
        if (!holding || key is null)
        {
            _gathering = null;
            _gatherProgress = 0;
            return;
        }
        if (!Equals(_gathering, key))
        {
            _gathering = key;
            _gatherProgress = 0;
        }
        _gatherProgress += dt;

        var look = _player.LookDirection;
        Vector3 chip, chip2, hit;
        float seconds;
        if (_gatherTarget is { } target)
        {
            (chip, chip2, seconds) = (target.Yield.Chip, target.Yield.Chip2, target.Yield.Seconds);
            hit = _player.Eye + look * MathF.Max(target.Distance - target.Yield.PickRadius * 0.3f, 0.3f);
        }
        else if (_aimedBlock is { } block)
        {
            var material = _blocks.At(block.Block) ?? Resource.Wood;
            (chip, chip2) = ChipsOf(material);
            // A vein is broken like the rock around it, but its chips glint with the mineral;
            // glowstone's with its light.
            if (_blocks.VeinAt(block.Block) is { } ore) chip2 = ChipsOf(ore).Item1;
            if (_blocks.GlowstoneAt(block.Block) is { } glow) chip2 = Blocks.GlowstoneColors[glow];
            seconds = BreakSeconds(material);
            hit = block.Point - look * 0.05f;
        }
        else
        {
            var grass = _mowTarget!.Value;
            var color = GroundMaterials.GrassColor(grass.X, grass.Z);
            (chip, chip2, seconds) = TileHasGrass(grass) ? (color, color * 0.6f, MowSeconds) : (ReedChip, ReedChip2, MowSeconds);
            hit = grass + new Vector3(0, 0.4f, 0);
        }

        // Chips from the point hit, thrown back toward the player.
        _chipTimer += dt * 30f;
        int chips = (int)_chipTimer;
        _chipTimer -= chips;
        _debris.Chips(hit, -look, chips, chip, chip2);
        if (_gatherProgress < seconds) return;

        if (_gatherTarget is { } broken)
        {
            var yield = broken.Yield;
            var tree = broken.Tree;
            _debris.Burst(tree.Position, yield.PickHeight * 1.5f, yield.PickRadius * 1.5f, 40 + 10 * Math.Min(yield.Amount.Count, 8), chip, chip2);
            _debris.Spill(yield.Amount.Resource, Math.Min(yield.Amount.Count, 32), tree.Position, MathF.Min(yield.PickHeight, 3f));
            _treeField.Gather(tree);
        }
        else if (_mowTarget is { } mown)
        {
            // The tile's grass and reeds burst into bits, torn up for good, and leave a seed of each
            // (grass seeds, reed seeds) to plant elsewhere.
            var reeds = ReedsOn(mown);
            int grassy = _blocks.TearUp(Blocks.TileColumns(mown.X, mown.Z).ToList(), GrassAt);
            if (reeds.Count > 0)
            {
                _treeField.Gather(reeds);
                _debris.Burst(mown + new Vector3(0, 0.6f, 0), 1.6f, TerrainField.TileSize * 0.6f, 20 + 10 * Math.Min(reeds.Count, 4), ReedChip, ReedChip2);
            }
            if (grassy > 0)
            {
                _debris.Burst(mown, 0.9f, TerrainField.TileSize * 0.6f, 40, chip, chip2);
                _debris.Spill(Resource.Seeds, 1, mown, 0.4f);
            }
            if (reeds.Count > 0) _debris.Spill(Resource.ReedSeeds, 1, mown, 0.4f);
            _mowTarget = null;
        }
        else
        {
            // A block breaks into chips and gives itself back as a cube; glowstone (found only
            // under the water) is no material: it shatters and is gone.
            var at = _aimedBlock!.Value.Block;
            bool glowstone = _blocks.GlowstoneAt(at) is not null;
            var material = _blocks.Remove(at) ?? Resource.Wood;
            _debris.Burst(at.Center - new Vector3(0, 0.5f, 0), 1f, 0.5f, 25, chip, chip2);
            if (!glowstone) _debris.Spill(material, 1, at.Center - new Vector3(0, 0.5f, 0), 0.5f);
        }
        _gathering = null;
        _gatherProgress = 0;
        _dirty = true;
    }

    private void Toast(string text, Vector4 color) => _toasts.Add((text, color, _time + 2.2));

    // The small waves on the water (RippleSim): every RipplerRefresh seconds the reed clumps,
    // lotus and blocks standing in the water within RippleRange (the nearest MaxRipplers) are
    // gathered; each bobs gently, sending rings out, and the player wading or swimming pushes the
    // water as they go (a wake, a V when faster than the waves), and bobs a little keeping still.
    private const int MaxRipplers = 40;
    private const float RippleRange = 30f, RipplerRefresh = 0.2f;
    // The swimmer's strokes push the water up and down (StrokeRate a second), harder the faster
    // they go; the reeds and lotus bob at RingRate, each in its own phase. Neither takes water away.
    private const float WakePush = 0.3f, WakeRadius = 0.25f, BobPush = 0.05f, RingPush = 0.25f, StrokeRate = 9.5f, RingRate = 11f;
    private readonly Vector4[] _ripplers = new Vector4[MaxRipplers];
    private readonly Vector4[] _rippleSources = new Vector4[RippleSim.MaxSources];
    private readonly float[] _rippleFoam = new float[RippleSim.MaxSources];
    // Swimming, small patches of white foam are left behind (FoamRate per second for each metre a
    // second over FoamFrom, half a metre behind), fading as the swimmer goes on.
    private const float FoamRate = 2.2f, FoamFrom = 0.6f, FoamRadius = 0.45f;
    private readonly List<(float Distance, Vector4 Rippler)> _rippleScratch = new();
    private int _ripplerCount;
    private double _ripplersAt = double.NegativeInfinity;
    private bool _inWater;
    // Debug (ALONE_WAKE_TEST=1): something swims round in a circle ahead of the player, to watch the wake.
    private static readonly bool WakeTest = Environment.GetEnvironmentVariable("ALONE_WAKE_TEST") == "1";

    private void UpdateRipples()
    {
        if (_time - _ripplersAt >= RipplerRefresh)
        {
            _rippleScratch.Clear();
            _treeField.WaterRipplers(_player.Position, RippleRange, _rippleScratch);
            // Blocks standing in the water, through its surface.
            var center = new Vector2(_player.Position.X, _player.Position.Z);
            foreach (var (block, _) in _blocks.All)
            {
                if (block.Bottom >= TerrainField.WaterLevel || block.Top <= TerrainField.WaterLevel) continue;
                var c = new Vector2(block.X + 0.5f, block.Z + 0.5f);
                float d = Vector2.Distance(c, center);
                if (d < RippleRange) _rippleScratch.Add((d, new Vector4(c.X, c.Y, 0.6f, (block.X * 7 + block.Z * 13) % 40)));
            }
            _rippleScratch.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            _ripplerCount = Math.Min(MaxRipplers, _rippleScratch.Count);
            for (int i = 0; i < _ripplerCount; i++) _ripplers[i] = _rippleScratch[i].Rippler;
            _ripplersAt = _time;
        }
        _inWater = _player.Position.Y < TerrainField.WaterLevel - 0.1f;
    }

    // What pushes the water this frame (x, z, radius, push per second), for RippleSim.Step, and
    // the foam each leaves (_rippleFoam, per second).
    private int RippleSources()
    {
        int n = 0;
        Array.Clear(_rippleFoam);
        float t = (float)_time;
        for (int i = 0; i < _ripplerCount && n < _rippleSources.Length - 2; i++)
        {
            // Each bobs at its own pace (its phase; reed clumps have it negative).
            var r = _ripplers[i];
            float phase = MathF.Abs(r.W);
            _rippleSources[n++] = new Vector4(r.X, r.Y, MathF.Max(r.Z * 0.6f, 0.15f), RingPush * MathF.Sin(t * (RingRate + phase % 2f) + phase));
        }
        if (_inWater)
        {
            var v = new Vector2(_player.Velocity.X, _player.Velocity.Z);
            float speed = v.Length();
            var feet = new Vector2(_player.Position.X, _player.Position.Z);
            _rippleSources[n++] = new Vector4(feet, WakeRadius,
                (WakePush * speed + BobPush * MathF.Max(0f, 1f - speed)) * MathF.Sin(t * StrokeRate));
            if (speed > FoamFrom)
            {
                _rippleSources[n] = new Vector4(feet - v / speed * 0.5f, FoamRadius, 0f);
                _rippleFoam[n++] = FoamRate * (speed - FoamFrom);
            }
        }
        if (WakeTest)
        {
            var look = _player.LookDirection;
            var ahead = new Vector2(_player.Position.X, _player.Position.Z) + Vector2.Normalize(new Vector2(look.X, look.Z)) * 14f;
            float a = t * 0.45f; // 3 m/s round a circle of 6.5 m
            var p = ahead + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 6.5f;
            _rippleSources[n++] = new Vector4(p.X, p.Y, WakeRadius, WakePush * 3f * MathF.Sin(t * StrokeRate));
            var behind = p - new Vector2(-MathF.Sin(a), MathF.Cos(a)) * 0.5f; // (it goes round anticlockwise)
            _rippleSources[n] = new Vector4(behind.X, behind.Y, FoamRadius, 0f);
            _rippleFoam[n++] = FoamRate * (3f - FoamFrom);
        }
        return n;
    }

    private void OnRender(double deltaTime)
    {
        _frames++;
        var size = _window.FramebufferSize;
        if (size.X == 0 || size.Y == 0) return; // minimised

        var eye = _player.Eye;
        var look = _player.LookDirection;
        var view = Matrix4x4.CreateLookAt(eye, eye + look, Vector3.UnitY);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)size.X / size.Y, NearPlane, FarPlane);

        _profiler.BeginFrame();
        // The terrain's slow materials around the camera (redrawn only after moving far).
        _groundMap.Update(eye);

        // While the opening's black covers the whole screen the world is not drawn at all: it
        // could not be seen, and drawing it while it is being built took the frames down to a
        // few a second, so the title's glow stuttered. Just the title.
        if (OpeningOpaque)
        {
            _post.BeginScene();
            _gl.ClearColor(0f, 0f, 0f, 1f);
            _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            DrawLoadingFade(_post.SceneWidth, _post.SceneHeight);
            _post.Finish(0f, 0f, 1f);
            _profiler.EndFrame();
            SaveScreenshot(size.X, size.Y);
            return;
        }
        _profiler.Section("ombre");
        var atmosphere = _dayCycle.Sample();
        float time = (float)_time;
        _lightCount = CollectLights(eye);
        var shadowCenter = _player.Position;
        if (On("shadow")) _shadowMap.Render(shadowCenter, atmosphere.LightDirection, time, () =>
        {
            _terrain.DrawNear(shadowCenter, ShadowMap.Radius * 1.5f);
            _shadowMap.SetInstanced(true);
            _trees.DrawShadowCasters();
            _shadowMap.SetInstanced(false);
            _shadowMap.SetCasterModel(Matrix4x4.Identity);
            _blockRenderer.Draw();
            _chickenRenderer.DrawShadow(_shadowMap.LightViewProjection, time); // remaining casters bind their own shaders
        });
        // Everything from here to the post-process goes into the HDR scene buffer.
        _post.BeginScene();
        _gl.Clear(ClearBufferMask.DepthBufferBit); // the sky covers every pixel
        _cloudNoise.Bind(SkyRenderer.CloudNoiseUnit);
        _indoor.Bind();
        _groundMap.Bind();
        var skyView = Matrix4x4.CreateLookAt(Vector3.Zero, look, Vector3.UnitY);
        var skyViewProjection = skyView * projection;

        // Nearest and most covering first: the trees and the grass fill the depth buffer, so the
        // terrain under them is rejected before its costly shading (in a meadow that took the
        // terrain from ~1.9 to ~0.3 ms at 1080p).
        _shadowMap.Bind(0);
        _profiler.Section("alberi");
        SetWorldUniforms(_treeShader, view * projection, eye, atmosphere, time);
        // The lotus ride the swell, read from the same sea floor map as the water.
        _seaFloor.Bind();
        _treeShader.Set("uSeaFloor", SeaFloorMap.Unit);
        _treeShader.Set("uSeaFloorOrigin", float.IsNaN(_seaFloor.Origin.X) ? new Vector2(1e9f) : _seaFloor.Origin);
        _treeShader.Set("uSeaFloorExtent", SeaFloorMap.Extent);
        _treeShader.Set("uWaterLevel", TerrainField.WaterLevel);
        if (On("trees")) _trees.Draw(look, FieldOfView, (float)size.X / size.Y, floating: f => _treeShader.Set("uFloat", f ? 1f : 0f));

        // Grass blades are seen from both sides.
        _profiler.Section("erba");
        SetWorldUniforms(_grassShader, view * projection, eye, atmosphere, time);
        _grassShader.Set("uGrassRadius", GrassRenderer.Radius);
        _gl.Disable(EnableCap.CullFace);
        if (On("grass")) _grass.Draw(eye, view * projection, _grassShader, _player.Position, _chickens.All);
        _gl.Enable(EnableCap.CullFace);

        _profiler.Section("terreno");
        SetWorldUniforms(_terrainShader, view * projection, eye, atmosphere, time);
        _terrainShader.Set("uGroundHayEnabled", _groundHayEnabled ? 1f : 0f);
        _terrainShader.Set("uGroundHay", GroundHayTexture.Unit);
        _terrainShader.Set("uGroundHayMetres", GroundHayTexture.Metres);
        if (_groundHayEnabled) _groundHay.Bind();
        if (On("terrain")) _terrain.Draw(view * projection);

        _profiler.Section("creature+blocchi");
        // Butterflies, birds and fish (fish before the water, which then refracts them).
        SetWorldUniforms(_creatureShader, view * projection, eye, atmosphere, time);
        _creatureRenderer.Draw(_creatureShader);
        // The chickens.
        SetWorldUniforms(_chickenShader, view * projection, eye, atmosphere, time);
        _chickenShader.Set("uGlass", 0f);
        _chickenShader.Set("uSnowless", 0f);
        _chickenRenderer.Draw(_chickenShader);

        // What the player built (and the rock spires): crystal blocks glow steadily.
        SetWorldUniforms(_objectShader, view * projection, eye, atmosphere, time);
        _objectShader.Set("uModel", Matrix4x4.Identity);
        _blockRenderer.Draw();
        _blockRenderer.DrawFar(_blocks);

        // Chips and cubes of material (the object fragment shader, with the cube vertex shader).
        _cubeList.Clear();
        _debris.Collect(_cubeList, time);
        if (_cubeList.Count > 0)
        {
            SetWorldUniforms(_cubeShader, view * projection, eye, atmosphere, time);
            _cubes.Draw(_cubeList);
        }

        // A snapshot of the opaque scene: the water shows it beneath, the clouds read its depth.
        // (Taken before the sky: where the water covers the sky, it is deep enough to hide it.)
        _profiler.Section("copia");
        _post.SnapshotForWater(colorUnit: 3, depthUnit: 4);

        // The sky last, only where nothing covers it (see SkyRenderer), over the clouds ray-marched
        // at half resolution.
        _profiler.Section("nuvole");
        Matrix4x4.Invert(skyViewProjection, out var inverseSkyViewProj);
        bool underwater = eye.Y < TerrainField.WaterLevel;
        if (On("sky") && !underwater)
        {
            _sky.DrawClouds(inverseSkyViewProj, eye, (float)_dayCycle.Elapsed, atmosphere, time, depthUnit: 4, _post.SceneWidth, _post.SceneHeight);
            _post.BindScene();
        }
        _profiler.Section("cielo");
        if (On("sky")) _sky.Draw(inverseSkyViewProj, eye, (float)_dayCycle.Elapsed, atmosphere, time);

        // The water, over the snapshot, mirroring the sky's smooth layers from a small map.
        _profiler.Section("acqua");
        if (On("water"))
        {
            _sky.DrawLayers(atmosphere, time, (float)_dayCycle.Elapsed);
            if (On("ripples") && !Paused)
            {
                int sources = RippleSources();
                _rippleSim.Step(eye, (float)deltaTime, _rippleSources.AsSpan(0, sources), _rippleFoam.AsSpan(0, sources));
            }
            _post.BindScene();
        }
        SetWorldUniforms(_waterShader, view * projection, eye, atmosphere, time);
        _waterShader.Set("uSkyLayers", SkyRenderer.LayersUnit);
        _waterShader.Set("uUnderColor", 3);
        _waterShader.Set("uUnderDepth", 4);
        _seaFloor.Bind();
        _waterShader.Set("uSeaFloor", SeaFloorMap.Unit);
        _waterShader.Set("uSeaFloorOrigin", float.IsNaN(_seaFloor.Origin.X) ? new Vector2(1e9f) : _seaFloor.Origin);
        _waterShader.Set("uSeaFloorExtent", SeaFloorMap.Extent);
        _waterShader.Set("uScreenSize", _post.SceneSize);
        _waterShader.Set("uNear", NearPlane);
        _waterShader.Set("uFar", FarPlane);
        _waterShader.Set("uWaterLevel", TerrainField.WaterLevel);
        _waterShader.Set("uRipples", RippleSim.Unit);
        _waterShader.Set("uRippleOrigin", _rippleSim.Origin);
        if (On("water")) _water.Draw();

        // Glass: glass blocks and the glass cubes lying around.
        _profiler.Section("vetro");
        // (The object and cube shaders keep this frame's world uniforms, set for the blocks and cubes.)
        _objectShader.Use();
        _objectShader.Set("uGlass", 1f);
        if (_cubeList.Count > 0)
        {
            _cubeShader.Use();
            _cubeShader.Set("uGlass", 1f);
        }
        BeginGlass();
        for (int side = 0; side < 2; side++)
        {
            _objectShader.Use();
            _blockRenderer.DrawGlass();
            if (_cubeList.Count > 0)
            {
                _cubeShader.Use();
                _cubes.DrawGlass();
            }
            GlassBackFacesDone();
        }
        EndGlass();
        _objectShader.Use();
        _objectShader.Set("uGlass", 0f);
        if (_cubeList.Count > 0)
        {
            _cubeShader.Use();
            _cubeShader.Set("uGlass", 0f);
        }

        _profiler.Section("pulviscolo+pioggia");
        float heightAboveGround = eye.Y - _ground.Height(eye.X, eye.Z, eye.Y);
        float pointScale = _post.SceneHeight / (2f * MathF.Tan(FieldOfView / 2));
        _motes.Draw(view * projection, eye, atmosphere, time, heightAboveGround, pointScale, _indoor);
        if (eye.Y > TerrainField.WaterLevel) _rain.Draw(view * projection, eye, time, _weather.Rain, _weather.Storm, atmosphere.Night, pointScale, _indoor);
        if (eye.Y > TerrainField.WaterLevel) _snow.Draw(view * projection, eye, time, _weather.Snow, _weather.Blizzard, atmosphere.Night, pointScale, _indoor);

        DrawHeldItem(view, time);

        // The opening's title goes into the scene, so the bloom gives its letters a real glow.
        DrawLoadingFade(_post.SceneWidth, _post.SceneHeight);

        _profiler.Section("post");
        if (On("post")) _post.Finish(atmosphere.Night, MathF.Min(MathF.Max(_weather.Snow, _weather.SnowCover * 0.6f) + 0.2f * _weather.Blizzard, 1f), _blackShown);

        // (Not over the opening's black: the interface comes once it is over.)
        if (IntroOver)
        {
            _crosshair.Draw();
            DrawHud(size.X, size.Y);
        }
        _profiler.EndFrame();

        SaveScreenshot(size.X, size.Y);
    }

    private bool Ctrl => _keyboard.IsKeyPressed(Key.ControlLeft) || _keyboard.IsKeyPressed(Key.ControlRight)
        || _keyboard.IsKeyPressed(Key.SuperLeft) || _keyboard.IsKeyPressed(Key.SuperRight); // (Cmd on the Mac)

    // Ctrl+S: the frame being drawn is saved as a PNG once finished (everything seen, the interface
    // too), compressed and written on the thread pool so the game does not stop.
    private bool _shotWanted;
    private int _shotFrame;
    private Task _shotWriting = Task.CompletedTask;

    private void SaveScreenshot(int width, int height)
    {
        if (_shotWanted)
        {
            _shotWanted = false;
            var pixels = Screenshot.Capture(_gl, width, height);
            string folder = Screenshot.Folder, file = Path.Combine(folder, $"Alone {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
            Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    Screenshot.Write(pixels, width, height, file);
                }
                catch (Exception e) { Console.Error.WriteLine($"Screenshot non salvato: {e.Message}"); }
            });
            Toast("Screenshot salvato", new Vector4(0.8f, 1f, 0.9f, 1f));
            if (LogHud) Console.WriteLine($"Screenshot: {file}");
        }
        if (Screenshot.Path is { } shot && _time > Screenshot.At + _shotFrame * Screenshot.Step)
        {
            // A sequence has at most one PNG encoder in flight, so verification does not stall
            // movement or build up an unbounded queue of full-resolution frame buffers.
            if (!_shotWriting.IsCompleted) return;
            _shotWriting.GetAwaiter().GetResult();
            if (_shotFrame >= Screenshot.Frames) { _window.Close(); return; }
            string file = Screenshot.Frames == 1 ? shot : Path.Combine(Path.GetDirectoryName(shot) ?? "",
                $"{Path.GetFileNameWithoutExtension(shot)}-{_shotFrame:000}{Path.GetExtension(shot)}");
            if (Screenshot.Frames == 1)
            {
                Screenshot.Save(_gl, width, height, file);
                _window.Close();
            }
            else
            {
                var pixels = Screenshot.Capture(_gl, width, height);
                _shotWriting = Task.Run(() => Screenshot.Write(pixels, width, height, file));
                if (LogHud) Console.WriteLine($"Fotogramma {_shotFrame:000} t={_time.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}");
                _shotFrame++;
            }
        }
    }

    /// <summary>
    /// The material in hand, low on the right of the view, swaying as the player walks and chopping
    /// while gathering. Drawn big, so the block fills the corner where a hand would be.
    /// </summary>
    // Switching what is in hand, the item held sinks out of the view below (SwapOutSeconds), as if
    // put back in a pocket, and the new one rises from there (SwapInSeconds), overshooting its place a
    // little. _swapOut goes 0 (in place) .. 1 (out of view); _shownItem is the one drawn meanwhile.
    private const float SwapOutSeconds = 0.14f, SwapInSeconds = 0.26f, SwapDrop = 0.6f;
    private Resource? _shownItem;
    private int _shownCount; // how much of it there is (a jar of seeds shows how full it is)
    private float _swapOut = 1f;
    private bool _swapComing;

    private void UpdateHeldSwap(float dt)
    {
        if (Held != _shownItem && _shownItem is not null)
        {
            _swapComing = false;
            _swapOut = MathF.Min(1f, _swapOut + dt / SwapOutSeconds);
            if (_swapOut < 1f) return;
        }
        if (Held != _shownItem)
        {
            _shownItem = Held;
            _swapOut = 1f;
        }
        if (_shownItem is null) return;
        _shownCount = _inventory[_slot]?.Count ?? 0;
        _swapComing = _swapOut > 0f;
        _swapOut = MathF.Max(0f, _swapOut - dt / SwapInSeconds);
    }

    private void DrawHeldItem(Matrix4x4 view, float time)
    {
        if (_shownItem is not { } resource) return;
        // Going out it speeds up as it sinks; coming in it slows down, rising a touch past its place (ease out back).
        float swap;
        if (_swapComing)
        {
            float t = 1f - _swapOut - 1f;
            swap = -(2.2f * t * t * t + 1.2f * t * t); // 1 - easeOutBack(1 - _swapOut)
        }
        else swap = _swapOut * _swapOut;
        Matrix4x4.Invert(view, out var cameraToWorld);
        float bobX = MathF.Cos(_bobPhase) * 0.012f, bobY = -MathF.Abs(MathF.Sin(_bobPhase)) * 0.018f;
        float chop = _gathering is not null ? 0.5f + 0.5f * MathF.Sin(time * 14f) : 0f;
        // The seed jar is big and low, its bottom out of the view (so no hand is missed).
        bool jar = resource.IsSeeds();
        float lift = jar ? 0.06f : 0f;
        // Throwing seeds, the jar flicks forward and up, tipping its mouth toward the ground aimed at,
        // and swings back.
        float since = (float)(_time - _thrownAt) / FlickSeconds;
        float flick = jar && since is >= 0f and < 1f ? MathF.Sin(MathF.PI * since) * (1f - 0.3f * since) : 0f;
        // Where nothing can be sown (grass there already), the flick is cut short: a small start, and back.
        float balked = (float)(_time - _balkedAt) / BalkSeconds;
        if (jar && balked is >= 0f and < 1f) flick = MathF.Max(flick, 0.28f * MathF.Sin(MathF.PI * MathF.Sqrt(balked)));
        var local = Matrix4x4.CreateScale(jar ? 0.6f : 0.34f) * Matrix4x4.CreateRotationY(-0.55f)
                    * Matrix4x4.CreateRotationX(0.2f + chop * 0.5f - flick * 0.75f + swap * 0.5f) * Matrix4x4.CreateRotationZ(flick * 0.2f - swap * 0.35f)
                    * Matrix4x4.CreateTranslation(0.42f + bobX - flick * 0.04f + swap * 0.08f, -0.38f + lift + bobY - chop * 0.05f + flick * 0.07f - swap * SwapDrop,
                        -0.72f - chop * 0.06f - flick * 0.12f);

        // Over everything, never cut by a wall the player stands against.
        _gl.DepthMask(true);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        _objectShader.Use();
        _objectShader.Set("uModel", local * cameraToWorld);
        _objectShader.Set("uSnowless", 1f);
        _objectRenderer.DrawItem(resource, _shownCount);
        if (!_objectRenderer.HasGlass(resource))
        {
            _objectShader.Set("uSnowless", 0f);
            return;
        }

        // Glass (the seed jar's, a glass block's panes) over the rest.
        _objectShader.Set("uGlass", 1f);
        BeginGlass();
        _objectRenderer.DrawItem(resource, _shownCount, glass: true);
        GlassBackFacesDone();
        _objectRenderer.DrawItem(resource, _shownCount, glass: true);
        EndGlass();
        _objectShader.Set("uGlass", 0f);
        _objectShader.Set("uSnowless", 0f);
    }

    // See-through glass is blended (premultiplied) over what is behind it without writing depth,
    // each thing twice: its far side (front faces culled), then its near side.
    private void BeginGlass()
    {
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _gl.CullFace(TriangleFace.Front);
    }

    private void GlassBackFacesDone() => _gl.CullFace(TriangleFace.Back);

    private void EndGlass()
    {
        _gl.CullFace(TriangleFace.Back);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
    }

    // Starting: the black, and in it the title (TitleCard) turning white over TitleInSeconds, with
    // a loading bar under it that creeps on by itself (never past 90%) while the land, the grass
    // and the trees around are built (LoadingMaxSeconds at the latest), and then fills up over
    // BarFillSeconds. Then, and not before WhiteSeconds, the whole screen, black, title and bar
    // together, fades out over FadeOutSeconds and the world is left. So nothing is ever seen being
    // built. It is drawn into the scene before the post-processing, so its letters glow (bloom).
    private const float TitleStart = 0.3f, TitleInSeconds = 0.6f, WhiteSeconds = 2.2f, FadeOutSeconds = 2.4f;
    private const float LoadingMaxSeconds = 12f, BarFillSeconds = 0.5f, BarPace = 1.8f;
    private double _loadedAt = double.NaN; // (seconds into the opening)
    // How far into the opening (a new game plays it again): it moves on at most MaxOpeningStep a
    // frame, so a slow frame (the first ones, compiling and creating buffers) slows the title down
    // instead of making it jump.
    private double _opening;
    private const double MaxOpeningStep = 1.0 / 30;
    private double Opening => _opening;
    private float _blackShown; // how opaque the opening's black is this frame (the grade keeps it black)

    // When the fade out starts (never, until the world around is built).
    private double FadeFrom => double.IsNaN(_loadedAt) ? double.PositiveInfinity : Math.Max(_loadedAt + BarFillSeconds, WhiteSeconds);

    /// <summary>Whether the opening's black still covers the whole screen (the world is not drawn then).</summary>
    private bool OpeningOpaque => Opening < FadeFrom;

    /// <summary>Whether the opening (title and fade from black) is over: until then the game answers no input at all.</summary>
    private bool IntroOver => Opening >= FadeFrom + FadeOutSeconds;

    private void DrawLoadingFade(int width, int height)
    {
        static float Smooth(double t) { float x = (float)Math.Clamp(t, 0.0, 1.0); return x * x * (3f - 2f * x); }
        _blackShown = 0f;
        if (IntroOver) return;
        double t = Opening;
        float shown = 1f - Smooth((t - FadeFrom) / FadeOutSeconds);
        _blackShown = shown;
        float white = Smooth((t - TitleStart) / TitleInSeconds);
        // The loading bar is a show: it creeps toward 90% while the world is built, then fills up.
        static float Creep(double t) => 0.9f * (1f - MathF.Exp(-(float)t / BarPace));
        float progress = double.IsNaN(_loadedAt) ? Creep(t) : float.Lerp(Creep(_loadedAt), 1f, Smooth((t - _loadedAt) / BarFillSeconds));
        // (The letters stay white, under the bloom's threshold, so they stay crisp; the glow
        // round them is drawn brighter, for the bloom to blur.)
        _hud.Begin(width, height);
        TitleCard.Draw(_hud, width, height, shown, new Vector4(white, white, white, shown), progress, white * shown, white * shown, (float)t);
        _hud.End();
    }

    /// <summary>The interface: the materials column, the progress of a blow, messages and the menu.</summary>
    private void DrawHud(int width, int height)
    {
        _hud.Begin(width, height);
        int s = _hud.Scale;
        var white = new Vector4(1f, 0.97f, 1f, 0.95f);
        var soft = new Vector4(0.9f, 0.86f, 1f, 0.75f);
        var red = new Vector4(1f, 0.45f, 0.5f, 1f);

        // The inventory: a column of slots in the middle of the left edge, each with its material
        // turning in it and the count; the one in hand glows with a pink halo. On the move, it slides
        // out of the screen to the left; standing still or turning the wheel brings it back in place.
        int slotSize = 26 * s, gap = 4 * s;
        // Coming in, a damped spring, 1 - cos(3.5 pi t) e^(-4.5 t): it springs about a quarter of
        // the way past its place to the right, then settles with smaller and smaller bounces (and
        // is exactly in place at t = 1). Going out, 1 - easeInBack(1 - shown): it first draws back
        // a touch to the right, then slides away.
        const float back = 2.6f;
        static float InBack(float t) => (back + 1f) * t * t * t - back * t * t;
        static float Spring(float t) => 1f - MathF.Cos(3.5f * MathF.PI * t) * MathF.Exp(-4.5f * t);
        float slide = _inventoryEntering ? Spring(_inventoryShown) : 1f - InBack(1f - _inventoryShown);
        float barX = float.Lerp(-slotSize - 12 * s, 10 * s, slide);
        float barY = (height - (Inventory.SlotCount * slotSize + (Inventory.SlotCount - 1) * gap)) / 2f;
        float SlotX(int i) => barX;
        float SlotY(int i) => barY + i * (slotSize + gap);
        var pink = new Vector4(1f, 0.45f, 0.85f, 1f);
        float pulse = 0.8f + 0.2f * MathF.Sin((float)_time * 3f);
        for (int ring = 4; ring >= 1; ring--)
        {
            // The halo: soft rings fading outward around the slot in hand.
            float r = ring * 1.5f * s;
            _hud.Rect(SlotX(_slot) - r, SlotY(_slot) - r, slotSize + 2 * r, slotSize + 2 * r, (pink with { W = 0.12f * pulse }));
        }
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            bool selected = i == _slot;
            _hud.Rect(SlotX(i), SlotY(i), slotSize, slotSize, (selected ? new Vector4(0.30f, 0.10f, 0.28f, 0.8f) : new Vector4(0.08f, 0.05f, 0.14f, 0.55f)));
            _hud.Frame(SlotX(i), SlotY(i), slotSize, slotSize, selected ? 2 * s : Math.Max(1, s / 2), (selected ? pink : new Vector4(1f, 1f, 1f, 0.25f)));
        }
        _hud.End();
        _icons.Begin(width, height);
        for (int i = 0; i < Inventory.SlotCount; i++)
            if (_inventory[i] is { } stack)
            {
                float turn = (float)_time * 1.2f + i * 0.7f;
                _icons.Draw(stack.Resource, stack.Count, SlotX(i) + slotSize / 2f, SlotY(i) + slotSize / 2f - s, slotSize * 0.55f, turn);
            }
        _icons.End();
        _hud.Begin(width, height);
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            if (_inventory[i] is not { } stack) continue;
            // At most three characters, so counts never run into the next slot: 999, then 1K, 12K...
            string number = stack.Count < 1000 ? stack.Count.ToString() : $"{stack.Count / 1000}K";
            _hud.Text(number, SlotX(i) + slotSize - Hud.TextWidth(number, s) - s, SlotY(i) + slotSize - 8 * s, s, (white));
        }

        // How far the blow has got, while breaking something (nothing is named: the world speaks for itself).
        float centerX = width / 2f;
        if (_gathering is not null && _gathering is not MowKey && (_gatherTarget is not null || _aimedBlock is not null))
        {
            var blockMaterial = _aimedBlock is { } aimedBlock ? _blocks.At(aimedBlock.Block) ?? Resource.Wood : Resource.Wood;
            float seconds = _gatherTarget?.Yield.Seconds ?? BreakSeconds(blockMaterial);
            float done = Math.Clamp(_gatherProgress / seconds, 0f, 1f);
            float y = height / 2f + 12 * s, barWidth = 50 * s;
            _hud.Rect(centerX - barWidth / 2, y, barWidth, 2 * s, new Vector4(0f, 0f, 0f, 0.5f));
            _hud.Rect(centerX - barWidth / 2, y, barWidth * done, 2 * s, white);
        }

        // Messages, newest at the bottom, fading out.
        for (int i = 0; i < _toasts.Count; i++)
        {
            var (text, color, until) = _toasts[i];
            float fade = (float)Math.Clamp((until - _time) / 0.6, 0, 1);
            _hud.TextCentered(text, centerX, height / 2f - (14 + 9 * (_toasts.Count - 1 - i)) * s, s, color with { W = color.W * fade });
        }

        if (_panelOpen) DrawPanel(s, white, soft, width);

        _hud.End();
    }

    /// <summary>
    /// The menu, at the top in the middle of the screen: the game's state (the position first, the
    /// time of day on the right), and under it the entries of the page open.
    /// </summary>
    private void DrawPanel(int s, Vector4 white, Vector4 soft, int screenWidth)
    {
        var pink = new Vector4(1f, 0.45f, 0.85f, 1f);
        var on = new Vector4(0.55f, 1f, 0.8f, 1f);
        var off = new Vector4(1f, 0.55f, 0.6f, 1f);
        float line = 10 * s, row = 13 * s, pad = 8 * s;
        float width = 210 * s;
        // As tall as the longest page, so it keeps its size from page to page.
        float height = (1 + _info.Length) * line + 9 * s + (1 + MainEntries.Length) * row;
        float x = MathF.Round((screenWidth - width) / 2f), y = 8 * s + pad, right = x + width;
        _hud.Rect(x - pad, y - pad, width + 2 * pad, height + 2 * pad, new Vector4(0.05f, 0.03f, 0.1f, 0.7f));

        _hud.Text("Info", x, y, s, white);
        _hud.Text(_clock, right - Hud.TextWidth(_clock, s), y, s, white);
        for (int i = 0; i < _info.Length; i++)
            _hud.Text(_info[i], x, y + (i + 1) * line, s, soft);
        y += (1 + _info.Length) * line + 2 * s;
        _hud.Rect(x, y, width, Math.Max(1, s / 2), new Vector4(1f, 1f, 1f, 0.2f));
        y += 7 * s;

        // A chosen entry stands on a pink band.
        void Entry(string text, int index, float ey, string? state = null, bool enabled = false)
        {
            bool chosen = index == _menuIndex;
            if (chosen) _hud.Rect(x - 3 * s, ey - 3 * s, width + 6 * s, row - s, new Vector4(0.45f, 0.12f, 0.4f, 0.55f));
            _hud.Text(text, x, ey, s, chosen ? white : soft);
            if (state is not null) _hud.Text(state, right - Hud.TextWidth(state, s), ey, s, enabled ? on : off);
        }
        void Toggles(string title, string[] entries, Func<int, bool> state)
        {
            _hud.Text(title, x, y, s, pink);
            for (int i = 0; i < entries.Length; i++)
            {
                bool enabled = state(i);
                Entry(entries[i], i, y + (i + 1) * row, enabled ? "SI" : "NO", enabled);
            }
        }

        switch (_menuPage)
        {
            case MenuPage.Main:
                for (int i = 0; i < MainEntries.Length; i++) Entry(MainEntries[i], i, y + i * row);
                break;
            case MenuPage.Graphics:
                Toggles("Grafica", GraphicsEntries, GraphicsOn);
                break;
            case MenuPage.Settings:
                Toggles("Settings", SettingsEntries, _ => _save.Options.SaveWorld);
                break;
            case MenuPage.NewGame:
            {
                _hud.Text("Nuova partita", x, y, s, pink);
                // The seed, in a box (a blinking caret while it is being typed), and the Vai button.
                float ey = y + row, labelWidth = Hud.TextWidth("Seed", s) + 8 * s;
                _hud.Text("Seed", x, ey, s, soft);
                float boxX = x + labelWidth, boxW = width - labelWidth, boxH = 11 * s;
                bool typing = _menuIndex == 0;
                _hud.Rect(boxX, ey - 2 * s, boxW, boxH, new Vector4(0f, 0f, 0f, 0.45f));
                _hud.Frame(boxX, ey - 2 * s, boxW, boxH, Math.Max(1, s / 2), typing ? pink : new Vector4(1f, 1f, 1f, 0.3f));
                float textEnd = boxX + 3 * s + _hud.Text(_seedText, boxX + 3 * s, ey, s, white);
                if (typing && _time % 1.0 < 0.55) _hud.Rect(textEnd + s, ey, s, 7 * s, white);
                float goY = ey + row + 2 * s, goW = Hud.TextWidth("Vai", s) + 12 * s;
                bool go = _menuIndex == 1;
                _hud.Rect(boxX, goY - 2 * s, goW, boxH, go ? new Vector4(0.45f, 0.12f, 0.4f, 0.8f) : new Vector4(0f, 0f, 0f, 0.45f));
                _hud.Frame(boxX, goY - 2 * s, goW, boxH, Math.Max(1, s / 2), go ? pink : new Vector4(1f, 1f, 1f, 0.3f));
                _hud.Text("Vai", boxX + 6 * s, goY, s, go ? white : soft);
                break;
            }
        }
    }

    /// <summary>The nearest point lights (of the flowers born of light, the crystal and glowstone blocks), into the uniform arrays.</summary>
    private int CollectLights(Vector3 eye)
    {
        _lightCandidates.Clear();
        _treeField.FlowerLights(eye, _lightCandidates);
        _blocks.Lights(eye, 40f, _lightCandidates);
        _lightCandidates.Sort((a, b) => Vector3.DistanceSquared(a.Position, eye).CompareTo(Vector3.DistanceSquared(b.Position, eye)));
        int count = Math.Min(_lightCandidates.Count, _pointPos.Length);
        for (int i = 0; i < count; i++)
            (_pointPos[i], _pointColor[i], _pointRadius[i]) = (_lightCandidates[i].Position, _lightCandidates[i].Color, _lightCandidates[i].Radius);
        return count;
    }

    /// <summary>Binds a world shader and sets everything it needs for this frame.</summary>
    private void SetWorldUniforms(Shader shader, Matrix4x4 viewProjection, Vector3 eye, in Atmosphere atmosphere, float time)
    {
        const float fogEnd = TerrainRenderer.ViewDistance;
        shader.Use();
        SkyRenderer.SetUniforms(shader, atmosphere, time, (float)_dayCycle.Elapsed);
        shader.Set("uViewProj", viewProjection);
        shader.Set("uCameraPos", eye);
        // The ground map: the terrain's materials, and the snowy lands for every shader's snow.
        shader.Set("uGroundMap", GroundMap.Unit);
        shader.Set("uGroundMapOrigin", float.IsNaN(_groundMap.Origin.X) ? new Vector2(1e9f) : _groundMap.Origin);
        shader.Set("uGroundMapExtent", GroundMap.Extent);
        shader.Set("uAmbient", atmosphere.Ambient);
        shader.Set("uFlash", new Vector3(0.7f, 0.75f, 1f) * _weather.Lightning * 0.9f); // lightning lights the world (outdoors)
        _indoor.SetUniforms(shader);
        shader.Set("uUnderwater", eye.Y < TerrainField.WaterLevel ? 1f : 0f);
        shader.Set("uWaterLevel", TerrainField.WaterLevel);
        // The sea floor (for the terrain's light from the submerged rocks; the water and the lotus read it too).
        shader.Set("uSeaFloor", SeaFloorMap.Unit);
        shader.Set("uSeaFloorOrigin", float.IsNaN(_seaFloor.Origin.X) ? new Vector2(1e9f) : _seaFloor.Origin);
        shader.Set("uLightColor", atmosphere.LightColor * (1f - 0.45f * MathF.Max(_weather.Rain, 0.8f * _weather.Snow))); // rain and snow veil the sun
        shader.Set("uLightDir", atmosphere.LightDirection);
        shader.Set("uFogStart", fogEnd * 0.75f); // only the last stretch, to hide the world's edge
        shader.Set("uFogEnd", fogEnd);
        // The far veil: from 300 m the land melts toward the sky's colour, 85% at the end of the view
        // (far spires turn to pale silhouettes, and the world's edge softens).
        shader.Set("uVeil", 0.85f);
        shader.Set("uVeilStart", 300f);
        shader.Set("uMistDensity", float.Lerp(0.0012f, 0.0025f, atmosphere.Haze) * (1f + 2.5f * MathF.Max(_weather.Rain, _weather.Snow) + 6f * _weather.Blizzard + _weather.Storm)); // more at dawn, dusk, in rain and snow
        shader.Set("uShadowMap", 0);
        shader.Set("uShadowTexel", 1f / ShadowMap.Size);
        shader.Set("uShadowBias", ShadowMap.DepthBias);
        shader.Set("uLightViewProj", _shadowMap.LightViewProjection);
        shader.Set("uPointCount", _lightCount);
        shader.Set("uPointPos", _pointPos.AsSpan(0, _lightCount));
        shader.Set("uPointColor", _pointColor.AsSpan(0, _lightCount));
        shader.Set("uPointRadius", _pointRadius.AsSpan(0, _lightCount));
    }

    private void OnFramebufferResize(Vector2D<int> size)
    {
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        _crosshair.Resize(size.X, size.Y);
        _post.Resize(size.X, size.Y);
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        if (!_windowFocused || (_panelOpen && !_menuInputActive)) return;
        if (!IntroOver) return; // no keys during the opening (not even Esc)
        if (key == Key.Escape && !_panelOpen)
        {
            OpenMenu();
            return;
        }
        bool altEnter = key == Key.Enter && (keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight));
        if (_panelOpen && !altEnter && key is not (Key.F10 or Key.F11))
        {
            // While the menu is active the keys are its own; the world stays paused.
            MenuKey(key, keyboard.IsKeyPressed(Key.ShiftLeft) || keyboard.IsKeyPressed(Key.ShiftRight));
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
            case Key.F8: // temporary A/B comparison without opening the menu
                _groundHayEnabled = !_groundHayEnabled;
                break;
            case Key.F11:
            case Key.Enter when keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight):
                SetFullscreen(_window.WindowState != WindowState.Fullscreen);
                break;
            case Key.S when Ctrl:
                _shotWanted = true;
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
        if (_lastMouse is { } last && IntroOver && !_panelOpen)
        {
            var delta = position - last;
            _player.Look(delta.X * MouseSensitivity, -delta.Y * MouseSensitivity);
        }
        _lastMouse = position;
    }

    private void OnMouseDown(IMouse mouse, MouseButton button)
    {
        if (!_windowFocused || !IntroOver) return;
        if (_panelOpen)
        {
            _menuInputActive = true; // an explicit click reactivates navigation after leaving the app
            return; // keep the cursor free while the menu is open
        }
        if (!_mouseCaptured)
        {
            SetMouseCaptured(true);
            return;
        }

        if (button == MouseButton.Right && Held is { } seeds && seeds.IsSeeds())
        {
            Sow(click: true);
            _nextSowAt = _time + SowInterval;
            return;
        }
        if (button == MouseButton.Right)
        {
            // One block of the material in hand on the face aimed at.
            if (_plan is { Valid: true } plan) PlaceBlock(plan);
            else if (Held is not null && _plan is { Problem: { } problem }) Toast(problem, new Vector4(1f, 0.6f, 0.6f, 1f));
        }
    }

    // Debug (ALONE_SCROLL_LOG=1): every scroll event to the console (time, x, y), to see what a wheel or trackpad sends.
    private static readonly bool LogScroll = Environment.GetEnvironmentVariable("ALONE_SCROLL_LOG") == "1";

    private void OnScroll(IMouse mouse, ScrollWheel wheel)
    {
        if (LogScroll) Console.WriteLine($"SCROLL t={System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency:0.000} x={wheel.X:0.###} y={wheel.Y:0.###}");
        if (!_mouseCaptured || !IntroOver || _panelOpen || wheel.Y == 0) return;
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
        _panelOpen = true;
        _menuInputActive = true;
        _sprinting = false;
        SetMouseCaptured(false);
        _menuPage = MenuPage.Main;
        _menuIndex = 0;
    }

    private int MenuEntryCount => _menuPage switch
    {
        MenuPage.Main => MainEntries.Length,
        MenuPage.Graphics => GraphicsEntries.Length,
        MenuPage.Settings => SettingsEntries.Length,
        _ => 2, // the seed and Vai
    };

    /// <summary>A key while the menu is open: arrows and Tab choose, Enter acts, Esc goes back a page.</summary>
    private void MenuKey(Key key, bool shift)
    {
        int count = MenuEntryCount;
        switch (key)
        {
            case Key.Escape when _menuPage == MenuPage.Main:
                _panelOpen = false;
                SetMouseCaptured(true);
                break;
            case Key.Escape:
                // Back to the first page, on the entry that led here.
                _menuIndex = _menuPage switch { MenuPage.NewGame => NewGameEntry, MenuPage.Graphics => GraphicsEntry, _ => SettingsEntry };
                _menuPage = MenuPage.Main;
                break;
            case Key.Up:
            case Key.Tab when shift:
                _menuIndex = (_menuIndex + count - 1) % count;
                break;
            case Key.Down:
            case Key.Tab:
                _menuIndex = (_menuIndex + 1) % count;
                break;
            case Key.Backspace when _menuPage == MenuPage.NewGame && _menuIndex == 0 && _seedText.Length > 0:
                _seedText = _seedText[..^1];
                break;
            case Key.Enter:
            case Key.KeypadEnter:
                MenuEnter();
                break;
        }
    }

    private void MenuEnter()
    {
        switch (_menuPage)
        {
            case MenuPage.Main:
                switch (_menuIndex)
                {
                    case NewGameEntry:
                        // The seed starts as the standard one, ready to be changed.
                        _seedText = SaveData.DefaultSeed.ToString();
                        (_menuPage, _menuIndex) = (MenuPage.NewGame, 0);
                        break;
                    case LoadEntry:
                        break; // (not yet)
                    case GraphicsEntry:
                        (_menuPage, _menuIndex) = (MenuPage.Graphics, 0);
                        break;
                    case SettingsEntry:
                        (_menuPage, _menuIndex) = (MenuPage.Settings, 0);
                        break;
                    case QuitEntry:
                        _window.Close(); // the game is saved on closing
                        break;
                }
                break;
            case MenuPage.Graphics when _menuIndex == 0:
                _window.VSync = !_window.VSync;
                _save.Options.VSync = _window.VSync;
                SaveGame.Write(_save);
                break;
            case MenuPage.Graphics when _menuIndex == 1:
                SetFullscreen(_window.WindowState != WindowState.Fullscreen); // not saved: the game starts windowed (for now, debugging)
                break;
            case MenuPage.Graphics:
                _groundHayEnabled = !_groundHayEnabled; // temporary experiment, not saved
                break;
            case MenuPage.Settings:
                // Saving the world back on writes this world at once; off, the file forgets every world.
                _save.Options.SaveWorld = !_save.Options.SaveWorld;
                SaveState();
                break;
            case MenuPage.NewGame:
                // Enter on the seed or on Vai starts the game (an empty seed is the standard one).
                StartNewGame(int.TryParse(_seedText, out int seed) ? seed : SaveData.DefaultSeed);
                break;
        }
    }

    private bool GraphicsOn(int entry) => entry switch
    {
        0 => _window.VSync,
        1 => _window.WindowState == WindowState.Fullscreen,
        _ => _groundHayEnabled
    };

    /// <summary>The seed being typed (Nuova partita): digits, and a minus in front.</summary>
    private void OnKeyChar(IKeyboard keyboard, char c)
    {
        if (!_windowFocused || !_menuInputActive || !_panelOpen || _menuPage != MenuPage.NewGame || _menuIndex != 0) return;
        int digits = _seedText.Count(char.IsAsciiDigit);
        if (char.IsAsciiDigit(c) && digits < SeedDigits) _seedText += c;
        else if (c == '-' && _seedText.Length == 0) _seedText = "-";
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
        BuildWorld();
        (_gatherTarget, _gathering, _gatherProgress, _plan, _aimedBlock) = (null, null, 0f, null, null);
        _sown.Clear();
        Respawn();
        _panelOpen = false;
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
        _menuInputActive = false;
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
        string hint = _panelOpen
            ? (_menuInputActive ? "" : " | clicca per usare il menu")
            : (_mouseCaptured ? "" : " | clicca per giocare");
        _window.Title = $"Alone | {string.Join(" | ", _info)} | {_clock}{hint}";
        if (LogHud) Console.WriteLine($"{_window.Title} | fili d'erba {_grass.DrawnBlades} | polli {_chickens.All.Count} | alberi per livello " + string.Join(" ", _trees.Drawn.Select(d => $"{d.Instances}/{d.Vertices / 1000}k")));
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
        _objectRenderer?.Dispose();
        _grassShader?.Dispose();
        _treeShader?.Dispose();
        _grass?.Dispose();
        _trees?.Dispose();
        _input?.Dispose();
    }

    public void Dispose() => _window.Dispose();
}
