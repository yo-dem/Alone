using System.Numerics;
using Alone.Rendering;

namespace Alone.World;

/// <summary>A ground fruit already collected: its tree, the pick time, and its index round the tree.</summary>
public readonly record struct PickedFruitSave(float X, float Y, float Z, long At, int Index = 0);

/// <summary>A fruit lying on the ground: where it is, and the key it is remembered by once eaten.</summary>
public readonly record struct GroundFruit(Vector3 At, Vector3 Key, int Index);

/// <summary>
/// Ground food, placed deterministically round the trees with a crown that bear it (one in <see cref="OneIn"/>;
/// nowhere else: the fruit of the open meadows is gone since 13 October 2026). It is eaten
/// where it lies (<see cref="Nearest"/>, <see cref="Bite"/>, <see cref="Eat"/>); each fruit regrows on
/// the real clock after <see cref="RegrowSeconds"/>.
/// </summary>
public sealed class Fruits
{
    public const int OneIn = 3;
    public const double RegrowSeconds = 600;
    private const float ShownRadius = 70f, FruitSize = 0.3f;
    /// <summary>How far over the ground a fruit lies (its middle).</summary>
    public const float Rest = 0.13f;
    private readonly Dictionary<(Vector3 Tree, int Index), long> _picked = new();
    // Nearby fruit is rebuilt when tree cells or collected fruit change, or the camera moves 8 m.
    private readonly List<(Vector3 Position, float Turn)> _shown = new();
    private readonly List<TreeInstance> _near = new();
    private readonly List<TreeInstance> _pickupNear = new();
    private readonly List<(Vector3 At, Vector3 Key, int Index)> _pickup = new();
    private Vector3 _pickupFrom = new(float.NaN);
    private int _pickupVersion = -1;
    private Vector3 _shownFrom = new(float.NaN);
    private int _shownVersion = -1;
    private long _shownAt;
    private const float HeldSize = 0.275f; // (in the hand: the size it had there when the fruit on the ground was bigger)
    private (Vector3 At, int Bites, Vector3? Held)? _bitten; // the fruit being eaten, how many bites it has lost, where the hand has it

    /// <summary>Fruit resting near a fruit tree, at a stable position on the terrain.</summary>
    public static Vector3 GroundSpot(TreeInstance tree, int index, TerrainField terrain)
    {
        float angle = tree.Yaw + index * 2.39996f + (Hash(tree.Position) % 97) * 0.06477f;
        float radius = (1.8f + index * 0.32f) * tree.Scale;
        float x = tree.Position.X + MathF.Cos(angle) * radius;
        float z = tree.Position.Z + MathF.Sin(angle) * radius;
        return new Vector3(x, terrain.Height(x, z) + Rest, z);
    }

    private bool OnGround(TreeInstance tree, int index, long now) => index < CountOn(tree)
        && !(_picked.TryGetValue((tree.Position, index), out long at) && now - at < RegrowSeconds * 1000);

    /// <summary>The nearest ripe fruit on the ground within <paramref name="reach"/> of the feet (and about their height).</summary>
    public bool Nearest(TreeField trees, TerrainField terrain, Vector3 feet, float reach, out GroundFruit fruit)
    {
        long now = Now;
        if (_pickupVersion != trees.Version || !(Vector3.DistanceSquared(feet, _pickupFrom) < 16f))
        {
            _pickupVersion = trees.Version;
            _pickupFrom = feet;
            _pickup.Clear();
            _pickupNear.Clear();
            trees.Near(feet, 12f, _pickupNear);
            foreach (var tree in _pickupNear)
            for (int i = 0; i < CountOn(tree); i++)
                _pickup.Add((GroundSpot(tree, i, terrain), tree.Position, i));
        }

        fruit = default;
        float best = reach * reach;
        bool found = false;
        foreach (var (at, key, index) in _pickup)
        {
            if (_picked.TryGetValue((key, index), out long picked) && now - picked < RegrowSeconds * 1000) continue;
            float dx = at.X - feet.X, dz = at.Z - feet.Z, distance = dx * dx + dz * dz;
            if (distance > best || MathF.Abs(at.Y - feet.Y) > 0.8f) continue;
            (best, found, fruit) = (distance, true, new GroundFruit(at, key, index));
        }
        return found;
    }

