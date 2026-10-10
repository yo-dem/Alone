using System.Numerics;
using Alone.Rendering;

namespace Alone.World;

/// <summary>A ground fruit already collected: its tree or forage-cell key, the pick time, and its index (-1 for a forage cell).</summary>
public readonly record struct PickedFruitSave(float X, float Y, float Z, long At, int Index = 0);

/// <summary>A fruit lying on the ground: where it is, and the key it is remembered by once eaten.</summary>
public readonly record struct GroundFruit(Vector3 At, Vector3 Key, int Index);

/// <summary>
/// Ground food, placed deterministically near fruit trees and in grassy forage cells. It is eaten
/// where it lies (<see cref="Nearest"/>, <see cref="Bite"/>, <see cref="Eat"/>); each fruit regrows on
/// the real clock after <see cref="RegrowSeconds"/>.
/// </summary>
public sealed class Fruits(int seed = 1337)
{
    public const int OneIn = 3;
    public const double RegrowSeconds = 600;
    private const float ShownRadius = 70f, FruitSize = 0.5f;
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
    private const float ForageCell = 12f;
    private const float HeldSize = 0.55f; // (a fruit as it lies would not fit the hand that takes it)
    private (Vector3 At, int Bites, Vector3? Held)? _bitten; // the fruit being eaten, how many bites it has lost, where the hand has it

    private Vector3? ForageAt(int cellX, int cellZ, TerrainField terrain)
    {
        uint hash = unchecked((uint)cellX * 0x9E3779B1u ^ (uint)cellZ * 0x85EBCA77u ^ (uint)seed * 0xC2B2AE3Du);
        hash ^= hash >> 16; hash *= 0x7FEB352Du; hash ^= hash >> 15;
        if (hash % 3 == 0) return null;
        float x = (cellX + 0.2f + ((hash >> 8) & 255) / 425f) * ForageCell;
        float z = (cellZ + 0.2f + ((hash >> 16) & 255) / 425f) * ForageCell;
        float y = terrain.Height(x, z);
        var at = new Vector3(x, y, z);
        return y > TerrainField.WaterLevel + 0.5f && GroundMaterials.GrassWeight(at, terrain.Normal(x, z).Y) > 0.3f
            ? at + Vector3.UnitY * 0.22f : null;
    }

    private bool ForageRipe(Vector3 at, long now) =>
        !(_picked.TryGetValue((new Vector3(at.X, 0f, at.Z), -1), out long picked) && now - picked < RegrowSeconds * 1000);

    /// <summary>Fruit resting near a fruit tree, at a stable position on the terrain.</summary>
    public static Vector3 GroundSpot(TreeInstance tree, int index, TerrainField terrain)
    {
        float angle = tree.Yaw + index * 2.39996f + (Hash(tree.Position) % 97) * 0.06477f;
        float radius = (1.8f + index * 0.32f) * tree.Scale;
        float x = tree.Position.X + MathF.Cos(angle) * radius;
        float z = tree.Position.Z + MathF.Sin(angle) * radius;
        return new Vector3(x, terrain.Height(x, z) + 0.22f, z);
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
            int baseX = (int)MathF.Floor(feet.X / ForageCell), baseZ = (int)MathF.Floor(feet.Z / ForageCell);
            for (int x = baseX - 1; x <= baseX + 1; x++)
            for (int z = baseZ - 1; z <= baseZ + 1; z++)
                if (ForageAt(x, z, terrain) is { } at)
                    _pickup.Add((at, new Vector3(at.X, 0f, at.Z), -1));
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
            int baseX = (int)MathF.Floor(eye.X / ForageCell), baseZ = (int)MathF.Floor(eye.Z / ForageCell);
            int reach = (int)MathF.Ceiling(ShownRadius / ForageCell);
            for (int x = baseX - reach; x <= baseX + reach; x++)
            for (int z = baseZ - reach; z <= baseZ + reach; z++)
                if (ForageAt(x, z, terrain) is { } at && ForageRipe(at, now) && Vector3.DistanceSquared(at, eye) < ShownRadius * ShownRadius)
                    _shown.Add((at, x * 0.7f + z * 1.3f));
        }
        int model = Debris.ModelOf(Resource.Fruit);
        foreach (var (position, turn) in _shown)
        {
            if (_bitten is { } bitten && Vector3.DistanceSquared(position, bitten.At) < 1e-4f)
            {
                // Held still, in the hand once taken, a good piece smaller at every bite.
                into.Add(new DebrisCube(model, bitten.Held ?? position, Quaternion.CreateFromYawPitchRoll(turn, 0f, 0f), FruitSize * (bitten.Held is null ? 1f : HeldSize) * (1f - 0.27f * bitten.Bites), Vector3.One));
                continue;
            }
            var rotation = Quaternion.CreateFromYawPitchRoll(turn + time * 0.6f, 0f, 0f);
            into.Add(new DebrisCube(model, position + Vector3.UnitY * (0.04f * MathF.Sin(time * 2f + turn)), rotation, FruitSize, Vector3.One));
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
