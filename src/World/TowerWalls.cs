using System.Numerics;

namespace Alone.World;

// The low walls round the hamlet (3 November 2026: "qualche muretto, nello stile delle pietre usate per le case, con mattoncini che escono
// per dare tridimensionalità e una parte sommitaria di un materiale diverso... per circondare il villaggio e alcuni devono essere diroccati
// un po' come quello della torre"): the tower's rubble, big darker stones standing out of both faces, a coping of slates; here and there
// a stretch fallen away in narrow blocks, as the tower's ruined wall, its stones at its foot. Then ("il muro è troppo regolare. Gli angoli
// vanno un po' smussati e più parti devono essere sfondate o parti più lunghe. Poi alcune altezze ogni tanto devono cambiare"): its sides
// bending a little every few metres, its height changing by courses, more of it fallen, some down to the ground. Its corners were rounded
// into curves for an evening ("non mi piace... Devono sempre essere angoli ma deve essere evidente che il tempo li ha particolarmente erosi,
// quindi almeno 2 su 4 devono essere un po' diroccati"): square again, two of the four at least fallen away about the corner itself.
public sealed partial class Tower
{
    private const float LowWallHigh = 1.3f, LowWallThick = 0.55f, LaneGate = 1.8f; // (a gate where the lane goes out at the far end)
    private const float WallBendEvery = 7f, WallBend = 0.6f; // (the sides bend every 7 to 11 m, up to 0.6 m off the line)

    /// <summary>
    /// One side of the walls round the hamlet: <paramref name="Near"/> out from the lane; where an alley goes off on that side (3 November 2026),
    /// <paramref name="Wide"/> out round its houses, from <paramref name="From"/> to <paramref name="To"/> metres out of the door (Wide no more
    /// than Near: none).
    /// </summary>
    public readonly record struct WallSide(float Near, float Wide = 0f, float From = 0f, float To = 0f);

