using System.Numerics;

namespace Alone.World;

/// <summary>
/// C# mirror of the ground material functions in the terrain shader (<c>hash13</c>,
/// <c>noise2</c>, <c>grassColor</c>, <c>rockSand</c> in TerrainShaders.Materials), so grass
/// blades can be coloured and culled once on the CPU instead of in every vertex. Keep the two in sync.
/// </summary>
public static class GroundMaterials
{
    /// <summary>How much each of the world's biomes rules at a point; the five sum to 1.</summary>
    public readonly record struct BiomeMix(float Desert, float Prairie, float Hills, float Islands, float Snow)
    {
        public static readonly string[] Names = ["Deserto", "Prateria", "Colline", "Isole", "Innevato"];

        /// <summary>The index (in <see cref="Names"/>) of the biome that rules most.</summary>
        public int Dominant()
        {
            float[] w = [Desert, Prairie, Hills, Islands, Snow];
            int best = 0;
            for (int i = 1; i < w.Length; i++) if (w[i] > w[best]) best = i;
            return best;
        }
    }

    // The climate: a very broad temperature noise (TemperatureAt) is hot in the deserts and cold in
    // the snowy lands, mild in between, so the two never meet. In the mild lands a sea noise raises
    // archipelagos and a relief noise hills; the rest is prairie. Each change is a smoothstep over a
    // good stretch of its noise (a couple of hundred metres), so biomes always blend gradually.
    // About a fifth of the land each; regions a kilometre or two across. Mirrored in the shader
    // (Materials: temperature, desertWeight, snowWeight): keep the two in sync.
    private const float HotLow = 0.61f, HotHigh = 0.69f, ColdHigh = 0.39f, ColdLow = 0.31f;
    private const float SeaLow = 0.55f, SeaHigh = 0.63f, HillLow = 0.46f, HillHigh = 0.54f;

    private static float TemperatureAt(float x, float z) => Noise2(x * 0.0004f, z * 0.0004f, 41f) * 0.75f + Noise2(x * 0.0016f, z * 0.0016f, 42f) * 0.25f;

    // The climate of what lives on the land (25 October 2026, the user: "man mano che si sale sui monti
    // le palme non devono esserci più... questo deve essere una regola generale che influenza tutto il
    // mondo procedurale"): the temperature falls with the height, Lapse a metre above the lowlands
    // (LowlandTop metres above the water, where the plains and the hills end and the mountains rise), so
    // a desert's mountain grows mild trees up its flanks and every mountain is snowy land at the top.
    // Only the living things read it (trees, palms, flowers, herds): the ground's colours keep the
    // temperature of the place (the shader has its own snow on the peaks), so it has no GLSL mirror.
    public const float Lapse = 0.002f, LowlandTop = 30f;

    /// <summary>How warm it is at a point of the land: the place's temperature, less <see cref="Lapse"/> a metre above the lowlands.</summary>
    public static float Warmth(float x, float z, float y) => TemperatureAt(x, z) - Lapse * MathF.Max(0f, y - TerrainField.WaterLevel - LowlandTop);

    /// <summary>
    /// How far the life of the warm lands gives way at a point (0 to 1): the palms to trees with a crown,
    /// the bright flowers to daisies, the pigs to rabbits. 0 in the warm and mild lowlands; it starts by
    /// the edge of the snowy lands, and up a mountain's flanks (from about 75 m above the water in the
    /// mild lands, 150 m in the desert), whole CoolWhole lower in warmth (about 35 m higher), before the snow.
    /// </summary>
    public static float Cool(float x, float z, float y) => SmoothStep(CoolFrom, CoolWhole, Warmth(x, z, y));
    private const float CoolFrom = 0.41f, CoolWhole = 0.34f; // (warmths: the snowy lands begin at ColdHigh 0.39)

    /// <summary>The five biomes' shares at a point of the land, its height counted (<see cref="Warmth"/>).</summary>
    public static BiomeMix Biomes(float x, float z, float y) => BiomesOf(x, z, Warmth(x, z, y));

