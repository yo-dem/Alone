using System.Numerics;
using Alone.World;

namespace Alone.Rendering;

/// <summary>
/// Models of the materials as things you hold, see lying on the ground and in the inventory
/// (object vertex layout, centred on the origin, about one unit across): a wood block with bark
/// sides and rings on its ends, a speckled stone block, a glowing crystal block, pixel-art grass and reed seeds extruded into relief (held in glass jars, see <see cref="SeedJar"/>); and the plain cube of a chip,
/// white, to be tinted.
/// </summary>
internal static class ItemMeshes
{
    public static List<float> Chip()
    {
        var m = new MeshBuilder();
        m.Box(new Vector3(-0.5f), new Vector3(0.5f), Vector3.One);
        return m.Vertices;
    }

    /// <summary>
    /// A material's model as it is held and in the inventory: seeds in their jar, filled to a
    /// <paramref name="level"/> (<see cref="JarLevel"/>), the others as <see cref="Item"/>.
    /// </summary>
    public static List<float> Carried(Resource resource, int level = JarLevels - 1) => resource switch
    {
        Resource.Seeds => SeedJar(GrassSeeds, level).Solid,
        Resource.ReedSeeds => SeedJar(ReedSeeds, level).Solid,
        _ => Item(resource),
    };

    /// <summary>How full a jar looks: low, half or full.</summary>
    public const int JarLevels = 3;

    /// <summary>The level a jar of <paramref name="count"/> seeds shows: low up to 30, half up to 60, full beyond.</summary>
    public static int JarLevel(int count) => count <= 30 ? 0 : count <= 60 ? 1 : 2;

    /// <summary>
    /// The see-through part of a material's model, drawn after its solid part with the glass shading
    /// (or null): the glass block's panes, and, when <paramref name="carried"/>, the seed jar's glass.
    /// </summary>
    public static List<float>? GlassOf(Resource resource, bool carried) => resource switch
    {
        Resource.Glass => GlassPanes(),
        Resource.Seeds or Resource.ReedSeeds when carried => SeedJar(GrassSeeds, 0).Glass, // (the same glass for both)
        _ => null,
    };

    private static List<float> GlassPanes()
    {
        var m = new MeshBuilder();
        m.Box(new Vector3(-0.47f), new Vector3(0.47f), new Vector3(0.82f, 0.93f, 1.0f));
        return m.Vertices;
    }

