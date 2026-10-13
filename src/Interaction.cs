using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

/// <summary>
/// What eating needs to know each frame: where the player stands, whether the game is being
/// played, the clock, and where the hand that takes the food and the mouth are; and for a blow of
/// the pickaxe, where it comes from and which way it goes.
/// </summary>
public readonly record struct Hands(Vector3 Feet, bool Active, double Time, Vector3 Hand, Vector3 Mouth, Vector3 Eye = default, Vector3 Look = default);

/// <summary>
/// Eating: the left button on a fruit within <see cref="Reach"/> starts it. The fruit is taken from
/// the ground (it is in the hand from <see cref="TakenAt"/> of the way) and three bites over
/// <see cref="EatSeconds"/> finish it and restore health. Walking off past <see cref="LeaveReach"/>
/// (or the menu, or dying) leaves the fruit whole again and gives nothing. At full health the
/// fruit is refused (<see cref="BalkedAt"/>) and stays where it is.
/// Breaking: each blow that lands (<see cref="Blow"/>) of the axe on a tree or of the pickaxe on a block
/// within <see cref="StrikeReach"/> throws chips, and after a few blows the thing bursts into
/// cubes of its material that <see cref="Debris"/> lets the player pick up.
/// </summary>
public sealed class Interaction(TerrainField terrain, Blocks blocks, Debris debris, Fruits fruits, TreeField trees, Vitals vitals)
{
    public const float ButterflyGrass = 0.6f;
    public const float EatSeconds = 2.6f;
    /// <summary>The share of the eating spent bending down for the fruit, and when in it the hand closes on it.</summary>
    public const float TakeShare = 0.36f, TakenAt = 0.2f;
    public const int Bites = 3;
    public const float Reach = 1.2f, LeaveReach = 1.6f;
    private static readonly Vector3 FruitChip = new(1.0f, 0.5f, 0.4f), FruitFlesh = new(1.0f, 0.9f, 0.72f);
    public static float BiteAt(int index) => 0.52f + 0.17f * index;

    // Breaking with the axe (trees) and the pickaxe (blocks): how far a blow reaches, how much of the old holding time one blow
    // is worth (a block takes two, a tree four or more), and how long a thing left alone keeps its blows.
    public const float StrikeReach = 3f;
    public const float BlowWorth = 0.35f;
    private const double BlowsKeptSeconds = 3;
    private static readonly (Vector3, Vector3) WoodChips = (new(0.42f, 0.29f, 0.26f), new(0.27f, 0.18f, 0.19f));
    private static readonly (Vector3, Vector3) StoneChips = (new(0.52f, 0.48f, 0.56f), new(0.40f, 0.37f, 0.46f));
    private static readonly (Vector3, Vector3) CrystalChips = (new(0.75f, 0.55f, 1.0f), new(0.45f, 0.85f, 1.0f));
    private static float BreakSeconds(Resource r) => r switch
    {
        Resource.Stone or Resource.Masonry or Resource.Cobble or Resource.Brick => 0.6f, Resource.Glass or Resource.Crystal => 0.35f,
        Resource.Plaster => 0.4f, Resource.Tile or Resource.Slate or Resource.Ceramic => 0.5f, _ => 0.45f,
    };
    // (The other materials: chips of the mean colour of their picture, and a darker one.)
    private static (Vector3, Vector3) ChipsOf(Resource r) => r switch
    {
        Resource.Wood => WoodChips, Resource.Stone => StoneChips, Resource.Glass => (TreeModels.GlassChip, TreeModels.GlassChip2),
        Resource.Crystal => CrystalChips, _ => (BlockPatterns.Average(r), BlockPatterns.Average(r) * 0.7f),
    };
    private object? _struck; // the tree or the block the last blows landed on
    private int _blows, _blowsNeeded;
    private double _struckAt;
    // Helping the aim, generously: a blow that meets nothing goes to the nearest tree whose trunk is
    // within AssistReach of the chest and no more than AssistAngle to either side of where the
    // player looks. And a tree once struck is kept: while the blows go on (the last one no more
    // than LockSeconds ago) they land on it wherever the player turns the view, which then only
    // shows the character from the side; it is let go by stopping, or by walking out of its reach.
    private const float AssistReach = 2.2f, LockReach = 2.8f;
    private const double LockSeconds = 1.2;
    private static readonly float AssistAngle = MathF.Cos(100f * MathF.PI / 180f);
    private readonly List<TreeInstance> _nearTrees = new();

    /// <summary>
    /// The tree being felled, for the bar over it: where it stands, how tall the bar should float,
    /// and how much of it is left (1 whole, 0 about to fall); null when none was struck lately.
    /// </summary>
    public (Vector3 At, float Height, float Left)? Felling =>
        _struck is TreeInstance tree && _hands.Time - _struckAt <= BlowsKeptSeconds && _blowsNeeded > 0
            ? (tree.Position, _fellingHeight, 1f - _blows / (float)_blowsNeeded) : null;
    private float _fellingHeight;

