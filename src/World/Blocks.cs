using System.Numerics;

namespace Alone.World;

/// <summary>
/// A block's place: the 1 m column (X, Z) and the height of its bottom in steps of
/// <see cref="Blocks.Step"/> (0.5 m, the terrain's layers), so a block set on the ground always sits on it.
/// </summary>
public readonly record struct BlockPos(int X, int Y, int Z)
{
    public float Bottom => Y * Blocks.Step;
    public float Top => Bottom + Blocks.Size;
    public Vector3 Center => new(X + 0.5f, Bottom + Blocks.Size / 2, Z + 0.5f);
}

/// <summary>
/// The shapes a block of any material comes in: the whole cube, its lower half, a stair of two
/// steps, a corbel (a stair upside down: a slab on top with half a block under one side, for
/// brackets, arches, eaves, benches), a post (a pillar half a metre thick in the middle of the cell),
/// a pane (a wall a quarter of a metre thin through the middle of the cell: windows, shutters,
/// the filling of a timber frame, set back from its posts), a beam (half a metre square, across
/// the top of the cell: ceilings, lintels), a wedge (a slope half a metre thick rising a block in
/// a block, hollow underneath: a roof's pitch), a wedge corner (where two pitches meet at the corner of a hipped roof)
/// and a floor (a paving slab <see cref="Blocks.FloorThickness"/> thick on the ground: laid by itself where a block
/// standing on the ground is broken, see <see cref="Blocks.Pave"/>).
/// </summary>
public enum BlockShape { Cube, Slab, Stair, Corbel, Post, Pane, Beam, Wedge, WedgeCorner, Floor }

/// <summary>
/// A block's shape and the way it is turned (<see cref="Facing"/>: 0 +x, 1 +z, 2 −x, 3 −z: the
/// side of a stair's high step, of a corbel's bracket, of a wedge's high edge; a wedge corner rises
/// toward its facing and the next; a pane or a beam runs along x when it is even, along z when odd).
/// Every shape is one or two boxes in the block's 1 m cell (<see cref="Boxes"/>): what is stood
/// on, bumped into and aimed at all go by those boxes (a wedge counts as a stair, its corner as a
/// slab), and so does what is drawn, but for the slopes. A slab is one step tall, so it also sits
/// in the upper half of a cell (a step up).
/// </summary>
public readonly record struct BlockForm(BlockShape Shape, int Facing = 0)
{
    /// <summary>How many steps of its column the block takes up.</summary>
    public int Steps => Shape is BlockShape.Slab or BlockShape.Floor ? 1 : Blocks.Tall;

    /// <summary>Whether the shape is turned one way or another (<see cref="Facing"/> counts).</summary>
    public bool Turns => Shape is not (BlockShape.Cube or BlockShape.Slab or BlockShape.Post or BlockShape.Floor);

    /// <summary>Whether the whole top (bottom) of the block's cell is covered: what sits right on it (hangs right under it) hides its face there.</summary>
    public bool FullTop => Shape is BlockShape.Cube or BlockShape.Slab or BlockShape.Corbel;
    public bool FullBottom => Shape is BlockShape.Cube or BlockShape.Slab or BlockShape.Stair or BlockShape.Floor;

    /// <summary>Whether the block wholly fills its <paramref name="step"/> (0 the lower, 1 the upper) on the side of its cell looking toward (dx, dz).</summary>
    public bool FillsSide(int step, int dx, int dz) => Shape switch
    {
        BlockShape.Cube or BlockShape.Slab => true,
        BlockShape.Stair => step == 0 || Toward(Facing) == (dx, dz),
        BlockShape.Corbel => step == 1 || Toward(Facing) == (dx, dz),
        BlockShape.Wedge => step == 1 && Toward(Facing) == (dx, dz),
        _ => false,
    };

    /// <summary>The direction a facing points to, in columns.</summary>
    public static (int X, int Z) Toward(int facing) => (facing & 3) switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };

    /// <summary>The facing nearest a direction on the ground.</summary>
    public static int FacingOf(float x, float z) => MathF.Abs(x) >= MathF.Abs(z) ? (x >= 0 ? 0 : 2) : (z >= 0 ? 1 : 3);

    /// <summary>The block's boxes in the world (one or two: <paramref name="into"/> holds two); returns how many.</summary>
    public int Boxes(BlockPos p, Span<Box> into)
    {
        float x = p.X, y = p.Bottom, z = p.Z;
        if (Shape == BlockShape.Cube)
        {
            into[0] = new Box(new Vector3(x, y, z), new Vector3(x + 1, y + Blocks.Size, z + 1));
            return 1;
        }
        if (Shape == BlockShape.Floor)
        {
            into[0] = new Box(new Vector3(x, y, z), new Vector3(x + 1, y + Blocks.FloorThickness, z + 1));
            return 1;
        }
        if (Shape == BlockShape.Post)
        {
            into[0] = new Box(new Vector3(x + 0.25f, y, z + 0.25f), new Vector3(x + 0.75f, y + Blocks.Size, z + 0.75f));
            return 1;
        }
        bool alongX = (Facing & 1) == 0;
        if (Shape == BlockShape.Pane)
        {
            var thin = alongX ? new Vector3(0f, 0f, 0.375f) : new Vector3(0.375f, 0f, 0f);
            into[0] = new Box(new Vector3(x, y, z) + thin, new Vector3(x + 1, y + Blocks.Size, z + 1) - thin);
            return 1;
        }
        if (Shape == BlockShape.Beam)
        {
            var narrow = alongX ? new Vector3(0f, 0f, 0.25f) : new Vector3(0.25f, 0f, 0f);
            into[0] = new Box(new Vector3(x, y + Blocks.Step, z) + narrow, new Vector3(x + 1, y + Blocks.Size, z + 1) - narrow);
            return 1;
        }
        // The slab: a stair's low step (a wedge's lower half), or a corbel's top.
        float slab = Shape == BlockShape.Corbel ? y + Blocks.Step : y, half = Shape == BlockShape.Corbel ? y : y + Blocks.Step;
        into[0] = new Box(new Vector3(x, slab, z), new Vector3(x + 1, slab + Blocks.Step, z + 1));
        if (Shape is BlockShape.Slab or BlockShape.WedgeCorner) return 1;
        var (dx, dz) = Toward(Facing);
        // (A wedge is half a metre thick, hollow under its high side: only the low half of its lower step is there.)
        if (Shape == BlockShape.Wedge)
            into[0] = new Box(new Vector3(x + MathF.Max(-dx, 0) * 0.5f, y, z + MathF.Max(-dz, 0) * 0.5f),
                new Vector3(x + MathF.Max(-dx, 0) * 0.5f + (dx != 0 ? 0.5f : 1f), y + Blocks.Step, z + MathF.Max(-dz, 0) * 0.5f + (dz != 0 ? 0.5f : 1f)));
        // The half block (a stair's high step, a corbel's bracket): the half of the cell on the facing's side.
        var min = new Vector3(x + MathF.Max(dx, 0) * 0.5f, half, z + MathF.Max(dz, 0) * 0.5f);
        into[1] = new Box(min, min + new Vector3(dx != 0 ? 0.5f : 1f, Blocks.Step, dz != 0 ? 0.5f : 1f));
        return 2;
    }
}

public readonly record struct BlockSave(Resource Resource, int X, int Y, int Z, BlockShape Shape = BlockShape.Cube, int Facing = 0);

/// <summary>A 1 m column of torn-up or planted grass (<see cref="At"/>: when it was planted, Unix ms).</summary>
public readonly record struct ColumnSave(int X, int Z, long At);

/// <summary>A block of a rock spire the player dug out: it is not laid again.</summary>
public readonly record struct DugSave(int X, int Y, int Z);

