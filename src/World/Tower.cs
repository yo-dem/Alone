using System.Numerics;

namespace Alone.World;

/// <summary>
/// A ruined watchtower near the start (26 October 2026, after the user's photograph of a painted
/// model, "The Bastion Tower": "una torre che abbia l'aspetto di questa, nella forma e nel colore",
/// and for now only the ground floor to walk in). A square tower of rubble with big corner stones;
/// a pointed doorway framed by voussoirs under a shield, the door of planks and iron straps; a
/// timber band at the first floor, a pointed window barred with iron above; a timber hoarding on
/// struts round the top, a balcony out to one side, a broken parapet with a stone pillar and split
/// posts; a ruined wall to the right and a lean-to on posts to the left. One room inside, cobbled,
/// lit by two slits, ceiled with boards on beams. Built from <see cref="Piece"/>s in the tower's own
/// frame (x across the front, z inward from it, y up from the levelled ground; the door looks to −z)
/// then turned by quarter turns so the door faces the start, and set on a levelled
/// <see cref="Site"/>. The door (the right button near it, aimed at it: <see cref="Toggle"/>)
/// swings in on its hinges; shut, it stands in the doorway (<see cref="DoorShut"/>). Pure rules:
/// nothing here is drawn or saved (the door is shut at every start).
/// </summary>
public sealed class Tower
{
    public const float Half = 3.4f, Depth = 6.8f, Wall = 0.9f; // the body's half width, depth, walls' thickness
    public const float FloorTop = 5.4f, Top = 11.6f; // the ground floor's ceiling, the hoarding's floor
    public const float DoorHalf = 0.7f, DoorSpring = 1.6f, DoorBow = 1.1f; // the doorway's half width, where its arch springs, its arcs' radius
    public const float SwingSeconds = 0.8f, OpenAngle = 1.65f; // how long the door takes, how far it swings in (rad)
    public const float Reach = 2.6f, AimSlack = 1.1f; // the right button opens it from this near, aimed this close to its middle
    public const float Room = 10f; // trees keep this far from the middle

    private static readonly Surface RubbleFace = new(Stone.Rubble, 1f, 3.6f), MossTop = new(Stone.Moss, 1f, 2f);
    private static readonly Surface Planks = new(Stone.Planks, 1f, 2f), Grain = new(Stone.Grain, 1f, 1f), Timber = new(Stone.Timber, 1f, 2f);
    private static readonly Surface Iron = new(Stone.Iron, 1f, 0.8f), Pewter = new(Stone.Pewter, 1f, 0.6f), Cobbles = new(Stone.Cobbles, 1f, 2.4f);
    // (The dark joint round each big stone, behind it: without it the corner stones read as slabs of concrete.)
    private static readonly Surface Mortar = new(Stone.Rubble, 0.35f, 3.6f);

    /// <summary>The ground levelled under it.</summary>
    public TerrainField.FlatSite Site { get; }
    /// <summary>The middle of the body, on the ground.</summary>
    public Vector3 Middle { get; }
    /// <summary>The quarter turns from the tower's frame to the world's.</summary>
    public int Quarter { get; }
    /// <summary>Everything but the door, in the world.</summary>
    public IReadOnlyList<Piece> Pieces { get; }
    /// <summary>The door shut, in the world (only seen: <see cref="DoorBlock"/> stands for it).</summary>
    public IReadOnlyList<Piece> DoorPieces { get; }
    /// <summary>What stops one in the doorway while the door is shut.</summary>
    public Piece DoorBlock { get; }
    /// <summary>The upright the door turns on, and the door's middle, in the world.</summary>
    public Vector3 Hinge { get; }
    public Vector3 DoorMiddle { get; }
    /// <summary>The room as a world box for the light (the shaders' shelter): its walls' inner faces 0.3 m inside it, the door's outer face just out of it.</summary>
    public (Vector3 Min, Vector3 Max) RoomBox { get; }

    /// <summary>Whether the door is wanted open (it gets there over <see cref="SwingSeconds"/>).</summary>
    public bool Open { get; private set; }
    /// <summary>How far the door has swung: 0 shut, 1 open.</summary>
    public float Swing { get; private set; }
    /// <summary>Whether the door is shut, standing in the doorway.</summary>
    public bool DoorShut => !Open && Swing <= 0f;
    /// <summary>The door turned on its hinges as far as it has swung (in to the room).</summary>
    public Matrix4x4 DoorTurn
    {
        get
        {
            float t = Swing * Swing * (3f - 2f * Swing);
            // (Mirrored, the boards lie toward −x of the hinge: a turn this way takes them inward.)
            return Matrix4x4.CreateTranslation(-Hinge) * Matrix4x4.CreateRotationY(OpenAngle * t) * Matrix4x4.CreateTranslation(Hinge);
        }
    }

    private readonly Vector3 _origin;
    private readonly Matrix4x4 _turn, _back;

