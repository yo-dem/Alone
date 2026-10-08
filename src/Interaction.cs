using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

/// <summary>What the player is doing this step, as far as the world is concerned (no devices: the game reads them).</summary>
public readonly record struct Hands(Vector3 Eye, Vector3 Look, Vector3 Feet, Resource? Held, bool Active, bool Left, bool Right, double Time, float Dt,
    BlockShape Shape = BlockShape.Cube);

/// <summary>
/// What the player does to the world with their hands: aiming, breaking (trees, blocks, grass and
/// reeds), placing blocks (whole, slabs or stairs: <see cref="Hands.Shape"/>) and sowing seeds. It knows nothing of the window, the mouse or the
/// drawing: each step it is told where the player looks and which buttons are held
/// (<see cref="Hands"/>), and it changes the world through <see cref="Blocks"/>,
/// <see cref="TreeField"/>, <see cref="Debris"/> and the <see cref="Inventory"/> (so one day the
/// same steps can come from the network). Made anew with each world.
/// </summary>
public sealed class Interaction(TerrainField terrain, Blocks blocks, TreeField trees, Debris debris, Inventory inventory, Fruits fruits, Vitals vitals, Func<int, int, bool?> hasBlades,
    Structures? structures = null)
{
    public const float ReachDistance = 6f, BuildReach = 8f;

    // Gathering: what is aimed at, and how long the button has been held on it.
    private (TreeInstance Tree, TreeModels.Yield Yield, float Distance)? _gatherTarget;
    private object? _gathering; // the tree, rock or block being hit
    private float _gatherProgress;
    private float _chipTimer; // chips fly off the thing being hit at a steady rate

    // Building: where the right button would put a block of the material in hand (one per click), and
    // the block under the crosshair (the left button breaks it).
    private BlockPlan? _plan;
    private BlockHit? _aimedBlock;
    // The fruit under the crosshair (the left button picks it off its tree).
    private (TreeInstance Tree, int Index, Vector3 At, float Distance)? _aimedFruit;
    private readonly record struct FruitKey(TreeInstance Tree, int Index);

    // How long a block takes to break, and the colours of the chips.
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

    // Tearing up grass: the whole terrain tile aimed at is torn up almost at once, for good
    // (Blocks.TearUp), giving one seed. Sowing a seed (right button) greens the tile where it lands,
    // SowFlight seconds after it is thrown; holding the button sows a strip, a seed every
    // SowInterval seconds wherever the aim has moved on to another tile.
    private const float MowSeconds = 0.12f, SowFlight = 0.55f, SowInterval = 0.3f;
    private static readonly (Vector3, Vector3) SeedGlow = (new(0.45f, 1.0f, 0.85f), new(0.8f, 0.6f, 1.0f));
    private static readonly (Vector3, Vector3) ReedSeedGlow = (new(1.0f, 0.6f, 0.35f), new(1.0f, 0.85f, 0.5f));
    private readonly List<(Vector3 At, double LandsAt, Resource Seeds)> _sown = new(); // seeds in the air
    private Vector3? _lastSown;
    private double _nextSowAt;
    public const float ButterflyGrass = 0.6f; // how grown planted grass must be for butterflies
    private Vector3? _mowTarget; // the centre of the grassy tile under the crosshair, when nothing else is aimed at
    private readonly record struct MowKey(int X, int Z); // what is being mown (for the progress of the blow)
    private static readonly Vector3 ReedChip = new(0.55f, 0.33f, 0.30f), ReedChip2 = new(0.22f, 0.10f, 0.18f);

    // A blow this long on a tree bearing fruit shakes it down (the tree stands unless the blow goes on).
    // A fruit aimed at comes off in PickSeconds (a couple of blows, like a block).
    private const float ShakeSeconds = 0.25f, PickSeconds = 0.5f;
    private static readonly Vector3 FruitChip = new(1.0f, 0.5f, 0.4f), FruitFlesh = new(1.0f, 0.9f, 0.72f);

    // Eating the fruit in hand takes EatSeconds: it is raised to the mouth and bitten Bites times
    // (crumbs fly at each), and only when it is finished is it gone and the health restored;
    // putting it away meanwhile leaves it whole.
    public const float EatSeconds = 1.5f;
    public const int Bites = 3;
    /// <summary>When bite number <paramref name="index"/> lands, as a share of the eating.</summary>
    public static float BiteAt(int index) => 0.3f + 0.22f * index;
    private double? _eatingSince;
    private int _bitten;

    /// <summary>How far the eating of the fruit in hand has got, 0..1 (null: not eating).</summary>
    public float? EatProgress => _eatingSince is { } since ? Math.Clamp((float)(_hands.Time - since) / EatSeconds, 0f, 1f) : null;

    /// <summary>When a fruit was last finished.</summary>
    public double AteAt { get; private set; } = double.NegativeInfinity;

    private Hands _hands;

    /// <summary>Whether something in the world changed since this was last asked (the game then saves).</summary>
    public bool TakeChanged()
    {
        bool changed = _changed;
        _changed = false;
        return changed;
    }
    private bool _changed;

    /// <summary>Whether something is being hit (the held item chops).</summary>
    public bool Hitting => _gathering is not null;

    /// <summary>When seeds were last thrown (the jar flicks), and when a throw or a bite was cut short (nothing can be sown there, or health is full).</summary>
    public double ThrownAt { get; private set; } = double.NegativeInfinity;
    public double BalkedAt { get; private set; } = double.NegativeInfinity;

    /// <summary>How far the blow has got on a tree or a block, 0..1 (null: nothing of the kind is being broken).</summary>
    public float? BreakProgress
    {
        get
        {
            if (_gathering is FruitKey) return Math.Clamp(_gatherProgress / PickSeconds, 0f, 1f);
            if (_gathering is null or MowKey || (_gatherTarget is null && _aimedBlock is null)) return null;
            var material = _aimedBlock is { } aimed ? blocks.At(aimed.Block) ?? Resource.Wood : Resource.Wood;
            float seconds = _gatherTarget?.Yield.Seconds ?? BreakSeconds(material);
            return Math.Clamp(_gatherProgress / seconds, 0f, 1f);
        }
    }

    /// <summary>One step: what is aimed at, the blow while the left button is held, the seeds while the right one is.</summary>
    public void Update(in Hands hands)
    {
        _hands = hands;
        Aim();
        Gather();
        Sow();
        Eat();
    }

    private void Eat()
    {
        if (_eatingSince is null) return;
        if (!_hands.Active || _hands.Held != Resource.Fruit || !vitals.CanEat)
        {
            _eatingSince = null;
            return;
        }
        float progress = EatProgress!.Value;
        for (; _bitten < Bites && progress >= BiteAt(_bitten); _bitten++)
        {
            // Crumbs from round the fruit, held just under the eyes.
            var right = Vector3.Normalize(Vector3.Cross(_hands.Look, Vector3.UnitY));
            var mouth = _hands.Eye + _hands.Look * 0.5f - Vector3.Cross(right, _hands.Look) * 0.17f;
            debris.Crumbs(mouth, 0.09f, 14, FruitChip, FruitFlesh);
        }
        if (progress < 1f) return;
        _eatingSince = null;
        if (!inventory.Take(Resource.Fruit, 1) || !vitals.Eat()) return;
        AteAt = _hands.Time;
        _changed = true;
    }

    /// <summary>
    /// A click of the right button: a seed thrown, or a block of the material in hand placed.
    /// Returns why a block could not be placed, if it could not (a message for the player).
    /// </summary>
    public string? RightClick(in Hands hands)
    {
        _hands = hands;
        if (hands.Held is not { } held) return null;
        if (held == Resource.Fruit)
        {
            // Raised to be eaten (not when full: the hand starts and stops short).
            if (_eatingSince is not null) return null;
            if (!vitals.CanEat) BalkedAt = hands.Time;
            else (_eatingSince, _bitten) = (hands.Time, 0);
            return null;
        }
        if (held.IsSeeds())
        {
            Sow(click: true);
            _nextSowAt = hands.Time + SowInterval;
            return null;
        }
        // One block of the material in hand, in the shape chosen, on the face aimed at (planned
        // anew: the click may come between two steps, after the shape changed).
        if (blocks.Plan(hands.Eye, hands.Look, BuildReach, trees.TrunkIn, hands.Feet, Player.BodyRadius, Player.Height, hands.Shape) is not { } plan) return null;
        if (!plan.Valid) return plan.Problem;
        // (Nothing is built into the architecture of the world.)
        var cell = plan.Position;
        if (structures is not null && structures.Overlaps(new Vector3(cell.X, cell.Bottom, cell.Z) - new Vector3(0.5f), new Vector3(cell.X + 1, cell.Top, cell.Z + 1) + new Vector3(0.5f)))
            return "Qui non si costruisce";
        if (!inventory.Take(held, 1)) return "Mancano materiali";
        blocks.Add(plan.Position, held, plan.Form);
        _changed = true;
        return null;
    }

    /// <summary>
    /// What is under the crosshair: where a block of the material in hand would go, and the block,
    /// tree or grassy tile in reach that would be broken (not through the ground or a wall).
    /// </summary>
    private void Aim()
    {
        _gatherTarget = null;
        _plan = null;
        _aimedBlock = null;
        _aimedFruit = null;
        _mowTarget = null;
        if (!_hands.Active) return;
        var eye = _hands.Eye;
        var look = _hands.Look;
        if (_hands.Held is { } material && material.IsPlaceable())
            _plan = blocks.Plan(eye, look, BuildReach, trees.TrunkIn, _hands.Feet, Player.BodyRadius, Player.Height, _hands.Shape);
        float limit = ReachDistance;
        bool groundHit = terrain.Raycast(eye, look, ReachDistance, out var ground);
        if (groundHit) limit = Vector3.Distance(eye, ground) + 0.3f;
        if (blocks.Raycast(eye, look, limit) is { } block)
        {
            limit = block.Distance;
            _aimedBlock = block;
        }
        _gatherTarget = trees.Pick(eye, look, limit);
        if (_gatherTarget is not null) _aimedBlock = null;
        // A fruit hanging nearer than the trunk or the block behind it is aimed at by itself.
        if (fruits.Aim(trees, eye, look, _gatherTarget?.Distance ?? limit, Fruits.Now) is { } fruit)
        {
            _aimedFruit = fruit;
            _gatherTarget = null;
            _aimedBlock = null;
            return;
        }
        // Nothing else aimed at: the tile under the crosshair can be mown if any of it holds grass
        // or reed clumps stand on it (as far as seeds can be thrown, and not past a tree).
        if (_gatherTarget is null && _aimedBlock is null && AimedTile() is { } tile
            && trees.Pick(eye, look, tile.Distance) is null
            && (TileHasGrass(tile.Center) || ReedsOn(tile.Center).Count > 0))
            _mowTarget = tile.Center;
        // A reed clump is aimed at as a whole (its stems, its base, the ground under them; they
        // spread over the tiles around its own), nearer than the ground or anything else aimed at:
        // then its own tile is the one torn up.
        if (_gatherTarget is null && _aimedBlock is null && trees.PickReed(eye, look, BuildReach) is var (reed, reedDistance)
            && (!groundHit || reedDistance <= Vector3.Distance(eye, ground) + 0.5f) && trees.Pick(eye, look, reedDistance) is null
            && (blocks.Raycast(eye, look, reedDistance) is null))
            _mowTarget = terrain.TileCenter(reed.Position.X, reed.Position.Z);
    }

    /// <summary>
    /// Whether grass grows at a point of the ground (so it can be torn up): a meadow not torn up
    /// (growing back counts), or grass planted. The tests follow GrassRenderer's (a little more
    /// generous: it tests each clump, this one point), so no visible grass is left out.
    /// </summary>
    public bool GrassAt(Vector3 p)
    {
        float growth = blocks.GrassGrowth(p.X, p.Z);
        if (blocks.Planted(p.X, p.Z)) return growth > 0f; // even just sown (it gives its seed back)
        if (growth <= 0.2f) return false;
        return p.Y >= TerrainField.WaterLevel + 1f && GroundMaterials.GrassCover(p.X, p.Z) > 0.1f
            && GroundMaterials.GrassWeight(p, terrain.Normal(p.X, p.Z).Y) >= 0.3f;
    }

    /// <summary>
    /// The terrain tile under the crosshair within BuildReach, with no block in the way: its centre
    /// (at its height) and how far along the view it was hit. A wall counts for the tile it belongs to.
    /// </summary>
    private (Vector3 Center, float Distance)? AimedTile()
    {
        var eye = _hands.Eye;
        var look = _hands.Look;
        if (!terrain.Raycast(eye, look, BuildReach, out var ground)) return null;
        float distance = Vector3.Distance(eye, ground);
        if (blocks.Raycast(eye, look, distance) is not null) return null;
        return (terrain.TileCenter(ground.X + look.X * 0.05f, ground.Z + look.Z * 0.05f), distance);
    }

    /// <summary>
    /// Whether grass grows in a column, to be mown: wherever the grass renderer put blades (so all
    /// the grass seen can be torn up), and not already torn up meanwhile; beyond the grass it
    /// draws, as <see cref="GrassAt(Vector3)"/> says.
    /// </summary>
    private bool GrassAt(int x, int z) =>
        (hasBlades(x, z) ?? GrassAt(new Vector3(x + 0.5f, terrain.Height(x + 0.5f, z + 0.5f), z + 0.5f)))
        && blocks.GrassGrowth(x + 0.5f, z + 0.5f) > 0f;

    private bool TileHasGrass(Vector3 center) => Blocks.TileColumns(center.X, center.Z).Any(c => GrassAt(c.X, c.Z));

    /// <summary>The reed clumps standing on the 2 m tile of a point (torn up with its grass).</summary>
    private List<TreeInstance> ReedsOn(Vector3 p)
    {
        const float t = TerrainField.TileSize;
        var min = new Vector2(MathF.Floor(p.X / t) * t, MathF.Floor(p.Z / t) * t);
        return trees.ReedsIn(min, min + new Vector2(t));
    }

    /// <summary>Whether grass can be planted in a column: bare ground above the water, not under blocks or rock.</summary>
    private bool Plantable(int x, int z)
    {
        float cx = x + 0.5f, cz = z + 0.5f, y = terrain.Height(cx, cz);
        return y > TerrainField.WaterLevel + 0.3f && terrain.SpireHeight(cx, cz) <= 0f
            && !GrassAt(x, z);
    }

    /// <summary>
    /// Whether a reed clump can be planted on the 2 m tile of a point: none stands there yet, nor
    /// any block, the ground is no deeper under the water than the wild reeds grow, and not rock.
    /// </summary>
    private bool ReedsPlantable(Vector3 ground) =>
        ground.Y >= TerrainField.WaterLevel - 1.2f && terrain.SpireHeight(ground.X, ground.Z) <= 0f
        && ReedsOn(ground).Count == 0 && Blocks.TileColumns(ground.X, ground.Z).All(c => blocks.Column(c.X, c.Z) is null);

    /// <summary>
    /// Throws a seed of the kind in hand at the ground aimed at: a glowing handful arcs from the
    /// hand, and grass (or a reed clump) starts growing where it lands (see <see cref="Sow()"/>).
    /// Where nothing can grow, no seed goes; while the button is held, a seed goes only where the
    /// aim has moved on.
    /// </summary>
    private void Sow(bool click)
    {
        if (_hands.Held is not { } seeds || !seeds.IsSeeds()) return;
        var eye = _hands.Eye;
        var look = _hands.Look;
        double time = _hands.Time;
        if (AimedTile() is not { Center: var ground }) return;
        if (!click && _lastSown == ground) return;
        bool reeds = seeds == Resource.ReedSeeds;
        bool free = reeds
            ? ReedsPlantable(ground) && !_sown.Any(s => s.Seeds == seeds && ReedsTile(s.At) == ReedsTile(ground))
            : !_sown.Any(s => s.At == ground) && blocks.CanPlant(Blocks.TileColumns(ground.X, ground.Z), Plantable);
        if (!free)
        {
            if (click) BalkedAt = time; // no seed thrown: the jar's flick starts and stops short
            return;
        }
        inventory.Take(seeds, 1);
        _lastSown = ground;
        var right = Vector3.Normalize(Vector3.Cross(look, Vector3.UnitY));
        var hand = eye + look * 0.5f + right * 0.35f - Vector3.UnitY * 0.35f;
        var (glow, glow2) = reeds ? ReedSeedGlow : SeedGlow;
        debris.Throw(hand, ground, SowFlight, 16, glow, glow2);
        ThrownAt = time;
        _sown.Add((ground, time + SowFlight, seeds));
    }

    // The 2 m tile a point is on (reeds grow one clump to a tile).
    private static (int, int) ReedsTile(Vector3 p) => ((int)MathF.Floor(p.X / TerrainField.TileSize), (int)MathF.Floor(p.Z / TerrainField.TileSize));

    /// <summary>Keeps sowing while the right button is held, and plants the seeds that have landed.</summary>
    private void Sow()
    {
        double time = _hands.Time;
        bool holding = _hands.Active && _hands.Right && _hands.Held is { } seeds && seeds.IsSeeds();
        if (!holding) _lastSown = null;
        else if (time >= _nextSowAt)
        {
            Sow(click: false);
            _nextSowAt = time + SowInterval;
        }
        for (int i = _sown.Count - 1; i >= 0; i--)
        {
            if (_sown[i].LandsAt > time) continue;
            var (at, _, kind) = _sown[i];
            _sown.RemoveAt(i);
            if (kind == Resource.ReedSeeds)
            {
                if (!ReedsPlantable(at)) continue;
                trees.PlantReeds(at);
                blocks.Water(Blocks.TileColumns(at.X, at.Z)); // the ground looks watered, as for grass
                _changed = true;
            }
            else if (blocks.Plant(Blocks.TileColumns(at.X, at.Z), Plantable) > 0) _changed = true;
        }
    }

    /// <summary>
    /// Holding the left button on a tree, a palm, a block or a grassy tile hits it: chips fly off
    /// where the blow lands, and after a moment it breaks, bursting into chips and cubes of its
    /// material (a block gives itself back) that fall around and wait to be picked up (see
    /// <see cref="Debris"/>). Trees never come back.
    /// </summary>
    private void Gather()
    {
        float dt = _hands.Dt;
        bool holding = _hands.Active && _hands.Left;
        object? key = (_aimedFruit is { } aimedFruit ? (object)new FruitKey(aimedFruit.Tree, aimedFruit.Index) : null) ?? _gatherTarget?.Tree ?? (object?)_aimedBlock?.Block
            ?? (_mowTarget is { } aimedGrass ? new MowKey((int)MathF.Floor(aimedGrass.X), (int)MathF.Floor(aimedGrass.Z)) : null);
        if (!holding || key is null)
        {
            _gathering = null;
            _gatherProgress = 0;
            return;
        }
        if (!Equals(_gathering, key))
        {
            _gathering = key;
            _gatherProgress = 0;
        }
        _gatherProgress += dt;

        var look = _hands.Look;
        Vector3 chip, chip2, hit;
        float seconds;
        if (_aimedFruit is { } hanging)
        {
            (chip, chip2, seconds) = (FruitChip, FruitFlesh, PickSeconds);
            hit = hanging.At - look * 0.15f;
        }
        else if (_gatherTarget is { } target)
        {
            (chip, chip2, seconds) = (target.Yield.Chip, target.Yield.Chip2, target.Yield.Seconds);
            hit = _hands.Eye + look * MathF.Max(target.Distance - target.Yield.PickRadius * 0.3f, 0.3f);
            // The first of the blow shakes the fruit down, if the tree bears any.
            if (_gatherProgress >= ShakeSeconds && fruits.RipeOn(trees, target.Tree, Fruits.Now) > 0)
            {
                // (They fall from where they hung, a little toward the trunk so they land within reach.)
                for (int i = Fruits.CountOn(target.Tree) - 1; i >= 0; i--)
                {
                    if (!fruits.PickOne(trees, target.Tree, i, Fruits.Now)) continue;
                    var hung = Fruits.Spot(target.Tree, i);
                    var from = Vector3.Lerp(hung, target.Tree.Position with { Y = hung.Y }, 0.4f);
                    debris.Burst(from - new Vector3(0, 0.3f, 0), 0.6f, 0.3f, 5, target.Yield.Chip2, FruitChip);
                    debris.Spill(Resource.Fruit, 1, from - new Vector3(0, 0.8f, 0), 0.2f);
                }
                _changed = true;
            }
        }
        else if (_aimedBlock is { } block)
        {
            var material = blocks.At(block.Block) ?? Resource.Wood;
            (chip, chip2) = ChipsOf(material);
            // A vein is broken like the rock around it, but its chips glint with the mineral;
            // glowstone's with its light.
            if (blocks.VeinAt(block.Block) is { } ore) chip2 = ChipsOf(ore).Item1;
            if (blocks.GlowstoneAt(block.Block) is { } glow) chip2 = Blocks.GlowstoneColors[glow];
            seconds = BreakSeconds(material);
            hit = block.Point - look * 0.05f;
        }
        else
        {
            var grass = _mowTarget!.Value;
            var color = GroundMaterials.GrassColor(grass.X, grass.Z);
            (chip, chip2, seconds) = TileHasGrass(grass) ? (color, color * 0.6f, MowSeconds) : (ReedChip, ReedChip2, MowSeconds);
            hit = grass + new Vector3(0, 0.4f, 0);
        }

        // Chips from the point hit, thrown back toward the player.
        _chipTimer += dt * 30f;
        int chips = (int)_chipTimer;
        _chipTimer -= chips;
        debris.Chips(hit, -look, chips, chip, chip2);
        if (_gatherProgress < seconds) return;

        if (_aimedFruit is { } plucked)
        {
            // The fruit comes off and drops as a cube to pick up, like a block.
            if (fruits.PickOne(trees, plucked.Tree, plucked.Index, Fruits.Now))
            {
                debris.Burst(plucked.At - new Vector3(0, 0.2f, 0), 0.4f, 0.2f, 8, chip, chip2);
                debris.Spill(Resource.Fruit, 1, plucked.At - new Vector3(0, 0.4f, 0), 0f);
            }
            _aimedFruit = null;
        }
        else if (_gatherTarget is { } broken)
        {
            var yield = broken.Yield;
            var tree = broken.Tree;
            debris.Burst(tree.Position, yield.PickHeight * 1.5f, yield.PickRadius * 1.5f, 40 + 10 * Math.Min(yield.Amount.Count, 8), chip, chip2);
            debris.Spill(yield.Amount.Resource, Math.Min(yield.Amount.Count, 32), tree.Position, MathF.Min(yield.PickHeight, 3f));
            trees.Gather(tree);
        }
        else if (_mowTarget is { } mown)
        {
            // The tile's grass and reeds burst into bits, torn up for good, and leave a seed of each
            // (grass seeds, reed seeds) to plant elsewhere.
            var reeds = ReedsOn(mown);
            int grassy = blocks.TearUp(Blocks.TileColumns(mown.X, mown.Z).ToList(), GrassAt);
            if (reeds.Count > 0)
            {
                trees.Gather(reeds);
                debris.Burst(mown + new Vector3(0, 0.6f, 0), 1.6f, TerrainField.TileSize * 0.6f, 20 + 10 * Math.Min(reeds.Count, 4), ReedChip, ReedChip2);
            }
            if (grassy > 0)
            {
                debris.Burst(mown, 0.9f, TerrainField.TileSize * 0.6f, 40, chip, chip2);
                debris.Spill(Resource.Seeds, 1, mown, 0.4f);
            }
            if (reeds.Count > 0) debris.Spill(Resource.ReedSeeds, 1, mown, 0.4f);
            _mowTarget = null;
        }
        else
        {
            // A block breaks into chips and gives itself back as a cube; glowstone (found only
            // under the water) is no material: it shatters and is gone.
            var at = _aimedBlock!.Value.Block;
            bool glowstone = blocks.GlowstoneAt(at) is not null;
            var material = blocks.Remove(at) ?? Resource.Wood;
            debris.Burst(at.Center - new Vector3(0, 0.5f, 0), 1f, 0.5f, 25, chip, chip2);
            if (!glowstone) debris.Spill(material, 1, at.Center - new Vector3(0, 0.5f, 0), 0.5f);
        }
        _gathering = null;
        _gatherProgress = 0;
        _changed = true;
    }
}
