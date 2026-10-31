using System.Numerics;

namespace Alone.World;

/// <summary>The pictures the architecture of the world is covered with (the layers of the renderer's stone atlas).</summary>
public enum Stone { Ashlar, Mossy, Carved, Bronze, Paving, Glow, Fluted, Rubble, Boulder, BoulderWarm, Planks, Grain, Timber, Iron, Pewter, Cobbles, Moss, Squared, Slate, Wool, Linen, Canvas, Hay }

/// <summary>What a face is covered with: its picture, a tint over it, and how many metres one tile of the picture spans.</summary>
public readonly record struct Surface(Stone Stone, float Tint = 1f, float Scale = 2f);

/// <summary>The kinds of pieces architecture is put together from (see <see cref="Piece"/>).</summary>
public enum PieceKind { Box, Drum, ArchWall, RoundWall, Ring, HalfRing, Tilted, Leaning, Ridge }

/// <summary>
/// One piece of a building, in the world's coordinates. What the fields mean goes by the kind:
/// <list type="bullet">
/// <item><b>Box</b>: from <see cref="A"/> to <see cref="B"/>.</item>
/// <item><b>Drum</b>: a round shaft from the middle of its base <see cref="A"/>, <c>B.X</c> long along
/// <see cref="Axis"/> (1 upright, 0 or 2 lying along x or z), <see cref="R0"/> thick at its base and <see cref="R1"/> at its end.</item>
/// <item><b>ArchWall</b>: a stretch of wall over a round-headed opening: <see cref="A"/> is the middle
/// of the opening at the springing of the arch (and of the wall's thickness), <c>B</c> the wall's
/// width, its height above the springing and its thickness, <see cref="R0"/> the opening's radius;
/// one passes through it along <see cref="Axis"/> (0 or 2). With <see cref="R1"/> above <see cref="R0"/> the arch is pointed:
/// two arcs of radius <see cref="R1"/> meeting over the middle (<see cref="ArchTop"/>).</item>
/// <item><b>RoundWall</b>: a stretch of wall round a circular opening of radius <see cref="R0"/>
/// centred at <see cref="A"/>: <c>B</c> is its width, height and thickness.</item>
/// <item><b>Ring</b>, <b>HalfRing</b>: a flat ring (its upper half) standing upright, centred at
/// <see cref="A"/>, from radius <see cref="R0"/> (0: a disc) to <see cref="R1"/>, <c>B.X</c> thick, facing along <see cref="Axis"/>.</item>
/// <item><b>Tilted</b>: a fallen block: its middle <see cref="A"/>, half sizes <c>B</c>, turned <see cref="R0"/> about the upright and tipped <see cref="R1"/>.</item>
/// <item><b>Leaning</b>: a block leaning in its own upright plane (a voussoir of an arch, a strut): its middle <see cref="A"/>,
/// half sizes <c>B</c>, turned <see cref="R1"/> about z, then <see cref="R0"/> about the upright.</item>
/// <item><b>Ridge</b>: a stretch of ruined wall whose top rises and falls, never in steps: from the middle of its foot
/// <see cref="A"/> it runs <c>B.X</c> along <see cref="Axis"/> (0 +x, 1 +z, 2 −x, 3 −z), <c>B.Z</c> thick, its top <c>B.Y</c>
/// over its foot where it starts, falling <see cref="R0"/> by its end and wandering about that (<see cref="RidgeTop"/>,
/// the wander's phase <see cref="R1"/>, its size <see cref="Wander"/>: 0 for a straight top, a gable). (27 October 2026: built
/// of blocks side by side, the joints between them opened.)</item>
/// </list>
/// <see cref="Side"/> covers its upright and curved faces, <see cref="Top"/> its level ones. A piece
/// that is not <see cref="Solid"/> is only seen (ornament a hand's breadth deep). A <see cref="Prop"/> is a thing in a room
/// (furniture, a shelf, a handrail), not the building: the camera passes it (WorldScene.CameraWalls).
/// </summary>
public readonly record struct Piece(PieceKind Kind, Vector3 A, Vector3 B, float R0, float R1, int Axis, Surface Side, Surface Top, bool Solid = true, float Wander = 1f, bool Prop = false)
{
    /// <summary>How high over the springing an arch's opening is <paramref name="x"/> from its middle (round, or pointed: <see cref="R1"/> &gt; <see cref="R0"/>).</summary>
    public float ArchTop(float x)
    {
        float bow = MathF.Max(R1, R0), across = MathF.Abs(x) + bow - R0;
        return MathF.Sqrt(MathF.Max(0f, bow * bow - across * across));
    }

    /// <summary>How far from the middle of an arch's springing its opening's edge is at the angle <paramref name="a"/> (0 to π, from the right).</summary>
    public float ArchReach(float a)
    {
        float bow = MathF.Max(R1, R0), shift = bow - R0, c = MathF.Abs(MathF.Cos(a));
        return -c * shift + MathF.Sqrt(MathF.Max(0f, c * c * shift * shift - shift * shift + bow * bow));
    }

    /// <summary>How high a <see cref="PieceKind.Ridge"/>'s top stands over its foot <paramref name="along"/> it.</summary>
    public float RidgeTop(float along) => B.Y - R0 * along / MathF.Max(B.X, 1e-3f)
        + Wander * (0.22f * MathF.Sin(along * 2.1f + R1) + 0.1f * MathF.Sin(along * 5.3f + 2f * R1) + 0.05f * MathF.Sin(along * 11.3f + 3f * R1));

    /// <summary>The way a <see cref="PieceKind.Ridge"/> runs (its <see cref="Axis"/>), and the code of a way.</summary>
    public static Vector3 Way(int axis) => (axis % 4) switch { 0 => Vector3.UnitX, 1 => Vector3.UnitZ, 2 => -Vector3.UnitX, _ => -Vector3.UnitZ };
    public static int WayOf(Vector3 way) => MathF.Abs(way.X) >= MathF.Abs(way.Z) ? (way.X >= 0f ? 0 : 2) : (way.Z >= 0f ? 1 : 3);

    /// <summary>The turn of a <see cref="PieceKind.Tilted"/> or <see cref="PieceKind.Leaning"/> block.</summary>
    public Matrix4x4 Turn => Kind == PieceKind.Leaning ? Matrix4x4.CreateRotationZ(R1) * Matrix4x4.CreateRotationY(R0)
        : Matrix4x4.CreateRotationX(R1) * Matrix4x4.CreateRotationY(R0);

    /// <summary>The boxes that stand for the piece when something walks into it or stands on it (curves in slices).</summary>
    public void Colliders(List<Box> into)
    {
        if (!Solid) return;
        switch (Kind)
        {
            case PieceKind.Box:
                into.Add(new Box(A, B));
                break;
            case PieceKind.Drum:
            {
                float r = MathF.Max(R0, R1) * 0.8f;
                var along = Axis == 0 ? Vector3.UnitX : Axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
                var across = (Vector3.One - along) * r;
                // (A lying drum rests on its side: its base is the middle of its end.)
                var from = Axis == 1 ? A : A + new Vector3(0, r, 0);
                into.Add(new Box(from - across, from + along * B.X + across));
                break;
            }
            case PieceKind.ArchWall:
            case PieceKind.RoundWall:
            {
                // The wall's width runs along x when one passes through along z, and the other way round.
                Vector3 right = Axis == 2 ? Vector3.UnitX : Vector3.UnitZ, depth = Axis == 2 ? Vector3.UnitZ : Vector3.UnitX;
                float half = B.X / 2, thick = B.Z / 2;
                var middle = A;
                bool round = Kind == PieceKind.RoundWall;
                float low = round ? -B.Y / 2 : 0f, high = round ? B.Y / 2 : B.Y;
                void Slab(float x0, float x1, float y0, float y1)
                {
                    if (x1 - x0 < 0.01f || y1 - y0 < 0.01f) return;
                    Vector3 a = middle + right * x0 + Vector3.UnitY * y0 - depth * thick, b = middle + right * x1 + Vector3.UnitY * y1 + depth * thick;
                    into.Add(new Box(Vector3.Min(a, b), Vector3.Max(a, b)));
                }
                Slab(-half, -R0, low, high);
                Slab(R0, half, low, high);
                const int slices = 8;
                for (int i = 0; i < slices; i++)
                {
                    float x0 = -R0 + 2 * R0 * i / slices, x1 = -R0 + 2 * R0 * (i + 1) / slices;
                    // (The opening's edge over the slice, taken at its lower end: nothing sticks into the opening.)
                    float edge = round ? MathF.Sqrt(MathF.Max(0f, R0 * R0 - MathF.Max(x0 * x0, x1 * x1))) : MathF.Min(ArchTop(x0), ArchTop(x1));
                    Slab(x0, x1, edge, high);
                    if (round) Slab(x0, x1, low, -edge);
                }
                break;
            }
            case PieceKind.Tilted:
            {
                float r = MathF.Max(B.X, B.Z);
                into.Add(new Box(A - new Vector3(r, B.Y, r), A + new Vector3(r, B.Y, r)));
                break;
            }
            case PieceKind.Ridge:
            {
                // In slices along it, each as high as the lower end of its top.
                Vector3 way = Way(Axis), across = new(-way.Z, 0f, way.X);
                int slices = Math.Max(1, (int)MathF.Ceiling(B.X / 0.3f));
                for (int i = 0; i < slices; i++)
                {
                    float a0 = B.X * i / slices, a1 = B.X * (i + 1) / slices, top = MathF.Min(RidgeTop(a0), RidgeTop(a1));
                    Vector3 p0 = A + way * a0 - across * (B.Z / 2f), p1 = A + way * a1 + across * (B.Z / 2f) + Vector3.UnitY * top;
                    into.Add(new Box(Vector3.Min(p0, p1), Vector3.Max(p0, p1)));
                }
                break;
            }
            case PieceKind.Leaning:
            {
                // In slices along its length, each boxed: a sloping roof is a stair of thin boxes,
                // not one box filling the room under it.
                var turn = Turn;
                Vector3 along = Vector3.TransformNormal(Vector3.UnitX, turn);
                int slices = Math.Clamp((int)MathF.Ceiling(2f * B.X / 0.4f), 1, 16);
                float part = B.X / slices;
                var reach = Vector3.Abs(along * part) + Vector3.Abs(Vector3.TransformNormal(Vector3.UnitY, turn) * B.Y)
                    + Vector3.Abs(Vector3.TransformNormal(Vector3.UnitZ, turn) * B.Z);
                for (int i = 0; i < slices; i++)
                {
                    var middle = A + along * (-B.X + (2 * i + 1) * part);
                    into.Add(new Box(middle - reach, middle + reach));
                }
                break;
            }
        }
    }
}

