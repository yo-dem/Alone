using System.Numerics;

namespace Alone.World;

// The low walls round the hamlet (3 November 2026: "qualche muretto, nello stile delle pietre usate per le case, con mattoncini che escono
// per dare tridimensionalità e una parte sommitaria di un materiale diverso... per circondare il villaggio e alcuni devono essere diroccati
// un po' come quello della torre"): the tower's rubble, big darker stones standing out of both faces, a coping of slates; here and there
// a stretch fallen away in narrow blocks, as the tower's ruined wall, its stones at its foot.
public sealed partial class Tower
{
    private const float LowWallHigh = 1.3f, LowWallThick = 0.55f, LaneGate = 1.8f; // (a gate where the lane goes out at the far end)

    /// <summary>
    /// Walls round the hamlet, in the tower's frame: from the tower's front corners (from beside its ruined wall on the right) out
    /// <paramref name="wide"/> either side of the lane, along it to <paramref name="far"/> metres out of the door, across there with a gate.
    /// With <paramref name="from"/> over 0 (the hamlet below a tower on a rise) only the sides, from there. On the ground at
    /// <paramref name="level"/>; a stretch stands only where <paramref name="free"/> (the world's x, z) lets it: paths, houses, water pass.
    /// </summary>
    public void Enclose(float wide, float from, float far, float level, Func<float, float, bool> free)
    {
        float y0 = Local(new Vector3(Middle.X, level, Middle.Z)).Y, t = LowWallThick, line = 0.8f;
        var pieces = new List<Piece>();
        var feet = new List<(Vector2, Vector2)>();
        float near = from > 0f ? -from : line + t / 2f;
        if (from <= 0f)
        {
            float right = Half + (Plan.RuinedWall ? 4.8f : 0.4f), left = Half + 0.4f;
            Run(new(right, y0, line), 0, wide - t / 2f - right, 1);
            Run(new(-left, y0, line), 2, wide - t / 2f - left, 2);
        }
        Run(new(wide, y0, near), 1, near + far + t / 2f, 3);
        Run(new(-wide, y0, near), 1, near + far + t / 2f, 4);
        Run(new(-wide + t / 2f, y0, -far), 0, 2f * wide - t, 5, gate: wide - t / 2f);
        AddOutworks(pieces, feet);

        // A run of wall from `start` (its foot's middle) `length` metres along +x turned `quarter` quarter turns; `gate`, how far along
        // the gap for the lane is in the middle of.
        void Run(Vector3 start, int quarter, float length, int seed, float gate = float.NaN)
        {
            if (length < 0.5f) return;
            var run = new List<Piece>();
            var turn = Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f);
            Vector3 Place(Vector3 p) => start + Vector3.Transform(p, turn);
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
            // Where it has fallen: a stretch every 14 to 30 m, about one in two, 2.4 to 4.8 m long, down to a third of its height or lower.
            var ruins = new List<(float From, float To, float Drop)>();
            for (float c = 5f + 12f * Hash(seed, 1, 901); c < length - 3f; c += 14f + 16f * Hash(seed, (int)c, 902))
                if (Hash(seed, (int)c, 903) < 0.55f)
                {
                    float w = 2.4f + 2.4f * Hash(seed, (int)c, 904);
                    ruins.Add((c - w / 2f, c + w / 2f, 0.55f + 0.4f * Hash(seed, (int)c, 905)));
                }
            for (float s = 0f; s < length - 0.05f;)
            {
                int k = (int)(s * 10f) + 1000 * seed;
                float a = s, b = MathF.Min(s + 0.9f + 0.7f * Hash(k, 1, 911), length);
                if (length - b < 0.4f) b = length;
                var ruin = ruins.FirstOrDefault(r => b > r.From && a < r.To);
                if (ruin.To > 0f) b = MathF.Min(b, MathF.Max(a + 0.3f, a < ruin.From ? ruin.From : a + 0.3f));
                s = b;
                if (!float.IsNaN(gate) && b > gate - LaneGate && a < gate + LaneGate)
                {
                    // (The gap: the wall ends either side of it a little higher, at a pier of big stones.)
                    if (a < gate - LaneGate) b = gate - LaneGate; else if (b > gate + LaneGate) a = gate + LaneGate; else continue;
                    s = b;
                    if (!Stands(a, b)) continue;
                    float pier = a < gate ? b - 0.6f : a;
                    Stretch(run, a, b, LowWallHigh + 0.1f, k, coping: true);
                    Pier(run, pier, k);
                    continue;
                }
                if (!Stands(a, b)) continue;
                bool fallen = ruin.To > 0f && a >= ruin.From - 0.01f && b <= ruin.To + 0.31f;
                if (fallen)
                {
                    // (Narrow blocks, each a little lower or higher, as the tower's ruined wall: the coping gone.)
                    float u = Math.Clamp(((a + b) / 2f - ruin.From) / (ruin.To - ruin.From), 0f, 1f), bump = MathF.Max(0f, MathF.Sin(u * MathF.PI));
                    float top = LowWallHigh * (1f - ruin.Drop * MathF.Sqrt(bump)) + 0.6f * Ragged(a, seed);
                    Stretch(run, a, b, MathF.Max(0.2f, top), k, coping: false);
                    if (Hash(k, 2, 912) < 0.4f)
                    {
                        float side = Hash(k, 3, 913) < 0.5f ? -1f : 1f;
                        Chunk(run, new((a + b) / 2f, 0.14f, side * (t / 2f + 0.25f + 0.5f * Hash(k, 4, 914))), new(0.22f, 0.14f, 0.18f), Hash(k, 5, 915) * 3f, 0.3f, Rock(k, 61));
                    }
                    continue;
                }
                Stretch(run, a, b, LowWallHigh + 0.12f * (Hash(k, 6, 916) - 0.5f), k, coping: true);
            }
            foreach (var p in run)
            {
                var placed = Shifted(TurnedAbout(p, quarter, Vector3.Zero), start);
                pieces.Add(placed);
                if (p.Kind == PieceKind.Box && p.Solid)
                {
                    Vector3 lo = Point(placed.A), hi = Point(placed.B);
                    feet.Add((new(MathF.Min(lo.X, hi.X), MathF.Min(lo.Z, hi.Z)), new(MathF.Max(lo.X, hi.X), MathF.Max(lo.Z, hi.Z))));
                }
            }
        }

