using System.Numerics;

namespace Alone.World;

/// <summary>
/// An abandoned village to come upon: a handful of buildings round a small square with a covered
/// well: a bell tower with a crystal in its belfry (a light seen from afar at night), a hall with a
/// portico, a house whose upper floor juts out on brackets, a cottage with a chimney, a hut, a
/// roofed gate and a few lanterns. It is made of the same blocks the player builds with, in all
/// their shapes (<see cref="BlockShape"/>), so it can be walked through, climbed, lived in and
/// taken apart. One way of building runs through it all, so the houses belong together: footings
/// of dressed stone or brick, a dark timber frame with thin panes of pale plaster and glass set
/// back between its posts, a band of plaster under the eaves, pitched roofs of wedges with deep eaves
/// (warm tiles on the houses, blue slate on the tower, the hall and the small things), teal
/// shutters; inside, floors that are not the ceilings (parquet, chequered tiles, cobbles under
/// pale boards on dark beams). The dark timber is kept to the posts, the beams and the rim of a
/// jutting floor: more of it made the houses heavy and the rooms gloomy. Everything comes from the terrain and the place: each building stands on its own
/// stone footing, following the slope, with steps down from its door. Pure rules: the blocks are
/// handed to <see cref="World.Blocks.Lay"/>.
/// </summary>
public sealed class Village
{
    /// <summary>No trees grow this near the middle of the square.</summary>
    public const float Radius = 30f;

    /// <summary>The middle of the square (the well).</summary>
    public Vector2 Center { get; }

    /// <summary>A place just outside the gate, to arrive from.</summary>
    public Vector2 Approach { get; }

    public IReadOnlyList<(BlockPos Position, Resource Resource, BlockForm Form)> Blocks { get; }

    /// <summary>Whether (x, z) is on the village's ground (kept clear of trees).</summary>
    public bool Contains(float x, float z) => Vector2.DistanceSquared(new Vector2(x, z), Center) < Radius * Radius;

    private const Resource Plaster = Resource.Plaster, Planks = Resource.Planks, Tile = Resource.Tile, Glass = Resource.Glass,
        Crystal = Resource.Crystal, Brick = Resource.Brick, Masonry = Resource.Masonry, Cobble = Resource.Cobble,
        Ceramic = Resource.Ceramic, Parquet = Resource.Parquet, Slate = Resource.Slate, Painted = Resource.Painted, Larch = Resource.Larch;

    /// <summary>
    /// The village nearest a world's starting place: on the most level dry ground from
    /// <see cref="NearestSite"/> to <see cref="FarthestSite"/> metres away (null if there is none,
    /// which a world of water and rock might do).
    /// </summary>
    public static Village? Near(TerrainField terrain, Vector2 start)
    {
        (float Score, int X, int Z)? best = null;
        for (float r = NearestSite; r <= FarthestSite; r += 16f)
        {
            int around = Math.Max(8, (int)(r * MathF.Tau / 24f));
            for (int k = 0; k < around; k++)
            {
                float a = k * MathF.Tau / around;
                int x = (int)MathF.Round(start.X + MathF.Cos(a) * r), z = (int)MathF.Round(start.Y + MathF.Sin(a) * r);
                if (Unevenness(terrain, x, z) is not { } uneven) continue;
                float score = uneven + r * 0.01f; // (the nearer of two alike)
                if (best is null || score < best.Value.Score) best = (score, x, z);
            }
        }
        return best is var (_, cx, cz) ? new Village(terrain, cx, cz) : null;
    }

    private const float NearestSite = 48f, FarthestSite = 208f;

    // How much the ground rises and falls over a village's ground, or null where it is no place for
    // one (water, or a rock spire).
    private static float? Unevenness(TerrainField terrain, int cx, int cz)
    {
        float low = float.MaxValue, high = float.MinValue;
        for (int dz = -24; dz <= 24; dz += 6)
        for (int dx = -24; dx <= 24; dx += 6)
        {
            float x = cx + dx + 0.5f, z = cz + dz + 0.5f, h = terrain.Height(x, z);
            if (h < TerrainField.WaterLevel + 1f || terrain.SpireHeight(x, z) > 0f) return null;
            (low, high) = (MathF.Min(low, h), MathF.Max(high, h));
        }
        return high - low;
    }

