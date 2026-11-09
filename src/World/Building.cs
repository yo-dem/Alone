using System.Numerics;

namespace Alone.World;

/// <summary>
/// What every building of the world has in common ("La Torre" first, then "La Casa": 27 October
/// 2026, toward a medieval village): its pieces built in its own frame (x across the front as the
/// builder sees it from in front, z inward from the front, y up from the levelled ground; the door
/// looks to −z) and turned by quarter turns into the world; the levelled <see cref="Site"/> it stands
/// on; one door that the right button opens or shuts from near it (<see cref="Toggle"/>), swinging in
/// on its hinges; one room, dim inside (<see cref="RoomBox"/>, <see cref="Indoors"/>). Pure rules:
/// nothing here is drawn or saved (doors are shut at every start). The pieces' makers and
/// surfaces shared by the buildings are here too.
/// </summary>
public abstract class Building
{
    public const float SwingSeconds = 0.4f, OpenAngle = 1.65f; // how long a door takes (0.8 s until 28 October 2026: "rendi più veloce"), how far it swings in (rad)
    public const float Reach = 2.6f, AimSlack = 1.1f; // the right button opens it from this near, aimed this close to its middle

    /// <summary>Its name, for the log.</summary>
    public abstract string Name { get; }
    /// <summary>What it is known by in the save (its stores): none for the buildings by the start (kept by their order).</summary>
    public virtual string? Key => null;
    /// <summary>The ground levelled under it.</summary>
    public TerrainField.FlatSite Site { get; }
    /// <summary>The middle of the body, on the ground.</summary>
    public Vector3 Middle { get; }
    /// <summary>The quarter turns from the building's frame to the world's.</summary>
    public int Quarter { get; }
    /// <summary>Whether the frame goes to the world unmirrored: the building drawn the other way round, left for right.</summary>
    public bool Flipped { get; }
    /// <summary>How far round its middle trees keep off.</summary>
    public float Room { get; }
    /// <summary>Everything but the doors, in the world.</summary>
    public IReadOnlyList<Piece> Pieces { get; private set; } = [];
    /// <summary>The doors (the first is the way in, <see cref="Assemble"/>; the tower's upper floor has its own since 28 October 2026).</summary>
    public IReadOnlyList<Doorway> Doors => _doors;
    private readonly List<Doorway> _doors = new();
    // (The first door, as it was when a building had one.)
    public IReadOnlyList<Piece> DoorPieces => _doors[0].Pieces;
    public Piece DoorBlock => _doors[0].Block;
    public Piece DoorOpenBlock => _doors[0].OpenBlock;
    public Piece DoorStop => _doors[0].Stop;
    public bool DoorWide => _doors[0].Wide;
    public Vector3 Hinge => _doors[0].Hinge;
    public Vector3 DoorMiddle => _doors[0].Middle;
    public bool Open => _doors[0].Open;
    public float Swing => _doors[0].Swing;
    public bool DoorShut => _doors[0].Shut;
    public Matrix4x4 DoorTurn => _doors[0].Turn;
    /// <summary>The room as a world box for the light (the shaders' shelter): its walls' inner faces inside it, the door's outer face just out of it.</summary>
    public (Vector3 Min, Vector3 Max) RoomBox { get; private set; }

    /// <summary>
    /// A door: its pieces shut (only seen: <see cref="Block"/> stands for it), the upright it turns on and its middle,
    /// in the world; it swings in on its hinges over <see cref="SwingSeconds"/>, by <see cref="OpenAngle"/>.
    /// </summary>
    public sealed class Doorway
    {
        public IReadOnlyList<Piece> Pieces { get; }
        /// <summary>What stops one in the doorway while the door is shut.</summary>
        public Piece Block { get; }
        /// <summary>What stands for the door swung wide open, in the room (28 October 2026: "quando una porta è aperta ci posso passare attraverso. non deve succedere").</summary>
        public Piece OpenBlock { get; }
        public Vector3 Hinge { get; }
        public Vector3 Middle { get; }
        /// <summary>Whether the door is wanted open, and how far it has swung (0 shut, 1 open).</summary>
        public bool Open { get; private set; }
        public float Swing { get; private set; }
        /// <summary>Whether it has swung all the way open; whether it is shut, standing in the doorway.</summary>
        public bool Wide => Open && Swing >= 1f;
        public bool Shut => !Open && Swing <= 0f;
        /// <summary>What the door is to one walking into it: wide open, the open leaf; else (shut, or on its way) the doorway stopped.</summary>
        public Piece Stop => Wide ? OpenBlock : Block;
        private bool _wasWide; // (as the last Update left it)

        /// <summary>A door that is part of a piece of furniture (a wardrobe's): the action key does not open it alone, nor does the camera stop at it.</summary>
        public bool Prop { get; }
        private readonly float _angle; // (how far, and which way, it swings open)

        /// <param name="toward">Which way it opens: toward this point (none: by a positive turn, in to the rooms of the doorways).</param>
        public Doorway(IReadOnlyList<Piece> pieces, Piece block, Vector3 hinge, Vector3 middle, Vector3? toward = null, bool prop = false)
        {
            (Pieces, Block, Hinge, Middle, Prop) = (pieces, block, hinge, middle, prop);
            _angle = OpenAngle;
            OpenBlock = Swung(_angle);
            if (toward is { } to && Vector3.DistanceSquared(Mid(Swung(-_angle)), to) < Vector3.DistanceSquared(Mid(OpenBlock), to))
                (_angle, OpenBlock) = (-OpenAngle, Swung(-OpenAngle));
        }

        private static Vector3 Mid(Piece box) => (box.A + box.B) / 2f;

        // The shut door's box turned open on its hinges by `angle`, as a box round it (at OpenAngle nearly square to the wall).
        private Piece Swung(float angle)
        {
            var openTurn = Matrix4x4.CreateTranslation(-Hinge) * Matrix4x4.CreateRotationY(angle) * Matrix4x4.CreateTranslation(Hinge);
            Vector3 low = new(float.MaxValue), high = new(float.MinValue);
            for (int c = 0; c < 8; c++)
            {
                var corner = Vector3.Transform(new Vector3((c & 1) == 0 ? Block.A.X : Block.B.X, (c & 2) == 0 ? Block.A.Y : Block.B.Y,
                    (c & 4) == 0 ? Block.A.Z : Block.B.Z), openTurn);
                (low, high) = (Vector3.Min(low, corner), Vector3.Max(high, corner));
            }
            return Block with { A = low, B = high };
        }

        /// <summary>Whether a point is on the door, as it now stands to what meets it (<see cref="Stop"/>).</summary>
        public bool Holds(Vector3 at, float slack = 0.05f) => Vector3.Clamp(at, Vector3.Min(Stop.A, Stop.B) - new Vector3(slack), Vector3.Max(Stop.A, Stop.B) + new Vector3(slack)) == at;

        /// <summary>The door set to open or to shut (a wardrobe's, with the store behind it).</summary>
        public void Set(bool open) => Open = open;

        /// <summary>The door turned on its hinges as far as it has swung (in to the room).</summary>
        public Matrix4x4 Turn
        {
            get
            {
                float t = Swing * Swing * (3f - 2f * Swing);
                // (Mirrored, the boards of the front's door lie toward −x of the hinge, those of a door in the back
                // wall toward +x: a turn this way takes either inward.)
                return Matrix4x4.CreateTranslation(-Hinge) * Matrix4x4.CreateRotationY(_angle * t) * Matrix4x4.CreateTranslation(Hinge);
            }
        }

        public void Reset() => (Open, Swing, _wasWide) = (false, 0f, false);
        public void OpenAtOnce() => (Open, Swing, _wasWide) = (true, 1f, true);
        public void Toggle() { if (!Locked) Open = !Open; }
        /// <summary>Whether the action key leaves it shut (La Torre's, kept by its skeletons until the password is said: <see cref="Gatekeepers"/>).</summary>
        public bool Locked { get; set; }

