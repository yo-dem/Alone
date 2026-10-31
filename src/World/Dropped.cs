using System.Numerics;

namespace Alone.World;

/// <summary>A heap thrown out of the bag: what, how many, where (for the save).</summary>
public readonly record struct DroppedSave(Item Item, int Count, float X, float Y, float Z);

/// <summary>
/// What the player threw out of the bag (25 October 2026: "falli cadere a terra davanti ma abbastanza
/// lontani da non rientrare al volo nell'inventario"): each heap flies in an arc to land
/// <see cref="ThrowDistance"/> in front of the feet, beyond the reach that gathers it, and lies there,
/// turning slowly as the fruit under the trees, until walked over (<see cref="Gather"/>) once it has
/// lain <see cref="SettleSeconds"/>. A tool is never thrown (<see cref="Belongings.Throw"/>).
/// </summary>
public sealed class Dropped
{
    public const float ThrowDistance = 2.4f, FlightSeconds = 0.5f, SettleSeconds = 0.6f;
    private const float Size = 0.3f; // (as the fruit on the ground)

    private struct Heap
    {
        public Item Item;
        public int Count;
        public Vector3 Position, Velocity;
        public float Lain; // (seconds on the ground; -1 while flying)
        public float Turn;
    }

    private readonly List<Heap> _heaps = new();

    public int Count => _heaps.Count;

    /// <summary>A heap thrown from the hands (<paramref name="from"/>) toward <paramref name="forward"/>, landing about <see cref="ThrowDistance"/> from <paramref name="feet"/>.</summary>
    public void Throw(Slot thrown, Vector3 feet, Vector3 from, Vector3 forward, TerrainField terrain)
    {
        if (thrown.Empty) return;
        forward = new Vector3(forward.X, 0f, forward.Z);
        forward = forward.LengthSquared() > 1e-6f ? Vector3.Normalize(forward) : Vector3.UnitZ;
        var to = feet + forward * ThrowDistance;
        to.Y = terrain.Height(to.X, to.Z) + Size / 2;
        float t = FlightSeconds;
        var velocity = (to - from) / t + Vector3.UnitY * (0.5f * Debris.Gravity * t);
        _heaps.Add(new Heap { Item = thrown.Item, Count = thrown.Count, Position = from, Velocity = velocity, Lain = -1f, Turn = _heaps.Count * 1.7f });
    }

    /// <summary>What was broken falls about where it stood: little heaps of the thing, in cubes, gathered by walking over them (31 October 2026, the cubes of wood).</summary>
    public void Spill(Item item, int count, Vector3 foot, float height)
    {
        int heaps = Math.Clamp(count, 1, SpillMost);
        for (int k = 0; k < heaps; k++)
        {
            float a = (_heaps.Count + k) * 2.4f, flung = 0.7f + 0.5f * MathF.Abs(MathF.Sin(a * 3.1f));
            var outward = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            int share = count / heaps + (k < count % heaps ? 1 : 0);
            _heaps.Add(new Heap { Item = item, Count = share, Position = foot + Vector3.UnitY * height + outward * 0.15f, Velocity = outward * flung + Vector3.UnitY * 3f, Lain = -1f, Turn = a });
        }
    }
    private const int SpillMost = 8;

    public void Update(float dt, Ground ground)
    {
        for (int i = 0; i < _heaps.Count; i++)
        {
            var h = _heaps[i];
            if (h.Lain < 0f)
            {
                Debris.Fall(ref h.Position, ref h.Velocity, Size, ground, dt, out bool landed);
                if (landed) (h.Lain, h.Velocity) = (0f, Vector3.Zero); // (a heap lands with a thud: no bounce, no roll)
            }
            else h.Lain += dt;
            _heaps[i] = h;
        }
    }

    /// <summary>
    /// Heaps lying within <paramref name="reach"/> of the feet go to <paramref name="things"/>, as much
    /// as there is room for (the rest stays). Whether anything was taken.
    /// </summary>
    public bool Gather(Vector3 feet, float reach, Belongings things)
    {
        bool taken = false;
        for (int i = _heaps.Count - 1; i >= 0; i--)
        {
            var h = _heaps[i];
            var d = h.Position - feet;
            if (h.Lain < SettleSeconds || d.X * d.X + d.Z * d.Z > reach * reach || MathF.Abs(d.Y) > 1.5f) continue;
            int left = things.Add(h.Item, h.Count);
            if (left == h.Count) continue;
            taken = true;
            if (left == 0) _heaps.RemoveAt(i);
            else _heaps[i] = h with { Count = left };
        }
        return taken;
    }

    /// <summary>What to draw: each heap as its thing's cube model, turning (a heap of several, a few side by side).</summary>
    /// <summary>The cube of wood in the hand, while it is held: where, how turned, how big.</summary>
    public (Vector3 At, Quaternion Turn, float Size)? Held { get; set; }

    public void Collect(List<DebrisCube> into, float time)
    {
        if (Held is { } held) into.Add(new DebrisCube(Debris.ModelOf(Resource.Wood), held.At, held.Turn, held.Size, Vector3.One));
        foreach (var h in _heaps)
        {
            if (ModelOf(h.Item) is not { } model) continue;
            int shown = h.Count >= 10 ? 3 : h.Count >= 2 ? 2 : 1;
            for (int k = 0; k < shown; k++)
            {
                float a = h.Turn + k * MathF.Tau / shown;
                var offset = shown == 1 ? Vector3.Zero : new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * Size * 0.55f;
                float bob = h.Lain < 0f ? 0f : 0.025f * MathF.Sin(time * 2f + h.Turn + k);
                into.Add(new DebrisCube(model, h.Position + offset + Vector3.UnitY * bob, Quaternion.CreateFromYawPitchRoll(h.Turn + k + time * 0.6f, 0f, 0f), Size, Vector3.One));
            }
        }
    }

    private static int? ModelOf(Item item) => item switch { Item.Apple => Debris.ModelOf(Resource.Fruit), Item.Wood => Debris.ModelOf(Resource.Wood), _ => null };

    public List<DroppedSave> Save() => _heaps.Select(h => new DroppedSave(h.Item, h.Count, h.Position.X, h.Position.Y, h.Position.Z)).ToList();

    /// <summary>What was saved: lying where it lay.</summary>
    public void Load(IEnumerable<DroppedSave>? saved)
    {
        _heaps.Clear();
        foreach (var d in saved ?? [])
            if (d.Count > 0 && Enum.IsDefined(d.Item) && d.Item != Item.None)
                _heaps.Add(new Heap { Item = d.Item, Count = Math.Min(d.Count, Belongings.StackOf(d.Item)), Position = new(d.X, d.Y, d.Z), Lain = SettleSeconds, Turn = _heaps.Count * 1.7f });
    }
}