    public Village(TerrainField terrain, int cx, int cz)
    {
        Center = new Vector2(cx + 0.5f, cz + 0.5f);
        Approach = new Vector2(cx + 11.5f, cz - 27.5f);
        var plan = new Dictionary<BlockPos, (Resource, BlockForm)>();
        Frame At(int x, int z, int turn, int x0, int x1, int z0, int z1) => new(terrain, plan, cx + x, cz + z, turn, x0, x1, z0, z1);

        // Round the square, each front toward the well (a frame's front looks toward its −z).
        Well(At(-2, -2, 0, 0, 4, 0, 4));
        Tower(At(-2, 12, 0, 0, 4, 0, 4));
        Cottage(At(3, -12, 2, 0, 6, 0, 5));
        Hall(At(14, 5, 3, 0, 10, -2, 5));
        JettiedHouse(At(-13, -3, 1, 0, 5, 0, 6));
        Hut(At(-17, 12, 0, 0, 4, 0, 4));
        Gate(At(9, -21, 0, 0, 4, 0, 0));
        foreach (var (x, z) in ((int, int)[])[(6, 6), (-6, 6), (-6, -6), (7, -8)]) Lantern(At(x, z, 0, 0, 0, 0, 0));

        Blocks = plan.Select(b => (b.Key, b.Value.Item1, b.Value.Item2)).OrderBy(b => (b.Key.Y, b.Key.X, b.Key.Z)).ToList();
    }

    // ---- The buildings ---------------------------------------------------------------------------
    // In a frame, x runs along the front, z into the building, and levels are metres above the floor
    // (level 0 stands on it; the floor's own blocks are level −1).

    /// <summary>
    /// The well, on a small paved base: a kerb of dressed stone, four posts, a little hipped roof
    /// of slate; something glows down in it.
    /// </summary>
    private static void Well(Frame f)
    {
        f.Foundation(0, 4, 0, 4, Masonry);
        f.Fill(0, 4, -1, -1, 0, 4, Cobble);
        for (int x = 1; x <= 3; x++)
        for (int z = 1; z <= 3; z++)
            if (x != 2 || z != 2) f.Cube(x, 0, z, Masonry);
        f.Clear(2, -1, 2);
        f.Slab(2, -1, 2, Crystal);
        foreach (int x in (int[])[1, 3])
        foreach (int z in (int[])[1, 3])
            for (int level = 1; level <= 2; level++) f.Post(x, level, z, Planks);
        var (peak, raised) = f.Hip(0, 4, 0, 4, 2, Slate);
        f.Post(2, peak, 2, Planks, raised);
    }

    /// <summary>
    /// The bell tower: five by five of dressed stone, a winding stair round a newel up to a
    /// platform that juts out on corbels, an open belfry of posts with a crystal in the middle, a
    /// tall hipped roof of slate.
    /// </summary>
    private static void Tower(Frame f)
    {
        const int top = 8; // the platform's level
        f.Foundation(0, 4, 0, 4, Masonry);
        f.Floor(0, 4, 0, 4, Cobble, Masonry);
        f.Walls(0, 4, 0, 4, 0, top - 1, (_, _, _) => Masonry);
        f.Clear(2, 0, 0);
        f.Clear(2, 1, 0);
        f.Doorstep(2, 0);
        // Slit windows, climbing with the stair.
        f.Pane(4, 2, 2, Glass, alongX: false);
        f.Pane(2, 4, 4, Glass, alongX: true);
        f.Pane(0, 5, 2, Glass, alongX: false);
        f.Pane(2, 6, 0, Glass, alongX: true);

        // The stair: one block up at each cell round the newel, each stair facing the way it is climbed.
        (int X, int Z, int Facing)[] round = [(3, 1, 0), (3, 2, 1), (3, 3, 1), (2, 3, 2), (1, 3, 2), (1, 2, 3), (1, 1, 3), (2, 1, 0)];
        for (int level = 0; level <= top; level++)
        {
            var (x, z, facing) = round[level % round.Length];
            f.Stair(x, level, z, Planks, facing);
        }
        for (int level = 0; level < top; level++) f.Post(2, level, 2, Masonry);

        // The platform, a block wider all round, on corbels; open where the stair comes up.
        for (int x = -1; x <= 5; x++)
        for (int z = -1; z <= 5; z++)
        {
            bool ring = x is -1 or 5 || z is -1 or 5;
            if (ring) f.Corbel(x, top - 1, z, Masonry, x == -1 ? 0 : x == 5 ? 2 : z == -1 ? 1 : 3);
            bool stairwell = (x, z) is (3, 1) or (2, 1) or (1, 1);
            if (!stairwell) f.Cube(x, top, z, ring ? Masonry : Cobble);
        }

        // The belfry: posts at the corners and the middle of each side, a low parapet between, the crystal.
        for (int x = -1; x <= 5; x++)
        for (int z = -1; z <= 5; z++)
        {
            if (x is not (-1 or 5) && z is not (-1 or 5)) continue;
            bool post = x is -1 or 2 or 5 && z is -1 or 2 or 5;
            if (!post) f.Slab(x, top + 1, z, Masonry);
            else
            {
                f.Post(x, top + 1, z, Planks);
                f.Post(x, top + 2, z, Planks);
            }
        }
        f.Cube(2, top + 1, 2, Crystal);
        var (peak, raised) = f.Hip(-2, 6, -2, 6, top + 2, Slate);
        f.Post(2, peak, 2, Masonry, raised);
        f.Post(2, peak + 1, 2, Masonry, raised);
    }

