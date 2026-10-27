using System.Numerics;

namespace Alone.World;

/// <summary>
/// "La Casa" (27 October 2026: after "La Torre", toward a medieval village: "La Casa", "Il
/// Mulino", "La Stalla"; its look chosen by me, to be judged). A two-storey house beside the tower,
/// in the tower's grey and soft manner: a ground floor of rubble with corner stones, a rectangular
/// doorway under a timber lintel (the door of boards and iron that the right button opens), a small
/// window with one shutter hanging askew and the other open; an upper storey jettied out over the
/// front, timber-framed (sills, plates, posts, studs, braces) with grey limewashed panels and two
/// shuttered windows; a steep gabled roof of board courses on rafters, the gables boarded, a hole
/// in the front slope where boards have fallen; a stone chimney up the right gable. One room inside,
/// boarded floor and ceiling, a hearth by the chimney. Turned so its door looks to the tower.
/// </summary>
public sealed class House : Building
{
    public const float Half = 3.2f, Depth = 5.2f, Wall = 0.6f; // the body's half width, depth, walls' thickness
    public const float GroundTop = 2.8f, Eaves = 5.2f, RidgeY = 8.6f; // the stone storey's top, the timber storey's, the roof's ridge
    public const float Jetty = 0.35f; // how far the upper storey stands out over the front
    public const float DoorLeft = -1.2f, DoorRight = 0f, DoorTop = 2.1f; // the doorway
    private const float Clear = 8f; // trees keep this far from the middle
    public override string Name => "Casa";

    // Limewash: the timber storey's panels, a pale grey.
    private static readonly Surface Limewash = new(Stone.Boulder, 1.06f, 3f);
    private static readonly Surface Dark = Iron with { Tint = 0.15f }; // (behind an opening into an unlit storey)

    private House(Vector3 origin, int quarter, float level, Vector2 middle) : base(origin, quarter, level, middle, 7f, 13f, Clear)
    {
        var pieces = new List<Piece>();
        Build(pieces);
        var door = new List<Piece>();
        var block = Door(door);
        float doorZ = Wall * 0.75f;
        Assemble(pieces, door, block, new Vector3(DoorLeft + 0.06f, 0f, doorZ), new Vector3((DoorLeft + DoorRight) / 2f, 1.1f, doorZ),
            new Vector3(-Half + Wall - 0.3f, -0.3f, Wall - 0.1f), new Vector3(Half - Wall + 0.3f, GroundTop + 0.3f, Depth - Wall + 0.3f)); // (above the ceiling: between its boards the floor over them showed lit)
    }

    // (Its footprint and the chimney's, and the trodden ground before the door.)
    protected override bool Covers(Vector3 p) =>
        p.X > -Half - 0.4f && p.X < Half + 1.2f && p.Z > -Jetty - 0.4f && p.Z < Depth + 0.4f
        || p.X > DoorLeft - 1.6f && p.X < DoorRight + 1.6f && p.Z > -3.2f && p.Z < 0f;

    /// <summary>
    /// Where the house stands by <paramref name="tower"/>: 15 to 21 m from it, on ground about as
    /// high as the tower's (levelled to the tower's own level, so the two levelled sites agree),
    /// free and dry, not over the start; its door turned to the tower. None if no place will do.
    /// </summary>
    public static House? Place(TerrainField terrain, Tower tower, Vector2 start, Func<float, float, bool> taken, int seed)
    {
        var at0 = new Vector2(tower.Middle.X, tower.Middle.Z);
        float first = Hash(seed, 1, 501) * MathF.Tau;
        foreach (float distance in (ReadOnlySpan<float>)[15f, 18f, 21f])
        for (int i = 0; i < 12; i++)
        {
            float a = first + i * MathF.Tau / 12f;
            var at = at0 + new Vector2(MathF.Cos(a), MathF.Sin(a)) * distance;
            if (Vector2.Distance(at, start) < 10f) continue;
            if (Level(terrain, at, (x, z) => taken(x, z) || tower.Covers(x, z), Clear, 3f) is not { } mean || MathF.Abs(mean - tower.Middle.Y) > 1.5f) continue;
            int quarter = QuarterToward(at, at0);
            return new House(OriginFor(at, tower.Middle.Y, quarter, new Vector3(0f, 0f, Depth / 2f)), quarter, tower.Middle.Y, at);
        }
        return null;
    }