    /// <summary>The colour families at a point of the land, its height counted (<see cref="Warmth"/>).</summary>
    public static Vector4 Biome(float x, float z, float y) => BiomeOf(x, z, Warmth(x, z, y));

    /// <summary>The desert's share at a point of the land, its height counted.</summary>
    public static float Desert(float x, float z, float y) => SmoothStep(HotLow, HotHigh, Warmth(x, z, y));

    /// <summary>The snowy lands' share at a point of the land, its height counted.</summary>
    public static float Snow(float x, float z, float y) => SmoothStep(ColdHigh, ColdLow, Warmth(x, z, y));

    /// <summary>The five biomes' shares at (x, z): desert, prairie, hills, islands, snowy lands.</summary>
    public static BiomeMix Biomes(float x, float z) => BiomesOf(x, z, TemperatureAt(x, z));

    private static BiomeMix BiomesOf(float x, float z, float temperature)
    {
        float desert = SmoothStep(HotLow, HotHigh, temperature), snow = SmoothStep(ColdHigh, ColdLow, temperature);
        float mild = 1f - desert - snow;
        float sea = SmoothStep(SeaLow, SeaHigh, Noise2(x * 0.0005f, z * 0.0005f, 43f) * 0.8f + Noise2(x * 0.002f, z * 0.002f, 44f) * 0.2f);
        float hill = SmoothStep(HillLow, HillHigh, Noise2(x * 0.0007f, z * 0.0007f, 45f) * 0.8f + Noise2(x * 0.0025f, z * 0.0025f, 46f) * 0.2f);
        return new BiomeMix(desert, mild * (1f - sea) * (1f - hill), mild * (1f - sea) * hill, mild * sea, snow);
    }

    /// <summary>
    /// The colour families at (x, z), summing to 1: the indigo woods (pines, cypresses, giants, and
    /// the snowy lands' pines), the pink woods (blossoms, umbrellas), the turquoise woods (willows,
    /// blue orbs) and the desert (sand, dunes, dry shrubs). They split the mild biomes by a flavour
    /// noise, so every biome has woods of all three kinds; the snowy lands are indigo.
    /// Mirrored by <c>biomeWeightsFor</c> in the terrain shader: keep the two in sync.
    /// </summary>
    public static Vector4 Biome(float x, float z) => BiomeOf(x, z, TemperatureAt(x, z));

    private static Vector4 BiomeOf(float x, float z, float temperature)
    {
        float desert = SmoothStep(HotLow, HotHigh, temperature), snow = SmoothStep(ColdHigh, ColdLow, temperature);
        float flavour = Noise2(x * 0.0011f, z * 0.0011f, 21f) * 0.7f + Noise2(x * 0.004f, z * 0.004f, 22f) * 0.3f;
        float pink = SmoothStep(0.58f, 0.64f, flavour), teal = SmoothStep(0.47f, 0.41f, flavour);
        float mild = 1f - desert - snow;
        return new Vector4((1f - pink - teal) * mild + snow, pink * mild, teal * mild, desert);
    }

    /// <summary>The desert's share of the ground at (x, z): 0 outside, 1 in its heart.</summary>
    public static float Desert(float x, float z) => SmoothStep(HotLow, HotHigh, TemperatureAt(x, z));

    /// <summary>The snowy lands' share at (x, z): 0 outside, 1 in their heart (always white, often snowing).</summary>
    public static float Snow(float x, float z) => SmoothStep(ColdHigh, ColdLow, TemperatureAt(x, z));

    // Island shape: the coast is where the land noise crosses IslandCoast; Inland counts
    // IslandSpan steps of it from there (0 at the coast, 1 well inland).
    private const float IslandCoast = 0.6f, IslandSpan = 0.12f;

    /// <summary>The islands' land noise: land where it exceeds IslandCoast.</summary>
    public static float IslandLand(float x, float z) =>
        Noise2(x * 0.0065f, z * 0.0065f, 31f) * 0.7f + Noise2(x * 0.02f, z * 0.02f, 32f) * 0.3f;

