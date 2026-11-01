using System.Numerics;

namespace Alone.World;

/// <summary>
/// A way of cobbles between two doors (1 November 2026: "un sentiero con ciottoli che collegano gli ingressi, non troppo netto"): a
/// band of worn ground, its edge frayed, the meadow low beside it (read with the paths and the yards by <see cref="Footpaths"/>), and
/// on it real stones, laid by <see cref="Stones"/>, thicker in the middle, thinning to the edges, with gaps. Not another
/// path of the world's: short, narrower, and it ends at the doors. Pure; from the two ends and the seed.
/// </summary>
public sealed class Cobbled
{
    public const float FromDoor = 0.5f; // (where it starts before a door)
    private const float HalfWide = 0.85f, WidthWander = 0.25f, Fray = 0.3f, Lane = 0.5f, Every = 0.32f;
    private readonly Vector2[] _line;
    private readonly int _seed;
    private readonly Vector2 _min, _max;
    private readonly List<(Vector2 At, float Size, float R1, float R2, float R3, float R4)> _laid = new();
    /// <summary>How many stones it has.</summary>
    public int Stones => _laid.Count;
    /// <summary>The line along it.</summary>
    public IReadOnlyList<Vector2> Points => _line;

    public Cobbled(Vector2 from, Vector2 fromOut, Vector2 to, Vector2 toOut, int seed)
    {
        _seed = seed;
        // (A slow wander off the line, none at the ends.)
        var line = Line(from, fromOut, to, toOut).ToArray();
        for (int i = 1; i + 1 < line.Length; i++)
        {
            float t = i / (line.Length - 1f), fade = MathF.Sin(t * MathF.PI);
            var way = Vector2.Normalize(line[i + 1] - line[i - 1]);
            line[i] += new Vector2(-way.Y, way.X) * fade * 1.1f * (Trail.Noise2(t * 3f, 0.5f, seed + 3) * 2f - 1f);
        }
        _line = line;
        (_min, _max) = (line[0], line[0]);
        foreach (var p in line) (_min, _max) = (Vector2.Min(_min, p), Vector2.Max(_max, p));
        Lay();
    }

    /// <summary>The line between two doors, each left straight toward its point out: a curve in steps of about half a metre.</summary>
    public static IEnumerable<Vector2> Line(Vector2 from, Vector2 fromOut, Vector2 to, Vector2 toOut)
    {
        int steps = Math.Max(4, (int)(Vector2.Distance(from, to) / Lane));
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps, u = 1f - t;
            yield return u * u * u * from + 3f * u * u * t * fromOut + 3f * u * t * t * toOut + t * t * t * to;
        }
    }

    private float R(int i, int k) => Trail.Noise2(i * 0.731f, k * 0.417f, _seed + 5 + k) is var n ? Fraction(n * 97.13f + i * 0.618f + k * 0.37f) : 0f;
    private static float Fraction(float v) => v - MathF.Floor(v);

    // Stones across the band at each step along it: their chance falling to the edges and in patches, nearest the middle the biggest.
    private void Lay()
    {
        float along = 0f;
        for (int i = 0; i + 1 < _line.Length; i++)
        {
            Vector2 a = _line[i], b = _line[i + 1], way = b - a;
            float length = way.Length();
            if (length < 1e-4f) continue;
            way /= length;
            var across = new Vector2(-way.Y, way.X);
            for (; along < length; along += Every)
            {
                int row = i * 100 + (int)(along * 10f);
                var middle = a + way * along;
                float half = HalfAt(middle);
                for (float c = -half; c <= half; c += Every)
                {
                    int key = row * 40 + (int)((c + 2f) * 10f);
                    float keep = (1f - 0.75f * c * c / (half * half)) * (0.5f + 1.1f * Trail.Noise2(middle.X * 0.7f, middle.Y * 0.7f, _seed + 7));
                    if (R(key, 0) > keep) continue;
                    var at = middle + way * (0.2f * (R(key, 1) - 0.5f)) + across * (c + 0.2f * (R(key, 2) - 0.5f));
                    _laid.Add((at, 0.2f + 0.24f * R(key, 3) * (1f - 0.5f * MathF.Abs(c) / half), R(key, 4), R(key, 5), R(key, 6), R(key, 7)));
                }
            }
            along -= length;
        }
    }

    private float HalfAt(Vector2 p) => HalfWide + WidthWander * (Trail.Noise2(p.X * 0.25f, p.Y * 0.25f, _seed + 9) * 2f - 1f);

    /// <summary>What is laid in the cell (x, z) of <see cref="World.Stones"/>.</summary>
    public IEnumerable<(Vector2 At, float Size, float R1, float R2, float R3, float R4)> In(int x, int z) =>
        _laid.Where(s => World.Stones.Cell(s.At.X) == x && World.Stones.Cell(s.At.Y) == z);

    // How far (x, z) is from the band's frayed edge (negative inside); far off, a long way.
    private float Past(float x, float z)
    {
        const float Margin = 4f;
        if (x < _min.X - Margin || x > _max.X + Margin || z < _min.Y - Margin || z > _max.Y + Margin) return 100f;
        var q = new Vector2(x, z);
        float best = float.MaxValue;
        for (int i = 0; i + 1 < _line.Length; i++)
        {
            Vector2 a = _line[i], ab = _line[i + 1] - a;
            float t = Math.Clamp(Vector2.Dot(q - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
            best = MathF.Min(best, Vector2.DistanceSquared(q, a + ab * t));
        }
        return MathF.Sqrt(best) - HalfAt(q) + Fray * (Trail.Noise2(x * 0.9f, z * 0.9f, _seed + 11) * 2f - 1f);
    }

    /// <summary>How bare the ground is at (x, z): 1 on it, 0 past its edge.</summary>
    public float Bare(float x, float z) => 1f - Trail.Smooth(-0.15f, 0.25f, Past(x, z));
    /// <summary>How worn the ground looks: the band, then a fade past its edge.</summary>
    public float Wear(float x, float z)
    {
        float past = Past(x, z);
        return MathF.Max(1f - Trail.Smooth(-0.15f, 0.25f, past), 0.55f * (1f - Trail.Smooth(0.2f, 1.6f, past)));
    }
    /// <summary>How tall the meadow grows beside it, against its own height.</summary>
    public float Verge(float x, float z) => float.Lerp(0.25f, 1f, Trail.Smooth(0.1f, 2.2f, Past(x, z)));
}
