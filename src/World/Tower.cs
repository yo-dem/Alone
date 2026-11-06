using System.Numerics;

namespace Alone.World;

/// <summary>
/// "La Torre": a ruined watchtower near the start (26 October 2026, after the user's photograph of
/// a painted model, "The Bastion Tower": "una torre che abbia l'aspetto di questa, nella forma e nel
/// colore"; the floor above to walk in too since 28 October 2026). A square tower of rubble with big corner
/// stones; a pointed doorway framed by voussoirs under a shield, the door of planks and iron straps;
/// a timber band at the first floor, a pointed window barred with iron above; a timber hoarding on
/// struts round the top, a balcony out to one side, a broken parapet with a stone pillar and split
/// posts; a ruined wall to the right and a lean-to on posts to the left. Two rooms inside, floored with boards,
/// the lower lit by two barred windows, a stone stair up to the upper, a lamp on a shelf in each. Turned so the door faces the start (see
/// <see cref="Building"/> for the frame, the door and the room).
/// </summary>
/// <summary>
/// What makes one tower of the family (29 October 2026: "varianti di questa torre sparse nella mappa", from saved
/// models with variations, in the same style for now): the ground floor's height to its ceiling, the floor above's,
/// whether it is drawn the other way round (the stair on the right), which of its parts stand (the timber hoarding round
/// the top, the balcony, the lean-to, the ruined wall to the side, the low one behind, the stone pillar on the parapet),
/// how far the parapet has fallen (<paramref name="Ruin"/> 0 to 1), whether the rooms are furnished, and the seed of
/// every irregularity (0: the stones and boards as first made). The defaults are "La Torre" as approved
/// (<see cref="TowerPlan.Bastion"/>).
/// </summary>
public sealed record TowerPlan(string Name, int Seed = 0, float FloorTop = 5.4f, float Upper = 6.2f, bool Flipped = false,
    bool Hoarding = true, bool Balcony = true, bool LeanTo = true, bool RuinedWall = true, bool LowWall = true, bool Pillar = true,
    float Ruin = 0f, bool Furnished = true, float Half = 3.4f, float StoneShade = 1f, float WoodShade = 1f, bool Roof = false,
    int Floors = 1, bool StairForward = false, int FloorsMost = 1, bool Barn = false, bool Armory = false, bool Brazier = false,
    bool Collapsed = false, int Beds = 1)
{
    // (29 October 2026, "rendi ben variabili le altre torri, sia nella disposizione delle scale che nel numero di piani che
    // nell'arredamento": Floors, the rooms above the ground floor, sharing Upper; StairForward, the outer stair rising along
    // the left face toward the front, then on round the tower the other way. The same evening, "la torre base resti come
    // l'abbiamo fatta e... tutte le altre abbiano più o meno piani, magari Vedetta, Fattoria, Presidio, Rudere", the Bastion
    // a fifth kind: each kind its own floors, Floors to FloorsMost, and its own things: Barn, a shed of hay and wood beside;
    // Armory, the room above the bedroom a store of arms; Brazier, one on the top; Collapsed, the last room's roof half
    // fallen and the rooms bare but for the bed and the lamp ("nessun rudere è proprio senza arredi. Almeno il letto e una
    // lampada ci deve essere sempre"); Beds, how many in the bedroom.)
    /// <summary>"La Torre" as the user approved it (the local git tag la-torre, and since).</summary>
    public static readonly TowerPlan Bastion = new("Bastione", FloorsMost: 2);

    // The kinds (29 October 2026, step 2: "modelli salvati più variazioni", in the Bastion's style; their kinds the same
    // evening). A lookout, tall and narrow, two or three rooms up, its hoarding whole, a brazier on the top; a fortified
    // farm, low and wide under a slate roof, one room up, the pen behind and a barn beside; a garrison post with balcony,
    // a dormitory and an armoury above; a ruin, its top bare and fallen, the last room half open to the sky.
    // (30 October 2026: "tutte e 3 identiche": each kind its own width.)
    public static readonly TowerPlan Lookout = new("Vedetta", FloorTop: 5.6f, Upper: 7.6f, Balcony: false, LeanTo: false, RuinedWall: false, Pillar: false, Ruin: 0.1f, Half: 3.0f, StoneShade: 0.9f,
        Floors: 2, FloorsMost: 3, Brazier: true);
    public static readonly TowerPlan Farm = new("Fattoria", FloorTop: 4.8f, Upper: 4.3f, Hoarding: false, Balcony: false, LeanTo: true, RuinedWall: false, Pillar: false, Half: 3.9f,
        StoneShade: 1.05f, WoodShade: 1.15f, Roof: true, Barn: true);
    public static readonly TowerPlan Ruined = new("Rudere", FloorTop: 5.0f, Upper: 5.6f, Hoarding: false, Balcony: false, LeanTo: false, Ruin: 0.85f, Half: 3.6f, StoneShade: 0.82f, WoodShade: 0.8f,
        FloorsMost: 2, Collapsed: true);
    public static readonly TowerPlan Garrison = new("Presidio", FloorTop: 5.2f, Upper: 7.6f, RuinedWall: false, LowWall: false, Pillar: false, Ruin: 0.3f, Half: 3.8f, StoneShade: 1.08f, WoodShade: 1.1f,
        Floors: 2, FloorsMost: 2, Armory: true, Beds: 2);
    public static readonly TowerPlan[] Models = [Bastion, Lookout, Farm, Ruined, Garrison];

    /// <summary>
    /// A tower of the family from <paramref name="seed"/> (never 0): one of the <see cref="Models"/>, varied within safe
    /// bounds (its own number of floors within its kind's, the floors' heights, drawn either way round, now and then a part
    /// of it standing or gone, the parapet a little more or less fallen) and with its own stones and boards.
    /// </summary>
    public static TowerPlan Vary(int seed)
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
        var model = Models[(int)(R(1) * Models.Length) % Models.Length];
        bool Now(bool was, int salt) => R(salt) < SwapChance ? !was : was;
        // (Its floors within its kind's; one room above as tall as the model's, two or more each some 3.6 to 4 m.)
        int floors = Math.Min(model.Floors + (int)(R(15) * (model.FloorsMost - model.Floors + 1)), model.FloorsMost);
        bool hoarding = model.Hoarding;
        return model with
        {
            Seed = seed == 0 ? 1 : seed,
            FloorTop = Math.Clamp(model.FloorTop + 0.6f * (R(2) - 0.5f), 4.8f, 5.8f),
            Upper = floors == 1 ? Math.Clamp(model.Upper + 0.8f * (R(3) - 0.5f), 4.0f, 8.6f) : floors * (3.6f + 0.4f * R(3)),
            Floors = floors,
            StairForward = R(16) < 0.5f,
            Flipped = R(4) < 0.5f,
            Balcony = Now(model.Balcony, 5) && hoarding, // (the balcony stands out from the hoarding's floor)
            LeanTo = model.Barn || Now(model.LeanTo, 6), // (the farm's pen always)
            RuinedWall = !model.Barn && Now(model.RuinedWall, 7), // (the farm's barn stands there)
            LowWall = Now(model.LowWall, 8),
            Pillar = Now(model.Pillar, 9),
            Ruin = Math.Clamp(model.Ruin + 0.3f * (R(10) - 0.5f), 0f, 0.95f),
            Furnished = true, // (always: "devono... contenere sempre almeno gli arredamenti base")
            // (The farm always under its roof; never the lookout, its brazier on the top, nor the ruin, its top fallen.)
            Roof = model.Roof || !model.Brazier && !model.Collapsed && R(14) < RoofChance,
            Half = Math.Clamp(model.Half + 0.4f * (R(11) - 0.5f), 2.9f, 3.9f),
            StoneShade = Math.Clamp(model.StoneShade * (0.85f + 0.3f * R(12)), 0.72f, 1.18f),
            WoodShade = Math.Clamp(model.WoodShade * (0.8f + 0.4f * R(13)), 0.65f, 1.25f),
        };
    }
    private const float SwapChance = 0.2f; // (how often a part of a model stands where it did not, or is gone)
    private const float RoofChance = 0.3f; // (how often a tower whose model has none has a roof)
}

public sealed partial class Tower : Building
{
    public const float Wall = 0.9f; // the walls' thickness
    /// <summary>The body's half width and its depth (3.4 and 6.8 for the first; a tower's own since 30 October 2026).</summary>
    public float Half { get; }
    public float Depth => 2f * Half;
    /// <summary>What this tower is made from.</summary>
    public TowerPlan Plan { get; }
    /// <summary>The ground floor's ceiling and the hoarding's floor (5.4 and 11.6 m for the first).</summary>
    public float FloorTop { get; }
    public float Top { get; }
    // The walls above: a hand in from those below (Up), UpWall thick, the front's inner face; the shelf up there. (The front was
    // 0.8 thick until 29 October 2026: the rooms above square, their furniture turns with their doors.)
    private const float Up = 0.1f, UpWall = 0.7f, UpFront = Up + UpWall, UpShelfX = 1.4f;
    public const float DoorHalf = 0.7f, DoorSpring = 1.6f, DoorBow = 1.1f; // the doorway's half width, where its arch springs, its arcs' radius
    private const float Clear = 10f; // trees keep this far from the middle, and the ground within it is gentle enough to level
    public override string Name => "Torre";

    private Tower(Vector3 origin, int quarter, float level, Vector2 middle, TowerPlan plan) : base(origin, quarter, level, middle, 9f, 18f, Clear, plan.Flipped)
    {
        (Plan, FloorTop, Half) = (plan, plan.FloorTop, plan.Half);
        Top = plan.FloorTop + plan.Upper;
        using var variant = Varied(plan.Seed);
        Lay();
        var pieces = new List<Piece>();
        Build(pieces);
        if (plan.StoneShade != 1f || plan.WoodShade != 1f) for (int i = 0; i < pieces.Count; i++) pieces[i] = Shaded(pieces[i]);
        // A torch either side of the door.
        float torchAt = MathF.Min(1.75f, Half - 1f);
        foreach (float x in (ReadOnlySpan<float>)[-torchAt, torchAt]) WallTorch(pieces, new Vector3(x, TorchHigh, -0.24f), 0f);
        var door = new List<Piece>();
        var block = Door(door);
        Assemble(pieces, door, block, new Vector3(-DoorHalf + 0.08f, 0f, 0.79f), new Vector3(0f, 1.3f, 0.79f),
            new Vector3(-Half + Wall - 0.3f, -0.3f, Wall - 0.12f), new Vector3(Half - Wall + 0.3f, Top - 0.2f, Depth - Wall + 0.3f)); // (every floor, since 28 October 2026; above the ground floor's ceiling once: between its boards what is over them showed lit; under the roof's top since 29 October, the terrace out in the light)
        foreach (float x in (ReadOnlySpan<float>)[-torchAt, torchAt]) AddTorch(new Vector3(x, TorchHigh, -0.24f));
        PlaceLamp(new Vector3(ShelfX, ShelfTop, Depth - Wall - ShelfDeep / 2f));
        foreach (var lamp in _upLamps) PlaceLamp(lamp);
        // The door of each floor above (28 October 2026, "dai una porta anche al piano di sopra"), in the doorway from the
        // outer stair: made as a front door in a wall from Up to Up + UpWall, moved across and turned to its face, opening
        // into the room.
        foreach (var (face, t, floor) in _upDoors)
        {
            var upper = new List<Piece>();
            var upperBlock = Door(upper, UpDoorHalf, floor + UpDoorSpring, UpDoorBow, floor, 0.62f, 0.74f, 0.01f);
            var across = new Vector3(Dir * t, 0f, 0f);
            AddDoor(upper.Select(p => Face(Shifted(p, across), face)).ToList(), Face(Shifted(upperBlock, across), face),
                FacePoint(new Vector3(-UpDoorHalf + 0.08f, floor, 0.68f) + across, face), FacePoint(new Vector3(0f, floor + 1.3f, 0.68f) + across, face),
                new Vector3(0f, floor + 1f, Depth / 2f));
        }
        foreach (var make in _props) make();
    }

    /// <summary>The levels of the floors (the ground floor's 0, then each floor above, its boards' top) and, last, the top's.</summary>
    public float FloorAt(int k) => k <= 0 ? 0f : k > Plan.Floors ? Top : FloorTop + (k - 1) * Plan.Upper / Plan.Floors;
    private readonly List<Vector3> _upLamps = new();
    private readonly List<Action> _props = new(); // (doors of furniture, made after the rooms' doors so those keep their numbers)

    // The wardrobe upstairs (Furnish), a store (28 October 2026: "l'armadio sopra deve potersi aprire e fornire nuovo spazio
    // per inserire oggetti"): two doors of two boards each, hinged at its sides, swinging out into the room, an iron handle
    // by the middle of each; the action key looking at it opens them and the store behind (Building.Store).
    // (On the left wall at the end away from the door: toward the front when the stair rises toward the back, as on the first.)
    private const float WardrobeDeep = 0.62f, WardrobeLong = 1.4f;
    private float WardrobeFrom => Plan.StairForward ? UpBack - 0.5f - WardrobeLong : 1.3f;
    private float WardrobeTo => WardrobeFrom + WardrobeLong;
    private float UpIn => Half - Up - UpWall; // (the rooms above: inner faces across at ±UpIn, front and back at UpFront and UpBack: ±2.6, 0.8 and 6.0 for the first)
    private float UpBack => Depth - Up - UpWall;
    private float WardrobeFront => -UpIn + WardrobeDeep; // (-1.98 for the first)
    private void WardrobeDoors()
    {
        float f = FloorTop, mid = (WardrobeFrom + WardrobeTo) / 2f, x0 = WardrobeFront, x1 = WardrobeFront + 0.03f;
        var room = new Vector3(0f, f + 1f, mid); // (they open toward the middle of the room)
        var doors = new List<int>();
        foreach (var (from, to, hinge, handle, k) in (ReadOnlySpan<(float, float, float, float, int)>)[(WardrobeFrom + 0.05f, mid - 0.01f, WardrobeFrom + 0.05f, mid - 0.08f, 0), (mid + 0.01f, WardrobeTo - 0.05f, WardrobeTo - 0.05f, mid + 0.08f, 1)])
        {
            var leaf = new List<Piece>();
            float split = from + (to - from) * (0.42f + 0.16f * Hash(k, 1, 691));
            leaf.Add(Box(new(x0, f + 0.12f, from), new(x1, f + 1.85f, split - 0.004f), Grain with { Tint = 0.66f + 0.2f * Hash(k, 2, 692) }, solid: false));
            leaf.Add(Box(new(x0, f + 0.12f, split + 0.004f), new(x1 - 0.004f, f + 1.85f, to), Grain with { Tint = 0.7f + 0.2f * Hash(k, 3, 693) }, solid: false));
            foreach (float y in (ReadOnlySpan<float>)[0.35f, 1.55f])
                leaf.Add(Box(new(x1, f + y, from + 0.03f), new(x1 + 0.02f, f + y + 0.08f + 0.02f * Hash(k, (int)(y * 10f), 694), to - 0.03f), Timber with { Tint = 0.6f }, solid: false));
            leaf.Add(Box(new(x1, f + 0.95f, handle - 0.015f), new(x1 + 0.04f, f + 1.15f, handle + 0.015f), Iron, solid: false));
            var block = Box(new(x0, f + 0.12f, from), new(x1, f + 1.85f, to), Grain);
            doors.Add(AddDoor(leaf, block, new(x0 + 0.015f, f, hinge), new((x0 + x1) / 2f, f + 1f, (from + to) / 2f), room, prop: true));
        }
        AddStore(new(WardrobeFront, f + 1f, mid), [.. doors]);
    }

    // A piece in this tower's shades of stone and wood (30 October 2026: each tower its own colours; the rest as it is).
    private Piece Shaded(Piece p)
    {
        Surface Shade(Surface s) => s.Stone switch
        {
            Stone.Rubble or Stone.Moss or Stone.Boulder or Stone.BoulderWarm or Stone.Cobbles => s with { Tint = s.Tint * Plan.StoneShade },
            Stone.Grain or Stone.Timber or Stone.Planks => s with { Tint = s.Tint * Plan.WoodShade },
            _ => s,
        };
        return p with { Side = Shade(p.Side), Top = Shade(p.Top) };
    }

    // A point of the front face turned to another face (as Face turns a piece).
    private Vector3 FacePoint(Vector3 p, int side)
    {
        var pivot = new Vector3(0f, 0f, Depth / 2f);
        return pivot + Vector3.Transform(p - pivot, Matrix4x4.CreateRotationY(side * MathF.PI / 2f));
    }

    protected override bool Covers(Vector3 p)
    {
        bool body = p.X > -Half - 0.4f && p.X < Half + 0.4f && p.Z > -0.4f && p.Z < Depth + 0.4f;
        bool leanTo = Plan.LeanTo && p.X > PenFrom - 0.4f && p.X < PenTo + 0.4f && p.Z > Depth && p.Z < Depth + 3.0f; // (behind)
        bool barn = Plan.Barn && p.X > Half && p.X < Half + BarnOut + 0.6f && p.Z > BarnFrom - 0.6f && p.Z < BarnTo + 0.6f; // (beside, on the right)
        bool walls = Plan.RuinedWall && p.X > Half && p.X < Half + 5.2f && p.Z > 0.1f && p.Z < 1.6f || LowWallStands && p.X > -Half - 3.8f && p.X < -Half && p.Z > Depth - 1.3f && p.Z < Depth + 0.2f;
        foreach (var (min, max) in _stairFeet)
            if (p.X > min.X - 0.3f && p.X < max.X + 0.3f && p.Z > min.Y - 0.3f && p.Z < max.Y + 0.3f) return true;
        return body || leanTo || barn || walls;
    }