/// <summary>
/// The architecture found in the world (ruins, one day castles and villages) as far as moving
/// through it goes: it is not made of blocks and is neither broken nor built, only walked on,
/// under and round. Solid boxes of any size (<see cref="Piece.Colliders"/>), looked up by a grid
/// of <see cref="Cell"/> metres; the questions are the ones <see cref="Blocks"/> answers
/// (<see cref="GroundBelow"/>, <see cref="ResolveCollision"/>, <see cref="Inside"/>,
/// <see cref="Overlaps"/>). Pure rules: what is drawn is the renderer's business.
/// </summary>
public sealed class Structures
{
    private const float Cell = 4f;
    private readonly List<Box> _boxes = new();
    private readonly Dictionary<(int X, int Z), List<int>> _grid = new();
    private readonly List<Box> _scratch = new();

    public int Count => _boxes.Count;
    public void Clear() { _boxes.Clear(); _grid.Clear(); _scratch.Clear(); _unhit.Clear(); Loose.Clear(); }
    /// <summary>Boxes that move (the furniture that can be pushed, <see cref="Movables"/>): out of the grid, few, stopping bodies only.</summary>
    public List<Box> Loose { get; } = new();
    private readonly HashSet<int> _unhit = new(); // (guards: they stop bodies, not arrows: Hit passes through them)