    /// <summary>
    /// A cottage: a brick footing, a dark frame filled with plaster, a tiled roof with deep eaves
    /// and plastered gables, a brick chimney; inside, parquet under a ceiling of dark boards on a
    /// beam, a bed, a table and a lamp.
    /// </summary>
    private static void Cottage(Frame f)
    {
        f.Foundation(0, 6, 0, 5, Masonry);
        f.Floor(0, 6, 0, 5, Parquet, Masonry);
        f.Walls(0, 6, 0, 5, 0, 0, (_, _, _) => Brick);
        f.Framed(0, 6, 0, 5, 1, 2, Planks, (x, z) => x == 3 && z == 0, (x, z, level) => level == 1 && (x, z) is
            (1, 0) or (2, 0) or (5, 0) or (2, 5) or (4, 5) or (0, 2) or (0, 3) or (6, 2) ? Glass : Plaster);
        f.Walls(0, 6, 0, 5, 3, 3, (x, z, _) => x is 0 or 6 && z is 0 or 5 ? Planks : Plaster);
        f.Clear(4, 0, 0);
        f.Clear(4, 1, 0);
        f.Pane(4, 2, 0, Painted, alongX: true); // a painted board over the door
        f.Doorstep(4, 0);

        f.Ceiling(1, 5, 1, 4, 3, Larch);
        for (int z = 1; z <= 4; z++) f.Beam(3, 2, z, Planks, alongX: false);
        f.Gable(ridgeAlongX: true, -1, 6, -1, 7, 4, Tile);
        foreach (int x in (int[])[0, 6]) f.GableWall(ridgeAlongX: true, -1, 6, x, 4, Plaster);
        // The chimney, through the ceiling and the roof.
        for (int level = 0; level <= 6; level++) f.Cube(5, level, 4, Brick);
        f.Post(5, 7, 4, Brick);

        f.Slab(1, 0, 4, Plaster); // the bed, under its blanket
        f.Slab(2, 0, 4, Painted);
        f.Corbel(1, 0, 1, Planks, 2); // the table
        f.Post(5, 0, 1, Crystal);     // the lamp
    }

