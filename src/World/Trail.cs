using System.Numerics;

namespace Alone.World;

/// <summary>
/// A footpath winding over the land (the first one, asked for on 15 October 2026 to try an idea
/// out: it starts a few metres before the start and goes nowhere in particular). It is a line of
/// points <see cref="Step"/> apart, laid from the seed: it wanders gently, steers round water and
/// steep ground and stops where it can go no further or after <see cref="Length"/>. Now and then it
/// forks: a branch leaves it, bows out a few metres and joins it again. <see cref="Bare"/> says how
/// much of the path is at a point (1 in its middle, fraying to 0 at its edges, its width changing
/// along it), <see cref="Wear"/> how much of its earth colours the ground (fading a little farther
/// out); on it the meadow grows shorter, flowers and trees keep off it. Pure and thread-safe once laid.
/// </summary>
public sealed class Trail
{
    public const float Step = 1.5f;      // metres between the points of the line
    public const float Length = 260f;    // the most it runs
    // Half its width, and how much that changes along it: slowly, and a little faster on top (the
    // user: "irregolare, a volte più largo a volte più stretto").
    private const float HalfWidth = 2.5f, WidthWander = 0.6f, WidthFlicker = 0.25f;
    private const float Fray = 0.3f;     // (how far the ragged edge strays in and out)
    // Past the edge the earth's colour fades into the land's over about FadeWidth metres (wider and
    // narrower by broad patches), from FadeStart of it to none.
    private const float FadeWidth = 1.2f, FadeStart = 0.6f;
    // Past the edge the meadow rises from short blades (VergeLow of its height) to its full height
    // over about VergeWidth metres (wider and narrower by patches).
    private const float VergeWidth = 2.5f, VergeLow = 0.12f;
    // The forks: every BranchEvery metres or so, in BranchChance of the places, a branch BranchLength
    // metres long (along the main path) that bows out BranchBow metres to one side and joins it again;
    // a little narrower than the main path (BranchWidth of it).
    private const float BranchEvery = 45f, BranchChance = 0.7f, BranchWidth = 0.75f;
    private const float BranchLengthMin = 30f, BranchLengthMax = 50f, BranchBowMin = 8f, BranchBowMax = 13f, BranchBowLeast = 6.5f;
    private const float GoalDrift = 0.9f;
    private const float Lookahead = 7f;  // (metres: how far ahead water and steep ground are felt)
    private const float CellSize = 8f;   // (the grid that finds the stretches near a point)

    private readonly List<Vector2> _points;    // the main path, then each branch
    private readonly int _mainCount;           // how many of them are the main path's
    private readonly float[] _along;           // metres along the main path to each point (a branch's: to the main path's point it stands by)
    private readonly float[] _width;           // how wide at each point, against the main path
    private readonly float _total;             // the main path's length
    private readonly List<IReadOnlyList<Vector2>> _strands = new();
    private readonly Dictionary<(int X, int Z), List<int>> _cells = new(); // the segments (by their first point) crossing each cell
    private readonly int _seed;
    private readonly float _scale;             // how wide this path is, against the usual (1)
    private readonly bool _taperStart, _taperEnd; // whether each end fades into the grass (not for a path that joins others)
    private readonly bool _fadeStart, _fadeEnd; // whether each end fades out over FadeOutLength (a path of the network, and the introductory one at its end)
    private const float FadeOutLength = 80f;

    /// <summary>How wide the path is, against the usual (1).</summary>
    public float Width => _scale;
    /// <summary>Whether a path to a joining point got there (false: it was stopped by what it must keep off).</summary>
    public bool Reached { get; init; } = true;
    /// <summary>The main path's line.</summary>
    public IReadOnlyList<Vector2> Points { get; }
    /// <summary>The main path's line, then each branch's (each starting and ending on the main path).</summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> Strands => _strands;
    /// <summary>The corners of a box round the whole path and its edges.</summary>
    public Vector2 Min { get; }
    public Vector2 Max { get; }

