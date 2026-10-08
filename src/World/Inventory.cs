namespace Alone.World;

/// <summary>The materials the player gathers around the world and builds with.</summary>
public enum Resource
{
    Wood,    // cubes of wood, from trees and palms
    Stone,   // cubes of stone, from rocks
    Crystal, // cubes of glowing crystal, from the veins in the rock spires
    Seeds,   // grass seeds, from tearing up meadows: sown elsewhere, where grass springs up (not a block)
    Glass,   // blocks of clear glass, from the veins in the rock spires: windows
    ReedSeeds, // reed seeds, from tearing up reed clumps: sown elsewhere, where a clump springs up (not a block)
    Fruit,   // glowing fruit shaken down from some trees and shrubs: eaten (not a block)
    Plaster, // pale lime plaster: the walls of the villages' houses (found there, by taking them apart)
    Tile,    // warm roof tiles in courses: the villages' roofs
    Planks,  // dark sawn boards: beams, frames, ceilings of the villages
    Brick,   // bricks in pale mortar: chimneys, footings, lower floors
    Masonry, // dressed stone in courses: towers, piers, footings
    Cobble,  // rounded stones close set: paving, ground floors, porches
    Ceramic, // floor tiles, cream and terracotta in a chequer
    Parquet, // pale narrow floorboards: the floors of the rooms
    Slate,   // blue-grey roof slates: the roofs of towers and halls
    Painted, // boards painted teal, worn: shutters and doors
    Larch,   // pale boards: the ceilings, light over the dark beams
}

public static class Resources
{
    /// <summary>Whether a material is seeds (sown, not built with: see Game.Sow), and so carried in a jar.</summary>
    public static bool IsSeeds(this Resource resource) => resource is Resource.Seeds or Resource.ReedSeeds;

    /// <summary>Whether a material is built with: placed in the world as a block (seeds are sown, fruit is eaten).</summary>
    public static bool IsPlaceable(this Resource resource) => !resource.IsSeeds() && resource != Resource.Fruit;

    /// <summary>Whether a material is one the player starts with a stock of while building is being tried out (the rest is found: in the villages, on the trees).</summary>
    public static bool IsStarter(this Resource resource) => resource <= Resource.ReedSeeds;

    /// <summary>How much of a material one slot holds: a jar of seeds holds <see cref="JarSize"/>; the rest has no limit.</summary>
    public static int StackLimit(this Resource resource) => resource.IsSeeds() ? JarSize : int.MaxValue;

    public const int JarSize = 100;
}

/// <summary>A quantity of one material: a line of a recipe or of a harvest.</summary>
public readonly record struct Amount(Resource Resource, int Count);

/// <summary>A stack in an inventory slot, as saved.</summary>
public readonly record struct SlotSave(Resource Resource, int Count);

/// <summary>
/// What the player carries: <see cref="SlotCount"/> slots, each holding a stack of one material
/// (as much as <see cref="Resources.StackLimit"/>: a jar of seeds holds 100). Picked-up material
/// joins its stack, then the first empty slot.
/// </summary>
public sealed class Inventory
{
    public static readonly string[] Names = ["Legno", "Pietra", "Cristallo", "Semi d'erba", "Vetro", "Semi di canna", "Frutti", "Intonaco", "Tegole", "Assi", "Mattoni", "Pietra squadrata", "Selciato", "Piastrelle", "Parquet", "Ardesia", "Legno dipinto", "Assi chiare"];
    public const int SlotCount = 8;

    private readonly Amount?[] _slots = new Amount?[SlotCount];

    public Amount? this[int slot] => _slots[slot];

    /// <summary>How much of a material there is, over all slots.</summary>
    public int Count(Resource resource)
    {
        int total = 0;
        foreach (var slot in _slots)
            if (slot is { } s && s.Resource == resource) total += s.Count;
        return total;
    }

    /// <summary>Whether there is a stack of this material with room left, or an empty slot to put it in.</summary>
    public bool HasRoomFor(Resource resource) =>
        _slots.Any(s => s is null || (s.Value.Resource == resource && s.Value.Count < resource.StackLimit()));

    /// <summary>
    /// Adds to the material's stacks while they have room, then to the first empty slots; false if
    /// not all of it found room (what did stays).
    /// </summary>
    public bool Add(Resource resource, int count)
    {
        int limit = resource.StackLimit();
        for (int pass = 0; pass < 2 && count > 0; pass++)
            for (int i = 0; i < SlotCount && count > 0; i++)
            {
                if (pass == 0 ? _slots[i] is not { } a || a.Resource != resource : _slots[i] is not null) continue;
                int have = _slots[i]?.Count ?? 0, put = (int)Math.Min(count, (long)limit - have);
                if (put <= 0) continue;
                _slots[i] = new Amount(resource, have + put);
                count -= put;
            }
        return count == 0;
    }

    /// <summary>Takes some of a material (from the last stacks first), if there is enough.</summary>
    public bool Take(Resource resource, int count)
    {
        if (Count(resource) < count) return false;
        for (int i = SlotCount - 1; i >= 0 && count > 0; i--)
        {
            if (_slots[i] is not { } s || s.Resource != resource) continue;
            int taken = Math.Min(count, s.Count);
            count -= taken;
            _slots[i] = s.Count == taken ? null : s with { Count = s.Count - taken };
        }
        return true;
    }

    public List<SlotSave?> Save() => _slots.Select(s => s is { } a ? new SlotSave(a.Resource, a.Count) : (SlotSave?)null).ToList();

    public void Load(IReadOnlyList<SlotSave?> slots)
    {
        Array.Clear(_slots);
        for (int i = 0; i < Math.Min(slots.Count, SlotCount); i++)
            if (slots[i] is { Count: > 0 } s && Enum.IsDefined(s.Resource)) _slots[i] = new Amount(s.Resource, s.Count);
    }
}
