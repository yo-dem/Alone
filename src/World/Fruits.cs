using System.Numerics;
using Alone.Rendering;

namespace Alone.World;

/// <summary>A fruit that was picked: where its tree stands, when (Unix ms; it grows back from then), and which of the tree's fruits.</summary>
public readonly record struct PickedFruitSave(float X, float Y, float Z, long At, int Index = 0);

/// <summary>
/// Fruit on the trees: one in <see cref="OneIn"/> of the trees of the styles that bear it
/// (<see cref="TreeModels.FruitSpots"/>) carries a few glowing fruits under its crown, always the
/// same ones (from its position), swaying with its leaves (<see cref="Wind"/>). A couple of blows on
/// a fruit pick it, a short blow on the tree shakes them all down (see Interaction); each grows back
/// <see cref="RegrowSeconds"/> later, on the real clock like planted grass. A fruit that would hang
/// in a neighbouring tree's trunk, branches or foliage never grows (<see cref="Crowded"/>). Only
/// what was picked is stored and saved.
/// </summary>
public sealed class Fruits
{
    public const int OneIn = 3;
    public const double RegrowSeconds = 600;
    private const float ShownRadius = 70f, FruitSize = 0.5f;
    // The fruit hangs this far under its spot on the foliage, so its stalk reaches the leaves.
    private const float HangDrop = 0.2f;
    // How near the view ray must pass to a fruit to aim at it, and how far a fruit can hang from its tree's foot.
    private const float AimRadius = 0.3f, CrownReach = 12f;
    // How far a fruit's centre keeps from the surface of a neighbouring tree's trunk and branches.
    private const float NeighbourClearance = 0.4f;

    private readonly Dictionary<(Vector3 Tree, int Index), long> _picked = new();
    // What is drawn: the fruit hanging near the camera, gathered again only when something changes.
    private readonly List<(Vector3 Position, Vector3 Root, float Scale, float Turn)> _shown = new();
    private readonly List<TreeInstance> _near = new();
    private readonly List<TreeInstance> _aimNear = new();
    // Which of a tree's fruits a neighbour is in the way of (a bit each). Kept while the player
    // takes nothing from the world: working it out again for every fruit tree in sight whenever a
    // far cell arrived (TreeField.Version) cost ~20 ms in a thick wood, a hitch at every few steps.
    private readonly Dictionary<Vector3, int> _crowded = new();
    private readonly List<TreeInstance> _neighbours = new();
    private int _crowdedVersion = -1;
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

    /// <summary>
    /// Whether a neighbouring tree is in the way of a tree's fruit number <paramref name="index"/>:
    /// its trunk or a branch would run through the fruit, or its foliage would swallow it.
    /// </summary>
    public bool Crowded(TreeField trees, TreeInstance tree, int index)
    {
        if (_crowdedVersion != trees.GatheredVersion || _crowded.Count > 4096)
        {
            _crowded.Clear();
            _crowdedVersion = trees.GatheredVersion;
        }
        if (!_crowded.TryGetValue(tree.Position, out int mask))
        {
            _neighbours.Clear();
            trees.Near(tree.Position, 2f * CrownReach, _neighbours);
            for (int i = CountOn(tree) - 1; i >= 0; i--)
            {
                var at = Spot(tree, i);
                foreach (var other in _neighbours)
                {
                    if (other.Position == tree.Position || other.Scale <= 0f) continue;
                    // Into the neighbour's model space (the inverse of Spot's turn and scale).
                    var d = at - other.Position;
                    float c = MathF.Cos(other.Yaw), s = MathF.Sin(other.Yaw);
                    var local = new Vector3(c * d.X + s * d.Z, d.Y, c * d.Z - s * d.X) / other.Scale;
                    if (!TreeModels.Touches(other.Variant, local, NeighbourClearance / other.Scale)) continue;
                    mask |= 1 << i;
                    break;
                }
            }
            // (Not remembered while the cells around are still being generated.)
            if (trees.Loaded(tree.Position, 2f * CrownReach)) _crowded[tree.Position] = mask;
        }
        return (mask & 1 << index) != 0;
    }

    /// <summary>Whether a tree's fruit number <paramref name="index"/> hangs on it now.</summary>
    public bool Ripe(TreeField trees, TreeInstance tree, int index, long now) =>
        index < CountOn(tree) && !(_picked.TryGetValue((tree.Position, index), out long at) && now - at < RegrowSeconds * 1000)
        && !Crowded(trees, tree, index);

    /// <summary>How many fruits hang on a tree now.</summary>
    public int RipeOn(TreeField trees, TreeInstance tree, long now)
    {
        int ripe = 0;
        for (int i = CountOn(tree) - 1; i >= 0; i--)
            if (Ripe(trees, tree, i, now)) ripe++;
        return ripe;
    }

