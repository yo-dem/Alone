using System.Numerics;

namespace Alone.World;

/// <summary>
/// The cobbled lane of a hamlet (1 November 2026: "rendi il sentiero come una sorta di vialetto centrale e le varie case stanno
/// ortogonalmente o quasi a quello"; at first a curve from door to door, "fatto per" joining the two): a nearly straight way out from
// the tower's door, and a short straight way from each house's door to it. Barely there ("appena accennato, invece che con un acciottolato
/// poni delle pietre quadrate e in mezzo metti del verde muschio. Le pietre non devono essere complete e perfette, in molti punti possono
/// mancare"): a band hardly worn, the meadow low beside it (read with the paths and the yards by <see cref="Footpaths"/>), and on it
/// square flags in courses, chipped, askew, many missing, moss between them, laid by <see cref="Stones"/>. Pure; from its ends and the seed.
/// </summary>
public sealed class Cobbled
{
    public const float FromDoor = 0.5f; // (where a way starts before a door)
    public const float LaneHalf = 0.85f, SpurHalf = 0.5f;
    private const float WidthWander = 0.12f, Fray = 0.3f, Lane = 0.5f, Wander = 0.45f, FadeOut = 5f;
    private const float Course = 0.62f, FlagSize = 0.52f, FlagsKept = 0.62f, HardlyWorn = 0.3f; // (a course's length and a flag's width, how many stay)

    /// <summary>One way: from, to, its half width, whether it thins out at its end.</summary>
    public readonly record struct Way(Vector2 From, Vector2 To, float Half, bool Fades = false);
    private sealed record Strand(Vector2[] Line, float[] Along, float Half, bool Fades);
    private readonly Strand[] _strands;
    private readonly int _seed;
    private readonly Vector2 _min, _max;
    /// <summary>What is laid: a flag (<paramref name="Flag"/>, square, turned by <paramref name="Yaw"/>) or a patch of moss.</summary>
    public readonly record struct Laid(Vector2 At, float Size, float Yaw, bool Flag, float R1, float R2, float R3);
    private readonly List<Laid> _laid = new();
    private int _places;
    /// <summary>How many flags it has.</summary>
    public int Flags => _laid.Count(l => l.Flag);
    /// <summary>How many flags it could have: the rest are missing.</summary>
    public int Places => _places;
    /// <summary>The line along the lane, the first of the ways.</summary>
    public IReadOnlyList<Vector2> Points => _strands[0].Line;

    public Cobbled(IReadOnlyList<Way> ways, int seed)
    {
        _seed = seed;
        _strands = ways.Select((w, i) => Make(w, i)).ToArray();
        (_min, _max) = (_strands[0].Line[0], _strands[0].Line[0]);
        foreach (var s in _strands)
            foreach (var p in s.Line) (_min, _max) = (Vector2.Min(_min, p), Vector2.Max(_max, p));
        for (int i = 0; i < _strands.Length; i++) Lay(_strands[i], i);
    }

    // A way in steps of about half a metre, wandering a little off the straight if it is long enough to (none at its ends).
    private Strand Make(Way w, int index)
    {
        float length = Vector2.Distance(w.From, w.To);
        int steps = Math.Max(2, (int)(length / Lane));
        var across = new Vector2(-(w.To - w.From).Y, (w.To - w.From).X) / MathF.Max(length, 1e-4f);
        float wander = length > 12f ? Wander : 0f;
        var line = new Vector2[steps + 1];
        var along = new float[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            line[i] = Vector2.Lerp(w.From, w.To, t) + across * wander * MathF.Sin(t * MathF.PI) * (Trail.Noise2(t * length * 0.09f, index * 3.1f, _seed + 3) * 2f - 1f);
            if (i > 0) along[i] = along[i - 1] + Vector2.Distance(line[i - 1], line[i]);
        }
        return new Strand(line, along, w.Half, w.Fades);
    }

    private float R(int i, int k) => Fraction(Trail.Noise2(i * 0.731f, k * 0.417f, _seed + 5 + k) * 97.13f + i * 0.618f + k * 0.37f);
    private static float Fraction(float v) => v - MathF.Floor(v);

