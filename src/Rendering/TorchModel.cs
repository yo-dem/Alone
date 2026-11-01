using System.Numerics;

namespace Alone.Rendering;

/// <summary>
/// The torch carried (1 November 2026: "usiamo una torcia che teniamo in inventario, appena la tiriamo fuori si accende"; then "l'asta è
/// troppo sottile e uniforme, dovrebbe essere un po' più spessa e conica verso l'alto"): a round shaft narrowing upward, a little askew in
/// its shades, and a dark head. Metres; the origin is where the hand holds it. Its fire is the walls' torches', <see cref="World.Flames"/>.
/// </summary>
public static class TorchModel
{
    /// <summary>How high the head's top, where the fire is, stands over the hand.</summary>
    public const float Top = 0.42f;
    private const int Sides = 10;
    private const float ShaftFoot = 0.058f, ShaftTop = 0.03f; // (its radius below and above)
    private static readonly Vector3 Wood = new(0.33f, 0.2f, 0.11f), Head = new(0.07f, 0.055f, 0.05f);

    // A slice of a cone from (y0, r0) to (y1, r1), closed at both ends.
    private static void Slice(List<float> v, float y0, float r0, float y1, float r1, Vector3 color)
    {
        void Vertex(Vector3 p, Vector3 n, Vector3 c) => v.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, c.X, c.Y, c.Z, 0f]);
        float lean = (r0 - r1) / (y1 - y0);
        Vector3 Around(int i, float y, float r) => new(r * MathF.Cos(i * MathF.Tau / Sides), y, r * MathF.Sin(i * MathF.Tau / Sides));
        Vector3 Out(int i) => Vector3.Normalize(new Vector3(MathF.Cos(i * MathF.Tau / Sides), lean, MathF.Sin(i * MathF.Tau / Sides)));
        for (int i = 0; i < Sides; i++)
        {
            var c = color * (0.86f + 0.14f * MathF.Abs(MathF.Sin(i * 2.4f))); // (each stave its own shade)
            Vertex(Around(i, y0, r0), Out(i), c); Vertex(Around(i, y1, r1), Out(i), c); Vertex(Around(i + 1, y1, r1), Out(i + 1), c);
            Vertex(Around(i, y0, r0), Out(i), c); Vertex(Around(i + 1, y1, r1), Out(i + 1), c); Vertex(Around(i + 1, y0, r0), Out(i + 1), c);
            Vertex(new(0f, y1, 0f), Vector3.UnitY, c); Vertex(Around(i + 1, y1, r1), Vector3.UnitY, c); Vertex(Around(i, y1, r1), Vector3.UnitY, c);
            Vertex(new(0f, y0, 0f), -Vector3.UnitY, c); Vertex(Around(i, y0, r0), -Vector3.UnitY, c); Vertex(Around(i + 1, y0, r0), -Vector3.UnitY, c);
        }
    }

    public static List<float> Vertices()
    {
        var v = new List<float>();
        Slice(v, -0.42f, ShaftFoot, 0.3f, ShaftTop, Wood);
        Slice(v, 0.24f, 0.042f, 0.29f, 0.072f, Head);
        Slice(v, 0.29f, 0.072f, Top, 0.058f, Head);
        return v;
    }
}
