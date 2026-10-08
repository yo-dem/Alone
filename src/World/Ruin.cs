using System.Numerics;

namespace Alone.World;

/// <summary>
/// The ruins near the start: the precinct of a temple of a people long gone, on ground they
/// levelled. One comes to a gate between two pylons, in a wall whose top can be walked (a stair
/// climbs to it inside, on the right); an avenue of columns leads past a basin of light to the
/// temple (a broad stair between two braziers, a colonnade under what is left of its entablature,
/// a wall thirty metres high with a round arch through it and a great glowing ring above, two
/// towers, and behind the arch a roofless hall with a tall crystal at its far end). To the left of
/// the avenue stands a keep, four floors joined by flights of stairs along its walls, up to a
/// roof with a fire of crystal; to the right an archive, a hall with a great stair up to a gallery
/// running round it under a roof half fallen in.
/// It is architecture, not blocks: free shapes (<see cref="Piece"/>) many times the player's size,
/// walked through, climbed and looked out of, never broken or built (<see cref="Structures"/>).
/// Everything comes from the terrain and the place: the precinct faces the way one arrives, and
/// the ground under it is levelled (<see cref="Pads"/>, <see cref="TerrainField.Level"/>), so
/// stone and earth meet cleanly. Pure rules.
/// </summary>
public sealed class Ruin
{
    /// <summary>The middle of the temple's podium.</summary>
    public Vector2 Center { get; }

    /// <summary>A place outside the gate, to arrive from.</summary>
    public Vector2 Approach { get; }

    /// <summary>The height of the levelled ground, and of the temple's podium on it.</summary>
    public float Ground { get; }
    public float Floor => Ground + Podium;

    /// <summary>The ground to level under it.</summary>
    public IReadOnlyList<TerrainField.Pad> Pads { get; }

    public IReadOnlyList<Piece> Pieces => _pieces;
    public IReadOnlyList<PointLight> Lights => _lights;

    /// <summary>
    /// Ways through the buildings that must stay open on foot, each a name and the points to walk
    /// through in turn (the last one's height is where one ends up): what the checks walk.
    /// </summary>
    public IReadOnlyList<(string Name, Vector3[] Points)> Walks => _walks;

    private readonly List<Piece> _pieces = new();
    private readonly List<PointLight> _lights = new();
    private readonly List<(string, Vector3[])> _walks = new();
    private readonly List<(Vector2 Min, Vector2 Max)> _footprints = new();
    private readonly Vector2 _origin; // the middle of the temple podium's front edge
    private readonly int _turn;       // the quarter turns of the whole precinct

    private const float Podium = 3f;
    // The precinct, in its own directions (x along the temple's front, z into it from the podium's front edge).
    private const float HalfWidth = 72f, Front = -96f, Back = 52f, Margin = 24f;
    private const float NearestSite = 136f, FarthestSite = 312f;

    private static readonly Vector3 Cyan = new(0.35f, 0.85f, 1.0f);

    /// <summary>
    /// The ruins nearest a world's starting place: on the most level dry ground from
    /// <see cref="NearestSite"/> to <see cref="FarthestSite"/> metres away, the gate toward the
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

    // How much the ground rises and falls where the precinct would be, or null where it is no
    // place for one (water, or a rock spire).
    private static float? Unevenness(TerrainField terrain, int cx, int cz)
    {
        float low = float.MaxValue, high = float.MinValue;
        for (int dz = -96; dz <= 96; dz += 16)
        for (int dx = -96; dx <= 96; dx += 16)
        {
            float x = cx + dx + 0.5f, z = cz + dz + 0.5f, h = terrain.Height(x, z);
            if (h < TerrainField.WaterLevel + 1.5f || terrain.SpireHeight(x, z) > 0f) return null;
            (low, high) = (MathF.Min(low, h), MathF.Max(high, h));
        }
        return high - low;
    }

    /// <summary>The precinct with its middle at (cx, cz), its gate toward <paramref name="toward"/>.</summary>
    public Ruin(TerrainField terrain, int cx, int cz, Vector2 toward)
    {
        var middle = new Vector2(cx, cz);
        // The front (the precinct's −z) looks toward where one comes from.
        var from = toward - middle;
        _turn = MathF.Abs(from.X) > MathF.Abs(from.Y) ? (from.X > 0 ? 1 : 3) : (from.Y > 0 ? 2 : 0);
        _origin = middle - Turned(0, (Front + Back) / 2, _turn);

        // Levelled at the mean height of the ground there (so as much is cut as filled), on a layer of the terrain.
        float sum = 0f;
        int count = 0;
        for (float z = Front; z <= Back; z += 8f)
        for (float x = -HalfWidth; x <= HalfWidth; x += 8f, count++)
            sum += terrain.Height(World(x, z).X, World(x, z).Y);
        Ground = TerrainField.Layer(sum / count);
        var half = Turned(HalfWidth, (Back - Front) / 2, _turn);
        Pads = [new TerrainField.Pad(middle, new Vector2(MathF.Abs(half.X), MathF.Abs(half.Y)), Ground, Margin)];

        Center = World(0, 22);
        Approach = World(0, Front - 14f);
        Temple(new Builder(this, 0, 0, 0, Podium));
        Gate(new Builder(this, 0, -84.5f, 0, 0));
        Avenue(new Builder(this, 0, 0, 0, 0));
        Keep(new Builder(this, -46, -42, 1, 0.3f));
        Archive(new Builder(this, 46, -18, 3, 0.3f));
    }

    /// <summary>Whether (x, z) is under one of the buildings (a little round them too): nothing grows there.</summary>
    public bool Contains(float x, float z)
    {
        foreach (var (min, max) in _footprints)
            if (x > min.X && x < max.X && z > min.Y && z < max.Y) return true;
        return false;
    }

