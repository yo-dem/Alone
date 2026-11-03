namespace Alone.World;

/// <summary>The natural path, the procedural trails of the antiquities and the yards round the buildings (<see cref="Building.YardWear"/>), read as one: shared by grass, plants and terrain.</summary>
public sealed class Footpaths
{
    private readonly Trail _natural;
    private readonly AncientWorld? _ancient;
    private readonly Func<float, float, float> _wear, _bare, _verge;
    /// <summary>The buildings whose yards count (set once they are placed: before, the paths alone).</summary>
    public IReadOnlyList<Building> Buildings { get; set; } = [];
    /// <summary>The buildings of the world about (x, z) whose yards count too, if any (<see cref="TowerField.BuildingsAt"/>).</summary>
    public Func<float, float, IReadOnlyList<Building>?>? Nearby { get; set; }
    /// <summary>The lane of the buildings of the world about (x, z), if any.</summary>
    public Func<float, float, Cobbled?>? NearbyWalk { get; set; }
    /// <summary>The way of cobbles between two doors, if any.</summary>
    public Cobbled? Walk { get; set; }
    public Footpaths(Trail natural, AncientWorld? ancient = null)
    {
        _natural = natural;
        _ancient = ancient;
        _wear = (x, z) => MathF.Max(MathF.Max(natural.Wear(x, z), ancient?.Wear(x, z) ?? 0f), MathF.Max(MathF.Max(Walk?.Wear(x, z) ?? 0f, NearbyWalk?.Invoke(x, z)?.Wear(x, z) ?? 0f), Yards(x, z, static (b, x, z) => b.YardWear(x, z), 0f, MathF.Max)));
        _bare = (x, z) => MathF.Max(MathF.Max(natural.Bare(x, z), ancient?.Bare(x, z) ?? 0f), MathF.Max(MathF.Max(Walk?.Bare(x, z) ?? 0f, NearbyWalk?.Invoke(x, z)?.Bare(x, z) ?? 0f), Yards(x, z, static (b, x, z) => b.YardBare(x, z), 0f, MathF.Max)));
        _verge = (x, z) => MathF.Min(MathF.Min(natural.Verge(x, z), ancient?.Verge(x, z) ?? 1f), MathF.Min(MathF.Min(Walk?.Verge(x, z) ?? 1f, NearbyWalk?.Invoke(x, z)?.Verge(x, z) ?? 1f), Yards(x, z, static (b, x, z) => b.YardVerge(x, z), 1f, MathF.Min)));
    }
    private float Yards(float x, float z, Func<Building, float, float, float> read, float none, Func<float, float, float> join)
    {
        float v = none;
        foreach (var b in Buildings) v = join(v, read(b, x, z));
        if (Nearby?.Invoke(x, z) is { } near)
            foreach (var b in near) v = join(v, read(b, x, z));
        return v;
    }
    /// <summary>The paths alone, without the yards (where a building of the world may not stand).</summary>
    public float TrailBare(float x, float z) => MathF.Max(_natural.Bare(x, z), _ancient?.Bare(x, z) ?? 0f);
    public float Wear(float x, float z) => _wear(x, z);
    public float NaturalWear(float x, float z) => _wear(x, z);
    public float Bare(float x, float z) => _bare(x, z);
    public float Verge(float x, float z) => _verge(x, z);
    /// <summary>How paved the ground is at (x, z): inside the walls of the hamlet under La Torre (<see cref="Cobbled.Paved"/>).</summary>
    public float Paved(float x, float z) => Walk?.Paved(x, z) ?? 0f;
    /// <summary>How much bare brown earth is at (x, z): round the paving inside those walls (<see cref="Cobbled.Earth"/>).</summary>
    public float Earth(float x, float z) => Walk?.Earth(x, z) ?? 0f;
    /// <summary>How much of the darker earth is at (x, z): a building's inner yard (<see cref="Building.YardDark"/>) or a lane (<see cref="Cobbled.Dark"/>).</summary>
    public float Dark(float x, float z) =>
        MathF.Max(Yards(x, z, static (b, x, z) => b.YardDark(x, z), 0f, MathF.Max), MathF.Max(Walk?.Dark(x, z) ?? 0f, NearbyWalk?.Invoke(x, z)?.Dark(x, z) ?? 0f));
    /// <summary>How tall a tuft grows at a building's walls (<see cref="Building.WallTuft"/>) at (x, z); 0 none.</summary>
    public float WallTuft(float x, float z) =>
        Yards(x, z, static (b, x, z) => b.WallTuft(x, z), 0f, MathF.Max);
    public bool ClearTree(float x, float z) => (_ancient?.Cleared(x, z) ?? false) ||
        MathF.Min(_natural.Distance(x, z), _ancient?.Distance(x, z) ?? float.PositiveInfinity) < 5.5f;
}
