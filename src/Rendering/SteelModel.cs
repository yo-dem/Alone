using System.Numerics;

namespace Alone.Rendering;

/// <summary>
/// The fire steel (1 November 2026: "crea un oggetto acciarino"; the packs have none): a curved bar of dark iron to strike with, made of
/// a few boxes, and a grey flint held against it. Metres; about 14 cm across.
/// </summary>
public static class SteelModel
{
    private static readonly Vector3 Iron = new(0.17f, 0.17f, 0.2f), Flint = new(0.42f, 0.4f, 0.37f);

    public static List<float> Vertices()
    {
        var v = new List<float>();
        void Box(Vector3 min, Vector3 max, Vector3 color)
        {
            void Face(Vector3 n, Vector3 u, Vector3 w)
            {
                Vector3 middle = (min + max) / 2f, half = (max - min) / 2f;
                Vector3 P(float a, float b) => middle + (n + u * a + w * b) * half;
                foreach (var p in (ReadOnlySpan<Vector3>)[P(-1f, -1f), P(1f, -1f), P(1f, 1f), P(-1f, -1f), P(1f, 1f), P(-1f, 1f)])
                    v.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, color.X, color.Y, color.Z, 0f]);
            }
            Face(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY); Face(-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);
            Face(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ); Face(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
            Face(Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX); Face(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);
        }
        Box(new(-0.07f, -0.04f, -0.012f), new(0.07f, -0.015f, 0.012f), Iron);
        Box(new(-0.085f, -0.03f, -0.012f), new(-0.06f, 0.03f, 0.012f), Iron);
        Box(new(0.06f, -0.03f, -0.012f), new(0.085f, 0.03f, 0.012f), Iron);
        Box(new(-0.07f, 0.02f, -0.012f), new(-0.03f, 0.04f, 0.012f), Iron);
        Box(new(0.03f, 0.02f, -0.012f), new(0.07f, 0.04f, 0.012f), Iron);
        Box(new(-0.03f, 0.03f, -0.02f), new(0.05f, 0.085f, 0.02f), Flint);
        Box(new(-0.012f, 0.08f, -0.014f), new(0.03f, 0.105f, 0.014f), Flint);
        return v;
    }
}
