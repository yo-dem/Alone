using System.Numerics;

namespace Alone.World;

/// <summary>
/// A test of a village (16 October 2026, the user's request: houses from Quaternius' Medieval
/// Village MegaKit, on flattened ground near where the game starts). For now one house on a flat
/// site (<see cref="TerrainField.FlatSite"/>) a little way from the start, off the footpath and the
/// water: <see cref="Pieces"/> says which piece of the pack goes where, the renderer draws them with
/// the pack's pictures. The first one, a one-storey cottage scaled to the character, "un
/// giocattolo" the user said: this one is modelled on the houses of the pack's own picture, at the
/// pack's own scale (a figure of about 1.8 m: the 1.25 m character is small beside it). Pure.
/// </summary>
public sealed class Village
{
    public const float KitScale = 1f;
    private const float Module = 2f;   // (the pack's grid: a wall is 2 m long, a storey 3 m high)
    private const float Storey = 3f;
    private const int Wide = 3, Deep = 4; // (the house: 3 modules across its front, 4 deep)
    private const float FlatInner = 7.5f, FlatOuter = 15f; // (metres: the site's flat middle and the ring over which it meets the land)

    /// <summary>One piece of the pack (its file name) and where it goes in the world.</summary>
    public readonly record struct Piece(string Name, Matrix4x4 Place);

    public Vector2 Center { get; }
    /// <summary>Which way the front door faces (radians, as the player's yaw).</summary>
    public float Facing { get; }
    public TerrainField.FlatSite Site { get; }
    public IReadOnlyList<Piece> Pieces { get; }

    private Village(Vector2 center, float facing, float level)
    {
        Center = center;
        Facing = facing;
        Site = new TerrainField.FlatSite(center.X, center.Y, FlatInner, FlatOuter, level);
        var at = new Vector3(center.X, level, center.Y);
        Pieces = House(at, facing);
        Walls = HouseWalls(at, facing);
    }

    /// <summary>Half the house's width (along its front) and depth, in metres (the walls' outer faces).</summary>
    public static float HalfWidth => Wide * Module / 2f * KitScale;
    public static float HalfDepth => Deep * Module / 2f * KitScale;

    /// <summary>Whether (x, z) is under the house or within <paramref name="margin"/> of its walls (no grass, flowers, trees or stones there).</summary>
    public bool Covers(float x, float z, float margin)
    {
        var d = new Vector2(x, z) - Center;
        float c = MathF.Cos(Facing), s = MathF.Sin(Facing);
        float ahead = d.X * c + d.Y * s, aside = -d.X * s + d.Y * c; // (along the way the front faces, and across it)
        return MathF.Abs(ahead) <= HalfDepth + margin && MathF.Abs(aside) <= HalfWidth + margin;
    }

    /// <summary>
    /// The site of the village of the world: the nearest place to <paramref name="start"/>
    /// (between NearestAway and FarthestAway metres) dry, nearly level, clear of the footpath
    /// (<paramref name="pathDistance"/>) by its flat middle and more; its front faces the start.
    /// None if there is no such place.
    /// </summary>
    public static Village? Near(TerrainField terrain, Vector2 start, Func<float, float, float> pathDistance)
    {
        const float NearestAway = 16f, FarthestAway = 70f;
        for (float r = NearestAway; r <= FarthestAway; r += 3f)
        {
            int steps = Math.Max(8, (int)(r * MathF.Tau / 4f));
            for (int k = 0; k < steps; k++)
            {
                float a = k * MathF.Tau / steps;
                var at = start + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
                if (pathDistance(at.X, at.Y) < FlatOuter + 2f) continue;
                // Dry and nearly level over the flat middle: the ground there is levelled to its mean.
                float low = float.MaxValue, high = float.MinValue, sum = 0f;
                int n = 0;
                for (float dz = -FlatInner; dz <= FlatInner; dz += 1.5f)
                for (float dx = -FlatInner; dx <= FlatInner; dx += 1.5f)
                {
                    if (dx * dx + dz * dz > FlatInner * FlatInner) continue;
                    float h = terrain.Height(at.X + dx, at.Y + dz);
                    (low, high, sum, n) = (MathF.Min(low, h), MathF.Max(high, h), sum + h, n + 1);
                }
                if (low < TerrainField.WaterLevel + 1.5f || high - low > 2.5f) continue;
                var toStart = start - at;
                return new Village(at, MathF.Atan2(toStart.Y, toStart.X), sum / n);
            }
        }
        return null;
    }

    // The house's frame: the pack's +z is its front, turned to face `facing` (a yaw: x = cos, z = sin).
    private static Matrix4x4 Frame(Vector3 at, float facing) =>
        Matrix4x4.CreateRotationY(MathF.PI / 2f - facing) * Matrix4x4.CreateScale(KitScale) * Matrix4x4.CreateTranslation(at);