        /// <summary>How far along the view its middle is, if one stands within <see cref="Reach"/> of it and the view passes near its middle.</summary>
        public float? Aimed(Vector3 feet, Vector3 eye, Vector3 look)
        {
            if (Prop || new Vector2(feet.X - Middle.X, feet.Z - Middle.Z).Length() > Reach || MathF.Abs(Middle.Y - eye.Y) > LampRise) return null;
            float along = Vector3.Dot(Middle - eye, look);
            return along <= 0f || Vector3.Distance(eye + look * along, Middle) > AimSlack ? null : along;
        }

        /// <summary>The door swings toward where it is wanted. Whether it moved, and whether what stops one there (<see cref="Stop"/>) changed.</summary>
        public bool Update(float dt, out bool stopChanged)
        {
            float before = Swing;
            Swing = Math.Clamp(Swing + (Open ? dt : -dt) / SwingSeconds, 0f, 1f);
            stopChanged = _wasWide != Wide;
            _wasWide = Wide;
            return Swing != before || stopChanged;
        }
    }

    private readonly Vector3 _origin;
    private readonly Matrix4x4 _turn, _back;
    private (Vector3 Min, Vector3 Max) _room; // the room in the building's frame (Indoors)
    private Vector3 _doorLocal; // the door's middle in the building's frame

