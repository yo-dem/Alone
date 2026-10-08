using System.Numerics;

namespace Alone.World;

/// <summary>
/// A ruin to come upon near the start: the front of a great temple of a people long gone, on a
/// podium of dressed stone. A broad stair between two braziers climbs to a colonnade of eight
/// fluted columns under what is left of its entablature (two are broken, their drums lying about);
/// behind it a wall thirty metres high, a round arch through it and over the arch a great ring of
/// bronze and carved stone round an opening that glows at night; a tower at each end, one whole
/// with a crystal burning on top, one fallen in; and through the arch a roofless hall of columns
/// and two standing arches, a tall crystal on a dais at its far end.
/// It is architecture, not blocks: free shapes (<see cref="Piece"/>) a hundred times the player's
/// size, to walk through and not to break or build (<see cref="Structures"/>). Everything comes
/// from the terrain and the place: it faces the way one arrives, its podium levels the slope and
/// its stair runs down until it meets the ground. Pure rules.
/// </summary>
public sealed class Ruin
{
    /// <summary>The middle of the podium.</summary>
    public Vector2 Center { get; }

    /// <summary>A place in front of the stair, to arrive from.</summary>
    public Vector2 Approach { get; }

    /// <summary>The height of the podium's top.</summary>
    public float Floor { get; }

    public IReadOnlyList<Piece> Pieces => _pieces;
    public IReadOnlyList<PointLight> Lights => _lights;

    private readonly List<Piece> _pieces = new();
    private readonly List<PointLight> _lights = new();
    private readonly int _x, _z, _turn; // where the middle of the podium's front edge is, and the quarter turns
    private float _front;               // how far the stair runs out in front of the podium

    private const float HalfWidth = 32f, Depth = 44f;
    private const float NearestSite = 96f, FarthestSite = 272f;

    private static readonly Vector3 Cyan = new(0.35f, 0.85f, 1.0f);

    /// <summary>
    /// The ruin nearest a world's starting place: on the most level dry ground from
    /// <see cref="NearestSite"/> to <see cref="FarthestSite"/> metres away, its front toward the
    /// start (null if there is no such ground).
    /// </summary>
    public static Ruin? Near(TerrainField terrain, Vector2 start)
    {
        (float Score, int X, int Z)? best = null;
        for (float r = NearestSite; r <= FarthestSite; r += 16f)
        {
            int around = Math.Max(8, (int)(r * MathF.Tau / 32f));
            for (int k = 0; k < around; k++)
            {
                float a = k * MathF.Tau / around;
                int x = (int)MathF.Round(start.X + MathF.Cos(a) * r), z = (int)MathF.Round(start.Y + MathF.Sin(a) * r);
                if (Unevenness(terrain, x, z) is not { } uneven) continue;
                float score = uneven + r * 0.01f; // (the nearer of two alike)
                if (best is null || score < best.Value.Score) best = (score, x, z);
            }
        }
        return best is var (_, cx, cz) ? new Ruin(terrain, cx, cz, start) : null;
    }

    // How much the ground rises and falls where a ruin would stand, or null where it is no place
    // for one (water, or a rock spire).
    private static float? Unevenness(TerrainField terrain, int cx, int cz)
    {
        float low = float.MaxValue, high = float.MinValue;
        for (int dz = -40; dz <= 40; dz += 8)
        for (int dx = -40; dx <= 40; dx += 8)
        {
            float x = cx + dx + 0.5f, z = cz + dz + 0.5f, h = terrain.Height(x, z);
            if (h < TerrainField.WaterLevel + 1f || terrain.SpireHeight(x, z) > 0f) return null;
            (low, high) = (MathF.Min(low, h), MathF.Max(high, h));
        }
        return high - low;
    }

    public Ruin(TerrainField terrain, int cx, int cz, Vector2 toward)
    {
        Center = new Vector2(cx, cz);
        // The front (the building's −z) looks toward where one comes from.
        var from = toward - Center;
        _turn = MathF.Abs(from.X) > MathF.Abs(from.Y) ? (from.X > 0 ? 1 : 3) : (from.Y > 0 ? 2 : 0);
        var back = Turned(0, Depth / 2);
        (_x, _z) = (cx - (int)back.X, cz - (int)back.Y);

        float high = float.MinValue;
        for (float z = 0; z <= Depth; z += 4f)
        for (float x = -HalfWidth; x <= HalfWidth; x += 4f)
            high = MathF.Max(high, Ground(terrain, x, z));
        Floor = high + 3f; // (a podium worth climbing, even on level ground)

        Build(terrain);
        var approach = World(0, -_front - 16f);
        Approach = new Vector2(approach.X, approach.Y);
    }

