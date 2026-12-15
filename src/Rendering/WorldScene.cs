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
    // A test view (ALONE_TOWERS=1: the four models of the tower side by side; =2: four towers varied from seeds),
    // GalleryAhead metres from the start toward +x, GallerySpacing apart along z, the doors toward the start.
    public static readonly string? TowerGallery = Environment.GetEnvironmentVariable("ALONE_TOWERS") is "1" or "2" ? Environment.GetEnvironmentVariable("ALONE_TOWERS") : null;
    private const float GalleryAhead = 34f, GallerySpacing = 21f;

    private readonly GL _gl;

    // The shaders and what draws for the whole life of the scene, whatever the seed.
    public Shader TerrainShader { get; private set; } = null!;
    public Shader ObjectShader { get; private set; } = null!;
    public Shader BlockShader { get; private set; } = null!;
    public Shader CubeShader { get; private set; } = null!;
    public Shader GrassShader { get; private set; } = null!;
    public Shader TreeShader { get; private set; } = null!;
    public Shader CreatureShader { get; private set; } = null!;
    public Shader WaterShader { get; private set; } = null!;
    public Shader FootprintShader { get; private set; } = null!;
    public BlockAtlas BlockAtlas { get; private set; } = null!;
    public GroundHayTexture GroundHay { get; private set; } = null!;
    public SkyRenderer Sky { get; private set; } = null!;
    public RippleSim RippleSim { get; private set; } = null!;
    public ShadowMap ShadowMap { get; private set; } = null!;
    public CloudNoise CloudNoise { get; private set; } = null!;
    public MoteRenderer Motes { get; private set; } = null!;
    public FootprintRenderer FootprintRenderer { get; private set; } = null!;
    /// <summary>The prints left in the snow (the player's by the host, the herds' here).</summary>
    public Footprints Footprints { get; } = new();
    public RainRenderer Rain { get; private set; } = null!;
    public SmokeRenderer Smoke { get; private set; } = null!;
    public SnowRenderer Snow { get; private set; } = null!;
    public PostProcess Post { get; }
    public GpuProfiler Profiler { get; private set; } = null!;
    public WaterRenderer Water { get; private set; } = null!;
    public IndoorMap Indoor { get; private set; } = null!;
    public CreatureRenderer CreatureRenderer { get; private set; } = null!;
    public KenneyPetRenderer PigModel { get; private set; } = null!;
    public KenneyPetRenderer RabbitModel { get; private set; } = null!;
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
    public Pigs Pigs { get; private set; } = null!;
    public Pigs Rabbits { get; private set; } = null!;
    public AncientWorld Antiquities { get; private set; } = null!;
    public Structures Architecture { get; } = new();
    /// <summary>What the camera stops at: the architecture without its props (furniture, shelves, handrails) and without doors swung open; and the ground it rises over (28 October 2026: near the furniture, turning, the camera jumped over the head).</summary>
    public Structures CameraWalls { get; } = new();
    /// <summary>The furniture a blow breaks.</summary>
    public Smashing Smashing { get; private set; } = null!;
    public Ground CameraGround { get; private set; } = null!;
    /// <summary>"La Torre", the ruined tower near the start (none if no place near it will do).</summary>
    public Tower? Tower { get; private set; }
    /// <summary>The towers of the world (none in the gallery test view): known from the seed wherever asked, drawn when near (<see cref="StreamTowers"/>).</summary>
    public TowerField? Towers { get; private set; }
    /// <summary>The houses of the hamlet under the first tower (1 November 2026), along its cobbled lane (<see cref="Footpaths.Walk"/>).</summary>
    public IReadOnlyList<Dwelling> Homes { get; private set; } = [];
    // (A test view, ALONE_HOME=1: the first house of one storey, without its veranda.)
    private static readonly DwellingPlan FirstHome = Environment.GetEnvironmentVariable("ALONE_HOME") == "1" ? DwellingPlan.Trial with { Floors = 1, Veranda = false } : DwellingPlan.Trial;
    /// <summary>All the buildings, the tower first.</summary>
    public IReadOnlyList<Building> Buildings { get; private set; } = [];
    // Each building drawn near (rounded and bent) or far (plain blocks bent by the same field), by the
    // camera's distance from it: near under BuildingNear metres, far past BuildingFar (between, as it was).
    // (Each door its own meshes, near and far, turned on its hinges.)
    // (A tower of the world has its near mesh only while the camera is about it, made on a worker thread: Near null till then.)
    private sealed class Drawn(Building building, StructureRenderer? near, StructureRenderer far, StructureRenderer[] doors, StructureRenderer[] doorsFar)
    {
        public readonly Building Building = building;
        public StructureRenderer? Near = near;
        public readonly StructureRenderer Far = far;
        public readonly StructureRenderer[] Doors = doors, DoorsFar = doorsFar;
        public bool Close = true;
        public PropRenderer? Furniture; // (its furniture, KayKit's: with the near mesh)
        public Task<float[]>? NearJob; // (La Torre's and the hamlet's near mesh being cut, taken in once made: TakeNearMeshes)
        public void PlaceDoor()
        {
            for (int i = 0; i < Doors.Length; i++) { Doors[i].Place(Building.Doors[i].Turn); DoorsFar[i].Place(Building.Doors[i].Turn); }
        }
        public void Dispose() { Near?.Dispose(); Furniture?.Dispose(); Far.Dispose(); foreach (var d in Doors.Concat(DoorsFar)) d.Dispose(); }
    }
    private readonly List<Drawn> _drawn = [];
    private StructureRenderer? _pictures; // (holds the buildings' stone pictures)
    private const float BuildingNear = 38f, BuildingFar = 42f;
    // A building's outworks (the hamlet's walls round La Torre, Building.OutworkRange) drawn apart, in squares of PartCell metres, each near or
    // far by the camera's distance from its own middle (3 November 2026: with the walls grown round seven houses the tower's near mesh was 1.3
    // million points, all of it drawn whenever the tower was near, the walls across the hamlet with it).
    private sealed class Part(Vector3 at, Task<float[]> nearJob, StructureRenderer far)
    {
        public readonly Vector3 At = at;
        public StructureRenderer? Near; // (far until its near mesh is made: NearJob, TakeNearMeshes)
        public Task<float[]>? NearJob = nearJob;
        public readonly StructureRenderer Far = far;
        public bool Close = true;
        public void Dispose() { Near?.Dispose(); Far.Dispose(); }
    }
    private readonly List<Part> _parts = [];
    private const float PartCell = 12f, PartNear = 30f, PartFar = 34f;
    /// <summary>The herds (pigs, rabbits), each with its model.</summary>
    public IEnumerable<(Pigs Herds, KenneyPetRenderer Model)> Herds => [(Pigs, PigModel), (Rabbits, RabbitModel)];
    /// <summary>The herds an arrow sticks in (pigs and rabbits: "fai ciò che è stato fatto per il maialino anche per i conigli", 24 October 2026).</summary>
    public IReadOnlyList<Pigs> Shootable { get; private set; } = [];

    /// <summary>The scene round the host's post-processing (made first, for the opening's title); <see cref="Open"/> makes the rest.</summary>
    public WorldScene(GL gl, PostProcess post)
    {
        _gl = gl;
        Post = post;
    }

    /// <summary>
    /// Makes the shaders and what draws for the whole life of the scene, a piece at a time: the host steps through it a few
    /// pieces a frame while the opening's title is shown (15 December 2026: in one go the window stayed black for seconds).
    /// Yields how far it has gone, 0 to 1.
    /// </summary>
    public IEnumerable<float> Open()
    {
        var gl = _gl;
        var hay = GroundHayTexture.Painting.Value; // (painted on the thread pool while the first shaders compile)
        var pieces = new Action[]
        {
            () => TerrainShader = new Shader(gl, TerrainShaders.TerrainVertex, TerrainShaders.TerrainFragment),
            () => ObjectShader = new Shader(gl, TerrainShaders.ObjectVertex, TerrainShaders.ObjectFragment),
            () => BlockShader = new Shader(gl, TerrainShaders.BlockVertex, TerrainShaders.BlockFragment),
            () => BlockAtlas = new BlockAtlas(gl),
            () => CubeShader = new Shader(gl, TerrainShaders.CubeVertex, TerrainShaders.ObjectFragment),
            () => GrassShader = new Shader(gl, TerrainShaders.GrassVertex, TerrainShaders.GrassFragment),
            () => TreeShader = new Shader(gl, TerrainShaders.TreeVertex, TerrainShaders.TreeFragment),
            () => Indoor = new IndoorMap(gl),
            () => Sky = new SkyRenderer(gl),
            () => RippleSim = new RippleSim(gl),
            () => ShadowMap = new ShadowMap(gl),
            () => CreatureRenderer = new CreatureRenderer(gl),
            () => CreatureShader = new Shader(gl, TerrainShaders.CreatureVertex, TerrainShaders.CreatureFragment),
            () =>
            {
                string pets = System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "kenney", "cube-pets");
                PigModel = new KenneyPetRenderer(gl, pets, "animal-pig.glb");
                RabbitModel = new KenneyPetRenderer(gl, pets, "animal-bunny.glb");
            },
            () => CloudNoise = new CloudNoise(gl),
            () => Motes = new MoteRenderer(gl),
            () =>
            {
                if (Environment.GetEnvironmentVariable("ALONE_SKY") == "clear") Weather.StartInBreak(); // (a test view: the snowy lands between two spells of snow, under the sun)
                if (Environment.GetEnvironmentVariable("ALONE_SKY") == "rain") Weather.Toggle(); // (test views: rain or snow falling from the start, as F6 and F7)
                if (Environment.GetEnvironmentVariable("ALONE_SKY") == "snow") Weather.ToggleSnow();
                FootprintShader = new Shader(gl, TerrainShaders.FootprintVertex, TerrainShaders.FootprintFragment);
                FootprintRenderer = new FootprintRenderer(gl);
            },
            () => { Rain = new RainRenderer(gl); Smoke = new SmokeRenderer(gl); Snow = new SnowRenderer(gl); },
            () => { Profiler = new GpuProfiler(gl); RenderTrace.Start(gl); },
            () => WaterShader = new Shader(gl, TerrainShaders.WaterVertex, TerrainShaders.WaterFragment),
            () => Water = new WaterRenderer(gl),
        };
        for (int i = 0; i < pieces.Length; i++)
        {
            pieces[i]();
            yield return (i + 1f) / (pieces.Length + 1);
        }
        while (!hay.IsCompleted) yield return pieces.Length / (pieces.Length + 1f);
        GroundHay = new GroundHayTexture(gl);
        yield return 1f;
    }

    private Vector2? _spawn; // (FindSpawn, found once a world)

    /// <summary>Where the games of this world start: <see cref="FindSpawn"/>, found once.</summary>
    public Vector2 Spawn => _spawn ??= FindSpawn(TerrainField);

    /// <summary>
    /// What <see cref="Build"/> makes of a seed without the GPU: the land, the footpath, La Torre and its hamlet (their meshes
    /// being cut on the thread pool), the towers of the world. Pure, so the host lays it on a worker thread while the scene's
    /// shaders compile (15 December 2026: the start was some ten seconds, five of them the buildings' meshes cut one by one).
    /// </summary>
    public sealed class Plan
    {
        public required int Seed { get; init; }
        public required TerrainField TerrainField { get; init; }
        public required Vector2 Spawn { get; init; }
        public required AncientWorld Antiquities { get; init; }
        public required Footpaths Footpaths { get; init; }
        public required Tower? Tower { get; init; }
        public required IReadOnlyList<Dwelling> Homes { get; init; }
        public required Building[] Buildings { get; init; }
        public required TowerField? Towers { get; init; }
        public required Cut[] Cuts { get; init; }
    }

    // A building's meshes being cut (StructureRenderer.Vertices): its own, near and far, its outworks' squares, its doors.
    public sealed record Cut(Building Building, (Vector3 At, Task<float[]> Near, Task<float[]> Far)[] Parts, Task<float[]> Near, Task<float[]> Far,
        Task<float[]>[] Doors, Task<float[]>[] DoorsFar);

    /// <summary>Lays out the world of <paramref name="seed"/> (<see cref="Plan"/>): no GL, any thread.</summary>
    public static Plan Lay(int seed)
    {
        var terrain = new TerrainField(seed);
        var spawn = FindSpawn(terrain);
        var antiquities = new AncientWorld(terrain, spawn, seed);
        terrain.Antiquities = antiquities;
        var footpaths = new Footpaths(antiquities.FirstTrail, antiquities);
        // The tower, and the hamlet under it, on ground levelled for them (before anything is built on the terrain's shape).
        bool Taken(float x, float z) => footpaths.Bare(x, z) > 0f || antiquities.Covers(x, z);
        var tower = World.Tower.Place(terrain, spawn, Taken, seed);
        var hamlet = tower is null || TowerGallery is not null ? null : Dwelling.Hamlet(terrain, tower, spawn, Taken, footpaths.TrailBare, seed, FirstHome);
        IReadOnlyList<Dwelling> homes = hamlet?.Houses ?? [];
        var buildings = TowerGallery is { } gallery ? Gallery(terrain, spawn, seed, gallery, Taken) : new Building?[] { tower }.OfType<Building>().Concat(homes).ToArray();
        footpaths.Walk = hamlet?.Lane;
        // (The meshes are cut on the thread pool, all at once: the far ones and the doors first, which Build waits for, then the
        // near ones, rounded stone by stone and far slower, which the scene takes in as they come: TakeNearMeshes.)
        static Task<float[]> Cutting(IEnumerable<Piece> pieces, StructureRenderer.Finish finish, float ground)
        {
            var list = pieces.ToArray();
            return Task.Run(() => StructureRenderer.Vertices(list, finish, ground));
        }
        var shapes = buildings.Select(b =>
        {
            // (The walls' feet in the levelled ground are left out.)
            float ground = b.Middle.Y - 0.25f;
            var (from, to) = b.OutworkRange;
            var own = b.Pieces.Take(from).Concat(b.Pieces.Skip(to)).ToArray();
            var cells = b.Pieces.Skip(from).Take(to - from).GroupBy(p => ((int)MathF.Floor((p.A.X + p.B.X) / 2f / PartCell), (int)MathF.Floor((p.A.Z + p.B.Z) / 2f / PartCell)))
                .Select(cell => (At: cell.Aggregate(Vector3.Zero, (sum, p) => sum + (p.A + p.B) / 2f) / cell.Count(), Pieces: cell.ToArray())).ToArray();
            return (Building: b, Ground: ground, Own: own, Cells: cells);
        }).ToArray();
        var first = shapes.Select(x => (Far: Cutting(x.Own, StructureRenderer.Finish.WeatheredFar, x.Ground),
            Parts: x.Cells.Select(c => Cutting(c.Pieces, StructureRenderer.Finish.WeatheredFar, x.Ground)).ToArray(),
            Doors: x.Building.Doors.Select(d => Cutting(d.Pieces, StructureRenderer.Finish.Weathered, x.Ground)).ToArray(),
            DoorsFar: x.Building.Doors.Select(d => Cutting(d.Pieces, StructureRenderer.Finish.WeatheredFar, x.Ground)).ToArray())).ToArray();
        var cuts = shapes.Select((x, i) => new Cut(x.Building,
            x.Cells.Select((c, k) => (c.At, Cutting(c.Pieces, StructureRenderer.Finish.Weathered, x.Ground), first[i].Parts[k])).ToArray(),
            Cutting(x.Own, StructureRenderer.Finish.Weathered, x.Ground), first[i].Far, first[i].Doors, first[i].DoorsFar)).ToArray();
        if (TowerGallery is null) foreach (var b in buildings) b.TorchesLit = true; // (the village of the start, its torches lit at a new game)
        // The towers of the world, beside the old paths, known wherever anything asks: the land levels itself under each,
        // the yards, grass, trees and stones keep off it (29 October 2026).
        var towers = TowerGallery is null ? new TowerField(terrain, antiquities, (x, z) => footpaths.TrailBare(x, z) > 0f || antiquities.Covers(x, z), footpaths.TrailBare, seed, spawn) : null;
        terrain.MoreSites = towers is null ? null : towers.SitesAt;
        footpaths.Nearby = towers is null ? null : towers.BuildingsAt;
        footpaths.NearbyWalk = towers is null ? null : (x, z) => towers.SettlementAt(x, z)?.Lane;
        terrain.SetSites(buildings.Select(b => b.Site).Concat(hamlet?.Ground ?? []));
        footpaths.Buildings = buildings; // (their yards: bare, pale ground round them)
        return new Plan
        {
            Seed = seed, TerrainField = terrain, Spawn = spawn, Antiquities = antiquities, Footpaths = footpaths,
            Tower = tower, Homes = homes, Buildings = buildings, Towers = towers, Cuts = cuts,
        };
    }

    /// <summary>
    /// Builds everything that depends on the shape of the world of <paramref name="seed"/> with its
    /// (terrain, footpath, grass, trees, stones, blocks, creatures), dropping
    /// what was built before; then <see cref="BuildState"/>.
    /// </summary>
    public void Build(int seed) => Build(Lay(seed));

    /// <summary>Builds the world laid out in <paramref name="plan"/> (<see cref="Lay"/>), dropping what was built before; then <see cref="BuildState"/>.</summary>
    public void Build(Plan plan) { foreach (var _ in Building(plan)) { } }

    /// <summary><see cref="Build"/> a piece at a time (the host steps through it under the opening's title), waiting for the
    /// far meshes without blocking; yields how far it has gone, 0 to 1.</summary>
    public IEnumerable<float> Building(Plan plan)
    {
        DisposeWorld();
        Seed = plan.Seed;
        _spawn = plan.Spawn;
        TerrainField = plan.TerrainField;
        Antiquities = plan.Antiquities;
        Path = Antiquities.FirstTrail;
        Footpaths = plan.Footpaths;
        Tower = plan.Tower;
        Homes = plan.Homes;
        Buildings = plan.Buildings;
        _fixed = Buildings;
        Towers = plan.Towers;
        TrailMap = new TrailMap(_gl, Footpaths);
        yield return 0.05f;
        StoneField = new Stones(TerrainField, Path, Seed, StoneRenderer.VariantCount) { Paths = Footpaths, Excluded = Covered };
        Architecture.Clear();
        CameraWalls.Clear();
        yield return 0.15f;
        Stones = new StoneRenderer(_gl, StoneField);
        yield return 0.3f;
        Terrain = new TerrainRenderer(_gl, TerrainField);
        yield return 0.38f;
        Grass = new GrassRenderer(_gl, TerrainField);
        Trees = new TreeRenderer(_gl);
        yield return 0.48f;
        SeaFloor = new SeaFloorMap(_gl, TerrainField);
        GroundMap = new GroundMap(_gl, TerrainShaders.GroundMapFragment);
        BlockRenderer = new BlockRenderer(_gl);
        Cubes = new CubeRenderer(_gl);
        yield return 0.52f;
        _pictures = new StructureRenderer(_gl);
        yield return 0.75f;
        StructureRenderer Take(Task<float[]> job)
        {
            var mesh = new StructureRenderer(_gl, pictures: false);
            mesh.Set(job.Result);
            return mesh;
        }
        // (The far meshes and the doors waited for without blocking: the title goes on meanwhile.)
        foreach (var job in plan.Cuts.SelectMany(c => c.Parts.Select(p => p.Far).Append(c.Far).Concat(c.Doors).Concat(c.DoorsFar)))
            while (!job.IsCompleted) yield return 0.8f;
        foreach (var c in plan.Cuts)
        {
            foreach (var part in c.Parts) _parts.Add(new Part(part.At, part.Near, Take(part.Far)));
            var drawn = new Drawn(c.Building, null, Take(c.Far), c.Doors.Select(Take).ToArray(), c.DoorsFar.Select(Take).ToArray()) { NearJob = c.Near };
            drawn.Furniture = PropRenderer.Of(_gl, c.Building);
            _drawn.Add(drawn);
        }
        yield return 0.9f;
        BuildState();
        yield return 1f;
    }

    /// <summary>How much of what the opening waits for is built (<see cref="Ready"/>), 0 to 1: the land, the grass, the trees round the start and the buildings' near meshes.</summary>
    public float Readiness
    {
        get
        {
            int meshes = _drawn.Count + _parts.Count;
            float near = meshes == 0 ? 1f : (_drawn.Count(d => d.NearJob is null) + _parts.Count(p => p.NearJob is null)) / (float)meshes;
            return ((Terrain.Ready ? 1f : 0f) + (Grass.Ready ? 1f : 0f) + (TreeField.Ready ? 1f : 0f) + near) / 4f;
        }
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
        bool open = Environment.GetEnvironmentVariable("ALONE_DOOR") == "open";
        foreach (var b in Buildings) { b.Reset(); if (open) b.OpenAtOnce(); }
        foreach (var d in _drawn) d.PlaceDoor();
        Smashing = new Smashing(Architecture, f => PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength), () => Buildings)
        {
            Gone = (b, pieces) => { foreach (int i in pieces) _drawn.Find(d => d.Building == b)?.Furniture?.Hide(i); BuildArchitecture(); },
        };
        BuildArchitecture();
        Ground = new Ground(TerrainField, Blocks, Architecture);
        CameraGround = new Ground(TerrainField, Blocks, CameraWalls);
        Creatures = new Creatures(TerrainField);
        Pigs = new Pigs(TerrainField, Ground, Seed) { TrunkIn = TreeField.TrunkIn, Pens = PensNear, KeptOut = p => Built(p.X, p.Y) };
        Rabbits = new Pigs(TerrainField, Ground, Seed, World.Pigs.Rabbit) { TrunkIn = TreeField.TrunkIn, KeptOut = p => Built(p.X, p.Y) };
        Shootable = [Pigs, Rabbits];
        // Prints are kept where snow may lie: the snowy lands, fallen snow, the peaks (from a little
        // under the shader's SnowLine, whose edge is ragged); the drawing shows them where it is seen.
        Footprints.Clear();
        Footprints.SnowyAt = p => GroundMaterials.Snow(p.X, p.Z) > 0.25f || Weather.SnowCover > 0.05f || p.Y > PeaksSnowFrom;
        Footprints.NormalAt = (x, z) => TerrainField.Normal(x, z, 0.5f);

        // Not a blade of grass on the path (the user's choice); from its edge the meadow starts as
        // short blades and rises to its full height a few metres out.
        // (Tufts at the walls' feet grow back in the bare yard round a building.)
        Grass.GrowthState = (x, z) => (Footpaths.Bare(x, z) > 0.02f || Covered(x, z)) && Footpaths.WallTuft(x, z) <= 0f ? (0f, 0f) : Blocks.GrassGrowthState(x, z);
        Grass.HeightScale = (x, z) => MathF.Max(Footpaths.Verge(x, z), Footpaths.WallTuft(x, z));
        Grass.Thick = (x, z) => Footpaths.WallTuft(x, z) > 0f;
        Grass.Planted = Blocks.Planted;
        TreeField.Covered = (x, z) => Blocks.GrassGrowth(x, z) < 1f || Footpaths.Bare(x, z) > 0.05f || Covered(x, z);
        TreeField.Cleared = (x, z) => Footpaths.ClearTree(x, z) || _fixed.Any(b => b.Crowds(x, z)) || AboutHere(x, z, static (b, x, z) => b.Crowds(x, z));
        Creatures.Indoors = p => Blocks.Indoors(p) || Built(p.X, p.Z); // (no butterfly in a tower or over its stairs)
        Creatures.NearBlock = Blocks.Near;
        Creatures.GrassFor = (x, z) => Blocks.Planted(x, z) ? Blocks.GrassGrowth(x, z) >= Interaction.ButterflyGrass
            : Interaction.GrassAt(TerrainField, Blocks, new Vector3(x, TerrainField.Height(x, z), z));
        Blocks.GroundChanged += TreeField.Refresh;
        Blocks.GrassChanged += Grass.Invalidate;
        _ripplersAt = double.NegativeInfinity;
    }

    // The towers' pens within reach of a point (their pigs live in them).
    private IEnumerable<(Vector2 Min, Vector2 Max)> PensNear(Vector2 at, float reach)
    {
        foreach (var t in _fixed.OfType<Tower>().Concat(Towers?.Near(at.X, at.Y, reach) ?? []))
            if (t.Pen is { } pen && Vector2.Distance((pen.Min + pen.Max) / 2f, at) < reach) yield return pen;
    }

    /// <summary>What the save has broken taken out of what is drawn and solid.</summary>
    public void FurnitureRestored()
    {
        foreach (var d in _drawn)
            if (d.Furniture is { } furniture)
                foreach (int i in d.Building.BrokenFurniture) furniture.Hide(i);
        BuildArchitecture();
    }

    /// <summary>The door standing at a point of the world, among the buildings about (what strikes it there goes with it).</summary>
    public Building.Doorway? DoorAt(Vector3 at)
    {
        foreach (var b in Buildings)
            foreach (var d in b.Doors)
                if (d.Holds(at)) return d;
        return null;
    }

    // Whether a building among those about stands on (x, z), with its stairs, pen and barn.
    private bool Built(float x, float z)
    {
        foreach (var b in Buildings) if (b.Covers(x, z)) return true;
        return false;
    }

    private bool Covered(float x, float z) => Antiquities.Covers(x, z) || _fixed.Any(b => b.Covers(x, z)) || AboutHere(x, z, static (b, x, z) => b.Covers(x, z));

    // Whether it holds of a tower or house of the world about (x, z).
    private bool AboutHere(float x, float z, Func<Building, float, float, bool> holds)
    {
        if (Towers?.BuildingsAt(x, z) is { } about)
            foreach (var b in about) if (holds(b, x, z)) return true;
        return false;
    }

    // What one walks into and stands on: the buildings, their doors (shut in the doorway, or wide open in the room).
    private void BuildArchitecture()
    {
        Architecture.Clear();
        CameraWalls.Clear();
        foreach (var b in Buildings)
        {
            Architecture.Add(b.Pieces);
            Architecture.Add(b.Doors.Select(d => d.Stop));
            Architecture.AddGuards(b.Guards);
            Architecture.AddGuards(FurnitureBlocks(b));
            CameraWalls.Add(b.Pieces.Where(p => !p.Prop));
            CameraWalls.Add(b.Doors.Where(d => !d.Wide && !d.Prop).Select(d => d.Stop));
        }
    }

    /// <summary>The buildings' doors swing (the action key sets them going: <see cref="Building.Toggle"/>); the towers of the world about <paramref name="focus"/> come and go.</summary>
    public void UpdateBuildings(float dt, Vector3 focus)
    {
        StreamTowers(focus, dt);
        bool shutChanged = false;
        foreach (var d in _drawn)
        {
            bool moved = d.Building.Update(dt, out bool changed);
            // (A chest's lid, drawn as far as it has turned: PropRenderer.Pose does nothing while it stays.)
            if (d.Furniture is { } furniture)
                foreach (var store in d.Building.Stores)
                    if (store.Lid >= 0 && !d.Building.IsBroken(store.Lid)) furniture.Pose(store.Lid, d.Building.Furniture[store.Lid], store.LidSwing);
            if (!moved) continue;
            d.PlaceDoor();
            shutChanged |= changed;
        }
        if (shutChanged) BuildArchitecture();
    }

    /// <summary>Whether the land, the grass and the trees around have been built.</summary>
    public bool Ready => Terrain.Ready && Grass.Ready && TreeField.Ready && _drawn.All(d => d.NearJob is null) && _parts.All(p => p.NearJob is null);

    /// <summary>The near meshes of La Torre and its hamlet taken in as they are made (Lay: they are cut while the world is built and the opening plays).</summary>
    private void TakeNearMeshes()
    {
        foreach (var d in _drawn)
            if (d.NearJob is { IsCompleted: true } job)
            {
                d.Near = new StructureRenderer(_gl, pictures: false);
                d.Near.Set(job.Result);
                d.NearJob = null;
            }
        foreach (var p in _parts)
            if (p.NearJob is { IsCompleted: true } job)
            {
                p.Near = new StructureRenderer(_gl, pictures: false);
                p.Near.Set(job.Result);
                p.NearJob = null;
            }
    }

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

    /// <summary>The creatures (butterflies, birds, fish), and the herds, round <paramref name="focus"/> (whom they shy from).</summary>
    public void UpdateCreatures(Vector3 focus, float dt)
    {
        Creatures.Wet = Weather.Rain > 0.05f || Weather.Snow > 0.05f;
        Creatures.Update(focus, DayCycle.Sample(), dt);
        CreatureRenderer.Update(Creatures);
        Pigs.Update(focus, dt);
        Rabbits.Update(focus, dt);
        // The herds' prints, round, sized and spaced by each one's size.
        foreach (var p in Pigs.All)
            Footprints.Walk(p.Id, p.Position, p.Heading, 0.5f * p.Scale, 0.17f * p.Scale, World.Footprints.Kind.Hoof, 0.3f * p.Scale, 0.3f * p.Scale, p.Hop < 0.02f);
        foreach (var p in Rabbits.All)
            Footprints.Walk(p.Id, p.Position, p.Heading, 0.7f * p.Scale, 0.2f * p.Scale, World.Footprints.Kind.Paw, 0.4f * p.Scale, 0.4f * p.Scale, p.Hop < 0.02f);
        Footprints.Update(dt);
    }

    // (The shader's SnowLine, 150 m, less its ragged edge and a margin.)
    private const float PeaksSnowFrom = 120f;

    /// <summary>
    /// What stops one walking into a building's furniture: each piece standing on a floor as its box, a little in from its
    /// edges (none for what hangs on a wall or stands on a table, nor arrows: guards). The camera passes through them.
    /// </summary>
    public static IEnumerable<Piece> FurnitureBlocks(Building building)
    {
        for (int i = 0; i < building.Furniture.Count; i++)
        {
            var f = building.Furniture[i];
            if (building.IsBroken(i)) continue;
            if (f.Model.StartsWith("banner") || f.Model.StartsWith("sword_shield") || f.Model.StartsWith("candle") || f.Model.StartsWith("bottle") || f.Model.StartsWith("plate")) continue;
            var (min, max) = PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength);
            var inset = new Vector3(0.06f, 0f, 0.06f);
            yield return new Piece(PieceKind.Box, min + inset, max - inset, 0f, 0f, 1, default, default, true);
        }
    }

    private static Building[] Gallery(TerrainField terrain, Vector2 spawn, int seed, string which, Func<float, float, bool> taken)
    {
        var towers = new List<Building>();
        int count = which == "1" ? World.TowerPlan.Models.Length : 4; // (every kind, or four varied)
        for (int i = 0; i < count; i++)
        {
            var plan = which == "1" ? World.TowerPlan.Models[i] : World.TowerPlan.Vary(seed * 31 + i + 1);
            var at = spawn + new Vector2(GalleryAhead, (i - (count - 1) / 2f) * GallerySpacing);
            bool Free(float x, float z) => taken(x, z) || towers.Any(t => t.Crowds(x, z));
            if (World.Tower.PlaceNear(terrain, at, spawn, Free, plan, search: 24f) is { } t) towers.Add(t);
            Console.WriteLine($"Torre {i + 1}: {plan.Name}{(towers.Count > 0 && towers[^1] is World.Tower placed && placed.Plan == plan ? $" a {placed.Middle.X:0} {placed.Middle.Z:0}" : " senza posto")}");
        }
        return [.. towers];
    }

    // ---- The towers of the world, drawn when near (29 October 2026) ----------------------------------------------------
    // Within ShowReach of the camera a tower is drawn, its far mesh made on a worker thread (some 18 ms); within NearReach
    // its near one too (some 0.4 s, 24 MB: one or two at a time), let go past NearDrop; past ShowReach + ShowSlack the
    // tower is let go. Every StreamEvery seconds a worker asks which are about (working out new squares there). The towers
    // drawn are among the Buildings (collisions, doors, lamps, stores, the dim room) while drawn.
    private const float ShowReach = 420f, ShowSlack = 60f, NearReach = 90f, NearDrop = 130f, StreamEvery = 0.5f;
    private IReadOnlyList<Building> _fixed = [];
    private sealed class Streamed(Building building)
    {
        public readonly Building Tower = building;
        public Task<(float[] Far, float[][] DoorsNear, float[][] DoorsFar)>? FarJob;
        public Task<float[]>? NearJob;
        public Drawn? Drawn;
    }
    private readonly Dictionary<Building, Streamed> _streamed = new();
    private Task<List<Building>>? _looking;
    private List<Building>? _nearby;
    private float _sinceStream = float.MaxValue;
    private int _streamGeneration;

    private void StreamTowers(Vector3 focus, float dt)
    {
        if (Towers is not { } field) return;
        _sinceStream += dt;
        if (_looking is null && _sinceStream >= StreamEvery)
        {
            _sinceStream = 0f;
            var (x, z) = (focus.X, focus.Z);
            _looking = Task.Run(() => field.BuildingsNear(x, z, ShowReach + ShowSlack).ToList());
        }
        if (_looking is { IsCompleted: true } looked)
        {
            _nearby = looked.IsCompletedSuccessfully ? looked.Result : _nearby;
            _looking = null;
        }
        if (_nearby is null) return;
        bool changed = false;
        int generation = _streamGeneration;
        foreach (var t in _nearby)
        {
            float away = Vector2.Distance(new(t.Middle.X, t.Middle.Z), new(focus.X, focus.Z));
            if (away > ShowReach || _streamed.ContainsKey(t)) continue;
            var s = new Streamed(t);
            float ground = t.Middle.Y - 0.25f;
            s.FarJob = Task.Run(() => (StructureRenderer.Vertices(t.Pieces, StructureRenderer.Finish.WeatheredFar, ground),
                t.Doors.Select(d => StructureRenderer.Vertices(d.Pieces, StructureRenderer.Finish.Weathered, ground)).ToArray(),
                t.Doors.Select(d => StructureRenderer.Vertices(d.Pieces, StructureRenderer.Finish.WeatheredFar, ground)).ToArray()));
            _streamed.Add(t, s);
        }
        foreach (var s in _streamed.Values.ToList())
        {
            var t = s.Tower;
            float away = Vector2.Distance(new(t.Middle.X, t.Middle.Z), new(focus.X, focus.Z));
            if (away > ShowReach + ShowSlack)
            {
                s.Drawn?.Dispose();
                if (s.Drawn is not null) { _drawn.Remove(s.Drawn); changed = true; }
                _streamed.Remove(t);
                continue;
            }
            if (s.Drawn is null && s.FarJob is { IsCompletedSuccessfully: true } far && generation == _streamGeneration)
            {
                var (mesh, doorsNear, doorsFar) = far.Result;
                StructureRenderer Made(float[] v) { var r = new StructureRenderer(_gl, pictures: false); r.Set(v); return r; }
                s.Drawn = new Drawn(t, null, Made(mesh), doorsNear.Select(Made).ToArray(), doorsFar.Select(Made).ToArray());
                s.Drawn.PlaceDoor();
                _drawn.Add(s.Drawn);
                changed = true;
            }
            if (s.Drawn is not { } drawn) continue;
            if (away < NearReach && drawn.Near is null && s.NearJob is null)
            {
                float ground = t.Middle.Y - 0.25f;
                s.NearJob = Task.Run(() => StructureRenderer.Vertices(t.Pieces, StructureRenderer.Finish.Weathered, ground));
            }
            if (s.NearJob is { IsCompletedSuccessfully: true } near && drawn.Near is null)
            {
                drawn.Near = new StructureRenderer(_gl, pictures: false);
                drawn.Near.Set(near.Result);
                drawn.Furniture = PropRenderer.Of(_gl, t);
            }
            if (away > NearDrop && (drawn.Near is not null || s.NearJob is not null))
            {
                drawn.Near?.Dispose();
                drawn.Furniture?.Dispose();
                drawn.Furniture = null;
                (drawn.Near, s.NearJob) = (null, null);
            }
        }
        if (!changed) return;
        Buildings = [.. _fixed, .. _streamed.Values.Where(s => s.Drawn is not null).Select(s => s.Tower)];
        BuildArchitecture();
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
        foreach (var d in _drawn) d.Dispose();
        _drawn.Clear();
        foreach (var p in _parts) p.Dispose();
        _parts.Clear();
        _streamed.Clear();
        _streamGeneration++;
        (_nearby, _looking) = (null, null);
        _pictures?.Dispose();
        _pictures = null;
    }

    // GL resources: the host disposes the scene while the context is still current.
    public void Dispose()
    {
        TreeField?.Dispose();
        DisposeWorld();
        Indoor?.Dispose();
        CubeShader?.Dispose();
        CloudNoise?.Dispose();
        Motes?.Dispose();
        Rain?.Dispose();
        Smoke?.Dispose();
        Snow?.Dispose();
        Post?.Dispose();
        WaterShader?.Dispose();
        FootprintShader?.Dispose();
        FootprintRenderer?.Dispose();
        CreatureShader?.Dispose();
        PigModel?.Dispose();
        RabbitModel?.Dispose();
        CreatureRenderer?.Dispose();
        Water?.Dispose();
        Sky?.Dispose();
        RippleSim?.Dispose();
        ShadowMap?.Dispose();
        TerrainShader?.Dispose();
        GroundHay?.Dispose();
        ObjectShader?.Dispose();
        BlockShader?.Dispose();
        BlockAtlas?.Dispose();
        GrassShader?.Dispose();
        TreeShader?.Dispose();
    }
}
