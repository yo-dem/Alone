using System.Numerics;

namespace Alone.World;

/// <summary>
/// The lane of a hamlet (1 November 2026: "rendi il sentiero come una sorta di vialetto centrale e le varie case stanno ortogonalmente o
/// quasi a quello"): a nearly straight way out from the tower's door, and a short straight way from each house's door to it. Laid with flags
/// for a day and a half, then (2 November 2026: "non mi piacciono i ciottoli usati... rimuovi le pietre e lascia un sentiero un po' come
/// quello che abbiamo già creato e che collega le torri tra loro, solo più piccolo") a footpath like the world's, narrower: the ground worn
/// to the path's earth, its colour fading out past its edge, no grass on it and the meadow low beside it, read with the paths and the yards
/// by <see cref="Footpaths"/>. (The name stays from the flags.) Pure; from its ends and the seed.
/// </summary>
public sealed class Cobbled
{
    public const float FromDoor = 0.5f; // (where a way starts before a door)
    public const float LaneHalf = 1.1f, SpurHalf = 0.7f;
    private const float WidthWander = 0.15f, Fray = 0.3f, Lane = 0.5f, Wander = 0.45f, FadeOut = 5f;
    private const float FadeStart = 0.6f, FadeWidth = 0.9f, DarkShare = 1f; // (as the world's path, Trail: the earth's colour past the edge, from FadeStart of it to none)

    /// <summary>One way: from, to, its half width, whether it thins out at its end.</summary>
    public readonly record struct Way(Vector2 From, Vector2 To, float Half, bool Fades = false);
    private sealed record Strand(Vector2[] Line, float[] Along, float Half, bool Fades);
    private readonly Strand[] _strands;
    private readonly int _seed;
    private readonly Vector2 _min, _max;
    /// <summary>The line along the lane, the first of the ways.</summary>
    public IReadOnlyList<Vector2> Points => _strands[0].Line;

    public Cobbled(IReadOnlyList<Way> ways, int seed)
    {
        _seed = seed;
        _strands = ways.Select((w, i) => Make(w, i)).ToArray();
        (_min, _max) = (_strands[0].Line[0], _strands[0].Line[0]);
        foreach (var s in _strands)
            foreach (var p in s.Line) (_min, _max) = (Vector2.Min(_min, p), Vector2.Max(_max, p));
        _edgeStones = new Lazy<IReadOnlyList<EdgeStone>>(MakeEdgeStones);
    }

    // Stones along its edges (3 November 2026, the paving inside the walls given up: "lasciamo il sentiero, al limite aggiungiamo qualche sasso
    // ai bordi dei sentieri, maggiormente sugli angoli, sempre di dimensione diversa e non regolarmente spaziati"): on either side of every way,
    // a little past its edge, now close, now far apart, now and then a long gap; most small, a few bigger; and where a way from a door meets the
    // lane, a handful in each of the two corners, bigger. Drawn as the land's loose stones (Stones), which keep them off the paths and buildings.
    /// <summary>A stone by a way: where, about how big across, its own number (for its shape and turn).</summary>
    public readonly record struct EdgeStone(Vector2 At, float Size, int Key);
    private readonly Lazy<IReadOnlyList<EdgeStone>> _edgeStones;
    /// <summary>The stones along its edges, most in the corners where the ways meet.</summary>
    public IReadOnlyList<EdgeStone> EdgeStones => _edgeStones.Value;
    private const float StoneFromDoor = 1.5f, StoneKept = 0.6f;