    /// <summary>Whether (x, z) is on the ruin's ground (the podium and its stair, and a little round them): nothing grows there.</summary>
    public bool Contains(float x, float z)
    {
        float dx = x - _x, dz = z - _z;
        var (lx, lz) = _turn switch { 0 => (dx, dz), 1 => (dz, -dx), 2 => (-dx, -dz), _ => (-dz, dx) };
        return MathF.Abs(lx) < HalfWidth + 3f && lz > -_front - 3f && lz < Depth + 3f;
    }

    // ---- The building's own directions -----------------------------------------------------------
    // x runs along the front, z into the building from the podium's front edge, y up from its top.

    private Vector2 Turned(float x, float z) => _turn switch { 0 => new(x, z), 1 => new(-z, x), 2 => new(-x, -z), _ => new(z, -x) };
    private Vector2 World(float x, float z) => new Vector2(_x, _z) + Turned(x, z);
    private Vector3 At(float x, float y, float z) => new(_x + Turned(x, z).X, Floor + y, _z + Turned(x, z).Y);
    private float Ground(TerrainField terrain, float x, float z) => terrain.Height(World(x, z).X, World(x, z).Y);
    private int Across(int axis) => axis == 1 || _turn % 2 == 0 ? axis : 2 - axis; // (a quarter turn swaps x and z)

    private void Box(float x0, float y0, float z0, float x1, float y1, float z1, Surface side, Surface? top = null, bool solid = true)
    {
        Vector3 a = At(x0, y0, z0), b = At(x1, y1, z1);
        _pieces.Add(new Piece(PieceKind.Box, Vector3.Min(a, b), Vector3.Max(a, b), 0, 0, 1, side, top ?? side, solid));
    }

    // A round shaft from (x, y, z), `length` along the axis, r0 thick there and r1 at its end.
    private void Drum(float x, float y, float z, float r0, float r1, float length, int axis, Surface surface, bool solid = true)
    {
        var end = axis == 0 ? At(x + length, y, z) : axis == 1 ? At(x, y + length, z) : At(x, y, z + length);
        var start = At(x, y, z);
        // (Turned round, a lying drum may run the other way: it is kept from its lower end.)
        if (Vector3.Dot(end - start, Vector3.One) < 0) (start, r0, r1) = (end, r1, r0);
        _pieces.Add(new Piece(PieceKind.Drum, start, new Vector3(length, 0, 0), r0, r1, Across(axis), surface, surface, solid));
    }

    private void ArchWall(float x, float y, float z, float width, float height, float depth, float radius, Surface surface) =>
        _pieces.Add(new Piece(PieceKind.ArchWall, At(x, y, z), new Vector3(width, height, depth), radius, 0, Across(2), surface, surface));

    private void RoundWall(float x, float y, float z, float width, float height, float depth, float radius, Surface surface) =>
        _pieces.Add(new Piece(PieceKind.RoundWall, At(x, y, z), new Vector3(width, height, depth), radius, 0, Across(2), surface, surface));

    private void Ring(float x, float y, float z, float inner, float outer, float depth, Surface surface, bool half = false) =>
        _pieces.Add(new Piece(half ? PieceKind.HalfRing : PieceKind.Ring, At(x, y, z), new Vector3(depth, 0, 0), inner, outer, Across(2), surface, surface, Solid: false));

    private void Fallen(float x, float y, float z, float hx, float hy, float hz, float yaw, float pitch, Surface surface) =>
        _pieces.Add(new Piece(PieceKind.Tilted, At(x, y, z), new Vector3(hx, hy, hz), yaw + _turn * MathF.PI / 2, pitch, 1, surface, surface));

    private void Light(float x, float y, float z, Vector3 color, float radius) => _lights.Add(new PointLight(At(x, y, z), color, radius));

