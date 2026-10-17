namespace Alone.World;

/// <summary>The natural path with a painted/erased scalar layer; shared by grass, plants and terrain.</summary>
public sealed class MapPaths
{
    private readonly Trail _natural;
    private readonly MapGrid _paint;
    private readonly Func<float, float, float> _wear, _bare, _verge;
    private readonly AncientWorld? _ancient;
    public MapPaths(Trail natural, MapGrid paint, AncientWorld? ancient = null)
    {
        _natural = natural; _paint = paint;
        _ancient = ancient;
        _wear = (x, z) => MathF.Max(natural.Wear(x, z), ancient?.Wear(x, z) ?? 0f);
        _bare = (x, z) => MathF.Max(natural.Bare(x, z), ancient?.Bare(x, z) ?? 0f);
        _verge = (x, z) => MathF.Min(natural.Verge(x, z), ancient?.Verge(x, z) ?? 1f);
    }
    private static float BarePaint(float value)
    {
        float t = Math.Clamp((value - 0.15f) / 0.65f, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
    public float Wear(float x, float z) => _paint.Sample(x, z, _wear);
    public float NaturalWear(float x, float z) => _wear(x, z);
    public float Bare(float x, float z) => _paint.Sample(x, z, _bare, BarePaint);
    public float Verge(float x, float z) => _paint.Sample(x, z, _verge, static v => 1f - 0.88f * v);
    public bool ClearTree(float x, float z) => (_ancient?.Cleared(x, z) ?? false) ||
        (_paint.HasSample(x, z) ? Bare(x, z) > 0.1f : MathF.Min(_natural.Distance(x, z), _ancient?.Distance(x, z) ?? float.PositiveInfinity) < 5.5f);
}
