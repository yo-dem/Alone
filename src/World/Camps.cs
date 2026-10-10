using System.Numerics;

namespace Alone.World;

/// <summary>The pieces a camp is made of (models of the Kenney Mini Dungeon pack).</summary>
public enum CampPiece { Wall, WallOpening, Gate, Chest, Pot, Key, Table, Chair, Barrel, Banner, Shelter, Stones, Rocks }

/// <summary>
/// One piece to draw: where its foot is, how it is turned about the vertical (radians; its front,
/// the model's +z, then faces (sin, 0, cos)), its size, how far it is tipped over toward its front
/// (radians) and how far through its opening it is (0..1: gates and chests).
/// </summary>
public readonly record struct CampProp(CampPiece Piece, Vector3 Position, float Yaw, float Scale, float Tilt = 0f, float Open = 0f);

/// <summary>What the player changed in the camp, as saved (0 hidden, 1 on the ground, 3 used: a key carried is saved lying where it was).</summary>
public sealed class CampSave
{
    public List<int> BrokenPots { get; set; } = new();
    public int Key { get; set; }
    public float KeyX { get; set; }
    public float KeyY { get; set; }
    public float KeyZ { get; set; }
    public bool ChestOpen { get; set; }
}

/// <summary>What a click did in the camp.</summary>
public enum CampAction { None, PotKnocked, KeyTaken, KeyDropped, ChestOpened }

/// <summary>
/// An abandoned camp near where the game starts, for the kitten to nose about: a shelter, a
/// table and a chair, barrels, and a few big pots to knock over (the left button, standing by
/// one: it tips and breaks). One of them, always the same for a seed, hides a key. The key is
/// carried in the mouth, one thing at a time (the left button takes it and puts it down), to the
/// gate of a small strongroom of stone, which opens by itself when the key comes to it; inside,
/// a chest to open. Everything is placed from the seed and where the game starts
/// (<see cref="Place"/>); only what the player did is saved. Walls, the shut gate, the chest, the
/// furniture and whole pots stop the player (<see cref="ResolveCollision"/>).
/// </summary>
public sealed class Camps
{
    /// <summary>The size the pack's one-metre pieces are drawn at: a wall is this wide and a little higher.</summary>
    public const float Module = 1.6f;
    public const float Reach = 1.3f;
    private const float GateReach = 1.9f, GateSeconds = 1f, ChestSeconds = 0.3f, TipSeconds = 0.4f, TipAngle = 1.35f;
    private const float KeyScale = 0.7f;
    private static readonly Vector3 Clay = new(0.86f, 0.47f, 0.3f), Glaze = new(0.56f, 0.56f, 0.86f), Gold = new(1f, 0.78f, 0.25f);

    private enum KeyState { Hidden = 0, OnGround = 1, Carried = 2, Used = 3 }

    private struct Pot
    {
        public Vector3 Position;
        public float Yaw;
        public bool Broken;
        public float Tipping; // seconds since knocked (negative: standing)
    }

    private readonly record struct Box(Vector2 Min, Vector2 Max, float Bottom, float Top, int Pot = -1, bool Gate = false);

    private readonly TerrainField _terrain;
    private readonly Ground _ground;
    private readonly Debris _debris;
    private readonly int _seed;
    private readonly List<CampProp> _fixed = new();
    private readonly List<CampProp> _shown = new();
    private readonly List<Box> _boxes = new();
    private Pot[] _pots = [];
    private int _keyPot;
    private KeyState _key;
    private Vector3 _keyAt, _gateAt, _chestAt, _mouth;
    private float _gateYaw, _gateOpen, _chestOpen, _time, _carriedYaw;
    private bool _gateOpening, _chestOpening;

    public Camps(TerrainField terrain, Ground ground, Debris debris, int seed)
    {
        _terrain = terrain;
        _ground = ground;
        _debris = debris;
        _seed = seed;
    }

    /// <summary>Whether this world has its camp (there may be no flat ground for it near the start).</summary>
    public bool Exists { get; private set; }
    /// <summary>The middle of the strongroom.</summary>
    public Vector3 Center { get; private set; }
    public bool CarryingKey => _key == KeyState.Carried;
    public bool GateOpen => _gateOpen >= 1f;
    public bool ChestOpen => _chestOpen >= 1f;
    /// <summary>Raised once when the gate starts to open.</summary>
    public bool GateJustOpened { get; private set; }

