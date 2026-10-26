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
    public const int Size = 256; // (64 until the tower of 26 October 2026, then 128; the same day, the tower up close, 256)
    private const int Span = 128, Fine = Size / Span; // the pictures are drawn on Span units, Fine texels to a unit
    private const int Old = 64; // (the pictures before the tower: drawn on 64 units and tile twice)

    public static readonly Vector3 Pale = new(0.72f, 0.68f, 0.71f), Joint = new(0.44f, 0.40f, 0.47f);
    public static readonly Vector3 Moss = new(0.22f, 0.40f, 0.36f);
    public static readonly Vector3 BronzeMetal = new(0.52f, 0.33f, 0.16f), Verdigris = new(0.24f, 0.50f, 0.46f);
    public static readonly Vector3 Light = new(0.45f, 0.75f, 1.0f);

    /// <summary>One texel (x to the right, y up): its colour and how much it glows.</summary>
    public static (Vector3 Color, float Emissive) Texel(Stone stone, int x, int y)
    {
        if (stone >= Stone.Rubble) return TowerTexel(stone, x / (float)Fine, y / (float)Fine, Hash(x, y, (int)stone + 240)); // (for these the second is a height: TowerTexel)
        (x, y) = (x / Fine % Old, y / Fine % Old);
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
                if (y < 5 || y >= Old - 5)
                {
                    int line = y < 5 ? y : Old - 1 - y;
                    return (Pale * (line is 1 or 2 ? 0.7f : 1.04f) * (0.94f + 0.1f * n), 0f);
                }
                int cx = x % 32 - 16, cy = (y - 5) * 32 / (Old - 10) - 16;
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
                int row = y / 32, sx = (x + row * 32) % Old, flag = row * 2 + (x + row * 32) / Old % 2;
                if (y % 32 < 2 || sx < 2) return (Joint * (0.9f + 0.2f * n), 0f);
                bool crack = Hash(flag, row, 56) < 0.5f && Math.Abs(sx - (18 + (y % 32) / 2 + (int)(Hash(y / 4, flag, 57) * 3))) == 0;
                return (Pale * 0.93f * (0.86f + 0.16f * Hash(row, (x + row * 32) / Old, 58) + 0.08f * Cloud(x, y, 8, 59) + 0.07f * n) * (crack ? 0.62f : 1f), 0f);
            }
            case Stone.Glow:
            {
                // Crystal alight: paler along its facets, a slow drift from violet to the cold light.
                bool facet = (x + 2 * y) % 23 == 0 || (3 * x - y + 4 * Old) % 29 == 0;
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
        int course = y / 32, cy = y % 32, sx = (x + course * 27) % Old;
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

    // ---- The tower's pictures (26 October 2026, from the user's photograph of a painted model:
    // rubble of blue-grey, lilac, ochre and pinkish stones, lit along their tops as if dry-brushed,
    // acid moss in the joints and on the ledges, dark violet-brown wood, rusty iron). On Size texels.

    public static readonly Vector3 JointDark = new(0.16f, 0.16f, 0.18f), MossBright = new(0.47f, 0.61f, 0.18f), MossDeep = new(0.27f, 0.39f, 0.13f);
    public static readonly Vector3 WoodDark = new(0.32f, 0.24f, 0.22f), WoodLight = new(0.47f, 0.38f, 0.33f), WoodGrey = new(0.50f, 0.46f, 0.44f);
    public static readonly Vector3 IronDark = new(0.22f, 0.18f, 0.17f), Rust = new(0.53f, 0.30f, 0.16f);

    // The stones' tones and how often each comes (the greys most).
    private static readonly (Vector3 Color, float Share)[] RubbleTones =
    [
        (new(0.58f, 0.61f, 0.63f), 0.28f), // blue-grey
        (new(0.69f, 0.68f, 0.65f), 0.25f), // grey
        (new(0.75f, 0.69f, 0.57f), 0.12f), // beige
        (new(0.71f, 0.63f, 0.43f), 0.06f), // ochre
        (new(0.69f, 0.54f, 0.49f), 0.08f), // pinkish
        (new(0.63f, 0.58f, 0.64f), 0.11f), // lilac
        (new(0.48f, 0.51f, 0.54f), 0.10f), // slate
    ];

    // Each tower picture's texel: its colour, and its height (0 at a joint's bottom, 1 at a stone's
    // crown: the shader lights the relief, StructureRenderer.Relief). (26 October 2026, the user up
    // close: "sono palesemente disegni e poi mancano di irregolarità": the light painted along the
    // stones' upper edges gave way to real relief, and the wood got boards of differing widths, a
    // grain that wanders, knots and cracks.) Drawn on Span (128) units, sampled at Size (256)
    // texels: each texel is half a unit (`x`, `y`), its own grain from `n`; the outlines come out
    // twice as fine (at 128 texels their steps showed up close).
    private static (Vector3 Color, float Height) TowerTexel(Stone stone, float x, float y, float n)
    {
        switch (stone)
        {
            case Stone.Rubble: return Rubble(x, y, n);
            case Stone.Boulder or Stone.BoulderWarm:
            {
                // One big stone's face: mottled and grainy, pitted, a lichen spot or two (hairline
                // cracks read as concrete).
                bool warm = stone == Stone.BoulderWarm;
                float mix = Cloud(x, y, 32, warm ? 211 : 212, Span);
                var tone = warm ? Vector3.Lerp(RubbleTones[2].Color, RubbleTones[4].Color, mix) : Vector3.Lerp(RubbleTones[1].Color, RubbleTones[0].Color, mix);
                float bumps = Cloud(x, y, 16, 218, Span), fine = Cloud(x, y, 4, 219, Span);
                var c = tone * (0.84f + 0.2f * Cloud(x, y, 8, 213, Span) + 0.1f * Cloud(x, y, 2, 220, Span) + 0.1f * n);
                float height = 0.45f + 0.4f * bumps + 0.06f * fine + 0.01f * n; // (finer bumps read as crumpled foil)
                bool pit = Hash((int)(x / 3f), (int)(y / 3f), 214) < 0.008f; // (more, and deeper, read as the dots of a die once lit)
                if (pit) (c, height) = (c * 0.86f, height - 0.08f);
                float lichen = Cloud(x, y, 16, 215, Span) + 0.3f * Cloud(x, y, 4, 216, Span);
                if (lichen > 1.02f) (c, height) = (Vector3.Lerp(c, MossBright * (0.85f + 0.3f * n), MathF.Min(1f, (lichen - 1.02f) * 6f)), height + 0.05f);
                return (c, Math.Clamp(height, 0f, 1f));
            }
            case Stone.Planks or Stone.Grain or Stone.Timber:
            {
                // Boards of differing widths (none on Grain and Timber, a beam's or a post's whole
                // face), the grain running along them (up, or across on Timber) and wandering round
                // knots, cracks along it, weathered grey in patches.
                if (stone == Stone.Timber) (x, y) = (y, x);
                int board = 0, from = 0, width = Span;
                if (stone == Stone.Planks)
                {
                    (board, from, width) = Board((int)x);
                    if (x - from < 1f) return (JointDark * (0.8f + 0.3f * n), 0f);
                    float split = (int)(Hash(board, 0, 221) * Span);
                    if (y >= split && y < split + 1f) return (JointDark, 0.05f);
                }
                // (The grain bends: across by a slow cloud along it, and round a knot.)
                float bend = (Cloud(x, y, 32, 227, Span) - 0.5f) * 10f + (Cloud(y, x, 16, 228, Span) - 0.5f) * 3f;
                int gx = (int)MathF.Floor(x + bend);
                float streak = 0.6f * Hash(gx, board, 222) + 0.25f * Hash(Floor(gx, 3), board, 229) + 0.15f * Cloud(x, y, 16, 223, Span);
                var wood = Vector3.Lerp(WoodDark, WoodLight, streak * (0.6f + 0.5f * Hash(board, 1, 224)));
                float grey = Cloud(x, y, 32, 225, Span);
                if (grey > 0.6f) wood = Vector3.Lerp(wood, WoodGrey, MathF.Min(0.7f, (grey - 0.6f) * 3f));
                float height = 0.55f + 0.18f * streak + 0.015f * n;
                // A knot: a dark eye with rings round it.
                int kx = (int)(x / 24f), ky = (int)(y / 40f);
                float kcx = kx * 24 + 6 + 12 * Hash(kx, ky, 226 + board), kcy = ky * 40 + 8 + 24 * Hash(kx, ky, 230 + board);
                float kd = MathF.Sqrt((x - kcx) * (x - kcx) * 1.6f + (y - kcy) * (y - kcy) * 0.5f);
                if (Hash(kx, ky, 231 + board) < 0.35f && kd < 6f)
                {
                    float ring = 0.5f + 0.5f * MathF.Cos(kd * 2.2f);
                    wood *= kd < 2f ? 0.5f : 0.75f + 0.2f * ring;
                    height = kd < 2f ? 0.35f : height - 0.15f * ring;
                }
                // A crack along the grain, here and there.
                int lane = Floor(gx, 5);
                float crackFrom = Hash(lane, board, 232) * Span, crackLength = 10f + 40f * Hash(lane, board, 233);
                if (gx - lane * 5 == 0 && Hash(lane, board, 234) < 0.3f && ((y - crackFrom) % Span + Span) % Span < crackLength)
                    (wood, height) = (wood * 0.45f, 0.1f);
                // (Worn rounder toward a board's edges.)
                if (stone == Stone.Planks && (x - from < 2f || from + width - x <= 2f)) height *= 0.75f;
                return (wood * (0.92f + 0.12f * n), Math.Clamp(height, 0f, 1f));
            }
            case Stone.Iron:
            {
                float rust = Cloud(x, y, 16, 231, Span) + 0.3f * Cloud(x, y, 4, 232, Span);
                var c = rust > 0.75f ? Vector3.Lerp(IronDark, Rust, MathF.Min(1f, (rust - 0.75f) * 3f)) : IronDark;
                return (c * (0.85f + 0.3f * n), 0.55f + 0.3f * MathF.Max(0f, rust - 0.75f) + 0.02f * n);
            }
            case Stone.Pewter:
            {
                float wear = Cloud(x, y, 16, 233, Span);
                return (Vector3.Lerp(new Vector3(0.40f, 0.42f, 0.45f), new Vector3(0.70f, 0.72f, 0.74f), MathF.Min(1f, wear * 1.5f)) * (0.92f + 0.12f * n), 0.5f + 0.2f * wear);
            }
            case Stone.Cobbles:
            {
                // Round cobbles, a cell of sixteen units each, set a little askew, in earth and moss.
                int cx = (int)(x / 16f), cy = (int)(y / 16f), cells = Span / 16;
                float best = float.MaxValue, second = float.MaxValue;
                int id = 0;
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int gx = cx + i, gy = cy + j, wx = (gx % cells + cells) % cells, wy = (gy % cells + cells) % cells;
                    float px = gx * 16 + 3 + 10 * Hash(wx, wy, 241), py = gy * 16 + 3 + 10 * Hash(wx, wy, 242);
                    float d = MathF.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    if (d < best) { second = best; best = d; id = wy * cells + wx; }
                    else if (d < second) second = d;
                }
                float gap = second - best;
                if (gap < 2.2f)
                    return (Cloud(x, y, 16, 243, Span) > 0.55f ? Vector3.Lerp(MossDeep, MossBright, n) : new Vector3(0.24f, 0.22f, 0.21f) * (0.8f + 0.4f * n), 0.1f * n);
                var tone = Vector3.Lerp(RubbleTones[6].Color, RubbleTones[0].Color, Hash(id, 0, 244)) * (0.8f + 0.25f * Hash(id, 1, 245));
                float dome = MathF.Sqrt(Math.Clamp((gap - 2.2f) / 6f, 0f, 1f));
                return (tone * (0.94f + 0.1f * n), 0.25f + 0.65f * dome + 0.02f * n);
            }
            default:
            {
                // Moss on a ledge, with dry hay through it and a stone showing here and there.
                float patch = Cloud(x, y, 16, 251, Span) + 0.4f * Cloud(x, y, 4, 252, Span);
                var green = Vector3.Lerp(MossDeep, MossBright, MathF.Min(1f, patch));
                bool hay = Hash((int)x, (int)(y / 3f), 253) < 0.18f && Cloud(x, y, 32, 254, Span) > 0.45f;
                if (hay) return (new Vector3(0.70f, 0.60f, 0.36f) * (0.8f + 0.35f * n), 0.8f + 0.2f * n);
                if (patch < 0.45f) return Rubble(x, y, n);
                return (green * (0.85f + 0.3f * n), 0.55f + 0.3f * patch * n);
            }
        }
    }

    private static int Floor(int v, int by) => (int)MathF.Floor(v / (float)by);

    // The boards of the Planks picture: where each begins, from 10 to 22 units wide, the last
    // taking what is left to the picture's edge (so it tiles).
    private static readonly int[] BoardStarts = MakeBoards();

    private static int[] MakeBoards()
    {
        var starts = new List<int>();
        for (int x = 0, k = 0; x < Span - 10; k++)
        {
            starts.Add(x);
            x += 10 + (int)(12f * Hash(k, 7, 235));
        }
        return [.. starts];
    }

    private static (int Board, int From, int Width) Board(int x)
    {
        int k = BoardStarts.Length - 1;
        while (BoardStarts[k] > x) k--;
        int end = k + 1 < BoardStarts.Length ? BoardStarts[k + 1] : Span;
        return (k, BoardStarts[k], end - BoardStarts[k]);
    }

    // Rubble: irregular rounded stones, wider than tall, in courses that wander (the nearest of a
    // grid of jittered points, the rows staggered, measured with the across squeezed). Each stone a
    // tone of its own, mottled, rounded in relief, a little lighter on top; joints thin and deep,
    // moss in a few of them. (The first version, rows of rectangles with wide black joints, read as
    // dark bricks beside the photograph.)
    private const int RubbleColumns = 7, RubbleRows = 11;

    private static (Vector3 Color, float Height) Rubble(float x, float y, float n)
    {
        const float CellW = Span / (float)RubbleColumns, CellH = Span / (float)RubbleRows, Squeeze = 0.62f;
        // (A gentle warp so no course runs straight.)
        float fx = x + (Cloud(x, y, 16, 204, Span) - 0.5f) * 5f, fy = y + (Cloud(x, y, 16, 205, Span) - 0.5f) * 3f;
        int row = (int)MathF.Floor(fy / CellH);
        float best = float.MaxValue, second = float.MaxValue;
        Vector2 middle = default;
        int id = 0;
        for (int j = -1; j <= 1; j++)
        {
            int gy = row + j, wy = (gy % RubbleRows + RubbleRows) % RubbleRows;
            float stagger = wy % 2 == 1 ? 0.5f : 0f;
            int column = (int)MathF.Floor(fx / CellW - stagger);
            for (int i = -1; i <= 2; i++)
            {
                int gx = column + i, wx = (gx % RubbleColumns + RubbleColumns) % RubbleColumns;
                float px = (gx + stagger + 0.5f + 0.6f * (Hash(wx, wy, 241) - 0.5f)) * CellW;
                float py = (gy + 0.5f + 0.35f * (Hash(wx, wy, 242) - 0.5f)) * CellH;
                float dx = (fx - px) * Squeeze, dy = fy - py, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < best) { second = best; best = d; middle = new Vector2(px, py); id = wy * RubbleColumns + wx; }
                else if (d < second) second = d;
            }
        }
        float edge = second - best; // (how far inside its stone, in units)
        float moss = Cloud(x, y, 32, 206, Span) + 0.35f * Cloud(x, y, 8, 207, Span);
        if (edge < 1.2f)
            return moss > 0.95f ? (Vector3.Lerp(MossDeep, MossBright, n), 0.15f) : (JointDark * (1.3f + 0.4f * n), 0.03f * n);
        float pick = Hash(id, 0, 208), sum = 0f;
        var tone = RubbleTones[^1].Color;
        foreach (var (color, share) in RubbleTones)
        {
            sum += share;
            if (pick < sum) { tone = color; break; }
        }
        var c = tone * (0.9f + 0.18f * Hash(id, 1, 209)) * (0.88f + 0.18f * Cloud(x, y, 4, 210, Span) + 0.06f * n);
        // (Washes of rust-pink in patches, as on the photograph's plastered stretches.)
        float stain = Cloud(x, y, 32, 217, Span);
        if (stain > 0.68f) c = Vector3.Lerp(c, new Vector3(0.66f, 0.47f, 0.43f), MathF.Min(0.45f, (stain - 0.68f) * 2.2f));
        // Rounded: a dome from the joint, each stone standing out its own amount, its face rough;
        // a little lighter on top, the upper edge lit as the photograph's dry brush (gentler now
        // the light follows the relief).
        float up = Math.Clamp((fy - middle.Y) / (CellH * 0.5f), -1f, 1f);
        c *= 1f + 0.06f * up;
        if (edge < 3.2f) c *= up > 0f ? 1.1f : 0.9f;
        float dome = MathF.Sqrt(Math.Clamp((edge - 1.2f) / 7f, 0f, 1f));
        float height = (0.2f + 0.6f * dome) * (0.75f + 0.35f * Hash(id, 2, 236)) + 0.07f * Cloud(x, y, 4, 237, Span) + 0.01f * n;
        if (Hash((int)(x / 2f), (int)(y / 2f), 218) < 0.006f) (c, height) = (c * 0.86f, height - 0.06f);
        return (c, Math.Clamp(height, 0f, 1f));
    }

    // Soft clouds: value noise `cell` texels across, wrapping round the picture.
    private static float Cloud(float x, float y, int cell, int seed, int period = Old)
    {
        int cells = period / cell;
        float fx = x / cell, fy = y / cell;
        int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
        float tx = fx - x0, ty = fy - y0;
        tx *= tx * (3 - 2 * tx);
        ty *= ty * (3 - 2 * ty);
        float Corner(int i, int j) => Hash(((x0 + i) % cells + cells) % cells, ((y0 + j) % cells + cells) % cells, seed);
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