/// <summary>Where the view ray meets a block: which, where, and the face's outward normal.</summary>
public readonly record struct BlockHit(BlockPos Block, Vector3 Point, Vector3 Normal, float Distance, Box Box = default); // (Box: the piece of the block that was met; Normal says which of its faces)

/// <summary>Where the next block would go (on the face or the ground aimed at), and why it cannot, if it cannot.</summary>
public readonly record struct BlockPlan(BlockPos Position, Vector3 Normal, string? Problem, BlockForm Form = default)
{
    public bool Valid => Problem is null;
}

/// <summary>
/// What the player builds: 1 m blocks of wood, stone or crystal, placed like in Minecraft on the face
/// aimed at, whole or in another shape (<see cref="BlockForm"/>: slabs, stairs, corbels, posts). Answers what the player and the falling cubes stand on (<see cref="GroundBelow"/>), what
/// stops the player sideways and overhead (<see cref="ResolveCollision"/>), what the view ray meets
/// (<see cref="Raycast"/>), where the next block goes (<see cref="Plan"/>), where the grass has been
/// cleared around the blocks and how far it has grown back (<see cref="GrassGrowth"/>), and what is
/// under a roof, where nothing from outside gets (<see cref="Indoors"/>).
/// The rock spires are natural stone blocks too (<see cref="UpdateSpires"/>): laid within
/// <see cref="SpireRadius"/> of the player, solid through, all on one 1 m grid, and dug like any
/// block; only the blocks dug out of them are saved. Veins of glass and of glowing crystal wind
/// through them (<see cref="VeinAt"/>): the only place those materials are found.
/// </summary>
public sealed class Blocks
{
    public const float Size = 1f;
    public const float Step = TerrainField.LayerHeight; // 0.5 m
    public const int Tall = 2;                          // a block is two steps tall
    public const float FloorThickness = 0.06f;          // a paving slab (BlockShape.Floor)
    public const int ChunkSize = 16;                     // columns per side of a mesh chunk
    public const float RegrowSeconds = 90f;              // how long the grass takes to grow back
    public const float SpireRadius = 600f;               // rock spires are laid as blocks within this
    private const float SpireForget = 700f;              // and taken away beyond this

    private readonly TerrainField _terrain;
    private readonly Dictionary<BlockPos, Resource> _blocks = new();
    private readonly Dictionary<(int X, int Z), List<int>> _columns = new(); // bottoms (in steps) of the blocks in each column
    private readonly HashSet<(int X, int Z)> _dirty = new();                 // chunks to remesh
    private readonly HashSet<BlockPos> _crystals = new();                    // the crystal blocks (the lights)
    private readonly Dictionary<BlockPos, BlockForm> _forms = new();         // the blocks that are not whole cubes

    // The rock spires: their natural blocks, those dug out of them (never laid again), the blocks
    // each spire laid (by its centre), the ground under each column (cached: noise is slow), the
    // columns holding blocks the player placed, and where the spires were last looked for.
    private readonly HashSet<BlockPos> _natural = new();
    private readonly Dictionary<BlockPos, Resource> _veins = new(); // the natural blocks holding glass or crystal
    private readonly HashSet<BlockPos> _dug = new();
    private readonly Dictionary<(float X, float Z), List<BlockPos>> _spires = new();
    private readonly Dictionary<(int X, int Z), float> _ground = new();
    private readonly Dictionary<(int X, int Z), int> _placed = new();
    private Vector2? _spiresCheckedAt;

    // Columns cleared of grass and flowers (under and around blocks near the ground), and those growing
    // back since when (ms). Read by the grass and flower builders on worker threads: replaced whole.
    private volatile HashSet<(int X, int Z)> _cleared = new();
    private volatile Dictionary<(int X, int Z), long> _regrowing = new();
    private long _nextRegrowTick;

    // The meadows the player tore up (no grass ever grows there again, unless planted) and the
    // columns planted with tufts (when, in Unix ms: they keep growing while the game is closed).
    // Read by the grass builders on worker threads: replaced whole.
    private volatile HashSet<(int X, int Z)> _torn = new();
    private volatile Dictionary<(int X, int Z), long> _planted = new();
    private readonly HashSet<(int X, int Z)> _plantedGrowing = new(); // planted, not grown yet (main thread)
    public const float PlantGrowSeconds = 120f; // a planted tuft grows from small to full in this long

    private static long UnixNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public Blocks(TerrainField terrain) => _terrain = terrain;

    /// <summary>Changes whenever a block is added or removed.</summary>
    public int Version { get; private set; }

    /// <summary>Changes whenever grass is planted or torn up (see <see cref="Plantings"/>).</summary>
    public int PlantingsVersion { get; private set; }

    // Just sown, the ground looks watered for WetSeconds, then dries by DrySeconds.
    private const float WetSeconds = 3f, DrySeconds = 9f;

    /// <summary>Whether some sown ground is still wet (see <see cref="Plantings"/>).</summary>
    public bool GroundDrying
    {
        get
        {
            long now = UnixNow, planted = now - (long)(DrySeconds * 1000);
            var all = _planted;
            return _plantedGrowing.Any(c => all.TryGetValue(c, out long at) && at > planted) || _watered.Values.Any(at => at > planted);
        }
    }

    // Ground watered by other seeds than the grass's (reed seeds: see Water), when (Unix ms); main thread.
    private readonly Dictionary<(int X, int Z), long> _watered = new();

    /// <summary>Makes some columns look watered, as just sown, without planting grass in them (reed seeds land there).</summary>
    public void Water(IEnumerable<(int X, int Z)> columns)
    {
        long now = UnixNow, dry = now - (long)(DrySeconds * 1000);
        foreach (var column in _watered.Where(w => w.Value < dry).Select(w => w.Key).ToList()) _watered.Remove(column);
        foreach (var column in columns) _watered[column] = now;
        PlantingsVersion++;
    }

    /// <summary>How wet the ground of each sown column looks: dark as if watered just after sowing, soon dry.</summary>
    public IEnumerable<((int X, int Z) Column, float Wet)> Plantings()
    {
        long now = UnixNow;
        float Wet(long at) => 1f - SmoothStep(WetSeconds, DrySeconds, (now - at) / 1000f);
        return _planted.Select(p => (p.Key, Wet(p.Value)))
            .Concat(_watered.Select(w => (w.Key, Wet(w.Value))));
    }

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public int Count => _blocks.Count;

    public IEnumerable<KeyValuePair<BlockPos, Resource>> All => _blocks;

    public Resource? At(BlockPos p) => _blocks.TryGetValue(p, out var r) ? r : null;

    /// <summary>The shape of the block at <paramref name="p"/> (a whole cube, if nothing else was placed there).</summary>
    public BlockForm FormAt(BlockPos p) => _forms.Count > 0 && _forms.TryGetValue(p, out var form) ? form : default;

    /// <summary>The boxes a block is made of (one, or two for a stair), into <paramref name="into"/> (room for two); how many.</summary>
    public int BoxesOf(BlockPos at, Span<Box> into) => BoxesAt(at.X, at.Y, at.Z, into);

    private int BoxesAt(int x, int y, int z, Span<Box> into) => FormAt(new BlockPos(x, y, z)).Boxes(new BlockPos(x, y, z), into);

    /// <summary>
    /// What wholly fills the half-metre slice at <paramref name="step"/> of a column where it meets
    /// the cell's side looking toward (<paramref name="dx"/>, <paramref name="dz"/>), or null: the
    /// face of a neighbour against it is hidden (<see cref="BlockForm.FillsSide"/>).
    /// </summary>
    public Resource? SideFill(int x, int step, int z, int dx, int dz)
    {
        var at = new BlockPos(x, step, z);
        if (_blocks.TryGetValue(at, out var r)) return FormAt(at).FillsSide(0, dx, dz) ? r : null;
        var below = new BlockPos(x, step - 1, z);
        if (!_blocks.TryGetValue(below, out r)) return null;
        var form = FormAt(below);
        return form.Steps == Tall && form.FillsSide(1, dx, dz) ? r : null;
    }

