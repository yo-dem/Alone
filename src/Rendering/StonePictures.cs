using System.Numerics;
using Alone.World;

namespace Alone.Rendering;

/// <summary>
/// The pictures the architecture of the world is covered with (<see cref="Stone"/>): each
/// <see cref="Size"/>² texels, tiling, drawn texel by texel from the project's own hashes like the
/// blocks' (<see cref="BlockPatterns"/>) but four times finer, for walls tens of metres high. A
/// tile usually spans two metres (<see cref="Surface.Scale"/>), so a texel is three centimetres.
/// Pure: no GL (<see cref="StructureRenderer"/> uploads them).
/// </summary>
public static class StonePictures
{
    public const int Size = 64;

    public static readonly Vector3 Pale = new(0.72f, 0.68f, 0.71f), Joint = new(0.44f, 0.40f, 0.47f);
    public static readonly Vector3 Moss = new(0.22f, 0.40f, 0.36f);
    public static readonly Vector3 BronzeMetal = new(0.52f, 0.33f, 0.16f), Verdigris = new(0.24f, 0.50f, 0.46f);
    public static readonly Vector3 Light = new(0.45f, 0.75f, 1.0f);

    /// <summary>One texel (x to the right, y up): its colour and how much it glows.</summary>
    public static (Vector3 Color, float Emissive) Texel(Stone stone, int x, int y)
    {
        float n = Hash(x, y, (int)stone + 40);
        switch (stone)
        {
            case Stone.Ashlar:
                return (Courses(x, y, out _), 0f);
            case Stone.Mossy:
            {
                // The same stone, moss spreading from the joints and in patches.
                var rock = Courses(x, y, out bool joint);
                float moss = Cloud(x, y, 16, 51) * 0.75f + Cloud(x, y, 4, 52) * 0.35f + (joint ? 0.3f : 0f);
                return (moss > 0.62f ? Vector3.Lerp(rock, Moss * (0.8f + 0.4f * n), MathF.Min(1f, (moss - 0.62f) * 5f)) : rock, 0f);
            }
            case Stone.Carved:
            {
                // A band of sunk squares within squares between two fillets, cut in relief: the
                // faces that look up and to the left catch the light.
                if (y < 5 || y >= Size - 5)
                {
                    int line = y < 5 ? y : Size - 1 - y;
                    return (Pale * (line is 1 or 2 ? 0.7f : 1.04f) * (0.94f + 0.1f * n), 0f);
                }
                int cx = x % 32 - 16, cy = (y - 5) * 32 / (Size - 10) - 16;
                int ring = Math.Max(Math.Abs(cx + (cx < 0 ? 1 : 0)), Math.Abs(cy + (cy < 0 ? 1 : 0)));
                bool sunk = ring / 4 % 2 == 1, edge = ring % 4 == 0;
                bool lit = edge && (Math.Abs(cy) > Math.Abs(cx) ? cy > 0 : cx < 0) != sunk;
                return (Pale * (sunk ? 0.7f : 1f) * (edge ? (lit ? 1.16f : 0.82f) : 1f) * (0.93f + 0.12f * n), 0f);
            }
            case Stone.Bronze:
            {
                // Plates half a tile square, riveted at the corners, brushed, gone green in patches.
                int px = x % 32, py = y % 32;
                bool seam = px == 0 || py == 0, rivet = px is 3 or 4 or 28 or 29 && py is 3 or 4 or 28 or 29;
                float patina = Cloud(x, y, 16, 53) + 0.35f * Cloud(x, y, 4, 54);
                var metal = BronzeMetal * (0.82f + 0.2f * Hash(0, y, 55) + 0.14f * n);
                if (patina > 0.75f) metal = Vector3.Lerp(metal, Verdigris * (0.85f + 0.3f * n), MathF.Min(1f, (patina - 0.75f) * 4f));
                return (metal * (seam ? 0.55f : rivet ? 1.45f : 1f), 0f);
            }
            case Stone.Paving:
            {
                // Flags a tile long and half a tile wide, breaking joint, worn, some cracked across.
                int row = y / 32, sx = (x + row * 32) % Size, flag = row * 2 + (x + row * 32) / Size % 2;
                if (y % 32 < 2 || sx < 2) return (Joint * (0.9f + 0.2f * n), 0f);
                bool crack = Hash(flag, row, 56) < 0.5f && Math.Abs(sx - (18 + (y % 32) / 2 + (int)(Hash(y / 4, flag, 57) * 3))) == 0;
                return (Pale * 0.93f * (0.86f + 0.16f * Hash(row, (x + row * 32) / Size, 58) + 0.08f * Cloud(x, y, 8, 59) + 0.07f * n) * (crack ? 0.62f : 1f), 0f);
            }
            case Stone.Glow:
            {
                // Crystal alight: paler along its facets, a slow drift from violet to the cold light.
                bool facet = (x + 2 * y) % 23 == 0 || (3 * x - y + 4 * Size) % 29 == 0;
                var color = Vector3.Lerp(Blocks.CrystalLight, Light, Cloud(x, y, 16, 60));
                return (color * (facet ? 1.2f : 0.92f + 0.14f * n), facet ? 1f : 0.86f);
            }
            default:
            {
                // A fluted shaft: eight texels to a flute, deep in its middle; a joint where two drums meet.
                ReadOnlySpan<float> flute = [0.62f, 0.8f, 0.95f, 1.05f, 1.08f, 1.0f, 0.86f, 0.7f];
                return (Pale * flute[x % 8] * (y == 0 ? 0.6f : y == 1 ? 1.08f : 1f) * (0.93f + 0.1f * n + 0.06f * Cloud(x, y, 16, 61)), 0f);
            }
        }
    }

    // Dressed stone in courses half a tile high, each of a long block and a short one, breaking
    // joint; every block a tone of its own, pitted and stained, lit along its upper edge.
    private static Vector3 Courses(int x, int y, out bool joint)
    {
        int course = y / 32, cy = y % 32, sx = (x + course * 27) % Size;
        bool second = sx >= 40;
        int bx = second ? sx - 40 : sx, block = course * 2 + (second ? 1 : 0);
        joint = cy < 2 || bx < 2;
        float n = Hash(x, y, 41);
        if (joint) return Joint * (0.85f + 0.3f * n);
        float tone = 0.86f + 0.16f * Hash(block, 0, 42), stain = 0.94f + 0.1f * Cloud(x, y, 8, 43);
        float edge = cy == 2 ? 0.88f : cy == 31 ? 1.1f : bx == 2 ? 1.06f : 1f;
        bool pit = n < 0.02f || Hash(x / 2, y / 2, 44) < 0.012f;
        return Pale * tone * stain * edge * (0.95f + 0.09f * n) * (pit ? 0.7f : 1f);
    }

    // Soft clouds: value noise `cell` texels across, wrapping round the picture.
    private static float Cloud(int x, int y, int cell, int seed)
    {
        int cells = Size / cell;
        float fx = x / (float)cell, fy = y / (float)cell;
        int x0 = (int)fx, y0 = (int)fy;
        float tx = fx - x0, ty = fy - y0;
        tx *= tx * (3 - 2 * tx);
        ty *= ty * (3 - 2 * ty);
        float Corner(int i, int j) => Hash((x0 + i) % cells, (y0 + j) % cells, seed);
        return float.Lerp(float.Lerp(Corner(0, 0), Corner(1, 0), tx), float.Lerp(Corner(0, 1), Corner(1, 1), tx), ty);
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }
}