    /// <summary>
    /// A house of two floors: the lower of brick, the upper of timber and plaster jutting out over
    /// the door on a row of brackets, shutters at its windows, its gable to the square; a stair
    /// inside, cobbles downstairs and parquet above, each under its own ceiling of boards.
    /// </summary>
    private static void JettiedHouse(Frame f)
    {
        f.Foundation(0, 5, 0, 6, Masonry);
        f.Floor(0, 5, 0, 6, Cobble, Masonry);
        f.Walls(0, 5, 0, 6, 0, 2, (_, _, _) => Brick);
        f.Clear(2, 0, 0);
        f.Clear(2, 1, 0);
        f.Doorstep(2, 0);
        foreach (var (x, z) in ((int, int)[])[(4, 0), (2, 6), (3, 6)]) f.Pane(x, 1, z, Glass, alongX: true);
        foreach (var (x, z) in ((int, int)[])[(0, 2), (0, 4), (5, 5)]) f.Pane(x, 1, z, Glass, alongX: false);

        // The upper floor, a block out over the front on brackets: a rim of beams, and inside it
        // boards underneath (the ceiling downstairs) and parquet on top.
        for (int x = 0; x <= 5; x++) f.Corbel(x, 2, -1, Planks, 1);
        for (int x = 0; x <= 5; x++)
        for (int z = -1; z <= 6; z++)
        {
            if (x is 0 or 5 || z is -1 or 6) f.Cube(x, 3, z, Planks);
            else
            {
                f.Slab(x, 3, z, Larch);
                f.Slab(x, 3, z, Parquet, upper: true);
            }
        }
        f.Framed(0, 5, -1, 6, 4, 5, Planks, (x, z) => x is 0 or 5 && z == 3, (x, z, level) =>
            level == 5 && ((z == -1 && x is 2 or 3) || (x is 0 or 5 && z is 1 or 5)) ? Glass
            : level == 5 && z == -1 && x is 1 or 4 ? Painted : Plaster);
        f.Walls(0, 5, -1, 6, 6, 6, (x, z, _) => x is 0 or 5 && z is -1 or 6 ? Planks : Plaster);
        f.Ceiling(1, 4, 0, 5, 6, Larch);

        f.Gable(ridgeAlongX: false, -1, 6, -2, 7, 7, Tile);
        foreach (int z in (int[])[-1, 6]) f.GableWall(ridgeAlongX: false, -1, 6, z, 7, Plaster);
        f.Cube(2, 8, -1, Planks);
        f.Cube(3, 8, -1, Planks);

        // The stair up, along the side wall, through an opening in the floor.
        for (int i = 0; i <= 3; i++)
        {
            f.Clear(4, 3, 1 + i);
            f.Stair(4, i, 1 + i, Planks, 1);
        }
        f.Corbel(1, 0, 4, Planks, 2); // a table downstairs
        f.Slab(1, 4, 5, Plaster);     // a bed upstairs
        f.Slab(2, 4, 5, Painted);
        f.Post(1, 4, 0, Crystal);     // and a lamp at the window
    }

    /// <summary>
    /// The hall: a long room under a slate roof that comes down low over a portico of posts along
    /// the front, with benches under it; tall windows with shutters, a chequered floor, a ceiling of
    /// boards on beams, a long table, a lamp at each end.
    /// </summary>
    private static void Hall(Frame f)
    {
        f.Foundation(0, 10, -2, 5, Masonry);
        f.Fill(0, 10, -1, -1, -2, -1, Cobble);
        f.Floor(0, 10, 0, 5, Ceramic, Masonry);
        f.Walls(0, 10, 0, 5, 0, 0, (_, _, _) => Masonry);
        f.Framed(0, 10, 0, 5, 1, 2, Planks, (x, z) => x is 3 or 7 && z is 0 or 5, (x, z, level) =>
            (z == 0 && x is 1 or 4 or 6 or 9) || (z == 5 && x is 2 or 5 or 8) || (level == 2 && x is 0 or 10 && z is 2 or 3) ? Glass
            : z == 0 && x is 2 or 8 ? Painted : Plaster);
        f.Walls(0, 10, 0, 5, 3, 3, (x, z, _) => x is 0 or 3 or 7 or 10 && z is 0 or 5 ? Planks : Plaster);
        f.Clear(5, 0, 0);
        f.Clear(5, 1, 0);
        f.Pane(5, 2, 0, Glass, alongX: true); // a light over the door

        f.Ceiling(1, 9, 1, 4, 3, Larch);
        foreach (int x in (int[])[2, 5, 8])
            for (int z = 1; z <= 4; z++) f.Beam(x, 2, z, Planks, alongX: false);
        // The roof: its front slope goes on a row lower, onto the posts of the portico.
        f.Gable(ridgeAlongX: true, -1, 6, -1, 11, 4, Slate, lower: 1);
        foreach (int x in (int[])[0, 10]) f.GableWall(ridgeAlongX: true, -1, 6, x, 4, Plaster);
        for (int x = 0; x <= 10; x += 2)
        {
            f.Post(x, 0, -2, Planks);
            f.Post(x, 1, -2, Planks);
        }
        for (int x = 3; x <= 7; x++) f.Doorstep(x, -2);
        foreach (int x in (int[])[1, 2, 8, 9]) f.Corbel(x, 0, -1, Planks, 1); // benches against the wall

        for (int x = 3; x <= 7; x++) f.Corbel(x, 0, 3, Planks, 1); // the long table
        f.Post(1, 0, 4, Crystal);
        f.Post(9, 0, 4, Crystal);
    }