    /// <summary>
    /// Whether (x, z) is the camp's ground: no tree stands there and the grass is trodden short,
    /// so what lies about can be seen. (Fixed once placed: safe to ask from worker threads.)
    /// </summary>
    public bool Clears(float x, float z) =>
        Exists && x > Center.X - 11.5f && x < Center.X + 4.5f && MathF.Abs(z - Center.Z) < 6f;

    /// <summary>The pieces to draw, this frame.</summary>
    public IReadOnlyList<CampProp> All => _shown;

    /// <summary>
    /// Builds the camp on the nearest flat, dry ground about <paramref name="start"/> (rings of
    /// places are tried, each the same for a seed); none, if there is no such ground.
    /// </summary>
    public void Place(Vector2 start)
    {
        Exists = false;
        for (float radius = 16f; radius <= 90f && !Exists; radius += 6f)
        for (int k = 0; k < 16 && !Exists; k++)
        {
            float angle = (k + Hash((int)radius, k)) * MathF.Tau / 16f;
            // (On the terrain's 2 m tiles, so the strongroom's floor is one terrace.)
            var at = new Vector2(MathF.Round((start.X + MathF.Cos(angle) * radius) / 2f) * 2f, MathF.Round((start.Y + MathF.Sin(angle) * radius) / 2f) * 2f);
            if (Flat(at)) Build(at);
        }
        Rebuild();
    }

    // The strongroom's footprint and a step all round it: one height, dry, no spire, nothing built.
    private bool Flat(Vector2 at)
    {
        float h = _terrain.Height(at.X, at.Y);
        if (h < TerrainField.WaterLevel + 1f) return false;
        for (float z = -3.5f; z <= 3.5f; z += 1f)
        for (float x = -4.5f; x <= 4.5f; x += 1f)
        {
            float px = at.X + x, pz = at.Y + z;
            if (_terrain.Height(px, pz) != h || _terrain.SpireHeight(px, pz) > 0f || _ground.Height(px, pz, h + 3f, 0f) != h) return false;
        }
        // (And ground to stand the camp on before the gate, not a cliff or the water.)
        float front = _terrain.Height(at.X - 6f, at.Y);
        return MathF.Abs(front - h) <= 1f && front > TerrainField.WaterLevel + 1f;
    }

