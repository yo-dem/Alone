using System.Numerics;
using Alone.World;

namespace Alone.Rendering;

/// <summary>
/// The torch carried (1 November 2026: "usiamo una torcia che teniamo in inventario, appena la tiriamo fuori si accende"; then "l'asta è
/// troppo sottile e uniforme, dovrebbe essere un po' più spessa e conica verso l'alto", and "un legno troppo omogeneo, hai fatto di meglio
/// con la trama delle porte"): a round shaft narrowing upward, the doors' wood baked in its vertices (<see cref="StonePictures"/>, grain,
/// knots and cracks, its tones drawn apart), and a dark head. Metres; the origin is where the hand holds it. Its fire is the
/// walls' torches', <see cref="World.Flames"/>.
/// </summary>
public static class TorchModel
{
    /// <summary>How high the head's top, where the fire is, stands over the hand.</summary>
    public const float Top = 0.42f;
    private const int Sides = 10, Round = 20, Rows = 46, Stride = 4; // (the head's sides; the shaft's vertices round and up, the picture's texels from one to the next)
    private const float ShaftFoot = 0.058f, ShaftTop = 0.03f, Contrast = 3f; // (its radius below and above; seen this small the picture's tones would melt together)
    private static readonly Vector3 FootEnd = new(0.3f, 0.2f, 0.14f), Head = new(0.07f, 0.055f, 0.05f);

    // A slice of a cone from (y0, r0) to (y1, r1), closed at both ends.
    private static void Slice(List<float> v, float y0, float r0, float y1, float r1, Vector3 color)
    {
        void Vertex(Vector3 p, Vector3 n) => v.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, color.X, color.Y, color.Z, 0f]);
        float lean = (r0 - r1) / (y1 - y0);
        Vector3 Around(int i, float y, float r) => new(r * MathF.Cos(i * MathF.Tau / Sides), y, r * MathF.Sin(i * MathF.Tau / Sides));
        Vector3 Out(int i) => Vector3.Normalize(new Vector3(MathF.Cos(i * MathF.Tau / Sides), lean, MathF.Sin(i * MathF.Tau / Sides)));
        for (int i = 0; i < Sides; i++)
        {
            Vertex(Around(i, y0, r0), Out(i)); Vertex(Around(i, y1, r1), Out(i)); Vertex(Around(i + 1, y1, r1), Out(i + 1));
            Vertex(Around(i, y0, r0), Out(i)); Vertex(Around(i + 1, y1, r1), Out(i + 1)); Vertex(Around(i + 1, y0, r0), Out(i + 1));
            Vertex(new(0f, y1, 0f), Vector3.UnitY); Vertex(Around(i + 1, y1, r1), Vector3.UnitY); Vertex(Around(i, y1, r1), Vector3.UnitY);
            Vertex(new(0f, y0, 0f), -Vector3.UnitY); Vertex(Around(i, y0, r0), -Vector3.UnitY); Vertex(Around(i + 1, y0, r0), -Vector3.UnitY);
        }
    }

    // The shaft: a slice of a cone, without ends, its vertices coloured from the picture of the wood (deeper where it is lower).
    private static void Shaft(List<float> v, float y0, float r0, float y1, float r1)
    {
        float lean = (r0 - r1) / (y1 - y0);
        void Vertex(int i, int j)
        {
            float angle = i * MathF.Tau / Round, t = j / (float)Rows, r = float.Lerp(r0, r1, t);
            var n = Vector3.Normalize(new Vector3(MathF.Cos(angle), lean, MathF.Sin(angle)));
            var (wood, height) = StonePictures.Texel(Stone.Grain, i % Round * Stride, j * Stride);
            var middle = (StonePictures.WoodDark + StonePictures.WoodLight) / 2f;
            var c = Vector3.Max(middle + (wood - middle) * Contrast, new Vector3(0.03f)) * new Vector3(0.68f, 0.56f, 0.46f) * (0.7f + 0.55f * height);
            v.AddRange([r * MathF.Cos(angle), float.Lerp(y0, y1, t), r * MathF.Sin(angle), n.X, n.Y, n.Z, c.X, c.Y, c.Z, 0f]);
        }
        for (int j = 0; j < Rows; j++)
        for (int i = 0; i < Round; i++)
        {
            Vertex(i, j); Vertex(i, j + 1); Vertex(i + 1, j + 1);
            Vertex(i, j); Vertex(i + 1, j + 1); Vertex(i + 1, j);
        }
    }

    public static List<float> Vertices()
    {
        var v = new List<float>();
        Shaft(v, -0.42f, ShaftFoot, 0.3f, ShaftTop);
        Slice(v, -0.42f, ShaftFoot, -0.415f, ShaftFoot, FootEnd);
        Slice(v, 0.24f, 0.042f, 0.29f, 0.072f, Head);
        Slice(v, 0.29f, 0.072f, Top, 0.058f, Head);
        return v;
    }
}