    /// <summary>The tree a blow from here would land on (straight ahead, or the one the aim is helped to), if any: the character turns to it.</summary>
    public Vector3? AimedTree(in Hands hands) => hands.Look == default ? null : Target(hands, Weapon.Axe, out _)?.Tree.Position;

    /// <summary>Whether a blow from here would land on something (the axe's on a tree, the pickaxe's on a block): with nothing there it is not swung.</summary>
    public bool CanStrike(in Hands hands, Weapon tool) => hands.Active && hands.Look != default && (Target(hands, tool, out BlockHit? block) is not null || block is not null);

    /// <summary>
    /// What a blow from here lands on, straight ahead within <see cref="StrikeReach"/> (not
    /// through the ground): a block for the pickaxe; for the axe a tree (not one behind a block),
    /// or else a tree near enough beside the line of the blow (the aim is helped: trees are thin
    /// enough to miss).
    /// </summary>
    private (TreeInstance Tree, TreeModels.Yield Yield, float Distance)? Target(in Hands hands, Weapon tool, out BlockHit? block)
    {
        Vector3 eye = hands.Eye, look = hands.Look;
        bool fells = tool == Weapon.Axe;
        if (fells && _struck is TreeInstance kept && hands.Time - _struckAt <= LockSeconds && hands.Time >= _struckAt
            && TreeModels.YieldOf(kept.Variant, kept.Scale) is { } keptYield)
        {
            float away = new Vector2(kept.Position.X - eye.X, kept.Position.Z - eye.Z).Length() - keptYield.PickRadius;
            if (away <= LockReach)
            {
                block = null;
                return (kept, keptYield, MathF.Max(away, 0.3f));
            }
        }
        float limit = StrikeReach;
        if (terrain.Raycast(eye, look, limit, out var ground)) limit = Vector3.Distance(eye, ground) + 0.3f;
        block = blocks.Raycast(eye, look, limit);
        if (!fells) return null;
        if (block is { } near) limit = near.Distance;
        bool walled = block is not null;
        block = null;
        if (trees.Pick(eye, look, limit) is { } ahead) return ahead;
        if (walled) return null;
        var flat = new Vector2(look.X, look.Z);
        if (flat.LengthSquared() < 1e-6f) return null;
        flat = Vector2.Normalize(flat);
        _nearTrees.Clear();
        trees.Near(eye, AssistReach + 2f, _nearTrees);
        (TreeInstance, TreeModels.Yield, float)? best = null;
        float nearest = AssistReach;
        foreach (var tree in _nearTrees)
        {
            if (MathF.Abs(tree.Position.Y - hands.Feet.Y) > 1.5f) continue;
            if (TreeModels.YieldOf(tree.Variant, tree.Scale) is not { Amount.Resource: Resource.Wood } yield) continue;
            var to = new Vector2(tree.Position.X - eye.X, tree.Position.Z - eye.Z);
            float distance = to.Length(), gap = distance - yield.PickRadius;
            if (gap > nearest || (distance > 0.05f && Vector2.Dot(to / distance, flat) < AssistAngle)) continue;
            nearest = gap;
            best = (tree, yield, MathF.Max(gap, 0.3f));
        }
        return best;
    }

    private Hands _hands;
    private GroundFruit? _eating;
    private double _eatingSince;
    private int _bitten;
    private bool _changed;
    public float? EatProgress => _eating is null ? null : Math.Clamp((float)(_hands.Time - _eatingSince) / EatSeconds, 0f, 1f);
    /// <summary>Where the fruit being eaten lies (the cat turns to it).</summary>
    public Vector3? EatingAt => _eating?.At;
    public double AteAt { get; private set; } = double.NegativeInfinity;
    public double BalkedAt { get; private set; } = double.NegativeInfinity;

    public bool TakeChanged()
    {
        bool changed = _changed;
        _changed = false;
        return changed;
    }

    public void Update(in Hands hands)
    {
        _hands = hands;
        if (_eating is not { } fruit) return;
        float dx = fruit.At.X - hands.Feet.X, dz = fruit.At.Z - hands.Feet.Z;
        if (!hands.Active || !vitals.CanEat || dx * dx + dz * dz > LeaveReach * LeaveReach)
        {
            // Left unfinished: whole again, and nothing gained.
            _eating = null;
            fruits.Bite(null, 0, null);
            return;
        }
        float progress = EatProgress!.Value;
        for (; _bitten < Bites && progress >= BiteAt(_bitten); _bitten++)
            debris.Crumbs(hands.Mouth, 0.09f, 14, FruitChip, FruitFlesh);
        fruits.Bite(fruit, _bitten, progress >= TakenAt ? hands.Hand : null);
        if (progress < 1f) return;
        _eating = null;
        fruits.Eat(fruit);
        if (!vitals.Eat()) return;
        AteAt = hands.Time;
        _changed = true;
    }

