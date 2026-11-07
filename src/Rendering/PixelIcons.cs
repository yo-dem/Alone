using System.Numerics;

namespace Alone.Rendering;

/// <summary>
/// Small flat icons in pixel art for the HUD's corner (7 November 2026: "prova a usare icone 2d in pixel art per mela e termometro"; until then
/// the turning models of voxels, IconRenderer): grids of colours, null where clear, drawn a square of the HUD per pixel (Game.DrawSprite).
/// The apple is the old voxel apple seen at its best turn, worked out once by casting a ray per pixel through its cubes ("preferivo una
/// ricostruzione che rappresentasse un frame tra i migliori della precedente mela 3d"); the thermometer is drawn by hand after the user's
/// picture (a navy outline, a pale blue tube with a white streak and notches, red to half way, a round orange bulb).
/// </summary>
public static class PixelIcons
{
    /// <summary>The apple, <see cref="AppleSize"/> square.</summary>
    public static readonly Vector4?[,] Apple = MakeApple();
    public const int AppleSize = 20;

    /// <summary>The thermometer, 13 by 29, after the user's picture (8 November 2026).</summary>
    public static readonly Vector4?[,] Thermometer = FromRows(
    [
        ".....NNN.....",
        "....NWLBN....",
        "...NWLLLBN...",
        "...NWLLNNN...",
        "...NWLLLBN...",
        "...NWLLLBN...",
        "...NWLLNNN...",
        "...NWLLLBN...",
        "...NWLLLBN...",
        "...NWLLNNN...",
        "...NWROORN...",
        "...NWROORN...",
        "...NWRONNN...",
        "...NWROORN...",
        "...NWROORN...",
        "...NWRONNN...",
        "...NWROORN...",
        "...NWROORN...",
        "...NWRONNN...",
        "...NWROORN...",
        "..NRWOOORRN..",
        ".NRWOOOOORRN.",
        "NRWOOOOOOORRN",
        "NRWOOOOOOORRN",
        "NRWOOOOOOORRN",
        "NRWWOOOOOORRN",
        ".NRWWWOOOORN.",
        "..NRRRRRRRN..",
        "...NNNNNNN...",
    ], new()
    {
        ['N'] = Rgb(30, 36, 78), ['W'] = Rgb(244, 250, 255), ['L'] = Rgb(196, 230, 248), ['B'] = Rgb(96, 172, 222),
        ['R'] = Rgb(236, 44, 30), ['O'] = Rgb(255, 104, 22),
    });

    private static Vector4?[,] FromRows(string[] rows, Dictionary<char, Vector4> colours)
    {
        var icon = new Vector4?[rows[0].Length, rows.Length];
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            if (colours.TryGetValue(rows[y][x], out var c)) icon[x, y] = c;
        return icon;
    }

