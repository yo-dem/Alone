using System.Numerics;

namespace Alone.World;

/// <summary>
/// A first test of a village (16 October 2026, the user's request: houses from Quaternius'
/// Medieval Village MegaKit, on flattened ground near where the game starts). For now one cottage
/// on a flat site (<see cref="TerrainField.FlatSite"/>) a little way from the start, off the
/// footpath and the water: <see cref="Pieces"/> says which piece of the pack goes where, the
/// renderer draws them. The pack is made for a figure of about 1.8 m: it is brought to the
/// character's 1.25 m by <see cref="KitScale"/> (a door 1.75 m high, a storey 2.25 m). Pure.
/// </summary>
public sealed class Village
{
    public const float KitScale = 0.75f;
    private const float Module = 2f;           // (the pack's grid: a wall is 2 m long, 3 m high)
    private const int Side = 3;                // (the cottage: 3 by 3 modules, 6 by 6 m in the pack's units)
    private const float FlatInner = 6.5f, FlatOuter = 13f; // (metres: the site's flat middle and the ring over which it meets the land)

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
        Pieces = Cottage(at, facing);
        Walls = CottageWalls(at, facing);
    }

    // The walls block the way (the user's request, 16 October 2026): each a segment along the
    // middle of its thickness (the pack's walls run from 0.31 behind their outer face to 0.09 in
    // front of it), WallHalf metres thick each side once scaled, as high as the house; the front's
    // has the doorway (DoorHalf of the pack's units each side of its middle), and the open door's
    // leaf blocks the way too. Flying over the house, they do not.
    private const float WallMiddle = 0.11f, DoorHalf = 0.53f, DoorLeaf = 1.1f;
    private const float WallHalf = 0.16f, LeafHalf = 0.05f, WallsHeight = 3.2f * KitScale;

    /// <summary>The walls (and the open door), as segments over the ground: their ends (x, z) and half their thickness.</summary>
    public IReadOnlyList<(Vector2 A, Vector2 B, float Half)> Walls { get; }
    private float Level => Site.Level;

    private static List<(Vector2, Vector2, float)> CottageWalls(Vector3 at, float facing)
    {
        var house = Matrix4x4.CreateRotationY(MathF.PI / 2f - facing) * Matrix4x4.CreateScale(KitScale) * Matrix4x4.CreateTranslation(at);
        Vector2 W(float x, float z) { var p = Vector3.Transform(new Vector3(x, 0f, z), house); return new(p.X, p.Z); }
        float half = Side * Module / 2f, line = half - WallMiddle;
        // (Either side of the doorway the wall stops its own thickness short of it, so the opening
        // is as wide as it looks: 0.8 m, for the 0.54 m of the character.)
        float jamb = DoorHalf + WallHalf / KitScale;
        return
        [
            (W(-half, line), W(-jamb, line), WallHalf), (W(jamb, line), W(half, line), WallHalf), // the front, either side of the doorway
            (W(-half, -line), W(half, -line), WallHalf),                                         // the back
            (W(line, -half), W(line, half), WallHalf), (W(-line, -half), W(-line, half), WallHalf), // the sides
            (W(-DoorHalf - LeafHalf / KitScale, half - 0.12f), W(-DoorHalf - LeafHalf / KitScale, half - 0.12f - DoorLeaf), LeafHalf), // the open door, against the jamb
        ];
    }

    /// <summary>Keeps a body of <paramref name="radius"/> at <paramref name="position"/> out of the walls.</summary>
    public void ResolveCollision(ref Vector3 position, float radius)
    {
        if (position.Y > Level + WallsHeight || position.Y < Level - 2f) return;
        if (Vector2.DistanceSquared(new Vector2(position.X, position.Z), Center) > (HalfSide + 2f) * (HalfSide + 2f)) return;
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
            // (Right on the line: pushed out the way the wall faces, round from its middle.)
            if (distance < 1e-4f) away = new Vector2(-ab.Y, ab.X);
            var pushed = nearest + Vector2.Normalize(away) * reach;
            position.X = pushed.X;
            position.Z = pushed.Y;
        }
    }

    /// <summary>Half the cottage's side, in metres (the walls' outer faces).</summary>
    public static float HalfSide => Side * Module / 2f * KitScale;

    /// <summary>Whether (x, z) is under the cottage or within <paramref name="margin"/> of its walls (no grass, flowers, trees or stones there).</summary>
    public bool Covers(float x, float z, float margin)
    {
        var d = new Vector2(x, z) - Center;
        float c = MathF.Cos(Facing), s = MathF.Sin(Facing);
        float along = d.X * c + d.Y * s, across = -d.X * s + d.Y * c;
        float half = HalfSide + margin;
        return MathF.Abs(along) <= half && MathF.Abs(across) <= half;
    }

    /// <summary>
    /// The site of the village of the world: the nearest place to <paramref name="start"/>
    /// (between NearestAway and FarthestAway metres) dry, nearly level, clear of the footpath
    /// (<paramref name="pathDistance"/>) by its flat middle and more; its front faces the start.
    /// None if there is no such place.
    /// </summary>
    public static Village? Near(TerrainField terrain, Vector2 start, Func<float, float, float> pathDistance)
    {
        const float NearestAway = 14f, FarthestAway = 60f;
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
                if (low < TerrainField.WaterLevel + 1.5f || high - low > 2f) continue;
                var toStart = start - at;
                return new Village(at, MathF.Atan2(toStart.Y, toStart.X), sum / n);
            }
        }
        return null;
    }

    // The cottage, its front (door between two windows) facing the way `facing` says: walls of
    // plaster between wooden corner posts on a floor of dark planks, the door open inward, under a
    // roof of round tiles with plastered gables front and back, and a chimney.
    private static List<Piece> Cottage(Vector3 at, float facing)
    {
        var pieces = new List<Piece>();
        // The pack's +z is the front: turned so that it faces `facing` (as a yaw: x = cos, z = sin).
        var house = Matrix4x4.CreateRotationY(MathF.PI / 2f - facing) * Matrix4x4.CreateScale(KitScale) * Matrix4x4.CreateTranslation(at);
        void Put(string name, Vector3 where, float turn = 0f) => pieces.Add(new(name, Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(where) * house));
        float half = Side * Module / 2f; // 3: the walls' line, in the pack's units
        for (int i = 0; i < Side; i++)
        for (int j = 0; j < Side; j++)
            Put("Floor_WoodDark", new((i - 1) * Module, 0.02f, (j - 1) * Module));
        // Each side's three walls, their outer face out (the pack's walls face +z): front, back, right, left.
        string[] front = ["Wall_Plaster_Window_Wide_Round", "Wall_Plaster_Door_Round", "Wall_Plaster_Window_Wide_Round"];
        string[] back = ["Wall_Plaster_Straight", "Wall_Plaster_Window_Wide_Round", "Wall_Plaster_Straight"];
        string[] sides = ["Wall_Plaster_Straight", "Wall_Plaster_Window_Wide_Round", "Wall_Plaster_Straight"];
        for (int i = 0; i < Side; i++)
        {
            float o = (i - 1) * Module;
            Put(front[i], new(o, 0f, half));
            Put(back[i], new(-o, 0f, -half), MathF.PI);
            Put(sides[i], new(half, 0f, -o), MathF.PI / 2f);
            Put(sides[i], new(-half, 0f, o), -MathF.PI / 2f);
            if (front[i].Contains("Window")) Put("Window_Wide_Round1", new(o, 0f, half));
            if (back[i].Contains("Window")) Put("Window_Wide_Round1", new(-o, 0f, -half), MathF.PI);
            if (sides[i].Contains("Window"))
            {
                Put("Window_Wide_Round1", new(half, 0f, -o), MathF.PI / 2f);
                Put("Window_Wide_Round1", new(-half, 0f, o), -MathF.PI / 2f);
            }
        }
        foreach (var (x, z) in (ReadOnlySpan<(float, float)>)[(half, half), (-half, half), (half, -half), (-half, -half)])
            Put("Corner_Exterior_Wood", new(x, 0f, z));
        // The door, hinged at the left of its opening and swung in (its leaf runs along +x when shut).
        Put("Door_1_Round", new(-0.53f, 0f, half - 0.12f), MathF.PI / 2f);
        // The roof (its ridge from front to back) on the walls' top, the gables over front and back.
        Put("Roof_RoundTiles_6x6", new(0f, 3f, 0f));
        Put("Roof_Front_Brick6", new(0f, 3f, half));
        Put("Roof_Front_Brick6", new(0f, 3f, -half), MathF.PI);
        Put("Prop_Chimney", new(-1.6f, 3f, -1.2f));
        // A crate and a short fence by the door.
        Put("Prop_Crate", new(2.2f, 0f, half + 1.2f), 0.3f);
        Put("Prop_WoodenFence_Single", new(-2.6f, 0f, half + 1.8f));
        return pieces;
    }
}