    private static readonly Surface Ashlar = new(Stone.Ashlar), Shaded = new(Stone.Ashlar, 0.86f), Mossy = new(Stone.Mossy), Ledge = new(Stone.Mossy, 0.92f), Carved = new(Stone.Carved, 1f, 1.5f),
        Bronze = new(Stone.Bronze), Paving = new(Stone.Paving), Glow = new(Stone.Glow), Fluted = new(Stone.Fluted);

    /// <summary>
    /// A column standing on (x, y, z): a plinth, a base, a fluted shaft tapering upward, a band of
    /// bronze at its neck and a carved capital, <paramref name="height"/> in all; or, broken, its
    /// shaft alone up to <paramref name="brokenAt"/>.
    /// </summary>
    private void Column(float x, float y, float z, float radius, float height, float? brokenAt = null)
    {
        float plinth = 0.6f * radius, foot = 0.4f * radius, neck = 0.35f * radius, capital = 0.65f * radius, wide = 1.3f * radius;
        Box(x - wide, y, z - wide, x + wide, y + plinth, z + wide, Ashlar, Paving);
        Drum(x, y + plinth, z, 1.2f * radius, 1.08f * radius, foot, 1, Ashlar);
        float shaft = (brokenAt ?? height - neck - capital) - plinth - foot;
        Drum(x, y + plinth + foot, z, radius, radius * (brokenAt is null ? 0.86f : 0.94f), shaft, 1, Fluted);
        if (brokenAt is not null) return;
        Drum(x, y + height - neck - capital, z, 0.9f * radius, 1.12f * radius, neck, 1, Bronze);
        Box(x - wide, y + height - capital, z - wide, x + wide, y + height, z + wide, Carved, Paving);
    }