    // The house, after those of the pack's picture: a ground floor of rough stone with stone
    // quoins, a studded door between two wide arched windows with their shutters open; a beam
    // round it at the first floor; above, plaster in a timber frame, wooden corner posts, narrow
    // arched windows with open shutters and, at the front, a door onto a balcony on two brackets;
    // a long roof of round tiles with plastered gables and a chimney; a stone kerb round its foot;
    // a crate, a cart and a fence by the door.
    private static List<Piece> House(Vector3 at, float facing)
    {
        var pieces = new List<Piece>();
        var house = Frame(at, facing);
        void Put(string name, Vector3 where, float turn = 0f, Vector3? scale = null) => pieces.Add(new(name,
            Matrix4x4.CreateScale(scale ?? Vector3.One) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(where) * house));
        float halfW = Wide * Module / 2f, halfD = Deep * Module / 2f;
        float Middle(int i, int count) => (i - (count - 1) / 2f) * Module;

        // Floors: stone below, planks above.
        for (int i = 0; i < Wide; i++)
        for (int j = 0; j < Deep; j++)
        {
            Put("Floor_Brick", new(Middle(i, Wide), 0.02f, Middle(j, Deep)));
            Put("Floor_WoodDark", new(Middle(i, Wide), Storey + 0.02f, Middle(j, Deep)));
        }

        // A side of the house: its modules' walls (ground floor, first floor), from the left as seen
        // from outside, each with its windows and shutters, and the beam between the floors.
        void Side(string[] ground, string[] upper, Func<int, Vector3> where, float turn)
        {
            for (int i = 0; i < ground.Length; i++)
            {
                var w = where(i);
                var up = w + new Vector3(0f, Storey, 0f);
                Put(ground[i], w, turn);
                Put(upper[i], up, turn);
                Put("Wall_BottomCover", up, turn);
                if (ground[i].EndsWith("Window_Wide_Round")) { Put("Window_Wide_Round1", w, turn); Put("WindowShutters_Wide_Round_Open", w, turn); }
                if (ground[i].EndsWith("Window_Thin_Round")) { Put("Window_Thin_Round1", w, turn); Put("WindowShutters_Thin_Round_Open", w, turn); }
                if (upper[i].EndsWith("Window_Thin_Round")) { Put("Window_Thin_Round1", up, turn); Put("WindowShutters_Thin_Round_Open", up, turn); }
            }
        }
        const string Stone = "Wall_UnevenBrick_Straight", StoneWide = "Wall_UnevenBrick_Window_Wide_Round", StoneThin = "Wall_UnevenBrick_Window_Thin_Round";
        const string Timber = "Wall_Plaster_WoodGrid", TimberThin = "Wall_Plaster_Window_Thin_Round";
        // (Rotations: the pack's walls face +z; a quarter turn faces them +x, and so on.)
        Side([StoneWide, "Wall_UnevenBrick_Door_Round", StoneWide], [TimberThin, "Wall_Plaster_Door_Round", TimberThin],
            i => new(Middle(i, Wide), 0f, halfD), 0f);                                                     // front
        Side([Stone, StoneThin, Stone], [Timber, TimberThin, Timber], i => new(-Middle(i, Wide), 0f, -halfD), MathF.PI); // back
        Side([StoneWide, Stone, Stone, StoneWide], [Timber, TimberThin, TimberThin, Timber],
            i => new(halfW, 0f, -Middle(i, Deep)), MathF.PI / 2f);                                         // right
        Side([StoneWide, Stone, Stone, StoneWide], [Timber, TimberThin, TimberThin, Timber],
            i => new(-halfW, 0f, Middle(i, Deep)), -MathF.PI / 2f);                                        // left

        // Corners: stone quoins below (the pack's quoin and kerb corner fit the front-left corner;
        // turned for the others), wooden posts above.
        foreach (var (x, z, turn) in (ReadOnlySpan<(float, float, float)>)[(-halfW, halfD, 0f), (halfW, halfD, MathF.PI / 2f), (halfW, -halfD, MathF.PI), (-halfW, -halfD, -MathF.PI / 2f)])
        {
            Put("Corner_ExteriorWide_Brick", new(x, 0f, z), turn);
            Put("Corner_ExteriorWide_Wood", new(x, Storey, z), turn);
            Put("Prop_ExteriorBorder_Corner", new(x, 0f, z), turn);
        }
        // The stone kerb round the foot of the walls, but before the door.
        for (int i = 0; i < Wide; i++)
        {
            if (i != Wide / 2) Put("Prop_ExteriorBorder_Straight1", new(Middle(i, Wide), 0f, halfD));
            Put("Prop_ExteriorBorder_Straight1", new(-Middle(i, Wide), 0f, -halfD), MathF.PI);
        }
        for (int j = 0; j < Deep; j++)
        {
            Put("Prop_ExteriorBorder_Straight1", new(halfW, 0f, -Middle(j, Deep)), MathF.PI / 2f);
            Put("Prop_ExteriorBorder_Straight1", new(-halfW, 0f, Middle(j, Deep)), -MathF.PI / 2f);
        }

        // The doors: the studded one open inward (its leaf runs along +x when shut, from the hinge
        // at the left of the opening), the balcony's shut.
        Put("Door_2_Round", new(-0.53f, 0f, halfD - 0.12f), MathF.PI / 2f);
        Put("Door_1_Round", new(-0.53f, Storey, halfD - 0.1f));
        // The balcony: planks a metre out over the front's middle, a railing, two brackets under it.
        Put("Floor_WoodDark_Half3", new(0f, Storey + 0.02f, halfD + 1f));
        Put("Balcony_Cross_Straight", new(0f, Storey, halfD));
        foreach (float x in (ReadOnlySpan<float>)[-0.85f, 0.85f])
            Put("Prop_Support", new(x, 0.1f, halfD), 0f, new Vector3(1f, 1f, 0.52f));

        // The roof (its ridge from front to back) on the first floor's walls, the gables front and back.
        Put("Roof_RoundTiles_6x8", new(0f, 2f * Storey, 0f));
        Put("Roof_Front_Brick6", new(0f, 2f * Storey, halfD));
        Put("Roof_Front_Brick6", new(0f, 2f * Storey, -halfD), MathF.PI);
        Put("Prop_Chimney", new(-1.6f, 2f * Storey, -2.2f));

        // By the door: a crate, a cart, a short fence.
        Put("Prop_Crate", new(2.3f, 0f, halfD + 1.3f), 0.3f);
        Put("Prop_Wagon", new(halfW + 2.2f, 0f, 1.2f), 1.4f);
        Put("Prop_WoodenFence_Single", new(-2.4f, 0f, halfD + 2.4f));
        Put("Prop_WoodenFence_Extension1", new(-4.4f, 0f, halfD + 2.4f));
        return pieces;
    }