    // The pen behind (Pen): its floor bare earth, dark ("il pavimento sia di terra brulla"), no tuft in it.
    protected override bool Earth(Vector3 p) => Plan.LeanTo && p.X > PenFrom - 0.2f && p.X < PenTo + 0.2f && p.Z > Depth - 0.2f && p.Z < Depth + PenDeep + 0.3f
        || Plan.Barn && p.X > Half - 0.2f && p.X < Half + BarnOut + 0.3f && p.Z > BarnFrom - 0.3f && p.Z < BarnTo + 0.3f; // (and the barn's floor)

    /// <summary>
    /// Where the tower stands in the world of <paramref name="seed"/>: some 24 to 40 m from the start,
    /// on dry ground gentle enough to level (none where <paramref name="taken"/>: a path, a clearing),
    /// the door turned to the start. None if no place will do.
    /// </summary>
    public static Tower? Place(TerrainField terrain, Vector2 start, Func<float, float, bool> taken, int seed, TowerPlan? plan = null)
    {
        float first = Hash(seed, 0, 301) * MathF.Tau;
        foreach (float distance in (ReadOnlySpan<float>)[26f, 32f, 40f])
        for (int i = 0; i < 16; i++)
        {
            float a = first + i * MathF.Tau / 16f;
            var at = start + new Vector2(MathF.Cos(a), MathF.Sin(a)) * distance;
            if (Level(terrain, at, taken, Clear, 4f) is not { } level) continue;
            int quarter = QuarterToward(at, start);
            return new Tower(OriginFor(at, level, quarter, new Vector3(0f, 0f, (plan ?? TowerPlan.Bastion).Half)), quarter, level, at, plan ?? TowerPlan.Bastion);
        }
        return null;
    }

    /// <summary>
    /// A tower of <paramref name="plan"/> as near <paramref name="at"/> as the ground allows (within <paramref name="search"/> m,
    /// on dry ground gentle enough to level, none where <paramref name="taken"/>), the door turned to <paramref name="toward"/>.
    /// None if no place will do.
    /// </summary>
    /// <param name="natural">The ground read as made, without levelled sites (<see cref="TowerField"/>: chosen before any is known).</param>
    public static Tower? PlaceNear(TerrainField terrain, Vector2 at, Vector2 toward, Func<float, float, bool> taken, TowerPlan plan, float search = 12f, bool natural = false, string? key = null)
    {
        for (float r = 0f; r <= search; r += 3f)
        for (int i = 0, n = r == 0f ? 1 : 12; i < n; i++)
        {
            float a = i * MathF.Tau / n;
            var here = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            if (Level(terrain, here, taken, Clear, 4f, natural) is not { } level) continue;
            int quarter = QuarterToward(here, toward);
            return new Tower(OriginFor(here, level, quarter, new Vector3(0f, 0f, plan.Half)), quarter, level, here, plan) { _key = key };
        }
        return null;
    }
    private string? _key;
    public override string? Key => _key;

    // A piece of the front face turned to another face: about the body's middle, by quarter turns.
    private Piece Face(Piece p, int side) => TurnedAbout(p, side, new Vector3(0f, 0f, Depth / 2f));

    private void Build(List<Piece> into)
    {
        float H = Half, D = Depth; const float T = Wall;
        var rubble = RubbleFace;

        // The ground floor's walls, down into the ground (the levelled site has its seams).
        // The side walls, each round a pointed window barred with iron like the one above (28 October 2026: "aumenta la
        // dimensione delle due finestrelle laterali e rendile simili a quelle che si trovano sopra al secondo piano"; they
        // were slits 0.34 m wide, open only in their arch). Built as a front wall and turned to the sides, in the middle
        // (SideWindowZ; toward the front while a stair went up inside, under the left one).
        // Since 29 October 2026 the outer stair runs up the left face, so the left window is in the back wall (under the
        // lean-to), and the left wall is whole.
        foreach (int side in (ReadOnlySpan<int>)[2, 3])
        {
            var wall = new List<Piece>();
            // (Turned to the right wall, the front's x is z - D/2; to the back, -x, the window in the middle; the back wall takes in the corners.)
            SideWall(wall, rubble, Low, side == 3 ? SideWindowZ - D / 2f : 0f, side == 2 ? H : H - T);
            into.AddRange(wall.Select(p => Face(p, side)));
        }
        into.Add(Box(new(-H, Low, T), new(-H + T, FloorTop, D - T), rubble));
        // The front, round the doorway: the jambs, the pointed arch over it, the threshold.
        into.Add(Box(new(-H, Low, 0f), new(-DoorHalf, FloorTop, T), rubble));
        into.Add(Box(new(DoorHalf, Low, 0f), new(H, FloorTop, T), rubble));
        into.Add(new Piece(PieceKind.ArchWall, new(0f, DoorSpring, T / 2f), new(2f * DoorHalf, FloorTop - DoorSpring, T), DoorHalf, DoorBow, 2, rubble, rubble));
        into.Add(Box(new(-DoorHalf, Low, -0.3f), new(DoorHalf, 0.1f, T), Rock(1, 1, 0.9f)));
        // The room: a floor of boards (28 October 2026, "il pavimento fallo di assi di legno": it was cobbles) running
        // front to back, each its own width and shade, on a dark bed; a ceiling of boards on three beams.
        into.Add(Box(new(-H + T, -0.3f, T), new(H - T, 0.02f, D - T), rubble, Timber with { Tint = 0.35f }));
        for (float x = -H + T; x < H - T - 0.05f;)
        {
            int k = (int)((x + H) * 10f);
            float w = MathF.Min(0.16f + 0.14f * Hash(k, 1, 431), H - T - x);
            into.Add(Box(new(x + 0.007f, 0.02f, T), new(x + w - 0.007f, 0.1f - 0.012f * Hash(k, 2, 432), D - T), Grain, Grain with { Tint = 0.62f + 0.3f * Hash(k, 3, 433) }));
            x += w;
        }
        Inside(into);
        Props(into, Shelf);
        Stair(into);
        if (Plan.Furnished) Props(into, Furnish);

        // The body above, a hand narrower (Up), round a room since 28 October 2026 (it was solid), on some towers two since
        // 29 October 2026: each room's walls UpWall thick, its door from the outer stair, a barred pointed window where the
        // stair does not pass before it (in front on the first), a shelf with a lamp; a floor of boards on beams between
        // the rooms, a ceiling of boards on beams under the stone roof over the last.
        for (int k = 1; k <= Plan.Floors; k++) UpperRoom(into, k);

        // The doorway's frame: voussoirs, the jamb stones, the shield over it.
        var door = new Piece(PieceKind.ArchWall, new(0f, DoorSpring, T / 2f), default, DoorHalf, DoorBow, 2, rubble, rubble);
        Voussoirs(into, door, 0f, 0.42f, 9, 10);
        Jambs(into, DoorHalf, 0.1f, DoorSpring, -0.08f, 0.45f, 11);
        into.Add(Box(new(-0.28f, 3.35f, -0.12f), new(0.28f, 3.95f, -0.01f), Pewter, solid: false));
        into.Add(Lean(new(0f, 3.35f, -0.065f), new(0.198f, 0.198f, 0.055f), MathF.PI / 4f, Pewter));
        into.Add(Box(new(-0.12f, 3.3f, -0.135f), new(0.12f, 3.8f, -0.12f), Pewter with { Tint = 0.55f }, solid: false)); // (the beast on it, a shade)

        // The corner stones, big and alternating, below and above the timber band.
        for (int side = 0; side < 4; side++)
        {
            var corners = new List<Piece>();
            // (From over the course of big stones along the foot, at most 0.44 m: from 0.3 the first sank into it and their faces crossed, 3 November 2026.)
            Quoins(corners, H, 0f, 0.46f, FloorTop - 0.3f, side * 10);
            Quoins(corners, H - Up, Up, FloorTop + 0.1f, Top - 0.2f, side * 10 + 5);
            into.AddRange(corners.Select(p => Face(p, side)));
        }
        // A course of big stones along the foot.
        for (int side = 0; side < 4; side++)
        {
            float x = -H - 0.1f;
            for (int k = 0; x < H; k++)
            {
                float w = 0.7f + 0.5f * Hash(side, k, 321), end = MathF.Min(H + 0.1f, x + w);
                if (side == 0 && end > -DoorHalf - 0.45f && x < DoorHalf + 0.45f) { x = end + 0.03f; continue; }
                into.Add(Face(Box(new(x, -0.2f, -0.12f), new(end, 0.32f + 0.12f * Hash(side, k, 322), 0.4f), Rock(side + 40, k, 0.92f), MossTop, solid: false), side));
                x = end + 0.03f;
            }
        }

        // The timber band at the first floor, iron straps on it, moss on top.
        Band(into, FloorTop, 0f, 0);

        // The hoarding round the top: a floor out on posts and struts. (Not where the outer stair comes up past it, since
        // 29 October 2026: it would close the stair over the head; there it ends.)
        for (int side = 0; side < 4 && Plan.Hoarding; side++)
        {
            var hoard = new List<Piece>();
            for (float x = -H - 0.6f; x < H + 0.6f - 0.01f;)
            {
                if (HighStair(side, x + 0.05f)) { x += 0.1f; continue; }
                float end = x;
                while (end < H + 0.6f - 0.01f && !HighStair(side, end + 0.05f)) end += 0.1f;
                end = MathF.Min(end, H + 0.6f);
                hoard.Add(Box(new(x, Top - 0.15f, -0.6f), new(end, Top + 0.15f, Up), Timber, Planks));
                x = end;
            }
            for (int k = -2; k <= 2; k++)
            {
                if (k == 0) continue;
                float x = k * 1.35f;
                if (HighStair(side, x)) continue;
                hoard.Add(Box(new(x - 0.1f, Top - 1.7f, -0.28f), new(x + 0.1f, Top - 0.15f, Up), Grain, solid: false));
                hoard.Add(Tilt(new(x, Top - 0.78f, -0.42f), new(0.06f, 0.55f, 0.06f), 0f, -0.6f, Grain));
                hoard.Add(Box(new(x - 0.11f, Top - 1.2f, -0.3f), new(x + 0.11f, Top - 1.1f, -0.26f), Iron, solid: false));
            }
            into.AddRange(hoard.Select(p => Face(p, side)));
        }

        // The broken parapet: courses of differing heights, crenels, slabs over some, fallen stones; a gap where the outer
        // stair comes up to the top (29 October 2026: "una scala che possa arrivare anche nell'ultimo piano"). Where one can
        // stand on the top, stone piers with stretches of fence between (31 October 2026: "intervallando ai muri delle
        // staccionate in modo da avere molto più spazio di visuale"); an unseen guard behind, as on the stair: no fall.
        // The two split timbers stand on the floor with their heads on a pier, each with its side of the top but the one where
        // the stair arrives (the same day: they hung in the air, in the way, and let one through).
        const float W = 0.56f;
        bool railed = _arrival is not null && !Plan.Roof;
        int blocks = (int)MathF.Round((2f * (H - Up)) / W), bays = Math.Max(1, (int)MathF.Round((blocks - 1) / RailBay));
        bool Pier(int k) => k == (int)MathF.Round(MathF.Round(k * bays / (blocks - 1f)) * (blocks - 1f) / bays);
        bool Pillared(int side, int k) => side == 0 && k is 4 or 5 && PillarStands;
        bool Fallen(int side, int k) => side == 3 && k < blocks / 2 && BalconyStands; // (where the balcony is)
        bool Fenced(int side, int k) => railed && !Pier(k) && !Pillared(side, k) && !Fallen(side, k);
        bool OnBalcony(float x) => FacePoint(new(x, Top, Up), 3).Z is var z && z > 1.2f * Depth / 6.8f && z < 5f * Depth / 6.8f; // (the fallen stones before it)
        int Central() => Enumerable.Range(0, blocks).Where(Pier).MinBy(k => MathF.Abs(k - (blocks - 1) / 2f));
        var props = new Dictionary<int, int>();
        if (!Plan.Roof && Plan.Collapsed) props[0] = blocks - 3; // (only the front part of the floor stands)
        else if (!Plan.Roof)
            foreach (int side in (ReadOnlySpan<int>)[2, 1, 3, 0])
                if (props.Count < 2 && _arrival?.Face != side && !(side == 0 && PillarStands) && !(side == 3 && BalconyStands)) props[side] = Central();
        for (int side = 0; side < 4; side++)
        {
            var wall = new List<Piece>();
            int n = blocks;
            for (int k = 0; k < n; k++)
            {
                float x0 = -H + Up + k * W, x1 = x0 + W;
                if (Gap(side, x0 + W / 2f)) continue;
                if (railed && (!Fallen(side, k) || !OnBalcony(x0 + W / 2f))) AddGuard(Face(Box(new(x0, Top + 0.15f, Up), new(x1, Top + 0.2f + GuardHigh, Up + 0.2f), Grain), side));
                if (Fenced(side, k))
                {
                    float end = x1;
                    while (k + 1 < n && Fenced(side, k + 1) && !Gap(side, end + W / 2f))
                    {
                        k++;
                        AddGuard(Face(Box(new(end, Top + 0.15f, Up), new(end + W, Top + 0.2f + GuardHigh, Up + 0.2f), Grain), side));
                        end += W;
                    }
                    Fence(wall, x0, end, side * 20 + k);
                    continue;
                }
                float rise = 1.0f + 1.0f * Hash(side, k, 331);
                if (k % 3 == 1 && Hash(side, k, 332) < 0.7f && !Plan.Roof && !railed) rise = 0.45f; // a crenel
                if (Plan.Roof) rise = RoofWall + 0.06f * Hash(side, k, 339); // (under a roof: a low wall all round, whole, the eaves on it)
                if (side == 3 && k < n / 2 && BalconyStands) rise *= 0.35f; // fallen where the balcony is (the right side: three quarter turns from the front)
                if (side == 0 && k is 4 or 5 && PillarStands) rise = 4.6f + 0.6f * Hash(side, k, 333); // the pillar
                if (side == 2 && !Plan.Roof) rise *= 0.7f;
                // (A ruin: the parapet down toward its foot here and there, more the more ruined.)
                if (Plan.Ruin > 0f && rise != 0.45f && rise < 4f && !Plan.Roof) rise *= 1f - Plan.Ruin * (0.4f + 0.55f * Hash(side, k, 338));
                if (props.TryGetValue(side, out int propped) && propped == k)
                {
                    rise = MathF.Max(rise, PropOn);
                    PropTimber(wall, x0 + W / 2f, rise, side, side == 2 ? 1.6f : 1.3f, side == 2 ? 0.09f : 0.08f);
                }
                wall.Add(Box(new(x0, Top + 0.15f, Up), new(x1, Top + 0.15f + rise, Up + 0.7f), rubble, MossTop));
                if (rise == 0.45f && k > 0 && Hash(side, k, 334) < 0.6f)
                    wall.Add(Box(new(x0 - 0.1f, Top + 1.0f, Up - 0.05f), new(x1 + 0.1f, Top + 1.18f, Up + 0.75f), Rock(side, k), MossTop, solid: false));
                if (Hash(side, k, 335) < 0.35f && !Plan.Roof)
                    Chunk(wall, new(x0 + W / 2f, Top + 0.15f + rise + 0.12f, Up + 0.35f), new(0.22f, 0.13f, 0.18f), Hash(side, k, 336) * 3f, 0.25f * (Hash(side, k, 337) - 0.5f), Rock(side, k + 50));
            }
            into.AddRange(wall.Select(p => Face(p, side)));
        }
        // Split timbers out of the top: an upright by the pillar, one leaning at the back.
        if (PillarStands)
        {
            into.Add(Box(new(-0.95f, Top + 0.15f, -0.05f), new(-0.72f, Top + 4.9f, 0.16f), Grain, solid: false));
            into.Add(Box(new(-0.7f, Top + 0.15f, 0.0f), new(-0.55f, Top + 3.6f, 0.14f), Grain with { Tint = 0.85f }, solid: false));
        }
        if (Plan.Roof) Roof(into);

        if (BalconyStands) Balcony(into);
        if (Plan.RuinedWall) RuinedWall(into);
        if (LowWallStands) LowWall(into);
        if (Plan.LeanTo) PenBehind(into);
        if (Plan.Barn) Barn(into);
        if (Plan.Brazier && !Plan.Roof) Brazier(into);
    }