    private static Vector2 Turned(float x, float z, int turn) => (turn & 3) switch { 0 => new(x, z), 1 => new(-z, x), 2 => new(-x, -z), _ => new(z, -x) };
    private Vector2 World(float x, float z) => _origin + Turned(x, z, _turn);

    private static readonly Surface Ashlar = new(Stone.Ashlar), Shaded = new(Stone.Ashlar, 0.86f), Mossy = new(Stone.Mossy), Ledge = new(Stone.Mossy, 0.92f),
        Carved = new(Stone.Carved, 1f, 1.5f), Bronze = new(Stone.Bronze), Paving = new(Stone.Paving), Glow = new(Stone.Glow), Fluted = new(Stone.Fluted);

    /// <summary>
    /// A building's own directions within the precinct: where its corner is, how it is turned
    /// (quarter turns: its front is its −z), and how far above the levelled ground its floor is.
    /// x runs along its front, z into it, y up from its floor.
    /// </summary>
    private sealed class Builder(Ruin ruin, float x, float z, int turn, float floor)
    {
        private Vector2 Site(float lx, float lz) => new Vector2(x, z) + Turned(lx, lz, turn);
        public Vector3 At(float lx, float y, float lz)
        {
            var world = ruin.World(Site(lx, lz).X, Site(lx, lz).Y);
            return new Vector3(world.X, ruin.Ground + floor + y, world.Y);
        }
        private int Across(int axis) => axis == 1 || (ruin._turn + turn) % 2 == 0 ? axis : 2 - axis; // (a quarter turn swaps x and z)

        public void Box(float x0, float y0, float z0, float x1, float y1, float z1, Surface side, Surface? top = null, bool solid = true)
        {
            if (x1 - x0 < 0.001f || y1 - y0 < 0.001f || z1 - z0 < 0.001f) return;
            Vector3 a = At(x0, y0, z0), b = At(x1, y1, z1);
            ruin._pieces.Add(new Piece(PieceKind.Box, Vector3.Min(a, b), Vector3.Max(a, b), 0, 0, 1, side, top ?? side, solid));
        }

        /// <summary>A box given along a wall's run and across it: for walls written once and stood either way.</summary>
        public void Run(bool alongX, float a0, float a1, float c0, float c1, float y0, float y1, Surface side, Surface? top = null, bool solid = true)
        {
            if (alongX) Box(a0, y0, c0, a1, y1, c1, side, top, solid);
            else Box(c0, y0, a0, c1, y1, a1, side, top, solid);
        }

        /// <summary>A round shaft from (x, y, z), <paramref name="length"/> along the axis, r0 thick there and r1 at its end.</summary>
        public void Drum(float lx, float y, float lz, float r0, float r1, float length, int axis, Surface surface, bool solid = true)
        {
            var end = axis == 0 ? At(lx + length, y, lz) : axis == 1 ? At(lx, y + length, lz) : At(lx, y, lz + length);
            var start = At(lx, y, lz);
            // (Turned round, a lying drum may run the other way: it is kept from its lower end.)
            if (Vector3.Dot(end - start, Vector3.One) < 0) (start, r0, r1) = (end, r1, r0);
            ruin._pieces.Add(new Piece(PieceKind.Drum, start, new Vector3(length, 0, 0), r0, r1, Across(axis), surface, surface, solid));
        }

        /// <summary>A wall over a round-headed opening one passes through along <paramref name="axis"/> (2: along z; 0: along x).</summary>
        public void ArchWall(float lx, float y, float lz, float width, float height, float depth, float radius, Surface surface, int axis = 2) =>
            ruin._pieces.Add(new Piece(PieceKind.ArchWall, At(lx, y, lz), new Vector3(width, height, depth), radius, 0, Across(axis), surface, surface));

        public void RoundWall(float lx, float y, float lz, float width, float height, float depth, float radius, Surface surface, int axis = 2) =>
            ruin._pieces.Add(new Piece(PieceKind.RoundWall, At(lx, y, lz), new Vector3(width, height, depth), radius, 0, Across(axis), surface, surface));

        public void Ring(float lx, float y, float lz, float inner, float outer, float depth, Surface surface, bool half = false, int axis = 2) =>
            ruin._pieces.Add(new Piece(half ? PieceKind.HalfRing : PieceKind.Ring, At(lx, y, lz), new Vector3(depth, 0, 0), inner, outer, Across(axis), surface, surface, Solid: false));

        public void Fallen(float lx, float y, float lz, float hx, float hy, float hz, float yaw, float pitch, Surface surface) =>
            ruin._pieces.Add(new Piece(PieceKind.Tilted, At(lx, y, lz), new Vector3(hx, hy, hz), yaw + (ruin._turn + turn) * MathF.PI / 2, pitch, 1, surface, surface));

        public void Light(float lx, float y, float lz, Vector3 color, float radius) => ruin._lights.Add(new PointLight(At(lx, y, lz), color, radius));

        /// <summary>Marks the ground under the building (a metre round it too): nothing grows there.</summary>
        public void Footprint(float x0, float z0, float x1, float z1)
        {
            Vector3 a = At(x0 - 1, 0, z0 - 1), b = At(x1 + 1, 0, z1 + 1);
            ruin._footprints.Add((new Vector2(MathF.Min(a.X, b.X), MathF.Min(a.Z, b.Z)), new Vector2(MathF.Max(a.X, b.X), MathF.Max(a.Z, b.Z))));
        }

        /// <summary>A way through the building that must stay open on foot (see <see cref="Walks"/>).</summary>
        public void Walk(string name, params (float X, float Y, float Z)[] points) =>
            ruin._walks.Add((name, points.Select(p => At(p.X, p.Y, p.Z)).ToArray()));

