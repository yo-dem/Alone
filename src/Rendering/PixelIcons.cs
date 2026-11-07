using System.Numerics;

namespace Alone.Rendering;

/// <summary>
/// Small flat icons in pixel art for the HUD's corner (7 November 2026: "prova a usare icone 2d in pixel art per mela e termometro"; until then
/// the turning models of voxels, IconRenderer): grids of colours, null where clear, drawn a square of the HUD per pixel
/// (Game.DrawCornerSprites). Worked out from shapes rather than drawn by hand, so a size changes with a number: a lit side up on the left,
/// a dark outline round all.
/// </summary>
public static class PixelIcons
{
    private static readonly Vector4 Outline = Rgb(42, 16, 34);

    /// <summary>The apple, 16 by 17: a coral body lit from the top left, with a dimple, a brown stalk and a green leaf.</summary>
    public static readonly Vector4?[,] Apple = MakeApple();

    /// <summary>
    /// The thermometer, 8 by 17: a glass tube with notches, the bulb at its foot; red in the tube up to <paramref name="level"/> (0 empty,
    /// 1 full).
    /// </summary>
    public static Vector4?[,] Thermometer(float level)
    {
        const int w = 8, h = 17;
        var inside = new bool[w, h];
        var colour = new Vector4?[w, h];
        var red = Rgb(226, 58, 62); var redLit = Rgb(255, 140, 130); var redDark = Rgb(156, 30, 46);
        var glass = Rgb(214, 218, 240); var glassDark = Rgb(150, 156, 196);
        int top = 1, foot = 10; // the tube's rows
        int filled = foot - (int)MathF.Round(Math.Clamp(level, 0f, 1f) * (foot - top));
        for (int y = top; y <= foot; y++)
        for (int x = 2; x <= 4; x++)
        {
            inside[x, y] = true;
            colour[x, y] = y >= filled && x is 3 ? red : x == 2 ? glass : x == 3 ? glass : glassDark;
            if (y >= filled && x == 2) colour[x, y] = redLit;
            if (y >= filled && x == 4) colour[x, y] = redDark;
        }
        // The bulb, round at the foot.
        for (int y = 9; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float dx = x - 3f, dy = y - 12.3f;
            if (dx * dx + dy * dy > 2.75f * 2.75f) continue;
            inside[x, y] = true;
            colour[x, y] = dx + dy < -2.2f ? redLit : dx + dy > 1.6f ? redDark : red;
        }
        var icon = Outlined(inside, colour);
        // Notches beside the tube.
        foreach (int y in (ReadOnlySpan<int>)[2, 4, 6, 8]) icon[6, y] = glassDark;
        return icon;
    }

    private static Vector4?[,] MakeApple()
    {
        const int n = 16, rows = 17;
        var inside = new bool[n, rows];
        var colour = new Vector4?[n, rows];
        var lit = Rgb(255, 176, 160); var bright = Rgb(244, 98, 86); var body = Rgb(222, 70, 70); var dark = Rgb(150, 34, 52);
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < n; x++)
        {
            float nx = (x - 7.5f) / 6.6f, ny = (y - 9.6f) / 6.1f;
            if (nx * nx + ny * ny > 1f) continue;
            if (y <= 4 && MathF.Abs(x - 7.5f) < 1f) continue; // the dimple at the top
            inside[x, y] = true;
            float light = -0.62f * nx - 0.78f * ny;
            colour[x, y] = light > 0.62f ? lit : light > 0.2f ? bright : light < -0.5f ? dark : body;
        }
        // The stalk and the leaf.
        var stalk = Rgb(112, 72, 42); var leaf = Rgb(110, 186, 92); var leafDark = Rgb(58, 120, 66);
        foreach (var (x, y) in (ReadOnlySpan<(int, int)>)[(7, 1), (7, 2), (8, 3), (8, 4)]) { inside[x, y] = true; colour[x, y] = stalk; }
        foreach (var (x, y) in (ReadOnlySpan<(int, int)>)[(9, 1), (10, 1), (11, 1), (10, 2), (11, 2), (12, 2), (9, 2)])
        {
            inside[x, y] = true;
            colour[x, y] = y == 1 ? leaf : leafDark;
        }
        return Outlined(inside, colour);
    }

    // The outline: every clear pixel beside a filled one (not across corners).
    private static Vector4?[,] Outlined(bool[,] inside, Vector4?[,] colour)
    {
        int w = inside.GetLength(0), h = inside.GetLength(1);
        var icon = (Vector4?[,])colour.Clone();
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (inside[x, y]) continue;
            bool by = x > 0 && inside[x - 1, y] || x < w - 1 && inside[x + 1, y] || y > 0 && inside[x, y - 1] || y < h - 1 && inside[x, y + 1];
            if (by) icon[x, y] = Outline;
        }
        return icon;
    }

    private static Vector4 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f, 1f);
}
