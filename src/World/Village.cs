using System.Numerics;

namespace Alone.World;

/// <summary>
/// A test of a village (16 October 2026, the user's request: houses from Quaternius' Medieval
/// Village MegaKit, on flattened ground near where the game starts). A paved street with houses
/// either side facing it, on one levelled site (<see cref="TerrainField.FlatSite"/>) a little way
/// from the start, off the footpath and the water: <see cref="Pieces"/> says which piece of the
/// pack goes where, the renderer draws them with the pack's pictures. The houses are modelled on
/// those of the pack's own picture, at the pack's own scale (a figure of about 1.8 m: the 1.25 m
/// character is small beside them). (The first test, a one-storey cottage scaled to the character
/// and coloured one colour a triangle, was "un giocattolo".) Pure.
/// </summary>
public sealed class Village
{
    public const float KitScale = 1f;
    private const float Module = 2f;   // (the pack's grid: a wall is 2 m long, a storey 3 m high)
    private const float Storey = 3f;
    private const float StreetHalf = 3f, StreetLong = 17f; // (the street: half its width, and how far it runs each way from the middle)
    private const float FlatInner = 21f, FlatOuter = 32f;  // (metres: the site's flat middle and the ring over which it meets the land)

    /// <summary>One piece of the pack (its file name) and where it goes in the world.</summary>
    public readonly record struct Piece(string Name, Matrix4x4 Place);

    /// <summary>
    /// A house: <paramref name="Wide"/> modules across its front, <paramref name="Deep"/> deep,
    /// one or two storeys, its ground floor of stone or plaster, a balcony over the door or not,
    /// and how its windows fall (<paramref name="Windows"/>: a pattern, so the houses differ).
    /// </summary>
    public readonly record struct Kind(int Wide, int Deep, int Storeys, bool Stone, bool Balcony, int Windows);

    /// <summary>A house of the village: what it is, where its middle is and which way its front faces (a yaw).</summary>
    public readonly record struct House(Kind Kind, Vector2 Center, float Facing)
    {
        public float HalfWidth => Kind.Wide * Module / 2f * KitScale;
        public float HalfDepth => Kind.Deep * Module / 2f * KitScale;
    }

    // The houses along the street: which side (-1 left, +1 right, as one walks the street from
    // its far end toward the start), how far along it, and what each is.
    private static readonly (int Side, float Along, Kind Kind)[] Plan =
    [
        (-1, -10f, new(3, 4, 2, true, true, 0)),
        (-1, 0.5f, new(2, 3, 1, false, false, 1)),
        (-1, 10f, new(3, 3, 2, false, true, 2)),
        (1, -8.5f, new(4, 4, 2, true, false, 3)),
        (1, 4f, new(2, 4, 2, true, false, 4)),
    ];

    public Vector2 Center { get; }
    /// <summary>Which way the street runs toward the start (radians, as the player's yaw).</summary>
    public float Facing { get; }
    public TerrainField.FlatSite Site { get; }
    public IReadOnlyList<House> Houses { get; }
    public IReadOnlyList<Piece> Pieces { get; }
    /// <summary>The ground floors' walls (and the open doors), as segments over the ground: their ends (x, z) and half their thickness.</summary>
    public IReadOnlyList<(Vector2 A, Vector2 B, float Half)> Walls { get; }