    /// <summary>What wholly covers the underside of a block at <paramref name="p"/> (the full top of the block right under it), or null.</summary>
    public Resource? Under(BlockPos p)
    {
        var tall = p with { Y = p.Y - Tall };
        if (_blocks.TryGetValue(tall, out var r)) return FormAt(tall) is { Steps: Tall, FullTop: true } ? r : null;
        var slab = p with { Y = p.Y - 1 };
        return _blocks.TryGetValue(slab, out r) && FormAt(slab).Shape == BlockShape.Slab ? r : null;
    }

    /// <summary>What wholly covers a top at <paramref name="step"/> of a column (the full bottom of the block right on it), or null.</summary>
    public Resource? Above(int x, int step, int z)
    {
        var p = new BlockPos(x, step, z);
        return _blocks.TryGetValue(p, out var r) && FormAt(p).FullBottom ? r : null;
    }

    /// <summary>The bottoms (in steps) of the blocks in a column, or null.</summary>
    public IReadOnlyList<int>? Column(int x, int z) => _columns.TryGetValue((x, z), out var list) ? list : null;

    public static (int X, int Z) ColumnOf(float x, float z) => ((int)MathF.Floor(x), (int)MathF.Floor(z));

    /// <summary>Raised with a column's centre when its ground gets cleared, or has grown back fully.</summary>
    public event Action<float, float>? GroundChanged;

    /// <summary>Each changed column, for grass meshes; trees still use grouped GroundChanged events.</summary>
    public event Action<float, float>? GrassChanged;

    // ---- Adding and removing -----------------------------------------------------------------

    /// <summary>Whether a block of this shape at <paramref name="p"/> would overlap one already there (by the steps of the column each takes up).</summary>
    public bool Overlaps(BlockPos p, BlockForm form = default)
    {
        if (!_columns.TryGetValue((p.X, p.Z), out var list)) return false;
        foreach (int y in list)
            if (y < p.Y + form.Steps && p.Y < y + FormAt(p with { Y = y }).Steps) return true;
        return false;
    }

    public bool Add(BlockPos p, Resource resource, BlockForm form = default)
    {
        // (A paving slab gives way to a block set on its place.)
        if (Overlaps(p, form) && form.Shape != BlockShape.Floor && _columns.TryGetValue((p.X, p.Z), out var column))
            foreach (int y in column.ToList())
                if (y < p.Y + form.Steps && p.Y < y + 1 && FormAt(p with { Y = y }).Shape == BlockShape.Floor) Remove(p with { Y = y });
        if (Overlaps(p, form)) return false;
        Insert(p, resource, form);
        _placed[(p.X, p.Z)] = _placed.GetValueOrDefault((p.X, p.Z)) + 1;
        Changed(p);
        return true;
    }

    /// <summary>Takes a block away (a natural one is remembered as dug). Returns what it gives: nothing for glowstone.</summary>
    public Resource? Remove(BlockPos p)
    {
        if (Delete(p) is not { } resource) return null;
        if (_glowstones.Remove(p))
        {
            _natural.Remove(p);
            _dug.Add(p);
            Changed(p);
            return null;
        }
        if (_natural.Remove(p))
        {
            _dug.Add(p);
            if (_veins.Remove(p, out var ore)) resource = ore; // a vein gives its mineral
        }
        else if (_placed.TryGetValue((p.X, p.Z), out int placed))
        {
            if (placed <= 1) _placed.Remove((p.X, p.Z));
            else _placed[(p.X, p.Z)] = placed - 1;
        }
        Changed(p);
        return resource;
    }

    /// <summary>
    /// After a block is broken digging ahead: if it stood on the ground (its bottom at or under
    /// the terrain's top there, its top over it) or on the rock of a spire, a paving slab of
    /// <see cref="Resource.Flagstone"/> is laid where it stood, so that what is dug is floored at
    /// once (the user's idea, 14 October 2026). A slab breaks in a couple of blows and gives
    /// nothing back; none is laid where a slab was. Returns where it was laid.
    /// </summary>
    public BlockPos? Pave(BlockPos broken, BlockForm brokenForm)
    {
        if (brokenForm.Shape == BlockShape.Floor) return null;
        var form = new BlockForm(BlockShape.Floor);
        var under = broken with { Y = broken.Y - Tall };
        if (_natural.Contains(under) && FormAt(under).FullTop)
            return Add(broken, Resource.Flagstone, form) ? broken : null;
        float ground = GroundAt(broken.X, broken.Z);
        if (broken.Bottom > ground + 0.01f || broken.Top <= ground) return null;
        int step = (int)MathF.Round(ground / Step);
        if (MathF.Abs(step * Step - ground) > 0.02f) return null;
        var at = new BlockPos(broken.X, step, broken.Z);
        return Add(at, Resource.Flagstone, form) ? at : null;
    }

    /// <summary>Whether a block belongs to a rock spire.</summary>
    public bool IsNatural(BlockPos p) => _natural.Contains(p);

    /// <summary>The mineral a spire's block holds (glass or crystal), if it is part of a vein.</summary>
    public Resource? VeinAt(BlockPos p) => _veins.TryGetValue(p, out var r) ? r : null;

    private void Insert(BlockPos p, Resource resource, BlockForm form = default)
    {
        _blocks[p] = resource;
        if (form.Shape != BlockShape.Cube) _forms[p] = form with { Facing = form.Turns ? form.Facing & 3 : 0 };
        if (resource == Resource.Crystal) _crystals.Add(p);
        if (!_columns.TryGetValue((p.X, p.Z), out var list)) _columns[(p.X, p.Z)] = list = new List<int>();
        list.Add(p.Y);
    }

    private Resource? Delete(BlockPos p)
    {
        if (!_blocks.Remove(p, out var resource)) return null;
        _crystals.Remove(p);
        _forms.Remove(p);
        if (_columns.TryGetValue((p.X, p.Z), out var list))
        {
            list.Remove(p.Y);
            if (list.Count == 0) _columns.Remove((p.X, p.Z));
        }
        return resource;
    }

    /// <summary>The ground (terrain tile top) under a column, cached. Main thread only.</summary>
    public float GroundAt(int x, int z)
    {
        if (!_ground.TryGetValue((x, z), out float ground))
            _ground[(x, z)] = ground = _terrain.Height(x + 0.5f, z + 0.5f);
        return ground;
    }

    // ---- The rock spires -----------------------------------------------------------------------

    /// <summary>
    /// Lays the rock spires near the camera as natural stone blocks, and takes away those left far
    /// behind. Every column of a spire is a solid stack from the 1 m level at or just under its
    /// ground up to the spire's height there, so all its blocks line up and hide each other's faces.
    /// </summary>
    public void UpdateSpires(Vector3 camera)
    {
        var at = new Vector2(camera.X, camera.Z);
        if (_spiresCheckedAt is { } last && Vector2.Distance(last, at) < 16f) return;
        _spiresCheckedAt = at;
        bool changed = false;

        foreach (var key in _spires.Keys.ToList())
        {
            if (Vector2.Distance(new Vector2(key.X, key.Z), at) < SpireForget) continue;
            foreach (var p in _spires[key])
                if (_natural.Remove(p) && Delete(p) is not null) MarkDirty(p);
            foreach (var p in _spires[key]) _veins.Remove(p);
            _spires.Remove(key);
            changed = true;
        }

        foreach (var spire in _terrain.SpiresNear(at.X, at.Y, SpireRadius))
        {
            if (_spires.ContainsKey((spire.X, spire.Z))) continue;
            var laid = new List<BlockPos>();
            for (int z = (int)MathF.Floor(spire.Z - spire.Reach); z <= (int)MathF.Ceiling(spire.Z + spire.Reach); z++)
            for (int x = (int)MathF.Floor(spire.X - spire.Reach); x <= (int)MathF.Ceiling(spire.X + spire.Reach); x++)
            {
                float rise = _terrain.SpireHeight(x + 0.5f, z + 0.5f);
                if (rise < Size / 2) continue;
                float ground = GroundAt(x, z);
                int bottom = (int)MathF.Floor(ground / Size);
                int count = (int)MathF.Round(ground + rise - bottom * Size);
                for (int k = 0; k < count; k++)
                {
                    var p = new BlockPos(x, (bottom + k) * Tall, z);
                    if (_dug.Contains(p) || Overlaps(p)) continue;
                    Insert(p, Resource.Stone);
                    _natural.Add(p);
                    if (Vein(p) is { } ore) _veins[p] = ore;
                    laid.Add(p);
                }
            }
            foreach (var p in laid) MarkDirty(p);
            _spires[(spire.X, spire.Z)] = laid;
            changed = true;
        }
        if (UpdateOutcrops(at)) changed = true;
        if (changed) Version++;
    }