        /// <summary>
        /// A column standing on (x, y, z): a plinth, a base, a fluted shaft tapering upward, a band of
        /// bronze at its neck and a carved capital, <paramref name="height"/> in all; or, broken, its
        /// shaft alone up to <paramref name="brokenAt"/>.
        /// </summary>
        public void Column(float lx, float y, float lz, float radius, float height, float? brokenAt = null)
        {
            float plinth = 0.6f * radius, foot = 0.4f * radius, neck = 0.35f * radius, capital = 0.65f * radius, wide = 1.3f * radius;
            Box(lx - wide, y, lz - wide, lx + wide, y + plinth, lz + wide, Ashlar, Paving);
            Drum(lx, y + plinth, lz, 1.2f * radius, 1.08f * radius, foot, 1, Ashlar);
            float shaft = (brokenAt ?? height - neck - capital) - plinth - foot;
            Drum(lx, y + plinth + foot, lz, radius, radius * (brokenAt is null ? 0.86f : 0.94f), shaft, 1, Fluted);
            if (brokenAt is not null) return;
            Drum(lx, y + height - neck - capital, lz, 0.9f * radius, 1.12f * radius, neck, 1, Bronze);
            Box(lx - wide, y + height - capital, lz - wide, lx + wide, y + height, lz + wide, Carved, Paving);
        }

        /// <summary>
        /// A flight of stairs, solid underneath: from the edge at <paramref name="a"/> it climbs
        /// along its run (toward +a, or −a when <paramref name="back"/>), each step
        /// <paramref name="run"/> deep and <paramref name="rise"/> high, between c0 and c1 across,
        /// up from y0 (and <paramref name="sunk"/> into what it stands on).
        /// </summary>
        public void Flight(bool alongX, float a, bool back, float c0, float c1, float y0, int steps, float rise, float run, Surface side, float sunk = 0f)
        {
            for (int i = 0; i < steps; i++)
            {
                float from = back ? a - (i + 1) * run : a + i * run;
                Run(alongX, from, from + run, c0, c1, y0 - sunk, y0 + (i + 1) * rise, side, Paving);
            }
        }

        /// <summary>A level slab from y−thick to y over a rectangle, with a rectangular opening in it (a stairwell, a fallen roof).</summary>
        public void Slab(float x0, float z0, float x1, float z1, float y, float thick, Surface side, float hx0 = 0, float hz0 = 0, float hx1 = 0, float hz1 = 0)
        {
            if (hx1 <= hx0 || hz1 <= hz0)
            {
                Box(x0, y - thick, z0, x1, y, z1, side, Paving);
                return;
            }
            Box(x0, y - thick, z0, hx0, y, z1, side, Paving);
            Box(hx1, y - thick, z0, x1, y, z1, side, Paving);
            Box(hx0, y - thick, z0, hx1, y, hz0, side, Paving);
            Box(hx0, y - thick, hz1, hx1, y, z1, side, Paving);
        }

        /// <summary>
        /// A stretch of wall with a round-headed opening in its middle (a door, a window): from a0
        /// to a1 along its run, c0 to c1 thick, y0 to y1 high; the opening starts
        /// <paramref name="sill"/> above y0, its arch springs at <paramref name="spring"/> above y0.
        /// </summary>
        public void Pierced(bool alongX, float a0, float a1, float c0, float c1, float y0, float y1, float sill, float spring, float radius, Surface surface)
        {
            float mid = (a0 + a1) / 2, cross = (c0 + c1) / 2;
            Run(alongX, a0, a1, c0, c1, y0, y0 + sill, surface);
            Run(alongX, a0, mid - radius, c0, c1, y0 + sill, y0 + spring, surface);
            Run(alongX, mid + radius, a1, c0, c1, y0 + sill, y0 + spring, surface);
            if (alongX) ArchWall(mid, y0 + spring, cross, a1 - a0, y1 - y0 - spring, c1 - c0, radius, surface, axis: 2);
            else ArchWall(cross, y0 + spring, mid, a1 - a0, y1 - y0 - spring, c1 - c0, radius, surface, axis: 0);
        }
    }

    // ---- The temple ------------------------------------------------------------------------------