    // A stretch of the top's parapet that is a fence (the frame turned to the front): a low sill of boards, on it
    // posts and two rails of rough wood, each its own section, shade and a little out of true, all under the eyes.
    private const float RailBay = 4f, FenceHigh = 0.95f, KerbHigh = 0.18f, KerbDeep = 0.32f, FenceBack = 0.14f;
    private void Fence(List<Piece> into, float x0, float x1, int seed)
    {
        into.Add(Box(new(x0, Top, Up), new(x1, Top + KerbHigh, Up + KerbDeep), Timber, Planks));
        float foot = Top + KerbHigh, z = Up + FenceBack, length = x1 - x0;
        int spans = Math.Max(1, (int)MathF.Round(length / 1.15f));
        for (int i = 0; i <= spans; i++, seed++)
        {
            // (The first and the last 11 cm in from the ends: at 8 their sides, turned a little, crossed the end of the stones beside, 3 November 2026.)
            float x = x0 + (length - 0.22f) * i / spans + 0.11f, top = foot + FenceHigh + 0.1f * Hash(seed, 2, 521);
            into.Add(Lean(new(x, (foot + top) / 2f, z), new(0.05f + 0.02f * Hash(seed, 3, 522), (top - foot) / 2f, 0.05f + 0.02f * Hash(seed, 4, 523)), 0.05f * (Hash(seed, 5, 524) - 0.5f),
                Grain with { Tint = 0.62f + 0.3f * Hash(seed, 6, 525) }, 0.2f * (Hash(seed, 7, 526) - 0.5f)));
        }
        foreach (float y in (ReadOnlySpan<float>)[0.45f, 0.86f])
        {
            seed++;
            float thick = 0.035f + 0.015f * Hash(seed, 1, 527);
            into.Add(Lean(new((x0 + x1) / 2f, foot + y + 0.03f * (Hash(seed, 2, 528) - 0.5f), z + 0.06f), new(length / 2f, thick, thick), 0.03f * (Hash(seed, 3, 529) - 0.5f),
                Grain with { Tint = 0.6f + 0.32f * Hash(seed, 4, 530) }, 0.02f * (Hash(seed, 5, 531) - 0.5f)));
        }
    }

    // A split timber on the top: its foot on the floor PropOut from the stones, its side on their edge at `rise`, its head past
    // them. Only seen (solid, its slices were a stair): the guard round its lower part is the obstacle one walks round.
    private const float PropOn = 1.5f, PropOut = 0.55f, PropGuard = 2.4f;
    private readonly List<Vector3> _timberFeet = new();
    /// <summary>Where the timbers leaning on the top's stones stand, in the world.</summary>
    public IReadOnlyList<Vector3> TimberFeet => _timberFeet;
    private void PropTimber(List<Piece> into, float x, float rise, int side, float half, float thick)
    {
        float steep = MathF.Atan2(rise + 0.1f, PropOut), z = Up + 0.7f + PropOut;
        var foot = new Vector3(x, Top, z);
        var along = new Vector3(0f, MathF.Sin(steep), -MathF.Cos(steep));
        into.Add(Lean(foot + along * half, new(half, thick, thick), steep, Grain, MathF.PI / 2f + 0.05f));
        AddGuard(Face(Box(new(x - 0.14f, Top, Up + 0.68f), new(x + 0.14f, Top + PropGuard, z + 0.14f), Grain), side));
        _timberFeet.Add(Point(FacePoint(foot, side)));
    }

    // A room above (k from 1), from FloorAt(k) to FloorAt(k + 1): its four walls (its door where the stair's landing is,
    // its window on the first face free of the stair: the front, the face across from the door, the others), its ceiling
    // (the floor of the room above, or the stone roof), and what is in it. Its furniture is set out as if its door were in
    // the left wall, as on the first (Bedroom, Storeroom), then turned to where the door is.
    private void UpperRoom(List<Piece> into, int k)
    {
        float y0 = FloorAt(k), y1 = FloorAt(k + 1);
        bool last = k == Plan.Floors;
        var rubble = RubbleFace;
        var (doorFace, doorT, _) = _upDoors[k - 1];
        bool tall = y1 - y0 > 5f; // (the first's room, 6.2 m: its window as it was)
        float sill = y0 + (tall ? 1.8f : 1.05f), spring = sill + 0.75f;
        int windowFace = WindowFace(doorFace, sill, spring + WindowBow);
        for (int face = 0; face < 4; face++)
        {
            var wall = new List<Piece>();
            UpperWall(wall, face % 2 == 0 ? Half - Up : UpIn, y0, y1, face == doorFace ? Dir * doorT : null, face == windowFace ? sill : null, spring, (k - 1) * 100);
            // The edge of the floor along this wall: a board over the ledge left by the thicker wall below and under this
            // wall's foot; without it the ledge, lit stone, and the joint showed as a crack (1 November 2026).
            wall.Add(Box(new(-UpIn - 0.02f, y0 - 0.08f, UpFront - 0.06f), new(UpIn + 0.02f, y0 + 0.01f, Wall + 0.05f), Grain with { Tint = 0.7f + 0.3f * Hash(face, k, 405) }, solid: false));
            into.AddRange(wall.Select(p => Face(p, face)));
        }
        float spread = Depth / 6.8f; // (the first's depth: wider or narrower towers spread their beams and balcony with it)
        if (last && Plan.Collapsed) FallenRoof(into);
        else if (last)
        {
            into.Add(Box(new(-UpIn, Top - 0.3f, UpFront), new(UpIn, Top, UpBack), rubble, MossTop));
            into.Add(Box(new(-UpIn, Top - 0.42f, UpFront), new(UpIn, Top - 0.3f, UpBack), Timber, Planks));
            foreach (var (z, i) in (ReadOnlySpan<(float, int)>)[(1.9f * spread, 0), (3.5f * spread, 1), (5.1f * spread, 2)])
            {
                float w = 0.22f + 0.12f * Hash(i, 5, 485), h = 0.26f + 0.12f * Hash(i, 6, 486);
                into.Add(Lean(new(0f, Top - 0.42f - h / 2f, z), new(UpIn + 0.2f, h / 2f, w / 2f), 0.025f * (Hash(i, 7, 487) - 0.5f), Timber with { Tint = 0.65f + 0.25f * Hash(i, 10, 490) }, 0.05f * (Hash(i, 8, 488) - 0.5f)));
            }
        }
        else
        {
            // The floor of the room above: boards running front to back, on beams across (as the ground floor's ceiling);
            // outside, a timber band round the body at its level.
            for (float x = -UpIn; x < UpIn - 0.05f;)
            {
                int j = (int)((x + Half) * 10f) + 100 * k;
                float w = MathF.Min(0.18f + 0.16f * Hash(j, 1, 401), UpIn - x), drop = 0.03f * Hash(j, 2, 402), thick = 0.18f + 0.07f * Hash(j, 3, 403);
                into.Add(Box(new(x + 0.008f, y1 - thick - drop, UpFront), new(x + w - 0.008f, y1 - drop, UpBack), Grain with { Tint = 0.7f + 0.3f * Hash(j, 4, 404) }));
                x += w;
            }
            foreach (var (z, i) in (ReadOnlySpan<(float, int)>)[(2.0f * spread, 0), (3.45f * spread, 1), (4.75f * spread, 2)])
            {
                float w = 0.22f + 0.12f * Hash(i + 3 * k, 5, 405), h = 0.26f + 0.12f * Hash(i + 3 * k, 6, 406);
                into.Add(Lean(new(0f, y1 - 0.2f - h / 2f, z), new(UpIn + 0.2f, h / 2f, w / 2f), 0.025f * (Hash(i + 3 * k, 7, 407) - 0.5f),
                    Timber with { Tint = 0.65f + 0.25f * Hash(i + 3 * k, 10, 410) }, 0.05f * (Hash(i + 3 * k, 8, 408) - 0.5f)));
            }
            Band(into, y1, Up, 20 * k);
        }

        // What is in it, set out with the door in the left wall, then turned (r quarter turns) to the door's face.
        int r = (doorFace + 3) % 4, window = windowFace < 0 ? -1 : (windowFace - r + 4) % 4;
        float doorZ = Depth / 2f - Dir * doorT; // (the door's middle along the left wall)
        var room = new List<Piece>();
        // The shelf and its lamp on the back wall (left of the middle, by the right wall), on the front wall when the window is behind.
        int shelfTurn = window == 2 ? 2 : 0;
        float shelfX = UpShelfX * Half / 3.4f;
        var shelf = new List<Piece>();
        Shelf(shelf, k == 1 && Plan.Seed == 0 ? UpShelfX : shelfX, y0 + ShelfTop, UpBack);
        room.AddRange(shelf.Select(p => Face(p, shelfTurn)));
        _upLamps.Add(FacePoint(FacePoint(new Vector3(k == 1 && Plan.Seed == 0 ? UpShelfX : shelfX, y0 + ShelfTop, UpBack - ShelfDeep / 2f), shelfTurn), r));
        if (Plan.Furnished)
        {
            _furnitureTurn = r;
            if (k == 1) Bedroom(room, window, doorZ, shelfTurn);
            else if (Plan.Armory && k == 2) Armoury(room, y0, window, doorZ, shelfTurn, k);
            else Storeroom(room, y0, window, doorZ, shelfTurn, k);
            _furnitureTurn = 0;
        }
        for (int i = 0; i < room.Count; i++) room[i] = Face(room[i], r) with { Prop = true };
        into.AddRange(room);
    }

    // The face of a room above for its window, between `low` and `high`: the front, the face across from the door, then the
    // others, the first before which the stair does not pass (it, and one standing on it, within a little of the window).
    // None (-1) if the stair passes before every one.
    private int WindowFace(int doorFace, float low, float high)
    {
        foreach (int face in (ReadOnlySpan<int>)[0, (doorFace + 2) % 4, (doorFace + 1) % 4, (doorFace + 3) % 4])
        {
            if (face == doorFace) continue;
            bool before = false;
            foreach (var s in _stair)
            {
                if (s.Face != face || s.Corner) continue;
                float a = MathF.Max(MathF.Min(s.T0, s.T1), -1.1f), b = MathF.Min(MathF.Max(s.T0, s.T1), 1.1f);
                if (a > b) continue;
                float lo = MathF.Min(s.Top(a), s.Top(b)) - 0.9f, hi = MathF.Max(s.Top(a), s.Top(b)) + 1.8f;
                before |= hi > low - 0.2f && lo < high + 0.3f;
            }
            if (!before) return face;
        }
        return -1;
    }

    // A wall of a room above made as a front wall: across ±`span`, from Up out to Up + UpWall, `y0` to `y1`, round its
    // doorway from the outer stair at `door` across (springing UpDoorSpring over the floor, voussoirs over it), and its
    // barred pointed window in the middle (from `sill`, springing at `spring`; voussoirs, jamb stones, a sill stone
    // outside). Blocks rise whole beside each opening, as in the side walls below (one block under the sill across the
    // whole wall once, its top seen in the window and held under the wall either side: 29 October 2026).
    private void UpperWall(List<Piece> wall, float span, float y0, float y1, float? door, float? sill, float spring, int seed)
    {
        var rubble = RubbleFace;
        float z0 = Up, z1 = Up + UpWall, zm = (z0 + z1) / 2f;
        var cuts = new List<(float X, float Half, bool Door)>();
        if (door is { } d) cuts.Add((d, UpDoorHalf, true));
        if (sill is not null) cuts.Add((0f, WindowHalf, false));
        cuts.Sort((a, b) => a.X.CompareTo(b.X));
        float x = -span;
        foreach (var (cx, half, isDoor) in cuts)
        {
            if (cx - half > x + 0.01f) wall.Add(Box(new(x, y0, z0), new(cx - half, y1, z1), rubble, MossTop));
            var frame = new List<Piece>();
            if (isDoor)
            {
                wall.Add(new Piece(PieceKind.ArchWall, new(cx, y0 + UpDoorSpring, zm), new(2f * half, y1 - y0 - UpDoorSpring, UpWall), half, UpDoorBow, 2, rubble, MossTop));
                Voussoirs(frame, new Piece(PieceKind.ArchWall, new(0f, y0 + UpDoorSpring, Up), default, half, UpDoorBow, 2, rubble, rubble), Up, 0.33f, 7, 60 + seed);
            }
            else
            {
                float s = sill!.Value, w = WindowHalf, bow = WindowBow;
                wall.Add(Box(new(cx - half, y0, z0), new(cx + half, s, z1), rubble, MossTop));
                var window = new Piece(PieceKind.ArchWall, new(0f, spring, zm), new(2f * w, y1 - spring, UpWall), w, bow, 2, rubble, MossTop);
                frame.Add(window);
                // (The bars up to the arch; behind them the room.)
                foreach (float bx in (ReadOnlySpan<float>)[-0.25f, 0f, 0.25f])
                    frame.Add(Box(new(bx - 0.025f, s, 0.3f), new(bx + 0.025f, spring + window.ArchTop(bx) + 0.03f, 0.35f), Iron, solid: false));
                foreach (float y in (ReadOnlySpan<float>)[-0.45f, 0f, 0.4f])
                {
                    float across = y <= 0f ? w : MathF.Sqrt(bow * bow - y * y) - (bow - w);
                    frame.Add(Box(new(-across, spring + y - 0.025f, 0.3f), new(across, spring + y + 0.025f, 0.35f), Iron, solid: false));
                }
                frame.Add(Box(new(-0.68f, s - 0.12f, -0.03f), new(0.68f, s + 0.02f, 0.4f), Rock(2, 7 + seed), MossTop, solid: false));
                frame.Add(Box(new(-0.64f, s - 0.16f, Up + UpWall - 0.32f), new(0.64f, s + 0.03f, Up + UpWall + 0.05f), Rock(4, 8 + seed, 0.9f), solid: false)); // (and inside: SideWall)
                Voussoirs(frame, window, Up, 0.33f, 7, 20 + seed);
                Jambs(frame, w, s + 0.02f, spring, Up - 0.03f, 0.27f, 21 + seed);
            }
            wall.AddRange(frame.Select(p => Shifted(p, new Vector3(cx, 0f, 0f))));
            x = cx + half;
        }
        if (span > x + 0.01f) wall.Add(Box(new(x, y0, z0), new(span, y1, z1), rubble, MossTop));
    }

    // A timber band round the body at `y`, its face at `front` (the walls' face there), iron straps on it, moss on top:
    // two or three timbers end to end on each side, each its own section and a little out of true.
    private void Band(List<Piece> into, float y, float front, int seed)
    {
        float H = Half - front;
        for (int side = 0; side < 4; side++)
        {
            var band = new List<Piece>();
            for (float x = -H - 0.16f; x < H + 0.1f;)
            {
                int j = side * 8 + (int)((x + H) * 3f) + 64 * seed;
                float length = MathF.Min(2.2f + 1.6f * Hash(j, 1, 451), H + 0.16f - x), tall = 0.3f + 0.08f * Hash(j, 2, 452), deep = 0.13f + 0.04f * Hash(j, 3, 453);
                if (H + 0.16f - x - length < 0.8f) length = H + 0.16f - x;
                // (Its top 3 to 5 cm over the ledge it lies on, never down to it: tilted as it is, within 2 cm it crossed the ledge and the two
                // weaved in stripes, 3 November 2026, seen on a house's band, a copy of this one.)
                band.Add(Lean(new(x + length / 2f, y + 0.03f + 0.02f * Hash(j, 4, 454) - tall / 2f, front + 0.01f - deep / 2f), new(length / 2f - 0.01f, tall / 2f, deep / 2f + 0.01f),
                    0.02f * (Hash(j, 5, 455) - 0.5f), Timber with { Tint = 0.8f + 0.3f * Hash(j, 6, 456) }, 0.01f * (Hash(j, 7, 457) - 0.5f)));
                x += length;
            }
            for (int k = -2; k <= 2; k++)
            {
                if (side == 0 && k == 0) continue;
                float x = k * 1.3f * H / 3.4f;
                band.Add(Box(new(x - 0.05f, y - 0.45f, front - 0.2f), new(x + 0.05f, y + 0.06f, front - 0.15f), Iron, solid: false));
            }
            into.AddRange(band.Select(p => Face(p, side)));
        }
    }

    // A roof (30 October 2026, towers told apart at a glance: "tutte e 3 identiche"): a pyramid of slates as the cottage's
    // (Stone.Slate, its tint), from eaves on the low wall all round (RoofWall over the hoarding's floor), RoofOver out past
    // the walls, up at RoofPitch to a point over the middle, a post and a little cap there. Each face made as the left one
    // (rising toward +x, as the lean-to's roof) and turned to the others: courses RoofCourse apart across the slope, each
    // a slab overlapping the next, a little shorter than the face is wide there (the hips), its own tint, thickness and set.
    private const float RoofWall = 0.9f, RoofOver = 0.45f, RoofPitch = 0.92f, RoofCourse = 0.42f;
    private void Roof(List<Piece> into)
    {
        float eave = Top + 0.15f + RoofWall, reach = Half - 0.1f + RoofOver, mid = Depth / 2f, tan = MathF.Tan(RoofPitch);
        var slate = new Surface(Stone.Slate, 0.58f, 2.0f);
        for (int side = 0; side < 4; side++)
        {
            var face = new List<Piece>();
            int k = 0;
            for (float u = 0f; u < reach - 0.1f; u += RoofCourse, k++)
            {
                float span = RoofCourse * 1.35f, across = MathF.Max(0.1f, reach - u - RoofCourse * 0.4f), slope = span / MathF.Cos(RoofPitch);
                float x = -reach + u + span / 2f, y = eave + (u + span / 2f) * tan + 0.04f;
                face.Add(Lean(new(x, y, mid), new(slope / 2f, 0.035f + 0.015f * Hash(side, k, 741), across), RoofPitch + 0.02f * (Hash(side, k, 742) - 0.5f),
                    slate with { Tint = 0.58f * (0.88f + 0.24f * Hash(side, k, 743)) }, 0.012f * (Hash(side, k, 744) - 0.5f)));
            }
            // (The rafters' ends under the eaves.)
            for (float z = mid - reach + 0.4f; z < mid + reach - 0.3f; z += 0.85f)
                face.Add(Box(new(-reach - 0.02f, eave - 0.12f, z), new(-Half + 0.6f, eave + 0.02f, z + 0.12f), Timber, solid: false));
            into.AddRange(face.Select(p => Face(p, side)));
        }
        float apex = eave + reach * tan;
        into.Add(Box(new(-0.07f, apex - 0.4f, mid - 0.07f), new(0.07f, apex + 0.55f, mid + 0.07f), Timber, solid: false));
        into.Add(Box(new(-0.12f, apex + 0.55f, mid - 0.12f), new(0.12f, apex + 0.66f, mid + 0.12f), Iron, solid: false));
    }

