using System.Numerics;

namespace Alone.World;

/// <summary>
/// What makes one house of the set: one storey or two, whether it has the little veranda at its side, drawn either way round,
/// its width and depth, and the seed of every irregularity (0: as first made).
/// </summary>
public sealed record DwellingPlan(int Seed = 0, int Floors = 2, bool Veranda = true, bool Flipped = false, float Half = 3.6f, float Depth = 6.4f)
{
    /// <summary>The house tried beside the first tower: all it can have, the outer stair and the veranda.</summary>
    public static readonly DwellingPlan Trial = new();

    /// <summary>A house of the set from <paramref name="seed"/> (never 0).</summary>
    public static DwellingPlan Vary(int seed)
    {
        float R(int salt)
        {
            unchecked
            {
                uint h = (uint)(seed * 374761393 + salt * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
        return new DwellingPlan(seed == 0 ? 1 : seed, R(1) < 0.5f ? 1 : 2, R(2) < 0.5f, R(3) < 0.5f, 3.3f + 0.5f * R(4), 5.9f + 0.8f * R(5));
    }
}

/// <summary>
/// How a hamlet is laid out: how many houses, how far along the lane the first, how far apart at least; <paramref name="Natural"/>: on the
/// land as made, its sites not yet known, and always on the tower's level (the towers of the world: <see cref="TowerField"/>).
/// </summary>
public sealed record HamletRule(int Most, float First, float Apart, bool Natural)
{
    /// <summary>The hamlet under the first tower.</summary>
    public static readonly HamletRule Under = new(3, 15f, 20f, false);
    /// <summary>The house or two by every other tower ("attorno alle torri ci deve essere sempre almeno una o due casette"): the path is near.</summary>
    public static readonly HamletRule Beside = new(2, 10.5f, 16f, true);
}

/// <summary>
/// The houses of the world (1 November 2026: "nello stesso identico stile della torre... un set di case, da uno o 2 piani. Scala
/// esterna quando c'è il secondo piano, tetto a spiovere sui due lati, porta identica a quella della torre e mensola... un
/// lettino e un tavolo a muro con 2 sedie. Possono esserci diverse mensole, una ha la lampada, tappeti, drappi... pietre in rilievo
/// scure agli angoli, coperture e decorazioni in legno, piccola veranda laterale opzionale"). The tower's manner, whole and not
/// ruined: rubble walls and their foot of big stones, dark corner stones, pointed doorway and barred windows framed by voussoirs and
/// jamb stones, the timber band, the door and shelf of the tower itself, its furniture. A rectangle in the tower's frame (x across
/// the front, z inward, y up, door to −z); the walls above stand a hand back from those below; the ridge runs across, a slope of
/// boards to the front and one to the back, stone gables on the sides. The stair climbs the left face, as the tower's, the veranda
/// stands on the right. Each wall is made as a front wall and turned (<see cref="Face"/>).
/// </summary>
public sealed class Dwelling : Building
{
    public const float Wall = 0.7f, FloorTop = 3.4f, Upper = 3.0f; // the walls' thickness, the ground floor's ceiling, the floor above's height
    private const float Up = 0.1f, UpWall = 0.6f; // (the walls above: a hand in, a little thinner, their inner faces over those below)
    private const float Low = -1.5f, Clear = 8f;
    public const float DoorX = -0.9f, DoorHalf = Tower.DoorHalf;
    private const float DoorFront = Wall - 0.18f, DoorBack = Wall - 0.04f, DoorZ = (DoorFront + DoorBack) / 2f; // (the tower's door in a thinner wall)
    public const float StairWide = 1.7f, StairTread = 0.27f, UpDoorHalf = 0.5f;
    private const float UpDoorSpring = 1.4f, UpDoorBow = 0.7f, UpFrontDoor = Up + 0.42f, UpBackDoor = Up + 0.54f, Landing = 1.5f;
    private const float RoofPitch = 0.72f, RoofOver = 0.5f, RoofCourse = 0.42f;
    private const float VerandaOut = 2.2f, VerandaFrom = 1.2f, VerandaBack = 1.0f, VerandaHigh = 3.05f, VerandaLow = 2.45f;
    public override string Name => "Abitazione";

    public DwellingPlan Plan { get; }
    public float Half => Plan.Half;
    public float Depth => Plan.Depth;
    /// <summary>Where the walls end, under the roof.</summary>
    public float Eaves => Plan.Floors == 2 ? FloorTop + Upper : FloorTop;
    public float UpDoorZ => Depth - 1.7f;
    private int StairSteps => (int)MathF.Round(FloorTop / (5.4f / 22f)) - 1; // (the tower's rise)
    public float LandingFrom => UpDoorZ - Landing / 2f;
    public float LandingTo => UpDoorZ + Landing / 2f;
    public float StairFootZ => LandingFrom - StairSteps * StairTread;
    private float StairRise => FloorTop / (StairSteps + 1);
    private float InX => Half - Wall;
    private float Near => Wall;
    private float Far => Depth - Wall;
    private bool HasStair => Plan.Floors == 2;
    private readonly record struct Hole(float At, float Half, float Sill, float Spring, float Bow, bool Door, int Seed);
    private readonly List<Vector3> _lamps = new();
    private readonly List<Vector3> _torchHeads = new();

    private Dwelling(Vector3 origin, int quarter, float level, Vector2 middle, DwellingPlan plan) : base(origin, quarter, level, middle, 6.5f, 11f, Clear, plan.Flipped)
    {
        Plan = plan;
        using var variant = Varied(plan.Seed);
        var pieces = new List<Piece>();
        Build(pieces);
        var door = new List<Piece>();
        var block = Tower.Door(door, DoorHalf, Tower.DoorSpring, Tower.DoorBow, 0f, DoorFront, DoorBack, 0.1f);
        var across = new Vector3(DoorX, 0f, 0f);
        Assemble(pieces, door.Select(p => Shifted(p, across)).ToList(), Shifted(block, across), new Vector3(DoorX - DoorHalf + 0.08f, 0f, DoorZ), new Vector3(DoorX, 1.3f, DoorZ),
            new Vector3(-InX - 0.3f, -0.3f, Near - 0.12f), new Vector3(InX + 0.3f, Eaves - 0.2f, Far + 0.3f));
        foreach (var lamp in _lamps) PlaceLamp(lamp);
        foreach (var head in _torchHeads) AddTorch(head);
        if (HasStair)
        {
            var upper = new List<Piece>();
            var upperBlock = Tower.Door(upper, UpDoorHalf, FloorTop + UpDoorSpring, UpDoorBow, FloorTop, UpFrontDoor, UpBackDoor, 0.01f);
            var along = new Vector3(UpDoorAt, 0f, 0f);
            float z = (UpFrontDoor + UpBackDoor) / 2f;
            AddDoor(upper.Select(p => Face(Shifted(p, along), 1)).ToList(), Face(Shifted(upperBlock, along), 1),
                FacePoint(new Vector3(UpDoorAt - UpDoorHalf + 0.08f, FloorTop, z), 1), FacePoint(new Vector3(UpDoorAt, FloorTop + 1.3f, z), 1), new Vector3(0f, FloorTop + 1f, Depth / 2f));
        }
    }

    private float UpDoorAt => Half - UpDoorZ; // (along the left face)

    /// <summary>
    /// The hamlet under <paramref name="tower"/> (1 November 2026: "un vialetto centrale e le varie case stanno ortogonalmente... rendere la
    /// torre il bastione fortificato che le difende"; then "troppe e non sono in un terreno spianato... nasce con case ben spaziate le une
    /// dalle altre e su terreno piatto"): the lane runs straight out from the tower's door, past the last house to a path of the world
    /// (<paramref name="trail"/>) if one is near, or a little way, where it thins out; never into the water. <paramref name="rule"/>'s houses (<see cref="HamletRule.Under"/> if none is given)
    /// stand on either side of it by turns, far enough apart, square to it, their doors to it, the first as
    /// <paramref name="first"/>, a short way from each door to the lane. All of it on one level, the tower's or, where the tower stands on
    /// a rise, that of the land below it, the lane coming down to it first: Ground, the flat sites along the lane, go with the houses' to
    /// <see cref="TerrainField.SetSites"/>. None if there is no place.
    /// </summary>
    public static (List<Dwelling> Houses, Cobbled Lane, List<TerrainField.FlatSite> Ground)? Hamlet(TerrainField terrain, Tower tower, Vector2 start, Func<float, float, bool> taken, Func<float, float, float> trail, int seed, DwellingPlan first, HamletRule? rule = null)
    {
        var how = rule ?? HamletRule.Under;
        Func<float, float, float> height = how.Natural ? terrain.NaturalHeight : terrain.Height;
        var door = tower.Threshold(0f);
        var ahead = Vector2.Normalize(tower.Threshold(1f) - door);
        var aside = new Vector2(-ahead.Y, ahead.X);
        float below = 0f;
        foreach (float along in (ReadOnlySpan<float>)[15f, 27f, 39f])
            foreach (float turn in (ReadOnlySpan<float>)[-1f, 1f])
                below += height((door + ahead * along + aside * turn * 8f).X, (door + ahead * along + aside * turn * 8f).Y) / 6f;
        bool onRise = !how.Natural && MathF.Abs(below - tower.Middle.Y) > MostBank;
        float level = onRise ? below : tower.Middle.Y;
        // (As far as it can go; how far it does is settled once the houses stand.)
        float length = 8f, past = 0f;
        while (length < LaneMost && height((door + ahead * (length + 1f)).X, (door + ahead * (length + 1f)).Y) >= TerrainField.WaterLevel + 0.4f) length += 1f;
        // (By another tower, on this side of the path it stands by.)
        float lastHouse = how.Natural ? MathF.Min(length - 2f, how.First + 12f) : length - 2f;
        for (float l = how.First; how.Natural && l < lastHouse; l += 1f)
            if (trail((door + ahead * l).X, (door + ahead * l).Y) > 0f) lastHouse = l - 1f;
        var houses = new List<Dwelling>();
        float side = Hash(seed, 2, 802) < 0.5f ? -1f : 1f;
        // (Each side by turns, the first places along it that will do: ground not far from the level, so the banks stay low; a little farther off the lane if a path is in the way.)
        foreach (float setback in (ReadOnlySpan<float>)[Setback, Setback + 2f, Setback + 4f])
            for (float along = onRise ? FirstHouseBelow : how.First; along < lastHouse && houses.Count < how.Most; along += 1f)
            {
                var plan = houses.Count == 0 ? first : DwellingPlan.Vary(seed * 31 + houses.Count * 7 + 1);
                foreach (float turn in (ReadOnlySpan<float>)[side, -side])
                {
                    var lane = door + ahead * along;
                    var at = lane + aside * turn * (setback + plan.Depth / 2f);
                    if (Vector2.Distance(at, start) < 12f || houses.Any(h => Vector2.Distance(at, new(h.Middle.X, h.Middle.Z)) < how.Apart)) continue;
                    if (Level(terrain, at, (x, z) => taken(x, z) || tower.Covers(x, z), 6f, 5f, how.Natural) is not { } mean || MathF.Abs(mean - level) > MostBank) continue;
                    int quarter = QuarterToward(at, lane);
                    houses.Add(new Dwelling(OriginFor(at, level, quarter, new Vector3(0f, 0f, plan.Depth / 2f)), quarter, level, at, plan) { _key = tower.Key is { } key ? $"{key} casa {houses.Count}" : null });
                    past = MathF.Max(past, along);
                    side = -turn;
                    break;
                }
            }
        if (houses.Count == 0) return null;
        // (On past the last house to a path of the world, if there is one near, or a little way, thinning out.)
        float end = MathF.Min(length, past + LanePast);
        bool joins = false;
        for (float l = past + 3f; l <= MathF.Min(length, past + LaneToPath) && !joins; l += 1f)
            if (trail((door + ahead * l).X, (door + ahead * l).Y) > 0.3f) (end, joins) = (l, true);
        length = end;
        var ways = new List<Cobbled.Way> { new(tower.Threshold(Cobbled.FromDoor), door + ahead * length, Cobbled.LaneHalf, !joins) };
        foreach (var h in houses)
        {
            var from = h.Threshold(Cobbled.FromDoor);
            ways.Add(new(from, door + ahead * Vector2.Dot(from - door, ahead), Cobbled.SpurHalf));
        }
        // (Thick posts with torches: along the lane, each side by turns, and by some of the houses, past their corners. Never before a door,
        // 3 November 2026: "c'è un palo di illuminazione proprio di fronte a una porta. Questo per regola non deve mai accadere": one that
        // would be goes a little along the lane, or is left out.)
        bool BeforeDoor(Vector2 at) => houses.Cast<Building>().Append(tower).Any(b =>
        {
            Vector2 sill = b.Threshold(0f), way = Vector2.Normalize(b.Threshold(1f) - sill), d = at - sill;
            float before = Vector2.Dot(d, way), across = MathF.Abs(d.X * way.Y - d.Y * way.X);
            return before > -0.5f && before < DoorKeptFree && across < DoorKeptWide;
        });
        bool Post(Vector2 at, int key)
        {
            if (tower.Covers(at.X, at.Y) || taken(at.X, at.Y) || houses.Any(h => h.Covers(at.X, at.Y)) || BeforeDoor(at)) return false;
            houses.MinBy(h => Vector2.Distance(at, new(h.Middle.X, h.Middle.Z)))!.PlantPost(new Vector3(at.X, level, at.Y), key);
            return true;
        }
        int posts = 0;
        for (float along = onRise ? FirstHouseBelow - 4f : PostFirst; along <= past + 5f; along += PostEvery, posts++)
            foreach (float shift in (ReadOnlySpan<float>)[0f, 2.5f, -2.5f])
                if (Post(door + ahead * (along + shift) + aside * (posts % 2 == 0 ? side : -side) * PostOff, posts)) break;
        foreach (var h in houses)
            if (Hash(seed, ++posts, 803) < 0.7f)
                Post(new Vector2(h.Middle.X, h.Middle.Z) + ahead * (Hash(seed, posts, 804) < 0.5f ? -1f : 1f) * (h.Half + 3f) + Vector2.Normalize(h.Threshold(1f) - h.Threshold(0f)) * (h.Depth / 2f + 1f), posts);
        // (Walls round it, under La Torre: out past the houses either side, along the lane past the last, a gate where the lane goes out.)
        float wallsFar = 0f;
        if (!how.Natural)
        {
            float wide = WallsLeast, far = past + WallsPast;
            foreach (var h in houses)
            {
                var d = new Vector2(h.Middle.X, h.Middle.Z) - door;
                float reach = MathF.Max(h.Half, h.Depth / 2f);
                wide = MathF.Max(wide, MathF.Abs(Vector2.Dot(d, aside)) + reach + WallsOff);
                far = MathF.Max(far, Vector2.Dot(d, ahead) + reach + WallsOff);
            }
            wallsFar = far;
            tower.Enclose(MathF.Min(wide, WallsMost), onRise ? FirstGroundBelow - 2f : 0f, far, level, (x, z) =>
                !taken(x, z) && !tower.Covers(x, z) && !houses.Any(h => h.Covers(x, z) || h.PostFeet.Any(p => Vector2.DistanceSquared(p, new(x, z)) < 0.8f * 0.8f))
                && height(x, z) > TerrainField.WaterLevel + 0.3f && Vector2.Distance(new(x, z), start) > 2.5f && !BeforeDoor(new(x, z)));
        }
        // (Discs along the lane, one level: where they overlap there is no seam; as far as the walls.)
        var ground = new List<TerrainField.FlatSite>();
        for (float along = onRise ? FirstGroundBelow : 0f; along < MathF.Max(past + GroundEvery, wallsFar + GroundEvery / 2f); along += GroundEvery)
            ground.Add(new TerrainField.FlatSite((door + ahead * along).X, (door + ahead * along).Y, GroundFlat, GroundFlat + GroundMeet, level));
        return (houses, new Cobbled(ways, seed, tower.Enclosure), ground);
    }
    private const float LaneMost = 70f, LanePast = 9f, LaneToPath = 16f, FirstHouseBelow = 33f, Setback = 5f, MostBank = 3f;
    private const float DoorKeptFree = 9f, DoorKeptWide = 1.6f; // (before a door, out to past the lane, nothing stands: no post, no wall)
    private const float WallsLeast = 14f, WallsMost = 17.5f, WallsOff = 4.5f, WallsPast = 7f; // (the walls round it: how far out either side of the lane, past the houses and the last of them)
    private const float PostEvery = 7f, PostFirst = 7f, PostOff = 1.9f, GroundEvery = 12f, FirstGroundBelow = 35f, GroundFlat = 19f, GroundMeet = 14f;

    private string? _key;
    public override string? Key => _key;

    protected override bool Covers(Vector3 p)
    {
        bool body = p.X > -Half - 0.4f && p.X < Half + 0.4f && p.Z > -0.4f && p.Z < Depth + 0.4f;
        bool stair = HasStair && p.X > -Half - StairWide - 0.3f && p.X < -Half && p.Z > StairFootZ - 0.3f && p.Z < LandingTo + 0.3f;
        bool veranda = Plan.Veranda && p.X > Half && p.X < Half + VerandaOut + 0.3f && p.Z > VerandaFrom - 0.3f && p.Z < Depth - VerandaBack + 0.3f;
        return body || stair || veranda;
    }

    // A piece of a front wall turned to another face: 1 the left, 2 the back, 3 the right. Across such a face runs t: on the left z = Half − t, on the right z = Half + t.
    private Piece Face(Piece p, int side) => side == 0 ? p : TurnedAbout(p, side, Pivot(side));
    private Vector3 Pivot(int side) => new(0f, 0f, side == 2 ? Depth / 2f : Half);
    private Vector3 FacePoint(Vector3 p, int side)
    {
        var pivot = Pivot(side);
        return pivot + Vector3.Transform(p - pivot, Matrix4x4.CreateRotationY(side * MathF.PI / 2f));
    }
    // The corner a face's frame ends at, at +x (each corner once, as Quoins wants).
    private float Corner(int side) => side == 3 ? Depth - Half : Half;
    // What runs along a face, between the walls across it (or, front and back, the whole width), its foot `off` in.
    private (float From, float To) Span(int side, float off, float thick) => side switch
    {
        1 => (Half - Depth + off + thick, Half - off - thick),
        3 => (off + thick - Half, Depth - Half - off - thick),
        _ => (-Half + off, Half - off),
    };

    private void Build(List<Piece> into)
    {
        float H = Half, D = Depth, top = Eaves;
        var rubble = RubbleFace;
        bool two = Plan.Floors == 2;
        Hole Door() => new(DoorX, DoorHalf, 0f, Tower.DoorSpring, Tower.DoorBow, true, 10);
        Hole Window(float at, float floor, int seed) => new(at, Tower.WindowHalf, floor + Tower.SideSill, floor + Tower.SideSpring, Tower.WindowBow, false, seed);
        float belly = FloorTop;

        // The walls round the ground floor, and above them round the floor above.
        Walls(into, 0, Low, belly, 0f, Wall, [Door(), Window(1.75f, 0f, 20)]);
        Walls(into, 1, Low, belly, 0f, Wall, two ? [] : [Window(H - D / 2f, 0f, 22)]);
        Walls(into, 2, Low, belly, 0f, Wall, []);
        Walls(into, 3, Low, belly, 0f, Wall, [Window(D / 2f - H, 0f, 26)]);
        if (two)
        {
            Walls(into, 0, FloorTop, top, Up, UpWall, [Window(0.9f, FloorTop, 30)]);
            Walls(into, 1, FloorTop, top, Up, UpWall, [new(UpDoorAt, UpDoorHalf, 0f, FloorTop + UpDoorSpring, UpDoorBow, true, 32)]);
            Walls(into, 2, FloorTop, top, Up, UpWall, []);
            Walls(into, 3, FloorTop, top, Up, UpWall, [Window(2.2f - H, FloorTop, 34)]);
        }
        // The threshold.
        into.Add(Box(new(DoorX - DoorHalf, Low, -0.3f), new(DoorX + DoorHalf, 0.1f, Wall), Rock(1, 1, 0.9f)));

        // The floors and ceilings.
        into.Add(Box(new(-InX, -0.3f, Near), new(InX, 0.02f, Far), rubble, Timber with { Tint = 0.35f }));
        Boards(into, 0.02f, 0.1f, 431);
        Ceiling(into, two ? FloorTop - 0.09f : FloorTop, 0);
        if (two)
        {
            Boards(into, FloorTop - 0.09f, FloorTop, 441);
            Ceiling(into, top, 8);
        }
        RoomStones(into, 0.1f, FloorTop - 0.2f, 0, 0);
        if (two) RoomStones(into, FloorTop, top - 0.2f, 1, 1);

        // The corner stones, big, alternating and dark, below and above the band.
        for (int side = 0; side < 4; side++)
        {
            var corners = new List<Piece>();
            Quoins(corners, Corner(side), 0f, 0.3f, FloorTop - 0.3f, side * 10 + 200);
            if (two) Quoins(corners, Corner(side) - Up, Up, FloorTop + 0.1f, top - 0.2f, side * 10 + 205);
            into.AddRange(corners.Select(p => Face(p, side)));
        }
        // A course of big stones along the foot.
        for (int side = 0; side < 4; side++)
        {
            float to = Corner(side) + 0.1f, x = (side == 1 ? H - D : -H) - 0.1f;
            for (int k = 0; x < to; k++)
            {
                float w = 0.7f + 0.5f * Hash(side, k, 811), end = MathF.Min(to, x + w);
                bool hidden = side == 0 && end > DoorX - DoorHalf - 0.45f && x < DoorX + DoorHalf + 0.45f
                    || side == 1 && HasStair && Half - x > StairFootZ - 0.5f && Half - end < LandingTo + 0.5f
                    || side == 3 && Plan.Veranda && Half + end > VerandaFrom && Half + x < Depth - VerandaBack;
                if (!hidden) into.Add(Face(Box(new(x, -0.2f, -0.12f), new(end, 0.32f + 0.12f * Hash(side, k, 812), 0.4f), Rock(side + 140, k, 0.92f), MossTop, solid: false), side));
                x = end + 0.03f;
            }
        }
        // The timber band, iron straps on it; under the eaves a plate front and back.
        if (two) Band(into, FloorTop, 0f, [0, 1, 2, 3], 0, true);
        Band(into, top, two ? Up : 0f, [0, 2], 1, false, dormer: two);
        if (!two) Band(into, top, 0f, [1, 3], 2, true);

        Props(into, FurnishRooms);
        // A torch by the door, between it and the window, another on the back wall; with a floor above, one more by its door, over the
        // stair's top, lit from the landing ("crea più punti di accensione fiaccole sugli edifici (tipo secondo piano)", 2 November 2026).
        void Torch(float x, float floor, float wall, int side)
        {
            var torch = new List<Piece>();
            var head = new Vector3(x, floor + TorchHigh, wall - 0.24f);
            WallTorch(torch, head, wall);
            into.AddRange(torch.Select(p => Face(p, side)));
            _torchHeads.Add(FacePoint(head, side));
        }
        Torch(DoorX + 1.6f, 0f, 0f, 0);
        Torch(0.4f, 0f, 0f, 2);
        if (HasStair) Torch(UpDoorAt + UpDoorHalf + 0.45f, FloorTop, Up, 1);
        Roof(into);
        if (HasStair) { Stair(into); Props(into, Handrail); }
        if (Plan.Veranda) Veranda(into);
    }

    // A wall made as a front wall, from `y0` to `y1`, `off` in from the face and `thick` through, round its openings; turned to its face.
    private void Walls(List<Piece> into, int side, float y0, float y1, float off, float thick, ReadOnlySpan<Hole> holes)
    {
        var (from, to) = Span(side, off, thick);
        var rubble = RubbleFace;
        var wall = new List<Piece>();
        float a = from, z0 = off, z1 = off + thick;
        foreach (var h in holes)
        {
            wall.Add(Box(new(a, y0, z0), new(h.At - h.Half, y1, z1), rubble));
            if (!h.Door) wall.Add(Box(new(h.At - h.Half, y0, z0), new(h.At + h.Half, h.Sill, z1), rubble));
            var arch = new Piece(PieceKind.ArchWall, new(0f, h.Spring, off + thick / 2f), new(2f * h.Half, y1 - h.Spring, thick), h.Half, h.Bow, 2, rubble, rubble);
            var frame = new List<Piece> { arch };
            if (h.Door)
            {
                Voussoirs(frame, arch, off, h.Half > 0.6f ? 0.42f : 0.3f, h.Half > 0.6f ? 9 : 7, h.Seed);
                Jambs(frame, h.Half, y0 < 0f ? 0.1f : y0 + 0.02f, h.Spring, off - 0.08f, h.Half > 0.6f ? 0.45f : 0.3f, h.Seed + 1);
            }
            else
            {
                foreach (float bx in (ReadOnlySpan<float>)[-0.25f, 0f, 0.25f])
                    frame.Add(Box(new(bx - 0.025f, h.Sill, off + thick / 2f - 0.025f), new(bx + 0.025f, h.Spring + arch.ArchTop(bx) + 0.03f, off + thick / 2f + 0.025f), Iron, solid: false));
                foreach (float y in (ReadOnlySpan<float>)[-0.45f, 0f, 0.4f])
                {
                    float across = y <= 0f ? h.Half : MathF.Sqrt(h.Bow * h.Bow - y * y) - (h.Bow - h.Half);
                    frame.Add(Box(new(-across, h.Spring + y - 0.025f, off + thick / 2f - 0.025f), new(across, h.Spring + y + 0.025f, off + thick / 2f + 0.025f), Iron, solid: false));
                }
                frame.Add(Box(new(-0.68f, h.Sill - 0.12f, off - 0.13f), new(0.68f, h.Sill + 0.02f, off + 0.3f), Rock(3, h.Seed), MossTop, solid: false));
                frame.Add(Box(new(-0.64f, h.Sill - 0.16f, z1 - 0.32f), new(0.64f, h.Sill + 0.03f, z1 + 0.05f), Rock(4, h.Seed, 0.9f), solid: false));
                Voussoirs(frame, arch, off, 0.33f, 7, h.Seed);
                Jambs(frame, h.Half, h.Sill + 0.02f, h.Spring, off - 0.03f, 0.27f, h.Seed + 1);
            }
            wall.AddRange(frame.Select(p => Shifted(p, new Vector3(h.At, 0f, 0f))));
            a = h.At + h.Half;
        }
        wall.Add(Box(new(a, y0, z0), new(to, y1, z1), rubble));
        into.AddRange(wall.Select(p => Face(p, side)));
    }

    // Boards from front to back, each its own width and shade, between `y0` and about `y1`.
    private void Boards(List<Piece> into, float y0, float y1, int seed)
    {
        for (float x = -InX; x < InX - 0.05f;)
        {
            int k = (int)((x + Half) * 10f);
            float w = MathF.Min(0.16f + 0.14f * Hash(k, 1, seed), InX - x);
            into.Add(Box(new(x + 0.007f, y0, Near), new(x + w - 0.007f, y1 - 0.012f * Hash(k, 2, seed), Far), Grain, Grain with { Tint = 0.62f + 0.3f * Hash(k, 3, seed) }));
            x += w;
        }
        // (The floor's edge along each wall: a board over the joint, as the tower's: "fessura" seen there, 1 November 2026.)
        var edge = Grain with { Tint = 0.75f };
        into.Add(Box(new(-InX - 0.05f, y1 - 0.09f, Near - 0.05f), new(InX + 0.05f, y1 + 0.005f, Near + 0.05f), edge, solid: false));
        into.Add(Box(new(-InX - 0.05f, y1 - 0.09f, Far - 0.05f), new(InX + 0.05f, y1 + 0.005f, Far + 0.05f), edge, solid: false));
        into.Add(Box(new(-InX - 0.05f, y1 - 0.09f, Near), new(-InX + 0.05f, y1 + 0.005f, Far), edge, solid: false));
        into.Add(Box(new(InX - 0.05f, y1 - 0.09f, Near), new(InX + 0.05f, y1 + 0.005f, Far), edge, solid: false));
    }

    // A ceiling of boards at `y`, on beams across.
    private void Ceiling(List<Piece> into, float y, int salt)
    {
        // (Over the boards and into the walls, dark: between them and along the walls' tops the sky showed.)
        into.Add(Box(new(-InX - 0.12f, y - 0.01f, Near - 0.12f), new(InX + 0.12f, y + 0.03f, Far + 0.12f), Timber with { Tint = 0.25f }, solid: false));
        for (float x = -InX; x < InX - 0.05f;)
        {
            int k = (int)((x + InX) * 10f) + salt * 100;
            float w = MathF.Min(0.18f + 0.16f * Hash(k, 1, 401), InX - x), drop = 0.03f * Hash(k, 2, 402), thick = 0.16f + 0.05f * Hash(k, 3, 403);
            into.Add(Box(new(x + 0.008f, y - thick - drop, Near), new(x + w - 0.008f, y - drop, Far), Grain with { Tint = 0.7f + 0.3f * Hash(k, 4, 404) }));
            x += w;
        }
        for (int i = 0; i < 3; i++)
        {
            float z = Near + (Far - Near) * (i + 0.6f) / 3.2f, w = 0.22f + 0.1f * Hash(i, 5 + salt, 405), h = 0.24f + 0.1f * Hash(i, 6 + salt, 406);
            into.Add(Lean(new(0f, y - 0.2f - h / 2f, z), new(InX + 0.3f, h / 2f, w / 2f), 0.025f * (Hash(i, 7 + salt, 407) - 0.5f), Timber with { Tint = 0.65f + 0.25f * Hash(i, 8 + salt, 408) }, 0.05f * (Hash(i, 9 + salt, 409) - 0.5f)));
        }
    }

    // What the tower's rooms have on their walls: stones out of the inner corners, a course along the foot, patches of walling
    // (Tower.Inside), not before the door (floor 0: in front at DoorX; 1: on the left at UpDoorZ) nor at the shelf.
    private void RoomStones(List<Piece> into, float y0, float y1, int floor, int salt)
    {
        int seed = 1000 * (salt + 1);
        foreach (float sx in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (float sz in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float cx = sx * InX, cz = sz < 0 ? Near : Far, dz = sz < 0 ? 1f : -1f;
            seed++;
            for (float y = y0; y < y1 - 0.3f; seed++)
            {
                float h = 0.22f + 0.3f * Hash(seed, 1, 411);
                if (Hash(seed, 2, 412) < 0.75f)
                {
                    float alongX = 0.2f + 0.4f * Hash(seed, 3, 413), alongZ = 0.2f + 0.4f * Hash(seed, 4, 414), outX = 0.03f + 0.1f * Hash(seed, 5, 415), outZ = 0.03f + 0.1f * Hash(seed, 6, 416);
                    float lean = 0.08f * (Hash(seed, 7, 417) - 0.5f), turn = 0.08f * (Hash(seed, 8, 419) - 0.5f);
                    float xa = cx - sx * alongX, xb = cx + sx * 0.05f, za = cz - dz * 0.05f, zb = cz + dz * outZ;
                    into.Add(Lean(new((xa + xb) / 2f, y + (h - 0.02f) / 2f, (za + zb) / 2f), new(MathF.Abs(xb - xa) / 2f, (h - 0.02f) / 2f, MathF.Abs(zb - za) / 2f), lean, Rock(seed, 418, 0.8f), turn));
                    xa = cx - sx * outX; za = cz; zb = cz + dz * alongZ;
                    into.Add(Lean(new((xa + xb) / 2f, y + (h - 0.05f) / 2f, (za + zb) / 2f), new(MathF.Abs(xb - xa) / 2f, (h - 0.05f) / 2f, MathF.Abs(zb - za) / 2f), -lean, Rock(seed, 438, 0.8f), -turn));
                }
                y += h;
            }
        }
        void Course(Func<float, float, Vector3> at, Vector3 inward, Vector3 along, float from, float to, int wall, Func<float, float, bool> open)
        {
            for (float a = from; a < to - 0.1f; seed++)
            {
                float w = MathF.Min(0.3f + 0.4f * Hash(seed, 1, 421), to - a), h = 0.12f + 0.22f * Hash(seed, 2, 422), outward = 0.06f + 0.12f * Hash(seed, 3, 423);
                if (!open(a + w / 2f, y0 + 0.1f))
                    into.Add(Lean(at(a + w / 2f, y0 + h / 2f - 0.04f) + inward * (outward / 2f - 0.04f), Vector3.Abs(along * (w / 2f - 0.02f)) + new Vector3(0f, h / 2f, 0f) + Vector3.Abs(inward * (outward / 2f + 0.04f)),
                        0.1f * (Hash(seed, 4, 424) - 0.5f), Rock(seed, 425 + wall, 0.75f), 0.06f * (Hash(seed, 5, 426) - 0.5f)));
                a += w + 0.02f;
            }
            for (int k = 0; k < 3; k++, seed++)
            {
                float a = from + 0.3f + (to - from - 1.6f) * Hash(seed, 6, 427), y = y0 + 0.5f + (y1 - y0 - 1.4f) * Hash(seed, 7, 428), h = 0.16f + 0.08f * Hash(seed, 9, 430);
                int blocks = 2 + (int)(3f * Hash(seed, 11, 432));
                for (int b = 0; b < blocks; b++, seed++)
                {
                    float w = 0.22f + 0.2f * Hash(seed, 12, 433), outward = 0.04f + 0.07f * Hash(seed, 13, 434);
                    if (a + w > to - 0.1f) break;
                    if (!open(a + w / 2f, y + h / 2f))
                        into.Add(Lean(at(a + w / 2f, y + h / 2f) + inward * (outward / 2f - 0.03f), Vector3.Abs(along * (w / 2f - 0.015f)) + new Vector3(0f, h / 2f - 0.015f, 0f) + Vector3.Abs(inward * (outward / 2f + 0.03f)),
                            0.06f * (Hash(seed, 14, 435) - 0.5f), Rock(seed, 436 + wall, 0.8f), 0.05f * (Hash(seed, 15, 437) - 0.5f)));
                    a += w;
                }
            }
        }
        // (Windows: nothing across them; on the walls with a door, what opens stays clear.)
        bool Pane(float along, float y, float at, float sill) => MathF.Abs(along - at) < Tower.WindowHalf + 0.25f && y > sill - 0.3f;
        bool two = Plan.Floors == 2;
        Course((a, y) => new(a, y, Near), Vector3.UnitZ, Vector3.UnitX, -InX, InX, 0, (a, y) => floor == 0 ? MathF.Abs(a - DoorX) < DoorHalf + 0.15f && y < 3.2f || Pane(a, y, 1.75f, y0 + Tower.SideSill)
            : Pane(a, y, 0.9f, y0 + Tower.SideSill) || MathF.Abs(a - UpShelfX) < 0.75f && y > y0 + 0.5f && y < y0 + 1.3f);
        Course((a, y) => new(a, y, Far), -Vector3.UnitZ, Vector3.UnitX, -InX, InX, 1, (a, y) => MathF.Abs(a - LampX) < 0.75f && y > y0 + 0.5f && y < y0 + 1.3f);
        Course((a, y) => new(-InX, y, a), Vector3.UnitX, Vector3.UnitZ, Near, Far, 2, (a, y) => floor == 1 ? MathF.Abs(a - UpDoorZ) < UpDoorHalf + 0.2f && y < y0 + 2.4f : MathF.Abs(a - SideShelfZ) < 0.75f && y > y0 + 0.5f && y < y0 + 1.3f || !two && Pane(a, y, Depth / 2f, y0 + Tower.SideSill));
        Course((a, y) => new(InX, y, a), -Vector3.UnitX, Vector3.UnitZ, Near, Far, 3, (a, y) => Pane(a, y, floor == 0 ? Depth / 2f : 2.2f, y0 + Tower.SideSill));
    }

    // The band of timber round a storey: boards end to end, each its own length, height and shade, iron straps down from it.
    private void Band(List<Piece> into, float y, float front, ReadOnlySpan<int> sides, int seed, bool straps, bool dormer = false)
    {
        foreach (int side in sides)
        {
            float to = Corner(side) - front, from = side == 1 ? Half - Depth + front : -Half + front;
            var band = new List<Piece>();
            for (float x = from - 0.16f; x < to + 0.1f;)
            {
                int j = side * 8 + (int)((x + 10f) * 3f) + 64 * seed;
                float length = MathF.Min(2.2f + 1.6f * Hash(j, 1, 451), to + 0.16f - x), tall = 0.3f + 0.08f * Hash(j, 2, 452), deep = 0.13f + 0.04f * Hash(j, 3, 453);
                if (to + 0.16f - x - length < 0.8f) length = to + 0.16f - x;
                // (Not across the dormer's window, Dormer.)
                if (dormer && side == 0 && x >= DormerX - DormerHalf - 0.01f && x < DormerX + DormerHalf) { x = DormerX + DormerHalf; continue; }
                if (dormer && side == 0 && x < DormerX - DormerHalf && x + length > DormerX - DormerHalf) length = DormerX - DormerHalf - x;
                band.Add(Lean(new(x + length / 2f, y + 0.02f - tall / 2f - 0.02f * Hash(j, 4, 454), front + 0.01f - deep / 2f), new(length / 2f - 0.01f, tall / 2f, deep / 2f + 0.01f),
                    0.02f * (Hash(j, 5, 455) - 0.5f), Timber with { Tint = 0.8f + 0.3f * Hash(j, 6, 456) }, 0.01f * (Hash(j, 7, 457) - 0.5f)));
                x += length;
            }
            for (float x = from + 0.9f; straps && x < to - 0.5f; x += 1.5f)
            {
                if (side == 0 && MathF.Abs(x - DoorX) < 1.3f || side == 0 && MathF.Abs(x - 1.75f) < 0.9f && y < FloorTop + 0.1f) continue;
                band.Add(Box(new(x - 0.05f, y - 0.45f, front - 0.2f), new(x + 0.05f, y + 0.06f, front - 0.15f), Iron, solid: false));
            }
            into.AddRange(band.Select(p => Face(p, side)));
        }
    }

    // Two slopes of boards from the ridge across, over rafters, stone gables on the sides, boards along their edges.
    private void Roof(List<Piece> into)
    {
        float off = Plan.Floors == 2 ? Up : 0f, thick = Plan.Floors == 2 ? UpWall : Wall, zc = Depth / 2f, W = Half - off, run = zc - off, rise = run * MathF.Tan(RoofPitch), ridge = Eaves + rise;
        float reach = W + RoofOver, length = (run + RoofOver) / MathF.Cos(RoofPitch) + 0.1f;
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (int way in (ReadOnlySpan<int>)[1, 3])
            into.Add(new Piece(PieceKind.Ridge, new(s * (W - thick / 2f), Eaves, zc), new(run, rise, thick), rise - 0.05f, 0f, way, RubbleFace, RubbleFace, true, Wander: 0f));
        // (With a floor above, the front slope is open under the dormer's roof, Dormer: its overhang before the dormer's face, and its boards
        // where the dormer's slopes stand over them, the opening narrowing up the slope to the valleys where the two roofs meet.)
        bool dormer = Plan.Floors == 2;
        float x0 = DormerX - DormerHalf, x1 = DormerX + DormerHalf, dFace = run / MathF.Cos(RoofPitch);
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float tip = s * RoofPitch;
            bool open = dormer && s < 0f;
            Vector3 Along(float d, float lift) => new(0f, ridge - d * MathF.Sin(RoofPitch) + lift * MathF.Cos(RoofPitch), zc + s * (d * MathF.Cos(RoofPitch) + lift * MathF.Sin(RoofPitch)));
            if (!open) into.Add(Tilt(Along(length / 2f, -0.02f) with { X = 0f }, new(reach - 0.05f, 0.04f, length / 2f), 0f, tip, Planks with { Tint = 0.55f }));
            else
            {
                into.Add(Tilt(Along(dFace / 2f, -0.02f) with { X = 0f }, new(reach - 0.05f, 0.04f, dFace / 2f), 0f, tip, Planks with { Tint = 0.55f }));
                float lower = length - dFace;
                into.Add(Tilt(Along(dFace + lower / 2f, -0.02f) with { X = (-reach + 0.05f + x0) / 2f }, new((x0 + reach - 0.05f) / 2f, 0.04f, lower / 2f), 0f, tip, Planks with { Tint = 0.55f }));
                into.Add(Tilt(Along(dFace + lower / 2f, -0.02f) with { X = (x1 + reach - 0.05f) / 2f }, new((reach - 0.05f - x1) / 2f, 0.04f, lower / 2f), 0f, tip, Planks with { Tint = 0.55f }));
            }
            for (float x = -W + 0.15f; x < W; x += 0.85f)
                if (!open || x < x0 - 0.08f || x > x1 + 0.08f)
                    into.Add(Tilt(Along(length - 0.45f, -0.12f) with { X = x }, new(0.06f, 0.08f, 0.45f), 0f, tip, Timber with { Tint = 0.65f }));
            int courses = (int)MathF.Ceiling(length / RoofCourse);
            for (int c = 0; c < courses; c++)
            {
                float d = length - (c + 0.5f) * RoofCourse;
                float open0 = open ? DormerX - DormerOpen(run - d * MathF.Cos(RoofPitch)) : 0f, open1 = 2f * DormerX - open0;
                bool cut = open && open1 > open0 + 0.02f;
                for (float x = -reach; x < reach - 0.05f;)
                {
                    int key = c * 31 + (int)((x + 10f) * 10f) + (s > 0 ? 7000 : 0);
                    float w = MathF.Min(0.8f + 0.7f * Hash(key, 1, 561), reach - x);
                    if (reach - x - w < 0.4f) w = reach - x;
                    if (cut && x >= open0 - 0.01f && x < open1) { x = open1; continue; } // (under the dormer's roof)
                    if (cut && x < open0 && x + w > open0) w = open0 - x;
                    into.Add(Tilt(Along(d, 0.03f + 0.012f * (c % 2)) with { X = x + w / 2f }, new(w / 2f - 0.01f, 0.035f, 0.25f),
                        0.03f * (Hash(key, 3, 563) - 0.5f), tip + 0.04f * (Hash(key, 4, 564) - 0.5f), Grain with { Tint = 0.55f + 0.25f * Hash(key, 5, 565) }));
                    x += w;
                }
            }
            // (Boards along the gables' edges.)
            foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
                into.Add(Tilt(Along(length / 2f, 0f) with { X = side * (reach + 0.02f) }, new(0.05f, 0.14f, length / 2f), 0f, tip, Timber with { Tint = 0.72f }));
        }
        into.Add(Lean(new(0f, ridge + 0.05f, zc), new(reach + 0.06f, 0.1f, 0.13f), 0.01f, Timber with { Tint = 0.7f }));
        if (dormer) Dormer(into, off, thick);
    }

    // The dormer over the front window of the floor above (3 November 2026: the window's arch and its stones came up through the eaves, "la
    // finestra sfonda il tetto. Sistema per esempio facendo in modo che dalle finestre si crei un altro tettuccio", the user's choice among a
    // lower window and a taller floor): the front wall goes on up DormerCheek over the eaves, DormerHalf either side of the window, to a small
    // stone gable; over it two slopes of boards at DormerPitch, their ridge running back into the main roof (DormerDeep, where the main roof
    // reaches it); the main roof's boards stop under them, the opening narrowing to the valleys where the two roofs meet (DormerOpen), and
    // two low stone cheeks close the sides between the main roof and the dormer's eaves. (At first a box cut out of the main roof as deep
    // as the ridge, its sides stone up to the main slope: from above they showed as pale strips round it.)
    private const float DormerX = 0.9f, DormerHalf = 0.95f, DormerCheek = 0.5f, DormerPitch = 0.65f, DormerOver = 0.22f;
    private static float DormerGable => DormerHalf * MathF.Tan(DormerPitch);
    private static float DormerDeep => (DormerCheek + DormerGable) / MathF.Tan(RoofPitch);
    // How far either side of the dormer's middle its slopes stand over the main roof, `along` behind the front face.
    private static float DormerOpen(float along) =>
        along < 0f ? DormerHalf : Math.Clamp((DormerCheek + DormerGable - along * MathF.Tan(RoofPitch)) / MathF.Tan(DormerPitch), 0f, DormerHalf);
    private void Dormer(List<Piece> into, float front, float thick)
    {
        float x0 = DormerX - DormerHalf, x1 = DormerX + DormerHalf, eave = Eaves + DormerCheek, gable = DormerGable, top = eave + gable, deep = DormerDeep;
        var stone = RubbleFace;
        // The face over the eaves, and its gable.
        into.Add(Box(new(x0, Eaves - 0.04f, front), new(x1, eave, front + thick), stone, solid: false));
        foreach (int way in (ReadOnlySpan<int>)[0, 2])
            into.Add(new Piece(PieceKind.Ridge, new(DormerX, eave, front + thick / 2f), new(DormerHalf, gable, thick), gable - 0.04f, 0f, way, stone, stone, false, Wander: 0f));
        // The cheeks: from the face back to where the main roof rises to the dormer's eaves (below the main roof they are out of sight).
        float under = DormerCheek / MathF.Tan(RoofPitch);
        foreach (float x in (ReadOnlySpan<float>)[x0 + 0.07f, x1 - 0.07f])
            into.Add(new Piece(PieceKind.Ridge, new(x, Eaves - 0.04f, front), new(under + 0.04f, DormerCheek + 0.04f, 0.14f), 0f, 0f, 1, stone, stone, false, Wander: 0f));
        // Its two slopes: boards over a layer of planks, from DormerOver before the face to a little past where its ridge meets the main roof.
        float z0 = front - DormerOver, z1 = front + deep + 0.15f, slope = (DormerHalf + DormerOver) / MathF.Cos(DormerPitch);
        foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float lean = -side * DormerPitch;
            Vector3 Down(float t, float lift) => new(DormerX + side * (t * MathF.Cos(DormerPitch) - lift * MathF.Sin(DormerPitch)), top - t * MathF.Sin(DormerPitch) + lift * MathF.Cos(DormerPitch), (z0 + z1) / 2f);
            into.Add(Lean(Down(slope / 2f, -0.02f), new(slope / 2f, 0.035f, (z1 - z0) / 2f), lean, Planks with { Tint = 0.55f }));
            int courses = (int)MathF.Ceiling(slope / RoofCourse);
            for (int c = 0; c < courses; c++)
            {
                float t = slope - (c + 0.5f) * RoofCourse;
                for (float z = z0; z < z1 - 0.05f;)
                {
                    int key = c * 37 + (int)((z + 10f) * 10f) + (side > 0 ? 9100 : 9000);
                    float w = MathF.Min(0.6f + 0.5f * Hash(key, 1, 571), z1 - z);
                    if (z1 - z - w < 0.3f) w = z1 - z;
                    into.Add(Lean(Down(t, 0.03f + 0.012f * (c % 2)) with { Z = z + w / 2f }, new(0.25f, 0.035f, w / 2f - 0.01f),
                        lean + 0.04f * (Hash(key, 4, 574) - 0.5f), Grain with { Tint = 0.55f + 0.25f * Hash(key, 5, 575) }, 0.03f * (Hash(key, 3, 573) - 0.5f)));
                    z += w;
                }
            }
            // (A board along the front edge of each slope.)
            into.Add(Lean(Down(slope / 2f, 0f) with { Z = z0 - 0.02f }, new(slope / 2f, 0.12f, 0.05f), lean, Timber with { Tint = 0.72f }));
        }
        into.Add(Box(new(DormerX - 0.09f, top - 0.02f, z0), new(DormerX + 0.09f, top + 0.1f, front + deep - 0.12f), Timber with { Tint = 0.7f }, solid: false)); // (the ridge board stops where the ridge meets the main roof)
    }

    // The stair up the left face, stone built up from below the ground, to a landing before the door of the floor above.
    private void Stair(List<Piece> into)
    {
        float x0 = -Half - StairWide, x1 = -Half + 0.02f;
        for (int i = 0; i < StairSteps; i++)
        {
            float z = StairFootZ + i * StairTread;
            into.Add(Box(new(x0, Low, z), new(x1, (i + 1) * StairRise, z + StairTread), RubbleFace, Rock(StairSteps - i, 480, 0.85f)));
        }
        into.Add(Box(new(x0, Low, LandingFrom), new(-Half + Up + 0.05f, FloorTop, LandingTo), RubbleFace, Rock(2, 481, 0.85f)));
    }

    // Its handrail along the open side and across the landing's end, as the tower's, with the unseen guard behind it.
    private void Handrail(List<Piece> into)
    {
        int seed = 900;
        void Post(Vector3 foot, float top)
        {
            seed++;
            float w = 0.045f + 0.025f * Hash(seed, 1, 501), d = 0.045f + 0.02f * Hash(seed, 2, 502);
            into.Add(Lean(new(foot.X, (foot.Y + top) / 2f, foot.Z), new(w, (top - foot.Y) / 2f, d), 0.05f * (Hash(seed, 3, 503) - 0.5f),
                Grain with { Tint = 0.62f + 0.3f * Hash(seed, 4, 504) }, 0.2f * (Hash(seed, 5, 505) - 0.5f), solid: true));
        }
        float edge = -Half - StairWide + 0.08f, foot = StairFootZ + 0.12f, end = LandingTo - 0.08f;
        float Line(float z) => MathF.Min(FloorTop, MathF.Max(0f, (z - StairFootZ) / StairTread) * StairRise);
        var points = new List<Vector3>();
        const int Spans = 4;
        for (int i = 0; i <= Spans; i++) { float z = foot + (LandingFrom - foot) * i / Spans; points.Add(new(edge, Line(z), z)); }
        points.Add(new(edge, FloorTop, end));
        points.Add(new(-Half + 0.1f, FloorTop, end));
        foreach (var p in points) Post(p, p.Y + RailHigh + 0.1f);
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vector3 lift = new(0f, RailHigh, 0f);
            Rail(into, points[i] + lift, points[i + 1] + lift, 0.045f, ref seed, true);
            Rail(into, points[i] + lift * 0.5f, points[i + 1] + lift * 0.5f, 0.03f, ref seed, false);
            Vector3 p = points[i], q = points[i + 1];
            int slices = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(p, q) / 0.25f));
            for (int k = 0; k < slices; k++)
            {
                Vector3 s0 = Vector3.Lerp(p, q, k / (float)slices), s1 = Vector3.Lerp(p, q, (k + 1f) / slices);
                var min = Vector3.Min(s0, s1) - new Vector3(0.04f, 0f, 0.04f);
                var max = Vector3.Max(s0, s1) + new Vector3(0.04f, 0f, 0.04f);
                AddGuard(Box(min with { Y = min.Y - 0.35f }, max with { Y = max.Y + GuardHigh }, Grain));
            }
        }
    }
    private const float RailHigh = 0.8f, GuardHigh = 1.9f;

    // A rail of rough wood from `a` to `b`.
    private static void Rail(List<Piece> into, Vector3 a, Vector3 b, float thick, ref int seed, bool solid)
    {
        seed++;
        var along = b - a;
        float flat = MathF.Sqrt(along.X * along.X + along.Z * along.Z), length = along.Length() + 0.08f + 0.1f * Hash(seed, 1, 511);
        bool acrossZ = MathF.Abs(along.Z) > MathF.Abs(along.X);
        float rise = MathF.Atan2(along.Y, flat), slope = acrossZ ? -rise * MathF.Sign(along.Z) : rise * MathF.Sign(along.X);
        into.Add(Lean((a + b) / 2f, new(length / 2f, thick * (0.8f + 0.45f * Hash(seed, 4, 514)), thick * (0.85f + 0.35f * Hash(seed, 5, 515))),
            slope + 0.03f * (Hash(seed, 6, 516) - 0.5f), Grain with { Tint = 0.6f + 0.32f * Hash(seed, 7, 517) }, (acrossZ ? MathF.PI / 2f : 0f) + 0.03f * (Hash(seed, 8, 518) - 0.5f), solid));
    }

    // The little veranda on the right: a low deck of boards, posts and a beam, a sloping roof of boards from the wall, a rail round
    // its outer sides, open toward the front.
    private void Veranda(List<Piece> into)
    {
        float x0 = Half, x1 = Half + VerandaOut, z0 = VerandaFrom, z1 = Depth - VerandaBack;
        Props(into, deck =>
        {
            deck.Add(Box(new(x0 - 0.02f, -0.3f, z0), new(x1, 0.04f, z1), Timber with { Tint = 0.5f }, Timber with { Tint = 0.5f }));
            for (float z = z0; z < z1 - 0.05f;)
            {
                int k = (int)(z * 10f);
                float w = MathF.Min(0.18f + 0.1f * Hash(k, 1, 821), z1 - z);
                deck.Add(Box(new(x0, 0.04f, z + 0.006f), new(x1 + 0.04f, 0.13f - 0.015f * Hash(k, 2, 822), z + w - 0.006f), Grain, Grain with { Tint = 0.62f + 0.3f * Hash(k, 3, 823) }));
                z += w;
            }
            float Roof(float x) => float.Lerp(VerandaHigh, VerandaLow, (x - x0) / (VerandaOut + 0.35f));
            int seed = 830;
            var posts = new[] { new Vector3(x1 - 0.12f, 0.1f, z0 + 0.12f), new Vector3(x1 - 0.12f, 0.1f, (z0 + z1) / 2f), new Vector3(x1 - 0.12f, 0.1f, z1 - 0.12f) };
            foreach (var p in posts)
            {
                seed++;
                deck.Add(Lean(new(p.X, (p.Y + Roof(p.X)) / 2f, p.Z), new(0.09f, (Roof(p.X) - p.Y) / 2f, 0.09f), 0.015f * (Hash(seed, 1, 831) - 0.5f), Timber with { Tint = 0.8f + 0.2f * Hash(seed, 2, 832) }, 0f, solid: true));
            }
            deck.Add(Lean(new(x1 - 0.12f, Roof(x1 - 0.12f) - 0.02f, (z0 + z1) / 2f), new(0.09f, 0.11f, (z1 - z0) / 2f + 0.3f), 0f, Timber with { Tint = 0.75f }, 0f));
            // Boards down from the wall.
            float slope = MathF.Atan2(VerandaHigh - VerandaLow, VerandaOut + 0.35f), run = (VerandaOut + 0.45f) / MathF.Cos(slope) / 2f;
            for (float z = z0 - 0.4f; z < z1 + 0.4f - 0.05f;)
            {
                int k = (int)(z * 10f) + 50;
                float w = MathF.Min(0.26f + 0.14f * Hash(k, 1, 841), z1 + 0.4f - z);
                deck.Add(Lean(new(x0 + (VerandaOut + 0.35f) / 2f + 0.05f, (VerandaHigh + VerandaLow) / 2f + 0.03f * Hash(k, 2, 842), z + w / 2f), new(run, 0.035f, w / 2f - 0.006f), -slope + 0.02f * (Hash(k, 3, 843) - 0.5f), Grain with { Tint = 0.55f + 0.25f * Hash(k, 4, 844) }));
                z += w;
            }
            // Rail: the outer side and the back, posts between.
            var rail = new[] { new Vector3(x1 - 0.12f, 0.1f, z0 + 0.12f), new Vector3(x1 - 0.12f, 0.1f, z1 - 0.12f), new Vector3(x0 + 0.08f, 0.1f, z1 - 0.12f) };
            for (int i = 0; i + 1 < rail.Length; i++)
            {
                Rail(deck, rail[i] + new Vector3(0f, 0.85f, 0f), rail[i + 1] + new Vector3(0f, 0.85f, 0f), 0.04f, ref seed, true);
                Rail(deck, rail[i] + new Vector3(0f, 0.45f, 0f), rail[i + 1] + new Vector3(0f, 0.45f, 0f), 0.03f, ref seed, true);
            }
        });
    }

    // ---- The rooms, in KayKit's furniture as the tower's ------------------------------------------------------------
    private const float Unit = 0.7f, TableTop = 1f * Unit, BedLong = 1.9f, BedWide = BedLong * 2.61f / 3.06f, ShelfTop = 1.05f, ShelfDeep = 0.34f, HungOff = 0.14f;
    private float LampX => Plan.Floors == 2 ? -1.3f : -0.55f;
    private const float UpShelfX = -1.6f; // (the second shelf above, on the front wall)
    private float SideShelfZ => Far - 1.1f; // (the second below, on the left wall)

    private void FurnishRooms(List<Piece> into)
    {
        float f = 0.1f, mid = Depth / 2f;
        bool two = Plan.Floors == 2;
        // The table against the back wall, its two chairs before it; a candle, a plate and a bottle on it.
        float tx = 1.15f, tz = Far - 0.85f;
        Furnish("table_medium", new(tx, f, tz), 0f, TableTop);
        Furnish("chair", new(tx - 0.45f, f, tz - 1.05f), 0f, 1.23f * Unit);
        Furnish("chair", new(tx + 0.45f, f, tz - 1.05f), 0f, 1.23f * Unit);
        Furnish("candle_lit", new(tx - 0.3f, f + TableTop, tz - 0.2f), 0f, 0.25f);
        Furnish("plate_food_B", new(tx + 0.25f, f + TableTop, tz + 0.1f), 0.5f, 0.3f, byLength: true);
        Furnish("bottle_A_brown", new(tx + 0.5f, f + TableTop, tz - 0.25f), 0f, 0.25f);
        // The shelf with the lamp on the back wall, another by the door.
        Shelf(into, new(LampX, f, Far), 0, true);
        if (two)
        {
            Shelf(into, new(-InX, f, SideShelfZ), 3, false);
            Furnish("bottle_A_brown", new(-InX + 0.17f, f + ShelfTop, SideShelfZ - 0.2f), 0f, 0.22f);
        }
        Rug(into, -1.3f, 1.3f, 1.55f, 3.3f, f + 0.0f, 1);
        // A hanging on the left wall (or by the right window), a bed: above when there is a floor above.
        if (!two)
        {
            Furnish("bed_decorated", new(-InX + BedWide / 2f + 0.03f, f, Far - BedLong / 2f - 0.05f), MathF.PI, BedLong, byLength: true);
            Furnish(Hash(1, 5, 900) < 0.5f ? "banner_red" : "banner_green", new(InX - HungOff, f + 1.05f, Near + 0.95f), -MathF.PI / 2f, 1.45f);
            return;
        }
        Furnish(Hash(1, 5, 900) < 0.5f ? "banner_red" : "banner_green", new(-InX + HungOff, f + 1.05f, mid), MathF.PI / 2f, 1.5f);
        float up = FloorTop;
        Furnish("bed_decorated", new(InX - BedWide / 2f - 0.03f, up, Far - BedLong / 2f - 0.05f), MathF.PI, BedLong, byLength: true);
        Shelf(into, new(LampX, up, Far), 0, true);
        Shelf(into, new(UpShelfX, up, Near), 2, false);
        Furnish("candle_triple", new(UpShelfX + 0.15f, up + ShelfTop, Near + 0.17f), 0f, 0.22f);
        Rug(into, -1.6f, 0.75f, 1.5f, 3.8f, up, 2);
        Furnish(Hash(1, 6, 900) < 0.5f ? "banner_green" : "banner_blue", new(-InX + HungOff, up + 1.05f, 2.3f), MathF.PI / 2f, 1.45f);
    }

    // A shelf as the tower's, its middle `at` on a wall's inner face over a floor, turned from a back wall by quarters: 2 a front wall, 3 a left one.
    private void Shelf(List<Piece> into, Vector3 at, int quarter, bool lamp)
    {
        var shelf = new List<Piece>();
        Tower.Shelf(shelf, 0f, at.Y + ShelfTop, 0f);
        into.AddRange(shelf.Select(p => Shifted(TurnedAbout(p, quarter, Vector3.Zero), at with { Y = 0f })));
        if (lamp) _lamps.Add(new Vector3(at.X, at.Y + ShelfTop, at.Z - ShelfDeep / 2f));
    }

    // A rug of the tower's, with its border.
    private static void Rug(List<Piece> into, float rx0, float rx1, float rz0, float rz1, float f, int seed)
    {
        into.Add(Box(new(rx0 + 0.12f, f - 0.03f, rz0 + 0.12f), new(rx1 - 0.12f, f + 0.012f, rz1 - 0.12f), Wool with { Tint = 0.65f + 0.5f * Hash(seed, 1, 851) }, solid: false));
        foreach (var (a, b) in (ReadOnlySpan<(Vector2, Vector2)>)[(new(rx0, rz0), new(rx1, rz0 + 0.12f)), (new(rx0, rz1 - 0.12f), new(rx1, rz1)),
                     (new(rx0, rz0 + 0.12f), new(rx0 + 0.12f, rz1 - 0.12f)), (new(rx1 - 0.12f, rz0 + 0.12f), new(rx1, rz1 - 0.12f))])
            into.Add(Box(new(a.X, f - 0.03f, a.Y), new(b.X, f + 0.014f, b.Y), Wool with { Tint = 0.4f + 0.3f * Hash(seed, 2, 852) }, solid: false));
    }
}