    // ---- Glowstone outcrops on the lake and sea floors ------------------------------------------

    // In about one cell of OutcropCell metres in OutcropChance, where the water is at least
    // OutcropMinDepth deep, a small cluster of glowstone rises from the floor: a few columns, the
    // middle one tallest, always OutcropClearance under the surface. Glowstone is found only
    // there: dark rock split by glowing cracks, cyan, pink or gold (GlowstoneColors, one to each
    // cluster), lighting the water round it (Lights). It is no material: broken, it is gone for
    // good (Remove gives nothing; it is remembered as dug). Laid within OutcropRadius, taken away
    // beyond OutcropForget.
    private const float OutcropCell = 14f, OutcropChance = 0.35f, OutcropMinDepth = 4f, OutcropClearance = 2.5f;
    private const float OutcropRadius = 160f, OutcropForget = 200f;
    private readonly Dictionary<(int X, int Z), List<BlockPos>> _outcrops = new();
    private readonly Dictionary<BlockPos, int> _glowstones = new(); // and its colour (GlowstoneColors)

    public static readonly Vector3[] GlowstoneColors = [new(0.3f, 0.9f, 1.0f), new(1.0f, 0.4f, 0.8f), new(1.0f, 0.75f, 0.3f)];

    /// <summary>The colour of a glowstone block (an index into <see cref="GlowstoneColors"/>), or null if it is none.</summary>
    public int? GlowstoneAt(BlockPos p) => _glowstones.TryGetValue(p, out int c) ? c : null;