    private IReadOnlyList<EdgeStone> MakeEdgeStones()
    {
        var stones = new List<EdgeStone>();
        int key = 0;
        for (int si = 0; si < _strands.Length; si++)
        {
            var s = _strands[si];
            float total = s.Along[^1];
            foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
            {
                for (float a = (si == 0 ? 1f : StoneFromDoor) + 1.5f * Hash(si, side < 0 ? 1 : 2, 51); a < total - 0.6f;)
                {
                    key++;
                    float R(int n) => Hash(key, n, _seed + 53);
                    var (p, way) = At(s, a);
                    float half = HalfAt(s, p, a);
                    if (half > 0.3f && R(0) < StoneKept)
                    {
                        var out_ = new Vector2(-way.Y, way.X) * side;
                        float size = R(1) < 0.15f ? 0.35f + 0.25f * R(2) : 0.12f + 0.25f * R(2) * R(2); // (8 to 50 cm at first: hardly seen)
                        stones.Add(new(p + out_ * (half + 0.12f + 0.4f * R(3) + size / 2f) + way * 0.3f * (R(4) - 0.5f), size, key));
                    }
                    a += R(5) < 0.15f ? 3f + 4f * R(6) : 0.4f + 1.8f * R(6) * R(6);
                }
            }
            // (The corners where a way from a door meets the lane: its end is on the lane's line.)
            if (si == 0) continue;
            Vector2 end = s.Line[^1], toward = Vector2.Normalize(end - s.Line[^2]), along = new(-toward.Y, toward.X);
            foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
            {
                var corner = end - toward * (LaneHalf + 0.25f) + along * side * (s.Half + 0.25f);
                int count = 3 + (int)(4f * Hash(si, side < 0 ? 3 : 4, 55));
                for (int i = 0; i < count; i++)
                {
                    key++;
                    float R(int n) => Hash(key, n, _seed + 57);
                    float size = i == 0 ? 0.4f + 0.3f * R(0) : 0.14f + 0.3f * R(0) * R(0);
                    // (Out of the corner, away from both ways: back along the way from the door and aside from it.)
                    var at = corner - toward * (0.1f + 0.9f * R(1)) + along * side * (0.1f + 0.9f * R(2)) + new Vector2(R(3) - 0.5f, R(4) - 0.5f) * 0.25f;
                    stones.Add(new(at, size, key));
                }
            }
        }
        return stones;
    }

    // The point `along` metres along a way, and the way it runs there.
    private static (Vector2 At, Vector2 Way) At(Strand s, float along)
    {
        int i = 1;
        while (i < s.Line.Length - 1 && s.Along[i] < along) i++;
        Vector2 a = s.Line[i - 1], b = s.Line[i];
        float t = Math.Clamp((along - s.Along[i - 1]) / MathF.Max(s.Along[i] - s.Along[i - 1], 1e-4f), 0f, 1f);
        return (Vector2.Lerp(a, b, t), Vector2.Normalize(b - a));
    }

    private static float Hash(int x, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return ((h ^ (h >> 13)) & 0xFFFF) / 65535f;
        }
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

    // How wide a way is here: its own, wandering, and thinning over its last metres if it fades.
    private float HalfAt(Strand s, Vector2 p, float along) =>
        (s.Half + WidthWander * (Trail.Noise2(p.X * 0.25f, p.Y * 0.25f, _seed + 9) * 2f - 1f)) * (s.Fades ? Math.Clamp((s.Along[^1] - along) / FadeOut, 0f, 1f) : 1f);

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
    public float Bare(float x, float z) => 1f - Trail.Smooth(-0.3f, 0.15f, Past(x, z));
    /// <summary>How much of the path's earth colours the ground: whole on it, fading past its edge as the world's path does.</summary>
    public float Wear(float x, float z)
    {
        float past = Past(x, z);
        if (past > 2f) return 0f;
        float fade = FadeWidth * (0.7f + 0.6f * Trail.Noise2(x * 0.15f, z * 0.15f, _seed + 17));
        return MathF.Max(1f - Trail.Smooth(-0.3f, 0.15f, past), FadeStart * (1f - Trail.Smooth(0.15f, 0.15f + fade, past))) * Patches(x, z);
    }
    // Patches inside where the ground keeps its own colour (2 November 2026: "il sentiero è molto regolare, ci devono essere dei punti interni
    // dove il colore è normale, quasi fossero delle chiazze"): 1 worn, toward 0 in a patch, some PatchShare of the ground, half a metre to two.
    private const float PatchShare = 0.3f;
    private float Patches(float x, float z)
    {
        float n = 0.65f * Trail.Noise2(x * 0.75f, z * 0.75f, _seed + 21) + 0.35f * Trail.Noise2(x * 1.9f, z * 1.9f, _seed + 23);
        return 1f - Trail.Smooth(1f - PatchShare - 0.08f, 1f - PatchShare + 0.08f, n);
    }
    /// <summary>How much of the yards' darker earth it has (2 November 2026, the pale path unseen among the yards and the hay: "va bene anche
    /// solo il colore più scuro"): whole on it, fading just past its edge.</summary>
    public float Dark(float x, float z) => DarkShare * (1f - Trail.Smooth(-0.2f, 0.5f, Past(x, z))) * Patches(x, z);
    /// <summary>How tall the meadow grows beside it, against its own height.</summary>
    public float Verge(float x, float z) => float.Lerp(0.25f, 1f, Trail.Smooth(0.1f, 2.2f, Past(x, z)));
}
