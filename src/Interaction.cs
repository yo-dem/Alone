using System.Numerics;
using Alone.World;

namespace Alone;

/// <summary>Input for eating (Eye and Look: the cat's head and where it faces). World food is picked up by walking over it.</summary>
public readonly record struct Hands(Vector3 Eye, Vector3 Look, Resource? Held, bool Active, bool Left, double Time);

public sealed class Interaction(TerrainField terrain, Blocks blocks, Debris debris, Inventory inventory, Vitals vitals)
{
    public const float ButterflyGrass = 0.6f;
    public const float EatSeconds = 1.5f;
    public const int Bites = 3;
    private static readonly Vector3 FruitChip = new(1.0f, 0.5f, 0.4f), FruitFlesh = new(1.0f, 0.9f, 0.72f);
    public static float BiteAt(int index) => 0.3f + 0.22f * index;

    private Hands _hands;
    private double? _eatingSince;
    private int _bitten;
    private bool _changed;
    public float? EatProgress => _eatingSince is { } since ? Math.Clamp((float)(_hands.Time - since) / EatSeconds, 0f, 1f) : null;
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
        if (_eatingSince is null) return;
        if (!hands.Active || hands.Held != Resource.Fruit || !vitals.CanEat)
        {
            _eatingSince = null;
            return;
        }
        float progress = EatProgress!.Value;
        for (; _bitten < Bites && progress >= BiteAt(_bitten); _bitten++)
        {
            var mouth = hands.Eye + hands.Look * 0.35f;
            debris.Crumbs(mouth, 0.09f, 14, FruitChip, FruitFlesh);
        }
        if (progress < 1f) return;
        _eatingSince = null;
        if (!inventory.Take(Resource.Fruit, 1) || !vitals.Eat()) return;
        AteAt = hands.Time;
        _changed = true;
    }

    public void RightClick(in Hands hands)
    {
        _hands = hands;
        if (!hands.Active || hands.Held != Resource.Fruit || inventory.Count(Resource.Fruit) == 0 || _eatingSince is not null) return;
        if (!vitals.CanEat) BalkedAt = hands.Time;
        else (_eatingSince, _bitten) = (hands.Time, 0);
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
