namespace Alone.World;

/// <summary>The natural path and the procedural trails of the antiquities, read as one: shared by grass, plants and terrain.</summary>
public sealed class Footpaths
{
    private readonly Trail _natural;
    private readonly AncientWorld? _ancient;
    private readonly Func<float, float, float> _wear, _bare, _verge;
    public Footpaths(Trail natural, AncientWorld? ancient = null)
    {
        _natural = natural;
        _ancient = ancient;
        _wear = (x, z) => MathF.Max(natural.Wear(x, z), ancient?.Wear(x, z) ?? 0f);
        _bare = (x, z) => MathF.Max(natural.Bare(x, z), ancient?.Bare(x, z) ?? 0f);
        _verge = (x, z) => MathF.Min(natural.Verge(x, z), ancient?.Verge(x, z) ?? 1f);
    }
    public float Wear(float x, float z) => _wear(x, z);
    public float NaturalWear(float x, float z) => _wear(x, z);
    public float Bare(float x, float z) => _bare(x, z);
    public float Verge(float x, float z) => _verge(x, z);
    public bool ClearTree(float x, float z) => (_ancient?.Cleared(x, z) ?? false) ||
        MathF.Min(_natural.Distance(x, z), _ancient?.Distance(x, z) ?? float.PositiveInfinity) < 5.5f;
}