    /// <summary>A hut: one room of posts and plaster on cobbles, under a hipped roof of slate.</summary>
    private static void Hut(Frame f)
    {
        f.Foundation(0, 4, 0, 4, Masonry);
        f.Floor(0, 4, 0, 4, Cobble, Masonry);
        f.Framed(0, 4, 0, 4, 0, 1, Planks, (_, _) => false, (x, z, level) =>
            level == 1 && (x, z) is (0, 2) or (4, 2) or (2, 4) ? Glass : Plaster);
        f.Walls(0, 4, 0, 4, 2, 2, (x, z, _) => x is 0 or 4 && z is 0 or 4 ? Planks : Plaster);
        f.Clear(2, 0, 0);
        f.Clear(2, 1, 0);
        f.Doorstep(2, 0);
        f.Ceiling(1, 3, 1, 3, 2, Larch);
        var (peak, raised) = f.Hip(-1, 5, -1, 5, 2, Slate);
        f.Post(2, peak, 2, Masonry, raised);
        f.Slab(3, 0, 3, Plaster); // a bed
        f.Slab(3, 0, 2, Painted);
    }

    /// <summary>The gate: two piers of dressed stone, an arch on corbels, a little slate roof along it.</summary>
    private static void Gate(Frame f)
    {
        foreach (int x in (int[])[0, 4])
        {
            f.Foundation(x, x, 0, 0, Masonry);
            for (int level = -1; level <= 2; level++) f.Cube(x, level, 0, Masonry);
        }
        f.Corbel(1, 2, 0, Masonry, 2);
        f.Corbel(3, 2, 0, Masonry, 0);
        f.Fill(0, 4, 3, 3, 0, 0, Masonry);
        for (int x = -1; x <= 5; x++)
        {
            f.Wedge(x, 3, -1, Slate, 1);
            f.Wedge(x, 3, 1, Slate, 3);
            f.Slab(x, 4, 0, Slate);
        }
    }

    /// <summary>A lantern: a crystal on a post, under a slate.</summary>
    private static void Lantern(Frame f)
    {
        f.Foundation(0, 0, 0, 0, Masonry);
        f.Cube(0, -1, 0, Masonry);
        f.Post(0, 0, 0, Planks);
        f.Post(0, 1, 0, Planks);
        f.Post(0, 2, 0, Crystal);
        f.Slab(0, 3, 0, Slate);
    }

    /// <summary>
    /// Where a building stands: its place and the way it is turned (quarter turns), and its floor,
    /// half a metre above the highest ground under it (so no ground comes through the floor, and
    /// the lower sides get a footing: <see cref="Foundation"/>). Blocks are set in the building's
    /// own directions; a later one replaces an earlier one in the same place.
    /// </summary>
    private sealed class Frame
    {
        private readonly TerrainField _terrain;
        private readonly Dictionary<BlockPos, (Resource, BlockForm)> _plan;
        private readonly int _x, _z, _turn, _floor; // the floor's top, in steps

        public Frame(TerrainField terrain, Dictionary<BlockPos, (Resource, BlockForm)> plan, int x, int z, int turn, int x0, int x1, int z0, int z1)
        {
            (_terrain, _plan, _x, _z, _turn) = (terrain, plan, x, z, turn);
            float high = float.MinValue;
            for (int i = x0; i <= x1; i++)
            for (int j = z0; j <= z1; j++)
                high = MathF.Max(high, Ground(i, j));
            _floor = (int)MathF.Round(high / World.Blocks.Step) + 1;
        }

        private (int X, int Z) Cell(int x, int z) => _turn switch
        {
            0 => (_x + x, _z + z), 1 => (_x - z, _z + x), 2 => (_x - x, _z - z), _ => (_x + z, _z - x),
        };

        private float Ground(int x, int z)
        {
            var (wx, wz) = Cell(x, z);
            return _terrain.Height(wx + 0.5f, wz + 0.5f);
        }

