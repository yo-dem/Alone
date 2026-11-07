using System.Numerics;
using Alone.Rendering;

static partial class Checks
{
    // The corner's pixel icons (7 November 2026): the apple, from the voxel apple, filled and outlined inside its square; the thermometer as drawn.
    // ALONE_PRINT_ICONS=1 prints them as letters (by brightness) to look at.
    public static void PixelIconShapes()
    {
        foreach (var (name, icon) in new[] { ("mela", PixelIcons.Apple), ("termometro", PixelIcons.Thermometer) })
        {
            int w = icon.GetLength(0), h = icon.GetLength(1), filled = 0, edge = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (icon[x, y] is null) continue;
                filled++;
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) edge++;
            }
            if (Environment.GetEnvironmentVariable("ALONE_PRINT_ICONS") == "1")
            for (int y = 0; y < h; y++)
            {
                var line = new System.Text.StringBuilder("        ");
                for (int x = 0; x < w; x++)
                    line.Append(icon[x, y] is not { } c ? '.' : c.X > c.Y * 1.6f && c.X > c.Z * 1.6f ? (c.X > 0.75f ? 'R' : 'r') : c.Y > c.X ? 'g' : (c.X + c.Y + c.Z) < 0.5f ? '#' : 'o');
                Console.WriteLine(line);
            }
            Require(filled > w * h / 3, $"{name}: solo {filled} pixel pieni su {w * h}");
            if (name == "mela") Require(edge == 0, $"mela: {edge} pixel sul bordo (tagliata)");
        }
    }
}