    private void Temple(Builder t)
    {
        t.Footprint(-33, -7, 33, 45);
        // The podium, its top course carved and standing a little proud; a carved strip up the middle.
        t.Box(-32, -Podium - 1, 0, 32, -0.8f, 44, Mossy);
        t.Box(-32.5f, -0.8f, -0.5f, 32.5f, 0, 44.5f, Carved, Paving);
        t.Box(-1.6f, 0, -0.5f, 1.6f, 0.05f, 33, Carved, Carved, solid: false);

        // The stair: a quarter of a metre a step, half a metre deep, down to the ground; its cheeks
        // step down beside it, a brazier burning on each.
        const int steps = (int)(Podium / 0.25f) - 1;
        for (int i = 0; i < steps; i++)
            t.Box(-9, -Podium - 1, -1f - i * 0.5f, 9, -(i + 1) * 0.25f, -0.5f - i * 0.5f, Ashlar, Paving);
        foreach (int side in (int[])[-1, 1])
        {
            t.Box(MathF.Min(side * 11.5f, side * 9f), -Podium - 1, -4.5f, MathF.Max(side * 11.5f, side * 9f), 1f, -0.5f, Mossy, Paving);
            t.Box(MathF.Min(side * 11.5f, side * 9f), -Podium - 1, -6.5f, MathF.Max(side * 11.5f, side * 9f), -1f, -4.5f, Mossy, Paving);
            float x = side * 10.25f, z = -1.75f;
            t.Box(x - 0.7f, 1f, z - 0.7f, x + 0.7f, 1.9f, z + 0.7f, Carved, Paving);
            t.Drum(x, 1.9f, z, 0.45f, 0.85f, 0.5f, 1, Bronze);
            t.Drum(x, 2.4f, z, 0.6f, 0.1f, 1.1f, 1, Glow, solid: false);
            t.Light(x, 3.2f, z, Cyan * 1.6f, 14f);
        }

        // The colonnade: eight columns, two of them broken; the entablature stands only over the middle six.
        const float columns = 13.8f;
        foreach (int x in (int[])[-28, -20, -12, -4, 4, 12, 20, 28])
            t.Column(x, 0, 5, 1.3f, columns, x == 20 ? 4.5f : x == -28 ? 7.5f : null);
        t.Box(-23, columns, 3.3f, 15, columns + 1.5f, 6.7f, Ashlar);
        t.Box(15, columns, 3.3f, 16.6f, columns + 0.8f, 6.7f, Ashlar);
        t.Box(-22.3f, columns + 1.4f, 3.05f, 14.1f, columns + 1.6f, 6.95f, Bronze, solid: false);
        t.Box(-22.2f, columns + 1.5f, 3.1f, 14, columns + 2.7f, 6.9f, Carved);
        t.Box(-21.6f, columns + 2.7f, 2.5f, 13, columns + 3.3f, 7.5f, Ashlar, Paving);
        // What fell: drums of the broken columns, and blocks of the entablature.
        t.Drum(16, 0, 1.6f, 1.15f, 1.1f, 3.2f, 0, Fluted);
        t.Drum(23.2f, 0, 7.5f, 1.1f, 1.05f, 2.6f, 2, Fluted);
        t.Drum(24.5f, 0, 2.2f, 1.1f, 1.1f, 1.1f, 1, Fluted);
        t.Drum(-26, 0, 1.2f, 1.1f, 1.05f, 2.4f, 2, Fluted);
        t.Fallen(18.5f, 0.5f, 8.6f, 1.2f, 0.5f, 0.9f, 0.5f, 0.2f, Mossy);
        t.Fallen(21.8f, 0.35f, 3.0f, 0.8f, 0.35f, 0.6f, 1.1f, -0.25f, Ashlar);
        t.Fallen(-24, 0.4f, 7.8f, 0.9f, 0.4f, 0.7f, 2.2f, 0.3f, Mossy);

        // The great wall: two piers, the arch between them, and above it the wall round the great
        // opening; whole on the left, broken down in steps on the right.
        t.Box(-22, 0, 16, -5, 11, 20, Ashlar);
        t.Box(5, 0, 16, 22, 11, 20, Ashlar);
        t.ArchWall(0, 11, 18, 44, 7, 4, 5, Ashlar);
        t.Box(-22, 18, 16, -6.5f, 30, 20, Ashlar);
        t.RoundWall(0, 24.5f, 18, 13, 13, 4, 3.2f, Ashlar);
        (float To, float Height)[] broken = [(10, 30), (13.5f, 28.2f), (16.5f, 25.4f), (19.5f, 22), (22, 19.6f)];
        for (int i = 0; i < broken.Length; i++)
            t.Box(i == 0 ? 6.5f : broken[i - 1].To, 18, 16, broken[i].To, broken[i].Height, 20, Ashlar, Ledge);
        t.Box(-8, 31, 15.5f, 7, 32, 20.5f, Carved, Paving);
        t.Box(-22.6f, 30, 15.4f, -6.5f, 30.8f, 20.6f, Carved, Paving);
        // Its mouldings: a carved course at the springing of the arch, a line of bronze above it.
        t.Box(-22.3f, 10.6f, 15.7f, -4.9f, 11.4f, 20.3f, Carved, solid: false);
        t.Box(4.9f, 10.6f, 15.7f, 22.3f, 11.4f, 20.3f, Carved, solid: false);
        t.Box(-22.2f, 17.8f, 15.8f, 22.2f, 18.2f, 20.2f, Bronze, solid: false);
        t.Ring(0, 11, 15.75f, 5, 5.8f, 0.5f, Carved, half: true);
        t.Box(-0.7f, 15.7f, 15.2f, 0.7f, 17.6f, 16, Bronze, solid: false);
        // The great ring: carved stone, two rings of bronze, and the light in the opening.
        t.Ring(0, 24.5f, 15.75f, 5.5f, 6.3f, 0.5f, Carved);
        t.Ring(0, 24.5f, 15.65f, 4.5f, 4.9f, 0.7f, Bronze);
        t.Ring(0, 24.5f, 15.8f, 3.2f, 3.7f, 0.6f, Bronze);
        t.Ring(0, 24.5f, 18, 2.5f, 3.2f, 0.7f, Glow);
        t.Light(0, 24.5f, 14.5f, Cyan * 2.2f, 26f);
        t.Light(0, 24.5f, 21.5f, Cyan * 2.2f, 26f);
        // Pilasters with feet of bronze and carved heads, a lamp on the inner pair; between them a
        // standing stone on a pedestal, where a statue was.
        foreach (int side in (int[])[-1, 1])
        {
            foreach (int at in (int[])[9, 20])
            {
                float x = side * at;
                t.Box(x - 1, 0, 15.3f, x + 1, 17.7f, 16, Shaded);
                t.Box(x - 1.2f, -0.1f, 15.1f, x + 1.2f, 0.9f, 16.2f, Bronze, solid: false);
                t.Box(x - 1.3f, 16.8f, 15, x + 1.3f, 17.8f, 16.2f, Carved, solid: false);
            }
            t.Box(side * 9 - 0.15f, 6.9f, 14.7f, side * 9 + 0.15f, 7.1f, 15.3f, Bronze, solid: false);
            t.Box(side * 9 - 0.35f, 6f, 14.35f, side * 9 + 0.35f, 6.9f, 15.05f, Glow, solid: false);
            t.Light(side * 9, 6.4f, 14.2f, Blocks.CrystalLight * 1.6f, 9f);
            t.Box(side * 14.5f - 1.4f, 0, 13.2f, side * 14.5f + 1.4f, 2.2f, 16, Carved, Paving);
            t.Drum(side * 14.5f, 2.2f, 14.6f, 0.95f, 0.35f, 6.5f, 1, Shaded);
        }

        // The towers: the left one whole, crowned, a crystal burning on it; the right one fallen in.
        t.Box(-30, 0, 14, -22, 24, 22, Ashlar);
        t.Box(-30.3f, 11.6f, 13.7f, -21.7f, 12.4f, 22.3f, Carved, solid: false);
        t.Box(-26.6f, 14, 13.9f, -25.4f, 19, 14, Bronze, solid: false);
        t.Box(-30.6f, 24, 13.4f, -21.4f, 25, 22.6f, Carved, Paving);
        foreach (float x in (float[])[-30.6f, -23])
        foreach (float z in (float[])[13.4f, 21])
            t.Box(x, 25, z, x + 1.6f, 26.6f, z + 1.6f, Ashlar, Paving);
        t.Box(-27, 25, 17, -25, 26, 19, Bronze);
        t.Drum(-26, 26, 18, 0.9f, 0.15f, 3.6f, 1, Glow, solid: false);
        t.Light(-26, 28, 18, Blocks.CrystalLight * 2.2f, 30f);
        t.Box(22, 0, 14, 30, 13, 22, Ashlar, Ledge);
        t.Box(21.7f, 11.6f, 13.7f, 30.3f, 12.4f, 22.3f, Carved, solid: false);
        t.Box(22, 13, 14, 26, 18.5f, 22, Ashlar, Ledge);
        t.Box(26, 13, 18, 30, 15.5f, 22, Mossy, Ledge);
        t.Box(22, 18.5f, 18, 24.5f, 20.4f, 22, Ashlar, Ledge);

        // The hall behind the arch, open to the sky: its walls (the right one broken down toward the
        // back), three pairs of columns, an arch still standing over the first and the last.
        t.Box(-12, 0, 20, -10, 12, 42, Ashlar);
        t.Box(-12.4f, 12, 20, -9.6f, 12.6f, 42.4f, Carved, Paving);
        (float To, float Height)[] fallen = [(26, 12), (31, 9), (36, 6.2f), (42, 3.6f)];
        for (int i = 0; i < fallen.Length; i++)
            t.Box(10, 0, i == 0 ? 20 : fallen[i - 1].To, 12, fallen[i].Height, fallen[i].To, i >= 2 ? Mossy : Ashlar, Ledge);
        t.Box(-10, 0, 40, 4, 14, 42, Ashlar, Paving);
        t.Box(4, 0, 40, 8, 10, 42, Ashlar, Ledge);
        t.Box(8, 0, 40, 10, 5.5f, 42, Mossy, Ledge);
        t.Ring(0, 3, 39.75f, 4, 4.8f, 0.5f, Bronze, half: true);
        t.Ring(0, 3, 39.85f, 0, 4, 0.3f, Carved, half: true);
        foreach (int z in (int[])[24, 30, 36])
        foreach (int side in (int[])[-1, 1])
            t.Column(side * 7, 0, z, 0.8f, 9, z == 30 && side == 1 ? 4.2f : null);
        t.ArchWall(0, 9, 24, 15.6f, 7.2f, 1.6f, 6, Ashlar);
        t.ArchWall(0, 9, 36, 15.6f, 7.2f, 1.6f, 6, Ashlar);
        // The dais at the far end, and on it the crystal.
        t.Box(-5, 0, 33, 5, 0.4f, 40, Ashlar, Paving);
        t.Box(-4, 0.4f, 34, 4, 0.8f, 40, Ashlar, Paving);
        t.Box(-3, 0.8f, 35, 3, 1.2f, 40, Ashlar, Paving);
        t.Drum(0, 1.2f, 37.5f, 1.1f, 0.9f, 1.6f, 1, Bronze);
        t.Drum(0, 2.8f, 37.5f, 0.95f, 0.12f, 5.2f, 1, Glow, solid: false);
        t.Light(0, 5, 37.2f, Blocks.CrystalLight * 2.2f, 22f);

        t.Walk("il tempio, dalla scalinata al cristallo", (0, -Podium, -12), (0, 0, 2), (0, 0, 18), (0, 1.2f, 35.6f));
    }

