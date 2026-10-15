using System.Numerics;

namespace Alone.World;

/// <summary>
/// A footpath of bare, trodden earth winding over the land (the first one, asked for on 15 October
/// 2026 to try an idea out: it starts a few metres before the start and goes nowhere in particular).
/// It is a line of points <see cref="Step"/> apart, laid from the seed: it wanders gently, steers
/// round water and steep ground and stops where it can go no further or after <see cref="Length"/>.
/// <see cref="Wear"/> says how bare the ground is at a point (1 in the middle of the path, fraying
/// to 0 at its edges); the grass, the flowers and the trees keep off it, the terrain paints it.
/// Pure and thread-safe once laid.
/// </summary>
public sealed class Trail
{
    public const float Step = 1.5f;      // metres between the points of the line
    public const float Length = 260f;    // the most it runs
    private const float HalfWidth = 1.2f, WidthWander = 0.25f; // (metres: half its width, and how much that changes along it)
    private const float Fray = 0.3f;     // (how far the ragged edge strays in and out)
    // Past the worn edge the ground's colour fades into the land's over FadeWidth metres, from
    // FadeStart of wear to none (asked for on 15 October 2026; only the colour: the grass stays tall).
    private const float FadeWidth = 2.5f, FadeStart = 0.5f;
    private const float GoalDrift = 0.9f;
    private const float Lookahead = 7f;  // (metres: how far ahead water and steep ground are felt)
    private const float CellSize = 8f;   // (the grid that finds the stretches near a point)

    private readonly List<Vector2> _points;
    private readonly float[] _along; // metres from the start to each point
    private readonly Dictionary<(int X, int Z), List<int>> _cells = new(); // the segments (by their first point) crossing each cell
    private readonly int _seed;

    public IReadOnlyList<Vector2> Points => _points;
    /// <summary>The corners of a box round the whole path and its edges.</summary>
    public Vector2 Min { get; }
    public Vector2 Max { get; }

