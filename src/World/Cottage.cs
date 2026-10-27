using System.Numerics;

namespace Alone.World;

/// <summary>
/// "La Casetta" (27 October 2026, after the user's picture of a stone cottage: "eventualmente fanne
/// una più semplice"; "La Casa" stays for now). One storey of squared grey stone on a plinth of
/// flags; a round-arched doorway framed by voussoirs and jamb stones, the door of warm boards with an
/// iron band; a steep roof of thick slates under a timber ridge beam held by clamps, a timber fascia
/// at the eaves, a dormer with a small window over the door, a chimney of squared stone at the left;
/// a barrel by the door. One room inside, boarded. Turned so its door looks to the tower.
/// </summary>
public sealed class Cottage : Building
{
    public const float Half = 2.5f, Depth = 4.4f, Wall = 0.55f; // the body's half width, depth, walls' thickness
    public const float WallTop = 2.7f, RidgeY = 5.4f; // the walls' top, the roof's ridge
    public const float DoorHalf = 0.55f, DoorSpring = 1.45f; // the doorway's half width (its round arch's radius), where the arch springs
    private const float Clear = 8f; // trees keep this far from the middle
    public override string Name => "Casetta";

    private static readonly Surface SquaredFace = new(Stone.Squared, 1f, 2.4f), Flags = new(Stone.Squared, 0.92f, 1.6f);
    private static readonly Surface SlateFace = new(Stone.Slate, 0.58f, 2.0f); // (at 1, and at 0.68, in the sun the slates read pale grey: the picture is dark blue-grey)
    private static readonly Surface WarmWood = Grain with { Tint = 1.25f }, WarmTimber = Timber with { Tint = 1.2f };
    private static readonly Surface Dark = Iron with { Tint = 0.15f };

    private Cottage(Vector3 origin, int quarter, float level, Vector2 middle) : base(origin, quarter, level, middle, 7f, 13f, Clear)
    {
        var pieces = new List<Piece>();
        Build(pieces);
        var door = new List<Piece>();
        var block = Door(door);
        float doorZ = Wall * 0.7f;
        Assemble(pieces, door, block, new Vector3(-DoorHalf + 0.06f, 0f, doorZ), new Vector3(0f, 1.1f, doorZ),
            new Vector3(-Half + Wall - 0.3f, -0.3f, Wall - 0.1f), new Vector3(Half - Wall + 0.3f, WallTop + 0.3f, Depth - Wall + 0.3f));
    }

    // (Its footprint with the plinth and the eaves, and the trodden ground before the door.)
    protected override bool Covers(Vector3 p) =>
        p.X > -Half - 0.8f && p.X < Half + 0.8f && p.Z > -1.0f && p.Z < Depth + 0.8f
        || p.X > -1.8f && p.X < 1.8f && p.Z > -3.5f && p.Z < 0f;

    /// <summary>
    /// Where the cottage stands by <paramref name="tower"/>: 14 to 22 m from it, clear of the other
    /// buildings (<paramref name="others"/>, at least 13 m from their middles), on ground about as high
    /// as the tower's and levelled to it, free and dry, not over the start; its door turned to the tower.
    /// </summary>
    public static Cottage? Place(TerrainField terrain, Tower tower, IReadOnlyList<Building> others, Vector2 start, Func<float, float, bool> taken, int seed)
    {
        var at0 = new Vector2(tower.Middle.X, tower.Middle.Z);
        float first = Hash(seed, 2, 701) * MathF.Tau;
        foreach (float distance in (ReadOnlySpan<float>)[16f, 19f, 22f, 14f])
        for (int i = 0; i < 12; i++)
        {
            float a = first + i * MathF.Tau / 12f;
            var at = at0 + new Vector2(MathF.Cos(a), MathF.Sin(a)) * distance;
            if (Vector2.Distance(at, start) < 10f || others.Any(o => Vector2.Distance(at, new Vector2(o.Middle.X, o.Middle.Z)) < 13f)) continue;
            bool Taken(float x, float z) => taken(x, z) || others.Any(o => o.Covers(x, z));
            if (Level(terrain, at, Taken, Clear, 3f) is not { } mean || MathF.Abs(mean - tower.Middle.Y) > 1.5f) continue;
            int quarter = QuarterToward(at, at0);
            return new Cottage(OriginFor(at, tower.Middle.Y, quarter, new Vector3(0f, 0f, Depth / 2f)), quarter, tower.Middle.Y, at);
        }
        return null;
    }