    // The voxel apple of ItemMeshes (a 4×4×4 cube of 0.2 m voxels without its corners, coral brighter toward the top, every other voxel a
    // shade darker; a dark stalk and a teal leaf), turned as the icons turned it (a tilt of 0.45 rad toward the eye) at AppleTurn round its
    // upright, the turn that showed the leaf and two faces; each pixel the face its ray meets first, lit by the face's way (top, toward the light,
    // away), then a dark outline.
    private const float AppleTurn = 0.6f, AppleTilt = 0.45f;
    private static Vector4?[,] MakeApple()
    {
        const float voxel = 0.2f, drop = 0.06f;
        var boxes = new List<(Vector3 Min, Vector3 Max, Vector3 Colour, float Glow)>();
        var skin = new Vector3(0.95f, 0.33f, 0.30f);
        for (int y = 0; y < 4; y++)
        for (int z = 0; z < 4; z++)
        for (int x = 0; x < 4; x++)
        {
            if ((x is 0 or 3 ? 1 : 0) + (y is 0 or 3 ? 1 : 0) + (z is 0 or 3 ? 1 : 0) == 3) continue;
            var min = new Vector3(x - 2, y - 2, z - 2) * voxel + new Vector3(0f, -drop, 0f);
            float up = y / 3f;
            boxes.Add((min, min + new Vector3(voxel), skin * (0.75f + 0.35f * up) * ((x + y + z) % 2 == 0 ? 1f : 0.93f), 0.25f + 0.2f * up));
        }
        boxes.Add((new(-0.04f, 0.32f, -0.04f), new(0.04f, 0.5f, 0.04f), new(0.24f, 0.15f, 0.2f), 0f));
        boxes.Add((new(0.04f, 0.4f, -0.07f), new(0.3f, 0.46f, 0.07f), new(0.2f, 0.75f, 0.66f), 0.3f));

        // From the screen into the apple's own frame: the turn undone (a rotation: its transpose).
        var turn = Matrix4x4.CreateRotationY(AppleTurn) * Matrix4x4.CreateRotationX(AppleTilt);
        var back = Matrix4x4.Transpose(turn);
        var light = Vector3.Normalize(new Vector3(-0.5f, 0.8f, 0.6f)); // (from the top left, toward the eye)
        const int n = AppleSize;
        const float span = 1.5f; // (metres across the icon)
        var inside = new bool[n, n];
        var colour = new Vector4?[n, n];
        for (int py = 0; py < n; py++)
        for (int px = 0; px < n; px++)
        {
            float sx = ((px + 0.5f) / n - 0.5f) * span, sy = (0.5f - (py + 0.5f) / n) * span + 0.02f;
            var from = Vector3.Transform(new Vector3(sx, sy, 5f), back);
            var way = Vector3.TransformNormal(-Vector3.UnitZ, back);
            float nearest = float.MaxValue; Vector3 normal = default; int hit = -1;
            for (int b = 0; b < boxes.Count; b++)
                if (Ray(from, way, boxes[b].Min, boxes[b].Max, out float t, out var face) && t < nearest) (nearest, normal, hit) = (t, face, b);
            if (hit < 0) continue;
            inside[px, py] = true;
            float shade = 0.45f + 0.55f * MathF.Max(0f, Vector3.Dot(Vector3.TransformNormal(normal, turn), light));
            var c = boxes[hit].Colour * (0.3f + 0.6f * shade + 0.6f * boxes[hit].Glow);
            colour[px, py] = new Vector4(Vector3.Min(c, Vector3.One), 1f);
        }
        return Outlined(inside, colour, Rgb(42, 16, 34));
    }

    // A ray against a box: where it first enters (t along it) and the face it enters by.
    private static bool Ray(Vector3 from, Vector3 way, Vector3 min, Vector3 max, out float t, out Vector3 face)
    {
        float near = float.MinValue, far = float.MaxValue;
        face = default; t = 0f;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = from[axis], d = way[axis], lo = min[axis], hi = max[axis];
            if (MathF.Abs(d) < 1e-6f)
            {
                if (o < lo || o > hi) return false;
                continue;
            }
            float t0 = (lo - o) / d, t1 = (hi - o) / d;
            var n = Vector3.Zero;
            n[axis] = -1f;
            if (t0 > t1) { (t0, t1) = (t1, t0); n[axis] = 1f; }
            if (t0 > near) (near, face) = (t0, n);
            far = MathF.Min(far, t1);
            if (near > far) return false;
        }
        t = near;
        return near > 0f;
    }

    // The outline: every clear pixel beside a filled one (not across corners).
    private static Vector4?[,] Outlined(bool[,] inside, Vector4?[,] colour, Vector4 outline)
    {
        int w = inside.GetLength(0), h = inside.GetLength(1);
        var icon = (Vector4?[,])colour.Clone();
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (inside[x, y]) continue;
            if (x > 0 && inside[x - 1, y] || x < w - 1 && inside[x + 1, y] || y > 0 && inside[x, y - 1] || y < h - 1 && inside[x, y + 1]) icon[x, y] = outline;
        }
        return icon;
    }

    private static Vector4 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f, 1f);
}
