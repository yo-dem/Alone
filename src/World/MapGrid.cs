using System.Numerics;

namespace Alone.World;

public readonly record struct MapGridPoint(int X, int Z, float Value);

public readonly record struct MapArea(Vector2 Min, Vector2 Max)
{
    public static MapArea Empty => new(new(float.PositiveInfinity), new(float.NegativeInfinity));
    public bool IsEmpty => Min.X > Max.X || Min.Y > Max.Y;
    public static MapArea Around(Vector2 at, float radius) => new(at - new Vector2(radius), at + new Vector2(radius));
    public MapArea Expand(float amount) => IsEmpty ? this : new(Min - new Vector2(amount), Max + new Vector2(amount));
    public MapArea Union(MapArea other) => new(Vector2.Min(Min, other.Min), Vector2.Max(Max, other.Max));
    public bool Contains(float x, float z) => x >= Min.X && x <= Max.X && z >= Min.Y && z <= Max.Y;
    public IEnumerable<(int X, int Z)> Cells(float size)
    {
        if (IsEmpty) yield break;
        for (int z = (int)MathF.Floor(Min.Y / size); z <= (int)MathF.Floor(Max.Y / size); z++)
        for (int x = (int)MathF.Floor(Min.X / size); x <= (int)MathF.Floor(Max.X / size); x++) yield return (x, z);
    }
}

/// <summary>Immutable sparse scalar grid. Commands copy only touched 16x16 blocks; history shares all others.</summary>
public sealed class MapGrid
{
    private const int Side = 16;
    private readonly Dictionary<(int X, int Z), float[]> _blocks;
    public float Spacing { get; }
    public bool Empty => _blocks.Count == 0;
    public bool Intersects(MapArea area) => !Empty && area.Cells(Side * Spacing).Any(k => _blocks.ContainsKey(k));
    public MapGrid(float spacing) : this(spacing, new()) { }
    private MapGrid(float spacing, Dictionary<(int X, int Z), float[]> blocks) => (Spacing, _blocks) = (spacing, blocks);
    private static int Chunk(int coordinate) => (int)MathF.Floor(coordinate / (float)Side);
    private static int Index(int x, int z) => (z - Chunk(z) * Side) * Side + x - Chunk(x) * Side;
    public float? At(int x, int z) => _blocks.TryGetValue((Chunk(x), Chunk(z)), out var block) && !float.IsNaN(block[Index(x, z)]) ? block[Index(x, z)] : null;

    public bool HasSample(float x, float z)
    {
        if (Empty) return false;
        int ix = (int)MathF.Floor(x / Spacing), iz = (int)MathF.Floor(z / Spacing);
        return At(ix, iz) is not null || At(ix + 1, iz) is not null || At(ix, iz + 1) is not null || At(ix + 1, iz + 1) is not null;
    }

    public float Sample(float x, float z, Func<float, float, float>? fallback = null, Func<float, float>? transform = null)
    {
        if (Empty) return fallback?.Invoke(x, z) ?? 0f;
        float gx = x / Spacing, gz = z / Spacing;
        int ix = (int)MathF.Floor(gx), iz = (int)MathF.Floor(gz);
        if (fallback is not null && !HasSample(x, z)) return fallback(x, z);
        float V(int dx, int dz) => At(ix + dx, iz + dz) is { } value ? transform?.Invoke(value) ?? value : fallback?.Invoke((ix + dx) * Spacing, (iz + dz) * Spacing) ?? 0f;
        return float.Lerp(float.Lerp(V(0, 0), V(1, 0), gx - ix), float.Lerp(V(0, 1), V(1, 1), gx - ix), gz - iz);
    }

    public MapGrid With(IEnumerable<MapGridPoint> changes)
    {
        var blocks = new Dictionary<(int, int), float[]>(_blocks);
        var copied = new HashSet<(int, int)>();
        bool changed = false;
        foreach (var p in changes)
        {
            if (At(p.X, p.Z) == p.Value) continue;
            changed = true;
            var key = (Chunk(p.X), Chunk(p.Z));
            if (copied.Add(key)) blocks[key] = blocks.TryGetValue(key, out var old) ? (float[])old.Clone() : Enumerable.Repeat(float.NaN, Side * Side).ToArray();
            blocks[key][Index(p.X, p.Z)] = p.Value;
        }
        return changed ? new MapGrid(Spacing, blocks) : this;
    }

    public IEnumerable<MapGridPoint> Points()
    {
        foreach (var (key, block) in _blocks)
        for (int i = 0; i < block.Length; i++)
            if (!float.IsNaN(block[i])) yield return new(key.X * Side + i % Side, key.Z * Side + i / Side, block[i]);
    }

    public MapArea Difference(MapGrid other)
    {
        if (ReferenceEquals(this, other)) return MapArea.Empty;
        var area = MapArea.Empty;
        foreach (var key in _blocks.Keys.Concat(other._blocks.Keys).Distinct())
            if (!_blocks.TryGetValue(key, out var a) || !other._blocks.TryGetValue(key, out var b) || !ReferenceEquals(a, b))
                area = area.Union(new(new Vector2(key.X, key.Z) * (Side * Spacing), new Vector2(key.X + 1, key.Z + 1) * (Side * Spacing)));
        return area;
    }
}