    /// <summary>
    /// Walls round the hamlet, in the tower's frame: from the tower's front corners (from beside its ruined wall on the right) out
    /// to each side's width (<paramref name="right"/> on +x, <paramref name="left"/>), along the lane to <paramref name="far"/> metres out of the
    /// door, stepping out and in again round an alley's houses, across at the end with a gate.
    /// With <paramref name="from"/> over 0 (the hamlet below a tower on a rise) only the sides, from there. On the ground at
    /// <paramref name="level"/>; a stretch stands only where <paramref name="free"/> (the world's x, z) lets it: paths, houses, water pass.
    /// </summary>
    public void Enclose(WallSide right, WallSide left, float from, float far, float level, Func<float, float, bool> free)
    {
        float y0 = Local(new Vector3(Middle.X, level, Middle.Z)).Y, t = LowWallThick, line = 0.8f, z0 = from > 0f ? -from : line;
        var corners = new List<Vector2>();
        if (from <= 0f) corners.Add(new(Half + (Plan.RuinedWall ? 4.8f : 0.4f), line));
        corners.AddRange(Outline(right, 1f));
        corners.AddRange(Enumerable.Reverse(Outline(left, -1f)));
        if (from <= 0f) corners.Add(new(-Half - 0.4f, line));
        // (A side from its start out to the far end: straight, or out round an alley's houses and back; where the step would come
        // within 3 m of either end, wide all the way from that end.)
        List<Vector2> Outline(WallSide w, float sx)
        {
            if (w.Wide <= w.Near + 1f) return [new(sx * w.Near, z0), new(sx * w.Near, -far)];
            var o = new List<Vector2>();
            if (w.From < -z0 + 3f) o.Add(new(sx * w.Wide, z0));
            else o.AddRange([new(sx * w.Near, z0), new(sx * w.Near, -w.From), new(sx * w.Wide, -w.From)]);
            if (w.To > far - 3f) o.Add(new(sx * w.Wide, -far));
            else o.AddRange([new(sx * w.Wide, -w.To), new(sx * w.Near, -w.To), new(sx * w.Near, -far)]);
            return o;
        }
        var (way, isCorner) = Bent(corners);
        var pieces = new List<Piece>();
        var feet = new List<(Vector2, Vector2)>();

        // Along the whole way (s from its start): where the gate is, where it has fallen, how high it stands.
        var lengths = new float[way.Count];
        for (int i = 1; i < way.Count; i++) lengths[i] = lengths[i - 1] + Vector2.Distance(way[i - 1], way[i]);
        float total = lengths[^1], gate = float.NaN;
        for (int i = 1; i < way.Count; i++)
            if (float.IsNaN(gate) && way[i - 1].Y < -far + 3f && way[i].Y < -far + 3f && MathF.Sign(way[i - 1].X) != MathF.Sign(way[i].X))
                gate = lengths[i - 1] + (lengths[i] - lengths[i - 1]) * way[i - 1].X / (way[i - 1].X - way[i].X);
        // (Fallen about the corners: two of them always, the others one time in three, 1.2 to 2.6 m either way, the corner lowest.)
        var ruins = new List<(float From, float To, float Drop)>();
        var cornerAt = Enumerable.Range(0, way.Count).Where(i => isCorner[i] && i > 0 && i < way.Count - 1).Select(i => lengths[i]).ToList();
        foreach (var (at, rank) in cornerAt.OrderBy(c => Hash((int)(c * 10f), 9, 908)).Select((c, r) => (c, r)))
            if (rank < 2 || Hash((int)(at * 10f), 10, 909) < 0.35f)
                ruins.Add((at - 1.2f - 1.4f * Hash((int)(at * 10f), 11, 910), at + 1.2f + 1.4f * Hash((int)(at * 10f), 12, 910), 0.55f + 0.4f * Hash((int)(at * 10f), 13, 910)));
        int cornerRuins = ruins.Count;
        // (Fallen elsewhere: a stretch every 7 to 18 m, seven in ten, 2.5 to 8 m long, down to a third of its height or right through.)
        for (float c = 4f + 8f * Hash(1, 1, 901); c < total - 2f; c += 7f + 11f * Hash((int)c, 2, 902))
            if (Hash((int)c, 3, 903) < 0.7f)
            {
                float w = 2.5f + 5.5f * Hash((int)c, 4, 904);
                if (!float.IsNaN(gate) && c + w / 2f > gate - LaneGate - 1.5f && c - w / 2f < gate + LaneGate + 1.5f) continue;
                if (ruins.Take(cornerRuins).Any(r => c + w / 2f > r.From - 1f && c - w / 2f < r.To + 1f)) continue;
                ruins.Add((c - w / 2f, c + w / 2f, 0.6f + 0.5f * Hash((int)c, 5, 905)));
            }
        // (Its height by courses of 3 to 7 m: most as it is, now and then a good deal lower or higher.)
        var courses = new List<(float To, float High)>();
        for (float c = 0f; c < total;)
        {
            float next = c + 3f + 4f * Hash((int)c, 6, 906), r = Hash((int)c, 7, 907);
            courses.Add((next, LowWallHigh + (r < 0.2f ? -0.4f : r < 0.35f ? -0.2f : r > 0.88f ? 0.35f : r > 0.75f ? 0.18f : 0f)));
            c = next;
        }
        float High(float s) => courses.FirstOrDefault(c => s < c.To, courses[^1]).High;

        for (int i = 1; i < way.Count; i++)
        {
            Vector2 p = way[i - 1], q = way[i];
            float length = lengths[i] - lengths[i - 1], heading = MathF.Atan2(-(q.Y - p.Y), q.X - p.X), s0 = lengths[i - 1];
            var start = new Vector3(p.X, y0, p.Y);
            var turn = Matrix4x4.CreateRotationY(heading);
            Vector3 Place(Vector3 v) => start + Vector3.Transform(v, turn);
            bool Stands(float a, float b)
            {
                foreach (float s in (ReadOnlySpan<float>)[a, (a + b) / 2f, b])
                    foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
                    {
                        var w = Point(Place(new Vector3(s, 0f, side * t / 2f)));
                        if (!free(w.X, w.Z)) return false;
                    }
                return true;
            }
            var run = new List<Piece>();
            for (float s = 0f; s < length - 0.02f;)
            {
                float g = s0 + s;
                int k = (int)(g * 10f) + 7;
                var ruin = ruins.FirstOrDefault(r => g >= r.From - 0.01f && g < r.To);
                bool fallen = ruin.To > 0f;
                float a = s, b = MathF.Min(s + (fallen ? 0.3f : 0.9f + 0.7f * Hash(k, 1, 911)), length);
                if (!fallen) foreach (var r in ruins) if (r.From - s0 > a + 0.05f && r.From - s0 < b) b = r.From - s0;
                if (length - b < 0.35f) b = length;
                s = b;
                // (Past the ends at a bend; at a corner across the other's thickness, so the two meet whole.)
                float ga = s0 + a, gb = s0 + b, ends = a > 0f ? 0f : isCorner[i - 1] ? t / 2f + 0.03f : 0.08f, ende = b < length ? 0f : isCorner[i] ? t / 2f + 0.03f : 0.08f;
                if (!float.IsNaN(gate) && gb > gate - LaneGate && ga < gate + LaneGate)
                {
                    // (The gap: the wall ends either side of it at a pier of big stones.)
                    if (ga < gate - LaneGate) b = gate - LaneGate - s0; else if (gb > gate + LaneGate) a = gate + LaneGate - s0; else continue;
                    if (b - a < 0.1f || !Stands(a, b)) continue;
                    Stretch(run, a, b, High(s0 + (a + b) / 2f) + 0.1f, k, true, 0f, 0f);
                    Pier(run, ga < gate ? b - 0.6f : a, k);
                    continue;
                }
                if (!Stands(a, b)) continue;
                if (fallen)
                {
                    // (Narrow blocks, each a little lower or higher, as the tower's ruined wall, the coping gone; through, where it is lowest.)
                    float u = Math.Clamp(((ga + gb) / 2f - ruin.From) / (ruin.To - ruin.From), 0f, 1f), bump = MathF.Max(0f, MathF.Sin(u * MathF.PI));
                    float top = High(ruin.From) * (1f - ruin.Drop * MathF.Sqrt(bump)) + 0.6f * Ragged(ga, 3f);
                    if (top > 0.12f) Stretch(run, a, b, top, k, false, ends, ende);
                    if (Hash(k, 2, 912) < (top > 0.12f ? 0.35f : 0.7f))
                    {
                        float side = Hash(k, 3, 913) < 0.5f ? -1f : 1f, off = top > 0.12f ? t / 2f + 0.25f + 0.5f * Hash(k, 4, 914) : (Hash(k, 4, 914) - 0.5f) * 1.6f;
                        Chunk(run, new((a + b) / 2f, 0.12f, side * off), new(0.2f + 0.08f * Hash(k, 8, 918), 0.13f, 0.17f), Hash(k, 5, 915) * 3f, 0.3f, Rock(k, 61));
                    }
                    continue;
                }
                Stretch(run, a, b, High(s0 + (a + b) / 2f) + 0.08f * (Hash(k, 6, 916) - 0.5f), k, true, ends, ende);
            }
            foreach (var piece in run)
            {
                pieces.Add(Turned(piece, start, heading));
                if (piece.Kind != PieceKind.Box || !piece.Solid) continue;
                Vector2 lo = new(float.MaxValue), hi = new(float.MinValue);
                foreach (float x in (ReadOnlySpan<float>)[piece.A.X, piece.B.X])
                    foreach (float z in (ReadOnlySpan<float>)[piece.A.Z, piece.B.Z])
                    {
                        var w = Point(Place(new Vector3(x, 0f, z)));
                        (lo, hi) = (Vector2.Min(lo, new(w.X, w.Z)), Vector2.Max(hi, new(w.X, w.Z)));
                    }
                feet.Add((lo, hi));
            }
        }
        AddOutworks(pieces, feet);

        // A stretch of wall from a to b along x (past them by `ends` and `ende` at a bend), its top `top` over the ground, a little off the line,
        // big stones standing out of either face, and on top, if it has one, slates laid across, each its own length, thickness and set.
        void Stretch(List<Piece> into, float a, float b, float top, int k, bool coping, float ends, float ende)
        {
            float off = 0.03f * (Hash(k, 7, 917) - 0.5f), z0 = off - t / 2f, z1 = off + t / 2f;
            into.Add(Box(new(a - 0.03f - ends, Low, z0), new(b + 0.03f + ende, top, z1), RubbleFace, coping ? RubbleFace : MossTop));
            foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
            {
                int n = (b - a) * (0.9f + 1.2f * Hash(k, side < 0 ? 8 : 9, 918)) is var c && c > 0.6f ? (int)MathF.Round(c) : 0;
                var laid = new List<(float U0, float U1, float Y0, float Y1)>();
                for (int i = 0; i < n; i++)
                {
                    float R(int salt) => Hash(k * 3 + i, (side < 0 ? 20 : 40) + salt, 921);
                    float l = 0.24f + 0.22f * R(0), h = 0.14f + 0.12f * R(1), stick = 0.03f + 0.05f * R(2);
                    // (Clear of the stretch coming in at a bend, past an end by `ends` or `ende`: against its end, their faces crossed, 3 November 2026.)
                    float lo = a + (ends > 0f ? ends + 0.1f : 0.06f), hi = b - (ende > 0f ? ende + 0.1f : 0.06f);
                    float u = lo + l / 2f + (hi - lo - l) * (i + R(3)) / MathF.Max(1, n), y = 0.12f + (top - h - 0.42f) * R(4);
                    if (hi - lo < l || y + h > top - 0.25f) continue;
                    // (Nor over one laid on this face already, mortar and all: two side by side, overlapping, crossed.)
                    if (laid.Any(o => u - l / 2f - 0.1f < o.U1 && u + l / 2f + 0.1f > o.U0 && y - 0.05f < o.Y1 && y + h + 0.05f > o.Y0)) continue;
                    laid.Add((u - l / 2f, u + l / 2f, y, y + h));
                    float face = side < 0 ? z0 : z1;
                    into.Add(Lean(new(u, y + h / 2f, face + side * (stick - 0.08f)), new(l / 2f, h / 2f, 0.08f), 0.08f * (R(5) - 0.5f), Rock(k + i, 77 + (side < 0 ? 0 : 1), 0.6f), 0.06f * (R(6) - 0.5f)));
                    float inner = face - side * 0.06f, outer = face + side * (stick - 0.035f);
                    into.Add(Box(new(u - l / 2f - 0.035f, y - 0.03f, MathF.Min(inner, outer)), new(u + l / 2f + 0.035f, y + h + 0.005f, MathF.Max(inner, outer)), Mortar, solid: false));
                }
            }
            if (!coping) return;
            for (float x = a - ends; x < b + ende - 0.05f;)
            {
                int j = (int)(x * 20f) + k * 13;
                float l = MathF.Min(0.45f + 0.35f * Hash(j, 1, 931), b + ende - x), thick = 0.07f + 0.04f * Hash(j, 2, 932);
                if (b + ende - x - l < 0.25f) l = b + ende - x;
                into.Add(Lean(new(x + l / 2f, top + thick / 2f - 0.01f, off + 0.02f * (Hash(j, 3, 933) - 0.5f)), new(l / 2f - 0.008f, thick / 2f, t / 2f + 0.06f + 0.02f * Hash(j, 4, 934)),
                    0.025f * (Hash(j, 5, 935) - 0.5f), Slate with { Tint = Slate.Tint * (0.85f + 0.3f * Hash(j, 6, 936)) }, 0.03f * (Hash(j, 7, 937) - 0.5f)));
                x += l;
            }
        }

        // A pier by the gate: big stones, long and short by turns, a hand out of the wall all round, up past its top, a slate on it.
        void Pier(List<Piece> into, float x, int k)
        {
            float y = 0f, top = LowWallHigh + 0.45f;
            for (int i = 0; y < top - 0.1f; i++)
            {
                float h = MathF.Min(0.32f + 0.14f * Hash(k, i, 941), top - y), grow = 0.05f + 0.04f * Hash(k, i, 942);
                into.Add(Lean(new(x + 0.3f, y + h / 2f, 0f), new(0.3f + grow, h / 2f - 0.015f, t / 2f + grow), 0.05f * (Hash(k, i, 943) - 0.5f), Rock(k, 80 + i, 0.6f), 0.06f * (Hash(k, i, 944) - 0.5f)));
                y += h;
            }
            into.Add(Box(new(x - 0.02f, Low, -t / 2f - 0.02f), new(x + 0.62f, top, t / 2f + 0.02f), Mortar));
            into.Add(Lean(new(x + 0.3f, top + 0.05f, 0f), new(0.44f, 0.05f, t / 2f + 0.14f), 0f, Slate));
        }
    }