    // The ground floor's walls block the way: each a segment along the middle of its thickness
    // (the pack's walls run from 0.31 behind their outer face to 0.09 in front of it), WallHalf
    // metres thick each side, as high as the house; the front's leaves the doorway (DoorHalf of the
    // pack's units each side of its middle; either side the wall stops its own thickness short of
    // it, so the opening is as wide as it looks), and the open door's leaf blocks the way too.
    // Flying over the house, they do not.
    private const float WallMiddle = 0.11f, DoorHalf = 0.53f, DoorLeaf = 1.1f;
    private const float WallHalf = 0.16f, LeafHalf = 0.13f, WallsHeight = (2f * Storey + 4.9f) * KitScale;

    /// <summary>The walls (and the open door), as segments over the ground: their ends (x, z) and half their thickness.</summary>
    public IReadOnlyList<(Vector2 A, Vector2 B, float Half)> Walls { get; }

    private static List<(Vector2, Vector2, float)> HouseWalls(Vector3 at, float facing)
    {
        var house = Frame(at, facing);
        Vector2 W(float x, float z) { var p = Vector3.Transform(new Vector3(x, 0f, z), house); return new(p.X, p.Z); }
        float halfW = Wide * Module / 2f, halfD = Deep * Module / 2f, front = halfD - WallMiddle, side = halfW - WallMiddle;
        float jamb = DoorHalf + WallHalf / KitScale;
        return
        [
            (W(-halfW, front), W(-jamb, front), WallHalf), (W(jamb, front), W(halfW, front), WallHalf), // the front, either side of the doorway
            (W(-halfW, -front), W(halfW, -front), WallHalf),                                          // the back
            (W(side, -halfD), W(side, halfD), WallHalf), (W(-side, -halfD), W(-side, halfD), WallHalf), // the sides
            (W(-DoorHalf, halfD - 0.12f), W(-DoorHalf, halfD - 0.12f - DoorLeaf), LeafHalf),          // the open door, against the jamb
        ];
    }

    /// <summary>Keeps a body of <paramref name="radius"/> at <paramref name="position"/> out of the walls.</summary>
    public void ResolveCollision(ref Vector3 position, float radius)
    {
        if (position.Y > Site.Level + WallsHeight || position.Y < Site.Level - 2f) return;
        if (Vector2.DistanceSquared(new Vector2(position.X, position.Z), Center) > (HalfDepth + HalfWidth + 2f) * (HalfDepth + HalfWidth + 2f)) return;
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