    /// <summary>The key to interact (E): the fruit within reach is taken in the hand and eaten.</summary>
    public void Interact(in Hands hands)
    {
        _hands = hands;
        if (!hands.Active || _eating is not null || !fruits.Nearest(trees, terrain, hands.Feet, Reach, out var fruit)) return;
        if (!vitals.CanEat) BalkedAt = hands.Time;
        else (_eating, _eatingSince, _bitten) = (fruit, hands.Time, 0);
    }

    /// <summary>
    /// A blow lands (the axe's on a tree, the pickaxe's on a block): on what it meets within <see cref="StrikeReach"/>
    /// (not through the ground) chips fly, and once it has taken its blows it breaks, bursting into
    /// chips and cubes of its material (a block gives itself back; a tree never comes back).
    /// Returns whether it met anything.
    /// </summary>
    public bool Blow(in Hands hands, Weapon tool)
    {
        _hands = hands;
        if (!hands.Active || hands.Look == default) return false;
        Vector3 eye = hands.Eye, look = hands.Look;
        var tree = Target(hands, tool, out BlockHit? block);
        object? key = tree?.Tree ?? (object?)block?.Block;
        if (key is null)
        {
            _struck = null;
            return false;
        }
        if (!Equals(key, _struck) || hands.Time - _struckAt > BlowsKeptSeconds) (_struck, _blows) = (key, 0);
        _blows++;
        _struckAt = hands.Time;

        Vector3 chip, chip2, hit;
        float seconds;
        if (tree is { } target)
        {
            (chip, chip2, seconds) = (target.Yield.Chip, target.Yield.Chip2, target.Yield.Seconds);
            // (Where the trunk is nearest, at the height of the blow: the aim may have been helped to it.)
            var trunk = target.Tree.Position with { Y = eye.Y };
            var toward = trunk - eye;
            hit = toward.LengthSquared() > 1e-4f ? trunk - Vector3.Normalize(toward) * target.Yield.PickRadius * 0.7f : eye + look * 0.3f;
            look = toward.LengthSquared() > 1e-4f ? Vector3.Normalize(toward) : look;
            _fellingHeight = MathF.Min(target.Yield.PickHeight, 2.2f);
        }
        else
        {
            var material = blocks.At(block!.Value.Block) ?? Resource.Wood;
            (chip, chip2) = ChipsOf(material);
            // A vein is broken like the rock around it, but its chips glint with the mineral;
            // glowstone's with its light.
            if (blocks.VeinAt(block.Value.Block) is { } ore) chip2 = ChipsOf(ore).Item1;
            if (blocks.GlowstoneAt(block.Value.Block) is { } glow) chip2 = Blocks.GlowstoneColors[glow];
            seconds = BreakSeconds(material);
            hit = block.Value.Point - look * 0.05f;
        }
        debris.Chips(hit, -look, 10, chip, chip2);
        _blowsNeeded = Math.Max(1, (int)MathF.Ceiling(seconds / BlowWorth));
        if (_blows < _blowsNeeded) return true;

        if (tree is { } broken)
        {
            var yield = broken.Yield;
            debris.Burst(broken.Tree.Position, yield.PickHeight * 1.5f, yield.PickRadius * 1.5f, 40 + 10 * Math.Min(yield.Amount.Count, 8), chip, chip2);
            debris.Spill(yield.Amount.Resource, Math.Min(yield.Amount.Count, 32), broken.Tree.Position, MathF.Min(yield.PickHeight, 3f));
            trees.Gather(broken.Tree);
        }
        else
        {
            // A block breaks into chips and gives itself back as a cube; glowstone (found only
            // under the water) is no material: it shatters and is gone.
            var at = block!.Value.Block;
            bool glowstone = blocks.GlowstoneAt(at) is not null;
            var material = blocks.Remove(at) ?? Resource.Wood;
            debris.Burst(at.Center - new Vector3(0, 0.5f, 0), 1f, 0.5f, 25, chip, chip2);
            if (!glowstone) debris.Spill(material, 1, at.Center - new Vector3(0, 0.5f, 0), 0.5f);
        }
        _struck = null;
        _changed = true;
        return true;
    }

    /// <summary>Grass remains habitat for butterflies and chickens, without being harvestable.</summary>
    public bool GrassAt(Vector3 p)
    {
        float growth = blocks.GrassGrowth(p.X, p.Z);
        if (blocks.Planted(p.X, p.Z)) return growth > 0f;
        if (growth <= 0.2f) return false;
        return p.Y >= TerrainField.WaterLevel + 1f && GroundMaterials.GrassCover(p.X, p.Z) > 0.1f
            && GroundMaterials.GrassWeight(p, terrain.Normal(p.X, p.Z).Y) >= 0.3f;
    }
}