    // The balcony out to the right, at the hoarding's floor.
    private void Balcony(List<Piece> into)
    {
        float H = Half, Bx = H + 2.4f, k = Depth / 6.8f;
        into.Add(Box(new(H + 0.1f, Top - 0.12f, 1.2f * k), new(Bx, Top + 0.1f, 5.0f * k), Timber, Planks));
        foreach (float z in (ReadOnlySpan<float>)[1.3f * k, 3.1f * k, 4.9f * k])
            into.Add(Box(new(Bx - 0.2f, Top + 0.1f, z - 0.1f), new(Bx, Top + 1.4f, z + 0.1f), Grain, solid: false));
        into.Add(Box(new(H + 0.6f, Top + 0.1f, 1.2f * k), new(H + 0.8f, Top + 1.4f, 1.4f * k), Grain, solid: false));
        into.Add(Box(new(Bx - 0.22f, Top + 1.22f, 1.2f * k), new(Bx + 0.02f, Top + 1.38f, 5.0f * k), Timber, solid: false));
        into.Add(Box(new(Bx - 0.2f, Top + 0.42f, 1.2f * k), new(Bx, Top + 0.52f, 5.0f * k), Timber, solid: false));
        into.Add(Box(new(H + 0.6f, Top + 1.22f, 1.18f * k), new(Bx, Top + 1.38f, 1.4f * k), Timber, solid: false));
        into.Add(Box(new(H + 0.6f, Top + 0.1f, 4.8f * k), new(H + 0.8f, Top + 1.4f, 5.0f * k), Grain, solid: false)); // (and the end across)
        into.Add(Box(new(H + 0.6f, Top + 1.22f, 4.8f * k), new(Bx, Top + 1.38f, 5.02f * k), Timber, solid: false));
        // Guards round it (31 October 2026): the low stones let one out onto it, and through its rails, down off the tower.
        AddGuard(Box(new(Bx - 0.2f, Top, 1.2f * k), new(Bx, Top + 2.1f, 5.0f * k), Grain));
        foreach (float z in (ReadOnlySpan<float>)[1.2f * k, 5.0f * k])
            AddGuard(Box(new(H + 0.1f, Top, z - 0.1f), new(Bx, Top + 2.1f, z + 0.1f), Grain));
        foreach (var (z0, z1) in (ReadOnlySpan<(float, float)>)[(1.3f * k, 3.1f * k), (3.1f * k, 4.9f * k)])
        {
            float dz = z1 - z0, dy = 1.1f, len = MathF.Sqrt(dz * dz + dy * dy), a = MathF.Atan2(dz, dy);
            foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
                into.Add(Tilt(new(Bx - 0.1f + s * 0.01f, Top + 0.7f, (z0 + z1) / 2f), new(0.04f, len / 2f, 0.05f), 0f, s * a, Grain));
        }
        foreach (float z in (ReadOnlySpan<float>)[1.5f * k, 4.7f * k])
        {
            float dx = 1.9f, dy = 1.7f, len = MathF.Sqrt(dx * dx + dy * dy);
            into.Add(Lean(new(H + dx / 2f + 0.05f, Top - 0.12f - dy / 2f, z), new(0.07f, len / 2f, 0.07f), -MathF.Atan2(dx, dy), Grain));
        }

    }

    // A ruined wall to the right, falling away, fallen stones at its foot. (Its top in narrow
    // stretches that rise and fall a little at a time, never in steps: "nessuno scalino".)
    private static float Ragged(float x, float seed) => 0.22f * MathF.Sin(x * 2.1f + seed) + 0.1f * MathF.Sin(x * 5.3f + 2f * seed);
    private const float Low = -1.5f; // (how far down into the levelled ground walls go)
    private void RuinedWall(List<Piece> into)
    {
        float H = Half;
        var rubble = RubbleFace;
        for (int k = 0; k < 16; k++)
        {
            float x0 = H + k * 0.3f, rise = 4.2f - (k + 0.5f) * 0.19f + Ragged(k * 0.3f, 1f);
            into.Add(Box(new(x0, Low, 0.3f), new(x0 + 0.3f, rise, 1.3f), rubble, MossTop));
            if (k % 2 == 0 && Hash(k, 2, 342) < 0.5f)
                Chunk(into, new(x0 + 0.3f, 0.15f, -0.2f - 0.4f * Hash(k, 3, 343)), new(0.25f, 0.15f, 0.2f), Hash(k, 4, 344) * 3f, 0.3f, Rock(k, 60));
        }
    }

    // And a low one going off to the left behind.
    private void LowWall(List<Piece> into)
    {
        float H = Half, D = Depth;
        var rubble = RubbleFace;
        for (int k = 0; k < 12; k++)
        {
            float x1 = -H - k * 0.3f, rise = 2.4f - (k + 0.5f) * 0.125f + Ragged(k * 0.3f, 4f);
            into.Add(Box(new(x1 - 0.3f, Low, D - 1.0f), new(x1, rise, D), rubble, MossTop));
        }


    }

    // The lean-to, behind since 29 October 2026 (on the left, where the outer stair now stands, until then): made on the
    // left face as it was and turned a quarter to the back: two posts, a sloping roof of boards. A pen for pigs since the
    // same evening ("in questa verandina sotto ci sia un recinto con dei maialini, e che quindi il pavimento sia di terra
    // brulla (2 maialini massimo 3, di cui uno piccolo)"): no cobbles, bare earth (Earth: the yard's darkest, no tuft); a
    // fence of rough wood round its three open sides, two rails and slats, a trough of boards along the wall. The pigs
    // are a herd of their own (Pigs, Pen), kept inside.
    private const float PenOut = 2.6f, PenNear = 0.75f, PenFar = 4.25f; // (in the left face's frame: the outer side's posts out from the wall, along it)
    private float PenFrom => PenNear - Depth / 2f; // (behind, across: from, to; how deep)
    private float PenTo => PenFar - Depth / 2f;
    private const float PenDeep = PenOut;
    /// <summary>Inside the pen behind, in the world (where its pigs keep): none without one.</summary>
    public (Vector2 Min, Vector2 Max)? Pen
    {
        get
        {
            if (!Plan.LeanTo) return null;
            Vector3 a = Point(FacePoint(new(-Half - PenOut + 0.3f, 0f, PenNear + 0.3f), 1)), b = Point(FacePoint(new(-Half - 0.6f, 0f, PenFar - 0.3f), 1));
            return (new(MathF.Min(a.X, b.X), MathF.Min(a.Z, b.Z)), new(MathF.Max(a.X, b.X), MathF.Max(a.Z, b.Z)));
        }
    }
    // The gate (31 October 2026: "i recinti coi maialini avessero un cancelletto che se voglio posso aprire col tasto E"): in
    // the middle of the fence's outer side, swinging out; two rails and slats on them, an iron latch. The pigs stay in by
    // themselves (Pigs, Pen), open or not.
    private const float GateHalf = 0.55f;
    private static float GateFrom => (PenNear + PenFar) / 2f - GateHalf;
    private static float GateTo => (PenNear + PenFar) / 2f + GateHalf;
    private void PenGate()
    {
        float x = -Half - PenOut, a = GateFrom + 0.08f, b = GateTo - 0.08f;
        var leaf = new List<Piece>();
        foreach (float y in (ReadOnlySpan<float>)[0.32f, 0.86f])
            leaf.Add(Box(new(x - 0.04f, y, a), new(x + 0.04f, y + 0.11f, b), Timber with { Tint = 0.8f + 0.2f * Hash((int)(y * 10f), 1, 479) }, solid: false));
        for (int k = 0; k < 5; k++)
        {
            float z = a + 0.06f + (b - a - 0.12f) * k / 4f, w = 0.04f + 0.02f * Hash(k, 2, 480);
            leaf.Add(Box(new(x - 0.025f, 0.12f, z - w), new(x + 0.025f, 1.04f + 0.08f * Hash(k, 3, 481), z + w), Grain with { Tint = 0.72f + 0.25f * Hash(k, 4, 482) }, solid: false));
        }
        leaf.Add(Box(new(x - 0.055f, 0.74f, b - 0.14f), new(x + 0.055f, 0.8f, b + 0.03f), Iron, solid: false));
        var block = Box(new(x - 0.07f, 0f, a), new(x + 0.07f, 1.12f, b), Grain);
        AddDoor(leaf.Select(p => Shaded(Face(p, 1))).ToList(), Face(block, 1), FacePoint(new(x, 0f, GateFrom + 0.04f), 1),
            FacePoint(new(x, 0.6f, (PenNear + PenFar) / 2f), 1), FacePoint(new(x - 2f, 0.6f, (PenNear + PenFar) / 2f), 1));
    }
    private void PenBehind(List<Piece> into)
    {
        float H = Half;
        var pen = new List<Piece>();
        float Lx = -H - PenOut;
        foreach (float z in (ReadOnlySpan<float>)[PenNear, PenFar])
            pen.Add(Box(new(Lx - 0.1f, -0.2f, z - 0.1f), new(Lx + 0.1f, 2.3f, z + 0.1f), Grain));
        // The fence: posts (the roof's at the outer corners), two rails between, each its own section and shade; slats
        // nailed on below, of their own widths and heights, one broken short. Along the outer side and across both ends.
        int seed = 0;
        void Fence(Vector2 a, Vector2 b, bool posts)
        {
            var along = b - a;
            float length = along.Length();
            var way = along / length;
            bool acrossZ = MathF.Abs(way.Y) > MathF.Abs(way.X);
            if (posts)
                foreach (var p in (ReadOnlySpan<Vector2>)[a, (a + b) / 2f])
                {
                    seed++;
                    pen.Add(Box(new(p.X - 0.06f - 0.02f * Hash(seed, 1, 471), -0.2f, p.Y - 0.06f), new(p.X + 0.06f, 1.12f + 0.08f * Hash(seed, 2, 472), p.Y + 0.06f + 0.02f * Hash(seed, 3, 473)),
                        Grain with { Tint = 0.65f + 0.3f * Hash(seed, 4, 474) }));
                }
            foreach (float y in (ReadOnlySpan<float>)[0.38f, 0.88f])
            {
                seed++;
                float thick = 0.05f + 0.015f * Hash(seed, 1, 475), sag = 0.03f * Hash(seed, 2, 476);
                var lo = new Vector3(MathF.Min(a.X, b.X), y - sag, MathF.Min(a.Y, b.Y)) - (acrossZ ? new Vector3(thick, 0f, 0f) : new Vector3(0f, 0f, thick));
                var hi = new Vector3(MathF.Max(a.X, b.X), y + 0.11f - sag, MathF.Max(a.Y, b.Y)) + (acrossZ ? new Vector3(thick, 0f, 0f) : new Vector3(0f, 0f, thick));
                pen.Add(Box(lo, hi, Timber with { Tint = 0.75f + 0.3f * Hash(seed, 3, 477) }));
            }
            for (float d = 0.25f; d < length - 0.15f; d += 0.42f + 0.12f * Hash(seed, 5, 478))
            {
                seed++;
                var p = a + way * d;
                float w = 0.04f + 0.035f * Hash(seed, 1, 461), top = Hash(seed, 2, 462) < 0.12f ? 0.55f : 0.95f + 0.12f * Hash(seed, 3, 463);
                var half = acrossZ ? new Vector3(0.025f, 0f, w) : new Vector3(w, 0f, 0.025f);
                var outward = acrossZ ? new Vector3(-0.08f, 0f, 0f) : new Vector3(0f, 0f, 0f);
                pen.Add(Box(new Vector3(p.X, 0.02f, p.Y) + outward - half, new Vector3(p.X, top, p.Y) + outward + half, Grain with { Tint = 0.7f + 0.3f * Hash(seed, 4, 464) }, solid: false));
            }
        }
        // (The outer side parted by the gate: its two posts, the gate itself a door of its own, PenGate.)
        Fence(new(Lx, PenNear + 0.1f), new(Lx, GateFrom), posts: false);
        Fence(new(Lx, GateTo), new(Lx, PenFar - 0.1f), posts: false);
        foreach (float z in (ReadOnlySpan<float>)[GateFrom, GateTo])
            pen.Add(Box(new(Lx - 0.07f, -0.2f, z - 0.07f), new(Lx + 0.07f, 1.28f, z + 0.07f), Grain with { Tint = 0.72f }));
        _props.Add(PenGate);
        Fence(new(-H - 0.05f, PenNear), new(Lx + 0.1f, PenNear), posts: true);
        Fence(new(-H - 0.05f, PenFar), new(Lx + 0.1f, PenFar), posts: true);
        // The trough along the wall: a box of boards, dark inside.
        float t0 = 0.5f * (PenNear + PenFar) - 0.75f, t1 = t0 + 1.5f;
        pen.Add(Box(new(-H - 0.5f, 0f, t0), new(-H - 0.05f, 0.34f, t1), Grain with { Tint = 0.7f }, Timber with { Tint = 0.6f }));
        pen.Add(Box(new(-H - 0.44f, 0.2f, t0 + 0.06f), new(-H - 0.11f, 0.35f, t1 - 0.06f), Timber with { Tint = 0.3f }, solid: false));
        // The roof: boards side by side, each its own width, thickness and length, not quite at one slope.
        // (Solid: the user walked through it.)
        float roofDx = 2.9f, roofDy = 1.45f, slope = MathF.Atan2(roofDy, roofDx), roofLength = MathF.Sqrt(roofDx * roofDx + roofDy * roofDy);
        for (float z = 0.3f; z < 4.7f - 0.05f;)
        {
            int k = (int)(z * 10f);
            float w = MathF.Min(0.2f + 0.16f * Hash(k, 1, 465), 4.7f - z), thick = 0.05f + 0.03f * Hash(k, 2, 466), longer = 0.2f * (Hash(k, 3, 467) - 0.5f);
            float tip = slope + 0.04f * (Hash(k, 4, 468) - 0.5f);
            pen.Add(Lean(new(-H - roofDx / 2f - longer / 2f, 2.3f + roofDy / 2f + 0.03f * Hash(k, 5, 469), z + w / 2f), new(roofLength / 2f + MathF.Abs(longer) / 2f, thick, w / 2f - 0.01f),
                tip, Grain with { Tint = 0.55f + 0.3f * Hash(k, 6, 470) }, 0.02f * (Hash(k, 7, 471) - 0.5f), solid: true));
            z += w;
        }
        into.AddRange(pen.Select(p => Face(p, 1)));
    }

