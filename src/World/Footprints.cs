using System.Numerics;

namespace Alone.World;

/// <summary>
/// Footprints in the snow (24 October 2026, the user's wish: "sulla neve lasciamo delle impronte per un
/// po'. Sia noi che gli animali"). Whoever walks (<see cref="Walk"/>: the player, the pigs, the rabbits)
/// leaves a print every stride, one foot then the other, StrideFor its pace, Gap aside of its middle;
/// none in the air. A print stays <see cref="Lifetime"/> seconds, fading over the last <see cref="Fading"/>;
/// past <see cref="Most"/> the oldest go first. Where snow may lie (<see cref="SnowyAt"/>: a broad guess,
/// the snowy lands, fallen snow, the peaks) they are kept; the drawing shows them only where snow is
/// seen (FootprintRenderer, by the shaders' own snowCover). Not saved.
/// </summary>
public sealed class Footprints
{
    public enum Kind { Boot, Hoof, Paw }

    /// <summary>A print: where (on the ground), the way the foot pointed (radians, as atan2(z, x)), its size (metres), the ground's normal there, and how long ago.</summary>
    public readonly record struct Print(Vector3 Position, float Heading, float Length, float Width, Kind Kind, Vector3 Normal, float Age);

    public const float Lifetime = 90f, Fading = 30f;
    public const int Most = 1500;
    private const float ForgetAfter = 5f; // (seconds unseen: a walker gone, its stride forgotten)

    private readonly List<Print> _prints = new();
    private sealed class Walker { public Vector3 Last; public float Travelled; public bool Left; public float Seen; }
    private readonly Dictionary<int, Walker> _walkers = new();
    private float _time;

    /// <summary>Whether snow may lie at a point (the host says how: the lands, the weather, the heights).</summary>
    public Func<Vector3, bool>? SnowyAt { get; set; }
    /// <summary>The ground's normal at (x, z), to lay a print on a slope.</summary>
    public Func<float, float, Vector3>? NormalAt { get; set; }

    public IReadOnlyList<Print> All => _prints;

    /// <summary>
    /// <paramref name="who"/> (any number of its own) has its feet at <paramref name="feet"/>, facing
    /// <paramref name="heading"/>: a print every <paramref name="stride"/> metres walked on the ground,
    /// <paramref name="gap"/> aside, left and right in turn, <paramref name="length"/> by <paramref name="width"/>.
    /// </summary>
    public void Walk(int who, Vector3 feet, float heading, float stride, float gap, Kind kind, float length, float width, bool grounded)
    {
        if (!_walkers.TryGetValue(who, out var w)) _walkers[who] = w = new Walker { Last = feet };
        w.Seen = _time;
        if (!grounded) { w.Last = feet; return; }
        var moved = new Vector2(feet.X - w.Last.X, feet.Z - w.Last.Z).Length();
        w.Last = feet;
        if (moved > 3f) { w.Travelled = 0f; return; } // (a jump of place: respawned, carried off)
        w.Travelled += moved;
        if (w.Travelled < stride) return;
        w.Travelled -= stride;
        w.Left = !w.Left;
        if (SnowyAt?.Invoke(feet) != true) return;
        var side = new Vector3(-MathF.Sin(heading), 0f, MathF.Cos(heading)) * (w.Left ? -gap : gap);
        var at = feet + side;
        if (_prints.Count >= Most) _prints.RemoveAt(0);
        _prints.Add(new Print(at, heading, length, width, kind, NormalAt?.Invoke(at.X, at.Z) ?? Vector3.UnitY, 0f));
    }

    public void Update(float dt)
    {
        _time += dt;
        int gone = 0;
        for (int i = 0; i < _prints.Count; i++)
        {
            var p = _prints[i] with { Age = _prints[i].Age + dt };
            _prints[i] = p;
            if (p.Age >= Lifetime) gone = i + 1; // (the oldest come first)
        }
        if (gone > 0) _prints.RemoveRange(0, gone);
        foreach (var (who, w) in _walkers)
            if (_time - w.Seen > ForgetAfter) _walkers.Remove(who);
    }

    /// <summary>How plain a print still is, 1 when new to 0 at the end of its life.</summary>
    public static float Fresh(in Print p) => Math.Clamp((Lifetime - p.Age) / Fading, 0f, 1f);

    public void Clear()
    {
        _prints.Clear();
        _walkers.Clear();
    }
}
