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
    float Ruin = 0f, bool Furnished = true, float Half = 3.4f, float StoneShade = 1f, float WoodShade = 1f, bool Roof = false)
{
    /// <summary>"La Torre" as the user approved it (the local git tag la-torre, and since).</summary>
    public static readonly TowerPlan Bastion = new("Bastione");

    // The saved models (29 October 2026, step 2: "modelli salvati più variazioni", in the Bastion's style). A lookout,
    // taller above, its hoarding whole, nothing about it but the low wall; a ruin, lower, its top bare and fallen, its
    // rooms empty; a garrison post, a little lower, with balcony and lean-to, its walls about it gone.
    // (30 October 2026: "tutte e 3 identiche", and the ruin's rooms empty: each model its own width now, furnished always.)
    public static readonly TowerPlan Lookout = new("Vedetta", FloorTop: 5.6f, Upper: 8.2f, Balcony: false, LeanTo: false, RuinedWall: false, Pillar: false, Ruin: 0.1f, Half: 3.0f, StoneShade: 0.9f, Roof: true);
    public static readonly TowerPlan Ruined = new("Rudere", FloorTop: 5.0f, Upper: 5.6f, Hoarding: false, Balcony: false, LeanTo: false, Ruin: 0.85f, Half: 3.6f, StoneShade: 0.82f, WoodShade: 0.8f);
    public static readonly TowerPlan Garrison = new("Presidio", FloorTop: 5.2f, Upper: 6.0f, RuinedWall: false, LowWall: false, Pillar: false, Ruin: 0.3f, Half: 3.8f, StoneShade: 1.08f, WoodShade: 1.1f);
    public static readonly TowerPlan[] Models = [Bastion, Lookout, Ruined, Garrison];

    /// <summary>
    /// A tower of the family from <paramref name="seed"/> (never 0): one of the <see cref="Models"/>, varied within safe
    /// bounds (the floors' heights by up to a few tens of centimetres, drawn either way round, now and then a part of it
    /// standing or gone, the parapet a little more or less fallen) and with its own stones and boards.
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
        return model with
        {
            Seed = seed == 0 ? 1 : seed,
            FloorTop = Math.Clamp(model.FloorTop + 0.6f * (R(2) - 0.5f), 4.8f, 5.8f),
            Upper = Math.Clamp(model.Upper + 0.8f * (R(3) - 0.5f), 5.4f, 8.6f),
            Flipped = R(4) < 0.5f,
            Balcony = Now(model.Balcony, 5) && model.Hoarding, // (the balcony stands out from the hoarding's floor)
            LeanTo = Now(model.LeanTo, 6),
            RuinedWall = Now(model.RuinedWall, 7),
            LowWall = Now(model.LowWall, 8),
            Pillar = Now(model.Pillar, 9),
            Ruin = Math.Clamp(model.Ruin + 0.3f * (R(10) - 0.5f), 0f, 0.95f),
            Furnished = true, // (always: "devono... contenere sempre almeno gli arredamenti base")
            Roof = model.Ruin < 0.5f && (model.Roof ? R(14) < 0.8f : R(14) < RoofChance), // (never on a ruin: its top is fallen)
            Half = Math.Clamp(model.Half + 0.4f * (R(11) - 0.5f), 2.9f, 3.9f),
            StoneShade = Math.Clamp(model.StoneShade * (0.85f + 0.3f * R(12)), 0.72f, 1.18f),
            WoodShade = Math.Clamp(model.WoodShade * (0.8f + 0.4f * R(13)), 0.65f, 1.25f),
        };
    }
    private const float SwapChance = 0.2f; // (how often a part of a model stands where it did not, or is gone)
    private const float RoofChance = 0.3f; // (how often a tower whose model has none has a roof)
}

