using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The world and its drawing, shared by the game and the map editor: everything built from a
/// seed and its map (terrain, footpath, trees, grass, stones, blocks, creatures and herds, water,
/// sky), the shaders and the passes of a frame (<see cref="Render"/>). It knows nothing of the
/// window, the input or the player: a host (the game, the editor) owns those, updates the parts it
/// needs and hands each frame its camera and what it adds to the scene (<see cref="Frame"/>).
/// </summary>
public sealed partial class WorldScene : IDisposable
{
    public const float NearPlane = 0.1f, FarPlane = 4000f;

    // Debug environment variables are listed in docs/engine/debugging.md.
    private static readonly string Skip = Environment.GetEnvironmentVariable("ALONE_SKIP") ?? "";
    /// <summary>Whether a pass is drawn (ALONE_SKIP=water,grass... leaves passes out, to measure them).</summary>
    public static bool On(string pass) => !Skip.Contains(pass);
    // The kraft rooster and his hens are out of the game since 12 October 2026 (the chicks took
    // their place; "we may put it back"): only ALONE_KRAFT=1 brings the flocks back.
    public static readonly bool KraftOn = Environment.GetEnvironmentVariable("ALONE_KRAFT") == "1";

    private readonly GL _gl;

    // The shaders and what draws for the whole life of the scene, whatever the seed.
    public Shader TerrainShader { get; }
    public Shader ObjectShader { get; }
    public Shader BlockShader { get; }
    public Shader CubeShader { get; }
    public Shader GrassShader { get; }
    public Shader TreeShader { get; }
    public Shader CreatureShader { get; }
    public Shader ChickenShader { get; }
    public Shader WaterShader { get; }
    public BlockAtlas BlockAtlas { get; }
    public GroundHayTexture GroundHay { get; }
    public SkyRenderer Sky { get; }
    public RippleSim RippleSim { get; }
    public ShadowMap ShadowMap { get; }
    public CloudNoise CloudNoise { get; }
    public MoteRenderer Motes { get; }
    public RainRenderer Rain { get; }
    public SnowRenderer Snow { get; }
    public PostProcess Post { get; }
    public GpuProfiler Profiler { get; }
    public WaterRenderer Water { get; }
    public IndoorMap Indoor { get; }
    public CreatureRenderer CreatureRenderer { get; }
    public ChickenRenderer ChickenRenderer { get; }
    public KenneyPetRenderer PigModel { get; }
    public KenneyPetRenderer RabbitModel { get; }
    public KenneyPetRenderer ChickModel { get; }
    public DayCycle DayCycle { get; } = new();
    public Weather Weather { get; } = new();

    // What is built from the seed and its map (Build), and what changes as it is lived in (BuildState).
    public int Seed { get; private set; }
    public MapEditor Map { get; private set; } = null!;
    public TerrainField TerrainField { get; private set; } = null!;
    public Trail Path { get; private set; } = null!; // (the footpath)
    public MapPaths MapPaths { get; private set; } = null!;
    public TrailMap TrailMap { get; private set; } = null!;
    public Stones StoneField { get; private set; } = null!;
    public StoneRenderer Stones { get; private set; } = null!;
    public TerrainRenderer Terrain { get; private set; } = null!;
    public GrassRenderer Grass { get; private set; } = null!;
    public TreeRenderer Trees { get; private set; } = null!;
    public SeaFloorMap SeaFloor { get; private set; } = null!;
    public GroundMap GroundMap { get; private set; } = null!;
    public BlockRenderer BlockRenderer { get; private set; } = null!;
    public CubeRenderer Cubes { get; private set; } = null!;
    public TreeField TreeField { get; private set; } = null!;
    public Blocks Blocks { get; private set; } = null!;
    public Debris Debris { get; private set; } = null!;
    public Fruits Fruits { get; private set; } = null!;
    public Ground Ground { get; private set; } = null!;
    public Creatures Creatures { get; private set; } = null!;
    public Chickens Chickens { get; private set; } = null!;
    public Pigs Pigs { get; private set; } = null!;
    public Pigs Rabbits { get; private set; } = null!;
    public Pigs Chicks { get; private set; } = null!;
    public Walkers Walkers { get; private set; } = null!;
    public AncientWorld Antiquities { get; private set; } = null!;
    public Structures Architecture { get; } = new();
    public StructureRenderer Ruins { get; private set; } = null!;
    private AncientWorld.Site[] _nearRuins = [];
    private Vector2 _ruinsAt = new(float.PositiveInfinity);
    /// <summary>The herds (pigs, rabbits, chicks), each with its model.</summary>
    public IEnumerable<(Pigs Herds, KenneyPetRenderer Model)> Herds => [(Pigs, PigModel), (Rabbits, RabbitModel), (Chicks, ChickModel)];