    private void Build(Vector2 at)
    {
        Exists = true;
        float h = _terrain.Height(at.X, at.Y);
        Center = new Vector3(at.X, h, at.Y);
        _fixed.Clear();
        _boxes.Clear();
        const float m = Module, wallTop = 1.1f * m;
        // The strongroom: a ring of walls four pieces by three round two cells; its doorway looks
        // west (-x) at the camp, the chest stands in the far cell facing it.
        for (int j = -1; j <= 1; j++)
        for (int i = 0; i < 4; i++)
        {
            var cell = new Vector3(at.X + (i - 1.5f) * m, h, at.Y + j * m);
            if (j == 0 && i is 1 or 2) continue;
            if (j == 0 && i == 0)
            {
                _fixed.Add(new CampProp(CampPiece.WallOpening, cell, -MathF.PI / 2f, m));
                (_gateAt, _gateYaw) = (cell, -MathF.PI / 2f);
                // (Its two jambs stop the player; the gate between them, while shut.)
                float jamb = 0.1f * m, half = 0.5f * m;
                _boxes.Add(new Box(new Vector2(cell.X - half, cell.Z - half), new Vector2(cell.X + half, cell.Z - half + jamb), h, h + wallTop));
                _boxes.Add(new Box(new Vector2(cell.X - half, cell.Z + half - jamb), new Vector2(cell.X + half, cell.Z + half), h, h + wallTop));
                _boxes.Add(new Box(new Vector2(cell.X - 0.12f * m, cell.Z - half), new Vector2(cell.X + 0.12f * m, cell.Z + half), h, h + wallTop, Gate: true));
                continue;
            }
            _fixed.Add(new CampProp(CampPiece.Wall, cell, 0f, m));
            _boxes.Add(new Box(new Vector2(cell.X - 0.5f * m, cell.Z - 0.5f * m), new Vector2(cell.X + 0.5f * m, cell.Z + 0.5f * m), h, h + wallTop));
        }
        _chestAt = new Vector3(at.X + 0.5f * m, h, at.Y);
        Solid(_chestAt, 0.25f * m, 0.25f * m, 0.45f * m);

        // The camp before the gate; each thing stands on the ground where it is (terraces and all),
        // and is left out where that is water or a wall of earth.
        Vector3? On(float x, float z)
        {
            float px = at.X + x, pz = at.Y + z, y = _ground.Height(px, pz, h + 1.5f, 0f);
            return MathF.Abs(y - h) <= 1f && y > TerrainField.WaterLevel + 0.3f && _terrain.SpireHeight(px, pz) <= 0f ? new Vector3(px, y, pz) : null;
        }
        void Thing(CampPiece piece, float x, float z, float yaw, float halfX = 0f, float halfZ = 0f, float height = 0f)
        {
            if (On(x, z) is not { } p) return;
            _fixed.Add(new CampProp(piece, p, yaw, m));
            if (halfX > 0f) Solid(p, halfX, halfZ, height);
        }
        Thing(CampPiece.Shelter, -8.2f, -0.9f, 0f);
        Thing(CampPiece.Shelter, -8.2f, 0.9f, 0f);
        Thing(CampPiece.Banner, -8.2f, -0.9f, MathF.PI / 2f);
        Thing(CampPiece.Table, -6f, 2.6f, 0.2f, 0.42f * m, 0.36f * m, 0.31f * m);
        Thing(CampPiece.Chair, -6.2f, 3.7f, MathF.PI + 0.3f, 0.18f * m, 0.18f * m, 0.3f * m);
        Thing(CampPiece.Barrel, -5.2f, -2.9f, 0.4f, 0.26f * m, 0.26f * m, 0.48f * m);
        Thing(CampPiece.Barrel, -6.2f, -3.3f, 1.9f, 0.26f * m, 0.26f * m, 0.48f * m);
        Thing(CampPiece.Stones, -9.6f, 3.1f, 0.7f);
        Thing(CampPiece.Rocks, -4.2f, 4.6f, 2.2f);

        var pots = new List<Pot>();
        foreach (var (x, z) in (ReadOnlySpan<(float, float)>)[(-4.6f, 2.4f), (-7.4f, 2.9f), (-7.1f, -2.6f), (-4.4f, -1.8f), (-8.2f, 0f)])
            if (On(x, z) is { } p) pots.Add(new Pot { Position = p, Yaw = Hash(pots.Count, 91) * MathF.Tau, Tipping = -1f });
        _pots = pots.ToArray();
        _keyPot = _pots.Length == 0 ? -1 : Math.Min((int)(Hash(7, 13) * _pots.Length), _pots.Length - 1);
        for (int i = 0; i < _pots.Length; i++)
        {
            var p = _pots[i].Position;
            _boxes.Add(new Box(new Vector2(p.X - 0.24f * m, p.Z - 0.24f * m), new Vector2(p.X + 0.24f * m, p.Z + 0.24f * m), p.Y, p.Y + 0.43f * m, Pot: i));
        }
        (_key, _gateOpen, _chestOpen, _gateOpening, _chestOpening) = (KeyState.Hidden, 0f, 0f, false, false);
    }

    private void Solid(Vector3 foot, float halfX, float halfZ, float height) =>
        _boxes.Add(new Box(new Vector2(foot.X - halfX, foot.Z - halfZ), new Vector2(foot.X + halfX, foot.Z + halfZ), foot.Y, foot.Y + height));