    /// <summary>Adds what a building is made of.</summary>
    public void Add(IEnumerable<Piece> pieces) => Add(pieces, hit: true);

    /// <summary>Adds what stops bodies only (a stair's guards, Building.Guards): <see cref="Hit"/> passes through it.</summary>
    public void AddGuards(IEnumerable<Piece> pieces) => Add(pieces, hit: false);

    private void Add(IEnumerable<Piece> pieces, bool hit)
    {
        foreach (var piece in pieces)
        {
            _scratch.Clear();
            piece.Colliders(_scratch);
            foreach (var box in _scratch)
            {
                int index = _boxes.Count;
                if (!hit) _unhit.Add(index);
                _boxes.Add(box);
                for (int z = At(box.Min.Z); z <= At(box.Max.Z); z++)
                for (int x = At(box.Min.X); x <= At(box.Max.X); x++)
                {
                    if (!_grid.TryGetValue((x, z), out var list)) _grid[(x, z)] = list = new List<int>();
                    list.Add(index);
                }
            }
        }
    }

    private static int At(float v) => (int)MathF.Floor(v / Cell);

    /// <summary>
    /// The highest top under a disc of <paramref name="radius"/> around (x, z) among the boxes whose
    /// bottom is at height <paramref name="y"/> or below (what is overhead does not count).
    /// </summary>
    public bool GroundBelow(float x, float z, float y, out float top, float radius = 0.2f)
    {
        top = float.MinValue;
        foreach (var box in Loose)
            if (box.Min.Y <= y && box.Min.X <= x + radius && box.Max.X > x - radius && box.Min.Z <= z + radius && box.Max.Z > z - radius)
                top = MathF.Max(top, box.Max.Y);
        if (_boxes.Count == 0) return top > float.MinValue;
        for (int cz = At(z - radius); cz <= At(z + radius); cz++)
        for (int cx = At(x - radius); cx <= At(x + radius); cx++)
        {
            if (!_grid.TryGetValue((cx, cz), out var list)) continue;
            foreach (int i in list)
            {
                var box = _boxes[i];
                if (box.Min.Y <= y && box.Min.X <= x + radius && box.Max.X > x - radius && box.Min.Z <= z + radius && box.Max.Z > z - radius)
                    top = MathF.Max(top, box.Max.Y);
            }
        }
        return top > float.MinValue;
    }

