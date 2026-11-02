using System.Numerics;

namespace Alone.World;

/// <summary>
/// The cobbled lane of a hamlet (1 November 2026: "rendi il sentiero come una sorta di vialetto centrale e le varie case stanno
/// ortogonalmente o quasi a quello"; at first a curve from door to door, "fatto per" joining the two): a nearly straight way out from
// the tower's door, and a short straight way from each house's door to it. Barely there ("appena accennato, invece che con un acciottolato
/// poni delle pietre quadrate e in mezzo metti del verde muschio. Le pietre non devono essere complete e perfette, in molti punti possono
/// mancare"; then, the moss rejected, "qualche ciuffo di erba e una sorta di fuga verde tra le pietre, che devono essere di dimensioni più
/// varie"; then, the green beds under the flags "davvero brutto", "un alone un po' come quello che c'è attorno alle costruzioni, basato su
/// una texture verdastra"): a band hardly worn, the meadow low beside it (read with the paths and the yards by <see cref="Footpaths"/>),
/// a greenish halo painted on the ground along it (<see cref="Green"/>, showing in the joints and the gaps), and on it flags of many sizes
/// in courses, chipped, askew, many missing, laid by <see cref="Stones"/>, and tufts of the meadow's own grass where a flag is missing and
/// in some joints (<see cref="Tuft"/>). Pure; from its ends and the seed.
/// </summary>
public sealed class Cobbled
{
    public const float FromDoor = 0.5f; // (where a way starts before a door)
    public const float LaneHalf = 0.85f, SpurHalf = 0.5f;
    private const float WidthWander = 0.12f, Fray = 0.3f, Lane = 0.5f, Wander = 0.45f, FadeOut = 5f;
    private const float CourseLeast = 0.42f, CourseMore = 0.5f, WidthLeast = 0.34f, WidthMore = 0.66f; // (a course's length and the width of a place in it)
    private const float JointGap = 0.09f, FlagsKept = 0.62f, HardlyWorn = 0.3f; // (the joint, how many flags stay)
    private const float GreenOut = 0.9f, GreenWander = 0.6f; // (how far the green halo reaches past the edge, more or less by its own lobes)
    private const float GapTuft = 0.75f, JointTuft = 0.14f; // (how often one grows where a flag is missing, and at a flag's corner)

    /// <summary>One way: from, to, its half width, whether it thins out at its end.</summary>
    public readonly record struct Way(Vector2 From, Vector2 To, float Half, bool Fades = false);
    private sealed record Strand(Vector2[] Line, float[] Along, float Half, bool Fades);
    private readonly Strand[] _strands;
    private readonly int _seed;
    private readonly Vector2 _min, _max;
    /// <summary>A flag laid, turned by <paramref name="Yaw"/>, its length along the way.</summary>
    public readonly record struct Laid(Vector2 At, float Width, float Length, float Yaw, float R1, float R2, float R3);
    private readonly List<Laid> _laid = new();
    private readonly Dictionary<(int X, int Z), List<(Vector2 At, float Radius, float Tall)>> _tufts = new(); // (by the metre)
    private int _places;
    /// <summary>How many flags it has.</summary>
    public int Flags => _laid.Count;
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

    // Courses of their own lengths across the band, cut into places of their own widths: a flag in most, in patches, on its green bed, a little
    // short of its place so that no course shows a straight joint; where it is missing, the bare ground and most often a tuft.
    private void Lay(Strand s, int index)
    {
        int row = 0;
        for (float along = 0f; along < s.Along[^1]; row++)
        {
            float course = CourseLeast + CourseMore * R(row + index * 5000, 8), mid = along + course / 2f;
            along += course;
            int i = Array.FindLastIndex(s.Along, a => a <= mid);
            if (i < 0 || i + 1 >= s.Line.Length) break;
            Vector2 a = s.Line[i], way = Vector2.Normalize(s.Line[i + 1] - a), across = new(-way.Y, way.X), middle = a + way * (mid - s.Along[i]);
            float half = HalfAt(s, middle, mid);
            if (half < 0.2f) continue;
            float yaw = MathF.Atan2(way.X, way.Y), keep = FlagsKept * (0.55f + 0.9f * Trail.Noise2(middle.X * 0.45f, middle.Y * 0.45f, _seed + 7));
            int c = 0;
            for (float left = -half; left < half - 0.01f; c++)
            {
                int key = (row + index * 5000) * 16 + c;
                float pick = R(key, 3), width = WidthLeast + WidthMore * pick * pick;
                if (half - left - width < WidthLeast) width = half - left;
                var at = middle + across * (left + width / 2f + 0.05f * (R(key, 2) - 0.5f)) + way * (0.05f * (R(key, 1) - 0.5f));
                left += width;
                _places++;
                if (R(key, 0) > keep)
                {
                    if (R(key, 9) < GapTuft) AddTuft(at + way * (0.2f * (R(key, 10) - 0.5f)), 0.13f + 0.17f * R(key, 11), 0.6f + 0.4f * R(key, 12));
                    continue;
                }
                float turn = 0.14f * (R(key, 4) - 0.5f);
                _laid.Add(new(at, (width - JointGap) * (0.92f + 0.08f * R(key, 16)), (course - JointGap) * (0.88f + 0.12f * R(key, 17)), yaw + turn, R(key, 5), R(key, 6), R(key, 7)));
                if (R(key, 18) < JointTuft)
                    AddTuft(at + across * (width * (R(key, 19) < 0.5f ? -0.5f : 0.5f)) + way * (course * (R(key, 20) < 0.5f ? -0.5f : 0.5f)), 0.07f + 0.06f * R(key, 21), 0.45f + 0.35f * R(key, 22));
            }
        }
    }

    private void AddTuft(Vector2 at, float radius, float tall)
    {
        var cell = ((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
        if (!_tufts.TryGetValue(cell, out var list)) _tufts[cell] = list = new();
        list.Add((at, radius, tall));
    }

    /// <summary>How tall a tuft of grass grows on the way at (x, z), against the meadow; 0 none.</summary>
    public float Tuft(float x, float z)
    {
        const float Margin = 1f;
        if (x < _min.X - Margin || x > _max.X + Margin || z < _min.Y - Margin || z > _max.Y + Margin) return 0f;
        int cx = (int)MathF.Floor(x), cz = (int)MathF.Floor(z);
        var q = new Vector2(x, z);
        float tallest = 0f;
        for (int w = cz - 1; w <= cz + 1; w++)
        for (int u = cx - 1; u <= cx + 1; u++)
            if (_tufts.TryGetValue((u, w), out var list))
                foreach (var t in list)
                    if (Vector2.DistanceSquared(q, t.At) < t.Radius * t.Radius) tallest = MathF.Max(tallest, t.Tall * (1f - 0.5f * Vector2.Distance(q, t.At) / t.Radius));
        return tallest;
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
    /// <summary>How green the ground is: whole on the band, in patches, fading out past its edge by lobes of its own.</summary>
    public float Green(float x, float z)
    {
        float past = Past(x, z);
        if (past > GreenOut + GreenWander) return 0f;
        float reach = GreenOut + GreenWander * (Trail.Noise2(x * 0.35f, z * 0.35f, _seed + 13) * 2f - 1f);
        return (1f - Trail.Smooth(-0.3f, reach, past)) * (0.7f + 0.3f * Trail.Noise2(x * 1.3f, z * 1.3f, _seed + 15));
    }
    /// <summary>How tall the meadow grows beside it, against its own height.</summary>
    public float Verge(float x, float z) => float.Lerp(0.25f, 1f, Trail.Smooth(0.1f, 2.2f, Past(x, z)));
}