    private Trail(List<Vector2> points, int seed)
    {
        _points = points;
        _seed = seed;
        _along = new float[points.Count];
        for (int i = 1; i < points.Count; i++) _along[i] = _along[i - 1] + Vector2.Distance(points[i - 1], points[i]);
        float reach = HalfWidth + WidthWander + Fray + FadeWidth + 1f;
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        for (int i = 0; i < points.Count; i++)
        {
            min = Vector2.Min(min, points[i]);
            max = Vector2.Max(max, points[i]);
            if (i == 0) continue;
            var a = points[i - 1];
            var b = points[i];
            int x0 = Cell(MathF.Min(a.X, b.X) - reach), x1 = Cell(MathF.Max(a.X, b.X) + reach);
            int z0 = Cell(MathF.Min(a.Y, b.Y) - reach), z1 = Cell(MathF.Max(a.Y, b.Y) + reach);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (!_cells.TryGetValue((x, z), out var list)) _cells[(x, z)] = list = new List<int>();
                list.Add(i - 1);
            }
        }
        Min = min - new Vector2(reach);
        Max = max + new Vector2(reach);
        // The frame: every FrameEvery metres or so a group of tufts on one side or the other, right
        // on the worn edge, and halfway between two groups a place for stones (Stones).
        var tufts = new List<Vector2>();
        var stones = new List<Vector2>();
        float total = _along[^1];
        for (int k = 0; ; k++)
        {
            float along = 3f + (k + 0.5f * (Hash(k, 1, seed + 51) - 0.5f)) * FrameEvery;
            if (along > total - 3f) break;
            if (Hash(k, 2, seed + 51) < TuftChance) tufts.Add(FramePlace(along, Hash(k, 3, seed + 51), Hash(k, 4, seed + 51)));
            if (Hash(k, 5, seed + 51) < StoneChance) stones.Add(FramePlace(along + FrameEvery * 0.5f, Hash(k, 6, seed + 51), Hash(k, 7, seed + 51)));
        }
        Tufts = tufts;
        StonePlaces = stones;
    }

    // The path's frame (asked for on 15 October 2026: groups of thick tufts every few metres,
    // alternating with stones): every FrameEvery metres, a group of tufts in TuftChance of the
    // places and stones between in StoneChance.
    private const float FrameEvery = 3.2f, TuftChance = 0.8f, StoneChance = 0.7f;

    // A place on the path's edge, a given way along it, on the side `side` picks, a little out by `beyond`.
    private Vector2 FramePlace(float along, float side, float beyond)
    {
        var (at, across) = PointAt(along);
        return at + across * (side < 0.5f ? -1f : 1f) * (HalfAt(along) + 0.25f + 0.35f * beyond);
    }

    /// <summary>Where the groups of tufts framing the path stand (the middle of each).</summary>
    public IReadOnlyList<Vector2> Tufts { get; }
    /// <summary>Where stones frame the path, between the groups of tufts.</summary>
    public IReadOnlyList<Vector2> StonePlaces { get; }

    private static int Cell(float v) => (int)MathF.Floor(v / CellSize);

    /// <summary>
    /// Lays the path from <paramref name="start"/>, setting off along <paramref name="heading"/>
    /// (radians, as the player's yaw), or the nearest way to it that is dry and gentle.
    /// </summary>
    public static Trail Lay(TerrainField terrain, Vector2 start, float heading, int seed)
    {
        bool Walkable(Vector2 p) => terrain.Height(p.X, p.Y) > TerrainField.WaterLevel + 0.8f && terrain.Normal(p.X, p.Y).Y > 0.9f;
        Vector2 Way(float a) => new(MathF.Cos(a), MathF.Sin(a));
        // Clear ground ahead, all the way to the lookahead.
        bool Open(Vector2 from, float a)
        {
            for (float d = Step; d <= Lookahead; d += Step)
                if (!Walkable(from + Way(a) * d)) return false;
            return true;
        }
        ReadOnlySpan<float> turns = [0f, 0.12f, -0.12f, 0.25f, -0.25f, 0.4f, -0.4f, 0.6f, -0.6f, 0.85f, -0.85f];

        var points = new List<Vector2> { start };
        var p = start;
        float a = heading;
        for (int i = 0; i * Step < Length; i++)
        {
            // A gentle wander round a way that itself drifts slowly (GoalDrift radians at most to
            // either side): the path bends this way and that, but never winds back on itself (left
            // to wander freely, the first one went round in a ring).
            float goal = heading + (ValueNoise(i * 0.012f, seed + 3) * 2f - 1f) * GoalDrift;
            a += MathF.IEEERemainder(goal - a, MathF.Tau) * 0.06f + (ValueNoise(i * 0.05f, seed) - 0.5f) * 0.1f;
            float? chosen = null;
            foreach (float t in turns)
                if (Open(p, a + t)) { chosen = a + t; break; }
            if (chosen is not { } way) break;
            a = way;
            p += Way(a) * Step;
            points.Add(p);
        }
        // Softened twice (each point toward its neighbours), so the steering leaves no corners.
        for (int pass = 0; pass < 2; pass++)
            for (int i = 1; i < points.Count - 1; i++)
                points[i] = points[i] * 0.5f + (points[i - 1] + points[i + 1]) * 0.25f;
        return new Trail(points, seed);
    }

    // Where the path is, a given way along it, and the way across it (to its left).
    private (Vector2 At, Vector2 Across) PointAt(float along)
    {
        along = Math.Clamp(along, 0f, _along[^1]);
        int i = Math.Max(0, Array.BinarySearch(_along, along) is int found && found >= 0 ? found : ~found - 1);
        i = Math.Min(i, _points.Count - 2);
        float t = (along - _along[i]) / MathF.Max(_along[i + 1] - _along[i], 1e-4f);
        var way = Vector2.Normalize(_points[i + 1] - _points[i]);
        return (Vector2.Lerp(_points[i], _points[i + 1], t), new Vector2(-way.Y, way.X));
    }

    /// <summary>
    /// How dark the ground is at (x, z) (the terrain's colour): 1 in the middle of the path, fading
    /// from half at its frayed edge to 0 over <see cref="FadeWidth"/>. Only the colour fades out so far:
    /// the grass grows by <see cref="Bare"/>.
    /// </summary>
    public float Wear(float x, float z) => Worn(x, z, true);

    /// <summary>How bare the ground is at (x, z): 1 in the middle of the path, 0 past its frayed edge (no fade).</summary>
    public float Bare(float x, float z) => Worn(x, z, false);

    private float Worn(float x, float z, bool faded)
    {
        var (distance, along) = Nearest(x, z);
        if (float.IsPositiveInfinity(distance)) return 0f;
        float half = HalfAt(along);
        float ragged = distance + Fray * (Noise2(x * 1.1f, z * 1.1f, _seed + 11) * 2f - 1f);
        float edge = half + 0.2f;
        float bare = Smooth(edge, half - 0.25f, ragged);
        if (!faded) return bare;
        // (The fade shrinks with the tapering ends, so they leave no smudge.)
        float fade = FadeStart * Math.Clamp(half / (HalfWidth - WidthWander), 0f, 1f) * Smooth(edge + FadeWidth, edge, ragged);
        return MathF.Max(bare, fade);
    }

    // Half the path's width a given way along it: it wanders, and the ends taper off into the
    // grass over a few metres.
    private float HalfAt(float along)
    {
        float half = HalfWidth + WidthWander * (ValueNoise(along * 0.05f, _seed + 7) * 2f - 1f);
        return half * Math.Clamp(along / 4f, 0f, 1f) * Math.Clamp((_along[^1] - along) / 4f, 0f, 1f);
    }

    /// <summary>How far (x, z) is from the line of the path (infinity far from it).</summary>
    public float Distance(float x, float z) => Nearest(x, z).Distance;

    private (float Distance, float Along) Nearest(float x, float z)
    {
        if (!_cells.TryGetValue((Cell(x), Cell(z)), out var segments)) return (float.PositiveInfinity, 0f);
        var q = new Vector2(x, z);
        float best = float.PositiveInfinity, along = 0f;
        foreach (int i in segments)
        {
            Vector2 a = _points[i], b = _points[i + 1], ab = b - a;
            float t = Math.Clamp(Vector2.Dot(q - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
            float d = Vector2.Distance(q, a + ab * t);
            if (d < best) (best, along) = (d, float.Lerp(_along[i], _along[i + 1], t));
        }
        return (best, along);
    }

    private static float Smooth(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Hash(int x, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    // Smooth 1D value noise in [0, 1].
    private static float ValueNoise(float x, int seed)
    {
        int i = (int)MathF.Floor(x);
        float f = x - i;
        f = f * f * (3f - 2f * f);
        return float.Lerp(Hash(i, 0, seed), Hash(i + 1, 0, seed), f);
    }

    // Smooth 2D value noise in [0, 1].
    private static float Noise2(float x, float z, int seed)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(z);
        float fx = x - i, fz = z - j;
        fx = fx * fx * (3f - 2f * fx);
        fz = fz * fz * (3f - 2f * fz);
        return float.Lerp(float.Lerp(Hash(i, j, seed), Hash(i + 1, j, seed), fx),
                          float.Lerp(Hash(i, j + 1, seed), Hash(i + 1, j + 1, seed), fx), fz);
    }
}