    // How wide a way is here: its own, wandering, and thinning over its last metres if it fades.
    private float HalfAt(Strand s, Vector2 p, float along) =>
        (s.Half + WidthWander * (Trail.Noise2(p.X * 0.25f, p.Y * 0.25f, _seed + 9) * 2f - 1f)) * (s.Fades ? Math.Clamp((s.Along[^1] - along) / FadeOut, 0f, 1f) : 1f);

    // Courses across the band, each a half flag on from the last, some flags gone, in patches; moss in every joint and where a flag is missing.
    private void Lay(Strand s, int index)
    {
        for (float along = 0f; along < s.Along[^1]; along += Course)
        {
            int i = Array.FindLastIndex(s.Along, a => a <= along);
            if (i + 1 >= s.Line.Length) break;
            Vector2 a = s.Line[i], way = Vector2.Normalize(s.Line[i + 1] - a), across = new(-way.Y, way.X), middle = a + way * (along - s.Along[i]);
            float half = HalfAt(s, middle, along);
            if (half < 0.2f) continue;
            int row = (int)(along / Course), flags = Math.Max(1, (int)MathF.Round(2f * half / Course));
            float yaw = MathF.Atan2(way.X, way.Y);
            for (int c = 0; c < flags; c++)
            {
                int key = (row + index * 5000) * 8 + c;
                float off = (c - (flags - 1) / 2f) * Course + (row % 2 == 0 ? 0.12f : -0.12f);
                var at = middle + across * (off + 0.08f * (R(key, 2) - 0.5f)) + way * (0.08f * (R(key, 1) - 0.5f));
                float keep = FlagsKept * (0.55f + 0.9f * Trail.Noise2(middle.X * 0.45f, middle.Y * 0.45f, _seed + 7));
                _places++;
                if (R(key, 0) <= keep)
                    _laid.Add(new(at, FlagSize * (0.8f + 0.3f * R(key, 3)), yaw + 0.22f * (R(key, 4) - 0.5f), true, R(key, 5), R(key, 6), R(key, 7)));
                for (int m = 0; m < 3; m++)
                {
                    int moss = key * 4 + m + 100000;
                    if (R(moss, 0) > 0.8f) continue;
                    var patch = at + way * (0.62f * (R(moss, 1) - 0.5f)) + across * (0.62f * (R(moss, 2) - 0.5f));
                    _laid.Add(new(patch, 0.3f + 0.35f * R(moss, 3), 0f, false, R(moss, 4), R(moss, 5), R(moss, 6)));
                }
            }
        }
    }

    /// <summary>What is laid in the cell (x, z) of <see cref="World.Stones"/>.</summary>
    public IEnumerable<Laid> In(int x, int z) =>
        _laid.Where(s => World.Stones.Cell(s.At.X) == x && World.Stones.Cell(s.At.Y) == z);

    // How far (x, z) is from the frayed edge of the nearest way (negative inside); far off, a long way.
    private float Past(float x, float z)
    {
        const float Margin = 4f;
        if (x < _min.X - Margin || x > _max.X + Margin || z < _min.Y - Margin || z > _max.Y + Margin) return 100f;
        var q = new Vector2(x, z);
        float best = 100f;
        foreach (var s in _strands)
            for (int i = 0; i + 1 < s.Line.Length; i++)
            {
                Vector2 a = s.Line[i], ab = s.Line[i + 1] - a;
                float t = Math.Clamp(Vector2.Dot(q - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
                float d = Vector2.Distance(q, a + ab * t);
                if (d - 1.6f < best) best = MathF.Min(best, d - HalfAt(s, q, float.Lerp(s.Along[i], s.Along[i + 1], t)));
            }
        return best + Fray * (Trail.Noise2(x * 0.9f, z * 0.9f, _seed + 11) * 2f - 1f);
    }

    /// <summary>How bare the ground is at (x, z): 1 on it, 0 past its edge.</summary>
    public float Bare(float x, float z) => 1f - Trail.Smooth(-0.15f, 0.25f, Past(x, z));
    /// <summary>How worn the ground looks: hardly, the band fading past its edge.</summary>
    public float Wear(float x, float z)
    {
        float past = Past(x, z);
        return HardlyWorn * (1f - Trail.Smooth(-0.1f, 0.7f, past));
    }
    /// <summary>How tall the meadow grows beside it, against its own height.</summary>
    public float Verge(float x, float z) => float.Lerp(0.25f, 1f, Trail.Smooth(0.1f, 2.2f, Past(x, z)));
}