    private Trail(List<Vector2> main, List<(List<Vector2> Points, List<float> Along)> branches, int seed, float scale, bool taperStart, bool taperEnd, bool fadeEnd = false, bool fadeStart = false)
    {
        _seed = seed;
        _scale = scale;
        _taperStart = taperStart; _taperEnd = taperEnd;
        _fadeEnd = fadeEnd; _fadeStart = fadeStart;
        Points = main;
        _points = new List<Vector2>(main);
        _mainCount = main.Count;
        var along = new List<float> { 0f };
        for (int i = 1; i < main.Count; i++) along.Add(along[^1] + Vector2.Distance(main[i - 1], main[i]));
        _total = along[^1];
        var width = Enumerable.Repeat(1f, main.Count).ToList();
        var starts = new List<int>(); // the segments, by their first point
        for (int i = 0; i + 1 < main.Count; i++) starts.Add(i);
        _strands.Add(main);
        foreach (var (points, alongs) in branches)
        {
            int first = _points.Count;
            _points.AddRange(points);
            along.AddRange(alongs);
            // (Narrower, but as wide as the main path where it leaves and joins it.)
            for (int k = 0; k < points.Count; k++)
                width.Add(float.Lerp(1f, BranchWidth, Smooth(0f, 0.25f, MathF.Min(k, points.Count - 1 - k) / (float)(points.Count - 1))));
            for (int k = 0; k + 1 < points.Count; k++) starts.Add(first + k);
            _strands.Add(points);
        }
        _along = along.ToArray();
        _width = width.ToArray();
        float reach = (HalfWidth + WidthWander + WidthFlicker) * scale + Fray + FadeWidth * 1.3f + 1f;
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (int i in starts)
        {
            var a = _points[i];
            var b = _points[i + 1];
            min = Vector2.Min(min, Vector2.Min(a, b));
            max = Vector2.Max(max, Vector2.Max(a, b));
            int x0 = Cell(MathF.Min(a.X, b.X) - reach), x1 = Cell(MathF.Max(a.X, b.X) + reach);
            int z0 = Cell(MathF.Min(a.Y, b.Y) - reach), z1 = Cell(MathF.Max(a.Y, b.Y) + reach);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (!_cells.TryGetValue((x, z), out var list)) _cells[(x, z)] = list = new List<int>();
                list.Add(i);
            }
        }
        Min = min - new Vector2(reach);
        Max = max + new Vector2(reach);
    }

    private static int Cell(float v) => (int)MathF.Floor(v / CellSize);

    /// <summary>
    /// The path carried on at both ends, keeping its forks: from its end to <paramref name="endJoint"/>, and back
    /// from its start to <paramref name="startJoint"/> (with no joining point, out into the open beyond that end).
    /// Both ends then fade out into the ground over FadeOutLength, so it never stops short anywhere.
    /// </summary>
    public Trail Extended(TerrainField terrain, Vector2? startJoint, Vector2? endJoint, Func<Vector2, bool> passable, int seed)
    {
        var main = _points.Take(_mainCount).ToList();
        var ahead = Carry(terrain, main[^1], main[^1] - main[^2], endJoint, passable, seed);
        var behind = Carry(terrain, main[0], main[0] - main[1], startJoint, passable, seed + 1);
        // (What is carried on behind runs outward from the start: reversed, it comes first.)
        var points = behind.Points.Skip(1).Reverse().Concat(main).Concat(ahead.Points.Skip(1)).ToList();
        // The forks keep their places on the path, which now begins that much farther back.
        float before = 0f;
        for (int i = 1; i < behind.Points.Count; i++) before += Vector2.Distance(behind.Points[i], behind.Points[i - 1]);
        var branches = AllBranches().Select(b => (b.Points, b.Along.Select(a => a + before).ToList())).ToList();
        return new Trail(points, branches, _seed, _scale, taperStart: false, taperEnd: false, fadeEnd: true, fadeStart: true)
            { Reached = ahead.Reached && behind.Reached };
    }

    // A path from one end of this one outward: to a joining point, or with none, straight on out into the open.
    private Trail Carry(TerrainField terrain, Vector2 from, Vector2 outward, Vector2? joint, Func<Vector2, bool> passable, int seed)
    {
        float heading = MathF.Atan2(outward.Y, outward.X);
        var way = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        return joint is { } to
            ? Lay(terrain, from, heading, seed, Vector2.Distance(from, to) * 1.6f + 40f, 0.25f, _scale, to, passable, 1f, reachesJoint: true)
            : Lay(terrain, from, heading, seed, FadeOutLength, 0f, _scale, from + way * FadeOutLength, passable, 1f, reachesJoint: false);
    }

    // The forks, each with its points and the metres along the main path to each.
    private List<(List<Vector2> Points, List<float> Along)> AllBranches()
    {
        var branches = new List<(List<Vector2> Points, List<float> Along)>();
        int offset = _mainCount;
        foreach (var strand in _strands.Skip(1))
        {
            branches.Add((strand.ToList(), _along.Skip(offset).Take(strand.Count).ToList()));
            offset += strand.Count;
        }
        return branches;
    }

    /// <summary>Ends at a destination, retaining only forks that rejoin before it.</summary>
    internal Trail EndAt(int index)
    {
        var branches = new List<(List<Vector2>, List<float>)>();
        int offset = _mainCount;
        foreach (var strand in _strands.Skip(1))
        {
            if (_along[offset + strand.Count - 1] <= _along[index])
                branches.Add((strand.ToList(), _along.Skip(offset).Take(strand.Count).ToList()));
            offset += strand.Count;
        }
        return new Trail(_points.Take(index + 1).ToList(), branches, _seed, _scale, _taperStart, _taperEnd);
    }

    /// <summary>
    /// Lays the path from <paramref name="start"/>, setting off along <paramref name="heading"/>
    /// (radians, as the player's yaw), or the nearest way to it that is dry and gentle.
    /// </summary>
    // The ways a path to a joining point may turn from its aim, the nearest first.
    private static readonly float[] JoiningTurns = [0f, 0.1f, -0.1f, 0.2f, -0.2f, 0.35f, -0.35f, 0.5f, -0.5f, 0.7f, -0.7f, 0.9f, -0.9f, 1.2f, -1.2f, 1.5f, -1.5f, 1.9f, -1.9f, 2.4f, -2.4f];
    // The most a path to a joining point turns from one step to the next (radians, about 115 degrees).
    private const float MostBend = 2f;

    /// <param name="passable">Where a path to a joining point may go (null: anywhere). It never steps onto ground that is not passable.</param>
    public static Trail Lay(TerrainField terrain, Vector2 start, float heading, int seed, float length = Length, float drift = GoalDrift, float scale = 1f, Vector2? joining = null, Func<Vector2, bool>? passable = null, float bowScale = 1f, bool reachesJoint = true)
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
        bool stopped = false;
        bool Ok(Vector2 q) => passable is null || passable(q);
        // Where the path has already been (its 6 m squares, but for its last few steps): a path to a joining point
        // never goes back over its own track, nor round in a ring onto it.
        var visited = new HashSet<(int X, int Z)>();
        static (int, int) Square(Vector2 q) => ((int)MathF.Floor(q.X / 6f), (int)MathF.Floor(q.Y / 6f));
        bool Clear(Vector2 from, float angle)
        {
            for (float d = Step; d <= Lookahead; d += Step)
            {
                var q = from + Way(angle) * d;
                if (!Ok(q) || visited.Contains(Square(q))) return false;
            }
            return true;
        }
        for (int i = 0; i * Step < length; i++)
        {
            if (joining is { } end)
            {
                // A path to a joining point bows gently out of the straight line (by a seeded amount, and
                // a little wobble of its own), straight at the point at both ends. It runs over water and
                // steep ground alike: it may go under a lake or into a wood, but it never stops short.
                var toEnd = end - p;
                if (toEnd.Length() < Step * 1.5f) break;
                float frac = Math.Clamp(Vector2.Dot(p - start, end - start) / MathF.Max(1f, Vector2.Dot(end - start, end - start)), 0f, 1f);
                float swell = MathF.Sin(MathF.PI * frac);
                var side = new Vector2(-(end.Y - start.Y), end.X - start.X);
                side = side.LengthSquared() > 1e-4f ? Vector2.Normalize(side) : Vector2.Zero;
                float bow = Vector2.Distance(start, end) * 0.12f * (ValueNoise(0.5f, seed + 5) * 2f - 1f) * bowScale;
                float wobble = (ValueNoise(i * 0.04f, seed + 9) - 0.5f) * 0.1f * Vector2.Distance(start, end);
                var aim = end + side * (bow + wobble) * swell;
                var toAim = aim - p;
                // The nearest way to the aim that is clear of what it must keep off (water, bare rock, a
                // lake's shore) for the next few metres; none clear: the path stops here, unfinished.
                float wanted = MathF.Atan2(toAim.Y, toAim.X);
                float? clear = null;
                // (Never nearly straight back over its last step, MostBend at most: blocked, it used to go to
                // and fro over its last steps, which are left free, until they were not, 1,700 times round the
                // start; the skeletons walking it stood on the spot.)
                foreach (float turn in JoiningTurns)
                    if (MathF.Abs(MathF.IEEERemainder(wanted + turn - a, MathF.Tau)) <= MostBend && Clear(p, wanted + turn)) { clear = wanted + turn; break; }
                if (clear is not { } clearWay) { stopped = true; break; }
                a = clearWay;
                p += Way(a) * Step;
                points.Add(p);
                if (points.Count > 12) visited.Add(Square(points[^12])); // (the last steps stay free, or it could not go on)
                continue;
            }
            // A gentle wander round a way that itself drifts slowly (GoalDrift radians at most to
            // either side): the path bends this way and that, but never winds back on itself (left
            // to wander freely, the first one went round in a ring).
            float goal = heading + (ValueNoise(i * 0.012f, seed + 3) * 2f - 1f) * drift;
            a += MathF.IEEERemainder(goal - a, MathF.Tau) * 0.06f + (ValueNoise(i * 0.05f, seed) - 0.5f) * 0.1f;
            float? chosen = null;
            foreach (float t in turns)
                if (Open(p, a + t)) { chosen = a + t; break; }
            if (chosen is not { } way) break;
            a = way;
            p += Way(a) * Step;
            points.Add(p);
        }
        if (joining is { } joined && !stopped)
        {
            // Joined only from close by: a path that ran out of length short of its point must not be drawn
            // straight across what lies between (a lake, say) to reach it.
            if (reachesJoint && Ok(joined) && Vector2.Distance(points[^1], joined) <= Step * 2f) points.Add(joined);
            else stopped = true; // it fades out before the ground gives out, or before the point
        }
        // Softened twice (each point toward its neighbours), so the steering leaves no corners.
        for (int pass = 0; pass < (joining is null ? 2 : 0); pass++) // (a path to a joining point is smooth already, and must not be moved onto the shore)
            for (int i = 1; i < points.Count - 1; i++)
                points[i] = points[i] * 0.5f + (points[i - 1] + points[i + 1]) * 0.25f;

        // The forks: a branch leaves the main path at one point and joins it again at another,
        // bowing out to one side between (a half sine, so it leaves and joins gently); dropped if any
        // of it would cross water or steep ground.
        var branches = new List<(List<Vector2>, List<float>)>();
        int every = (int)(BranchEvery / Step);
        for (int k = 1; joining is null; k++)
        {
            float R(int n) => Hash(k, n, seed + 71);
            int from = k * every + (int)((R(0) - 0.5f) * every * 0.5f);
            int span = (int)(float.Lerp(BranchLengthMin, BranchLengthMax, R(1)) / Step);
            if (from + span >= points.Count - 4) break;
            if (R(2) > BranchChance) continue;
            // Its side and bow from the seed; where that would cross water or steep ground, the other
            // side, then smaller bows (down to BranchBowLeast), before giving it up.
            float side = R(4) < 0.5f ? -1f : 1f;
            float wide = float.Lerp(BranchBowMin, BranchBowMax, R(3));
            foreach (float tryBow in (ReadOnlySpan<float>)[wide * side, -wide * side, wide * 0.75f * side, -wide * 0.75f * side, BranchBowLeast * side, -BranchBowLeast * side])
            {
                var branch = new List<Vector2>();
                var alongs = new List<float>();
                bool open = true;
                for (int j = 0; j <= span && open; j++)
                {
                    int i = from + j;
                    var way = Vector2.Normalize(points[Math.Min(i + 1, points.Count - 1)] - points[Math.Max(i - 1, 0)]);
                    float t = j / (float)span;
                    // (A little wobble of its own, so it is not a copy of the main path.)
                    float wobble = (ValueNoise(j * 0.15f, seed + 73 + k) - 0.5f) * 1.5f * MathF.Sin(MathF.PI * t);
                    var q = points[i] + new Vector2(-way.Y, way.X) * (tryBow * MathF.Sin(MathF.PI * t) + wobble);
                    open = Walkable(q);
                    branch.Add(q);
                    alongs.Add(i * Step);
                }
                if (!open) continue;
                branches.Add((branch, alongs));
                break;
            }
        }
        return new Trail(points, branches, seed, scale, taperStart: joining is null, taperEnd: joining is null, fadeEnd: true, fadeStart: true) { Reached = !stopped };
    }

    /// <summary>How much of the path's earth colours the ground at (x, z): 1 in its middle, fading from <see cref="FadeStart"/> at its edge to 0 over about <see cref="FadeWidth"/>.</summary>
    public float Wear(float x, float z)
    {
        var (bare, border) = BareAndBorder(x, z);
        return MathF.Max(bare, FadeStart * border);
    }

    /// <summary>How much of the path is at (x, z): 1 in its middle, 0 past its frayed edge.</summary>
    public float Bare(float x, float z) => BareAndBorder(x, z).Bare;

    /// <summary>How far into the fade past its edge (x, z) is: 1 at the edge, 0 outward and on the path itself.</summary>
    public float Border(float x, float z)
    {
        var (bare, border) = BareAndBorder(x, z);
        return border * (1f - bare);
    }

    /// <summary>How tall the meadow grows at (x, z), against its own height: <see cref="VergeLow"/> right at the path's edge, rising to 1 about <see cref="VergeWidth"/> farther out.</summary>
    public float Verge(float x, float z)
    {
        var (distance, along, width) = Nearest(x, z);
        if (float.IsPositiveInfinity(distance)) return 1f;
        float half = HalfAt(along) * width;
        float ragged = distance + Fray * (Noise2(x * 0.9f, z * 0.9f, _seed + 11) * 2f - 1f);
        float edge = half + 0.15f;
        float rise = VergeWidth * (0.7f + 0.6f * Noise2(x * 0.15f, z * 0.15f, _seed + 19));
        // (Where the ends taper away the verge shrinks with them, so they leave no short patch.)
        float t = Math.Clamp((ragged - edge) / (rise * Math.Clamp(half / ((HalfWidth - WidthWander) * _scale), 0.05f, 1f)), 0f, 1f);
        return float.Lerp(VergeLow, 1f, t * t * (3f - 2f * t));
    }

    private (float Bare, float Border) BareAndBorder(float x, float z)
    {
        var (distance, along, width) = Nearest(x, z);
        if (float.IsPositiveInfinity(distance)) return (0f, 0f);
        float half = HalfAt(along) * width;
        float ragged = distance + Fray * (Noise2(x * 0.9f, z * 0.9f, _seed + 11) * 2f - 1f);
        float edge = half + 0.15f;
        // (The fade shrinks with the tapering ends, so they leave no smudge.)
        float fade = FadeWidth * (0.7f + 0.6f * Noise2(x * 0.15f, z * 0.15f, _seed + 17));
        float border = Math.Clamp(half / ((HalfWidth - WidthWander) * _scale), 0f, 1f) * Smooth(edge + fade, edge, ragged);
        // Where the path has thinned out (its fading ends) the wear thins with it, to nothing.
        float present = EndsAt(along);
        return (Smooth(edge, half - 0.3f, ragged) * present, border * present);
    }

    // Half the main path's width a given way along it: it wanders slowly and flickers a little,
    // and the ends taper off into the grass over a few metres.
    private float HalfAt(float along)
    {
        float half = (HalfWidth + WidthWander * (ValueNoise(along * 0.06f, _seed + 7) * 2f - 1f)
                               + WidthFlicker * (ValueNoise(along * 0.3f, _seed + 9) * 2f - 1f)) * _scale;
        return half * EndsAt(along);
    }

    // How much of the width an end keeps at a given way along: each end tapers into the grass, unless it joins
    // another path (then it keeps its full width), and a path that could not reach its joining point, or the
    // introductory one at its end, fades out over its last FadeOutLength metres, into the ground.
    private float EndsAt(float along)
    {
        float start = _taperStart ? Math.Clamp(along / 4f, 0f, 1f) : 1f;
        if (_fadeStart) start *= Smooth(0f, 1f, Math.Clamp(along / FadeOutLength, 0f, 1f));
        float end = _taperEnd ? Math.Clamp((_total - along) / 4f, 0f, 1f) : 1f;
        if (_fadeEnd) end *= Smooth(0f, 1f, Math.Clamp((_total - along) / FadeOutLength, 0f, 1f));
        return start * end;
    }

    /// <summary>How far (x, z) is from the line of the path (infinity far from it).</summary>
    public float Distance(float x, float z) => Nearest(x, z).Distance;

    // The nearest point of the path's lines (main or branch): how far, how far along, how wide there.
    private (float Distance, float Along, float Width) Nearest(float x, float z)
    {
        if (!_cells.TryGetValue((Cell(x), Cell(z)), out var segments)) return (float.PositiveInfinity, 0f, 1f);
        var q = new Vector2(x, z);
        float best = float.PositiveInfinity, along = 0f, width = 1f;
        foreach (int i in segments)
        {
            Vector2 a = _points[i], b = _points[i + 1], ab = b - a;
            float t = Math.Clamp(Vector2.Dot(q - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
            float d = Vector2.Distance(q, a + ab * t);
            if (d < best) (best, along, width) = (d, float.Lerp(_along[i], _along[i + 1], t), float.Lerp(_width[i], _width[i + 1], t));
        }
        return (best, along, width);
    }

    internal static float Smooth(float edge0, float edge1, float x)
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
    internal static float Noise2(float x, float z, int seed)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(z);
        float fx = x - i, fz = z - j;
        fx = fx * fx * (3f - 2f * fx);
        fz = fz * fz * (3f - 2f * fz);
        return float.Lerp(float.Lerp(Hash(i, j, seed), Hash(i + 1, j, seed), fx),
                          float.Lerp(Hash(i, j + 1, seed), Hash(i + 1, j + 1, seed), fx), fz);
    }
}