    /// <summary>How far inland a point of an archipelago is: below 0 at sea, 0 at the coast, 1 well inland.</summary>
    public static float Inland(float x, float z) => (IslandLand(x, z) - IslandCoast) / IslandSpan;

    /// <summary>
    /// How thick the grass grows at (x, z), a share of the usual: thickest on the prairie, sparse
    /// under the snow, hardly any in the desert (whose sand holds none anyway, but at its fringes).
    /// </summary>
    public static float GrassDensity(float x, float z)
    {
        var b = Biomes(x, z);
        return b.Desert * 0.12f + b.Prairie * 1.15f + b.Hills * 0.85f + b.Islands * 0.9f + b.Snow * 0.3f;
    }

    // How much the cosmic islands (violet, pink, turquoise, blue) colour the meadow: none for now,
    // the user's choice of 16 October 2026 (only hay and green); their flowers stay. Keep in sync
    // with TerrainShaders' AccentColour.
    private const float AccentColour = 0f;

    public static Vector3 GrassColor(float x, float z)
    {
        float patch = GrassNoise(x * 0.012f, z * 0.012f, 11u) * 0.75f + GrassNoise(x * 0.04f, z * 0.04f, 12u) * 0.25f;
        float shade = GrassNoise(x * 0.09f, z * 0.09f, 13u);
        // Hay about 60% of the land, in shades from toasted to golden by broad patches, green the
        // other 40% (the user's choice of 16 October 2026, after trying it the other way round).
        var hay = Vector3.Lerp(new Vector3(0.41f, 0.34f, 0.27f), new Vector3(0.52f, 0.45f, 0.32f), GrassNoise(x * 0.025f, z * 0.025f, 14u));
        var c = Vector3.Lerp(hay, new Vector3(0.29f, 0.35f, 0.23f), SmoothStep(0.50f, 0.60f, patch));
        var (island, pick) = GrassAccent(x, z, patch);
        var accent = pick < 0.4f ? new Vector3(0.34f, 0.22f, 0.54f)
            : pick < 0.6f ? new Vector3(0.56f, 0.20f, 0.46f)
            : pick < 0.8f ? new Vector3(0.14f, 0.34f, 0.38f)
            : new Vector3(0.16f, 0.32f, 0.58f);
        c = Vector3.Lerp(c, accent, island * AccentColour);
        return c * (0.85f + 0.3f * shade);
    }

    /// <summary>Strength of the bounded cosmic grass colour patch, also used to select its flowers.</summary>
    public static float GrassAccentWeight(float x, float z)
    {
        float patch = GrassNoise(x * 0.012f, z * 0.012f, 11u) * 0.75f + GrassNoise(x * 0.04f, z * 0.04f, 12u) * 0.25f;
        return GrassAccent(x, z, patch).Weight;
    }

    private static (float Weight, float Pick) GrassAccent(float x, float z, float patch)
    {
        // One isolated, jittered colour island per 160 m cell. Its maximum radius is 44 m,
        // so neighbouring islands cannot join into continent-wide coloured bands.
        int cx = (int)MathF.Floor(x / 160f), cz = (int)MathF.Floor(z / 160f);
        float pick = GrassCellRandom(cx, cz, 51u);
        float px = (cx + 0.3f + 0.4f * GrassCellRandom(cx, cz, 52u)) * 160f;
        float pz = (cz + 0.3f + 0.4f * GrassCellRandom(cx, cz, 53u)) * 160f;
        float radius = 26f + 18f * GrassCellRandom(cx, cz, 54u);
        float distance = Vector2.Distance(new Vector2(x, z), new Vector2(px, pz));
        // The hue noise frays the boundary without growing past the maximum radius.
        float edge = distance / radius + 0.12f * (patch - 0.5f);
        float island = pick < 0.2f ? 0f : 1f - SmoothStep(0.65f, 0.94f, edge);
        return (island, pick);
    }