    // The long straight parts of a way bent: a point every 7 to 11 m, up to WallBend aside (the corners and the ends stay); which points are corners.
    private static (List<Vector2> Way, List<bool> Corner) Bent(List<Vector2> corners)
    {
        var bent = new List<Vector2> { corners[0] };
        var corner = new List<bool> { false };
        for (int i = 1; i < corners.Count; i++)
        {
            Vector2 p = corners[i - 1], q = corners[i];
            float length = Vector2.Distance(p, q);
            Vector2 along = (q - p) / length, aside = new(-along.Y, along.X);
            int parts = (int)(length / WallBendEvery);
            for (int k = 1; k < parts; k++)
            {
                float u = (k + 0.4f * (Hash(i, k, 951) - 0.5f)) / parts;
                bent.Add(p + (q - p) * u + aside * WallBend * (2f * Hash(i, k, 952) - 1f));
                corner.Add(false);
            }
            bent.Add(q);
            corner.Add(i < corners.Count - 1);
        }
        return (bent, corner);
    }

    // A piece of a stretch (made along +x from 0) set on the way: from `start`, turned `heading` about the upright; a box becomes a block so turned.
    private static Piece Turned(Piece p, Vector3 start, float heading)
    {
        var turn = Matrix4x4.CreateRotationY(heading);
        if (p.Kind == PieceKind.Box)
            return p with { Kind = PieceKind.Leaning, A = start + Vector3.Transform((p.A + p.B) / 2f, turn), B = (p.B - p.A) / 2f, R0 = heading, R1 = 0f, Axis = 1 };
        return p with { A = start + Vector3.Transform(p.A, turn), R0 = p.R0 + heading };
    }

    private static readonly Surface Slate = new(Stone.Slate, 0.58f, 2.0f); // (the roofs' slates: at 1 they read pale grey in the sun)
}
