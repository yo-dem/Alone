using System.Numerics;
using Alone.World;

namespace Alone.Rendering;

/// <summary>
/// The look of each building material: a small picture of <see cref="Size"/>² texels to a 1 m face
/// (pixel art, in keeping with the world's), drawn here texel by texel from the project's own
/// hashes. Each material has two, one for its sides and one for its ends (top and bottom; they
/// differ only for the wood log: bark and rings). <see cref="BlockAtlas"/> uploads them as the
/// layers of one texture; the models of the materials as things held (<see cref="ItemMeshes"/>)
/// and the chips that fly off them take their colours from the same pictures. Pure: no GL.
/// </summary>
public static class BlockPatterns
{
    /// <summary>Texels along a 1 m face.</summary>
    public const int Size = 16;

    private static readonly Resource[] Materials = Enum.GetValues<Resource>();

    /// <summary>How many pictures there are (two to a material, whether it is built with or not).</summary>
    public static int Layers => Materials.Length * 2;

    /// <summary>The picture of a material's sides, or of its ends.</summary>
    public static int Layer(Resource resource, bool end) => (int)resource * 2 + (end ? 1 : 0);

    // The materials' base colours (linear, as the shaders light them).
    public static readonly Vector3 Bark = new(0.34f, 0.23f, 0.21f), WoodLight = new(0.70f, 0.52f, 0.38f), WoodDark = new(0.56f, 0.40f, 0.30f);
    public static readonly Vector3 Stone = new(0.54f, 0.50f, 0.58f);
    public static readonly Vector3 Plaster = new(0.86f, 0.80f, 0.72f);
    public static readonly Vector3 Tile = new(0.62f, 0.30f, 0.28f);
    public static readonly Vector3 Planks = new(0.33f, 0.23f, 0.24f);
    public static readonly Vector3 Brick = new(0.60f, 0.34f, 0.30f), Mortar = new(0.72f, 0.67f, 0.63f);
    public static readonly Vector3 Masonry = new(0.62f, 0.59f, 0.64f), MasonryJoint = new(0.40f, 0.37f, 0.45f);
    public static readonly Vector3 Cobble = new(0.52f, 0.49f, 0.56f), CobbleJoint = new(0.30f, 0.27f, 0.34f);
    public static readonly Vector3 CeramicLight = new(0.86f, 0.79f, 0.66f), CeramicDark = new(0.66f, 0.37f, 0.31f), Grout = new(0.50f, 0.45f, 0.44f);
    public static readonly Vector3 Parquet = new(0.72f, 0.54f, 0.35f);
    public static readonly Vector3 Slate = new(0.33f, 0.36f, 0.50f);
    public static readonly Vector3 Painted = new(0.22f, 0.47f, 0.50f);
    public static readonly Vector3 Larch = new(0.76f, 0.67f, 0.54f);
    public static readonly Vector3 Flagstone = new(0.44f, 0.35f, 0.50f), FlagstoneJoint = new(0.24f, 0.18f, 0.29f);