    private static void Build(List<Piece> into)
    {
        const float H = Half, D = Depth, T = Wall, Low = -1.0f, W = WallTop;
        var stone = SquaredFace;

        // ---- The walls ----
        into.Add(Box(new(-H, Low, D - T), new(H, W, D), stone));
        into.Add(Box(new(-H, Low, T), new(-H + T, W, D - T), stone));
        into.Add(Box(new(H - T, Low, T), new(H, W, D - T), stone));
        into.Add(Box(new(-H, Low, 0f), new(-DoorHalf, W, T), stone));
        into.Add(Box(new(DoorHalf, Low, 0f), new(H, W, T), stone));
        var arch = new Piece(PieceKind.ArchWall, new(0f, DoorSpring, T / 2f), new(2f * DoorHalf, W - DoorSpring, T), DoorHalf, 0f, 2, stone, stone);
        into.Add(arch);
        Voussoirs(into, arch, 0f, 0.36f, 7, 30);
        Jambs(into, DoorHalf, 0.12f, DoorSpring, -0.08f, 0.38f, 31);
        into.Add(Box(new(-0.75f, -0.3f, -0.4f), new(0.75f, 0.12f, T), Rock(5, 7, 0.9f)));
        // The gables, of the same stone: a straight-topped stretch each way from the ridge, on both ends.
        float zc = D / 2f, rise = RidgeY - W;
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (int way in (ReadOnlySpan<int>)[1, 3])
            into.Add(new Piece(PieceKind.Ridge, new(s * (H - T / 2f), W, zc), new(zc, rise, T), rise - 0.05f, 0f, way, stone, stone, true, Wander: 0f));
        // The plinth of flags all round, a step lower at the door.
        into.Add(Box(new(-H - 0.55f, -0.3f, -0.85f), new(H + 0.55f, 0.16f, 0.02f), Flags));
        into.Add(Box(new(-H - 0.55f, -0.3f, D - 0.02f), new(H + 0.55f, 0.16f, D + 0.55f), Flags));
        into.Add(Box(new(-H - 0.55f, -0.3f, 0.02f), new(-H + 0.02f, 0.16f, D - 0.02f), Flags));
        into.Add(Box(new(H - 0.02f, -0.3f, 0.02f), new(H + 0.55f, 0.16f, D - 0.02f), Flags));

        // ---- The room ----
        into.Add(Box(new(-H + T, -0.3f, T), new(H - T, 0.08f, D - T), Planks with { Tint = 0.85f }));
        for (float x = -H + T; x < H - T - 0.05f;)
        {
            int k = (int)((x + H) * 10f);
            float w = MathF.Min(0.18f + 0.14f * Hash(k, 1, 711), H - T - x);
            into.Add(Box(new(x + 0.008f, W - 0.2f - 0.02f * Hash(k, 2, 712), T), new(x + w - 0.008f, W, D - T), Grain with { Tint = 0.75f + 0.3f * Hash(k, 3, 713) }));
            x += w;
        }
        into.Add(Lean(new(0f, W - 0.33f, zc), new(H - T + 0.3f, 0.13f, 0.12f), 0.015f, Timber with { Tint = 0.75f }));

        // ---- The roof ----
        // Through the walls' top at the front and the ridge; out over the eaves.
        float slope = MathF.Atan2(rise, zc), length = (zc + 0.42f) / MathF.Cos(slope) + 0.1f;
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float tip = s * slope;
            Vector3 Along(float d, float lift) => new(0f, RidgeY - d * MathF.Sin(slope) + lift * MathF.Cos(slope), zc + s * (d * MathF.Cos(slope) + lift * MathF.Sin(slope)));
            // A deck under the slates, then thick slates in courses, each course in lengths of its own.
            into.Add(Tilt(Along(length / 2f, -0.02f) with { X = 0f }, new(H + 0.38f, 0.04f, length / 2f), 0f, tip, Planks with { Tint = 0.55f }));
            int courses = (int)MathF.Ceiling(length / 0.32f);
            for (int c = 0; c < courses; c++)
            {
                float d = length - (c + 0.5f) * 0.32f;
                for (float x = -H - 0.4f; x < H + 0.4f - 0.05f;)
                {
                    int key = c * 29 + (int)((x + H) * 10f) + (s > 0 ? 5000 : 0);
                    float w = MathF.Min(1.1f + 0.9f * Hash(key, 1, 721), H + 0.4f - x);
                    if (H + 0.4f - x - w < 0.5f) w = H + 0.4f - x;
                    into.Add(Tilt(Along(d, 0.07f + 0.03f * (c % 2)) with { X = x + w / 2f }, new(w / 2f - 0.01f, 0.06f, 0.2f),
                        0.015f * (Hash(key, 2, 722) - 0.5f), tip + 0.03f * (Hash(key, 3, 723) - 0.5f), SlateFace with { Tint = 0.9f + 0.2f * Hash(key, 4, 724) }));
                    x += w;
                }
            }
            // The fascia under the eaves.
            var eave = Along(length - 0.05f, -0.12f);
            into.Add(Box(new(-H - 0.4f, eave.Y - 0.12f, eave.Z - 0.06f), new(H + 0.4f, eave.Y + 0.08f, eave.Z + 0.06f), WarmTimber, solid: false));
        }
        // The ridge beam out past both gables, held by three clamps.
        into.Add(Lean(new(0f, RidgeY + 0.12f, zc), new(H + 0.6f, 0.13f, 0.15f), 0.01f, WarmTimber));
        foreach (float x in (ReadOnlySpan<float>)[-1.5f, 0.2f, 1.7f])
            into.Add(Box(new(x - 0.11f, RidgeY - 0.02f, zc - 0.22f), new(x + 0.11f, RidgeY + 0.33f, zc + 0.22f), Pewter with { Tint = 0.7f }, solid: false));

