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

    public Cobbled(IReadOnlyList<Way> ways, int seed, IReadOnlyList<Vector2>? walls = null)
    {
        _seed = seed;
        _walls = walls is { Count: > 2 } ? [.. walls] : [];
        (_wallsMin, _wallsMax) = _walls.Length == 0 ? (Vector2.Zero, Vector2.Zero) : (_walls.Aggregate(Vector2.Min), _walls.Aggregate(Vector2.Max));
        _strands = ways.Select((w, i) => Make(w, i)).ToArray();
        (_min, _max) = (_strands[0].Line[0], _strands[0].Line[0]);
        foreach (var s in _strands)
            foreach (var p in s.Line) (_min, _max) = (Vector2.Min(_min, p), Vector2.Max(_max, p));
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

    /// <summary>How bare the ground is at (x, z): 1 on it, 0 past its edge; and where it is paved, no grass among the stones.</summary>
    public float Bare(float x, float z) => MathF.Max(1f - Trail.Smooth(-0.3f, 0.15f, Past(x, z)),
        MathF.Max(Trail.Smooth(PavedBare - 0.12f, PavedBare + 0.12f, Paved(x, z)), Trail.Smooth(EarthBare - 0.08f, EarthBare + 0.08f, Earth(x, z))));

    // The paving inside the walls (3 November 2026, with a picture of a town paved in fans of setts, grass between its blocks: "all'interno
    // delle mura ci deve essere una sorta di pavimentazione in pietre, che si mischia alla texture dell'erba attuale"): how much of the ground is
    // paved, drawn by the terrain (TrailMap's blue, the setts in TerrainShaders), thinning out over PavedEdge metres from the walls; where it
    // thins the setts go one by one (the shader) and the grass grows among them, none where it is past PavedBare. Then ("troppo ordinato...
    // sembra che tu abbia creato una strada, io vorrei un effetto nello stile di come il pavimento si integra col terreno davanti il portone
    // dell'immagine... con quel misto di verde e marrone"): not along the lane but before the doors, out some PavedByDoor metres, ragged, and in
    // scattered patches; round it and here and there bare brown earth (Earth), the meadow between.
    private readonly Vector2[] _walls;
    private readonly Vector2 _wallsMin, _wallsMax;
    private const float PavedEdge = 2.5f, PavedBare = 0.55f, PavedShare = 0.3f, PavedByDoor = 6f, EarthBare = 0.5f, EarthShare = 0.3f;

    // How far inside the walls (x, z) is, fading in from them: 0 outside.
    private float Within(float x, float z)
    {
        if (_walls.Length == 0 || x < _wallsMin.X || x > _wallsMax.X || z < _wallsMin.Y || z > _wallsMax.Y) return 0f;
        var q = new Vector2(x, z);
        bool inside = false;
        float nearest = float.MaxValue;
        for (int i = 0, j = _walls.Length - 1; i < _walls.Length; j = i++)
        {
            Vector2 a = _walls[j], b = _walls[i];
            if ((a.Y > z) != (b.Y > z) && x < a.X + (z - a.Y) * (b.X - a.X) / (b.Y - a.Y)) inside = !inside;
            if (i == 0) continue; // (the closing side runs past the tower's front, where no wall stands)
            Vector2 ab = b - a;
            float t = Math.Clamp(Vector2.Dot(q - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
            nearest = MathF.Min(nearest, Vector2.Distance(q, a + ab * t));
        }
        return inside ? Trail.Smooth(0.4f, PavedEdge, nearest) : 0f;
    }

    /// <summary>How paved the ground is at (x, z), 0 to 1: inside the hamlet's walls.</summary>
    public float Paved(float x, float z)
    {
        float within = Within(x, z);
        return within <= 0f ? 0f : within * PavedHere(x, z);
    }
    private float PavedHere(float x, float z)
    {
        float n = 0.6f * Trail.Noise2(x * 0.13f, z * 0.13f, _seed + 31) + 0.4f * Trail.Noise2(x * 0.4f, z * 0.4f, _seed + 33);
        float patches = Trail.Smooth(1f - PavedShare - 0.12f, 1f - PavedShare + 0.12f, n);
        // (Before each door: every way starts at one.)
        float reach = PavedByDoor * (0.55f + 0.9f * Trail.Noise2(x * 0.45f, z * 0.45f, _seed + 35)), byDoor = 0f;
        foreach (var s in _strands) byDoor = MathF.Max(byDoor, 1f - Trail.Smooth(0.6f * reach, reach, Vector2.Distance(new(x, z), s.Line[0])));
        return MathF.Max(patches, byDoor);
    }

    /// <summary>How much bare brown earth there is at (x, z): round the paving and in patches of its own inside the walls (TrailMap's alpha:
    /// a brown of its own, mossy in places; the path's pale earth, darkened, read as yellow straw round the setts).</summary>
    public float Earth(float x, float z)
    {
        float within = Within(x, z);
        if (within <= 0f) return 0f;
        float paved = within * PavedHere(x, z), n = 0.65f * Trail.Noise2(x * 0.22f, z * 0.22f, _seed + 41) + 0.35f * Trail.Noise2(x * 0.7f, z * 0.7f, _seed + 43);
        float round = Trail.Smooth(0.04f, 0.35f, paved) * (0.45f + 0.55f * Trail.Noise2(x * 0.5f, z * 0.5f, _seed + 45));
        return within * MathF.Max(round, Trail.Smooth(1f - EarthShare - 0.1f, 1f - EarthShare + 0.1f, n));
    }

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
    public float Verge(float x, float z) => MathF.Min(float.Lerp(0.25f, 1f, Trail.Smooth(0.1f, 2.2f, Past(x, z))), 1f - 0.6f * Trail.Smooth(0.15f, PavedBare, MathF.Max(Paved(x, z), Earth(x, z))));
}