    public WorldScene(GL gl)
    {
        _gl = gl;
        TerrainShader = new Shader(gl, TerrainShaders.TerrainVertex, TerrainShaders.TerrainFragment);
        GroundHay = new GroundHayTexture(gl);
        ObjectShader = new Shader(gl, TerrainShaders.ObjectVertex, TerrainShaders.ObjectFragment);
        BlockShader = new Shader(gl, TerrainShaders.BlockVertex, TerrainShaders.BlockFragment);
        BlockAtlas = new BlockAtlas(gl);
        CubeShader = new Shader(gl, TerrainShaders.CubeVertex, TerrainShaders.ObjectFragment);
        GrassShader = new Shader(gl, TerrainShaders.GrassVertex, TerrainShaders.GrassFragment);
        TreeShader = new Shader(gl, TerrainShaders.TreeVertex, TerrainShaders.TreeFragment);
        Indoor = new IndoorMap(gl);
        Sky = new SkyRenderer(gl);
        RippleSim = new RippleSim(gl);
        ShadowMap = new ShadowMap(gl);
        CreatureRenderer = new CreatureRenderer(gl);
        CreatureShader = new Shader(gl, TerrainShaders.CreatureVertex, TerrainShaders.CreatureFragment);
        ChickenRenderer = new ChickenRenderer(gl);
        ChickenShader = new Shader(gl, TerrainShaders.ChickenVertex, TerrainShaders.ObjectFragment);
        string pets = System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "kenney", "cube-pets");
        PigModel = new KenneyPetRenderer(gl, pets, "animal-pig.glb");
        RabbitModel = new KenneyPetRenderer(gl, pets, "animal-bunny.glb");
        ChickModel = new KenneyPetRenderer(gl, pets, "animal-chick.glb");
        CloudNoise = new CloudNoise(gl);
        Motes = new MoteRenderer(gl);
        Rain = new RainRenderer(gl);
        Snow = new SnowRenderer(gl);
        Post = new PostProcess(gl);
        Profiler = new GpuProfiler(gl);
        WaterShader = new Shader(gl, TerrainShaders.WaterVertex, TerrainShaders.WaterFragment);
        Water = new WaterRenderer(gl);
    }

    private Vector2? _spawn; // (FindSpawn, found once a world)

    /// <summary>Where this world's games start unless its map says otherwise: <see cref="FindSpawn"/>, found once.</summary>
    public Vector2 Spawn => _spawn ??= FindSpawn(TerrainField);

    /// <summary>
    /// Builds everything that depends on the shape of the world of <paramref name="seed"/> with its
    /// <paramref name="map"/> (terrain, footpath, grass, trees, stones, blocks, creatures), dropping
    /// what was built before; then <see cref="BuildState"/>.
    /// </summary>
    public void Build(int seed, MapEditor map)
    {
        DisposeWorld();
        Seed = seed;
        Map = map;
        _spawn = null;
        TerrainField = new TerrainField(seed);
        Antiquities = new AncientWorld(TerrainField, Spawn, seed);
        Path = Antiquities.FirstTrail;
        TerrainField.Antiquities = Antiquities;
        TerrainField.SetEdits(map.Snapshot.Terrain);
        MapPaths = new MapPaths(Path, map.Snapshot.Paths, Antiquities);
        TrailMap = new TrailMap(_gl, Path, map.Snapshot.Paths, Antiquities);
        StoneField = new Stones(TerrainField, Path, seed, StoneRenderer.VariantCount) { Map = map.Snapshot, Paths = MapPaths, Excluded = Covered };
        Ruins = new StructureRenderer(_gl);
        _nearRuins = []; _ruinsAt = new(float.PositiveInfinity);
        Architecture.Clear();
        UpdateRuins(new Vector3(Spawn.X, 0f, Spawn.Y));
        Stones = new StoneRenderer(_gl, StoneField);
        Terrain = new TerrainRenderer(_gl, TerrainField);
        Grass = new GrassRenderer(_gl, TerrainField);
        Trees = new TreeRenderer(_gl);
        SeaFloor = new SeaFloorMap(_gl, TerrainField);
        GroundMap = new GroundMap(_gl, TerrainShaders.GroundMapFragment);
        BlockRenderer = new BlockRenderer(_gl);
        Cubes = new CubeRenderer(_gl);
        BuildState();
    }

    /// <summary>What the world is as it is lived in (trees, blocks, fruit, creatures, herds), as generated: the host restores its own changes after.</summary>
    public void BuildState()
    {
        TreeField?.Dispose();
        TreeField = new TreeField(TerrainField, Seed);
        TreeField.SetMap(Map.Snapshot);
        Blocks = new Blocks(TerrainField);
        Debris = new Debris();
        Fruits = new Fruits();
        Ground = new Ground(TerrainField, Blocks, Architecture);
        Creatures = new Creatures(TerrainField);
        Chickens = new Chickens(TerrainField, Ground);
        Pigs = new Pigs(TerrainField, Ground, Seed) { TrunkIn = TreeField.TrunkIn };
        Rabbits = new Pigs(TerrainField, Ground, Seed, World.Pigs.Rabbit) { TrunkIn = TreeField.TrunkIn };
        Chicks = new Pigs(TerrainField, Ground, Seed, World.Pigs.Chick) { TrunkIn = TreeField.TrunkIn };
        ApplyAnimalGroups();
        Walkers = new Walkers(Ground, Blocks);

        // Not a blade of grass on the path (the user's choice); from its edge the meadow starts as
        // short blades and rises to its full height a few metres out.
        Grass.GrowthState = (x, z) => MapPaths.Bare(x, z) > 0.02f || Covered(x, z) ? (0f, 0f) : Blocks.GrassGrowthState(x, z);
        Grass.HeightScale = (x, z) => MapPaths.Verge(x, z);
        Grass.Planted = Blocks.Planted;
        TreeField.Covered = (x, z) => Blocks.GrassGrowth(x, z) < 1f || MapPaths.Bare(x, z) > 0.05f || Covered(x, z);
        TreeField.Cleared = (x, z) => MapPaths.ClearTree(x, z);
        Creatures.Indoors = Blocks.Indoors;
        Creatures.NearBlock = Blocks.Near;
        Creatures.GrassFor = (x, z) => Blocks.Planted(x, z) ? Blocks.GrassGrowth(x, z) >= Interaction.ButterflyGrass
            : Interaction.GrassAt(TerrainField, Blocks, new Vector3(x, TerrainField.Height(x, z), z));
        Chickens.GrassFor = Creatures.GrassFor;
        Chickens.TrunkIn = TreeField.TrunkIn;
        Blocks.GroundChanged += TreeField.Refresh;
        Blocks.GrassChanged += Grass.Invalidate;
        _ripplersAt = double.NegativeInfinity;
    }

    private bool Covered(float x, float z) => Antiquities.Covers(x, z);

    private void UpdateRuins(Vector3 eye)
    {
        var at = new Vector2(eye.X, eye.Z);
        if (Vector2.DistanceSquared(at, _ruinsAt) < 64f * 64f) return;
        _ruinsAt = at;
        var sites = Antiquities.Near(at, 550f).ToArray();
        if (_nearRuins.SequenceEqual(sites)) return;
        _nearRuins = sites;
        var pieces = sites.SelectMany(s => s.Pieces).ToArray();
        Ruins.Build(pieces);
        Architecture.Clear(); Architecture.Add(pieces);
    }

    /// <summary>The map's animal groups, given to the herds of their kind.</summary>
    public void ApplyAnimalGroups()
    {
        var groups = Map.Snapshot.AnimalGroups.ToArray();
        Pigs.SetAuthored(groups.Where(g => g.Variant == 0));
        Chicks.SetAuthored(groups.Where(g => g.Variant == 1));
        Rabbits.SetAuthored(groups.Where(g => g.Variant == 2));
    }

    /// <summary>
    /// After the map changed (an edit, undo or redo): the terrain, the paths, the trees, the stones
    /// and the herds take it, and what was drawn of the changed areas is rebuilt. Returns the area
    /// whose ground changed (empty if none).
    /// </summary>
    public MapArea ApplyMap()
    {
        var previous = StoneField.Map;
        var terrainArea = previous?.Terrain.Difference(Map.Snapshot.Terrain) ?? MapArea.Empty;
        var pathArea = previous?.Paths.Difference(Map.Snapshot.Paths) ?? MapArea.Empty;
        TerrainField.SetEdits(Map.Snapshot.Terrain);
        MapPaths = new MapPaths(Path, Map.Snapshot.Paths, Antiquities);
        TreeField.SetMap(Map.Snapshot);
        StoneField.Map = Map.Snapshot;
        StoneField.Paths = MapPaths;
        Stones.MapChanged(previous, Map.Snapshot);
        if (!terrainArea.IsEmpty)
        {
            Terrain.Invalidate(terrainArea);
            SeaFloor.Invalidate();
        }
        var surfaceArea = terrainArea.Union(pathArea);
        if (!surfaceArea.IsEmpty)
        {
            Grass.Invalidate(surfaceArea);
            TreeField.Invalidate(surfaceArea);
            Stones.Invalidate(surfaceArea);
        }
        if (!pathArea.IsEmpty) TrailMap.SetPaths(MapPaths, pathArea.Expand(2f));
        ApplyAnimalGroups();
        return terrainArea;
    }

    /// <summary>Whether the land, the grass and the trees around have been built.</summary>
    public bool Ready => Terrain.Ready && Grass.Ready && TreeField.Ready;

    /// <summary>
    /// A place to start: the dry, gentle ground nearest the origin in the heart of a prairie (or
    /// failing that, any dry gentle ground).
    /// </summary>
    public static Vector2 FindSpawn(TerrainField terrain)
    {
        Vector2? fallback = null;
        for (float r = 0; r < 4000f; r += 24f)
        {
            int steps = Math.Max(1, (int)(r * MathF.Tau / 24f));
            for (int k = 0; k < steps; k++)
            {
                float a = k * MathF.Tau / steps;
                float x = MathF.Cos(a) * r, z = MathF.Sin(a) * r;
                if (terrain.Height(x, z) < TerrainField.WaterLevel + 2f || terrain.Normal(x, z).Y < 0.9f) continue;
                if (GroundMaterials.Biomes(x, z).Prairie > 0.8f) return new Vector2(x, z);
                fallback ??= new Vector2(x, z);
            }
            if (fallback is { } dry && r > 1500f) return dry;
        }
        return fallback ?? Vector2.Zero;
    }

    /// <summary>
    /// The weather moves on where <paramref name="at"/> is (its biome: rarely rain in the desert,
    /// snow in the snowy lands), and the sky takes it.
    /// </summary>
    public void UpdateWeather(float dt, Vector3 at)
    {
        Weather.Update(dt, GroundMaterials.Snow(at.X, at.Z), GroundMaterials.Desert(at.X, at.Z));
        SkyRenderer.Rain = Weather.Rain;
        SkyRenderer.Snow = Weather.Snow;
        SkyRenderer.SnowCover = Weather.SnowCover;
        SkyRenderer.Storm = Weather.Storm;
        SkyRenderer.Blizzard = Weather.Blizzard;
        SkyRenderer.Lightning = Weather.Lightning;
        SkyRenderer.LightningBolt = new Vector2(Weather.LightningAzimuth, Weather.LightningSeed);
    }

    /// <summary>The renderers that stream the world around <paramref name="eye"/> (terrain, trees, grass, stones) take in what is built and ask for what is missing.</summary>
    public void UpdateRenderers(Vector3 eye)
    {
        UpdateRuins(eye);
        Terrain.Update(eye);
        Trees.Update(TreeField, eye);
        Grass.Update(eye);
        Stones.Update(eye);
    }

    /// <summary>The creatures (butterflies, birds, fish), the kraft chickens if on and the herds, round <paramref name="focus"/> (whom they shy from).</summary>
    public void UpdateCreatures(Vector3 focus, float dt)
    {
        Creatures.Update(focus, DayCycle.Sample(), dt);
        CreatureRenderer.Update(Creatures);
        if (KraftOn) Chickens.Update(focus, dt);
        ChickenRenderer.Update(Chickens.All);
        Pigs.Update(focus, dt);
        Rabbits.Update(focus, dt);
        Chicks.Update(focus, dt);
    }

    /// <summary>Drops what was built from the seed (GL buffers and workers), before building another world or closing.</summary>
    private void DisposeWorld()
    {
        Terrain?.Dispose();
        Grass?.Dispose();
        Trees?.Dispose();
        SeaFloor?.Dispose();
        GroundMap?.Dispose();
        BlockRenderer?.Dispose();
        Cubes?.Dispose();
        TrailMap?.Dispose();
        Stones?.Dispose();
        Ruins?.Dispose();
    }

    // GL resources: the host disposes the scene while the context is still current.
    public void Dispose()
    {
        TreeField?.Dispose();
        DisposeWorld();
        Indoor.Dispose();
        CubeShader.Dispose();
        CloudNoise.Dispose();
        Motes.Dispose();
        Rain.Dispose();
        Snow.Dispose();
        Post.Dispose();
        WaterShader.Dispose();
        CreatureShader.Dispose();
        ChickenShader.Dispose();
        ChickenRenderer.Dispose();
        PigModel.Dispose();
        RabbitModel.Dispose();
        ChickModel.Dispose();
        CreatureRenderer.Dispose();
        Water.Dispose();
        Sky.Dispose();
        RippleSim.Dispose();
        ShadowMap.Dispose();
        TerrainShader.Dispose();
        GroundHay.Dispose();
        ObjectShader.Dispose();
        BlockShader.Dispose();
        BlockAtlas.Dispose();
        GrassShader.Dispose();
        TreeShader.Dispose();
    }
}