    // Integer hashing is identical on CPU and GPU; floating hash rounding must not pick
    // different centres or colour families for the grass and its underlying tile.
    private static float GrassCellRandom(int x, int z, uint salt)
    {
        unchecked
        {
            uint h = (uint)x * 0x8da6b343u ^ (uint)z * 0xd8163841u ^ salt * 0xcb1ab31fu;
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            h *= 0x846ca68bu;
            h ^= h >> 16;
            return (h >> 8) * (1f / 16777216f);
        }
    }

    private static float GrassNoise(float x, float z, uint salt)
    {
        int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
        float fx = x - ix, fz = z - iz;
        float ux = fx * fx * (3f - 2f * fx), uz = fz * fz * (3f - 2f * fz);
        float a = float.Lerp(GrassCellRandom(ix, iz, salt), GrassCellRandom(ix + 1, iz, salt), ux);
        float b = float.Lerp(GrassCellRandom(ix, iz + 1, salt), GrassCellRandom(ix + 1, iz + 1, salt), ux);
        return float.Lerp(a, b, uz);
    }

    /// <summary>Damp shore soil fades to dry above the water; mirrored in GLSL.</summary>
    public static float ShoreDamp(float height) => 1f - SmoothStep(15.1f, 19f, height);

    /// <summary>Terrain base albedo for blades, including sand/rock transitions and damp shores.
    /// Mirrors TerrainShaders.terrainAlbedo; grain, fibres, snow and lighting are applied separately.</summary>
    public static Vector3 SurfaceColor(Vector3 p, float normalY)
    {
        float broad = Noise2(p.X * 0.0035f, p.Z * 0.0035f, 0f);
        float mid = Noise2(p.X * 0.045f, p.Z * 0.045f, 2f);
        float desert = Desert(p.X, p.Z);
        float rockWeight = SmoothStep(0.30f, 0.46f, 1f - normalY + (mid - 0.5f) * 0.12f);
        float sandWeight = MathF.Max(SmoothStep(19.5f, 14f, p.Y + (mid - 0.5f) * 4f), DesertSand(p.X, p.Z, mid)) * (1f - rockWeight);
        float strata = 0.5f + 0.5f * MathF.Sin(p.Y * 0.45f + mid * 6f + broad * 4f);
        var rock = Vector3.Lerp(new(0.30f, 0.23f, 0.36f), new(0.46f, 0.35f, 0.50f), 0.5f + (strata - 0.5f) * 0.45f);
        // Blades grow near the camera, where the desert ripple's distance fade is fully on.
        float ripples = 0.5f + 0.5f * MathF.Sin(p.X * 0.9f + p.Z * 0.45f + mid * 9f);
        var sand = Vector3.Lerp(new(0.62f, 0.48f, 0.68f), new Vector3(0.78f, 0.56f, 0.52f) * (0.93f + 0.07f * ripples), desert);
        return Vector3.Lerp(Vector3.Lerp(GrassColor(p.X, p.Z), sand, sandWeight), rock, rockWeight) * (1f - 0.32f * ShoreDamp(p.Y));
    }

    /// <summary>Reed beds: 0 where none grow, up to 1 in the thickest ones (only near the water).</summary>
    public static float Reeds(float x, float z) => SmoothStep(0.3f, 0.45f, Noise2(x * 0.05f, z * 0.05f, 14f));

    /// <summary>
    /// Tall grass meadows: 0 on ordinary ground, 0.5 where the grass grows thigh-high, 1 in the
    /// hearts of the meadows where it towers over the player; many on the prairie, hardly any in the
    /// snow or the desert. (C#-only: the shader does not need it.)
    /// </summary>
    public static float TallGrass(float x, float z)
    {
        float v = Noise2(x * 0.018f, z * 0.018f, 7f) * 0.7f + Noise2(x * 0.05f, z * 0.05f, 8f) * 0.3f;
        // The prairie is their home; the snowy lands and the desert have hardly any.
        var biomes = Biomes(x, z);
        v += 0.1f * biomes.Prairie - 0.15f * (biomes.Snow + biomes.Desert);
        return SmoothStep(0.6f, 0.68f, v) * 0.5f + SmoothStep(0.74f, 0.8f, v) * 0.5f;
    }