        // ---- The dormer over the door ----
        float dz = 0.75f, dy = W + dz * MathF.Tan(slope); // (where its face meets the roof)
        into.Add(Box(new(-0.5f, dy - 0.35f, dz - 0.05f), new(0.5f, dy + 0.75f, dz + 1.4f), WarmWood, solid: false));
        into.Add(Box(new(-0.24f, dy - 0.1f, dz - 0.08f), new(0.24f, dy + 0.5f, dz - 0.03f), Dark, solid: false));
        into.Add(Box(new(-0.025f, dy - 0.1f, dz - 0.1f), new(0.025f, dy + 0.5f, dz - 0.06f), WarmTimber, solid: false));
        into.Add(Box(new(-0.24f, dy + 0.18f, dz - 0.1f), new(0.24f, dy + 0.23f, dz - 0.06f), WarmTimber, solid: false));
        into.Add(Box(new(-0.34f, dy - 0.2f, dz - 0.14f), new(0.34f, dy - 0.1f, dz - 0.02f), WarmTimber, solid: false));
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
            into.Add(Lean(new(s * 0.33f, dy + 0.98f, dz + 0.65f), new(0.42f, 0.06f, 0.82f), s * -0.72f, SlateFace));
        into.Add(Lean(new(0f, dy + 1.24f, dz + 0.65f), new(0.08f, 0.08f, 0.84f), 0f, WarmTimber));

