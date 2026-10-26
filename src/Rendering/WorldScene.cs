using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The world and its drawing: everything built from a
/// seed (terrain, footpath, trees, grass, stones, blocks, creatures and herds, water,
/// sky), the shaders and the passes of a frame (<see cref="Render"/>). It knows nothing of the
/// window, the input or the player: the host (the game) owns those, updates the parts it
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
    // their place; "we may put it back"): true brings the flocks back.
    public static readonly bool KraftOn = false;
    // The chicks are out of the world for now (24 October 2026, "elimina momentaneamente le galline dal
    // mondo, lascia il codice"): true brings their broods back.
    public static readonly bool ChicksOn = false;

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
    public Shader FootprintShader { get; }
    public BlockAtlas BlockAtlas { get; }
    public GroundHayTexture GroundHay { get; }
    public SkyRenderer Sky { get; }
    public RippleSim RippleSim { get; }
    public ShadowMap ShadowMap { get; }
    public CloudNoise CloudNoise { get; }
    public MoteRenderer Motes { get; }
    public FootprintRenderer FootprintRenderer { get; }
    /// <summary>The prints left in the snow (the player's by the host, the herds' here).</summary>
    public Footprints Footprints { get; } = new();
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

    // What is built from the seed (Build), and what changes as it is lived in (BuildState).
    public int Seed { get; private set; }
    public TerrainField TerrainField { get; private set; } = null!;
    public Trail Path { get; private set; } = null!; // (the footpath)
    public Footpaths Footpaths { get; private set; } = null!;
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
    public Dropped Dropped { get; private set; } = null!;
    public Ground Ground { get; private set; } = null!;
    public Creatures Creatures { get; private set; } = null!;
    public Chickens Chickens { get; private set; } = null!;
    public Pigs Pigs { get; private set; } = null!;
    public Pigs Rabbits { get; private set; } = null!;
    public Pigs Chicks { get; private set; } = null!;
    public Walkers Walkers { get; private set; } = null!;
    public AncientWorld Antiquities { get; private set; } = null!;
    public Structures Architecture { get; } = new();
    /// <summary>The ruined tower near the start (none if no place near it will do), its mesh and its door's.</summary>
    public Tower? Tower { get; private set; }
    private StructureRenderer? _towerMesh, _doorMesh, _towerFar, _doorFar;
    // The tower near (rounded and bent) or far (plain blocks bent by the same field), by the camera's
    // distance from it: near under TowerNear metres, far past TowerFar (between, as it was).
    private bool _towerClose = true;
    private const float TowerNear = 38f, TowerFar = 42f;
    /// <summary>The herds (pigs, rabbits, chicks when ChicksOn), each with its model.</summary>
    public IEnumerable<(Pigs Herds, KenneyPetRenderer Model)> Herds => ChicksOn
        ? [(Pigs, PigModel), (Rabbits, RabbitModel), (Chicks, ChickModel)] : [(Pigs, PigModel), (Rabbits, RabbitModel)];
    /// <summary>The herds an arrow sticks in (pigs and rabbits: "fai ciò che è stato fatto per il maialino anche per i conigli", 24 October 2026).</summary>
    public IReadOnlyList<Pigs> Shootable { get; private set; } = [];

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
        if (Environment.GetEnvironmentVariable("ALONE_SKY") == "clear") Weather.StartInBreak(); // (a test view: the snowy lands between two spells of snow, under the sun)
        FootprintShader = new Shader(gl, TerrainShaders.FootprintVertex, TerrainShaders.FootprintFragment);
        FootprintRenderer = new FootprintRenderer(gl);
        Rain = new RainRenderer(gl);
        Snow = new SnowRenderer(gl);
        Post = new PostProcess(gl);
        Profiler = new GpuProfiler(gl);
        WaterShader = new Shader(gl, TerrainShaders.WaterVertex, TerrainShaders.WaterFragment);
        Water = new WaterRenderer(gl);
    }

    private Vector2? _spawn; // (FindSpawn, found once a world)

    /// <summary>Where the games of this world start: <see cref="FindSpawn"/>, found once.</summary>
    public Vector2 Spawn => _spawn ??= FindSpawn(TerrainField);

    /// <summary>
    /// Builds everything that depends on the shape of the world of <paramref name="seed"/> with its
    /// (terrain, footpath, grass, trees, stones, blocks, creatures), dropping
    /// what was built before; then <see cref="BuildState"/>.
    /// </summary>
    public void Build(int seed)
    {
        DisposeWorld();
        Seed = seed;
        _spawn = null;
        TerrainField = new TerrainField(seed);
        Antiquities = new AncientWorld(TerrainField, Spawn, seed);
        Path = Antiquities.FirstTrail;
        TerrainField.Antiquities = Antiquities;
        Footpaths = new Footpaths(Path, Antiquities);
        TrailMap = new TrailMap(_gl, Path, Antiquities);
        // The tower, on ground levelled for it (before anything is built on the terrain's shape).
        Tower = World.Tower.Place(TerrainField, Spawn, (x, z) => Footpaths.Bare(x, z) > 0f || Antiquities.Covers(x, z), seed);
        TerrainField.SetSites(Tower is { } tower ? [tower.Site] : []);
        if (Tower is not null) Console.WriteLine($"Torre a {Tower.Middle.X:0.0}, {Tower.Middle.Z:0.0} (quota {Tower.Middle.Y:0.0}), porta girata di {Tower.Quarter} quarti");
        StoneField = new Stones(TerrainField, Path, seed, StoneRenderer.VariantCount) { Paths = Footpaths, Excluded = Covered };
        Architecture.Clear();
        Stones = new StoneRenderer(_gl, StoneField);
        Terrain = new TerrainRenderer(_gl, TerrainField);
        Grass = new GrassRenderer(_gl, TerrainField);
        Trees = new TreeRenderer(_gl);
        SeaFloor = new SeaFloorMap(_gl, TerrainField);
        GroundMap = new GroundMap(_gl, TerrainShaders.GroundMapFragment);
        BlockRenderer = new BlockRenderer(_gl);
        Cubes = new CubeRenderer(_gl);
        if (Tower is not null)
        {
            // (The walls' feet in the levelled ground are left out.)
            float ground = Tower.Middle.Y - 0.25f;
            _towerMesh = new StructureRenderer(_gl);
            _towerMesh.Build(Tower.Pieces, StructureRenderer.Finish.Weathered, ground);
            _doorMesh = new StructureRenderer(_gl, pictures: false);
            _doorMesh.Build(Tower.DoorPieces, StructureRenderer.Finish.Weathered, ground);
            _towerFar = new StructureRenderer(_gl, pictures: false);
            _towerFar.Build(Tower.Pieces, StructureRenderer.Finish.WeatheredFar, ground);
            _doorFar = new StructureRenderer(_gl, pictures: false);
            _doorFar.Build(Tower.DoorPieces, StructureRenderer.Finish.WeatheredFar, ground);
            Console.WriteLine($"Torre: {_towerMesh.Triangles} triangoli, porta {_doorMesh.Triangles}; da lontano {_towerFar.Triangles} e {_doorFar.Triangles}");
        }
        BuildState();
    }

    /// <summary>What the world is as it is lived in (trees, blocks, fruit, creatures, herds), as generated: the host restores its own changes after.</summary>
    public void BuildState()
    {
        TreeField?.Dispose();
        TreeField = new TreeField(TerrainField, Seed);
        Blocks = new Blocks(TerrainField);
        Debris = new Debris();
        Fruits = new Fruits();
        Dropped = new Dropped();
        Tower?.Reset();
        if (Environment.GetEnvironmentVariable("ALONE_DOOR") == "open") Tower?.OpenAtOnce();
        if (Tower is not null)
        {
            _doorMesh?.Place(Tower.DoorTurn);
            _doorFar?.Place(Tower.DoorTurn);
        }
        BuildArchitecture();
        Ground = new Ground(TerrainField, Blocks, Architecture);
        Creatures = new Creatures(TerrainField);
        Chickens = new Chickens(TerrainField, Ground);
        Pigs = new Pigs(TerrainField, Ground, Seed) { TrunkIn = TreeField.TrunkIn };
        Rabbits = new Pigs(TerrainField, Ground, Seed, World.Pigs.Rabbit) { TrunkIn = TreeField.TrunkIn };
        Chicks = new Pigs(TerrainField, Ground, Seed, World.Pigs.Chick) { TrunkIn = TreeField.TrunkIn };
        Shootable = [Pigs, Rabbits];
        Walkers = new Walkers(Ground, Blocks);
        // Prints are kept where snow may lie: the snowy lands, fallen snow, the peaks (from a little
        // under the shader's SnowLine, whose edge is ragged); the drawing shows them where it is seen.
        Footprints.Clear();
        Footprints.SnowyAt = p => GroundMaterials.Snow(p.X, p.Z) > 0.25f || Weather.SnowCover > 0.05f || p.Y > PeaksSnowFrom;
        Footprints.NormalAt = (x, z) => TerrainField.Normal(x, z, 0.5f);

        // Not a blade of grass on the path (the user's choice); from its edge the meadow starts as
        // short blades and rises to its full height a few metres out.
        Grass.GrowthState = (x, z) => Footpaths.Bare(x, z) > 0.02f || Covered(x, z) ? (0f, 0f) : Blocks.GrassGrowthState(x, z);
        Grass.HeightScale = (x, z) => Footpaths.Verge(x, z);
        Grass.Planted = Blocks.Planted;
        TreeField.Covered = (x, z) => Blocks.GrassGrowth(x, z) < 1f || Footpaths.Bare(x, z) > 0.05f || Covered(x, z);
        TreeField.Cleared = (x, z) => Footpaths.ClearTree(x, z) || Tower?.Crowds(x, z) == true;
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

    private bool Covered(float x, float z) => Antiquities.Covers(x, z) || Tower?.Covers(x, z) == true;

    // What one walks into and stands on: the tower, its door while shut.
    private void BuildArchitecture()
    {
        Architecture.Clear();
        if (Tower is null) return;
        Architecture.Add(Tower.Pieces);
        if (Tower.DoorShut) Architecture.Add([Tower.DoorBlock]);
    }

    /// <summary>The tower's door swings (the right button sets it going: <see cref="World.Tower.Toggle"/>).</summary>
    public void UpdateTower(float dt)
    {
        if (Tower is null || !Tower.Update(dt, out bool shutChanged)) return;
        _doorMesh?.Place(Tower.DoorTurn);
        _doorFar?.Place(Tower.DoorTurn);
        if (shutChanged) BuildArchitecture();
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
        Terrain.Update(eye);
        Trees.Update(TreeField, eye);
        Grass.Update(eye);
        Stones.Update(eye);
    }

    /// <summary>The creatures (butterflies, birds, fish), the kraft chickens if on and the herds, round <paramref name="focus"/> (whom they shy from).</summary>
    public void UpdateCreatures(Vector3 focus, float dt)
    {
        Creatures.Wet = Weather.Rain > 0.05f || Weather.Snow > 0.05f;
        Creatures.Update(focus, DayCycle.Sample(), dt);
        CreatureRenderer.Update(Creatures);
        if (KraftOn) Chickens.Update(focus, dt);
        ChickenRenderer.Update(Chickens.All);
        Pigs.Update(focus, dt);
        Rabbits.Update(focus, dt);
        if (ChicksOn) Chicks.Update(focus, dt);
        // The herds' prints, round, sized and spaced by each one's size.
        foreach (var p in Pigs.All)
            Footprints.Walk(p.Id, p.Position, p.Heading, 0.5f * p.Scale, 0.17f * p.Scale, World.Footprints.Kind.Hoof, 0.3f * p.Scale, 0.3f * p.Scale, p.Hop < 0.02f);
        foreach (var p in Rabbits.All)
            Footprints.Walk(p.Id, p.Position, p.Heading, 0.7f * p.Scale, 0.2f * p.Scale, World.Footprints.Kind.Paw, 0.4f * p.Scale, 0.4f * p.Scale, p.Hop < 0.02f);
        Footprints.Update(dt);
    }

    // (The shader's SnowLine, 150 m, less its ragged edge and a margin.)
    private const float PeaksSnowFrom = 120f;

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
        _towerMesh?.Dispose();
        _doorMesh?.Dispose();
        _towerFar?.Dispose();
        _doorFar?.Dispose();
        (_towerMesh, _doorMesh, _towerFar, _doorFar) = (null, null, null, null);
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
        FootprintShader.Dispose();
        FootprintRenderer.Dispose();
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
