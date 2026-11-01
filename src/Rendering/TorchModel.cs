using System.Numerics;

namespace Alone.Rendering;

/// <summary>
/// The torch carried (1 November 2026: "usiamo una torcia che teniamo in inventario, appena la tiriamo fuori si accende"): as those on the
/// walls, a stick and a dark head, of a few boxes, and apart its flame, shining by itself. Metres; the origin is where the hand holds it.
/// </summary>
public static class TorchModel
{
    /// <summary>How high the flame's foot is over the hand.</summary>
    public const float FlameFoot = 0.4f;
    private static readonly Vector3 Wood = new(0.33f, 0.2f, 0.11f), Head = new(0.07f, 0.055f, 0.05f);

    private static void Box(List<float> v, Vector3 min, Vector3 max, Vector3 color, float glow)
    {
        void Face(Vector3 n, Vector3 u, Vector3 w)
        {
            Vector3 middle = (min + max) / 2f, half = (max - min) / 2f;
            Vector3 P(float a, float b) => middle + (n + u * a + w * b) * half;
            foreach (var p in (ReadOnlySpan<Vector3>)[P(-1f, -1f), P(1f, -1f), P(1f, 1f), P(-1f, -1f), P(1f, 1f), P(-1f, 1f)])
                v.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, color.X, color.Y, color.Z, glow]);
        }
        Face(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY); Face(-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);
        Face(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ); Face(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        Face(Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX); Face(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);
    }

    public static List<float> Vertices()
    {
        var v = new List<float>();
        Box(v, new(-0.03f, -0.32f, -0.03f), new(0.03f, 0.3f, 0.03f), Wood, 0f);
        Box(v, new(-0.06f, 0.26f, -0.06f), new(0.06f, FlameFoot + 0.02f, 0.06f), Head, 0f);
        return v;
    }

    public static List<float> Flame()
    {
        var v = new List<float>();
        Box(v, new(-0.065f, FlameFoot, -0.065f), new(0.065f, FlameFoot + 0.12f, 0.065f), new(1f, 0.42f, 0.08f), 1f);
        Box(v, new(-0.045f, FlameFoot + 0.1f, -0.045f), new(0.045f, FlameFoot + 0.22f, 0.045f), new(1f, 0.6f, 0.12f), 1f);
        Box(v, new(-0.022f, FlameFoot + 0.2f, -0.022f), new(0.022f, FlameFoot + 0.32f, 0.022f), new(1f, 0.82f, 0.3f), 1f);
        return v;
    }
}