    public static List<float> Item(Resource resource)
    {
        var m = new MeshBuilder();
        switch (resource)
        {
            case Resource.Wood:
            {
                // A log section in 4×4×4 voxels: bark on the sides, rings on the ends.
                var bark = new Vector3(0.34f, 0.23f, 0.21f);
                var light = new Vector3(0.70f, 0.52f, 0.38f);
                var dark = new Vector3(0.56f, 0.40f, 0.30f);
                Voxels(m, (x, y, z, h) =>
                {
                    bool side = x == 0 || x == 3 || z == 0 || z == 3;
                    if (side) return (bark * (0.8f + 0.35f * h) * (x % 2 == 0 ? 1f : 0.9f), 0f);
                    return (((x + z) % 2 == 0 ? light : dark) * (0.92f + 0.12f * h), 0f); // the rings of the end grain
                });
                break;
            }
            case Resource.Stone:
            {
                var stone = new Vector3(0.54f, 0.50f, 0.58f);
                Voxels(m, (_, _, _, h) => (stone * (h < 0.15f ? 0.7f : 0.82f + 0.3f * h), 0f));
                break;
            }
            case Resource.Seeds:
                Seeds(m, GrassSeeds);
                break;
            case Resource.ReedSeeds:
                Seeds(m, ReedSeeds);
                break;
            case Resource.Glass:
            {
                // A pale frame along the edges; the panes are glass (GlassOf).
                const float t = 0.07f;
                var frame = new Vector3(0.78f, 0.86f, 0.96f);
                foreach (float a in (ReadOnlySpan<float>)[-0.5f, 0.5f - t])
                foreach (float b in (ReadOnlySpan<float>)[-0.5f, 0.5f - t])
                {
                    m.Box(new Vector3(-0.5f, a, b), new Vector3(0.5f, a + t, b + t), frame, 0.15f);
                    m.Box(new Vector3(a, -0.5f, b), new Vector3(a + t, 0.5f, b + t), frame, 0.15f);
                    m.Box(new Vector3(a, b, -0.5f), new Vector3(a + t, b + t, 0.5f), frame, 0.15f);
                }
                break;
            }
            case Resource.Fruit when RoundFruit:
            {
                // A round fruit of light: an apple (broad shoulders, a deep dimple round the stalk,
                // five soft lobes underneath), deep red and darker below, streaked, yellow in the
                // dimple, with a glint of light on one shoulder (painted on: it turns with the fruit),
                // a crooked stalk and a folded teal leaf.
                var skin = new Vector3(0.86f, 0.07f, 0.09f);
                var blush = new Vector3(0.95f, 0.72f, 0.22f);
                var glintFrom = Vector3.Normalize(new Vector3(-0.3f, 0.55f, 0.78f));
                const int around = 24, rings = 14;
                // (u: 0 at the bottom, 1 at the top; v: once round.)
                Vector3 Skin(float u, float v)
                {
                    float polar = u * MathF.PI, sin = MathF.Sin(polar), cos = -MathF.Cos(polar);
                    float lobes = 1f + 0.05f * MathF.Cos(v * MathF.Tau * 5f) * (1f - u) * (1f - u);
                    float radius = 0.4f * sin * (1f + 0.2f * cos) * lobes;
                    float dimple = MathF.Exp(-sin * sin / 0.14f) * (cos > 0f ? -0.12f : 0.06f);
                    return new Vector3(MathF.Cos(v * MathF.Tau) * radius, 0.38f * cos + dimple - FruitDrop, MathF.Sin(v * MathF.Tau) * radius);
                }
                void Corner(int i, int j)
                {
                    float u = i / (float)rings, v = j / (float)around;
                    // (The normal from the surface's slopes; at the ends, straight up or down.)
                    float u0 = MathF.Max(u - 0.01f, 0.002f), u1 = MathF.Min(u + 0.01f, 0.998f);
                    var normal = Vector3.Cross(Skin(u1, v) - Skin(u0, v), Skin(u, v + 0.01f) - Skin(u, v - 0.01f));
                    normal = normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) : new Vector3(0, u < 0.5f ? -1 : 1, 0);
                    float streaks = 1f + 0.07f * MathF.Sin(v * MathF.Tau * 9f + 4f * u) * MathF.Sin(u * MathF.PI);
                    var color = skin * (0.62f + 0.5f * u) * streaks;
                    color = Vector3.Lerp(color, blush, 0.8f * Math.Clamp((u - 0.86f) / 0.12f, 0f, 1f));
                    float facing = MathF.Max(Vector3.Dot(normal, glintFrom), 0f);
                    float glint = MathF.Min(1.5f * MathF.Pow(facing, 16f), 1f);
                    m.Vertex(Skin(u, v), normal, Vector3.Lerp(color, Vector3.One, 0.9f * glint), 0.10f + 0.08f * u + 0.5f * glint);
                }
                for (int i = 0; i < rings; i++)
                for (int j = 0; j < around; j++)
                {
                    Corner(i, j); Corner(i + 1, j); Corner(i + 1, j + 1);
                    Corner(i, j); Corner(i + 1, j + 1); Corner(i, j + 1);
                }
                m.OrientedBox(new Vector3(0.03f, 0.35f, 0.01f), new Vector3(0.032f, 0, 0), new Vector3(0.035f, 0.16f, 0.012f), new Vector3(0, 0, 0.032f),
                    new Vector3(0.24f, 0.15f, 0.2f));
                // The leaf: a pointed blade folded along its midrib, seen from both sides.
                Vector3 light = new(0.24f, 0.8f, 0.68f), dark = new(0.14f, 0.58f, 0.52f);
                Vector3 foot = new(0.05f, 0.44f, 0f), rib = new(0.19f, 0.49f, 0f), tip = new(0.36f, 0.48f, 0.02f);
                Vector3 left = new(0.19f, 0.54f, -0.085f), right = new(0.2f, 0.53f, 0.085f);
                foreach (var (a, b, c, shade) in (ReadOnlySpan<(Vector3, Vector3, Vector3, Vector3)>)
                    [(foot, left, rib, light), (left, tip, rib, light), (foot, rib, right, dark), (rib, tip, right, dark)])
                {
                    m.Triangle(a, b, c, shade, 0.3f);
                    m.Triangle(a, c, b, shade, 0.3f);
                }
                break;
            }
            case Resource.Fruit:
            {
                // A round fruit of light: a 4×4×4 cube of voxels without its corners, coral glowing
                // warmer toward the top, a dark stalk and a small teal leaf.
                var skin = new Vector3(0.95f, 0.33f, 0.30f);
                const float size = FruitVoxel;
                for (int y = 0; y < 4; y++)
                for (int z = 0; z < 4; z++)
                for (int x = 0; x < 4; x++)
                {
                    int ends = (x is 0 or 3 ? 1 : 0) + (y is 0 or 3 ? 1 : 0) + (z is 0 or 3 ? 1 : 0);
                    if (ends == 3) continue;
                    var min = new Vector3(x - 2, y - 2, z - 2) * size + new Vector3(0, -FruitDrop, 0);
                    float up = y / 3f;
                    m.Box(min, min + new Vector3(size), skin * (0.75f + 0.35f * up) * ((x + y + z) % 2 == 0 ? 1f : 0.93f), 0.25f + 0.2f * up);
                }
                m.Box(FruitStalk.Min, FruitStalk.Max, new Vector3(0.24f, 0.15f, 0.2f));
                m.Box(FruitLeaf.Min, FruitLeaf.Max, new Vector3(0.2f, 0.75f, 0.66f), 0.3f);
                break;
            }
            default:
            {
                // The crystal block as it is placed: violet glass glowing brighter toward the middle
                // of each face (like BlockRenderer's crystal).
                Voxels(m, (x, y, z, h) =>
                {
                    bool rim = (x == 0 || x == 3 ? 1 : 0) + (y == 0 || y == 3 ? 1 : 0) + (z == 0 || z == 3 ? 1 : 0) >= 2;
                    return (Blocks.CrystalLight * (rim ? 0.75f : 1f) * (0.9f + 0.2f * h), rim ? 0.55f : 0.8f);
                });
                break;
            }
        }
        return m.Vertices;
    }

    // A seed grain: a lozenge on the pixel grid, centred at (X, Y) in pixels (y down), turned by
    // Angle, of the palette's first or second colour.
    private readonly record struct Grain(float X, float Y, float Angle, bool Second);

    /// <summary>The colours of a kind of seeds: outline, the two grain colours, the glint, and the twine round its jar.</summary>
    private readonly record struct SeedPalette(Vector3 Outline, Vector3 First, Vector3 Second, Vector3 Glint, Vector3 Twine);

    // Grass seeds: teal and violet; reed seeds: rust and amber with a cream glint (the reeds'
    // bulrush heads), their jar tied with teal twine, so the two jars tell apart at a glance.
    private static readonly SeedPalette GrassSeeds = new(new(0.20f, 0.13f, 0.30f), new(0.30f, 0.85f, 0.75f), new(0.66f, 0.46f, 1.0f), new(0.92f, 0.95f, 1.0f), new(0.62f, 0.42f, 0.66f));
    private static readonly SeedPalette ReedSeeds = new(new(0.18f, 0.08f, 0.10f), new(0.86f, 0.40f, 0.26f), new(1.0f, 0.70f, 0.32f), new(1.0f, 0.94f, 0.84f), new(0.30f, 0.62f, 0.66f));

    // Seeds as they lie on the ground and in the inventory: the pixel-art icon (four lozenge grains
    // on a 16×16 grid, outlined dark, of the palette's two colours with a pale glint) extruded into
    // relief, each grain thickest along its middle, one unit across.
    private static void Seeds(MeshBuilder m, SeedPalette palette)
    {
        Grain[] grains = [new(4.5f, 10.5f, -0.7f, false), new(11f, 11f, 0.9f, true), new(6.5f, 4.5f, 0.35f, true), new(12.5f, 4.5f, -1.2f, false)];
        SeedPixels(m, grains, palette, 0, 16, Matrix4x4.CreateScale(1f / 16) * Matrix4x4.CreateTranslation(-0.5f, 0.5f, 0));
    }

    /// <summary>
    /// The seeds as they are held: a squat glass jar (cubic, or round and faceted: <see cref="JarSides"/>) with a wooden lid and a twine band,
    /// filled with glowing grains to a level (low, half, full: <see cref="JarLevel"/>). Two meshes:
    /// the solid parts, and the glass (drawn after them, see-through, with the object shader's glass mode).
    /// </summary>
    private static (List<float> Solid, List<float> Glass) SeedJar(SeedPalette palette, int level)
    {
        const int sides = JarSides;
        var solid = new MeshBuilder();
        var glass = new MeshBuilder();

        // The glass: a bevelled foot, straight sides, a shoulder, a short neck and a thick lip.
        var tint = new Vector3(0.75f, 0.85f, 1.0f);
        Lathe(glass, [(0f, -0.5f), (0.30f, -0.5f), (0.34f, -0.45f), (0.34f, 0.10f), (0.27f, 0.22f), (0.23f, 0.26f), (0.23f, 0.31f), (0.26f, 0.32f), (0.26f, 0.36f), (0.21f, 0.36f)],
            sides, tint, 0f);
        // Light caught along one side: a broad streak and a thin one.
        float faceAngle = MathF.Round(2.1f / (MathF.Tau / sides)) * MathF.Tau / sides;
        var normal = new Vector3(MathF.Cos(faceAngle), 0, MathF.Sin(faceAngle));
        var along = new Vector3(-normal.Z, 0, normal.X);
        for (int k = 0; k < 2; k++)
        {
            float offset = (k == 0 ? -0.2f : -0.07f) * (sides == 4 ? 1f : 0.4f), w = k == 0 ? 0.025f : 0.012f;
            float y0 = k == 0 ? -0.36f : -0.1f, y1 = k == 0 ? 0.04f : 0.06f;
            var across = along * w;
            var c0 = normal * 0.343f + along * offset + new Vector3(0, y0, 0);
            var c1 = normal * 0.343f + along * offset + new Vector3(0, y1, 0);
            glass.Triangle(c0 - across, c1 + across, c1 - across, Vector3.One, 1f);
            glass.Triangle(c0 - across, c0 + across, c1 + across, Vector3.One, 1f);
        }

        // The lid: a wooden cap over the lip, a lighter ring on top, and a knob.
        var wood = new Vector3(0.56f, 0.40f, 0.30f);
        var bark = new Vector3(0.34f, 0.23f, 0.21f);
        Lathe(solid, [(0f, 0.34f), (0.285f, 0.34f), (0.285f, 0.43f), (0.25f, 0.46f), (0f, 0.46f)], sides, bark, 0f);
        Lathe(solid, [(0.23f, 0.461f), (0.17f, 0.461f)], sides, wood * 1.15f, 0f);
        Lathe(solid, [(0f, 0.46f), (0.08f, 0.46f), (0.08f, 0.51f), (0.05f, 0.53f), (0f, 0.53f)], sides, wood, 0f);
        // Twine tied round the neck.
        Lathe(solid, [(0f, 0.255f), (0.245f, 0.255f), (0.245f, 0.30f), (0f, 0.30f)], sides, palette.Twine, 0f);

        // The grains, up to the level's height (the full jar to the shoulder), as many as fill it
        // that far, each turned its own way, kept clear of the glass.
        var random = new Random(11);
        float top = level switch { 0 => -0.26f, 1 => -0.06f, _ => 0.12f };
        int count = (int)(240f * (top + 0.42f));
        Grain[] grain = [new(0, 0, 0, false)];
        Grain[] second = [new(0, 0, 0, true)];
        const float inside = 0.34f - 0.08f; // the glass's apothem, less a grain's half-length
        for (int i = 0; i < count; i++)
        {
            float x, z;
            do (x, z) = ((random.NextSingle() * 2f - 1f) * inside, (random.NextSingle() * 2f - 1f) * inside);
            while (!InsidePolygon(x, z, sides, inside));
            float y = -0.42f + (top + 0.42f) * random.NextSingle();
            var turn = Quaternion.CreateFromYawPitchRoll(random.NextSingle() * MathF.Tau, (random.NextSingle() - 0.5f) * 2.4f, random.NextSingle() * MathF.Tau);
            var place = Matrix4x4.CreateScale(0.02f) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(x, y, z);
            SeedPixels(solid, i % 2 == 0 ? grain : second, palette, -5, 5, place);
        }
        return (solid.Vertices, glass.Vertices);
    }

    // The seed jar's facets round its axis: 4 makes it cubic, 10 a round faceted jar.
    private const int JarSides = 4;

    // Whether (x, z) is inside the regular polygon of Lathe with this apothem.
    private static bool InsidePolygon(float x, float z, int sides, float apothem)
    {
        for (int k = 0; k < sides; k++)
        {
            float a = k * MathF.Tau / sides;
            if (x * MathF.Cos(a) + z * MathF.Sin(a) > apothem) return false;
        }
        return true;
    }

    /// <summary>
    /// Grains drawn on a pixel grid (pixels <paramref name="from"/>..<paramref name="to"/> each way),
    /// extruded: one box per pixel, the outline thin and the grain thickening toward its middle.
    /// <paramref name="place"/> maps pixel space (x right, y up, z out; pixel (px, py) centred at
    /// (px + 0.5, -(py + 0.5))) into the model.
    /// </summary>
    private static void SeedPixels(MeshBuilder m, Grain[] grains, SeedPalette palette, int from, int to, Matrix4x4 place)
    {
        const float halfLength = 3.9f, halfWidth = 2.1f;
        for (int py = from; py < to; py++)
        for (int px = from; px < to; px++)
        {
            Vector3? color = null;
            float emissive = 0f, thickness = 0f;
            foreach (var g in grains)
            {
                float dx = px + 0.5f - g.X, dy = py + 0.5f - g.Y;
                float u = dx * MathF.Cos(g.Angle) + dy * MathF.Sin(g.Angle), v = -dx * MathF.Sin(g.Angle) + dy * MathF.Cos(g.Angle);
                float d = MathF.Abs(u) / halfLength + MathF.Abs(v) / halfWidth; // 1 on the lozenge's edge
                if (d > 1f) continue;
                thickness = 0.6f + 2.2f * MathF.Sqrt(MathF.Max(1f - d, 0f)); // half-thickness, in pixels
                if (d > 0.8f) color = palette.Outline;
                else
                {
                    bool shine = u > 0.3f && u < 1.8f && v < 0f && v > -1.1f;
                    color = shine ? palette.Glint : g.Second ? palette.Second : palette.First;
                    emissive = shine ? 0.6f : 0.35f;
                }
                break;
            }
            if (color is not { } c) continue;
            var center = Vector3.Transform(new Vector3(px + 0.5f, -(py + 0.5f), 0), place);
            m.OrientedBox(center,
                Vector3.TransformNormal(new Vector3(0.5f, 0, 0), place),
                Vector3.TransformNormal(new Vector3(0, 0.5f, 0), place),
                Vector3.TransformNormal(new Vector3(0, 0, thickness), place), c, emissive);
        }
    }

    /// <summary>
    /// A faceted solid of revolution around the Y axis: the profile's (radius, height) points from
    /// bottom to top, turned through <paramref name="sides"/> flat facets, faces wound outward. The
    /// radius is the apothem (to the middle of a facet), and facet k faces the angle k·τ/sides, so
    /// four sides make a square aligned with the axes.
    /// </summary>
    private static void Lathe(MeshBuilder m, (float R, float Y)[] profile, int sides, Vector3 color, float emissive)
    {
        profile = profile.Select(p => (p.R / MathF.Cos(MathF.PI / sides), p.Y)).ToArray();
        for (int k = 0; k < sides; k++)
        {
            float a0 = (k - 0.5f) * MathF.Tau / sides, a1 = (k + 0.5f) * MathF.Tau / sides;
            var d0 = new Vector3(MathF.Cos(a0), 0, MathF.Sin(a0));
            var d1 = new Vector3(MathF.Cos(a1), 0, MathF.Sin(a1));
            var mid = Vector3.Normalize(d0 + d1);
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                var (r0, y0) = profile[i];
                var (r1, y1) = profile[i + 1];
                // Outward, the profile's tangent turned a quarter to the right.
                var outward = mid * (y1 - y0) - Vector3.UnitY * (r1 - r0);
                Vector3 p00 = d0 * r0 + Vector3.UnitY * y0, p10 = d1 * r0 + Vector3.UnitY * y0;
                Vector3 p01 = d0 * r1 + Vector3.UnitY * y1, p11 = d1 * r1 + Vector3.UnitY * y1;
                Face(p00, p10, p11, outward);
                if (r1 > 0f) Face(p00, p11, p01, outward);
            }
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            if ((b - a).LengthSquared() < 1e-10f || (c - a).LengthSquared() < 1e-10f || (c - b).LengthSquared() < 1e-10f) return;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0) (b, c) = (c, b);
            m.Triangle(a, b, c, color, emissive);
        }
    }

    // A trial (7 October 2026): the fruit as a round apple, to go with the rounded crowns.
    // ALONE_FRUIT=cubes brings back the one made of cubes.
    private static readonly bool RoundFruit = Environment.GetEnvironmentVariable("ALONE_FRUIT") != "cubes";

    // The fruit's voxels, how far its ball hangs below the middle (room for the stalk), its stalk and its leaf.
    private const float FruitVoxel = 0.2f, FruitDrop = 0.06f;
    private static readonly (Vector3 Min, Vector3 Max) FruitStalk = (new(-0.04f, 0.32f, -0.04f), new(0.04f, 0.5f, 0.04f));
    private static readonly (Vector3 Min, Vector3 Max) FruitLeaf = (new(0.04f, 0.4f, -0.07f), new(0.3f, 0.46f, 0.07f));

    // The outer voxels of a 4×4×4 cube, each coloured by `shade(x, y, z, random 0..1)` (colour, emissive).
    private static void Voxels(MeshBuilder m, Func<int, int, int, float, (Vector3 Color, float Emissive)> shade)
    {
        const int n = 4;
        const float size = 1f / n;
        var random = new Random(7);
        for (int y = 0; y < n; y++)
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            bool outer = x == 0 || y == 0 || z == 0 || x == n - 1 || y == n - 1 || z == n - 1;
            float h = random.NextSingle();
            if (!outer) continue;
            var min = new Vector3(x, y, z) * size - new Vector3(0.5f);
            var (color, emissive) = shade(x, y, z, h);
            m.Box(min, min + new Vector3(size), color, emissive);
        }
    }
}