    private Village(Vector2 center, float facing, float level)
    {
        Center = center;
        Facing = facing;
        Site = new TerrainField.FlatSite(center.X, center.Y, FlatInner, FlatOuter, level);
        var ahead = new Vector2(MathF.Cos(facing), MathF.Sin(facing));
        var aside = new Vector2(-ahead.Y, ahead.X);
        var houses = new List<House>();
        foreach (var (side, along, kind) in Plan)
        {
            // Its front on the street: the house stands back from the street's edge by a metre.
            float back = StreetHalf + 1f + kind.Deep * Module / 2f * KitScale;
            var middle = center + ahead * along + aside * (side * back);
            var front = -aside * side;
            houses.Add(new House(kind, middle, MathF.Atan2(front.Y, front.X)));
        }
        Houses = houses;
        var pieces = new List<Piece>();
        var walls = new List<(Vector2, Vector2, float)>();
        foreach (var house in houses)
        {
            var at = new Vector3(house.Center.X, level, house.Center.Y);
            pieces.AddRange(Build(house.Kind, at, house.Facing));
            walls.AddRange(HouseWalls(house.Kind, at, house.Facing));
        }
        pieces.AddRange(Street(new Vector3(center.X, level, center.Y), facing));
        Pieces = pieces;
        Walls = walls;
    }

    /// <summary>Whether (x, z) is under a house or within <paramref name="margin"/> of its walls, or on the street (no grass, flowers, trees or stones there).</summary>
    public bool Covers(float x, float z, float margin)
    {
        var p = new Vector2(x, z);
        if (Within(p, Center, Facing, StreetLong, StreetHalf, margin)) return true;
        foreach (var house in Houses)
            if (Within(p, house.Center, house.Facing, house.HalfDepth, house.HalfWidth, margin)) return true;
        return false;
    }

    // Whether p is in the rectangle round `middle`, `halfAhead` along `facing` and `halfAside` across it, grown by `margin`.
    private static bool Within(Vector2 p, Vector2 middle, float facing, float halfAhead, float halfAside, float margin)
    {
        var d = p - middle;
        float c = MathF.Cos(facing), s = MathF.Sin(facing);
        return MathF.Abs(d.X * c + d.Y * s) <= halfAhead + margin && MathF.Abs(-d.X * s + d.Y * c) <= halfAside + margin;
    }

    /// <summary>
    /// The site of the village of the world: the nearest place to <paramref name="start"/>
    /// (between NearestAway and FarthestAway metres) dry, nearly level, clear of the footpath
    /// (<paramref name="pathDistance"/>) by its flat middle; its street runs toward the start.
    /// None if there is no such place.
    /// </summary>
    public static Village? Near(TerrainField terrain, Vector2 start, Func<float, float, float> pathDistance)
    {
        const float NearestAway = 30f, FarthestAway = 150f;
        for (float r = NearestAway; r <= FarthestAway; r += 4f)
        {
            int steps = Math.Max(8, (int)(r * MathF.Tau / 6f));
            for (int k = 0; k < steps; k++)
            {
                float a = k * MathF.Tau / steps;
                var at = start + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
                if (pathDistance(at.X, at.Y) < FlatInner + 3f) continue;
                // Dry and nearly level over the flat middle (its ring too): the ground there is levelled to its mean.
                float low = float.MaxValue, high = float.MinValue, sum = 0f;
                int n = 0;
                for (float dz = -FlatOuter; dz <= FlatOuter; dz += 3f)
                for (float dx = -FlatOuter; dx <= FlatOuter; dx += 3f)
                {
                    float d2 = dx * dx + dz * dz;
                    if (d2 > FlatOuter * FlatOuter) continue;
                    float h = terrain.Height(at.X + dx, at.Y + dz);
                    low = MathF.Min(low, h);
                    if (d2 > FlatInner * FlatInner) continue;
                    (high, sum, n) = (MathF.Max(high, h), sum + h, n + 1);
                }
                if (low < TerrainField.WaterLevel + 1.5f || high - low > 4f) continue;
                var toStart = start - at;
                return new Village(at, MathF.Atan2(toStart.Y, toStart.X), sum / n);
            }
        }
        return null;
    }

    // A house's frame: the pack's +z is its front, turned to face `facing` (a yaw: x = cos, z = sin).
    private static Matrix4x4 Frame(Vector3 at, float facing) =>
        Matrix4x4.CreateRotationY(MathF.PI / 2f - facing) * Matrix4x4.CreateScale(KitScale) * Matrix4x4.CreateTranslation(at);