    /// <summary>
    /// One texel of a material's picture (x to the right, y up, both 0..<see cref="Size"/>−1): its
    /// colour and how much it glows.
    /// </summary>
    public static (Vector3 Color, float Emissive) Texel(Resource resource, bool end, int x, int y)
    {
        float n = Hash(x, y, (int)resource * 7 + 1); // a grain of its own for every texel
        switch (resource)
        {
            case Resource.Wood:
            {
                // Rings on the ends, inside a rim of bark; on the sides bark in upright streaks, with grooves.
                float ring = MathF.Max(MathF.Abs(x - 7.5f), MathF.Abs(y - 7.5f));
                if (end && ring < 6f) return (((int)ring % 2 == 0 ? WoodLight : WoodDark) * (0.92f + 0.14f * n), 0f);
                int along = end ? (MathF.Abs(x - 7.5f) > MathF.Abs(y - 7.5f) ? y : x) : x;
                bool groove = Hash(along, 0, 3) < 0.24f;
                return (Bark * (0.8f + 0.26f * Hash(along, 0, 4) + 0.14f * Hash(along, y / 3, 5)) * (groove ? 0.7f : 1f), 0f);
            }
            case Resource.Stone:
                // Rough: blotches two texels wide, a grain over them, a dark fleck now and then.
                return (Stone * (0.8f + 0.2f * Hash(x / 2, y / 2, 6) + 0.14f * n) * (n < 0.05f ? 0.72f : 1f), 0f);
            case Resource.Crystal:
            {
                // Violet glass glowing brighter toward the middle of the face, with a facet across it.
                float rim = MathF.Max(MathF.Abs(x - 7.5f), MathF.Abs(y - 7.5f));
                bool edge = rim > 6f, facet = (x + y) % 9 == 4 || (x - y + Size) % 11 == 3;
                return (Blocks.CrystalLight * (edge ? 0.75f : facet ? 1.12f : 1f) * (0.92f + 0.14f * n), edge ? 0.55f : facet ? 0.95f : 0.8f);
            }
            case Resource.Plaster:
                // Smooth lime, clouded in broad patches, with a rare chip.
                return (Plaster * (0.93f + 0.08f * Cloud(x, y, 6, 8) + 0.03f * n) * (n < 0.015f ? 0.84f : 1f), 0f);
            case Resource.Tile:
                return (Shingle(x, y, Tile, width: 4, 0.3f), 0f);
            case Resource.Slate:
                return (Shingle(x, y, Slate, width: 8, 0.24f), 0f);
            case Resource.Planks:
                return (Boards(x, y, Planks, 0.24f, nails: true), 0f);
            case Resource.Larch:
                return (Boards(x, y, Larch, 0.14f, nails: false, joint: 0.8f), 0f);
            case Resource.Painted:
            {
                // Painted boards, the paint worn through here and there.
                var paint = Boards(x, y, Painted, 0.16f, nails: false);
                return (Hash(x / 2, y, 9) < 0.07f ? Vector3.Lerp(paint, Planks, 0.7f) : paint, 0f);
            }
            case Resource.Parquet:
            {
                // Narrow floorboards laid across, their ends staggered from one strip to the next.
                int strip = y / 4, shift = strip * 5 + 3;
                bool seam = y % 4 == 0, joint = (x + shift) % 8 == 0;
                float tone = Hash((x + shift) / 8, strip, 10);
                return (Parquet * (0.86f + 0.22f * tone + 0.08f * Hash(x / 3, y, 11)) * (seam ? 0.78f : joint ? 0.82f : 1f), 0f);
            }
            case Resource.Brick:
            {
                // Running bond: bricks eight texels by four, in pale mortar.
                int course = y / 4, bx = (x + (course % 2) * 4) % Size;
                if (y % 4 == 0 || bx % 8 == 0) return (Mortar * (0.93f + 0.1f * n), 0f);
                return (Brick * (0.78f + 0.36f * Hash(bx / 8, course, 12) + 0.08f * n) * (y % 4 == 3 ? 1.07f : 1f), 0f);
            }
            case Resource.Masonry:
            {
                // Dressed stone: two courses to the metre, each block a metre long, lit along its top edge.
                int course = y / 8, bx = (x + (course % 2) * 8) % Size;
                if (y % 8 == 0 || bx == 0) return (MasonryJoint * (0.92f + 0.14f * n), 0f);
                return (Masonry * (0.84f + 0.16f * Hash(course, (x + (course % 2) * 8) / Size, 13) + 0.1f * n) * (y % 8 == 7 ? 1.07f : y % 8 == 1 ? 0.92f : 1f), 0f);
            }
            case Resource.Cobble:
            {
                // Rounded stones of all sizes, close set (the nearest of sixteen scattered points, wrapping round).
                float nearest = float.MaxValue, second = float.MaxValue;
                int stone = 0;
                for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                {
                    float sx = i * 4 + 0.6f + 2.8f * Hash(i, j, 14), sy = j * 4 + 0.6f + 2.8f * Hash(i, j, 15);
                    float dx = MathF.Abs(x + 0.5f - sx), dy = MathF.Abs(y + 0.5f - sy);
                    (dx, dy) = (MathF.Min(dx, Size - dx), MathF.Min(dy, Size - dy));
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    if (d < nearest) (second, nearest, stone) = (nearest, d, j * 4 + i);
                    else if (d < second) second = d;
                }
                if (second - nearest < 0.9f) return (CobbleJoint * (0.9f + 0.2f * n), 0f);
                return (Cobble * (0.8f + 0.4f * Hash(stone, 0, 16) + 0.08f * n) * (nearest < 1.2f ? 1.06f : 1f), 0f);
            }
            case Resource.Ceramic:
            {
                // Floor tiles half a metre square, cream and terracotta in a chequer, a small diamond set in the pale ones.
                int tx = x % 8, ty = y % 8;
                if (tx == 0 || ty == 0) return (Grout * (0.92f + 0.14f * n), 0f);
                bool pale = (x / 8 + y / 8) % 2 == 0, inset = pale && Math.Abs(tx - 4) + Math.Abs(ty - 4) <= 1;
                return ((pale && !inset ? CeramicLight : CeramicDark) * (0.94f + 0.08f * n + 0.05f * Hash(x / 8, y / 8, 17)), 0f);
            }
            case Resource.Flagstone:
            {
                // Big squared slabs in the violet of the spires' rock: half a metre deep, a metre or
                // half a metre long, every other row shifted; each slab a tone of its own, softly clouded.
                int row = y / 8, shift = row % 2 * 4, sx = (x + shift) % Size;
                int length = Hash(row, 0, 18) < 0.5f ? 16 : 8, slab = sx / length;
                if (y % 8 == 0 || sx % length == 0) return (FlagstoneJoint * (0.9f + 0.2f * n), 0f);
                return (Flagstone * (0.86f + 0.2f * Hash(slab, row, 19) + 0.06f * Cloud(x, y, 4, 21) + 0.05f * n), 0f);
            }
            default:
                return (new Vector3(1f, 0f, 1f), 0f); // (not a material to build with: never drawn)
        }
    }

