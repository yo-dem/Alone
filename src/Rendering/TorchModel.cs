using System.Numerics;

namespace Alone.Rendering;

/// <summary>
/// The torch carried (1 November 2026: "usiamo una torcia che teniamo in inventario, appena la tiriamo fuori si accende"; a round shaft
/// with the doors' wood until 2 November: "la torcia è davvero brutta. Falla come quella di minecraft, ovvero un pezzo di legno squadrato
/// che termina col fuoco e la parte superiore incandescente per il fuoco"): a square stick of <see cref="Across"/> by <see cref="Along"/>
/// big pixels, each face flat and its pixels each a brown of their own, the last row charred and the top two glowing (yellow at the top,
/// orange under it) under the fire. Metres; the origin is where the hand holds it. Its fire is the walls' torches', <see cref="World.Flames"/>.
/// </summary>
public static class TorchModel
{
    private const int Across = 2, Along = 16; // (pixels across the stick and up it)
    private const float Pixel = 0.04f, Thick = 0.065f, Foot = -0.4f; // (a pixel up the stick, and across it: "rendi lo spessore maggiore", 2 November 2026)
    /// <summary>How high the stick's top, where the fire is, stands over the hand.</summary>
    public const float Top = Foot + Along * Pixel;
    private static readonly Vector3[] Woods = [new(0.40f, 0.26f, 0.12f), new(0.31f, 0.19f, 0.09f), new(0.23f, 0.14f, 0.07f), new(0.46f, 0.31f, 0.15f)];
    private static readonly Vector3 Charred = new(0.16f, 0.09f, 0.05f), Ember = new(1f, 0.42f, 0.08f), White = new(1f, 0.86f, 0.38f);

    // A pixel's colour and glow: row 0 at the foot; `face` and `col` pick a brown of its own.
    private static (Vector3 Color, float Glow) Texel(int row, int face, int col)
    {
        if (row >= Along) return (White, 1f); // (the top face)
        if (row == Along - 1) return (White, 1f);
        if (row == Along - 2) return (Ember, 0.85f);
        if (row == Along - 3) return (Charred, 0f);
        uint h = (uint)(row * 73856093 ^ face * 19349663 ^ col * 83492791);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (Woods[h % (uint)Woods.Length], 0f);
    }

    private static void Quad(List<float> v, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, (Vector3 Color, float Glow) t)
    {
        void Vertex(Vector3 p) => v.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, t.Color.X, t.Color.Y, t.Color.Z, t.Glow]);
        Vertex(a); Vertex(b); Vertex(c);
        Vertex(a); Vertex(c); Vertex(d);
    }

    public static List<float> Vertices()
    {
        var v = new List<float>();
        float half = Across * Thick / 2f;
        // The four sides, each a grid of pixels: `right` runs across the face, seen from outside.
        (Vector3 Out, Vector3 Right)[] faces = [(Vector3.UnitZ, Vector3.UnitX), (Vector3.UnitX, -Vector3.UnitZ), (-Vector3.UnitZ, -Vector3.UnitX), (-Vector3.UnitX, Vector3.UnitZ)];
        for (int f = 0; f < faces.Length; f++)
        {
            var (o, r) = faces[f];
            for (int row = 0; row < Along; row++)
            for (int col = 0; col < Across; col++)
            {
                float y0 = Foot + row * Pixel, y1 = y0 + Pixel, x0 = -half + col * Thick, x1 = x0 + Thick;
                Vector3 P(float x, float y) => o * half + r * x + Vector3.UnitY * y;
                Quad(v, P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1), o, Texel(row, f, col));
            }
        }
        for (int a = 0; a < Across; a++)
        for (int b = 0; b < Across; b++)
        {
            float x0 = -half + a * Thick, x1 = x0 + Thick, z0 = -half + b * Thick, z1 = z0 + Thick;
            Quad(v, new(x0, Top, z0), new(x0, Top, z1), new(x1, Top, z1), new(x1, Top, z0), Vector3.UnitY, Texel(Along, 0, 0));
            Quad(v, new(x0, Foot, z0), new(x1, Foot, z0), new(x1, Foot, z1), new(x0, Foot, z1), -Vector3.UnitY, Texel(0, 4, a * Across + b));
        }
        return v;
    }
}
