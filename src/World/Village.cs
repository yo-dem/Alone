using System.Numerics;

namespace Alone.World;

/// <summary>
/// An abandoned village to come upon: a handful of buildings round a small square with a covered
/// well: a bell tower with a crystal in its belfry (a light seen from afar at night), a hall with a
/// portico, a house whose upper floor juts out on brackets, a cottage with a chimney, a hut, a
/// roofed gate and a few lanterns. It is made of the same blocks the player builds with, in all
/// their shapes (<see cref="BlockShape"/>), so it can be walked through, climbed, lived in and
/// taken apart. Everything comes from the terrain and the place: each building stands on its own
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

    private const Resource Stone = Resource.Stone, Plaster = Resource.Plaster, Planks = Resource.Planks, Tile = Resource.Tile,
        Glass = Resource.Glass, Crystal = Resource.Crystal;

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
        Well(At(-1, -1, 0, 0, 2, 0, 2));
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

    /// <summary>A covered well: a stone kerb, four posts, a little hipped roof; something glows down in it.</summary>
    private static void Well(Frame f)
    {
        f.Foundation(0, 2, 0, 2, Stone);
        for (int x = 0; x <= 2; x++)
        for (int z = 0; z <= 2; z++)
            if (x != 1 || z != 1) f.Cube(x, -1, z, Stone);
        f.Slab(1, -1, 1, Crystal);
        foreach (int x in (int[])[0, 2])
        foreach (int z in (int[])[0, 2])
            for (int level = 0; level <= 2; level++) f.Post(x, level, z, Planks);
        f.Hip(-1, 3, -1, 3, 2, Planks);
    }

    /// <summary>
    /// The bell tower: five by five of stone, a winding stair round a newel up to a platform that
    /// juts out on corbels, an open belfry of posts with a crystal in the middle, a tall hipped roof.
    /// </summary>
    private static void Tower(Frame f)
    {
        const int top = 8; // the platform's level
        f.Foundation(0, 4, 0, 4, Stone);
        f.Fill(0, 4, -1, -1, 0, 4, Stone);
        f.Walls(0, 4, 0, 4, 0, top - 1, (_, _, _) => Stone);
        f.Clear(2, 0, 0);
        f.Clear(2, 1, 0);
        f.Doorstep(2, 0);
        // Slit windows, climbing with the stair.
        f.Cube(4, 2, 2, Glass);
        f.Cube(2, 4, 4, Glass);
        f.Cube(0, 5, 2, Glass);
        f.Cube(2, 6, 0, Glass);

        // The stair: one block up at each cell round the newel, each stair facing the way it is climbed.
        (int X, int Z, int Facing)[] round = [(3, 1, 0), (3, 2, 1), (3, 3, 1), (2, 3, 2), (1, 3, 2), (1, 2, 3), (1, 1, 3), (2, 1, 0)];
        for (int level = 0; level <= top; level++)
        {
            var (x, z, facing) = round[level % round.Length];
            f.Stair(x, level, z, Planks, facing);
        }
        for (int level = 0; level < top; level++) f.Post(2, level, 2, Stone);

        // The platform, a block wider all round, on corbels; open where the stair comes up.
        for (int x = -1; x <= 5; x++)
        for (int z = -1; z <= 5; z++)
        {
            bool ring = x is -1 or 5 || z is -1 or 5;
            if (ring) f.Corbel(x, top - 1, z, Stone, x == -1 ? 0 : x == 5 ? 2 : z == -1 ? 1 : 3);
            bool stairwell = (x, z) is (3, 1) or (2, 1) or (1, 1);
            if (!stairwell) f.Cube(x, top, z, Stone);
        }

        // The belfry: posts at the corners and the middle of each side, a low parapet between, the crystal.
        for (int x = -1; x <= 5; x++)
        for (int z = -1; z <= 5; z++)
        {
            if (x is not (-1 or 5) && z is not (-1 or 5)) continue;
            bool post = x is -1 or 2 or 5 && z is -1 or 2 or 5;
            if (!post) f.Slab(x, top + 1, z, Stone);
            else
            {
                f.Post(x, top + 1, z, Planks);
                f.Post(x, top + 2, z, Planks);
            }
        }
        f.Cube(2, top + 1, 2, Crystal);
        int peak = f.Hip(-2, 6, -2, 6, top + 2, Tile);
        f.Post(2, peak, 2, Stone, raised: true);
    }

    /// <summary>
    /// A cottage: a stone footing, a dark timber frame filled with plaster, a tiled roof with its
    /// eaves over the door and board gables, a stone chimney; a bed, a table and a lamp left inside.
    /// </summary>
    private static void Cottage(Frame f)
    {
        f.Foundation(0, 6, 0, 5, Stone);
        f.Fill(0, 6, -1, -1, 0, 5, Planks);
        f.Walls(0, 6, 0, 5, 0, 2, (x, z, level) =>
            level == 2 || (x % 3 == 0 && z is 0 or 5) ? Planks : Plaster);
        f.Clear(4, 0, 0);
        f.Clear(4, 1, 0);
        f.Doorstep(4, 0);
        foreach (var (x, z) in ((int, int)[])[(1, 0), (2, 0), (5, 0), (1, 5), (2, 5), (4, 5), (0, 2), (0, 3), (6, 2)]) f.Cube(x, 1, z, Glass);

        f.Gable(ridgeAlongX: true, -1, 6, -1, 7, 3, Tile);
        foreach (int x in (int[])[0, 6])
        {
            f.GableWall(ridgeAlongX: true, -1, 6, x, 3, Planks);
            f.Cube(x, 3, 2, Glass);
            f.Cube(x, 3, 3, Glass);
        }
        // The chimney, through the roof.
        for (int level = 0; level <= 5; level++) f.Cube(5, level, 4, Stone);
        f.Post(5, 6, 4, Tile);

        f.Slab(1, 0, 4, Plaster); // the bed, under its blanket
        f.Slab(2, 0, 4, Tile);
        f.Corbel(2, 0, 2, Planks, 2); // the table
        f.Post(1, 0, 1, Crystal);     // the lamp
    }

    /// <summary>
    /// A house of two floors: the lower of stone, the upper of timber and plaster jutting out over
    /// the door on a row of brackets, its gable to the square; a stair inside.
    /// </summary>
    private static void JettiedHouse(Frame f)
    {
        f.Foundation(0, 5, 0, 6, Stone);
        f.Fill(0, 5, -1, -1, 0, 6, Stone);
        f.Walls(0, 5, 0, 6, 0, 2, (_, _, _) => Stone);
        f.Clear(2, 0, 0);
        f.Clear(2, 1, 0);
        f.Doorstep(2, 0);
        foreach (var (x, z) in ((int, int)[])[(4, 0), (0, 2), (0, 4), (5, 5), (2, 6), (3, 6)]) f.Cube(x, 1, z, Glass);

        // The upper floor, a block out over the front, on brackets.
        for (int x = 0; x <= 5; x++) f.Corbel(x, 2, -1, Planks, 1);
        f.Fill(0, 5, 3, 3, -1, 6, Planks);
        f.Walls(0, 5, -1, 6, 4, 6, (x, z, level) =>
            level == 6 || (x is 0 or 5 && z is -1 or 3 or 6) ? Planks : Plaster);
        foreach (int x in (int[])[1, 2, 3, 4]) f.Cube(x, 5, -1, Glass);
        foreach (int x in (int[])[0, 5])
        foreach (int z in (int[])[1, 5])
            f.Cube(x, 5, z, Glass);

        f.Gable(ridgeAlongX: false, -1, 6, -2, 7, 7, Tile);
        foreach (int z in (int[])[-1, 6]) f.GableWall(ridgeAlongX: false, -1, 6, z, 7, Plaster);
        f.Cube(2, 7, -1, Glass);
        f.Cube(3, 7, -1, Glass);

        // The stair up, along the side wall, through an opening in the floor.
        for (int i = 0; i <= 3; i++)
        {
            f.Clear(4, 3, 1 + i);
            f.Stair(4, i, 1 + i, Planks, 1);
        }
        f.Corbel(1, 0, 4, Planks, 2); // a table downstairs
        f.Slab(1, 4, 5, Plaster);     // a bed upstairs
        f.Slab(2, 4, 5, Tile);
        f.Post(1, 4, 0, Crystal);     // and a lamp at the window
    }

    /// <summary>
    /// The hall: a long room under a tiled roof that comes down low over a portico of posts along
    /// the front, with benches under it; a long table inside, a lamp at each end.
    /// </summary>
    private static void Hall(Frame f)
    {
        f.Foundation(0, 10, -2, 5, Stone);
        f.Fill(0, 10, -1, -1, -2, -1, Stone);
        f.Fill(0, 10, -1, -1, 0, 5, Planks);
        f.Walls(0, 10, 0, 5, 0, 3, (x, z, level) =>
            level == 3 || (x is 0 or 3 or 7 or 10 && z is 0 or 5) ? Planks : level == 0 ? Stone : Plaster);
        f.Clear(5, 0, 0);
        f.Clear(5, 1, 0);
        foreach (int x in (int[])[1, 9])
        {
            f.Cube(x, 1, 0, Glass);
            f.Cube(x, 2, 0, Glass);
        }
        foreach (var (x, z) in ((int, int)[])[(4, 0), (6, 0), (0, 2), (0, 3), (10, 2), (10, 3)]) f.Cube(x, 2, z, Glass);
        foreach (int x in (int[])[2, 5, 8])
        {
            f.Cube(x, 1, 5, Glass);
            f.Cube(x, 2, 5, Glass);
        }

        // The roof: its front slope goes on a row lower, onto the posts of the portico.
        f.Gable(ridgeAlongX: true, -1, 6, -1, 11, 4, Tile, lower: 1);
        foreach (int x in (int[])[0, 10])
        {
            f.GableWall(ridgeAlongX: true, -1, 6, x, 4, Planks);
            f.Cube(x, 4, 2, Glass);
            f.Cube(x, 4, 3, Glass);
        }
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

    /// <summary>A hut: one room under a hipped roof.</summary>
    private static void Hut(Frame f)
    {
        f.Foundation(0, 4, 0, 4, Stone);
        f.Fill(0, 4, -1, -1, 0, 4, Planks);
        f.Walls(0, 4, 0, 4, 0, 2, (x, z, level) =>
            x is 0 or 4 && z is 0 or 4 ? Planks : Plaster);
        f.Clear(2, 0, 0);
        f.Clear(2, 1, 0);
        f.Doorstep(2, 0);
        foreach (var (x, z) in ((int, int)[])[(0, 2), (4, 2), (2, 4)]) f.Cube(x, 1, z, Glass);
        int peak = f.Hip(-1, 5, -1, 5, 2, Planks);
        f.Post(2, peak, 2, Stone, raised: true);
        f.Slab(3, 0, 3, Plaster); // a bed
        f.Slab(3, 0, 2, Tile);
    }

    /// <summary>The gate: two stone piers, an arch on corbels, a little tiled roof along it.</summary>
    private static void Gate(Frame f)
    {
        foreach (int x in (int[])[0, 4])
        {
            f.Foundation(x, x, 0, 0, Stone);
            for (int level = -1; level <= 2; level++) f.Cube(x, level, 0, Stone);
        }
        f.Corbel(1, 2, 0, Stone, 2);
        f.Corbel(3, 2, 0, Stone, 0);
        f.Fill(0, 4, 3, 3, 0, 0, Stone);
        for (int x = -1; x <= 5; x++)
        {
            f.Stair(x, 3, -1, Planks, 1);
            f.Stair(x, 3, 1, Planks, 3);
            f.Slab(x, 4, 0, Planks);
        }
    }

    /// <summary>A lantern: a crystal on a post, under a tile.</summary>
    private static void Lantern(Frame f)
    {
        f.Foundation(0, 0, 0, 0, Stone);
        f.Cube(0, -1, 0, Stone);
        f.Post(0, 0, 0, Planks);
        f.Post(0, 1, 0, Planks);
        f.Cube(0, 2, 0, Crystal);
        f.Slab(0, 3, 0, Tile);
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
                Put(x, -n - 1, z - n, Stone, new BlockForm(BlockShape.Slab));
                Down(x, z - n, -n - 3, Stone);
            }
        }

        /// <summary>
        /// A pitched roof of stairs over the span a0..a1 (eaves included), b0..b1 long, its eaves a
        /// level under <paramref name="level"/> (the first above the walls): the two slopes rise a
        /// block a row until they meet (in a ridge of slabs, if a row is left between them). With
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
                        Stair(x, level - 1 + k, z, roof, ridgeAlongX ? 1 : 0);
                        if (k >= 0) Stair(x2, level - 1 + k, z2, roof, ridgeAlongX ? 3 : 2);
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
        /// A hipped roof: rings of stairs rising a block a ring toward the middle, closed by slabs.
        /// Returns the level of those slabs (a finial stands on them, raised).
        /// </summary>
        public int Hip(int x0, int x1, int z0, int z1, int level, Resource roof)
        {
            for (; ; x0++, x1--, z0++, z1--, level++)
            {
                bool cap = x0 >= x1 || z0 >= z1;
                for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (cap) Slab(x, level, z, roof);
                    else if (x == x0 || x == x1 || z == z0 || z == z1) Stair(x, level, z, roof, x == x0 ? 0 : x == x1 ? 2 : z == z0 ? 1 : 3);
                }
                if (cap) return level;
            }
        }
    }
}