    private static float Middle(int i, int count) => (i - (count - 1) / 2f) * Module;
    // (The door: in the middle of the front, or on its left with an even number of modules.)
    private static int DoorModule(Kind kind) => (kind.Wide - 1) / 2;

    // A house, after those of the pack's picture: a ground floor of rough stone with stone quoins,
    // or of plaster with wooden posts; a studded door, open inward, among arched windows with their
    // shutters open; a beam round it at the first floor; above, plaster in a timber frame with
    // narrow arched windows and, over the door, a door onto a balcony on two brackets if it has one;
    // a round-tile roof with plastered gables and a chimney; a stone kerb round its foot.
    private static List<Piece> Build(Kind kind, Vector3 at, float facing)
    {
        var pieces = new List<Piece>();
        var house = Frame(at, facing);
        void Put(string name, Vector3 where, float turn = 0f, Vector3? scale = null) => pieces.Add(new(name,
            Matrix4x4.CreateScale(scale ?? Vector3.One) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(where) * house));
        int wide = kind.Wide, deep = kind.Deep, door = DoorModule(kind);
        float halfW = wide * Module / 2f, halfD = deep * Module / 2f, doorX = Middle(door, wide);
        bool upper = kind.Storeys > 1, balcony = upper && kind.Balcony;

        for (int i = 0; i < wide; i++)
        for (int j = 0; j < deep; j++)
        {
            Put(kind.Stone ? "Floor_Brick" : "Floor_WoodDark", new(Middle(i, wide), 0.02f, Middle(j, deep)));
            if (upper) Put("Floor_WoodDark", new(Middle(i, wide), Storey + 0.02f, Middle(j, deep)));
        }

        // The walls: a side's modules from the left as seen from outside; whether each has a window
        // follows the house's pattern (never on both neighbours of a corner, rarely three in a row).
        string groundWall = kind.Stone ? "Wall_UnevenBrick_Straight" : "Wall_Plaster_Straight";
        string groundWindow = kind.Stone ? "Wall_UnevenBrick_Window_Wide_Round" : "Wall_Plaster_Window_Wide_Round";
        string groundDoor = kind.Stone ? "Wall_UnevenBrick_Door_Round" : "Wall_Plaster_Door_Round";
        bool Window(int side, int i, int count) => ((i * 7 + side * 3 + kind.Windows * 5) % 3 != 0) == (count < 3 || i % 2 == (side + kind.Windows) % 2);
        void Side(int side, int count, Func<int, Vector3> where, float turn)
        {
            for (int i = 0; i < count; i++)
            {
                var w = where(i);
                var up = w + new Vector3(0f, Storey, 0f);
                bool isDoor = side == 0 && i == door;
                bool window = !isDoor && Window(side, i, count);
                Put(isDoor ? groundDoor : window ? groundWindow : groundWall, w, turn);
                if (window) { Put("Window_Wide_Round1", w, turn); Put("WindowShutters_Wide_Round_Open", w, turn); }
                if (!upper) continue;
                bool upperDoor = isDoor && balcony;
                bool upperWindow = !upperDoor && (isDoor || !window || count < 3);
                Put(upperDoor ? "Wall_Plaster_Door_Round" : upperWindow ? "Wall_Plaster_Window_Thin_Round" : "Wall_Plaster_WoodGrid", up, turn);
                Put("Wall_BottomCover", up, turn);
                if (upperWindow) { Put("Window_Thin_Round1", up, turn); Put("WindowShutters_Thin_Round_Open", up, turn); }
            }
        }
        // (Rotations: the pack's walls face +z; a quarter turn faces them +x, and so on.)
        Side(0, wide, i => new(Middle(i, wide), 0f, halfD), 0f);                       // front
        Side(1, wide, i => new(-Middle(i, wide), 0f, -halfD), MathF.PI);                // back
        Side(2, deep, i => new(halfW, 0f, -Middle(i, deep)), MathF.PI / 2f);            // right
        Side(3, deep, i => new(-halfW, 0f, Middle(i, deep)), -MathF.PI / 2f);           // left

        // Corners (the pack's quoin and kerb corner fit the front-left corner; turned for the others).
        foreach (var (x, z, turn) in (ReadOnlySpan<(float, float, float)>)[(-halfW, halfD, 0f), (halfW, halfD, MathF.PI / 2f), (halfW, -halfD, MathF.PI), (-halfW, -halfD, -MathF.PI / 2f)])
        {
            Put(kind.Stone ? "Corner_ExteriorWide_Brick" : "Corner_ExteriorWide_Wood", new(x, 0f, z), turn);
            if (upper) Put("Corner_ExteriorWide_Wood", new(x, Storey, z), turn);
            Put("Prop_ExteriorBorder_Corner", new(x, 0f, z), turn);
        }
        // The stone kerb round the foot of the walls, but before the door.
        for (int i = 0; i < wide; i++)
        {
            if (i != door) Put("Prop_ExteriorBorder_Straight1", new(Middle(i, wide), 0f, halfD));
            Put("Prop_ExteriorBorder_Straight1", new(-Middle(i, wide), 0f, -halfD), MathF.PI);
        }
        for (int j = 0; j < deep; j++)
        {
            Put("Prop_ExteriorBorder_Straight1", new(halfW, 0f, -Middle(j, deep)), MathF.PI / 2f);
            Put("Prop_ExteriorBorder_Straight1", new(-halfW, 0f, Middle(j, deep)), -MathF.PI / 2f);
        }

        // The door open inward (its leaf runs along +x when shut, from the hinge at the left of the
        // opening); the balcony's shut, the balcony a metre out on two brackets.
        Put(kind.Stone ? "Door_2_Round" : "Door_1_Round", new(doorX - 0.53f, 0f, halfD - 0.12f), MathF.PI / 2f);
        if (balcony)
        {
            Put("Door_1_Round", new(doorX - 0.53f, Storey, halfD - 0.1f));
            Put("Floor_WoodDark_Half3", new(doorX, Storey + 0.02f, halfD + 1f));
            Put("Balcony_Cross_Straight", new(doorX, Storey, halfD));
            foreach (float x in (ReadOnlySpan<float>)[-0.85f, 0.85f])
                Put("Prop_Support", new(doorX + x, 0.1f, halfD), 0f, new Vector3(1f, 1f, 0.52f));
        }

        // The roof (its ridge from front to back) on the top storey's walls, the gables front and back.
        float eaves = kind.Storeys * Storey;
        Put($"Roof_RoundTiles_{2 * wide}x{2 * deep}", new(0f, eaves, 0f));
        Put($"Roof_Front_Brick{2 * wide}", new(0f, eaves, halfD));
        Put($"Roof_Front_Brick{2 * wide}", new(0f, eaves, -halfD), MathF.PI);
        Put("Prop_Chimney", new(-halfW + 1.2f, eaves, -halfD + 1.8f));
        return pieces;
    }