    private Tower(Vector3 origin, int quarter, float level, Vector2 middle)
    {
        (_origin, Quarter) = (origin, quarter);
        _turn = Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f);
        _back = Matrix4x4.CreateRotationY(-quarter * MathF.PI / 2f);
        Middle = new Vector3(middle.X, level, middle.Y);
        Site = new TerrainField.FlatSite(middle.X, middle.Y, 9f, 18f, level);
        var pieces = new List<Piece>();
        Build(pieces);
        Pieces = pieces.Select(InWorld).ToArray();
        var door = new List<Piece>();
        DoorBlock = InWorld(Door(door));
        DoorPieces = door.Select(InWorld).ToArray();
        Hinge = Point(new Vector3(-DoorHalf + 0.08f, 0f, 0.79f));
        DoorMiddle = Point(new Vector3(0f, 1.3f, 0.79f));
        Vector3 a = Point(new Vector3(-Half + Wall - 0.3f, -0.3f, Wall - 0.12f)), b = Point(new Vector3(Half - Wall + 0.3f, FloorTop, Depth - Wall + 0.3f));
        RoomBox = (Vector3.Min(a, b), Vector3.Max(a, b));
    }

    /// <summary>The door shut again, as at a new game.</summary>
    public void Reset() => (Open, Swing, _wasShut) = (false, 0f, true);

    /// <summary>The door open at once (a test view: ALONE_DOOR=open).</summary>
    public void OpenAtOnce() => (Open, Swing, _wasShut) = (true, 1f, false);

    /// <summary>
    /// The right button pressed: if one stands within <see cref="Reach"/> of the door and the view
    /// (from <paramref name="eye"/> along <paramref name="look"/>) passes near its middle, the door
    /// opens, or shuts. Whether it did.
    /// </summary>
    public bool Toggle(Vector3 feet, Vector3 eye, Vector3 look)
    {
        if (new Vector2(feet.X - DoorMiddle.X, feet.Z - DoorMiddle.Z).Length() > Reach) return false;
        float along = Vector3.Dot(DoorMiddle - eye, look);
        if (along <= 0f || Vector3.Distance(eye + look * along, DoorMiddle) > AimSlack) return false;
        Open = !Open;
        return true;
    }

    /// <summary>The door swings toward where it is wanted. Whether it moved, and whether it just stopped or started standing in the doorway.</summary>
    public bool Update(float dt, out bool shutChanged)
    {
        float before = Swing;
        Swing = Math.Clamp(Swing + (Open ? dt : -dt) / SwingSeconds, 0f, 1f);
        shutChanged = _wasShut != DoorShut;
        _wasShut = DoorShut;
        return Swing != before || shutChanged;
    }
    private bool _wasShut = true; // (as the last Update left it)

    /// <summary>Whether (x, z) is under the tower or what stands by it (no grass, flowers or stones there).</summary>
    public bool Covers(float x, float z)
    {
        var p = Local(new Vector3(x, 0f, z));
        bool body = p.X > -Half - 0.4f && p.X < Half + 0.4f && p.Z > -0.4f && p.Z < Depth + 0.4f;
        bool leanTo = p.X > -Half - 3.0f && p.X < -Half && p.Z > 0.4f && p.Z < 4.6f;
        bool walls = p.X > Half && p.X < Half + 5.2f && p.Z > 0.1f && p.Z < 1.6f || p.X > -Half - 3.8f && p.X < -Half && p.Z > Depth - 1.3f && p.Z < Depth + 0.2f;
        return body || leanTo || walls;
    }

    /// <summary>Whether <paramref name="feet"/> stand in the room (where the view goes to the eyes: from behind the room is too small to see).</summary>
    public bool Indoors(Vector3 feet)
    {
        var p = Local(feet);
        return p.X > -Half + Wall - 0.3f && p.X < Half - Wall + 0.3f && p.Z > Wall - 0.35f && p.Z < Depth - Wall + 0.3f && p.Y < FloorTop - 1f;
    }

    /// <summary>Whether a tree at (x, z) would stand too near.</summary>
    public bool Crowds(float x, float z) => new Vector2(x - Middle.X, z - Middle.Z).LengthSquared() < Room * Room;

    // ---- Where it stands ----------------------------------------------------------------------

    /// <summary>
    /// Where the tower stands in the world of <paramref name="seed"/>: some 24 to 40 m from the start,
    /// on dry ground gentle enough to level (none where <paramref name="taken"/>: a path, a clearing),
    /// the door turned to the start. None if no place will do.
    /// </summary>
    public static Tower? Place(TerrainField terrain, Vector2 start, Func<float, float, bool> taken, int seed)
    {
        float first = Hash(seed, 0, 301) * MathF.Tau;
        foreach (float distance in (ReadOnlySpan<float>)[26f, 32f, 40f])
        for (int i = 0; i < 16; i++)
        {
            float a = first + i * MathF.Tau / 16f;
            var at = start + new Vector2(MathF.Cos(a), MathF.Sin(a)) * distance;
            if (Level(terrain, at, taken) is not { } level) continue;
            // The door (−z of the tower's frame) toward the start: the quarter turn nearest.
            var toStart = Vector2.Normalize(start - at);
            int quarter = 0;
            float best = float.MinValue;
            for (int q = 0; q < 4; q++)
            {
                var front = Vector3.Transform(-Vector3.UnitZ, Matrix4x4.CreateRotationY(q * MathF.PI / 2f));
                float d = front.X * toStart.X + front.Z * toStart.Y;
                if (d > best) (best, quarter) = (d, q);
            }
            var middle = Vector3.Transform(new Vector3(0f, 0f, Depth / 2f), Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f));
            return new Tower(new Vector3(at.X - middle.X, level, at.Y - middle.Z), quarter, level, at);
        }
        return null;
    }

    // The level for a tower at `at`: the ground's mean over its room, if it is all dry, free and
    // gentle enough (no more than 4 m between highest and lowest).
    private static float? Level(TerrainField terrain, Vector2 at, Func<float, float, bool> taken)
    {
        float low = float.MaxValue, high = float.MinValue, sum = 0f;
        int count = 0;
        for (float z = -Room; z <= Room; z += 1f)
        for (float x = -Room; x <= Room; x += 1f)
        {
            if (x * x + z * z > Room * Room) continue;
            float px = at.X + x, pz = at.Y + z, h = terrain.Height(px, pz);
            if (h < TerrainField.WaterLevel + 1.5f || taken(px, pz)) return null;
            (low, high, sum, count) = (MathF.Min(low, h), MathF.Max(high, h), sum + h, count + 1);
        }
        return high - low > 4f ? null : sum / count;
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    // ---- From the tower's frame to the world --------------------------------------------------

    // (The frame is drawn as the builder sees the tower from in front of it, the balcony on the right:
    // facing +z that right is −x, so the frame is mirrored across x on the way to the world; the first
    // screenshot had the balcony on the left of the photograph's.)
    private Vector3 Point(Vector3 p) => _origin + Vector3.Transform(p with { X = -p.X }, _turn);
    private Vector3 Local(Vector3 p) => Vector3.Transform(p - _origin, _back) is var q ? q with { X = -q.X } : default;

    private Piece InWorld(Piece p)
    {
        if (p.Kind is PieceKind.Tilted) p = p with { R0 = -p.R0 };
        if (p.Kind is PieceKind.Leaning) p = p with { R0 = -p.R0, R1 = -p.R1 };
        if (p.Kind != PieceKind.Box) return Turned(p, Quarter) with { A = Point(p.A) };
        Vector3 a = Point(p.A), b = Point(p.B);
        return p with { A = Vector3.Min(a, b), B = Vector3.Max(a, b) };
    }

    // A piece turned by quarter turns about the upright (its place is set by the caller).
    private static Piece Turned(Piece p, int quarter) => p.Kind switch
    {
        PieceKind.Box => p,
        PieceKind.Tilted or PieceKind.Leaning => p with { R0 = p.R0 + quarter * MathF.PI / 2f },
        PieceKind.ArchWall or PieceKind.RoundWall or PieceKind.Ring or PieceKind.HalfRing => p with { Axis = quarter % 2 == 1 ? 2 - p.Axis : p.Axis },
        _ => p,
    };

    // A piece of the front face turned to another face: about the body's middle, by quarter turns.
    private static Piece Face(Piece p, int side)
    {
        if (side == 0) return p;
        var pivot = new Vector3(0f, 0f, Depth / 2f);
        var turn = Matrix4x4.CreateRotationY(side * MathF.PI / 2f);
        Vector3 Move(Vector3 v) => pivot + Vector3.Transform(v - pivot, turn);
        if (p.Kind == PieceKind.Box)
        {
            Vector3 a = Move(p.A), b = Move(p.B);
            return p with { A = Vector3.Min(a, b), B = Vector3.Max(a, b) };
        }
        return Turned(p, side) with { A = Move(p.A) };
    }

    // ---- What it is made of (in its own frame) ------------------------------------------------

    private static Piece Box(Vector3 min, Vector3 max, Surface side, Surface? top = null, bool solid = true) =>
        new(PieceKind.Box, min, max, 0f, 0f, 1, side, top ?? side, solid);

    // A block leaning in the front's plane by `lean` (about z), then turned `face` about the upright.
    private static Piece Lean(Vector3 middle, Vector3 half, float lean, Surface s, float face = 0f, bool solid = false) =>
        new(PieceKind.Leaning, middle, half, face, lean, 1, s, s, solid);

    private static Piece Tilt(Vector3 middle, Vector3 half, float turn, float tip, Surface s, bool solid = false) =>
        new(PieceKind.Tilted, middle, half, turn, tip, 1, s, s, solid);

    private static Surface Rock(int i, int j, float darker = 1f) =>
        new(Hash(i, j, 311) < 0.3f ? Stone.BoulderWarm : Stone.Boulder, (0.86f + 0.24f * Hash(i, j, 312)) * darker, 1.8f);

    // A fallen stone: a block and two smaller ones through it at other angles, so it reads as a rough
    // lump, not a cube (one block each looked like concrete blocks: 26 October 2026); a shade darker.
    private static void Chunk(List<Piece> into, Vector3 middle, Vector3 half, float turn, float tip, Surface s)
    {
        s = s with { Tint = s.Tint * 0.82f };
        into.Add(Tilt(middle, half * new Vector3(0.9f, 0.85f, 0.9f), turn, tip, s));
        into.Add(Tilt(middle + new Vector3(0.25f * half.X, 0.1f * half.Y, -0.2f * half.Z), half * new Vector3(0.75f, 0.95f, 0.7f), turn + 0.65f, tip - 0.35f, s with { Tint = s.Tint * 0.95f }));
        into.Add(Tilt(middle + new Vector3(-0.3f * half.X, -0.05f * half.Y, 0.25f * half.Z), half * new Vector3(0.6f, 0.75f, 0.8f), turn - 0.5f, tip + 0.45f, s with { Tint = s.Tint * 1.05f }));
    }

    private static void Build(List<Piece> into)
    {
        const float H = Half, D = Depth, T = Wall, Low = -1.5f;
        var rubble = RubbleFace;

        // The ground floor's walls, down into the ground (the levelled site has its seams).
        into.Add(Box(new(-H, Low, D - T), new(H, FloorTop, D), rubble));
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        {
            // A side wall with a slit in its middle: whole either side, under it, and round its arch.
            float x0 = s < 0 ? -H : H - T, x1 = x0 + T, mid = s * (H - T / 2f);
            into.Add(Box(new(x0, Low, T), new(x1, FloorTop, 2.9f), rubble));
            into.Add(Box(new(x0, Low, 3.9f), new(x1, FloorTop, D - T), rubble));
            into.Add(Box(new(x0, Low, 2.9f), new(x1, 2.0f, 3.9f), rubble));
            into.Add(new Piece(PieceKind.ArchWall, new(mid, 2.0f, 3.4f), new(1.0f, FloorTop - 2.0f, T), 0.17f, 0.3f, 0, rubble, rubble));
        }
        // The front, round the doorway: the jambs, the pointed arch over it, the threshold.
        into.Add(Box(new(-H, Low, 0f), new(-DoorHalf, FloorTop, T), rubble));
        into.Add(Box(new(DoorHalf, Low, 0f), new(H, FloorTop, T), rubble));
        into.Add(new Piece(PieceKind.ArchWall, new(0f, DoorSpring, T / 2f), new(2f * DoorHalf, FloorTop - DoorSpring, T), DoorHalf, DoorBow, 2, rubble, rubble));
        into.Add(Box(new(-DoorHalf, Low, -0.3f), new(DoorHalf, 0.1f, T), Rock(1, 1, 0.9f)));
        // The room: cobbles, a ceiling of boards on three beams.
        into.Add(Box(new(-H + T, -0.3f, T), new(H - T, 0.1f, D - T), rubble, Cobbles));
        Inside(into);

        // The body above, a hand narrower: whole behind, and in front round a barred pointed window.
        const float Up = 0.1f, Sill = 7.2f, Spring = 7.95f, WinHalf = 0.5f, WinBow = 0.75f;
        into.Add(Box(new(-H + Up, FloorTop, 0.6f), new(H - Up, Top, D - Up), rubble, MossTop));
        into.Add(Box(new(-H + Up, FloorTop, Up), new(H - Up, Sill, 0.6f), rubble, MossTop));
        into.Add(Box(new(-H + Up, Sill, Up), new(-WinHalf, Top, 0.6f), rubble, MossTop));
        into.Add(Box(new(WinHalf, Sill, Up), new(H - Up, Top, 0.6f), rubble, MossTop));
        var window = new Piece(PieceKind.ArchWall, new(0f, Spring, 0.35f), new(2f * WinHalf, Top - Spring, 0.5f), WinHalf, WinBow, 2, rubble, MossTop);
        into.Add(window);
        // (Dark behind the bars; the bars up to the arch.)
        into.Add(Box(new(-WinHalf, Sill, 0.57f), new(WinHalf, Spring + 0.75f, 0.6f), Iron with { Tint = 0.2f }, solid: false));
        foreach (float x in (ReadOnlySpan<float>)[-0.25f, 0f, 0.25f])
            into.Add(Box(new(x - 0.025f, Sill, 0.3f), new(x + 0.025f, Spring + window.ArchTop(x) + 0.03f, 0.35f), Iron, solid: false));
        foreach (float y in (ReadOnlySpan<float>)[-0.45f, 0f, 0.4f])
        {
            float across = y <= 0f ? WinHalf : MathF.Sqrt(WinBow * WinBow - y * y) - (WinBow - WinHalf);
            into.Add(Box(new(-across, Spring + y - 0.025f, 0.3f), new(across, Spring + y + 0.025f, 0.35f), Iron, solid: false));
        }
        into.Add(Box(new(-0.68f, Sill - 0.12f, -0.03f), new(0.68f, Sill + 0.02f, 0.4f), Rock(2, 7), MossTop, solid: false));
        Voussoirs(into, window, Up, 0.33f, 7, 20);
        Jambs(into, WinHalf, Sill + 0.02f, Spring, Up - 0.03f, 0.27f, 21);

        // The doorway's frame: voussoirs, the jamb stones, the shield over it.
        var door = new Piece(PieceKind.ArchWall, new(0f, DoorSpring, T / 2f), default, DoorHalf, DoorBow, 2, rubble, rubble);
        Voussoirs(into, door, 0f, 0.42f, 9, 10);
        Jambs(into, DoorHalf, 0.1f, DoorSpring, -0.08f, 0.45f, 11);
        into.Add(Box(new(-0.28f, 3.35f, -0.12f), new(0.28f, 3.95f, -0.01f), Pewter, solid: false));
        into.Add(Lean(new(0f, 3.35f, -0.065f), new(0.198f, 0.198f, 0.055f), MathF.PI / 4f, Pewter));
        into.Add(Box(new(-0.12f, 3.3f, -0.135f), new(0.12f, 3.8f, -0.12f), Pewter with { Tint = 0.55f }, solid: false)); // (the beast on it, a shade)

        // The corner stones, big and alternating, below and above the timber band.
        for (int side = 0; side < 4; side++)
        {
            var corners = new List<Piece>();
            Quoins(corners, H, 0f, 0.3f, FloorTop - 0.3f, side * 10);
            Quoins(corners, H - Up, Up, FloorTop + 0.1f, Top - 0.2f, side * 10 + 5);
            into.AddRange(corners.Select(p => Face(p, side)));
        }
        // A course of big stones along the foot.
        for (int side = 0; side < 4; side++)
        {
            float x = -H - 0.1f;
            for (int k = 0; x < H; k++)
            {
                float w = 0.7f + 0.5f * Hash(side, k, 321), end = MathF.Min(H + 0.1f, x + w);
                if (side == 0 && end > -DoorHalf - 0.45f && x < DoorHalf + 0.45f) { x = end + 0.03f; continue; }
                into.Add(Face(Box(new(x, -0.2f, -0.12f), new(end, 0.32f + 0.12f * Hash(side, k, 322), 0.4f), Rock(side + 40, k, 0.92f), MossTop, solid: false), side));
                x = end + 0.03f;
            }
        }

        // The timber band at the first floor, iron straps on it, moss on top.
        for (int side = 0; side < 4; side++)
        {
            // (Two or three timbers end to end, each its own section and a little out of true.)
            var band = new List<Piece>();
            for (float x = -H - 0.16f; x < H + 0.1f;)
            {
                int j = side * 8 + (int)((x + H) * 3f);
                float length = MathF.Min(2.2f + 1.6f * Hash(j, 1, 451), H + 0.16f - x), tall = 0.3f + 0.08f * Hash(j, 2, 452), deep = 0.13f + 0.04f * Hash(j, 3, 453);
                if (H + 0.16f - x - length < 0.8f) length = H + 0.16f - x;
                band.Add(Lean(new(x + length / 2f, FloorTop + 0.02f - tall / 2f - 0.02f * Hash(j, 4, 454), 0.01f - deep / 2f), new(length / 2f - 0.01f, tall / 2f, deep / 2f + 0.01f),
                    0.02f * (Hash(j, 5, 455) - 0.5f), Timber with { Tint = 0.8f + 0.3f * Hash(j, 6, 456) }, 0.01f * (Hash(j, 7, 457) - 0.5f)));
                x += length;
            }
            for (int k = -2; k <= 2; k++)
            {
                if (side == 0 && k == 0) continue;
                float x = k * 1.3f;
                band.Add(Box(new(x - 0.05f, FloorTop - 0.45f, -0.2f), new(x + 0.05f, FloorTop + 0.06f, -0.15f), Iron, solid: false));
            }
            into.AddRange(band.Select(p => Face(p, side)));
        }

        // The hoarding round the top: a floor out on posts and struts.
        for (int side = 0; side < 4; side++)
        {
            var hoard = new List<Piece>
            {
                Box(new(-H - 0.6f, Top - 0.15f, -0.6f), new(H + 0.6f, Top + 0.15f, Up), Timber, Planks),
            };
            for (int k = -2; k <= 2; k++)
            {
                if (k == 0) continue;
                float x = k * 1.35f;
                hoard.Add(Box(new(x - 0.1f, Top - 1.7f, -0.28f), new(x + 0.1f, Top - 0.15f, Up), Grain, solid: false));
                hoard.Add(Tilt(new(x, Top - 0.78f, -0.42f), new(0.06f, 0.55f, 0.06f), 0f, -0.6f, Grain));
                hoard.Add(Box(new(x - 0.11f, Top - 1.2f, -0.3f), new(x + 0.11f, Top - 1.1f, -0.26f), Iron, solid: false));
            }
            into.AddRange(hoard.Select(p => Face(p, side)));
        }

        // The broken parapet: courses of differing heights, crenels, slabs over some, fallen stones.
        for (int side = 0; side < 4; side++)
        {
            var wall = new List<Piece>();
            const float W = 0.56f;
            int n = (int)MathF.Round((2f * (H - Up)) / W);
            for (int k = 0; k < n; k++)
            {
                float x0 = -H + Up + k * W, x1 = x0 + W;
                float rise = 1.0f + 1.0f * Hash(side, k, 331);
                if (k % 3 == 1 && Hash(side, k, 332) < 0.7f) rise = 0.45f; // a crenel
                if (side == 3 && k < n / 2) rise *= 0.35f; // fallen where the balcony is (the right side: three quarter turns from the front)
                if (side == 0 && k is 4 or 5) rise = 4.6f + 0.6f * Hash(side, k, 333); // the pillar
                if (side == 2) rise *= 0.7f;
                wall.Add(Box(new(x0, Top + 0.15f, Up), new(x1, Top + 0.15f + rise, Up + 0.7f), rubble, MossTop));
                if (rise == 0.45f && k > 0 && Hash(side, k, 334) < 0.6f)
                    wall.Add(Box(new(x0 - 0.1f, Top + 1.0f, Up - 0.05f), new(x1 + 0.1f, Top + 1.18f, Up + 0.75f), Rock(side, k), MossTop, solid: false));
                if (Hash(side, k, 335) < 0.35f)
                    Chunk(wall, new(x0 + W / 2f, Top + 0.15f + rise + 0.12f, Up + 0.35f), new(0.22f, 0.13f, 0.18f), Hash(side, k, 336) * 3f, 0.25f * (Hash(side, k, 337) - 0.5f), Rock(side, k + 50));
            }
            into.AddRange(wall.Select(p => Face(p, side)));
        }
        // Split timbers out of the top: an upright by the pillar, one leaning at the back.
        into.Add(Box(new(-0.95f, Top + 0.15f, -0.05f), new(-0.72f, Top + 4.9f, 0.16f), Grain, solid: false));
        into.Add(Box(new(-0.7f, Top + 0.15f, 0.0f), new(-0.55f, Top + 3.6f, 0.14f), Grain with { Tint = 0.85f }, solid: false));
        into.Add(Tilt(new(2.4f, Top + 2.0f, D - 0.9f), new(0.09f, 1.6f, 0.09f), 0.4f, 0.35f, Grain));
        into.Add(Tilt(new(H - 0.4f, Top + 1.6f, 1.6f), new(0.08f, 1.3f, 0.08f), 0.9f, -0.3f, Grain));

        // The balcony out to the right, at the hoarding's floor.
        const float Bx = H + 2.4f;
        into.Add(Box(new(H + 0.1f, Top - 0.12f, 1.2f), new(Bx, Top + 0.1f, 5.0f), Timber, Planks));
        foreach (float z in (ReadOnlySpan<float>)[1.3f, 3.1f, 4.9f])
            into.Add(Box(new(Bx - 0.2f, Top + 0.1f, z - 0.1f), new(Bx, Top + 1.4f, z + 0.1f), Grain, solid: false));
        into.Add(Box(new(H + 0.6f, Top + 0.1f, 1.2f), new(H + 0.8f, Top + 1.4f, 1.4f), Grain, solid: false));
        into.Add(Box(new(Bx - 0.22f, Top + 1.22f, 1.2f), new(Bx + 0.02f, Top + 1.38f, 5.0f), Timber, solid: false));
        into.Add(Box(new(Bx - 0.2f, Top + 0.42f, 1.2f), new(Bx, Top + 0.52f, 5.0f), Timber, solid: false));
        into.Add(Box(new(H + 0.6f, Top + 1.22f, 1.18f), new(Bx, Top + 1.38f, 1.4f), Timber, solid: false));
        foreach (var (z0, z1) in (ReadOnlySpan<(float, float)>)[(1.3f, 3.1f), (3.1f, 4.9f)])
        {
            float dz = z1 - z0, dy = 1.1f, len = MathF.Sqrt(dz * dz + dy * dy), a = MathF.Atan2(dz, dy);
            foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
                into.Add(Tilt(new(Bx - 0.1f + s * 0.01f, Top + 0.7f, (z0 + z1) / 2f), new(0.04f, len / 2f, 0.05f), 0f, s * a, Grain));
        }
        foreach (float z in (ReadOnlySpan<float>)[1.5f, 4.7f])
        {
            float dx = 1.9f, dy = 1.7f, len = MathF.Sqrt(dx * dx + dy * dy);
            into.Add(Lean(new(H + dx / 2f + 0.05f, Top - 0.12f - dy / 2f, z), new(0.07f, len / 2f, 0.07f), -MathF.Atan2(dx, dy), Grain));
        }

        // A ruined wall to the right, falling away, fallen stones at its foot. (Its top in narrow
        // stretches that rise and fall a little at a time, never in steps: "nessuno scalino".)
        static float Ragged(float x, float seed) => 0.22f * MathF.Sin(x * 2.1f + seed) + 0.1f * MathF.Sin(x * 5.3f + 2f * seed);
        for (int k = 0; k < 16; k++)
        {
            float x0 = H + k * 0.3f, rise = 4.2f - (k + 0.5f) * 0.19f + Ragged(k * 0.3f, 1f);
            into.Add(Box(new(x0, Low, 0.3f), new(x0 + 0.3f, rise, 1.3f), rubble, MossTop));
            if (k % 2 == 0 && Hash(k, 2, 342) < 0.5f)
                Chunk(into, new(x0 + 0.3f, 0.15f, -0.2f - 0.4f * Hash(k, 3, 343)), new(0.25f, 0.15f, 0.2f), Hash(k, 4, 344) * 3f, 0.3f, Rock(k, 60));
        }
        // And a low one going off to the left behind.
        for (int k = 0; k < 12; k++)
        {
            float x1 = -H - k * 0.3f, rise = 2.4f - (k + 0.5f) * 0.125f + Ragged(k * 0.3f, 4f);
            into.Add(Box(new(x1 - 0.3f, Low, D - 1.0f), new(x1, rise, D), rubble, MossTop));
        }

        // The lean-to on the left: a cobbled floor, two posts, rails and slats, a sloping roof of boards.
        const float Lx = -H - 2.6f;
        into.Add(Box(new(-H - 2.8f, -0.3f, 0.5f), new(-H, 0.06f, 4.5f), rubble, Cobbles));
        foreach (float z in (ReadOnlySpan<float>)[0.75f, 4.25f])
            into.Add(Box(new(Lx - 0.1f, 0f, z - 0.1f), new(Lx + 0.1f, 2.3f, z + 0.1f), Grain));
        foreach (float y in (ReadOnlySpan<float>)[0.85f, 1.6f])
            into.Add(Box(new(Lx - 0.06f, y, 0.85f), new(Lx + 0.06f, y + 0.12f, 4.15f), Timber));
        for (int k = 0; k < 5; k++)
        {
            // (Slats of their own widths and heights, one broken short.)
            float z = 1.2f + k * 0.65f + 0.1f * (Hash(k, 1, 461) - 0.5f), w = 0.04f + 0.04f * Hash(k, 2, 462), top = k == 3 ? 1.05f : 1.6f + 0.2f * Hash(k, 3, 463);
            into.Add(Box(new(Lx - 0.04f, 0.06f, z - w), new(Lx + 0.04f, top, z + w), Grain with { Tint = 0.75f + 0.25f * Hash(k, 4, 464) }, solid: false));
        }
        // The roof: boards side by side, each its own width, thickness and length, not quite at one slope.
        // (Solid: the user walked through it.)
        float roofDx = 2.9f, roofDy = 1.45f, slope = MathF.Atan2(roofDy, roofDx), roofLength = MathF.Sqrt(roofDx * roofDx + roofDy * roofDy);
        for (float z = 0.3f; z < 4.7f - 0.05f;)
        {
            int k = (int)(z * 10f);
            float w = MathF.Min(0.2f + 0.16f * Hash(k, 1, 465), 4.7f - z), thick = 0.05f + 0.03f * Hash(k, 2, 466), longer = 0.2f * (Hash(k, 3, 467) - 0.5f);
            float tip = slope + 0.04f * (Hash(k, 4, 468) - 0.5f);
            into.Add(Lean(new(-H - roofDx / 2f - longer / 2f, 2.3f + roofDy / 2f + 0.03f * Hash(k, 5, 469), z + w / 2f), new(roofLength / 2f + MathF.Abs(longer) / 2f, thick, w / 2f - 0.01f),
                tip, Grain with { Tint = 0.55f + 0.3f * Hash(k, 6, 470) }, 0.02f * (Hash(k, 7, 471) - 0.5f), solid: true));
            z += w;
        }
    }

    // The room's wood and its walls' roughness (26 October 2026, the user inside: "gli angoli sono
    // troppo perfetti. Il legno è troppo perfettamente levigato, senza parti più grosse o più strette.
    // La simmetria degli angoli è totale e stona con... una rovina"): a ceiling of boards one by one,
    // of differing widths, a little out of line; beams of differing sections, sagging and askew;
    // stones standing out of the corners and here and there out of the walls, a course of rough
    // stones along the foot of the walls, patches of walling out of them.
    private static void Inside(List<Piece> into)
    {
        const float H = Half, D = Depth, T = Wall;
        float inX = H - T, near = T, far = D - T; // the inner faces: x = ±inX, z = near and far

        // The ceiling: boards running front to back, on beams running across.
        for (float x = -inX; x < inX - 0.05f;)
        {
            int k = (int)((x + inX) * 10f);
            float w = MathF.Min(0.18f + 0.16f * Hash(k, 1, 401), inX - x), drop = 0.03f * Hash(k, 2, 402);
            float thick = 0.18f + 0.07f * Hash(k, 3, 403);
            into.Add(Box(new(x + 0.008f, FloorTop - thick - drop, near), new(x + w - 0.008f, FloorTop - drop, far), Grain with { Tint = 0.7f + 0.3f * Hash(k, 4, 404) }));
            x += w;
        }
        foreach (var (z, i) in (ReadOnlySpan<(float, int)>)[(2.0f, 0), (3.45f, 1), (4.75f, 2)])
        {
            float w = 0.22f + 0.12f * Hash(i, 5, 405), h = 0.26f + 0.12f * Hash(i, 6, 406);
            float sag = 0.025f * (Hash(i, 7, 407) - 0.5f), turn = 0.05f * (Hash(i, 8, 408) - 0.5f);
            into.Add(Lean(new(0f, FloorTop - 0.2f - h / 2f - 0.03f * Hash(i, 9, 409), z), new(inX + 0.3f, h / 2f, w / 2f), sag, Timber with { Tint = 0.65f + 0.25f * Hash(i, 10, 410) }, turn));
        }

        // Stones out of the four inner corners, from the floor to the ceiling, each its own size
        // and standing out its own amount along either wall.
        int seed = 0;
        foreach (float sx in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (float sz in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float cx = sx * inX, cz = sz < 0 ? near : far;
            seed++;
            for (float y = 0.1f; y < FloorTop - 0.4f; seed++)
            {
                float h = 0.22f + 0.3f * Hash(seed, 1, 411);
                if (Hash(seed, 2, 412) < 0.75f)
                {
                    // Two stones meeting in the corner, one along each wall, each standing out of its
                    // wall its own amount (the one on the side a little lower: their tops never meet).
                    float dz = sz < 0 ? 1f : -1f; // (into the room along z; along x it is −sx)
                    float alongX = 0.2f + 0.4f * Hash(seed, 3, 413), alongZ = 0.2f + 0.4f * Hash(seed, 4, 414);
                    float outX = 0.03f + 0.1f * Hash(seed, 5, 415), outZ = 0.03f + 0.1f * Hash(seed, 6, 416);
                    float lean = 0.08f * (Hash(seed, 7, 417) - 0.5f), turn = 0.08f * (Hash(seed, 8, 419) - 0.5f);
                    Vector3 Block(float xa, float xb, float za, float zb, float y0, float y1) =>
                        new((xa + xb) / 2f, (y0 + y1) / 2f, (za + zb) / 2f);
                    Vector3 Half(float xa, float xb, float za, float zb, float y0, float y1) =>
                        new(MathF.Abs(xb - xa) / 2f, (y1 - y0) / 2f, MathF.Abs(zb - za) / 2f);
                    float xa = cx - sx * alongX, xb = cx + sx * 0.05f, za = cz - dz * 0.05f, zb = cz + dz * outZ;
                    into.Add(Lean(Block(xa, xb, za, zb, y, y + h - 0.02f), Half(xa, xb, za, zb, y, y + h - 0.02f), lean, Rock(seed, 418, 0.8f), turn));
                    xa = cx - sx * outX; za = cz; zb = cz + dz * alongZ;
                    into.Add(Lean(Block(xa, xb, za, zb, y, y + h - 0.05f), Half(xa, xb, za, zb, y, y + h - 0.05f), -lean, Rock(seed, 438, 0.8f), -turn));
                }
                y += h;
            }
        }

        // A course of rough stones along the foot of the walls, and patches of walling out of them.
        void Course(Func<float, float, Vector3> at, Vector3 inward, Vector3 along, float from, float to, int wall, Func<float, float, bool> open)
        {
            for (float a = from; a < to - 0.1f; seed++)
            {
                float w = MathF.Min(0.3f + 0.4f * Hash(seed, 1, 421), to - a), h = 0.12f + 0.22f * Hash(seed, 2, 422), outward = 0.06f + 0.12f * Hash(seed, 3, 423);
                if (!open(a + w / 2f, 0.2f))
                {
                    var middle = at(a + w / 2f, 0.1f + h / 2f - 0.04f) + inward * (outward / 2f - 0.04f);
                    var half = Abs(along * (w / 2f - 0.02f)) + new Vector3(0f, h / 2f, 0f) + Abs(inward * (outward / 2f + 0.04f));
                    into.Add(Lean(middle, half, 0.1f * (Hash(seed, 4, 424) - 0.5f), Rock(seed, 425 + wall, 0.75f), 0.06f * (Hash(seed, 5, 426) - 0.5f)));
                }
                a += w + 0.02f;
            }
            // Patches of walling out of the face: a row or two of blocks side by side, each block its
            // own size and standing out its own amount (the user's word: "pezzi di muretto a blocchi
            // che danno texture al muro").
            for (int k = 0; k < 4; k++, seed++)
            {
                float a0 = from + 0.3f + (to - from - 1.6f) * Hash(seed, 6, 427), y0 = 0.5f + 3.8f * Hash(seed, 7, 428);
                int rows = Hash(seed, 8, 429) < 0.5f ? 1 : 2;
                for (int r = 0; r < rows; r++, seed++)
                {
                    float y = y0 + r * 0.24f, h = 0.16f + 0.08f * Hash(seed, 9, 430);
                    float a = a0 + 0.15f * Hash(seed, 10, 431);
                    int blocks = 2 + (int)(3f * Hash(seed, 11, 432));
                    for (int b = 0; b < blocks; b++, seed++)
                    {
                        float w = 0.22f + 0.2f * Hash(seed, 12, 433), outward = 0.04f + 0.07f * Hash(seed, 13, 434);
                        if (a + w > to - 0.1f) break;
                        if (!open(a + w / 2f, y + h / 2f))
                        {
                            var middle = at(a + w / 2f, y + h / 2f) + inward * (outward / 2f - 0.03f);
                            var half = Abs(along * (w / 2f - 0.015f)) + new Vector3(0f, h / 2f - 0.015f, 0f) + Abs(inward * (outward / 2f + 0.03f));
                            into.Add(Lean(middle, half, 0.06f * (Hash(seed, 14, 435) - 0.5f), Rock(seed, 436 + wall, 0.8f), 0.05f * (Hash(seed, 15, 437) - 0.5f)));
                        }
                        a += w;
                    }
                }
            }
        }
        static Vector3 Abs(Vector3 v) => Vector3.Abs(v);
        static bool Slit(float a, float y) => a > 2.75f && a < 4.05f && y > 1.8f;
        Course((a, y) => new(a, y, near), Vector3.UnitZ, Vector3.UnitX, -inX, inX, 0, (a, y) => MathF.Abs(a) < DoorHalf + 0.15f && y < DoorSpring + DoorBow + 0.2f);
        Course((a, y) => new(a, y, far), -Vector3.UnitZ, Vector3.UnitX, -inX, inX, 1, (_, _) => false);
        Course((a, y) => new(-inX, y, a), Vector3.UnitX, Vector3.UnitZ, near, far, 2, Slit);
        Course((a, y) => new(inX, y, a), -Vector3.UnitX, Vector3.UnitZ, near, far, 3, Slit);
        // (Fallen stones and a board on the floor were tried the same day: "elimina i detriti di legno
        // all'interno, le uniche irregolarità devono essere pezzi di muretto a blocchi".)
    }

    // Voussoirs round an arch in the plane of a front at z = `front`: `count` stones `depth` deep, standing out a little.
    private static void Voussoirs(List<Piece> into, Piece arch, float front, float depth, int count, int seed)
    {
        float shift = MathF.Max(arch.R1, arch.R0) - arch.R0;
        for (int i = 0; i < count; i++)
        {
            float a = (i + 0.5f) * MathF.PI / count, a0 = i * MathF.PI / count, a1 = (i + 1) * MathF.PI / count;
            Vector2 P(float t) => new Vector2(MathF.Cos(t), MathF.Sin(t)) * arch.ArchReach(t);
            var p = P(a);
            var outward = Vector2.Normalize(p - new Vector2(p.X >= 0f ? -shift : shift, 0f));
            float length = Vector2.Distance(P(a0), P(a1)), deep = depth * (0.85f + 0.3f * Hash(i, seed, 351)) * (i == count / 2 ? 1.2f : 1f);
            var middle = p + outward * (deep / 2f + 0.02f);
            float lean = MathF.Atan2(outward.Y, outward.X) - MathF.PI / 2f;
            into.Add(Lean(new(middle.X, arch.A.Y + middle.Y, front - 0.05f), new(length / 2f - 0.02f, deep / 2f, 0.07f), lean, Rock(i, seed, 1.05f)));
            into.Add(Lean(new(middle.X, arch.A.Y + middle.Y, front - 0.03f), new(length / 2f + 0.02f, deep / 2f + 0.035f, 0.05f), lean, Mortar));
        }
    }

    // Big stones up both sides of an opening, alternately long and short, from `from` to `to`.
    private static void Jambs(List<Piece> into, float half, float from, float to, float front, float course, int seed)
    {
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float y = from;
            for (int k = 0; y < to - 0.05f; k++)
            {
                float h = MathF.Min(course * (0.85f + 0.3f * Hash(k, seed + (s < 0 ? 0 : 1), 361)), to - y), w = k % 2 == 0 ? 0.5f : 0.32f;
                float inner = s * (half + 0.02f), outer = s * (half + 0.02f + w);
                into.Add(Box(new(MathF.Min(inner, outer), y, front - 0.07f), new(MathF.Max(inner, outer), y + h - 0.03f, front + 0.12f), Rock(k, seed * 3 + (s < 0 ? 0 : 1), 1.04f), solid: false));
                float joint = outer + s * 0.035f, edge = s * half;
                into.Add(Box(new(MathF.Min(edge, joint), y - 0.005f, front - 0.045f), new(MathF.Max(edge, joint), y + h, front + 0.1f), Mortar, solid: false));
                y += h;
            }
        }
    }

    // The corner stones of one corner of the front (x = half, z = front), long on the front and
    // short on the side by turns, from `from` to `to`: each stone wraps the corner, so the four faces
    // turned give each corner once. (Both corners of every face put two sets of stones of differing
    // heights in each corner, through each other: the user saw the glitch, 26 October 2026.)
    // (Later the same day, "la simmetria degli angoli è totale e stona con... una rovina": each stone
    // its own length, standing out its own amount, a little askew; some gone, more of them higher up.)
    private static void Quoins(List<Piece> into, float half, float front, float from, float to, int seed)
    {
        float y = from;
        for (int k = 0; y < to - 0.1f; k++)
        {
            float Rand(int salt) => Hash(k, seed + 1, 371 + salt);
            float h = MathF.Min(0.4f + 0.22f * Rand(0), to - y);
            bool longFront = k % 2 == 0;
            float longer = 0.7f + 0.3f * Rand(1), shorter = 0.36f + 0.2f * Rand(2);
            float along = longFront ? longer : shorter, deep = longFront ? shorter : longer;
            float outFront = 0.04f + 0.09f * Rand(3), outSide = 0.04f + 0.09f * Rand(4);
            // (Fallen: the rubble of the corner shows.)
            if (Rand(5) < 0.06f + 0.18f * (y - from) / MathF.Max(1f, to - from)) { y += h; continue; }
            float x0 = half + outSide, x1 = half - along, z0 = front - outFront, z1 = front + deep;
            var middle = new Vector3((x0 + x1) / 2f, y + (h - 0.035f) / 2f, (z0 + z1) / 2f);
            var size = new Vector3((x0 - x1) / 2f, (h - 0.035f) / 2f, (z1 - z0) / 2f);
            into.Add(Lean(middle, size, 0.07f * (Rand(6) - 0.5f), Rock(k, seed * 7 + 1), 0.07f * (Rand(7) - 0.5f)));
            float back = x0 - 0.035f, end = x1 - 0.035f;
            into.Add(Box(new(end, y - 0.005f, z0 + 0.035f), new(back, y + h, z1 + 0.035f), Mortar, solid: false));
            y += h;
        }
    }

    // The door shut, in the tower's frame: boards up to the arch, iron straps and studs in front,
    // battens behind. What stops one in the doorway.
    private static Piece Door(List<Piece> into)
    {
        var arch = new Piece(PieceKind.ArchWall, new(0f, DoorSpring, 0f), default, DoorHalf, DoorBow, 2, RubbleFace, RubbleFace);
        const int Boards = 7;
        const float Front = 0.72f, Back = 0.86f;
        // (Boards of differing widths and thicknesses, as cut.)
        float share = 0f;
        for (int i = 0; i < Boards; i++) share += 0.7f + 0.6f * Hash(i, 1, 382);
        float x0 = -DoorHalf;
        for (int i = 0; i < Boards; i++)
        {
            float x1 = i == Boards - 1 ? DoorHalf : x0 + 2f * DoorHalf * (0.7f + 0.6f * Hash(i, 1, 382)) / share;
            float top = DoorSpring + MathF.Min(arch.ArchTop(x0), arch.ArchTop(x1)) - 0.01f;
            into.Add(Box(new(x0 + 0.004f, 0.1f, Front + 0.02f * Hash(i, 2, 383)), new(x1 - 0.004f, top, Back), Grain with { Tint = 0.85f + 0.25f * Hash(i, 0, 381) }, solid: false));
            x0 = x1;
        }
        foreach (float y in (ReadOnlySpan<float>)[0.5f, 1.75f])
        {
            into.Add(Box(new(-DoorHalf + 0.02f, y, Front - 0.025f), new(DoorHalf - 0.25f, y + 0.09f, Front), Iron, solid: false));
            into.Add(Box(new(DoorHalf - 0.27f, y - 0.03f, Front - 0.025f), new(DoorHalf - 0.2f, y + 0.12f, Front), Iron, solid: false));
            into.Add(Box(new(-DoorHalf + 0.05f, y - 0.06f, Back), new(DoorHalf - 0.05f, y + 0.16f, Back + 0.04f), Timber, solid: false));
            for (int k = 0; k < 6; k++)
            {
                float x = -DoorHalf + 0.12f + k * 0.2f;
                into.Add(Box(new(x - 0.02f, y + 0.025f, Front - 0.04f), new(x + 0.02f, y + 0.065f, Front - 0.025f), Iron with { Tint = 1.3f }, solid: false));
            }
        }
        into.Add(Box(new(DoorHalf - 0.24f, 1.05f, Front - 0.05f), new(DoorHalf - 0.16f, 1.2f, Front), Iron, solid: false)); // (the ring)
        return Box(new(-DoorHalf, 0f, Front - 0.03f), new(DoorHalf, DoorSpring + DoorBow, Back + 0.04f), Iron);
    }
}
