using System.Numerics;
using Alone.Rendering;

namespace Alone.World;

/// <summary>A tree whose fruit was picked: where it stands, and when (Unix ms; the fruit grows back from then).</summary>
public readonly record struct PickedFruitSave(float X, float Y, float Z, long At);

/// <summary>
/// Fruit on the trees: one in <see cref="OneIn"/> of the trees of the styles that bear it
/// (<see cref="TreeModels.FruitSpots"/>) carries a few glowing fruits under its crown, always the
/// same ones (from its position). A short blow shakes them down (see Interaction); they grow back
/// <see cref="RegrowSeconds"/> later, on the real clock like planted grass. Only what was picked is
/// stored and saved.
/// </summary>
public sealed class Fruits
{
    public const int OneIn = 3;
    public const double RegrowSeconds = 600;
    private const float ShownRadius = 70f, FruitSize = 0.4f;

    private readonly Dictionary<Vector3, long> _picked = new();
    // What is drawn: the fruit hanging near the camera, gathered again only when something changes.
    private readonly List<(Vector3 Position, float Turn)> _shown = new();
    private readonly List<TreeInstance> _near = new();
    private Vector3 _shownFrom = new(float.NaN);
    private int _shownVersion = -1;
    private long _shownAt;

    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>How many fruits a tree bears when ripe (0: none, ever).</summary>
    public static int CountOn(TreeInstance tree)
    {
        int spots = TreeModels.FruitSpots(tree.Variant).Count;
        uint h = Hash(tree.Position);
        return spots == 0 || h % OneIn != 0 ? 0 : Math.Min(spots, 2 + (int)((h >> 8) % 3));
    }

    /// <summary>How many fruits hang on a tree now.</summary>
    public int RipeOn(TreeInstance tree, long now) =>
        _picked.TryGetValue(tree.Position, out long at) && now - at < RegrowSeconds * 1000 ? 0 : CountOn(tree);

    /// <summary>Takes a tree's fruit (they grow back later); returns how many there were.</summary>
    public int Pick(TreeInstance tree, long now)
    {
        int count = RipeOn(tree, now);
        if (count == 0) return 0;
        _picked[tree.Position] = now;
        _shownVersion = -1;
        return count;
    }

    /// <summary>Where a tree's fruit number <paramref name="index"/> hangs.</summary>
    public static Vector3 Spot(TreeInstance tree, int index)
    {
        var spots = TreeModels.FruitSpots(tree.Variant);
        // (Which of the model's spots this tree uses first changes from tree to tree.)
        var v = spots[(index + (int)((Hash(tree.Position) >> 12) % (uint)spots.Count)) % spots.Count] * tree.Scale;
        float c = MathF.Cos(tree.Yaw), s = MathF.Sin(tree.Yaw);
        return tree.Position + new Vector3(c * v.X - s * v.Z, v.Y, s * v.X + c * v.Z);
    }

    /// <summary>The fruit hanging near the camera, as cubes of the fruit's model for <see cref="CubeRenderer"/>.</summary>
    public void Collect(TreeField trees, Vector3 eye, List<DebrisCube> into)
    {
        long now = Now;
        if (_shownVersion != trees.Version || !(Vector3.DistanceSquared(eye, _shownFrom) < 64f) || now - _shownAt > 5000)
        {
            (_shownVersion, _shownFrom, _shownAt) = (trees.Version, eye, now);
            _shown.Clear();
            _near.Clear();
            trees.Near(eye, ShownRadius, _near);
            foreach (var tree in _near)
            {
                int count = RipeOn(tree, now);
                for (int i = 0; i < count; i++) _shown.Add((Spot(tree, i), tree.Yaw + i * 1.3f));
            }
        }
        int model = Debris.ModelOf(Resource.Fruit);
        foreach (var (position, turn) in _shown)
            into.Add(new DebrisCube(model, position, Quaternion.CreateFromYawPitchRoll(turn, 0f, 0f), FruitSize, Vector3.One));
    }

    public List<PickedFruitSave> Save()
    {
        long now = Now;
        return _picked.Where(p => now - p.Value < RegrowSeconds * 1000).Select(p => new PickedFruitSave(p.Key.X, p.Key.Y, p.Key.Z, p.Value)).ToList();
    }

    public void Load(IEnumerable<PickedFruitSave> picked)
    {
        _picked.Clear();
        foreach (var p in picked) _picked[new Vector3(p.X, p.Y, p.Z)] = p.At;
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