    /// <param name="origin">Where the frame's origin is in the world.</param>
    /// <param name="middle">The body's middle, where the site is levelled to <paramref name="level"/> within <paramref name="flat"/> metres, meeting the land by <paramref name="meet"/>.</param>
    /// <param name="flipped">Drawn the other way round (left for right: a variant of a tower, 29 October 2026).</param>
    protected Building(Vector3 origin, int quarter, float level, Vector2 middle, float flat, float meet, float room, bool flipped = false)
    {
        (_origin, Quarter, Room, Flipped) = (origin, quarter, room, flipped);
        _turn = Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f);
        _back = Matrix4x4.CreateRotationY(-quarter * MathF.PI / 2f);
        Middle = new Vector3(middle.X, level, middle.Y);
        Site = new TerrainField.FlatSite(middle.X, middle.Y, flat, meet, level);
    }

    /// <summary>
    /// The building's parts, in its frame, into the world: its pieces, the door's and what stands for
    /// it shut, the hinge's foot and the door's middle, and the room (as the light's box, in the frame).
    /// </summary>
    protected void Assemble(List<Piece> pieces, List<Piece> door, Piece doorBlock, Vector3 hinge, Vector3 doorMiddle, Vector3 roomMin, Vector3 roomMax)
    {
        Pieces = pieces.Select(InWorld).Where(p => !_furniture.Any(f => Pierces(p, f))).ToArray();
        // (Flipped, the turn that takes the door in would take it out: it opens toward the room's middle.)
        AddDoor(door, doorBlock, hinge, doorMiddle, Flipped ? (roomMin + roomMax) / 2f : null);
        _doorLocal = doorMiddle;
        Vector3 a = Point(roomMin), b = Point(roomMax);
        RoomBox = (Vector3.Min(a, b), Vector3.Max(a, b));
        _room = (roomMin, roomMax);
        _footprint = new Lazy<Footprint>(MakeFootprint);
    }

    /// <summary>
    /// A piece of furniture from a pack (29 October 2026: KayKit's, "usa questi, riempi le stanze"): its model's name, where
    /// the middle of its foot stands, in the world, which way its front (the model's +z) looks (a turn about the upright
    /// from +z toward +x), and how tall it is (or, <paramref name="ByLength"/>, how long along the ground; a long piece lies
    /// along its z). Drawn, and made solid, by the scene.
    /// </summary>
    public readonly record struct Furnishing(string Model, Vector3 At, float Yaw, float Size, bool ByLength);
    public IReadOnlyList<Furnishing> Furniture => _furniture;
    private readonly List<Furnishing> _furniture = new();
    private readonly HashSet<int> _broken = new();
    /// <summary>A piece of furniture broken by the player (<see cref="Smashing"/>): not drawn, not solid.</summary>
    public void Break(int index) { if (index >= 0 && index < _furniture.Count) _broken.Add(index); }
    public bool IsBroken(int index) => _broken.Contains(index);
    public IEnumerable<int> BrokenFurniture => _broken;
    /// <summary>How far a piece of furniture may stand from its middle, on the ground.</summary>
    public float Reach2D => new Vector2(_room.Max.X - _room.Min.X, _room.Max.Z - _room.Min.Z).Length();
    /// <summary>Puts a piece of furniture at <paramref name="at"/> in the building's frame, its front turned by <paramref name="facing"/> there.</summary>
    protected void Furnish(string model, Vector3 at, float facing, float size, bool byLength = false)
    {
        // (The pack's chair looks along its −x, not its +z: its back stands on the +x side. Turned as the others, every chair
        // stood side on to its table, "sedie sparse a caso", 31 October 2026.)
        float front = model == "chair" ? MathF.PI / 2f : 0f;
        _furniture.Add(new(model, Point(at), (Flipped ? facing : -facing) + Quarter * MathF.PI / 2f + front, size, byLength));
    }

    /// <summary>
    /// What stops one without being seen, in the world: along a stair's handrail, as high as one jumps and more (29 October
    /// 2026, "è possibile cadere nonostante ci sia la protezione": a rail stops the body only between a step's height and
    /// the body's over the feet, and up a flight the feet pass under it; and a jump clears it). Walked against, never drawn.
    /// </summary>
    public IReadOnlyList<Piece> Guards => _guards;
    private readonly List<Piece> _guards = new();
    /// <summary>Adds a guard, in the building's frame.</summary>
    protected void AddGuard(Piece guard) => _guards.Add(InWorld(guard with { Solid = true }));

    // Whether a stone of the walling comes through a hanging (1 November 2026: "i drappi appesi al muro non devono mai essere
    // trapassati dalle pietre sotto"): small pieces of the building, not its walls or props, across the cloth and in front of the wall.
    private const float HangingWide = 0.25f, HangingMargin = 0.1f, HangingDepth = 0.3f, StoneMost = 0.75f;
    /// <summary>Whether a piece of furniture is cloth on a wall.</summary>
    public static bool Hangs(Furnishing f) => f.Model.StartsWith("banner");
    /// <summary>Whether a small stone of the building stands through the hanging <paramref name="f"/>.</summary>
    public static bool Pierces(Piece p, Furnishing f)
    {
        if (!Hangs(f) || p.Prop || p.Kind is not (PieceKind.Box or PieceKind.Leaning or PieceKind.Tilted)) return false;
        Vector3 middle = p.Kind == PieceKind.Box ? (p.A + p.B) / 2f : p.A, half = p.Kind == PieceKind.Box ? (p.B - p.A) / 2f : p.B;
        if (MathF.Max(half.X, MathF.Max(half.Y, half.Z)) > StoneMost) return false;
        var off = middle - f.At;
        float reach = MathF.Sqrt(half.X * half.X + half.Z * half.Z), out_ = off.X * MathF.Sin(f.Yaw) + off.Z * MathF.Cos(f.Yaw), along = off.X * MathF.Cos(f.Yaw) - off.Z * MathF.Sin(f.Yaw);
        return MathF.Abs(out_) < HangingDepth + reach && MathF.Abs(along) < f.Size * HangingWide + HangingMargin + reach
            && middle.Y + half.Y > f.At.Y - HangingMargin && middle.Y - half.Y < f.At.Y + f.Size + HangingMargin;
    }

    /// <summary>Another door, in the building's frame: its pieces, what stands for it shut, the hinge's foot, its middle (opening toward <paramref name="toward"/>; a <paramref name="prop"/>'s, a wardrobe's). Its number among the doors.</summary>
    protected int AddDoor(List<Piece> door, Piece block, Vector3 hinge, Vector3 middle, Vector3? toward = null, bool prop = false)
    {
        _doors.Add(new Doorway(door.Select(InWorld).ToArray(), InWorld(block), Point(hinge), Point(middle), toward is { } to ? Point(to) : null, prop));
        return _doors.Count - 1;
    }

    // Stores (28 October 2026: the wardrobe upstairs "deve potersi aprire e fornire nuovo spazio per inserire oggetti, come
    // le armi i tools o le mele"): places for things behind doors of their own; the action key, looking at one from near
    // by, opens its doors and the bag beside it (the game's), and shutting the bag shuts them. What is in a store is saved
    // (WorldSave.Stores); a new game finds them empty, but for the first tower's (Game.StockFirstStore).
    public const int StoreSize = 10;
    public sealed class Store(Vector3 middle, int[] doors, int lid = -1)
    {
        /// <summary>Its front's middle, in the world.</summary>
        public Vector3 Middle { get; } = middle;
        /// <summary>The doors in front of it (their numbers among the building's).</summary>
        public IReadOnlyList<int> DoorIndices { get; } = doors;
        public Slot[] Slots { get; } = new Slot[StoreSize];
        /// <summary>The piece of furniture whose lid covers it (a chest's: its number in <see cref="Furniture"/>), or -1.</summary>
        public int Lid { get; } = lid;
        /// <summary>Whether the lid is wanted open, and how far it has turned up (0 shut, 1 open).</summary>
        public bool LidOpen { get; internal set; }
        public float LidSwing { get; internal set; }
    }
    private readonly List<Store> _stores = new();
    public IReadOnlyList<Store> Stores => _stores;
    /// <summary>A store whose front's middle is <paramref name="middle"/> (in the building's frame), behind these doors.</summary>
    protected void AddStore(Vector3 middle, params int[] doors) => _stores.Add(new Store(Point(middle), doors));

    // A chest (5 November 2026: "usa il baule chest.glb... Il baule deve aprire una interfaccia come quella dell'armadio"): KayKit's
    // chest, its lid a part of its own (PropRenderer turns it up on its hinge, LidSwing), a store under it; looked at from its front,
    // ChestAim of its height up and ChestFront of it out from its foot.
    private const float ChestAim = 0.7f, ChestFront = 0.55f;
    /// <summary>Lid seconds to turn up, or down.</summary>
    public const float LidSeconds = 0.6f;
    protected void AddChest(Vector3 at, float facing, float size)
    {
        Furnish("chest", at, facing, size);
        var f = _furniture[^1];
        var front = new Vector3(MathF.Sin(f.Yaw), 0f, MathF.Cos(f.Yaw));
        _stores.Add(new Store(f.At + new Vector3(0f, ChestAim * size, 0f) + front * (ChestFront * size), [], _furniture.Count - 1));
    }

    /// <summary>The store looked at from near by (within <see cref="Reach"/>, the view within <see cref="LampAimSlack"/> + 0.3 of its front), if any.</summary>
    public Store? AimedStore(Vector3 feet, Vector3 eye, Vector3 look)
    {
        foreach (var s in _stores)
        {
            if (s.Lid >= 0 && IsBroken(s.Lid)) continue;
            if (new Vector2(feet.X - s.Middle.X, feet.Z - s.Middle.Z).Length() > Reach || MathF.Abs(s.Middle.Y - eye.Y) > LampRise) continue;
            float along = Vector3.Dot(s.Middle - eye, look);
            if (along > 0f && Vector3.Distance(eye + look * along, s.Middle) <= LampAimSlack + 0.3f) return s;
        }
        return null;
    }

    /// <summary>A store's doors opened or shut.</summary>
    public void OpenStore(Store store, bool open)
    {
        foreach (int d in store.DoorIndices) _doors[d].Set(open);
        store.LidOpen = open;
    }

    /// <summary>Whether a store stands fully open: its lid all the way up, or all its doors wide.</summary>
    public bool StoreOpened(Store store) => store.Lid >= 0 ? store.LidSwing >= 1f : store.DoorIndices.All(d => _doors[d].Swing >= 1f);

    /// <summary>The doors shut again, the lamps lit and the furniture whole, as at a new game.</summary>
    public void Reset()
    {
        foreach (var d in _doors) d.Reset();
        foreach (var s in _stores) (s.LidOpen, s.LidSwing) = (false, 0f);
        Chill = 0f;
        for (int i = 0; i < _lit.Count; i++) _lit[i] = true;
        foreach (var t in _torches) t.Lit = t.LitAtStart(TorchesLit);
        _broken.Clear();
    }

    /// <summary>The doors open at once (a test view: ALONE_DOOR=open).</summary>
    public void OpenAtOnce() { foreach (var d in _doors) d.OpenAtOnce(); }

    /// <summary>
    /// The action key (E; the right button until 28 October 2026) pressed: the nearest door one stands within
    /// <see cref="Reach"/> of with the view (from <paramref name="eye"/> along <paramref name="look"/>) passing near its
    /// middle opens, or shuts. Whether one did.
    /// </summary>
    public bool Toggle(Vector3 feet, Vector3 eye, Vector3 look)
    {
        Doorway? door = null;
        float nearest = float.MaxValue;
        foreach (var d in _doors)
            if (d.Aimed(feet, eye, look) is { } along && along < nearest) (door, nearest) = (d, along);
        door?.Toggle();
        return door is not null;
    }

    /// <summary>The doors swing toward where they are wanted. Whether one moved, and whether what stops one at a door (<see cref="Doorway.Stop"/>) changed.</summary>
    public bool Update(float dt, out bool stopChanged)
    {
        bool moved = false, open = false;
        stopChanged = false;
        foreach (var d in _doors)
        {
            moved |= d.Update(dt, out bool changed);
            stopChanged |= changed;
            open |= !d.Prop && d.Swing > 0f;
        }
        Chill = Math.Clamp(Chill + (open ? dt / ChillSeconds : -dt / WarmSeconds), 0f, 1f);
        foreach (var s in _stores) s.LidSwing = Math.Clamp(s.LidSwing + (s.LidOpen ? dt : -dt) / LidSeconds, 0f, 1f);
        return moved;
    }

    // How far the room's air has gone to the air out of doors (4 November 2026: "quando la porta è aperta la temperatura scende fino a
    // raggiungere quella esterna e nel caso di neve si deve imbiancare anche l'interno"): toward 1 over ChillSeconds while a door of it
    // is open, back to 0 over WarmSeconds once all are shut (Climate.Indoors; the snow laid in the room, TerrainShaders.snowHere).
    public const float ChillSeconds = 45f, WarmSeconds = 90f;
    /// <summary>0, the room's own air, to 1, the air out of doors.</summary>
    public float Chill { get; private set; }

    // The lamp: a lantern like the one carried, standing on a shelf in the room (28 October 2026: "una mensola in cui è
    // poggiata una lanterna come quella che ho in mano. Devo poterla accendere o spegnere premendo il tasto azione (E)");
    // lit at a new game. The action key reaches it from LampReach (and LampRise up or down: not through a floor), looked at
    // within LampAimSlack of its middle (LampMiddle up). One on each floor of the tower since the same day.
    public const float LampReach = 2.6f, LampRise = 2f, LampAimSlack = 0.6f, LampMiddle = 0.25f;
    private readonly List<Vector3> _lamps = new();
    private readonly List<bool> _lit = new();
    /// <summary>Where the lamps stand (each lantern's foot, on its shelf).</summary>
    public IReadOnlyList<Vector3> Lamps => _lamps;
    /// <summary>Whether lamp <paramref name="i"/> is lit.</summary>
    public bool LampLit(int i) => _lit[i];
    /// <summary>
    /// The room lamp <paramref name="i"/> lights (1 November 2026: "la lampada accesa fa luce anche oltre il muro. Se non c'è una
    /// finestra questo non deve accadere"; the lights cast no shadows): the building's inside, within the walls, on its own floor.
    /// </summary>
    public (Vector3 Min, Vector3 Max) LampRoom(int i)
    {
        float Floor(Vector3 lamp) => lamp.Y - LampOverFloor;
        float bottom = Floor(_lamps[i]), top = RoomBox.Max.Y;
        foreach (var other in _lamps) if (Floor(other) > bottom + 1f) top = MathF.Min(top, Floor(other));
        return (RoomBox.Min with { Y = bottom }, RoomBox.Max with { Y = top });
    }
    private const float LampOverFloor = 1.2f; // (a lamp's foot over the floor, its shelf's 1.05, and a little: the boards under one's feet are lit from above)
    /// <summary>Puts a lamp at <paramref name="foot"/>, in the building's frame.</summary>
    protected void PlaceLamp(Vector3 foot) { _lamps.Add(Point(foot)); _lit.Add(true); }

    // Torches outside (1 November 2026: "accendere fuochi esterni su torce che piazzerai appese alle case in punti precisi e da me raggiungibili...
    // qualcuna su appositi paletti spessi"): out at a new game, lit with the torch in the hand and the action key (until then with a fire steel, the same day), put out with the key alone.
    /// <summary>A torch, out or lit: where its head is, in the world; or a hearth's fire (<see cref="Flue"/> its chimney's top, where the smoke goes out).</summary>
    public sealed class Torch(Vector3 head, Vector3? flue = null)
    {
        public Vector3 Head { get; } = head;
        public bool Lit { get; set; }
        /// <summary>A hearth's fire (5 November 2026: "Rendi possibile l'accensione con la torcia come per le fiaccole"): its chimney's top, in the world; null for a torch.</summary>
        public Vector3? Flue { get; } = flue;
        /// <summary>Whether it is lit at a new game: a torch of a building whose torches are (<see cref="TorchesLit"/>), never a hearth.</summary>
        internal bool LitAtStart(bool torchesLit) => torchesLit && Flue is null;
    }
    /// <summary>Whether a fire burns in one of its hearths (the room's air the warmer: Climate.Indoors).</summary>
    public bool Warmed => _torches.Any(t => t.Flue is not null && t.Lit);
    /// <summary>How far <paramref name="at"/> stands from the nearest fire burning in its hearths, upstairs the farther (none lit: infinity; Climate.Indoors).</summary>
    public float FireAway(Vector3 at) => _torches.Where(t => t.Flue is not null && t.Lit).Select(t => Vector3.Distance(t.Head, at)).DefaultIfEmpty(float.PositiveInfinity).Min();
    /// <summary>Whether <paramref name="at"/> (the feet) is against a fire burning in a hearth: within <see cref="FireTouch"/> of it across the floor, on its level
    /// (7 November 2026: "toccare il fuoco invece deve dare danno"; the mantel keeps the body out of the hearth, so it is the mouth pressed against).</summary>
    public bool FireTouched(Vector3 at) => _torches.Any(t => t.Flue is not null && t.Lit && MathF.Abs(at.Y - t.Head.Y) < 1f && Vector2.Distance(new(t.Head.X, t.Head.Z), new(at.X, at.Z)) < FireTouch);
    public const float FireTouch = 0.75f;
    private readonly List<Torch> _torches = new();
    public IReadOnlyList<Torch> Torches => _torches;
    /// <summary>The torches lit (their numbers).</summary>
    public IEnumerable<int> LitTorches => Enumerable.Range(0, _torches.Count).Where(i => _torches[i].Lit);
    /// <summary>Whether its torches are lit at a new game (3 November 2026: "fai in modo che il villaggio di partenza abbia tutte le fiaccole
    /// accese": La Torre and the houses of its hamlet, their posts too; the towers of the world keep theirs out).</summary>
    public bool TorchesLit { get; set; }
    /// <summary>The torches not as at a new game (their numbers): what the save keeps of a building by the start.</summary>
    public IEnumerable<int> ChangedTorches => Enumerable.Range(0, _torches.Count).Where(i => _torches[i].Lit != _torches[i].LitAtStart(TorchesLit));
    /// <summary>A torch not as at a new game, from the save.</summary>
    public void ChangeTorch(int index) { if (index >= 0 && index < _torches.Count) _torches[index].Lit = !_torches[index].LitAtStart(TorchesLit); }
    /// <summary>A torch lit, from the save.</summary>
    public void LightTorch(int index) { if (index >= 0 && index < _torches.Count) _torches[index].Lit = true; }
    /// <summary>
    /// A button of the mouse with the torch in the hand (2 November 2026: "se ho la torcia in mano sia il mouse a far accendere le altre torce
    /// o spegnerle. Magari tasto sinistro per accendere e destro per spegnere"; until then the action key): the nearest torch one stands within
    /// <see cref="LampReach"/> of and looks at, not yet so, is lit (<paramref name="lit"/>) or put out. The torch that changed, if any.
    /// </summary>
    public Torch? SetTorch(Vector3 feet, Vector3 eye, Vector3 look, bool lit)
    {
        Torch? best = null;
        float nearest = float.MaxValue;
        foreach (var t in _torches)
        {
            if (new Vector2(feet.X - t.Head.X, feet.Z - t.Head.Z).Length() > LampReach || MathF.Abs(t.Head.Y - eye.Y) > LampRise) continue;
            float along = Vector3.Dot(t.Head - eye, look);
            if (along <= 0f || Vector3.Distance(eye + look * along, t.Head) > LampAimSlack || along >= nearest || t.Lit == lit) continue;
            (best, nearest) = (t, along);
        }
        if (best is not null) best.Lit = lit;
        return best;
    }
    /// <summary>A torch at <paramref name="head"/>, in the building's frame.</summary>
    protected void AddTorch(Vector3 head) => _torches.Add(new Torch(Point(head)));
    /// <summary>A hearth's fire at <paramref name="fire"/>, its smoke out at <paramref name="flue"/>, in the building's frame.</summary>
    protected void AddHearthFire(Vector3 fire, Vector3 flue) => _torches.Add(new Torch(Point(fire), Point(flue)));
    public const float TorchHigh = 1.85f;
    // The torch itself, its head at `head`, in an iron ring.
    private static void TorchBody(List<Piece> into, Vector3 head)
    {
        into.Add(Lean(head - new Vector3(0f, 0.32f, 0f), new(0.03f, 0.32f, 0.03f), 0f, Timber with { Tint = 0.7f }));
        into.Add(Lean(head - new Vector3(0f, 0.05f, 0f), new(0.055f, 0.09f, 0.055f), 0f, Timber with { Tint = 0.22f }));
        into.Add(Box(head + new Vector3(-0.05f, -0.4f, -0.05f), head + new Vector3(0.05f, -0.36f, 0.05f), Iron, solid: false));
    }
    /// <summary>A torch on an iron arm out of a front wall (out is −z), its head `head`, in the frame the pieces are then turned from.</summary>
    protected static void WallTorch(List<Piece> into, Vector3 head, float wall)
    {
        TorchBody(into, head);
        into.Add(Box(head + new Vector3(-0.02f, -0.4f, 0f), new(head.X + 0.02f, head.Y - 0.36f, wall + 0.03f), Iron, solid: false));
        into.Add(Box(new(head.X - 0.06f, head.Y - 0.56f, wall - 0.03f), new(head.X + 0.06f, head.Y - 0.22f, wall + 0.02f), Iron, solid: false));
    }
    /// <summary>A thick post planted at <paramref name="foot"/>, in the world, a torch on it (the lanes': <see cref="Dwelling.Hamlet"/>).</summary>
    public void PlantPost(Vector3 foot, int seed)
    {
        var at = Local(foot);
        const float Top = TorchHigh - 0.3f;
        var post = new List<Piece>();
        post.Add(Lean(at + new Vector3(0f, (Top - 0.3f) / 2f, 0f), new(0.13f, (Top + 0.3f) / 2f, 0.13f), 0.04f * (Hash(seed, 1, 871) - 0.5f), Timber with { Tint = 0.65f + 0.3f * Hash(seed, 2, 872) }, Hash(seed, 3, 873), solid: true));
        post.Add(Box(at + new Vector3(-0.15f, Top - 0.2f, -0.15f), at + new Vector3(0.15f, Top - 0.13f, 0.15f), Iron, solid: false));
        var head = at + new Vector3(0f, TorchHigh, 0f);
        TorchBody(post, head);
        Pieces = Pieces.Concat(post.Select(InWorld)).ToArray();
        AddTorch(head);
        _postFeet.Add(new Vector2(foot.X, foot.Z));
    }

    /// <summary>The action key pressed: the nearest lamp one stands within <see cref="LampReach"/> of and looks at is lit or put out. Whether one was.</summary>
    public bool ToggleLamp(Vector3 feet, Vector3 eye, Vector3 look)
    {
        int best = -1;
        float nearest = float.MaxValue;
        for (int i = 0; i < _lamps.Count; i++)
        {
            var middle = _lamps[i] + new Vector3(0f, LampMiddle, 0f);
            if (new Vector2(feet.X - middle.X, feet.Z - middle.Z).Length() > LampReach || MathF.Abs(middle.Y - eye.Y) > LampRise) continue;
            float along = Vector3.Dot(middle - eye, look);
            if (along <= 0f || Vector3.Distance(eye + look * along, middle) > LampAimSlack || along >= nearest) continue;
            (best, nearest) = (i, along);
        }
        if (best < 0) return false;
        _lit[best] = !_lit[best];
        return true;
    }

    // A bed (4 November 2026, "il letto devo poterlo usare"): looked at from within Reach of its middle on the ground, on the same floor, the view
    // within BedAimSlack of it (a bed is two metres long: looser than a lamp).
    private const float BedMiddle = 0.4f, BedAimSlack = 1f, BedFloor = 1f;
    /// <summary>Whether a bed of the building, whole, is looked at from near by.</summary>
    public bool AimsBed(Vector3 feet, Vector3 eye, Vector3 look)
    {
        for (int i = 0; i < _furniture.Count; i++)
        {
            var f = _furniture[i];
            if (!f.Model.StartsWith("bed_") || _broken.Contains(i) || MathF.Abs(f.At.Y - feet.Y) > BedFloor) continue;
            var middle = f.At + new Vector3(0f, BedMiddle, 0f);
            if (new Vector2(feet.X - middle.X, feet.Z - middle.Z).Length() > Reach) continue;
            float along = Vector3.Dot(middle - eye, look);
            if (along > 0f && Vector3.Distance(eye + look * along, middle) <= BedAimSlack) return true;
        }
        return false;
    }

    /// <summary>Whether (x, z) is under the building or what stands by it (no grass, flowers or stones there).</summary>
    public bool Covers(float x, float z) => Covers(Local(new Vector3(x, 0f, z))) || Outworks(x, z, 0.1f);

    // What stands off the building, planted after it (the hamlet's walls, Tower.Enclose): its pieces, given in the building's frame, and
    // their feet in the world: nothing grows in them, no tree within OutworkClear, and no yard round them (their range of Pieces is skipped).
    private readonly List<(Vector2 Min, Vector2 Max)> _outworks = new();
    private int _outworksFrom, _outworksTo;
    private const float OutworkClear = 1.5f;
    protected void AddOutworks(List<Piece> local, List<(Vector2 Min, Vector2 Max)> feet)
    {
        (_outworksFrom, _outworksTo) = (Pieces.Count, Pieces.Count + local.Count);
        Pieces = Pieces.Concat(local.Select(InWorld)).ToArray();
        _outworks.AddRange(feet);
    }
    private bool Outworks(float x, float z, float margin)
    {
        foreach (var (min, max) in _outworks)
            if (x > min.X - margin && x < max.X + margin && z > min.Y - margin && z < max.Y + margin) return true;
        return false;
    }
    /// <summary>Where what stands off the building lies among its <see cref="Pieces"/> (drawn apart, in pieces: WorldScene).</summary>
    public (int From, int To) OutworkRange => (_outworksFrom, _outworksTo);
    /// <summary>The feet of what stands off the building (the hamlet's walls), in the world.</summary>
    public IReadOnlyList<(Vector2 Min, Vector2 Max)> OutworkFeet => _outworks;
    /// <summary>The feet of the posts planted by it, in the world.</summary>
    public IReadOnlyList<Vector2> PostFeet => _postFeet;
    /// <summary>The same, in the building's frame.</summary>
    protected abstract bool Covers(Vector3 local);
    /// <summary>Whether the ground at <paramref name="local"/> (the building's frame) is bare earth, the inner yard's darkest, with no tuft (a pen's floor).</summary>
    protected virtual bool Earth(Vector3 local) => false;

    /// <summary>Whether <paramref name="feet"/> stand in the room (the camera comes close behind).</summary>
    public bool Indoors(Vector3 feet)
    {
        var p = Local(feet);
        return p.X > _room.Min.X && p.X < _room.Max.X && p.Z > _room.Min.Z && p.Z < _room.Max.Z && p.Y < _room.Max.Y - 1.3f;
    }

    /// <summary>A point of the building's frame in the world (for the checks).</summary>
    public Vector3 InWorldAt(Vector3 local) => Point(local);
    /// <summary>The point <paramref name="out"/> metres before the outer face of the door, on the ground, in the world.</summary>
    public Vector2 Threshold(float @out) { var p = Point(_doorLocal with { Y = 0f, Z = -@out }); return new(p.X, p.Z); }
    /// <summary>Where (x, z) of the world lies in the building's own frame (x across, z inward from the front: −z out of the door).</summary>
    public Vector2 InFrame(float x, float z) { var q = Local(new Vector3(x, 0f, z)); return new(q.X, q.Z); }

    /// <summary>Whether a tree at (x, z) would stand too near.</summary>
    public bool Crowds(float x, float z) => new Vector2(x - Middle.X, z - Middle.Z).LengthSquared() < Room * Room || Outworks(x, z, OutworkClear);

    // The yard (the user's wish, 28 October 2026, for every building: "a terra tutto attorno deve esserci un colore
    // del terreno più chiaro/giallino, un po come fosse un sentiero. Irregolare... elimina l'erba"): bare ground of
    // the footpath's colour round the building, fading into the land over YardFade and the meadow rising from short
    // blades to full height over YardRise past its edge. Read with the paths (Footpaths), so the grass, the trees,
    // the stones and the ground's colour (TrailMap) all follow it.
    // "Più irregolare. Alcuni punti vicino alla costruzione altri un po' più lontana": its edge YardOut from the
    // walls' feet (FromWalls), YardWander in or out by lobes round the middle (a noise of the angle, YardLobes,
    // stretched toward its ends). Inside, a darker yard ("una seconda scia più interna e più scura... che si sfuma e si
    // uniforma man mano alla prima"), right against the walls all round ("deve essere molto vicina ai muri e su tutto
    // il perimetro. tutto": at first it went in lobes round the middle, and in places stayed under the tower):
    // YardDarkOut from the walls, YardDarkWander more or less by its own lobes, fading into the pale over YardDarkFade,
    // so it is whole at the walls everywhere (never under YardDarkLeast out), and kept YardDarkKeep inside the pale edge.
    private const float YardOut = 5.4f, YardWander = 2.4f, YardFray = 0.35f, YardFade = 2.2f, YardRise = 2.8f, YardVergeLow = 0.15f, YardLobes = 1.7f;
    private const float YardDarkOut = 2.2f, YardDarkWander = 0.8f, YardDarkKeep = 0.6f, YardDarkFade = 1.6f, YardDarkLeast = 1.6f;
    private const float FootCell = 0.25f; // (metres a cell of the distance from the walls)
    private int YardSeed => (int)MathF.Round(Middle.X * 7f + Middle.Z * 13f);

    // How far from the walls' feet each cell round the building is (0 under them), worked out once from the
    // pieces that stand on the ground, as their collision boxes; +∞ off it.
    private sealed record Footprint(float X0, float Z0, int Width, int Height, float[] Distance);
    private Lazy<Footprint>? _footprint;
    private readonly List<Vector2> _postFeet = new(); // (in the world)
    private Footprint MakeFootprint()
    {
        var boxes = new List<Box>();
        // (Every piece at the foot, solid or only seen: the rough base and the threshold stand out of the walls.)
        for (int i = 0; i < Pieces.Count; i++)
            if (i < _outworksFrom || i >= _outworksTo) (Pieces[i] with { Solid = true }).Colliders(boxes);
        boxes.RemoveAll(b => b.Min.Y > Middle.Y + 0.6f);
        // (Not the posts planted along the lane: no yard round them, "li non mi piacciono", 2 November 2026.)
        boxes.RemoveAll(b => _postFeet.Any(p => new Vector2((b.Min.X + b.Max.X) / 2f - p.X, (b.Min.Z + b.Max.Z) / 2f - p.Y).LengthSquared() < 0.6f * 0.6f));
        float margin = YardOut + YardWander + YardFade + YardRise + 2f;
        float x0 = Middle.X - margin, z0 = Middle.Z - margin, x1 = Middle.X + margin, z1 = Middle.Z + margin;
        foreach (var b in boxes) (x0, z0, x1, z1) = (MathF.Min(x0, b.Min.X - margin), MathF.Min(z0, b.Min.Z - margin), MathF.Max(x1, b.Max.X + margin), MathF.Max(z1, b.Max.Z + margin));
        int w = (int)MathF.Ceiling((x1 - x0) / FootCell) + 1, h = (int)MathF.Ceiling((z1 - z0) / FootCell) + 1;
        var distance = new float[w * h];
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            float x = x0 + i * FootCell, z = z0 + j * FootCell, best = float.MaxValue;
            foreach (var b in boxes)
            {
                float ox = MathF.Max(0f, MathF.Max(b.Min.X - x, x - b.Max.X)), oz = MathF.Max(0f, MathF.Max(b.Min.Z - z, z - b.Max.Z));
                best = MathF.Min(best, ox * ox + oz * oz);
            }
            distance[j * w + i] = MathF.Sqrt(best);
        }
        return new Footprint(x0, z0, w, h, distance);
    }

    /// <summary>How far (x, z) is from the feet of the building's walls (0 under them; +∞ far off).</summary>
    public float FromWalls(float x, float z)
    {
        var f = _footprint!.Value;
        float u = (x - f.X0) / FootCell, v = (z - f.Z0) / FootCell;
        if (u < 0f || v < 0f || u >= f.Width - 1 || v >= f.Height - 1) return float.PositiveInfinity;
        int i = (int)u, j = (int)v;
        float fu = u - i, fv = v - j;
        float a = float.Lerp(f.Distance[j * f.Width + i], f.Distance[j * f.Width + i + 1], fu);
        float b = float.Lerp(f.Distance[(j + 1) * f.Width + i], f.Distance[(j + 1) * f.Width + i + 1], fu);
        return float.Lerp(a, b, fv);
    }

    // How far an edge goes toward (dx, dz) from the middle, -1 to 1: a noise of the angle only (sampled round a
    // circle, so it closes on itself), two scales, stretched so that near and far both happen.
    private static float Lobes(float dx, float dz, int seed)
    {
        float d = MathF.Sqrt(dx * dx + dz * dz);
        float c = d > 1e-4f ? dx / d : 1f, s = d > 1e-4f ? dz / d : 0f;
        float n = 0.7f * Trail.Noise2(c * YardLobes + 50f, s * YardLobes + 50f, seed) + 0.3f * Trail.Noise2(c * YardLobes * 2.6f + 80f, s * YardLobes * 2.6f + 80f, seed + 3);
        return Trail.Smooth(0.25f, 0.75f, n) * 2f - 1f;
    }

    // How far past the yard's edge (x, z) is (negative inside it); +∞ when far from it.
    private float PastYard(float x, float z)
    {
        float walls = FromWalls(x, z);
        if (float.IsPositiveInfinity(walls)) return walls;
        int seed = YardSeed;
        return walls + YardFray * (Trail.Noise2(x * 0.9f, z * 0.9f, seed + 5) * 2f - 1f) - YardEdge(x - Middle.X, z - Middle.Z, seed);
    }
    private static float YardEdge(float dx, float dz, int seed) => YardOut + YardWander * Lobes(dx, dz, seed);

    // Tufts at the walls' feet (the user's wish, 28 October 2026: "ciuffi di erba sparsi dove i muri toccano il
    // terreno... per creare un distacco meno netto"): grass grows again in the bare yard within WallTuftReach of the
    // walls (more or less by a fine noise), in patches (a noise over WallTuftShare of it), at WallTuftHeight of the
    // meadow's height, bigger at a patch's heart; never in the room (they would come up through its floor). Not in the
    // stone ("non può esserci erba che cresce nella pietra né davanti la porta di ingresso", the same day: the rough base
    // and the threshold were only seen, left out of the walls' feet, and the drawn stones bulge past their boxes):
    // WallTuftFrom off every piece at the foot, and none in front of the door.
    private const float WallTuftFrom = 0.3f, WallTuftReach = 0.95f, WallTuftShare = 0.62f, WallTuftHeight = 1f;
    private const float DoorKeep = 3.5f, DoorKeepHalf = 1.6f; // (no tuft this far out in front of the door, this far to either side)
    private const float GateKeep = 2.4f;

    /// <summary>How tall a tuft grows at the walls' feet at (x, z), against the meadow's height; 0 none.</summary>
    public float WallTuft(float x, float z)
    {
        float walls = FromWalls(x, z);
        if (walls < WallTuftFrom || walls > WallTuftReach + 0.3f) return 0f;
        int seed = YardSeed;
        if (walls > WallTuftReach + 0.3f * (Trail.Noise2(x * 1.7f, z * 1.7f, seed + 43) * 2f - 1f)) return 0f;
        float patch = Trail.Noise2(x * 0.9f, z * 0.9f, seed + 41);
        if (patch < 1f - WallTuftShare) return 0f;
        var p = Local(new Vector3(x, 0f, z));
        if (p.X > _room.Min.X - 0.1f && p.X < _room.Max.X + 0.1f && p.Z > _room.Min.Z - 0.1f && p.Z < _room.Max.Z + 0.1f || Earth(p)) return 0f;
        if (p.Z < _doorLocal.Z && p.Z > _doorLocal.Z - DoorKeep && MathF.Abs(p.X - _doorLocal.X) < DoorKeepHalf) return 0f;
        foreach (var d in _doors) if (!d.Prop && new Vector2(x - d.Middle.X, z - d.Middle.Z).LengthSquared() < GateKeep * GateKeep) return 0f; // (nor round a gate)
        return WallTuftHeight * (0.6f + 0.8f * Trail.Smooth(1f - WallTuftShare, 1f, patch));
    }

    /// <summary>How much of the darker inner yard is at (x, z): 1 against the walls, fading to 0 into the pale one.</summary>
    public float YardDark(float x, float z)
    {
        if (Earth(Local(new Vector3(x, 0f, z)))) return 1f;
        float walls = FromWalls(x, z);
        if (walls > YardOut + YardWander) return 0f;
        float dx = x - Middle.X, dz = z - Middle.Z;
        int seed = YardSeed;
        float edge = MathF.Max(YardDarkLeast, MathF.Min(YardDarkOut + YardDarkWander * Lobes(dx, dz, seed + 31), YardEdge(dx, dz, seed) - YardDarkKeep - YardDarkFade * 0.5f));
        float r = walls + 0.3f * (Trail.Noise2(x * 0.8f, z * 0.8f, seed + 37) * 2f - 1f);
        return 1f - Trail.Smooth(edge - YardDarkFade * 0.5f, edge + YardDarkFade * 0.5f, r);
    }

    /// <summary>How bare the yard round it leaves (x, z): 1 inside, 0 past its frayed edge.</summary>
    public float YardBare(float x, float z) => 1f - Trail.Smooth(-0.6f, 0f, PastYard(x, z));
    /// <summary>How worn the ground looks there (its colour): the yard, then a fade past its edge.</summary>
    public float YardWear(float x, float z)
    {
        float past = PastYard(x, z);
        return MathF.Max(1f - Trail.Smooth(-0.6f, 0f, past), 0.6f * (1f - Trail.Smooth(0f, YardFade, past)));
    }
    /// <summary>How tall the meadow grows there, against its own height.</summary>
    public float YardVerge(float x, float z) => float.Lerp(YardVergeLow, 1f, Trail.Smooth(0f, YardRise, PastYard(x, z)));

    // ---- Where it stands ----------------------------------------------------------------------

    /// <summary>
    /// The level for a building at `at`: the ground's mean within <paramref name="room"/>, if it is
    /// all dry, free (not <paramref name="taken"/>) and no more than <paramref name="relief"/> from
    /// highest to lowest.
    /// </summary>
    /// <param name="natural">Read the land as it is made, without the levelled sites (a site chosen before any is known: the towers of the world).</param>
    protected static float? Level(TerrainField terrain, Vector2 at, Func<float, float, bool> taken, float room, float relief, bool natural = false)
    {
        float low = float.MaxValue, high = float.MinValue, sum = 0f;
        int count = 0;
        for (float z = -room; z <= room; z += 1f)
        for (float x = -room; x <= room; x += 1f)
        {
            if (x * x + z * z > room * room) continue;
            float px = at.X + x, pz = at.Y + z, h = natural ? terrain.NaturalHeight(px, pz) : terrain.Height(px, pz);
            if (h < TerrainField.WaterLevel + 1.5f || taken(px, pz)) return null;
            (low, high, sum, count) = (MathF.Min(low, h), MathF.Max(high, h), sum + h, count + 1);
        }
        return high - low > relief ? null : sum / count;
    }

    /// <summary>The quarter turn that sets the door (−z of the frame) looking most toward <paramref name="toward"/> from <paramref name="at"/>.</summary>
    protected static int QuarterToward(Vector2 at, Vector2 toward)
    {
        var to = Vector2.Normalize(toward - at);
        int quarter = 0;
        float best = float.MinValue;
        for (int q = 0; q < 4; q++)
        {
            var front = Vector3.Transform(-Vector3.UnitZ, Matrix4x4.CreateRotationY(q * MathF.PI / 2f));
            float d = front.X * to.X + front.Z * to.Y;
            if (d > best) (best, quarter) = (d, q);
        }
        return quarter;
    }

    /// <summary>Where the frame's origin goes for a body whose middle, <paramref name="middleInFrame"/>, stands at <paramref name="at"/>.</summary>
    protected static Vector3 OriginFor(Vector2 at, float level, int quarter, Vector3 middleInFrame)
    {
        var middle = Vector3.Transform(middleInFrame with { X = -middleInFrame.X }, Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f));
        return new Vector3(at.X - middle.X, level, at.Y - middle.Z);
    }

    protected static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            if (_variant != 0) h = (h ^ (uint)_variant * 2246822519u) * 3266489917u; // (a variant's own stones and boards)
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    // A variant (29 October 2026, towers scattered over the world): while one is built, every irregularity its
    // pieces take from Hash (stones, boards, rubble, tints) is its own; 0, the building as it was first made.
    [ThreadStatic] private static int _variant;

    /// <summary>Builds what follows (until disposed) as the variant <paramref name="seed"/> (0: as first made).</summary>
    protected static IDisposable Varied(int seed) => new Variation(seed);
    private sealed class Variation : IDisposable
    {
        private readonly int _was;
        public Variation(int seed) => (_was, _variant) = (_variant, seed);
        public void Dispose() => _variant = _was;
    }

    // ---- From the building's frame to the world -----------------------------------------------

    // (The frame is drawn as the builder sees the building from in front of it, the right on the
    // right: facing +z that right is −x, so the frame is mirrored across x on the way to the world;
    // the tower's first screenshot had the photograph's left and right swapped.)
    // (Flipped: not mirrored, so the left goes to the right.)
    protected Vector3 Point(Vector3 p) => _origin + Vector3.Transform(Flipped ? p : p with { X = -p.X }, _turn);
    protected Vector3 Local(Vector3 p) => Vector3.Transform(p - _origin, _back) is var q ? (Flipped ? q : q with { X = -q.X }) : default;

    private Piece InWorld(Piece p)
    {
        if (!Flipped)
        {
            if (p.Kind is PieceKind.Tilted) p = p with { R0 = -p.R0 };
            if (p.Kind is PieceKind.Leaning) p = p with { R0 = -p.R0, R1 = -p.R1 };
            if (p.Kind is PieceKind.Ridge) p = p with { Axis = Piece.WayOf(Piece.Way(p.Axis) * new Vector3(-1f, 1f, 1f)) };
        }
        if (Lying(p)) return Laid(p, Point);
        if (p.Kind != PieceKind.Box) return Turned(p, Quarter) with { A = Point(p.A) };
        Vector3 a = Point(p.A), b = Point(p.B);
        return p with { A = Vector3.Min(a, b), B = Vector3.Max(a, b) };
    }

    // A drum lying along x or z goes from its base A one way only, along +x or +z: moved by a quarter turn or a mirror, the axis was kept
    // and the base moved alone, so it lay from there the wrong way (6 November 2026: the logs in a hearth "spesso spostata a lato", in the
    // houses turned a quarter). Its two ends moved instead, it lies between them, along the axis they now differ on.
    private static bool Lying(Piece p) => p.Kind == PieceKind.Drum && p.Axis != 1;
    private static Piece Laid(Piece p, Func<Vector3, Vector3> move)
    {
        Vector3 a = move(p.A), b = move(p.A + (p.Axis == 0 ? Vector3.UnitX : Vector3.UnitZ) * p.B.X);
        int axis = MathF.Abs(b.X - a.X) > MathF.Abs(b.Z - a.Z) ? 0 : 2;
        // (The base the lower end along the new axis; its thicknesses swapped with it when the ends change places.)
        bool swap = axis == 0 ? b.X < a.X : b.Z < a.Z;
        return p with { A = swap ? b : a, Axis = axis, R0 = swap ? p.R1 : p.R0, R1 = swap ? p.R0 : p.R1 };
    }

    /// <summary>A piece turned by quarter turns about the upright (its place is set by the caller).</summary>
    protected static Piece Turned(Piece p, int quarter) => p.Kind switch
    {
        PieceKind.Box => p,
        PieceKind.Tilted or PieceKind.Leaning => p with { R0 = p.R0 + quarter * MathF.PI / 2f },
        PieceKind.ArchWall or PieceKind.RoundWall or PieceKind.Ring or PieceKind.HalfRing => p with { Axis = quarter % 2 == 1 ? 2 - p.Axis : p.Axis },
        PieceKind.Ridge => p with { Axis = Piece.WayOf(Vector3.TransformNormal(Piece.Way(p.Axis), Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f))) },
        _ => p,
    };

    /// <summary>What <paramref name="make"/> adds to <paramref name="into"/>, as props (things in a room the camera passes: <see cref="Piece.Prop"/>).</summary>
    protected static void Props(List<Piece> into, Action<List<Piece>> make)
    {
        int from = into.Count;
        make(into);
        for (int i = from; i < into.Count; i++) into[i] = into[i] with { Prop = true };
    }

    /// <summary>A piece moved by <paramref name="by"/> (a box's two corners; every other kind's <see cref="Piece.A"/>, its B being sizes).</summary>
    protected static Piece Shifted(Piece p, Vector3 by) => p.Kind == PieceKind.Box ? p with { A = p.A + by, B = p.B + by } : p with { A = p.A + by };

    /// <summary>A piece turned by quarter turns about <paramref name="pivot"/> (a face's pieces to another face).</summary>
    protected static Piece TurnedAbout(Piece p, int quarter, Vector3 pivot)
    {
        if (quarter == 0) return p;
        var turn = Matrix4x4.CreateRotationY(quarter * MathF.PI / 2f);
        Vector3 Move(Vector3 v) => pivot + Vector3.Transform(v - pivot, turn);
        if (Lying(p)) return Laid(p, Move);
        if (p.Kind == PieceKind.Box)
        {
            Vector3 a = Move(p.A), b = Move(p.B);
            return p with { A = Vector3.Min(a, b), B = Vector3.Max(a, b) };
        }
        return Turned(p, quarter) with { A = Move(p.A) };
    }

    // ---- What buildings are made of -----------------------------------------------------------

    protected static readonly Surface RubbleFace = new(Stone.Rubble, 1f, 3.6f), MossTop = new(Stone.Moss, 1f, 2f);
    protected static readonly Surface Planks = new(Stone.Planks, 1f, 2f), Grain = new(Stone.Grain, 1f, 1f), Timber = new(Stone.Timber, 1f, 2f);
    protected static readonly Surface Iron = new(Stone.Iron, 1f, 0.8f), Pewter = new(Stone.Pewter, 1f, 0.6f), Cobbles = new(Stone.Cobbles, 1f, 2.4f);
    protected static readonly Surface Wool = new(Stone.Wool, 1f, 1.2f), Linen = new(Stone.Linen, 1f, 1f), Painting = new(Stone.Canvas, 1f, 0.8f); // (the rooms' cloth and pictures)
    // (The dark joint round each big stone, behind it: without it the corner stones read as slabs of concrete.)
    protected static readonly Surface Mortar = new(Stone.Rubble, 0.35f, 3.6f);

    protected static Piece Box(Vector3 min, Vector3 max, Surface side, Surface? top = null, bool solid = true) =>
        new(PieceKind.Box, min, max, 0f, 0f, 1, side, top ?? side, solid);

    // A block leaning in the front's plane by `lean` (about z), then turned `face` about the upright.
    protected static Piece Lean(Vector3 middle, Vector3 half, float lean, Surface s, float face = 0f, bool solid = false) =>
        new(PieceKind.Leaning, middle, half, face, lean, 1, s, s, solid);

    protected static Piece Tilt(Vector3 middle, Vector3 half, float turn, float tip, Surface s, bool solid = false) =>
        new(PieceKind.Tilted, middle, half, turn, tip, 1, s, s, solid);

    protected static Surface Rock(int i, int j, float darker = 1f) =>
        new(Hash(i, j, 311) < 0.3f ? Stone.BoulderWarm : Stone.Boulder, (0.86f + 0.24f * Hash(i, j, 312)) * darker, 1.8f);

    // The corner stones of one corner of the front (x = half, z = front), long on the front and
    // short on the side by turns, from `from` to `to`: each stone wraps the corner, so the four faces
    // turned give each corner once. (Both corners of every face put two sets of stones of differing
    // heights in each corner, through each other: the user saw the glitch, 26 October 2026.)
    // (Later the same day, "la simmetria degli angoli è totale e stona con... una rovina": each stone
    // its own length, standing out its own amount, a little askew; some gone, more of them higher up.)
    // (31 October 2026: "le pietre in rilievo che stanno lì ai bordi della torre... leggermente più scure".)
    protected const float QuoinShade = 0.5f; // (0.78 at first, in linear light: "rimaste simili a prima")
    protected const float StepShade = 0.3f; // the steps' tops (QuoinShade from 6 November 2026, then darker the same evening: "la parte sommitale dei gradini deve essere più scura")
    protected static void Quoins(List<Piece> into, float half, float front, float from, float to, int seed)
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
            into.Add(Lean(middle, size, 0.07f * (Rand(6) - 0.5f), Rock(k, seed * 7 + 1, QuoinShade), 0.07f * (Rand(7) - 0.5f)));
            // (The mortar behind it, kept 1.5 cm behind the outer faces of every corner stone, not only its own: the next one up, standing out
            // more and tilted, came down on it face to face and the two crossed, 3 November 2026.)
            float back = MathF.Min(x0 - 0.035f, half + 0.025f), end = x1 - 0.035f;
            into.Add(Box(new(end, y - 0.005f, MathF.Max(z0 + 0.035f, front - 0.025f)), new(back, y + h, z1 + 0.035f), Mortar, solid: false));
            y += h;
        }
    }

    // A big stone's surface: `stone` in a tint of its own, or the tower's.
    private static Surface BigStone(Surface? stone, int i, int j, float darker) =>
        stone is { } s ? s with { Tint = s.Tint * (0.88f + 0.24f * Hash(i, j, 313)) * darker } : Rock(i, j, darker);

    // Voussoirs round an arch in the plane of a front at z = `front`: `count` stones `depth` deep, standing out a little.
    // (`stone`: their picture, each a tint of its own; the tower's big stones when none.)
    protected static void Voussoirs(List<Piece> into, Piece arch, float front, float depth, int count, int seed, Surface? stone = null)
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
            into.Add(Lean(new(middle.X, arch.A.Y + middle.Y, front - 0.05f), new(length / 2f - 0.02f, deep / 2f, 0.07f), lean, BigStone(stone, i, seed, 1.05f)));
            into.Add(Lean(new(middle.X, arch.A.Y + middle.Y, front - 0.03f), new(length / 2f + 0.02f, deep / 2f + 0.035f, 0.05f), lean, Mortar));
        }
    }

    // Big stones up both sides of an opening, alternately long and short, from `from` to `to`.
    protected static void Jambs(List<Piece> into, float half, float from, float to, float front, float course, int seed, Surface? stone = null)
    {
        foreach (float s in (ReadOnlySpan<float>)[-1f, 1f])
        {
            float y = from;
            for (int k = 0; y < to - 0.05f; k++)
            {
                float h = MathF.Min(course * (0.85f + 0.3f * Hash(k, seed + (s < 0 ? 0 : 1), 361)), to - y), w = k % 2 == 0 ? 0.5f : 0.32f;
                float inner = s * (half + 0.02f), outer = s * (half + 0.02f + w);
                into.Add(Box(new(MathF.Min(inner, outer), y, front - 0.07f), new(MathF.Max(inner, outer), y + h - 0.03f, front + 0.12f), BigStone(stone, k, seed * 3 + (s < 0 ? 0 : 1), 1.04f), solid: false));
                float joint = outer + s * 0.035f, edge = s * half;
                into.Add(Box(new(MathF.Min(edge, joint), y - 0.005f, front - 0.045f), new(MathF.Max(edge, joint), y + h, front + 0.1f), Mortar, solid: false));
                y += h;
            }
        }
    }

    // A fallen stone: a block and two smaller ones through it at other angles, so it reads as a rough
    // lump, not a cube (one block each looked like concrete blocks: 26 October 2026); a shade darker.
    protected static void Chunk(List<Piece> into, Vector3 middle, Vector3 half, float turn, float tip, Surface s)
    {
        s = s with { Tint = s.Tint * 0.82f };
        into.Add(Tilt(middle, half * new Vector3(0.9f, 0.85f, 0.9f), turn, tip, s));
        into.Add(Tilt(middle + new Vector3(0.25f * half.X, 0.1f * half.Y, -0.2f * half.Z), half * new Vector3(0.75f, 0.95f, 0.7f), turn + 0.65f, tip - 0.35f, s with { Tint = s.Tint * 0.95f }));
        into.Add(Tilt(middle + new Vector3(-0.3f * half.X, -0.05f * half.Y, 0.25f * half.Z), half * new Vector3(0.6f, 0.75f, 0.8f), turn - 0.5f, tip + 0.45f, s with { Tint = s.Tint * 1.05f }));
    }
}