    // Roof courses four texels deep, each shingle `width` across, every other course half a shingle
    // along; each shingle a tone of its own, its lower edge in the shadow of the course above.
    private static Vector3 Shingle(int x, int y, Vector3 color, int width, float variety)
    {
        int course = y / 4, sx = x + (course % 2) * (width / 2);
        float tone = Hash(sx / width % (Size / width), course, 20 + width);
        float shade = y % 4 == 3 ? 0.6f : y % 4 == 0 ? 1.1f : 1f;
        return color * (1f - variety / 2 + variety * tone) * shade * (sx % width == 0 ? 0.78f : 1f);
    }

    // Upright boards four texels wide, a dark joint between them, each with its tone and its grain.
    private static Vector3 Boards(int x, int y, Vector3 color, float variety, bool nails, float joint = 0.62f)
    {
        int board = x / 4;
        bool seam = x % 4 == 0, nail = nails && x % 4 == 2 && y == 13 && board % 2 == 0;
        return color * (1f - variety / 2 + variety * Hash(board, 0, 30) + 0.1f * Hash(x, y / 4, 31)) * (seam ? joint : nail ? 0.75f : 1f);
    }

    // Soft clouds: value noise `cell` texels across, wrapping round the picture.
    private static float Cloud(int x, int y, int cell, int seed)
    {
        int cells = Math.Max(1, Size / cell);
        float fx = x / (float)Size * cells, fy = y / (float)Size * cells;
        int x0 = (int)fx, y0 = (int)fy;
        float tx = fx - x0, ty = fy - y0;
        tx *= tx * (3 - 2 * tx);
        ty *= ty * (3 - 2 * ty);
        float Corner(int i, int j) => Hash((x0 + i) % cells, (y0 + j) % cells, seed);
        return float.Lerp(float.Lerp(Corner(0, 0), Corner(1, 0), tx), float.Lerp(Corner(0, 1), Corner(1, 1), tx), ty);
    }

    /// <summary>The mean colour of a material's sides (its chips, its cube seen small).</summary>
    public static Vector3 Average(Resource resource)
    {
        var sum = Vector3.Zero;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
            sum += Texel(resource, false, x, y).Color;
        return sum / (Size * Size);
    }

    /// <summary>The mean of a square of texels (a little cube of the material's model: <see cref="ItemMeshes"/>).</summary>
    public static (Vector3 Color, float Emissive) Mean(Resource resource, bool end, int x0, int y0, int size)
    {
        var sum = Vector3.Zero;
        float glow = 0f;
        for (int y = y0; y < y0 + size; y++)
        for (int x = x0; x < x0 + size; x++)
        {
            var (color, emissive) = Texel(resource, end, x, y);
            sum += color;
            glow += emissive;
        }
        return (sum / (size * size), glow / (size * size));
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