        // A block with its bottom `step` steps above the floor.
        private void Put(int x, int step, int z, Resource resource, BlockForm form = default)
        {
            var (wx, wz) = Cell(x, z);
            if (form.Turns) form = form with { Facing = (form.Facing + _turn) & 3 };
            _plan[new BlockPos(wx, _floor + step, wz)] = (resource, form);
        }

        public void Cube(int x, int level, int z, Resource resource) => Put(x, 2 * level, z, resource);
        public void Slab(int x, int level, int z, Resource resource, bool upper = false) => Put(x, 2 * level + (upper ? 1 : 0), z, resource, new BlockForm(BlockShape.Slab));
        public void Stair(int x, int level, int z, Resource resource, int facing) => Put(x, 2 * level, z, resource, new BlockForm(BlockShape.Stair, facing));
        public void Corbel(int x, int level, int z, Resource resource, int facing) => Put(x, 2 * level, z, resource, new BlockForm(BlockShape.Corbel, facing));
        /// <summary>A post (<paramref name="raised"/>: standing on a slab, half a metre up).</summary>
        public void Post(int x, int level, int z, Resource resource, bool raised = false) => Put(x, 2 * level + (raised ? 1 : 0), z, resource, new BlockForm(BlockShape.Post));

        /// <summary>A pane, along the front (x) or across it.</summary>
        public void Pane(int x, int level, int z, Resource resource, bool alongX) => Put(x, 2 * level, z, resource, new BlockForm(BlockShape.Pane, alongX ? 0 : 1));
        /// <summary>A beam under the top of a cell, along the front (x) or across it.</summary>
        public void Beam(int x, int level, int z, Resource resource, bool alongX) => Put(x, 2 * level, z, resource, new BlockForm(BlockShape.Beam, alongX ? 0 : 1));
        public void Wedge(int x, int level, int z, Resource resource, int facing) => Put(x, 2 * level, z, resource, new BlockForm(BlockShape.Wedge, facing));
        public void WedgeCorner(int x, int level, int z, Resource resource, int facing) => Put(x, 2 * level, z, resource, new BlockForm(BlockShape.WedgeCorner, facing));

        /// <summary>
        /// A timber-framed wall round a rectangle: whole blocks of <paramref name="post"/> at the
        /// corners and where <paramref name="isPost"/> says (x, z), and between them thin panes of
        /// what <paramref name="infill"/> says (x, z, level), set back from the posts' faces.
        /// </summary>
        public void Framed(int x0, int x1, int z0, int z1, int level0, int level1, Resource post, Func<int, int, bool> isPost, Func<int, int, int, Resource> infill)
        {
            for (int level = level0; level <= level1; level++)
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                bool alongX = z == z0 || z == z1, alongZ = x == x0 || x == x1;
                if (!alongX && !alongZ) continue;
                if ((alongX && alongZ) || isPost(x, z)) Cube(x, level, z, post);
                else Pane(x, level, z, infill(x, z, level), alongX);
            }
        }

        /// <summary>A ceiling of slabs in the lower half of a level (the roof's hollow above it), over the inside of a rectangle.</summary>
        public void Ceiling(int x0, int x1, int z0, int z1, int level, Resource resource)
        {
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                Slab(x, level, z, resource);
        }

        /// <summary>Empties a cell (a doorway, an opening in a floor).</summary>
        public void Clear(int x, int level, int z)
        {
            var (wx, wz) = Cell(x, z);
            _plan.Remove(new BlockPos(wx, _floor + 2 * level, wz));
            _plan.Remove(new BlockPos(wx, _floor + 2 * level + 1, wz));
        }

        public void Fill(int x0, int x1, int level0, int level1, int z0, int z1, Resource resource)
        {
            for (int level = level0; level <= level1; level++)
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                Cube(x, level, z, resource);
        }

        /// <summary>A floor (level −1): the footing's material under the walls round it, so the floor's own does not show outside.</summary>
        public void Floor(int x0, int x1, int z0, int z1, Resource inside, Resource rim)
        {
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                Cube(x, -1, z, x == x0 || x == x1 || z == z0 || z == z1 ? rim : inside);
        }