    /// <summary>
    /// How much of the usual grass grows at (x, z): 1 on most of the meadows, thinning to nothing in
    /// clearings a few tens of metres across scattered over them (bare ground among the grass).
    /// (C#-only: the shader does not need it.)
    /// </summary>
    public static float GrassCover(float x, float z)
    {
        float v = Noise2(x * 0.022f, z * 0.022f, 15f) * 0.7f + Noise2(x * 0.07f, z * 0.07f, 16f) * 0.3f;
        return SmoothStep(ClearingLow, ClearingHigh, v);
    }

    /// <summary>Small irregular gaps between clumps, independent of the broad meadow clearings.</summary>
    public static float GrassDetailCover(float x, float z) =>
        0.45f + 0.55f * SmoothStep(0.25f, 0.65f, Noise2(x * 0.32f, z * 0.32f, 19f));

    // The clearings: bare where the clearing noise is under ClearingLow, thin up to ClearingHigh.
    private const float ClearingLow = 0.24f, ClearingHigh = 0.34f;

    /// <summary>
    /// Short grass meadows: 0 on ordinary ground, up to 1 where the grass stays below the knee
    /// (between the tall meadows, never in them). (C#-only.)
    /// </summary>
    public static float ShortGrass(float x, float z)
    {
        float v = Noise2(x * 0.016f, z * 0.016f, 17f) * 0.7f + Noise2(x * 0.05f, z * 0.05f, 18f) * 0.3f;
        return SmoothStep(ShortLow, ShortHigh, v) * (1f - SmoothStep(0f, 0.3f, TallGrass(x, z)));
    }

    // Short meadows where their noise exceeds ShortLow, fully short above ShortHigh.
    private const float ShortLow = 0.55f, ShortHigh = 0.63f;

    /// <summary>How much of the ground is grass (1 on gentle, not-too-low ground; 0 on rock or sand, deserts included).</summary>
    public static float GrassWeight(Vector3 p, float normalY)
    {
        float mid = Noise2(p.X * 0.045f, p.Z * 0.045f, 2f);
        float rock = SmoothStep(0.30f, 0.46f, 1f - normalY + (mid - 0.5f) * 0.12f);
        float sand = MathF.Max(SmoothStep(19.5f, 14f, p.Y + (mid - 0.5f) * 4f), DesertSand(p.X, p.Z, mid)) * (1f - rock);
        return (1f - rock) * (1f - sand);
    }

    // Sand covering the desert, frayed at its edges.
    private static float DesertSand(float x, float z, float mid) => SmoothStep(0.25f, 0.7f, Desert(x, z) + (mid - 0.5f) * 0.3f);

    // 2D value noise on a whole-numbered layer of the 3D hash: the same as a 3D value noise at
    // z = layer, whose second layer of corners never counts there (it was half the cost).
    private static float Noise2(float x, float y, float layer)
    {
        float ix = MathF.Floor(x), iy = MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
        float a = float.Lerp(Hash13(new Vector3(ix, iy, layer)), Hash13(new Vector3(ix + 1, iy, layer)), ux);
        float b = float.Lerp(Hash13(new Vector3(ix, iy + 1, layer)), Hash13(new Vector3(ix + 1, iy + 1, layer)), ux);
        return float.Lerp(a, b, uy);
    }

    private static float Hash13(Vector3 p)
    {
        p = Fract(p * 0.1031f);
        p += new Vector3(Vector3.Dot(p, new Vector3(p.Z, p.Y, p.X) + new Vector3(31.32f)));
        return Fract((p.X + p.Y) * p.Z);
    }

    private static Vector3 Fract(Vector3 v) => v - new Vector3(MathF.Floor(v.X), MathF.Floor(v.Y), MathF.Floor(v.Z));
    private static float Fract(float v) => v - MathF.Floor(v);

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3 - 2 * t);
    }
}