    /// <param name="feet">Where the player stands.</param>
    /// <param name="mouth">Where a thing carried in the mouth is held.</param>
    /// <param name="heading">Which way the player faces (radians, as atan2(z, x)): a key carried lies across the mouth.</param>
    public void Update(float dt, Vector3 feet, Vector3 mouth, float heading)
    {
        GateJustOpened = false;
        if (!Exists) return;
        _time += dt;
        _mouth = mouth;
        _carriedYaw = MathF.PI / 2f - heading;
        for (int i = 0; i < _pots.Length; i++)
        {
            ref var pot = ref _pots[i];
            if (pot.Broken || pot.Tipping < 0f) continue;
            pot.Tipping += dt;
            if (pot.Tipping < TipSeconds) continue;
            // On its side, it breaks; the one with the key leaves it lying there.
            pot.Broken = true;
            var fallen = pot.Position + new Vector3(MathF.Sin(pot.Yaw), 0f, MathF.Cos(pot.Yaw)) * 0.3f * Module;
            _debris.Burst(fallen, 0.3f, 0.3f, 26, Clay, Glaze);
            if (i == _keyPot && _key == KeyState.Hidden) (_key, _keyAt) = (KeyState.OnGround, fallen with { Y = _ground.Height(fallen.X, fallen.Z, fallen.Y + 1f, 0f) });
        }
        // The gate knows its key: brought near, it is gone from the mouth and the gate swings open.
        if (_key == KeyState.Carried && !_gateOpening && Flat2(feet, _gateAt) < GateReach * GateReach && MathF.Abs(feet.Y - _gateAt.Y) < 1.2f)
        {
            (_key, _gateOpening, GateJustOpened) = (KeyState.Used, true, true);
            _debris.Burst(_gateAt + new Vector3(0f, 0.5f, 0f), 0.4f, 0.3f, 12, Gold, Gold);
        }
        if (_gateOpening) _gateOpen = MathF.Min(1f, _gateOpen + dt / GateSeconds);
        if (_chestOpening) _chestOpen = MathF.Min(1f, _chestOpen + dt / ChestSeconds);
        Rebuild();
    }

    /// <summary>
    /// The left button: with the key in the mouth it is put down; else the nearest thing within
    /// <see cref="Reach"/> is dealt with, a key taken, a pot knocked over, the chest opened.
    /// </summary>
    public CampAction Click(Vector3 feet)
    {
        if (!Exists) return CampAction.None;
        if (_key == KeyState.Carried)
        {
            (_key, _keyAt) = (KeyState.OnGround, _mouth with { Y = _ground.Height(_mouth.X, _mouth.Z, feet.Y + 0.6f, 0f) });
            return CampAction.KeyDropped;
        }
        float reach = Reach * Reach;
        if (_key == KeyState.OnGround && Flat2(feet, _keyAt) < reach && MathF.Abs(feet.Y - _keyAt.Y) < 1f)
        {
            _key = KeyState.Carried;
            return CampAction.KeyTaken;
        }
        int nearest = -1;
        float best = reach;
        for (int i = 0; i < _pots.Length; i++)
        {
            float d = Flat2(feet, _pots[i].Position);
            if (_pots[i].Broken || _pots[i].Tipping >= 0f || d >= best || MathF.Abs(feet.Y - _pots[i].Position.Y) > 1f) continue;
            (nearest, best) = (i, d);
        }
        if (nearest >= 0)
        {
            // It falls away from whoever pushed it.
            ref var pot = ref _pots[nearest];
            pot.Yaw = MathF.Atan2(pot.Position.X - feet.X, pot.Position.Z - feet.Z);
            pot.Tipping = 0f;
            return CampAction.PotKnocked;
        }
        if (GateOpen && !_chestOpening && Flat2(feet, _chestAt) < reach * 1.4f)
        {
            _chestOpening = true;
            _debris.Burst(_chestAt + new Vector3(0f, 0.3f, 0f), 0.3f, 0.2f, 30, Gold, new Vector3(1f, 0.95f, 0.7f));
            return CampAction.ChestOpened;
        }
        return CampAction.None;
    }