        /// <summary>The walls round a rectangle, each block of what <paramref name="what"/> says (x, z, level).</summary>
        public void Walls(int x0, int x1, int z0, int z1, int level0, int level1, Func<int, int, int, Resource> what)
        {
            for (int level = level0; level <= level1; level++)
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (x == x0 || x == x1 || z == z0 || z == z1) Cube(x, level, z, what(x, z, level));
        }

        /// <summary>Fills under the floor's blocks down to the ground, where it falls away.</summary>
        public void Foundation(int x0, int x1, int z0, int z1, Resource resource)
        {
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                Down(x, z, -4, resource);
        }

        // Cubes from the one with its bottom at `step` down to the ground.
        private void Down(int x, int z, int step, Resource resource)
        {
            float ground = Ground(x, z);
            for (int i = 0; i < 12 && (_floor + step + World.Blocks.Tall) * World.Blocks.Step > ground + 0.01f; i++, step -= World.Blocks.Tall)
                Put(x, step, z, resource);
        }

        /// <summary>Broad stone steps from a door at (x, z) out and down to the ground, half a metre each.</summary>
        public void Doorstep(int x, int z)
        {
            for (int n = 1; n <= 10; n++)
            {
                if ((_floor - n) * World.Blocks.Step <= Ground(x, z - n) + 0.01f) break;
                Put(x, -n - 1, z - n, Masonry, new BlockForm(BlockShape.Slab));
                Down(x, z - n, -n - 3, Masonry);
            }
        }

        /// <summary>
        /// A pitched roof of wedges over the span a0..a1 (eaves included), b0..b1 long, its eaves a
        /// level under <paramref name="level"/> (the first above the walls): the two slopes rise a
        /// block a row until they meet (under a ridge of slabs, if a row is left between them). With
        /// <paramref name="lower"/>, the first slope starts that many rows further out and lower.
        /// </summary>
        public void Gable(bool ridgeAlongX, int a0, int a1, int b0, int b1, int level, Resource roof, int lower = 0)
        {
            for (int k = -lower; ; k++)
            {
                int near = a0 + k, far = a1 - k;
                if (near > far) break;
                for (int b = b0; b <= b1; b++)
                {
                    var (x, z, x2, z2) = ridgeAlongX ? (b, near, b, far) : (near, b, far, b);
                    if (near == far) Slab(x, level - 1 + k, z, roof);
                    else
                    {
                        Wedge(x, level - 1 + k, z, roof, ridgeAlongX ? 1 : 0);
                        if (k >= 0) Wedge(x2, level - 1 + k, z2, roof, ridgeAlongX ? 3 : 2);
                    }
                }
                if (near == far) break;
            }
        }

        /// <summary>The triangle of wall under a <see cref="Gable"/> roof, at <paramref name="b"/> along it.</summary>
        public void GableWall(bool ridgeAlongX, int a0, int a1, int b, int level, Resource resource)
        {
            for (int k = 1; a0 + k + 1 <= a1 - k - 1; k++)
            for (int a = a0 + k + 1; a <= a1 - k - 1; a++)
                Cube(ridgeAlongX ? b : a, level - 1 + k, ridgeAlongX ? a : b, resource);
        }

        /// <summary>
        /// A hipped roof: rings of wedges rising a block a ring toward the middle, a wedge corner
        /// where two sides meet; four corners close it in a point, or slabs where a cell or a row is
        /// left. Returns where a finial stands on it: its level, and whether raised on those slabs.
        /// </summary>
        public (int Level, bool Raised) Hip(int x0, int x1, int z0, int z1, int level, Resource roof)
        {
            for (; ; x0++, x1--, z0++, z1--, level++)
            {
                if (x0 > x1 || z0 > z1) return (level, false);
                bool cap = x0 == x1 || z0 == z1;
                for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    bool west = x == x0, east = x == x1, south = z == z0, north = z == z1;
                    if (cap) Slab(x, level, z, roof);
                    else if (west && south) WedgeCorner(x, level, z, roof, 0);
                    else if (east && south) WedgeCorner(x, level, z, roof, 1);
                    else if (east && north) WedgeCorner(x, level, z, roof, 2);
                    else if (west && north) WedgeCorner(x, level, z, roof, 3);
                    else if (west || east || south || north) Wedge(x, level, z, roof, west ? 0 : east ? 2 : south ? 1 : 3);
                }
                if (cap) return (level, true);
            }
        }
    }
}