    // ---- The gate and the wall -------------------------------------------------------------------
    // (x along the wall, z across it: the wall's middle is z = 0, the outside is −z.)

    private void Gate(Builder g)
    {
        const float walk = 7f; // the height of the wall's top
        g.Footprint(-40, -4, 40, 4.5f);
        // The pylons: solid to the height of the wall, then two masses with the wall's walk passing between them under a lintel.
        foreach (int side in (int[])[-1, 1])
        {
            float x0 = MathF.Min(side * 3, side * 11), x1 = MathF.Max(side * 3, side * 11);
            g.Box(x0, -1, -3.5f, x1, walk, 4.5f, Ashlar, Paving);
            g.Box(x0, walk, -3.5f, x1, 12.5f, -1.5f, Ashlar, Paving);
            g.Box(x0, walk, 1.5f, x1, 12.5f, 4.5f, Ashlar, Paving);
            g.Box(x0, walk + 2.7f, -1.5f, x1, 12.5f, 1.5f, Ashlar, Paving);
            g.Box(x0 - 0.4f, 12.5f, -3.9f, x1 + 0.4f, 13.4f, 4.9f, Carved, Paving);
            g.Box(x0 - 0.3f, walk - 0.8f, -3.8f, x1 + 0.3f, walk, -3.5f, Carved, solid: false);
            g.Box(side * 7 - 0.4f, 3.2f, -4.1f, side * 7 + 0.4f, 4.2f, -3.5f, Glow, solid: false);
            g.Light(side * 7, 3.7f, -4.4f, Blocks.CrystalLight * 1.6f, 10f);
        }
        // The arch between them, the walk going on over it.
        g.ArchWall(0, 3, 0, 6, walk - 3, 3, 3, Ashlar);
        g.Ring(0, 3, -1.75f, 3, 3.6f, 0.5f, Carved, half: true);
        g.Box(-0.5f, 6.1f, -2.2f, 0.5f, 7.4f, -1.5f, Bronze, solid: false);
        // The wall either side, three metres thick: a parapet with merlons on the outside. The left
        // one is broken down toward its end; the right one whole, a stair climbing to its top inside.
        g.Box(-28, -1, -1.5f, -11, walk, 1.5f, Ashlar, Paving);
        g.Box(-33, -1, -1.5f, -28, 5.2f, 1.5f, Ashlar, Ledge);
        g.Box(-37, -1, -1.5f, -33, 3.1f, 1.5f, Mossy, Ledge);
        g.Box(-40, -1, -1.5f, -37, 1.2f, 1.5f, Mossy, Ledge);
        g.Box(11, -1, -1.5f, 40, walk, 1.5f, Ashlar, Paving);
        g.Box(-28, walk, -1.5f, -11, walk + 0.9f, -1.1f, Ashlar, Paving);
        g.Box(11, walk, -1.5f, 40, walk + 0.9f, -1.1f, Ashlar, Paving);
        for (float x = 11.5f; x < 39.5f; x += 3f) g.Box(x, walk + 0.9f, -1.5f, x + 1.5f, walk + 1.7f, -1.1f, Ashlar, Paving);
        for (float x = -27.5f; x < -11.5f; x += 3f) g.Box(x, walk + 0.9f, -1.5f, x + 1.5f, walk + 1.7f, -1.1f, Ashlar, Paving);
        g.Flight(alongX: true, 36.4f, back: true, 1.5f, 3.3f, 0, 28, 0.25f, 0.4f, Ashlar, sunk: 1f);
        g.Box(23f, -1, 1.5f, 25.2f, walk, 3.3f, Ashlar, Paving); // the landing at its top
        g.Fallen(-34.5f, 0.5f, 3.2f, 1.1f, 0.5f, 0.8f, 0.7f, 0.25f, Mossy);
        g.Fallen(-38.5f, 0.4f, -3f, 0.9f, 0.4f, 0.7f, 1.9f, -0.2f, Mossy);

        g.Walk("le mura, dalla scala fino sopra la porta", (38, 0, 6), (37, 0, 2.4f), (24f, walk, 2.4f), (24f, walk, 0.3f), (0, walk, 0.3f));
    }