    private bool UpdateOutcrops(Vector2 at)
    {
        bool changed = false;
        foreach (var key in _outcrops.Keys.ToList())
        {
            if (Vector2.Distance(new Vector2((key.X + 0.5f) * OutcropCell, (key.Z + 0.5f) * OutcropCell), at) < OutcropForget) continue;
            foreach (var p in _outcrops[key])
                if (_natural.Remove(p) && Delete(p) is not null) MarkDirty(p);
            foreach (var p in _outcrops[key]) _glowstones.Remove(p);
            _outcrops.Remove(key);
            changed = true;
        }

        int reach = (int)MathF.Ceiling(OutcropRadius / OutcropCell);
        int cx = (int)MathF.Floor(at.X / OutcropCell), cz = (int)MathF.Floor(at.Y / OutcropCell);
        ReadOnlySpan<(int X, int Z)> around = [(0, 0), (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1)];
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            var key = (cx + dx, cz + dz);
            if (_outcrops.ContainsKey(key)) continue;
            var center = new Vector2((key.Item1 + 0.5f) * OutcropCell, (key.Item2 + 0.5f) * OutcropCell);
            if (Vector2.Distance(center, at) > OutcropRadius) continue;
            var laid = new List<BlockPos>();
            _outcrops[key] = laid;
            if (Hash(key.Item1, key.Item2, 1) > OutcropChance) continue;
            int x0 = (int)MathF.Floor(key.Item1 * OutcropCell + 3 + Hash(key.Item1, key.Item2, 2) * (OutcropCell - 6));
            int z0 = (int)MathF.Floor(key.Item2 * OutcropCell + 3 + Hash(key.Item1, key.Item2, 3) * (OutcropCell - 6));
            if (TerrainField.WaterLevel - GroundAt(x0, z0) < OutcropMinDepth) continue;
            int columns = 2 + (int)(Hash(key.Item1, key.Item2, 4) * 5); // 2 to 6
            int color = (int)(Hash(key.Item1, key.Item2, 7) * GlowstoneColors.Length);
            int tallest = 1 + (int)(Hash(key.Item1, key.Item2, 5) * 3);  // 1 to 3 blocks
            for (int c = 0; c < columns; c++)
            {
                int x = x0 + around[c].X, z = z0 + around[c].Z;
                float ground = GroundAt(x, z);
                int bottom = (int)MathF.Floor(ground / Size);
                // Blocks wholly under the water, with room above.
                int room = (int)MathF.Floor((TerrainField.WaterLevel - OutcropClearance - bottom * Size) / Size);
                int count = Math.Min(c == 0 ? tallest : Math.Max(1, tallest - 1 - (int)(Hash(x, z, 6) * 2)), room);
                for (int k = 0; k < count; k++)
                {
                    var p = new BlockPos(x, (bottom + k) * Tall, z);
                    if (_dug.Contains(p) || Overlaps(p)) continue;
                    Insert(p, Resource.Stone);
                    _natural.Add(p);
                    _glowstones[p] = color;
                    laid.Add(p);
                }
            }
            foreach (var p in laid) MarkDirty(p);
            if (laid.Count > 0) changed = true;
        }
        return changed;
    }

    private static float Hash(int x, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65536f;
        }
    }

    // Veins: thin sheets winding through the rock where a 3D noise crosses zero, broken into patches
    // by a second noise; crystal veins are thinner and rarer than glass ones, and win where they cross.
    private const float VeinScale = 0.11f;                      // per metre: sheets a few metres apart
    private const float GlassVeinWidth = 0.09f, CrystalVeinWidth = 0.02f;

    private static Resource? Vein(BlockPos p)
    {
        float x = p.X + 0.5f, y = p.Bottom + Size / 2, z = p.Z + 0.5f;
        bool Sheet(int seed, float width, float patches) =>
            MathF.Abs(ValueNoise(x * VeinScale, y * VeinScale, z * VeinScale, seed)) < width
            && ValueNoise(x * 0.05f, y * 0.05f, z * 0.05f, seed + 1) > patches;
        if (Sheet(71, CrystalVeinWidth, 0.25f)) return Resource.Crystal;
        if (Sheet(37, GlassVeinWidth, -0.2f)) return Resource.Glass;
        return null;
    }

    // Smooth 3D value noise in [-1, 1].
    private static float ValueNoise(float x, float y, float z, int seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y), z0 = (int)MathF.Floor(z);
        float fx = x - x0, fy = y - y0, fz = z - z0;
        fx *= fx * (3 - 2 * fx);
        fy *= fy * (3 - 2 * fy);
        fz *= fz * (3 - 2 * fz);
        float Corner(int i, int j, int k)
        {
            unchecked
            {
                uint h = (uint)((x0 + i) * 374761393 + (y0 + j) * 668265263 + (z0 + k) * 1274126177 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 32767.5f - 1f;
            }
        }
        float Lerp(float a, float b, float t) => a + (b - a) * t;
        return Lerp(
            Lerp(Lerp(Corner(0, 0, 0), Corner(1, 0, 0), fx), Lerp(Corner(0, 1, 0), Corner(1, 1, 0), fx), fy),
            Lerp(Lerp(Corner(0, 0, 1), Corner(1, 0, 1), fx), Lerp(Corner(0, 1, 1), Corner(1, 1, 1), fx), fy), fz);
    }

    /// <summary>Whether the spire centred at <paramref name="key"/> is laid as blocks now.</summary>
    public bool SpireLaid((float X, float Z) key) => _spires.ContainsKey(key);

    /// <summary>The blocks dug out of a spire (a copy, for a worker thread).</summary>
    public HashSet<BlockPos> DugIn(TerrainField.Spire spire) =>
        _dug.Where(p => MathF.Abs(p.X + 0.5f - spire.X) <= spire.Reach + 1 && MathF.Abs(p.Z + 0.5f - spire.Z) <= spire.Reach + 1).ToHashSet();

    /// <summary>
    /// A spire's natural blocks as <see cref="UpdateSpires"/> lays them, without those in
    /// <paramref name="dug"/>, each with its vein (for the far spires, <see cref="Rendering.BlockRenderer"/>).
    /// A column two spires share goes to the taller there. Thread-safe: it reads the terrain itself,
    /// not the <see cref="GroundAt"/> cache.
    /// </summary>
    public static List<(BlockPos Position, Resource? Vein)> SpireLayout(TerrainField terrain, TerrainField.Spire spire, HashSet<BlockPos> dug)
    {
        var blocks = new List<(BlockPos, Resource?)>();
        for (int z = (int)MathF.Floor(spire.Z - spire.Reach); z <= (int)MathF.Ceiling(spire.Z + spire.Reach); z++)
        for (int x = (int)MathF.Floor(spire.X - spire.Reach); x <= (int)MathF.Ceiling(spire.X + spire.Reach); x++)
        {
            float rise = terrain.SpireHeight(x + 0.5f, z + 0.5f);
            if (rise < Size / 2 || terrain.SpireHeight(spire, x + 0.5f, z + 0.5f) < rise) continue;
            float ground = terrain.Height(x + 0.5f, z + 0.5f);
            int bottom = (int)MathF.Floor(ground / Size);
            int count = (int)MathF.Round(ground + rise - bottom * Size);
            for (int k = 0; k < count; k++)
            {
                var p = new BlockPos(x, (bottom + k) * Tall, z);
                if (!dug.Contains(p)) blocks.Add((p, Vein(p)));
            }
        }
        return blocks;
    }

    public List<DugSave> SaveDug() => _dug.Select(p => new DugSave(p.X, p.Y, p.Z)).ToList();

    /// <summary>Digs a spire's block out without a blow (a room ready for trying things out): taken away if laid, never laid if not yet.</summary>
    public void MarkDug(BlockPos p)
    {
        if (_natural.Contains(p)) Remove(p);
        else _dug.Add(p);
    }

    /// <summary>Restores what was dug out of the spires (before they are laid).</summary>
    public void LoadDug(IEnumerable<DugSave> dug)
    {
        _dug.Clear();
        foreach (var d in dug) _dug.Add(new BlockPos(d.X, d.Y, d.Z));
    }

    private void Changed(BlockPos p)
    {
        Version++;
        MarkDirty(p);
        UpdateCleared();
    }

    // The block's chunk, and its neighbours' (their faces against it appear or disappear).
    private void MarkDirty(BlockPos p)
    {
        _dirty.Add(ChunkOf(p.X - 1, p.Z - 1));
        _dirty.Add(ChunkOf(p.X + 1, p.Z - 1));
        _dirty.Add(ChunkOf(p.X - 1, p.Z + 1));
        _dirty.Add(ChunkOf(p.X + 1, p.Z + 1));
    }

    public static (int X, int Z) ChunkOf(int x, int z) => ((int)MathF.Floor(x / (float)ChunkSize), (int)MathF.Floor(z / (float)ChunkSize));

    /// <summary>The chunks whose mesh must be rebuilt since the last call.</summary>
    public List<(int X, int Z)> TakeDirtyChunks()
    {
        var chunks = _dirty.ToList();
        _dirty.Clear();
        return chunks;
    }

    /// <summary>The blocks in a chunk.</summary>
    public IEnumerable<(BlockPos Position, Resource Resource)> InChunk((int X, int Z) chunk)
    {
        for (int z = chunk.Z * ChunkSize; z < (chunk.Z + 1) * ChunkSize; z++)
        for (int x = chunk.X * ChunkSize; x < (chunk.X + 1) * ChunkSize; x++)
        {
            if (!_columns.TryGetValue((x, z), out var list)) continue;
            foreach (int y in list) yield return (new BlockPos(x, y, z), _blocks[new BlockPos(x, y, z)]);
        }
    }

    /// <summary>The blocks the player placed (the spires' are generated).</summary>
    public List<BlockSave> Save() => _blocks.Where(b => !_natural.Contains(b.Key))
        .Select(b => new BlockSave(b.Value, b.Key.X, b.Key.Y, b.Key.Z, FormAt(b.Key).Shape, FormAt(b.Key).Facing)).ToList();

    /// <summary>Replaces every block (before the world around is generated: no events).</summary>
    public void Load(IEnumerable<BlockSave> blocks)
    {
        _blocks.Clear();
        _columns.Clear();
        _crystals.Clear();
        _forms.Clear();
        _placed.Clear();
        foreach (var b in blocks)
        {
            var p = new BlockPos(b.X, b.Y, b.Z);
            var form = new BlockForm(b.Shape, b.Facing);
            if (!Enum.IsDefined(b.Resource) || !Enum.IsDefined(b.Shape) || !b.Resource.IsPlaceable() || Overlaps(p, form)) continue;
            Insert(p, b.Resource, form);
            _placed[(p.X, p.Z)] = _placed.GetValueOrDefault((p.X, p.Z)) + 1;
            _dirty.Add(ChunkOf(p.X, p.Z));
        }
        Version++;
        _cleared = ComputeCleared();
    }

    // ---- The grass around the blocks -----------------------------------------------------------

    /// <summary>How grown the grass is at (x, z): 0 where blocks cleared it, up to 1 where it is untouched. Thread-safe.</summary>
    public float GrassGrowth(float x, float z) => GrassGrowthState(x, z).Growth;

    /// <summary>Growth and its rate, sampled together by grass workers for continuous GPU growth.</summary>
    public (float Growth, float Rate) GrassGrowthState(float x, float z)
    {
        if (_terrain.SpireHeight(x, z) > 0f) return (0f, 0f);
        var column = ColumnOf(x, z);
        if (_cleared.Contains(column)) return (0f, 0f);
        if (_planted.TryGetValue(column, out long planted))
        {
            float growth = PlantedGrowth(planted);
            return (growth, growth < 1f ? 1f / PlantGrowSeconds : 0f);
        }
        if (_torn.Contains(column)) return (0f, 0f);
        if (_regrowing.TryGetValue(column, out long start))
        {
            float growth = Math.Clamp((Environment.TickCount64 - start) / (RegrowSeconds * 1000f), 0f, 1f);
            return (growth, growth < 1f ? 1f / RegrowSeconds : 0f);
        }
        return (1f, 0f);
    }

    // Small when just planted, full grown after PlantGrowSeconds.
    private static float PlantedGrowth(long plantedAt) => Math.Clamp(0.08f + (UnixNow - plantedAt) / (PlantGrowSeconds * 1000f), 0f, 1f);

    /// <summary>Whether grass was planted at (x, z). Thread-safe.</summary>
    public bool Planted(float x, float z) => _planted.ContainsKey(ColumnOf(x, z));

    /// <summary>The columns of the terrain tile containing (x, z).</summary>
    public static IEnumerable<(int X, int Z)> TileColumns(float x, float z)
    {
        int size = (int)TerrainField.TileSize;
        int x0 = (int)MathF.Floor(x / size) * size, z0 = (int)MathF.Floor(z / size) * size;
        for (int dz = 0; dz < size; dz++)
        for (int dx = 0; dx < size; dx++)
            yield return (x0 + dx, z0 + dz);
    }

    /// <summary>
    /// Tears up the grass of some columns, for good: nothing grows there again unless planted.
    /// Returns how many of them held grass (<paramref name="grassy"/>), for the seeds it gives.
    /// </summary>
    public int TearUp(IEnumerable<(int X, int Z)> columns, Func<int, int, bool> grassy)
    {
        var torn = new HashSet<(int X, int Z)>(_torn);
        var planted = new Dictionary<(int X, int Z), long>(_planted);
        var regrowing = new Dictionary<(int X, int Z), long>(_regrowing);
        var changed = new List<(int X, int Z)>();
        int withGrass = 0;
        foreach (var column in columns)
        {
            if (_cleared.Contains(column)) continue;
            if (grassy(column.X, column.Z)) withGrass++;
            torn.Add(column);
            planted.Remove(column);
            regrowing.Remove(column);
            _plantedGrowing.Remove(column);
            changed.Add(column);
        }
        if (withGrass == 0) return 0;
        (_torn, _planted, _regrowing) = (torn, planted, regrowing);
        PlantingsVersion++;
        RaiseGroundChanged(changed);
        return withGrass;
    }

    /// <summary>Whether any of some columns could be planted (see <see cref="Plant"/>).</summary>
    public bool CanPlant(IEnumerable<(int X, int Z)> columns, Func<int, int, bool> bare) =>
        columns.Any(c => !_cleared.Contains(c) && !_planted.ContainsKey(c) && bare(c.X, c.Z));

    /// <summary>Plants grass in some columns (where <paramref name="bare"/> says it has none): it starts small and grows.</summary>
    public int Plant(IEnumerable<(int X, int Z)> columns, Func<int, int, bool> bare)
    {
        var planted = new Dictionary<(int X, int Z), long>(_planted);
        var changed = new List<(int X, int Z)>();
        long now = UnixNow;
        foreach (var column in columns)
        {
            if (_cleared.Contains(column) || planted.ContainsKey(column) || !bare(column.X, column.Z)) continue;
            planted[column] = now;
            _plantedGrowing.Add(column);
            changed.Add(column);
        }
        if (changed.Count == 0) return 0;
        _planted = planted;
        PlantingsVersion++;
        _nextRegrowTick = 0;
        RaiseGroundChanged(changed);
        return changed.Count;
    }

    public List<ColumnSave> SaveTorn() => _torn.Select(c => new ColumnSave(c.X, c.Z, 0)).ToList();
    public List<ColumnSave> SavePlanted() => _planted.Select(p => new ColumnSave(p.Key.X, p.Key.Z, p.Value)).ToList();

    /// <summary>Restores the torn-up and planted grass (before the world around is generated).</summary>
    public void LoadGrass(IEnumerable<ColumnSave> torn, IEnumerable<ColumnSave> planted)
    {
        _torn = torn.Select(c => (c.X, c.Z)).ToHashSet();
        _planted = planted.ToDictionary(p => (p.X, p.Z), p => p.At);
        _plantedGrowing.Clear();
        foreach (var (column, at) in _planted)
            if (PlantedGrowth(at) < 1f) _plantedGrowing.Add(column);
        PlantingsVersion++;
    }

    // Grass receives every changed column; trees receive one notification per 32 m cell.
    private void RaiseGroundChanged(IEnumerable<(int X, int Z)> columns)
    {
        const int cell = 32;
        var changed = columns.Distinct().ToList();
        foreach (var column in changed) GrassChanged?.Invoke(column.X + 0.5f, column.Z + 0.5f);
        foreach (var column in changed.DistinctBy(c => (Math.Floor(c.X / (double)cell), Math.Floor(c.Z / (double)cell))))
            GroundChanged?.Invoke(column.X + 0.5f, column.Z + 0.5f);
    }

    /// <summary>Lets the grass grow back: now and then the columns growing are announced, those grown fully released.</summary>
    public void Update()
    {
        var regrowing = _regrowing;
        long now = Environment.TickCount64;
        if ((regrowing.Count == 0 && _plantedGrowing.Count == 0) || now < _nextRegrowTick) return;
        _nextRegrowTick = now + 2500;
        if (_plantedGrowing.Count > 0)
        {
            // Planted grass growing: shown taller now and then, and let go of once grown.
            var planted = _planted;
            var grown = _plantedGrowing.Where(c => !planted.TryGetValue(c, out long at) || PlantedGrowth(at) >= 1f).ToList();
            foreach (var column in grown) _plantedGrowing.Remove(column);
            if (grown.Count > 0) RaiseGroundChanged(grown);
        }
        var done = regrowing.Where(r => now - r.Value >= RegrowSeconds * 1000).Select(r => r.Key).ToList();
        if (done.Count > 0)
        {
            var next = new Dictionary<(int X, int Z), long>(regrowing);
            foreach (var column in done) next.Remove(column);
            _regrowing = next;
            RaiseGroundChanged(done);
        }
    }

    private void UpdateCleared()
    {
        var before = _cleared;
        var after = ComputeCleared();
        _cleared = after;
        var regrowing = new Dictionary<(int X, int Z), long>(_regrowing);
        foreach (var column in before.Where(c => !after.Contains(c))) regrowing[column] = Environment.TickCount64;
        foreach (var column in after) regrowing.Remove(column);
        _regrowing = regrowing;
        foreach (var column in before.Where(c => !after.Contains(c)).Concat(after.Where(c => !before.Contains(c))))
        {
            GrassChanged?.Invoke(column.X + 0.5f, column.Z + 0.5f);
            GroundChanged?.Invoke(column.X + 0.5f, column.Z + 0.5f);
        }
    }

    // A placed block near the ground clears its column and the ring around it, so no blade pokes
    // through it (the spires keep their footprint bare by themselves: see GrassGrowth).
    private HashSet<(int X, int Z)> ComputeCleared()
    {
        var cleared = new HashSet<(int X, int Z)>();
        foreach (var (x, z) in _placed.Keys)
        {
            float ground = GroundAt(x, z);
            if (_columns[(x, z)].Where(y => !_natural.Contains(new BlockPos(x, y, z))).Min() * Step - ground > 1.5f) continue;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                cleared.Add((x + dx, z + dz));
        }
        return cleared;
    }

    // ---- Under a roof ------------------------------------------------------------------------

    /// <summary>
    /// Whether a point is under a block (a roof, a ceiling, a bridge): butterflies, fireflies, rain,
    /// snow and lightning stay out.
    /// </summary>
    public bool Indoors(Vector3 p)
    {
        if (!_columns.TryGetValue(ColumnOf(p.X, p.Z), out var list)) return false;
        return p.Y >= _terrain.Height(p.X, p.Z) - 1f && list.Any(y => y * Step > p.Y);
    }

    /// <summary>For each column with blocks: the ground under it, less a metre, and the bottom of its highest block (under which it is indoors).</summary>
    public IEnumerable<((int X, int Z) Column, float Floor, float Ceiling)> Ceilings() =>
        _columns.Select(c => (c.Key, GroundAt(c.Key.X, c.Key.Z) - 1f, c.Value.Max() * Step));

    // ---- What the player meets ---------------------------------------------------------------

    /// <summary>Whether a point is within <paramref name="margin"/> of a block (inside it, or nearly touching it).</summary>
    public bool Near(Vector3 p, float margin)
    {
        for (int z = (int)MathF.Floor(p.Z - margin); z <= (int)MathF.Floor(p.Z + margin); z++)
        for (int x = (int)MathF.Floor(p.X - margin); x <= (int)MathF.Floor(p.X + margin); x++)
        {
            if (!_columns.TryGetValue((x, z), out var list)) continue;
            foreach (int y in list)
                if (p.Y > y * Step - margin && p.Y < y * Step + Size + margin) return true;
        }
        return false;
    }

    /// <summary>Whether a point is inside a block.</summary>
    public bool Inside(Vector3 p)
    {
        var (x, z) = ColumnOf(p.X, p.Z);
        if (!_columns.TryGetValue((x, z), out var list)) return false;
        Span<Box> boxes = stackalloc Box[2];
        foreach (int y in list)
        {
            if (p.Y < y * Step || p.Y >= y * Step + Size) continue;
            int count = BoxesAt(x, y, z, boxes);
            for (int i = 0; i < count; i++)
                if (p.X >= boxes[i].Min.X && p.X < boxes[i].Max.X && p.Y >= boxes[i].Min.Y && p.Y < boxes[i].Max.Y
                    && p.Z >= boxes[i].Min.Z && p.Z < boxes[i].Max.Z) return true;
        }
        return false;
    }

    /// <summary>Whether an axis-aligned body overlaps a solid block; touching faces are allowed.</summary>
    public bool Overlaps(Vector3 min, Vector3 max)
    {
        Span<Box> boxes = stackalloc Box[2];
        for (int z = (int)MathF.Floor(min.Z); z < (int)MathF.Ceiling(max.Z); z++)
        for (int x = (int)MathF.Floor(min.X); x < (int)MathF.Ceiling(max.X); x++)
        {
            if (!_columns.TryGetValue((x, z), out var column)) continue;
            foreach (int y in column)
            {
                if (max.Y <= y * Step || min.Y >= y * Step + Size) continue;
                int count = BoxesAt(x, y, z, boxes);
                for (int i = 0; i < count; i++)
                    if (max.X > boxes[i].Min.X && min.X < boxes[i].Max.X && max.Y > boxes[i].Min.Y && min.Y < boxes[i].Max.Y
                        && max.Z > boxes[i].Min.Z && min.Z < boxes[i].Max.Z) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The highest top under a disc of <paramref name="radius"/> around (x, z) among the blocks'
    /// boxes whose bottom is at height <paramref name="y"/> or below:
    /// the player stands on a block while overlapping it, and blocks above the head do not count.
    /// (A stair's high step counts once the feet are on its low one: it is walked up.)
    /// </summary>
    public bool GroundBelow(float x, float z, float y, out float top, float radius = 0.2f)
    {
        top = float.MinValue;
        Span<Box> boxes = stackalloc Box[2];
        for (int cz = (int)MathF.Floor(z - radius); cz <= (int)MathF.Floor(z + radius); cz++)
        for (int cx = (int)MathF.Floor(x - radius); cx <= (int)MathF.Floor(x + radius); cx++)
        {
            if (!_columns.TryGetValue((cx, cz), out var list)) continue;
            foreach (int b in list)
            {
                if (b * Step > y) continue;
                if (_forms.Count == 0 || !_forms.ContainsKey(new BlockPos(cx, b, cz)))
                {
                    top = MathF.Max(top, b * Step + Size);
                    continue;
                }
                int count = BoxesAt(cx, b, cz, boxes);
                for (int i = 0; i < count; i++)
                    if (boxes[i].Min.Y <= y && boxes[i].Min.X <= x + radius && boxes[i].Max.X > x - radius
                        && boxes[i].Min.Z <= z + radius && boxes[i].Max.Z > z - radius) top = MathF.Max(top, boxes[i].Max.Y);
            }
        }
        return top > float.MinValue;
    }

    /// <summary>
    /// Pushes the player (feet at <paramref name="feet"/>, a cylinder <paramref name="radius"/> wide and
    /// <paramref name="height"/> tall) out of the blocks beside them, and stops them rising into a block
    /// overhead. Blocks at the feet, no higher than <paramref name="climb"/>, are the ground's business.
    /// </summary>
    public void ResolveCollision(ref Vector3 feet, ref Vector3 velocity, float radius, float height, float climb)
    {
        Span<Box> boxes = stackalloc Box[2];
        for (int cz = (int)MathF.Floor(feet.Z - radius); cz <= (int)MathF.Floor(feet.Z + radius); cz++)
        for (int cx = (int)MathF.Floor(feet.X - radius); cx <= (int)MathF.Floor(feet.X + radius); cx++)
        {
            if (!_columns.TryGetValue((cx, cz), out var list)) continue;
            foreach (int b in list)
            for (int i = 0, count = BoxesAt(cx, b, cz, boxes); i < count; i++)
            {
                var box = boxes[i];
                float bottom = box.Min.Y, top = box.Max.Y;
                if (top <= feet.Y + climb || bottom >= feet.Y + height) continue;
                float nx = Math.Clamp(feet.X, box.Min.X, box.Max.X), nz = Math.Clamp(feet.Z, box.Min.Z, box.Max.Z);
                float ox = feet.X - nx, oz = feet.Z - nz, d2 = ox * ox + oz * oz;
                if (d2 >= radius * radius) continue;
                if (velocity.Y > 0 && bottom > feet.Y + height - 0.45f)
                {
                    // Head against a block while rising: stop under it.
                    feet.Y = bottom - height;
                    velocity.Y = 0;
                    continue;
                }
                if (d2 > 1e-8f)
                {
                    float d = MathF.Sqrt(d2);
                    feet.X = nx + ox / d * radius;
                    feet.Z = nz + oz / d * radius;
                }
                else
                {
                    // Inside the box: out the nearest side.
                    float left = feet.X - box.Min.X, right = box.Max.X - feet.X, back = feet.Z - box.Min.Z, front = box.Max.Z - feet.Z;
                    float least = MathF.Min(MathF.Min(left, right), MathF.Min(back, front));
                    if (least == left) feet.X = box.Min.X - radius;
                    else if (least == right) feet.X = box.Max.X + radius;
                    else if (least == back) feet.Z = box.Min.Z - radius;
                    else feet.Z = box.Max.Z + radius;
                }
            }
        }
    }

    /// <summary>The nearest block along the ray within <paramref name="maxDistance"/>: the columns are walked in order (2D DDA).</summary>
    public BlockHit? Raycast(Vector3 origin, Vector3 direction, float maxDistance)
    {
        int x = (int)MathF.Floor(origin.X), z = (int)MathF.Floor(origin.Z);
        int stepX = direction.X > 0 ? 1 : -1, stepZ = direction.Z > 0 ? 1 : -1;
        float tDeltaX = MathF.Abs(direction.X) > 1e-6f ? MathF.Abs(1f / direction.X) : float.MaxValue;
        float tDeltaZ = MathF.Abs(direction.Z) > 1e-6f ? MathF.Abs(1f / direction.Z) : float.MaxValue;
        float tMaxX = MathF.Abs(direction.X) > 1e-6f ? ((stepX > 0 ? x + 1 - origin.X : origin.X - x) * tDeltaX) : float.MaxValue;
        float tMaxZ = MathF.Abs(direction.Z) > 1e-6f ? ((stepZ > 0 ? z + 1 - origin.Z : origin.Z - z) * tDeltaZ) : float.MaxValue;
        float entered = 0f;
        BlockHit? best = null;
        float nearest = maxDistance;
        Span<Box> boxes = stackalloc Box[2];
        while (entered <= nearest)
        {
            if (_columns.TryGetValue((x, z), out var list))
                foreach (int b in list)
                for (int i = 0, count = BoxesAt(x, b, z, boxes); i < count; i++)
                {
                    if (!RayBox(origin, direction, boxes[i], out float t, out var normal) || t > nearest) continue;
                    nearest = t;
                    best = new BlockHit(new BlockPos(x, b, z), origin + direction * t, normal, t, boxes[i]);
                }
            if (tMaxX < tMaxZ) { entered = tMaxX; tMaxX += tDeltaX; x += stepX; }
            else { entered = tMaxZ; tMaxZ += tDeltaZ; z += stepZ; }
            if (entered > maxDistance) break;
        }
        return best;
    }

    private static bool RayBox(Vector3 origin, Vector3 direction, Box box, out float t, out Vector3 normal)
    {
        float tMin = 0f, tMax = float.MaxValue;
        normal = Vector3.UnitY;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = origin[axis], d = direction[axis], lo = box.Min[axis], hi = box.Max[axis];
            if (MathF.Abs(d) < 1e-7f)
            {
                if (o < lo || o > hi) { t = 0; return false; }
                continue;
            }
            float t0 = (lo - o) / d, t1 = (hi - o) / d;
            float sign = -1f;
            if (t0 > t1) { (t0, t1) = (t1, t0); sign = 1f; }
            if (t0 > tMin)
            {
                tMin = t0;
                normal = Vector3.Zero;
                normal[axis] = sign;
            }
            tMax = MathF.Min(tMax, t1);
            if (tMin > tMax) { t = 0; return false; }
        }
        t = tMin;
        return true;
    }

    // ---- Placing -------------------------------------------------------------------------

    /// <summary>
    /// Where the next block goes: against the face of the block aimed at, or on the ground aimed at
    /// (on the terrain tile's top, so it sits on it). Not where it would overlap a block, the player
    /// (<paramref name="feet"/>, a cylinder <paramref name="radius"/> × <paramref name="height"/>),
    /// a trunk (<paramref name="trunkIn"/>, a rectangle in xz) or where it would be buried.
    /// The block is of the <paramref name="shape"/> asked for: a stair or a wedge rises away from
    /// the player (a corbel's bracket is on the far side too), a pane or a beam goes across the view; a slab against the side of a block goes in the
    /// half of the cell aimed at, low or high.
    /// </summary>
    public BlockPlan? Plan(Vector3 eye, Vector3 look, float reach, Func<Vector2, Vector2, bool> trunkIn, Vector3 feet, float radius, float height,
        BlockShape shape = BlockShape.Cube)
    {
        var form = new BlockForm(shape);
        // (A pane or a beam goes across the way one looks, like a wall or a lintel ahead.)
        if (form.Turns) form = form with { Facing = BlockForm.FacingOf(look.X, look.Z) + (shape is BlockShape.Pane or BlockShape.Beam ? 1 : 0) };
        var hit = Raycast(eye, look, reach);
        bool groundHit = _terrain.Raycast(eye, look, reach, out var ground);
        BlockPos p;
        Vector3 normal;
        if (hit is { } h && (!groundHit || h.Distance <= Vector3.Distance(eye, ground) + 0.01f))
        {
            var n = h.Normal;
            normal = n;
            int steps = FormAt(h.Block).Steps;
            // (The riser between a stair's two steps is inside its own cell: aiming at it is aiming at the stair's top.)
            bool riser = MathF.Abs(n.Y) < 0.5f && ColumnOf(h.Point.X + n.X * 0.01f, h.Point.Z + n.Z * 0.01f) == (h.Block.X, h.Block.Z);
            if (n.Y > 0.5f || riser) p = h.Block with { Y = h.Block.Y + steps };
            else if (n.Y < -0.5f) p = h.Block with { Y = h.Block.Y - form.Steps };
            else
            {
                int y = form.Steps < steps ? Math.Clamp((int)MathF.Floor(h.Point.Y / Step), h.Block.Y, h.Block.Y + steps - 1) : h.Block.Y;
                p = new BlockPos(h.Block.X + (int)MathF.Round(n.X), y, h.Block.Z + (int)MathF.Round(n.Z));
            }
        }
        else if (groundHit)
        {
            // The column aimed at (stepping back a hair, so a hit on a terrain step picks the tile in
            // front of it), on the top of its tile.
            var aimed = ground - look * 0.02f;
            var (x, z) = ColumnOf(aimed.X, aimed.Z);
            p = new BlockPos(x, (int)MathF.Round(_terrain.Height(x + 0.5f, z + 0.5f) / Step), z);
            normal = Vector3.UnitY;
        }
        else return null;

        return new BlockPlan(p, normal, Problem(p, trunkIn, feet, radius, height, form), form);
    }

    /// <summary>Why a block cannot go at <paramref name="p"/> (null if it can): see <see cref="Plan"/>.</summary>
    public string? Problem(BlockPos p, Func<Vector2, Vector2, bool> trunkIn, Vector3 feet, float radius, float height, BlockForm form = default)
    {
        if (Overlaps(p, form)) return "Qui c'è già un blocco";
        float top = p.Bottom + form.Steps * Step;
        if (top <= _terrain.Height(p.X + 0.5f, p.Z + 0.5f) + 0.01f) return "Sotto terra";
        // Not into the player.
        float nx = Math.Clamp(feet.X, p.X, p.X + 1), nz = Math.Clamp(feet.Z, p.Z, p.Z + 1);
        if ((feet.X - nx) * (feet.X - nx) + (feet.Z - nz) * (feet.Z - nz) < radius * radius
            && p.Bottom < feet.Y + height && top > feet.Y + 0.05f) return "Sei in mezzo";
        float ground = _terrain.Height(p.X + 0.5f, p.Z + 0.5f);
        if (p.Bottom - ground < 6f && trunkIn(new Vector2(p.X - 0.3f, p.Z - 0.3f), new Vector2(p.X + 1.3f, p.Z + 1.3f)))
            return "Un albero o una roccia è d'intralcio";
        return null;
    }

    // ---- Light -------------------------------------------------------------------------------

    public static readonly Vector3 CrystalLight = new(0.66f, 0.46f, 1.0f);

    /// <summary>Adds the nearest crystal and glowstone blocks, fading before the distance or light-budget cutoff.</summary>
    public void Lights(Vector3 center, float radius, List<PointLight> into, int max = 6)
    {
        _lightScratch.Clear();
        foreach (var p in _crystals) Consider(p, CrystalLight * 1.5f);
        foreach (var (p, color) in _glowstones) Consider(p, GlowstoneColors[color] * 1.3f);
        _lightScratch.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        if (max <= 0 || radius <= 0f) return;
        // Follow the first omitted light so nearest-light swaps also happen at zero intensity.
        float cutoff = _lightScratch.Count > max ? MathF.Sqrt(_lightScratch[max].Distance) : radius;
        for (int i = 0; i < Math.Min(max, _lightScratch.Count); i++)
        {
            var (distanceSquared, light) = _lightScratch[i];
            float t = Math.Clamp((cutoff - MathF.Sqrt(distanceSquared)) / MathF.Max(cutoff * 0.25f, 0.001f), 0f, 1f);
            float fade = t * t * (3f - 2f * t);
            if (fade > 0f) into.Add(new PointLight(light.Position, light.Color * fade, light.Radius));
        }

        void Consider(BlockPos p, Vector3 color)
        {
            float d = Vector3.DistanceSquared(p.Center, center);
            if (d < radius * radius) _lightScratch.Add((d, new PointLight(p.Center, color, 7f)));
        }
    }

    /// <summary>Adds where the crystal and glowstone blocks within <paramref name="radius"/> are (what the walkers of the night keep away from).</summary>
    public void LightsNear(Vector3 center, float radius, List<Vector3> into)
    {
        foreach (var p in _crystals)
            if (Vector3.DistanceSquared(p.Center, center) < radius * radius) into.Add(p.Center);
        foreach (var p in _glowstones.Keys)
            if (Vector3.DistanceSquared(p.Center, center) < radius * radius) into.Add(p.Center);
    }

    private readonly List<(float Distance, PointLight Light)> _lightScratch = new();
}

/// <summary>An axis-aligned box in world space.</summary>
public readonly record struct Box(Vector3 Min, Vector3 Max);