    /// <summary>Whether a point is inside the architecture.</summary>
    public bool Inside(Vector3 p)
    {
        foreach (var box in Loose)
            if (p.X >= box.Min.X && p.X < box.Max.X && p.Y >= box.Min.Y && p.Y < box.Max.Y && p.Z >= box.Min.Z && p.Z < box.Max.Z) return true;
        if (!_grid.TryGetValue((At(p.X), At(p.Z)), out var list)) return false;
        foreach (int i in list)
        {
            var box = _boxes[i];
            if (p.X >= box.Min.X && p.X < box.Max.X && p.Y >= box.Min.Y && p.Y < box.Max.Y && p.Z >= box.Min.Z && p.Z < box.Max.Z) return true;
        }
        return false;
    }

    /// <summary>Where the segment from <paramref name="from"/> to <paramref name="to"/> first enters the architecture (an arrow sticking in a wall); null if it does not.</summary>
    public Vector3? Hit(Vector3 from, Vector3 to)
    {
        if (_boxes.Count == 0) return null;
        var d = to - from;
        float best = float.MaxValue;
        for (int cz = At(MathF.Min(from.Z, to.Z)); cz <= At(MathF.Max(from.Z, to.Z)); cz++)
        for (int cx = At(MathF.Min(from.X, to.X)); cx <= At(MathF.Max(from.X, to.X)); cx++)
        {
            if (!_grid.TryGetValue((cx, cz), out var list)) continue;
            foreach (int i in list)
            {
                if (_unhit.Contains(i)) continue;
                // (Slabs: the part of the segment between each pair of faces; it enters where all three overlap.)
                var box = _boxes[i];
                float enter = 0f, leave = 1f;
                for (int axis = 0; axis < 3 && enter <= leave; axis++)
                {
                    float o = Axis(from, axis), v = Axis(d, axis), lo = Axis(box.Min, axis), hi = Axis(box.Max, axis);
                    if (MathF.Abs(v) < 1e-9f) { if (o < lo || o > hi) leave = -1f; continue; }
                    float t0 = (lo - o) / v, t1 = (hi - o) / v;
                    if (t0 > t1) (t0, t1) = (t1, t0);
                    enter = MathF.Max(enter, t0);
                    leave = MathF.Min(leave, t1);
                }
                if (enter <= leave && enter < best) best = enter;
            }
        }
        return best <= 1f ? from + d * best : null;
    }