    private void Build(TerrainField terrain)
    {
        // The podium, its top course carved and standing a little proud; a carved strip up the middle.
        Box(-HalfWidth, -10, 0, HalfWidth, -0.8f, Depth, Mossy);
        Box(-HalfWidth - 0.5f, -0.8f, -0.5f, HalfWidth + 0.5f, 0, Depth + 0.5f, Carved, Paving);
        Box(-1.6f, 0, -0.5f, 1.6f, 0.05f, 33, Carved, Carved, solid: false);

        // The stair: a quarter of a metre a step, half a metre deep, down to the ground; its cheeks
        // step down beside it, a brazier burning on the first of each.
        int steps = 0;
        for (; steps < 64; steps++)
        {
            float top = -(steps + 1) * 0.25f, z0 = -0.5f - steps * 0.5f;
            if (steps >= 4 && Floor + top + 0.25f <= Ground(terrain, 0, z0 - 0.25f)) break;
            Box(-9, -10, z0 - 0.5f, 9, top, z0, Ashlar, Paving);
        }
        _front = 0.5f + steps * 0.5f;
        for (int tier = 0; tier * 8 < steps; tier++)
        foreach (int side in (int[])[-1, 1])
            Box(side * 11.5f, -10, -0.5f - (tier + 1) * 4f, side * 9f, 1f - tier * 2f, -0.5f - tier * 4f, Mossy, Paving);
        foreach (int side in (int[])[-1, 1])
        {
            float x = side * 10.25f, z = -1.75f;
            Box(x - 0.7f, 1f, z - 0.7f, x + 0.7f, 1.9f, z + 0.7f, Carved, Paving);
            Drum(x, 1.9f, z, 0.45f, 0.85f, 0.5f, 1, Bronze);
            Drum(x, 2.4f, z, 0.6f, 0.1f, 1.1f, 1, Glow, solid: false);
            Light(x, 3.2f, z, Cyan * 1.6f, 14f);
        }

        // The colonnade: eight columns, two of them broken; the entablature stands only over the middle six.
        const float columns = 13.8f;
        foreach (int x in (int[])[-28, -20, -12, -4, 4, 12, 20, 28])
            Column(x, 0, 5, 1.3f, columns, x == 20 ? 4.5f : x == -28 ? 7.5f : null);
        Box(-23, columns, 3.3f, 15, columns + 1.5f, 6.7f, Ashlar);
        Box(15, columns, 3.3f, 16.6f, columns + 0.8f, 6.7f, Ashlar);
        Box(-22.2f, columns + 1.4f, 3.05f, 14, columns + 1.6f, 6.95f, Bronze, solid: false);
        Box(-22.2f, columns + 1.5f, 3.1f, 14, columns + 2.7f, 6.9f, Carved);
        Box(-21.6f, columns + 2.7f, 2.5f, 13, columns + 3.3f, 7.5f, Ashlar, Paving);
        // What fell: drums of the broken columns, and blocks of the entablature.
        Drum(16, 0, 1.6f, 1.15f, 1.1f, 3.2f, 0, Fluted);
        Drum(23.2f, 0, 7.5f, 1.1f, 1.05f, 2.6f, 2, Fluted);
        Drum(24.5f, 0, 2.2f, 1.1f, 1.1f, 1.1f, 1, Fluted);
        Drum(-26, 0, 1.2f, 1.1f, 1.05f, 2.4f, 2, Fluted);
        Fallen(18.5f, 0.5f, 8.6f, 1.2f, 0.5f, 0.9f, 0.5f, 0.2f, Mossy);
        Fallen(21.8f, 0.35f, 3.0f, 0.8f, 0.35f, 0.6f, 1.1f, -0.25f, Ashlar);
        Fallen(-24, 0.4f, 7.8f, 0.9f, 0.4f, 0.7f, 2.2f, 0.3f, Mossy);

        // The great wall: two piers, the arch between them, and above it the wall round the great
        // opening; whole on the left, broken down in steps on the right.
        Box(-22, 0, 16, -5, 11, 20, Ashlar);
        Box(5, 0, 16, 22, 11, 20, Ashlar);
        ArchWall(0, 11, 18, 44, 7, 4, 5, Ashlar);
        Box(-22, 18, 16, -6.5f, 30, 20, Ashlar);
        RoundWall(0, 24.5f, 18, 13, 13, 4, 3.2f, Ashlar);
        (float To, float Height)[] broken = [(10, 30), (13.5f, 28.2f), (16.5f, 25.4f), (19.5f, 22), (22, 19.6f)];
        for (int i = 0; i < broken.Length; i++)
            Box(i == 0 ? 6.5f : broken[i - 1].To, 18, 16, broken[i].To, broken[i].Height, 20, Ashlar, Ledge);
        Box(-8, 31, 15.5f, 7, 32, 20.5f, Carved, Paving);
        Box(-22.6f, 30, 15.4f, -6.5f, 30.8f, 20.6f, Carved, Paving);
        // Its mouldings: a carved course at the springing of the arch, a line of bronze above it.
        Box(-22.3f, 10.6f, 15.7f, -5, 11.4f, 20.3f, Carved, solid: false);
        Box(5, 10.6f, 15.7f, 22.3f, 11.4f, 20.3f, Carved, solid: false);
        Box(-22.2f, 17.8f, 15.8f, 22.2f, 18.2f, 20.2f, Bronze, solid: false);
        Ring(0, 11, 15.75f, 5, 5.8f, 0.5f, Carved, half: true);
        Box(-0.7f, 15.7f, 15.2f, 0.7f, 17.6f, 16, Bronze, solid: false);
        // The great ring: carved stone, two rings of bronze, and the light in the opening.
        Ring(0, 24.5f, 15.75f, 5.5f, 6.3f, 0.5f, Carved);
        Ring(0, 24.5f, 15.65f, 4.5f, 4.9f, 0.7f, Bronze);
        Ring(0, 24.5f, 15.8f, 3.2f, 3.7f, 0.6f, Bronze);
        Ring(0, 24.5f, 18, 2.5f, 3.2f, 0.7f, Glow);
        Light(0, 24.5f, 14.5f, Cyan * 2.2f, 26f);
        Light(0, 24.5f, 21.5f, Cyan * 2.2f, 26f);
        // Pilasters with feet of bronze and carved heads, a lamp on the inner pair; between them a
        // standing stone on a pedestal, where a statue was.
        foreach (int side in (int[])[-1, 1])
        {
            foreach (int at in (int[])[9, 20])
            {
                float x = side * at;
                Box(x - 1, 0, 15.3f, x + 1, 17.8f, 16, Shaded);
                Box(x - 1.2f, 0, 15.1f, x + 1.2f, 0.9f, 16, Bronze, solid: false);
                Box(x - 1.3f, 16.8f, 15, x + 1.3f, 17.8f, 16, Carved, solid: false);
            }
            Box(side * 9 - 0.15f, 6.9f, 14.7f, side * 9 + 0.15f, 7.1f, 15.3f, Bronze, solid: false);
            Box(side * 9 - 0.35f, 6f, 14.35f, side * 9 + 0.35f, 6.9f, 15.05f, Glow, solid: false);
            Light(side * 9, 6.4f, 14.2f, Blocks.CrystalLight * 1.6f, 9f);
            Box(side * 14.5f - 1.4f, 0, 13.2f, side * 14.5f + 1.4f, 2.2f, 16, Carved, Paving);
            Drum(side * 14.5f, 2.2f, 14.6f, 0.95f, 0.35f, 6.5f, 1, Shaded);
        }

        // The towers: the left one whole, crowned, a crystal burning on it; the right one fallen in.
        Box(-30, 0, 14, -22, 24, 22, Ashlar);
        Box(-30.3f, 11.6f, 13.7f, -21.7f, 12.4f, 22.3f, Carved, solid: false);
        Box(-26.6f, 14, 13.9f, -25.4f, 19, 14, Bronze, solid: false);
        Box(-30.6f, 24, 13.4f, -21.4f, 25, 22.6f, Carved, Paving);
        foreach (float x in (float[])[-30.6f, -23])
        foreach (float z in (float[])[13.4f, 21])
            Box(x, 25, z, x + 1.6f, 26.6f, z + 1.6f, Ashlar, Paving);
        Box(-27, 25, 17, -25, 26, 19, Bronze);
        Drum(-26, 26, 18, 0.9f, 0.15f, 3.6f, 1, Glow, solid: false);
        Light(-26, 28, 18, Blocks.CrystalLight * 2.2f, 30f);
        Box(22, 0, 14, 30, 13, 22, Ashlar, Ledge);
        Box(21.7f, 11.6f, 13.7f, 30.3f, 12.4f, 22.3f, Carved, solid: false);
        Box(22, 13, 14, 26, 18.5f, 22, Ashlar, Ledge);
        Box(26, 13, 18, 30, 15.5f, 22, Mossy, Ledge);
        Box(22, 18.5f, 18, 24.5f, 20.4f, 22, Ashlar, Ledge);

        // The hall behind the arch, open to the sky: its walls (the right one broken down toward the
        // back), three pairs of columns, an arch still standing over the first and the last.
        Box(-12, 0, 20, -10, 12, 42, Ashlar);
        Box(-12.4f, 12, 20, -9.6f, 12.6f, 42.4f, Carved, Paving);
        (float To, float Height)[] fallen = [(26, 12), (31, 9), (36, 6.2f), (42, 3.6f)];
        for (int i = 0; i < fallen.Length; i++)
            Box(10, 0, i == 0 ? 20 : fallen[i - 1].To, 12, fallen[i].Height, fallen[i].To, i >= 2 ? Mossy : Ashlar, Ledge);
        Box(-10, 0, 40, 4, 14, 42, Ashlar, Paving);
        Box(4, 0, 40, 8, 10, 42, Ashlar, Ledge);
        Box(8, 0, 40, 10, 5.5f, 42, Mossy, Ledge);
        Ring(0, 3, 39.75f, 4, 4.8f, 0.5f, Bronze, half: true);
        Ring(0, 3, 39.85f, 0, 4, 0.3f, Carved, half: true);
        foreach (int z in (int[])[24, 30, 36])
        foreach (int side in (int[])[-1, 1])
            Column(side * 7, 0, z, 0.8f, 9, z == 30 && side == 1 ? 4.2f : null);
        ArchWall(0, 9, 24, 15.6f, 7.2f, 1.6f, 6, Ashlar);
        ArchWall(0, 9, 36, 15.6f, 7.2f, 1.6f, 6, Ashlar);
        // The dais at the far end, and on it the crystal.
        Box(-5, 0, 33, 5, 0.4f, 40, Ashlar, Paving);
        Box(-4, 0.4f, 34, 4, 0.8f, 40, Ashlar, Paving);
        Box(-3, 0.8f, 35, 3, 1.2f, 40, Ashlar, Paving);
        Drum(0, 1.2f, 37.5f, 1.1f, 0.9f, 1.6f, 1, Bronze);
        Drum(0, 2.8f, 37.5f, 0.95f, 0.12f, 5.2f, 1, Glow, solid: false);
        Light(0, 5, 37.2f, Blocks.CrystalLight * 2.2f, 22f);
    }
}