    // The street: rough paving down the middle of the site, and by it carts, crates, loose bricks and fences.
    private static List<Piece> Street(Vector3 at, float facing)
    {
        var pieces = new List<Piece>();
        var street = Frame(at, facing); // (the frame's +z runs along the street, toward the start)
        void Put(string name, Vector3 where, float turn = 0f) => pieces.Add(new(name, Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(where) * street));
        for (float z = -StreetLong + 1f; z < StreetLong; z += Module)
        for (float x = -StreetHalf + 1f; x < StreetHalf; x += Module)
            Put("Floor_UnevenBrick", new(x, 0.03f, z));
        // (In the frame of the street +x is the left side's. The gaps between the houses: on the
        // left from -7 to -1.5 and from 2.5 to 7 along it, on the right from -4.5 to 2.)
        Put("Prop_Wagon", new(-6f, 0f, -1.2f), 0.1f);
        Put("Prop_Wagon", new(6.2f, 0f, 4.8f), 3f);
        Put("Prop_Crate", new(5.2f, 0f, -4.5f), 0.4f);
        Put("Prop_Crate", new(5.4f, 0f, -3.6f), 1.1f);
        Put("Prop_Crate", new(-5.3f, 0f, 1.2f), 0.7f);
        Put("Prop_Brick1", new(2.4f, 0.05f, 8f), 0.5f);
        Put("Prop_Brick2", new(-2.1f, 0.05f, -12f), 2.1f);
        Put("Prop_WoodenFence_Single", new(-6f, 0f, 15.5f), MathF.PI / 2f);
        Put("Prop_WoodenFence_Extension1", new(-6f, 0f, 13.5f), MathF.PI / 2f);
        Put("Prop_WoodenFence_Extension2", new(6.5f, 0f, -15f), MathF.PI / 2f);
        return pieces;
    }