    /// <summary>The fruit being eaten shows the bites taken out of it (null: none is, and any left unfinished is whole again).</summary>
    /// <param name="held">Where the hand holds it (null: still where it lay).</param>
    public void Bite(GroundFruit? fruit, int bites, Vector3? held) => _bitten = fruit is { } f ? (f.At, bites, held) : null;

    /// <summary>The apple in the hand, if any: where, and how many bites it has lost (drawn with the fruit).</summary>
    public (Vector3 At, int Bites)? Held { get; set; }

    /// <summary>The fruit is gone, until it regrows.</summary>
    public void Eat(GroundFruit fruit)
    {
        _picked[(fruit.Key, fruit.Index)] = Now;
        _shownVersion = -1;
        _bitten = null;
    }

    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>How many fruits a tree bears when ripe (0: none, ever).</summary>
    public static int CountOn(TreeInstance tree)
    {
        int spots = TreeModels.FruitSpots(tree.Variant).Count;
        uint h = Hash(tree.Position);
        return spots == 0 || h % OneIn != 0 ? 0 : Math.Min(spots, 2 + (int)((h >> 8) % 3));
    }

    public void Collect(TreeField trees, TerrainField terrain, Vector3 eye, List<DebrisCube> into, float time)
    {
        long now = Now;
        if (_shownVersion != trees.Version || !(Vector3.DistanceSquared(eye, _shownFrom) < 64f) || now - _shownAt > 5000)
        {
            (_shownVersion, _shownFrom, _shownAt) = (trees.Version, eye, now);
            _shown.Clear();
            _near.Clear();
            trees.Near(eye, ShownRadius, _near);
            foreach (var tree in _near)
                for (int i = CountOn(tree) - 1; i >= 0; i--)
                    if (OnGround(tree, i, now)) _shown.Add((GroundSpot(tree, i, terrain), tree.Yaw + i * 1.3f));
        }
        int model = Debris.ModelOf(Resource.Fruit);
        if (Held is { } held)
            into.Add(new DebrisCube(model, held.At, Quaternion.Identity, HeldSize * (1f - 0.27f * held.Bites), Vector3.One));
        foreach (var (position, turn) in _shown)
        {
            if (_bitten is { } bitten && Vector3.DistanceSquared(position, bitten.At) < 1e-4f)
            {
                // Held still, in the hand once taken, a good piece smaller at every bite.
                into.Add(new DebrisCube(model, bitten.Held ?? position, Quaternion.CreateFromYawPitchRoll(turn, 0f, 0f), (bitten.Held is null ? FruitSize : HeldSize) * (1f - 0.27f * bitten.Bites), Vector3.One));
                continue;
            }
            var rotation = Quaternion.CreateFromYawPitchRoll(turn + time * 0.6f, 0f, 0f);
            into.Add(new DebrisCube(model, position + Vector3.UnitY * (0.025f * MathF.Sin(time * 2f + turn)), rotation, FruitSize, Vector3.One));
        }
    }

    public List<PickedFruitSave> Save()
    {
        long now = Now;
        return _picked.Where(p => now - p.Value < RegrowSeconds * 1000).Select(p => new PickedFruitSave(p.Key.Tree.X, p.Key.Tree.Y, p.Key.Tree.Z, p.Value, p.Key.Index)).ToList();
    }

    public void Load(IEnumerable<PickedFruitSave> picked)
    {
        _picked.Clear();
        foreach (var p in picked) _picked[(new Vector3(p.X, p.Y, p.Z), p.Index)] = p.At;
        _shownVersion = -1;
    }

    // The same on every machine and every run (unlike HashCode): from the position's bits.
    private static uint Hash(Vector3 p)
    {
        uint h = BitConverter.SingleToUInt32Bits(p.X) * 0x9E3779B1u ^ BitConverter.SingleToUInt32Bits(p.Z) * 0x85EBCA77u;
        h ^= h >> 15; h *= 0xC2B2AE3Du; h ^= h >> 13;
        return h;
    }
}