    // The room's wood and its walls' roughness (26 October 2026, the user inside: "gli angoli sono
    // troppo perfetti. Il legno è troppo perfettamente levigato, senza parti più grosse o più strette.
    // La simmetria degli angoli è totale e stona con... una rovina"): a ceiling of boards one by one,
    // of differing widths, a little out of line; beams of differing sections, sagging and askew;
    // stones standing out of the corners and here and there out of the walls, a course of rough
    // stones along the foot of the walls, patches of walling out of them.
    // The shelf on the back wall, the lamp on it (28 October 2026): a thick board on two cleats, to the right of the
    // doorway as one comes in, a little under the eyes. ShelfX its middle across, ShelfTop its top, ShelfDeep how far it stands out.
    private const float ShelfX = 1.2f, ShelfTop = 1.05f, ShelfDeep = 0.34f, ShelfHalf = 0.55f;
    private void Shelf(List<Piece> into) => Shelf(into, ShelfX, ShelfTop, Depth - Wall);
    // (A shelf on a back wall whose inner face is at `far`, its middle `x` across, its top at `top`.)
    internal static void Shelf(List<Piece> into, float ShelfX, float ShelfTop, float far)
    {
        into.Add(Box(new(ShelfX - ShelfHalf, ShelfTop - 0.07f, far - ShelfDeep), new(ShelfX + ShelfHalf, ShelfTop, far + 0.05f), Grain with { Tint = 0.8f }, solid: false));
        // (Only seen: the character passes under it, and the camera, held up by it, rose over the head and through the
        // hatch of the stair inside, "vicino a una mensola mi giro e improvvisamente vedo il tetto", 28 October 2026.)
        foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float x = ShelfX + side * (ShelfHalf - 0.12f);
            into.Add(Box(new(x - 0.035f, ShelfTop - 0.36f, far - 0.06f), new(x + 0.035f, ShelfTop - 0.07f, far + 0.05f), Timber with { Tint = 0.7f }, solid: false));
            into.Add(Box(new(x - 0.035f, ShelfTop - 0.15f, far - ShelfDeep + 0.04f), new(x + 0.035f, ShelfTop - 0.07f, far - 0.06f), Timber with { Tint = 0.7f }, solid: false));
        }
    }

    // A side wall of the ground floor as a front wall (x across, z from 0 out to Wall in), between the front and back walls,
    // round a pointed window barred with iron whose middle is `x` across: the window above's shape, a little lower and
    // open to the room (SideSill, SideSpring), framed by voussoirs and jamb stones, a sill stone under it.
    public const float SideSill = 1.55f, SideSpring = 2.3f, WindowHalf = 0.5f, WindowBow = 0.75f;
    public float SideWindowZ => Depth / 2f;
    private void SideWall(List<Piece> into, Surface rubble, float low, float x, float span)
    {
        const float T = Wall, Wh = WindowHalf;
        into.Add(Box(new(-span, low, 0f), new(x - Wh, FloorTop, T), rubble));
        into.Add(Box(new(x + Wh, low, 0f), new(span, FloorTop, T), rubble));
        into.Add(Box(new(x - Wh, low, 0f), new(x + Wh, SideSill, T), rubble));
        var window = new Piece(PieceKind.ArchWall, new(0f, SideSpring, T / 2f), new(2f * Wh, FloorTop - SideSpring, T), Wh, WindowBow, 2, rubble, rubble);
        var frame = new List<Piece> { window };
        foreach (float bx in (ReadOnlySpan<float>)[-0.25f, 0f, 0.25f])
            frame.Add(Box(new(bx - 0.025f, SideSill, T / 2f - 0.025f), new(bx + 0.025f, SideSpring + window.ArchTop(bx) + 0.03f, T / 2f + 0.025f), Iron, solid: false));
        foreach (float y in (ReadOnlySpan<float>)[-0.45f, 0f, 0.4f])
        {
            float across = y <= 0f ? Wh : MathF.Sqrt(WindowBow * WindowBow - y * y) - (WindowBow - Wh);
            frame.Add(Box(new(-across, SideSpring + y - 0.025f, T / 2f - 0.025f), new(across, SideSpring + y + 0.025f, T / 2f + 0.025f), Iron, solid: false));
        }
        frame.Add(Box(new(-0.68f, SideSill - 0.12f, -0.13f), new(0.68f, SideSill + 0.02f, 0.3f), Rock(3, 7), MossTop, solid: false));
        // (And one inside, into the jambs: the walls' rounded edges left a notch at each end of the sill there, through which
        // the meadow showed, 29 October 2026: "togliendo gli spazi che vedo sotto questa finestra".)
        frame.Add(Box(new(-0.64f, SideSill - 0.16f, T - 0.32f), new(0.64f, SideSill + 0.03f, T + 0.05f), Rock(4, 7, 0.9f), solid: false));
        int seed = x > 0f ? 40 : 50; // (each side its own stones)
        Voussoirs(frame, window, 0f, 0.33f, 7, seed);
        Jambs(frame, Wh, SideSill + 0.02f, SideSpring, -0.03f, 0.27f, seed + 1);
        into.AddRange(frame.Select(p => Shifted(p, new Vector3(x, 0f, 0f))));
    }

    // The stair to the floor above, outside (28 October 2026: "crea una scala credibile per raggiungere il secondo piano",
    // then "la scala non è credibile purtroppo. Creala esterna": two flights inside up the left and back walls, under a
    // hatch in the ceiling, were tried first; then along the back face, twice as deep for a handrail; then, for an
    // afternoon, standing out square from the left face). Since 29 October 2026 ("la scala deve essere a sinistra della
    // torre ma... dallo stesso lato della porta principale": one comes out of the door, goes left and climbs): along the
    // left face, StairWide out from it, from a little before the front (StairFootZ) toward the back, StairSteps of
    // FloorTop / (StairSteps + 1) on StairTread, to a landing (LandingFrom to LandingTo) before a pointed doorway through
    // the left wall up there (UpDoorZ along it, UpDoorHalf wide each side, its arch springing UpDoorSpring over the floor);
    // stone built up solid from below the ground; a handrail along its open side and the landing's back (Handrail). The
    // left window of the ground floor, which it would have hidden, went to the back wall (the user's choice).
    // Since the same evening ("creando una scala che possa arrivare anche nell'ultimo piano"; "rendi ben variabili le altre
    // torri... nella disposizione delle scale"): from that landing it goes on round the tower the way it climbs (toward the
    // back and along the back face on the first; StairForward: toward the front and across the front), up to each floor
    // above, a landing before its door, and to the top: a landing level with the hoarding's floor (the wall's top where there
    // is none) before a gap in the parapet. Past the first landing it is narrower (UpperWide): stone steps out of the wall on
    // corbels, UpperTread long, rising no more than UpperRise, at UpperPace where it turns a corner; round a corner, a square
    // landing on a pier from the ground. The roofed towers' stair ends at the last room (under the eaves no one stands up).
    // Laid out (Lay) as stretches along the faces, each in its face's own frame turned to the front: t along it the way the
    // stair climbs (x = Dir t), out from the wall (z = -out).
    public const float StairWide = 2.3f, StairTread = 0.27f, UpDoorHalf = 0.5f;
    // (1.3 wide, 0.25 treads rising up to 0.29 at first, the same evening: "la seconda rampa è troppo stretta, e non è
    // semplice salire": now nearly as wide as the first flight, and as easy.)
    private const float UpperWide = 2.0f, UpperTread = 0.27f, UpperRise = 0.25f, UpperGentle = 0.225f, UpperPace = 0.245f;
    private const float DoorLanding = 1.5f, Arrival = 1.2f, DoorClear = 0.6f, StepDeep = 0.45f;
    public float UpDoorZ => Depth - 1.7f; // (5.1 for the first)
    private int StairSteps => (int)MathF.Round(FloorTop / (5.4f / 22f)) - 1; // (21 for the first, the rise kept: steps added or taken off with the floor's height)
    private const float UpDoorSpring = 1.4f, UpDoorBow = 0.7f;
    /// <summary>The landing along the left face, the stair's foot (z), and the middle of the stair across (x), as the first's (the stair climbing toward the back).</summary>
    public float LandingFrom => UpDoorZ - 0.75f;
    public float LandingTo => UpDoorZ + 0.75f;
    public float StairMidX => -Half - StairWide / 2f;
    public float StairFootZ => LandingFrom - StairSteps * StairTread;
    private float StairRise => FloorTop / (StairSteps + 1);
    private int Dir => Plan.StairForward ? 1 : -1;
    private int Next(int face) => Dir < 0 ? (face + 1) % 4 : (face + 3) % 4;
    private bool HighCorner(Stretch s) => s.Corner && s.Y0 > FloorTop + 1.5f; // (on a bracket, not a pier from the ground)

    // A stretch of the stair along a face: Steps treads from T0 to T1, each Rise over the one before from Y0 (the level it
    // starts from), or none: flat at Y0 (a landing; Corner, the square past the face's end toward the next face).
    private readonly record struct Stretch(int Face, float T0, float T1, float Y0, int Steps, float Rise, float Wide, bool Solid, bool Corner)
    {
        public float Tread => Steps == 0 ? 0f : (T1 - T0) / Steps;
        /// <summary>The tread's top at t.</summary>
        public float Top(float t) => Steps == 0 ? Y0 : Y0 + (Math.Clamp(MathF.Floor((t - T0) / Tread), 0f, Steps - 1f) + 1f) * Rise;
        /// <summary>The level it leads to.</summary>
        public float End => Steps == 0 ? Y0 : Y0 + (Steps + 1) * Rise;
        /// <summary>The line of the treads' noses at t.</summary>
        public float Line(float t) => Steps == 0 ? Y0 : Y0 + Rise + (t - T0) / Tread * Rise;
    }
    private readonly List<Stretch> _stair = new();
    private readonly List<(int Face, float T, float Floor)> _upDoors = new(); // (each floor above: its door's face, its middle along it, its floor)
    private (int Face, float T)? _arrival; // (the top's landing: the gap in the parapet)
    private readonly List<(Vector2 Min, Vector2 Max)> _stairFeet = new(); // (what of it stands on the ground, in the frame: no grass, no tree)
    private readonly List<(int Face, float From, float To)> _high = new(); // (where it passes the hoarding: none there)

    // A point of a face's own frame (t along it, `out` from the wall, at `y`) in the building's frame.
    private Vector3 OnFace(int face, float t, float outward, float y) => FacePoint(new Vector3(Dir * t, y, -outward), face);

    private void Lay()
    {
        float H = Half;
        int n = StairSteps;
        float landing = H - 2.45f; // (LandingFrom along the left face: t = z - D/2 climbing toward the back)
        _stair.Add(new(1, landing - n * StairTread, landing, 0f, n, StairRise, StairWide, true, false));
        _stair.Add(new(1, landing, landing + DoorLanding, FloorTop, 0, 0f, StairWide, true, false));
        _upDoors.Add((1, H - 1.7f, FloorTop));
        int face = 1;
        float t = landing + DoorLanding, y = FloorTop;
        void Flight(float from, int steps, float level, float rise) => _stair.Add(new(face, from, from + steps * UpperTread, level, steps, rise, UpperWide, false, false));
        void Flat(float from, float to, float level) { if (to - from > 0.01f) _stair.Add(new(face, from, to, level, 0, 0f, UpperWide, false, false)); }
        void Corner(float level) { _stair.Add(new(face, H, H + UpperWide, level, 0, 0f, UpperWide, false, true)); face = Next(face); t = -H; }
        for (int k = 2; k <= Plan.Floors + 1; k++)
        {
            bool top = k > Plan.Floors;
            if (top && (Plan.Roof || Plan.Collapsed)) break;
            float goal = top ? Top + (Plan.Hoarding ? 0.15f : 0f) : FloorAt(k), need = top ? Arrival : DoorLanding, clear = top ? 1.0f : DoorClear, end = H - clear; // (the gap in the parapet clear of the next face's parapet)
            for (int guard = 0; guard < 12; guard++)
            {
                float up = goal - y;
                if (up < 0.01f)
                {
                    // At the level: along the flat to the landing; round a corner if it does not fit.
                    float from = MathF.Max(t, -H + clear);
                    if (from + need <= end + 1e-3f)
                    {
                        Flat(t, from + need, y);
                        if (top) _arrival = (face, from + need / 2f); else _upDoors.Add((face, from + need / 2f, y));
                        t = from + need;
                        break;
                    }
                    Flat(t, H, y);
                    Corner(y);
                    continue;
                }
                int fewest = (int)MathF.Ceiling(up / UpperRise - 1e-3f) - 1, gentle = (int)MathF.Ceiling(up / UpperGentle) - 1;
                int fits = (int)MathF.Floor((end - need - t) / UpperTread + 1e-3f);
                if (fits >= fewest)
                {
                    int steps = Math.Min(fits, gentle);
                    Flight(t, steps, y, up / (steps + 1));
                    t += steps * UpperTread;
                    y = goal;
                    continue; // (the landing, flat, next time round)
                }
                // Up to the corner at an even pace, a square landing round it a rise up.
                int rises = (int)MathF.Ceiling(up / UpperPace);
                float pace = up / rises;
                int some = Math.Min((int)MathF.Floor((H - t) / UpperTread + 1e-3f), rises - 1);
                if (some > 0) { Flight(t, some, y, pace); t += some * UpperTread; }
                Flat(t, H, y + some * pace);
                y += (some + 1) * pace;
                Corner(y);
            }
        }
        // What stands on the ground: the first flight and landing, the corners' piers.
        foreach (var s in _stair)
        {
            if (!s.Solid && !(s.Corner && !HighCorner(s))) continue;
            Vector3 a = OnFace(s.Face, s.T0, 0f, 0f), b = OnFace(s.Face, s.T1, s.Wide, 0f);
            _stairFeet.Add((new(MathF.Min(a.X, b.X), MathF.Min(a.Z, b.Z)), new(MathF.Max(a.X, b.X), MathF.Max(a.Z, b.Z))));
        }
        // Where it passes the hoarding (and where it comes up to the top): no hoarding there, nor a balcony on that face.
        foreach (var s in _stair)
        {
            float highest = s.Steps == 0 ? s.Y0 : s.End, from = Top - 2.1f;
            if (highest < from) continue;
            if (s.Corner)
            {
                _high.Add((s.Face, H - 0.3f, H + s.Wide + 0.7f));
                _high.Add((Next(s.Face), -H - s.Wide - 0.7f, -H + 0.3f));
                continue;
            }
            float start = s.Steps == 0 ? s.T0 : s.T0 + MathF.Max(0f, MathF.Ceiling((from - s.Y0) / s.Rise) - 1f) * s.Tread;
            _high.Add((s.Face, start - 0.3f, s.T1 + 0.3f));
        }
    }

    // Whether the stair passes the hoarding of `face` at x across it; whether the parapet of `face` is open at x; what stands.
    private bool HighStair(int face, float x)
    {
        foreach (var (f, a, b) in _high) if (f == face && Dir * x > a && Dir * x < b) return true;
        return false;
    }
    private bool Gap(int face, float x) => _arrival is { } a && a.Face == face && MathF.Abs(Dir * x - a.T) < 0.6f;
    private bool BalconyStands => Plan.Balcony && Plan.Hoarding && !_high.Any(h => h.Face == 3);
    private bool PillarStands => Plan.Pillar && !Plan.Roof && !(_arrival is { Face: 0 } a && MathF.Abs(a.T - Dir * (-Half + Up + 5f * 0.56f)) < 1.6f);
    private bool LowWallStands => Plan.LowWall && !Plan.StairForward; // (the stair's foot is there when it climbs toward the front)

    /// <summary>The way up, along the middle of the stair from its foot to its end (the last door's landing, or on through the parapet onto the top), in the world.</summary>
    public IReadOnlyList<Vector3> StairPath
    {
        get
        {
            var path = new List<Vector3>();
            for (int i = 0; i < _stair.Count; i++)
            {
                var s = _stair[i];
                if (s.Corner) { path.Add(Point(OnFace(s.Face, s.T0 + s.Wide / 2f, s.Wide / 2f, s.Y0))); continue; }
                // (By the middle of the narrower where it narrows.)
                float first = MathF.Min(s.Wide, i > 0 ? _stair[i - 1].Wide : s.Wide) / 2f, last = MathF.Min(s.Wide, i + 1 < _stair.Count ? _stair[i + 1].Wide : s.Wide) / 2f;
                path.Add(Point(OnFace(s.Face, s.T0 + 0.05f, first, s.Steps == 0 ? s.Y0 : s.Top(s.T0 + 0.05f))));
                float end = i == _stair.Count - 1 ? s.T1 - 0.4f : s.T1 - 0.05f; // (short of the rail across its end)
                path.Add(Point(OnFace(s.Face, end, last, s.Steps == 0 ? s.Y0 : s.Top(end))));
            }
            // (Then from the top's landing through the gap in the parapet onto the top.)
            if (_arrival is { } a)
            {
                path.Add(Point(OnFace(a.Face, a.T, UpperWide / 2f, Top)));
                path.Add(Point(OnFace(a.Face, a.T, -(Up + 0.35f), Top)));
                path.Add(Terrace!.Value);
            }
            return path;
        }
    }
    /// <summary>Where one comes out on the top from the stair (past the gap in the parapet), if it goes up there.</summary>
    public Vector3? Terrace => _arrival is { } a ? Point(OnFace(a.Face, a.T, -(Up + 1.2f), Top)) : null;
    /// <summary>Each floor above: before its door, on the landing, in the world.</summary>
    public IEnumerable<Vector3> Landings => _upDoors.Select((d, i) => Point(OnFace(d.Face, d.T, (i == 0 ? StairWide : UpperWide) / 2f, d.Floor)));

    private void Stair(List<Piece> into)
    {
        var rubble = RubbleFace;
        int seed = 0;
        foreach (var s in _stair)
        {
            var part = new List<Piece>();
            // (Steps above the ground floor go a hand into the wall above, which stands back a hand.)
            Piece Block(float t0, float t1, float bottom, float top, Surface stone, bool corner = false)
            {
                float x0 = Dir * t0, x1 = Dir * t1, inner = !corner && top > FloorTop + 0.05f ? Up + 0.05f : 0f;
                return Box(new(MathF.Min(x0, x1), bottom, -s.Wide), new(MathF.Max(x0, x1), top, inner), rubble, stone);
            }
            // (The treads of the corner stones' dark rock, 6 November 2026: "Colora la sommità degli scalini di un colore più scuro. come fatto con
            // le pietre scure verticali in rilievo delle abitazioni"; 0.85 until then.)
            if (s.Steps > 0)
                for (int i = 0; i < s.Steps; i++, seed++)
                {
                    float a = s.T0 + i * s.Tread, top = s.Y0 + (i + 1) * s.Rise;
                    part.Add(Block(a, a + s.Tread, s.Solid ? Low : top - StepDeep, top, Rock(s.Solid ? s.Steps - 1 - i : seed, 480, QuoinShade)));
                    if (!s.Solid && i % 3 == 1) Corbel(part, a + s.Tread / 2f, top - StepDeep, s.Wide, seed);
                }
            else if (s.Solid || s.Corner && !HighCorner(s))
                part.Add(Block(s.T0, s.T1, Low, s.Y0, Rock(seed++, 481, QuoinShade), s.Corner)); // (the first landing, a low corner's pier: built up from the ground)
            else if (s.Corner)
            {
                // A corner above the first floor: a slab on a bracket of stones stepping out of the tower's corner (piers of
                // 2 m up to 10 m high looked like a second tower, 29 October 2026).
                part.Add(Block(s.T0, s.T1, s.Y0 - StepDeep, s.Y0, Rock(seed++, 482, QuoinShade), true));
                foreach (var (reach, drop, k) in (ReadOnlySpan<(float, float, int)>)[(1.25f, 0.45f, 0), (0.8f, 0.9f, 1), (0.4f, 1.3f, 2)])
                {
                    float x0 = Dir * Half, x1 = Dir * (Half + reach);
                    part.Add(Box(new(MathF.Min(x0, x1), s.Y0 - StepDeep - drop, -reach), new(MathF.Max(x0, x1), s.Y0 - StepDeep - drop + 0.45f, 0f), RubbleFace, Rock(seed, 487 + k, 0.8f), solid: false));
                }
            }
            else
            {
                part.Add(Block(s.T0, s.T1, s.Y0 - StepDeep, s.Y0, Rock(seed++, 482, QuoinShade)));
                for (float c = s.T0 + 0.3f; c < s.T1 - 0.15f; c += 1.0f) Corbel(part, c, s.Y0 - StepDeep, s.Wide, seed++);
            }
            into.AddRange(part.Select(p => Face(p, s.Face)));
        }
        Props(into, Handrail);
    }

    // A corbel under the stair at t along the face (the frame turned to the front): two stones out of the wall, the upper
    // longer, under `y`.
    private void Corbel(List<Piece> into, float t, float y, float wide, int seed)
    {
        float x = Dir * t, inner = y > FloorTop ? Up + 0.05f : 0f;
        into.Add(Box(new(x - 0.15f, y - 0.3f, -wide * (0.7f + 0.1f * Hash(seed, 1, 483))), new(x + 0.15f, y, inner), RubbleFace, Rock(seed, 484, 0.8f), solid: false));
        into.Add(Box(new(x - 0.13f, y - 0.58f, -wide * (0.35f + 0.1f * Hash(seed, 2, 485))), new(x + 0.13f, y - 0.3f, inner), RubbleFace, Rock(seed, 486, 0.8f), solid: false));
    }

    // The handrail: posts and rails of rough wood along the stair's open side, from its foot up to the end, across where it
    // narrows past the first landing, round the corners, and at its end across back to the wall. Every piece its own section
    // and shade, a little out of true, the posts not quite upright, a lower rail missing here and there (the user's rule for
    // the tower's wood, 26 October 2026: "il legno è troppo perfettamente levigato, senza parti più grosse o più strette").
    // RailHigh over the line of the steps' noses; solid, it keeps one on the stair.
    private const float RailHigh = 0.95f, RailSpan = 1.3f;
    private void Handrail(List<Piece> into)
    {
        int seed = 500;
        void Post(Vector3 foot, float top)
        {
            seed++;
            float w = 0.045f + 0.025f * Hash(seed, 1, 501), d = 0.045f + 0.02f * Hash(seed, 2, 502);
            into.Add(Lean(new(foot.X, (foot.Y + top) / 2f, foot.Z), new(w, (top - foot.Y) / 2f, d), 0.05f * (Hash(seed, 3, 503) - 0.5f),
                Grain with { Tint = 0.62f + 0.3f * Hash(seed, 4, 504) }, 0.2f * (Hash(seed, 5, 505) - 0.5f), solid: true));
        }
        void Rail(Vector3 a, Vector3 b, float thick, bool solid)
        {
            seed++;
            var along = b - a;
            float flat = MathF.Sqrt(along.X * along.X + along.Z * along.Z), length = along.Length() + 0.08f + 0.1f * Hash(seed, 1, 511);
            // (A leaning block rises toward +x by its lean; turned a quarter about the upright, toward −z.)
            bool acrossZ = MathF.Abs(along.Z) > MathF.Abs(along.X);
            float rise = MathF.Atan2(along.Y, flat), slope = acrossZ ? -rise * MathF.Sign(along.Z) : rise * MathF.Sign(along.X);
            var middle = (a + b) / 2f + new Vector3(0.012f * (Hash(seed, 3, 513) - 0.5f), -0.025f * Hash(seed, 2, 512), 0f);
            into.Add(Lean(middle, new(length / 2f, thick * (0.8f + 0.45f * Hash(seed, 4, 514)), thick * (0.85f + 0.35f * Hash(seed, 5, 515))),
                slope + 0.03f * (Hash(seed, 6, 516) - 0.5f), Grain with { Tint = 0.6f + 0.32f * Hash(seed, 7, 517) }, (acrossZ ? MathF.PI / 2f : 0f) + 0.03f * (Hash(seed, 8, 518) - 0.5f), solid));
        }
        // The points along the open edge in order up the stair: where (at the height of the tread under it), and the line of the noses there.
        var points = new List<(Vector3 Foot, float Line)>();
        void At(int face, float t, float outward, float foot, float line) => points.Add((OnFace(face, t, outward, foot), line));
        float wide = 0f;
        for (int i = 0; i < _stair.Count; i++)
        {
            var s = _stair[i];
            float edge = s.Wide - 0.08f;
            if (s.Corner) { At(s.Face, s.T1 - 0.08f, edge, s.Y0, s.Y0); wide = s.Wide; continue; }
            if (wide > 0f && MathF.Abs(s.Wide - wide) > 0.01f) At(s.Face, s.T0, edge, s.Steps == 0 ? s.Y0 : s.Top(s.T0), s.Line(s.T0)); // (across the end of the wider)
            wide = s.Wide;
            if (s.Steps == 0) { At(s.Face, i == _stair.Count - 1 ? s.T1 - 0.08f : s.T1, edge, s.Y0, s.Y0); continue; }
            float from = i == 0 ? s.T0 + 0.12f : s.T0;
            int spans = Math.Max(1, (int)MathF.Round((s.T1 - from) / RailSpan));
            for (int j = i == 0 ? 0 : 1; j <= spans; j++)
            {
                float t = from + (s.T1 - from) * j / spans;
                At(s.Face, t, edge, s.Top(t - 0.01f), s.Line(t));
            }
        }
        // (At the end, across back to the wall.)
        var last = _stair[^1];
        At(last.Face, last.T1 - 0.08f, last.Y0 > FloorTop + 0.05f ? -(Up - 0.05f) : 0.1f, last.Y0, last.Y0);
        float Height(int i) => points[i].Line + RailHigh;
        for (int i = 0; i < points.Count; i++) Post(points[i].Foot, Height(i) + 0.06f + 0.06f * Hash(seed, 9, 506));
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vector3 a = points[i].Foot with { Y = Height(i) }, b = points[i + 1].Foot with { Y = Height(i + 1) };
            Rail(a - new Vector3(0f, 0.05f, 0f), b - new Vector3(0f, 0.05f, 0f), 0.045f, solid: true);
            if (Hash(i, 7, 519) > 0.2f) Rail(a - new Vector3(0f, 0.5f, 0f), b - new Vector3(0f, 0.5f, 0f), 0.03f, solid: false);
            // The guard behind it, unseen: in slices along it, each from under the treads to GuardHigh over the line of the
            // noses (the rail stopped the body only while it stood within a step's height and the body's of the feet).
            Vector3 p = points[i].Foot, q = points[i + 1].Foot;
            float lp = points[i].Line, lq = points[i + 1].Line, length = Vector2.Distance(new(p.X, p.Z), new(q.X, q.Z));
            int slices = Math.Max(1, (int)MathF.Ceiling(length / 0.25f));
            for (int k = 0; k < slices; k++)
            {
                Vector3 s0 = Vector3.Lerp(p, q, k / (float)slices), s1 = Vector3.Lerp(p, q, (k + 1f) / slices);
                float low = MathF.Min(float.Lerp(lp, lq, k / (float)slices), float.Lerp(lp, lq, (k + 1f) / slices)), high = MathF.Max(float.Lerp(lp, lq, k / (float)slices), float.Lerp(lp, lq, (k + 1f) / slices));
                var min = Vector3.Min(s0, s1) - new Vector3(0.04f, 0f, 0.04f);
                var max = Vector3.Max(s0, s1) + new Vector3(0.04f, 0f, 0.04f);
                AddGuard(Box(min with { Y = low - 0.35f }, max with { Y = high + GuardHigh }, Grain));
            }
        }
    }
    private const float GuardHigh = 1.9f; // (over the line of the noses: a jump from a tread reaches 1.14 m, and the body steps up 0.55 over what is under it)

    // ---- The furniture: KayKit's (29 October 2026) ------------------------------------------------------------------
    // After a trial of two free packs ("kaikit decisamente. Usa questi, riempi le stanze, sostituisci tutti i mobili creati
    // tranne l'armadio e i quadri"): every piece a model of KayKit Dungeon Remastered (CC0, assets/kaykit/dungeon), named
    // and placed here (Building.Furnish), drawn and made solid by the scene. What stays made in code: the wardrobe, whose
    // doors open; the pictures (the pack has none); the rugs (nor rugs); the lamps' shelves (where the lamps stand). The
    // tables, chairs, stools, beds, chests, barrels and crates made of boards since 28 October 2026 are gone. Sizes from the
    // pack's own scale, about Unit metres to its unit, so the pieces keep their proportions to one another.
    // Put places a piece in the room's frame as it is set out (with its door in the left wall), turned with the room
    // (FurnitureTurn quarter turns); its facing turns its front (the model's +z) from +z toward +x.
    private const float Unit = 0.7f;
    private int _furnitureTurn;
    private void Put(string model, float x, float y, float z, float facing, float size, bool byLength = false) =>
        Furnish(model, FacePoint(new Vector3(x, y, z), _furnitureTurn), facing + _furnitureTurn * MathF.PI / 2f, size, byLength);

    // The ground floor (the floor's boards at 0.1; tops of tables at TableTop over it): a table with two chairs, never more
    // and both turned to it (31 October 2026: "i tavoli... al massimo 2 sedie"; the stool beside it went)
    // Everything stands straight against a wall, with room to walk (the same day: "in modo da non impedire il passaggio del
    // personaggio e da non sembrare disposti male (tranne nelle torri diroccate)"): a narrow room has no crate, small barrel or keg.
    // (along the left wall as on the first, along the right one under its window, or across by the back wall: the varied
    // towers', by the seed), a candle, a plate and a bottle on it; barrels in the front corner across from the table, a crate
    // in the one on the right, a chest by the back wall (or the right one), a banner on the front wall left of the door. A
    // ruin's: a broken table, a stool, a barrel, a burnt-down candle.
    private const float TableTop = 1f * Unit, TightRoom = 2.4f;
    private const float HungOff = 0.14f; // (what hangs: its middle off the wall, past its own thickness and the bulges)
    private const float BannerWide = 0.5f; // (a banner's width to its height)
    private void Furnish(List<Piece> into)
    {
        float inX = Half - Wall, near = Wall, far = Depth - Wall, mid = Depth / 2f, f = 0.1f, s = Half / 3.4f;
        float R(int salt) => Hash(1, salt, 900);
        int layout = Plan.Seed == 0 ? 0 : (int)(R(2) * 3f) % 3;
        (float tx, float tz) = layout switch { 0 => (-inX + 0.85f, mid), 1 => (inX - 0.85f, mid), _ => (-inX + 1.05f, far - 0.85f) };
        if (Plan.Collapsed)
        {
            Put("table_medium_broken", tx, f, tz, 0.3f, 0.68f);
            Put("stool", tx + (layout == 1 ? -1.2f : 1.2f), f, tz, 0f, 0.5f * Unit);
            Put("barrel_small", (layout == 1 ? -1f : 1f) * (inX - 0.5f), f, near + 0.5f, 0.4f, 0.71f);
            Put("candle_melted", tx + (layout == 1 ? -0.9f : 0.9f), f, tz + 0.7f, 0f, 0.2f);
            return;
        }
        Put("table_medium", tx, f, tz, 0f, TableTop);
        if (layout == 2)
        {
            Put("chair", tx - 0.45f, f, tz - 1.05f, 0f, 1.23f * Unit);
            Put("chair", tx + 0.45f, f, tz - 1.05f, 0f, 1.23f * Unit);
        }
        else
        {
            Put("chair", tx, f, tz - 1.05f, 0f, 1.23f * Unit);
            Put("chair", tx, f, tz + 1.05f, MathF.PI, 1.23f * Unit);
        }
        Put("candle_lit", tx - 0.3f, f + TableTop, tz - 0.2f, 0f, 0.25f);
        Put("plate_food_B", tx + 0.25f, f + TableTop, tz + 0.25f, 0.5f, 0.3f, byLength: true);
        Put("bottle_A_brown", tx + 0.3f, f + TableTop, tz - 0.35f, 0f, 0.25f);
        // (The barrels in the front corner across from the table, one behind the other along the side wall, clear of the
        // door's leaf; a crate in the other. Side by side by the door, one barrel stood in the leaf's way, and crates
        // stacked by the table met a chair in the narrow towers.)
        float bx = layout == 1 ? -1f : 1f;
        bool narrow = inX < TightRoom;
        Put("barrel_large", bx * (inX - 0.5f), f, near + 0.5f, 0.3f, 1.0f);
        if (!narrow) Put("barrel_small", bx * (inX - 0.4f), f, near + 1.4f, 1.1f, 0.71f);
        if (!narrow) Put("box_small", bx * (inX - 1.35f), f, near + 0.4f, 0f, 0.6f); // (beside the barrel: in the other corner it left a hole behind the chair)
        if (layout != 1 && !narrow) Put("keg", inX - 0.5f, f, mid + 0.5f, -MathF.PI / 2f, 1.0f); // (under the right window, the wall free of the table)
        if (layout == 2) Put("trunk_medium_A", inX - 0.4f, f, far - 0.7f, -MathF.PI / 2f, 0.73f * Unit);
        else Put("trunk_medium_A", bx * 1.1f * s, f, far - 0.36f, MathF.PI, 0.73f * Unit); // (across the room from the table: behind its chair it left a hole)
        // (The banner in the middle of the wall between the doorway and the corner's stones, as wide as that leaves.)
        float bannerFrom = DoorHalf + 0.25f, bannerTo = inX - 0.4f;
        Put(R(5) < 0.5f ? "banner_red" : "banner_green", -(bannerFrom + bannerTo) / 2f, f + 1.1f, near + HungOff, 0f, MathF.Min(1.7f, (bannerTo - bannerFrom) / BannerWide));
    }

    // The room above the ground floor (its door in the left wall: the first landing's), the bedroom: in its frame (x across
    // ±UpIn, z from UpFront to UpBack). The bed along the right wall at the back, its night table (the model's own) toward
    // the room; a garrison's second bed at the front end; a chest at the foot of a single bed; the wardrobe on the left wall
    // away from the door (made in code: its doors open, WardrobeDoors); the rug (made in code), its own size, between the
    // wardrobe and the bed; three pictures on walls chosen among the free ones (not on the window, not by the shelf; one in a
    // ruin, whose bed is a mattress on the floor under the roof left standing). Window: 0 front, 2 back, 3 right; -1 none.
    private void Bedroom(List<Piece> into, int window, float doorZ, int shelfTurn)
    {
        _props.Add(WardrobeDoors);
        float f = FloorTop, upIn = UpIn, upBack = UpBack, mid = Depth / 2f, s = Half / 3.4f;
        float R(int salt) => Hash(1, salt, 900);
        bool sparse = Plan.Collapsed;
        const float BedLong = 3.06f * Unit, BedWide = 2.61f * Unit; // (bed_decorated with its night table)
        float bz0, bz1, bedX0;
        if (sparse)
        {
            (bz0, bz1, bedX0) = (UpFront + 0.1f, UpFront + 0.1f + 2.0f, upIn - 1.05f);
            Put("bed_floor", upIn - 0.55f, f, (bz0 + bz1) / 2f, 0f, 2.0f, byLength: true);
            Put("candle_melted", upIn - 1.3f, f, bz0 + 0.3f, 0f, 0.2f);
        }
        else
        {
            (bz0, bz1, bedX0) = (upBack - BedLong - 0.05f, upBack - 0.05f, upIn - BedWide - 0.03f);
            Put("bed_decorated", upIn - BedWide / 2f - 0.03f, f, (bz0 + bz1) / 2f, MathF.PI, BedLong, byLength: true);
            if (Plan.Beds > 1) Put("bed_decorated", upIn - BedWide / 2f - 0.03f, f, UpFront + 0.05f + BedLong / 2f, MathF.PI, BedLong, byLength: true);
            else Put("trunk_medium_A", upIn - 0.45f, f, bz0 - 0.42f, -MathF.PI / 2f, 0.73f * Unit);
        }
        // The wardrobe on the left wall away from the door; its two doors open (WardrobeDoors).
        Wardrobe(into, -upIn, WardrobeFront, WardrobeFrom, WardrobeTo, f, 1.95f, 670);
        into.Add(Box(new(-upIn, f + 1.95f, WardrobeFrom - 0.06f), new(WardrobeFront + 0.06f, f + 2.03f, WardrobeTo + 0.06f), Timber with { Tint = 0.6f }, solid: false));
        // The rug, its own size, between the wardrobe and the bed.
        var wool = Wool with { Tint = 0.65f + 0.5f * R(1) };
        float rx0 = WardrobeFront + 0.3f + 0.2f * R(4), rx1 = bedX0 - 0.3f - 0.15f * R(5); // (narrower than it was: the bed with its night table is wider)
        float rz0 = UpFront + 1.0f + 0.6f * R(6), rz1 = upBack - 0.9f - 0.6f * R(7);
        if (!sparse && rx1 - rx0 > 0.6f && rz1 - rz0 > 1.0f)
        {
            into.Add(Box(new(rx0 + 0.12f, f - 0.03f, rz0 + 0.12f), new(rx1 - 0.12f, f + 0.012f, rz1 - 0.12f), wool, solid: false));
            foreach (var (a, b) in (ReadOnlySpan<(Vector2, Vector2)>)[(new(rx0, rz0), new(rx1, rz0 + 0.12f)), (new(rx0, rz1 - 0.12f), new(rx1, rz1)),
                         (new(rx0, rz0 + 0.12f), new(rx0 + 0.12f, rz1 - 0.12f)), (new(rx1 - 0.12f, rz0 + 0.12f), new(rx1, rz1 - 0.12f))])
                into.Add(Box(new(a.X, f - 0.03f, a.Y), new(b.X, f + 0.014f, b.Y), Wool with { Tint = 0.4f + 0.3f * R(8) }, solid: false));
        }
        // The pictures.
        float between = WardrobeTo < doorZ ? (WardrobeTo + doorZ - UpDoorHalf) / 2f : (doorZ + UpDoorHalf + WardrobeFrom) / 2f;
        var spots = new List<(Vector3 At, int Wall)>
        {
            (new(-1.3f * s, f + 1.65f, upBack), 3),
            (new(1.6f * s, f + 1.7f, upBack), 3),
            (new(upIn, f + 1.55f, (bz0 + bz1) / 2f), 2),
            (new(-1.6f * s, f + 1.55f, UpFront), 1),
            (new(1.5f * s, f + 1.6f, UpFront), 1),
        };
        if (Plan.Beds == 1 && !sparse) spots.Add((new(upIn, f + 1.55f, UpFront + 0.9f), 2));
        if (MathF.Abs(WardrobeTo < doorZ ? doorZ - UpDoorHalf - WardrobeTo : WardrobeFrom - doorZ - UpDoorHalf) > 0.9f) spots.Add((new(-upIn, f + 1.5f, between), 0));
        // (Picture's walls: 0 left, 1 front, 2 right, 3 back; the room's faces: 0 front, 1 left, 2 back, 3 right.)
        static int FaceOf(int wall) => wall switch { 0 => 1, 1 => 0, 2 => 3, _ => 2 };
        float shelfAt = shelfTurn == 0 ? UpShelfX * (Plan.Seed == 0 ? 1f : s) : -UpShelfX * s;
        spots.RemoveAll(p =>
        {
            int face = FaceOf(p.Wall);
            float along = face is 0 or 2 ? p.At.X : p.At.Z - mid;
            return face == window && MathF.Abs(along) < 1.1f || face == (shelfTurn == 0 ? 2 : 0) && MathF.Abs(along - shelfAt) < 0.95f
                || sparse && Plan.Floors == 1 && face == 2; // (the back wall of a ruin's last room is under the open sky)
        });
        for (int k = 0; k < (sparse ? 1 : 3) && spots.Count > 0; k++)
        {
            var (at, wall) = spots[(int)(R(10 + k) * spots.Count) % spots.Count];
            spots.Remove((at, wall));
            Picture(into, at, wall, 0.3f + 0.25f * R(20 + k), 0.3f + 0.12f * R(30 + k), 680 + k);
        }
    }

    // The room above the bedroom on a tower of two floors or more above: a store room. In its frame (its door in the left
    // wall at `doorZ`, its window and shelf as for the bedroom): barrels in a corner of the right wall, crates stacked in the
    // other (low under the shelf), a stack of small barrels along the right wall between, a small chest on the left wall
    // past the door, a picture across from the door. A ruin's: a barrel, a crate.
    private void Storeroom(List<Piece> into, float f, int window, float doorZ, int shelfTurn, int k)
    {
        float R(int salt) => Hash(k, salt, 950);
        float upIn = UpIn, mid = Depth / 2f;
        // Along the right wall from one end: the barrels (never under the shelf when that is on the back wall: then at the
        // front), at the other end the crates (low under the shelf), between them a stack of small barrels where it fits
        // and the window is not over it. (A second row, a third barrel and a keg, stood in the middle of the room.)
        bool barrelsBack = shelfTurn == 2 && R(1) < 0.5f, low = shelfTurn == 0 && !barrelsBack;
        float along = barrelsBack ? -1f : 1f, barrelEnd = barrelsBack ? UpBack : UpFront, crateEnd = barrelsBack ? UpFront : UpBack;
        int barrels = Plan.Collapsed ? 1 : 2;
        for (int i = 0; i < barrels; i++)
            Put("barrel_large", upIn - 0.5f, f, barrelEnd + along * (0.5f + 0.95f * i), 0.7f * i + R(3), 1.0f);
        bool crates = !low && !Plan.Collapsed;
        float crateLong = crates ? 1.35f : 0.65f;
        Put(crates ? "crates_stacked" : "box_small", upIn - (crates ? 0.68f : 0.4f), f, crateEnd - along * crateLong / 2f, -MathF.PI / 2f, crates ? 1.3f : 0.6f);
        if (Plan.Collapsed) return;
        float from = barrelEnd + along * (0.05f + 0.95f * barrels), to = crateEnd - along * (crateLong + 0.05f);
        if (window != 3 && MathF.Abs(to - from) > 1.3f) Put("barrel_small_stack", upIn - 0.34f, f, (from + to) / 2f, -MathF.PI / 2f, 1.77f * Unit);
        float chest = doorZ > mid ? UpFront + 0.6f : UpBack - 0.6f;
        Put("trunk_small_A", -upIn + 0.32f, f, chest, MathF.PI / 2f, 0.48f * Unit);
        // A picture on the wall across from the door: on the window's other side when the window is there.
        float side = window == 3 ? (barrelsBack ? -1.3f : 1.3f) : 0f; // (over the barrels or the crates when the window is in the middle)
        Picture(into, new(upIn, f + 1.75f, mid + side * Half / 3.4f), 2, 0.3f + 0.15f * R(60), 0.28f + 0.1f * R(61), 690 + k);
    }

    // The garrison's armoury, the room above the dormitory (in its frame: the door in the left wall at `doorZ`): swords
    // crossed on shields hung on the right wall (on the back when the window is in the right wall), a big chest for arms
    // along the left wall past the door, a table with a candle, a keg and a barrel in the corners.
    private void Armoury(List<Piece> into, float f, int window, float doorZ, int shelfTurn, int k)
    {
        float upIn = UpIn, mid = Depth / 2f;
        foreach (float dz in (ReadOnlySpan<float>)[-0.85f, 0.85f]) // (on the back: left of the shelf)
        {
            if (window == 3) Put("sword_shield", dz < 0f ? -1.4f : 0f, f + 0.65f, UpBack - HungOff, MathF.PI, 1.67f * Unit * 0.85f);
            else Put("sword_shield", upIn - HungOff, f + 0.65f, mid + dz, -MathF.PI / 2f, 1.67f * Unit * 0.85f);
        }
        float near = doorZ > mid ? UpFront + 0.75f : UpBack - 0.75f, other = doorZ > mid ? UpBack - 0.5f : UpFront + 0.5f;
        float corner = doorZ > mid ? UpFront + 0.45f : UpBack - 0.45f;
        Put("trunk_large_A", -upIn + 0.5f, f, near, MathF.PI / 2f, TableTop);
        Put("table_small", -0.3f, f, other, 0f, TableTop);
        Put("candle_lit", -0.3f, f + TableTop, other, 0f, 0.25f);
        Put("keg", upIn - 0.5f, f, other, 0f, 1.0f);
        Put("barrel_small", upIn - 0.45f, f, corner, 0.5f, 0.71f);
        // A banner: on the right wall when the swords are on the back, else on the back wall left of the shelf, on the front when the window is behind.
        if (window == 3) Put("banner_shield_red", upIn - HungOff, f + 1.0f, mid - 1.6f, -MathF.PI / 2f, 1.7f);
        else if (window != 2) Put("banner_red", -0.9f, f + 1.0f, UpBack - HungOff, MathF.PI, 1.7f);
        else Put("banner_red", 1.0f, f + 1.0f, UpFront + HungOff, 0f, 1.7f);
    }


    // The farm's barn (29 October 2026, the kinds of tower): a shed on the right face, open on its three sides, from
    // BarnFrom to BarnTo along it and BarnOut out: posts and beams, a roof of boards sloping from the wall over the ground
    // floor's window down to the posts; under it bales of hay in two rows along the wall (low: the window is over them) and a
    // pile of logs at one end. Its floor bare earth, as the pen's.
    private const float BarnOut = 2.8f, BarnFrom = 1.0f;
    private float BarnTo => Depth - 1.0f;
    private void Barn(List<Piece> into)
    {
        float H = Half, x1 = H + BarnOut, z0 = BarnFrom, z1 = BarnTo;
        foreach (float z in (ReadOnlySpan<float>)[z0 + 0.1f, (z0 + z1) / 2f, z1 - 0.1f])
            into.Add(Box(new(x1 - 0.22f, -0.2f, z - 0.1f), new(x1 - 0.02f, 2.55f, z + 0.1f), Grain with { Tint = 0.7f + 0.25f * Hash((int)(z * 10f), 1, 781) }));
        into.Add(Box(new(x1 - 0.24f, 2.45f, z0 - 0.05f), new(x1, 2.62f, z1 + 0.05f), Timber, solid: false));
        into.Add(Box(new(H, 3.42f, z0 - 0.2f), new(H + 0.22f, 3.6f, z1 + 0.2f), Timber, solid: false));
        // The roof: boards side by side across the shed, each its own width, thickness and length, not quite at one slope.
        float dx = BarnOut + 0.3f, dy = 1.0f, slope = MathF.Atan2(dy, dx), length = MathF.Sqrt(dx * dx + dy * dy);
        // (From 3 cm inside the beam's ends: from them, the first and the last, askew, crossed its end faces, 3 November 2026.)
        for (float z = z0 - 0.17f; z < z1 + 0.17f - 0.05f;)
        {
            int k = (int)(z * 10f);
            float w = MathF.Min(0.2f + 0.16f * Hash(k, 1, 782), z1 + 0.17f - z), thick = 0.05f + 0.03f * Hash(k, 2, 783), longer = 0.2f * (Hash(k, 3, 784) - 0.5f);
            into.Add(Lean(new(H + dx / 2f + longer / 2f, 3.6f - dy / 2f + 0.03f * Hash(k, 5, 785), z + w / 2f), new(length / 2f + MathF.Abs(longer) / 2f, thick, w / 2f - 0.01f),
                -slope + 0.04f * (Hash(k, 4, 786) - 0.5f), Grain with { Tint = 0.55f + 0.3f * Hash(k, 6, 787) }, 0.02f * (Hash(k, 7, 788) - 0.5f), solid: true));
            z += w;
        }
        // The bales: two rows against the wall, each bale its own length and a little askew; the logs at the far end.
        var hay = new Surface(Stone.Hay, 1f, 1.2f);
        float logs = z1 - 1.4f;
        for (int row = 0; row < 2; row++)
            for (float z = z0 + 0.15f + row * 0.35f; z < logs - 0.5f;)
            {
                int k = (int)(z * 10f) + 100 * row;
                float bale = 0.8f + 0.25f * Hash(k, 1, 789);
                if (z + bale > logs - 0.2f) break;
                into.Add(Lean(new(H + 0.45f + 0.08f * Hash(k, 2, 790), row * 0.46f + 0.23f, z + bale / 2f), new(0.3f, 0.22f, bale / 2f - 0.02f), 0.04f * (Hash(k, 3, 791) - 0.5f),
                    hay with { Tint = 0.85f + 0.25f * Hash(k, 4, 792) }, 0.06f * (Hash(k, 5, 793) - 0.5f), solid: true));
                z += bale + 0.04f;
            }
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4 - row; i++)
            {
                float z = logs + 0.16f + (i + 0.5f * row) * 0.3f;
                into.Add(Lean(new(H + 0.9f, 0.14f + row * 0.25f, z), new(0.7f + 0.1f * Hash(i, row, 794), 0.12f, 0.12f), 0.03f * (Hash(i, row, 795) - 0.5f),
                    Timber with { Tint = 0.7f + 0.3f * Hash(i, row, 796) }, 0.08f * (Hash(i, row, 797) - 0.5f), solid: row == 0));
            }
    }

    // The lookout's brazier on the top, in the middle: an iron bowl on three legs, black coals and charred sticks in it.
    private void Brazier(List<Piece> into)
    {
        var at = new Vector3(0f, Top, Depth / 2f);
        for (int k = 0; k < 3; k++)
        {
            float a = k * MathF.Tau / 3f + 0.3f;
            into.Add(Lean(at + new Vector3(0.28f * MathF.Cos(a), 0.3f, 0.28f * MathF.Sin(a)), new(0.03f, 0.3f, 0.03f), 0.15f, Iron, a, solid: false));
        }
        into.Add(new Piece(PieceKind.Drum, at + new Vector3(0f, 0.55f, 0f), new(0.28f, 0f, 0f), 0.22f, 0.42f, 1, Iron, Iron with { Tint = 0.6f }, true));
        for (int k = 0; k < 4; k++)
            Chunk(into, at + new Vector3(0.18f * (Hash(k, 1, 798) - 0.5f), 0.86f, 0.18f * (Hash(k, 2, 798) - 0.5f)), new(0.12f, 0.06f, 0.1f), Hash(k, 3, 798) * 3f, 0.3f, Rock(k, 799, 0.25f));
        foreach (float a in (ReadOnlySpan<float>)[0.4f, 2.2f])
            into.Add(Lean(at + new Vector3(0.05f * MathF.Cos(a), 0.93f, 0.05f * MathF.Sin(a)), new(0.32f, 0.03f, 0.03f), 0.25f, Timber with { Tint = 0.25f }, a, solid: false));
    }

    // The ruin's last room, its roof half fallen: the stone roof and the ceiling's boards over its front part only, ending
    // raggedly; one beam left, one fallen across the floor, stones fallen in the back part, open to the sky.
    private void FallenRoof(List<Piece> into)
    {
        float f = FloorAt(Plan.Floors), cut = UpFront + 0.45f * (UpBack - UpFront), spread = Depth / 6.8f;
        into.Add(Box(new(-UpIn, Top - 0.3f, UpFront), new(UpIn, Top, cut), RubbleFace, MossTop));
        for (float x = -UpIn; x < UpIn - 0.05f;)
        {
            int k = (int)((x + Half) * 10f);
            float w = MathF.Min(0.2f + 0.14f * Hash(k, 1, 801), UpIn - x), reach = cut + 0.5f * Hash(k, 2, 802);
            into.Add(Box(new(x + 0.008f, Top - 0.42f, UpFront), new(x + w - 0.008f, Top - 0.3f, reach), Timber, Planks));
            x += w;
        }
        for (int k = 0; k < 5; k++) // (the ragged edge of what stands)
            Chunk(into, new(-UpIn + (2f * UpIn) * (k + 0.5f) / 5f, Top - 0.1f, cut + 0.05f), new(0.3f, 0.16f, 0.2f), Hash(k, 3, 803) * 3f, 0.4f * (Hash(k, 4, 803) - 0.5f), Rock(k, 804, 0.8f));
        into.Add(Lean(new(0f, Top - 0.42f - 0.16f, 1.9f * spread), new(UpIn + 0.2f, 0.16f, 0.13f), 0.01f, Timber with { Tint = 0.65f }, 0.03f));
        float fall = (UpBack - cut) * 0.8f;
        into.Add(Lean(new(0.3f, f + 0.9f, cut + fall / 2f), new(1.7f, 0.15f, 0.12f), 0.55f, Timber with { Tint = 0.55f }, 0.4f));
        for (int k = 0; k < 6; k++)
            Chunk(into, new(-UpIn + 0.5f + (UpIn - 0.8f) * Hash(k, 5, 805), f + 0.12f, cut + 0.4f + (UpBack - cut - 0.8f) * Hash(k, 6, 805)), new(0.24f, 0.13f, 0.2f),
                Hash(k, 7, 805) * 3f, 0.3f * (Hash(k, 8, 805) - 0.5f), Rock(k, 806, 0.85f));
    }

    // A box of boards (a chest, a night table, a wardrobe) from x0 to x1, z0 to z1, `high` tall, its lid a little wider.
    // The wardrobe's body, its back on the wall at x0, its front at x1, from z0 to z1 (6 November 2026: "quando apro l'armadio l'interno è troppo
    // semplice, privo di scaffalature. Realizza qualcosa di più articolato"; a solid box behind its doors until then): sides, back, bottom and
    // top of boards round a dark inside, a board down the middle; on the left three shelves with folded linen and a jug, on the right a shelf
    // above a pole with two cloaks hanging (plain dark linen: of the rugs' wool they wore the rug's pattern) and a drawer at the foot. What one walks against is the whole of it (a guard), not its inside.
    private void Wardrobe(List<Piece> into, float x0, float x1, float z0, float z1, float floor, float high, int seed)
    {
        float top = floor + high - 0.04f, bottom = floor + 0.12f, roof = floor + 1.85f, mid = (z0 + z1) / 2f, back = x0 + 0.03f, inner = x1 - 0.03f;
        var body = Grain with { Tint = 0.62f + 0.2f * Hash(seed, 1, 621) };
        var board = Grain with { Tint = 0.55f + 0.15f * Hash(seed, 4, 624) };
        Piece Board(Vector3 a, Vector3 b, Surface s) => Box(Vector3.Min(a, b), Vector3.Max(a, b), s, solid: false);
        into.Add(Board(new(x0, floor, z0), new(back, top, z1), body with { Tint = 0.34f })); // (the back, dark: the inside's shade)
        into.Add(Board(new(x0, floor, z0), new(x1, top, z0 + 0.05f), body));
        into.Add(Board(new(x0, floor, z1 - 0.05f), new(x1, top, z1), body));
        into.Add(Box(new(x0, floor, z0), new(x1, bottom, z1), body, Timber with { Tint = 0.45f }, solid: false));
        into.Add(Box(new(x0, roof, z0), new(x1, top, z1), body, Timber with { Tint = 0.6f }, solid: false));
        into.Add(Board(new(back, bottom, mid - 0.015f), new(inner, roof, mid + 0.015f), board));
        // The left: three shelves, linen folded in piles of its own height and shade on two, a pewter jug on the top one.
        float l0 = z0 + 0.05f, l1 = mid - 0.015f;
        int k = 0;
        foreach (float y in (ReadOnlySpan<float>)[0.55f, 0.98f, 1.4f])
        {
            into.Add(Board(new(back, floor + y - 0.025f, l0), new(inner - 0.02f, floor + y, l1), board with { Tint = board.Tint * (0.95f + 0.1f * Hash(seed, k, 625)) }));
            if (y < 1.2f)
                for (float z = l0 + 0.04f; z < l1 - 0.2f; z += 0.24f, k++)
                {
                    float pile = 0.12f + 0.14f * Hash(seed, k, 626);
                    into.Add(Board(new(back + 0.06f, floor + y, z), new(inner - 0.08f - 0.06f * Hash(seed, k, 627), floor + y + pile, z + 0.2f), Linen with { Tint = 0.7f + 0.35f * Hash(seed, k, 628) }));
                }
            k++;
        }
        float jug = (l0 + l1) / 2f;
        into.Add(new Piece(PieceKind.Drum, new((back + inner) / 2f, floor + 1.4f, jug), new(0.16f, 0f, 0f), 0.06f, 0.045f, 1, Pewter, Pewter, false));
        // The right: a shelf up high, the pole under it, two cloaks hanging from it, a drawer at the foot.
        float r0 = mid + 0.015f, r1 = z1 - 0.05f, pole = floor + 1.5f, across = (back + inner) / 2f;
        into.Add(Board(new(back, floor + 1.62f - 0.025f, r0), new(inner - 0.02f, floor + 1.62f, r1), board));
        into.Add(new Piece(PieceKind.Drum, new(across, pole - 0.015f, r0), new(r1 - r0, 0f, 0f), 0.015f, 0.015f, 2, Iron, Iron, false));
        for (int c = 0; c < 2; c++)
        {
            float z = r0 + 0.08f + c * 0.26f + 0.04f * Hash(seed, c, 629), wide = 0.22f, drop = 0.75f + 0.25f * Hash(seed, c, 630);
            into.Add(Board(new(across - 0.04f - 0.03f * Hash(seed, c, 631), pole - drop, z), new(across + 0.04f + 0.03f * Hash(seed, c, 632), pole + 0.02f, z + wide), Linen with { Tint = 0.3f + 0.25f * Hash(seed, c, 633) }));
        }
        into.Add(Board(new(back, bottom, r0), new(inner, bottom + 0.3f, r1), board with { Tint = board.Tint * 1.15f }));
        into.Add(Board(new(inner, bottom + 0.12f, (r0 + r1) / 2f - 0.05f), new(inner + 0.025f, bottom + 0.17f, (r0 + r1) / 2f + 0.05f), Iron));
        // The cornice over it all, and what one walks against.
        into.Add(Box(new(x0 - 0.02f, top, z0 - 0.02f), new(x1 + 0.02f, floor + high + 0.005f * Hash(seed, 2, 622), z1 + 0.02f), Grain with { Tint = 0.7f }, Grain with { Tint = 0.72f + 0.2f * Hash(seed, 3, 623) }, solid: false));
        AddGuard(Box(new(x0, floor, z0), new(x1, floor + high, z1), Grain));
    }

    // A picture on a wall: the canvas in a frame of four battens, its middle `at` on the inner face of the wall, half `w`
    // wide and half `h` high, facing into the room: wall 0 the left (facing +x), 2 the right (facing −x), 1 the front (facing +z), 3 the back (facing −z).
    private static void Picture(List<Piece> into, Vector3 at, int wall, float w, float h, int seed)
    {
        Vector3 P(float across, float y, float outward) => wall switch
        {
            0 => new(at.X + outward, at.Y + y, at.Z + across),
            2 => new(at.X - outward, at.Y + y, at.Z - across),
            3 => new(at.X - across, at.Y + y, at.Z - outward),
            _ => new(at.X + across, at.Y + y, at.Z + outward),
        };
        void Slab(float a0, float y0, float o0, float a1, float y1, float o1, Surface s)
        {
            Vector3 a = P(a0, y0, o0), b = P(a1, y1, o1);
            into.Add(Box(Vector3.Min(a, b), Vector3.Max(a, b), s, solid: false));
        }
        Slab(-w, -h, 0f, w, h, 0.025f, Painting with { Tint = 0.85f + 0.2f * Hash(seed, 1, 631) });
        const float t = 0.05f;
        var frame = Timber with { Tint = 0.5f + 0.2f * Hash(seed, 2, 632) };
        Slab(-w - t, -h - t, 0f, w + t, -h, 0.05f, frame);
        Slab(-w - t, h, 0f, w + t, h + t, 0.05f, frame);
        Slab(-w - t, -h, 0f, -w, h, 0.05f, frame);
        Slab(w, -h, 0f, w + t, h, 0.05f, frame);
    }

    private void Inside(List<Piece> into)
    {
        float H = Half, D = Depth; const float T = Wall;
        float inX = H - T, near = T, far = D - T; // the inner faces: x = ±inX, z = near and far

        // The ceiling: boards running front to back, on beams running across.
        for (float x = -inX; x < inX - 0.05f;)
        {
            int k = (int)((x + inX) * 10f);
            float w = MathF.Min(0.18f + 0.16f * Hash(k, 1, 401), inX - x), drop = 0.03f * Hash(k, 2, 402);
            float thick = 0.18f + 0.07f * Hash(k, 3, 403);
            into.Add(Box(new(x + 0.008f, FloorTop - thick - drop, near), new(x + w - 0.008f, FloorTop - drop, far), Grain with { Tint = 0.7f + 0.3f * Hash(k, 4, 404) }));
            x += w;
        }
        float spread = Depth / 6.8f;
        foreach (var (z, i) in (ReadOnlySpan<(float, int)>)[(2.0f * spread, 0), (3.45f * spread, 1), (4.75f * spread, 2)])
        {
            float w = 0.22f + 0.12f * Hash(i, 5, 405), h = 0.26f + 0.12f * Hash(i, 6, 406);
            float sag = 0.025f * (Hash(i, 7, 407) - 0.5f), turn = 0.05f * (Hash(i, 8, 408) - 0.5f);
            into.Add(Lean(new(0f, FloorTop - 0.2f - h / 2f - 0.03f * Hash(i, 9, 409), z), new(inX + 0.3f, h / 2f, w / 2f), sag, Timber with { Tint = 0.65f + 0.25f * Hash(i, 10, 410) }, turn));
        }

        // Stones out of the four inner corners, from the floor to the ceiling, each its own size
        // and standing out its own amount along either wall.
        int seed = 0;
        foreach (float sx in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (float sz in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float cx = sx * inX, cz = sz < 0 ? near : far;
            seed++;
            for (float y = 0.1f; y < FloorTop - 0.4f; seed++)
            {
                float h = 0.22f + 0.3f * Hash(seed, 1, 411);
                if (Hash(seed, 2, 412) < 0.75f)
                {
                    // Two stones meeting in the corner, one along each wall, each standing out of its
                    // wall its own amount (the one on the side a little lower: their tops never meet).
                    float dz = sz < 0 ? 1f : -1f; // (into the room along z; along x it is −sx)
                    float alongX = 0.2f + 0.4f * Hash(seed, 3, 413), alongZ = 0.2f + 0.4f * Hash(seed, 4, 414);
                    float outX = 0.03f + 0.1f * Hash(seed, 5, 415), outZ = 0.03f + 0.1f * Hash(seed, 6, 416);
                    float lean = 0.08f * (Hash(seed, 7, 417) - 0.5f), turn = 0.08f * (Hash(seed, 8, 419) - 0.5f);
                    Vector3 Block(float xa, float xb, float za, float zb, float y0, float y1) =>
                        new((xa + xb) / 2f, (y0 + y1) / 2f, (za + zb) / 2f);
                    Vector3 Half(float xa, float xb, float za, float zb, float y0, float y1) =>
                        new(MathF.Abs(xb - xa) / 2f, (y1 - y0) / 2f, MathF.Abs(zb - za) / 2f);
                    float xa = cx - sx * alongX, xb = cx + sx * 0.05f, za = cz - dz * 0.05f, zb = cz + dz * outZ;
                    into.Add(Lean(Block(xa, xb, za, zb, y, y + h - 0.02f), Half(xa, xb, za, zb, y, y + h - 0.02f), lean, Rock(seed, 418, 0.8f), turn));
                    xa = cx - sx * outX; za = cz; zb = cz + dz * alongZ;
                    into.Add(Lean(Block(xa, xb, za, zb, y, y + h - 0.05f), Half(xa, xb, za, zb, y, y + h - 0.05f), -lean, Rock(seed, 438, 0.8f), -turn));
                }
                y += h;
            }
        }

        // A course of rough stones along the foot of the walls, and patches of walling out of them.
        void Course(Func<float, float, Vector3> at, Vector3 inward, Vector3 along, float from, float to, int wall, Func<float, float, bool> open)
        {
            for (float a = from; a < to - 0.1f; seed++)
            {
                float w = MathF.Min(0.3f + 0.4f * Hash(seed, 1, 421), to - a), h = 0.12f + 0.22f * Hash(seed, 2, 422), outward = 0.06f + 0.12f * Hash(seed, 3, 423);
                if (!open(a + w / 2f, 0.2f))
                {
                    var middle = at(a + w / 2f, 0.1f + h / 2f - 0.04f) + inward * (outward / 2f - 0.04f);
                    var half = Abs(along * (w / 2f - 0.02f)) + new Vector3(0f, h / 2f, 0f) + Abs(inward * (outward / 2f + 0.04f));
                    into.Add(Lean(middle, half, 0.1f * (Hash(seed, 4, 424) - 0.5f), Rock(seed, 425 + wall, 0.75f), 0.06f * (Hash(seed, 5, 426) - 0.5f)));
                }
                a += w + 0.02f;
            }
            // Patches of walling out of the face: a row or two of blocks side by side, each block its
            // own size and standing out its own amount (the user's word: "pezzi di muretto a blocchi
            // che danno texture al muro").
            var laid = new List<(float A0, float A1, float Y0, float Y1)>();
            for (int k = 0; k < 4; k++, seed++)
            {
                float a0 = from + 0.3f + (to - from - 1.6f) * Hash(seed, 6, 427), y0 = 0.5f + (FloorTop - 1.6f) * Hash(seed, 7, 428); // (3.8 for the first)
                int rows = Hash(seed, 8, 429) < 0.5f ? 1 : 2;
                for (int r = 0; r < rows; r++, seed++)
                {
                    float y = y0 + r * 0.24f, h = 0.16f + 0.08f * Hash(seed, 9, 430);
                    float a = a0 + 0.15f * Hash(seed, 10, 431);
                    int blocks = 2 + (int)(3f * Hash(seed, 11, 432));
                    for (int b = 0; b < blocks; b++, seed++)
                    {
                        float w = 0.22f + 0.2f * Hash(seed, 12, 433), outward = 0.04f + 0.07f * Hash(seed, 13, 434);
                        if (a + w > to - 0.1f) break;
                        // (Not over a block of another patch: two patches overlapping, their blocks crossed, 3 November 2026.)
                        bool over = laid.Any(o => a < o.A1 + 0.02f && a + w > o.A0 - 0.02f && y < o.Y1 + 0.02f && y + h > o.Y0 - 0.02f);
                        if (!over) laid.Add((a, a + w, y, y + h));
                        if (!over && !open(a + w / 2f, y + h / 2f))
                        {
                            var middle = at(a + w / 2f, y + h / 2f) + inward * (outward / 2f - 0.03f);
                            var half = Abs(along * (w / 2f - 0.015f)) + new Vector3(0f, h / 2f - 0.015f, 0f) + Abs(inward * (outward / 2f + 0.03f));
                            into.Add(Lean(middle, half, 0.06f * (Hash(seed, 14, 435) - 0.5f), Rock(seed, 436 + wall, 0.8f), 0.05f * (Hash(seed, 15, 437) - 0.5f)));
                        }
                        a += w;
                    }
                }
            }
        }
        static Vector3 Abs(Vector3 v) => Vector3.Abs(v);
        bool Slit(float a, float y) => MathF.Abs(a - SideWindowZ) < WindowHalf + 0.15f && y > SideSill - 0.2f;
        // (Nor behind the shelf, nor round the back window.)
        static bool BackShelf(float a, float y) => MathF.Abs(a) < WindowHalf + 0.15f && y > SideSill - 0.2f || MathF.Abs(a - ShelfX) < ShelfHalf + 0.15f && y > ShelfTop - 0.5f && y < ShelfTop + 0.2f;
        // (Each 0.65 m short of the corners, where the corner stones stand, up to 0.6 along either wall: running into them, their faces crossed,
        // 3 November 2026.)
        const float shy = 0.65f;
        Course((a, y) => new(a, y, near), Vector3.UnitZ, Vector3.UnitX, -inX + shy, inX - shy, 0, (a, y) => MathF.Abs(a) < DoorHalf + 0.15f && y < DoorSpring + DoorBow + 0.2f);
        Course((a, y) => new(a, y, far), -Vector3.UnitZ, Vector3.UnitX, -inX + shy, inX - shy, 1, BackShelf);
        Course((a, y) => new(-inX, y, a), Vector3.UnitX, Vector3.UnitZ, near + shy, far - shy, 2, (_, _) => false);
        Course((a, y) => new(inX, y, a), -Vector3.UnitX, Vector3.UnitZ, near + shy, far - shy, 3, Slit);
        // (Fallen stones and a board on the floor were tried the same day: "elimina i detriti di legno
        // all'interno, le uniche irregolarità devono essere pezzi di muretto a blocchi".)
    }

    // The door shut, in the tower's frame: boards up to the arch, iron straps and studs in front,
    // battens behind. What stops one in the doorway. (Any doorway of the tower: `half` wide each side,
    // its arch springing at `spring` with arcs of `bow`, standing on `floor`, the boards from `front` to `back`.)
    private static Piece Door(List<Piece> into) => Door(into, DoorHalf, DoorSpring, DoorBow, 0f, 0.72f, 0.86f, 0.1f);
    internal static Piece Door(List<Piece> into, float half, float spring, float bow, float floor, float Front, float Back, float foot)
    {
        var arch = new Piece(PieceKind.ArchWall, new(0f, spring, 0f), default, half, bow, 2, RubbleFace, RubbleFace);
        int Boards = (int)MathF.Round(half * 10f);
        // (Boards of differing widths and thicknesses, as cut.)
        float share = 0f;
        for (int i = 0; i < Boards; i++) share += 0.7f + 0.6f * Hash(i, 1, 382);
        float x0 = -half;
        for (int i = 0; i < Boards; i++)
        {
            float x1 = i == Boards - 1 ? half : x0 + 2f * half * (0.7f + 0.6f * Hash(i, 1, 382)) / share;
            float top = spring + MathF.Max(arch.ArchTop(x0), arch.ArchTop(x1)) - 0.01f; // (up to the higher of its corners: the lower left a gap under the arch; the rest goes into the stone)
            into.Add(Box(new(x0 + 0.004f, floor + foot, Front + 0.02f * Hash(i, 2, 383)), new(x1 - 0.004f, top, Back), Grain with { Tint = 0.85f + 0.25f * Hash(i, 0, 381) }, solid: false));
            x0 = x1;
        }
        foreach (float y in (ReadOnlySpan<float>)[floor + 0.5f, MathF.Min(floor + 1.75f, spring - 0.15f)])
        {
            into.Add(Box(new(-half + 0.02f, y, Front - 0.025f), new(half - 0.25f, y + 0.09f, Front), Iron, solid: false));
            into.Add(Box(new(half - 0.27f, y - 0.03f, Front - 0.025f), new(half - 0.2f, y + 0.12f, Front), Iron, solid: false));
            into.Add(Box(new(-half + 0.05f, y - 0.06f, Back), new(half - 0.05f, y + 0.16f, Back + 0.04f), Timber, solid: false));
            for (int k = 0; -half + 0.12f + k * 0.2f < half - 0.27f; k++)
            {
                float x = -half + 0.12f + k * 0.2f;
                into.Add(Box(new(x - 0.02f, y + 0.025f, Front - 0.04f), new(x + 0.02f, y + 0.065f, Front - 0.025f), Iron with { Tint = 1.3f }, solid: false));
            }
        }
        into.Add(Box(new(half - 0.24f, floor + 1.05f, Front - 0.05f), new(half - 0.16f, floor + 1.2f, Front), Iron, solid: false)); // (the ring)
        return Box(new(-half, floor, Front - 0.03f), new(half, spring + bow, Back + 0.04f), Iron);
    }
}