        // A stretch of wall from a to b along x, its top `top` over the ground, a little off the line (never perfectly straight), big stones
        // standing out of either face, and on top, if it has one, slates laid across, each its own length, thickness and set.
        void Stretch(List<Piece> into, float a, float b, float top, int k, bool coping)
        {
            float off = 0.05f * MathF.Sin(a * 0.45f + k % 7) + 0.03f * (Hash(k, 7, 917) - 0.5f), z0 = off - t / 2f, z1 = off + t / 2f;
            into.Add(Box(new(a - 0.03f, Low, z0), new(b + 0.03f, top, z1), RubbleFace, coping ? RubbleFace : MossTop));
            foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
            {
                int n = (b - a) * (0.9f + 1.2f * Hash(k, side < 0 ? 8 : 9, 918)) is var c && c > 0.6f ? (int)MathF.Round(c) : 0;
                for (int i = 0; i < n; i++)
                {
                    float R(int salt) => Hash(k * 3 + i, (side < 0 ? 20 : 40) + salt, 921);
                    float l = 0.24f + 0.22f * R(0), h = 0.14f + 0.12f * R(1), stick = 0.03f + 0.05f * R(2);
                    float u = a + l / 2f + 0.06f + (b - a - l - 0.12f) * (i + R(3)) / MathF.Max(1, n), y = 0.12f + (top - h - 0.42f) * R(4);
                    if (b - a < l + 0.12f || y + h > top - 0.25f) continue;
                    float face = side < 0 ? z0 : z1;
                    into.Add(Lean(new(u, y + h / 2f, face + side * (stick - 0.08f)), new(l / 2f, h / 2f, 0.08f), 0.08f * (R(5) - 0.5f), Rock(k + i, 77 + (side < 0 ? 0 : 1), 0.6f), 0.06f * (R(6) - 0.5f)));
                    float inner = face - side * 0.06f, outer = face + side * (stick - 0.035f);
                    into.Add(Box(new(u - l / 2f - 0.035f, y - 0.03f, MathF.Min(inner, outer)), new(u + l / 2f + 0.035f, y + h + 0.005f, MathF.Max(inner, outer)), Mortar, solid: false));
                }
            }
            if (!coping) return;
            for (float x = a; x < b - 0.05f;)
            {
                int j = (int)(x * 20f) + k * 13;
                float l = MathF.Min(0.45f + 0.35f * Hash(j, 1, 931), b - x), thick = 0.07f + 0.04f * Hash(j, 2, 932);
                if (b - x - l < 0.25f) l = b - x;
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

    private static readonly Surface Slate = new(Stone.Slate, 0.58f, 2.0f); // (the roofs' slates: at 1 they read pale grey in the sun)
}
