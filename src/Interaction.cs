using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

/// <summary>
/// What eating needs to know each frame: where the player stands, whether the game is being
/// played, the clock, and where the hand that takes the food and the mouth are; and for a blow of
/// the pickaxe, where it comes from and which way it goes (and how high the player looks, in
/// radians: see <see cref="Interaction.FacingBlock"/>); <paramref name="Sighted"/> through the
/// eyes, where the blow goes exactly along the view (the cross in the middle of the screen).
/// </summary>
public readonly record struct Hands(Vector3 Feet, bool Active, double Time, Vector3 Hand, Vector3 Mouth, Vector3 Eye = default, Vector3 Look = default, float Pitch = 0f, bool Sighted = false);

/// <summary>
/// Eating: the left button on a fruit within <see cref="Reach"/> starts it. The fruit is taken from
/// the ground (it is in the hand from <see cref="TakenAt"/> of the way) and three bites over
/// <see cref="EatSeconds"/> finish it and restore health. Walking off past <see cref="LeaveReach"/>
/// (or the menu, or dying) leaves the fruit whole again and gives nothing. At full health the
/// fruit is refused (<see cref="BalkedAt"/>) and stays where it is. Since 24 October 2026 the fruit
/// is gathered by walking over it and eaten from the hand (<see cref="EatHeld"/>): the same bites,
/// from <see cref="TakeShare"/> of the way (it is in the hand already, nothing to bend down for).
/// Breaking: each blow that lands (<see cref="Blow"/>) of the axe, the pickaxe or the sword on a tree or a block
/// within <see cref="StrikeReach"/> throws chips, and after a few blows the thing bursts into
/// chips and is gone (nothing is gathered since the inventory went, 15 October 2026). Each thing has its tool
/// (the axe for trees, the pickaxe for blocks); with another it takes <see cref="Slowness"/> times as long.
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
    private static float BreakSeconds(Resource r) => BlockHaste * r switch
    {
        Resource.Stone or Resource.Masonry or Resource.Cobble or Resource.Brick => 0.6f, Resource.Glass or Resource.Crystal => 0.35f,
        Resource.Plaster => 0.4f, Resource.Tile or Resource.Slate or Resource.Ceramic => 0.5f, Resource.Flagstone => 0.7f, _ => 0.45f,
    };
    private const float BlockHaste = 0.5f; // (blocks break twice as fast as first set: the user's wish, 14 October 2026; stone with the pickaxe in one blow)
    // (The other materials: chips of the mean colour of their picture, and a darker one.)
    private static (Vector3, Vector3) ChipsOf(Resource r) => r switch
    {
        Resource.Wood => WoodChips, Resource.Stone => StoneChips, Resource.Glass => (TreeModels.GlassChip, TreeModels.GlassChip2),
        Resource.Crystal => CrystalChips, _ => (BlockPatterns.Average(r), BlockPatterns.Average(r) * 0.7f),
    };
    /// <summary>
    /// How many times longer a thing takes with this tool than with its own: a tree twice with
    /// the pickaxe or the sword, a block three times with the axe or the sword.
    /// </summary>
    public static int Slowness(Weapon tool, bool tree) => tree ? (tool == Weapon.Axe ? 1 : 2) : (tool == Weapon.Pickaxe ? 1 : 3);

    /// <summary>Whether this is something to break things with (not the lantern).</summary>
    public static bool Breaks(Weapon? tool) => tool is Weapon.Sword or Weapon.Pickaxe or Weapon.Axe;

    /// <summary>The furniture that breaks (none: nothing but trees and blocks).</summary>
    public Smashing? Furniture { get; set; }
    /// <summary>What falls out of a thing broken: what, how many, from where, how high.</summary>
    public Action<Item, int, Vector3, float>? Spilled { get; set; }

    private object? _struck; // the tree or the block the last blows landed on
    private float _blows; // (in blows of the axe: a quicker blow, as the sword's, is worth less than one)
    private int _blowsNeeded;
    private double _struckAt;
    // Helping the aim, generously: a blow that meets nothing goes to the nearest tree whose trunk is
    // within AssistReach of the chest and no more than AssistAngle to either side of where the
    // player looks. And a tree once struck is kept: while the blows go on (the last one no more
    // than LockSeconds ago) they land on it wherever the player turns the view, which then only
    // shows the character from the side; it is let go by stopping, or by walking out of its reach.
    private const float AssistReach = 2.2f, LockReach = 2.8f;
    // Blocks are not aimed at (FacingBlock): what is ahead at the height of the body, the nearest
    // first and the lowest of a column first, within FacingReach of the middle of the body; only
    // looking nearly straight down (past DigDown) the block under the feet, nearly straight up
    // (past DigUp) the one over the head.
    public const float DigDown = -1.0f, DigUp = 1.0f;
    private const float FacingReach = 2f;
    private static readonly float[] BodyRows = [0.25f, 0.75f, 1.25f]; // (over the feet: where the rays ahead go)
    private const float LowRow = 0.25f, UnderReach = 0.7f, OverFrom = 1f, OverReach = 1.6f;
    private const double LockSeconds = 1.2;
    private static readonly float AssistAngle = MathF.Cos(100f * MathF.PI / 180f);
    private readonly List<TreeInstance> _nearTrees = new();

    /// <summary>
    /// The tree or the block being broken, for its bar: where the bar is (by the trunk; the
    /// middle of the block, which is on the screen whenever the block is), how much of the thing
    /// is left (1 whole, 0 about to go) and whether it is a block; null when nothing was struck lately.
    /// </summary>
    public (Vector3 At, float Left, bool Block)? Breaking =>
        _struck is not null && _hands.Time - _struckAt <= BlowsKeptSeconds && _hands.Time >= _struckAt && _blowsNeeded > 0
            ? (_barAt, Math.Clamp(1f - _blows / _blowsNeeded, 0f, 1f), _struck is BlockPos) : null;
    private Vector3 _barAt;

    /// <summary>The tree a blow from here would land on (straight ahead, or the one the aim is helped to), if any: the character turns to it.</summary>
    public Vector3? AimedTree(in Hands hands) => hands.Look == default ? null : Target(hands, out _)?.Tree.Position;

    /// <summary>The block a blow from here would land on (<see cref="FacingBlock"/>).</summary>
    public BlockHit? AimedBlock(in Hands hands)
    {
        if (!hands.Active || hands.Look == default) return null;
        return Target(hands, out BlockHit? block) is null ? block : null;
    }

    /// <summary>Whether a blow from here would land on something (a tree or a block): with nothing there the axe and the pickaxe are not swung.</summary>
    public bool CanStrike(in Hands hands, Weapon tool) => hands.Active && hands.Look != default && Breaks(tool) && (Target(hands, out BlockHit? block) is not null || block is not null || Furniture?.Aimed(hands.Eye, hands.Look, StrikeReach) is not null);

    /// <summary>
    /// What a blow from here lands on, whatever the tool: a tree straight ahead within
    /// <see cref="StrikeReach"/> (not through the ground) and nearer than the block before the
    /// character (<see cref="FacingBlock"/>), or that block, or else a tree near enough beside the
    /// line of the blow (the aim is helped: trees are thin enough to miss). Either the tree is
    /// returned or the block is given.
    /// </summary>
    private (TreeInstance Tree, TreeModels.Yield Yield, float Distance)? Target(in Hands hands, out BlockHit? block)
    {
        Vector3 eye = hands.Eye, look = hands.Look;
        if (_struck is TreeInstance kept && hands.Time - _struckAt <= LockSeconds && hands.Time >= _struckAt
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
        block = FacingBlock(hands);
        if (block is { } near) limit = MathF.Min(limit, new Vector2(near.Point.X - eye.X, near.Point.Z - eye.Z).Length());
        if (trees.Pick(eye, look, limit) is { } ahead)
        {
            block = null;
            return ahead;
        }
        if (block is not null) return null;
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

    /// <summary>
    /// The block a blow lands on: no aiming. The one before the character the way the player
    /// faces, at the height of its body (<see cref="BodyRows"/>): the nearest, and of one column
    /// the lowest, so that holding the button and walking on digs a passage as tall as the
    /// character. How high the player looks does not matter, save nearly straight down (past
    /// <see cref="DigDown"/>: the block under the feet) or up (past <see cref="DigUp"/>: the one
    /// over the head). (The first version, 14 October 2026, picked a row by the height of the view;
    /// from behind the character the view looks down on it, and the blows went under the feet.)
    /// </summary>
    public BlockHit? FacingBlock(in Hands hands)
    {
        if (hands.Sighted) return SightedBlock(hands);
        Vector3 feet = hands.Feet;
        if (hands.Pitch < DigDown) return blocks.Raycast(feet + new Vector3(0f, LowRow, 0f), -Vector3.UnitY, LowRow + UnderReach);
        if (hands.Pitch > DigUp) return blocks.Raycast(feet + new Vector3(0f, OverFrom, 0f), Vector3.UnitY, OverReach);
        var flat = new Vector3(hands.Look.X, 0f, hands.Look.Z);
        if (flat.LengthSquared() < 1e-6f) return null;
        flat = Vector3.Normalize(flat);
        BlockHit? best = null;
        foreach (float over in BodyRows)
            if (blocks.Raycast(feet + new Vector3(0f, over, 0f), flat, FacingReach) is { } hit
                && (best is null || hit.Distance < best.Value.Distance - 0.05f))
                best = hit;
        return best;
    }

    // Through the eyes: how far the blow reaches along the view (from the eyes).
    public const float SightReach = 3f;

    /// <summary>
    /// Through the eyes the blow goes exactly along the view, as in Minecraft (the user's wish,
    /// 14 October 2026: "la crocetta deve seguire perfettamente la mia vista... deve permettere di
    /// colpire anche il pavimento che ho davanti"): the block the cross in the middle of the screen
    /// is on, within <see cref="SightReach"/>, not behind the ground.
    /// </summary>
    private BlockHit? SightedBlock(in Hands hands)
    {
        float limit = SightReach;
        if (terrain.Raycast(hands.Eye, hands.Look, limit, out var ground)) limit = Vector3.Distance(hands.Eye, ground) + 0.05f;
        return blocks.Raycast(hands.Eye, hands.Look, limit);
    }

    /// <summary>Where the view meets what a blow along it would reach: a block, the ground, or the end of the reach (the cross).</summary>
    public Vector3 SightPoint(in Hands hands)
    {
        float limit = SightReach;
        if (terrain.Raycast(hands.Eye, hands.Look, limit, out var ground)) limit = Vector3.Distance(hands.Eye, ground);
        if (blocks.Raycast(hands.Eye, hands.Look, limit) is { } hit) limit = hit.Distance;
        return hands.Eye + hands.Look * limit;
    }

    private Hands _hands;
    private GroundFruit? _eating;
    private Action? _eatingHeld; // (the apple in the hand being eaten: what to do once it is)
    private double _eatingSince;
    private int _bitten;
    private bool _changed;
    public float? EatProgress => _eating is null && _eatingHeld is null ? null : Math.Clamp((float)(_hands.Time - _eatingSince) / EatSeconds, 0f, 1f);
    /// <summary>The bites taken out of the fruit being eaten.</summary>
    public int Bitten => _bitten;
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
        if (_eatingHeld is { } eaten)
        {
            // From the hand: left off (the menu, dying), it is whole again, still in the hand.
            if (!hands.Active || !vitals.CanEat) { (_eatingHeld, _bitten) = (null, 0); return; }
            float through = EatProgress!.Value;
            for (; _bitten < Bites && through >= BiteAt(_bitten); _bitten++)
                debris.Crumbs(hands.Mouth, 0.09f, 14, FruitChip, FruitFlesh);
            if (through < 1f) return;
            (_eatingHeld, _bitten) = (null, 0);
            if (!vitals.Eat()) return;
            eaten();
            AteAt = hands.Time;
            _changed = true;
            return;
        }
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

    /// <summary>
    /// The left button with an apple in the hand: it is eaten (<paramref name="eaten"/> once it is), or
    /// refused at full health.
    /// </summary>
    public void EatHeld(in Hands hands, Action eaten)
    {
        _hands = hands;
        if (!hands.Active || _eating is not null || _eatingHeld is not null) return;
        if (!vitals.CanEat) { BalkedAt = hands.Time; return; }
        (_eatingHeld, _eatingSince, _bitten) = (eaten, hands.Time - TakeShare * EatSeconds, 0);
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
    /// A blow lands (of the axe, the pickaxe or the sword): on what it meets within <see cref="StrikeReach"/>
    /// (not through the ground) chips fly, and once it has taken its blows (<see cref="Slowness"/> times
    /// as many with the wrong tool) it breaks, bursting into chips (a tree never comes back).
    /// Returns whether it met anything.
    /// </summary>
    /// <param name="worth">How much of a blow of the axe this one is (a quicker blow is worth less: what counts is the time).</param>
    public bool Blow(in Hands hands, Weapon tool, float worth = 1f)
    {
        _hands = hands;
        if (!hands.Active || hands.Look == default || !Breaks(tool)) return false;
        Vector3 eye = hands.Eye, look = hands.Look;
        var tree = Target(hands, out BlockHit? block);
        if (Furniture?.Aimed(eye, look, StrikeReach) is { } piece && (tree is null || piece.Distance < tree.Value.Distance) && (block is null || piece.Distance < block.Value.Distance))
            return StrikeFurniture(hands, piece, tool, worth);
        object? key = tree?.Tree ?? (object?)block?.Block;
        if (key is null)
        {
            _struck = null;
            return false;
        }
        if (!Equals(key, _struck) || hands.Time - _struckAt > BlowsKeptSeconds) (_struck, _blows) = (key, 0);
        _blows += worth;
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
            _barAt = target.Tree.Position + new Vector3(0f, MathF.Min(target.Yield.PickHeight, 2.2f), 0f);
        }
        else
        {
            var material = blocks.At(block!.Value.Block) ?? Resource.Wood;
            (chip, chip2) = ChipsOf(material);
            seconds = BreakSeconds(material);
            hit = block.Value.Point - look * 0.05f;
            _barAt = block.Value.Block.Center;
        }
        if (tree is null)
        {
            // Digging: bigger chips and a puff of dust off the face struck, to make every blow felt.
            debris.Chips(hit, block!.Value.Normal, 20, chip, chip2, scale: 1.6f);
            debris.Dust(hit, block.Value.Normal, 0.8f, 18, chip);
        }
        else debris.Chips(hit, -look, 10, chip, chip2);
        _blowsNeeded = Math.Max(1, (int)MathF.Ceiling(seconds / BlowWorth)) * Slowness(tool, tree is not null);
        if (_blows < _blowsNeeded - 0.01f) return true;

        if (tree is { } broken)
        {
            var yield = broken.Yield;
            debris.Burst(broken.Tree.Position, yield.PickHeight * 1.5f, yield.PickRadius * 1.5f, 40 + 10 * Math.Min(yield.Amount.Count, 8), chip, chip2);
            trees.Gather(broken.Tree);
            if (yield.Amount.Resource == Resource.Wood) Spilled?.Invoke(Item.Wood, yield.Amount.Count, broken.Tree.Position, 1f); // (the cubes of wood, back since 31 October 2026)
        }
        else
        {
            // A block breaks into chips.
            var at = block!.Value.Block;
            blocks.Remove(at);
            debris.Burst(at.Center - new Vector3(0, 0.5f, 0), 1f, 0.5f, 40, chip, chip2);
        }
        _struck = null;
        _changed = true;
        return true;
    }

    // A blow on a piece of furniture: chips, and once it has taken its blows (twice as many without the axe) it bursts and leaves its wood.
    private bool StrikeFurniture(in Hands hands, in Smashing.Target piece, Weapon tool, float worth)
    {
        var key = (object)(piece.Building, piece.Index);
        if (!Equals(key, _struck) || hands.Time - _struckAt > BlowsKeptSeconds) (_struck, _blows) = (key, 0);
        _blows += worth;
        _struckAt = hands.Time;
        var (chip, chip2) = WoodChips;
        var middle = (piece.Min + piece.Max) / 2f;
        _barAt = middle with { Y = piece.Max.Y };
        debris.Chips(hands.Eye + hands.Look * piece.Distance, -hands.Look, 10, chip, chip2);
        _blowsNeeded = piece.Blows * Slowness(tool, tree: true);
        if (_blows < _blowsNeeded - 0.01f) return true;
        debris.Burst(middle with { Y = piece.Min.Y }, piece.Max.Y - piece.Min.Y, MathF.Max(piece.Max.X - piece.Min.X, piece.Max.Z - piece.Min.Z) / 2f, 40, chip, chip2);
        Furniture!.Break(piece);
        Spilled?.Invoke(Item.Wood, piece.Wood, middle with { Y = piece.Min.Y }, 0.3f);
        _struck = null;
        _changed = true;
        return true;
    }

    /// <summary>Grass remains habitat for butterflies and chickens, without being harvestable.</summary>
    public bool GrassAt(Vector3 p) => GrassAt(terrain, blocks, p);

    /// <summary>Whether grass stands at <paramref name="p"/> in that land with those blocks (what the creatures look for too).</summary>
    public static bool GrassAt(TerrainField terrain, Blocks blocks, Vector3 p)
    {
        float growth = blocks.GrassGrowth(p.X, p.Z);
        if (blocks.Planted(p.X, p.Z)) return growth > 0f;
        if (growth <= 0.2f) return false;
        return p.Y >= TerrainField.WaterLevel + 1f && GroundMaterials.GrassCover(p.X, p.Z) > 0.1f
            && GroundMaterials.GrassWeight(p, terrain.Normal(p.X, p.Z).Y) >= 0.3f;
    }
}