    // ---- The avenue ------------------------------------------------------------------------------

    private void Avenue(Builder a)
    {
        // Pairs of columns from the gate to the temple's stair, some broken; a basin of light half way.
        (int Z, float? Left, float? Right)[] pairs = [(-70, null, 5.2f), (-58, null, null), (-34, 3.4f, null), (-22, null, null), (-12, null, 6.4f)];
        foreach (var (z, left, right) in pairs)
        {
            a.Column(-8, 0, z, 0.9f, 8.5f, left);
            a.Column(8, 0, z, 0.9f, 8.5f, right);
            a.Footprint(-9.5f, z - 1.5f, -6.5f, z + 1.5f);
            a.Footprint(6.5f, z - 1.5f, 9.5f, z + 1.5f);
        }
        a.Drum(10.5f, 0, -72.5f, 0.85f, 0.8f, 2.6f, 2, Fluted);
        a.Drum(-12, 0, -33, 0.85f, 0.8f, 2.2f, 0, Fluted);
        a.Fallen(11.5f, 0.35f, -10.5f, 0.8f, 0.35f, 0.6f, 0.4f, 0.2f, Mossy);

        a.Footprint(-5, -51, 5, -41);
        a.Box(-5, -0.6f, -51, 5, 0.25f, -41, Mossy, Paving);
        a.Box(-4, 0.25f, -50, 4, 1.0f, -42, Carved, Paving);
        a.Box(-3.2f, 0.3f, -49.2f, 3.2f, 1.05f, -42.8f, Glow, Glow, solid: false);
        a.Light(0, 2.2f, -46, Cyan * 1.8f, 16f);
    }

    // ---- The keep --------------------------------------------------------------------------------
    // Twelve metres square, walls a metre and a half thick, four floors five metres apart. A flight
    // of twenty steps runs along each wall in turn (left, back, right, front), from one corner to
    // the next, through an opening in the floor above; the last comes out on the roof.