    /// <summary>Keeps a body of this radius out of the walls, the shut gate, the chest, the furniture and the whole pots.</summary>
    public void ResolveCollision(ref Vector3 position, float radius)
    {
        if (!Exists || Flat2(position, Center) > 20f * 20f) return;
        foreach (var box in _boxes)
        {
            if (box.Gate && _gateOpen > 0.15f) continue; // (it is a portcullis: up in a moment, then it settles)
            if (box.Pot >= 0 && (_pots[box.Pot].Broken || _pots[box.Pot].Tipping >= 0f)) continue;
            if (position.Y >= box.Top - 0.05f || position.Y + 0.8f <= box.Bottom) continue;
            var p = new Vector2(position.X, position.Z);
            var nearest = Vector2.Clamp(p, box.Min, box.Max);
            var away = p - nearest;
            float distance = away.Length();
            if (distance >= radius) continue;
            if (distance > 1e-4f) p = nearest + away / distance * radius;
            else
            {
                // Inside it: out by the nearest side.
                float left = p.X - box.Min.X, right = box.Max.X - p.X, back = p.Y - box.Min.Y, front = box.Max.Y - p.Y;
                float least = MathF.Min(MathF.Min(left, right), MathF.Min(back, front));
                if (least == left) p.X = box.Min.X - radius;
                else if (least == right) p.X = box.Max.X + radius;
                else if (least == back) p.Y = box.Min.Y - radius;
                else p.Y = box.Max.Y + radius;
            }
            position = new Vector3(p.X, position.Y, p.Y);
        }
    }

    private void Rebuild()
    {
        _shown.Clear();
        if (!Exists) return;
        _shown.AddRange(_fixed);
        _shown.Add(new CampProp(CampPiece.Gate, _gateAt, _gateYaw, Module, Open: _gateOpen));
        _shown.Add(new CampProp(CampPiece.Chest, _chestAt, -MathF.PI / 2f, Module, Open: _chestOpen));
        foreach (var pot in _pots)
        {
            if (pot.Broken) continue;
            float t = Math.Clamp(pot.Tipping / TipSeconds, 0f, 1f);
            _shown.Add(new CampProp(CampPiece.Pot, pot.Position, pot.Yaw, Module, Tilt: TipAngle * t * t));
        }
        if (_key == KeyState.OnGround)
            _shown.Add(new CampProp(CampPiece.Key, _keyAt + new Vector3(0f, 0.12f + 0.04f * MathF.Sin(_time * 2f), 0f), _time * 0.9f, KeyScale));
        else if (_key == KeyState.Carried)
            _shown.Add(new CampProp(CampPiece.Key, _mouth, _carriedYaw, KeyScale));
    }

    public CampSave Save() => new()
    {
        BrokenPots = Enumerable.Range(0, _pots.Length).Where(i => _pots[i].Broken || _pots[i].Tipping >= 0f).ToList(),
        // (A key in the mouth is saved lying under it.)
        Key = (int)(_key == KeyState.Carried ? KeyState.OnGround : _key),
        KeyX = _key == KeyState.Carried ? _mouth.X : _keyAt.X,
        KeyY = _key == KeyState.Carried ? _ground.Height(_mouth.X, _mouth.Z, _mouth.Y + 0.6f, 0f) : _keyAt.Y,
        KeyZ = _key == KeyState.Carried ? _mouth.Z : _keyAt.Z,
        ChestOpen = _chestOpening,
    };

    public void Load(CampSave? saved)
    {
        if (!Exists || saved is null) return;
        foreach (int i in saved.BrokenPots)
            if (i >= 0 && i < _pots.Length) _pots[i].Broken = true;
        _key = saved.Key is >= 0 and <= 3 ? (KeyState)saved.Key : KeyState.Hidden;
        if (_key == KeyState.Carried) _key = KeyState.OnGround;
        _keyAt = new Vector3(saved.KeyX, saved.KeyY, saved.KeyZ);
        // (A broken pot always gave up its key; a used key always opened the gate.)
        if (_key == KeyState.Hidden && _keyPot >= 0 && _pots[_keyPot].Broken) (_key, _keyAt) = (KeyState.OnGround, _pots[_keyPot].Position);
        (_gateOpening, _gateOpen) = (_key == KeyState.Used, _key == KeyState.Used ? 1f : 0f);
        (_chestOpening, _chestOpen) = (saved.ChestOpen && _gateOpening, saved.ChestOpen && _gateOpening ? 1f : 0f);
        Rebuild();
    }

    private static float Flat2(Vector3 a, Vector3 b) => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

    private float Hash(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + _seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65536f;
        }
    }
}