        // ---- The chimney at the left, of squared stone, capped ----
        into.Add(Box(new(-H + 0.3f, W - 0.3f, 1.2f), new(-H + 1.0f, RidgeY + 0.95f, 1.9f), stone));
        into.Add(Box(new(-H + 0.24f, RidgeY + 0.9f, 1.14f), new(-H + 1.06f, RidgeY + 1.08f, 1.96f), Rock(6, 6, 0.9f), solid: false));

        // ---- A barrel by the door ----
        var barrel = new Vector3(-1.15f, 0.16f, -0.45f);
        into.Add(new Piece(PieceKind.Drum, barrel, new(0.42f, 0f, 0f), 0.27f, 0.32f, 1, WarmWood, WarmWood with { Tint = 0.9f }, false));
        into.Add(new Piece(PieceKind.Drum, barrel + new Vector3(0f, 0.42f, 0f), new(0.42f, 0f, 0f), 0.32f, 0.27f, 1, WarmWood, WarmWood with { Tint = 0.9f }, false));
        foreach (float y in (ReadOnlySpan<float>)[0.12f, 0.42f, 0.72f])
        {
            float r = 0.27f + 0.05f * (1f - MathF.Abs(y - 0.42f) / 0.42f) + 0.012f;
            into.Add(new Piece(PieceKind.Drum, barrel + new Vector3(0f, y - 0.03f, 0f), new(0.06f, 0f, 0f), r, r, 1, Iron, Iron, false));
        }
    }

    // The door shut, in the cottage's frame: boards of differing widths up to the round arch, an
    // iron band with studs across in front, battens behind, a ring. What stops one in the doorway.
    private static Piece Door(List<Piece> into)
    {
        var arch = new Piece(PieceKind.ArchWall, new(0f, DoorSpring, 0f), default, DoorHalf, 0f, 2, SquaredFace, SquaredFace);
        const int Boards = 5;
        float front = Wall * 0.7f - 0.06f, back = Wall * 0.7f + 0.06f;
        float share = 0f;
        for (int i = 0; i < Boards; i++) share += 0.7f + 0.6f * Hash(i, 1, 782);
        float x0 = -DoorHalf;
        for (int i = 0; i < Boards; i++)
        {
            float x1 = i == Boards - 1 ? DoorHalf : x0 + 2f * DoorHalf * (0.7f + 0.6f * Hash(i, 1, 782)) / share;
            float top = DoorSpring + MathF.Min(arch.ArchTop(x0), arch.ArchTop(x1)) - 0.01f;
            into.Add(Box(new(x0 + 0.004f, 0.12f, front + 0.015f * Hash(i, 2, 783)), new(x1 - 0.004f, top, back), WarmWood with { Tint = 1.1f + 0.3f * Hash(i, 0, 781) }, solid: false));
            x0 = x1;
        }
        into.Add(Box(new(-DoorHalf + 0.02f, 1.0f, front - 0.03f), new(DoorHalf - 0.02f, 1.1f, front), Iron, solid: false));
        for (int k = 0; k < 5; k++)
        {
            float x = -DoorHalf + 0.12f + k * (2f * DoorHalf - 0.24f) / 4f;
            into.Add(Box(new(x - 0.02f, 1.03f, front - 0.045f), new(x + 0.02f, 1.07f, front - 0.03f), Iron with { Tint = 1.3f }, solid: false));
        }
        into.Add(Box(new(-DoorHalf + 0.05f, 0.5f, back), new(DoorHalf - 0.05f, 0.66f, back + 0.04f), Timber, solid: false));
        into.Add(Box(new(DoorHalf - 0.22f, 1.25f, front - 0.05f), new(DoorHalf - 0.14f, 1.4f, front), Iron, solid: false)); // (the ring)
        return Box(new(-DoorHalf, 0f, front - 0.03f), new(DoorHalf, DoorSpring + DoorHalf, back + 0.04f), Iron);
    }
}
