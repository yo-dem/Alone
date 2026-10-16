namespace Alone.World;

/// <summary>The natural path with a painted/erased scalar layer; shared by grass, plants and terrain.</summary>
public sealed class MapPaths
{
    private readonly Trail _natural;
    private readonly MapGrid _paint;
    private readonly Func<float, float, float> _wear, _bare, _verge;
    public MapPaths(Trail natural, MapGrid paint)
    {
        _natural = natural; _paint = paint;
        _wear = natural.Wear; _bare = natural.Bare; _verge = natural.Verge;
    }
    private static float BarePaint(float value)
    {
        float t = Math.Clamp((value - 0.15f) / 0.65f, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
    public float Wear(float x, float z) => _paint.Sample(x, z, _wear);
    public float Bare(float x, float z) => _paint.Sample(x, z, _bare, BarePaint);
    public float Verge(float x, float z) => _paint.Sample(x, z, _verge, static v => 1f - 0.88f * v);
    public bool ClearTree(float x, float z) => _paint.HasSample(x, z) ? Bare(x, z) > 0.1f : _natural.Distance(x, z) < 5.5f;
}
