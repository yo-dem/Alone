using System.Numerics;

namespace Alone.World;

/// <summary>
/// What makes one house of the set: one storey or two, whether it has the little veranda at its side, drawn either way round,
/// its width and depth, and the seed of every irregularity (0: as first made).
/// </summary>
public sealed record DwellingPlan(int Seed = 0, int Floors = 2, bool Veranda = true, bool Flipped = false, float Half = 3.6f, float Depth = 6.4f, DwellingDetail Detail = DwellingDetail.None)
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
/// What a house has that the others of the set lack (3 November 2026, the hamlet under La Torre grown by four houses "con dettagli differenti
/// ma una base simile"): a stone chimney up the back wall, wooden shutters open beside the windows, a little roof of boards over the door
/// (only with a floor above: under the eaves it would be lost), a woodpile under a lean-to against the back wall, barrels or crates by the door.
/// </summary>
[Flags]
public enum DwellingDetail { None = 0, Chimney = 1, Shutters = 2, Canopy = 4, Woodpile = 8, Barrels = 16, Crates = 32 }

/// <summary>
/// How a hamlet is laid out: how many houses, how far along the lane the first, how far apart at least; <paramref name="Natural"/>: on the
/// land as made, its sites not yet known, and always on the tower's level (the towers of the world: <see cref="TowerField"/>);
/// <paramref name="Alleys"/>: how many short lanes branch off the lane, square to it, each with a house at its end looking down it and one beside it.
/// </summary>
public sealed record HamletRule(int Most, float First, float Apart, bool Natural, int Alleys = 0)
{
    /// <summary>The hamlet under the first tower: three houses along the lane, and two alleys off it with two houses each (3 November 2026).</summary>
    public static readonly HamletRule Under = new(3, 15f, 20f, false, 2);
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
    // (Leaves: the shutters open beside a window, 1 on its left, 2 on its right, DwellingDetail.Shutters.)
    private readonly record struct Hole(float At, float Half, float Sill, float Spring, float Bow, bool Door, int Seed, int Leaves = 0);
    private readonly List<Vector3> _lamps = new();
    private readonly List<Vector3> _torchHeads = new();
    private Vector3? _hearthFire; // (the fire's middle on the hearth, Hearth; the chimney's top over the flue, Chimney)
    private Vector3 _flueTop;
    // A fireplace only in a house of two storeys, its ground floor wide and the bed above (5 November 2026: "non mettere il camino nelle stanze
    // piccole e affollate. Mettilo solo dove c'è spazio lontano dalla porta e crea il comignolo"): on the back wall, the chimney outside it.
    private bool HasHearth => Plan.Floors == 2;
    private bool HasChimney => HasHearth || Plan.Detail.HasFlag(DwellingDetail.Chimney);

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
        if (_hearthFire is { } fire) AddHearthFire(fire, _flueTop);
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
        float reachable = length, lastJoint = joins ? end - 4f : reachable - LanePast; // (how far the lane could go on; where an alley may meet it at most)
        length = end;
        // (Before a door, out past the lane, nothing stands: no post, no wall, no other house.)
        bool BeforeDoor(Vector2 at) => houses.Cast<Building>().Append(tower).Any(b =>
        {
            Vector2 sill = b.Threshold(0f), way = Vector2.Normalize(b.Threshold(1f) - sill), d = at - sill;
            float before = Vector2.Dot(d, way), across = MathF.Abs(d.X * way.Y - d.Y * way.X);
            return before > -0.5f && before < DoorKeptFree && across < DoorKeptWide;
        });
        // (Alleys, 3 November 2026: "allarga il villaggio principale, crea altre 4 case con dettagli differenti ma una base simile, uniscile alle
        // altre attraverso i soliti sentieri e allarga le mura o cambiane la forma se necessario". Each a short straight way square off the lane,
        // one side and then the other, where it meets the lane at least AlleyApart from any other way, so no crossing has more than three ways;
        // at its end a house looking down it, the way ending at its door, and beside it a house square to it, its door to it.)
        int main = houses.Count;
        var alleys = new List<(Vector2 From, Vector2 To)>();
        var joints = houses.Select(h => Vector2.Dot(h.Threshold(Cobbled.FromDoor) - door, ahead)).Append(0f).ToList();
        DwellingPlan AlleyPlan(int k)
        {
            var plan = DwellingPlan.Vary(seed * 31 + (main + k) * 7 + 1) with { Detail = AlleyDetails[k] };
            return plan.Detail.HasFlag(DwellingDetail.Canopy) ? plan with { Floors = 2 } : plan;
        }
        bool Room(Vector2 at, int quarter, DwellingPlan plan, Dwelling? also, (Vector2 A, Vector2 B)? alley)
        {
            if (Vector2.Distance(at, start) < 12f) return false;
            foreach (var p in Footprint(at, quarter, plan, AlleyRoom))
            {
                if (tower.Covers(p.X, p.Y) || taken(p.X, p.Y) || houses.Any(h => h.Covers(p.X, p.Y)) || also?.Covers(p.X, p.Y) == true || BeforeDoor(p)) return false;
                if (Apart(p, door, door + ahead * (lastJoint + LanePast)) < Cobbled.LaneHalf + 1f || alleys.Any(a => Apart(p, a.From, a.To) < AlleyHalf + 1f)) return false;
                if (alley is var (a0, a1) && Apart(p, a0, a1) < AlleyHalf + 1f) return false;
            }
            return Level(terrain, at, (x, z) => taken(x, z) || tower.Covers(x, z), 6f, 5f, how.Natural) is { } mean && MathF.Abs(mean - level) <= MostBank;
        }
        bool Alley(float along, float turn, float reach)
        {
            int k = houses.Count - main;
            if (k + 1 >= AlleyDetails.Length) return false;
            Vector2 dir = aside * turn, foot = door + ahead * along;
            var endPlan = AlleyPlan(k);
            var endAt = foot + dir * (reach + endPlan.Depth / 2f);
            int endQuarter = QuarterToward(endAt, foot);
            if (!Room(endAt, endQuarter, endPlan, null, null)) return false;
            var last = new Dwelling(OriginFor(endAt, level, endQuarter, new Vector3(0f, 0f, endPlan.Depth / 2f)), endQuarter, level, endAt, endPlan) { _key = tower.Key is { } key ? $"{key} casa {houses.Count}" : null };
            Vector2 from = last.Threshold(Cobbled.FromDoor);
            float joint = Vector2.Dot(from - door, ahead);
            Vector2 to = door + ahead * joint;
            if (joint < AlleyFromTower || joint > lastJoint || joints.Any(j => MathF.Abs(j - joint) < AlleyApart)) return false;
            float span = Vector2.Distance(from, to);
            Vector2 way = (from - to) / span, across = new(-way.Y, way.X);
            for (float s = Cobbled.LaneHalf; s < span - 1f; s += 0.5f)
                foreach (float o in (ReadOnlySpan<float>)[-1f, 0f, 1f])
                {
                    var p = to + way * s + across * o * (AlleyHalf + 0.5f);
                    if (tower.Covers(p.X, p.Y) || taken(p.X, p.Y) || houses.Any(h => h.Covers(p.X, p.Y)) || height(p.X, p.Y) < TerrainField.WaterLevel + 0.4f) return false;
                }
            var sidePlan = AlleyPlan(k + 1);
            float nearer = Hash(seed, k, 805) < 0.5f ? -1f : 1f;
            for (float s = AlleySideFirst; s <= span - AlleySideLast; s += 1f)
                foreach (float u in (ReadOnlySpan<float>)[nearer, -nearer])
                {
                    var q = to + way * s;
                    var at = q + ahead * u * (Setback + sidePlan.Depth / 2f);
                    int quarter = QuarterToward(at, q);
                    if (!Room(at, quarter, sidePlan, last, (from, to))) continue;
                    houses.Add(last);
                    houses.Add(new Dwelling(OriginFor(at, level, quarter, new Vector3(0f, 0f, sidePlan.Depth / 2f)), quarter, level, at, sidePlan) { _key = tower.Key is { } name ? $"{name} casa {houses.Count}" : null });
                    alleys.Add((from, to));
                    joints.Add(joint);
                    return true;
                }
            return false;
        }
        float alleySide = Hash(seed, 3, 806) < 0.5f ? -1f : 1f;
        float firstAlong = onRise ? FirstHouseBelow : how.First - 4f;
        for (int a = 0; a < how.Alleys; a++)
        {
            // (The first a third of the way along the houses, the second three quarters, or as near as will do.)
            float aim = float.Lerp(firstAlong, past + 4f, a == 0 ? 0.3f : 0.75f);
            var alongs = Enumerable.Range(0, Math.Max(0, (int)(MathF.Min(past + AlleyBeyond, lastJoint) - firstAlong) + 1)).Select(i => firstAlong + i).OrderBy(l => MathF.Abs(l - aim)).ToList();
            foreach (float turn in (ReadOnlySpan<float>)[alleySide, -alleySide])
            {
                bool made = false;
                foreach (float along in alongs)
                {
                    for (float reach = AlleyLeast; !made && reach <= AlleyMost; reach += 2f) made = Alley(along, turn, reach);
                    if (made) break;
                }
                if (made) { alleySide = -turn; break; }
            }
        }
        // (An alley past the last house: the lane goes on past it, as it did past the last house.)
        foreach (float joint in joints.Skip(main + 1))
        {
            past = MathF.Max(past, joint);
            if (!joins) length = MathF.Min(reachable, MathF.Max(length, joint + LanePast));
        }
        var ways = new List<Cobbled.Way> { new(tower.Threshold(Cobbled.FromDoor), door + ahead * length, Cobbled.LaneHalf, !joins) };
        for (int i = 0; i < houses.Count; i++)
        {
            var from = houses[i].Threshold(Cobbled.FromDoor);
            if (i < main) ways.Add(new(from, door + ahead * Vector2.Dot(from - door, ahead), Cobbled.SpurHalf));
            else if ((i - main) % 2 == 0) ways.Add(new(alleys[(i - main) / 2].From, alleys[(i - main) / 2].To, AlleyHalf));
            else
            {
                var (a0, a1) = alleys[(i - main) / 2];
                var way = Vector2.Normalize(a0 - a1);
                ways.Add(new(from, a1 + way * Vector2.Dot(from - a1, way), Cobbled.SpurHalf));
            }
        }
        // (Thick posts with torches: along the lane, each side by turns, and by some of the houses, past their corners. Never before a door,
        // 3 November 2026: "c'è un palo di illuminazione proprio di fronte a una porta. Questo per regola non deve mai accadere": one that
        // would be goes a little along the lane, or is left out.)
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
            {
                var front = Vector2.Normalize(h.Threshold(1f) - h.Threshold(0f));
                var by = MathF.Abs(Vector2.Dot(front, ahead)) < 0.5f ? ahead : aside; // (across the house's front)
                Post(new Vector2(h.Middle.X, h.Middle.Z) + by * (Hash(seed, posts, 804) < 0.5f ? -1f : 1f) * (h.Half + 3f) + front * (h.Depth / 2f + 1f), posts);
            }
        // (Walls round it, under La Torre: out past the houses either side, along the lane past the last, a gate where the lane goes out;
        // where an alley goes off, the wall on that side steps out round its houses and back in past them.)
        float wallsFar = 0f;
        if (!how.Natural)
        {
            float far = past + WallsPast;
            var sides = new (float Near, float Wide, float From, float To)[] { (WallsLeast, 0f, float.MaxValue, float.MinValue), (WallsLeast, 0f, float.MaxValue, float.MinValue) };
            for (int i = 0; i < houses.Count; i++)
            {
                var h = houses[i];
                var f = tower.InFrame(h.Middle.X, h.Middle.Z);
                float reach = MathF.Max(h.Half, h.Depth / 2f), out_ = MathF.Abs(f.X) + reach + WallsOff, along = -f.Y;
                int s = f.X > 0f ? 0 : 1;
                far = MathF.Max(far, along + reach + WallsOff);
                if (i < main) sides[s].Near = MathF.Max(sides[s].Near, out_);
                else sides[s] = (sides[s].Near, MathF.Max(sides[s].Wide, out_), MathF.Min(sides[s].From, along - reach - WallsOff), MathF.Max(sides[s].To, along + reach + WallsOff));
            }
            foreach (var (from, to) in alleys)
            {
                var f = tower.InFrame(to.X, to.Y);
                int s = tower.InFrame(from.X, from.Y).X > 0f ? 0 : 1;
                sides[s] = sides[s] with { From = MathF.Min(sides[s].From, -f.Y - 3f), To = MathF.Max(sides[s].To, -f.Y + 3f) };
            }
            Tower.WallSide Side(int s) => new(MathF.Min(sides[s].Near, WallsMost), sides[s].Wide, sides[s].From, sides[s].To);
            wallsFar = far;
            tower.Enclose(Side(0), Side(1), onRise ? FirstGroundBelow - 2f : 0f, far, level, (x, z) =>
                !taken(x, z) && !tower.Covers(x, z) && !houses.Any(h => h.Covers(x, z) || h.PostFeet.Any(p => Vector2.DistanceSquared(p, new(x, z)) < 0.8f * 0.8f))
                && height(x, z) > TerrainField.WaterLevel + 0.3f && Vector2.Distance(new(x, z), start) > 2.5f && !BeforeDoor(new(x, z)));
        }
        // (Discs along the lane, one level: where they overlap there is no seam; as far as the walls. Along each alley too, to past its end.)
        var ground = new List<TerrainField.FlatSite>();
        for (float along = onRise ? FirstGroundBelow : 0f; along < MathF.Max(past + GroundEvery, wallsFar + GroundEvery / 2f); along += GroundEvery)
            ground.Add(new TerrainField.FlatSite((door + ahead * along).X, (door + ahead * along).Y, GroundFlat, GroundFlat + GroundMeet, level));
        foreach (var (from, to) in alleys)
        {
            float span = Vector2.Distance(from, to);
            for (float s = GroundEvery; s < span + GroundEvery; s += GroundEvery)
            {
                var p = to + (from - to) / span * MathF.Min(s, span + 4f);
                ground.Add(new TerrainField.FlatSite(p.X, p.Y, GroundFlat, GroundFlat + GroundMeet, level));
            }
        }
        return (houses, new Cobbled(ways, seed), ground);
    }

    // Points over the ground a house would take, all round it `margin` more (either way round: the stair on one side, the veranda on the other).
    private static IEnumerable<Vector2> Footprint(Vector2 at, int quarter, DwellingPlan plan, float margin)
    {
        var turn = Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f);
        float wide = plan.Half + VerandaOut + 0.3f + margin;
        for (float z = -margin - 0.6f; z <= plan.Depth + margin + 1f; z += 1f)
            for (float x = -wide; x <= wide; x += 1f)
            {
                var p = Vector3.Transform(new Vector3(x, 0f, z - plan.Depth / 2f), turn);
                yield return at + new Vector2(p.X, p.Z);
            }
    }

    // How far `p` is from the segment from `a` to `b`.
    private static float Apart(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
        return Vector2.Distance(p, a + ab * t);
    }

    // The four houses of the alleys, in order: the end of the first, the one beside it, the end of the second, the one beside it.
    private static readonly DwellingDetail[] AlleyDetails =
    [
        DwellingDetail.Chimney | DwellingDetail.Shutters,
        DwellingDetail.Canopy | DwellingDetail.Barrels,
        DwellingDetail.Woodpile | DwellingDetail.Chimney,
        DwellingDetail.Shutters | DwellingDetail.Canopy | DwellingDetail.Crates,
    ];
    private const float AlleyHalf = 0.9f, AlleyRoom = 2f, AlleyApart = 5f, AlleyFromTower = 9f, AlleyLeast = 16f, AlleyMost = 30f, AlleySideFirst = 9f, AlleySideLast = 5f, AlleyBeyond = 16f;
    private const float LaneMost = 70f, LanePast = 9f, LaneToPath = 16f, FirstHouseBelow = 33f, Setback = 5f, MostBank = 3f;
    private const float DoorKeptFree = 9f, DoorKeptWide = 1.6f; // (before a door, out to past the lane, nothing stands: no post, no wall)
    private const float WallsLeast = 14f, WallsMost = 17.5f, WallsOff = 4.5f, WallsPast = 7f; // (the walls round it: how far out either side of the lane, past the houses and the last of them)
    private const float PostEvery = 7f, PostFirst = 7f, PostOff = 1.9f, GroundEvery = 12f, FirstGroundBelow = 35f, GroundFlat = 19f, GroundMeet = 14f;

    private string? _key;
    public override string? Key => _key;

    protected override bool Covers(Vector3 p)
    {
        // (Past the back wall the chimney and the woodpile, before the front the barrels or crates by the door.)
        float back = Plan.Detail.HasFlag(DwellingDetail.Woodpile) ? 1.2f : HasChimney ? 1f : 0.4f;
        bool before = (Plan.Detail & (DwellingDetail.Barrels | DwellingDetail.Crates)) != 0 && p.X < -Half + 1.4f && p.Z > -1.8f;
        bool body = p.X > -Half - 0.4f && p.X < Half + 0.4f && (p.Z > -0.4f || before) && p.Z < Depth + back;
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
        bool shutters = Plan.Detail.HasFlag(DwellingDetail.Shutters);
        Hole Window(float at, float floor, int seed, int leaves = 3) => new(at, Tower.WindowHalf, floor + Tower.SideSill, floor + Tower.SideSpring, Tower.WindowBow, false, seed, shutters ? leaves : 0);
        float belly = FloorTop;

        // The walls round the ground floor, and above them round the floor above. (The front window's shutter on its right only: on its
        // left hangs the torch; none on the dormer's, too narrow for them.)
        Walls(into, 0, Low, belly, 0f, Wall, [Door(), Window(1.75f, 0f, 20, 2)]);
        Walls(into, 1, Low, belly, 0f, Wall, two ? [] : [Window(H - D / 2f, 0f, 22)]);
        Walls(into, 2, Low, belly, 0f, Wall, []);
        Walls(into, 3, Low, belly, 0f, Wall, [Window(D / 2f - H, 0f, 26)]);
        if (two)
        {
            Walls(into, 0, FloorTop, top, Up, UpWall, [Window(0.9f, FloorTop, 30, 0)]);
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
            // (From over the course of big stones along the foot, at most 0.44 m: from 0.3 the first sank into it and their faces crossed, 3 November 2026.)
            Quoins(corners, Corner(side), 0f, 0.46f, FloorTop - 0.3f, side * 10 + 200);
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
        if (HasChimney) Chimney(into);
        if (Plan.Detail.HasFlag(DwellingDetail.Woodpile)) Woodpile(into);
        if (Plan.Detail.HasFlag(DwellingDetail.Canopy) && two) Canopy(into);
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
                foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
                {
                    if ((h.Leaves & (s < 0f ? 1 : 2)) == 0) continue;
                    // (Clear of the corner stones at the wall's ends.)
                    float inner = s * (h.Half + 0.3f), outer = s * (h.Half + 0.3f + LeafWide);
                    float lo = MathF.Max(MathF.Min(inner, outer), from + 0.55f - h.At), hi = MathF.Min(MathF.Max(inner, outer), to - 0.55f - h.At);
                    if (hi - lo > 0.3f) Leaf(frame, lo, hi, h.Sill - 0.04f, h.Spring + 0.5f, off, h.Seed * 2 + (s < 0f ? 0 : 1));
                }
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
        // (Nor behind the hearth: one stood out flush with its blackened back and the two crossed, 5 November 2026.)
        float hearthX = MathF.Min(ChimneyX, InX - FireHalf - 0.12f);
        Course((a, y) => new(a, y, Far), -Vector3.UnitZ, Vector3.UnitX, -InX, InX, 1, (a, y) => MathF.Abs(a - LampX) < 0.75f && y > y0 + 0.5f && y < y0 + 1.3f
            || floor == 0 && HasHearth && MathF.Abs(a - hearthX) < FireHalf + 0.25f);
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
                // (Nor across the door of the floor above, over the landing: it lay across the threshold, 3 November 2026.)
                float doorFrom = UpDoorAt - UpDoorHalf - 0.04f, doorTo = UpDoorAt + UpDoorHalf + 0.04f;
                bool overDoor = HasStair && side == 1 && MathF.Abs(y - FloorTop) < 0.01f;
                if (overDoor && x >= doorFrom - 0.01f && x < doorTo) { x = doorTo; continue; }
                if (overDoor && x < doorFrom && x + length > doorFrom) length = doorFrom - x;
                // (Its top 3 to 5 cm over the ledge it lies on, so that, tilted as it is, it never comes down to it: within 2 cm of the ledge
                // and crossing it, the two weaved in and out in stripes, seen at the upper door, 3 November 2026.)
                band.Add(Lean(new(x + length / 2f, y + 0.03f + 0.02f * Hash(j, 4, 454) - tall / 2f, front + 0.01f - deep / 2f), new(length / 2f - 0.01f, tall / 2f, deep / 2f + 0.01f),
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
            // (Its top 2 cm under the slope of the boards and as steep, inside them: falling 5 cm less, it crossed them, 3 November 2026.)
            into.Add(new Piece(PieceKind.Ridge, new(s * (W - thick / 2f), Eaves - 0.02f, zc), new(run, rise, thick), rise, 0f, way, RubbleFace, RubbleFace, true, Wander: 0f));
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

    // ---- What one house has and the others lack (DwellingDetail) ----------------------------------------------------
    private const float LeafWide = 0.5f, ChimneyX = 1.7f, ChimneyRise = 1.6f, WoodFrom = 0.95f, CanopyHalf = 1.35f, CanopyOut = 1f, CanopyDrop = 0.45f;

    // A shutter open flat against the wall beside a window, from x0 to x1 (the window's middle at 0), its face a hand before the wall's at
    // `face`: upright boards, each its own width and shade, two battens across, an iron strap on each. (Paler, thicker and further out than at
    // first, 3 November 2026: thin and dark against the stone they were hardly seen.)
    private static void Leaf(List<Piece> into, float x0, float x1, float y0, float y1, float face, int seed)
    {
        float z1 = face - 0.03f, z0 = z1 - 0.075f;
        int boards = Math.Max(2, (int)MathF.Round((x1 - x0) / 0.15f));
        for (int i = 0; i < boards; i++)
        {
            float a = x0 + (x1 - x0) * i / boards, b = x0 + (x1 - x0) * (i + 1) / boards, drop = 0.03f * Hash(seed, i, 601);
            into.Add(Box(new(a + 0.006f, y0 + drop, z0 + 0.008f * Hash(seed, i, 602)), new(b - 0.006f, y1 - 0.04f * Hash(seed, i, 603), z1), Grain with { Tint = 1.1f + 0.3f * Hash(seed, i, 604) }, solid: false));
        }
        foreach (float y in (ReadOnlySpan<float>)[y0 + 0.22f, y1 - 0.26f])
        {
            into.Add(Box(new(x0 + 0.02f, y - 0.06f, z0 - 0.03f), new(x1 - 0.02f, y + 0.06f, z0 + 0.005f), Timber with { Tint = 0.85f + 0.2f * Hash(seed, (int)(y * 10f), 605) }, solid: false));
            into.Add(Box(new(x0 + 0.04f, y - 0.022f, z0 - 0.045f), new(x1 - 0.06f, y + 0.022f, z0 - 0.025f), Iron, solid: false));
        }
    }

    // A chimney up the back wall, outside it, ChimneyX to the left of its middle seen from behind: a broad breast of the walls' rubble to a
    // ledge of stone, then a narrower stack past the eaves, dark corner stones up it, a course out a hand at its top and a slate over the flue.
    // Built as a front wall and turned to the back.
    private void Chimney(List<Piece> into)
    {
        var c = new List<Piece>();
        float cx = -ChimneyX, top = Eaves + ChimneyRise, shoulder = Plan.Floors == 2 ? FloorTop - 0.6f : 1.9f, back = Plan.Floors == 2 ? Up + 0.06f : 0.12f;
        // (Course by course, each a little off the one below and of its own width, the whole narrowing and leaning a hand as it rises: no
        // edge runs straight from the foot to the top, 3 November 2026, the stack first built as one box: "niente spigoli verticali vivi".)
        int seed = Plan.Seed;
        float lean = (Hash(seed, 1, 605) < 0.5f ? -1f : 1f) * (0.008f + 0.008f * Hash(seed, 2, 605));
        int k = 0;
        for (float y = Low; y < shoulder - 0.05f; k++)
        {
            float h = y < 0f ? 0.3f - y : MathF.Min(0.35f + 0.2f * Hash(k, 1, 603), shoulder - y), t = MathF.Max(y, 0f) / shoulder;
            float half = 0.62f - 0.05f * t + 0.04f * (Hash(k, 2, 603) - 0.5f), mid = cx + 0.035f * (Hash(k, 3, 603) - 0.5f);
            c.Add(Box(new(mid - half, y, -0.78f + 0.04f * t + 0.03f * (Hash(k, 4, 603) - 0.5f)), new(mid + half, y + h, back), RubbleFace));
            y += h;
        }
        c.Add(Box(new(cx - 0.66f, shoulder, -0.82f), new(cx + 0.66f, shoulder + 0.13f, back), Rock(5, 600, 0.85f), MossTop));
        float off = 0f;
        for (float y = shoulder + 0.13f; y < top - 0.02f; k++)
        {
            float h = MathF.Min(0.22f + 0.14f * Hash(k, 1, 606), top - y), along = 0.24f + 0.12f * Hash(k, 2, 607), deep = 0.2f + 0.1f * Hash(k, 3, 608);
            float u = (y - shoulder) / MathF.Max(top - shoulder, 0.5f);
            off = lean * (y - shoulder) + 0.03f * (Hash(k, 4, 606) - 0.5f);
            float half = 0.45f - 0.04f * u + 0.03f * (Hash(k, 5, 606) - 0.5f), front = -0.6f + 0.03f * u + 0.03f * (Hash(k, 6, 606) - 0.5f), mid = cx + off;
            c.Add(Box(new(mid - half, y, front), new(mid + half, y + h, back), RubbleFace));
            foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
            {
                // (Long on the face and short on the side by turns, as the walls' corner stones.)
                bool face = (k + (s < 0f ? 0 : 1)) % 2 == 0;
                float x0 = mid + s * (half + 0.02f), x1 = mid + s * (half + 0.02f - (face ? along + 0.1f : deep));
                c.Add(Box(new(MathF.Min(x0, x1), y + 0.01f, front - 0.02f), new(MathF.Max(x0, x1), y + h - 0.01f, front + (face ? deep : along + 0.1f)), Rock(k, 609 + (s < 0f ? 0 : 1), 0.75f), solid: false));
            }
            y += h;
        }
        float cap = cx + off;
        c.Add(Box(new(cap - 0.53f, top, -0.68f), new(cap + 0.53f, top + 0.14f, back + 0.08f), Rock(6, 601, 0.8f), MossTop));
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
            c.Add(Box(new(cap + s * 0.22f - 0.07f, top + 0.14f, -0.42f), new(cap + s * 0.22f + 0.07f, top + 0.32f, -0.1f), Rock(7, 602 + (s < 0f ? 0 : 1), 0.8f), solid: false));
        c.Add(Lean(new(cap, top + 0.35f, -0.26f), new(0.36f, 0.03f, 0.26f), 0.02f, Slate));
        _flueTop = FacePoint(new(cap, top + 0.3f, -0.26f), 2);
        into.AddRange(c.Select(p => Face(p, 2)));
    }
    private static readonly Surface Slate = new(Stone.Slate, 0.58f, 2.0f); // (the hamlet walls' coping, Tower.Enclose)

    // A woodpile against the back wall, to the right of its middle seen from behind: logs with their cut ends out, row on row, each row
    // set into the one below, the top row ragged, on two sleepers; over it a lean-to of boards from the wall on two posts. Turned to the back.
    private void Woodpile(List<Piece> into)
    {
        var w = new List<Piece>();
        float x0 = WoodFrom, x1 = Half - 0.65f, z0 = -0.72f, z1 = -0.1f, high = 1.25f;
        foreach (float z in (ReadOnlySpan<float>)[z0 + 0.06f, z1 - 0.18f])
            w.Add(Box(new(x0 - 0.06f, 0f, z), new(x1 + 0.06f, 0.1f, z + 0.12f), Timber with { Tint = 0.55f }, solid: false));
        int k = 0, row = 0;
        for (float y = 0.1f; y < high - 0.08f; row++)
        {
            float r = 0.085f;
            for (float x = x0 + r + (row % 2) * r * 0.9f; x < x1 - r; k++)
            {
                float rr = 0.07f + 0.035f * Hash(k, 1, 611), long_ = z1 - z0 - 0.1f * Hash(k, 2, 612);
                bool ragged = y + 2f * r > high - 0.25f && Hash(k, 3, 613) < 0.35f;
                if (!ragged)
                    w.Add(new Piece(PieceKind.Drum, new(x, y + rr, z0 + 0.05f * Hash(k, 4, 614)), new(long_, 0f, 0f), rr, rr * (0.92f + 0.12f * Hash(k, 5, 615)), 2,
                        Timber with { Tint = 0.5f + 0.3f * Hash(k, 6, 616) }, Grain with { Tint = 0.85f + 0.3f * Hash(k, 7, 617) }, false));
                x += 2f * r + 0.004f;
            }
            y += 1.72f * r;
        }
        // The lean-to.
        float roofHigh = high + 0.65f, roofLow = high + 0.35f, out_ = z0 - 0.35f, slope = MathF.Atan2(roofHigh - roofLow, -out_), run = -out_ / MathF.Cos(slope) + 0.08f;
        int seed = 620;
        foreach (float x in (ReadOnlySpan<float>)[x0 - 0.05f, x1 + 0.05f])
            Rail(w, new(x, 0f, out_ + 0.1f), new(x, roofLow - 0.02f, out_ + 0.1f), 0.05f, ref seed, true);
        Rail(w, new(x0 - 0.2f, roofLow - 0.06f, out_ + 0.1f), new(x1 + 0.2f, roofLow - 0.06f, out_ + 0.1f), 0.055f, ref seed, false);
        for (float x = x0 - 0.2f; x < x1 + 0.2f - 0.05f;)
        {
            int j = (int)(x * 10f) + 70;
            float bw = MathF.Min(0.22f + 0.14f * Hash(j, 1, 621), x1 + 0.2f - x);
            w.Add(Tilt(new(x + bw / 2f, (roofHigh + roofLow) / 2f + 0.02f * Hash(j, 2, 622), out_ / 2f), new(bw / 2f - 0.006f, 0.03f, run / 2f), 0.02f * (Hash(j, 3, 623) - 0.5f), -slope, Grain with { Tint = 0.5f + 0.25f * Hash(j, 4, 624) }));
            x += bw;
        }
        into.AddRange(w.Select(p => Face(p, 2)));
        AddGuard(Face(Box(new(x0 - 0.1f, 0f, out_ + 0.05f), new(x1 + 0.1f, high + 0.4f, 0f), Grain), 2));
    }

    // A little roof of boards over the door, against the wall above the band, on two struts from beside the doorway: only with a floor
    // above (under the eaves of a single storey it would be lost).
    private void Canopy(List<Piece> into)
    {
        float x0 = DoorX - CanopyHalf, x1 = DoorX + CanopyHalf, high = FloorTop + 0.35f, low = high - CanopyDrop, slope = MathF.Atan2(CanopyDrop, CanopyOut), run = CanopyOut / MathF.Cos(slope) + 0.1f;
        int seed = 640;
        Rail(into, new(x0 - 0.1f, FloorTop + 0.2f, Up - 0.08f), new(x1 + 0.1f, FloorTop + 0.2f, Up - 0.08f), 0.07f, ref seed, false); // (the plate on the wall)
        float beamY = low - 0.15f, beamZ = -CanopyOut + 0.12f;
        Rail(into, new(x0 - 0.05f, beamY, beamZ), new(x1 + 0.05f, beamY, beamZ), 0.065f, ref seed, false);
        foreach (float x in (ReadOnlySpan<float>)[x0 + 0.15f, x1 - 0.15f])
            Rail(into, new(x, FloorTop - 0.95f, -0.04f), new(x, beamY - 0.04f, beamZ + 0.04f), 0.055f, ref seed, false);
        into.Add(Tilt(new((x0 + x1) / 2f, (high + low) / 2f - 0.03f, -CanopyOut / 2f + 0.02f), new(CanopyHalf + 0.12f, 0.025f, run / 2f), 0f, -slope, Planks with { Tint = 0.55f }));
        for (float x = x0 - 0.15f; x < x1 + 0.15f - 0.05f;)
        {
            int j = (int)(x * 10f) + 90;
            float bw = MathF.Min(0.2f + 0.15f * Hash(j, 1, 641), x1 + 0.15f - x);
            if (x1 + 0.15f - x - bw < 0.12f) bw = x1 + 0.15f - x;
            into.Add(Tilt(new(x + bw / 2f, (high + low) / 2f + 0.02f + 0.015f * Hash(j, 2, 642), -CanopyOut / 2f), new(bw / 2f - 0.006f, 0.03f, run / 2f + 0.02f * Hash(j, 3, 643)), 0.02f * (Hash(j, 4, 644) - 0.5f), -slope, Grain with { Tint = 0.5f + 0.25f * Hash(j, 5, 645) }));
            x += bw;
        }
    }

    // What stands outside by the door, left of it: barrels, a big one and a small one before it, or a stack of crates.
    private void Outside(float f)
    {
        if (Plan.Detail.HasFlag(DwellingDetail.Barrels))
        {
            Furnish("barrel_large", new(-Half + 0.55f, f, -0.6f), 0.4f, 0.95f);
            Furnish("barrel_small", new(-Half + 0.5f, f, -1.35f), 1.1f, 0.6f);
        }
        if (Plan.Detail.HasFlag(DwellingDetail.Crates))
            Furnish("crates_stacked", new(-Half + 0.65f, f, -0.75f), 0.15f, 1.1f);
    }

    // The stair up the left face, stone built up from below the ground, to a landing before the door of the floor above.
    private void Stair(List<Piece> into)
    {
        float x0 = -Half - StairWide, x1 = -Half + 0.02f;
        // (The treads as dark as the corner stones, as the tower's: 6 November 2026.)
        for (int i = 0; i < StairSteps; i++)
        {
            float z = StairFootZ + i * StairTread;
            into.Add(Box(new(x0, Low, z), new(x1, (i + 1) * StairRise, z + StairTread), RubbleFace, Rock(StairSteps - i, 480, QuoinShade)));
        }
        into.Add(Box(new(x0, Low, LandingFrom), new(-Half + Up + 0.05f, FloorTop, LandingTo), RubbleFace, Rock(2, 481, QuoinShade)));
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
        // (Its ends 3 to 6 cm past the posts' middles, inside them: up to 9 they came out flush with a post's face and, askew, crossed it, 3 November 2026.)
        float flat = MathF.Sqrt(along.X * along.X + along.Z * along.Z), length = along.Length() + 0.06f + 0.06f * Hash(seed, 1, 511);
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
    private const float TableZ = 3f; // (along the left wall, between the door's sweep and the shelf by the back)
    private const float FireHalf = 0.78f, FireMouth = 0.45f, FireDeep = 0.62f, MantelLow = 1f, MantelHigh = 0.2f;
    private const float ChestHigh = 0.75f, ChestDeep = ChestHigh * 1.25f / 1.3f; // (the model 1.3 tall with its domed lid, 1.25 deep)
    private const float Unit = 0.7f, TableTop = 1f * Unit, BedLong = 1.9f, BedWide = BedLong * 2.61f / 3.06f, ShelfTop = 1.05f, ShelfDeep = 0.34f, HungOff = 0.14f;
    private float LampX => Plan.Floors == 2 ? -1.3f : -0.55f;
    private const float UpShelfX = -1.6f; // (the second shelf above, on the front wall)
    private float SideShelfZ => Far - 1.1f; // (the second below, on the left wall)

    private void FurnishRooms(List<Piece> into)
    {
        float f = 0.1f, mid = Depth / 2f;
        bool two = Plan.Floors == 2;
        Outside(0f);
        // The table against the back wall, its two chairs before it; a candle, a plate and a bottle on it. With a hearth on the back wall, the
        // table against the left one, its chairs before it toward the room (the table turned a quarter: its frame's −z is the room).
        int turn = HasHearth ? 3 : 0;
        float tx = HasHearth ? -InX + 0.85f : 1.15f, tz = HasHearth ? TableZ : Far - 0.85f, face = HasHearth ? -MathF.PI / 2f : 0f;
        Vector3 AtTable(float x, float y, float z) => new Vector3(tx, y, tz) + (turn == 0 ? new Vector3(x, 0f, z) : new Vector3(-z, 0f, x));
        Furnish("table_medium", AtTable(0f, f, 0f), face, TableTop);
        Furnish("chair", AtTable(-0.45f, f, -1.05f), face, 1.23f * Unit);
        Furnish("chair", AtTable(0.45f, f, -1.05f), face, 1.23f * Unit);
        Furnish("candle_lit", AtTable(-0.3f, f + TableTop, -0.2f), face, 0.25f);
        Furnish("plate_food_B", AtTable(0.25f, f + TableTop, 0.1f), face + 0.5f, 0.3f, byLength: true);
        Furnish("bottle_A_brown", AtTable(0.5f, f + TableTop, -0.25f), face, 0.25f);
        if (HasHearth) Hearth(into, new(MathF.Min(ChimneyX, InX - FireHalf - 0.12f), f, Far));
        // The shelf with the lamp on the back wall, another by the door.
        Shelf(into, new(LampX, f, Far), 0, true);
        if (two)
        {
            Shelf(into, new(-InX, f, SideShelfZ), 3, false);
            Furnish("bottle_A_brown", new(-InX + 0.17f, f + ShelfTop, SideShelfZ - 0.2f), 0f, 0.22f);
        }
        Rug(into, -1.3f, 1.3f, 1.55f, 3.3f, f + 0.0f, 1);
        // A chest against the right wall by the front, its lid towards the room (5 November 2026), a store.
        AddChest(new(InX - ChestDeep / 2f - 0.3f, f, Near + 0.75f), -MathF.PI / 2f, ChestHigh);
        // A hanging on the left wall (or by the right window), a bed: above when there is a floor above.
        if (!two)
        {
            Furnish("bed_decorated", new(-InX + BedWide / 2f + 0.03f, f, Far - BedLong / 2f - 0.05f), MathF.PI, BedLong, byLength: true);
            Furnish(Hash(1, 5, 900) < 0.5f ? "banner_red" : "banner_green", new(InX - HungOff, f + 1.05f, Near + 0.95f), -MathF.PI / 2f, 1.45f);
            return;
        }
        Furnish(Hash(1, 5, 900) < 0.5f ? "banner_red" : "banner_green", new(-InX + HungOff, f + 1.05f, mid + 0.4f), MathF.PI / 2f, 1.5f);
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

    // A fireplace of the walls' stone, its back on the back wall's inner face at `at`, before the chimney (5 November 2026: Quaternius' marble one "non mi
    // piace... sono certo sarai più bravo a crearne uno compatibile con le case"): a hearth of three slabs a little out of line, two jambs
    // course by course of the corner stones' rock, a hand apart (each course its own width and depth: no edge straight from foot to top), the back
    // blackened, a beam of timber across for a mantel, over it the breast of the walls' rubble narrowing and stepping back up to the
    // ceiling, three logs on a bed of ash, where the fire is lit (_hearthFire).
    private void Hearth(List<Piece> into, Vector3 at)
    {
        var h = new List<Piece>();
        float f = at.Y, top = FloorTop - 0.02f, mantel = f + MantelLow, mouthTop = mantel;
        int seed = Plan.Seed;
        float x = -FireHalf - 0.08f;
        for (int i = 0; i < 3; i++)
        {
            float w = i == 2 ? FireHalf + 0.08f - x : (2f * FireHalf + 0.16f) * (0.3f + 0.08f * Hash(seed, i, 701));
            h.Add(Box(new(x + 0.01f, f - 0.03f, -FireDeep - 0.2f - 0.05f * Hash(seed, i, 702)), new(x + w - 0.01f, f + 0.07f + 0.025f * Hash(seed, i, 703), 0f), Rock(i, 704, 0.8f)));
            x += w;
        }
        int k = 0;
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
            for (float y = f + 0.07f; y < mantel - 0.03f; k++)
            {
                float ch = MathF.Min(0.26f + 0.1f * Hash(seed, k, 711), mantel - y);
                float inner = FireMouth + 0.03f * (Hash(seed, k, 712) - 0.5f), outer = FireHalf + 0.05f * (Hash(seed, k, 713) - 0.5f);
                h.Add(Box(new(MathF.Min(s * inner, s * outer), y + 0.006f, -FireDeep - 0.04f * Hash(seed, k, 714)), new(MathF.Max(s * inner, s * outer), y + ch - 0.006f, 0f), Rock(k, 715, 0.78f + 0.2f * Hash(seed, k, 716))));
                y += ch;
            }
        // The back, black with soot; the ash; three logs, two side by side and one across them.
        h.Add(Box(new(-FireMouth - 0.02f, f + 0.07f, -0.05f), new(FireMouth + 0.02f, mouthTop, 0f), Rock(3, 720, 0.25f), solid: false));
        // (The ash a little over the highest slab's top: level with it, the two flickered, 6 November 2026.)
        float ash = f + 0.07f + 0.025f + 0.015f;
        h.Add(Box(new(-FireMouth + 0.04f, f + 0.07f, -FireDeep + 0.08f), new(FireMouth - 0.04f, ash, -0.06f), Rock(4, 721, 0.35f), solid: false));
        foreach (var (lx, ly, lz, r, len) in (ReadOnlySpan<(float, float, float, float, float)>)[(-0.13f, 0f, -0.5f, 0.065f, 0.4f), (0.12f, 0f, -0.48f, 0.07f, 0.38f), (0f, 0.11f, -0.46f, 0.055f, 0.36f)])
            h.Add(new Piece(PieceKind.Drum, new(lx, ash + ly, lz), new(len, 0f, 0f), r, r * 0.93f, 2, Timber with { Tint = 0.45f + 0.2f * Hash(seed, (int)(lx * 100f), 722) }, Grain with { Tint = 0.7f }, false));
        // The mantel: a beam across, a hand out past the jambs, its ends cut each its own way.
        h.Add(Lean(new(0.02f * (Hash(seed, 1, 730) - 0.5f), mantel + MantelHigh / 2f, -FireDeep / 2f - 0.05f), new(FireHalf + 0.1f, MantelHigh / 2f, FireDeep / 2f + 0.05f), 0.006f * (Hash(seed, 2, 730) - 0.5f), Timber with { Tint = 0.65f }, solid: true));
        // The breast, course by course up to the ceiling, narrowing and stepping back a little (a hand in all: more, each course's ledge read as a pale line).
        for (float y = mantel + MantelHigh; y < top - 0.02f; k++)
        {
            float ch = MathF.Min(0.3f + 0.15f * Hash(seed, k, 731), top - y), t = (y - mantel) / MathF.Max(top - mantel, 0.5f);
            float half = FireHalf - 0.12f - 0.12f * t + 0.03f * (Hash(seed, k, 732) - 0.5f), mid = 0.03f * (Hash(seed, k, 733) - 0.5f);
            h.Add(Box(new(mid - half, y, -FireDeep + 0.1f + 0.05f * t + 0.012f * Hash(seed, k, 734)), new(mid + half, y + ch, 0f), RubbleFace));
            y += ch;
        }
        into.AddRange(h.Select(p => Shifted(p, at with { Y = 0f })));
        _hearthFire = at + new Vector3(0f, 0.1f, -0.36f);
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