    // A house's ground floor walls block the way: each a segment along the middle of its
    // thickness (the pack's walls run from 0.31 behind their outer face to 0.09 in front of it),
    // WallHalf metres thick each side, as high as the house; the front's leaves the doorway
    // (DoorHalf of the pack's units each side of its middle; either side the wall stops its own
    // thickness short of it, so the opening is as wide as it looks), and the open door's leaf
    // blocks the way too. Flying over the houses, they do not.
    private const float WallMiddle = 0.11f, DoorHalf = 0.53f, DoorLeaf = 1.1f;
    private const float WallHalf = 0.16f, LeafHalf = 0.13f, WallsHeight = (2f * Storey + 6f) * KitScale;

    private static List<(Vector2, Vector2, float)> HouseWalls(Kind kind, Vector3 at, float facing)
    {
        var house = Frame(at, facing);
        Vector2 W(float x, float z) { var p = Vector3.Transform(new Vector3(x, 0f, z), house); return new(p.X, p.Z); }
        float halfW = kind.Wide * Module / 2f, halfD = kind.Deep * Module / 2f, front = halfD - WallMiddle, side = halfW - WallMiddle;
        float doorX = Middle(DoorModule(kind), kind.Wide), jamb = DoorHalf + WallHalf / KitScale;
        return
        [
            (W(-halfW, front), W(doorX - jamb, front), WallHalf), (W(doorX + jamb, front), W(halfW, front), WallHalf), // the front, either side of the doorway
            (W(-halfW, -front), W(halfW, -front), WallHalf),                                                          // the back
            (W(side, -halfD), W(side, halfD), WallHalf), (W(-side, -halfD), W(-side, halfD), WallHalf),               // the sides
            (W(doorX - DoorHalf, halfD - 0.12f), W(doorX - DoorHalf, halfD - 0.12f - DoorLeaf), LeafHalf),            // the open door, against the jamb
        ];
    }

    /// <summary>Keeps a body of <paramref name="radius"/> at <paramref name="position"/> out of the walls.</summary>
    public void ResolveCollision(ref Vector3 position, float radius)
    {
        if (position.Y > Site.Level + WallsHeight || position.Y < Site.Level - 2f) return;
        if (Vector2.DistanceSquared(new Vector2(position.X, position.Z), Center) > FlatInner * FlatInner) return;
        foreach (var (a, b, thick) in Walls)
        {
            float reach = thick + radius;
            var p = new Vector2(position.X, position.Z);
            var ab = b - a;
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
            var nearest = a + ab * t;
            var away = p - nearest;
            float distance = away.Length();
            if (distance >= reach) continue;
            // (Right on the line: pushed out the way the wall faces.)
            if (distance < 1e-4f) away = new Vector2(-ab.Y, ab.X);
            var pushed = nearest + Vector2.Normalize(away) * reach;
            position.X = pushed.X;
            position.Z = pushed.Y;
        }
    }
}