    private static float Axis(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

    /// <summary>Whether an axis-aligned body overlaps the architecture; touching faces are allowed. (<paramref name="skipLoose"/>: one of the <see cref="Loose"/> not counted, the piece asking.)</summary>
    public bool Overlaps(Vector3 min, Vector3 max, int skipLoose = -1)
    {
        for (int k = 0; k < Loose.Count; k++)
        {
            var box = Loose[k];
            if (k != skipLoose && max.X > box.Min.X && min.X < box.Max.X && max.Y > box.Min.Y && min.Y < box.Max.Y && max.Z > box.Min.Z && min.Z < box.Max.Z) return true;
        }
        if (_boxes.Count == 0) return false;
        for (int cz = At(min.Z); cz <= At(max.Z); cz++)
        for (int cx = At(min.X); cx <= At(max.X); cx++)
        {
            if (!_grid.TryGetValue((cx, cz), out var list)) continue;
            foreach (int i in list)
            {
                var box = _boxes[i];
                if (max.X > box.Min.X && min.X < box.Max.X && max.Y > box.Min.Y && min.Y < box.Max.Y && max.Z > box.Min.Z && min.Z < box.Max.Z) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Pushes a body (feet at <paramref name="feet"/>, a cylinder <paramref name="radius"/> wide and
    /// <paramref name="height"/> tall) out of what stands beside it, and stops it rising into what is
    /// overhead. What is at the feet, no higher than <paramref name="climb"/>, is the ground's business.
    /// </summary>
    public void ResolveCollision(ref Vector3 feet, ref Vector3 velocity, float radius, float height, float climb)
    {
        foreach (var box in Loose) Against(box, ref feet, ref velocity, radius, height, climb);
        if (_boxes.Count == 0) return;
        for (int cz = At(feet.Z - radius); cz <= At(feet.Z + radius); cz++)
        for (int cx = At(feet.X - radius); cx <= At(feet.X + radius); cx++)
        {
            if (!_grid.TryGetValue((cx, cz), out var list)) continue;
            foreach (int i in list) Against(_boxes[i], ref feet, ref velocity, radius, height, climb);
        }
    }

    private static void Against(in Box box, ref Vector3 feet, ref Vector3 velocity, float radius, float height, float climb)
    {
        float bottom = box.Min.Y, top = box.Max.Y;
        if (top <= feet.Y + climb || bottom >= feet.Y + height) return;
        float nx = Math.Clamp(feet.X, box.Min.X, box.Max.X), nz = Math.Clamp(feet.Z, box.Min.Z, box.Max.Z);
        float ox = feet.X - nx, oz = feet.Z - nz, d2 = ox * ox + oz * oz;
        if (d2 >= radius * radius) return;
        if (velocity.Y > 0 && bottom > feet.Y + height - 0.45f)
        {
            // Head against it while rising: stop under it.
            feet.Y = bottom - height;
            velocity.Y = 0;
            return;
        }
        if (d2 > 1e-8f)
        {
            float d = MathF.Sqrt(d2);
            feet.X = nx + ox / d * radius;
            feet.Z = nz + oz / d * radius;
        }
        else
        {
            // Inside the box: out the nearest side.
            float left = feet.X - box.Min.X, right = box.Max.X - feet.X, back = feet.Z - box.Min.Z, front = box.Max.Z - feet.Z;
            float least = MathF.Min(MathF.Min(left, right), MathF.Min(back, front));
            if (least == left) feet.X = box.Min.X - radius;
            else if (least == right) feet.X = box.Max.X + radius;
            else if (least == back) feet.Z = box.Min.Z - radius;
            else feet.Z = box.Max.Z + radius;
        }
    }
}
