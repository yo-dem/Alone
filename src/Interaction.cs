using System.Numerics;
using Alone.World;

namespace Alone;

/// <summary>
/// What eating needs to know each frame: where the player stands, whether the game is being
/// played, the clock, and where the hand that takes the food and the mouth are.
/// </summary>
public readonly record struct Hands(Vector3 Feet, bool Active, double Time, Vector3 Hand, Vector3 Mouth);

/// <summary>
/// Eating: the left button on a fruit within <see cref="Reach"/> starts it. The fruit is taken from
/// the ground (it is in the hand from <see cref="TakenAt"/> of the way) and three bites over
/// <see cref="EatSeconds"/> finish it and restore health. Walking off past <see cref="LeaveReach"/>
/// (or the menu, or dying) leaves the fruit whole again and gives nothing. At full health the
/// fruit is refused (<see cref="BalkedAt"/>) and stays where it is.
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