    /// <summary>Takes one fruit of a tree (it grows back later); false if it does not hang there.</summary>
    public bool PickOne(TreeField trees, TreeInstance tree, int index, long now)
    {
        if (!Ripe(trees, tree, index, now)) return false;
        _picked[(tree.Position, index)] = now;
        _shownVersion = -1;
        return true;
    }

    /// <summary>Takes all of a tree's fruit; returns how many there were.</summary>
    public int Pick(TreeField trees, TreeInstance tree, long now)
    {
        int count = 0;
        for (int i = CountOn(tree) - 1; i >= 0; i--)
            if (PickOne(trees, tree, i, now)) count++;
        return count;
    }

    /// <summary>The nearest fruit hanging along a view ray, within <paramref name="maxDistance"/> (where it hangs at rest: the sway is small).</summary>
    public (TreeInstance Tree, int Index, Vector3 At, float Distance)? Aim(TreeField trees, Vector3 origin, Vector3 direction, float maxDistance, long now)
    {
        _aimNear.Clear();
        trees.Near(origin, maxDistance + CrownReach, _aimNear);
        (TreeInstance, int, Vector3, float)? best = null;
        foreach (var tree in _aimNear)
            for (int i = CountOn(tree) - 1; i >= 0; i--)
            {
                var at = Spot(tree, i);
                float along = Vector3.Dot(at - origin, direction);
                if (along < 0f || along > maxDistance || (best is var (_, _, _, nearest) && along >= nearest)) continue;
                if (Vector3.DistanceSquared(origin + direction * along, at) > AimRadius * AimRadius || !Ripe(trees, tree, i, now)) continue;
                best = (tree, i, at, along);
            }
        return best;
    }

    /// <summary>Where a tree's fruit number <paramref name="index"/> hangs.</summary>
    public static Vector3 Spot(TreeInstance tree, int index)
    {
        var spots = TreeModels.FruitSpots(tree.Variant);
        // (Which of the model's spots this tree uses first changes from tree to tree.)
        var v = spots[(index + (int)((Hash(tree.Position) >> 12) % (uint)spots.Count)) % spots.Count] * tree.Scale;
        float c = MathF.Cos(tree.Yaw), s = MathF.Sin(tree.Yaw);
        return tree.Position + new Vector3(c * v.X - s * v.Z, v.Y - HangDrop, s * v.X + c * v.Z);
    }

    /// <summary>
    /// How far the wind moves the leaves of a tree rooted at <paramref name="root"/>, of this scale,
    /// at a point of its crown: the tree shader's windOffset and the leaves' shiver in treeWorld
    /// (TerrainShaders.Wind and TreeTransform: keep in sync), so the fruit moves with the foliage.
    /// </summary>
    public static Vector3 Wind(Vector3 root, float scale, Vector3 at, float time)
    {
        float gust = 0.55f + 0.45f * MathF.Sin(time * 0.35f + root.X * 0.045f + root.Z * 0.03f);
        float wave = MathF.Sin(time * 1.6f + root.X * 0.35f + root.Z * 0.22f)
                   + 0.5f * MathF.Sin(time * 2.7f + root.X * 0.8f - root.Z * 0.6f)
                   + 0.25f * MathF.Sin(time * 4.3f - root.X * 1.3f + root.Z * 1.1f);
        var moved = at + new Vector3(0.8f, 0f, 0.5f) * (wave * gust * 0.1f * scale);
        var shiver = new Vector3(MathF.Sin(time * 5.3f + Vector3.Dot(moved, new Vector3(1.7f, 2.1f, 1.3f))), 0f,
                                 MathF.Cos(time * 4.7f + Vector3.Dot(moved, new Vector3(1.1f, 1.9f, 2.3f)))) * 0.03f;
        return moved + shiver - at;
    }

    /// <summary>
    /// The fruit hanging near the camera, as cubes of the fruit's model for <see cref="CubeRenderer"/>,
    /// moved by the wind as the leaves they hang among (<paramref name="time"/>: the shaders' clock)
    /// and tipped a little the way they are blown.
    /// </summary>
    public void Collect(TreeField trees, Vector3 eye, List<DebrisCube> into, float time)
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
                    if (Ripe(trees, tree, i, now)) _shown.Add((Spot(tree, i), tree.Position, tree.Scale, tree.Yaw + i * 1.3f));
        }
        int model = Debris.ModelOf(Resource.Fruit);
        foreach (var (position, root, scale, turn) in _shown)
        {
            var wind = Wind(root, scale, position, time);
            // (Hanging by its stalk: blown one way, it leans that way.)
            var rotation = Quaternion.CreateFromYawPitchRoll(turn, 0f, 0f) * Quaternion.CreateFromYawPitchRoll(0f, wind.Z * 1.2f, -wind.X * 1.2f);
            into.Add(new DebrisCube(model, position + wind, rotation, FruitSize, Vector3.One));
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