public sealed class Tower : Building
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
    private const float UpWall = 0.7f, UpFront = 0.9f, UpShelfX = 1.4f; // the walls above: their thickness (behind and at the sides), the front's inner face; the shelf up there
    public const float DoorHalf = 0.7f, DoorSpring = 1.6f, DoorBow = 1.1f; // the doorway's half width, where its arch springs, its arcs' radius
    private const float Clear = 10f; // trees keep this far from the middle, and the ground within it is gentle enough to level
    public override string Name => "Torre";

    private Tower(Vector3 origin, int quarter, float level, Vector2 middle, TowerPlan plan) : base(origin, quarter, level, middle, 9f, 18f, Clear, plan.Flipped)
    {
        (Plan, FloorTop, Half) = (plan, plan.FloorTop, plan.Half);
        Top = plan.FloorTop + plan.Upper;
        using var variant = Varied(plan.Seed);
        var pieces = new List<Piece>();
        Build(pieces);
        if (plan.StoneShade != 1f || plan.WoodShade != 1f) for (int i = 0; i < pieces.Count; i++) pieces[i] = Shaded(pieces[i]);
        var door = new List<Piece>();
        var block = Door(door);
        Assemble(pieces, door, block, new Vector3(-DoorHalf + 0.08f, 0f, 0.79f), new Vector3(0f, 1.3f, 0.79f),
            new Vector3(-Half + Wall - 0.3f, -0.3f, Wall - 0.12f), new Vector3(Half - Wall + 0.3f, Top, Depth - Wall + 0.3f)); // (both floors, since 28 October 2026; above the ground floor's ceiling once: between its boards what is over them showed lit)
        PlaceLamp(new Vector3(ShelfX, ShelfTop, Depth - Wall - ShelfDeep / 2f));
        PlaceLamp(new Vector3(UpShelfX, FloorTop + ShelfTop, Depth - 0.1f - UpWall - ShelfDeep / 2f)); // (0.1: the body above is a hand narrower)
        // The door of the floor above (28 October 2026, "dai una porta anche al piano di sopra"), in the doorway from the
        // outer stair: made as a front door in a wall from Up to Up + UpWall, moved across and turned a quarter to the left
        // (to the back until 29 October 2026), opening into the room.
        var upper = new List<Piece>();
        var upperBlock = Door(upper, UpDoorHalf, FloorTop + UpDoorSpring, UpDoorBow, FloorTop, 0.62f, 0.74f, 0.01f);
        var across = new Vector3(UpDoorAcross, 0f, 0f);
        AddDoor(upper.Select(p => Face(Shifted(p, across), 1)).ToList(), Face(Shifted(upperBlock, across), 1),
            FacePoint(new Vector3(-UpDoorHalf + 0.08f, FloorTop, 0.68f) + across, 1), FacePoint(new Vector3(0f, FloorTop + 1.3f, 0.68f) + across, 1),
            new Vector3(0f, FloorTop + 1f, Depth / 2f));
        if (plan.Furnished) WardrobeDoors();
    }

    // The wardrobe upstairs (Furnish), a store (28 October 2026: "l'armadio sopra deve potersi aprire e fornire nuovo spazio
    // per inserire oggetti"): two doors of two boards each, hinged at its sides, swinging out into the room, an iron handle
    // by the middle of each; the action key looking at it opens them and the store behind (Building.Store).
    private const float WardrobeFrom = 1.3f, WardrobeTo = 2.7f, WardrobeDeep = 0.62f; // (on the left wall toward the front: the door up there is toward the back)
    private float UpIn => Half - 0.1f - UpWall; // (the room above's inner faces across: ±2.6 for the first)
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
        bool leanTo = Plan.LeanTo && p.X > -3.0f && p.X < 1.2f && p.Z > Depth && p.Z < Depth + 3.0f; // (behind)
        bool walls = Plan.RuinedWall && p.X > Half && p.X < Half + 5.2f && p.Z > 0.1f && p.Z < 1.6f || Plan.LowWall && p.X > -Half - 3.8f && p.X < -Half && p.Z > Depth - 1.3f && p.Z < Depth + 0.2f;
        bool stair = p.X < -Half && p.X > -Half - StairWide - 0.3f && p.Z > StairFootZ - 0.3f && p.Z < LandingTo + 0.3f;
        return body || leanTo || walls || stair;
    }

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
        Stair(into, rubble, Low);
        if (Plan.Furnished) Props(into, Furnish);

        // The body above, a hand narrower, round a room since 28 October 2026 (it was solid; the outer stair comes up to its back door):
        // walls UpWall thick, in front round a barred pointed window (dark behind until then), a ceiling of boards on
        // beams under the stone roof, a shelf with a lamp on the back wall.
        const float Up = 0.1f, WinHalf = WindowHalf, WinBow = WindowBow;
        float Sill = FloorTop + 1.8f, Spring = FloorTop + 2.55f; // (7.2 and 7.95 for the first)
        float upIn = H - Up - UpWall, upBack = D - Up - UpWall; // the room's inner faces: x = ±upIn, z = UpFront and upBack
        into.Add(Box(new(-H + Up, FloorTop, upBack), new(H - Up, Top, D - Up), rubble, MossTop));
        {
            // The left wall round the doorway from the outer stair (on the back wall until 29 October 2026): made as a
            // front wall, from Up out to Up + UpWall, the doorway UpDoorAcross along it, voussoirs over it (its jamb
            // stones would run into the corner stones, so near the front), and turned a quarter to the left.
            var wall = new List<Piece>();
            float x = UpDoorAcross, from = D / 2f - upBack, to = D / 2f - UpFront;
            wall.Add(Box(new(from, FloorTop, Up), new(x - UpDoorHalf, Top, Up + UpWall), rubble, MossTop));
            wall.Add(Box(new(x + UpDoorHalf, FloorTop, Up), new(to, Top, Up + UpWall), rubble, MossTop));
            wall.Add(new Piece(PieceKind.ArchWall, new(x, FloorTop + UpDoorSpring, Up + UpWall / 2f), new(2f * UpDoorHalf, Top - FloorTop - UpDoorSpring, UpWall),
                UpDoorHalf, UpDoorBow, 2, rubble, MossTop));
            var frame = new List<Piece>();
            var arch = new Piece(PieceKind.ArchWall, new(0f, FloorTop + UpDoorSpring, Up), default, UpDoorHalf, UpDoorBow, 2, rubble, rubble);
            Voussoirs(frame, arch, Up, 0.33f, 7, 60);
            wall.AddRange(frame.Select(p => Shifted(p, new Vector3(x, 0f, 0f))));
            into.AddRange(wall.Select(p => Face(p, 1)));
        }
        into.Add(Box(new(upIn, FloorTop, UpFront), new(H - Up, Top, upBack), rubble, MossTop));
        into.Add(Box(new(-H + Up, FloorTop, Up), new(H - Up, Sill, UpFront), rubble, MossTop));
        into.Add(Box(new(-H + Up, Sill, Up), new(-WinHalf, Top, UpFront), rubble, MossTop));
        into.Add(Box(new(WinHalf, Sill, Up), new(H - Up, Top, UpFront), rubble, MossTop));
        var window = new Piece(PieceKind.ArchWall, new(0f, Spring, (Up + UpFront) / 2f), new(2f * WinHalf, Top - Spring, UpFront - Up), WinHalf, WinBow, 2, rubble, MossTop);
        into.Add(window);
        into.Add(Box(new(-upIn, Top - 0.3f, UpFront), new(upIn, Top, upBack), rubble, MossTop));
        into.Add(Box(new(-upIn, Top - 0.42f, UpFront), new(upIn, Top - 0.3f, upBack), Timber, Planks));
        float spread = Depth / 6.8f; // (the first's depth: wider or narrower towers spread their beams and balcony with it)
        foreach (var (z, i) in (ReadOnlySpan<(float, int)>)[(1.9f * spread, 0), (3.5f * spread, 1), (5.1f * spread, 2)])
        {
            float w = 0.22f + 0.12f * Hash(i, 5, 485), h = 0.26f + 0.12f * Hash(i, 6, 486);
            into.Add(Lean(new(0f, Top - 0.42f - h / 2f, z), new(upIn + 0.2f, h / 2f, w / 2f), 0.025f * (Hash(i, 7, 487) - 0.5f), Timber with { Tint = 0.65f + 0.25f * Hash(i, 10, 490) }, 0.05f * (Hash(i, 8, 488) - 0.5f)));
        }
        Props(into, list => Shelf(list, UpShelfX, FloorTop + ShelfTop, upBack));
        // (The bars up to the arch; behind them the room now.)
        foreach (float x in (ReadOnlySpan<float>)[-0.25f, 0f, 0.25f])
            into.Add(Box(new(x - 0.025f, Sill, 0.3f), new(x + 0.025f, Spring + window.ArchTop(x) + 0.03f, 0.35f), Iron, solid: false));
        foreach (float y in (ReadOnlySpan<float>)[-0.45f, 0f, 0.4f])
        {
            float across = y <= 0f ? WinHalf : MathF.Sqrt(WinBow * WinBow - y * y) - (WinBow - WinHalf);
            into.Add(Box(new(-across, Spring + y - 0.025f, 0.3f), new(across, Spring + y + 0.025f, 0.35f), Iron, solid: false));
        }
        into.Add(Box(new(-0.68f, Sill - 0.12f, -0.03f), new(0.68f, Sill + 0.02f, 0.4f), Rock(2, 7), MossTop, solid: false));
        Voussoirs(into, window, Up, 0.33f, 7, 20);
        Jambs(into, WinHalf, Sill + 0.02f, Spring, Up - 0.03f, 0.27f, 21);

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
            Quoins(corners, H, 0f, 0.3f, FloorTop - 0.3f, side * 10);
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
        for (int side = 0; side < 4; side++)
        {
            // (Two or three timbers end to end, each its own section and a little out of true.)
            var band = new List<Piece>();
            for (float x = -H - 0.16f; x < H + 0.1f;)
            {
                int j = side * 8 + (int)((x + H) * 3f);
                float length = MathF.Min(2.2f + 1.6f * Hash(j, 1, 451), H + 0.16f - x), tall = 0.3f + 0.08f * Hash(j, 2, 452), deep = 0.13f + 0.04f * Hash(j, 3, 453);
                if (H + 0.16f - x - length < 0.8f) length = H + 0.16f - x;
                band.Add(Lean(new(x + length / 2f, FloorTop + 0.02f - tall / 2f - 0.02f * Hash(j, 4, 454), 0.01f - deep / 2f), new(length / 2f - 0.01f, tall / 2f, deep / 2f + 0.01f),
                    0.02f * (Hash(j, 5, 455) - 0.5f), Timber with { Tint = 0.8f + 0.3f * Hash(j, 6, 456) }, 0.01f * (Hash(j, 7, 457) - 0.5f)));
                x += length;
            }
            for (int k = -2; k <= 2; k++)
            {
                if (side == 0 && k == 0) continue;
                float x = k * 1.3f;
                band.Add(Box(new(x - 0.05f, FloorTop - 0.45f, -0.2f), new(x + 0.05f, FloorTop + 0.06f, -0.15f), Iron, solid: false));
            }
            into.AddRange(band.Select(p => Face(p, side)));
        }

        // The hoarding round the top: a floor out on posts and struts.
        for (int side = 0; side < 4 && Plan.Hoarding; side++)
        {
            var hoard = new List<Piece>
            {
                Box(new(-H - 0.6f, Top - 0.15f, -0.6f), new(H + 0.6f, Top + 0.15f, Up), Timber, Planks),
            };
            for (int k = -2; k <= 2; k++)
            {
                if (k == 0) continue;
                float x = k * 1.35f;
                hoard.Add(Box(new(x - 0.1f, Top - 1.7f, -0.28f), new(x + 0.1f, Top - 0.15f, Up), Grain, solid: false));
                hoard.Add(Tilt(new(x, Top - 0.78f, -0.42f), new(0.06f, 0.55f, 0.06f), 0f, -0.6f, Grain));
                hoard.Add(Box(new(x - 0.11f, Top - 1.2f, -0.3f), new(x + 0.11f, Top - 1.1f, -0.26f), Iron, solid: false));
            }
            into.AddRange(hoard.Select(p => Face(p, side)));
        }

        // The broken parapet: courses of differing heights, crenels, slabs over some, fallen stones.
        for (int side = 0; side < 4; side++)
        {
            var wall = new List<Piece>();
            const float W = 0.56f;
            int n = (int)MathF.Round((2f * (H - Up)) / W);
            for (int k = 0; k < n; k++)
            {
                float x0 = -H + Up + k * W, x1 = x0 + W;
                float rise = 1.0f + 1.0f * Hash(side, k, 331);
                if (k % 3 == 1 && Hash(side, k, 332) < 0.7f && !Plan.Roof) rise = 0.45f; // a crenel
                if (Plan.Roof) rise = RoofWall + 0.06f * Hash(side, k, 339); // (under a roof: a low wall all round, whole, the eaves on it)
                if (side == 3 && k < n / 2 && Plan.Balcony) rise *= 0.35f; // fallen where the balcony is (the right side: three quarter turns from the front)
                if (side == 0 && k is 4 or 5 && Plan.Pillar && !Plan.Roof) rise = 4.6f + 0.6f * Hash(side, k, 333); // the pillar
                if (side == 2 && !Plan.Roof) rise *= 0.7f;
                // (A ruin: the parapet down toward its foot here and there, more the more ruined.)
                if (Plan.Ruin > 0f && rise != 0.45f && rise < 4f && !Plan.Roof) rise *= 1f - Plan.Ruin * (0.4f + 0.55f * Hash(side, k, 338));
                wall.Add(Box(new(x0, Top + 0.15f, Up), new(x1, Top + 0.15f + rise, Up + 0.7f), rubble, MossTop));
                if (rise == 0.45f && k > 0 && Hash(side, k, 334) < 0.6f)
                    wall.Add(Box(new(x0 - 0.1f, Top + 1.0f, Up - 0.05f), new(x1 + 0.1f, Top + 1.18f, Up + 0.75f), Rock(side, k), MossTop, solid: false));
                if (Hash(side, k, 335) < 0.35f && !Plan.Roof)
                    Chunk(wall, new(x0 + W / 2f, Top + 0.15f + rise + 0.12f, Up + 0.35f), new(0.22f, 0.13f, 0.18f), Hash(side, k, 336) * 3f, 0.25f * (Hash(side, k, 337) - 0.5f), Rock(side, k + 50));
            }
            into.AddRange(wall.Select(p => Face(p, side)));
        }
        // Split timbers out of the top: an upright by the pillar, one leaning at the back.
        if (Plan.Pillar && !Plan.Roof)
        {
            into.Add(Box(new(-0.95f, Top + 0.15f, -0.05f), new(-0.72f, Top + 4.9f, 0.16f), Grain, solid: false));
            into.Add(Box(new(-0.7f, Top + 0.15f, 0.0f), new(-0.55f, Top + 3.6f, 0.14f), Grain with { Tint = 0.85f }, solid: false));
        }
        if (Plan.Roof) Roof(into);
        else
        {
            into.Add(Tilt(new(2.4f, Top + 2.0f, D - 0.9f), new(0.09f, 1.6f, 0.09f), 0.4f, 0.35f, Grain));
            into.Add(Tilt(new(H - 0.4f, Top + 1.6f, 1.6f), new(0.08f, 1.3f, 0.08f), 0.9f, -0.3f, Grain));
        }

        if (Plan.Balcony) Balcony(into);
        if (Plan.RuinedWall) RuinedWall(into);
        if (Plan.LowWall) LowWall(into);
        if (Plan.LeanTo) LeanTo(into);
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
    // left face as it was and turned a quarter to the back. A cobbled floor, two posts, rails and slats, a sloping roof of boards.
    private void LeanTo(List<Piece> into)
    {
        float H = Half;
        var rubble = RubbleFace;
        var leanTo = new List<Piece>();
        float Lx = -H - 2.6f;
        leanTo.Add(Box(new(-H - 2.8f, -0.3f, 0.5f), new(-H, 0.06f, 4.5f), rubble, Cobbles));
        foreach (float z in (ReadOnlySpan<float>)[0.75f, 4.25f])
            leanTo.Add(Box(new(Lx - 0.1f, 0f, z - 0.1f), new(Lx + 0.1f, 2.3f, z + 0.1f), Grain));
        foreach (float y in (ReadOnlySpan<float>)[0.85f, 1.6f])
            leanTo.Add(Box(new(Lx - 0.06f, y, 0.85f), new(Lx + 0.06f, y + 0.12f, 4.15f), Timber));
        for (int k = 0; k < 5; k++)
        {
            // (Slats of their own widths and heights, one broken short.)
            float z = 1.2f + k * 0.65f + 0.1f * (Hash(k, 1, 461) - 0.5f), w = 0.04f + 0.04f * Hash(k, 2, 462), top = k == 3 ? 1.05f : 1.6f + 0.2f * Hash(k, 3, 463);
            leanTo.Add(Box(new(Lx - 0.04f, 0.06f, z - w), new(Lx + 0.04f, top, z + w), Grain with { Tint = 0.75f + 0.25f * Hash(k, 4, 464) }, solid: false));
        }
        // The roof: boards side by side, each its own width, thickness and length, not quite at one slope.
        // (Solid: the user walked through it.)
        float roofDx = 2.9f, roofDy = 1.45f, slope = MathF.Atan2(roofDy, roofDx), roofLength = MathF.Sqrt(roofDx * roofDx + roofDy * roofDy);
        for (float z = 0.3f; z < 4.7f - 0.05f;)
        {
            int k = (int)(z * 10f);
            float w = MathF.Min(0.2f + 0.16f * Hash(k, 1, 465), 4.7f - z), thick = 0.05f + 0.03f * Hash(k, 2, 466), longer = 0.2f * (Hash(k, 3, 467) - 0.5f);
            float tip = slope + 0.04f * (Hash(k, 4, 468) - 0.5f);
            leanTo.Add(Lean(new(-H - roofDx / 2f - longer / 2f, 2.3f + roofDy / 2f + 0.03f * Hash(k, 5, 469), z + w / 2f), new(roofLength / 2f + MathF.Abs(longer) / 2f, thick, w / 2f - 0.01f),
                tip, Grain with { Tint = 0.55f + 0.3f * Hash(k, 6, 470) }, 0.02f * (Hash(k, 7, 471) - 0.5f), solid: true));
            z += w;
        }
        into.AddRange(leanTo.Select(p => Face(p, 1)));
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
    private static void Shelf(List<Piece> into, float ShelfX, float ShelfTop, float far)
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
    public const float StairWide = 2.3f, StairTread = 0.27f, UpDoorHalf = 0.5f;
    public float UpDoorZ => Depth - 1.7f; // (5.1 for the first)
    private int StairSteps => (int)MathF.Round(FloorTop / (5.4f / 22f)) - 1; // (21 for the first, the rise kept: steps added or taken off with the floor's height)
    private const float UpDoorSpring = 1.4f, UpDoorBow = 0.7f;
    private float UpDoorAcross => Depth / 2f - UpDoorZ; // (along the left face made as a front)
    /// <summary>The landing along the left face, the stair's foot (z), and the middle of the stair across (x).</summary>
    public float LandingFrom => UpDoorZ - 0.75f;
    public float LandingTo => UpDoorZ + 0.75f;
    public float StairMidX => -Half - StairWide / 2f;
    public float StairFootZ => LandingFrom - StairSteps * StairTread;
    private float StairRise => FloorTop / (StairSteps + 1);
    private void Stair(List<Piece> into, Surface rubble, float low)
    {
        float x0 = -Half - StairWide, x1 = -Half;
        into.Add(Box(new(x0, low, LandingFrom), new(x1, FloorTop, LandingTo), rubble, Rock(0, 481, 0.85f)));
        for (int k = 0; k < StairSteps; k++)
        {
            // (Step k counted down from the landing: the highest first.)
            float z1 = LandingFrom - k * StairTread;
            into.Add(Box(new(x0, low, z1 - StairTread), new(x1, FloorTop - (k + 1) * StairRise, z1), rubble, Rock(k, 480, 0.85f)));
        }
        Props(into, Handrail);
    }

    // The handrail: posts and rails of rough wood along the stair's open side, from its foot up to the landing and along it,
    // then across the landing's back to the wall. Every piece its own section and shade, a little out of true, the posts
    // not quite upright, a lower rail missing here and there (the user's rule for the tower's wood, 26 October 2026: "il
    // legno è troppo perfettamente levigato, senza parti più grosse o più strette"). RailHigh over the line of the steps'
    // noses; solid, it keeps one on the stair.
    private const float RailHigh = 0.95f, RailSpan = 1.3f;
    private void Handrail(List<Piece> into)
    {
        float edge = -Half - StairWide + 0.08f;
        // The steps' tops, and the line of their noses (the landing level), at z along the left face.
        float StepTop(float z) => z >= LandingFrom ? FloorTop : FloorTop - (MathF.Floor((LandingFrom - z) / StairTread) + 1f) * StairRise;
        float Line(float z) => z >= LandingFrom ? FloorTop : FloorTop - (LandingFrom - z) / StairTread * StairRise;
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
        // From the foot up the flight, along the landing, then across its back to the wall.
        var posts = new List<Vector3>();
        float foot = StairFootZ + 0.12f;
        int spans = Math.Max(1, (int)MathF.Round((LandingFrom - foot) / RailSpan));
        for (int i = 0; i <= spans; i++) posts.Add(new(edge, 0f, foot + (LandingFrom - foot) * i / spans));
        posts.Add(new(edge, 0f, LandingTo - 0.08f));
        posts.Add(new(-Half - 0.1f, 0f, LandingTo - 0.08f));
        Vector3 Top(Vector3 p) => p with { Y = Line(p.Z) + RailHigh };
        foreach (var p in posts) Post(p with { Y = StepTop(p.Z) }, Top(p).Y + 0.06f + 0.06f * Hash(seed, 9, 506));
        for (int i = 0; i + 1 < posts.Count; i++)
        {
            Vector3 a = Top(posts[i]), b = Top(posts[i + 1]);
            Rail(a - new Vector3(0f, 0.05f, 0f), b - new Vector3(0f, 0.05f, 0f), 0.045f, solid: true);
            if (Hash(i, 7, 519) > 0.2f) Rail(a - new Vector3(0f, 0.5f, 0f), b - new Vector3(0f, 0.5f, 0f), 0.03f, solid: false);
        }
    }

    // The rooms furnished (28 October 2026: "aggiungi un letto, dei mobili, un tappeto e dei quadri per arredare la stanza
    // sopra. Anche sotto inserisci un tavolo in legno e almeno 2 sedie"). Rough wood like the rest: boards and legs each
    // their own size and shade, a little out of true. Below, by the left window: a table of three boards, a chair at each
    // end, a stool. Above: a bed along the right wall (frame, linen mattress and pillow, a woollen blanket), a night table,
    // a chest at its foot, a wardrobe against the left wall, a rug in the middle, three pictures in frames.
    private void Furnish(List<Piece> into)
    {
        if (Plan.Seed != 0) { FurnishVaried(into); return; }
        // Below: the floor's boards are at 0.1.
        // (On the left, by its window: the lamp's shelf is on the right of the back wall. On the right at first, the user:
        // "hai messo il tavolo nello stesso lato della lanterna. Le due cose non riempiono bene l'ambiente".)
        Table(into, -1.65f, 3.3f, 0.42f, 0.66f, 0.1f, 600);
        Chair(into, -1.65f, 2.3f, 1f, 0.1f, 610);
        Chair(into, -1.65f, 4.3f, -1f, 0.1f, 620);
        Stool(into, -0.85f, 3.15f, 0.1f, 630);

        // Above, in the frame of the upper room (x = ±2.6, z from 0.9 to 6.0).
        float f = FloorTop;
        // The bed: its head against the front wall, its side against the right wall.
        const float bx0 = 1.5f, bx1 = 2.55f, bz0 = 0.95f, bz1 = 3.05f;
        Leg(into, new(bx0 + 0.05f, f, bz0 + 0.05f), 1.05f, 640); Leg(into, new(bx1 - 0.05f, f, bz0 + 0.05f), 1.08f, 641);
        Leg(into, new(bx0 + 0.05f, f, bz1 - 0.05f), 0.7f, 642); Leg(into, new(bx1 - 0.05f, f, bz1 - 0.05f), 0.68f, 643);
        into.Add(Box(new(bx0, f + 0.22f, bz0 + 0.02f), new(bx0 + 0.06f, f + 0.42f, bz1 - 0.02f), Timber with { Tint = 0.75f }));
        into.Add(Box(new(bx1 - 0.06f, f + 0.22f, bz0 + 0.02f), new(bx1, f + 0.42f, bz1 - 0.02f), Timber with { Tint = 0.8f }));
        for (int k = 0; k < 4; k++) // (the headboard's boards)
            into.Add(Box(new(bx0 + 0.1f, f + 0.45f + k * 0.15f, bz0 + 0.01f), new(bx1 - 0.1f, f + 0.58f + k * 0.15f + 0.02f * Hash(k, 1, 645), bz0 + 0.07f + 0.02f * Hash(k, 2, 646)),
                Grain with { Tint = 0.65f + 0.3f * Hash(k, 3, 647) }, solid: false));
        into.Add(Box(new(bx0 + 0.1f, f + 0.45f, bz1 - 0.07f), new(bx1 - 0.1f, f + 0.62f, bz1 - 0.02f), Grain with { Tint = 0.72f }, solid: false));
        into.Add(Box(new(bx0 + 0.07f, f + 0.42f, bz0 + 0.08f), new(bx1 - 0.07f, f + 0.6f, bz1 - 0.08f), Linen));
        into.Add(Lean(new((bx0 + bx1) / 2f, f + 0.66f, bz0 + 0.33f), new(0.32f, 0.07f, 0.17f), 0.04f, Linen, 0.06f)); // (the pillow)
        into.Add(Box(new(bx0 + 0.03f, f + 0.6f, bz0 + 0.75f), new(bx1 - 0.03f, f + 0.64f, bz1 - 0.04f), Wool, solid: false)); // (the blanket, over the side)
        into.Add(Box(new(bx0 + 0.02f, f + 0.4f, bz0 + 0.75f), new(bx0 + 0.05f, f + 0.64f, bz1 - 0.04f), Wool, solid: false));
        into.Add(Lean(new((bx0 + bx1) / 2f, f + 0.65f, bz0 + 0.8f), new(0.5f, 0.035f, 0.1f), 0f, Wool with { Tint = 0.85f }, 0f)); // (turned down)
        // The night table, left of the head of the bed.
        Cabinet(into, 0.95f, 1.25f, 1.0f, 1.4f, f, 0.58f, 650);
        // The chest at the foot of the bed, iron bands round it.
        Cabinet(into, 1.6f, 2.5f, 3.3f, 3.8f, f, 0.52f, 660);
        foreach (float x in (ReadOnlySpan<float>)[1.75f, 2.35f])
            into.Add(Box(new(x - 0.03f, f + 0.02f, 3.28f), new(x + 0.03f, f + 0.54f, 3.82f), Iron, solid: false));
        // The wardrobe against the left wall, a cornice on top; its two doors, with iron handles, open (WardrobeDoors).
        Cabinet(into, -2.6f, WardrobeFront, WardrobeFrom, WardrobeTo, f, 1.95f, 670);
        into.Add(Box(new(-2.6f, f + 1.95f, WardrobeFrom - 0.06f), new(-1.92f, f + 2.03f, WardrobeTo + 0.06f), Timber with { Tint = 0.6f }, solid: false));
        // The rug: a border of a darker weave round the field.
        const float rx0 = -1.15f, rx1 = 0.85f, rz0 = 2.3f, rz1 = 4.9f;
        into.Add(Box(new(rx0 + 0.12f, f - 0.03f, rz0 + 0.12f), new(rx1 - 0.12f, f + 0.012f, rz1 - 0.12f), Wool, solid: false));
        foreach (var (a, b) in (ReadOnlySpan<(Vector2, Vector2)>)[(new(rx0, rz0), new(rx1, rz0 + 0.12f)), (new(rx0, rz1 - 0.12f), new(rx1, rz1)),
                     (new(rx0, rz0 + 0.12f), new(rx0 + 0.12f, rz1 - 0.12f)), (new(rx1 - 0.12f, rz0 + 0.12f), new(rx1, rz1 - 0.12f))])
            into.Add(Box(new(a.X, f - 0.03f, a.Y), new(b.X, f + 0.014f, b.Y), Wool with { Tint = 0.55f }, solid: false));
        // The pictures: on the left wall, over the bed on the right wall, beside the window on the front wall.
        Picture(into, new(-1.3f, f + 1.65f, Depth - 0.1f - UpWall), 3, 0.55f, 0.4f, 680); // (on the back wall: the left one has the door and the wardrobe now)
        Picture(into, new(2.6f, f + 1.45f, 2.0f), 2, 0.42f, 0.32f, 681);
        Picture(into, new(-1.6f, f + 1.55f, UpFront), 1, 0.3f, 0.38f, 682);
    }

    // The rooms of a varied tower (30 October 2026: "devono... contenere sempre almeno gli arredamenti base, anche se
    // disposti diversamente"): the same pieces as the first's, every one always there, set out by the seed. Below, the
    // table with its two chairs and the stool along the left wall, under the right window, or across by the back wall
    // (left of the shelf), and a small chest by a free wall. Above, the bed along the right wall with its head to the front
    // or to the back (the night table by the head, the chest at the foot), the wardrobe on the left wall toward the front
    // (the door up there is toward the back), the rug its own size and place, three pictures on walls chosen among the
    // free ones; blanket, rug and wood their own shades. In the room's frame: across ±inX below and ±UpIn above.
    private void FurnishVaried(List<Piece> into)
    {
        float inX = Half - Wall, near = Wall, far = Depth - Wall, f = FloorTop, mid = Depth / 2f;
        float R(int salt) => Hash(1, salt, 900);
        var wool = Wool with { Tint = 0.65f + 0.5f * R(1) };
        // Below.
        switch ((int)(R(2) * 3f) % 3)
        {
            case 0: // (along the left wall, as the first's)
                Table(into, -inX + 0.75f, mid, 0.42f, 0.66f, 0.1f, 600);
                Chair(into, -inX + 0.75f, mid - 1.0f, 1f, 0.1f, 610);
                Chair(into, -inX + 0.75f, mid + 1.0f, -1f, 0.1f, 620);
                Stool(into, -inX + 1.55f, mid - 0.15f, 0.1f, 630);
                Cabinet(into, inX - 0.55f, inX - 0.05f, near + 0.6f, near + 1.4f, 0.1f, 0.5f, 640);
                break;
            case 1: // (along the right wall, under its window)
                Table(into, inX - 0.75f, mid, 0.42f, 0.66f, 0.1f, 600);
                Chair(into, inX - 0.75f, mid - 1.0f, 1f, 0.1f, 610);
                Chair(into, inX - 0.75f, mid + 1.0f, -1f, 0.1f, 620);
                Stool(into, inX - 1.55f, mid + 0.2f, 0.1f, 630);
                Cabinet(into, -inX + 0.05f, -inX + 0.55f, mid - 0.4f, mid + 0.4f, 0.1f, 0.5f, 640);
                break;
            default: // (across, by the back wall left of the shelf, the chairs before it)
                float cx = -inX + 1.05f, cz = far - 0.65f;
                Table(into, cx, cz, 0.66f, 0.42f, 0.1f, 600);
                Chair(into, cx - 0.35f, cz - 0.8f, 1f, 0.1f, 610);
                Chair(into, cx + 0.35f, cz - 0.8f, 1f, 0.1f, 620);
                Stool(into, -inX + 0.45f, mid - 0.6f, 0.1f, 630);
                Cabinet(into, inX - 0.55f, inX - 0.05f, near + 0.6f, near + 1.4f, 0.1f, 0.5f, 640);
                break;
        }
        // Above: the bed along the right wall.
        float upIn = UpIn, upBack = Depth - 0.1f - UpWall;
        bool headFront = R(3) < 0.5f;
        float bx1 = upIn - 0.05f, bx0 = bx1 - 1.05f;
        float bz0 = headFront ? UpFront + 0.05f : upBack - 2.15f, bz1 = bz0 + 2.1f;
        float head = headFront ? bz0 : bz1, foot = headFront ? bz1 : bz0, way = headFront ? 1f : -1f;
        Leg(into, new(bx0 + 0.05f, f, head + way * 0.05f), 1.05f, 640); Leg(into, new(bx1 - 0.05f, f, head + way * 0.05f), 1.08f, 641);
        Leg(into, new(bx0 + 0.05f, f, foot - way * 0.05f), 0.7f, 642); Leg(into, new(bx1 - 0.05f, f, foot - way * 0.05f), 0.68f, 643);
        into.Add(Box(new(bx0, f + 0.22f, bz0 + 0.02f), new(bx0 + 0.06f, f + 0.42f, bz1 - 0.02f), Timber with { Tint = 0.75f }));
        into.Add(Box(new(bx1 - 0.06f, f + 0.22f, bz0 + 0.02f), new(bx1, f + 0.42f, bz1 - 0.02f), Timber with { Tint = 0.8f }));
        for (int k = 0; k < 4; k++) // (the headboard's boards)
        {
            float a = head + way * 0.01f, b = head + way * (0.07f + 0.02f * Hash(k, 2, 646));
            into.Add(Box(new(bx0 + 0.1f, f + 0.45f + k * 0.15f, MathF.Min(a, b)), new(bx1 - 0.1f, f + 0.58f + k * 0.15f + 0.02f * Hash(k, 1, 645), MathF.Max(a, b)),
                Grain with { Tint = 0.65f + 0.3f * Hash(k, 3, 647) }, solid: false));
        }
        into.Add(Box(new(bx0 + 0.1f, f + 0.45f, MathF.Min(foot - way * 0.07f, foot - way * 0.02f)), new(bx1 - 0.1f, f + 0.62f, MathF.Max(foot - way * 0.07f, foot - way * 0.02f)), Grain with { Tint = 0.72f }, solid: false));
        into.Add(Box(new(bx0 + 0.07f, f + 0.42f, bz0 + 0.08f), new(bx1 - 0.07f, f + 0.6f, bz1 - 0.08f), Linen));
        into.Add(Lean(new((bx0 + bx1) / 2f, f + 0.66f, head + way * 0.33f), new(0.32f, 0.07f, 0.17f), 0.04f, Linen, 0.06f)); // (the pillow)
        float cover0 = headFront ? bz0 + 0.75f : bz0 + 0.04f, cover1 = headFront ? bz1 - 0.04f : bz1 - 0.75f;
        into.Add(Box(new(bx0 + 0.03f, f + 0.6f, cover0), new(bx1 - 0.03f, f + 0.64f, cover1), wool, solid: false)); // (the blanket, over the side)
        into.Add(Box(new(bx0 + 0.02f, f + 0.4f, cover0), new(bx0 + 0.05f, f + 0.64f, cover1), wool, solid: false));
        // The night table by the head, the chest at the foot.
        float nightZ = headFront ? bz0 + 0.05f : bz1 - 0.45f;
        Cabinet(into, bx0 - 0.55f, bx0 - 0.25f, nightZ, nightZ + 0.4f, f, 0.58f, 650);
        float chestZ = headFront ? bz1 + 0.25f : bz0 - 0.75f;
        Cabinet(into, bx0 + 0.1f, bx1 - 0.05f, chestZ, chestZ + 0.5f, f, 0.52f, 660);
        foreach (float x in (ReadOnlySpan<float>)[bx0 + 0.25f, bx1 - 0.2f])
            into.Add(Box(new(x - 0.03f, f + 0.02f, chestZ - 0.02f), new(x + 0.03f, f + 0.54f, chestZ + 0.52f), Iron, solid: false));
        // The wardrobe on the left wall toward the front; its two doors open (WardrobeDoors).
        Cabinet(into, -upIn, WardrobeFront, WardrobeFrom, WardrobeTo, f, 1.95f, 670);
        into.Add(Box(new(-upIn, f + 1.95f, WardrobeFrom - 0.06f), new(WardrobeFront + 0.06f, f + 2.03f, WardrobeTo + 0.06f), Timber with { Tint = 0.6f }, solid: false));
        // The rug, its own size, between the wardrobe and the bed.
        float rx0 = WardrobeFront + 0.45f + 0.3f * R(4), rx1 = bx0 - 0.6f - 0.2f * R(5);
        float rz0 = UpFront + 1.0f + 0.6f * R(6), rz1 = upBack - 0.9f - 0.6f * R(7);
        if (rx1 - rx0 > 0.8f && rz1 - rz0 > 1.0f)
        {
            into.Add(Box(new(rx0 + 0.12f, f - 0.03f, rz0 + 0.12f), new(rx1 - 0.12f, f + 0.012f, rz1 - 0.12f), wool, solid: false));
            foreach (var (a, b) in (ReadOnlySpan<(Vector2, Vector2)>)[(new(rx0, rz0), new(rx1, rz0 + 0.12f)), (new(rx0, rz1 - 0.12f), new(rx1, rz1)),
                         (new(rx0, rz0 + 0.12f), new(rx0 + 0.12f, rz1 - 0.12f)), (new(rx1 - 0.12f, rz0 + 0.12f), new(rx1, rz1 - 0.12f))])
                into.Add(Box(new(a.X, f - 0.03f, a.Y), new(b.X, f + 0.014f, b.Y), Wool with { Tint = 0.4f + 0.3f * R(8) }, solid: false));
        }
        // Three pictures, on walls chosen among the free ones (the back wall left of the shelf, over the bed, the front
        // wall beside the window either side, the left wall between the wardrobe and the door).
        var spots = new List<(Vector3 At, int Wall)>
        {
            (new(-1.3f * Half / 3.4f, f + 1.65f, upBack), 3),
            (new(upIn, f + 1.45f, (bz0 + bz1) / 2f), 2),
            (new(-1.6f * Half / 3.4f, f + 1.55f, UpFront), 1),
            (new(1.5f * Half / 3.4f, f + 1.6f, UpFront), 1),
            (new(-upIn, f + 1.5f, (WardrobeTo + UpDoorZ - UpDoorHalf) / 2f), 0),
        };
        for (int k = 0; k < 3; k++)
        {
            var (at, wall) = spots[(int)(R(10 + k) * spots.Count) % spots.Count];
            spots.Remove((at, wall));
            Picture(into, at, wall, 0.3f + 0.25f * R(20 + k), 0.3f + 0.12f * R(30 + k), 680 + k);
        }
    }

    // A wooden leg (or post) standing on `foot`, `high` tall, its own section, a little askew.
    private static void Leg(List<Piece> into, Vector3 foot, float high, int seed)
    {
        float w = 0.03f + 0.012f * Hash(seed, 1, 601);
        into.Add(Lean(foot + new Vector3(0f, high / 2f, 0f), new(w, high / 2f, w + 0.005f * Hash(seed, 2, 602)), 0.02f * (Hash(seed, 3, 603) - 0.5f),
            Grain with { Tint = 0.6f + 0.3f * Hash(seed, 4, 604) }, 0.1f * Hash(seed, 5, 605), solid: true));
    }

    // A table at (cx, cz), half `hx` by half `hz`: three boards of differing widths along z on four legs and a frame.
    private static void Table(List<Piece> into, float cx, float cz, float hx, float hz, float floor, int seed)
    {
        float y = floor + 0.76f;
        foreach (float sx in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (float sz in (ReadOnlySpan<float>)[-1f, 1f])
            Leg(into, new(cx + sx * (hx - 0.08f), floor, cz + sz * (hz - 0.1f)), 0.72f, seed++);
        into.Add(Box(new(cx - hx + 0.06f, y - 0.12f, cz - hz + 0.06f), new(cx + hx - 0.06f, y - 0.04f, cz + hz - 0.06f), Timber with { Tint = 0.6f }, solid: false));
        float x = cx - hx;
        for (int k = 0; k < 3; k++, seed++)
        {
            float w = k == 2 ? cx + hx - x : 2f * hx * (0.28f + 0.1f * Hash(seed, 1, 606));
            into.Add(Box(new(x + 0.004f, y - 0.04f, cz - hz + 0.02f * Hash(seed, 2, 607)), new(x + w - 0.004f, y + 0.008f * Hash(seed, 3, 608), cz + hz - 0.03f * Hash(seed, 4, 609)),
                Grain, Grain with { Tint = 0.7f + 0.28f * Hash(seed, 5, 610) }));
            x += w;
        }
    }

    // A chair at (cx, cz), facing along z by `facing` (+1: toward +z): a seat of two boards on four legs, the back's two
    // posts rising from the back legs with two slats across.
    private static void Chair(List<Piece> into, float cx, float cz, float facing, float floor, int seed)
    {
        const float h = 0.21f, seat = 0.45f;
        float back = cz - facing * (h - 0.03f), front = cz + facing * (h - 0.03f);
        Leg(into, new(cx - h + 0.03f, floor, front), seat, seed); Leg(into, new(cx + h - 0.03f, floor, front), seat, seed + 1);
        Leg(into, new(cx - h + 0.03f, floor, back), 0.98f, seed + 2); Leg(into, new(cx + h - 0.03f, floor, back), 0.96f, seed + 3);
        for (int k = 0; k < 2; k++)
            into.Add(Box(new(cx - h + k * h + 0.003f, floor + seat, cz - h), new(cx + k * h - 0.003f, floor + seat + 0.045f + 0.01f * Hash(seed, k, 611), cz + h),
                Grain, Grain with { Tint = 0.68f + 0.3f * Hash(seed, k + 2, 612) }));
        foreach (float y in (ReadOnlySpan<float>)[0.68f, 0.86f])
            into.Add(Box(new(cx - h + 0.03f, floor + y, back - 0.02f), new(cx + h - 0.03f, floor + y + 0.07f + 0.02f * Hash(seed, (int)(y * 10f), 613), back + 0.02f),
                Grain with { Tint = 0.66f + 0.3f * Hash(seed, (int)(y * 10f), 614) }, solid: false));
    }

    // A three-legged stool.
    private static void Stool(List<Piece> into, float cx, float cz, float floor, int seed)
    {
        for (int k = 0; k < 3; k++)
        {
            float a = k * MathF.Tau / 3f + 0.4f;
            Leg(into, new(cx + 0.12f * MathF.Cos(a), floor, cz + 0.12f * MathF.Sin(a)), 0.42f, seed + k);
        }
        into.Add(new Piece(PieceKind.Drum, new(cx, floor + 0.42f, cz), new(0.05f, 0f, 0f), 0.18f, 0.18f, 1, Grain with { Tint = 0.75f }, Grain with { Tint = 0.82f }));
    }

    // A box of boards (a chest, a night table, a wardrobe) from x0 to x1, z0 to z1, `high` tall, its lid a little wider.
    private static void Cabinet(List<Piece> into, float x0, float x1, float z0, float z1, float floor, float high, int seed)
    {
        into.Add(Box(new(x0, floor, z0), new(x1, floor + high - 0.04f, z1), Grain with { Tint = 0.62f + 0.2f * Hash(seed, 1, 621) }, Timber with { Tint = 0.6f }));
        into.Add(Box(new(x0 - 0.02f, floor + high - 0.04f, z0 - 0.02f), new(x1 + 0.02f, floor + high + 0.005f * Hash(seed, 2, 622), z1 + 0.02f),
            Grain with { Tint = 0.7f }, Grain with { Tint = 0.72f + 0.2f * Hash(seed, 3, 623) }));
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
                        if (!open(a + w / 2f, y + h / 2f))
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
        Course((a, y) => new(a, y, near), Vector3.UnitZ, Vector3.UnitX, -inX, inX, 0, (a, y) => MathF.Abs(a) < DoorHalf + 0.15f && y < DoorSpring + DoorBow + 0.2f);
        Course((a, y) => new(a, y, far), -Vector3.UnitZ, Vector3.UnitX, -inX, inX, 1, BackShelf);
        Course((a, y) => new(-inX, y, a), Vector3.UnitX, Vector3.UnitZ, near, far, 2, (_, _) => false);
        Course((a, y) => new(inX, y, a), -Vector3.UnitX, Vector3.UnitZ, near, far, 3, Slit);
        // (Fallen stones and a board on the floor were tried the same day: "elimina i detriti di legno
        // all'interno, le uniche irregolarità devono essere pezzi di muretto a blocchi".)
    }

    // The door shut, in the tower's frame: boards up to the arch, iron straps and studs in front,
    // battens behind. What stops one in the doorway. (Any doorway of the tower: `half` wide each side,
    // its arch springing at `spring` with arcs of `bow`, standing on `floor`, the boards from `front` to `back`.)
    private static Piece Door(List<Piece> into) => Door(into, DoorHalf, DoorSpring, DoorBow, 0f, 0.72f, 0.86f, 0.1f);
    private static Piece Door(List<Piece> into, float half, float spring, float bow, float floor, float Front, float Back, float foot)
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