    private void Keep(Builder k)
    {
        const float size = 12f, wall = 1.5f, storey = 5f, strip = 1.6f, run = 0.29f, rise = 0.25f;
        const int floors = 4, steps = 20;
        float inner0 = wall, inner1 = size - wall, top = floors * storey;
        float well0 = inner0 + strip, well1 = inner1 - strip; // a flight's run, between the two corner landings
        k.Footprint(-1, -1, size + 1, size + 1);
        k.Box(-1, -1.3f, -1, size + 1, 0, size + 1, Mossy, Paving);

        // The walls, storey by storey: the door in front, a window in every wall above.
        for (int floor = 0; floor < floors; floor++)
        {
            float y0 = floor * storey, y1 = y0 + storey;
            foreach (bool alongX in (bool[])[true, false])
            foreach (bool far in (bool[])[false, true])
            {
                float a0 = alongX ? 0 : wall, a1 = alongX ? size : size - wall, c0 = far ? size - wall : 0, c1 = far ? size : wall;
                if (floor == 0 && alongX && !far) k.Pierced(alongX, a0, a1, c0, c1, y0, y1, 0, 2.4f, 1.5f, Ashlar);
                else if (floor == 0) k.Run(alongX, a0, a1, c0, c1, y0, y1, Ashlar);
                else k.Pierced(alongX, a0, a1, c0, c1, y0, y1, 1.1f, 2.6f, 1f, Ashlar);
            }
            // A carved course round the outside at each floor (four strips: nothing of it inside, where the floors and the stairwells are).
            k.Box(-0.25f, y1 - 0.5f, -0.25f, size + 0.25f, y1, 0, Carved, solid: false);
            k.Box(-0.25f, y1 - 0.5f, size, size + 0.25f, y1, size + 0.25f, Carved, solid: false);
            k.Box(-0.25f, y1 - 0.5f, 0, 0, y1, size, Carved, solid: false);
            k.Box(size, y1 - 0.5f, 0, size + 0.25f, y1, size, Carved, solid: false);
        }
        k.Ring(size / 2, 2.4f, -0.2f, 1.5f, 1.9f, 0.5f, Bronze, half: true);

        // The floors, each open over the flight that comes up to it, a low wall along the opening;
        // and the flights. (Which wall a flight runs along: 0 left, toward +z; 1 back, toward +x;
        // 2 right, toward −z; 3 front, toward −x.)
        for (int flight = 0; flight < floors; flight++)
        {
            float y0 = flight * storey, y1 = y0 + storey;
            bool alongX = flight % 2 == 1, back = flight >= 2;
            float c0 = flight is 0 or 3 ? inner0 : inner1 - strip, c1 = c0 + strip;
            k.Flight(alongX, back ? well1 : well0, back, c0, c1, y0, steps, rise, run, Ashlar);
            // The floor above, open over the flight.
            if (alongX) k.Slab(inner0, inner0, inner1, inner1, y1, 0.5f, Ashlar, well0, c0, well1, c1);
            else k.Slab(inner0, inner0, inner1, inner1, y1, 0.5f, Ashlar, c0, well0, c1, well1);
            // A low wall along the open side of the well, on the floor above.
            float rail = flight is 0 or 3 ? c1 : c0 - 0.25f;
            k.Run(alongX, well0, well1, rail, rail + 0.25f, y1, y1 + 0.9f, Carved, Paving);
        }

        // The roof: a parapet with merlons, broken at one corner, and a fire of crystal in the middle.
        foreach (bool alongX in (bool[])[true, false])
        foreach (bool far in (bool[])[false, true])
        {
            float c0 = far ? size - 0.5f : 0, c1 = c0 + 0.5f;
            float from = alongX ? 0 : 0.5f, end = alongX ? (far ? size - 4 : size) : size - 0.5f; // (the far corner has fallen)
            k.Run(alongX, from, end, c0, c1, top, top + 1f, Ashlar, Ledge);
            for (float a = from + 0.5f; a + 1.2f < end; a += 2.6f) k.Run(alongX, a, a + 1.2f, c0, c1, top + 1f, top + 1.8f, Ashlar, Paving);
        }
        k.Box(size / 2 - 1, top, size / 2 - 1, size / 2 + 1, top + 0.8f, size / 2 + 1, Carved, Paving);
        k.Drum(size / 2, top + 0.8f, size / 2, 0.5f, 0.9f, 0.5f, 1, Bronze);
        k.Drum(size / 2, top + 1.3f, size / 2, 0.7f, 0.1f, 2.4f, 1, Glow, solid: false);
        k.Light(size / 2, top + 2.4f, size / 2, Blocks.CrystalLight * 2.2f, 30f);
        k.Box(size / 2 - 0.3f, 0, size - wall - 0.9f, size / 2 + 0.3f, 1.1f, size - wall - 0.3f, Glow, solid: false);
        k.Light(size / 2, 1.4f, size - wall - 1.4f, Cyan * 1.4f, 9f);

        // In at the door, round the four walls, out on the roof.
        float mid = inner0 + strip / 2, far1 = inner1 - strip / 2;
        k.Walk("la torre, dalla porta al tetto", (size / 2, -0.3f, -5), (size / 2, 0, 2.2f), (mid, 0, mid), (mid, storey, far1), (far1, 2 * storey, far1),
            (far1, 3 * storey, mid), (mid, top, mid), (size / 2 - 1.8f, top, size / 2));
    }

    // ---- The archive -----------------------------------------------------------------------------
    // A hall twenty-four metres by sixteen, three arches in its front. A great stair in the middle
    // climbs to a gallery that runs along the back and both sides, five metres up, on small
    // columns; the roof has fallen in over the middle.