    // A piece mirrored across x = 0 (the left of the front for the right), or across the house's
    // middle from front to back (the back for the front).
    private static Piece Mirrored(Piece p, bool across, bool back)
    {
        if (across)
        {
            p = p.Kind == PieceKind.Box ? p with { A = p.A with { X = -p.B.X }, B = p.B with { X = -p.A.X } } : p with { A = p.A with { X = -p.A.X } };
            if (p.Kind is PieceKind.Leaning) p = p with { R0 = -p.R0, R1 = -p.R1 };
            if (p.Kind is PieceKind.Tilted) p = p with { R0 = -p.R0 };
        }
        if (back)
        {
            p = p.Kind == PieceKind.Box ? p with { A = p.A with { Z = Depth - p.B.Z }, B = p.B with { Z = Depth - p.A.Z } } : p with { A = p.A with { Z = Depth - p.A.Z } };
            if (p.Kind is PieceKind.Leaning or PieceKind.Tilted) p = p with { R0 = -p.R0 };
            if (p.Kind is PieceKind.Tilted) p = p with { R1 = -p.R1 };
        }
        return p;
    }

    private static void Build(List<Piece> into)
    {
        const float H = Half, D = Depth, T = Wall, Low = -1.0f, G = GroundTop;
        var rubble = RubbleFace;

        // ---- The stone storey ----
        // The back and the sides, whole; the front round the doorway and the window.
        into.Add(Box(new(-H, Low, D - T), new(H, G, D), rubble, MossTop));
        into.Add(Box(new(-H, Low, T), new(-H + T, G, D - T), rubble, MossTop));
        into.Add(Box(new(H - T, Low, T), new(H, G, D - T), rubble, MossTop));
        const float WinLeft = 1.3f, WinRight = 2.0f, Sill = 1.1f, WinTop = 1.9f;
        into.Add(Box(new(-H, Low, 0f), new(DoorLeft, G, T), rubble, MossTop));
        into.Add(Box(new(DoorRight, Low, 0f), new(WinLeft, G, T), rubble, MossTop));
        into.Add(Box(new(WinRight, Low, 0f), new(H, G, T), rubble, MossTop));
        into.Add(Box(new(WinLeft, Low, 0f), new(WinRight, Sill, T), rubble, MossTop));
        into.Add(Box(new(WinLeft, WinTop, 0f), new(WinRight, G, T), rubble, MossTop));
        into.Add(Box(new(DoorLeft, DoorTop, 0f), new(DoorRight, G, T), rubble, MossTop));
        // A small window at the back, high.
        // (Lintels of timber over the doorway and the window, a stone sill under it, a step before the door.)
        into.Add(Lean(new((DoorLeft + DoorRight) / 2f, DoorTop + 0.14f, 0.12f), new((DoorRight - DoorLeft) / 2f + 0.3f, 0.15f, 0.16f), 0.015f, Timber with { Tint = 0.85f }));
        into.Add(Lean(new((WinLeft + WinRight) / 2f, WinTop + 0.1f, 0.1f), new(0.55f, 0.1f, 0.14f), -0.02f, Timber with { Tint = 0.8f }));
        into.Add(Lean(new((WinLeft + WinRight) / 2f, Sill - 0.06f, 0.05f), new(0.48f, 0.07f, 0.16f), 0.02f, Rock(3, 5)));
        into.Add(Box(new(WinLeft, Sill, 0.4f), new(WinRight, WinTop, 0.45f), Dark, solid: false));
        into.Add(Box(new(DoorLeft - 0.15f, -0.3f, -0.45f), new(DoorRight + 0.1f, 0.12f, 0.05f), Rock(4, 4, 0.9f)));
        // The shutters: the left open against the wall, the right hanging askew from one hinge.
        into.Add(Box(new(WinLeft - 0.42f, Sill + 0.02f, -0.06f), new(WinLeft - 0.04f, WinTop - 0.02f, -0.02f), Grain with { Tint = 0.8f }, solid: false));
        into.Add(Lean(new(WinRight + 0.12f, (Sill + WinTop) / 2f - 0.12f, -0.05f), new(0.19f, 0.39f, 0.02f), 0.35f, Grain with { Tint = 0.75f }));
        // Corner stones, up to under the timber storey.
        var corners = new List<Piece>();
        Quoins(corners, H, 0f, 0.2f, G - 0.15f, 70);
        foreach (var (across, back) in (ReadOnlySpan<(bool, bool)>)[(false, false), (true, false), (false, true), (true, true)])
            into.AddRange(corners.Select(p => Mirrored(p, across, back)));
        // Big stones along the foot.
        for (int side = 0; side < 2; side++)
        {
            float x = -H - 0.08f;
            for (int k = 0; x < H; k++)
            {
                float w = 0.6f + 0.5f * Hash(side, k, 521), end = MathF.Min(H + 0.08f, x + w);
                if (side == 0 && end > DoorLeft - 0.2f && x < DoorRight + 0.2f) { x = end + 0.03f; continue; }
                var stone = Box(new(x, -0.2f, -0.1f), new(end, 0.26f + 0.12f * Hash(side, k, 522), 0.3f), Rock(side + 80, k, 0.9f), MossTop, solid: false);
                into.Add(side == 0 ? stone : Mirrored(stone, false, true));
                x = end + 0.03f;
            }
        }

        // ---- The room ----
        into.Add(Box(new(-H + T, -0.3f, T), new(H - T, 0.06f, D - T), Planks with { Tint = 0.8f }));
        for (float x = -H + T; x < H - T - 0.05f;)
        {
            int k = (int)((x + H) * 10f);
            float w = MathF.Min(0.18f + 0.14f * Hash(k, 1, 531), H - T - x), drop = 0.025f * Hash(k, 2, 532);
            into.Add(Box(new(x + 0.008f, G - 0.2f - drop, T), new(x + w - 0.008f, G - drop, D - T), Grain with { Tint = 0.7f + 0.3f * Hash(k, 3, 533) }));
            x += w;
        }
        foreach (var (z, i) in (ReadOnlySpan<(float, int)>)[(1.8f, 0), (3.5f, 1)])
        {
            float w = 0.2f + 0.1f * Hash(i, 4, 534), h = 0.22f + 0.1f * Hash(i, 5, 535);
            into.Add(Lean(new(0f, G - 0.2f - h / 2f, z), new(H - T + 0.3f, h / 2f, w / 2f), 0.02f * (Hash(i, 6, 536) - 0.5f), Timber with { Tint = 0.7f }, 0.04f * (Hash(i, 7, 537) - 0.5f)));
        }
        // The hearth against the right wall, under the chimney, a dark mouth in it.
        into.Add(Box(new(H - T - 0.55f, 0f, 1.6f), new(H - T, 1.3f, 2.8f), rubble, MossTop, solid: true));
        into.Add(Box(new(H - T - 0.57f, 0.15f, 1.85f), new(H - T - 0.3f, 0.85f, 2.55f), Dark, solid: false));
        into.Add(Lean(new(H - T - 0.35f, 1.38f, 2.2f), new(0.3f, 0.08f, 0.75f), 0.01f, Timber with { Tint = 0.7f }));

        // ---- The timber storey, jettied over the front ----
        const float U0 = G, U1 = Eaves, F = -Jetty;
        // The upper floor over the stone storey and out under the jetty.
        into.Add(Box(new(-H - 0.05f, U0, F + 0.05f), new(H + 0.05f, U0 + 0.2f, D), Planks with { Tint = 0.6f }));
        // Joists' ends out under the jetty.
        for (float x = -H + 0.2f; x < H; x += 0.6f)
            into.Add(Lean(new(x, U0 + 0.09f, F / 2f + 0.05f), new(0.07f, 0.09f, (0.1f - F) / 2f), 0.01f * (Hash((int)(x * 10f), 0, 541) - 0.5f), Timber with { Tint = 0.8f }));
        // Panels of limewash behind the frame, the frame in front: front, back and the two sides.
        // (Each wall as a run along x or z, its panels cut round its windows.)
        void Frame(bool alongX, float fixedAt, float outward, float from, float to, ReadOnlySpan<(float From, float To)> windows, int seed)
        {
            Piece Run(float a0, float a1, float y0, float y1, float d0, float d1, Surface s, bool solid = true) =>
                alongX ? Box(new(a0, y0, fixedAt + outward * d1), new(a1, y1, fixedAt + outward * d0), s, solid: solid) with { A = new(a0, y0, MathF.Min(fixedAt + outward * d0, fixedAt + outward * d1)), B = new(a1, y1, MathF.Max(fixedAt + outward * d0, fixedAt + outward * d1)) }
                       : Box(new(MathF.Min(fixedAt + outward * d0, fixedAt + outward * d1), y0, a0), new(MathF.Max(fixedAt + outward * d0, fixedAt + outward * d1), y1, a1), s, solid: solid);
            const float Sill = 3.55f, Head = 4.45f;
            // Panels: whole between the windows, under and over each.
            float a = from;
            foreach (var (w0, w1) in windows)
            {
                into.Add(Run(a, w0, U0 + 0.2f, U1 - 0.2f, -0.05f, 0.2f, Limewash));
                into.Add(Run(w0, w1, U0 + 0.2f, Sill, -0.05f, 0.2f, Limewash));
                into.Add(Run(w0, w1, Head, U1 - 0.2f, -0.05f, 0.2f, Limewash));
                into.Add(Run(w0, w1, Sill, Head, -0.3f, -0.25f, Dark, solid: false));
                a = w1;
            }
            into.Add(Run(a, to, U0 + 0.2f, U1 - 0.2f, -0.05f, 0.2f, Limewash));
            // The frame: sill and plate the whole length, posts at the ends and by the windows, studs between, braces.
            var timber = Timber with { Tint = 0.75f };
            into.Add(Run(from, to, U0, U0 + 0.22f, 0.12f, 0.26f, timber, solid: false));
            into.Add(Run(from, to, U1 - 0.22f, U1, 0.12f, 0.26f, timber, solid: false));
            var posts = new List<float> { from + 0.1f, to - 0.1f };
            foreach (var (w0, w1) in windows) { posts.Add(w0 - 0.08f); posts.Add(w1 + 0.08f); }
            for (float s = from + 0.9f; s < to - 0.6f; s += 0.85f)
                if (!posts.Any(p => MathF.Abs(p - s) < 0.4f) && !windows.ToArray().Any(w => s > w.From - 0.1f && s < w.To + 0.1f)) posts.Add(s);
            int k = 0;
            foreach (float p in posts)
            {
                float wide = 0.08f + 0.03f * Hash(seed, k++, 551);
                into.Add(Run(p - wide, p + wide, U0 + 0.22f, U1 - 0.22f, 0.13f, 0.25f, timber with { Tint = 0.68f + 0.15f * Hash(seed, k, 552) }, solid: false));
            }
            foreach (var (w0, w1) in windows)
            {
                into.Add(Run(w0 - 0.08f, w1 + 0.08f, Sill - 0.12f, Sill, 0.13f, 0.27f, timber, solid: false));
                into.Add(Run(w0 - 0.08f, w1 + 0.08f, Head, Head + 0.12f, 0.13f, 0.25f, timber, solid: false));
            }
        }
        Frame(true, F, -1f, -H - 0.02f, H + 0.02f, [(-1.75f, -1.0f), (0.7f, 1.45f)], 1);
        Frame(true, D, 1f, -H - 0.02f, H + 0.02f, [(-0.4f, 0.35f)], 2);
        Frame(false, -H, -1f, F, D, [], 3);
        Frame(false, H, 1f, F, D, [], 4);
        // Upper shutters: open against the front, one fallen askew.
        into.Add(Box(new(-2.18f, 3.6f, F - 0.33f), new(-1.8f, 4.4f, F - 0.29f), Grain with { Tint = 0.8f }, solid: false));
        into.Add(Box(new(1.5f, 3.6f, F - 0.33f), new(1.88f, 4.4f, F - 0.29f), Grain with { Tint = 0.72f }, solid: false));
        into.Add(Lean(new(0.5f, 3.8f, F - 0.31f), new(0.19f, 0.4f, 0.02f), -0.5f, Grain with { Tint = 0.78f }));
        // Braces in the end panels of the front.
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
            into.Add(Lean(new(s * (H - 0.6f), (U0 + U1) / 2f, F - 0.2f), new(0.06f, 1.15f, 0.06f), s * 0.42f, Timber with { Tint = 0.72f }));

        // ---- The roof ----
        float zc = (D + F) / 2f, run = zc - F + 0.45f, rise = RidgeY - U1, slope = MathF.Atan2(rise, zc - F);
        float length = run / MathF.Cos(slope) + 0.15f; // (from the eaves to a little past the ridge)
        // The gables, boarded: a stretch of straight-topped wall each way from the ridge, on both ends.
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (int way in (ReadOnlySpan<int>)[1, 3])
            into.Add(new Piece(PieceKind.Ridge, new(s * (H + 0.05f), U1, zc), new(zc - F, rise, 0.3f), rise - 0.05f, 0f, way, Planks with { Tint = 0.75f }, Planks, false, Wander: 0f));
        into.Add(Lean(new(0f, RidgeY - 0.1f, zc), new(H + 0.45f, 0.12f, 0.12f), 0.01f, Timber with { Tint = 0.7f }));
        // Rafters, then courses of boards: each course in lengths of its own, the front slope holed.
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float tip = s * slope; // (the front slope, s = −1, rises toward +z: tipped back)
            Vector3 Along(float d, float lift) => new(0f, RidgeY - d * MathF.Sin(slope) + lift * MathF.Cos(slope), zc + s * (d * MathF.Cos(slope) + lift * MathF.Sin(slope)));
            for (float x = -H + 0.1f; x <= H; x += 0.8f)
                into.Add(Tilt(Along(length / 2f, -0.12f) with { X = x }, new(0.06f, 0.09f, length / 2f), 0f, tip, Timber with { Tint = 0.65f }));
            int courses = (int)MathF.Ceiling(length / 0.42f);
            for (int c = 0; c < courses; c++)
            {
                float d = length - (c + 0.5f) * 0.42f; // (from the eaves up)
                for (float x = -H - 0.45f; x < H + 0.45f - 0.05f;)
                {
                    int key = c * 31 + (int)((x + H) * 10f) + (s > 0 ? 7000 : 0);
                    float w = MathF.Min(0.8f + 0.7f * Hash(key, 1, 561), H + 0.45f - x);
                    bool fallen = s < 0 && c >= 3 && c <= 6 && x + w > 0.4f && x < 2.0f && Hash(key, 2, 562) < 0.8f;
                    if (!fallen)
                        into.Add(Tilt(Along(d, 0.02f + 0.012f * (c % 2)) with { X = x + w / 2f }, new(w / 2f - 0.01f, 0.035f, 0.25f),
                            0.03f * (Hash(key, 3, 563) - 0.5f), tip + 0.04f * (Hash(key, 4, 564) - 0.5f), Grain with { Tint = 0.55f + 0.25f * Hash(key, 5, 565) }));
                    x += w;
                }
            }
        }