    private void Archive(Builder h)
    {
        const float width = 24f, depth = 16f, wall = 1.2f, gallery = 5f, roof = 11f, walk = 3f;
        float inner0 = wall, innerX = width - wall, innerZ = depth - wall;
        h.Footprint(-1, -1, width + 1, depth + 1);
        h.Box(-1, -1.3f, -1, width + 1, 0, depth + 1, Mossy, Paving);

        // The front: three arched doors, and a round window over each.
        for (int bay = 0; bay < 3; bay++)
        {
            float a0 = bay * 8f, a1 = a0 + 8f, mid = a0 + 4f;
            h.Pierced(alongX: true, a0, a1, 0, wall, 0, 6.5f, 0, 3.4f, 2f, Ashlar);
            h.RoundWall(mid, 8.75f, wall / 2, 8f, 4.5f, wall, 1.2f, Ashlar);
            h.Ring(mid, 8.75f, -0.15f, 1.2f, 1.6f, 0.4f, Bronze);
            h.Ring(mid, 3.4f, -0.15f, 2f, 2.4f, 0.4f, Carved, half: true);
        }
        h.Box(-0.3f, 6.2f, -0.3f, width + 0.3f, 6.8f, 0, Carved, solid: false);
        // The other walls: solid below, a row of windows at the gallery's height.
        h.Box(0, 0, depth - wall, width, gallery, depth, Ashlar);
        h.Box(0, 0, wall, wall, gallery, depth - wall, Ashlar);
        h.Box(width - wall, 0, wall, width, gallery, depth - wall, Ashlar);
        for (int bay = 0; bay < 3; bay++)
            h.Pierced(alongX: true, bay * 8f, bay * 8f + 8f, depth - wall, depth, gallery, roof, 1.2f, 3f, 1.1f, Ashlar);
        foreach (bool far in (bool[])[false, true])
            for (int bay = 0; bay < 2; bay++)
            {
                float a0 = wall + bay * (depth - 2 * wall) / 2, a1 = a0 + (depth - 2 * wall) / 2;
                h.Pierced(alongX: false, a0, a1, far ? width - wall : 0, far ? width : wall, gallery, roof, 1.2f, 3f, 1.1f, Ashlar);
            }

        // The gallery: a floor along the back and both sides, a low wall on its open edge, small columns under it.
        float edgeZ = innerZ - walk, edge0 = inner0 + walk, edge1 = innerX - walk;
        h.Slab(inner0, edgeZ, innerX, innerZ, gallery, 0.5f, Ashlar);
        h.Slab(inner0, inner0, edge0, edgeZ, gallery, 0.5f, Ashlar);
        h.Slab(edge1, inner0, innerX, edgeZ, gallery, 0.5f, Ashlar);
        h.Box(edge0, gallery, inner0, edge0 + 0.25f, gallery + 0.9f, edgeZ, Carved, Paving);
        h.Box(edge1 - 0.25f, gallery, inner0, edge1, gallery + 0.9f, edgeZ, Carved, Paving);
        h.Box(edge0 + 0.25f, gallery, edgeZ - 0.25f, 10.5f, gallery + 0.9f, edgeZ, Carved, Paving);
        h.Box(13.5f, gallery, edgeZ - 0.25f, edge1 - 0.25f, gallery + 0.9f, edgeZ, Carved, Paving);
        foreach (float z in (float[])[3f, 7f, 11f])
        {
            h.Column(edge0 - 0.5f, 0, z, 0.4f, gallery - 0.5f);
            h.Column(edge1 + 0.5f, 0, z, 0.4f, gallery - 0.5f);
        }
        foreach (float x in (float[])[7f, 17f]) h.Column(x, 0, edgeZ + 0.5f, 0.4f, gallery - 0.5f);

        // The great stair up the middle, to the gallery at the back.
        const int steps = 20;
        h.Flight(alongX: false, edgeZ - steps * 0.4f, back: false, 10.5f, 13.5f, 0, steps, 0.25f, 0.4f, Ashlar);
        foreach (float x in (float[])[10.5f - 0.5f, 13.5f])
            h.Box(x, 0, edgeZ - steps * 0.4f - 0.6f, x + 0.5f, 1.2f, edgeZ - steps * 0.4f, Carved, Paving);

        // The roof, fallen in over the middle; what fell lies on the floor.
        h.Slab(-0.4f, -0.4f, width + 0.4f, depth + 0.4f, roof + 0.6f, 0.6f, Carved, 7, 3, 17, 10);
        h.Fallen(8.2f, 0.45f, 3.6f, 1.3f, 0.45f, 0.9f, 0.6f, 0.2f, Mossy);
        h.Fallen(16.4f, 0.4f, 5.2f, 1.0f, 0.4f, 0.8f, 2.4f, -0.25f, Ashlar);
        h.Fallen(15.2f, 0.3f, 2.4f, 0.6f, 0.3f, 0.5f, 1.2f, 0.3f, Mossy);
        // Stone shelves along the gallery's back wall, lecterns, and a lamp at each end.
        for (float x = 2.5f; x < width - 3f; x += 4f) h.Box(x, gallery, innerZ - 0.6f, x + 2.5f, gallery + 1.8f, innerZ, Shaded, Paving);
        foreach (float x in (float[])[inner0 + 1.2f, innerX - 1.2f])
        {
            float lectern = x < width / 2 ? inner0 : innerX - 0.8f; // (against the wall, out of the way)
            h.Box(lectern, gallery, 4f, lectern + 0.8f, gallery + 1.1f, 4.7f, Bronze, Paving);
            h.Box(x - 0.3f, gallery + 1.2f, innerZ - 1.6f, x + 0.3f, gallery + 2f, innerZ - 1.2f, Glow, solid: false);
            h.Light(x, gallery + 1.6f, innerZ - 1.8f, Cyan * 1.4f, 10f);
        }

        h.Walk("l'archivio, dalla porta alla galleria", (12, -0.3f, -5), (12, 0, 2), (12, 0, edgeZ - steps * 0.4f - 1), (12, gallery, edgeZ + 1.2f),
            (inner0 + 1.4f, gallery, edgeZ + 1.2f), (inner0 + 1.4f, gallery, 3f));
    }
}