        // ---- The chimney up the right gable ----
        into.Add(Box(new(H - 0.05f, Low, 1.7f), new(H + 0.75f, RidgeY + 1.0f, 2.7f), rubble, MossTop));
        into.Add(Box(new(H - 0.12f, RidgeY + 0.9f, 1.62f), new(H + 0.82f, RidgeY + 1.12f, 2.78f), Rock(9, 9, 0.9f), MossTop, solid: false));
    }

    // The door shut, in the house's frame: boards of differing widths up to the lintel, two iron
    // straps with studs in front, battens behind, a ring. What stops one in the doorway.
    private static Piece Door(List<Piece> into)
    {
        const int Boards = 5;
        float front = Wall * 0.75f - 0.06f, back = Wall * 0.75f + 0.06f, width = DoorRight - DoorLeft;
        float share = 0f;
        for (int i = 0; i < Boards; i++) share += 0.7f + 0.6f * Hash(i, 1, 582);
        float x0 = DoorLeft;
        for (int i = 0; i < Boards; i++)
        {
            float x1 = i == Boards - 1 ? DoorRight : x0 + width * (0.7f + 0.6f * Hash(i, 1, 582)) / share;
            into.Add(Box(new(x0 + 0.004f, 0.12f, front + 0.02f * Hash(i, 2, 583)), new(x1 - 0.004f, DoorTop - 0.01f, back), Grain with { Tint = 0.8f + 0.25f * Hash(i, 0, 581) }, solid: false));
            x0 = x1;
        }
        foreach (float y in (ReadOnlySpan<float>)[0.45f, 1.6f])
        {
            into.Add(Box(new(DoorLeft + 0.02f, y, front - 0.025f), new(DoorRight - 0.2f, y + 0.08f, front), Iron, solid: false));
            into.Add(Box(new(DoorLeft + 0.05f, y - 0.05f, back), new(DoorRight - 0.05f, y + 0.14f, back + 0.04f), Timber, solid: false));
        }
        into.Add(Box(new(DoorRight - 0.24f, 1.0f, front - 0.05f), new(DoorRight - 0.16f, 1.15f, front), Iron, solid: false)); // (the ring)
        return Box(new(DoorLeft, 0f, front - 0.03f), new(DoorRight, DoorTop, back + 0.04f), Iron);
    }
}
